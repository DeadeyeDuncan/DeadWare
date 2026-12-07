using System.Diagnostics;
using System.Runtime.InteropServices;
using DeadWare.Core;
namespace DeadWare.Devices;

// The system timer's precision while the fans are driven: Begin asks for 1 ms, End gives it back; one End per Begin.
internal interface ITimerPeriod{void Begin();void End();}

internal sealed class WindowsTimerPeriod:ITimerPeriod
{
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
    public void Begin()=>timeBeginPeriod(1);
    public void End()=>timeEndPeriod(1);
}

// Lighting 6: the front fans' worker shell, HubWorker's with its own thread ("Node") and its own end line. The thread steps the core and waits for as
// long as the core asks, or until a call on the core nudges it, so every exchange with the box and every enter and exit of the Corsair lock happen on
// that thread. The watchdog is the hub's (HubWatch, same limits): a USB call that never returns while the shared lock is held (the lock is the hub's,
// which carries the pump and the radiator fans) is closed 1.5 s into its unit, and 3 s later, if that unit is still under way, the helper is ended so
// Windows frees the lock. It is its own timer on the real clock, never the host's loop or clock. While the core's snapshot is driving, the worker
// holds the 1 ms timer period, so the 40 ms grid's waits are kept (design 5.4, 5.11). Nothing here sends anything to the box: the host hands it back
// before the shell stops.
internal sealed class NodeWorker:IDisposable
{
    public const string EndText="the front fans' USB call is stuck; ending the lighting helper so other programs get the Corsair lock back";
    public static readonly TimeSpan WatchEvery=HubWorker.WatchEvery,StuckAfter=HubWorker.StuckAfter,EndAfter=HubWorker.EndAfter;
    static readonly TimeSpan JoinLimit=TimeSpan.FromSeconds(2),FaultPause=TimeSpan.FromSeconds(1);

    readonly NodeCore core;
    readonly HostLog log;
    readonly Action endHelper;
    readonly ITimerPeriod period;
    readonly ManualResetEventSlim signal=new(),stopping=new();
    readonly Thread thread;
    readonly Timer timer;
    readonly object watching=new(),periodLock=new();
    readonly HubWatch watch=new();                                        // under watching
    readonly HashSet<string> faults=new();                                // the loop's thread only (Follow's lines under periodLock, on it too)
    bool watchOff;                                                        // under watching
    bool periodHeld,periodOff;                                            // under periodLock
    long seen;                                                            // under watching: the BusySince of the last look
    int looks,disposed;

    // Starts the thread and the watchdog's timer.
    public NodeWorker(NodeCore core,HostLog log,Action endHelper):this(core,log,endHelper,WatchEvery){}

    // Tests only: watchEvery Timeout.InfiniteTimeSpan leaves the looks to Tick; period replaces the system's timer period (ruling P17).
    internal NodeWorker(NodeCore core,HostLog log,Action endHelper,TimeSpan watchEvery,ITimerPeriod? period=null)
    {
        this.core=core;this.log=log;this.endHelper=endHelper;this.period=period??new WindowsTimerPeriod();
        core.Nudge=signal.Set;
        thread=new Thread(Loop){IsBackground=true,Name="Node"};
        timer=new Timer(Watch,null,watchEvery,watchEvery);
        thread.Start();
    }

    // Test seams: whether the thread still runs, how many looks the watchdog has made, and one look now.
    internal bool Alive=>thread.IsAlive;
    internal int Looks=>Volatile.Read(ref looks);
    internal void Tick()=>Watch(null);

    // Stops the loop and waits for it at most JoinLimit while the watchdog still watches (a call stuck now is closed at 1.5 s, which lets the
    // thread end), then stops the watchdog and gives the timer period back if the loop still held it.
    public void Dispose()
    {
        if(Interlocked.Exchange(ref disposed,1)!=0) return;
        stopping.Set();signal.Set();
        if(!thread.Join(JoinLimit)){log.Write("fans: the worker's thread did not end within 2 s");core.Abort();}   // the port at least; the thread closes the rest when it ends
        lock(watching) watchOff=true;
        timer.Dispose();
        lock(periodLock){periodOff=true;if(periodHeld){periodHeld=false;try{period.End();}catch(Exception){}}}
    }

    // A nudge during a step sets the signal, so the wait after it returns at once. The signal is reset only after the wait and before the next
    // step copies its inputs, and Dispose sets stopping before the signal, so neither a nudge nor the stop is lost.
    // Deferred minor (final review): a period call that throws no longer ends the thread (Follow catches it), so the loop ends only at Dispose,
    // which gives a held period back.
    void Loop()
    {
        while(!stopping.IsSet)
        {
            TimeSpan wait;
            try{wait=core.Step();}
            catch(Exception e){wait=Guard(e);}
            Follow(core.Snapshot.State==FanStates.Driving);
            signal.Wait(wait);
            signal.Reset();
        }
        // Outside review (Gemini) #5: a stop that came before the next step leaves no port open and no let-go waiting.
        try{core.Close();}catch(Exception e){log.Write($"fans: closing the worker failed ({e.GetType().Name})");}
    }

    // The timer period follows the snapshot: begun when it reaches driving, ended when it leaves; after Dispose nothing is begun again. It counts
    // as held only after a Begin that returned, and as given back once End is called, whether End returns or throws. A call that throws is logged
    // once, by its exception's type.
    void Follow(bool driving)
    {
        lock(periodLock)
        {
            if(driving==periodHeld||driving&&periodOff) return;
            try
            {
                if(driving){period.Begin();periodHeld=true;}
                else{periodHeld=false;period.End();}
            }
            catch(Exception e){var line=$"fans: the timer period could not be changed ({e.GetType().Name})";if(faults.Add(line)) log.Write(line);}
        }
    }

    // The last guard: Step lets no exception out, so this is a fault of this code. The port is closed first, so none stays open behind it; each
    // line is logged once; the loop carries on after FaultPause, which only a stop cuts short. The exception's type is logged, never its message,
    // which can carry a device path.
    TimeSpan Guard(Exception e)
    {
        core.Abort();
        var line=$"fans: the worker's loop failed ({e.GetType().Name})";
        if(faults.Add(line)) log.Write(line);
        stopping.Wait(FaultPause);
        return TimeSpan.Zero;
    }

    // Each tick, as HubWorker's: how long the unit under way has run, on the real clock, judged under the watchdog's lock; the act outside it, so an
    // Abort that blocks leaves the next ticks free to end the helper. Abort only if the same unit is still under way; a unit is known by its
    // BusySince, and a changed one first starts the watch again.
    void Watch(object? _)
    {
        long since;HubWatchAct act;
        lock(watching)
        {
            if(watchOff) return;
            since=core.BusySince;
            if(since!=seen){watch.Look(null);seen=since;}
            act=watch.Look(since==0?null:Stopwatch.GetElapsedTime(since));
            looks++;
        }
        if(act==HubWatchAct.Close){if(since!=0&&core.BusySince==since) core.Abort();}
        else if(act==HubWatchAct.End){log.Write(EndText);endHelper();}
    }
}
