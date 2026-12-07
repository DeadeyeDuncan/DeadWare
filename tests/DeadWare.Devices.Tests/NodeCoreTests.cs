using DeadWare.Core;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 6: the node core over the fakes of Task 6, stepped by each test itself on fake time. Every test ends with Settled(): the fake lock is
// not held and every Enter had its Exit; reading Held also fails the test for any check the fakes keep (a write or read outside the lock or from
// another thread, a frame off the list) that the core's own catch swallowed. "The static scene" is Follow the desk on Static, shared colour
// #4682B4, lit, choice desk, Wave colours #4682B4 and #FF8A3D, no tuning, page 100, origin the fake's timestamp at the start.
public sealed class NodeCoreTests:IDisposable
{
    readonly string dir=Path.Combine(Path.GetTempPath(),"deadware-nodecore-"+Guid.NewGuid().ToString("N"));
    readonly HostLog log;
    readonly FakeTimeProvider time=new();
    readonly FakeHubLock corsairLock;
    readonly FakeNodeTransport fake;
    readonly NodeCore core;
    readonly DateTimeOffset start;
    readonly long origin;
    readonly ManualResetEventSlim hang=new(false),entered=new(false);
    static readonly Rgb Steel=new(0x46,0x82,0xB4),Orange=new(0xFF,0x8A,0x3D);
    const string Scanner=FanEffectCatalogue.Scanner;

    public NodeCoreTests()
    {
        log=new HostLog(Path.Combine(dir,"logs"));
        corsairLock=new(time);
        fake=new(time,corsairLock);
        core=new(fake,corsairLock,time,log);
        start=time.GetUtcNow();
        origin=time.GetTimestamp();
    }

    public void Dispose()
    {
        hang.Set();
        core.Abort();
        log.Dispose();
        try{Directory.Delete(dir,true);}catch{}
    }

    FanScene Scene(string effect=FanEffectCatalogue.Follow,bool dark=false)=>new(effect,FanEffectCatalogue.Filled(effect,null),EffectKind.Static,null,[Steel,Orange],Steel,
        [null,null,null],null,null,100,dark,dark?FanStore.Black:new FanStore(FanStoreKind.ColorShift,Steel,Orange),FanMap.Default,origin);

    void Settled(){Assert.False(corsairLock.Held);Assert.Equal(corsairLock.Enters,corsairLock.Exits);}
    double NowMs()=>(time.GetUtcNow()-start).TotalMilliseconds;
    // Moves the fake clock to ms after the test's start (never back).
    void To(double ms)
    {
        var d=start+TimeSpan.FromTicks((long)Math.Round(ms*TimeSpan.TicksPerMillisecond))-time.GetUtcNow();
        if(d>TimeSpan.Zero) time.Advance(d);
    }
    TimeSpan At(double ms){To(ms);return core.Step();}
    // Steps whenever the core asks, up to ms after the start.
    static void RunTo(NodeCore c,FakeTimeProvider t,Func<double> now,double ms)
    {
        var w=c.Step();
        while(now()+w.TotalMilliseconds<=ms+1e-6){t.Advance(w);w=c.Step();}
    }
    void RunTo(double ms)=>RunTo(core,time,NowMs,ms);
    // Allows, posts and steps until the first picture is sent; returns that moment.
    static double Take(NodeCore c,FakeTimeProvider t,Func<double> now,FanScene s)
    {
        c.Post(s);c.Allow(null);
        for(int k=0;k<10;k++)
        {
            var at=now();
            var w=c.Step();
            if(c.Snapshot.State=="driving") return at;
            t.Advance(w);
        }
        Assert.Equal("driving",c.Snapshot.State);
        return 0;
    }
    double Take(FanScene? s=null)=>Take(core,time,NowMs,s??Scene());
    static string Hex(byte[] b)=>string.Join(" ",b.Select(x=>x.ToString("X2")));
    List<string> Commands()=>fake.Commands.Select(Hex).ToList();
    static string Plane(int plane,string value)=>$"32 00 00 30 0{plane} "+string.Join(" ",Enumerable.Repeat(value,48));
    // The log's lines without their time prefix.
    string[] Lines(){var p=Path.Combine(dir,"logs","devices.log");return File.Exists(p)?File.ReadAllLines(p).Select(l=>l[(l.IndexOf(' ')+1)..]).ToArray():[];}
    int LogCount(string line)=>Lines().Count(l=>l==line);
    List<(double Enter,double Exit)> Holds(FakeHubLock l)=>l.Holds.Select(h=>((h.Enter-start).TotalMilliseconds,(h.Exit-start).TotalMilliseconds)).ToList();
    List<(double Enter,double Exit)> Holds()=>Holds(corsairLock);
    static bool All(Rgb[] picture,Rgb c)=>picture.Length==48&&picture.All(x=>x==c);

    [Fact]
    public void A_core_nobody_allowed_never_opens_the_box()
    {
        core.Post(Scene());
        for(int k=1;k<=12;k++) At(5000*k);
        Assert.Equal(0,fake.Opens);
        Assert.Empty(fake.Writes);
        Assert.Equal("off",core.Snapshot.State);
        Settled();
    }

    [Fact]
    public void A_core_with_no_scene_never_opens_the_box()
    {
        core.Allow(null);
        for(int k=1;k<=12;k++) At(5000*k);
        Assert.Equal(0,fake.Opens);
        Assert.Empty(fake.Writes);
        Settled();
    }

    [Fact]
    public void The_take_sends_firmware_declaration_then_the_first_picture()
    {
        Take();
        Assert.Equal(new[]{"02","37 00","34 00","38 00 01","35 00 00 30 01 02 01 00 00 46 82 B4 FF 8A 3D","33 FF",
            "38 00 02",Plane(0,"46"),Plane(1,"82"),Plane(2,"B4"),"33 FF"},Commands());
        Assert.Equal(3,corsairLock.Enters);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.True(All(Assert.Single(fake.Pictures),Steel));
        Settled();
    }

    [Fact]
    public void The_take_logs_its_trace()
    {
        Take();
        Assert.Equal(new[]{"fans: take started (no picture sent yet in this run)","fans: firmware 0.10.4",
            "fans: light count declared (the first take since DeadWare started; stored Color Shift, 2 colours)","fans: first picture sent"},Lines());
        Settled();
    }

    [Fact]
    public void A_moving_scene_sends_25_pictures_a_second_on_the_grid()
    {
        var first=Take(Scene(Scanner));
        RunTo(first+999);
        Assert.Equal(25,fake.Pictures.Count);
        Assert.Equal(Enumerable.Range(0,25).Select(k=>40*k),Holds().Skip(2).Select(h=>(int)Math.Round(h.Enter-first)));
        Settled();
    }

    [Fact]
    public void A_late_worker_skips_to_now()
    {
        var first=Take(Scene(Scanner));
        Assert.Equal(TimeSpan.FromMilliseconds(40),At(first+130));            // one picture, the next due 40 ms after it
        Assert.Equal(2,fake.Pictures.Count);
        At(first+169);
        Assert.Equal(2,fake.Pictures.Count);
        At(first+170);
        Assert.Equal(3,fake.Pictures.Count);
        Assert.Equal(new[]{0,130,170},Holds().Skip(2).Select(h=>(int)Math.Round(h.Enter-first)));
        Settled();
    }

    [Fact]
    public void An_unchanged_picture_is_sent_once_and_again_at_2_s()
    {
        var first=Take();
        RunTo(first+1999);
        Assert.Single(fake.Pictures);
        RunTo(first+2000);
        Assert.Equal(2,fake.Pictures.Count);
        Assert.Equal(2000,(int)Math.Round(Holds()[^1].Enter-first));
        Settled();
    }

