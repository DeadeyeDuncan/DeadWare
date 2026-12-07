using Xunit;
namespace DeadWare.App.Tests;

// Final review D4: the Lighting page keeps one preview frame waiting for its UI thread. A frame with no zone colours (the front fans' lights alone)
// says nothing about the desk, so it must not throw away the desk colours of a full frame that still waits.
public class PreviewColorsTests
{
    static Dictionary<string,string> D(params (string K,string V)[] e)=>e.ToDictionary(x=>x.K,x=>x.V);

    [Fact]
    public void A_fans_only_frame_keeps_the_waiting_frames_desk_colours_and_keyboard_lights()
    {
        var full=new PreviewColors(D(("k|0","#112233")),D(("k","AABBCC"),("nodepro","000000")));
        var fans=new PreviewColors(D(),D(("nodepro","FFFFFF")));
        var m=PreviewColors.Merge(full,fans);
        Assert.Equal(D(("k|0","#112233")),m.Zones);
        Assert.Equal(D(("k","AABBCC"),("nodepro","FFFFFF")),m.Lights);
    }

    [Fact]
    public void A_full_frame_replaces_the_waiting_desk_colours_and_keeps_fans_lights_it_lacks()
    {
        var fans=new PreviewColors(D(),D(("nodepro","FFFFFF")));
        var full=new PreviewColors(D(("k|0","#445566")),D(("k","010203")));
        var m=PreviewColors.Merge(fans,full);
        Assert.Equal(D(("k|0","#445566")),m.Zones);
        Assert.Equal(D(("k","010203"),("nodepro","FFFFFF")),m.Lights);
        var newer=PreviewColors.Merge(new PreviewColors(D(("k|0","#000000")),null),full);
        Assert.Equal(D(("k|0","#445566")),newer.Zones);
        Assert.Equal(D(("k","010203")),newer.Lights);
    }

    [Fact]
    public void Nothing_waiting_takes_the_new_frame_as_it_is()
    {
        var fans=new PreviewColors(D(),D(("nodepro","FFFFFF")));
        Assert.Same(fans,PreviewColors.Merge(null,fans));
        var bare=new PreviewColors(D(),null);
        Assert.Null(PreviewColors.Merge(new PreviewColors(D(),null),bare).Lights);
    }
}
