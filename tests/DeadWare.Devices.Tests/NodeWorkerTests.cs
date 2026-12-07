using DeadWare.Core;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 6: the front fans' worker shell. A real NodeCore over the fakes of Task 6 runs on the worker's own thread on fake time that moves 1 ms
// at each read (AutoAdvanceAmount), so the core's own gaps between units pass with its steps and never with real time; the tests wait only on what the fakes and the core record, within RealTimeCap, and never assert a real-time duration. Each ends, after
// the worker has stopped, with Settled(): the fake lock is not held and every Enter had its Exit, and reading Held fails the test for any check the
// fakes keep that the core's own catch swallowed. endHelper and the timer period only count here: they are called on other threads, where a failed
// assert would end the test run. The watchdog's judgement is the hub's HubWatch, pinned look by look in HubWorkerTests.
public sealed class NodeWorkerTests:IDisposable
{
    readonly string dir=Path.Combine(Path.GetTempPath(),"deadware-nodeworker-"+Guid.NewGuid().ToString("N"));
    readonly HostLog log;
    readonly FakeTimeProvider time=new();
    readonly FakeHubLock corsairLock;
    readonly FakeNodeTransport fake;
    readonly StuckTransport stuck;
    readonly NodeCore core;
    readonly long origin;
    readonly ManualResetEventSlim hang=new(false),entered=new(false);
    readonly CountingPeriod period=new();
    int ended;
    static readonly Rgb Steel=new(0x46,0x82,0xB4),Orange=new(0xFF,0x8A,0x3D);
    const string StuckLine="fans: a USB call was stuck; its handle was closed",
        EndLine="the front fans' USB call is stuck; ending the lighting helper so other programs get the Corsair lock back";
    static string Plane(int plane,string value)=>$"32 00 00 30 0{plane} "+string.Join(" ",Enumerable.Repeat(value,48));
    static readonly string[] TakeFrames=["02","37 00","34 00","38 00 01","35 00 00 30 01 02 01 00 00 46 82 B4 FF 8A 3D","33 FF",
        "38 00 02",Plane(0,"46"),Plane(1,"82"),Plane(2,"B4"),"33 FF"];

    public NodeWorkerTests()
    {
        log=new HostLog(Path.Combine(dir,"logs"));
        time.AutoAdvanceAmount=TimeSpan.FromMilliseconds(1);               // each read of the core's clock moves it 1 ms, so its 10 ms gaps pass
        corsairLock=new(time);
        fake=new(time,corsairLock);
        stuck=new(fake);
        core=new(stuck,corsairLock,time,log);
        origin=time.GetTimestamp();
    }

    public void Dispose()
    {
        hang.Set();
        stuck.Release();
        core.Abort();
        log.Dispose();
        try{Directory.Delete(dir,true);}catch{}
    }

    // The static scene of NodeCoreTests: Follow the desk on Static, #4682B4, lit, stored Color Shift #4682B4 and #FF8A3D.
    FanScene Scene(string effect=FanEffectCatalogue.Follow)=>new(effect,FanEffectCatalogue.Filled(effect,null),EffectKind.Static,null,[Steel,Orange],Steel,
        [null,null,null],null,null,100,false,new FanStore(FanStoreKind.ColorShift,Steel,Orange),FanMap.Default,origin);

    NodeWorker Worker()=>new(core,log,()=>Interlocked.Increment(ref ended),NodeWorker.WatchEvery,period);
    static async Task Stop(NodeWorker worker)=>await Task.Run(worker.Dispose).WaitAsync(Waits.RealTimeCap);
    void Settled(){Assert.False(corsairLock.Held);Assert.Equal(corsairLock.Enters,corsairLock.Exits);}
    List<string> Commands()=>fake.Commands.Select(c=>string.Join(" ",c.Select(x=>x.ToString("X2")))).ToList();
    string[] Lines(){var p=Path.Combine(dir,"logs","devices.log");return File.Exists(p)?File.ReadAllLines(p).Select(l=>l[(l.IndexOf(' ')+1)..]).ToArray():[];}
    int LogCount(string line)=>Lines().Count(l=>l==line);

    [Fact]
    public void The_shell_uses_the_hubs_watch_limits_and_its_own_end_line()
    {
        Assert.Equal(EndLine,NodeWorker.EndText);
        Assert.Equal(TimeSpan.FromMilliseconds(250),NodeWorker.WatchEvery);
        Assert.Equal(TimeSpan.FromMilliseconds(1500),NodeWorker.StuckAfter);
        Assert.Equal(TimeSpan.FromSeconds(3),NodeWorker.EndAfter);
    }

