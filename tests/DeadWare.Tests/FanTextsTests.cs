using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

// Lighting 6, Task 4: every owner-facing text of the front fans, word for word, and the rules that pick between them.
public class FanTextsTests
{
    public static IEnumerable<object?[]> Rows()
    {
        yield return ["icue",null,"iCUE is running","iCUE is running","once iCUE has quit"];
        yield return ["service",null,"the Corsair service is running","the Corsair service is running","once the service has stopped"];
        yield return ["corsairProgram","CorsairCpuIdService","a Corsair program is running (CorsairCpuIdService)","a Corsair program is running (CorsairCpuIdService)","once it has stopped"];
        yield return ["corsairProgram",null,"a Corsair program is running","a Corsair program is running","once it has stopped"];
        yield return ["deadlight",null,"DeadLight is running","DeadLight is running","once DeadLight has quit"];
        yield return ["otherOpenRgb",null,"another OpenRGB is running","another OpenRGB is running","once it has quit"];
        yield return ["noLighting",null,"lighting has stopped","lighting is not running","when lighting runs again"];
        yield return ["noBox",null,"the fans' box was not found","the fans' box was not found","when it is plugged in again"];
        yield return ["silent",null,"the fans' box stopped answering","the fans' box stopped answering","when DeadWare tries again in a moment"];
        yield return ["twoBoxes",null,"this PC has more than one Lighting Node Pro","this PC has more than one Lighting Node Pro","when only one is plugged in"];
        yield return ["openRgbHasIt",null,"OpenRGB still has the fans","OpenRGB still has the fans","once OpenRGB has restarted without them"];
        yield return ["openRgbHasIt","restartSpent","OpenRGB still has the fans","OpenRGB still has the fans","when DeadWare is restarted"];
        yield return ["noLock",null,"DeadWare can't use the lock Corsair programs share","DeadWare can't use the lock Corsair programs share","when DeadWare is restarted"];
        yield return ["cantSave",null,"DeadWare can't save its lighting settings","DeadWare can't save its lighting settings",null];
        yield return ["asleep",null,"the PC went to sleep","the PC went to sleep",null];
        yield return ["starting",null,null,null,null];
        yield return ["waking",null,null,null,null];
        yield return ["storing",null,null,null,null];
        yield return ["off",null,null,null,null];
        yield return [null,null,null,null,null];
        yield return ["somethingNew",null,null,null,null];
    }
    [Theory,MemberData(nameof(Rows))]
    public void Reason_blocked_and_when(string? reason,string? detail,string? phrase,string? blocked,string? when)
    {
        Assert.Equal(phrase,FanTexts.Reason(reason,detail));
        Assert.Equal(blocked,FanTexts.Reason(reason,detail,blocked:true));
        Assert.Equal(when,FanTexts.When(reason,detail));
    }
    [Theory]
    [InlineData("noLighting","lighting has stopped")]
    [InlineData("icue","iCUE is running")]
    public void Reason_without_blocked_is_the_let_go_phrase(string reason,string phrase)=>Assert.Equal(phrase,FanTexts.Reason(reason,null));

