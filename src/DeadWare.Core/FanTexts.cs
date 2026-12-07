namespace DeadWare.Core;

// Every owner-facing text of the front fans, and the rules that pick between them.
public static class FanTexts
{
    public const string Heading="Front fans (Corsair Lighting Node Pro)",SwitchLabel="DeadWare drives the front fans",
        About="When this is on, DeadWare sets each of the fans' 48 lights itself, many times a second. The fans' box only lights them. It has no fan plug and cannot change their speed, so nothing about cooling changes.",
        OffLine="Off. The fans are lit through OpenRGB and run their box's own Rainbow Wave, as they do today.",
        OffICueLine="Off. All lighting is stopped while iCUE runs, as today.",
        SwitchingLine="Switching… the lights blink once.",
        TakesLine="On. DeadWare takes the front fans in a moment.",
        LetGoLine="On, but DeadWare has let go for now.",
        DialogTitle="Let DeadWare drive the front fans?",
        DialogBlink="OpenRGB restarts without the fans' box, so all lights blink once: they go dark for some seconds and come back. DeadWare then lights the three fans itself.",
        DialogCooling="The box only lights the fans. It cannot change their speed, so nothing about cooling changes and there is nothing to check afterwards.",
        DialogBack="You can switch back at any time. The fans then go back to OpenRGB.",
        DriveButton="Drive the front fans",Cancel="Cancel",
        ChoiceLead="With the switch on, whenever DeadWare has let go of the fans, they show:",
        ChoiceRainbow="the box's own rainbow, as today",
        ChoiceDesk="a simple built-in effect in your desk's colours",
        ChoiceDeskNote="The box has a few simple effects of its own, in up to two colours. DeadWare gives it your desk's first two colours when it hands the fans back.",
        ChoiceThatIs="That is: after Quit DeadWare, during an update, and after you sign out of Windows. If the lights were off at that moment, the fans stay dark. From power-on until DeadWare starts the fans may be dark. When iCUE, another Corsair program or another lighting program starts, DeadWare lets go without storing anything, so the fans show what their box last stored: that can be lit while your lights are off, or dark while they are on. While iCUE runs, iCUE may light them itself.",
        CardTitle="Front fans",
        OffNote="To choose an effect here, switch on \"DeadWare drives the front fans\" in Settings → Lighting.",
        AsToday="As today: does not reach the front fans.",
        NotLit="Not while DeadWare is not lighting the fans.",
        PlayButton="Play First Light now",
        NoSettings="No settings of its own: it uses the desk's effect, colours and speed.",
        TopFan="Top fan",MiddleFan="Middle fan",BottomFan="Bottom fan",OwnColour="own colour",SharedColour="shared colour",
        ColoursLiveLine="Click a fan to give it a colour of its own, or to put it back on the shared one.",
        ColoursPicture="This effect paints all three fans as one picture, so it uses the desk's colours.",
        OwnCaption="own effect",SwitchingCaption="switching…";

    // Phrase after "because", then the "when" after "DeadWare takes them again". Two reasons are shared with the hub's lines.
    static (string? Phrase,string? When) Row(string? reason,string? detail,bool blocked)=>reason switch
    {
        FanReasons.ICue=>("iCUE is running","once iCUE has quit"),
        FanReasons.Service=>("the Corsair service is running","once the service has stopped"),
        FanReasons.CorsairProgram=>(string.IsNullOrEmpty(detail)?"a Corsair program is running":$"a Corsair program is running ({detail})","once it has stopped"),
        FanReasons.DeadLight=>("DeadLight is running","once DeadLight has quit"),
        FanReasons.OtherOpenRgb=>("another OpenRGB is running","once it has quit"),
        FanReasons.NoLighting=>(blocked?"lighting is not running":"lighting has stopped","when lighting runs again"),
        FanReasons.NoBox=>("the fans' box was not found","when it is plugged in again"),
        FanReasons.Silent=>("the fans' box stopped answering","when DeadWare tries again in a moment"),
        FanReasons.TwoBoxes=>("this PC has more than one Lighting Node Pro","when only one is plugged in"),
        FanReasons.OpenRgbHasIt=>("OpenRGB still has the fans",detail==FanReasons.RestartSpent?"when DeadWare is restarted":"once OpenRGB has restarted without them"),
        FanReasons.NoLock=>("DeadWare can't use the lock Corsair programs share","when DeadWare is restarted"),
        FanReasons.CantSave=>("DeadWare can't save its lighting settings",null),
        FanReasons.Asleep=>("the PC went to sleep",null),
        _=>(null,null),
    };
    public static string? Reason(string? reason,string? detail,bool blocked=false)=>Row(reason,detail,blocked).Phrase;
    public static string? When(string? reason,string? detail)=>Row(reason,detail,false).When;

    // The reasons a hub and the fans can both be let go for, and then say in one line.
    static bool Shared(string? r)=>r is FanReasons.ICue or FanReasons.Service or FanReasons.DeadLight or FanReasons.OtherOpenRgb or FanReasons.NoLighting;
    static bool InAMoment(string? r)=>r is FanReasons.Starting or FanReasons.Waking or FanReasons.Storing;