    // A read held inside a picture unit by a call that closing the handle does not end (the stuck port ignores Dispose until released). The looks
    // are the test's (Tick, through the internal constructor; the timer never fires), on the real clock: the first that sees the unit at 1.5 s or
    // more aborts it, once; the first at 4.5 s or more logs the end line and ends the helper, once. Released, the unit ends as a failure.
    [Fact]
    public async Task The_watch_closes_at_1_5_s_and_ends_3_s_later_for_the_fans()
    {
        core.Post(Scene(FanEffectCatalogue.Scanner));core.Allow(null);
        var worker=new NodeWorker(core,log,()=>Interlocked.Increment(ref ended),Timeout.InfiniteTimeSpan,period);
        try
        {
            await Waits.Until(()=>core.Snapshot.State=="driving");
            fake.HangRead=hang;fake.ReadEntered=entered;
            Assert.True(entered.Wait(Waits.RealTimeCap));                    // the next picture's unit, held at its drain read
            Assert.NotEqual(0L,core.BusySince);
            await Waits.Until(()=>{worker.Tick();return stuck.Disposes>0;});
            Assert.Equal(1,LogCount(StuckLine));
            Assert.Equal(0,Volatile.Read(ref ended));
            await Waits.Until(()=>{worker.Tick();return Volatile.Read(ref ended)>0;});
            for(int k=0;k<4;k++) worker.Tick();                              // later looks at the same unit do nothing more
            var lines=Lines();
            Assert.Equal(1,lines.Count(l=>l==StuckLine));
            Assert.Equal(1,lines.Count(l=>l==EndLine));
            Assert.True(Array.IndexOf(lines,StuckLine)<Array.IndexOf(lines,EndLine));
            Assert.Equal(1,stuck.Disposes);
            hang.Set();stuck.Release();
            await Waits.Until(()=>core.Snapshot.State=="letGo");
        }
        finally{hang.Set();stuck.Release();await Stop(worker);}
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.Equal(1,Volatile.Read(ref ended));
        Assert.Equal(1,LogCount(EndLine));
        Settled();
    }

    // Allowed with a scene: the take's frames are written by the worker's thread; after Dispose nothing steps the core any more.
    [Fact]
    public async Task The_shell_steps_the_core_and_stops()
    {
        core.Post(Scene());core.Allow(null);
        var worker=Worker();
        try{await Waits.Until(()=>fake.Commands.Count>=11&&core.Snapshot.State=="driving");}
        finally{await Stop(worker);}
        Assert.False(worker.Alive);
        int after=fake.Writes.Count;
        core.Post(Scene(FanEffectCatalogue.Scanner));                        // nobody steps the core any more
        Assert.Equal(TakeFrames,Commands().Take(11));                       // then keep-alives of the same picture, 2 s apart on the core's clock
        Assert.Equal(after,fake.Writes.Count);
        Assert.Equal(0,Volatile.Read(ref ended));
        Settled();
    }

    // The take gets no reply, so the core lets go for silence and asks to wait 30 s, longer than RealTimeCap (the premise is read from Step's answer
    // before the worker starts). Resume's nudge ends that wait: the retake's frames are written within RealTimeCap.
    [Fact]
    public async Task A_nudge_ends_the_wait()
    {
        fake.Silent=true;
        core.Post(Scene());core.Allow(null);
        var asked=core.Step();
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.True(asked>Waits.RealTimeCap,$"the core asked to wait {asked}");   // else the timed wake passes this test too
        Assert.Equal(1,fake.Opens);
        var worker=Worker();
        try
        {
            fake.Silent=false;
            core.Resume();
            await Waits.Until(()=>fake.Pictures.Count>=1&&core.Snapshot.State=="driving");
        }
        finally{await Stop(worker);}
        Assert.Equal(2,fake.Opens);
        Assert.Equal(["02","02"],Commands().Where(c=>c=="02"));
        Assert.Equal(0,Volatile.Read(ref ended));
        Settled();
    }

    // timeBeginPeriod(1) is held while the snapshot is driving: begun once at the take, ended at the let-go, one end per begin.
    [Fact]
    public async Task The_timer_period_follows_driving()
    {
        core.Post(Scene());core.Allow(null);
        var worker=Worker();
        try
        {
            await Waits.Until(()=>core.Snapshot.State=="driving"&&period.Begins==1);
            Assert.Equal(0,period.Ends);
            core.Allow("icue");
            await Waits.Until(()=>core.Snapshot.State=="letGo"&&period.Ends==1);
            Assert.Equal(1,period.Begins);
        }
        finally{await Stop(worker);}
        Assert.Equal(1,period.Begins);
        Assert.Equal(1,period.Ends);
        Assert.Equal(0,period.Unbalanced);
        Settled();
    }

