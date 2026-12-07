using DeadWare.Core;
using DeadWare.Devices;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DeadWare.Devices.Tests;

public sealed class LightingDeviceServiceTests : IDisposable
{
    readonly string dir=Path.Combine(Path.GetTempPath(),"dw-svc-"+Guid.NewGuid().ToString("N"));
    readonly FakeTimeProvider time=new();
    readonly FakeOpenRgbSession session=FakeOpenRgbSession.FromFixture();
    readonly HostLog log;
    readonly LightingDeviceService svc;
    public LightingDeviceServiceTests(){log=new HostLog(dir);svc=new(session,time,log);svc.Rescan();}
    public void Dispose(){driver?.Dispose();log.Dispose();try{Directory.Delete(dir,true);}catch{}}

    int IndexOf(string serial)=>session.Controllers.First(c=>c.Serial==serial).Index;
    const string Dram="SERIAL-1",Hid="SERIAL-4",Node="SERIAL-7";
    void Ms(int ms)=>time.Advance(TimeSpan.FromMilliseconds(ms));

    [Fact] public void Rescan_builds_keys_from_serial_and_location()
    {
        Assert.Equal(8,svc.Devices.Count);
        Assert.Equal(LightingKeys.Device("SERIAL-1","I2C: FAKE-1"),svc.Devices[0].Key);
        Assert.Equal("nodepro",svc.Devices[6].Key);   // Lighting 6: the one Node Pro is listed under the fans' fixed key
        Assert.False(svc.Rescan());
    }
    [Fact] public void Direct_device_switches_mode_once_then_only_updates_leds()
    {
        var s=new LightingSettings();
        session.Controllers[3]=session.Controllers[3] with{ActiveMode=2};svc.Rescan();
        svc.Paint(s);Ms(500);svc.Paint(s);Ms(500);svc.Paint(s);
        Assert.Equal(0,Assert.Single(session.Modes,m=>m.Index==3).Mode);
        Assert.Equal(3,session.Leds.Count(l=>l.Index==3));
        Assert.DoesNotContain(session.Modes,m=>m.Index==0);
    }
    [Fact] public void Node_Pro_gets_rainbow_wave_by_name_and_no_led_writes()
    {
        var s=new LightingSettings();var node=IndexOf(Node);var modes=session.Controllers[node].Modes.ToList();
        svc.Paint(s);Ms(1000);svc.Paint(s);
        var m=Assert.Single(session.Modes,x=>x.Index==node);
        Assert.Equal(modes.IndexOf("Rainbow Wave"),m.Mode);
        Assert.Empty(m.Colors??[]);
        s.LightsOn=false;svc.Paint(s);svc.Paint(s);
        var all=session.Modes.Where(x=>x.Index==node).ToList();
        Assert.Equal(2,all.Count);
        Assert.Equal(modes.IndexOf("Static"),all[1].Mode);
        Assert.Equal([Rgb.Black],all[1].Colors!);
        s.LightsOn=true;svc.Paint(s);
        Assert.Equal(3,session.Modes.Count(x=>x.Index==node));
        Assert.DoesNotContain(session.Leds,l=>l.Index==node);
    }
    [Fact] public void Unchanged_frame_is_not_resent_before_400ms_and_is_after()
    {
        var s=new LightingSettings();var i=IndexOf(Hid);
        svc.Paint(s);Ms(399);svc.Paint(s);
        Assert.Single(session.Leds,l=>l.Index==i);
        Ms(1);svc.Paint(s);
        Assert.Equal(2,session.Leds.Count(l=>l.Index==i));
    }
    [Fact] public void Dram_device_is_capped_at_200ms()
    {
        var s=new LightingSettings();var i=IndexOf(Dram);
        svc.Paint(s);s.Brightness=50;Ms(199);svc.Paint(s);
        Assert.Single(session.Leds,l=>l.Index==i);
        Ms(1);svc.Paint(s);
        Assert.Equal(2,session.Leds.Count(l=>l.Index==i));
    }
    [Fact] public void Hid_device_is_capped_at_33ms()
    {
        var s=new LightingSettings();var i=IndexOf(Hid);
        svc.Paint(s);s.Brightness=50;Ms(32);svc.Paint(s);
        Assert.Single(session.Leds,l=>l.Index==i);
        Ms(1);svc.Paint(s);
        Assert.Equal(2,session.Leds.Count(l=>l.Index==i));
    }
    static LightingSettings Wave(){var s=new LightingSettings();s.Effect.Kind="Wave";s.Effect.Wave.Colors=["#FF0000","#0000FF"];return s;}
    [Fact] public void Paint_sends_new_frames_as_effect_time_advances()
    {
        var s=Wave();var i=IndexOf(Hid);s.Layout.Zones[LightingKeys.Zone(svc.Devices[3].Key,0)]=new(0.3,0);
        svc.Paint(s,0);Ms(40);svc.Paint(s,500);
        var w=session.Leds.Where(l=>l.Index==i).ToList();
        Assert.Equal(2,w.Count);Assert.False(w[0].Colors.AsSpan().SequenceEqual(w[1].Colors));
    }
    [Fact] public void A_hardware_device_gets_no_UpdateLeds_during_an_effect()
    {
        var s=Wave();var node=IndexOf(Node);s.Layout.Zones[LightingKeys.Zone(svc.Devices[6].Key,0)]=new(0.3,0);
        svc.Paint(s,0);Ms(40);svc.Paint(s,500);
        Assert.DoesNotContain(session.Leds,l=>l.Index==node);
    }
    [Fact] public void Preview_lists_direct_zones_before_brightness()
    {
        var s=Wave();s.Brightness=50;
        var hid=LightingKeys.Zone(svc.Devices[3].Key,0);var msi=svc.Devices[7].Key;
        s.Layout.Zones[hid]=new(0,0);s.Layout.Zones[LightingKeys.Zone(svc.Devices[6].Key,0)]=new(0,0);
        var p=svc.Preview(s,0);
        Assert.Equal("#FF0000",p[hid]);
        Assert.DoesNotContain(p.Keys,k=>k.StartsWith(svc.Devices[6].Key));
        Assert.Contains(LightingKeys.Zone(msi,0),p.Keys);Assert.DoesNotContain(LightingKeys.Zone(msi,2),p.Keys);
    }
    [Fact] public void Lights_off_refreshes_black()
    {
        var s=new LightingSettings{LightsOn=false};var i=IndexOf(Hid);
        svc.Paint(s);Ms(400);svc.Paint(s);
        var writes=session.Leds.Where(l=>l.Index==i).ToList();
        Assert.Equal(2,writes.Count);
        Assert.All(writes,w=>Assert.All(w.Colors,c=>Assert.Equal(Rgb.Black,c)));
    }
    [Fact] public void Index_change_on_rescan_writes_to_new_index_by_key()
    {
        var s=new LightingSettings();
        svc.Paint(s);
        session.Reorder(l=>{var x=l.ToList();var d=x[3];x.RemoveAt(3);x.Insert(0,d);return x;});
        Assert.True(svc.Rescan());
        Assert.Equal(0,IndexOf(Hid));
        session.ClearLeds();Ms(1000);svc.Paint(s);
        var w=Assert.Single(session.Leds,l=>l.Colors.Length==112);
        Assert.Equal(0,w.Index);
    }
    [Fact] public void Reset_clears_cache_so_next_paint_resends_and_reswitches_mode()
    {
        var s=new LightingSettings();var hid=IndexOf(Hid);var node=IndexOf(Node);
        session.Controllers[3]=session.Controllers[3] with{ActiveMode=2};svc.Rescan();
        svc.Paint(s);
        Assert.Single(session.Modes,m=>m.Index==hid);
        session.Controllers[3]=session.Controllers[3] with{ActiveMode=2};
        svc.Reset();svc.Rescan();
        svc.Paint(s);
        Assert.Equal(2,session.Modes.Count(m=>m.Index==hid));
        Assert.Equal(2,session.Leds.Count(l=>l.Index==hid));
        Assert.Equal(2,session.Modes.Count(m=>m.Index==node));
    }
    [Fact] public void Views_mark_own_colour_and_default_colour_zones()
    {
        var s=new LightingSettings();var dev=svc.Devices[2];var z0=dev.Zones[0];var z1=dev.Zones[1];
        s.ZoneColors[LightingKeys.Zone(dev.Key,z0.Index)]=new(){Color="#112233",ZoneName=z0.Name};
        s.ZoneColors[LightingKeys.Zone(dev.Key,z1.Index)]=new(){Color="#445566",ZoneName="renamed"};
        var v=svc.Views(s);
        Assert.Equal(8,v.Count);
        var gpu=v[2];
        Assert.Equal(dev.Key,gpu.Key);Assert.Equal(PaintKind.Direct,gpu.Kind);
        Assert.Equal("#112233",gpu.Zones[0].Color);Assert.True(gpu.Zones[0].OwnColor);
        Assert.Equal("#4682B4",gpu.Zones[1].Color);Assert.False(gpu.Zones[1].OwnColor);
        Assert.Equal(PaintKind.Hardware,v[6].Kind);Assert.Equal("Rainbow Wave",v[6].Mode);
    }
    // Ruling AB, on the captured Node Pro: with lights off its card still names its own effect, and it doesn't stay lit (it has Static).
    [Fact] public void Views_name_the_Node_Pros_own_effect_with_lights_off()
    {
        var v=svc.Views(new LightingSettings{LightsOn=false})[6];
        Assert.Equal("Rainbow Wave",v.OwnEffect);
        Assert.False(v.StaysLitWhenOff);
        Assert.Equal("Static",v.Mode);
    }
    [Fact] public void One_device_failure_does_not_stop_others_and_is_retried()
    {
        var s=new LightingSettings();var bad=IndexOf(Hid);var other=IndexOf("SERIAL-5");
        session.FailLeds=i=>i==bad;
        svc.Paint(s);
        Assert.Contains(session.Leds,l=>l.Index==other);
        session.FailLeds=null;Ms(1);svc.Paint(s);
        Assert.Contains(session.Leds,l=>l.Index==bad);
    }
    [Fact] public void Reset_without_rescan_reissues_direct_switch()
    {
        var s=new LightingSettings();var hid=IndexOf(Hid);
        svc.Paint(s);
        Assert.DoesNotContain(session.Modes,m=>m.Index==hid); // already Direct in the fixture
        svc.Reset();Ms(1000);svc.Paint(s);
        Assert.Equal(0,Assert.Single(session.Modes,m=>m.Index==hid).Mode);
    }
    // Ruling AQ, DeadLight's seedZones: DeadWare's OpenRGB keeps its own settings, where the Node Pro's resizable channels start with no LEDs,
    // so its Rainbow Wave would run on none. Channel 1 (zone 0), which carries the three LL fans, is sized to 48 LEDs when it reports 0;
    // channel 2 is physically empty and is never sized (oversizing it strobed the chain under DeadLight).
    [Fact] public void Node_Pro_channel_1_with_no_LEDs_is_sized_to_48_and_channel_2_never()
    {
        var node=IndexOf(Node);
        session.SizeZone(node,0,0);
        svc.Rescan();
        Assert.Equal([(node,0,48)],session.Resizes);
        var nodePro=svc.Devices.Single(d=>d.Name=="Corsair Lighting Node Pro");
        Assert.Equal(48,nodePro.Zones[0].LedCount); // rescanned after the resize
        Assert.Equal(0,nodePro.Zones[1].LedCount);
        Assert.Contains("Corsair Lighting Node Pro",File.ReadAllText(Path.Combine(dir,"devices.log")));
    }
    // A resize that held isn't repeated on this connection, even if channel 1 reads 0 again; a new OpenRGB process, or a reconnect, sizes it again.
    [Fact] public void Node_Pro_is_sized_once_per_connection()
    {
        var node=IndexOf(Node);
        session.SizeZone(node,0,0);
        svc.Rescan();svc.Rescan();
        Assert.Single(session.Resizes);
        session.SizeZone(node,0,0);
        svc.Rescan();
        Assert.Single(session.Resizes);
        svc.Reset();svc.Rescan();
        Assert.Equal(2,session.Resizes.Count);
    }
    // B9: OpenRGB sends no reply to a resize and ignores one outside the zone's limits, so the success line waits for a read that shows 48.
    [Fact] public void Node_Pro_sizing_is_logged_once_a_read_shows_48()
    {
        var node=IndexOf(Node);
        session.SizeZone(node,0,0);
        svc.Rescan();
        var text=File.ReadAllText(Path.Combine(dir,"devices.log"));
        Assert.Equal(1,Count(text,"sized Corsair Lighting Node Pro Corsair Channel 1 to 48 LEDs"));
        Assert.Equal(0,Count(text,"didn't hold"));
    }
    // B9: a resize OpenRGB ignored gets one failure line and no success line, and is tried again at each rescan, quietly, until it holds.
    [Fact] public void Node_Pro_sizing_that_does_not_hold_is_logged_once_and_retried_at_each_rescan()
    {
        var node=IndexOf(Node);
        session.KeepResizes=false;
        session.SizeZone(node,0,0);
        svc.Rescan();svc.Rescan();svc.Rescan();
        Assert.Equal(3,session.Resizes.Count);
        var text=File.ReadAllText(Path.Combine(dir,"devices.log"));
        Assert.Equal(0,Count(text,"sized Corsair Lighting Node Pro"));
        Assert.Equal("sizing Corsair Lighting Node Pro Corsair Channel 1 to 48 LEDs didn't hold: OpenRGB reports 0 LEDs; trying again at each rescan where it reads 0 LEDs",Assert.Single(Lines(text,"didn't hold")));
        session.KeepResizes=true;
        svc.Rescan(); // the fourth try holds
        svc.Rescan(); // and channel 1 now reads 48, so nothing more is sent
        Assert.Equal(4,session.Resizes.Count);
        text=File.ReadAllText(Path.Combine(dir,"devices.log"));
        Assert.Equal(1,Count(text,"sized Corsair Lighting Node Pro Corsair Channel 1 to 48 LEDs"));
        Assert.Equal(1,Count(text,"didn't hold"));
    }
    // Polish round 2, item 9: the read straight after the resize still shows 0, and the next rescan's shows 48, either because OpenRGB
    // applied that resize late or because the retry held. The effect is sent again for the new size, success is logged once (after the one
    // failure line), and the sizing latches: a later 0 isn't sized again on this connection.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Node_Pro_size_that_shows_a_rescan_late_resends_its_effect_and_is_logged_once(bool resizedAgain)
    {
        var s=new LightingSettings();var node=IndexOf(Node);
        svc.Paint(s);
        session.KeepResizes=false;
        session.SizeZone(node,0,0);
        svc.Rescan();svc.Paint(s);
        if(resizedAgain) session.KeepResizes=true; // the retry at the next rescan holds at once
        else session.SizeZone(node,0,48);           // the first resize shows late, before the next rescan reads
        svc.Rescan();svc.Paint(s);
        svc.Rescan();svc.Paint(s);
        var calls=session.Calls.Where(c=>c.StartsWith("resize")||c.StartsWith($"mode {node}/")).ToList();
        string[] resizes=resizedAgain?["resize "+node+"/0/48","resize "+node+"/0/48"]:["resize "+node+"/0/48"];
        Assert.Equal(["mode "+node+"/1",..resizes,"mode "+node+"/1"],calls);
        var text=File.ReadAllText(Path.Combine(dir,"devices.log"));
        Assert.Equal(1,Count(text,"sized Corsair Lighting Node Pro Corsair Channel 1 to 48 LEDs"));
        Assert.Equal(1,Count(text,"didn't hold"));
        session.SizeZone(node,0,0);
        svc.Rescan();
        Assert.Equal(resizes.Length,session.Resizes.Count);
    }
    // A resize that didn't hold changed no LEDs, so the hardware effect isn't sent again for it: a retry every rescan doesn't restart the wave.
    [Fact] public void A_Node_Pro_sizing_that_does_not_hold_leaves_its_effect_alone()
    {
        var s=new LightingSettings();var node=IndexOf(Node);
        svc.Paint(s);
        session.KeepResizes=false;
        session.SizeZone(node,0,0);
        svc.Rescan();svc.Paint(s);svc.Rescan();svc.Paint(s);
        Assert.Equal(2,session.Resizes.Count);
        Assert.Single(session.Modes,m=>m.Index==node);
    }
    // Whole-branch review D6: a resize after which channel 1 reads another size than it had (OpenRGB clamped it, say) changed its LEDs,
    // so the hardware effect, set up for the old size, is sent again. F3 item 1: that size is never sized again, since DeadWare sizes
    // channel 1 only when it reads 0 LEDs, as DeadLight does, and its one log line says so.
    [Fact] public void A_Node_Pro_resize_that_leaves_another_size_resends_its_effect()
    {
        var s=new LightingSettings();var node=IndexOf(Node);
        svc.Paint(s);
        session.SizeZone(node,0,0);
        session.ResizeInstead=(i,z,_)=>session.SizeZone(i,z,16);
        svc.Rescan();svc.Paint(s);
        var calls=session.Calls.Where(c=>c.StartsWith("resize")||c.StartsWith($"mode {node}/")).ToList();
        Assert.Equal(["mode "+node+"/1","resize "+node+"/0/48","mode "+node+"/1"],calls);
        var sent=session.Calls;var colours=session.LedCount;
        svc.Rescan();svc.Paint(s); // channel 1 still reads 16: nothing is sent
        // F4 item 4d (whole-branch review D5): nothing of any kind, no resize, no mode and no colours.
        Assert.Equal(sent,session.Calls);
        Assert.Equal(colours,session.LedCount);
        Assert.Single(session.Resizes);
        Assert.Equal("sizing Corsair Lighting Node Pro Corsair Channel 1 to 48 LEDs didn't hold: OpenRGB reports 16 LEDs; not trying again unless it reads 0 LEDs",Assert.Single(Lines(File.ReadAllText(Path.Combine(dir,"devices.log")),"didn't hold")));
    }
    // D6: a resize after which the read shows no channel 1 at all gets its one failure line, and the line says so. F2 item 5: channel 1's
    // LEDs changed as well, since it has none now, so the hardware effect is forgotten and the next paint sends it again. The Node Pro
    // itself is still there, so Rescan's own cleanup, which drops only what was sent to devices that are gone, isn't what forgets it.
    // F3 item 1: it is sized again only at a rescan where channel 1 is back and reads 0 LEDs, as the line says.
    [Fact] public void A_Node_Pro_channel_gone_after_a_resize_is_logged_as_no_such_zone_and_resends_its_effect()
    {
        var s=new LightingSettings();var node=IndexOf(Node);
        svc.Paint(s);
        session.SizeZone(node,0,0);
        var channel1=session.Controllers[node].Zones.Single(z=>z.Index==LightingDeviceService.NodeProZone);
        session.ResizeInstead=(i,z,_)=>session.Controllers[i]=session.Controllers[i] with{Zones=session.Controllers[i].Zones.Where(x=>x.Index!=z).ToList()};
        svc.Rescan();svc.Paint(s);
        var text=File.ReadAllText(Path.Combine(dir,"devices.log"));
        Assert.Equal("sizing Corsair Lighting Node Pro Corsair Channel 1 to 48 LEDs didn't hold: OpenRGB reports no such zone; trying again at each rescan where it reads 0 LEDs",Assert.Single(Lines(text,"didn't hold")));
        var nodePro=Assert.Single(svc.Devices,d=>d.Name==LightingDeviceService.NodePro);
        Assert.DoesNotContain(nodePro.Zones,z=>z.Index==LightingDeviceService.NodeProZone);
        var calls=session.Calls.Where(c=>c.StartsWith("resize")||c.StartsWith($"mode {node}/")).ToList();
        Assert.Equal(["mode "+node+"/1","resize "+node+"/0/48","mode "+node+"/1"],calls);
        svc.Rescan(); // still no channel 1: nothing to size
        Assert.Single(session.Resizes);
        session.ResizeInstead=null;
        session.Controllers[node]=session.Controllers[node] with{Zones=[channel1 with{LedCount=0},..session.Controllers[node].Zones]};
        svc.Rescan(); // back with 0 LEDs: sized again
        Assert.Equal(2,session.Resizes.Count);
    }
    // D6: Reset starts a connection's sizing afresh, the failure latch included, as DeviceHost.ConnectLocked's Reset and Rescan do on a
    // reconnect. After a resize that didn't hold, a reconnect whose first read already shows 48 sized nothing on that connection, so it
    // logs no success; and a resize that then fails on it is logged again.
    [Fact] public void Reset_clears_the_Node_Pro_sizing_failure_latch()
    {
        var node=IndexOf(Node);
        session.KeepResizes=false;
        session.SizeZone(node,0,0);
        svc.Rescan();
        session.SizeZone(node,0,48);
        svc.Reset();svc.Rescan();
        var text=File.ReadAllText(Path.Combine(dir,"devices.log"));
        Assert.Equal(0,Count(text,"sized Corsair Lighting Node Pro"));
        Assert.Equal(1,Count(text,"didn't hold"));
        session.SizeZone(node,0,0);
        svc.Rescan();
        text=File.ReadAllText(Path.Combine(dir,"devices.log"));
        Assert.Equal(2,session.Resizes.Count);
        Assert.Equal(2,Count(text,"didn't hold"));
    }
    static int Count(string text,string what)=>text.Split(what).Length-1;
    // The log's lines that contain what, each without the time stamp it starts with.
    static string[] Lines(string text,string what)=>text.Split('\n').Where(l=>l.Contains(what)).Select(l=>l[(l.IndexOf(' ')+1)..]).ToArray();
    [Fact] public void Only_the_Node_Pros_channel_1_is_ever_sized()
    {
        var node=IndexOf(Node);var board=IndexOf("SERIAL-8");
        session.SizeZone(node,1,0);   // channel 2 empty, channel 1 sized: nothing to do
        session.SizeZone(board,0,0);  // another device's empty first zone: not DeadLight's rule
        svc.Rescan();
        Assert.Empty(session.Resizes);
    }
    [Fact] public void Sizing_the_Node_Pro_resends_its_hardware_effect_for_the_new_size()
    {
        var s=new LightingSettings();var node=IndexOf(Node);
        svc.Paint(s);
        Assert.Single(session.Modes,m=>m.Index==node);
        session.SizeZone(node,0,0);
        svc.Rescan();
        svc.Paint(s);
        var calls=session.Calls.Where(c=>c.StartsWith("resize")||c.StartsWith($"mode {node}/")).ToList();
        Assert.Equal(["mode "+node+"/1","resize "+node+"/0/48","mode "+node+"/1"],calls);
    }
    // Task 8: a mode's colour slots come from the last controller read, so a mode change makes no extra controller-data round trip, and a
    // mode or device index that read doesn't have is refused plainly instead of indexing past the end.
    [Fact] public void Mode_colours_are_shaped_from_the_last_read_and_an_index_it_lacks_is_refused()
    {
        IReadOnlyList<IReadOnlyList<int>> slots=[[0,1,3]];
        Rgb r=new(1,2,3);
        Assert.Equal([r,r,r],OpenRgbSession.ShapeModeColors(slots,0,2,[r])!);
        Assert.Null(OpenRgbSession.ShapeModeColors(slots,0,0,[r]));
        Assert.Null(OpenRgbSession.ShapeModeColors(slots,0,2,null));
        Assert.Throws<InvalidOperationException>(()=>OpenRgbSession.ShapeModeColors(slots,0,3,[r]));
        Assert.Throws<InvalidOperationException>(()=>OpenRgbSession.ShapeModeColors(slots,1,0,[r]));
        Assert.Throws<InvalidOperationException>(()=>OpenRgbSession.ShapeModeColors(slots,0,-1,[r]));
    }
    // Whole-branch review 1, D8: OpenRGB.NET's matrix is [row,column], Height rows of Width cells; it is flattened row by row. A zero side
    // or cells of another size give no matrix.
    [Fact] public void A_matrix_is_flattened_row_by_row_from_row_column_cells()
    {
        var cells=new uint[2,3]{{0,1,KeyMaps.Empty},{2,3,4}};
        var m=OpenRgbSession.MatrixOf(cells,3,2)!;
        Assert.Equal(3,m.Width);Assert.Equal(2,m.Height);
        Assert.Equal(new uint[]{0,1,KeyMaps.Empty,2,3,4},m.Cells);
        Assert.Null(OpenRgbSession.MatrixOf(new uint[0,3],3,0));
        Assert.Null(OpenRgbSession.MatrixOf(new uint[2,0],0,2));
        Assert.Null(OpenRgbSession.MatrixOf(cells,2,3)); // the sides swapped
        Assert.Null(OpenRgbSession.MatrixOf(null,3,2));
    }
    [Fact] public void ModeColors_shapes_to_the_slot_count()
    {
        Rgb r=new(1,2,3),g=new(4,5,6);
        Assert.Null(OpenRgbSession.ModeColors(null,3));
        Assert.Null(OpenRgbSession.ModeColors([r],0));
        Assert.Equal([r,r,r],OpenRgbSession.ModeColors([r],3)!);
        Assert.Equal([r],OpenRgbSession.ModeColors([r,g],1)!);
    }

