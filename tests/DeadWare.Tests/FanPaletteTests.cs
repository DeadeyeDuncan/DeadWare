using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanPaletteTests
{
    static string Hex(FanColor c){byte B(double v)=>(byte)Math.Round(v*255,MidpointRounding.AwayFromZero);return $"{B(c.R):X2}{B(c.G):X2}{B(c.B):X2}";}
    static Rgb[] Of(params string[] hex)=>hex.Select(h=>{Rgb.TryParse(h,out var c);return c;}).ToArray();
    [Fact]
    public void Two_colours()
    {
        var p=FanPalette.For(Of("#4682B4","#FF8A3D"),0);
        Assert.Equal("4682B4",Hex(p.C0));Assert.Equal("FF8A3D",Hex(p.C1));Assert.Equal("FFBB8E",Hex(p.Hot));Assert.False(p.One);
    }
    [Fact]
    public void One_colour_adds_a_lighter_shade()
    {
        var p=FanPalette.For(Of("#4682B4"),0);
        Assert.Equal("4682B4",Hex(p.C0));Assert.Equal("A3C1DA",Hex(p.C1));Assert.True(p.One);
        Assert.Equal("4682B4",Hex(p.At(0)));Assert.Equal("A3C1DA",Hex(p.At(1)));
    }
    [Fact]
    public void No_colours_travel_round_the_rainbow()
    {
        var a=FanPalette.For([],0);
        Assert.Equal("0066FF",Hex(a.C0));Assert.Equal("FF006B",Hex(a.C1));Assert.False(a.One);
        Assert.Equal("FF9900",Hex(FanPalette.For([],10000).C0));
    }
    [Fact]
    public void Five_colours_use_the_first_two_and_at_runs_through_all()
    {
        var p=FanPalette.For(Of("#FF0000","#00FF00","#0000FF","#FFFF00","#FFFFFF"),0);
        Assert.Equal("FF0000",Hex(p.C0));Assert.Equal("00FF00",Hex(p.C1));
        Assert.Equal("0000FF",Hex(p.At(0.5)));Assert.Equal("808080",Hex(p.At(0.625)));Assert.Equal("FFFFFF",Hex(p.At(1)));
    }
}
