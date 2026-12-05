using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

// Lighting 6, Task 4: the fans' box under one fixed key, and the one copy of its old entries.
public class FanIdentityTests
{
    const string Old=@"SERIAL-7|HID: \?\HID#FAKE-9";

    [Fact]
    public void The_listing_device()
    {
        var d=FanIdentity.Device();
        Assert.Equal("nodepro",d.Key);
        Assert.Equal("Corsair Lighting Node Pro",d.Name);
        Assert.Equal(4,d.Type);
        var z=Assert.Single(d.Zones);
        Assert.Equal((0,"Corsair Channel 1",48),(z.Index,z.Name,z.LedCount));
        Assert.Equal(["Direct"],d.Modes);
        Assert.Equal(0,d.ActiveMode);
    }

    [Fact]
    public void The_constants_are_these_words()
    {
        Assert.Equal(("nodepro","Corsair Lighting Node Pro","Corsair Channel 1",4,48),(FanIdentity.Key,FanIdentity.Name,FanIdentity.ZoneName,FanIdentity.Type,FanIdentity.Lights));
    }

    [Fact]
    public void Is_matches_exactly()
    {
        Assert.True(FanIdentity.Is("Corsair Lighting Node Pro"));
        Assert.False(FanIdentity.Is("corsair lighting node pro"));
        Assert.False(FanIdentity.Is("Corsair Lighting Node Pro (test)"));
        Assert.False(FanIdentity.Is(null));
    }

    static LightingSettings Rig()
    {
        var s=new LightingSettings();
        s.ZoneColors[LightingKeys.Zone(Old,0)]=new ZoneColorEntry{Color="#112233",ZoneName="Corsair Channel 1"};
        s.Devices[Old]=new DeviceTuning{Brightness=70,Mode=new DeviceMode{Kind="wave",Speed=30}};
        return s;
    }

    [Fact]
    public void Adopt_copies_once_and_keeps_the_old_entries()
    {
        var s=Rig();
        Assert.True(FanIdentity.CanAdopt(s,Old));
        Assert.True(FanIdentity.Adopt(s,Old));
        Assert.Equal("#112233",s.ZoneColors["nodepro#0"].Color);
        Assert.Equal("Corsair Channel 1",s.ZoneColors["nodepro#0"].ZoneName);
        Assert.Equal(70,s.Devices["nodepro"].Brightness);
        Assert.Null(s.Devices["nodepro"].Mode);
        Assert.Equal("#112233",s.ZoneColors[LightingKeys.Zone(Old,0)].Color);
        Assert.Equal(70,s.Devices[Old].Brightness);
        Assert.Equal("wave",s.Devices[Old].Mode!.Kind);
        Assert.Equal(2,s.ZoneColors.Count);Assert.Equal(2,s.Devices.Count);
        Assert.False(FanIdentity.CanAdopt(s,Old));
        Assert.False(FanIdentity.Adopt(s,Old));
        Assert.Equal(2,s.ZoneColors.Count);Assert.Equal(2,s.Devices.Count);
    }

    [Fact]
    public void Adopt_copies_the_zones_alone_when_nodepro_has_a_tuning()
    {
        var s=Rig();s.Devices["nodepro"]=new DeviceTuning{Brightness=20};
        Assert.True(FanIdentity.CanAdopt(s,Old));
        Assert.True(FanIdentity.Adopt(s,Old));
        Assert.Equal("#112233",s.ZoneColors["nodepro#0"].Color);
        Assert.Equal(20,s.Devices["nodepro"].Brightness);
    }

    [Fact]
    public void Adopt_copies_the_tuning_alone_when_nodepro_has_a_zone_colour()
    {
        var s=Rig();s.ZoneColors["nodepro#0"]=new ZoneColorEntry{Color="#ABCDEF",ZoneName="Corsair Channel 1"};
        Assert.True(FanIdentity.Adopt(s,Old));
        Assert.Equal("#ABCDEF",s.ZoneColors["nodepro#0"].Color);
        Assert.Equal(70,s.Devices["nodepro"].Brightness);
    }

    [Fact]
    public void Adopt_leaves_an_existing_nodepro_alone()
    {
        var s=Rig();
        s.ZoneColors["nodepro#0"]=new ZoneColorEntry{Color="#ABCDEF",ZoneName="Corsair Channel 1"};
        s.Devices["nodepro"]=new DeviceTuning{Brightness=20};
        Assert.False(FanIdentity.CanAdopt(s,Old));
        Assert.False(FanIdentity.Adopt(s,Old));
        Assert.Equal("#ABCDEF",s.ZoneColors["nodepro#0"].Color);
        Assert.Equal(20,s.Devices["nodepro"].Brightness);
    }

    [Fact]
    public void Adopt_does_nothing_without_an_old_key_or_with_its_own()
    {
        var s=Rig();
        Assert.False(FanIdentity.CanAdopt(s,null));Assert.False(FanIdentity.Adopt(s,null));
        Assert.False(FanIdentity.CanAdopt(s,"nodepro"));Assert.False(FanIdentity.Adopt(s,"nodepro"));
        Assert.False(FanIdentity.CanAdopt(s,"SERIAL-0|elsewhere"));
        Assert.Single(s.ZoneColors);Assert.Single(s.Devices);
    }

    [Fact]
    public void A_tuning_with_only_a_mode_is_not_copied()
    {
        var s=new LightingSettings();s.Devices[Old]=new DeviceTuning{Mode=new DeviceMode{Kind="wave",Speed=30}};
        Assert.False(FanIdentity.CanAdopt(s,Old));
        Assert.False(FanIdentity.Adopt(s,Old));
        Assert.False(s.Devices.ContainsKey("nodepro"));
    }

    [Fact]
    public void The_copy_does_not_share_objects_with_the_old_entry()
    {
        var s=Rig();s.Devices[Old].Correction=new DeviceCorrection{R=90,G=100,B=80};
        FanIdentity.Adopt(s,Old);
        Assert.NotSame(s.Devices[Old],s.Devices["nodepro"]);
        Assert.NotSame(s.Devices[Old].Correction,s.Devices["nodepro"].Correction);
        Assert.Equal(80,s.Devices["nodepro"].Correction!.B);
    }

    [Fact]
    public void Every_zone_of_the_old_key_is_copied()
    {
        var s=Rig();s.ZoneColors[LightingKeys.Zone(Old,1)]=new ZoneColorEntry{Color="#445566",ZoneName="Second"};
        FanIdentity.Adopt(s,Old);
        Assert.Equal("#445566",s.ZoneColors["nodepro#1"].Color);
        Assert.Equal("Second",s.ZoneColors["nodepro#1"].ZoneName);
    }
}