    [Fact] public void The_keyboards_key_map_reaches_the_device()
    {
        var kb=svc.Devices.First(d=>d.Key.StartsWith(Hid+"|"));
        Assert.Equal(112,kb.LedNames!.Count);
        Assert.Equal("Key 60",kb.LedNames[60]);
        Assert.True(KeyMaps.SupportsWave(kb));
        var map=KeyMaps.Of(kb)!;
        Assert.All(map.X,x=>Assert.InRange(x!.Value,0,1));
        Assert.All(map.Y,y=>Assert.InRange(y!.Value,0,1));
        var m=kb.Zones[0].Matrix!;
        var cols=Enumerable.Range(0,m.Cells.Count).Where(i=>m.Cells[i]==60).Select(i=>i%m.Width).ToArray();
        Assert.Equal(2,cols.Length);
        Assert.Equal(1,cols[1]-cols[0]);
        Assert.Equal(cols.Average()/(m.Width-1.0),map.X[60]!.Value,9);
    }
    [Fact] public void Devices_without_a_matrix_have_no_key_map()
    {
        foreach(var serial in new[]{Dram,"SERIAL-5"})
        {
            var d=svc.Devices.First(x=>x.Key.StartsWith(serial+"|")||serial=="SERIAL-5"&&x.Key==AeroxIdentity.Key);
            Assert.Null(KeyMaps.Of(d));
            Assert.False(KeyMaps.SupportsWave(d));
        }
    }
    // Step 3a: a saved mode the device can't run is painted as Static and logged from Paint, so with no window subscribed too: once per
    // device and reason, not per frame, and again after the mode has run in between.
    [Fact] public void A_saved_mode_that_cant_run_is_logged_once_not_per_frame()
    {
        var i=IndexOf(Hid);var full=session.Controllers[i];
        var flat=full with{Zones=full.Zones.Select(z=>z with{Matrix=null}).ToList()};
        session.Controllers[i]=flat;svc.Rescan();
        var kb=svc.Devices.First(d=>d.Key.StartsWith(Hid+"|")).Key;var mouse=svc.Devices.First(d=>d.Key==AeroxIdentity.Key).Key;
        var s=new LightingSettings();
        s.Devices[kb]=new DeviceTuning{Mode=new DeviceMode{Kind="wave"}};
        s.Devices[mouse]=new DeviceTuning{Mode=new DeviceMode{Kind="breathing"}};
        void Frames(int n){for(var k=0;k<n;k++){svc.Paint(s,k*100.0);Ms(100);}}
        string[] Logged(string name)=>Lines(File.ReadAllText(Path.Combine(dir,"devices.log")),"can't run on "+name);
        Frames(5);
        Assert.Equal(["saved lighting mode wave can't run on SteelSeries Apex Pro ("+kb+"), so it is painted as Static: This keyboard doesn't report its key positions."],Logged("SteelSeries Apex Pro"));
        Assert.Equal(["saved lighting mode breathing can't run on SteelSeries Aerox 9 Wireless Wired ("+mouse+"), so it is painted as Static: Lighting modes are for keyboards."],Logged("SteelSeries Aerox"));
        session.Controllers[i]=full;svc.Rescan();
        Frames(3); // the wave runs
        Assert.Single(Logged("SteelSeries Apex Pro"));
        session.Controllers[i]=flat;svc.Rescan();
        Frames(3);
        Assert.Equal(2,Logged("SteelSeries Apex Pro").Length);
        Assert.Single(Logged("SteelSeries Aerox"));
    }
    // Ruling 1: a zone's preview colour is its first light in the device's base frame, so a mode shows on a keyboard with no key map too.
    [Fact] public void Preview_zone_colours_follow_a_device_mode()
    {
        var i=IndexOf(Hid);var full=session.Controllers[i];
        session.Controllers[i]=full with{Zones=full.Zones.Select(z=>z with{Matrix=null}).ToList()};svc.Rescan();
        var kb=svc.Devices.First(d=>d.Key.StartsWith(Hid+"|"));
        Assert.Null(KeyMaps.Of(kb));
        var s=new LightingSettings();
        s.Devices[kb.Key]=new DeviceTuning{Mode=new DeviceMode{Kind="cycle"}};
        var zone=LightingKeys.Zone(kb.Key,0);
        var a=svc.Preview(s,0)[zone];var b=svc.Preview(s,500)[zone];
        Assert.NotEqual(a,b);
        Assert.Equal(LightingPaint.Lights(s,kb,500)[0].ToHex(),b);
        Assert.Null(svc.PreviewLights(s,500));
    }
    [Fact] public void A_matrix_arriving_later_changes_the_shape()
    {
        var i=IndexOf(Hid);
        var full=session.Controllers[i];
        session.Controllers[i]=full with{Zones=full.Zones.Select(z=>z with{Matrix=null}).ToList()};
        svc.Rescan();
        Assert.False(svc.Rescan());
        Assert.False(KeyMaps.SupportsWave(svc.Devices.First(d=>d.Key.StartsWith(Hid+"|"))));
        session.Controllers[i]=full;
        Assert.True(svc.Rescan());
        Assert.True(KeyMaps.SupportsWave(svc.Devices.First(d=>d.Key.StartsWith(Hid+"|"))));
    }
    // Lighting 3b: the shape names the lights too, so lights that come back renamed or reordered raise a state.
    [Fact] public void Renamed_or_reordered_lights_change_the_shape()
    {
        var i=IndexOf(Hid);var full=session.Controllers[i];
        Assert.False(svc.Rescan());
        var names=full.LedNames!.ToArray();(names[0],names[1])=(names[1],names[0]);
        session.Controllers[i]=full with{LedNames=names};
        Assert.True(svc.Rescan());
        Assert.False(svc.Rescan());
        names=names.ToArray();names[60]="Key: A";
        session.Controllers[i]=full with{LedNames=names};
        Assert.True(svc.Rescan());
        session.Controllers[i]=full;
        Assert.True(svc.Rescan());
        Assert.False(svc.Rescan());
    }
    // The per-light preview is the paint stage's: painted keys over the base frame, before tuning; the zone colour stays the base frame's.
    [Fact] public void Preview_lights_carry_painted_keys_before_tuning()
    {
        var kb=svc.Devices.First(d=>d.Key.StartsWith(Hid+"|"));
        var s=new LightingSettings();
        s.Devices[kb.Key]=new DeviceTuning{Brightness=10,Keys=new(){[1]=new PaintedKey{Name="Key 1",Color="#FF8000"},[2]=new PaintedKey{Name="Not Key 2",Color="#00FF00"}}};
        var packed=svc.PreviewLights(s,0)![kb.Key];
        Assert.Equal("4682B4FF80004682B4",packed[..18]); // light 2's name doesn't match: skipped
        Assert.Equal("#4682B4",svc.Preview(s,0)[LightingKeys.Zone(kb.Key,0)]);
    }

