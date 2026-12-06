using DeadWare.Core;
namespace DeadWare.Devices;

// Lighting 6, Task 13: setFanMode and the fans' take-over (design 6.3, 6.4, 6.8), modelled on HubTakeover. A small state machine the host drives on
// its loop, at most one step per turn, under the host's gate; the host does each step's work off the lock (the fresh scan, OpenRGB's stop, its
// start) and never holds the pipe. Nothing here waits for the box: the worker is seen through its snapshot, turn by turn. The order that holds
// everywhere: OpenRGB is stopped before the worker may take the box, and the worker has let go (applied the forbid and closed the box) before
// OpenRGB is started with the box's detector on. A mode is saved only when settled, always through the host's SetFanModeLocked: driven once the
// first picture was accepted, openrgb when switching off. A take-over cut short saves nothing, so openrgb stays on disk.
internal enum NodeStep{None,Scan,StopOpenRgb,Take,StartOpenRgb,BackOut,SwitchOff}
// One loop turn: the worker's snapshot, the host's facts (their Mode is NodeHost.Mode, so driven while Taking), whether this turn's fresh scan
// stood, the saved fans mode, whether the OpenRGB the take-over stopped is still listed or one of ours runs (ruling P9), and the saved fans
// settings (the base of what is settled; my addition, so the effect choices are kept).
internal readonly record struct NodeTurn(NodeSnapshot Snap,NodeFacts Facts,bool Scanned,string Saved,bool StoppedStillListed,FanSettings? Fans=null);
// What setFanMode is judged by, under the host's gate, never by a scan: the last scan's conflicts, Corsair-named programs and whether it failed.
// Lit: lighting is enabled, connected and Running. Boxes and TwoNodes (ruling P11): in mode openrgb the nodepro device views OpenRGB lists and
// whether it lists two. NoLock: the worker's snapshot says it cannot use the lock. OtherSwitching: the hub's change runs.
internal readonly record struct NodeAsk(bool Quiet,bool SaveAllowed,string Saved,IReadOnlyList<LightingConflict> Conflicts,IReadOnlyList<string> CorsairNames,bool ScanFailed,
    bool Lit,int Boxes,bool TwoNodes,bool NoLock,bool OtherSwitching);

internal sealed class NodeTakeover
{
    public static readonly TimeSpan GoneLimit=TimeSpan.FromSeconds(10),TakeLimit=TimeSpan.FromSeconds(10);
    const string InterruptedLine="fans take-over interrupted: ",SlowLine="fans hand-back is taking longer than 1.5 s";
    readonly NodeHost host;
    readonly TimeProvider time;
    readonly HostLog log;
    // Take: the snapshot when it began (a let-go counts only when it says something new), when the take's limit counts from (it moves on while the
    // stopped OpenRGB is still listed) and when OpenRGB's stop returned.
    NodeSnapshot atTake=NodeSnapshot.Idle;
    long takeFrom,stoppedAt;
    // BackOut: why and the log line's phrase. BackOut and SwitchOff: when the wait for the worker began, whether the slow line was written, whether
    // the worker has let go (then only the restart is owed) and whether this turn's chore ends it (Issued).
    string? reason,detail,phrase;
    long waitFrom;
    bool slowLogged,letGone,ending;

    public NodeTakeover(NodeHost host,TimeProvider time,HostLog log){this.host=host;this.time=time;this.log=log;}
    public NodeStep Step{get;private set;}

    void BeginOn()
    {
        host.Switching=true;host.Problem=null;host.ProblemDetail=null;
        Step=NodeStep.Scan;
    }
    void BeginOff()
    {
        host.Switching=true;host.Force=FanReasons.Off;host.ForceDetail=null;
        Step=NodeStep.SwitchOff;
        Wait();
    }

