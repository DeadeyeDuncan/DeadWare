namespace DeadWare.Core;
// The request to send now: SetFanModeRequest(driven) or SetFanModeRequest(openrgb).
public enum FanSend{None,Driven,OpenRgb}
// What the switch shows now. Ask and Send are set in exactly the one result that asks; nothing is asked or sent on a timer.
public sealed record FanSwitchShow(bool On,bool Enabled,string? Red,bool Ask=false,FanSend Send=FanSend.None);

// The whole sequence of Settings → Lighting's front fans switch (design 10.4): the blocked line, the dialog's yes or no, the request and its reply, and
// the red lines. Stepped by clicks, replies and states; it sends nothing itself. The fans' mode never changes without the owner's say-so: Driven is
// sent only by Answer(…,true) after an Ask.
public sealed class FanSwitchFlow
{
    enum Phase{Idle,Asking,Taking,Backing}
    Phase phase=Phase.Idle;
    // The direction last asked for; a refused switch-off goes back to on.
    bool turningOn;
    // An accepted switch-on whose state still says off: the switch stays on until the state moves (issue #156).
    bool awaitingSwitch;
    string? ownRed;

    // The switch. Every click clears the flow's own red line first.
    public FanSwitchShow Click(HostState? state,bool on)
    {
        ownRed=null;awaitingSwitch=false;
        if(phase!=Phase.Idle) return Show(state);
        var fans=state?.Fans;
        if(on)
        {
            if(fans?.State!=FanStates.Off) return Show(state);
            // A blocker the window can see is a red line and no dialog; every other one comes back as the request's refusal.
            if(Visible(state!) is{Count:>0} blockers){turningOn=false;ownRed=FanTexts.Blocked(blockers);return Show(state);}
            turningOn=true;phase=Phase.Asking;
            return new(true,false,null,Ask:true);
        }
        if(fans?.State is FanStates.Driving or FanStates.LetGo){turningOn=false;phase=Phase.Backing;return new(false,false,null,Send:FanSend.OpenRgb);}
        return Show(state);
    }
    // The answer to the request the flow last asked for. A request nobody answered may still have been accepted: the state tells.
    public FanSwitchShow Reply(HostState? state,bool ok,string? error)
    {
        if(!ok&&error==HubSwitchFlow.NoAnswerText) ok=true;
        switch(phase)
        {
            case Phase.Taking:
                phase=Phase.Idle;
                // The state now says switching; until it does, the switch stays where the owner put it.
                if(!ok){turningOn=false;ownRed=Words(error);}
                else awaitingSwitch=true;
                return Show(state);
            case Phase.Backing:
                phase=Phase.Idle;
                if(!ok){ownRed=Words(error);turningOn=true;}
                return Show(state);
            default: return Show(state);
        }
    }
    // The dialog was closed: drive the fans (true), or Cancel, which sends nothing.
    public FanSwitchShow Answer(HostState? state,bool drive)
    {
        if(phase!=Phase.Asking) return Show(state);
        if(!drive){phase=Phase.Idle;turningOn=false;return Show(state);}
        phase=Phase.Taking;
        return new(true,false,null,Send:FanSend.Driven);
    }
    // Every pushed state and every tick.
    public FanSwitchShow Look(HostState? state)=>Show(state);

    // The blockers this window can name from its own state, as the host would read them (NodeTakeover.Blockers): the conflicts, lighting not running
    // only when no conflict that blocks lighting already says why, and the box missing only while lighting runs and none is listed, under its fixed key or under another (two boxes are the host's refusal).
    static List<(string Reason,string? Detail)> Visible(HostState state)
    {
        var list=new List<(string Reason,string? Detail)>();
        void Add(string? r){if(r is not null&&!list.Exists(x=>x.Reason==r)) list.Add((r,null));}
        foreach(var c in state.Conflicts??[]) Add(c.Kind switch
        {
            ConflictKind.ICue=>FanReasons.ICue,
            ConflictKind.CorsairService or ConflictKind.LegacyCorsairService=>FanReasons.Service,
            ConflictKind.DeadLight=>FanReasons.DeadLight,
            ConflictKind.ForeignOpenRgb=>FanReasons.OtherOpenRgb,
            _=>null,
        });
        bool running=state.Status==HostStatus.Running;
        if(!running&&!(state.Conflicts??[]).Any(c=>c.BlocksLighting)) Add(FanReasons.NoLighting);
        if(running&&!(state.Devices??[]).Any(d=>d.Key==FanIdentity.Key||FanIdentity.Is(d.Name))) Add(FanReasons.NoBox);
        return list;
    }
    static string Words(string? error)
    {
        string said=HostReplyCodes.Explain(error??"");
        return said.Length>0?said:HubSwitchFlow.NoReplyText;
    }
    // Where a running sequence is heading, with the switch out of reach; idle, what the state says.
    FanSwitchShow Show(HostState? state)
    {
        if(phase!=Phase.Idle) return new(phase!=Phase.Backing,false,null);
        var fans=state?.Fans;
        // Any state but off, or none, ends the wait for an accepted switch-on.
        if(fans?.State!=FanStates.Off) awaitingSwitch=false;
        string? red=ownRed??(fans?.Problem is{} problem?FanTexts.Interrupted(problem,fans.ProblemDetail):null);
        bool on=fans?.State switch
        {
            FanStates.Driving or FanStates.LetGo=>true,
            FanStates.Switching=>turningOn,
            FanStates.Off=>awaitingSwitch&&turningOn,
            _=>false,
        };
        return new(on,fans is not null&&fans.State!=FanStates.Switching,red);
    }
}
