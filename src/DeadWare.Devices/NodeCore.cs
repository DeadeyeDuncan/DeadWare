using System.Diagnostics;
using System.Globalization;
using DeadWare.Core;
namespace DeadWare.Devices;

// Which hand-back a let-go sends (design 5.8): the five packets, the two-packet short form, or nothing.
internal enum NodeLetGo{Full,Short,None}

// Lighting 6: the front fans' worker logic, single-threaded, modelled on HubCore. Only Step touches the transport and the Corsair lock, on the thread
// that calls it. The INode calls only store the newest value under a small lock and call Nudge; Step copies them at its start and never holds that
// lock during I/O. Every exchange with the box happens inside a locked unit (Enter, try, finally{Exit}); any exception inside one is a failure, and
// no exception leaves Step. The lock is the hub's (the pump and the radiator fans): no unit holds it past UnitLimit plus one call's limit (150 ms),
// and after a unit nothing enters it again for AfterUnit, so a hub worker waiting its 250 ms always gets in (design 5.4).
internal sealed class NodeCore:INode
{
    public static readonly TimeSpan FramePeriod=TimeSpan.FromMilliseconds(40),KeepAlive=TimeSpan.FromSeconds(2),UnitLimit=TimeSpan.FromMilliseconds(100),
        AfterUnit=TimeSpan.FromMilliseconds(10),AfterAbandon=TimeSpan.FromMilliseconds(100),TakeAgain=TimeSpan.FromSeconds(1),
        HandBackBudget=TimeSpan.FromMilliseconds(900),HandBackLeast=TimeSpan.FromMilliseconds(400),StoreGap=TimeSpan.FromMinutes(1),
        RetryMin=TimeSpan.FromSeconds(30),RetryMax=TimeSpan.FromMinutes(10),StatsAfter=TimeSpan.FromSeconds(10),StatsEvery=TimeSpan.FromHours(1);
    public const int PictureLockMs=100,TakeLockMs=250,ReplyLimitMs=50,DrainLimitMs=1,MaxDrain=8,FailuresToLetGo=3;
    // Ruling 6 of 2026-12-04: the short form is unproven, so its row sends nothing; a later gate turns it on here.
    public const NodeLetGo ShortForm=NodeLetGo.None;
    static readonly TimeSpan IdleWait=TimeSpan.FromSeconds(5),Least=TimeSpan.FromMilliseconds(1);
    const string Prefix="fans: ";

    // The status byte each command's reply must carry to count as accepted (design 5.5): 00 for every command (ruling 2 of 2026-12-04).
    public static bool Accepted(byte command,byte status)=>command is 0x02 or 0x32 or 0x33 or 0x34 or 0x35 or 0x37 or 0x38&&status==0x00;

    // The one table of which let-go sends what (design 5.8, ruling 6 of 2026-12-04). Switching off always hands back in full; another program at the
    // box gets the short form's row; a wake, the start and sleep store nothing; any other reason stores outside the minute only.
    public static NodeLetGo LetGoFor(string reason,bool insideMinute,NodeLetGo shortForm=ShortForm)=>reason switch
    {
        FanReasons.Off=>NodeLetGo.Full,
        FanReasons.ICue or FanReasons.Service or FanReasons.CorsairProgram or FanReasons.DeadLight or FanReasons.OtherOpenRgb or FanReasons.OpenRgbHasIt=>shortForm,
        FanReasons.Waking or FanReasons.Starting or FanReasons.Asleep=>NodeLetGo.None,
        _=>insideMinute?shortForm:NodeLetGo.Full,
    };
    internal static bool AnotherProgram(string? reason)=>reason is FanReasons.ICue or FanReasons.Service or FanReasons.CorsairProgram or FanReasons.DeadLight or FanReasons.OtherOpenRgb or FanReasons.OpenRgbHasIt;

    enum Outcome{Done,Busy,Failed,Gone,NoLock,Quiet}
    // NoBox and TwoBoxes end at a Recheck whose Count() shows the change, or at Resume; NoLock lasts the run.
    enum Hold{None,NoBox,TwoBoxes,NoLock}
    // A failed exchange: which one, and what went wrong ("no reply", "status 01", "too slow", "port error (TimeoutException)").
    sealed class Fault(string name,string why):Exception{public string Name{get;}=name;public string Why{get;}=why;}
    sealed class Quieted:Exception;
    readonly record struct Waiter(TaskCompletionSource Task,TimeSpan At,TimeSpan Left);
    readonly record struct Inputs(FanScene? Posted,string? Forbidden,string? Detail,int Allows,bool Quiet,int Quiets,int Resumes,bool Recheck,bool TakeOver,int Plays,
        List<Waiter>? Waiters);

    readonly INodeTransport transport;
    readonly IHubLock corsairLock;
    readonly TimeProvider time;
    readonly HostLog log;
    readonly NodeLetGo shortForm;
    readonly long epoch;

    // What the calls store, under sync. quiets is also read by a step under way (Volatile), so nothing more is written once Quiet was called.
    readonly object sync=new();
    FanScene? posted;
    string? forbidden=FanReasons.Starting,detail;                         // nobody has allowed holding yet
    int allows,quiets,resumes,plays;
    bool quiet,recheck,takeOver,closed;
    List<Waiter>? waiters;
    volatile NodeSnapshot snapshot=NodeSnapshot.Idle;
    long busySince;
    INodePort? port;                                                       // Interlocked: Abort takes it from another thread