    // setFanMode. Null: accepted (the saved mode already, with nothing done, included); else the refusal. One change at a time across the hub and
    // the fans (design 6.8). To openrgb: always the full hand-back, through Allow(off). To driven: the blockers of design 6.3, judged from the last
    // scan; a store a moment ago is no reason (the take-over's take declares at once).
    public string? SetMode(string? mode,NodeAsk a)
    {
        if(!FanModes.Known(mode)) return Refuse(HostReplyCodes.BadFanMode);
        if(host.Switching||a.OtherSwitching||a.Quiet) return Refuse(HostReplyCodes.HubBusy);
        if(!a.SaveAllowed) return Refuse(FanTexts.Blocked([(FanReasons.CantSave,null)]));
        if(mode==a.Saved) return null;
        if(mode==FanModes.OpenRgb){log.Write("fans mode change requested: openrgb");BeginOff();return null;}
        if(Blockers(a) is{Count:>0} blockers) return Refuse(FanTexts.Blocked(blockers));
        log.Write("fans mode change requested: driven");
        BeginOn();
        return null;
    }
    string Refuse(string why){log.Write("fans mode change refused: "+why);return why;}

    // The conflict kinds as NodeHold reads them; the first Corsair-named program; lighting not running only when no conflict that blocks lighting
    // already says why (the hub's rule); the box count only while lighting runs, since OpenRGB's list says nothing otherwise; no saves; no lock.
    static List<(string Reason,string? Detail)> Blockers(NodeAsk a)
    {
        var list=new List<(string Reason,string? Detail)>();
        void Add(string? r,string? d=null){if(r is not null&&!list.Exists(x=>x.Reason==r)) list.Add((r,d));}
        foreach(var c in a.Conflicts) Add(FanConflict(c.Kind));
        if(a.CorsairNames is{Count:>0} names) Add(FanReasons.CorsairProgram,names[0]);
        if((a.ScanFailed||!a.Lit)&&!a.Conflicts.Any(c=>c.BlocksLighting)) Add(FanReasons.NoLighting);
        if(a.Lit)
        {
            if(a.Boxes>1||a.TwoNodes) Add(FanReasons.TwoBoxes);
            else if(a.Boxes==0) Add(FanReasons.NoBox);
        }
        if(!a.SaveAllowed) Add(FanReasons.CantSave);
        if(a.NoLock) Add(FanReasons.NoLock);
        return list;
    }
    static string? FanConflict(ConflictKind kind)=>HubHold.Conflict(kind) switch
    {
        HubReasons.ICue=>FanReasons.ICue,HubReasons.Service=>FanReasons.Service,HubReasons.DeadLight=>FanReasons.DeadLight,HubReasons.OtherOpenRgb=>FanReasons.OtherOpenRgb,_=>null,
    };

    // The step's work for this turn, under the host's gate, before the host sends its Allow; settle is the host's SetFanModeLocked. Nothing while the
    // host is stopping: its finally hands the box back and writes both detectors on, and a Stop waits for nothing else.
    public HubChore Turn(NodeTurn t,Func<FanSettings,string,bool> settle)
    {
        if(Step==NodeStep.None||t.Facts.Stopping) return HubChore.None;
        switch(Step)
        {
            case NodeStep.Scan:
                if(!t.Scanned) return HubChore.None;                   // the scan raced a relaunch and was dropped: again next turn
                if(Refused(t.Facts) is{} scan){End(scan);return HubChore.None;}
                Step=NodeStep.StopOpenRgb;
                return HubChore.None;
            case NodeStep.StopOpenRgb:
                if(Refused(t.Facts) is{} stop){End(stop);return HubChore.None;}
                // Taking: the host's node step syncs the box's detector off this turn, before the stop, and its Allow this turn still forbids. TakeOver
                // comes before any Allow(null) (Task 12's binding fact), so the take's declaration is exempt from the minute; Resume ends any hold or
                // retry delay an earlier take left (the owner asked).
                host.Taking=true;
                host.Node.TakeOver();
                host.Node.Resume();
                return HubChore.StopOpenRgb;
            case NodeStep.Take:return Take(t,settle);
            case NodeStep.StartOpenRgb:
                log.Write("fans mode change: OpenRGB started without the fans");
                ending=true;                                           // Switching ends once the start has been issued (Issued)
                return HubChore.StartOpenRgb;
            case NodeStep.BackOut:return BackOut(t);
            default:return SwitchOff(t,settle);
        }
    }

