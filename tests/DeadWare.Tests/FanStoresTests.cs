using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanStoresTests
{
    static LightingSettings S(string letGo,params string[] colours)
    {
        var s=new LightingSettings();s.Fans.WhenLetGo=letGo;s.Effect.Wave.Colors=colours.ToList();return s;
    }
    static string H(Rgb c)=>c.ToHex();
    [Theory]
    [InlineData("desk",2,"ColorShift","#4682B4","#FF8A3D")]
    [InlineData("desk",1,"Static","#4682B4","#000000")]
    [InlineData("desk",0,"Rainbow","#000000","#000000")]
    [InlineData("rainbow",2,"Rainbow","#000000","#000000")]
    public void The_stored_effect(string letGo,int n,string kind,string a,string b)
    {
        var all=new[]{"#4682B4","#FF8A3D"};
        var st=FanStores.For(S(letGo,all.Take(n).ToArray()),null,false);
        Assert.Equal(kind,st.Kind.ToString());Assert.Equal(a,H(st.A));Assert.Equal(b,H(st.B));
    }
    [Fact]
    public void Page_brightness_tunes_the_stored_colours()
    {
        var s=S("desk","#4682B4","#FF8A3D");s.Brightness=50;
        var st=FanStores.For(s,null,false);
        Assert.Equal("#23415A",H(st.A));Assert.Equal("#80451F",H(st.B));
    }
    // Final review D8 (design 5.8): the fans' device brightness and colour correction tune the stored colours too, with the page's brightness, so
    // the hand-back does not jump to brighter or differently coloured fans. Directly and through FanScenes.Build with a nodepro tuning.
    [Fact]
    public void The_device_tuning_tunes_the_stored_colours()
    {
        var tuning=new DeviceTuning{Brightness=50,Correction=new DeviceCorrection{R=100,G=60,B=80}};
        Rgb Tuned(string hex,int page){Rgb.TryParse(hex,out var c);return LightingLayers.TuneExact(c.R,c.G,c.B,tuning,page);}
        var two=S("desk","#4682B4","#FF8A3D");two.Brightness=80;
        var st=FanStores.For(two,tuning,false);
        Assert.Equal(FanStoreKind.ColorShift,st.Kind);
        Assert.Equal(Tuned("#4682B4",80),st.A);Assert.Equal(Tuned("#FF8A3D",80),st.B);
        Assert.NotEqual(FanStores.For(two,null,false),st);
        var one=FanStores.For(S("desk","#4682B4"),tuning,false);
        Assert.Equal(new FanStore(FanStoreKind.Static,Tuned("#4682B4",100)),one);
        Assert.NotEqual(FanStores.For(S("desk","#4682B4"),null,false),one);
        two.Devices=new(){[FanIdentity.Key]=tuning};
        Assert.Equal(st,FanScenes.Build(two,null,FanMap.Default,0).Store);
    }
    [Theory]
    [InlineData("desk")]
    [InlineData("rainbow")]
    public void A_dark_scene_stores_static_black_whatever_the_choice(string letGo)
    {
        var st=FanStores.For(S(letGo,"#4682B4","#FF8A3D"),null,true);
        Assert.Equal(FanStoreKind.Static,st.Kind);Assert.Equal("#000000",H(st.A));Assert.True(st.IsBlack);
    }
    [Fact]
    public void Describe()
    {
        Assert.Equal("Rainbow Wave",FanStores.Describe(new(FanStoreKind.Rainbow),false));
        Assert.Equal("Color Shift, 2 colours",FanStores.Describe(new(FanStoreKind.ColorShift,new(1,2,3),new(4,5,6)),false));
        Assert.Equal("Static, 1 colour",FanStores.Describe(new(FanStoreKind.Static,new(1,2,3)),false));
        Assert.Equal("Static, black: the lights are off",FanStores.Describe(FanStore.Black,true));
    }
    [Fact]
    public void Build_carries_the_shown_settings()
    {
        var s=S("desk","#4682B4","#FF8A3D");s.Fans.Effect="scanner";s.Fans.Settings["scanner"]=new(){["speed"]="80"};s.Fans.OwnColors=["#112233",null,null];s.Brightness=50;
        s.Layout.Zones["nodepro#0"]=new DeskPoint(0.25,0.75);
        var sc=FanScenes.Build(s,null,FanMap.Default,7);
        Assert.Equal("scanner",sc.Effect);Assert.Equal("80",sc.Settings["speed"]);Assert.Equal("35",sc.Settings["thick"]);
        Assert.Equal(2,sc.WaveColours.Count);Assert.Equal(new Rgb(0x46,0x82,0xB4),sc.Shared);
        Assert.Equal(new Rgb(0x11,0x22,0x33),sc.Own[0]);Assert.Null(sc.Own[1]);Assert.Equal(new DeskPoint(0.25,0.75),sc.Point);
        Assert.Equal(50,sc.PageBrightness);Assert.False(sc.Dark);Assert.Equal(FanStoreKind.ColorShift,sc.Store.Kind);Assert.Equal(7,sc.Origin);
    }
    [Fact]
    public void An_unplaced_device_has_no_point_and_lights_off_is_dark()
    {
        var s=S("desk");s.Layout.Zones["nodepro#0"]=new DeskPoint(0.25,0.75);s.Layout.Unplaced.Add("nodepro");s.LightsOn=false;
        var sc=FanScenes.Build(s,null,FanMap.Default,0);
        Assert.Null(sc.Point);Assert.True(sc.Dark);Assert.True(sc.Store.IsBlack);Assert.False(FanScenes.Moves(sc));
    }
    [Fact]
    public void Same_compares_by_content()
    {
        var s=S("desk","#4682B4");
        var a=FanScenes.Build(s,null,FanMap.Default,0);var b=FanScenes.Build(s,null,FanMap.Default,0);
        Assert.True(FanScenes.Same(a,b));Assert.True(FanScenes.Same(null,null));Assert.False(FanScenes.Same(a,null));Assert.False(FanScenes.Same(null,a));
        Assert.False(FanScenes.Same(a,FanScenes.Build(s,null,FanMap.Default,1)));
    }
    static object[] C(string what,Action<LightingSettings> change)=>[what,change];
    public static IEnumerable<object[]> Changes()
    {
        yield return C("effect",s=>s.Fans.Effect="gears");
        yield return C("setting",s=>s.Fans.Settings["scanner"]=new(){["speed"]="80"});
        yield return C("deskKind",s=>s.Effect.Kind="Spectrum");
        yield return C("deskParams",s=>s.Effect.Wave.Speed=77);
        yield return C("wave colour",s=>s.Effect.Wave.Colors.Add("#FF8A3D"));
        yield return C("shared",s=>s.DefaultColor="#112233");
        yield return C("own",s=>s.Fans.OwnColors=["#112233",null,null]);
        yield return C("point",s=>s.Layout.Zones["nodepro#0"]=new DeskPoint(0.1,0.2));
        yield return C("tuning",s=>s.Devices["nodepro"]=new DeviceTuning{Brightness=40});
        yield return C("page brightness",s=>s.Brightness=60);
        yield return C("store",s=>s.Fans.WhenLetGo="desk");
    }
    [Theory,MemberData(nameof(Changes))]
    public void Same_sees_every_member_change(string what,Action<LightingSettings> change)
    {
        var s=S("rainbow","#4682B4");s.Fans.Effect="scanner";s.Effect.Kind="Wave";
        var a=FanScenes.Build(s,null,FanMap.Default,0);
        change(s);
        Assert.False(FanScenes.Same(a,FanScenes.Build(s,null,FanMap.Default,0)),what);
    }
    [Fact]
    public void Build_takes_the_shared_colour_from_the_listed_device_and_at_most_8_wave_colours()
    {
        var s=S("desk","#010101","#020202","#030303","#040404","#050505","#060606","#070707","#080808","#090909");
        s.ZoneColors["nodepro#0"]=new ZoneColorEntry{Color="#112233",ZoneName="Fans"};
        var dev=new LightingDevice("nodepro","Lighting Node Pro",0,[new LightingZone(0,"Fans",48)],[],0);
        var sc=FanScenes.Build(s,dev,FanMap.Default,0);
        Assert.Equal(new Rgb(0x11,0x22,0x33),sc.Shared);
        Assert.Equal(8,sc.WaveColours.Count);Assert.Equal(new Rgb(8,8,8),sc.WaveColours[7]);
        Assert.Equal(new Rgb(0x46,0x82,0xB4),FanScenes.Build(s,null,FanMap.Default,0).Shared);
    }
    [Fact]
    public void Same_sees_the_wave_colours_alone()
    {
        // A static desk effect has no params and a rainbow store ignores the colours, so only WaveColours differs.
        var s=S("rainbow","#4682B4");
        var a=FanScenes.Build(s,null,FanMap.Default,0);s.Effect.Wave.Colors.Add("#FF8A3D");var b=FanScenes.Build(s,null,FanMap.Default,0);
        Assert.Equal(a.Store,b.Store);Assert.Null(b.DeskParams);Assert.False(FanScenes.Same(a,b));
    }
    [Fact]
    public void Same_sees_lights_off_alone()
    {
        // A black Static store is the same lit or dark, so only Dark differs.
        var s=S("desk","#000000");
        var a=FanScenes.Build(s,null,FanMap.Default,0);s.LightsOn=false;var b=FanScenes.Build(s,null,FanMap.Default,0);
        Assert.Equal(a.Store,b.Store);Assert.False(FanScenes.Same(a,b));
    }
    [Fact]
    public void Same_sees_a_different_map()
    {
        var s=S("desk");var rows=FanMap.Default.Rows.ToList();rows[1]=rows[1] with{RimFirstDeg=10};
        Assert.False(FanScenes.Same(FanScenes.Build(s,null,FanMap.Default,0),FanScenes.Build(s,null,FanMap.From(rows),0)));
    }
    [Theory]
    [InlineData("follow","Static",false)]
    [InlineData("follow","Wave",true)]
    [InlineData("firstLight","Static",true)]
    [InlineData("gears","Static",true)]
    [InlineData("scanner","Wave",true)]
    public void Which_effects_move(string effect,string desk,bool moves)
    {
        var s=S("desk");s.Fans.Effect=effect;s.Effect.Kind=desk;
        Assert.Equal(moves,FanScenes.Moves(FanScenes.Build(s,null,FanMap.Default,0)));
    }
    [Theory]
    [InlineData("follow","Wave")]
    [InlineData("firstLight","Static")]
    [InlineData("scanner","Wave")]
    public void A_dark_scene_never_moves(string effect,string desk)
    {
        var s=S("desk");s.Fans.Effect=effect;s.Effect.Kind=desk;s.LightsOn=false;
        Assert.False(FanScenes.Moves(FanScenes.Build(s,null,FanMap.Default,0)));
    }
}