    // Lighting 4, Task 7: one mouse, two ways in. The fixture's cable device is SteelSeries Aerox 9 Wireless Wired (SERIAL-5).
    const string CableKey=@"SERIAL-5|HID: \\?\HID#FAKE-2";
    readonly FakeAeroxTransport fake=new();
    readonly FakeInput input=new();
    AeroxDriver? driver;
    AeroxMouse? mouse;
    // A service with the receiver mouse; the products HID lists are the receiver and/or the cable, and Scan has run as the host runs it.
    LightingDeviceService WithMouse(bool receiver,bool cable=false,bool listCable=true)
    {
        if(receiver) fake.Products.Add(AeroxDriver.Receiver);
        if(cable) fake.Products.Add(AeroxDriver.Cable);
        if(!listCable) session.Reorder(l=>l.Where(c=>!AeroxIdentity.Is(c.Name)).ToList());
        driver=new AeroxDriver(fake,log,Waits.RealTimeCap);   // see DeviceHostMouseTests: the 1.5 s deadline is real time
        mouse=new AeroxMouse(driver,input,time,log);
        mouse.Tick();mouse.Scan();
        var s=new LightingDeviceService(session,time,log,mouse);
        s.Rescan();
        return s;
    }
    static LightingSettings MouseColour(string hex)
    {
        var s=new LightingSettings();
        for(var i=0;i<4;i++) s.ZoneColors[LightingKeys.Zone(AeroxIdentity.Key,i)]=new ZoneColorEntry{Color=hex,ZoneName=AeroxIdentity.Zones[i]};
        return s;
    }
    static readonly Rgb Odd=new(0x12,0x34,0x56);