    [Theory]
    [InlineData("noLighting","chosen","full",true,"The fans show the box's own effect.")]
    [InlineData("noLighting","black","full",true,"The fans stay dark.")]
    [InlineData("noLighting","black","full",false,"The fans stay dark.")]
    [InlineData("icue","chosen","full",true,"The fans show the box's own effect, unless iCUE lights them itself.")]
    [InlineData("icue","black","full",true,"The fans stay dark.")]
    [InlineData("icue","chosen","none",true,"The fans go back to the box's own effect within about half a minute, unless iCUE lights them itself.")]
    [InlineData("icue","chosen","none",false,"The fans go back to the box's own effect within about half a minute, unless iCUE lights them itself. They do so even though the lights are off.")]
    [InlineData("service","black","none",true,"The fans go dark within about half a minute.")]
    [InlineData("icue","black","failed",true,"The fans go dark within about half a minute, unless iCUE lights them itself.")]
    [InlineData("icue","unknown","none",true,"Within about half a minute the fans show what their box last stored, unless iCUE lights them itself.")]
    [InlineData("deadlight","unknown","none",true,"Within about half a minute the fans show what their box last stored.")]
    [InlineData("deadlight","chosen","none",false,"The fans go back to the box's own effect within about half a minute. They do so even though the lights are off.")]
    [InlineData("silent","black",null,true,"The fans go dark within about half a minute.")]
    [InlineData("silent","chosen","full",false,"The fans go back to the box's own effect within about half a minute. They do so even though the lights are off.")]
    [InlineData("noLock","unknown",null,true,"Within about half a minute the fans show what their box last stored.")]
    [InlineData("noLighting","chosen","cut",true,"The fans may be dark.")]
    [InlineData("icue","chosen","cut",true,"The fans may be dark.")]
    [InlineData("noBox","chosen","full",true,null)]
    [InlineData("twoBoxes","black","none",true,null)]
    [InlineData("openRgbHasIt","unknown",null,true,null)]
    public void Middle(string reason,string holds,string? sent,bool lit,string? expected)=>Assert.Equal(expected,FanTexts.Middle(reason,holds,sent,lit));

    static FanView Let(string reason,string holds=FanHolds.Unknown,string? sent=null,string? detail=null)=>new(FanStates.LetGo,reason,detail,holds,sent);
    public static IEnumerable<object?[]> Lines()
    {
        yield return [null,Let("deadlight","chosen","none"),true,
            "DeadWare has let go of the front fans because DeadLight is running. The fans go back to the box's own effect within about half a minute. DeadWare takes them again once DeadLight has quit."];
        yield return [new HubView("letGo","icue"),Let("icue","chosen","none"),true,
            "DeadWare has let go of the Corsair hub and the front fans because iCUE is running. The fans go back to the box's own effect within about half a minute, unless iCUE lights them itself. DeadWare takes them again once iCUE has quit."];
        yield return [new HubView("letGo","noLighting"),Let("noLighting","chosen","full"),true,
            "DeadWare has let go of the Corsair hub and the front fans because lighting has stopped. The fans show the box's own effect. DeadWare takes them again when lighting runs again."];
        yield return [null,Let("noBox"),true,"DeadWare has let go of the front fans because the fans' box was not found. DeadWare takes them again when it is plugged in again."];
        yield return [null,Let("cantSave","black","full"),true,"DeadWare has let go of the front fans because DeadWare can't save its lighting settings. The fans stay dark."];
        yield return [new HubView("letGo","silent"),Let("icue"),true,"DeadWare has let go of the Corsair hub because the hub stopped answering. The hub shows its own built-in effect until DeadWare tries again in a moment."];
        // The hub and the fans both let go, but for different reasons: the hub's line.
        yield return [new HubView("letGo","service"),Let("icue"),true,"DeadWare has let go of the Corsair hub because the Corsair service is running. The hub shows its own built-in effect until the service has stopped."];
        // Both let go for the same reason, but one the hub and the fans do not share: each is the hub's own line.
        yield return [new HubView("letGo","silent"),Let("silent"),true,"DeadWare has let go of the Corsair hub because the hub stopped answering. The hub shows its own built-in effect until DeadWare tries again in a moment."];
        yield return [new HubView("letGo","noLock"),Let("noLock"),true,"DeadWare has let go of the Corsair hub because DeadWare can't use the lock Corsair programs share. The hub shows its own built-in effect until DeadWare is restarted."];
        // Both let go for a reason the hub and the fans phrase differently: not the shared line.
        yield return [new HubView("letGo","noHub"),Let("noBox"),true,"DeadWare has let go of the Corsair hub because no iCUE LINK hub was found. The hub shows its own built-in effect until it is plugged in again."];
        // A hub that does not speak (off, or waking) leaves the fans' line.
        yield return [new HubView("off"),Let("deadlight","black","none"),false,
            "DeadWare has let go of the front fans because DeadLight is running. The fans go dark within about half a minute. DeadWare takes them again once DeadLight has quit."];
        yield return [new HubView("letGo","waking"),Let("deadlight","chosen","none"),true,
            "DeadWare has let go of the front fans because DeadLight is running. The fans go back to the box's own effect within about half a minute. DeadWare takes them again once DeadLight has quit."];
        yield return [null,Let("starting"),true,null];
        yield return [null,Let("waking"),true,null];
        yield return [null,Let("storing"),true,null];
        yield return [null,new FanView("driving"),true,null];
        yield return [null,new FanView("off"),true,null];
        yield return [null,null,true,null];
        yield return [new HubView("letGo","icue"),new FanView("driving"),true,"DeadWare has let go of the Corsair hub because iCUE is running. The hub shows its own built-in effect until iCUE has quit."];
    }
    [Theory,MemberData(nameof(Lines))]
    public void Reason_line(HubView? hub,FanView? fans,bool lit,string? expected)=>Assert.Equal(expected,FanTexts.ReasonLine(hub,fans,lit,false));