    // The step's own state, touched only by Step. Times are on the core's clock, from epoch.
    bool held,everHeld,takenOnce,skipped,refused,spell,published,armed,resend,lastClean,nobodyLogged;
    int takeUnit,seenQuiets,seenResumes,seenPlays,failuresInRow,lastCount=-1;
    Hold hold;
    string? holdReason,holdDetail;
    // Why the next take must declare (design 5.7, ruling 5 of 2026-12-04); each stays set until a declaration is accepted. exempt: the take of a
    // TakeOver declares inside the minute too. It is set only when the TakeOver is read before a take reaches its declaration unit (not held, unit 0
    // or 1), and spent when that take runs its declaration unit (whatever the unit's outcome but a busy lock) or completes; a take that ends earlier
    // has written no store and keeps it for its own retry. So it covers at most the one store of that take's declaration (fix round 1, review I1).
    // waitLogged: the take's wait for the minute is logged once.
    bool owedSwitch,owedFirst=true,owedOther,owedHandBack,owedWake,exempt,waitLogged;
    string holds=FanHolds.Unknown;
    TimeSpan notBefore,nextDue,skippedAt,armedAt,spellFrom,unitFrom,lastExit,lastSentAt,retryWait,nextWait=RetryMin;
    TimeSpan? statsDue,lastStore;
    bool everSent;
    FanScene? scene;
    FanClock? clock;
    Rgb[]? lastSent;
    string? sending,failName,failWhy;
    int drained;
    List<string>? deferred;
    readonly List<Waiter> pending=new();
    // The let-go under way: a full hand-back runs over several steps (a failed try waits AfterAbandon before the second).
    bool letting,letBusyOnce,letResetOk;
    NodeLetGo letKind;
    int letTries;
    string letReason="";string? letDetail;
    TimeSpan letDeadline,letNextAt;
    readonly List<long> letLocked=new();
    // The statistics line's counters, since statsFrom.
    TimeSpan statsFrom;
    int sentCount,unchangedCount,skippedCount,failedCount,discardedCount,unitCount;
    TimeSpan slowestReply,lockedTotal,lockedLongest,longestWait;

    public NodeCore(INodeTransport transport,IHubLock corsairLock,TimeProvider time,HostLog log):this(transport,corsairLock,time,log,ShortForm){}
    internal NodeCore(INodeTransport transport,IHubLock corsairLock,TimeProvider time,HostLog log,NodeLetGo shortForm)
    {
        this.transport=transport;this.corsairLock=corsairLock;this.time=time;this.log=log;this.shortForm=shortForm;epoch=time.GetTimestamp();
    }

    // Called by every INode call so the shell ends its wait.
    public Action Nudge{get;set;}=()=>{};
    public NodeSnapshot Snapshot=>snapshot;
    public event Action? Changed;
    // Stopwatch.GetTimestamp() when the locked unit under way began, 0 when none: real time, for the watchdog's timer thread.
    public long BusySince=>Volatile.Read(ref busySince);

    TimeSpan Now()=>time.GetElapsedTime(epoch);

    public void Post(FanScene scene){lock(sync)posted=scene;Nudge?.Invoke();}
    public void Allow(string? forbidden,string? detail=null){lock(sync){this.forbidden=forbidden;this.detail=forbidden is null?null:detail;allows++;}Nudge?.Invoke();}
    public void Quiet(){lock(sync){quiet=true;Volatile.Write(ref quiets,quiets+1);}Nudge?.Invoke();}
    public void Resume(){lock(sync){quiet=false;resumes++;}Nudge?.Invoke();}
    public void Recheck(){lock(sync)recheck=true;Nudge?.Invoke();}
    public void TakeOver(){lock(sync)takeOver=true;Nudge?.Invoke();}
    public void Play(){lock(sync)plays++;Nudge?.Invoke();}
    public int Count(){try{return transport.Count();}catch(Exception){return -1;}}
    public Task LetGoAsync(TimeSpan left)
    {
        var t=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var at=Now();
        lock(sync){if(closed){t.TrySetResult();return t.Task;}forbidden=FanReasons.NoLighting;detail=null;(waiters??=[]).Add(new(t,at,left));}
        Nudge?.Invoke();
        return t.Task;
    }

    // Outside review (Gemini) #5: for the worker's shell once its loop has ended (or could not be joined): the port is closed with nothing sent and
    // every let-go, one asked for later included, is completed, so no handle and no waiting task outlive the worker.
    public void Close()
    {
        List<Waiter>? late;
        lock(sync){closed=true;late=waiters;waiters=null;}
        ClosePort();
        if(late is not null) foreach(var w in late) w.Task.TrySetResult();
        lock(sync){var list=pending.ToArray();pending.Clear();foreach(var w in list) w.Task.TrySetResult();}
    }

    // Any thread, any number of times: closes the open port, which ends a call under way; the unit it interrupts fails and still exits the lock.
    // Nothing happens, and nothing is logged, with no port open.
    public void Abort()
    {
        var p=Interlocked.Exchange(ref port,null);
        if(p is null) return;
        log.Write(Prefix+"a USB call was stuck; its handle was closed");
        try{p.Dispose();}catch(Exception){}
    }