    [Fact] public void The_cable_mouse_is_listed_under_the_fixed_key()
    {
        var m=Assert.Single(svc.Devices,d=>d.Key==AeroxIdentity.Key);
        Assert.Equal("SteelSeries Aerox 9 Wireless Wired",m.Name);
        Assert.Equal(CableKey,svc.CableKey);
        Assert.DoesNotContain(svc.Devices,d=>d.Key.StartsWith("SERIAL-5|"));
        Assert.False(svc.MouseAbsent);
        svc.Paint(MouseColour("#123456"));
        Assert.Equal([Odd,Odd,Odd,Odd],session.Leds.Single(l=>l.Index==IndexOf("SERIAL-5")).Colors);
    }
    [Fact] public void With_no_cable_and_a_receiver_the_receiver_mouse_is_listed()
    {
        var s=WithMouse(receiver:true,listCable:false);
        var m=Assert.Single(s.Devices,d=>d.Key==AeroxIdentity.Key);
        Assert.Equal(AeroxIdentity.ReceiverName,m.Name);
        Assert.Null(s.CableKey);Assert.False(s.MouseAbsent);
        s.Paint(MouseColour("#123456"));
        Assert.Equal(5,fake.Writes.Count);
        Assert.Equal(Odd,new Rgb(fake.Writes[1][4],fake.Writes[1][5],fake.Writes[1][6]));
        Assert.Equal("#123456",s.Preview(MouseColour("#123456"),0)[LightingKeys.Zone(AeroxIdentity.Key,0)]);
        Assert.Equal(PaintKind.Direct,s.Views(new LightingSettings()).Single(v=>v.Key==AeroxIdentity.Key).Kind);
    }
    [Fact] public void With_both_only_the_cable_mouse_is_listed_and_the_receiver_gets_no_frame()
    {
        var s=WithMouse(receiver:true,cable:true);
        var m=Assert.Single(s.Devices,d=>d.Key==AeroxIdentity.Key);
        Assert.Equal("SteelSeries Aerox 9 Wireless Wired",m.Name);
        for(var k=0;k<5;k++){s.Paint(MouseColour(k%2==0?"#123456":"#654321"));Ms(500);}
        Assert.Empty(fake.Writes);
        Assert.Equal(5,session.Leds.Count(l=>l.Index==IndexOf("SERIAL-5")));
    }
    [Fact] public void With_neither_a_seen_or_saved_mouse_is_listed_absent_and_never_painted()
    {
        var saved=WithMouse(receiver:false,listCable:false);
        saved.MouseSaved=true;
        Assert.True(saved.Rescan());
        Assert.True(saved.MouseAbsent);
        Assert.Single(saved.Devices,d=>d.Key==AeroxIdentity.Key);
        saved.Paint(MouseColour("#123456"));
        Assert.DoesNotContain(saved.Preview(MouseColour("#123456"),0).Keys,k=>k.StartsWith(AeroxIdentity.Key));
        // Seen earlier in this run: the receiver goes away and the mouse stays listed, absent.
        fake.Products.Add(AeroxDriver.Receiver);
        var seen=new AeroxMouse(driver!,input,time,log);seen.Tick();seen.Scan();
        var s=new LightingDeviceService(session,time,log,seen);
        s.Rescan();
        Assert.False(s.MouseAbsent);
        fake.Products.Clear();seen.Scan();
        Assert.True(s.Rescan());
        Assert.True(s.MouseAbsent);
        Assert.Single(s.Devices,d=>d.Key==AeroxIdentity.Key);
        var before=fake.Writes.Count;
        for(var k=0;k<5;k++){s.Paint(MouseColour(k%2==0?"#123456":"#654321"));Ms(500);}
        Assert.Equal(before,fake.Writes.Count);
        Assert.Null(s.PreviewLights(MouseColour("#123456"),0)?.GetValueOrDefault(AeroxIdentity.Key));
    }
    [Fact] public void With_neither_and_nothing_saved_no_mouse_is_listed()
    {
        var s=WithMouse(receiver:false,listCable:false);
        Assert.DoesNotContain(s.Devices,d=>d.Key==AeroxIdentity.Key);
        Assert.False(s.MouseAbsent);
        var plain=new LightingDeviceService(session,time,log);
        plain.MouseSaved=true;plain.Rescan();
        Assert.DoesNotContain(plain.Devices,d=>d.Key==AeroxIdentity.Key);   // without the receiver driver the mouse is OpenRGB's alone
    }
    [Fact] public void An_OpenRGB_hotplug_cannot_move_a_mouse_frame_onto_another_device()
    {
        var s=WithMouse(receiver:true,listCable:false);
        var colours=MouseColour("#123456");
        s.Paint(colours);
        session.Reorder(l=>Enumerable.Reverse(l).ToList());       // OpenRGB re-indexes every controller; the service hasn't read it yet
        Ms(500);s.Paint(colours);
        colours.ZoneColors[LightingKeys.Zone(AeroxIdentity.Key,0)].Color="#654321";
        Ms(500);s.Paint(colours);
        s.Rescan();Ms(500);
        colours.ZoneColors[LightingKeys.Zone(AeroxIdentity.Key,0)].Color="#123456";
        s.Paint(colours);
        Assert.DoesNotContain(session.Leds,l=>l.Colors.Contains(Odd)||l.Colors.Contains(new Rgb(0x65,0x43,0x21)));
        Assert.Equal(3*5,fake.Writes.Count);
    }
    // Fix wave 1, F1 (spec line 214): the route follows HID. The mouse showed the cable's frames meanwhile, so the receiver's first frame
    // after the cable goes is a must-send, unchanged or not.
    [Fact] public void When_the_cable_goes_the_receiver_gets_the_frame_again()
    {
        var s=WithMouse(receiver:true,listCable:false);
        var colours=MouseColour("#123456");
        s.Paint(colours);
        Assert.Equal(5,fake.Writes.Count);
        fake.Products.Add(AeroxDriver.Cable);mouse!.Scan();
        session.Reorder(_=>FakeOpenRgbSession.FromFixture().Controllers.ToList());       // OpenRGB lists the cable device after its rescan
        Assert.True(s.Rescan());Assert.Equal(CableKey,s.CableKey);
        Ms(500);s.Paint(colours);
        Assert.Equal(5,fake.Writes.Count);
        fake.Products.Remove(AeroxDriver.Cable);mouse.Scan();
        session.Reorder(l=>l.Where(c=>!AeroxIdentity.Is(c.Name)).ToList());
        Assert.True(s.Rescan());Assert.Null(s.CableKey);
        Ms(500);s.Paint(colours);
        Assert.Equal(10,fake.Writes.Count);
    }
    // F1: OpenRGB doesn't notice the cable leaving and keeps listing its device. HID no longer lists the cable, so the receiver is the route:
    // its frames are written and the stale OpenRGB device is neither listed nor painted. With the receiver gone too, the mouse is absent.
    [Fact] public void A_cable_device_OpenRGB_still_lists_after_HID_lost_the_cable_is_not_the_route()
    {
        var s=WithMouse(receiver:true,cable:true);
        var colours=MouseColour("#123456");
        var stale=IndexOf("SERIAL-5");
        s.Paint(colours);
        Assert.Single(session.Leds,l=>l.Index==stale);
        Assert.Empty(fake.Writes);
        fake.Products.Remove(AeroxDriver.Cable);mouse!.Scan();                          // OpenRGB still lists the cable device
        Assert.True(s.Rescan());
        Assert.Null(s.CableKey);Assert.False(s.MouseAbsent);
        var m=Assert.Single(s.Devices,d=>d.Key==AeroxIdentity.Key);
        Assert.Equal(AeroxIdentity.ReceiverName,m.Name);
        Assert.DoesNotContain(s.Devices,d=>d.Name=="SteelSeries Aerox 9 Wireless Wired");
        for(var k=0;k<3;k++){Ms(500);s.Paint(colours);}
        Assert.Equal(5,fake.Writes.Count);
        Assert.Equal(Odd,new Rgb(fake.Writes[1][4],fake.Writes[1][5],fake.Writes[1][6]));
        Assert.Single(session.Leds,l=>l.Index==stale);
        Assert.DoesNotContain(s.Preview(colours,0).Keys,k=>k.StartsWith("SERIAL-5|"));
        fake.Products.Remove(AeroxDriver.Receiver);mouse.Scan();
        Assert.True(s.Rescan());
        Assert.True(s.MouseAbsent);Assert.Null(s.CableKey);
        Assert.Equal(MouseConnections.None,s.Views(colours).Single(v=>v.Key==AeroxIdentity.Key).Mouse!.Connection);
        for(var k=0;k<3;k++){Ms(500);s.Paint(colours);}
        Assert.Equal(5,fake.Writes.Count);
        Assert.Single(session.Leds,l=>l.Index==stale);
    }
    // The receiver mouse has no OpenRGB index; a rescan must not forget that its mode problem was logged.
    [Fact] public void A_saved_mode_the_receiver_mouse_cant_run_is_logged_once_across_rescans()
    {
        var s=WithMouse(receiver:true,listCable:false);
        var settings=MouseColour("#123456");
        settings.Devices[AeroxIdentity.Key]=new DeviceTuning{Mode=new DeviceMode{Kind="breathing"}};
        for(var k=0;k<3;k++){s.Paint(settings);Ms(500);s.Rescan();}
        var logged=Lines(File.ReadAllText(Path.Combine(dir,"devices.log")),"can't run on "+AeroxIdentity.ReceiverName);
        Assert.Single(logged);
    }
    [Fact] public void An_unchanged_colour_is_not_resent_to_the_receiver()
    {
        var s=WithMouse(receiver:true,listCable:false);
        for(var k=0;k<10;k++){s.Paint(MouseColour("#123456"));Ms(500);}   // past the 400 ms refresh each time
        Assert.Equal(5,fake.Writes.Count);
    }