    [Fact]
    public void The_fans_part_of_the_line_stands_alone()
    {
        Assert.Equal("DeadWare has let go of the front fans because iCUE is running. The fans go dark within about half a minute, unless iCUE lights them itself. DeadWare takes them again once iCUE has quit.",
            FanTexts.Caution(Let("icue","black","none"),true));
        Assert.Null(FanTexts.Caution(Let("storing"),true));
        Assert.Null(FanTexts.Caution(null,true));
    }

    [Theory]
    [InlineData("off",null,"Gears",false,"Off. The fans are lit through OpenRGB and run their box's own Rainbow Wave, as they do today.")]
    [InlineData("off",null,"Gears",true,"Off. All lighting is stopped while iCUE runs, as today.")]
    [InlineData("switching",null,"Gears",false,"Switching… the lights blink once.")]
    [InlineData("driving",null,"Gears",false,"On. DeadWare is driving the front fans. Effect: Gears.")]
    [InlineData("driving",null,"Follow the desk",false,"On. DeadWare is driving the front fans. Effect: Follow the desk.")]
    [InlineData("letGo","starting","Gears",false,"On. DeadWare takes the front fans in a moment.")]
    [InlineData("letGo","waking","Gears",false,"On. DeadWare takes the front fans in a moment.")]
    [InlineData("letGo","storing","Gears",false,"On. DeadWare takes the front fans in a moment.")]
    [InlineData("letGo","icue","Gears",false,"On, but DeadWare has let go for now.")]
    [InlineData("letGo","silent","Gears",true,"On, but DeadWare has let go for now.")]
    public void State_line(string state,string? reason,string effect,bool icue,string expected)=>Assert.Equal(expected,FanTexts.StateLine(new FanView(state,reason),effect,icue));
    [Fact]
    public void State_line_without_a_view_is_off()
    {
        Assert.Equal(FanTexts.OffLine,FanTexts.StateLine(null,null,false));
        Assert.Equal(FanTexts.OffICueLine,FanTexts.StateLine(null,null,true));
    }

    [Fact]
    public void Blocked_orders_its_reasons()
    {
        Assert.Equal("DeadWare can't take the front fans yet: iCUE is running, and a Corsair program is running (CorsairCpuIdService), and DeadWare can't use the lock Corsair programs share. See below for what to do, then try again.",
            FanTexts.Blocked([("noLock",null),("icue",null),("corsairProgram","CorsairCpuIdService")]));
        Assert.Equal("DeadWare can't take the front fans yet: iCUE is running, and the Corsair service is running, and DeadLight is running. See below for what to do, then try again.",
            FanTexts.Blocked([("deadlight",null),("service",null),("icue",null)]));
        Assert.Equal("DeadWare can't take the front fans yet: the Corsair service is running, and DeadLight is running, and another OpenRGB is running, and the fans' box was not found, and this PC has more than one Lighting Node Pro, and lighting is not running, and DeadWare can't save its lighting settings. See below for what to do, then try again.",
            FanTexts.Blocked([("cantSave",null),("noLighting",null),("twoBoxes",null),("noBox",null),("otherOpenRgb",null),("deadlight",null),("service",null)]));
    }
    [Fact]
    public void Blocked_with_nothing_to_say_falls_back_to_lighting_not_running()
    {
        const string line="DeadWare can't take the front fans yet: lighting is not running. See below for what to do, then try again.";
        Assert.Equal(line,FanTexts.Blocked([]));
        Assert.Equal(line,FanTexts.Blocked([("starting",null)]));
    }

