namespace DeadWare.Core;

// What the front fans are doing, as the helper reports it (FanView.State).
public static class FanStates{public const string Off="off",Switching="switching",Driving="driving",LetGo="letGo";}
// DeviceView.Fans: how the fans' box is lit.
public static class FanRoutes{public const string OpenRgb="openrgb",Driven="driven",Own="own";}
// Why DeadWare has let go of the fans, cannot take them, or did not finish taking them. Starting, Waking and Storing are a moment's wait, never a fault.
// RestartSpent: the detail of OpenRgbHasIt once the one restart is used up.
public static class FanReasons
{
    public const string ICue="icue",Service="service",CorsairProgram="corsairProgram",DeadLight="deadlight",OtherOpenRgb="otherOpenRgb",
        NoLighting="noLighting",NoBox="noBox",Silent="silent",TwoBoxes="twoBoxes",OpenRgbHasIt="openRgbHasIt",NoLock="noLock",CantSave="cantSave",
        Starting="starting",Waking="waking",Storing="storing",Asleep="asleep",Off="off",RestartSpent="restartSpent";
}
// What the box holds from this helper run's last store.
public static class FanHolds{public const string Unknown="unknown",Chosen="chosen",Black="black";}
// At the last let-go: the full hand-back; nothing; failed before any store; failed after the reset.
public static class FanSent{public const string Full="full",None="none",Failed="failed",Cut="cut";}
// Problem: why the last take-over did not finish (a FanReasons code), ProblemDetail its detail.
public sealed record FanView(string State,string? Reason=null,string? Detail=null,string Holds=FanHolds.Unknown,string? Sent=null,string? Problem=null,string? ProblemDetail=null);
