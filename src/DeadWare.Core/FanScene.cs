using System.Text.Json;

namespace DeadWare.Core;

// 0..1 per channel; above 1 spills toward white when it is turned into bytes (design 8.7).
public readonly record struct FanColor(double R,double G,double B);
// The desk's colours as the fans' effects use them (design 8.3, the mockup's makePal).
public sealed class FanPalette
{
    public FanColor C0{get;}public FanColor C1{get;}public FanColor Hot{get;}public bool One{get;}
    readonly Func<double,FanColor> at,cyc;
    FanPalette(FanColor c0,FanColor c1,bool one,Func<double,FanColor> at,Func<double,FanColor> cyc)
    {
        C0=c0;C1=c1;One=one;this.at=at;this.cyc=cyc;
        Hot=Mix(Lum(c0)>Lum(c1)?c0:c1,White,0.42);
    }
    public FanColor At(double u)=>at(u);
    public FanColor Cyc(double u)=>cyc(u);
    static readonly FanColor White=new(1,1,1);
    static double Lum(FanColor c)=>0.3*c.R+0.59*c.G+0.11*c.B;
    static double Cl(double v)=>v<0?0:v>1?1:v;
    static double Fr(double x)=>x-Math.Floor(x);
    static FanColor Of(Rgb c)=>new(c.R/255.0,c.G/255.0,c.B/255.0);
    public static FanColor Mix(FanColor a,FanColor b,double k)=>new(a.R+(b.R-a.R)*k,a.G+(b.G-a.G)*k,a.B+(b.B-a.B)*k);
    public static FanColor Hsv(double h)
    {
        h=Fr(h)*6;var i=(int)Math.Floor(h);double f=h-i,q=1-f;
        return i switch{0=>new(1,f,0),1=>new(q,1,0),2=>new(0,1,f),3=>new(0,q,1),4=>new(f,0,1),_=>new(1,0,q)};
    }
    public static FanPalette For(IReadOnlyList<Rgb> waveColours,double nowMs)
    {
        var list=waveColours??[];
        if(list.Count>=2)
        {
            var c=list.Select(Of).ToArray();
            return new(c[0],c[1],false,u=>
            {
                var x=Cl(u)*(c.Length-1);var i=Math.Min((int)Math.Floor(x),c.Length-2);
                return Mix(c[i],c[i+1],x-i);
            },u=>Of(LightingEffects.SamplePalette(list,u)));
        }
        if(list.Count==1)
        {
            var a=Of(list[0]);var b=Mix(a,White,0.5);
            return new(a,b,true,u=>Mix(a,b,Cl(u)),u=>{u=Fr(u)*2;return Mix(a,b,u<1?u:2-u);});
        }
        var now=nowMs/1000;
        return new(Hsv(now*0.05+0.6),Hsv(now*0.05+0.93),false,u=>Hsv(Cl(u)*0.85),Hsv);
    }
}
public enum FanStoreKind{Rainbow,ColorShift,Static}
// The box's own effect for a hand-back or a declaring take (design 5.8). A and B are already tuned.
public readonly record struct FanStore(FanStoreKind Kind,Rgb A=default,Rgb B=default)
{
    public static FanStore Black=>new(FanStoreKind.Static);
    public bool IsBlack=>Kind==FanStoreKind.Static&&A==default;
}
public static class FanStores
{
    static List<Rgb> Colours(LightingSettings s)
    {
        var r=new List<Rgb>();
        if(s.Effect?.Wave?.Colors is{} l) foreach(var c in l) if(Rgb.TryParse(c,out var p)) r.Add(p);
        return r;
    }
    public static FanStore For(LightingSettings s,DeviceTuning? tuning,bool dark)
    {
        if(dark) return FanStore.Black;
        if(s.Fans.WhenLetGo!=FanLetGoChoices.Desk) return new(FanStoreKind.Rainbow);
        var c=Colours(s);
        Rgb Tuned(Rgb x)=>LightingLayers.TuneExact(x.R,x.G,x.B,tuning,s.Brightness);
        return c.Count>=2?new(FanStoreKind.ColorShift,Tuned(c[0]),Tuned(c[1])):c.Count==1?new(FanStoreKind.Static,Tuned(c[0])):new(FanStoreKind.Rainbow);
    }
    public static string Describe(FanStore store,bool dark)=>dark&&store.IsBlack?"Static, black: the lights are off":store.Kind switch
    {
        FanStoreKind.Rainbow=>"Rainbow Wave",
        FanStoreKind.ColorShift=>"Color Shift, 2 colours",
        _=>"Static, 1 colour",
    };
}
// Everything an effect needs to draw the 48 lights; compared with Same, never with ==, because it holds lists and tables. Own: bottom, middle, top.
public sealed record FanScene(string Effect,IReadOnlyDictionary<string,string> Settings,EffectKind DeskKind,EffectParams? DeskParams,IReadOnlyList<Rgb> WaveColours,
    Rgb Shared,IReadOnlyList<Rgb?> Own,DeskPoint? Point,DeviceTuning? Tuning,int PageBrightness,bool Dark,FanStore Store,FanMap Map,long Origin);