    // Does what is due now and returns how long until the next due work; IdleWait when nothing is.
    public TimeSpan Step()
    {
        published=false;
        TimeSpan wait;
        try{wait=Work();}
        catch(Exception e){wait=Broken(e);}
        if(published) Raise();
        return wait<Least?Least:wait;
    }

    TimeSpan Work()
    {
        Inputs i;
        lock(sync){i=new(posted,forbidden,detail,allows,quiet,quiets,resumes,recheck,takeOver,plays,waiters);recheck=false;takeOver=false;waiters=null;}
        if(i.Waiters is not null) pending.AddRange(i.Waiters);
        if(i.TakeOver){owedSwitch=true;if(!held&&takeUnit<2) exempt=true;}   // read while held or past the declaration unit: owed, never exempt
        Publish(snapshot with{Seen=i.Allows});
        if(i.Quiets!=seenQuiets) GoQuiet(i.Quiets);
        if(i.Resumes!=seenResumes){seenResumes=i.Resumes;Unhold();owedWake=true;}   // the stored effect is treated as lost at power-off
        if(i.Quiet){Complete();return IdleWait;}
        Apply(i);
        if(letting)
        {
            if(i.Waiters is not null){var d=Deadline();if(d<letDeadline) letDeadline=d;}   // fix round 1, I2: a stop's time left cuts the budget
            // Outside review G2 (design 5.8, ruling 6): another program that starts before a full hand-back's next try ends it there, since that
            // program may already be using the box; a stop's hand-back (a waiter) is not ended. FinishLetGo owes the hand-back to the next take.
            if(letKind==NodeLetGo.Full&&pending.Count==0&&i.Forbidden is string other&&AnotherProgram(other)&&!AnotherProgram(letReason))
            {
                letReason=other;letDetail=i.Detail;owedOther=true;
                FinishLetGo($"{Prefix}hand-back stopped before its {(letTries>0?"second":"first")} try (another program is running); closed",
                    letTries==0?FanSent.None:letResetOk?FanSent.Cut:FanSent.Failed);
                return Wait(i);
            }
            LetGoStep();
            return Wait(i);
        }
        if(held&&(i.Forbidden is not null||pending.Count>0))
        {
            if(pending.Count>0) StartLetGo(FanReasons.NoLighting,null,NodeLetGo.Full,Deadline());
            else StartLetGo(i.Forbidden!,i.Detail,LetGoFor(i.Forbidden!,InsideMinute(),shortForm),Now()+HandBackBudget);
            return Wait(i);
        }
        // Outside review G4 (design 5.8): a stop during a take whose first unit got through (the box is open and ours, and its declaration may have
        // stored a lit effect) hands back in full, as for held fans, so with the lights off black is stored.
        if(!held&&takeUnit>0&&pending.Count>0&&scene is not null&&Volatile.Read(ref port) is not null)
        {
            StartLetGo(FanReasons.NoLighting,null,NodeLetGo.Full,Deadline());
            return Wait(i);
        }
        if(!held&&takeUnit>0&&(i.Forbidden is not null||pending.Count>0))   // a take under way that is no longer allowed: nothing held yet
        {
            if(i.Forbidden is string f&&AnotherProgram(f)) owedOther=true;   // the box was open: another program at it may rewrite its groups
            Shut();takeUnit=0;
        }
        if(!held) Complete();
        if(!held&&i.Recheck) Recount();
        if(!held&&Allowed(i)&&(takeUnit>0||RetryDue())){if(takeUnit>0||!refused||Now()-skippedAt>=TakeAgain) TakeStep();}
        else if(takeUnit==0){skipped=false;waitLogged=false;}              // a take refused for a busy lock, or waiting for the minute, is a new take once anything else came between
        if(held) Drive();
        Settle(i);
        return Wait(i);
    }

    bool Allowed(Inputs i)=>i.Forbidden is null&&pending.Count==0&&scene is not null&&hold==Hold.None;
    bool RetryDue()=>!armed||Now()-armedAt>=retryWait;
    bool InsideMinute()=>lastStore is TimeSpan s&&Now()-s<StoreGap;
    bool Owed=>owedSwitch||owedFirst||owedOther||owedHandBack||owedWake;
    // A take that must declare waits out the minute, unless it is a take-over's (design 5.7, 5.8).
    bool MustWait=>Owed&&!exempt&&lastStore is not null;
    // When several apply, the first of this list is logged.
    string Why()=>owedSwitch?"the switch was turned on":owedFirst?"the first take since DeadWare started":owedOther?"another program had the box"
        :owedHandBack?"a hand-back did not finish":"the PC woke up";
    TimeSpan Deadline(){var d=TimeSpan.MaxValue;foreach(var w in pending){var e=w.At+(w.Left<HandBackBudget?w.Left:HandBackBudget);if(e<d)d=e;}return d;}

    // The newest scene and a play: the clock follows the scene (FanClocks.Next), and a play restarts it.
    void Apply(Inputs i)
    {
        if(i.Posted is not null&&!FanScenes.Same(i.Posted,scene))
        {
            var before=scene;
            scene=i.Posted;
            if(clock is not null&&before is not null) clock=FanClocks.Next(before,scene,clock,Ms(scene));
            if(held) Publish(snapshot with{Scene=scene,Clock=clock});
        }
        if(i.Plays!=seenPlays)
        {
            seenPlays=i.Plays;
            if(held&&scene is not null){clock=FanClocks.Restart(scene,Ms(scene),scene.Dark);Publish(snapshot with{Clock=clock});}
        }
    }

