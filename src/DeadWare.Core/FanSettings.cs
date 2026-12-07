namespace DeadWare.Core;

public static class FanModes
{
    public const string OpenRgb="openrgb",Driven="driven";
    public static bool Known(string? mode)=>mode is OpenRgb or Driven;
}
public static class FanLetGoChoices{public const string Desk="desk",Rainbow="rainbow";}
public sealed class FanSettings
{
    public string Mode {get;set;}=FanModes.OpenRgb;
    public string Effect {get;set;}=FanEffectCatalogue.Follow;
    // Effect id -> setting key -> value as text; only values that differ from the catalogue's defaults.
    public Dictionary<string,Dictionary<string,string>> Settings {get;set;}=new();
    // Bottom, middle, top: "#RRGGBB" or null.
    public List<string?> OwnColors {get;set;}=[null,null,null];
    public string WhenLetGo {get;set;}=FanLetGoChoices.Desk;
}
public static class Fans
{
    public const string InvalidText="The saved front fans settings aren't ones DeadWare knows.";
    // A damaged member (null) is never default, so a damaged file reaches Validate instead of being written back as if nothing were wrong.
    public static bool IsDefault(FanSettings f)=>f.Mode==FanModes.OpenRgb&&f.Effect==FanEffectCatalogue.Follow&&f.WhenLetGo==FanLetGoChoices.Desk
        &&f.Settings is not null&&f.Settings.Values.All(v=>v is{Count:0})&&f.OwnColors is{Count:3}&&f.OwnColors.All(c=>c is null);
    public static FanSettings Clone(FanSettings f)=>new()
    {
        Mode=f.Mode,Effect=f.Effect,WhenLetGo=f.WhenLetGo,
        Settings=f.Settings?.ToDictionary(e=>e.Key,e=>e.Value is null?null!:new Dictionary<string,string>(e.Value))!,
        OwnColors=f.OwnColors is null?null!:[..f.OwnColors],
    };
    public static string? Validate(FanSettings f)
    {
        if(!FanModes.Known(f.Mode)||FanEffectCatalogue.Find(f.Effect) is null||f.WhenLetGo is not(FanLetGoChoices.Desk or FanLetGoChoices.Rainbow)) return InvalidText;
        if(f.Settings is null||f.OwnColors is not{Count:3}) return InvalidText;
        foreach(var (id,values) in f.Settings) if(values is null||FanEffectCatalogue.Check(id,values) is not null) return InvalidText;
        foreach(var c in f.OwnColors) if(c is not null&&!Rgb.TryParse(c,out _)) return InvalidText;
        return null;
    }
}
