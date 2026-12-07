using DeadWare.Core;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 6 (ruling P13, design 5.4 and 12.2): the hub's core and the front fans' core side by side on the one Corsair lock, without threads. Both
// run over one FakeHubLock on one fake clock and are stepped alternately on the test thread, each when its last Step's answer falls due (the hub
// first on a tie), as their two worker threads would step them. Steps never overlap, so every Enter succeeds; contention is judged from the lock's
// ledger of holds, whose fans' holds are the ones made during a fans' step: a waiter that arrives at any instant of a fans' hold waits at most its
// remaining time, plus the next hold when that one begins less than 10 ms after it, and that is at most 150 ms, below the hub's 250 ms.
public sealed class HubAndFansBesideEachOtherTests:IDisposable
{
    readonly string dir=Path.Combine(Path.GetTempPath(),"deadware-besides-"+Guid.NewGuid().ToString("N"));
    readonly HostLog log;
    readonly FakeTimeProvider time=new();
    readonly FakeHubLock corsairLock;
    readonly FakeHubTransport hubFake;
    readonly FakeNodeTransport fansFake;
    readonly HubCore hub;
    readonly NodeCore fans;
    readonly DateTimeOffset start;
    readonly long origin;
    readonly HashSet<int> fansHolds=new();                                   // indexes into the ledger
    double hubDue,fansDue;                                                   // ms after the start
    static readonly Rgb Steel=new(0x46,0x82,0xB4),Orange=new(0xFF,0x8A,0x3D);
    const string HubHardware="01 03 00 01";
    static readonly string[] FivePackets=["37 00","34 00","38 00 01","35 00 00 30 01 02 01 00 00 46 82 B4 FF 8A 3D","33 FF"];

    public HubAndFansBesideEachOtherTests()
    {
        log=new HostLog(Path.Combine(dir,"logs"));
        corsairLock=new(time);
        hubFake=new(time,corsairLock);
        fansFake=new(time,corsairLock);
        hub=new(hubFake,corsairLock,time,log);
        fans=new(fansFake,corsairLock,time,log);
        start=time.GetUtcNow();
        origin=time.GetTimestamp();
    }

    public void Dispose()
    {
        hub.Abort();fans.Abort();
        log.Dispose();
        try{Directory.Delete(dir,true);}catch{}
    }

    FanScene Scanner()=>new(FanEffectCatalogue.Scanner,FanEffectCatalogue.Filled(FanEffectCatalogue.Scanner,null),EffectKind.Static,null,[Steel,Orange],Steel,
        [null,null,null],null,null,100,false,new FanStore(FanStoreKind.ColorShift,Steel,Orange),FanMap.Default,origin);

    double NowMs()=>(time.GetUtcNow()-start).TotalMilliseconds;
    void To(double ms)
    {
        var d=start+TimeSpan.FromTicks((long)Math.Round(ms*TimeSpan.TicksPerMillisecond))-time.GetUtcNow();
        if(d>TimeSpan.Zero) time.Advance(d);
    }
    static string Hex(byte[] b)=>string.Join(" ",b.Select(x=>x.ToString("X2")));
    int HubHardwareWrites()=>hubFake.Commands.Count(c=>Hex(c)==HubHardware);
    List<string> FansCommands()=>fansFake.Commands.Select(Hex).ToList();
    void Settled(){Assert.False(corsairLock.Held);Assert.Equal(corsairLock.Enters,corsairLock.Exits);}

    // A call on a core nudges its worker: both are due now.
    void Nudged(){hubDue=fansDue=NowMs();}

    // One step of whichever core is due first; the holds a fans' step adds are the fans'.
    void StepNext()
    {
        bool hubNext=hubDue<=fansDue;
        To(hubNext?hubDue:fansDue);
        if(hubNext){var w=hub.Step();hubDue=NowMs()+w.TotalMilliseconds;return;}
        int before=corsairLock.Holds.Count;
        var wait=fans.Step();
        fansDue=NowMs()+wait.TotalMilliseconds;
        for(int k=before;k<corsairLock.Holds.Count;k++) fansHolds.Add(k);
    }