    double Ms(FanScene s)=>time.GetElapsedTime(s.Origin).TotalMilliseconds;

    // Held: the next picture or the statistics line. Taking or handing back: the next unit. Not held: the retry, a take refused for a busy lock
    // TakeAgain later, else IdleWait. Never sooner than AfterUnit after the last unit.
    TimeSpan Wait(Inputs i)
    {
        var now=Now();
        if(Volatile.Read(ref quiets)!=seenQuiets) return Least;
        TimeSpan due;
        if(letting) due=letNextAt>notBefore?letNextAt:notBefore;
        else if(held){due=nextDue>notBefore?nextDue:notBefore;if(statsDue is TimeSpan s&&s<due)due=s;}
        else if(takeUnit>0) due=notBefore;
        else if(Allowed(i))
        {
            due=armed&&!RetryDue()?armedAt+retryWait:refused?skippedAt+TakeAgain:notBefore;
            if(due<notBefore) due=notBefore;
            if(RetryDue()&&MustWait&&lastStore!.Value+StoreGap>due) due=lastStore.Value+StoreGap;   // the retry first, then the minute
        }
        else return IdleWait;
        return due-now;
    }

    // After the wake's end letGo/waking stays only while a take is about to happen; otherwise the snapshot shows the state the core is in.
    // Not holding, a forbid other than the start's shows as a let-go for it, the take's wait for the minute included (Task 8: a let-go before any take
    // reports what is held too).
    void Settle(Inputs i)
    {
        if(held||letting||takeUnit>0) return;
        if(snapshot.State==FanStates.LetGo&&snapshot.Reason==FanReasons.Waking)
        {
            if(hold!=Hold.None) Publish(snapshot with{Reason=holdReason,Detail=holdDetail});
            else if(!everHeld&&!Allowed(i)&&i.Forbidden is null or FanReasons.Starting) Publish(NodeSnapshot.Idle with{Seen=snapshot.Seen});
            else if(i.Forbidden is not null) Publish(snapshot with{Reason=i.Forbidden,Detail=i.Detail});
            return;
        }
        if(hold==Hold.None&&pending.Count==0&&i.Forbidden is string f&&f!=FanReasons.Starting)
            Publish(snapshot with{State=FanStates.LetGo,Reason=f,Detail=i.Detail,PortOpen=false});
    }

    // ---- taking the fans (design 5.7): three units, each at least AfterUnit after the last one's exit

    void TakeStep()
    {
        if(Now()<notBefore) return;
        if(takeUnit==0&&MustWait&&InsideMinute()){Storing();return;}
        if(takeUnit==0)
        {
            waitLogged=false;
            if(!skipped) Log(Prefix+"take started ("+(everSent?$"last picture sent {Secs(Now()-lastSentAt)} s ago":"no picture sent yet in this run")+")");
            skipped=false;
            int n;
            try{n=transport.Count();}
            catch(Exception e){failName="count";failWhy=$"port error ({e.GetType().Name})";FailedTake();return;}
            Counted(n);
            if(n!=1){HoldOn(n==0?Hold.NoBox:Hold.TwoBoxes);return;}
            if(corsairLock.Problem is string problem){Lost(problem);return;}
            if(!Opened()){FailedTake();return;}
            Publish(snapshot with{PortOpen=true});
        }
        Outcome r;
        switch(takeUnit)
        {
            case 0: r=Run(TakeLockMs,()=>{var f=Exchange(NodeFrame.Firmware());Log($"{Prefix}firmware {f[1]}.{f[2]}.{f[3]}");});break;
            case 1:
                r=SendStoreSequence(scene!,TakeLockMs);
                if(r!=Outcome.Busy) exempt=false;                          // the take-over's exemption is spent by its declaration unit, sent or failed
                break;
            default:
                var leds=Start();
                r=Run(TakeLockMs,()=>Paint(leds),true);
                if(r==Outcome.Done) Sent(leds,Now());
                break;
        }
        switch(r)
        {
            case Outcome.Done:
                if(takeUnit==0)
                {
                    takeUnit=Owed?1:2;
                    if(!Owed) Log(Prefix+"light count not declared (a hand-back stored it)");
                }
                else if(takeUnit==1)
                {
                    Log($"{Prefix}light count declared ({Why()}; stored {FanStores.Describe(scene!.Store,scene.Dark)})");
                    owedSwitch=owedFirst=owedOther=owedHandBack=owedWake=false;
                    takeUnit=2;
                }
                else Taken();
                break;
            case Outcome.Busy: Shut();takeUnit=0;skipped=true;refused=true;skippedAt=Now();break;   // tried again from the top no sooner than TakeAgain, whatever comes between
            case Outcome.Gone: Gone();break;
            case Outcome.NoLock: Lost(corsairLock.Problem??"no reason");break;
            case Outcome.Quiet: GoQuiet(Volatile.Read(ref quiets));break;
            default: FailedTake();break;
        }
    }

    // A take that must declare inside the minute: nothing sent, nothing opened, the state says so; logged once per wait.
    void Storing()
    {
        Publish(snapshot with{State=FanStates.LetGo,Reason=FanReasons.Storing,Detail=null,PortOpen=false});
        if(waitLogged) return;
        waitLogged=true;
        var left=(long)Math.Round((lastStore!.Value+StoreGap-Now()).TotalSeconds,MidpointRounding.AwayFromZero);
        Log($"{Prefix}the take waits {left.ToString(CultureInfo.InvariantCulture)} s: a store was sent less than a minute ago");
    }