public static class FanScenes
{
    // The device's key; Task 4 replaces it with FanIdentity.Key.
    const string Key="nodepro";
    public static FanScene Build(LightingSettings shown,LightingDevice? fans,FanMap map,long origin)
    {
        var f=shown.Fans;
        var effect=f.Effect;
        IReadOnlyDictionary<string,string>? saved=f.Settings is not null&&f.Settings.TryGetValue(effect,out var sv)?sv:null;
        var eff=LightingEffects.Clone(shown.Effect);
        var kind=LightingEffects.KindOf(eff.Kind);
        var wave=new List<Rgb>();
        foreach(var c in eff.Wave.Colors) if(wave.Count<LightingEffects.MaxColors&&Rgb.TryParse(c,out var p)) wave.Add(p);
        Rgb shared;
        if(fans?.Zones.FirstOrDefault(z=>z.Index==0) is{} zone) shared=LightingPaint.ZoneColor(shown,fans,zone);
        else shared=Rgb.TryParse(shown.DefaultColor,out var def)?def:new Rgb(0x46,0x82,0xB4);
        var own=new List<Rgb?>();
        for(var i=0;i<3;i++) own.Add(f.OwnColors is{} oc&&i<oc.Count&&Rgb.TryParse(oc[i],out var o)?o:null);
        DeskPoint? point=!shown.Layout.Unplaced.Contains(Key)&&shown.Layout.Zones.TryGetValue(LightingKeys.Zone(Key,0),out var pt)?pt:null;
        var tuning=DeviceTunings.Of(shown,Key) is{} t?DeviceTunings.Clone(new(){[Key]=t})[Key]:null;
        var dark=!shown.LightsOn;
        return new(effect,FanEffectCatalogue.Filled(effect,saved),kind,LightingEffects.ParamsFor(eff,kind),wave,shared,own,point,tuning,shown.Brightness,dark,FanStores.For(shown,tuning,dark),map,origin);
    }
    static bool SameParams(EffectParams? a,EffectParams? b)=>a is null||b is null?a is null&&b is null:a.Speed==b.Speed&&a.AngleDeg==b.AngleDeg&&a.Spread==b.Spread&&a.Colors.SequenceEqual(b.Colors);
    static bool SameTuning(DeviceTuning? a,DeviceTuning? b)=>a is null||b is null?a is null&&b is null:JsonSerializer.Serialize(a)==JsonSerializer.Serialize(b);
    public static bool Same(FanScene? a,FanScene? b)
    {
        if(a is null||b is null) return a is null&&b is null;
        return a.Effect==b.Effect&&a.Settings.Count==b.Settings.Count&&a.Settings.All(e=>b.Settings.TryGetValue(e.Key,out var v)&&v==e.Value)
            &&a.DeskKind==b.DeskKind&&SameParams(a.DeskParams,b.DeskParams)&&a.WaveColours.SequenceEqual(b.WaveColours)&&a.Shared==b.Shared
            &&a.Own.SequenceEqual(b.Own)&&a.Point==b.Point&&SameTuning(a.Tuning,b.Tuning)&&a.PageBrightness==b.PageBrightness&&a.Dark==b.Dark
            &&a.Store==b.Store&&(ReferenceEquals(a.Map,b.Map)||a.Map.Rows.SequenceEqual(b.Map.Rows))&&a.Origin==b.Origin;
    }
    // Design 8.5, with ruling P4: no clock here, so a First Light that has settled still counts as moving.
    public static bool Moves(FanScene s)
    {
        if(s.Dark) return false;
        if(s.Effect==FanEffectCatalogue.Follow) return s.DeskKind!=EffectKind.Static;
        return FanEffectCatalogue.Find(s.Effect) is not null;
    }
}
