using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanEffectsTests
{
    static readonly Rgb Blue=new(0x46,0x82,0xB4),Orange=new(0xFF,0x8A,0x3D),Violet=new(0xC7,0x7D,0xFF);
    static readonly string[] Ids=[FanEffectCatalogue.Follow,FanEffectCatalogue.FirstLight,FanEffectCatalogue.Lighthouse,FanEffectCatalogue.Hearth,FanEffectCatalogue.Meteor,FanEffectCatalogue.Scanner,FanEffectCatalogue.Drift,FanEffectCatalogue.Gears];
    static FanScene Scene(string effect,string settings="",EffectKind kind=EffectKind.Static,EffectParams? deskParams=null,DeskPoint? point=null,bool dark=false,Rgb?[]? own=null)
    {
        var set=new Dictionary<string,string>(FanEffectCatalogue.Filled(effect,null));
        foreach(var part in settings.Split(';',StringSplitOptions.RemoveEmptyEntries)){var kv=part.Split('=');set[kv[0]]=kv[1];}
        return new(effect,set,kind,deskParams,[Blue,Orange],Blue,own??[null,null,null],point,null,100,dark,FanStore.Black,FanMap.Default,0);
    }
    static Rgb[] Shown(FanScene s,double t,double now=0,double fade=1)=>FanEffects.Frame(s,t,now,fade).Select(FanBytes.Shown).ToArray();
    static double Peak(FanColor c)=>Math.Max(c.R,Math.Max(c.G,c.B));
    static string Hex(Rgb c)=>$"{c.R:X2}{c.G:X2}{c.B:X2}";
    static readonly int[] RefLights=[0,4,7,10,13,20,26,36,42];
    [Theory]
    [InlineData("lighthouse","dir=cw;width=45",0.0,"070D12 070D12 070D12 070D12 070D12 0A0F13 936C53 0E1114 1A1716")]
    [InlineData("lighthouse","dir=cw;width=45",1.0,"1E1C1D 070D12 070D12 8A664F FFC492 080D12 A57353 090E12 0C1013")]
    [InlineData("lighthouse","dir=ccw;width=45",1.0,"0A0E13 090E12 090E13 0B0F13 0B0F13 101316 181718 070D12 FFF7BD")]
    [InlineData("lighthouse","dir=swing;width=45",1.0,"0B0F13 090E13 0A0F13 0D1013 0D1013 080E12 342A24 070D12 0B0F14")]
    [InlineData("scanner","thick=35;trail=50",0.0,"091016 081016 D4B19D 847168 081016 081016 081016 081016 081016")]
    [InlineData("scanner","thick=35;trail=50",1.0,"503627 5A3C29 2A221E 322620 A8663C 081016 453124 081016 081016")]
    [InlineData("gears","n=2;tail=50",0.0,"4D2912 8A4B21 040709 264661 0D0703 101D28 391F0E 8A4B21 264661")]
    [InlineData("gears","n=2;tail=50",0.5,"4D2912 0D0703 FF9344 040709 4886BA 040709 0D0703 0D0703 040709")]
    [InlineData("gears","n=1;tail=50",0.5,"4D2912 040709 040709 192E3F 4886BA 325D81 040709 040709 192E3F")]
    [InlineData("firstLight","dir=up;play=once",0.1,"000000 000000 000000 000000 000000 000000 000000 000000 000000")]
    [InlineData("firstLight","dir=up;play=once",2.5,"121010 000000 6B4E3C 060403 000000 000000 775743 443226 000000")]
    [InlineData("firstLight","dir=down;play=once",2.5,"121010 000000 000000 443226 251B15 775743 000000 060403 000000")]
    // The next four rows are not in the brief: the mockup's own meteor, hearth and drift run on the default map's lights (by the directing session's method), so a change to those three constants is caught.
    [InlineData("meteor","often=50;dir=fall",1.0,"FFDCA7 211D1B 060B0E 060B0F 1A1818 060B0F 161A1F 060B0F 080E13")]
    [InlineData("meteor","often=50;dir=fall",3.0,"060B0E 060B0E 060B0F 060B0F 060A0E 654D3E 060A0E 060C10 14171A")]
    [InlineData("hearth","height=55;live=50;col=desk",3.0,"FFDCC5 FF8A3E FFDCC5 FFDCC5 FFDCC5 FFB17E 768495 101E2A 2C5372")]
    [InlineData("firstLight","dir=up;play=once",3.0,"0C0B0B 000000 392C24 B4896E 030302 020201 080605 000000 2D2119")]
    [InlineData("firstLight","dir=up;play=once",4.4,"81A5C5 4F93CC 4F93CC 4F93CC 4F93CC 58A3E2 58A3E2 93BFE8 74B6EE")]
    [InlineData("drift","size=55;con=50",20.0,"264661 356389 5A3115 152736 436E93 1E384E 203C53 62422F 3D4854")]
    public void The_reference_table(string effect,string settings,double t,string expected)
    {
        var shown=Shown(Scene(effect,settings),t);
        var want=expected.Split(' ');
        for(var k=0;k<RefLights.Length;k++)
        {
            var w=Convert.ToInt32(want[k],16);int wr=w>>16&255,wg=w>>8&255,wb=w&255;var got=shown[RefLights[k]];
            Assert.True(Math.Abs(got.R-wr)<=2&&Math.Abs(got.G-wg)<=2&&Math.Abs(got.B-wb)<=2,$"{effect} {settings} t={t} light {RefLights[k]}: expected {want[k]}, got {Hex(got)}");
        }
    }
    // All 48 lights at 4.3 s, from the mockup's own first-light function on the default map: the rings close, with sparkles (white-topped lights).
    [Fact]
    public void First_light_sparkles_as_the_ring_closes()
    {
        const string want="A3B7CD A3B7CD A3B7CD A3B7CD 549CD8 E1FFFF E1FFFF E1FFFF 549CD8 549CD8 549CD8 E1FFFF 549CD8 549CD8 549CD8 549CD8 E3D9D9 E3D9D9 E3D9D9 E3D9D9 5DAAEB FFFFFF 5CAAEC 5CAAEC 5CAAEC 5CAAEC 7BB4E5 76B2E6 71B1E7 6CAFE8 FFFFFF FFFFFF 7C716C 7C716C 7C716C 7C716C 99C0E4 5EABEA 64AEEB 6AB0EB 6FB2EB 74B4EA 7AB5E9 D9FFFF 84B9E8 E2FFFF E7FFFF ECFFFF";
        var w=want.Split(' ');var shown=Shown(Scene("firstLight","dir=up;play=once"),4.3);
        for(var i=0;i<48;i++)
        {
            var v=Convert.ToInt32(w[i],16);var g=shown[i];
            Assert.True(Math.Abs(g.R-(v>>16&255))<=2&&Math.Abs(g.G-(v>>8&255))<=2&&Math.Abs(g.B-(v&255))<=2,$"light {i}: expected {w[i]}, got {Hex(g)}");
        }
    }
    [Fact]
    public void The_same_inputs_give_the_same_frame_twice()
    {
        foreach(var id in Ids)
        {
            var s=Scene(id,kind:EffectKind.Wave,deskParams:new(){Speed=50,Spread=50,Colors=["#4682B4","#FF8A3D"]},point:new(0.5,0.5));
            Assert.Equal(FanEffects.Frame(s,1.234,5678),FanEffects.Frame(s,1.234,5678));
        }
    }
    [Fact]
    public void Every_part_is_finite_and_not_negative()
    {
        foreach(var id in Ids)
            foreach(var t in new[]{0,0.5,3,30,300})
                foreach(var c in FanEffects.Frame(Scene(id),t,5678))
                    foreach(var v in new[]{c.R,c.G,c.B}) Assert.True(double.IsFinite(v)&&v>=0,$"{id} t={t}: {c}");
    }
    [Fact]
    public void First_light_is_black_at_0_1()
    {
        var f=FanEffects.Frame(Scene("firstLight"),0.1,0);
        Assert.Equal(48,f.Length);Assert.All(f,c=>Assert.Equal(new FanColor(0,0,0),c));
    }
    [Fact]
    public void At_0_75_the_ray_is_at_the_top_fans_lowest_light()
    {
        var f=FanEffects.Frame(Scene("firstLight"),0.75,0);
        Assert.True(Peak(f[40])>1.2);
        Assert.True(Peak(f[40])>10*Peak(f[32]));
        Assert.True(Peak(f[40])>10*Peak(f[8]));
    }
    [Fact]
    public void At_6_first_light_equals_follow_the_desk()
    {
        Assert.Equal(Shown(Scene("follow"),0),Shown(Scene("firstLight"),6));
        Rgb?[] own=[null,Violet,null];
        var follow=Shown(Scene("follow",own:own),0);
        Assert.Equal(follow,Shown(Scene("firstLight",own:own),6));
        Assert.Equal(Violet,follow[20]);
        Assert.Equal(Blue,follow[0]);
    }
    [Fact]
    public void Follow_the_desk_equals_evaluate_byte_for_byte()
    {
        var q=new EffectParams{Speed=50,Spread=50,Colors=["#4682B4","#FF8A3D"]};
        var pt=new DeskPoint(0.62,0.71);
        var s=Scene("follow",kind:EffectKind.Wave,deskParams:q,point:pt);
        var shown=Shown(s,0,1234);
        foreach(var l in FanMap.Default.Lights) Assert.Equal(LightingEffects.Evaluate(EffectKind.Wave,FanMap.PointOf(pt,l),1234,q,Blue),shown[l.Index]);
        Assert.True(shown.Distinct().Count()>1);
        Assert.All(Shown(Scene("follow"),0,1234),c=>Assert.Equal(Blue,c));
    }
    [Fact]
    public void Follow_the_desk_shows_a_fans_own_colour_only_with_static_or_breathing()
    {
        Rgb?[] own=[null,Violet,null];
        Assert.Equal(Blue,Shown(Scene("follow",kind:EffectKind.Wave,own:own),0)[20]);
        Assert.Equal(Blue,Shown(Scene("follow",kind:EffectKind.Spectrum,own:own),0)[20]);
        Assert.Equal(Violet,Shown(Scene("follow",kind:EffectKind.Static,own:own),0)[20]);
    }
    [Fact]
    public void Scanners_bar_is_at_the_bottom_at_0()
    {
        var f=FanEffects.Frame(Scene("scanner","thick=35;trail=50"),0,0);
        // The brief says ten times, but the mockup's own D4B19D and AD9283 against 081016 are 9.6 and 7.9 times (brief figure wrong); 5 is the bound used.
        Assert.True(Peak(f[7])>5*Peak(f[36]));
        Assert.True(Peak(f[8])>5*Peak(f[36]));
    }
    static int Brightest(FanColor[] f,int from,int to)=>Enumerable.Range(from,to-from).MaxBy(i=>Peak(f[i]));
    [Fact]
    public void Gears_middle_fan_turns_against_the_others()
    {
        var s=Scene("gears","n=2;tail=50");
        var a=FanEffects.Frame(s,0,0);var b=FanEffects.Frame(s,0.25,0);
        Assert.Equal(5,Brightest(a,4,16));
        Assert.Equal(6,Brightest(b,4,16));
        Assert.Equal(24,Brightest(a,20,32));
        Assert.Equal(23,Brightest(b,20,32));
    }
    [Fact]
    public void Gears_uses_a_fans_own_colour_on_its_ring()
    {
        Rgb?[] own=[new Rgb(0x52,0xE0,0x8A),null,null];
        var f=FanEffects.Frame(Scene("gears","n=1;tail=50",own:own),0.5,0);
        var top=FanBytes.Shown(f[Brightest(f,4,16)]);
        Assert.True(top.G>top.R&&top.G>top.B);
        var other=FanBytes.Shown(f[Brightest(f,36,48)]);
        Assert.True(other.B>other.G);
    }
    [Fact]
    public void Lighthouses_beam_is_along_plus_x_at_0()
    {
        var f=FanEffects.Frame(Scene("lighthouse","dir=cw;width=45"),0,0);
        Assert.True(Peak(f[27])>10*Peak(f[21]));
    }
    static int Step(string effect,string settings,double t)
    {
        var s=Scene(effect,settings);var a=Shown(s,t);var b=Shown(s,t+0.04);var m=0;
        for(var i=0;i<48;i++) m=Math.Max(m,Math.Max(Math.Abs(a[i].R-b[i].R),Math.Max(Math.Abs(a[i].G-b[i].G),Math.Abs(a[i].B-b[i].B))));
        return m;
    }
    [Theory]
    [InlineData(0.0)]
    [InlineData(7.3)]
    [InlineData(123.4)]
    public void Slow_drift_never_jumps(double t)=>Assert.True(Step("drift","speed=50;size=55;con=50",t)<=8);
    // The bounds below were computed from the mockup's own hearth; never change an effect to meet a bound.
    [Theory]
    [InlineData("col=desk",0.0,45)]
    [InlineData("col=desk",7.3,34)]
    [InlineData("col=desk",123.4,58)]
    [InlineData("col=fire",0.0,46)]
    [InlineData("col=fire",7.3,56)]
    [InlineData("col=fire",123.4,82)]
    public void Hearths_step_is_the_mockups(string settings,double t,int expected)=>Assert.InRange(Step("hearth","height=55;live=50;"+settings,t),expected-2,expected+2);
    [Fact]
    public void A_dark_scene_is_black()
    {
        foreach(var id in Ids)
        {
            var f=FanEffects.Frame(Scene(id,dark:true),2.5,0);
            Assert.Equal(48,f.Length);Assert.All(f,c=>Assert.Equal(new FanColor(0,0,0),c));
            Assert.Equal(new FanColor(0,0,0),FanEffects.Light(Scene(id,dark:true),FanMap.Default.Lights[4],2.5,0));
        }
    }
    [Fact]
    public void Light_is_the_frames_light()
    {
        var s=Scene("scanner");var f=FanEffects.Frame(s,1,0);
        foreach(var l in FanMap.Default.Lights) Assert.Equal(f[l.Index],FanEffects.Light(s,l,1,0));
    }
    [Fact]
    public void Fade_multiplies_every_colour()
    {
        var s=Scene("scanner");var full=FanEffects.Frame(s,1,0);var half=FanEffects.Frame(s,1,0,0.5);
        for(var i=0;i<48;i++)
        {
            Assert.Equal(full[i].R*0.5,half[i].R,1e-12);Assert.Equal(full[i].G*0.5,half[i].G,1e-12);Assert.Equal(full[i].B*0.5,half[i].B,1e-12);
        }
        Assert.True(Peak(full[7])>0.05);
    }

    // Deferred minor (final review): an effect's settings are read the same way whatever the PC's number format is. Here a culture whose minus
    // sign is "4" would read the width "45" as -5 if the settings were parsed with the current culture.
    [Fact]
    public void Settings_are_read_whatever_the_number_format()
    {
        var s=Scene(FanEffectCatalogue.Lighthouse,"dir=cw;width=45");
        var expected=Shown(s,1.0);
        var before=System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            var odd=(System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NegativeSign="4";
            System.Globalization.CultureInfo.CurrentCulture=odd;
            Assert.True(int.TryParse("45",out var n)&&n==-5);                   // the culture really reads it differently
            Assert.Equal(expected,Shown(s,1.0));
            var scanner=Scene(FanEffectCatalogue.Scanner,"speed=45");             // the clock's speed and First Light's "every" too
            Assert.Equal(Math.Pow(6,-0.1),FanClocks.Rate(scanner),9);
            Assert.Equal(45*60000.0,FanClocks.Restart(Scene(FanEffectCatalogue.FirstLight,"play=again;every=45"),0).NextMs);
        }
        finally{System.Globalization.CultureInfo.CurrentCulture=before;}
    }
}