    // The first picture's moment: the effect clock restarts and the grid begins here.
    Rgb[] Start()
    {
        var now=Now();
        clock=FanClocks.Restart(scene!,Ms(scene!));
        nextDue=now+FramePeriod;
        statsFrom=now;sentCount=unchangedCount=skippedCount=failedCount=discardedCount=unitCount=0;
        slowestReply=lockedTotal=lockedLongest=longestWait=TimeSpan.Zero;
        return Picture();
    }

    void Taken()
    {
        held=true;everHeld=true;takeUnit=0;refused=false;exempt=false;armed=false;nextWait=RetryMin;failuresInRow=0;resend=false;nobodyLogged=false;
        statsDue=statsFrom+StatsAfter;
        Publish(new NodeSnapshot(FanStates.Driving,null,null,holds,null,clock,scene,true,snapshot.Seen));
        Log(Prefix+(takenOnce?"taken again":"first picture sent"));
        takenOnce=true;
    }

    // A failed take (firmware, declaration or first picture) counts as three in a row; a declaration that was owed stays owed.
    void FailedTake()
    {
        if(failName is not null) Log($"{Prefix}{failName}: {failWhy}");
        takeUnit=0;
        Silent();
    }

    // ---- while held (design 5.4, 5.9)

    void Drive()
    {
        var now=Now();
        if(statsDue is TimeSpan sd&&now>=sd){Stats(now);statsDue=now+StatsEvery;}
        if(now<notBefore||now<nextDue) return;
        var due=nextDue;
        if(now-due>FramePeriod) due=now;                                   // more than one period late: skip to now
        nextDue=due+FramePeriod;
        var leds=Picture();
        if(!resend&&lastSent is not null&&leds.AsSpan().SequenceEqual(lastSent)&&now-lastSentAt<KeepAlive){unchangedCount++;return;}
        switch(Run(PictureLockMs,()=>Paint(leds),true))
        {
            case Outcome.Done: Sent(leds,now);failuresInRow=0;resend=false;break;
            case Outcome.Busy: skippedCount++;break;
            case Outcome.Gone: failedCount++;Gone();break;
            case Outcome.NoLock: Lost(corsairLock.Problem??"no reason");break;
            case Outcome.Quiet: GoQuiet(Volatile.Read(ref quiets));break;
            default:
                failedCount++;failuresInRow++;resend=true;
                if(failuresInRow==1) Log($"{Prefix}{failName}: {failWhy}");
                notBefore=lastExit+AfterAbandon;
                if(failuresInRow>=FailuresToLetGo||Volatile.Read(ref port) is null) Silent();   // a port Abort closed cannot answer again
                break;
        }
    }

    void Sent(Rgb[] leds,TimeSpan at){lastSent=leds;lastSentAt=at;everSent=true;sentCount++;}

    // The 48 colours for now: the clock's tick, the effect, the bytes sent (design 8.6, 8.7).
    Rgb[] Picture()
    {
        var s=scene!;
        var nowMs=Ms(s);
        var c=FanClocks.Tick(s,clock!,nowMs);
        if(!ReferenceEquals(c,clock)){clock=c;if(held) Publish(snapshot with{Clock=clock});}
        var frame=FanEffects.Frame(s,FanClocks.T(c,nowMs),nowMs,FanClocks.Fade(c,nowMs));
        var leds=new Rgb[NodeFrame.Lights];
        for(int k=0;k<leds.Length&&k<frame.Length;k++) leds[k]=FanBytes.Sent(frame[k],s.Dark,s.Tuning,s.PageBrightness);
        return leds;
    }

    void Paint(Rgb[] leds)
    {
        Span<byte> v=stackalloc byte[NodeFrame.Lights];
        Exchange(NodeFrame.Software());
        for(int k=0;k<v.Length;k++) v[k]=leds[k].R;
        Exchange(NodeFrame.Plane(NodePlane.Red,v));
        for(int k=0;k<v.Length;k++) v[k]=leds[k].G;
        Exchange(NodeFrame.Plane(NodePlane.Green,v));
        for(int k=0;k<v.Length;k++) v[k]=leds[k].B;
        Exchange(NodeFrame.Plane(NodePlane.Blue,v));
        Exchange(NodeFrame.Commit());
    }

    // ---- letting go (design 5.6, 5.8)

    // The five packets of a declaration and of a full hand-back, in one unit (ruling P23). Every 35 sent starts the minute's bound again: it counts
    // from the last store sent, so a hand-back's second try that sends its 35 moves it on (outside review G5, controller ruling).
    Outcome SendStoreSequence(FanScene s,int lockMs)=>Run(lockMs,()=>
    {
        Exchange(NodeFrame.Reset());
        letResetOk=true;
        Exchange(NodeFrame.Begin());
        Exchange(NodeFrame.Hardware());
        lastStore=Now();
        holds=s.Store.IsBlack?FanHolds.Black:FanHolds.Chosen;
        Exchange(NodeFrame.Stored(s.Store));
        Exchange(NodeFrame.Commit());
    });