    // OpenRGB's deliberate stop has returned. It exited: the worker may take the box once the stopped OpenRGB is no longer listed. It did not: the
    // back-out, with its own line, while the problem stays noLighting (ruling P18).
    public void Stopped(bool exited)
    {
        if(Step!=NodeStep.StopOpenRgb) return;
        if(!exited){Back(FanReasons.NoLighting,null,"OpenRGB did not exit");return;}
        log.Write("fans mode change: OpenRGB stopped");
        atTake=host.Node.Snapshot;takeFrom=stoppedAt=time.GetTimestamp();
        Step=NodeStep.Take;
    }

    // After this turn's chore has been issued (or there was none to issue): the start after the take, a back-out's or a switch-off's restart ends
    // here, so Switching stays true until the start has been issued. True when one ended (a state is due).
    public bool Issued()
    {
        if(!ending) return false;
        ending=false;
        host.Switching=false;
        if(Step==NodeStep.BackOut){host.Problem=reason;host.ProblemDetail=detail;log.Write(InterruptedLine+phrase);}
        Step=NodeStep.None;
        return true;
    }

    // Take: a forbid (quiet reads as asleep) backs out at once; the stopped OpenRGB still listed is waited for, at most GoneLimit from the stop, and
    // the take's own limit counts from the last turn it was listed; then the first picture (driving) settles driven, a let-go of the worker's own
    // (silent, noBox, twoBoxes, noLock) that says something new backs out with its reason, and nothing within TakeLimit backs out as silent. A let-go
    // for a reason the host forbade with is no answer: a worker that does not hold the box shows each forbid it applies as a let-go (the StopOpenRgb
    // turn's forbid may show after the stop), and a take under way shows a moment's wait.
    HubChore Take(NodeTurn t,Func<FanSettings,string,bool> settle)
    {
        var snap=t.Snap;
        var why=NodeHold.Why(t.Facts with{Leftover=false});
        if(why.Reason is not null){Back(why.Reason==FanReasons.Waking?FanReasons.Asleep:why.Reason,why.Detail);return HubChore.None;}
        if(t.StoppedStillListed)
        {
            if(time.GetElapsedTime(stoppedAt)>=GoneLimit) Back(FanReasons.OpenRgbHasIt,null);
            else takeFrom=time.GetTimestamp();
            return HubChore.None;
        }
        if(snap.State==FanStates.Driving)
        {
            var next=Fans.Clone(t.Fans??new FanSettings());next.Mode=FanModes.Driven;
            if(!settle(next,$"fans mode settled: {t.Saved} -> driven")){Back(FanReasons.CantSave,null);return HubChore.None;}
            host.Taking=false;                                         // the saved mode is driven now
            Step=NodeStep.StartOpenRgb;
            return HubChore.None;
        }
        if(snap.State==FanStates.LetGo&&snap.Reason is{} gone&&WorkerOwn(gone)&&(atTake.State!=FanStates.LetGo||gone!=atTake.Reason||snap.Detail!=atTake.Detail))
            Back(gone,snap.Detail);
        else if(time.GetElapsedTime(takeFrom)>=TakeLimit) Back(FanReasons.Silent,null);
        return HubChore.None;
    }
    static bool WorkerOwn(string r)=>r is FanReasons.Silent or FanReasons.NoBox or FanReasons.TwoBoxes or FanReasons.NoLock;

