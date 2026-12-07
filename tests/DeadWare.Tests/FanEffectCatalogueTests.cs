using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanEffectCatalogueTests
{
    [Fact]
    public void The_list_is_eight_effects_in_order()
    {
        Assert.Equal(new[]{"follow","firstLight","lighthouse","hearth","meteor","scanner","drift","gears"},FanEffectCatalogue.All.Select(e=>e.Id).ToArray());
        Assert.Equal(new[]{"Follow the desk","First Light","Lighthouse","Hearth","Meteor Shower","Scanner","Slow Drift","Gears"},FanEffectCatalogue.All.Select(e=>e.Name).ToArray());
        Assert.Equal("firstLight",FanEffectCatalogue.Find("firstLight")!.Id);
        Assert.Null(FanEffectCatalogue.Find("ripple"));Assert.Null(FanEffectCatalogue.Find(null));
    }
    [Fact]
    public void The_groups_are_four_in_order()
    {
        Assert.Equal(new[]{"Follows the desk","Staged sequences","All three fans as one picture","Each fan alone"},FanEffectCatalogue.Groups.ToArray());
        Assert.Equal(new[]{"Follows the desk","Staged sequences","All three fans as one picture","All three fans as one picture","All three fans as one picture","All three fans as one picture","All three fans as one picture","Each fan alone"},FanEffectCatalogue.All.Select(e=>e.Group).ToArray());
    }
    static string Line(string id)=>string.Join(",",FanEffectCatalogue.Find(id)!.Settings.Select(s=>s.Key+"="+(s.Options is null?s.Default.ToString():s.Options[0].Value)));
    [Theory]
    [InlineData("follow","")]
    [InlineData("firstLight","speed=50,dir=up,play=once,every=15")]
    [InlineData("lighthouse","speed=50,dir=cw,width=45")]
    [InlineData("hearth","height=55,live=50,col=desk")]
    [InlineData("meteor","speed=50,often=50,dir=fall")]
    [InlineData("scanner","speed=50,thick=35,trail=50")]
    [InlineData("drift","speed=50,size=55,con=50")]
    [InlineData("gears","speed=50,n=2,tail=50")]
    public void Each_effects_settings_and_defaults(string id,string expected)=>Assert.Equal(expected,Line(id));
    [Fact]
    public void Labels_and_ends_are_as_designed()
    {
        var fl=FanEffectCatalogue.Find("firstLight")!.Settings;
        Assert.Equal(new[]{"Speed","Ray direction","Plays","Every"},fl.Select(s=>s.Label).ToArray());
        Assert.Equal("very slow",fl[0].Low);Assert.Equal("fast",fl[0].High);
        Assert.Equal(new[]{"Bottom to top","Top to bottom","Diagonal"},fl[1].Options!.Select(o=>o.Label).ToArray());
        Assert.Equal(new[]{"up","down","diag"},fl[1].Options!.Select(o=>o.Value).ToArray());
        Assert.Equal(new[]{"once","again"},fl[2].Options!.Select(o=>o.Value).ToArray());
        Assert.Equal(new[]{"Once","Again and again"},fl[2].Options!.Select(o=>o.Label).ToArray());
        Assert.Equal(new[]{"15","5","30","60"},fl[3].Options!.Select(o=>o.Value).ToArray());
        Assert.Equal(new[]{"15 minutes","5 minutes","30 minutes","60 minutes"},fl[3].Options!.Select(o=>o.Label).ToArray());
        var lh=FanEffectCatalogue.Find("lighthouse")!.Settings;
        Assert.Equal(new[]{"cw","ccw","swing"},lh[1].Options!.Select(o=>o.Value).ToArray());
        Assert.Equal(new[]{"Clockwise","Anticlockwise","Swings like a pendulum"},lh[1].Options!.Select(o=>o.Label).ToArray());
        Assert.Equal("narrow",lh[2].Low);Assert.Equal("wide",lh[2].High);Assert.Equal("Beam width",lh[2].Label);
        var he=FanEffectCatalogue.Find("hearth")!.Settings;
        Assert.Equal(new[]{"Flame height","Liveliness","Colours"},he.Select(s=>s.Label).ToArray());
        Assert.Equal("low",he[0].Low);Assert.Equal("high",he[0].High);Assert.Equal("calm",he[1].Low);Assert.Equal("wild",he[1].High);
        Assert.Equal(new[]{"A fire in the desk's colours","Classic fire"},he[2].Options!.Select(o=>o.Label).ToArray());
        Assert.Equal(new[]{"desk","fire"},he[2].Options!.Select(o=>o.Value).ToArray());
        var me=FanEffectCatalogue.Find("meteor")!.Settings;
        Assert.Equal(new[]{"Speed","How often","Direction"},me.Select(s=>s.Label).ToArray());
        Assert.Equal("rarely",me[1].Low);Assert.Equal("often",me[1].High);
        Assert.Equal(new[]{"Falling","Rising, like embers"},me[2].Options!.Select(o=>o.Label).ToArray());
        Assert.Equal(new[]{"fall","rise"},me[2].Options!.Select(o=>o.Value).ToArray());
        var sc=FanEffectCatalogue.Find("scanner")!.Settings;
        Assert.Equal(new[]{"Speed","Bar thickness","Trail length"},sc.Select(s=>s.Label).ToArray());
        Assert.Equal("thin",sc[1].Low);Assert.Equal("thick",sc[1].High);Assert.Equal("short",sc[2].Low);Assert.Equal("long",sc[2].High);
        var dr=FanEffectCatalogue.Find("drift")!.Settings;
        Assert.Equal(new[]{"Speed","Cloud size","Contrast"},dr.Select(s=>s.Label).ToArray());
        Assert.Equal("small",dr[1].Low);Assert.Equal("large",dr[1].High);Assert.Equal("soft",dr[2].Low);Assert.Equal("strong",dr[2].High);
        var ge=FanEffectCatalogue.Find("gears")!.Settings;
        Assert.Equal(new[]{"Speed","Comets per ring","Tail length"},ge.Select(s=>s.Label).ToArray());
        Assert.Equal(new[]{"2","1","3"},ge[1].Options!.Select(o=>o.Value).ToArray());
        Assert.Equal(new[]{"Two","One","Three"},ge[1].Options!.Select(o=>o.Label).ToArray());
    }
    [Fact]
    public void Every_is_shown_only_with_again()
    {
        var all=FanEffectCatalogue.All.SelectMany(e=>e.Settings).Where(s=>s.ShownWith is not null).ToList();
        var only=Assert.Single(all);
        Assert.Equal("every",only.Key);Assert.Equal("play=again",only.ShownWith);
    }
    [Fact]
    public void Every_is_listed_5_15_30_60()
    {
        var every=FanEffectCatalogue.Find("firstLight")!.Settings.Single(s=>s.Key=="every");
        Assert.Equal(new[]{"5","15","30","60"},FanEffectCatalogue.Shown(every).Select(o=>o.Value).ToArray());
        Assert.Equal(new[]{"5 minutes","15 minutes","30 minutes","60 minutes"},FanEffectCatalogue.Shown(every).Select(o=>o.Label).ToArray());
        var dir=FanEffectCatalogue.Find("firstLight")!.Settings.Single(s=>s.Key=="dir");
        Assert.Equal(new[]{"up","down","diag"},FanEffectCatalogue.Shown(dir).Select(o=>o.Value).ToArray());
        var gears=FanEffectCatalogue.Find("gears")!.Settings.Single(s=>s.Key=="n");
        Assert.Equal(new[]{"2","1","3"},FanEffectCatalogue.Shown(gears).Select(o=>o.Value).ToArray());
    }
    [Theory]
    [InlineData("follow","The fans do what the keyboard and the rest of the desk do: the same effect, the same colours, in step.")]
    [InlineData("firstLight","Your idea. The fans are dark; a ray of light shoots through all three; each fan catches it and whirls it round; the light spreads until every fan is lit, then settles into the desk's look.")]
    [InlineData("lighthouse","One long soft beam turns slowly about the centre of the middle fan, like a lighthouse, sweeping across the top and bottom fans as it goes round.")]
    [InlineData("hearth","A fire burning up the front of the case: the bottom fan glows hot and steady, the middle fan flickers, and tongues of flame lick into the top fan.")]
    [InlineData("meteor","Every few seconds a bright streak falls from the top fan to the bottom, leaving a sparkling tail that crumbles away; when it lands, the bottom fan gives a small splash of light.")]
    [InlineData("scanner","A soft bar of light glides up the whole stack and back down, slowing at each end, with a fading trail behind it.")]
    [InlineData("drift","Soft clouds of the desk's colours wander slowly over all three fans, like a lava lamp; nothing ever jumps and it never visibly repeats.")]
    [InlineData("gears","Each fan carries bright comets on its ring; the top and bottom fans turn one way and the middle fan the other, in step, like three meshed gears.")]
    public void Each_description_word_for_word(string id,string text)=>Assert.Equal(text,FanEffectCatalogue.Find(id)!.Description);
    [Fact]
    public void Own_colours_by_effect()
    {
        var by=FanEffectCatalogue.All.ToDictionary(e=>e.Id,e=>e.Own);
        Assert.Equal(FanOwnColours.WithStaticOrBreathing,by["follow"]);Assert.Equal(FanOwnColours.WithStaticOrBreathing,by["firstLight"]);
        Assert.Equal(FanOwnColours.Always,by["gears"]);
        foreach(var id in new[]{"lighthouse","hearth","meteor","scanner","drift"}) Assert.Equal(FanOwnColours.Never,by[id]);
    }
    [Fact]
    public void Filled_overlays_saved_values()
    {
        var f=FanEffectCatalogue.Filled("scanner",new Dictionary<string,string>{["thick"]="80"});
        Assert.Equal("speed=50,thick=80,trail=50",string.Join(",",f.Select(p=>p.Key+"="+p.Value)));
        Assert.Equal("speed=50,thick=35,trail=50",string.Join(",",FanEffectCatalogue.Filled("scanner",null).Select(p=>p.Key+"="+p.Value)));
        Assert.Empty(FanEffectCatalogue.Filled("follow",null));
    }
    [Theory]
    [InlineData("scanner","speed","101")]
    [InlineData("scanner","speed","-1")]
    [InlineData("scanner","speed","07")]
    [InlineData("scanner","speed","5.5")]
    [InlineData("scanner","speed","+5")]
    [InlineData("scanner","speed","")]
    [InlineData("lighthouse","dir","left")]
    [InlineData("scanner","colour","x")]
    [InlineData("follow","speed","5")]
    public void Check_refuses(string id,string key,string value)=>
        Assert.Equal("The saved front fans settings aren't ones DeadWare knows.",FanEffectCatalogue.Check(id,new Dictionary<string,string>{[key]=value}));
    [Theory]
    [InlineData("scanner","speed","0")]
    [InlineData("scanner","speed","100")]
    [InlineData("scanner","speed","7")]
    [InlineData("lighthouse","dir","swing")]
    [InlineData("firstLight","every","60")]
    public void Check_accepts(string id,string key,string value)=>Assert.Null(FanEffectCatalogue.Check(id,new Dictionary<string,string>{[key]=value}));
    [Fact]
    public void Check_refuses_an_unknown_effect_and_accepts_null_or_empty()
    {
        Assert.NotNull(FanEffectCatalogue.Check("ripple",new Dictionary<string,string>()));
        Assert.Null(FanEffectCatalogue.Check("gears",null));Assert.Null(FanEffectCatalogue.Check("gears",new Dictionary<string,string>()));
        Assert.NotNull(FanEffectCatalogue.Check("gears",new Dictionary<string,string>{["n"]=null!}));
    }
}