    void StartLetGo(string reason,string? detail,NodeLetGo kind,TimeSpan deadline)
    {
        letting=true;letKind=kind;letReason=reason;letDetail=detail;letDeadline=deadline;letTries=0;letBusyOnce=false;letResetOk=false;letLocked.Clear();
        letNextAt=Now();
        if(AnotherProgram(reason)) owedOther=true;                         // it may rewrite the box's groups
        Log($"{Prefix}let go ({Phrase(reason,detail)})");
        switch(kind)
        {
            case NodeLetGo.None:
                FinishLetGo($"{Prefix}closed without a hand-back ({(AnotherProgram(reason)?"another program is running":reason is FanReasons.Waking or FanReasons.Starting or FanReasons.Asleep?"nothing is stored for this":"a store was sent less than a minute ago")})",FanSent.None);
                break;
            default: LetGoStep();break;                                    // Full and Short wait for AfterUnit like every unit (fix round 1, I3)
        }
    }

    // One step of a full hand-back: a try needs HandBackLeast of the budget; a busy lock is tried once more at once; a failed packet waits
    // AfterAbandon and the whole sequence is sent once more, never a third time. Then the port is closed whatever happened.
    void LetGoStep()
    {
        var now=Now();
        if(now<letNextAt||now<notBefore) return;
        if(letKind==NodeLetGo.Short){ShortTry();return;}
        while(true)
        {
            if(letDeadline-now<HandBackLeast)
            {
                FinishLetGo(letTries==0?$"{Prefix}closed without a hand-back (no time left)":$"{Prefix}hand-back failed at {failName} ({failWhy}); no time for a second try; closed",
                    letTries==0?FanSent.None:letResetOk?FanSent.Cut:FanSent.Failed);
                return;
            }
            var r=SendStoreSequence(scene!,TakeLockMs);
            now=Now();
            switch(r)
            {
                case Outcome.Done:
                    letLocked.Add(lastLockedMs);
                    FinishLetGo($"{Prefix}handed back ({FanStores.Describe(scene!.Store,scene.Dark)}){(letTries>0?" at the second try":"")}; locked {string.Join(", ",letLocked.Select(m=>m+" ms"))}",FanSent.Full);
                    return;
                case Outcome.Busy:
                    if(!letBusyOnce){letBusyOnce=true;continue;}
                    FinishLetGo(letTries==0?$"{Prefix}closed without a hand-back (the Corsair lock was busy)":$"{Prefix}hand-back failed at {failName} ({failWhy}); the Corsair lock was busy for the second try; closed",
                        letTries==0?FanSent.None:letResetOk?FanSent.Cut:FanSent.Failed);
                    return;
                case Outcome.NoLock:
                    // Outside review (Gemini) #4: the snapshot says noLock whatever the let-go was for, as Lost does, so the host refuses a switch-on.
                    hold=Hold.NoLock;holdReason=FanReasons.NoLock;holdDetail=null;letReason=FanReasons.NoLock;letDetail=null;
                    FinishLetGo($"{Prefix}closed without a hand-back ({corsairLock.Problem??"the lock cannot be had"})",letTries==0?FanSent.None:letResetOk?FanSent.Cut:FanSent.Failed);
                    return;
                case Outcome.Quiet: GoQuiet(Volatile.Read(ref quiets));return;
                default:
                    letLocked.Add(lastLockedMs);
                    letTries++;
                    if(letTries>=2||r==Outcome.Gone||Volatile.Read(ref port) is null)
                    {
                        FinishLetGo($"{Prefix}hand-back failed at {failName} ({failWhy}){(letTries>=2?", twice":"")}; closed",letResetOk?FanSent.Cut:FanSent.Failed);
                        return;
                    }
                    notBefore=lastExit+AfterAbandon;letNextAt=notBefore;
                    return;
            }
        }
    }

    // The short form: Hardware and Commit in one unit, nothing stored; one try.
    void ShortTry()
    {
        var r=Run(TakeLockMs,()=>{Exchange(NodeFrame.Hardware());Exchange(NodeFrame.Commit());});
        if(r==Outcome.Quiet){GoQuiet(Volatile.Read(ref quiets));return;}
        FinishLetGo(r==Outcome.Done?$"{Prefix}handed back, short form (nothing stored: {(AnotherProgram(letReason)?"another program is running":"a store was sent less than a minute ago")})"
            :r==Outcome.Busy?$"{Prefix}closed without a hand-back (the Corsair lock was busy)":$"{Prefix}short form failed at {failName} ({failWhy}); closed",r==Outcome.Done?FanSent.Full:FanSent.None);
    }

    void FinishLetGo(string line,string sent)
    {
        if(letKind==NodeLetGo.Full&&sent!=FanSent.Full) owedHandBack=true;   // failed, cut, or not sent for want of time or the lock
        Log(line);
        Release();
        Publish(snapshot with{State=FanStates.LetGo,Reason=letReason,Detail=letDetail,Holds=holds,Sent=sent,PortOpen=false});
        Complete();
    }

    // Three failed pictures in a row, or a failed take: the port closed, nothing more sent, the retry armed (30 s doubling to 10 min).
    void Silent()
    {
        Log($"{Prefix}let go ({Phrase(FanReasons.Silent,null)})");
        Release();
        Publish(snapshot with{State=FanStates.LetGo,Reason=FanReasons.Silent,Detail=null,Holds=holds,Sent=FanSent.None,PortOpen=false});
        Arm();
    }