    // Lighting 6, Task 11: the front fans as an own device beside the mouse and the hub.
    const string OpenRgbNodeKey=@"SERIAL-7|HID: \\?\HID#FAKE-4";
    DeviceView FansView()=>svc.Views(new LightingSettings()).Single(v=>v.Key=="nodepro");
    [Fact] public void One_node_pro_is_listed_under_nodepro()
    {
        Assert.Equal(OpenRgbNodeKey,svc.FansOldKey);Assert.False(svc.TwoNodes);
        var d=Assert.Single(svc.Devices,x=>x.Key=="nodepro");
        Assert.Equal("Corsair Lighting Node Pro",d.Name);
        Assert.DoesNotContain(svc.Devices,x=>x.Key==OpenRgbNodeKey);
        Assert.Equal("openrgb",FansView().Fans);
        Assert.False(svc.OpenRgbListsFans);
        Assert.Null(svc.FansDriving);
    }
    [Fact] public void Two_node_pros_are_not_rekeyed()
    {
        var c=session.Controllers[IndexOf(Node)];
        session.Controllers=session.Controllers.Append(c with{Index=session.Controllers.Count,Serial="SERIAL-70"}).ToList();
        svc.Rescan();
        Assert.True(svc.TwoNodes);Assert.Null(svc.FansOldKey);
        Assert.DoesNotContain(svc.Devices,x=>x.Key=="nodepro");
        Assert.Equal([OpenRgbNodeKey,LightingKeys.Device("SERIAL-70",c.Location)],svc.Devices.Where(x=>x.Name=="Corsair Lighting Node Pro").Select(x=>x.Key).ToArray());
        Assert.Null(FansViewOrNull());
    }
    DeviceView? FansViewOrNull()=>svc.Views(new LightingSettings()).SingleOrDefault(v=>v.Key=="nodepro");
    [Fact] public void In_mode_driven_openrgbs_copy_is_left_out()
    {
        svc.FansDriving=false;svc.Rescan();
        var d=Assert.Single(svc.Devices,x=>x.Name=="Corsair Lighting Node Pro");
        Assert.Equal("nodepro",d.Key);
        Assert.Equal(8,svc.Devices.Count);
        Assert.Equal(["Direct"],d.Modes.ToArray());
        var z=Assert.Single(d.Zones);Assert.Equal(48,z.LedCount);
        Assert.Equal("own",FansView().Fans);
        Assert.True(svc.OpenRgbListsFans);
        Assert.Equal(OpenRgbNodeKey,svc.FansOldKey);
        svc.FansDriving=true;
        Assert.Equal("driven",FansView().Fans);
        svc.Rescan();
        Assert.Equal("driven",FansView().Fans);
    }
    [Fact] public void The_fans_are_never_painted_from_the_loop()
    {
        var node=IndexOf(Node);var s=Wave();
        svc.FansDriving=true;svc.Paint(s);Ms(500);svc.Paint(s);                 // between the switch and the next rescan: OpenRGB's index is still known
        Assert.DoesNotContain(session.Leds,l=>l.Index==node);
        Assert.DoesNotContain(session.Modes,m=>m.Index==node);
        svc.Rescan();Ms(500);svc.Paint(s);Ms(500);svc.Paint(s);                 // and after it
        Assert.DoesNotContain(session.Leds,l=>l.Index==node);
        Assert.DoesNotContain(session.Modes,m=>m.Index==node);
        Assert.NotEmpty(session.Leds);                                          // the other devices were painted
    }
    [Fact] public void No_resize_for_the_helpers_listing()
    {
        var node=IndexOf(Node);
        session.SizeZone(node,0,0);
        var fresh=new LightingDeviceService(session,time,log){FansDriving=false};
        fresh.Rescan();
        Assert.Equal([(node,0,48)],session.Resizes.ToArray());                 // OpenRGB's copy only, once
        Assert.Equal(48,Assert.Single(Assert.Single(fresh.Devices,d=>d.Key=="nodepro").Zones).LedCount);
        fresh.Rescan();
        Assert.Single(session.Resizes);
    }
    [Fact] public void The_preview_leaves_the_fans_to_the_host()
    {
        var s=new LightingSettings();
        foreach(bool? mode in new bool?[]{null,false,true})
        {
            svc.FansDriving=mode;svc.Rescan();
            Assert.DoesNotContain("nodepro",svc.PreviewLights(s,0)?.Keys??new Dictionary<string,string>().Keys);
        }
    }
    // Final review D9: the guard for the fans' key holds on its own. OpenRGB lists a Node Pro whose one zone has a matrix over all its lights and
    // only a Direct mode, so nothing else would leave it out: the window's light entries still never carry nodepro (the host's entry is the
    // fans' own, design 10.1).
    [Fact] public void The_preview_leaves_a_matrixed_box_to_the_host()
    {
        var node=IndexOf(Node);
        var c=session.Controllers[node];
        session.Controllers[node]=c with{Zones=[new LightingZone(0,"Channel 1",48,new ZoneMatrix(48,1,Enumerable.Range(0,48).Select(i=>(uint)i).ToList()))],Modes=["Direct"],ActiveMode=0,LedNames=null};
        svc.FansDriving=null;svc.Rescan();
        var box=Assert.Single(svc.Devices,d=>d.Key=="nodepro");
        Assert.NotNull(KeyMaps.Of(box));
        Assert.Equal(PaintKind.Direct,LightingPaint.Paint(new LightingSettings(),box,0).Kind);
        Assert.DoesNotContain("nodepro",svc.PreviewLights(new LightingSettings(),0)?.Keys??new Dictionary<string,string>().Keys);
    }
    [Fact] public void Driven_fans_have_a_zone_preview_and_fans_on_their_own_have_none()
    {
        var s=new LightingSettings{DefaultColor="#102030"};
        svc.FansDriving=true;svc.Rescan();
        Assert.Contains("nodepro#0",svc.Preview(s,0).Keys);
        svc.FansDriving=false;
        Assert.DoesNotContain("nodepro#0",svc.Preview(s,0).Keys);
        svc.Rescan();
        Assert.DoesNotContain("nodepro#0",svc.Preview(s,0).Keys);
    }
    [Fact] public void A_rescan_after_reset_forgets_openrgb_listing_the_fans()
    {
        svc.FansDriving=false;svc.Rescan();
        Assert.True(svc.OpenRgbListsFans);
        svc.Reset();
        Assert.False(svc.OpenRgbListsFans);
        svc.Rescan();
        Assert.True(svc.OpenRgbListsFans);
    }
    [Fact] public void A_change_of_the_fans_route_changes_the_shape()
    {
        svc.FansDriving=false;
        Assert.True(svc.Rescan());Assert.False(svc.Rescan());
        svc.FansDriving=true;
        Assert.True(svc.Rescan());Assert.False(svc.Rescan());
        svc.FansDriving=null;
        Assert.True(svc.Rescan());
    }
}