    // The reason line's middle sentence: what the fans show, by what was sent at the let-go and what the box holds. Null where there is none.
    // "Silent" and "noLock" send nothing, whatever Sent says. No short form is sent (ruling 6 of 2026-12-04), so a let-go that sends nothing
    // lets the box fall back by itself, within about half a minute.
    public static string? Middle(string? reason,string? holds,string? sent,bool lit)
    {
        if(reason is FanReasons.NoBox or FanReasons.TwoBoxes or FanReasons.OpenRgbHasIt) return null;
        var x=reason==FanReasons.ICue?", unless iCUE lights them itself":"";
        if(reason is FanReasons.Silent or FanReasons.NoLock) sent=FanSent.None;
        if(sent==FanSent.Cut) return "The fans may be dark.";
        if(sent==FanSent.Full&&holds==FanHolds.Chosen) return $"The fans show the box's own effect{x}.";
        if(sent==FanSent.Full&&holds==FanHolds.Black) return "The fans stay dark.";
        return holds switch
        {
            FanHolds.Chosen=>$"The fans go back to the box's own effect within about half a minute{x}."+(lit?"":" They do so even though the lights are off."),
            FanHolds.Black=>$"The fans go dark within about half a minute{x}.",
            _=>$"Within about half a minute the fans show what their box last stored{x}.",
        };
    }

    static string Line(string who,string phrase,string? middle,string? when,string again)
        =>$"DeadWare has let go of {who} because {phrase}."+(middle is null?"":" "+middle)+(when is null?"":$" DeadWare takes {again} again {when}.");

    // One line at a time: both let go for one shared reason; else the hub's own line; else the fans' (design 10.2).
    public static string? ReasonLine(HubView? hub,FanView? fans,bool lit,bool picture)
    {
        if(hub?.State==HubStates.LetGo&&fans?.State==FanStates.LetGo&&hub.Reason==fans.Reason&&Shared(fans.Reason))
            return Line("the Corsair hub and the front fans",Reason(fans.Reason,fans.Detail)!,Middle(fans.Reason,fans.Holds,fans.Sent,lit),When(fans.Reason,fans.Detail),"them");
        if(HubTexts.ReasonLine(hub,picture) is{} h) return h;
        if(fans is{State:FanStates.LetGo}&&!InAMoment(fans.Reason)&&Reason(fans.Reason,fans.Detail) is{} phrase)
            return Line("the front fans",phrase,Middle(fans.Reason,fans.Holds,fans.Sent,lit),When(fans.Reason,fans.Detail),"them");
        return null;
    }
    // The fans' part of the reason line, alone.
    public static string? Caution(FanView? fans,bool lit)=>ReasonLine(null,fans,lit,false);

    public static string StateLine(FanView? fans,string? effectName,bool iCueBlocks)=>fans?.State switch
    {
        FanStates.Switching=>SwitchingLine,
        FanStates.Driving=>$"On. DeadWare is driving the front fans. Effect: {effectName}.",
        FanStates.LetGo=>InAMoment(fans.Reason)?TakesLine:LetGoLine,
        _=>iCueBlocks?OffICueLine:OffLine,
    };

    static readonly string[] BlockedOrder=[FanReasons.ICue,FanReasons.Service,FanReasons.CorsairProgram,FanReasons.DeadLight,FanReasons.OtherOpenRgb,FanReasons.NoBox,
        FanReasons.TwoBoxes,FanReasons.NoLighting,FanReasons.CantSave,FanReasons.NoLock];
    public static string Blocked(IEnumerable<(string Reason,string? Detail)> reasons)
    {
        var phrases=reasons.Select((r,i)=>(i,rank:Array.IndexOf(BlockedOrder,r.Reason),phrase:Reason(r.Reason,r.Detail,true))).Where(x=>x.phrase is not null)
            .OrderBy(x=>x.rank<0?int.MaxValue:x.rank).ThenBy(x=>x.i).Select(x=>x.phrase!).ToList();
        if(phrases.Count==0) phrases.Add(Reason(FanReasons.NoLighting,null,true)!);
        return $"DeadWare can't take the front fans yet: {string.Join(", and ",phrases)}. See below for what to do, then try again.";
    }
    public static string Interrupted(string? reason,string? detail=null)
    {
        var phrase=Reason(reason,detail)??"something went wrong";
        return $"The take-over did not finish ({phrase}). The switch is off and the fans stay with OpenRGB.";
    }

    public static string CardSub(string? route,bool switching)
        =>"Corsair Lighting Node Pro · "+(switching?"switching…":route switch{FanRoutes.Driven=>"driven by DeadWare",FanRoutes.Own=>"on its own · DeadWare is not lighting it",_=>"lit through OpenRGB"});
    public static string Caption(string? route,bool switching,string? effectName)=>switching?SwitchingCaption:route==FanRoutes.Driven?effectName??"":OwnCaption;

    public static bool ColoursAreLive(string? effect,EffectKind deskKind)
        =>effect==FanEffectCatalogue.Gears||(effect is FanEffectCatalogue.Follow or FanEffectCatalogue.FirstLight&&deskKind is EffectKind.Static or EffectKind.Breathing);
    public static string ColoursLine(string? effect,EffectKind deskKind)
    {
        if(ColoursAreLive(effect,deskKind)) return ColoursLiveLine;
        if(effect is FanEffectCatalogue.Follow or FanEffectCatalogue.FirstLight&&deskKind is EffectKind.Wave or EffectKind.Spectrum)
            return $"The desk's {deskKind} colours everything itself. Own colours show with Static and Breathing.";
        return ColoursPicture;
    }
}
