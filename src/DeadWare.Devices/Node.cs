using DeadWare.Core;
namespace DeadWare.Devices;

// Lighting 6: what the host and the device service see of the front fans' worker. Every call returns at once, from any thread, and never waits on
// the box: it only stores the newest value for the worker's next step.
internal interface INode
{
    // The newest scene wins.
    void Post(FanScene scene);
    // null: holding is allowed; else the FanReasons code why not.
    void Allow(string? forbidden,string? detail=null);
    // Suspend; the wake's end.
    void Quiet();void Resume();
    // The box may have appeared or gone.
    void Recheck();
    // The next take is a take-over's: it declares, at once, inside the minute too.
    void TakeOver();
    // First Light now.
    void Play();
    // INodeTransport.Count, for the host's slow turn, off its lock (ruling P21): it lists Windows' devices and opens nothing.
    int Count();
    // The stop: forbids holding (noLighting) and hands back in full within left; completed by the worker's step.
    Task LetGoAsync(TimeSpan left);
    NodeSnapshot Snapshot{get;}
    // Raised on the worker's thread after Snapshot changed.
    event Action? Changed;
}

// State: off (never held in this run and nothing to say), driving or letGo. Holds: what this run's last store put in the box. Sent: what the last
// let-go sent. PortOpen: whether the core has the box open. Seen: how many Allow calls the core has applied at the start of a step. Clock and Scene:
// the worker's clock and the scene it draws from, so the host computes the same picture for the window.
internal sealed record NodeSnapshot(string State,string? Reason=null,string? Detail=null,string Holds=FanHolds.Unknown,string? Sent=null,FanClock? Clock=null,
    FanScene? Scene=null,bool PortOpen=false,int Seen=0){public static readonly NodeSnapshot Idle=new(FanStates.Off);}