    void RunTo(double ms){while(Math.Min(hubDue,fansDue)<=ms) StepNext();}

    void RunUntil(Func<bool> done,int steps=1000)
    {
        for(int k=0;k<steps&&!done();k++) StepNext();
        Assert.True(done());
    }

    [Fact]
    public void The_hub_always_gets_its_turn_beside_the_fans()
    {
        // Both taken at 0; the fans drive at 19 ms a reply.
        fansFake.Latency=TimeSpan.FromMilliseconds(19);
        fans.Post(Scanner());
        hub.Allow(null);fans.Allow(null);Nudged();
        RunTo(3000);
        Assert.Equal("driving",hub.Snapshot.State);
        Assert.Equal("driving",fans.Snapshot.State);
        Assert.Equal(0,HubHardwareWrites());

        // A failing run: at 50 ms a reply each picture is abandoned at its second reply, three in a row, and the fans let go for silence; the retry
        // 30 s later, back at 19 ms, takes them again (silence owes no declaration).
        fansFake.Latency=TimeSpan.FromMilliseconds(50);
        RunTo(4000);
        Assert.Equal("silent",fans.Snapshot.Reason);
        Assert.Contains(fansHolds,k=>Duration(k)>100);                      // the failing run's holds are in the ledger
        fansFake.Latency=TimeSpan.FromMilliseconds(19);
        RunTo(40000);
        Assert.Equal("driving",fans.Snapshot.State);
        Assert.Equal("driving",hub.Snapshot.State);

        // A conflict (iCUE starts): both forbidden in the same round. The hub goes back to its own mode; the fans close without a hand-back.
        int fansWrites=fansFake.Writes.Count;
        hub.Allow("icue");fans.Allow("icue");Nudged();
        RunTo(41000);
        Assert.Equal(1,HubHardwareWrites());
        Assert.Equal("letGo",fans.Snapshot.State);
        Assert.Equal(fansWrites,fansFake.Writes.Count);

        // Allowed again: the hub takes at once, the fans after the minute since their last store (another program had the box).
        hub.Allow(null);fans.Allow(null);Nudged();
        RunTo(70000);
        Assert.Equal("driving",hub.Snapshot.State);
        Assert.Equal("driving",fans.Snapshot.State);
        Assert.Equal(2,fansFake.Stores.Count);

        // The stop: the hub's let-go, then the fans' within the 1.5 s left; the hub writes its own mode and the fans' five packets follow.
        fansWrites=fansFake.Writes.Count;
        var hubDone=hub.LetGoAsync();
        var fansDone=fans.LetGoAsync(TimeSpan.FromSeconds(1.5));
        Nudged();
        RunUntil(()=>hubDone.IsCompleted&&fansDone.IsCompleted);
        Assert.Equal(2,HubHardwareWrites());
        Assert.Equal(FivePackets,FansCommands().Skip(fansWrites));
        Assert.Equal("full",fans.Snapshot.Sent);

        // The ledger: every fans' hold leaves a waiter at most 150 ms behind it.
        var holds=Holds();
        Assert.True(fansHolds.Count>=100,$"{fansHolds.Count} fans' holds");
        Assert.Contains(Enumerable.Range(0,holds.Count),k=>!fansHolds.Contains(k));   // the hub's holds are in it too
        foreach(var k in fansHolds)
        {
            var wait=holds[k].Exit-holds[k].Enter;
            if(k+1<holds.Count&&holds[k+1].Enter-holds[k].Exit<10-1e-6) wait+=holds[k+1].Exit-holds[k].Exit;
            Assert.True(wait<=150+1e-6,$"a waiter behind the fans' hold at {holds[k].Enter} ms waits {wait} ms");
        }
        Settled();
    }

    List<(double Enter,double Exit)> Holds()=>corsairLock.Holds.Select(h=>((h.Enter-start).TotalMilliseconds,(h.Exit-start).TotalMilliseconds)).ToList();
    double Duration(int k){var h=Holds()[k];return h.Exit-h.Enter;}
}
