namespace DeadWare.Core;

// Where the 48 lights of the three front fans sit (design 7). Angles are radians, 0 at 3 o'clock, growing anticlockwise, seen from the front of the case.
public sealed record FanLight(int Index,int Fan,bool Rim,double Angle,double X,double Ly,double Y,double H);
public sealed record FanMount(int Chain,int Position,double CentreFirstDeg,bool CentreClockwise,double RimFirstDeg,bool RimClockwise);
public sealed class FanMap
{
    public const double Gap=2.35,Height=6.7,CentreRadius=0.34;
    const double Tau=Math.PI*2;
    public IReadOnlyList<FanLight> Lights{get;}
    public IReadOnlyList<FanMount> Rows{get;}
    FanMap(IReadOnlyList<FanMount> rows,IReadOnlyList<FanLight> lights){Rows=rows;Lights=lights;}
    static readonly FanMount[] DefaultRows=
    [
        new(0,0,90,false,150,false),new(1,1,90,false,150,false),new(2,2,90,false,150,false),
    ];
    public static FanMap Default{get;}=From(DefaultRows);
    // Gate T6 replaces these rows with the measured ones; until then they are the same three rows as Default.
    public static FanMap OwnerRig{get;}=From(DefaultRows);
    public static FanMap From(IReadOnlyList<FanMount> rows)
    {
        if(rows is null||rows.Count!=3||rows.Any(r=>r is null)||!rows.Select(r=>r.Chain).Order().SequenceEqual([0,1,2])||!rows.Select(r=>r.Position).Order().SequenceEqual([0,1,2]))
            throw new ArgumentException("The map needs three rows: chains 0, 1 and 2 and positions 0, 1 and 2, each once.",nameof(rows));
        var ordered=rows.OrderBy(r=>r.Chain).ToArray();
        var lights=new List<FanLight>(48);
        foreach(var row in ordered)
        {
            for(var k=0;k<4;k++) lights.Add(Make(row,lights.Count,false,Angle(row.CentreFirstDeg,k*90,row.CentreClockwise)));
            for(var k=0;k<12;k++) lights.Add(Make(row,lights.Count,true,Angle(row.RimFirstDeg,k*30,row.RimClockwise)));
        }
        return new(ordered,lights);
    }
    static double Angle(double firstDeg,double stepDeg,bool clockwise)
    {
        var a=(firstDeg+(clockwise?-stepDeg:stepDeg))*Math.PI/180%Tau;
        return a<0?a+Tau:a;
    }
    static FanLight Make(FanMount row,int index,bool rim,double angle)
    {
        var r=rim?1.0:CentreRadius;
        double x=r*Math.Cos(angle),ly=r*Math.Sin(angle),y=(row.Position-1)*Gap+ly;
        return new(index,row.Position,rim,angle,x,ly,y,(y+(Gap+1))/Height);
    }
    // A light's place on the desk: the zone's point plus the light's offset on the picture (design 9.2).
    public static DeskPoint PointOf(DeskPoint zone,FanLight light)=>new(zone.X+0.27*25/440*light.X,zone.Y-0.38*25/418*(light.Y+0.69*(light.Fan-1)));
}