    // A back-out: holding is forbidden with the reason from the host's next Allow on (Taking stays true, so the detector stays off).
    void Back(string why,string? whyDetail,string? line=null)
    {
        reason=why;detail=whyDetail;phrase=line??FanTexts.Reason(why,whyDetail)??why;
        host.Force=why;host.ForceDetail=whyDetail;
        Step=NodeStep.BackOut;
        Wait();
    }
    void Wait(){waitFrom=time.GetTimestamp();slowLogged=false;letGone=false;ending=false;}

    // Until the worker has let go nothing more happens: no Taking=false, no detector on, no start. Then nothing is saved, and OpenRGB comes back with
    // the box's detector on.
    HubChore BackOut(NodeTurn t)
    {
        if(!letGone)
        {
            if(!LetGo(t.Snap)) return HubChore.None;
            letGone=true;
            host.Taking=false;host.Force=null;host.ForceDetail=null;
        }
        return Restart(t.Facts);
    }
    // Until the worker has let go nothing more happens: no save, no detector on, no start. Then openrgb is settled (the effect choices kept) and
    // OpenRGB comes back with the box's detector on.
    HubChore SwitchOff(NodeTurn t,Func<FanSettings,string,bool> settle)
    {
        if(!letGone)
        {
            if(!LetGo(t.Snap)) return HubChore.None;
            letGone=true;
            var next=Fans.Clone(t.Fans??new FanSettings());next.Mode=FanModes.OpenRgb;
            settle(next,$"fans mode settled: {t.Saved} -> openrgb");
            host.Force=null;host.ForceDetail=null;host.Problem=null;host.ProblemDetail=null;
        }
        return Restart(t.Facts);
    }
    // The worker has let go once the last Allow sent forbade holding, the worker has applied every Allow sent (Seen), its port is closed and its
    // snapshot is not driving: a take spans several steps during which the snapshot is not yet driving while the port is open. No limit: the
    // watchdog closes the port 1.5 s into a transaction and ends the helper 3 s later; at 1.5 s this only logs, once.
    bool LetGo(NodeSnapshot snap)
    {
        if(!host.Allowing&&snap.Seen>=host.SentAllows&&!snap.PortOpen&&snap.State!=FanStates.Driving) return true;
        if(!slowLogged&&time.GetElapsedTime(waitFrom)>=HubHost.HandBack){slowLogged=true;log.Write(SlowLine);}
        return false;
    }
    // The restart after the let-go: not while quiet (the wake's end issues it), none while lighting is not enabled (its ordinary start brings
    // OpenRGB back once the conflict clears).
    HubChore Restart(NodeFacts f)
    {
        if(f.Quiet) return HubChore.None;
        ending=true;
        return f.EngineActive?HubChore.Restart:HubChore.None;
    }

    // Ended before anything was stopped.
    void End((string Reason,string? Detail) why)
    {
        host.Switching=false;host.Problem=why.Reason;host.ProblemDetail=why.Detail;
        Step=NodeStep.None;
        log.Write(InterruptedLine+(FanTexts.Reason(why.Reason,why.Detail)??why.Reason));
    }
    // What NodeHold would refuse a take for, on the conflicts and the host's condition alone (the OpenRGB that has the box now is the one this
    // take-over stops), quiet read as asleep; then the take-over's own count of the boxes Windows lists (ruling P11).
    (string Reason,string? Detail)? Refused(NodeFacts f)
    {
        var (r,d)=NodeHold.Why(f with{Mode=FanModes.Driven,ConnectedOnce=true,OpenRgbListsFans=false,LaunchedWithFans=false,RestartSpent=false,Leftover=false});
        if(r is not null) return (r==FanReasons.Waking?FanReasons.Asleep:r,d);
        if(host.Boxes>1) return (FanReasons.TwoBoxes,null);
        if(host.Boxes==0) return (FanReasons.NoBox,null);
        return null;
    }
}
