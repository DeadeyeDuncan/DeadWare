namespace DeadWare.Core;

public enum FanOwnColours{Never,WithStaticOrBreathing,Always}
public sealed record FanOption(string Value,string Label);
// A slider has a Default 0..100 and its two end labels; a choice has Options, the first of which is the default. ShownWith is "key=value": the setting is shown only then.
public sealed record FanSetting(string Key,string Label,int? Default=null,string? Low=null,string? High=null,IReadOnlyList<FanOption>? Options=null,string? ShownWith=null);
public sealed record FanEffectInfo(string Id,string Name,string Group,string Description,FanOwnColours Own,IReadOnlyList<FanSetting> Settings);
public static class FanEffectCatalogue
{
    public const string Follow="follow",FirstLight="firstLight",Lighthouse="lighthouse",Hearth="hearth",Meteor="meteor",Scanner="scanner",Drift="drift",Gears="gears";
    const string G1="Follows the desk",G2="Staged sequences",G3="All three fans as one picture",G4="Each fan alone";
    public static IReadOnlyList<string> Groups{get;}=[G1,G2,G3,G4];
    static FanSetting Slider(string key,string label,int def,string low,string high)=>new(key,label,def,low,high);
    static FanSetting Speed()=>Slider("speed","Speed",50,"very slow","fast");
    static FanSetting Choice(string key,string label,params (string v,string l)[] options)=>new(key,label,Options:options.Select(o=>new FanOption(o.v,o.l)).ToList());
    public static IReadOnlyList<FanEffectInfo> All{get;}=
    [
        new(Follow,"Follow the desk",G1,"The fans do what the keyboard and the rest of the desk do: the same effect, the same colours, in step.",FanOwnColours.WithStaticOrBreathing,[]),
        new(FirstLight,"First Light",G2,"Your idea. The fans are dark; a ray of light shoots through all three; each fan catches it and whirls it round; the light spreads until every fan is lit, then settles into the desk's look.",FanOwnColours.WithStaticOrBreathing,
        [
            Speed(),
            Choice("dir","Ray direction",("up","Bottom to top"),("down","Top to bottom"),("diag","Diagonal")),
            Choice("play","Plays",("once","Once"),("again","Again and again")),
            Choice("every","Every",("15","15 minutes"),("5","5 minutes"),("30","30 minutes"),("60","60 minutes")) with{ShownWith="play=again"},
        ]),
        new(Lighthouse,"Lighthouse",G3,"One long soft beam turns slowly about the centre of the middle fan, like a lighthouse, sweeping across the top and bottom fans as it goes round.",FanOwnColours.Never,
        [
            Speed(),
            Choice("dir","Direction",("cw","Clockwise"),("ccw","Anticlockwise"),("swing","Swings like a pendulum")),
            Slider("width","Beam width",45,"narrow","wide"),
        ]),
        new(Hearth,"Hearth",G3,"A fire burning up the front of the case: the bottom fan glows hot and steady, the middle fan flickers, and tongues of flame lick into the top fan.",FanOwnColours.Never,
        [
            Slider("height","Flame height",55,"low","high"),
            Slider("live","Liveliness",50,"calm","wild"),
            Choice("col","Colours",("desk","A fire in the desk's colours"),("fire","Classic fire")),
        ]),
        new(Meteor,"Meteor Shower",G3,"Every few seconds a bright streak falls from the top fan to the bottom, leaving a sparkling tail that crumbles away; when it lands, the bottom fan gives a small splash of light.",FanOwnColours.Never,
        [
            Speed(),
            Slider("often","How often",50,"rarely","often"),
            Choice("dir","Direction",("fall","Falling"),("rise","Rising, like embers")),
        ]),
        new(Scanner,"Scanner",G3,"A soft bar of light glides up the whole stack and back down, slowing at each end, with a fading trail behind it.",FanOwnColours.Never,
        [
            Speed(),
            Slider("thick","Bar thickness",35,"thin","thick"),
            Slider("trail","Trail length",50,"short","long"),
        ]),
        new(Drift,"Slow Drift",G3,"Soft clouds of the desk's colours wander slowly over all three fans, like a lava lamp; nothing ever jumps and it never visibly repeats.",FanOwnColours.Never,
        [
            Speed(),
            Slider("size","Cloud size",55,"small","large"),
            Slider("con","Contrast",50,"soft","strong"),
        ]),
        new(Gears,"Gears",G4,"Each fan carries bright comets on its ring; the top and bottom fans turn one way and the middle fan the other, in step, like three meshed gears.",FanOwnColours.Always,
        [
            Speed(),
            Choice("n","Comets per ring",("2","Two"),("1","One"),("3","Three")),
            Slider("tail","Tail length",50,"short","long"),
        ]),
    ];
    public static FanEffectInfo? Find(string? id)=>id is null?null:All.FirstOrDefault(e=>e.Id==id);
    static string DefaultOf(FanSetting s)=>s.Options is null?(s.Default??0).ToString():s.Options[0].Value;
    public static IReadOnlyDictionary<string,string> Filled(string id,IReadOnlyDictionary<string,string>? saved)
    {
        var filled=new Dictionary<string,string>();
        if(Find(id) is not{} e) return filled;
        foreach(var s in e.Settings) filled[s.Key]=saved is not null&&saved.TryGetValue(s.Key,out var v)?v:DefaultOf(s);
        return filled;
    }
    // The window lists "every" as 5, 15, 30, 60 although its first option, 15, is the default (ruling P2); every other choice is listed as stored.
    public static IReadOnlyList<FanOption> Shown(FanSetting setting)=>setting.Options is null?[]:setting.Key=="every"?setting.Options.OrderBy(o=>int.Parse(o.Value,System.Globalization.CultureInfo.InvariantCulture)).ToList():setting.Options;
    static bool Whole(string v)=>v is "0" or "100"||(v.Length is 1 or 2&&v[0] is>='1' and<='9'&&v.All(char.IsAsciiDigit));
    public static string? Check(string id,IReadOnlyDictionary<string,string>? settings)
    {
        if(Find(id) is not{} e) return Fans.InvalidText;
        if(settings is null) return null;
        foreach(var (key,value) in settings)
        {
            var s=e.Settings.FirstOrDefault(x=>x.Key==key);
            if(s is null||value is null) return Fans.InvalidText;
            if(s.Options is null?!Whole(value):!s.Options.Any(o=>o.Value==value)) return Fans.InvalidText;
        }
        return null;
    }
}