    [Fact]
    public void Dark_sends_black_and_keeps_hold()
    {
        var first=Take();
        core.Post(Scene(dark:true));
        RunTo(first+40);
        Assert.Equal(2,fake.Pictures.Count);
        Assert.True(All(fake.Pictures[^1],Rgb.Black));
        Assert.Equal("driving",core.Snapshot.State);
        RunTo(first+2039);
        Assert.Equal(2,fake.Pictures.Count);
        RunTo(first+2040);                                                   // black again 2 s on
        Assert.Equal(3,fake.Pictures.Count);
        Assert.True(All(fake.Pictures[^1],Rgb.Black));
        core.Post(Scene());
        RunTo(first+2080);
        Assert.Equal(4,fake.Pictures.Count);
        Assert.True(All(fake.Pictures[^1],Steel));
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    [Fact]
    public void A_busy_lock_skips_a_picture_and_is_logged_once()
    {
        var first=Take(Scene(Scanner));
        RunTo(first+400);
        int writes=fake.Writes.Count;
        corsairLock.Busy=true;
        RunTo(first+699);                                                    // the pictures due at 440 to 680 ms find it busy
        Assert.Equal(writes,fake.Writes.Count);
        Assert.Equal("driving",core.Snapshot.State);
        corsairLock.Busy=false;
        RunTo(first+720);
        Assert.True(fake.Writes.Count>writes);
        Assert.Equal(1,LogCount("fans: Corsair lock busy"));
        Assert.Equal(1,LogCount("fans: Corsair lock free again (busy for 0.3 s)"));
        Settled();
    }

    [Fact]
    public void A_unit_stops_at_its_first_missing_reply_and_the_next_starts_with_a_drain()
    {
        var first=Take();
        core.Post(Scene(dark:true));
        RunTo(first+40);                                                     // black sent at 40 ms
        fake.SilentAt=0x32;
        core.Post(Scene());
        int before=fake.Writes.Count;
        RunTo(first+80);                                                     // the lit picture at 80 ms: plane red is not answered
        var unit=Commands().Skip(before).ToList();
        Assert.Equal(new[]{"38 00 02",Plane(0,"46")},unit);
        Assert.Equal(1,LogCount("fans: plane red: no reply"));
        fake.SilentAt=null;
        core.Post(Scene(dark:true));                                         // the next picture equals the last one sent, 40 ms after it
        int reads=fake.Limits.Count,pictures=fake.Pictures.Count;
        RunTo(first+300);
        var h=Holds();
        Assert.Equal(130,(int)Math.Round(h[4].Exit-first));
        Assert.Equal(230,(int)Math.Round(h[5].Enter-first));                // 100 ms after the failed unit
        Assert.Equal(1,fake.Limits[reads]);                                  // it begins with a drain
        Assert.Equal(pictures+1,fake.Pictures.Count);                        // and is sent although unchanged
        Assert.True(All(fake.Pictures[^1],Rgb.Black));
        Settled();
    }

    [Fact]
    public void A_status_not_in_the_table_ends_the_unit()
    {
        var first=Take(Scene(Scanner));
        RunTo(first+400);
        fake.Status[0x33]=0x01;
        RunTo(first+440);
        fake.Status.Remove(0x33);
        Assert.Equal("33 FF",Commands()[^1]);
        Assert.Equal(1,LogCount("fans: commit: status 01"));
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    [Theory]
    [InlineData(0x02)][InlineData(0x32)][InlineData(0x33)][InlineData(0x34)][InlineData(0x35)][InlineData(0x37)][InlineData(0x38)]
    public void Accepted_is_00_for_every_command(byte command)
    {
        Assert.True(NodeCore.Accepted(command,0x00));
        Assert.False(NodeCore.Accepted(command,0x01));
    }

    // Recheck, a forbid and an allow every 5 s: none of them shortens the retry.
    void Noise(double ms){core.Allow("deadlight");core.Recheck();At(ms);core.Allow(null);core.Step();}

    [Fact]
    public void Three_failed_pictures_let_go_and_retry_at_30_s_then_60_s()
    {
        var first=Take(Scene(Scanner));
        fake.Silent=true;
        RunTo(first+1000);
        Assert.Equal(1,fake.Closes);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.Equal(1,LogCount("fans: let go (the fans' box stopped answering)"));
        Assert.Equal(1,LogCount("fans: software: no reply"));               // the first of the run only
        var letGo=Holds()[^1].Exit;
        Assert.Equal(390,(int)Math.Round(letGo-first));                     // failures at 40, 190 and 340 ms, each 50 ms long
        for(int k=1;k<6;k++) Noise(letGo+5000*k);
        Assert.Equal(1,fake.Opens);
        Noise(letGo+30000);
        Assert.Equal(2,fake.Opens);                                          // the retry at 30 s; still silent: the next is 60 s on
        Assert.Equal(1,LogCount("fans: firmware: no reply"));
        for(int k=7;k<=18;k++) Noise(letGo+5000*k);
        Assert.Equal(2,fake.Opens);
        fake.Silent=false;
        At(letGo+90049);
        Assert.Equal(2,fake.Opens);
        At(letGo+90050);                                                     // 60 s after the failed retake's let-go at 30.05 s
        Assert.Equal(3,fake.Opens);
        RunTo(letGo+90150);
        Assert.Equal("driving",core.Snapshot.State);
        fake.Silent=true;
        RunTo(letGo+91000);
        Assert.Equal("silent",core.Snapshot.Reason);
        var again=Holds()[^1].Exit;
        for(int k=1;k<6;k++) Noise(again+5000*k);
        Assert.Equal(3,fake.Opens);
        Noise(again+30000);                                                  // after a good take the retry is 30 s again
        Assert.Equal(4,fake.Opens);
        Assert.Equal(1,fake.CountWrites(0x38,0x00,0x01));                    // no 38 00 01 after the first take's own (ruling P15)
        Settled();
    }

    // As the hub's (ruling R21): each try counts the boxes, opens one and waits for the lock; a busy spell is not a new take.
    [Fact]
    public void A_take_that_finds_the_lock_busy_tries_again_no_sooner_than_1_s()
    {
        corsairLock.Busy=true;
        core.Post(Scene());core.Allow(null);
        Assert.Equal(TimeSpan.FromSeconds(1),At(0));
        Assert.False(core.Snapshot.PortOpen);                                // closed again after the busy try
        At(250);At(999);
        Assert.Equal(1,fake.Opens);
        Assert.Equal(1,fake.Closes);
        Assert.Empty(fake.Writes);
        At(1000);
        Assert.Equal(2,fake.Opens);
        Assert.Equal(1,LogCount("fans: take started (no picture sent yet in this run)"));
        corsairLock.Busy=false;
        RunTo(2100);
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    // Fix round 1, minor 1: a forbid and an allow in between do not shorten the 1 s.
    [Fact]
    public void A_forbid_between_busy_takes_does_not_shorten_the_1_s()
    {
        corsairLock.Busy=true;
        core.Post(Scene());core.Allow(null);
        At(0);
        core.Allow("deadlight");At(300);
        core.Allow(null);At(500);
        Assert.Equal(1,fake.Opens);
        At(999);
        Assert.Equal(1,fake.Opens);
        At(1000);
        Assert.Equal(2,fake.Opens);
        Settled();
    }

    [Fact]
    public void A_port_error_that_says_gone_lets_go_as_not_found()
    {
        var first=Take(Scene(Scanner));
        fake.Gone=true;
        RunTo(first+100);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("noBox",core.Snapshot.Reason);
        Assert.Equal(1,fake.Closes);
        RunTo(first+600000);
        Assert.Equal(1,fake.Opens);                                          // no open before the Recheck
        core.Recheck();
        RunTo(NowMs()+100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(2,fake.Opens);
        Settled();
    }

    [Fact]
    public void No_box_and_two_boxes_wait_for_a_recheck()
    {
        fake.Boxes=0;
        core.Post(Scene());core.Allow(null);
        RunTo(600000);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("noBox",core.Snapshot.Reason);
        Assert.Equal(0,fake.Opens);
        Assert.Equal(1,LogCount("fans: take started (no picture sent yet in this run)"));   // held, not tried again
        Assert.Equal(1,LogCount("fans: let go (the fans' box was not found)"));
        Assert.Equal(0,LogCount("fans: box disappeared"));
        fake.Boxes=1;
        core.Recheck();
        RunTo(NowMs()+100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(1,LogCount("fans: box appeared"));
        fake.Boxes=2;
        core.Quiet();core.Step();
        To(NowMs()+61000);                                                   // Task 8 (ruling 5, P16): a wake inside the minute waits for it; this test's wake comes after it
        core.Resume();
        RunTo(NowMs()+100);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("twoBoxes",core.Snapshot.Reason);
        core.Recheck();
        RunTo(NowMs()+100);
        Assert.Equal("twoBoxes",core.Snapshot.Reason);
        Assert.Equal(1,LogCount("fans: more than one box listed"));
        Assert.Equal(1,fake.Opens);
        Settled();
    }

    [Fact]
    public void A_lock_that_cannot_be_made_is_never_retried()
    {
        corsairLock.Problem="the lock could not be made";
        core.Post(Scene());core.Allow(null);
        RunTo(600000);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("noLock",core.Snapshot.Reason);
        Assert.Equal(0,fake.Opens);
        Assert.Empty(fake.Writes);
        Assert.Equal(1,LogCount("fans: take started (no picture sent yet in this run)"));   // never tried again in this run
        Assert.Equal(1,LogCount("fans: let go (DeadWare can't use the lock Corsair programs share: the lock could not be made)"));
        Settled();
    }

    [Fact]
    public void No_unit_keeps_the_lock_past_150_ms_when_every_reply_is_at_its_limit()
    {
        var first=Take(Scene(Scanner));
        int before=Holds().Count;
        fake.Latency=TimeSpan.FromMilliseconds(50);
        RunTo(first+10000);
        var pictures=Holds().Skip(before).ToList();
        Assert.Equal(3,pictures.Count);                                      // three in a row, then let go
        Assert.All(pictures,h=>Assert.Equal(101,(int)Math.Round(h.Exit-h.Enter)));   // a 1 ms drain, then abandoned at the second reply (101 ms)
        Assert.True(corsairLock.LongestHeld<=TimeSpan.FromMilliseconds(150));
        Assert.Equal(1,LogCount("fans: plane red: too slow"));
        // A take with a declaration under the same latency.
        var other=new Rig(time);
        other.Fake.Latency=TimeSpan.FromMilliseconds(50);
        other.Core.Post(Scene());other.Core.Allow(null);
        RunTo(other.Core,time,NowMs,NowMs()+1000);
        Assert.Equal(new[]{51,101},Holds(other.Lock).Select(h=>(int)Math.Round(h.Exit-h.Enter)));
        Assert.True(other.Lock.LongestHeld<=TimeSpan.FromMilliseconds(150));
        Assert.Equal("silent",other.Core.Snapshot.Reason);
        Assert.False(other.Lock.Held);
        Settled();
    }

    [Fact]
    public void After_a_unit_the_lock_is_not_entered_again_within_10_ms()
    {
        var first=Take(Scene(Scanner));
        var take=Holds();
        Assert.True(take[1].Enter-take[0].Exit>=10);
        Assert.True(take[2].Enter-take[1].Exit>=10);
        var w=At(first+40);
        Assert.True(w>=TimeSpan.FromMilliseconds(10));
        int enters=corsairLock.Enters;
        core.Step();
        Assert.Equal(enters,corsairLock.Enters);
        var done=core.LetGoAsync(TimeSpan.FromSeconds(1.5));
        Assert.True(core.Step()<=TimeSpan.FromMilliseconds(10));             // the hand-back waits for the 10 ms
        Assert.Equal(enters,corsairLock.Enters);
        RunTo(first+200);
        Assert.True(done.IsCompleted);
        var h=Holds();
        Assert.Equal(enters+1,h.Count);
        Assert.True(h[^1].Enter-h[^2].Exit>=10);
        Settled();
    }

    // Fix round 1, I1: a hand-back whose first try fails before the store and whose second try stores starts the minute at that store.
    [Fact]
    public void A_hand_back_whose_first_try_fails_before_the_store_counts_the_second_tries_store()
    {
        Take();                                                              // the declaration's store at 10 ms
        fake.SilentAt=0x34;
        core.Allow("off");
        At(70000);                                                           // try 1: 37 00 accepted, 34 00 unanswered (70.05 s)
        fake.SilentAt=null;
        RunTo(70500);                                                        // try 2, 100 ms later, stores
        Assert.Equal(2,fake.Stores.Count);
        Assert.Equal(70150,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Assert.Equal("full",core.Snapshot.Sent);
        core.Allow(null);
        RunTo(70700);
        Assert.Equal("driving",core.Snapshot.State);
        int writes=fake.Writes.Count;
        core.Allow("noLighting");
        At(100000);                                                          // 29.85 s after that store: inside the minute
        Assert.Equal(writes,fake.Writes.Count);
        Assert.Equal(1,LogCount("fans: closed without a hand-back (a store was sent less than a minute ago)"));
        Settled();
    }

    // Fix round 1, I2: a stop that arrives while a let-go runs cuts its budget to the stop's time left.
    [Fact]
    public void A_stop_that_arrives_during_a_let_go_cuts_its_budget()
    {
        Take();
        fake.SilentAt=0x35;
        core.Allow("off");
        At(70000);                                                           // try 1 fails at the store, 50 ms in
        var done=core.LetGoAsync(TimeSpan.FromMilliseconds(450));           // at 70.05 s; a second try at 70.15 s would have 350 ms
        RunTo(71000);
        fake.SilentAt=null;
        Assert.True(done.IsCompleted);
        Assert.Equal(2,fake.CountWrites(0x37,0x00));                         // the declaration's and try 1's, no second try
        Assert.Equal(1,LogCount("fans: hand-back failed at stored (no reply); no time for a second try; closed"));
        Settled();
    }

    // Fix round 1, I3: the short form's unit waits AfterUnit after the last unit, as every other unit does.
    [Fact]
    public void The_short_form_waits_10_ms_after_a_unit()
    {
        var rig=new Rig(time,log,NodeLetGo.Short);
        var first=Take(rig.Core,time,NowMs,Scene(Scanner));
        To(first+40);rig.Core.Step();                                        // a picture unit, its exit at 40 ms
        int enters=rig.Lock.Enters;
        To(first+42);
        rig.Core.Allow("icue");
        rig.Core.Step();
        Assert.Equal(enters,rig.Lock.Enters);                                // not 2 ms after the unit
        RunTo(rig.Core,time,NowMs,first+200);
        var h=Holds(rig.Lock);
        Assert.Equal(enters+1,h.Count);
        Assert.Equal(50,(int)Math.Round(h[^1].Enter-first));
        Assert.Equal(new[]{"38 00 01","33 FF"},rig.Fake.Commands.Select(Hex).TakeLast(2));
        Assert.False(rig.Lock.Held);
        Settled();
    }

    // Fix round 1, minor 2: a busy spell that a let-go cut off is not reported as freed at the next take.
    [Fact]
    public void A_busy_spell_ends_with_the_hold()
    {
        var first=Take(Scene(Scanner));
        corsairLock.Busy=true;
        RunTo(first+200);
        core.Quiet();core.Step();
        corsairLock.Busy=false;
        To(61000);                                                           // Task 8 (ruling 5, P16): a wake inside the minute waits for it; this test's wake comes after it
        core.Resume();
        RunTo(NowMs()+100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(1,LogCount("fans: Corsair lock busy"));
        Assert.DoesNotContain(Lines(),l=>l.StartsWith("fans: Corsair lock free again"));
        Settled();
    }

    // ---- Task 8: the hand-back, the declarations and the one-store-a-minute bound. "Taken" is Take() of the static scene at 0: firmware at 0, the
    // declaration at 10 ms (so the last store is at 10 ms), the first picture at 20 ms.

    const string Five35="35 00 00 30 01 02 01 00 00 46 82 B4 FF 8A 3D",Black35="35 00 00 30 04 01 01";
    // The static scene with the stored effect Core computes for the owner's choice and the desk's Wave colours.
    FanScene Choice(string letGo,bool dark,params string[] colours)
    {
        var s=new LightingSettings();s.Fans.WhenLetGo=letGo;s.Effect.Wave.Colors=colours.ToList();
        return Scene(dark:dark) with{WaveColours=colours.Select(c=>Rgb.TryParse(c,out var p)?p:default).ToList(),Store=FanStores.For(s,null,dark)};
    }
    List<string> After(int writes)=>Commands().Skip(writes).ToList();
    static string[] FivePackets(string store)=>["37 00","34 00","38 00 01",store,"33 FF"];
    int Count35()=>fake.CountWrites(0x35);

    [Fact]
    public void The_hand_back_sends_five_packets_with_the_newest_scenes_effect()
    {
        Take();
        int writes=fake.Writes.Count;
        To(70000);
        core.Post(Choice("desk",false,"#19D3B5","#8A5CFF"));
        core.Allow("noLighting");
        core.Step();
        Assert.Equal(FivePackets("35 00 00 30 01 02 01 00 00 19 D3 B5 8A 5C FF"),After(writes));
        Assert.Equal(1,fake.Closes);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("noLighting",core.Snapshot.Reason);
        Assert.Equal("chosen",core.Snapshot.Holds);
        Assert.Equal("full",core.Snapshot.Sent);
        Assert.False(core.Snapshot.PortOpen);
        Assert.Equal(1,LogCount("fans: handed back (Color Shift, 2 colours); locked 0 ms"));
        Settled();
    }

    [Theory]
    [InlineData("desk","#4682B4","35 00 00 30 04 01 01 00 00 46 82 B4")]
    [InlineData("desk","","35 00 00 30 00 01 01")]
    [InlineData("rainbow","#4682B4,#FF8A3D","35 00 00 30 00 01 01")]
    public void The_stored_effect_follows_the_choice(string letGo,string colours,string store)
    {
        Take();
        int writes=fake.Writes.Count;
        To(70000);
        core.Post(Choice(letGo,false,colours.Split(',',StringSplitOptions.RemoveEmptyEntries)));
        core.Allow("noLighting");
        core.Step();
        Assert.Equal(FivePackets(store),After(writes));
        Settled();
    }

    [Theory]
    [InlineData("desk")]
    [InlineData("rainbow")]
    public void A_dark_hand_back_stores_static_black_whatever_the_choice(string letGo)
    {
        Take();
        int writes=fake.Writes.Count;
        To(70000);
        core.Post(Choice(letGo,true,"#4682B4","#FF8A3D"));
        core.Allow("noLighting");
        core.Step();
        Assert.Equal(FivePackets(Black35),After(writes));
        Assert.Equal("black",core.Snapshot.Holds);
        Assert.Equal(1,LogCount("fans: handed back (Static, black: the lights are off); locked 0 ms"));
        Settled();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failed_packet_waits_drains_and_tries_once_more(bool both)
    {
        Take();
        int writes=fake.Writes.Count;
        fake.SilentAt=0x35;
        core.Allow("noLighting");
        Assert.Equal(TimeSpan.FromMilliseconds(100),At(70000));             // try 1: the store unanswered, 50 ms in; the next try 100 ms on
        if(!both) fake.SilentAt=null;
        int enters=corsairLock.Enters,reads=fake.Limits.Count;
        At(70149);
        Assert.Equal(enters,corsairLock.Enters);
        At(70150);
        Assert.Equal(enters+1,corsairLock.Enters);
        Assert.Equal(70150,(int)Math.Round(Holds()[^1].Enter));
        Assert.Equal(1,fake.Limits[reads]);                                  // the second try begins with a drain
        RunTo(71000);
        fake.SilentAt=null;
        Assert.Equal(2,After(writes).Count(c=>c=="37 00"));                  // never a third
        Assert.Equal(1,fake.Closes);
        if(both)
        {
            Assert.Equal("cut",core.Snapshot.Sent);
            Assert.Equal(1,LogCount("fans: hand-back failed at stored (no reply), twice; closed"));
        }
        else
        {
            Assert.Equal("full",core.Snapshot.Sent);
            Assert.Equal(1,LogCount("fans: handed back (Color Shift, 2 colours) at the second try; locked 50 ms, 0 ms"));
        }
        Settled();
    }

    [Fact]
    public void A_busy_lock_at_both_tries_sends_nothing_and_closes()
    {
        Take();
        int writes=fake.Writes.Count;
        corsairLock.Busy=true;
        core.Allow("noLighting");
        At(70000);
        Assert.Equal(writes,fake.Writes.Count);
        Assert.Equal(1,fake.Closes);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("none",core.Snapshot.Sent);
        Assert.Equal(1,LogCount("fans: closed without a hand-back (the Corsair lock was busy)"));
        corsairLock.Busy=false;
        core.Allow(null);
        RunTo(70100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(1,After(writes).Count(c=>c.StartsWith("35 ")));        // the next take declares
        Assert.Equal(1,LogCount("fans: light count declared (a hand-back did not finish; stored Color Shift, 2 colours)"));
        Settled();
    }

    [Theory]
    [InlineData(600,true)]
    [InlineData(540,false)]
    public void A_second_try_needs_400_ms_too(int left,bool second)
    {
        Take();
        fake.SilentAt=0x35;
        To(70000);
        var done=core.LetGoAsync(TimeSpan.FromMilliseconds(left));
        core.Step();                                                         // try 1 fails 50 ms in; the pause leaves 450 or 390 ms
        fake.SilentAt=null;
        RunTo(71000);
        Assert.True(done.IsCompleted);
        if(second)
        {
            Assert.Equal(3,fake.CountWrites(0x37,0x00));                     // the declaration's, then both tries
            Assert.Equal(1,LogCount("fans: handed back (Color Shift, 2 colours) at the second try; locked 50 ms, 0 ms"));
        }
        else
        {
            Assert.Equal(2,fake.CountWrites(0x37,0x00));
            Assert.Equal(1,LogCount("fans: hand-back failed at stored (no reply); no time for a second try; closed"));
            Assert.Equal("cut",core.Snapshot.Sent);
        }
        Assert.Equal(1,fake.Closes);
        Settled();
    }

    [Theory]
    [InlineData(399,false)]
    [InlineData(400,true)]
    public void A_hand_back_given_less_than_400_ms_sends_nothing(int left,bool sends)
    {
        Take();
        int writes=fake.Writes.Count;
        To(70000);
        var done=core.LetGoAsync(TimeSpan.FromMilliseconds(left));
        core.Step();
        Assert.True(done.IsCompleted);
        Assert.Equal(1,fake.Closes);
        if(sends) Assert.Equal(FivePackets(Five35),After(writes));
        else
        {
            Assert.Equal(writes,fake.Writes.Count);
            Assert.Equal("none",core.Snapshot.Sent);
            Assert.Equal(1,LogCount("fans: closed without a hand-back (no time left)"));
        }
        Settled();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_stop_hands_back_in_full_inside_the_minute(bool dark)
    {
        Take();
        int writes=fake.Writes.Count;
        To(10000);
        if(dark) core.Post(Scene(dark:true));
        var done=core.LetGoAsync(TimeSpan.FromSeconds(1.5));
        core.Step();
        Assert.True(done.IsCompleted);
        Assert.Equal(FivePackets(dark?Black35:Five35),After(writes));
        Assert.Equal("full",core.Snapshot.Sent);
        Settled();
    }

    [Fact]
    public void Switching_off_hands_back_in_full_inside_the_minute()
    {
        Take();
        int writes=fake.Writes.Count;
        core.Allow("off");
        At(10000);
        Assert.Equal(FivePackets(Five35),After(writes));
        Assert.Equal("off",core.Snapshot.Reason);
        Assert.Equal("full",core.Snapshot.Sent);
        Settled();
    }

    [Theory]
    [InlineData("icue",false)][InlineData("service",false)][InlineData("corsairProgram",false)][InlineData("deadlight",false)][InlineData("otherOpenRgb",false)][InlineData("openRgbHasIt",false)]
    [InlineData("icue",true)][InlineData("service",true)][InlineData("corsairProgram",true)][InlineData("deadlight",true)][InlineData("otherOpenRgb",true)][InlineData("openRgbHasIt",true)]
    public void A_let_go_for_another_program_sends_nothing_and_closes(string reason,bool dark)
    {
        Take();
        int writes=fake.Writes.Count;
        To(70000);
        if(dark) core.Post(Scene(dark:true));
        core.Allow(reason);
        core.Step();
        RunTo(72000);
        Assert.Equal(writes,fake.Writes.Count);
        Assert.Equal(1,fake.Closes);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal(reason,core.Snapshot.Reason);
        Assert.Equal("none",core.Snapshot.Sent);
        Assert.Equal("chosen",core.Snapshot.Holds);
        Assert.Equal(1,LogCount("fans: closed without a hand-back (another program is running)"));
        Settled();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_let_go_inside_the_minute_sends_nothing(bool dark)
    {
        Take();
        int writes=fake.Writes.Count;
        To(30000);
        if(dark) core.Post(Scene(dark:true));
        core.Allow("noLighting");
        core.Step();
        Assert.Equal(writes,fake.Writes.Count);
        Assert.Equal(1,fake.Closes);
        Assert.Equal("none",core.Snapshot.Sent);
        Assert.Equal(1,LogCount("fans: closed without a hand-back (a store was sent less than a minute ago)"));
        Settled();
    }

    [Theory]
    [InlineData("icue",false,"None")]
    [InlineData("noLighting",false,"Full")]
    [InlineData("noLighting",true,"None")]
    [InlineData("off",true,"Full")]
    [InlineData("off",false,"Full")]
    [InlineData("waking",false,"None")]
    [InlineData("starting",false,"None")]
    [InlineData("asleep",false,"None")]
    public void The_let_go_table(string reason,bool insideMinute,string sends)
    {
        Assert.Equal(sends,NodeCore.LetGoFor(reason,insideMinute).ToString());
        Assert.Equal("None",NodeCore.ShortForm.ToString());                 // ruling 6 of 2026-12-04: no short form
    }

    [Fact]
    public void The_short_form_row_sends_two_packets_when_turned_on()
    {
        var rig=new Rig(time,log,NodeLetGo.Short);
        Take(rig.Core,time,NowMs,Scene());
        int writes=rig.Fake.Writes.Count;
        To(70000);
        rig.Core.Allow("icue");
        RunTo(rig.Core,time,NowMs,71000);
        Assert.Equal(new[]{"38 00 01","33 FF"},rig.Fake.Commands.Skip(writes).Select(Hex));
        Assert.Equal(1,rig.Fake.CountWrites(0x35));                          // the declaration's only
        Assert.Equal(1,LogCount("fans: handed back, short form (nothing stored: another program is running)"));
        Assert.False(rig.Lock.Held);
        Settled();
    }

    [Theory]
    [InlineData("first","the first take since DeadWare started")]
    [InlineData("program","another program had the box")]
    [InlineData("failedHandBack","a hand-back did not finish")]
    [InlineData("takeOver","the switch was turned on")]
    public void The_take_declares_at_the_first_take_after_another_program_after_a_failed_hand_back_and_at_a_take_over(string when,string why)
    {
        int writes=0;
        if(when!="first")
        {
            Take();
            if(when=="failedHandBack") fake.SilentAt=0x35;
            core.Allow(when=="program"?"icue":when=="takeOver"?"off":"noLighting");
            At(70000);
            RunTo(71000);
            fake.SilentAt=null;
            if(when=="takeOver") core.TakeOver();
            writes=fake.Writes.Count;
            To(when=="failedHandBack"?140000:75000);
        }
        core.Post(Scene());core.Allow(null);
        RunTo(NowMs()+100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Single(After(writes),c=>c.StartsWith("35 "));
        Assert.Equal(1,LogCount($"fans: light count declared ({why}; stored Color Shift, 2 colours)"));
        Settled();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_take_does_not_declare_after_silence_or_an_unplugged_box(bool unplugged)
    {
        var first=Take(Scene(Scanner));
        if(unplugged)
        {
            fake.Gone=true;
            RunTo(first+100);
            Assert.Equal("noBox",core.Snapshot.Reason);
        }
        else
        {
            fake.Silent=true;
            RunTo(first+1000);
            Assert.Equal("silent",core.Snapshot.Reason);
            fake.Silent=false;
        }
        int writes=fake.Writes.Count;
        if(unplugged) core.Recheck();
        RunTo(first+31000);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(2,fake.Opens);
        Assert.DoesNotContain(After(writes),c=>c.StartsWith("35 "));
        Assert.Equal(1,LogCount("fans: light count not declared (a hand-back stored it)"));
        Settled();
    }

    [Fact]
    public void A_take_at_the_wake_declares()
    {
        Take();
        core.Quiet();core.Step();
        int writes=fake.Writes.Count;
        To(120000);
        core.Resume();
        RunTo(120100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Single(After(writes),c=>c.StartsWith("35 "));
        Assert.Equal(1,LogCount("fans: light count declared (the PC woke up; stored Color Shift, 2 colours)"));
        Settled();
    }

    [Fact]
    public void An_owed_declaration_survives_a_wake_and_a_let_go_for_silence()
    {
        Take();
        core.Allow("icue");
        At(70000);                                                           // owed from here
        fake.Status[0x37]=0x01;
        core.Allow(null);
        At(71000);
        RunTo(71100);                                                        // the declaration refused at its first packet: the take fails
        fake.Status.Remove(0x37);
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.Equal(1,LogCount("fans: let go (the fans' box stopped answering)"));
        Assert.Single(fake.Stores);
        To(72000);core.Quiet();core.Step();
        int writes=fake.Writes.Count;
        To(73000);core.Resume();
        RunTo(73100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Single(After(writes),c=>c.StartsWith("35 "));
        Assert.Equal(1,LogCount("fans: light count declared (another program had the box; stored Color Shift, 2 colours)"));   // not "the PC woke up"
        Settled();
    }

    [Fact]
    public void A_failed_take_that_owed_none_leaves_none()
    {
        Take(Scene(Scanner));
        fake.Silent=true;
        RunTo(1000);                                                         // let go for silence at 410 ms
        fake.Silent=false;
        fake.SilentAt=0x32;
        RunTo(30500);                                                        // the retry at 30.41 s: no declaration, the first picture fails
        Assert.Equal(2,fake.Opens);
        Assert.Equal("silent",core.Snapshot.Reason);
        fake.SilentAt=null;
        RunTo(91000);                                                        // the retry 60 s later
        Assert.Equal(3,fake.Opens);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(1,Count35());
        Settled();
    }

    [Fact]
    public void A_declaration_accepted_before_a_failed_picture_leaves_none()
    {
        fake.SilentAt=0x32;
        core.Post(Scene());core.Allow(null);
        RunTo(200);                                                          // firmware, the declaration accepted, the first picture unanswered
        Assert.Equal("silent",core.Snapshot.Reason);
        fake.SilentAt=null;
        int writes=fake.Writes.Count;
        RunTo(30200);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(new[]{"02","38 00 02"},After(writes).Take(2));
        Assert.Equal(1,Count35());
        Settled();
    }

    [Theory]
    [InlineData(true,"35 00 00 30 04 01 01","Static, black: the lights are off")]
    [InlineData(false,"35 00 00 30 01 02 01 00 00 46 82 B4 FF 8A 3D","Color Shift, 2 colours")]
    public void A_declaration_with_a_dark_scene_stores_static_black_and_a_lit_one_the_choice(bool dark,string store,string described)
    {
        Take(Choice("desk",dark,"#4682B4","#FF8A3D"));
        Assert.Equal(store,Hex(Assert.Single(fake.Stores).Bytes));
        Assert.Equal(dark?"black":"chosen",core.Snapshot.Holds);
        Assert.Equal(1,LogCount($"fans: light count declared (the first take since DeadWare started; stored {described})"));
        Settled();
    }

    [Fact]
    public void No_store_follows_a_dark_scene_becoming_lit()
    {
        Take(Scene(dark:true));
        To(70000);
        core.Post(Scene());
        RunTo(72000);
        Assert.Single(fake.Stores);
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    [Fact]
    public void A_take_that_must_declare_waits_out_the_minute()
    {
        Take();
        core.Allow("icue");
        At(10000);
        core.Allow(null);
        Assert.Equal(TimeSpan.FromMilliseconds(40010),At(20000));            // the minute ends 60 s after the store at 10 ms
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("storing",core.Snapshot.Reason);
        Assert.False(core.Snapshot.PortOpen);
        int writes=fake.Writes.Count;
        At(30000);At(45000);At(60009);
        Assert.Equal(1,fake.Opens);
        Assert.Equal(writes,fake.Writes.Count);
        Assert.Equal(1,LogCount("fans: the take waits 40 s: a store was sent less than a minute ago"));
        At(60010);
        Assert.Equal(2,fake.Opens);
        RunTo(60100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(60020,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Assert.Equal(2,fake.Stores.Count);
        Assert.Single(Lines(),l=>l.StartsWith("fans: the take waits"));     // once per wait, not once per step
        Settled();
    }

    [Fact]
    public void The_take_of_a_take_over_declares_at_once_inside_the_minute()
    {
        Take();
        core.Allow("off");
        At(10000);                                                           // a full hand-back stores at 10 s
        Assert.Equal(10000,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        To(12000);
        core.TakeOver();core.Allow(null);
        RunTo(12100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(3,fake.Stores.Count);
        Assert.Equal(12010,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Assert.Equal(0,Lines().Count(l=>l.StartsWith("fans: the take waits")));
        Settled();
    }

    [Fact]
    public void The_take_over_exemption_ends_with_its_declaration()
    {
        Take();
        core.Allow("off");
        At(10000);
        To(12000);
        core.TakeOver();core.Allow(null);
        RunTo(12100);                                                        // the take-over's declaration at 12.01 s
        core.Allow("icue");
        At(20000);
        core.Allow(null);
        At(21000);                                                           // owed again, and no longer exempt
        Assert.Equal("storing",core.Snapshot.Reason);
        RunTo(72009);
        Assert.Equal(3,fake.Stores.Count);
        RunTo(72100);
        Assert.Equal(4,fake.Stores.Count);
        Assert.Equal(72020,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Settled();
    }

    // Fix round 1 (review Important 1): a TakeOver read while the fans are held has no take of its own, so it exempts nothing: the next declaration,
    // a second after a full hand-back, waits out the minute.
    [Fact]
    public void A_take_over_read_while_held_exempts_no_later_store()
    {
        Take();
        To(100000);core.TakeOver();core.Step();                              // read while driving
        core.Allow("noLighting");
        At(200000);                                                          // a full hand-back stores at 200 s
        Assert.Equal(200000,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Assert.Equal("full",core.Snapshot.Sent);
        int opens=fake.Opens;
        core.Allow(null);
        At(201000);
        Assert.Equal("storing",core.Snapshot.Reason);
        At(259999);
        Assert.Equal(opens,fake.Opens);
        Assert.Equal(2,fake.Stores.Count);
        At(260000);
        Assert.Equal(opens+1,fake.Opens);
        RunTo(260100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(3,fake.Stores.Count);
        Assert.Equal(260010,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Assert.Equal(1,LogCount("fans: light count declared (the switch was turned on; stored Color Shift, 2 colours)"));   // still owed, not exempt
        Settled();
    }

    // A TakeOver read after the take's declaration unit (before its first picture) owes a declaration at the next take, which is not exempt.
    [Fact]
    public void A_take_over_read_after_the_declaration_unit_owes_one_that_waits()
    {
        core.Post(Scene());core.Allow(null);
        At(0);At(10);                                                        // firmware, the declaration (store at 10 ms)
        core.TakeOver();
        At(20);                                                              // the first picture: the take ends here
        Assert.Equal("driving",core.Snapshot.State);
        core.Allow("off");
        At(70000);                                                           // a full hand-back stores at 70 s
        core.Allow(null);
        At(71000);
        Assert.Equal("storing",core.Snapshot.Reason);
        At(129999);
        Assert.Equal(2,fake.Stores.Count);
        RunTo(130100);
        Assert.Equal(3,fake.Stores.Count);
        Assert.Equal(130010,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Assert.Equal(1,LogCount("fans: light count declared (the switch was turned on; stored Color Shift, 2 colours)"));
        Settled();
    }

    // The take-over's own take spends the exemption at its declaration unit, even when that unit fails before the store: the retry waits.
    [Fact]
    public void A_take_over_whose_declaration_fails_spends_the_exemption()
    {
        Take();
        core.Allow("off");
        At(10000);                                                           // a full hand-back stores at 10 s
        fake.Status[0x34]=0x01;
        To(12000);core.TakeOver();core.Allow(null);
        RunTo(12100);                                                        // the declaration refused at its second packet, before any store
        fake.Status.Remove(0x34);
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.Equal(2,fake.Stores.Count);
        RunTo(42100);                                                        // the retry at 42.01 s is inside the minute of the store at 10 s
        Assert.Equal("storing",core.Snapshot.Reason);
        int opens=fake.Opens;
        At(69999);
        Assert.Equal(opens,fake.Opens);
        At(70000);
        Assert.Equal(opens+1,fake.Opens);
        RunTo(70100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(70010,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Settled();
    }

    // When several reasons apply, the switch is logged first, even at the run's first take.
    [Fact]
    public void A_take_over_at_the_first_take_logs_the_switch()
    {
        core.TakeOver();
        Take();
        Assert.Equal(1,LogCount("fans: light count declared (the switch was turned on; stored Color Shift, 2 colours)"));
        Settled();
    }

    // An accepted declaration pays every reason it was owed for: after it, a let-go for silence leaves the next take without one.
    [Fact]
    public void A_declaration_pays_every_reason_it_was_owed()
    {
        Take(Scene(Scanner));
        fake.SilentAt=0x35;
        core.Allow("noLighting");
        At(70000);
        RunTo(71000);                                                        // the hand-back cut: owed for it
        fake.SilentAt=null;
        To(72000);core.Quiet();core.Step();
        To(73000);core.TakeOver();core.Resume();core.Allow(null);            // owed for the wake and the switch too
        RunTo(73100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(1,LogCount("fans: light count declared (the switch was turned on; stored Color Shift, 2 colours)"));
        int writes=fake.Writes.Count;
        fake.Silent=true;
        RunTo(74000);
        Assert.Equal("silent",core.Snapshot.Reason);
        fake.Silent=false;
        RunTo(105000);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.DoesNotContain(After(writes),c=>c.StartsWith("35 "));
        Settled();
    }

    // My call beyond the brief: a hand-back that a suspend cut off between its tries did not finish.
    [Fact]
    public void A_hand_back_cut_off_by_a_suspend_is_owed()
    {
        Take();
        fake.SilentAt=0x35;
        core.Allow("noLighting");
        At(70000);                                                           // try 1 fails; try 2 would be at 70.15 s
        fake.SilentAt=null;
        To(70100);core.Quiet();core.Step();
        Assert.Equal(2,fake.CountWrites(0x37,0x00));                         // the declaration's and try 1's: no second try
        To(140000);core.Resume();core.Allow(null);
        RunTo(140100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(1,LogCount("fans: light count declared (a hand-back did not finish; stored Color Shift, 2 colours)"));
        Settled();
    }

    [Fact]
    public void A_program_that_starts_and_stops_again_and_again_never_causes_two_stores_in_a_minute()
    {
        Take();
        for(int k=1;k*7000<=600000;k++)
        {
            RunTo(k*7000);
            core.Allow(k%2==1?"icue":null);
        }
        RunTo(600000);
        var at=fake.Stores.Select(s=>s.At.TotalMilliseconds).ToList();
        for(int k=1;k<at.Count;k++) Assert.True(at[k]-at[k-1]>=60000,$"stores at {at[k-1]} and {at[k]} ms");
        Assert.InRange(at.Count,5,11);                                       // the brief's bound is at most 11; at least 5 is mine, so the test cannot pass by storing nothing
        Settled();
    }

    // Outside review G5 (controller ruling): "no store within a minute of the last one sent" counts from the last 35 sent, so when both tries of a
    // hand-back send their 35 the minute starts at the second.
    [Fact]
    public void A_hand_backs_second_store_starts_the_minute()
    {
        Take();
        fake.SilentAt=0x33;
        core.Allow("noLighting");
        At(70000);
        RunTo(71000);                                                        // both tries store, then their commit is unanswered
        fake.SilentAt=null;
        Assert.Equal(new[]{70000,70150},fake.Stores.Skip(1).Select(s=>(int)Math.Round(s.At.TotalMilliseconds)));
        Assert.Equal("cut",core.Snapshot.Sent);
        core.Allow(null);
        At(71000);
        Assert.Equal("storing",core.Snapshot.Reason);
        Assert.Equal(1,LogCount("fans: the take waits 59 s: a store was sent less than a minute ago"));
        At(130149);
        Assert.Equal(1,fake.Opens);
        At(130150);                                                          // a minute after the second try's store
        Assert.Equal(2,fake.Opens);
        RunTo(130250);
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    [Fact]
    public void A_store_that_was_not_accepted_counts()
    {
        fake.Status[0x35]=0x01;
        core.Post(Scene());core.Allow(null);
        RunTo(200);                                                          // the declaration's store refused at 10 ms: the take fails
        fake.Status.Remove(0x35);
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.Single(fake.Stores);
        RunTo(30500);                                                        // the retry is due at 30.01 s, inside the minute
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("storing",core.Snapshot.Reason);
        Assert.Equal(1,fake.Opens);
        At(60009);
        Assert.Equal(1,fake.Opens);
        At(60010);
        Assert.Equal(2,fake.Opens);
        RunTo(60100);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Equal(2,fake.Stores.Count);
        Settled();
    }

    [Fact]
    public void Each_let_go_reports_what_was_last_stored()
    {
        core.Post(Scene());core.Allow("icue");
        At(0);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("icue",core.Snapshot.Reason);
        Assert.Equal("unknown",core.Snapshot.Holds);
        Assert.Equal(0,fake.Opens);
        core.Allow(null);
        RunTo(100);
        Assert.Equal("driving",core.Snapshot.State);
        core.Allow("icue");
        At(70000);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("chosen",core.Snapshot.Holds);
        core.Post(Scene(dark:true));
        core.Allow(null);
        At(140000);
        RunTo(140100);                                                       // the take declares black
        Assert.Equal("driving",core.Snapshot.State);
        core.Allow("deadlight");
        At(210000);
        Assert.Equal("deadlight",core.Snapshot.Reason);
        Assert.Equal("black",core.Snapshot.Holds);
        Settled();
    }

    [Fact]
    public void The_declaration_and_the_hand_back_send_the_same_five_packets()
    {
        Take();
        var declared=Commands().Skip(1).Take(5).ToList();
        int writes=fake.Writes.Count;
        core.Allow("noLighting");
        At(70000);
        Assert.Equal(FivePackets(Five35),declared);
        Assert.Equal(declared,After(writes));
        Settled();
    }

    [Fact]
    public void A_wake_inside_the_minute_waits_for_the_minute()
    {
        Take();
        To(10000);core.Quiet();core.Step();
        int writes=fake.Writes.Count;
        To(20000);core.Resume();core.Step();
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("storing",core.Snapshot.Reason);
        At(40000);At(60009);
        Assert.Equal(writes,fake.Writes.Count);
        At(60010);
        Assert.Equal("02",After(writes)[0]);
        RunTo(60100);
        Assert.Equal(60020,(int)Math.Round(fake.Stores[^1].At.TotalMilliseconds));
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    [Fact]
    public void A_stopped_core_takes_nothing_again()
    {
        Take();
        To(70000);
        var done=core.LetGoAsync(TimeSpan.FromSeconds(1.5));
        RunTo(71000);
        Assert.True(done.IsCompleted);
        int opens=fake.Opens;
        for(int k=1;k<=12;k++) At(71000+5000*k);
        Assert.Equal(opens,fake.Opens);
        core.Allow(null);
        RunTo(NowMs()+100);
        Assert.Equal(opens+1,fake.Opens);
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    // The fake lock, refusing the next Refuse enters as if another program held it.
    sealed class RefusingLock(FakeHubLock inner):IHubLock
    {
        public int Refuse;
        public string? Problem=>inner.Problem;
        public bool Enter(int limitMs){if(Refuse>0){Refuse--;return false;}return inner.Enter(limitMs);}
        public void Exit()=>inner.Exit();
    }

    [Fact]
    public void A_lock_busy_at_the_first_try_only_is_tried_again_at_once()
    {
        var gate=new RefusingLock(corsairLock);
        var c=new NodeCore(fake,gate,time,log);
        Take(c,time,NowMs,Scene());
        int writes=fake.Writes.Count;
        To(70000);
        gate.Refuse=1;
        c.Allow("noLighting");
        c.Step();
        Assert.Equal(FivePackets(Five35),After(writes));
        Assert.Equal(70000,(int)Math.Round(Holds()[^1].Enter));
        Assert.Equal("full",c.Snapshot.Sent);
        Assert.Equal(1,LogCount("fans: handed back (Color Shift, 2 colours); locked 0 ms"));
        Settled();
    }

    [Fact]
    public void A_hand_back_that_fails_before_the_reset_is_accepted_reports_failed()
    {
        Take();
        fake.SilentAt=0x37;
        core.Allow("noLighting");
        At(70000);
        RunTo(71000);
        fake.SilentAt=null;
        Assert.Equal(3,fake.CountWrites(0x37,0x00));                         // the declaration's, then both tries
        Assert.Equal("failed",core.Snapshot.Sent);
        Assert.Equal("chosen",core.Snapshot.Holds);                          // what the declaration stored
        Assert.Equal(1,LogCount("fans: hand-back failed at reset (no reply), twice; closed"));
        Settled();
    }

    // My call beyond the brief: a take under way (the box open) cut by another program counts as a let-go for it.
    [Fact]
    public void A_take_cut_by_another_program_declares_next_time()
    {
        var first=Take(Scene(Scanner));
        fake.Silent=true;
        RunTo(first+1000);                                                   // let go for silence: nothing owed
        fake.Silent=false;
        RunTo(30410);
        Assert.Equal(2,fake.Opens);                                          // the retry's firmware unit at 30.41 s
        core.Allow("icue");
        At(30420);                                                           // before its first picture
        Assert.False(core.Snapshot.PortOpen);
        int writes=fake.Writes.Count;
        core.Allow(null);
        RunTo(31000);
        Assert.Equal("storing",core.Snapshot.Reason);                        // it must declare, so it waits for the minute after the store at 10 ms
        RunTo(61000);
        Assert.Equal("driving",core.Snapshot.State);
        Assert.Single(After(writes),c=>c.StartsWith("35 "));
        Assert.Equal(1,LogCount("fans: light count declared (another program had the box; stored Color Shift, 2 colours)"));
        Settled();
    }

    sealed class Rig
    {
        public readonly FakeHubLock Lock;public readonly FakeNodeTransport Fake;public readonly NodeCore Core;
        public Rig(FakeTimeProvider time,HostLog? log=null,NodeLetGo shortForm=NodeCore.ShortForm){Lock=new(time);Fake=new(time,Lock);Core=new(Fake,Lock,time,log??new HostLog(null),shortForm);}
    }

    // Ruling P15 b: a take at 19 ms a reply (the declaration completes); pictures at 50 ms (abandoned at the second reply, three in a row, let go);
    // and a second core, taken at 19 ms, whose full hand-back runs at 50 ms.
    (Rig Second,Task Done) Phases()
    {
        fake.Latency=TimeSpan.FromMilliseconds(19);
        Take(Scene(Scanner));
        Assert.Single(fake.Stores);
        Fair(Holds());
        fake.Latency=TimeSpan.FromMilliseconds(50);
        RunTo(NowMs()+1000);
        Assert.Equal("silent",core.Snapshot.Reason);
        var second=new Rig(time,log);
        second.Fake.Latency=TimeSpan.FromMilliseconds(19);
        Take(second.Core,time,NowMs,Scene(Scanner));
        RunTo(second.Core,time,NowMs,NowMs()+200);
        second.Fake.Latency=TimeSpan.FromMilliseconds(50);
        var done=second.Core.LetGoAsync(TimeSpan.FromSeconds(1.5));
        RunTo(second.Core,time,NowMs,NowMs()+1000);
        return (second,done);
    }

    // Every hold at most 150 ms, every gap between holds at least 10 ms: a hub worker waiting 250 ms always gets in.
    static void Fair(List<(double Enter,double Exit)> holds)
    {
        Assert.All(holds,h=>Assert.True(h.Exit-h.Enter<=150+1e-6,$"a hold of {h.Exit-h.Enter} ms"));
        for(int k=1;k<holds.Count;k++) Assert.True(holds[k].Enter-holds[k-1].Exit>=10-1e-6,$"a gap of {holds[k].Enter-holds[k-1].Exit} ms");
    }

    [Fact]
    public void The_fans_leave_the_hub_its_turn_in_every_unit()
    {
        var (second,done)=Phases();
        Fair(Holds());
        Fair(Holds(second.Lock));
        Assert.True(done.IsCompleted);
        Assert.Equal(3,second.Fake.CountWrites(0x37,0x00));                 // the take's declaration, then both tries, each abandoned at begin
        Assert.Equal(1,LogCount("fans: hand-back failed at begin (too slow), twice; closed"));
        Assert.False(second.Lock.Held);
        Settled();
    }

    [Fact]
    public void Every_read_has_a_limit_of_1_or_50_ms()
    {
        var (second,_)=Phases();
        Assert.Equal(new[]{1,50},fake.Limits.Distinct().Order());
        Assert.Equal(new[]{1,50},second.Fake.Limits.Distinct().Order());
        Settled();
    }

    [Fact]
    public void Stale_reports_are_drained_and_counted()
    {
        var first=Take(Scene(Scanner));
        fake.Stale=2;
        RunTo(first+10000);
        Assert.Equal(251,fake.Pictures.Count);                               // every picture accepted, the one after the stale reports too (0 to 10 s)
        Assert.Contains(Lines(),l=>l.StartsWith("fans: in the last 10 s: ")&&l.Contains(", 2 reports discarded before a picture;"));
        Assert.Equal(1,LogCount("fans: a reply nobody here asked for was waiting; another program may be talking to the box"));
        Settled();
    }

    [Fact]
    public void A_drain_reads_at_most_8()
    {
        fake.Stale=20;
        core.Post(Scene());core.Allow(null);
        core.Step();
        var limits=fake.Limits;
        Assert.Equal(Enumerable.Repeat(1,8),limits.Take(8));                 // 8 drain reads before the first write
        Assert.Equal(50,limits[8]);
        Assert.Equal(new[]{"02"},Commands());                                // then the unit goes on
        Settled();
    }

    [Fact]
    public void Quiet_sends_nothing_and_closes()
    {
        var first=Take(Scene(Scanner));
        int writes=fake.Writes.Count;
        core.Quiet();
        RunTo(first+10000);
        Assert.Equal(writes,fake.Writes.Count);
        Assert.Equal(1,fake.Closes);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("waking",core.Snapshot.Reason);
        Settled();
    }

    [Fact]
    public void Resume_takes_again_from_the_top()
    {
        Take();
        core.Quiet();core.Step();
        int writes=fake.Writes.Count;
        To(61000);                                                           // Task 8 (ruling 5, P16): a wake inside the minute waits for it; this test's wake comes after it
        core.Resume();
        RunTo(NowMs()+200);
        Assert.Equal("02",Commands()[writes]);
        Assert.Equal("driving",core.Snapshot.State);
        Settled();
    }

    [Fact]
    public void The_snapshot_carries_seen_port_clock_and_scene()
    {
        int changes=0;
        core.Changed+=()=>changes++;
        core.Post(Scene());
        core.Allow(null);core.Allow(null);core.Allow(null);
        Assert.False(core.Snapshot.PortOpen);
        Assert.Equal(0,core.Snapshot.Seen);
        time.Advance(core.Step());                                           // the take's first unit
        Assert.True(core.Snapshot.PortOpen);
        Assert.Equal(3,core.Snapshot.Seen);
        Assert.Null(core.Snapshot.Clock);
        time.Advance(core.Step());                                           // the declaration
        int before=changes;
        var first=NowMs();
        core.Step();                                                         // the first picture
        Assert.Equal("driving",core.Snapshot.State);
        Assert.NotNull(core.Snapshot.Clock);
        Assert.NotNull(core.Snapshot.Scene);
        Assert.Equal(before+1,changes);
        RunTo(first+10000);                                                  // 10 s of an unchanged picture: no other change
        Assert.Equal(before+1,changes);
        var scanner=Scene(Scanner);
        core.Post(scanner);
        core.Step();
        Assert.Same(scanner,core.Snapshot.Scene);
        var clock=core.Snapshot.Clock;
        time.Advance(TimeSpan.FromMilliseconds(1));
        core.Play();
        core.Step();
        Assert.NotEqual(clock,core.Snapshot.Clock);
        core.Quiet();core.Step();
        Assert.False(core.Snapshot.PortOpen);
        To(first+61000);                                                     // Task 8 (ruling 5, P16): a wake inside the minute waits for it; this test's wake comes after it
        core.Resume();
        RunTo(NowMs()+100);
        Assert.True(core.Snapshot.PortOpen);
        fake.Silent=true;
        RunTo(NowMs()+1000);
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.False(core.Snapshot.PortOpen);
        Settled();
    }

    [Theory]
    [InlineData(true,"fans: in the last 10 s: 250 pictures sent, 0 unchanged and not sent, 0 skipped for the lock, 0 failed, 0 reports discarded before a picture; slowest reply 0 ms; locked time per picture: mean 0 ms, longest 0 ms; longest wait for the lock 0 ms")]
    [InlineData(false,"fans: in the last 10 s: 5 pictures sent, 245 unchanged and not sent, 0 skipped for the lock, 0 failed, 0 reports discarded before a picture; slowest reply 0 ms; locked time per picture: mean 0 ms, longest 0 ms; longest wait for the lock 0 ms")]
    public void The_statistics_line_after_10_s(bool moving,string line)
    {
        var first=Take(moving?Scene(Scanner):Scene());
        RunTo(first+9999);
        Assert.DoesNotContain(Lines(),l=>l.StartsWith("fans: in the last"));
        RunTo(first+10000);
        Assert.Equal(1,LogCount(line));
        Settled();
    }

    // Each reply takes 2 ms: a picture's unit is a 1 ms drain and five replies, 11 ms under the lock.
    [Fact]
    public void The_statistics_line_measures_replies_and_locked_time()
    {
        fake.Latency=TimeSpan.FromMilliseconds(2);
        var first=Take(Scene(Scanner));
        RunTo(first+10000);
        Assert.Equal(1,LogCount("fans: in the last 10 s: 250 pictures sent, 0 unchanged and not sent, 0 skipped for the lock, 0 failed, 0 reports discarded before a picture; slowest reply 2 ms; locked time per picture: mean 11 ms, longest 11 ms; longest wait for the lock 0 ms"));
        Settled();
    }

    [Fact]
    public async Task Abort_from_another_thread_ends_a_blocked_read()
    {
        var first=Take(Scene(Scanner));
        fake.HangRead=hang;fake.ReadEntered=entered;
        To(first+40);
        var stepping=Task.Run(()=>core.Step());
        Assert.True(entered.Wait(Waits.RealTimeCap));
        Assert.NotEqual(0L,core.BusySince);
        core.Abort();
        await stepping.WaitAsync(Waits.RealTimeCap);
        fake.HangRead=null;
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("silent",core.Snapshot.Reason);
        Assert.False(corsairLock.Held);
        Assert.Equal(0L,core.BusySince);
        Assert.Equal(1,LogCount("fans: a USB call was stuck; its handle was closed"));
        core.Abort();
        Assert.Equal(1,LogCount("fans: a USB call was stuck; its handle was closed"));
        Assert.Equal(1,fake.Closes);
        Settled();
    }

    [Fact]
    public async Task Calls_return_while_a_step_is_blocked()
    {
        var first=Take(Scene(Scanner));
        fake.HangRead=hang;fake.ReadEntered=entered;
        To(first+40);
        var stepping=Task.Run(()=>core.Step());
        Assert.True(entered.Wait(Waits.RealTimeCap));
        static void Quick(Action a)=>Assert.True(Task.Run(a).Wait(Waits.RealTimeCap));
        Quick(()=>core.Post(Scene()));
        Quick(()=>core.Allow("icue"));
        Quick(()=>core.Quiet());
        Quick(()=>core.Resume());
        Quick(()=>core.Recheck());
        Quick(()=>core.TakeOver());
        Quick(()=>core.Play());
        Quick(()=>_=core.Snapshot);
        Task? done=null;
        Quick(()=>done=core.LetGoAsync(TimeSpan.FromSeconds(1.5)));
        Assert.False(done!.IsCompleted);
        Assert.False(stepping.IsCompleted);
        core.Abort();
        await stepping.WaitAsync(Waits.RealTimeCap);
        fake.HangRead=null;
        core.Step();
        Assert.True(done.IsCompleted);
        Settled();
    }

    [Fact]
    public void An_unexpected_exception_releases_the_lock()
    {
        var first=Take(Scene(Scanner));
        To(first+40);
        fake.ThrowOnRead=new InvalidOperationException("a read that went wrong");
        Assert.Null(Record.Exception(()=>core.Step()));
        Assert.False(corsairLock.Held);
        Assert.Equal(corsairLock.Enters,corsairLock.Exits);
        Assert.Equal(1,LogCount("fans: drain: port error (InvalidOperationException)"));
        RunTo(first+10000);
        Assert.Contains(Lines(),l=>l.StartsWith("fans: in the last 10 s: ")&&l.Contains(", 1 failed,"));
        Settled();
    }

    [Fact]
    public void Step_returns_the_wait_to_the_next_due_work()
    {
        Assert.Equal(TimeSpan.FromSeconds(5),core.Step());                  // nobody allowed: idle
        var first=Take();
        Assert.Equal(TimeSpan.FromMilliseconds(40),At(first+40));            // unchanged: the next period
        Assert.Equal(TimeSpan.FromMilliseconds(40),At(first+80));
        core.Post(Scene(dark:true));
        Assert.Equal(TimeSpan.FromMilliseconds(40),At(first+120));           // changed and sent: the next period too
        Assert.Equal(2,fake.Pictures.Count);
        Settled();
    }

    // ---- final review D5: the worker's wiring of tuning, page brightness, the clock, its fade and repeat, the speed, a retake and the scene's origin.
    // The expected pictures are computed here from the pure functions with a clock the test works out itself, never from the core's snapshot.

    FanScene Moving(string effect,Dictionary<string,string>? settings=null,long? from=null,DeviceTuning? tuning=null,int page=100)=>new(effect,
        FanEffectCatalogue.Filled(effect,settings),EffectKind.Static,null,[Steel,Orange],Steel,[null,null,null],null,tuning,page,false,
        new FanStore(FanStoreKind.ColorShift,Steel,Orange),FanMap.Default,from??origin);
    static Rgb[] Expected(FanScene s,FanClock c,double ms,DeviceTuning? tuning,int page,double? fade=null)
        =>FanEffects.Frame(s,FanClocks.T(c,ms),ms,fade??FanClocks.Fade(c,ms)).Take(48).Select(x=>FanBytes.Sent(x,false,tuning,page)).ToArray();

    // D5 (a): the page's brightness and the device's brightness and colour correction reach every light the worker sends.
    [Fact]
    public void The_pictures_carry_the_page_brightness_and_the_device_tuning()
    {
        var tuning=new DeviceTuning{Brightness=40,Correction=new DeviceCorrection{R=100,G=50,B=80}};
        var s=Moving(FanEffectCatalogue.Follow,tuning:tuning,page:60);
        var at=Take(s);
        var c=FanClocks.Restart(s,at);
        var sent=Assert.Single(fake.Pictures);
        Assert.Equal(Expected(s,c,at,tuning,60),sent);
        Assert.NotEqual(Expected(s,c,at,null,60),sent);
        Assert.NotEqual(Expected(s,c,at,tuning,100),sent);
        Settled();
    }

    // D5 (b, c): "Again and again" fades out over the last moments before the next play, then plays again from the start at the first picture due
    // at or after it.
    [Fact]
    public void Again_and_again_fades_then_plays_again()
    {
        var s=Moving(FanEffectCatalogue.FirstLight,new(){["play"]="again",["every"]="5"});
        var at=Take(s);
        var c=FanClocks.Restart(s,at);
        var next=c.NextMs!.Value;
        Assert.Equal(at+300000,next);
        var fading=at+40*Math.Floor((next-500-at)/40);                         // a picture on the grid inside the fade
        RunTo(fading);
        Assert.InRange(FanClocks.Fade(c,fading),0.01,0.99);
        Assert.Equal(Expected(s,c,fading,null,100),fake.Pictures[^1]);
        Assert.NotEqual(Expected(s,c,fading,null,100,fade:1),fake.Pictures[^1]);
        var played=at+40*Math.Ceiling((next-at)/40);                          // the first picture due at or after the next play
        RunTo(played);
        var again=FanClocks.Restart(s,played,c.Owed);
        Assert.Equal(played,core.Snapshot.Clock!.PlayedMs);
        Assert.Equal(played+300000,core.Snapshot.Clock.NextMs);
        Assert.Equal(Expected(s,again,played,null,100),fake.Pictures[^1]);
        Settled();
    }

    // D5 (d): every take restarts the effect clock at its first picture, so First Light plays again after a retake (here after a wake).
    [Fact]
    public void A_retake_restarts_the_effect_clock_at_its_first_picture()
    {
        var s=Moving(FanEffectCatalogue.FirstLight);
        var first=Take(s);
        Assert.Equal(first,core.Snapshot.Clock!.AtMs);
        core.Quiet();core.Step();
        To(first+61000);
        core.Resume();
        double? retaken=null;
        for(int k=0;k<20&&retaken is null;k++){var now=NowMs();var w=core.Step();if(core.Snapshot.State=="driving") retaken=now;else time.Advance(w);}
        Assert.NotNull(retaken);
        Assert.Equal(FanClocks.Restart(s,retaken.Value),core.Snapshot.Clock);
        Assert.Equal(fake.Pictures[0],fake.Pictures[^1]);                     // First Light's first picture again
        Settled();
    }

    // D5 (e): a posted scene moves the clock on through FanClocks.Next: a new speed keeps the effect where it is and changes its rate, another
    // effect starts its clock again.
    [Fact]
    public void A_posted_scene_moves_the_clock_on()
    {
        var slow=Moving(FanEffectCatalogue.Scanner,new(){["speed"]="50"});
        var at=Take(slow);
        var c=FanClocks.Restart(slow,at);
        To(at+1000);
        var fast=Moving(FanEffectCatalogue.Scanner,new(){["speed"]="100"});
        core.Post(fast);core.Step();
        Assert.Equal(c with{Base=FanClocks.T(c,at+1000),AtMs=at+1000,Rate=6},core.Snapshot.Clock);
        To(at+2000);
        var other=Moving(FanEffectCatalogue.FirstLight);
        core.Post(other);core.Step();
        Assert.Equal(FanClocks.Restart(other,at+2000),core.Snapshot.Clock);
        Settled();
    }

    // D5 (f): the effect clock runs on the scene's origin (the host's), not on the worker's own start.
    [Fact]
    public void The_clock_runs_on_the_scenes_origin()
    {
        var s=Moving(FanEffectCatalogue.Scanner,from:origin-5*time.TimestampFrequency);
        var at=Take(s);
        Assert.Equal(at+5000,core.Snapshot.Clock!.AtMs,6);
        Assert.Equal(Expected(s,FanClocks.Restart(s,at+5000),at+5000,null,100),Assert.Single(fake.Pictures));
        Settled();
    }

    // ---- final review D6: the lock's wait limits, the hand-back's 900 ms budget and the lock statistics, with a lock that makes a waiter wait on fake time.

    // Design 5.4: a picture waits at most 100 ms for the lock, a take's unit and a hand-back at most 250 ms.
    [Fact]
    public void A_picture_waits_100_ms_for_the_lock_and_a_take_or_hand_back_250_ms()
    {
        var first=Take(Scene(Scanner));
        RunTo(first+120);
        To(first+200);
        var done=core.LetGoAsync(TimeSpan.FromSeconds(1.5));
        core.Step();
        Assert.True(done.IsCompleted);
        Assert.Equal("full",core.Snapshot.Sent);
        Assert.Equal([250,250,250,100,100,100,250],corsairLock.Limits);
        Settled();
    }

    // Design 5.8: the hand-back has 900 ms from its let-go. Here the lock is held elsewhere for 450 ms (the first try is refused after its 250 ms, the
    // busy retry gets in at 450 ms), the reset is refused, and 100 ms later only 350 ms of the budget are left, less than a try's 400: no second try.
    [Fact]
    public void A_hand_back_slowed_by_the_lock_has_no_time_for_a_second_try()
    {
        Take();
        int resets=fake.CountWrites(0x37,0x00);                               // the take's declaration
        To(70000);
        corsairLock.OtherHoldsUntil=start+TimeSpan.FromMilliseconds(70450);
        fake.Status[0x37]=0x01;
        core.Allow("noLighting");
        core.Step();
        RunTo(72000);
        Assert.Equal(resets+1,fake.CountWrites(0x37,0x00));
        Assert.Contains(Lines(),l=>l.StartsWith("fans: hand-back failed at ")&&l.EndsWith("; no time for a second try; closed"));
        Assert.Equal("failed",core.Snapshot.Sent);
        Assert.Equal(70450,(int)Math.Round(Holds()[^1].Enter));
        Settled();
    }

    // Design 5.10: a picture skipped for a busy lock and the longest wait for the lock reach the statistics line.
    [Fact]
    public void The_statistics_line_counts_skipped_pictures_and_the_longest_wait_for_the_lock()
    {
        var first=Take(Scene(Scanner));
        RunTo(first+1000);
        corsairLock.Busy=true;
        RunTo(first+1040);
        corsairLock.Busy=false;
        RunTo(first+1990);
        corsairLock.OtherHoldsUntil=start+TimeSpan.FromMilliseconds(first+2030);
        RunTo(first+10000);
        var line=Assert.Single(Lines(),l=>l.StartsWith("fans: in the last 10 s: "));
        Assert.Contains(", 1 skipped for the lock, ",line);
        Assert.EndsWith("; longest wait for the lock 30 ms",line);
        Settled();
    }

    // ---- outside review (GPT)

    // G2 (design 5.8, ruling 6): another program that starts while a full hand-back waits for its second try ends the hand-back there; nothing more
    // is sent to a box that program may already be using, and the hand-back is owed at the next take.
    [Fact]
    public void Another_program_between_the_hand_backs_tries_ends_it_with_nothing_more_sent()
    {
        Take();
        int writes=fake.Writes.Count;
        fake.Status[0x37]=0x01;
        core.Allow("noLighting");
        At(70000);                                                           // try 1: the reset is refused; try 2 is due 100 ms later
        Assert.Equal(writes+1,fake.Writes.Count);
        core.Allow("icue");
        RunTo(72000);
        Assert.Equal(writes+1,fake.Writes.Count);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("icue",core.Snapshot.Reason);
        Assert.Equal("failed",core.Snapshot.Sent);
        Assert.False(core.Snapshot.PortOpen);
        Assert.Equal(1,LogCount("fans: hand-back stopped before its second try (another program is running); closed"));
        Settled();
    }

    // G4 (design 5.8): a stop that comes while a take is under way, after its lit declaration and with the lights now off, hands back in full and
    // stores black, as a stop of held fans does.
    [Fact]
    public void A_stop_during_a_take_after_its_declaration_hands_back_in_full()
    {
        core.Post(Scene());core.Allow(null);
        core.Step();                                                         // unit 0: firmware
        RunUntilCommands(6);                                                 // unit 1: the declaration (lit, Color Shift)
        Assert.NotEqual("driving",core.Snapshot.State);
        int writes=fake.Writes.Count;
        core.Post(Scene(dark:true));
        var done=core.LetGoAsync(TimeSpan.FromSeconds(1.5));
        RunTo(NowMs()+500);
        Assert.True(done.IsCompleted);
        Assert.Equal(FivePackets(Black35),After(writes));
        Assert.Equal("full",core.Snapshot.Sent);
        Assert.Equal("black",core.Snapshot.Holds);
        Assert.False(core.Snapshot.PortOpen);
        Settled();
    }
    void RunUntilCommands(int n){for(int k=0;k<20&&fake.Writes.Count<n;k++) time.Advance(core.Step());Assert.Equal(n,fake.Writes.Count);}

    // ---- outside review (Gemini)

    // #4: a hand-back that finds the lock cannot be had says so (noLock), whatever the let-go was for, so the host refuses a later switch-on
    // (DeviceHost's NodeAskLocked reads the snapshot's reason) instead of starting a take-over that cannot take.
    [Fact]
    public void A_hand_back_that_cannot_have_the_lock_reports_no_lock()
    {
        Take();
        corsairLock.Problem="the lock cannot be made";
        core.Allow("off");
        At(10000);
        Assert.Equal("letGo",core.Snapshot.State);
        Assert.Equal("noLock",core.Snapshot.Reason);
        Assert.Equal("none",core.Snapshot.Sent);
        Assert.False(core.Snapshot.PortOpen);
        RunTo(12000);
        Assert.Equal("noLock",core.Snapshot.Reason);
        Settled();
    }

    // #5: once its worker has stopped, the core closes a port left open and completes every let-go, one asked for later included.
    [Fact]
    public void Close_closes_the_port_and_completes_every_let_go()
    {
        Take();
        var waiting=core.LetGoAsync(TimeSpan.Zero);
        core.Close();
        Assert.True(waiting.IsCompleted);
        Assert.Equal(fake.Opens,fake.Closes);
        Assert.True(core.LetGoAsync(TimeSpan.FromSeconds(1)).IsCompleted);
        Settled();
    }
}
