using System.Globalization;
namespace DeadWare.Core;

// The effect clock (design 8.6): t = Base + (now - AtMs)/1000 x Rate. PlayedMs is when the last play began; NextMs the next repeat of "Again and again"; Owed a play that fell in the dark.
public sealed record FanClock(double Base,double AtMs,double Rate,double PlayedMs,bool Owed=false,double? NextMs=null);
public static class FanClocks
{
    static string Setting(FanScene s,string key,string fallback)=>s.Settings is not null&&s.Settings.TryGetValue(key,out var v)?v:fallback;
    static bool Again(FanScene s)=>s.Effect==FanEffectCatalogue.FirstLight&&Setting(s,"play","once")=="again";
    static double EveryMs(FanScene s)=>(int.TryParse(Setting(s,"every","15"),NumberStyles.Integer,CultureInfo.InvariantCulture,out var m)&&m>0?m:15)*60000.0;
    public static double Rate(FanScene s)
    {
        if(FanEffectCatalogue.Find(s.Effect) is not{} e||!e.Settings.Any(x=>x.Key=="speed")) return 1;
        var speed=int.TryParse(Setting(s,"speed","50"),NumberStyles.Integer,CultureInfo.InvariantCulture,out var v)?Math.Clamp(v,0,100):50;
        return Math.Pow(6,(speed-50)/50.0);
    }
    public static double T(FanClock c,double nowMs)=>c.Base+(nowMs-c.AtMs)/1000*c.Rate;
    public static FanClock Restart(FanScene s,double nowMs,bool owedBefore=false)=>new(0,nowMs,Rate(s),nowMs,owedBefore||(s.Dark&&s.Effect==FanEffectCatalogue.FirstLight),Again(s)?nowMs+EveryMs(s):null);
    public static FanClock Next(FanScene before,FanScene after,FanClock c,double nowMs)
    {
        if(before.Effect!=after.Effect) return Restart(after,nowMs);
        if(after.Effect==FanEffectCatalogue.FirstLight&&(Setting(before,"dir","up")!=Setting(after,"dir","up")||Setting(before,"play","once")!=Setting(after,"play","once")))
            return Restart(after,nowMs,c.Owed&&after.Dark);
        if(before.Dark&&!after.Dark&&c.Owed) return Restart(after,nowMs);
        var n=c;
        if(Again(after)&&Setting(before,"every","15")!=Setting(after,"every","15")) n=n with{NextMs=n.PlayedMs+EveryMs(after)};
        var rate=Rate(after);
        if(rate!=n.Rate) n=n with{Base=T(n,nowMs),AtMs=nowMs,Rate=rate};
        return n;
    }
    public static FanClock Tick(FanScene s,FanClock c,double nowMs)=>c.NextMs is{} next&&nowMs>=next?Restart(s,nowMs,c.Owed):c;
    // 1 while the next play is far off; over the last 1.7 s it eases to 0 (design 8.4).
    public static double Fade(FanClock c,double nowMs)
    {
        if(c.NextMs is not{} next) return 1;
        var u=Math.Clamp(((next-nowMs)/1000-0.2)/1.5,0,1);
        return u*u*(3-2*u);
    }
}
