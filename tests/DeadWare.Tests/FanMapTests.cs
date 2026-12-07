using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanMapTests
{
    [Fact]
    public void Every_index_appears_once_and_each_fan_has_4_centre_and_12_rim()
    {
        var l=FanMap.Default.Lights;
        Assert.Equal(48,l.Count);
        Assert.Equal(Enumerable.Range(0,48),l.Select(x=>x.Index));
        foreach(var fan in new[]{0,1,2})
        {
            Assert.Equal(4,l.Count(x=>x.Fan==fan&&!x.Rim));
            Assert.Equal(12,l.Count(x=>x.Fan==fan&&x.Rim));
        }
    }
    [Fact]
    public void The_default_light_4_is_at_150_and_light_15_at_120()
    {
        var a=FanMap.Default.Lights[4];var b=FanMap.Default.Lights[15];
        Assert.Equal(150,a.Angle*180/Math.PI,1e-9);Assert.Equal(0,a.Fan);Assert.True(a.Rim);
        Assert.Equal(120,b.Angle*180/Math.PI,1e-9);Assert.Equal(0,b.Fan);Assert.True(b.Rim);
    }
    [Fact]
    public void Default_coordinates()
    {
        var l=FanMap.Default.Lights;
        Assert.Equal(0,l[0].X,1e-6);Assert.Equal(0.34,l[0].Ly,1e-6);Assert.Equal(-2.01,l[0].Y,1e-6);Assert.Equal(0.2,l[0].H,1e-6);
        Assert.Equal(-0.8660254,l[4].X,1e-6);Assert.Equal(-1.85,l[4].Y,1e-6);Assert.Equal(0.2238806,l[4].H,1e-6);
        Assert.Equal(0,l[40].X,1e-6);Assert.Equal(1.35,l[40].Y,1e-6);Assert.Equal(0.7014925,l[40].H,1e-6);
    }
    [Fact]
    public void A_mirrored_row_gives_mirrored_X()
    {
        var rows=FanMap.Default.Rows.ToList();
        rows[0]=rows[0] with{CentreFirstDeg=90,CentreClockwise=true,RimFirstDeg=30,RimClockwise=true};
        var m=FanMap.From(rows);
        for(var i=0;i<16;i++)
        {
            Assert.Equal(-FanMap.Default.Lights[i].X,m.Lights[i].X,1e-9);
            Assert.Equal(FanMap.Default.Lights[i].Ly,m.Lights[i].Ly,1e-9);
        }
    }
    [Fact]
    public void H_lies_in_0_to_1_and_rises_with_position()
    {
        var l=FanMap.Default.Lights;
        Assert.All(l,x=>Assert.InRange(x.H,0,1));
        Assert.True(l.Where(x=>x.Fan==0).Max(x=>x.H)<l.Where(x=>x.Fan==1).Min(x=>x.H));
        Assert.True(l.Where(x=>x.Fan==1).Max(x=>x.H)<l.Where(x=>x.Fan==2).Min(x=>x.H));
    }
    public static IEnumerable<object[]> BadRows()
    {
        yield return [new[]{new FanMount(0,0,90,false,150,false),new FanMount(1,1,90,false,150,false)}];
        yield return [new[]{new FanMount(0,0,90,false,150,false),new FanMount(0,1,90,false,150,false),new FanMount(2,2,90,false,150,false)}];
        yield return [new[]{new FanMount(0,0,90,false,150,false),new FanMount(1,1,90,false,150,false),new FanMount(2,3,90,false,150,false)}];
    }
    [Theory,MemberData(nameof(BadRows))]
    public void A_bad_set_of_rows_is_refused(FanMount[] rows)=>Assert.Throws<ArgumentException>(()=>FanMap.From(rows));
    [Fact]
    public void The_desk_point_of_a_light()
    {
        var p=FanMap.PointOf(new DeskPoint(0.5,0.5),FanMap.Default.Lights[4]);
        Assert.Equal(0.4867144,p.X,1e-6);Assert.Equal(0.5577273,p.Y,1e-6);
        var q=FanMap.PointOf(new DeskPoint(0.5,0.5),FanMap.Default.Lights[40]);
        Assert.Equal(0.5,q.X,1e-6);Assert.Equal(0.4536364,q.Y,1e-6);
    }
}