    // Stopped while driving: Dispose ends the period the loop began.
    [Fact]
    public async Task Dispose_ends_the_timer_period_while_driving()
    {
        core.Post(Scene());core.Allow(null);
        var worker=Worker();
        try{await Waits.Until(()=>core.Snapshot.State=="driving"&&period.Begins==1);}
        finally{await Stop(worker);}
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(1,period.Begins);
        Assert.Equal(1,period.Ends);
        Assert.Equal(0,period.Unbalanced);
        Settled();
    }

    // Deferred minor (final review): a timer period that cannot be begun neither ends the worker's thread nor leaves anything unbalanced; it is
    // tried again after the next step, logged once, and the stop ends it once.
    [Fact]
    public async Task A_timer_period_that_cannot_be_begun_does_not_end_the_worker()
    {
        period.ThrowBegins=1;
        core.Post(Scene());core.Allow(null);
        var worker=Worker();
        try
        {
            await Waits.Until(()=>core.Snapshot.State=="driving"&&LogCount("fans: the timer period could not be changed (InvalidOperationException)")==1);
            await Waits.Until(()=>period.Begins==1);                         // tried again after the next step
            Assert.True(worker.Alive);
            Assert.Equal(0,period.Ends);
        }
        finally{await Stop(worker);}
        Assert.Equal(1,period.Ends);
        Assert.Equal(0,period.Unbalanced);
        Assert.Equal(1,LogCount("fans: the timer period could not be changed (InvalidOperationException)"));
        Settled();
    }

    // Outside review (Gemini) #5: a worker stopped while the fans are held leaves no port open and no let-go waiting.
    [Fact]
    public async Task Dispose_closes_the_port_and_completes_a_let_go()
    {
        core.Post(Scene());core.Allow(null);
        var worker=Worker();
        try{await Waits.Until(()=>core.Snapshot.State=="driving");}
        finally{await Stop(worker);}
        Assert.Equal(1,fake.Opens);
        Assert.Equal(1,stuck.Disposes);                                       // the worker's port was closed
        Assert.True(core.LetGoAsync(TimeSpan.Zero).IsCompleted);
        Settled();
    }

    // Counts begins and ends; Unbalanced counts an End with no Begin open or a Begin while one is open.
    sealed class CountingPeriod:ITimerPeriod
    {
        int begins,ends,open,unbalanced;
        public int Begins=>Volatile.Read(ref begins);
        public int Ends=>Volatile.Read(ref ends);
        public int Unbalanced=>Volatile.Read(ref unbalanced);
        // Deferred minor (final review): the next ThrowBegins Begins throw before anything is begun (as a P/Invoke that cannot load winmm would).
        public int ThrowBegins;
        public void Begin()
        {
            if(Interlocked.Decrement(ref ThrowBegins)>=0) throw new InvalidOperationException("no timer period");
            Interlocked.Increment(ref begins);if(Interlocked.Increment(ref open)!=1) Interlocked.Increment(ref unbalanced);
        }
        public void End(){Interlocked.Increment(ref ends);if(Interlocked.Decrement(ref open)!=0) Interlocked.Increment(ref unbalanced);}
    }

    // A port whose Dispose does not end a call under way (a driver call that never returns): Dispose is counted and the inner port is disposed only
    // at Release, which a test that hangs a read must call in its cleanup.
    sealed class StuckTransport(FakeNodeTransport inner):INodeTransport
    {
        readonly object sync=new();
        readonly List<INodePort> held=new();
        bool released;
        int disposes;
        public int Disposes=>Volatile.Read(ref disposes);
        public int Count()=>inner.Count();
        public INodePort Open()=>new Port(this,inner.Open());
        public void Release()
        {
            INodePort[] list;
            lock(sync){released=true;list=held.ToArray();held.Clear();}
            foreach(var p in list) p.Dispose();
        }

        sealed class Port(StuckTransport t,INodePort p):INodePort
        {
            int disposed;
            public void Write(NodeFrame frame)=>p.Write(frame);
            public byte[]? Read(int limitMs)=>p.Read(limitMs);
            public void Dispose()
            {
                if(Interlocked.Exchange(ref disposed,1)!=0) return;
                Interlocked.Increment(ref t.disposes);
                bool now;
                lock(t.sync){now=t.released;if(!now) t.held.Add(p);}
                if(now) p.Dispose();
            }
        }
    }
}