    // A port error that says the box is gone: closed, held until a Recheck sees one box.
    void Gone()
    {
        Log($"{Prefix}{failName}: {failWhy}");
        Release();
        hold=Hold.NoBox;holdReason=FanReasons.NoBox;holdDetail=null;
        Publish(snapshot with{State=FanStates.LetGo,Reason=FanReasons.NoBox,Detail=null,Holds=holds,Sent=FanSent.None,PortOpen=false});
        Log($"{Prefix}let go ({Phrase(FanReasons.NoBox,null)})");
    }

    // The lock cannot be had at all: nothing can be sent, the port is only closed, and the core does not try again in this run.
    void Lost(string problem)
    {
        Release();hold=Hold.NoLock;holdReason=FanReasons.NoLock;holdDetail=null;
        Publish(snapshot with{State=FanStates.LetGo,Reason=FanReasons.NoLock,Detail=null,Holds=holds,Sent=FanSent.None,PortOpen=false});
        Log($"{Prefix}let go ({Phrase(FanReasons.NoLock,null)}: {problem})");
    }

    void HoldOn(Hold h)
    {
        hold=h;
        var reason=h==Hold.NoBox?FanReasons.NoBox:FanReasons.TwoBoxes;
        holdReason=reason;holdDetail=null;
        if(snapshot.State==FanStates.LetGo&&snapshot.Reason==reason) return;
        Publish(snapshot with{State=FanStates.LetGo,Reason=reason,Detail=null,Holds=holds,Sent=FanSent.None,PortOpen=false});
        Log($"{Prefix}let go ({Phrase(reason,null)})");
    }

    // Suspend: nothing more is sent, the port is closed, a let-go under way ends and its callers are told.
    void GoQuiet(int seq)
    {
        seenQuiets=seq;
        if(letting&&letKind==NodeLetGo.Full) owedHandBack=true;            // a hand-back cut off by the suspend did not finish
        Release();
        Publish(snapshot with{State=FanStates.LetGo,Reason=FanReasons.Waking,Detail=null,PortOpen=false});
        Log(Prefix+"quiet until the wake's end");
        Complete();
    }

    // Resume: every hold that waits for the box to change, and the retry time, end; the next allowed step takes from the top.
    void Unhold(){if(hold is Hold.NoBox or Hold.TwoBoxes) hold=Hold.None;armed=false;nextWait=RetryMin;skipped=false;refused=false;}

    void Recount()
    {
        if(hold is not(Hold.NoBox or Hold.TwoBoxes)) return;
        int n;
        try{n=transport.Count();}
        catch(Exception){return;}
        Counted(n);
        if(n==1) hold=Hold.None;
        else HoldOn(n==0?Hold.NoBox:Hold.TwoBoxes);
    }

    // After the run's first Count(), a change between none, one and more than one box is logged once.
    void Counted(int n)
    {
        int kind=n<=0?0:n==1?1:2;
        if(lastCount>=0&&kind!=lastCount) Log(Prefix+(kind switch{0=>"box disappeared",1=>"box appeared",_=>"more than one box listed"}));
        lastCount=kind;
    }

    // Not held any more: the port closed, the statistics line written when the fans were held, no take or let-go left over.
    void Release()
    {
        ClosePort();
        if(held) Stats(Now());
        held=false;takeUnit=0;letting=false;statsDue=null;spell=false;    // a busy spell ends with the hold (fix round 1, minor 2)
    }

    void Arm(){armed=true;armedAt=Now();retryWait=nextWait;nextWait=nextWait+nextWait>RetryMax?RetryMax:nextWait+nextWait;}

    // ---- the statistics line (design 5.10)

    void Stats(TimeSpan now)
    {
        long R(TimeSpan t)=>(long)Math.Round(t.TotalMilliseconds,MidpointRounding.AwayFromZero);
        var mean=unitCount==0?0:(long)Math.Round(lockedTotal.TotalMilliseconds/unitCount,MidpointRounding.AwayFromZero);
        var span=(long)Math.Round((now-statsFrom).TotalSeconds,MidpointRounding.AwayFromZero);
        Log($"{Prefix}in the last {span} s: {sentCount} pictures sent, {unchangedCount} unchanged and not sent, {skippedCount} skipped for the lock, {failedCount} failed, "
            +$"{discardedCount} reports discarded before a picture; slowest reply {R(slowestReply)} ms; locked time per picture: mean {mean} ms, longest {R(lockedLongest)} ms; "
            +$"longest wait for the lock {R(longestWait)} ms");
        statsFrom=now;sentCount=unchangedCount=skippedCount=failedCount=discardedCount=unitCount=0;
        slowestReply=lockedTotal=lockedLongest=longestWait=TimeSpan.Zero;
    }

    // ---- locked units and exchanges (design 5.5)

    long lastLockedMs;

    // Every way out of a unit is an outcome; its log lines are written after the lock is let go. picture: a picture's unit, for the statistics.
    Outcome Run(int lockMs,Action body,bool picture=false)
    {
        deferred=[];failName=null;failWhy=null;sending=null;drained=0;
        try{return Unit(lockMs,body,picture);}
        catch(Quieted){return Outcome.Quiet;}
        catch(Fault e){failName=e.Name;failWhy=e.Why;return Outcome.Failed;}
        catch(IOException e){failName=sending??"drain";failWhy=$"port error ({e.GetType().Name})";return Outcome.Gone;}
        catch(Exception e){failName=sending??"drain";failWhy=$"port error ({e.GetType().Name})";return Outcome.Failed;}
        finally{var lines=deferred;deferred=null;foreach(var line in lines) log.Write(line);}
    }

