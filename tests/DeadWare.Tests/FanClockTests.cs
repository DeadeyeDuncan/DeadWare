using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanClockTests
{
    static FanScene Scene(string effect="scanner",bool dark=false,params (string k,string v)[] set)
    {
        var d=new Dictionary<string,string>(FanEffectCatalogue.Filled(effect,null));
        foreach(var (k,v) in set) d[k]=v;
        return new(effect,d,EffectKind.Static,null,[],new Rgb(0x46,0x82,0xB4),[null,null,null],null,null,100,dark,FanStore.Black,FanMap.Default,0);
    }
    [Fact]
    public void A_restart_starts_at_0()=>Assert.Equal(2.0,FanClocks.T(FanClocks.Restart(Scene(),1000),3000),1e-9);
    [Fact]
    public void A_speed_change_does_not_move_t()
    {
        var a=Scene();var c=FanClocks.Restart(a,1000);
        var b=Scene(set:[("speed","100")]);
        var n=FanClocks.Next(a,b,c,3000);
        Assert.Equal(2.0,FanClocks.T(n,3000),1e-9);Assert.Equal(8.0,FanClocks.T(n,4000),1e-9);
    }
    [Theory]
    [InlineData("scanner","0",1.0/6)]
    [InlineData("scanner","50",1.0)]
    [InlineData("scanner","100",6.0)]
    public void Rate(string effect,string speed,double expected)=>Assert.Equal(expected,FanClocks.Rate(Scene(effect,set:[("speed",speed)])),1e-9);
    [Theory]
    [InlineData("hearth")]
    [InlineData("follow")]
    public void Rate_is_1_without_a_speed(string effect)=>Assert.Equal(1.0,FanClocks.Rate(Scene(effect,set:[("speed","100")])),1e-9);
    [Fact]
    public void Another_effect_restarts()
    {
        var a=Scene();var c=FanClocks.Restart(a,1000);
        var n=FanClocks.Next(a,Scene("gears"),c,5000);
        Assert.Equal(0,n.Base);Assert.Equal(5000,n.AtMs);Assert.Equal(5000,n.PlayedMs);
    }
    [Theory]
    [InlineData("dir","down")]
    [InlineData("play","again")]
    public void First_lights_direction_or_plays_restarts(string key,string value)
    {
        var a=Scene("firstLight");var c=FanClocks.Restart(a,1000);
        var n=FanClocks.Next(a,Scene("firstLight",set:[(key,value)]),c,5000);
        Assert.Equal(0,n.Base);Assert.Equal(5000,n.AtMs);Assert.Equal(5000,n.PlayedMs);
    }
    [Fact]
    public void A_dark_scene_that_becomes_lit_does_not_restart()
    {
        var a=Scene(dark:true);var c=FanClocks.Restart(a,1000);
        var n=FanClocks.Next(a,Scene(),c,5000);
        Assert.Equal(c,n);Assert.Equal(4.0,FanClocks.T(n,5000),1e-9);
    }
    [Fact]
    public void A_first_light_restarted_in_the_dark_is_owed_once()
    {
        var dark=Scene("firstLight",true);var lit=Scene("firstLight");
        var c=FanClocks.Restart(dark,1000);
        Assert.True(c.Owed);
        c=FanClocks.Restart(dark,2000,c.Owed);
        Assert.True(c.Owed);
        var n=FanClocks.Next(dark,lit,c,5000);
        Assert.Equal(0,n.Base);Assert.Equal(5000,n.AtMs);Assert.False(n.Owed);
        var m=FanClocks.Next(lit,dark,n,8000);
        var k=FanClocks.Next(dark,lit,m,9000);
        Assert.Equal(n,k);
    }
    [Fact]
    public void Choosing_another_effect_drops_what_is_owed()
    {
        var fl=Scene("firstLight",true);var gears=Scene("gears",true);
        var c=FanClocks.Restart(fl,1000);Assert.True(c.Owed);
        var n=FanClocks.Next(fl,gears,c,2000);
        Assert.False(n.Owed);
        var m=FanClocks.Next(gears,Scene("gears"),n,3000);
        Assert.Equal(n,m);Assert.False(m.Owed);
    }
    [Fact]
    public void Again_and_again_repeats_in_real_minutes()
    {
        var s=Scene("firstLight",set:[("play","again"),("every","5")]);
        var c=FanClocks.Restart(s,0);
        Assert.Equal(300000,c.NextMs);
        Assert.Equal(c,FanClocks.Tick(s,c,299999));
        var r=FanClocks.Tick(s,c,300000);
        Assert.Equal(300000,r.PlayedMs);Assert.Equal(0,r.Base);Assert.Equal(300000,r.AtMs);Assert.Equal(600000,r.NextMs);
        var fast=Scene("firstLight",set:[("play","again"),("every","5"),("speed","100")]);
        var f=FanClocks.Restart(fast,0);
        Assert.Equal(300000,f.NextMs);
        Assert.Equal(f,FanClocks.Tick(fast,f,299999));
        Assert.Equal(300000,FanClocks.Tick(fast,f,300000).PlayedMs);
    }
    [Fact]
    public void Every_changed_moves_the_next_play()
    {
        var a=Scene("firstLight",set:[("play","again"),("every","5")]);
        var c=FanClocks.Restart(a,0);
        var b=Scene("firstLight",set:[("play","again"),("every","15")]);
        var n=FanClocks.Next(a,b,c,60000);
        Assert.Equal(900000,n.NextMs);Assert.Equal(0,n.PlayedMs);
    }
    [Theory]
    [InlineData(8300,1.0)]
    [InlineData(9050,0.5)]
    [InlineData(9900,0.0)]
    public void Fade(double now,double expected)
    {
        var c=new FanClock(0,0,1,0,false,10000);
        Assert.Equal(expected,FanClocks.Fade(c,now),1e-9);
    }
    [Fact]
    public void Fade_is_1_without_a_next_play()=>Assert.Equal(1.0,FanClocks.Fade(new FanClock(0,0,1,0),5000),1e-9);
    [Fact]
    public void A_direction_change_in_the_dark_keeps_what_is_owed()
    {
        var a=Scene("firstLight",true);var c=FanClocks.Restart(a,1000);Assert.True(c.Owed);
        var n=FanClocks.Next(a,Scene("firstLight",true,("dir","down")),c,2000);
        Assert.Equal(0,n.Base);Assert.Equal(2000,n.AtMs);Assert.True(n.Owed);
        var m=FanClocks.Next(Scene("gears",true),Scene("firstLight",true,("dir","down")),FanClocks.Restart(Scene("gears",true),500),2500);
        Assert.True(m.Owed);
    }
    [Fact]
    public void A_direction_change_in_the_light_plays_and_clears_owed()
    {
        var dark=Scene("firstLight",true);var c=FanClocks.Restart(dark,1000);Assert.True(c.Owed);
        var n=FanClocks.Next(dark,Scene("firstLight",false,("dir","down")),c,3000);
        Assert.Equal(0,n.Base);Assert.Equal(3000,n.AtMs);Assert.Equal(3000,n.PlayedMs);Assert.False(n.Owed);
        var lit=Scene("firstLight");var lc=FanClocks.Restart(lit,1000);
        var p=FanClocks.Next(lit,Scene("firstLight",false,("play","again")),lc,4000);
        Assert.Equal(4000,p.AtMs);Assert.False(p.Owed);
    }
}