    [Fact]
    public void Interrupted_line()
    {
        Assert.Equal("The take-over did not finish (the PC went to sleep). The switch is off and the fans stay with OpenRGB.",FanTexts.Interrupted("asleep"));
        Assert.Equal("The take-over did not finish (the fans' box stopped answering). The switch is off and the fans stay with OpenRGB.",FanTexts.Interrupted("silent"));
        Assert.Equal("The take-over did not finish (something went wrong). The switch is off and the fans stay with OpenRGB.",FanTexts.Interrupted(null));
    }

    [Theory]
    [InlineData("driven",false,"Corsair Lighting Node Pro · driven by DeadWare")]
    [InlineData("own",false,"Corsair Lighting Node Pro · on its own · DeadWare is not lighting it")]
    [InlineData("openrgb",false,"Corsair Lighting Node Pro · lit through OpenRGB")]
    [InlineData(null,false,"Corsair Lighting Node Pro · lit through OpenRGB")]
    [InlineData("driven",true,"Corsair Lighting Node Pro · switching…")]
    [InlineData("openrgb",true,"Corsair Lighting Node Pro · switching…")]
    public void Card_sub(string? route,bool switching,string expected)=>Assert.Equal(expected,FanTexts.CardSub(route,switching));
    [Theory]
    [InlineData("driven",false,"Gears","Gears")]
    [InlineData("driven",true,"Gears","switching…")]
    [InlineData("own",false,"Gears","own effect")]
    [InlineData("openrgb",false,"Gears","own effect")]
    [InlineData("own",true,"Gears","switching…")]
    public void Caption(string route,bool switching,string name,string expected)=>Assert.Equal(expected,FanTexts.Caption(route,switching,name));

    [Theory]
    [InlineData("gears",EffectKind.Wave,true,"Click a fan to give it a colour of its own, or to put it back on the shared one.")]
    [InlineData("gears",EffectKind.Spectrum,true,"Click a fan to give it a colour of its own, or to put it back on the shared one.")]
    [InlineData("follow",EffectKind.Breathing,true,"Click a fan to give it a colour of its own, or to put it back on the shared one.")]
    [InlineData("follow",EffectKind.Static,true,"Click a fan to give it a colour of its own, or to put it back on the shared one.")]
    [InlineData("firstLight",EffectKind.Static,true,"Click a fan to give it a colour of its own, or to put it back on the shared one.")]
    [InlineData("follow",EffectKind.Wave,false,"The desk's Wave colours everything itself. Own colours show with Static and Breathing.")]
    [InlineData("firstLight",EffectKind.Spectrum,false,"The desk's Spectrum colours everything itself. Own colours show with Static and Breathing.")]
    [InlineData("scanner",EffectKind.Static,false,"This effect paints all three fans as one picture, so it uses the desk's colours.")]
    [InlineData("hearth",EffectKind.Wave,false,"This effect paints all three fans as one picture, so it uses the desk's colours.")]
    public void Colours_rows(string effect,EffectKind desk,bool live,string line)
    {
        Assert.Equal(live,FanTexts.ColoursAreLive(effect,desk));
        Assert.Equal(line,FanTexts.ColoursLine(effect,desk));
    }

    [Fact]
    public void Choice_wording_is_the_not_kept_one()
    {
        Assert.Equal("That is: after Quit DeadWare, during an update, and after you sign out of Windows. If the lights were off at that moment, the fans stay dark. From power-on until DeadWare starts the fans may be dark. When iCUE, another Corsair program or another lighting program starts, DeadWare lets go without storing anything, so the fans show what their box last stored: that can be lit while your lights are off, or dark while they are on. While iCUE runs, iCUE may light them itself.",FanTexts.ChoiceThatIs);
    }

