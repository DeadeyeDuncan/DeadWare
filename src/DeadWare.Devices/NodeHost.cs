using System.Text;
using DeadWare.Core;
namespace DeadWare.Devices;

// Lighting 6: the host's side of the front fans. Everything here is touched under the host's gate, on its loop or in a request, so it needs no lock
// of its own; nothing here waits for the box except LetGoAsync, which only the host's stop calls, off the lock. The worker is seen through its
// snapshot, turn by turn. The computations the host's loop asks for (the scene, the window's 48 lights) live here (ruling P22).
internal sealed class NodeHost
{
    readonly HubDetector? detector;
    readonly TimeProvider time;
    readonly HostLog log;
    // The last Allow sent (none before the first), the last scene posted, and the time of the last preview entry made.
    bool sent;
    string? sentReason,sentDetail;
    FanScene? posted;
    double? lastPreviewMs;

    public NodeHost(INode node,HubDetector? detector,TimeProvider time,HostLog log){Node=node;this.detector=detector;this.time=time;this.log=log;}
    public INode Node{get;}
    // Task 13 sets Taking and Switching; false until then.
    public bool Taking,Switching;
    // Task 13: when set, holding is forbidden with this reason whatever the conditions say.
    public string? Force,ForceDetail,Problem,ProblemDetail;
    // Restarted: the one restart for a detector left on has been spent in this helper run (shared with the hub's, design 6.7). Restarting: that
    // restart is under way, from its stop until the relaunched OpenRGB has connected.
    public bool Restarted,Restarting;
    // The last node.Count() of a slow turn in mode driven (ruling P11), −1 read as 0.
    public int Boxes;
    public bool LaunchedOn=>detector?.NodeLaunchedOn??false;
    public int SentAllows{get;private set;}

    public string Mode(LightingSettings s)=>Taking?FanModes.Driven:s.Fans.Mode;

    // The state member: Holds, Sent and the last take-over's problem ride along in every state.
    public FanView View(LightingSettings s,(string? Reason,string? Detail) why)
    {
        var snap=Node.Snapshot;
        string state;
        string? reason=null,detail=null;
        if(Switching) state=FanStates.Switching;
        else if(Mode(s)==FanModes.OpenRgb) state=FanStates.Off;
        else if(snap.State==FanStates.Driving) state=FanStates.Driving;
        else
        {
            state=FanStates.LetGo;
            (reason,detail)=why.Reason is not null?why:(snap.Reason,snap.Detail);
            // As the hub's ruling P33: never held in this run and nothing else applies, so the fans are taken in a moment.
            if(reason is null&&snap.State==FanStates.Off) reason=FanReasons.Starting;
        }
        return new(state,reason,detail,snap.Holds,snap.Sent,Problem,ProblemDetail);
    }

    // What NodePostLocked posts (design 5.9).
    public FanScene Scene(LightingSettings shown,LightingDevice? fans,FanMap map,long origin)=>FanScenes.Build(shown,fans,map,origin);

    // The window's entry for the fans (design 10.1): 48 lights as upper-case RRGGBB, computed as the worker computes its picture, from the scene and
    // the clock its snapshot carries. Null while not driving, without a clock or a scene, or within PreviewGap of the last entry made.
    public string? Preview(NodeSnapshot snap,double nowMs)
    {
        if(snap.State!=FanStates.Driving||snap.Clock is not{} clock||snap.Scene is not{} scene) return null;
        if(lastPreviewMs is{} last&&nowMs-last<DeviceHost.PreviewGap.TotalMilliseconds) return null;
        lastPreviewMs=nowMs;
        var frame=FanEffects.Frame(scene,FanClocks.T(clock,nowMs),nowMs,FanClocks.Fade(clock,nowMs));
        var b=new StringBuilder(FanIdentity.Lights*6);
        for(var k=0;k<FanIdentity.Lights;k++)
        {
            var c=k<frame.Length?FanBytes.Shown(frame[k]):Rgb.Black;
            b.Append(c.R.ToString("X2")).Append(c.G.ToString("X2")).Append(c.B.ToString("X2"));
        }
        return b.ToString();
    }

    // For LightingDeviceService.FansDriving: null in mode openrgb, else whether the worker drives the fans.
    public bool? Driving(LightingSettings s)=>Mode(s)==FanModes.OpenRgb?null:Node.Snapshot.State==FanStates.Driving;

    // OpenRGB's box detector for the next launch: on only in mode openrgb outside a take-over.
    public void SyncDetector(LightingSettings s){if(detector is not null) detector.NodeOn=Mode(s)==FanModes.OpenRgb;}

    // The last Allow sent allowed holding (ruling R30: only a forbid, or none yet, is followed by a fresh scan before allowing).
    public bool Allowing=>sent&&sentReason is null;
    // Every Allow the host sends goes through here, and is sent only when it differs from the last one sent.
    public void Allow(string? reason,string? detail=null)
    {
        if(reason is null) detail=null;
        if(sent&&reason==sentReason&&detail==sentDetail) return;
        sent=true;sentReason=reason;sentDetail=detail;
        SentAllows++;
        Node.Allow(reason,detail);
        if(reason is null) log.Write("fans: taking; none of the programs DeadWare looks for is running");
    }

    // Posted only when it differs from the last scene posted.
    public void Post(FanScene scene)
    {
        if(FanScenes.Same(scene,posted)) return;
        posted=scene;
        Node.Post(scene);
    }

    // For the stop only: the worker's let-go within left, bounded by left on the host's clock. With no time left the worker is told to close without
    // sending (ruling P12) and nothing is awaited. False, and a log line, when it was skipped, ran out or failed. Never throws.
    public async Task<bool> LetGoAsync(TimeSpan left)
    {
        if(left<=TimeSpan.Zero)
        {
            try{Observe(Node.LetGoAsync(TimeSpan.Zero));}catch(Exception e){log.Write("fans hand-back failed ("+e.GetType().Name+")");}
            log.Write("fans hand-back skipped: no time left");
            return false;
        }
        Task letGo;
        try{letGo=Node.LetGoAsync(left);}
        catch(Exception e){log.Write("fans hand-back failed ("+e.GetType().Name+")");return false;}
        if(letGo.IsCompleted){Observe(letGo);return !letGo.IsFaulted;}
        using var limit=new CancellationTokenSource();
        var expired=Task.Delay(left,time,limit.Token);
        var first=await Task.WhenAny(letGo,expired).ConfigureAwait(false);
        limit.Cancel();
        if(first==letGo){Observe(letGo);return !letGo.IsFaulted;}
        Observe(letGo);
        log.Write("fans hand-back did not finish in time");
        return false;
    }
    static void Observe(Task t)=>_=t.ContinueWith(x=>_=x.Exception,CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);

    public static bool Same(FanView? a,FanView? b)=>a==b;
}
