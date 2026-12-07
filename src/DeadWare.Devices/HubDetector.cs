namespace DeadWare.Devices;

// Lighting 5: what OpenRGB's hub detector is to be at the next launch, and what the launch in progress (or the last one) wrote. Shared by
// Program's prepare callback and the host. A launch reads On once, so the host knows which way every OpenRGB that runs was started.
// Lighting 6: the same for the Lighting Node Pro's detector (NodeOn, NodeLaunchedOn); one Launching() reads and records both.
internal sealed class HubDetector
{
    volatile bool on=true,launchedOn=true,nodeOn=true,nodeLaunchedOn=true;
    public bool On{get=>on;set=>on=value;}
    public bool LaunchedOn=>launchedOn;
    public bool NodeOn{get=>nodeOn;set=>nodeOn=value;}
    public bool NodeLaunchedOn=>nodeLaunchedOn;
    public bool Launching()
    {
        var value=on;
        launchedOn=value;
        nodeLaunchedOn=nodeOn;
        return value;
    }
}