    [Fact]
    public void Every_constant_word_for_word()
    {
        Assert.Equal("Front fans (Corsair Lighting Node Pro)",FanTexts.Heading);
        Assert.Equal("DeadWare drives the front fans",FanTexts.SwitchLabel);
        Assert.Equal("When this is on, DeadWare sets each of the fans' 48 lights itself, many times a second. The fans' box only lights them. It has no fan plug and cannot change their speed, so nothing about cooling changes.",FanTexts.About);
        Assert.Equal("Off. The fans are lit through OpenRGB and run their box's own Rainbow Wave, as they do today.",FanTexts.OffLine);
        Assert.Equal("Off. All lighting is stopped while iCUE runs, as today.",FanTexts.OffICueLine);
        Assert.Equal("Switching… the lights blink once.",FanTexts.SwitchingLine);
        Assert.Equal("On. DeadWare takes the front fans in a moment.",FanTexts.TakesLine);
        Assert.Equal("On, but DeadWare has let go for now.",FanTexts.LetGoLine);
        Assert.Equal("Let DeadWare drive the front fans?",FanTexts.DialogTitle);
        Assert.Equal("OpenRGB restarts without the fans' box, so all lights blink once: they go dark for some seconds and come back. DeadWare then lights the three fans itself.",FanTexts.DialogBlink);
        Assert.Equal("The box only lights the fans. It cannot change their speed, so nothing about cooling changes and there is nothing to check afterwards.",FanTexts.DialogCooling);
        Assert.Equal("You can switch back at any time. The fans then go back to OpenRGB.",FanTexts.DialogBack);
        Assert.Equal("Drive the front fans",FanTexts.DriveButton);
        Assert.Equal("Cancel",FanTexts.Cancel);
        Assert.Equal("With the switch on, whenever DeadWare has let go of the fans, they show:",FanTexts.ChoiceLead);
        Assert.Equal("the box's own rainbow, as today",FanTexts.ChoiceRainbow);
        Assert.Equal("a simple built-in effect in your desk's colours",FanTexts.ChoiceDesk);
        Assert.Equal("The box has a few simple effects of its own, in up to two colours. DeadWare gives it your desk's first two colours when it hands the fans back.",FanTexts.ChoiceDeskNote);
        Assert.Equal("Front fans",FanTexts.CardTitle);
        Assert.Equal("To choose an effect here, switch on \"DeadWare drives the front fans\" in Settings → Lighting.",FanTexts.OffNote);
        Assert.Equal("As today: does not reach the front fans.",FanTexts.AsToday);
        Assert.Equal("Not while DeadWare is not lighting the fans.",FanTexts.NotLit);
        Assert.Equal("Play First Light now",FanTexts.PlayButton);
        Assert.Equal("No settings of its own: it uses the desk's effect, colours and speed.",FanTexts.NoSettings);
        Assert.Equal(("Top fan","Middle fan","Bottom fan"),(FanTexts.TopFan,FanTexts.MiddleFan,FanTexts.BottomFan));
        Assert.Equal(("own colour","shared colour"),(FanTexts.OwnColour,FanTexts.SharedColour));
        Assert.Equal("Click a fan to give it a colour of its own, or to put it back on the shared one.",FanTexts.ColoursLiveLine);
        Assert.Equal("This effect paints all three fans as one picture, so it uses the desk's colours.",FanTexts.ColoursPicture);
        Assert.Equal(("own effect","switching…"),(FanTexts.OwnCaption,FanTexts.SwitchingCaption));
    }

    [Fact]
    public void The_still_switching_line_is_the_hubs_busy_sentence()=>Assert.Equal("DeadWare is still switching. Try again in a moment.",HostReplyCodes.Explain(HostReplyCodes.HubBusy));
}
