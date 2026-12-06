using DeadWare.Core;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 6, Task 12: when the front fans may be held (design 6.2). One row per rule, in order; each row also breaks the rules after it, so the
// first failing condition must give the reason.
public sealed class NodeHoldTests
{
    static readonly LightingConflict ICue=new(ConflictKind.ICue,"iCUE is running.",true),
        Service=new(ConflictKind.CorsairService,"A Corsair device service is running.",true),
        Legacy=new(ConflictKind.LegacyCorsairService,"The Corsair service is running.",false),
        DeadLight=new(ConflictKind.DeadLight,"DeadLight is running.",true),
        Foreign=new(ConflictKind.ForeignOpenRgb,"Another OpenRGB is running.",true);

    // All well: mode driven, lighting running and connected once, nothing found, nothing listed.
    static NodeFacts Well=>new("driven",false,false,true,true,HostStatus.Running,[],[],false,false,false);

    static NodeFacts Facts(string row)=>row switch
    {
        "openrgb"=>Well with{Mode="openrgb",Stopping=true,Quiet=true,Conflicts=[ICue]},
        "stopping"=>Well with{Stopping=true,Quiet=true,Conflicts=[ICue]},
        "quiet"=>Well with{Quiet=true,Conflicts=[ICue],ScanFailed=true},
        "icue"=>Well with{Conflicts=[ICue],CorsairNames=["CorsairCpuIdService"],ScanFailed=true,EngineActive=false},
        "icue with deadlight"=>Well with{Conflicts=[DeadLight,ICue]},
        "icue with service"=>Well with{Conflicts=[Legacy,Service,ICue]},
        "service"=>Well with{Conflicts=[Foreign,Service,DeadLight],CorsairNames=["CorsairCpuIdService"]},
        "legacy service"=>Well with{Conflicts=[Foreign,Legacy]},
        "deadlight"=>Well with{Conflicts=[Foreign,DeadLight],ScanFailed=true},
        "other openrgb"=>Well with{Conflicts=[Foreign],CorsairNames=["CorsairCpuIdService"],ScanFailed=true},
        "corsair program"=>Well with{CorsairNames=["CorsairCpuIdService","iCUEUpdater"],ScanFailed=true,ConnectedOnce=false},
        "corsair program alone"=>Well with{CorsairNames=["CorsairCpuIdService"]},
        "scan failed"=>Well with{ScanFailed=true,ConnectedOnce=false,LaunchedWithFans=true},
        "engine not active"=>Well with{EngineActive=false,ConnectedOnce=false},
        "blocked"=>Well with{Status=HostStatus.Blocked,ConnectedOnce=false},
        "openrgb missing"=>Well with{Status=HostStatus.OpenRgbMissing,LaunchedWithFans=true},
        "openrgb failed"=>Well with{Status=HostStatus.OpenRgbFailed,OpenRgbListsFans=true},
        "never connected"=>Well with{ConnectedOnce=false,Status=HostStatus.Starting,LaunchedWithFans=true,OpenRgbListsFans=true},
        "launched with fans, nothing listed"=>Well with{LaunchedWithFans=true},
        "launched with fans, restart spent"=>Well with{LaunchedWithFans=true,RestartSpent=true},
        "listed"=>Well with{OpenRgbListsFans=true},
        "listed, restart spent"=>Well with{OpenRgbListsFans=true,RestartSpent=true},
        "leftover"=>Well with{Leftover=true},
        "waiting"=>Well with{Status=HostStatus.Waiting},
        "starting"=>Well with{Status=HostStatus.Starting},
        "running"=>Well,
        "running, restart spent"=>Well with{RestartSpent=true},
        _=>throw new ArgumentException(row),
    };

    [Theory]
    [InlineData("openrgb","off",null)]
    [InlineData("stopping","noLighting",null)]
    [InlineData("quiet","waking",null)]
    [InlineData("icue","icue",null)]
    [InlineData("icue with deadlight","icue",null)]
    [InlineData("icue with service","icue",null)]
    [InlineData("service","service",null)]
    [InlineData("legacy service","service",null)]
    [InlineData("deadlight","deadlight",null)]
    [InlineData("other openrgb","otherOpenRgb",null)]
    [InlineData("corsair program","corsairProgram","CorsairCpuIdService")]
    [InlineData("corsair program alone","corsairProgram","CorsairCpuIdService")]
    [InlineData("scan failed","noLighting",null)]
    [InlineData("engine not active","noLighting",null)]
    [InlineData("blocked","noLighting",null)]
    [InlineData("openrgb missing","noLighting",null)]
    [InlineData("openrgb failed","noLighting",null)]
    [InlineData("never connected","starting",null)]
    [InlineData("launched with fans, nothing listed","openRgbHasIt",null)]
    [InlineData("launched with fans, restart spent","openRgbHasIt","restartSpent")]
    [InlineData("listed","openRgbHasIt",null)]
    [InlineData("listed, restart spent","openRgbHasIt","restartSpent")]
    [InlineData("leftover","openRgbHasIt",null)]
    [InlineData("waiting",null,null)]
    [InlineData("starting",null,null)]
    [InlineData("running",null,null)]
    [InlineData("running, restart spent",null,null)]
    public void The_first_failing_condition_gives_the_reason(string row,string? reason,string? detail)
        =>Assert.Equal((reason,detail),NodeHold.Why(Facts(row)));

    // Ruling P9: the OpenRGB the take-over stopped, still listed, forbids the take.
    [Fact]
    public void A_leftover_openrgb_forbids_the_take()
        =>Assert.Equal(("openRgbHasIt",(string?)null),NodeHold.Why(Well with{Leftover=true}));

    // Design 6.2 item 4: the Corsair-named programs are the fans' rule alone; the hub and lighting go on.
    [Fact]
    public void A_corsair_named_program_forbids_the_fans_only()
    {
        Assert.Equal(("corsairProgram",(string?)"CorsairCpuIdService"),NodeHold.Why(Well with{CorsairNames=["CorsairCpuIdService"]}));
        var hub=new HubFacts("driven",false,false,true,true,HostStatus.Running,[],false,false,false);
        Assert.Equal(((string?)null,(string?)null),HubHold.Why(hub));
        var found=LightingConflicts.Find([new RunningProcess(7,"CorsairCpuIdService",null,new DateTime(2026,12,6))],null).ToList();
        Assert.DoesNotContain(found,c=>c.BlocksLighting);
        Assert.Equal(["CorsairCpuIdService"],LightingConflicts.CorsairNamed([new RunningProcess(7,"CorsairCpuIdService",null,new DateTime(2026,12,6))]));
    }
}
