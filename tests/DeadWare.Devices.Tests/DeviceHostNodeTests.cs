using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DeadWare.Core;
using DeadWare.Devices;
using Xunit;
using static DeadWare.Devices.Tests.Waits;

namespace DeadWare.Devices.Tests;

// Lighting 6, Task 12: the host's side of the front fans, against FakeNode (and FakeHub where the two meet): holding, scenes, dark, sleep and wake,
// conflicts, the detector at every launch, the hand-back after the hub's at the stop, the 48-light preview entry and the fans' state member. Mode
// driven comes from a version 6 file. The fixture's OpenRGB lists a Lighting Node Pro whatever its detector says, so a test in mode driven takes
// it out of the list (Unlisted), as an OpenRGB launched with the box's detector off would. No test reaches a real OpenRGB.json.
public sealed partial class DeviceHostTests
{
    readonly List<(bool Hub,bool Node)> nodeLaunchDetector=new();
    List<(bool Hub,bool Node)> NodeLaunches(){lock(nodeLaunchDetector)return nodeLaunchDetector.ToList();}
    Scanner? builtScanner;
    const string NodePro="Corsair Lighting Node Pro";
    void SaveFans(string mode="driven",string? hubMode=null)
        =>File.WriteAllText(lightingPath,"{\"Version\":6,"+(hubMode is null?"":"\"Hub\":{\"Mode\":\""+hubMode+"\"},")+"\"Fans\":{\"Mode\":\""+mode+"\"}}");
    void Unlisted()=>Without(NodePro);
    static (string? Reason,string? Detail) LastAllow(FakeNode node)=>node.Allows is{Count:>0} a?a[^1]:("none","none");
    static bool Allowed(FakeNode node)=>node.Allows.Count>0&&LastAllow(node).Reason is null;
    static FanScene MovingScene()
    {
        var s=new LightingSettings();s.Fans.Mode=FanModes.Driven;s.Fans.Effect=FanEffectCatalogue.Scanner;
        return FanScenes.Build(s,FanIdentity.Device(),FanMap.Default,0);
    }
    static FanScene StillScene()=>FanScenes.Build(new LightingSettings(),FanIdentity.Device(),FanMap.Default,0);
    // Both detectors off in a temp OpenRGB.json.
    string BothDetectorsFile()
    {
        var cfg=Path.Combine(dir,"openrgb-both");Directory.CreateDirectory(cfg);
        var file=Path.Combine(cfg,"OpenRGB.json");
        File.WriteAllText(file,"{\"Detectors\":{\"detectors\":{\"Corsair iCUE Link System Hub\":false,\"Corsair Lighting Node Pro\":false}}}");
        return file;
    }
    static bool KeyOn(string file,string key)=>(bool)JsonNode.Parse(File.ReadAllText(file))!["Detectors"]!["detectors"]![key]!;
    const string HubAtStop="openrgb hub detector: on (at stop)",NodeAtStop="openrgb node pro detector: on (at stop)";

    // One ordered record of what reached the fans (and, through HubOrder, the hub): kind, the scene of a post, the reason of an allow, whether the
    // newest fake OpenRGB still ran, and the time given to a let-go.
    sealed record Ev(string Kind,FanScene? Scene=null,string? Reason=null,bool Running=false,TimeSpan Left=default);
    sealed class Ordered(FakeNode inner,List<Ev> events,Func<bool> running):INode
    {
        void Note(Ev e){lock(events)events.Add(e);}
        public void Post(FanScene scene){Note(new("post",Scene:scene));inner.Post(scene);}
        public void Allow(string? forbidden,string? detail=null){Note(new("allow",Reason:forbidden,Running:running()));inner.Allow(forbidden,detail);}
        public void Quiet(){Note(new("quiet"));inner.Quiet();}
        public void Resume(){Note(new("resume"));inner.Resume();}
        public void Recheck()=>inner.Recheck();
        public void TakeOver()=>inner.TakeOver();
        public void Play()=>inner.Play();
        public int Count()=>inner.Count();
        public Task LetGoAsync(TimeSpan left){Note(new("letGo",Running:running(),Left:left));return inner.LetGoAsync(left);}
        public NodeSnapshot Snapshot=>inner.Snapshot;
        public event Action? Changed{add=>inner.Changed+=value;remove=>inner.Changed-=value;}
    }
    sealed class HubOrder(FakeHub inner,List<Ev> events,Func<bool> running):IHub
    {
        public void Post(Rgb[] zones)=>inner.Post(zones);
        public void SetDark(bool dark)=>inner.SetDark(dark);
        public void Allow(string? forbidden,string? detail=null){lock(events)events.Add(new("hub allow",Reason:forbidden,Running:running()));inner.Allow(forbidden,detail);}
        public void Quiet()=>inner.Quiet();
        public void Resume()=>inner.Resume();
        public void Recheck()=>inner.Recheck();
        public void RequestReading()=>inner.RequestReading();
        public Task LetGoAsync(){lock(events)events.Add(new("hub letGo",Running:running()));return inner.LetGoAsync();}
        public HubSnapshot Snapshot=>inner.Snapshot;
        public event Action? Changed{add=>inner.Changed+=value;remove=>inner.Changed-=value;}
    }