    // The locked unit: Exit, and BusySince back to 0, on every way out, an exception included. After it, AfterUnit before the next Enter.
    Outcome Unit(int lockMs,Action body,bool picture)
    {
        var asked=Now();
        bool entered=corsairLock.Enter(lockMs);
        var waited=Now()-asked;
        if(waited>longestWait) longestWait=waited;
        if(!entered) return Refused();
        try
        {
            Volatile.Write(ref busySince,Stopwatch.GetTimestamp());
            unitFrom=Now();
            if(spell){spell=false;Log($"{Prefix}Corsair lock free again (busy for {Secs(unitFrom-spellFrom)} s)");}
            bool clean=lastClean;
            lastClean=false;
            Drain();
            if(picture){discardedCount+=drained;if(drained>0&&held&&clean&&!nobodyLogged){nobodyLogged=true;Log(Prefix+"a reply nobody here asked for was waiting; another program may be talking to the box");}}
            body();
            lastClean=true;
            return Outcome.Done;
        }
        finally
        {
            Volatile.Write(ref busySince,0);
            corsairLock.Exit();
            lastExit=Now();
            var locked=lastExit-unitFrom;
            lastLockedMs=(long)Math.Round(locked.TotalMilliseconds,MidpointRounding.AwayFromZero);
            if(picture){unitCount++;lockedTotal+=locked;if(locked>lockedLongest)lockedLongest=locked;}
            if(notBefore<lastExit+AfterUnit) notBefore=lastExit+AfterUnit;
        }
    }

    // Enter false: busy (a skipped picture or take, logged once per spell), or the lock cannot be had at all.
    Outcome Refused()
    {
        if(corsairLock.Problem is not null) return Outcome.NoLock;
        if(!spell){spell=true;spellFrom=Now();Log(Prefix+"Corsair lock busy");}
        return Outcome.Busy;
    }

    // What waits is read and dropped first: reads of DrainLimitMs until the first that comes back empty, at most MaxDrain.
    void Drain()
    {
        var p=Volatile.Read(ref port)??throw new ObjectDisposedException(nameof(INodePort));
        for(int n=0;n<MaxDrain;n++)
        {
            var waiting=p.Read(DrainLimitMs);
            Within("drain");
            if(waiting is null) break;
            drained++;
        }
    }

    // One exchange: the write, then one reply within ReplyLimitMs. A missing reply, a status not accepted or a unit past UnitLimit ends the unit.
    byte[] Exchange(NodeFrame frame)
    {
        if(Volatile.Read(ref quiets)!=seenQuiets) throw new Quieted();
        var p=Volatile.Read(ref port)??throw new ObjectDisposedException(nameof(INodePort));
        sending=frame.Name;
        p.Write(frame);
        Within(frame.Name);
        var asked=Now();
        var reply=p.Read(ReplyLimitMs);
        var took=Now()-asked;
        if(reply is null) throw new Fault(frame.Name,"no reply");
        if(took>slowestReply) slowestReply=took;
        Within(frame.Name);
        if(reply.Length==0||!Accepted(frame.Command,reply[0])) throw new Fault(frame.Name,reply.Length==0?"a short reply":$"status {reply[0]:X2}");
        return reply;
    }

    void Within(string name){if(Now()-unitFrom>UnitLimit) throw new Fault(name,"too slow");}

    // ---- small parts

    bool Opened()
    {
        ClosePort();
        try{Volatile.Write(ref port,transport.Open());return true;}
        catch(Exception e){failName="open";failWhy=$"port error ({e.GetType().Name})";return false;}
    }

    void ClosePort(){var p=Interlocked.Exchange(ref port,null);try{p?.Dispose();}catch(Exception){}}
    // Closed with nothing else to report: the snapshot says so (ruling P7).
    void Shut(){ClosePort();Publish(snapshot with{PortOpen=false});}

    static string Secs(TimeSpan t)=>Math.Round(t.TotalSeconds,1,MidpointRounding.AwayFromZero).ToString("0.0",CultureInfo.InvariantCulture);
    static string Phrase(string? reason,string? detail)=>FanTexts.Reason(reason,detail)??reason??"no reason";
    void Log(string line){if(deferred is not null) deferred.Add(line);else log.Write(line);}
    void Publish(NodeSnapshot s){if(s.Equals(snapshot)) return;snapshot=s;published=true;}
    void Complete(){if(pending.Count==0) return;var list=pending.ToArray();pending.Clear();foreach(var w in list) w.Task.TrySetResult();}
    void Raise(){try{Changed?.Invoke();}catch(Exception e){log.Write($"{Prefix}a change handler failed ({e.GetType().Name})");}}

    // The last guard, for an exception outside every unit (a fault of this code): the waiting let-go tasks are completed and it counts as a failure
    // that lets go. Only the exception's type is logged, never its message, which can carry a device path.
    TimeSpan Broken(Exception e)
    {
        try{deferred=null;log.Write($"{Prefix}a step failed ({e.GetType().Name})");failName=null;if(letting&&letKind==NodeLetGo.Full) owedHandBack=true;letting=false;takeUnit=0;Silent();}
        catch(Exception){}
        Complete();
        return IdleWait;
    }
}
