using System.Text.RegularExpressions;
using DeadWare.Core;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 6, Task 12 (ruling P22): the host's computations for the front fans, against FakeNode on fake time.
public sealed class NodeHostTests:IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory("dw-nodehost").FullName;
    readonly HostLog log;
    readonly FakeTimeProvider time=new();
    readonly FakeNode node=new();
    public NodeHostTests(){log=new HostLog(dir);}
    public void Dispose(){log.Dispose();try{Directory.Delete(dir,true);}catch{}}
    string[] Lines(string contains)
    {
        var path=Path.Combine(dir,"devices.log");
        if(!File.Exists(path)) return [];
        using var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        using var r=new StreamReader(fs);
        return r.ReadToEnd().Split('\n').Where(l=>l.Contains(contains)).ToArray();
    }
    NodeHost Host(HubDetector? detector=null)=>new(node,detector,time,log);
    static LightingSettings Settings(string effect=FanEffectCatalogue.Scanner,bool on=true)
    {
        var s=new LightingSettings{LightsOn=on,Brightness=70,DefaultColor="#112233"};
        s.Fans.Mode=FanModes.Driven;s.Fans.Effect=effect;
        return s;
    }
    static readonly FanMap Swapped=FanMap.From([new(0,2,90,false,150,false),new(1,1,90,true,150,true),new(2,0,0,false,30,false)]);
    static NodeSnapshot Driving(FanScene scene)=>new(FanStates.Driving,Clock:new FanClock(0,0,1,0),Scene:scene);
    static string Expected(FanScene scene,FanClock clock,double now)
        =>string.Concat(FanEffects.Frame(scene,FanClocks.T(clock,now),now,FanClocks.Fade(clock,now)).Select(c=>FanBytes.Shown(c)).Select(c=>$"{c.R:X2}{c.G:X2}{c.B:X2}"));

    [Fact]
    public void Scene_is_what_FanScenes_builds()
    {
        var host=Host();
        foreach(var on in new[]{true,false})
        {
            var s=Settings(on:on);
            var fans=FanIdentity.Device();
            var built=FanScenes.Build(s,fans,Swapped,12345);
            var scene=host.Scene(s,fans,Swapped,12345);
            Assert.True(FanScenes.Same(built,scene));
            Assert.Equal(!on,scene.Dark);
            Assert.False(FanScenes.Same(FanScenes.Build(s,fans,FanMap.Default,12345),scene));
        }
    }

    [Fact]
    public void Preview_is_48_lights_at_most_every_100_ms()
    {
        var host=Host();
        var scene=FanScenes.Build(Settings(),FanIdentity.Device(),FanMap.Default,0);
        var snap=Driving(scene);
        var first=host.Preview(snap,1000);
        Assert.NotNull(first);
        Assert.Equal(288,first!.Length);
        Assert.Matches(new Regex("^[0-9A-F]{288}$"),first);
        Assert.Equal(Expected(scene,snap.Clock!,1000),first);
        Assert.Null(host.Preview(snap,1099));
        var third=host.Preview(snap,1100);
        Assert.Equal(288,third!.Length);
        Assert.Equal(Expected(scene,snap.Clock!,1100),third);
        Assert.Null(host.Preview(snap with{State=FanStates.LetGo},5000));
        Assert.Null(host.Preview(snap with{Clock=null},6000));
        Assert.Null(host.Preview(snap with{Scene=null},7000));
        // A dark scene draws black.
        var dark=FanScenes.Build(Settings(on:false),FanIdentity.Device(),FanMap.Default,0);
        Assert.Equal(new string('0',288),host.Preview(Driving(dark),8000));
    }

    [Fact]
    public void Allow_sends_only_a_change_and_logs_the_take()
    {
        var host=Host();
        host.Allow("starting");host.Allow("starting");
        host.Allow(null);host.Allow(null,"ignored");
        host.Allow("corsairProgram","CorsairCpuIdService");host.Allow("corsairProgram","iCUEUpdater");
        Assert.Equal([("starting",null),(null,null),("corsairProgram","CorsairCpuIdService"),("corsairProgram","iCUEUpdater")],node.Allows);
        Assert.Equal(4,host.SentAllows);
        Assert.Single(Lines("fans: taking; none of the programs DeadWare looks for is running"));
        Assert.False(host.Allowing);
        host.Allow(null);
        Assert.True(host.Allowing);
    }

    [Fact]
    public void Post_sends_only_a_different_scene()
    {
        var host=Host();
        host.Post(FanScenes.Build(Settings(),null,FanMap.Default,0));
        host.Post(FanScenes.Build(Settings(),null,FanMap.Default,0));
        host.Post(FanScenes.Build(Settings(on:false),null,FanMap.Default,0));
        Assert.Equal([false,true],node.Posts.Select(p=>p.Dark).ToArray());
    }

    [Fact]
    public void Mode_view_driving_and_the_detector_follow_the_settings()
    {
        var detector=new HubDetector();
        var host=Host(detector);
        var openrgb=new LightingSettings();
        var driven=Settings();
        Assert.Null(host.Driving(openrgb));
        host.SyncDetector(openrgb);Assert.True(detector.NodeOn);
        host.SyncDetector(driven);Assert.False(detector.NodeOn);
        Assert.Equal(new FanView("off"),host.View(openrgb,("icue",null)));
        Assert.Equal(new FanView("letGo","starting"),host.View(driven,(null,null)));
        Assert.Equal(new FanView("letGo","icue"),host.View(driven,("icue",null)));
        Assert.False(host.Driving(driven));
        node.Snapshot=new NodeSnapshot(FanStates.LetGo,"silent",Holds:FanHolds.Black,Sent:"full");
        host.Problem="noBox";
        Assert.Equal(new FanView("letGo","silent",null,"black","full","noBox"),host.View(driven,(null,null)));
        node.Snapshot=new NodeSnapshot(FanStates.LetGo,"icue",Holds:FanHolds.Chosen,Sent:"none");    // final review D10: Sent is the worker's, never a fixed "full"
        Assert.Equal(new FanView("letGo","icue",null,"chosen","none","noBox"),host.View(driven,(null,null)));
        node.Drive();
        Assert.Equal("driving",host.View(driven,("icue",null)).State);
        Assert.True(host.Driving(driven));
        host.Taking=true;
        Assert.Equal("driven",host.Mode(openrgb));
        host.SyncDetector(openrgb);Assert.False(detector.NodeOn);
        host.Switching=true;
        Assert.Equal("switching",host.View(driven,(null,null)).State);
    }

    [Fact]
    public async Task Let_go_is_bounded_by_what_is_left()
    {
        var host=Host();
        Assert.False(await host.LetGoAsync(TimeSpan.Zero));
        Assert.Single(Lines("fans hand-back skipped: no time left"));
        Assert.True(await host.LetGoAsync(TimeSpan.FromMilliseconds(700)));
        node.HoldLetGo=new(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting=host.LetGoAsync(TimeSpan.FromMilliseconds(300));
        Assert.False(waiting.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.False(waiting.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.False(await waiting.WaitAsync(Waits.RealTimeCap));
        Assert.Single(Lines("fans hand-back did not finish in time"));
        Assert.Equal([TimeSpan.Zero,TimeSpan.FromMilliseconds(700),TimeSpan.FromMilliseconds(300)],node.LetGos);
    }
}