    // Review Focus: with the switch off the fans are never allowed.
    [Fact]
    public async Task With_mode_openrgb_the_fans_are_never_allowed()
    {
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Volatile.Read(ref scans)>=3);
        Assert.NotEmpty(node.Allows);
        Assert.All(node.Allows,a=>Assert.Equal("off",a.Reason));
        Assert.Equal("off",h.State.Fans!.State);
        Assert.Equal(0,node.Rechecks);
    }

    // Design 6.2 item 6: until lighting has connected once in this run the reason is starting; then holding is allowed, and the take is logged once.
    [Fact]
    public async Task Fans_with_mode_driven_holding_waits_for_the_first_connect()
    {
        SaveFans();Unlisted();
        var port=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector(),portOpen:(_,_)=>port.Task);Start(h);
        try
        {
            await Until(()=>runner.Count==1);
            await AdvanceUntil(()=>node.Allows.Count>0);
            await AdvanceUntil(()=>Volatile.Read(ref scans)>=2);
            Assert.Equal(HostStatus.Starting,h.State.Status);
            Assert.Equal(new (string?,string?)[]{("starting",null)},node.Allows);
            Assert.Equal("letGo",h.State.Fans!.State);
            Assert.Equal("starting",h.State.Fans.Reason);
        }
        finally{port.TrySetResult(true);}
        await AdvanceUntil(()=>h.State.Status==HostStatus.Running&&Allowed(node));
        Assert.Equal(new (string?,string?)[]{("starting",null),(null,null)},node.Allows);
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        Assert.Single(LogLines("fans: taking; none of the programs DeadWare looks for is running"));
        Assert.True(node.Rechecks>0);     // not held yet: the box is looked for again on slow turns
    }

    // Design 6.2: once held, the fans are kept through an OpenRGB crash and its restart.
    [Fact]
    public async Task The_fans_are_kept_while_OpenRGB_restarts()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        node.Drive();
        await AdvanceUntil(()=>h.State.Fans?.State=="driving");
        var allows=node.Allows.Count;
        runner.At(0).Exit();
        await Until(()=>h.State.Status==HostStatus.Waiting);
        await RunFor(TimeSpan.FromSeconds(2),DeviceHost.Tick);
        Assert.Equal(HostStatus.Waiting,h.State.Status);
        Assert.Equal(allows,node.Allows.Count);
        Assert.Null(LastAllow(node).Reason);
        Assert.Empty(node.LetGos);
        Assert.Equal("driving",h.State.Fans!.State);
    }

    // Design 5.9 and 6.5: dark reaches the worker only through the scene, posted on the turn of the change; an unchanged scene is never posted again.
    [Fact]
    public async Task A_scene_is_posted_on_a_settings_change_on_lights_off_and_on_idle()
    {
        var saved=new LightingSettings();saved.Fans.Mode="driven";saved.Everyday.IdleOff=true;saved.Everyday.IdleMinutes=1;
        new LightingStore(lightingPath).Save(saved);
        Unlisted();
        var signals=new FakeSignals();var input=new FakeInput();
        var node=new FakeNode();
        var h=Build(signals:signals,input:input,node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        var n=node.Posts.Count;
        Assert.True((await Send(h,new SetBrightnessRequest(40))).Ok);
        Assert.Equal(n+1,node.Posts.Count);
        Assert.False(node.Posts[^1].Dark);
        Assert.Equal(40,node.Posts[^1].PageBrightness);
        signals.Press();
        await Until(()=>!h.State.Settings.LightsOn);
        await RunFor(TimeSpan.FromSeconds(1),DeviceHost.Tick);
        Assert.Equal(n+2,node.Posts.Count);
        Assert.True(node.Posts[^1].Dark);
        signals.Press();
        await Until(()=>h.State.Settings.LightsOn);
        await RunFor(TimeSpan.FromSeconds(1),DeviceHost.Tick);
        Assert.Equal(n+3,node.Posts.Count);
        Assert.False(node.Posts[^1].Dark);
        input.Idle=60_000;
        await AdvanceUntil(()=>h.State.LightsOffReason==LightsOff.Idle);
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        Assert.Equal(n+4,node.Posts.Count);
        Assert.True(node.Posts[^1].Dark);
        Assert.Null(LastAllow(node).Reason);
    }

    // Design 5.9: Quiet at the suspend signal itself; at the wake's end the scene for after the wait is posted before Resume. Lights on: that scene is
    // lit. Waking to the lock screen with "Off when the PC is locked" on: it is dark.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task At_the_wakes_end_the_scene_comes_before_resume(bool lockScreen)
    {
        var saved=new LightingSettings();saved.Fans.Mode="driven";saved.Everyday.LockOff=true;
        new LightingStore(lightingPath).Save(saved);
        Unlisted();
        var signals=new FakeSignals();var input=new FakeInput();
        var fake=new FakeNode();var events=new List<Ev>();
        var h=Build(signals:signals,input:input,node:new Ordered(fake,events,NewestRuns),detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(fake));
        signals.Suspend();
        Assert.Equal(1,fake.Quiets);
        await AdvanceUntil(()=>LastAllow(fake).Reason=="waking");
        if(lockScreen) signals.Lock(true);
        signals.Resume();
        await AdvanceUntil(()=>fake.Resumes==1);
        await RunFor(TimeSpan.FromSeconds(1),DeviceHost.Tick);
        Assert.Equal(1,fake.Quiets);
        var seen=Copy(events);
        var quiet=seen.FindLastIndex(e=>e.Kind=="quiet");
        var resume=seen.FindIndex(e=>e.Kind=="resume");
        Assert.InRange(quiet,0,resume-1);
        var before=seen.FindLastIndex(resume,e=>e.Kind=="post");
        Assert.InRange(before,quiet+1,resume-1);
        Assert.Equal(lockScreen,seen[before].Scene!.Dark);
        // The waiting turns posted the dark scene of the wait: what comes at the wake's end is told apart from it only when lit.
        if(!lockScreen) Assert.Contains(seen.Skip(quiet).Take(before-quiet),e=>e.Kind=="post"&&e.Scene!.Dark);
    }

    // The turn's Post comes before its Allow: the first turn allowed after the first connect posts the scene the connect's rescan placed first.
    [Fact]
    public async Task A_turns_post_comes_before_its_allow()
    {
        SaveFans();Unlisted();
        var fake=new FakeNode();var events=new List<Ev>();
        var h=Build(node:new Ordered(fake,events,NewestRuns),detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(fake));
        var seen=Copy(events);
        var allowed=seen.FindIndex(e=>e.Kind=="allow"&&e.Reason is null);
        var placed=seen.FindIndex(e=>e.Kind=="post"&&e.Scene!.Point is not null);
        Assert.InRange(placed,0,allowed-1);
        Assert.DoesNotContain(seen.Skip(placed+1).Take(allowed-placed-1),e=>e.Kind=="allow");
    }

    // Final review D5 (g): every scene carries the host's epoch as its origin, so the fans' effects keep time with the desk's (design 5.9, 8.6).
    [Fact]
    public async Task Every_posted_scene_carries_the_hosts_epoch()
    {
        SaveFans();Unlisted();
        time.Advance(TimeSpan.FromSeconds(3));
        var epoch=time.GetTimestamp();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        Assert.True((await Send(h,new SetLightsOnRequest(false))).Ok);
        await AdvanceUntil(()=>node.Posts.Count>=2&&node.Posts[^1].Dark);
        Assert.All(node.Posts,p=>Assert.Equal(epoch,p.Origin));
    }

    // Design 6.5: a program that blocks lighting forbids the hub, then the fans, both while OpenRGB still runs.
    [Fact]
    public async Task A_blocking_conflict_forbids_both_before_OpenRGB_is_stopped()
    {
        SaveFans(hubMode:"driven");Unlisted();
        var events=new List<Ev>();
        var hub=new FakeHub();var node=new FakeNode();
        var h=Build(hub:new HubOrder(hub,events,NewestRuns),node:new Ordered(node,events,NewestRuns),detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub)&&Allowed(node));
        lock(conflicts)conflicts.Add(DeadLight);
        await AdvanceUntil(()=>LastAllow(node).Reason=="deadlight"&&runner.At(0).HasExited);
        var seen=Copy(events);
        var hubAt=seen.FindIndex(e=>e.Kind=="hub allow"&&e.Reason=="deadlight");
        var nodeAt=seen.FindIndex(e=>e.Kind=="allow"&&e.Reason=="deadlight");
        Assert.InRange(hubAt,0,nodeAt-1);
        Assert.True(seen[hubAt].Running);
        Assert.True(seen[nodeAt].Running);
        Assert.Equal(HostStatus.Blocked,h.State.Status);
    }

    // Outside review (Gemini) #2a (design 5.8, ruling 6, safe reading): a switch-off whose forbid has not gone out yet when another program is
    // seen sends that program's reason, not "off", so the worker stores nothing while that program runs.
    [Fact]
    public async Task A_switch_off_that_meets_another_program_sends_its_reason_not_off()
    {
        SaveFans();Unlisted();
        var (h,node,_)=await DrivenFans();
        var scan=NewHold();
        Volatile.Write(ref scanHold,scan);
        await AdvanceUntil(()=>scan.Parked);
        Volatile.Write(ref scanHold,null);
        int before=node.Allows.Count;
        Assert.True((await Send(h,new SetFanModeRequest("openrgb"))).Ok);
        builtScanner!.Names=["CorsairCpuIdService"];
        scan.Release();
        await AdvanceUntil(()=>node.Allows.Count>before);
        Assert.Equal(("corsairProgram","CorsairCpuIdService"),node.Allows[before]);
        await AdvanceUntil(()=>h.State.Fans?.State=="off");
        Assert.Equal("corsairProgram",node.Snapshot.Reason);                 // the fake let go for the program (nothing sent); a later "off" finds nothing held
        Assert.Equal("none",node.Snapshot.Sent);
    }

    // Design 6.2 item 4: a Corsair-named program forbids the fans alone; the hub is kept and lighting runs.
    [Fact]
    public async Task A_corsair_program_forbids_the_fans_and_lighting_runs()
    {
        SaveFans(hubMode:"driven");Unlisted();
        var hub=new FakeHub();var node=new FakeNode();
        var h=Build(hub:hub,node:node,detector:new HubDetector());
        builtScanner!.Names=["CorsairCpuIdService"];
        Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub)&&LastAllow(node)==("corsairProgram","CorsairCpuIdService"));
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
        Assert.Equal(("corsairProgram","CorsairCpuIdService"),LastAllow(node));
        Assert.Null(LastAllow(hub).Reason);
        Assert.Equal(HostStatus.Running,h.State.Status);
        Assert.Equal(1,runner.Count);
        Assert.Equal("corsairProgram",h.State.Fans!.Reason);
        Assert.Equal("CorsairCpuIdService",h.State.Fans.Detail);
        builtScanner.Names=[];
        await AdvanceUntil(()=>Allowed(node));
        // While held no take scan runs: the loop's own slow scan is what sees a Corsair program start.
        builtScanner.Names=["iCUEUpdater"];
        await AdvanceUntil(()=>LastAllow(node)==("corsairProgram","iCUEUpdater"));
        Assert.Null(LastAllow(hub).Reason);
        Assert.Equal(HostStatus.Running,h.State.Status);
    }

    // Ruling R30 for the fans: after a forbid (starting), holding is allowed only once a fresh scan of the node step finds nothing. Here iCUE starts
    // after the loop's last scan and before lighting connects.
    [Fact]
    public async Task The_fans_take_waits_for_a_fresh_scan()
    {
        SaveFans();Unlisted();
        var port=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector(),portOpen:(_,_)=>port.Task);Start(h);
        try
        {
            await Until(()=>runner.Count==1);
            await AdvanceUntil(()=>node.Allows.Count>0);
            Assert.Equal(1,Volatile.Read(ref scans));
            lock(conflicts)conflicts.Add(ICue);
        }
        finally{port.TrySetResult(true);}
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>node.Allows.Count>=2);
        Assert.Equal(new (string?,string?)[]{("starting",null),("icue",null)},node.Allows);
        Assert.Equal(2,Volatile.Read(ref scans));
        await AdvanceUntil(()=>h.State.Status==HostStatus.Blocked);
        lock(conflicts)conflicts.Remove(ICue);
        await AdvanceUntil(()=>Allowed(node),limit:TimeSpan.FromSeconds(60));
        Assert.Equal(new (string?,string?)[]{("starting",null),("icue",null),(null,null)},node.Allows);
    }

    // R30's scan is for a take only: fans already allowed add no scan to any turn, only the loop's slow ones (every 5 s).
    [Fact]
    public async Task Allowed_fans_add_no_scans_per_turn()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        var before=Volatile.Read(ref scans);
        await RunFor(TimeSpan.FromSeconds(20),DeviceHost.Tick);
        Assert.InRange(Volatile.Read(ref scans)-before,3,5);
        Assert.Null(LastAllow(node).Reason);
    }

    // Design 6.5: the hub's hand-back first, then the fans' with what is left of the one 1.5 s, both before OpenRGB is stopped.
    [Fact]
    public async Task Stop_hands_the_hub_back_then_the_fans_inside_one_1_5_s()=>await HubThenFans(400,1100);

    // The hub's slow hand-back leaves the fans less than 400 ms (the worker then closes without sending; NodeCore's own tests pin that).
    [Fact]
    public async Task A_hub_that_uses_up_the_limit_leaves_the_fans_with_less_than_400_ms()=>await HubThenFans(1200,300);

    async Task HubThenFans(int hubMs,int fansMs)
    {
        SaveFans(hubMode:"driven");Unlisted();
        var events=new List<Ev>();
        var hub=new FakeHub{HoldLetGo=new(TaskCreationOptions.RunContinuationsAsynchronously)};var node=new FakeNode();
        var h=Build(hub:new HubOrder(hub,events,NewestRuns),node:new Ordered(node,events,NewestRuns),detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub)&&Allowed(node));
        Assert.True((await Send(h,new StopRequest())).Ok);
        await Until(()=>hub.LetGos==1);
        await Until(()=>time.Waiting(TimeSpan.FromMilliseconds(1500)));
        Assert.Empty(node.LetGos);
        time.Advance(TimeSpan.FromMilliseconds(hubMs));
        Assert.Empty(node.LetGos);
        hub.HoldLetGo!.SetResult();
        await Until(()=>node.LetGos.Count==1);
        Assert.Equal([TimeSpan.FromMilliseconds(fansMs)],node.LetGos);
        await run!.WaitAsync(RealTimeCap);
        var seen=Copy(events);
        var hubAt=seen.FindIndex(e=>e.Kind=="hub letGo");
        var nodeAt=seen.FindIndex(e=>e.Kind=="letGo");
        Assert.InRange(hubAt,0,nodeAt-1);
        Assert.True(seen[hubAt].Running);
        Assert.True(seen[nodeAt].Running);
        Assert.True(runner.At(0).Killed);
        Assert.Empty(LogLines("fans hand-back"));
    }

    // Final review D1 (design 5.8, 6.5): a loop turn that runs while a Stop has set status Stopping but not yet cancelled the loop sends the fans no
    // forbid of its own. The worker would take such a forbid for an ordinary let-go, which inside the minute closes with nothing sent, and the stop's
    // own let-go would then find nothing held. The stop is held in its state handler, between its status and its cancel, for two slow turns.
    [Fact]
    public async Task A_turn_during_the_stop_sends_the_fans_no_forbid_before_the_stops_let_go()
    {
        SaveFans();Unlisted();
        var events=new List<Ev>();
        var node=new FakeNode{AutoLetGo=false};
        var h=Build(node:new Ordered(node,events,NewestRuns),detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        node.Drive();
        await AdvanceUntil(()=>h.State.Fans?.State=="driving");
        int from=0,counts=0,parked=0;
        using var turned=new ManualResetEventSlim(false);
        h.StateChanged+=s=>
        {
            if(s.Status!=HostStatus.Stopping||Volatile.Read(ref parked)!=0) return;
            lock(events)from=events.Count;
            counts=node.Counts;
            Volatile.Write(ref parked,1);
            turned.Wait(RealTimeCap);
        };
        var stop=Task.Run(()=>Send(h,new StopRequest()));
        await Until(()=>Volatile.Read(ref parked)==1);
        await AdvanceUntil(()=>node.Counts>=counts+2||Copy(events).Skip(from).Any(e=>e.Kind=="allow"));
        turned.Set();
        Assert.True((await stop).Ok);
        await run!.WaitAsync(RealTimeCap);
        var after=Copy(events).Skip(from).ToList();
        Assert.Contains(after,e=>e.Kind=="letGo");
        Assert.DoesNotContain(after.TakeWhile(e=>e.Kind!="letGo"),e=>e.Kind=="allow");
    }

    // Task 12 review, Minor 5: in mode openrgb the box was never held; the stop still gives the worker its let-go, which costs nothing.
    [Fact]
    public async Task A_stop_in_mode_openrgb_lets_go_of_a_box_never_held()
    {
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await StopHost(h);
        Assert.Equal([TimeSpan.FromMilliseconds(1500)],node.LetGos);
        Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
        Assert.Empty(LogLines("fans hand-back"));
        Assert.True(runner.At(0).Killed);
        Assert.Single(LogLines("host stopped"));
    }

    [Fact]
    public async Task Without_a_hub_the_fans_get_the_whole_1_5_s()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        node.Drive();
        await StopHost(h);
        Assert.Equal([TimeSpan.FromMilliseconds(1500)],node.LetGos);
        Assert.True(runner.At(0).Killed);
    }

    // Ruling P12: a hub that never hands back uses the whole 1.5 s; the fans' worker closes without sending, and the stop still writes both detectors
    // on, answers the session end and stops OpenRGB.
    [Fact]
    public async Task A_hub_that_never_hands_back_still_leaves_both_detectors_on()
    {
        SaveFans(hubMode:"driven");Unlisted();
        var file=BothDetectorsFile();
        var signals=new FakeSignals();
        var hub=new FakeHub{HoldLetGo=new(TaskCreationOptions.RunContinuationsAsynchronously)};var node=new FakeNode();
        var h=Build(signals:signals,hub:hub,node:node,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!);Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub)&&Allowed(node));
        var answer=signals.EndSession()!;
        await Until(()=>hub.LetGos==1);
        Assert.False(answer.IsCompleted);
        await Elapse(TimeSpan.FromMilliseconds(1500));
        await answer.WaitAsync(RealTimeCap);
        await run!.WaitAsync(RealTimeCap);
        Assert.Equal([TimeSpan.Zero],node.LetGos);
        Assert.Single(LogLines("fans hand-back skipped: no time left"));
        Assert.Single(LogLines("hub hand-back did not finish in time"));
        Assert.Empty(LogLines("fans hand-back failed"));
        Assert.True(KeyOn(file,"Corsair iCUE Link System Hub"));
        Assert.True(KeyOn(file,"Corsair Lighting Node Pro"));
        var lines=AllLines();
        Assert.InRange(Array.IndexOf(lines,HubAtStop),0,Array.IndexOf(lines,AnsweredLine)-1);
        Assert.InRange(Array.IndexOf(lines,NodeAtStop),0,Array.IndexOf(lines,AnsweredLine)-1);
        Assert.True(runner.At(0).Killed);
        Assert.Single(LogLines("host stopped"));
    }

    [Fact]
    public async Task Both_detectors_are_written_on_at_the_stop_before_the_session_end_answer()
    {
        SaveFans();Unlisted();
        var file=BothDetectorsFile();
        var signals=new FakeSignals();var node=new FakeNode();
        var h=Build(signals:signals,node:node,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!);Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        runner.At(0).IgnoresKill=true;        // OpenRGB's stop is held open, so the answer is seen before it
        var answer=signals.EndSession()!;
        await answer.WaitAsync(RealTimeCap);
        Assert.True(KeyOn(file,"Corsair iCUE Link System Hub"));
        Assert.True(KeyOn(file,"Corsair Lighting Node Pro"));
        var lines=AllLines();
        var answered=Array.IndexOf(lines,AnsweredLine);
        Assert.InRange(Array.IndexOf(lines,HubAtStop),0,answered-1);
        Assert.InRange(Array.IndexOf(lines,NodeAtStop),0,answered-1);
        Assert.False(runner.At(0).HasExited);
        runner.At(0).Exit();
        await run!.WaitAsync(RealTimeCap);
    }

    [Fact]
    public async Task The_session_end_with_only_the_fans_driven()
    {
        SaveFans();Unlisted();
        var signals=new FakeSignals();var node=new FakeNode();
        var h=Build(signals:signals,node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        node.Drive();
        var answer=signals.EndSession()!;
        await answer.WaitAsync(RealTimeCap);
        await run!.WaitAsync(RealTimeCap);
        Assert.Single(node.LetGos);
        Assert.Equal(1,LineCount(SessionEndLine));
        Assert.Equal(1,LineCount(AnsweredLine));
        Assert.Equal(1,LineCount("host stopped"));
    }

    // Design 6.6: the box's detector is synced from the saved mode before the first launch of the run.
    [Theory]
    [InlineData("driven",false)]
    [InlineData("openrgb",true)]
    public async Task The_box_detector_follows_the_mode_at_each_launch(string mode,bool on)
    {
        if(mode!="openrgb"){SaveFans(mode);Unlisted();}
        var h=Build(node:new FakeNode(),detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        Assert.Equal([on],NodeLaunches().Select(l=>l.Node).ToArray());
    }

    // Design 6.7: OpenRGB that still lists the box gets the one restart of the run, which serves the hub too: its Restarting forbids the hub while the
    // restart runs, and once the hub is listed as well it is not restarted again.
    [Fact]
    public async Task OpenRGB_still_listing_the_fans_gets_one_restart_for_both()
    {
        SaveFans(hubMode:"driven");
        var hub=new FakeHub();var node=new FakeNode();
        var h=Build(hub:hub,node:node,detector:new HubDetector());Start(h);
        await AdvanceUntil(()=>node.Allows.Any(a=>a.Reason=="openRgbHasIt"));
        Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
        await AdvanceUntil(()=>runner.Count==2,limit:TimeSpan.FromSeconds(60));
        // The young OpenRGB's stop waits out OpenRgbEngine.YoungStop (5 s), then the restart's backoff (4 s): 9 s. The restart is decided on the first
        // turn after the connect, while the first launch's start task is completed but not yet cleared (the loop clears it after the node step), so
        // StartOpenRgb always goes through startDue and the launch is issued on the next 500 ms turn. Measured 9 s in 12 runs (fix round 1); one
        // earlier run beside the hub gave 9.5 s, which is that next turn falling after the backoff's end. Hence one turn of slack here only.
        Assert.InRange(runner.StartedAt(1)-runner.StartedAt(0),TimeSpan.FromSeconds(4),TimeSpan.FromSeconds(10));
        await AdvanceUntil(()=>LastAllow(node)==("openRgbHasIt","restartSpent"));
        await RunLong(TimeSpan.FromSeconds(60));
        Assert.Equal(2,runner.Count);
        Assert.Single(LogLines("OpenRGB still has the fans: restarting it without"));
        Assert.Empty(LogLines("OpenRGB still has the hub"));
        Assert.Equal(("openRgbHasIt","restartSpent"),LastAllow(node));
        Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
        // Outside review (Gemini) #3, final review D2 reopened by the controller's ruling: the fans' restart spends the one restart for the hub too
        // (Restarted), but its Restarting is the fans' own, so a held hub is never forbidden while it runs (the relaunch writes the hub's detector
        // as the hub's mode says, design 6.7).
        Assert.DoesNotContain(hub.Allows,a=>a.Reason=="openRgbHasIt"&&a.Detail is null);
        Assert.Equal([false,false],NodeLaunches().Select(l=>l.Node).ToArray());
        // The hub is listed too now: the restart is spent for it as well.
        session.Reorder(l=>l.Select(c=>c.Name==FakeOpenRgbSession.OtherHub?c with{Name=FakeOpenRgbSession.OwnerHub}:c).ToList());
        await AdvanceUntil(()=>LastAllow(hub)==("openRgbHasIt","restartSpent"));
        await RunLong(TimeSpan.FromSeconds(30));
        Assert.Equal(2,runner.Count);
        Assert.Empty(LogLines("OpenRGB still has the hub"));
    }

    // Design 6.2 ("once held, the fans are kept through OpenRGB ... restarts"): the hub's stale-detector restart spends the one restart of the run
    // for both devices, but its Restarting is the hub's own: fans that are driving stay allowed through it and are never handed back.
    [Fact]
    public async Task Driving_fans_stay_held_through_a_hub_only_restart()
    {
        SaveFans(hubMode:"driven");Unlisted();
        var hub=new FakeHub();var node=new FakeNode();
        var h=Build(hub:hub,node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub)&&Allowed(node));
        node.Drive();
        await AdvanceUntil(()=>h.State.Fans?.State=="driving");
        var allows=node.Allows.Count;
        // OpenRGB now lists the hub (a detector left on): the hub's one restart runs.
        session.Reorder(l=>l.Select(c=>c.Name==FakeOpenRgbSession.OtherHub?c with{Name=FakeOpenRgbSession.OwnerHub}:c).ToList());
        await AdvanceUntil(()=>runner.Count==2,limit:TimeSpan.FromSeconds(60));
        await AdvanceUntil(()=>h.State.Status==HostStatus.Running&&LastAllow(hub)==("openRgbHasIt","restartSpent"),limit:TimeSpan.FromSeconds(60));
        await RunLong(TimeSpan.FromSeconds(20));
        Assert.Single(LogLines("OpenRGB still has the hub: restarting it without"));
        Assert.Equal(allows,node.Allows.Count);
        Assert.Null(LastAllow(node).Reason);
        Assert.Empty(node.LetGos);
        Assert.Equal("driving",h.State.Fans!.State);
        Assert.Equal(2,runner.Count);
    }

    // Design 6.2 item 7: an OpenRGB launched with the box's detector on is never held beside, whatever it has listed; the one restart follows.
    [Fact]
    public async Task An_OpenRGB_launched_with_the_box_detector_on_is_never_held_beside()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var detector=new HubDetector();
        var launches=0;
        List<(string? Reason,string? Detail)>? atSecond=null;
        Volatile.Write(ref beforeLaunch,()=>{if(++launches==1) detector.NodeOn=true;else if(launches==2) atSecond=node.Allows;});
        var h=Build(node:node,detector:detector);Start(h);
        await AdvanceUntil(()=>NodeLaunches().Count==2,limit:TimeSpan.FromSeconds(60));
        Assert.NotNull(atSecond);
        Assert.All(atSecond!,a=>Assert.NotNull(a.Reason));
        Assert.Equal("openRgbHasIt",atSecond![^1].Reason);
        Assert.Equal([true,false],NodeLaunches().Select(l=>l.Node).ToArray());
        Assert.Single(LogLines("OpenRGB still has the fans: restarting it without"));
        await AdvanceUntil(()=>h.State.Status==HostStatus.Running&&Allowed(node));
        await RunLong(TimeSpan.FromSeconds(30));
        Assert.Equal(2,runner.Count);
    }

    // Without a hub the fans' host spends the one restart itself, and the relaunched OpenRGB's connect ends it.
    [Fact]
    public async Task OpenRGB_still_listing_the_fans_without_a_hub_gets_one_restart()
    {
        SaveFans();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await AdvanceUntil(()=>runner.Count==2,limit:TimeSpan.FromSeconds(60));
        Assert.InRange(runner.StartedAt(1)-runner.StartedAt(0),TimeSpan.FromSeconds(4),TimeSpan.FromSeconds(9));
        await AdvanceUntil(()=>LastAllow(node)==("openRgbHasIt","restartSpent"));
        await RunLong(TimeSpan.FromSeconds(40));
        Assert.Equal(2,runner.Count);
        Assert.Single(LogLines("OpenRGB still has the fans: restarting it without"));
        Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
    }

    // Design 10.1: while a window is subscribed and the fans are driven the preview carries their 48 lights, also while OpenRGB is away, at most
    // every 100 ms; with no window, none.
    [Fact]
    public async Task The_preview_carries_48_lights_while_driven_and_while_OpenRGB_restarts()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());
        var frames=new List<(DateTimeOffset At,PreviewEvent Frame)>();
        h.PreviewChanged+=e=>{lock(frames)frames.Add((time.GetUtcNow(),e));};
        Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        Assert.True((await Send(h,new SubscribePreviewRequest(true))).Ok);
        node.Snapshot=new NodeSnapshot(FanStates.Driving,Clock:new FanClock(0,0,1,0),Scene:MovingScene());
        node.Raise();                           // wakes the loop, whose next wait is the fast tick
        await AdvanceUntil(()=>Copy(frames).Any(f=>f.Frame.Lights?.ContainsKey("nodepro")==true),tick:DeviceHost.FastTick);
        var entry=Copy(frames).First(f=>f.Frame.Lights?.ContainsKey("nodepro")==true).Frame.Lights!["nodepro"];
        Assert.Matches(new Regex("^[0-9A-F]{288}$"),entry);
        // The first frame is the one the subscription asked for, made by the paint tick: it carries the desk's colours and the fans' entry together.
        var first=Copy(frames)[0].Frame;
        Assert.NotEmpty(first.Colors);
        Assert.True(first.Lights?.ContainsKey("nodepro"),"the paint tick's frame lacks the fans' entry");
        runner.At(0).Exit();
        await Until(()=>h.State.Status==HostStatus.Waiting);
        lock(frames)frames.Clear();
        await Until(()=>time.Waiting(DeviceHost.FastTick));
        await RunFor(TimeSpan.FromSeconds(2),DeviceHost.FastTick);
        var away=Copy(frames);
        Assert.InRange(away.Count,10,20);
        Assert.All(away,f=>{Assert.Empty(f.Frame.Colors);Assert.Equal(["nodepro"],f.Frame.Lights!.Keys.ToArray());Assert.Equal(288,f.Frame.Lights["nodepro"].Length);});
        for(var i=1;i<away.Count;i++) Assert.True(away[i].At-away[i-1].At>=TimeSpan.FromMilliseconds(100),$"frames {i-1} and {i} came {(away[i].At-away[i-1].At).TotalMilliseconds} ms apart");
        Assert.Equal(HostStatus.Waiting,h.State.Status);
        Assert.True((await Send(h,new SubscribePreviewRequest(false))).Ok);
        await AdvanceUntil(()=>time.Waiting(DeviceHost.Tick),tick:DeviceHost.FastTick);   // the fast tick armed before it runs out first
        lock(frames)frames.Clear();
        await RunFor(TimeSpan.FromSeconds(1),DeviceHost.Tick);
        Assert.Empty(Copy(frames));
    }

    // Design 10.1: a driven, moving scene with a window subscribed takes the fast tick without a session; a still one, or no window, the 500 ms one.
    [Fact]
    public async Task The_fast_tick_follows_a_moving_driven_scene()
    {
        SaveFans();Unlisted();
        var port=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector(),portOpen:(_,_)=>port.Task);Start(h);
        try
        {
            await Until(()=>runner.Count==1);
            await AdvanceUntil(()=>node.Allows.Count>0);   // the forbid (starting) is in, so the fake's own let-go cannot end the driving below
            node.Snapshot=new NodeSnapshot(FanStates.Driving,Clock:new FanClock(0,0,1,0),Scene:MovingScene());
            node.Raise();
            await RunFor(TimeSpan.FromSeconds(1),DeviceHost.Tick);
            Assert.False(time.Waiting(DeviceHost.FastTick));         // no window yet
            Assert.True((await Send(h,new SubscribePreviewRequest(true))).Ok);
            await AdvanceUntil(()=>time.Waiting(DeviceHost.FastTick));
            await RunFor(TimeSpan.FromSeconds(1),DeviceHost.FastTick);
            Assert.NotEqual(HostStatus.Running,h.State.Status);
            node.Snapshot=node.Snapshot with{Scene=StillScene()};
            node.Raise();
            await AdvanceUntil(()=>time.Waiting(DeviceHost.Tick),tick:DeviceHost.FastTick);
            await RunFor(TimeSpan.FromSeconds(1),DeviceHost.Tick);
            Assert.False(time.Waiting(DeviceHost.FastTick));
        }
        finally{port.TrySetResult(true);}
    }

    [Fact]
    public async Task The_state_carries_the_fans_view()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        Assert.Equal("own",h.State.Devices.Single(d=>d.Key=="nodepro").Fans);
        node.Drive();
        await AdvanceUntil(()=>h.State.Fans?.State=="driving");
        Assert.Equal(new FanView("driving"),h.State.Fans);
        await AdvanceUntil(()=>h.State.Devices.Single(d=>d.Key=="nodepro").Fans=="driven",limit:TimeSpan.FromSeconds(1));
        lock(conflicts)conflicts.Add(ICue);
        await AdvanceUntil(()=>h.State.Fans?.State=="letGo");
        Assert.Equal(new FanView("letGo","icue",null,"chosen","none"),h.State.Fans);   // final review D10: the worker sends nothing for another program
    }

    // A changed snapshot raises one state; the turns after it, with nothing changed, raise none.
    [Fact]
    public async Task A_new_snapshot_raises_a_state_once()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        var states=Recorded(h);
        node.Snapshot=new NodeSnapshot(FanStates.LetGo,FanReasons.ICue,Holds:FanHolds.Chosen,Sent:"none");
        node.Raise();
        await AdvanceUntil(()=>Copy(states).Count>0);
        await RunFor(TimeSpan.FromSeconds(5),DeviceHost.Tick);    // ten turns
        var seen=Copy(states);
        Assert.Single(seen);
        Assert.Equal("icue",seen[0].Fans!.Reason);
    }

    // Ruling P8: the worker's Changed wakes the loop, so the state follows before the fake clock moves.
    [Fact]
    public async Task A_snapshot_change_wakes_the_loop()
    {
        SaveFans();Unlisted();
        var node=new FakeNode();
        var h=Build(node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        await RunFor(TimeSpan.FromSeconds(1),DeviceHost.Tick);
        var states=Recorded(h);
        await Until(()=>time.Waiting(DeviceHost.Tick));
        var at=time.GetUtcNow();
        node.Snapshot=new NodeSnapshot(FanStates.LetGo,FanReasons.Silent);
        node.Raise();
        await Until(()=>Copy(states).Any(s=>s.Fans?.Reason=="silent"));
        Assert.Equal(at,time.GetUtcNow());
    }

    // Design 6.9, 10.5: a 0.23 user's colours and tuning saved under the box's serial|location key are copied once under nodepro; the old ones stay.
    [Fact]
    public async Task The_fans_colours_are_copied_once_from_the_old_key()
    {
        var old=LightingKeys.Device("SERIAL-7",@"HID: \\?\HID#FAKE-4");
        var seed=new LightingSettings();
        seed.ZoneColors[LightingKeys.Zone(old,0)]=new ZoneColorEntry{Color="#445566",ZoneName="Corsair Channel 1"};
        seed.Devices[old]=new DeviceTuning{Brightness=60,Mode=new DeviceMode{Kind="wave",Speed=40}};
        new LightingStore(lightingPath).Save(seed);
        var h=Build(node:new FakeNode(),detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await RunFor(TimeSpan.FromSeconds(11),DeviceHost.Tick);
        var saved=new LightingStore(lightingPath).Load().Settings;
        Assert.Equal("#445566",saved.ZoneColors["nodepro#0"].Color);
        Assert.Equal("#445566",saved.ZoneColors[LightingKeys.Zone(old,0)].Color);
        Assert.Equal(60,saved.Devices["nodepro"].Brightness);
        Assert.Null(saved.Devices["nodepro"].Mode);
        Assert.Equal(60,saved.Devices[old].Brightness);
        Assert.Equal(1,LogCount("fans settings copied to nodepro"));
        Assert.Equal("#445566",h.State.Devices.Single(d=>d.Key=="nodepro").Zones[0].Color);
    }

    // ---- Lighting 6, Task 13: setFanMode and the fans' take-over (design 6.3, 6.4, 6.8), the effect, colour, stored-choice and play requests.
    const string FansStartedLine="fans mode change: OpenRGB started without the fans",FansStoppedLine="fans mode change: OpenRGB stopped",
        FansSlowLine="fans hand-back is taking longer than 1.5 s",FansSettledOn="fans mode settled: openrgb -> driven";
    const string CantTake="DeadWare can't take the front fans yet: ",SeeBelow=". See below for what to do, then try again.";

    // OpenRGB lists the box only when it was launched with the box's detector on, as 1.0rc3 does.
    void NodeFollowsDetector(HubDetector detector)
    {
        var with=session.Controllers;
        var without=with.Where(c=>c.Name!=NodePro).Select((c,i)=>c with{Index=i}).ToList();
        Volatile.Write(ref beforeLaunch,()=>session.Controllers=detector.NodeOn?with:without);
    }
    // A host with FakeNode (seen through wrap when given) and a detector, started; OpenRGB lists the box only when launched with its detector on.
    (DeviceHost H,FakeNode Node,HubDetector Detector) FansHost(Func<FakeNode,INode>? wrap=null,FakeSignals? signals=null,string configDir="",IHub? hub=null)
    {
        var node=new FakeNode();
        var detector=new HubDetector();
        NodeFollowsDetector(detector);
        var h=Build(node:wrap is null?node:wrap(node),detector:detector,signals:signals,input:signals is null?null:new FakeInput(),configDir:configDir,hub:hub);
        Start(h);
        return (h,node,detector);
    }
    async Task FansOn(DeviceHost h)
    {
        await Until(()=>h.State.Status==HostStatus.Running);
        Assert.True((await Send(h,new SetFanModeRequest("driven"))).Ok);
    }
    // Saved driven, held and driving.
    async Task<(DeviceHost H,FakeNode Node,HubDetector Detector)> DrivenFans(FakeSignals? signals=null,string configDir="")
    {
        var r=FansHost(signals:signals,configDir:configDir);
        await Until(()=>r.H.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(r.Node));
        r.Node.Drive();
        await AdvanceUntil(()=>r.H.State.Fans?.State=="driving");
        return r;
    }
    // What reached the fans, in order, with whether the newest fake OpenRGB still ran: takeOver, resume and allow.
    sealed class Noted(FakeNode inner,List<Ev> events,Func<bool> running):INode
    {
        void Note(Ev e){lock(events)events.Add(e);}
        public void Post(FanScene scene)=>inner.Post(scene);
        public void Allow(string? forbidden,string? detail=null){Note(new("allow",Reason:forbidden,Running:running()));inner.Allow(forbidden,detail);}
        public void Quiet()=>inner.Quiet();
        public void Resume(){Note(new("resume",Running:running()));inner.Resume();}
        public void Recheck()=>inner.Recheck();
        public void TakeOver(){Note(new("takeOver",Running:running()));inner.TakeOver();}
        public void Play()=>inner.Play();
        public int Count()=>inner.Count();
        public Task LetGoAsync(TimeSpan left)=>inner.LetGoAsync(left);
        public NodeSnapshot Snapshot=>inner.Snapshot;
        public event Action? Changed{add=>inner.Changed+=value;remove=>inner.Changed-=value;}
    }
    // A fans host whose conflict scan the test writes (a scan that fails, or one that notes the scanning thread).
    DeviceHost BuildNodeScanned(INode node,Func<int?,IReadOnlyList<LightingConflict>> scan)
    {
        var engine=new OpenRgbEngine(exe,@"C:\cfg\openrgb",runner,(_,_)=>Task.FromResult(true),time,log);
        built=engine;
        var options=new HostOptions(exe,"",lightingPath,Path.Combine(dir,"logs"),false,"S-1-5-21-1",1);
        return host=new DeviceHost(options,new LightingStore(lightingPath),engine,()=>session,new Scanner(scan),time,log,node:node,detector:new HubDetector());
    }

    // Design 6.3: judged from the last scan and the host's facts, never a fresh scan; the reasons in the red line's words.
    [Theory]
    [InlineData("icue")]
    [InlineData("corsair")]
    [InlineData("noBox")]
    [InlineData("twoBoxes")]
    [InlineData("blocked")]
    [InlineData("version7")]
    [InlineData("noLock")]
    [InlineData("suspended")]
    public async Task Set_fan_mode_driven_is_refused_with_its_reasons(string why)
    {
        var signals=new FakeSignals();
        DeviceHost h;FakeNode node;
        if(why=="blocked")
        {
            node=new FakeNode();
            h=BuildNodeScanned(node,_=>{Interlocked.Increment(ref scans);throw new InvalidOperationException("scan broke");});Start(h);
            await Until(()=>h.State.Status==HostStatus.Blocked);
        }
        else
        {
            if(why=="noBox") Unlisted();
            if(why=="twoBoxes") AddDevice("SERIAL-9",NodePro,1);
            if(why=="version7") File.WriteAllText(lightingPath,"{\"Version\":7}");
            (h,node,_)=FansHost(signals:signals);
            await Until(()=>h.State.Status==HostStatus.Running);
            if(why=="icue"){lock(conflicts)conflicts.Add(ICue);await AdvanceUntil(()=>h.State.Status==HostStatus.Blocked);}
            if(why=="corsair")
            {
                builtScanner!.Names=["CorsairCpuIdService"];
                var n=Volatile.Read(ref scans);
                await AdvanceUntil(()=>Volatile.Read(ref scans)>=n+2);
            }
            if(why=="suspended") signals.Suspend();
            if(why=="noLock") node.Snapshot=node.Snapshot with{State="letGo",Reason="noLock"};
        }
        var reply=await Send(h,new SetFanModeRequest("driven"));
        Assert.False(reply.Ok);
        var expected=why switch
        {
            "icue"=>CantTake+"iCUE is running"+SeeBelow,
            "corsair"=>CantTake+"a Corsair program is running (CorsairCpuIdService)"+SeeBelow,
            "noBox"=>CantTake+"the fans' box was not found"+SeeBelow,
            "twoBoxes"=>CantTake+"this PC has more than one Lighting Node Pro"+SeeBelow,
            "blocked"=>CantTake+"lighting is not running"+SeeBelow,
            "version7"=>CantTake+"DeadWare can't save its lighting settings"+SeeBelow,
            "noLock"=>CantTake+"DeadWare can't use the lock Corsair programs share"+SeeBelow,
            _=>"hub busy",
        };
        Assert.Equal(expected,reply.Error);
        Assert.Equal("off",h.State.Fans!.State);
        Assert.Equal(0,node.TakeOvers);
        if(why!="suspended") Assert.Single(LogLines("fans mode change refused: "+expected));
    }

    // Ruling P11, the take-over's own count: in mode openrgb OpenRGB lists one box, so the request is accepted; the Scan step's count of the boxes
    // Windows lists (two) ends it with the same reason. Here after a switch-off, so the mode was driven before.
    [Fact]
    public async Task A_second_box_seen_by_the_take_overs_own_count_ends_it()
    {
        SaveFans();
        var (h,node,detector)=await DrivenFans();
        Assert.True((await Send(h,new SetFanModeRequest("openrgb"))).Ok);
        await AdvanceUntil(()=>h.State.Fans?.State=="off"&&NodeLaunches().Count==2);
        node.Boxes=2;
        Assert.True((await Send(h,new SetFanModeRequest("driven"))).Ok);
        await AdvanceUntil(()=>h.State.Fans?.Problem=="twoBoxes");
        Assert.Equal("off",h.State.Fans!.State);
        Assert.Single(LogLines("fans take-over interrupted: this PC has more than one Lighting Node Pro"));
        Assert.Equal(0,node.TakeOvers);
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        Assert.Equal(2,runner.Count);
        Assert.False(runner.At(1).Killed);
        Assert.True(detector.NodeOn);
    }

    // Design 6.8: one change at a time; the hub's take-over refuses the fans' switch both ways.
    [Fact]
    public async Task Set_fan_mode_is_refused_while_the_hubs_change_runs()
    {
        UseOwnerRig();
        var hub=new FakeHub();var node=new FakeNode();
        var h=Build(hub:hub,node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        PlaceReading(hub);
        Assert.True((await Send(h,new SetHubModeRequest("driven",hub.Snapshot.Read))).Ok);
        Assert.Equal("switching",h.State.Hub!.State);
        Assert.Equal("hub busy",(await Send(h,new SetFanModeRequest("driven"))).Error);
        Assert.Equal("hub busy",(await Send(h,new SetFanModeRequest("openrgb"))).Error);
        Assert.Equal("off",h.State.Fans!.State);
        Assert.Equal(0,node.TakeOvers);
    }

    [Fact]
    public async Task Set_hub_mode_and_read_hub_are_refused_while_the_fans_change_runs()
    {
        UseOwnerRig();
        var hub=new FakeHub();var node=new FakeNode();
        var h=Build(hub:hub,node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        PlaceReading(hub);
        Assert.True((await Send(h,new SetFanModeRequest("driven"))).Ok);
        Assert.Equal("switching",h.State.Fans!.State);
        Assert.Equal("hub busy",(await Send(h,new SetHubModeRequest("driven",hub.Snapshot.Read))).Error);
        Assert.Equal("hub busy",(await Send(h,new ReadHubRequest())).Error);
        Assert.Equal(0,hub.ReadingRequests);
        Assert.Equal("off",h.State.Hub!.State);
    }

    // Design 6.3 (ruling of 2026-11-28, third round): a store a moment ago is no reason to refuse; the take-over's take declares at once.
    [Fact]
    public async Task A_switch_on_a_moment_after_a_switch_off_is_accepted()
    {
        SaveFans();
        var (h,node,_)=await DrivenFans();
        Assert.True((await Send(h,new SetFanModeRequest("openrgb"))).Ok);
        // The switch-off's full hand-back stored a moment ago; OpenRGB is back, listing the box.
        await AdvanceUntil(()=>h.State.Fans?.State=="off"&&h.State.Status==HostStatus.Running&&h.State.Devices.Any(d=>d.Key=="nodepro"));
        Assert.True((await Send(h,new SetFanModeRequest("driven"))).Ok);
        Assert.Equal("switching",h.State.Fans!.State);
        await AdvanceUntil(()=>node.TakeOvers==1);
    }

    // A request runs synchronously on the thread that sends it, so a scan on that thread during the call is a scan by the request.
    [Fact]
    public async Task Fan_requests_never_scan()
    {
        var node=new FakeNode();
        var asking=-1;var scannedAsking=0;
        var h=BuildNodeScanned(node,pid=>
        {
            Interlocked.Increment(ref scans);
            if(Volatile.Read(ref asking)==Environment.CurrentManagedThreadId) Interlocked.Increment(ref scannedAsking);
            return LightingConflicts.Find(runner.Live(),pid).ToList();
        });
        Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        Reply Ask(HostMessage m)
        {
            Volatile.Write(ref asking,Environment.CurrentManagedThreadId);
            try{var t=h.HandleAsync(m);Assert.True(t.IsCompleted);return Assert.IsType<Reply>(t.Result);}
            finally{Volatile.Write(ref asking,-1);}
        }
        var before=Volatile.Read(ref scans);
        Assert.Equal("bad fan mode",Ask(new SetFanModeRequest("stopped")).Error);
        Assert.True(Ask(new SetFanEffectRequest("gears",new(){["n"]="3"})).Ok);
        Assert.True(Ask(new SetFanColorRequest(0,"#112233")).Ok);
        Assert.True(Ask(new SetFanStoredRequest("rainbow")).Ok);
        Assert.Equal("fans not playing",Ask(new PlayFansRequest()).Error);
        Assert.True(Ask(new SetFanModeRequest("driven")).Ok);
        Assert.Equal("hub busy",Ask(new SetFanModeRequest("openrgb")).Error);
        Assert.Equal(0,Volatile.Read(ref scannedAsking));
        Assert.Equal(before,Volatile.Read(ref scans));
    }

    // Ruling P9: the take waits, at most GoneLimit (10 s) from the stop, until the stopped OpenRGB is no longer listed. Gone at 4 s: the take follows.
    // Still listed at 10 s: a back-out with openRgbHasIt, which neither runs nor spends the stale-detector restart.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_take_waits_for_the_stopped_OpenRGB_to_go(bool goes)
    {
        var (h,node,detector)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        runner.At(0).StaysListed=true;
        try
        {
            await FansOn(h);
            await AdvanceUntil(()=>LogLines(FansStoppedLine).Length==1);
            var stopped=time.GetUtcNow();
            Assert.True(runner.At(0).HasExited);
            if(goes)
            {
                await AdvanceUntil(()=>time.GetUtcNow()-stopped>=TimeSpan.FromSeconds(4));
                Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
                Assert.Equal("switching",h.State.Fans!.State);
                Assert.Null(h.State.Fans.Problem);
                runner.At(0).StaysListed=false;
                await AdvanceUntil(()=>Allowed(node));
                Assert.InRange(time.GetUtcNow()-stopped,TimeSpan.FromSeconds(4),TimeSpan.FromSeconds(5));
                node.Drive();
                await AdvanceUntil(()=>LogLines(FansStartedLine).Length==1&&runner.Count==2);
                Assert.Empty(LogLines("fans take-over interrupted"));
            }
            else
            {
                await AdvanceUntil(()=>h.State.Fans?.Problem=="openRgbHasIt");
                Assert.InRange(time.GetUtcNow()-stopped,TimeSpan.FromSeconds(10),TimeSpan.FromSeconds(12));
                Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
                Assert.Single(LogLines("fans take-over interrupted: OpenRGB still has the fans"));
                Assert.Empty(LogLines("OpenRGB still has the fans: restarting it without"));
                Assert.DoesNotContain(node.Allows,a=>a.Detail=="restartSpent");
                Assert.Equal(1,runner.Count);
                Assert.DoesNotContain("\"Fans\"",FileText());
            }
        }
        finally{runner.At(0).StaysListed=false;}
        if(!goes)
        {
            await AdvanceUntil(()=>runner.Count==2&&h.State.Status==HostStatus.Running);
            Assert.True(NodeLaunches()[^1].Node);
            Assert.True(detector.NodeOn);
        }
    }

    // Design 6.3 and the binding fact of Task 12: OpenRGB has exited and the worker was told TakeOver (then Resume) before the first Allow(null), so
    // the take-over's declaration is exempt from the minute; OpenRGB starts again without the box only after the fake drives.
    [Fact]
    public async Task A_take_over_stops_OpenRGB_before_the_take_and_starts_it_without_the_fans()
    {
        var events=new List<Ev>();
        var (h,node,_)=FansHost(wrap:f=>new Noted(f,events,NewestRuns));
        var states=Recorded(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        var from=Copy(states).Count;
        await FansOn(h);
        await AdvanceUntil(()=>Allowed(node));
        Assert.True(runner.At(0).HasExited);
        var seen=Copy(events);
        var allowed=seen.FindIndex(e=>e.Kind=="allow"&&e.Reason is null);
        Assert.False(seen[allowed].Running);
        Assert.Equal(1,seen.Count(e=>e.Kind=="takeOver"));
        Assert.Equal(1,seen.Count(e=>e.Kind=="resume"));
        Assert.InRange(seen.FindIndex(e=>e.Kind=="takeOver"),0,allowed-1);
        Assert.InRange(seen.FindIndex(e=>e.Kind=="resume"),0,allowed-1);
        Assert.Equal(1,node.TakeOvers);
        Assert.Equal(1,node.Resumes);
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        Assert.Single(NodeLaunches());
        Assert.Equal("switching",h.State.Fans!.State);
        node.Drive();
        await AdvanceUntil(()=>NodeLaunches().Count==2);
        Assert.Equal([true,false],NodeLaunches().Select(l=>l.Node).ToArray());
        await AdvanceUntil(()=>h.State.Fans?.State=="driving");
        var shown=Copy(states).Skip(from).Select(s=>s.Fans!.State).ToList();
        var other=shown.FindIndex(s=>s!="switching");
        Assert.True(other>0);
        Assert.Equal("driving",shown[other]);
        Assert.Single(LogLines(FansStartedLine));
        Assert.Null(LastAllow(node).Reason);
    }

    // A worker that does not hold the box shows each forbid it applies as a let-go; the forbid of the StopOpenRgb turn may show only after the stop.
    // That is no answer of the worker's: the take goes on.
    [Fact]
    public async Task A_forbid_the_worker_shows_late_is_no_answer_in_the_take()
    {
        var (h,node,_)=FansHost();
        await FansOn(h);
        await AdvanceUntil(()=>LogLines(FansStoppedLine).Length==1);
        node.Snapshot=node.Snapshot with{State="letGo",Reason="openRgbHasIt"};
        node.Raise();
        await AdvanceUntil(()=>Allowed(node));
        await RunFor(TimeSpan.FromSeconds(2),DeviceHost.Tick);
        Assert.Equal("switching",h.State.Fans!.State);
        Assert.Null(h.State.Fans.Problem);
        node.Drive();
        await AdvanceUntil(()=>LogLines(FansSettledOn).Length==1);
        Assert.Empty(LogLines("fans take-over interrupted"));
    }

    // Design 6.3 item 4: driven is saved once the first picture was accepted, never before.
    [Fact]
    public async Task Driven_is_saved_only_after_the_first_picture()
    {
        var (h,node,_)=FansHost();
        var states=Recorded(h);
        await FansOn(h);
        await AdvanceUntil(()=>Allowed(node));
        await RunFor(TimeSpan.FromSeconds(3),DeviceHost.Tick);
        Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.Empty(LogLines(FansSettledOn));
        node.Drive();
        await AdvanceUntil(()=>LogLines(FansSettledOn).Length==1);
        var text=FileText();
        Assert.Contains("\"Mode\": \"driven\"",text);
        Assert.Contains("\"Version\": 6",text);
        Assert.Equal("driven",h.State.Settings.Fans.Mode);
        // The settled mode is stated at once, while the switch still shows switching (until OpenRGB's start is issued).
        await AdvanceUntil(()=>Copy(states).Any(s=>s.Fans?.State=="driving"));
        Assert.Contains(Copy(states),s=>s.Settings.Fans.Mode=="driven"&&s.Fans!.State=="switching");
    }

    // Design 6.3 item 6: a take-over cut short saves nothing, ends in openrgb and brings OpenRGB back with the box's detector on, unless a blocking
    // conflict holds lighting (here iCUE, found by the Scan step's fresh scan, before anything was stopped).
    [Theory]
    [InlineData("scan icue","icue")]
    [InlineData("take silent","silent")]
    [InlineData("take nothing","silent")]
    [InlineData("take still listed","openRgbHasIt")]
    public async Task A_fans_interruption_at_each_step_saves_nothing_and_ends_in_openrgb(string row,string problem)
    {
        var (h,node,detector)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        if(row=="take still listed") runner.At(0).StaysListed=true;
        int launches;
        DateTimeOffset? letGoAt=null;
        try
        {
            await FansOn(h);
            if(row=="scan icue"){lock(conflicts)conflicts.Add(ICue);launches=1;}
            else
            {
                await AdvanceUntil(()=>LogLines(FansStoppedLine).Length==1);
                if(row=="take silent")
                {
                    await AdvanceUntil(()=>Allowed(node));
                    node.Snapshot=node.Snapshot with{State="letGo",Reason="silent"};
                    node.Raise();
                    letGoAt=time.GetUtcNow();
                }
                launches=2;
            }
            await AdvanceUntil(()=>h.State.Fans?.Problem==problem);
            // The worker's let-go is the answer at once, not the take's 10 s limit.
            if(letGoAt is{} at) Assert.InRange(time.GetUtcNow()-at,TimeSpan.Zero,TimeSpan.FromSeconds(2));
        }
        finally{runner.At(0).StaysListed=false;}
        Assert.Equal("off",h.State.Fans!.State);
        Assert.Single(LogLines("fans take-over interrupted: "));
        if(row=="scan icue") Assert.Empty(LogLines(FansStoppedLine));
        await AdvanceUntil(()=>NodeLaunches().Count==launches);
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        Assert.Equal(launches,NodeLaunches().Count);
        Assert.True(NodeLaunches()[^1].Node);
        Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.Equal("openrgb",h.State.Settings.Fans.Mode);
        Assert.Equal("off",h.State.Fans!.State);
        Assert.Equal(problem,h.State.Fans.Problem);
        Assert.True(detector.NodeOn);
        Assert.NotNull(LastAllow(node).Reason);
        Assert.Empty(LogLines("OpenRGB still has the fans: restarting it without"));
        Assert.Empty(LogLines(FansSettledOn));
    }

    // "OpenRGB still has the fans" during the take is an interruption like any other (design 6.3 item 6, 6.8). On the host the take begins only after
    // OpenRGB's deliberate stop, whose service reset clears the listing, so it is driven here through the machine itself.
    [Fact]
    public void OpenRGB_listing_the_fans_during_the_take_backs_out()
    {
        var node=new FakeNode();
        var nodeHost=new NodeHost(node,null,time,log);
        nodeHost.Boxes=1;
        var t=new NodeTakeover(nodeHost,time,log);
        var ask=new NodeAsk(false,true,FanModes.OpenRgb,[],[],false,true,1,false,false,false);
        Assert.Null(t.SetMode("driven",ask));
        var facts=new NodeFacts(FanModes.Driven,false,false,true,true,HostStatus.Running,[],[],false,false,false);
        var fans=new FanSettings();
        NodeTurn Turn(NodeFacts f,bool scanned=false)=>new(node.Snapshot,f,scanned,FanModes.OpenRgb,false,fans);
        bool Never(FanSettings _,string __)=>throw new InvalidOperationException("nothing is settled");
        Assert.Equal(HubChore.None,t.Turn(Turn(facts,true),Never));
        Assert.Equal(NodeStep.StopOpenRgb,t.Step);
        Assert.Equal(HubChore.StopOpenRgb,t.Turn(Turn(facts),Never));
        t.Stopped(true);
        Assert.Equal(NodeStep.Take,t.Step);
        Assert.Equal(HubChore.None,t.Turn(Turn(facts with{OpenRgbListsFans=true}),Never));
        Assert.Equal(NodeStep.BackOut,t.Step);
        Assert.Equal("openRgbHasIt",nodeHost.Force);
        nodeHost.Allow(nodeHost.Force);                              // the host's Allow of that turn; the fake acknowledges it at once
        Assert.Equal(HubChore.Restart,t.Turn(Turn(facts with{Mode=FanModes.OpenRgb}),Never));
        Assert.True(t.Issued());
        Assert.False(nodeHost.Switching);
        Assert.False(nodeHost.Taking);
        Assert.Null(nodeHost.Force);
        Assert.Equal("openRgbHasIt",nodeHost.Problem);
        Assert.Single(LogLines("fans take-over interrupted: OpenRGB still has the fans"));
    }

    // Ruling R31's shape for the fans: the wait for the worker counts only once the Allow that forbids has been sent. Here the worker's let-go comes
    // on the turn the take was allowed, and its forbid is not sent yet: nothing more happens until it is.
    [Fact]
    public void A_back_out_waits_for_its_forbid_to_be_sent()
    {
        var node=new FakeNode();
        var nodeHost=new NodeHost(node,null,time,log){Boxes=1};
        var t=new NodeTakeover(nodeHost,time,log);
        Assert.Null(t.SetMode("driven",new NodeAsk(false,true,FanModes.OpenRgb,[],[],false,true,1,false,false,false)));
        var facts=new NodeFacts(FanModes.Driven,false,false,true,true,HostStatus.Running,[],[],false,false,false);
        NodeTurn Turn()=>new(node.Snapshot,facts,true,FanModes.OpenRgb,false,new FanSettings());
        bool Never(FanSettings _,string __)=>throw new InvalidOperationException("nothing is settled");
        t.Turn(Turn(),Never);
        Assert.Equal(HubChore.StopOpenRgb,t.Turn(Turn(),Never));
        t.Stopped(true);
        nodeHost.Allow(null);                                        // the take is allowed
        node.Snapshot=node.Snapshot with{State=FanStates.LetGo,Reason=FanReasons.Silent};
        Assert.Equal(HubChore.None,t.Turn(Turn(),Never));
        Assert.Equal(NodeStep.BackOut,t.Step);
        Assert.Equal(HubChore.None,t.Turn(Turn(),Never));           // the forbid is not sent yet
        Assert.False(t.Issued());
        Assert.True(nodeHost.Switching);
        nodeHost.Allow(nodeHost.Force);
        Assert.Equal(HubChore.Restart,t.Turn(Turn(),Never));
        Assert.True(t.Issued());
        Assert.Equal("silent",nodeHost.Problem);
    }

    // Quiet during the take reads as asleep; the restart waits for the wake's end (an OpenRGB launch is kept out of suspend and the wake's wait).
    [Fact]
    public async Task A_suspend_during_the_fans_take_backs_out_and_restarts_after_the_wake()
    {
        var signals=new FakeSignals();
        var (h,node,detector)=FansHost(signals:signals);
        await FansOn(h);
        await AdvanceUntil(()=>Allowed(node));
        signals.Suspend();
        await AdvanceUntil(()=>node.Allows.Any(a=>a.Reason=="asleep"));
        await RunFor(TimeSpan.FromSeconds(5),DeviceHost.Tick);
        Assert.Single(NodeLaunches());
        signals.Resume();
        await Until(()=>LogLines(" resume").Length>=1);
        await RunFor(TimeSpan.FromSeconds(9),DeviceHost.Tick);
        Assert.Single(NodeLaunches());
        await AdvanceUntil(()=>NodeLaunches().Count==2);
        Assert.True(NodeLaunches()[^1].Node);
        await AdvanceUntil(()=>h.State.Fans?.Problem=="asleep");
        Assert.Single(LogLines("fans take-over interrupted: the PC went to sleep"));
        Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.True(detector.NodeOn);
    }

    // Ruling P18: a stop that cannot end OpenRGB backs out with noLighting and its own line.
    [Fact]
    public async Task A_fans_stop_that_cannot_end_OpenRGB_backs_out()
    {
        var (h,node,_)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        runner.At(0).IgnoresKill=true;
        try
        {
            await FansOn(h);
            await AdvanceUntil(()=>runner.At(0).Killed);
            await Elapse(TimeSpan.FromSeconds(5));
            await AdvanceUntil(()=>h.State.Fans?.Problem=="noLighting");
            Assert.DoesNotContain(node.Allows,a=>a.Reason is null);
            Assert.Single(LogLines("fans take-over interrupted: OpenRGB did not exit"));
            Assert.Empty(LogLines(FansStoppedLine));
            Assert.DoesNotContain("\"Fans\"",FileText());
            Assert.Equal("off",h.State.Fans!.State);
            await AdvanceUntil(()=>LogLines("OpenRGB did not exit: DeadWare did not start it again").Length==1);
            await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
            Assert.Equal(1,runner.Count);
        }
        finally{runner.At(0).Exit();}
        await AdvanceUntil(()=>runner.Count==2&&h.State.Status==HostStatus.Running);
        Assert.True(NodeLaunches()[^1].Node);
    }

    // A Stop always wins: in the take it waits for nothing but the hand-back, saves nothing and starts nothing; both detectors go back on.
    [Fact]
    public async Task A_stop_during_a_fans_take_over_is_not_held_up()
    {
        var file=BothDetectorsFile();
        var (h,node,_)=FansHost(configDir:Path.GetDirectoryName(file)!);
        await FansOn(h);
        await AdvanceUntil(()=>LogLines(FansStoppedLine).Length==1);
        await StopHost(h);
        Assert.Single(node.LetGos);
        Assert.Equal(1,runner.Count);
        Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.True(KeyOn(file,"Corsair iCUE Link System Hub"));
        Assert.True(KeyOn(file,"Corsair Lighting Node Pro"));
        Assert.Empty(LogLines("fans mode settled"));
        Assert.Empty(LogLines("fans take-over interrupted"));
    }

    // A Stop that lands in the middle of a turn of the take-over (here while its fresh scan runs): the machine does nothing more.
    [Fact]
    public async Task A_stop_during_the_fans_take_overs_scan_does_nothing_more()
    {
        var (h,node,_)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        var scan=NewHold();
        Volatile.Write(ref scanHold,scan);
        Assert.True((await Send(h,new SetFanModeRequest("driven"))).Ok);
        await AdvanceUntil(()=>scan.Parked);
        Volatile.Write(ref scanHold,null);
        Assert.True((await Send(h,new StopRequest())).Ok);
        scan.Release();
        await run!.WaitAsync(RealTimeCap);
        Assert.Empty(LogLines("fans take-over interrupted"));
        Assert.Empty(LogLines(FansStoppedLine));
        Assert.Equal(0,node.TakeOvers);
        Assert.Single(node.LetGos);
        Assert.Equal([true],NodeLaunches().Select(l=>l.Node).ToArray());
        Assert.DoesNotContain("\"Fans\"",FileText());
    }

    // Switching off and backing out wait for the worker to let go, however long it takes; at 1.5 s they only log, once.
    [Theory]
    [InlineData("switchOff")]
    [InlineData("backOut")]
    public async Task A_slow_fans_let_go_is_waited_for_and_never_overlapped(string row)
    {
        if(row=="switchOff") SaveFans();
        var (h,node,detector)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        if(row=="switchOff")
        {
            await AdvanceUntil(()=>Allowed(node));
            node.Drive();
            await AdvanceUntil(()=>h.State.Fans?.State=="driving");
            node.AutoLetGo=false;
            Assert.True((await Send(h,new SetFanModeRequest("openrgb"))).Ok);
            await AdvanceUntil(()=>LastAllow(node).Reason=="off");
        }
        else
        {
            await FansOn(h);
            await AdvanceUntil(()=>Allowed(node));
            node.AutoLetGo=false;
            var n=LogLines("conflicts: ").Length;
            lock(conflicts)conflicts.Add(LegacyService);
            await AdvanceUntil(()=>LogLines("conflicts: ").Length>n);
            // The worker drives from the same turn on which the take-over sees the service: the interruption wins.
            node.Snapshot=node.Snapshot with{State="driving",Clock=new FanClock(0,0,1,0)};
            await AdvanceUntil(()=>LastAllow(node).Reason=="service");
        }
        var launches=NodeLaunches();
        var count=runner.Count;
        await RunFor(TimeSpan.FromSeconds(5),DeviceHost.Tick);
        Assert.Single(LogLines(FansSlowLine));
        Assert.Equal(launches,NodeLaunches());
        Assert.Equal(count,runner.Count);
        // Switching off: the OpenRGB that runs is not restarted yet. Backing out: the take-over stopped it, and none is started yet.
        if(row=="switchOff") Assert.False(runner.At(count-1).Killed);
        else Assert.True(runner.At(count-1).HasExited);
        Assert.Equal("driving",node.Snapshot.State);
        Assert.Equal("switching",h.State.Fans!.State);
        if(row=="switchOff") Assert.Contains("\"Mode\": \"driven\"",FileText());
        else Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.False(detector.NodeOn);
        node.Snapshot=node.Snapshot with{State="letGo",Reason=row=="switchOff"?"off":"service"};
        node.Raise();
        await AdvanceUntil(()=>NodeLaunches().Count==launches.Count+1);
        Assert.True(NodeLaunches()[^1].Node);
        Assert.True(runner.At(count-1).Killed);
        Assert.DoesNotContain("\"Fans\"",FileText());
        await AdvanceUntil(()=>h.State.Fans?.State=="off");
        Assert.Single(LogLines(FansSlowLine));
        Assert.Equal(row=="switchOff"?null:"service",h.State.Fans!.Problem);
    }

    // Design 6.3 item 6 with ruling P10: a take spans several steps, during which the snapshot is not yet driving while the port is open. The back-out
    // waits until the worker has applied the forbid (Seen caught up with the Allows sent) and closed the box.
    [Fact]
    public async Task A_back_out_during_a_take_waits_for_the_port_to_close()
    {
        var (h,node,detector)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        node.HoldSeen=true;
        await FansOn(h);
        await AdvanceUntil(()=>Allowed(node));
        node.Snapshot=node.Snapshot with{State="letGo",Reason="starting",PortOpen=true};   // a take under way: a moment's wait, never a back-out
        node.Raise();
        await AdvanceUntil(()=>LastAllow(node).Reason=="silent");                         // nothing for 10 s
        await RunFor(TimeSpan.FromSeconds(3),DeviceHost.Tick);
        Assert.Single(NodeLaunches());
        Assert.False(detector.NodeOn);
        Assert.Equal("switching",h.State.Fans!.State);
        Assert.True(node.Snapshot.Seen<node.Allows.Count);
        // The port closed but the forbid not yet applied: still none.
        node.PortOpen=false;
        node.Raise();
        await RunFor(TimeSpan.FromSeconds(3),DeviceHost.Tick);
        Assert.Single(NodeLaunches());
        Assert.False(detector.NodeOn);
        // The forbid applied, the port open again (a take's unit under way): still none.
        node.Snapshot=node.Snapshot with{Seen=node.Allows.Count,PortOpen=true};
        node.Raise();
        await RunFor(TimeSpan.FromSeconds(3),DeviceHost.Tick);
        Assert.Single(NodeLaunches());
        Assert.False(detector.NodeOn);
        Assert.Equal("switching",h.State.Fans!.State);
        node.PortOpen=false;
        node.Raise();
        await AdvanceUntil(()=>NodeLaunches().Count==2);
        Assert.True(NodeLaunches()[^1].Node);
        await AdvanceUntil(()=>h.State.Fans?.Problem=="silent");
        Assert.True(detector.NodeOn);
        Assert.DoesNotContain("\"Fans\"",FileText());
    }

    // Design 6.8: neither device's "OpenRGB still has it" restart runs, or is spent, while either device's change runs. Each change is held open by
    // a let-go that does not come (a switch-off), while OpenRGB, still running, starts listing the other device; once the change ends the restart
    // runs, so it was not spent.
    [Theory]
    [InlineData("hub")]
    [InlineData("fans")]
    public async Task Neither_devices_stale_detector_restart_runs_while_either_change_runs(string changing)
    {
        SaveFans(hubMode:"driven");
        var box=session.Controllers.First(c=>c.Name==NodePro);
        Unlisted();
        var hub=new FakeHub();var node=new FakeNode();
        var h=Build(hub:hub,node:node,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub)&&Allowed(node));
        hub.Drive(time);node.Drive();
        await AdvanceUntil(()=>h.State.Hub?.State=="driving"&&h.State.Fans?.State=="driving");
        string otherLine;
        if(changing=="hub")
        {
            hub.AutoLetGo=false;
            Assert.True((await Send(h,new SetHubModeRequest("openrgb"))).Ok);
            await AdvanceUntil(()=>LastAllow(hub).Reason=="off");
            session.Reorder(l=>[..l,box]);
            await AdvanceUntil(()=>LastAllow(node)==("openRgbHasIt",null));
            otherLine="OpenRGB still has the fans: restarting it without";
        }
        else
        {
            node.AutoLetGo=false;
            Assert.True((await Send(h,new SetFanModeRequest("openrgb"))).Ok);
            await AdvanceUntil(()=>LastAllow(node).Reason=="off");
            session.Reorder(l=>l.Select(c=>c.Name==FakeOpenRgbSession.OtherHub?c with{Name=FakeOpenRgbSession.OwnerHub}:c).ToList());
            await AdvanceUntil(()=>LastAllow(hub)==("openRgbHasIt",null));
            otherLine="OpenRGB still has the hub: restarting it without";
        }
        await RunFor(TimeSpan.FromSeconds(10),DeviceHost.Tick);
        Assert.Empty(LogLines("restarting it without"));
        Assert.Equal(1,runner.Count);
        Assert.Equal(changing=="hub"?"switching":"letGo",h.State.Hub!.State);
        Assert.Equal(changing=="fans"?"switching":"letGo",h.State.Fans!.State);
        if(changing=="hub"){hub.Snapshot=hub.Snapshot with{State="letGo",Reason="off",SoftwareAt=0};hub.Raise();}
        else{node.Snapshot=node.Snapshot with{State="letGo",Reason="off"};node.Raise();}
        await AdvanceUntil(()=>LogLines(otherLine).Length==1,limit:TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task Switching_the_fans_off_hands_back_saves_openrgb_and_restarts_with_the_detector_on()
    {
        File.WriteAllText(lightingPath,"{\"Version\":6,\"Fans\":{\"Mode\":\"driven\",\"Effect\":\"gears\"}}");
        var (h,node,detector)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        node.Drive();
        await AdvanceUntil(()=>h.State.Fans?.State=="driving");
        Assert.Equal([false],NodeLaunches().Select(l=>l.Node).ToArray());
        Assert.True((await Send(h,new SetFanModeRequest("openrgb"))).Ok);
        Assert.Equal("switching",h.State.Fans!.State);
        await AdvanceUntil(()=>h.State.Fans?.State=="off"&&NodeLaunches().Count==2);
        Assert.Equal("off",LastAllow(node).Reason);
        Assert.Equal("letGo",node.Snapshot.State);
        Assert.Equal([false,true],NodeLaunches().Select(l=>l.Node).ToArray());
        Assert.True(runner.At(0).Killed);
        var text=FileText();
        Assert.Contains("\"Fans\"",text);
        Assert.Contains("\"Effect\": \"gears\"",text);
        Assert.DoesNotContain("\"Mode\": \"driven\"",text);
        Assert.InRange((int)JsonNode.Parse(text)!["Version"]!,1,5);
        Assert.Equal("gears",h.State.Settings.Fans.Effect);
        Assert.True(detector.NodeOn);
        Assert.Single(LogLines("fans mode settled: driven -> openrgb"));
        Assert.Null(h.State.Fans!.Problem);
    }

    [Fact]
    public async Task Set_fan_effect_saves_only_values_that_differ()
    {
        var (h,node,_)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        var posts=node.Posts.Count;
        Assert.True((await Send(h,new SetFanEffectRequest("gears",new(){["speed"]="50",["n"]="3",["tail"]="50"}))).Ok);
        var fans=JsonNode.Parse(FileText())!["Fans"]!;
        Assert.Equal("gears",(string)fans["Effect"]!);
        Assert.Equal("{\"gears\":{\"n\":\"3\"}}",fans["Settings"]!.ToJsonString());
        Assert.Equal(posts+1,node.Posts.Count);
        Assert.Equal("gears",node.Posts[^1].Effect);
        Assert.Equal("3",node.Posts[^1].Settings["n"]);
        // Null settings keep the saved ones.
        Assert.True((await Send(h,new SetFanEffectRequest("scanner",null))).Ok);
        Assert.True((await Send(h,new SetFanEffectRequest("gears",null))).Ok);
        Assert.Equal("{\"gears\":{\"n\":\"3\"}}",JsonNode.Parse(FileText())!["Fans"]!["Settings"]!.ToJsonString());
    }

    [Theory]
    [InlineData("effect ripple","bad fan effect")]
    [InlineData("speed 101","bad fan effect")]
    [InlineData("fan 3","bad fan color")]
    [InlineData("colour red","bad fan color")]
    [InlineData("choice off","bad fan stored")]
    public async Task Bad_fan_requests_are_refused(string row,string code)
    {
        var (h,node,_)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        var posts=node.Posts.Count;
        HostMessage m=row switch
        {
            "effect ripple"=>new SetFanEffectRequest("ripple",null),
            "speed 101"=>new SetFanEffectRequest("gears",new(){["speed"]="101"}),
            "fan 3"=>new SetFanColorRequest(3,"#112233"),
            "colour red"=>new SetFanColorRequest(0,"red"),
            _=>new SetFanStoredRequest("off"),
        };
        var reply=await Send(h,m);
        Assert.Equal((false,code),(reply.Ok,reply.Error));
        Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.True(Fans.IsDefault(h.State.Settings.Fans));
        Assert.Equal(posts,node.Posts.Count);
    }

    [Fact]
    public async Task Set_fan_color_null_puts_it_back()
    {
        var (h,node,_)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        Assert.True((await Send(h,new SetFanColorRequest(1,"#C77DFF"))).Ok);
        Assert.Equal([null,"#C77DFF",null],h.State.Settings.Fans.OwnColors);
        Assert.Contains("#C77DFF",FileText());
        Assert.Equal(new Rgb(0xC7,0x7D,0xFF),node.Posts[^1].Own[1]);
        Assert.True((await Send(h,new SetFanColorRequest(1,null))).Ok);
        Assert.Equal([null,null,null],h.State.Settings.Fans.OwnColors);
        Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.Null(node.Posts[^1].Own[1]);
        Assert.True((await Send(h,new SetFanStoredRequest("rainbow"))).Ok);
        Assert.Equal("rainbow",JsonNode.Parse(FileText())!["Fans"]!["WhenLetGo"]!.GetValue<string>());
    }

    // Ruling P1: an effect whose stored values all equal the catalogue's defaults leaves no inner dictionary, so no Fans member is written.
    [Fact]
    public async Task Set_fan_effect_back_to_defaults_leaves_no_fans_member()
    {
        var (h,_,_)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        Assert.True((await Send(h,new SetFanEffectRequest("gears",new(){["n"]="3"}))).Ok);
        Assert.Contains("\"Fans\"",FileText());
        Assert.True((await Send(h,new SetFanEffectRequest("gears",new(){["speed"]="50",["n"]="2",["tail"]="50"}))).Ok);
        Assert.True((await Send(h,new SetFanEffectRequest("follow",null))).Ok);
        Assert.DoesNotContain("\"Fans\"",FileText());
        Assert.Empty(h.State.Settings.Fans.Settings);
    }

    [Fact]
    public async Task Play_fans_needs_driving_and_first_light()
    {
        SaveFans();
        var (h,node,_)=FansHost();
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(node));
        Assert.True((await Send(h,new SetFanEffectRequest("firstLight",null))).Ok);
        Assert.Equal("fans not playing",(await Send(h,new PlayFansRequest())).Error);
        node.Drive();
        await AdvanceUntil(()=>h.State.Fans?.State=="driving");
        Assert.True((await Send(h,new SetFanEffectRequest("gears",null))).Ok);
        Assert.Equal("fans not playing",(await Send(h,new PlayFansRequest())).Error);
        Assert.Equal(0,node.Plays);
        Assert.True((await Send(h,new SetFanEffectRequest("firstLight",null))).Ok);
        var text=FileText();
        Assert.True((await Send(h,new PlayFansRequest())).Ok);
        Assert.Equal(1,node.Plays);
        Assert.Equal(text,FileText());
    }
}
