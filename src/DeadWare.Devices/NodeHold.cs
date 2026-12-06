using DeadWare.Core;
namespace DeadWare.Devices;

// Lighting 6: what the host knows on a loop turn that decides whether the worker may hold the front fans (design 6.2). Conflicts: everything the
// last scan found, the legacy Corsair service included. CorsairNames: the other programs named iCUE… or Corsair… that the scan handed on (never
// lighting conflicts; they forbid the fans only). LaunchedWithFans: an OpenRGB of ours exists and its launch wrote the box's detector on, or the
// restart for a detector left on is under way. RestartSpent: the one restart of this helper run has been used. Leftover (ruling P9): during the
// take-over's take, the OpenRGB it stopped is still listed or one of ours runs.
internal readonly record struct NodeFacts(string Mode,bool Stopping,bool Quiet,bool EngineActive,bool ConnectedOnce,HostStatus Status,IReadOnlyList<LightingConflict> Conflicts,
    IReadOnlyList<string> CorsairNames,bool ScanFailed,bool OpenRgbListsFans,bool LaunchedWithFans,bool RestartSpent=false,bool Leftover=false);

// The box only lights the fans, but two programs must never hold it. Status Starting, Waiting and Running all hold, so the fans are kept through
// OpenRGB crashes, restarts and reconnects; they are never held beside an OpenRGB launched with the box's detector on.
internal static class NodeHold
{
    // (null,null): the fans may be held. Else the FanReasons code, first match wins, with its detail.
    public static (string? Reason,string? Detail) Why(NodeFacts f)
    {
        if(f.Mode!=FanModes.Driven) return (FanReasons.Off,null);
        if(f.Stopping) return (FanReasons.NoLighting,null);
        if(f.Quiet) return (FanReasons.Waking,null);
        foreach(var (kind,reason) in ConflictOrder) if(f.Conflicts.Any(c=>HubHold.Conflict(c.Kind)==kind)) return (reason,null);
        if(f.CorsairNames is{Count:>0} names) return (FanReasons.CorsairProgram,names[0]);
        if(f.ScanFailed||!f.EngineActive||f.Status is HostStatus.Blocked or HostStatus.OpenRgbMissing or HostStatus.OpenRgbFailed) return (FanReasons.NoLighting,null);
        if(!f.ConnectedOnce) return (FanReasons.Starting,null);
        if(f.LaunchedWithFans||f.OpenRgbListsFans||f.Leftover) return (FanReasons.OpenRgbHasIt,f.RestartSpent?FanReasons.RestartSpent:null);
        return (null,null);
    }

    // The hub's order of conflicts (HubHold.Conflict gives a kind's hub code), mapped to the fans' codes.
    static readonly (string Hub,string Fans)[] ConflictOrder=
        [(HubReasons.ICue,FanReasons.ICue),(HubReasons.Service,FanReasons.Service),(HubReasons.DeadLight,FanReasons.DeadLight),(HubReasons.OtherOpenRgb,FanReasons.OtherOpenRgb)];
}
