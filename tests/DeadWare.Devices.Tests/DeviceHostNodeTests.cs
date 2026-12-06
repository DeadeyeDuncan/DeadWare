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
        // As the brief has it, the fans' restart is spent through the hub's Restarted and Restarting, so a held hub is forbidden while it runs
        // (task 12 review, Important 1, hub half: left for the owner to rule on).
        Assert.Contains(hub.Allows,a=>a==("openRgbHasIt",null));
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
        Assert.Equal(new FanView("letGo","icue",null,"chosen","full"),h.State.Fans);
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
}
