using System.Diagnostics;
using System.Security.Principal;
using DeadWare.Core;

namespace DeadWare.Devices;

internal static class Program
{
    // The host's kill-on-close job (Ruling Z), held in a static field for the life of the process and never disposed: Windows closes the
    // handle when the host ends, however it ends, and that ends OpenRGB with it.
    static ProcessJob? job;

    // Exit codes: 0 after Stop, 1 unexpected failure, 2 bad arguments, 3 another host already runs in this session, 4 the pipe could not be created,
    // 5 a USB call of the hub or the front fans was stuck.
    private static async Task<int> Main(string[] args)
    {
        string? openRgb=null;var startup=false;
        for(var i=0;i<args.Length;i++)
        {
            if(args[i]=="--openrgb"&&i+1<args.Length) openRgb=args[++i];
            else if(args[i]=="--startup") startup=true;
            else return 2;
        }
        if(string.IsNullOrWhiteSpace(openRgb)) return 2;

        string openRgbPath;
        try{openRgbPath=Path.GetFullPath(openRgb);}catch(Exception){return 2;}

        var sid=WindowsIdentity.GetCurrent().User!.Value;
        var session=Process.GetCurrentProcess().SessionId;
        using var mutex=new Mutex(true,DeviceHostProtocol.InstanceName(sid,session),out var created);
        if(!created) return 3;

        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeadWare");
        var lightingPath=Path.Combine(root,"lighting.json");
        // Ruling AT and B1/B20: elevated, the log lives in protected %ProgramData%\DeadWare\logs\<user SID>, which only this user and
        // administrators can read, or nowhere if that folder can't be prepared; the host then runs on without a log (polish item 7). That
        // folder is made only here, privately: the log never makes it again (polish round 2, item 6).
        string? logDir;
        try{logDir=ProtectedFolders.LogDirectory(sid);}catch(Exception){logDir=null;}
        using var log=new HostLog(logDir,createFolder:!Environment.IsPrivilegedProcess);
        try
        {
            // A refused folder's message names the folder at fault, InstallLocation's reason and the remedy, and reaches the window as the
            // host's state, so the reason is shown even when the same refusal left the host without a log (polish item 7).
            var configDir="";string? failure=null;
            try{configDir=ProtectedFolders.OpenRgbConfigDirectory();}
            catch(Exception e)
            {
                failure=e is UnprotectedFolderException?e.Message:$"DeadWare couldn't prepare OpenRGB's settings folder, so it won't start OpenRGB: {e.Message}";
                log.Write("openrgb config folder unavailable: "+e.Message);
            }
            try{job=ProcessJob.Create();}
            catch(Exception e){log.Write("no job object, so OpenRGB may outlive a host that crashes: "+e.Message);}
            var options=new HostOptions(openRgbPath,configDir,lightingPath,logDir??"",startup,sid,session);
            // Ruling BG (D15): an elevated host holds the lock on OpenRGB's SDK port for its whole life; it is disposed after the host has
            // stopped OpenRGB, and Windows removes its filters anyway when the host ends. None without administrator rights. GuardFor makes
            // that choice and gives the engine the lock's guard, its filters and then its self-check (F6 items 1 and 3).
            var portGuard=OpenRgbPortLock.GuardFor(Environment.IsPrivilegedProcess,log.Write,out var portLock);
            using var heldLock=portLock;
            // Lighting 5: one read of the detector's On per launch, recorded as LaunchedOn. Nothing sets On to false before the host does.
            var detector=new HubDetector();
            var engine=new OpenRgbEngine(options.OpenRgbPath,configDir,new SystemProcessRunner(job,log),OpenRgbEngine.ProbePort,TimeProvider.System,log,ProtectedFolders.OpenRgbFolderCheck(Environment.IsPrivilegedProcess),dir=>{var hubOn=detector.Launching();OpenRgbConfig.Prepare(dir,log,hubOn,detector.NodeLaunchedOn);},portGuard);
            // Lighting 3b: the key-press hook. The host starts it only while a keyboard's fade or ripple layer needs key presses and stops it
            // when it stops; it is disposed after the host.
            using IKeyPressSource keys=new KeyPressHook();
            // Lighting 4: the everyday watcher (shortcut, lock, sleep) and the idle clock; the watcher is disposed after the host.
            using IEverydaySignals signals=new EverydayWatcher(log);
            var input=new InputClock();
            // Lighting 4: the Aerox 9 on its receiver, through the same input clock (its pointer is the sleep gate's movement); the driver is
            // disposed after the host.
            using var aerox=new AeroxDriver(new HidAeroxTransport(),log);
            var mouse=new AeroxMouse(aerox,input,TimeProvider.System,log);
            // Lighting 5: the hub's worker on its own thread, with the watchdog that ends the helper (exit code 5) when a USB call stays stuck
            // under the shared Corsair lock. Declared before the host, so they are disposed after it. Until the host allows holding (mode driven,
            // lighting connected, nothing else wanting the hub) the thread idles and never opens the hub.
            using var hubLock=new CorsairLock(log);
            var hubCore=new HubCore(new HidHubTransport(),hubLock,TimeProvider.System,log);
            using var hub=new HubWorker(hubCore,log,()=>Environment.Exit(HubWorker.ExitCode));
            // Lighting 6: the front fans' worker, on its own thread ("Node") with the hub's watchdog and the same exit code, over the same lock object
            // (one lock, no second way of making the mutex). Declared before the host, so it is disposed after it and the host's stop still finds
            // the thread to hand the box back. Until the host allows holding, the thread idles and never opens the box.
            var nodeCore=new NodeCore(new HidNodeTransport(),hubLock,TimeProvider.System,log);
            using var node=new NodeWorker(nodeCore,log,()=>Environment.Exit(HubWorker.ExitCode));
            await using var host=new DeviceHost(options,new LightingStore(lightingPath,guardLinks:Environment.IsPrivilegedProcess),engine,()=>new OpenRgbSession(),new ProcessConflictScanner(log),TimeProvider.System,log,failure,keys:keys,signals:signals,input:input,mouse:mouse,hub:hubCore,detector:detector,node:nodeCore);
            await using var server=new HostPipeServer(DeviceHostProtocol.PipeName(sid),host.HandleAsync,log,clientGone:host.ClientGone);
            host.Initialize(); // settings are loaded before the pipe accepts a single request
            try{server.Open();}
            catch(Exception e){log.Write("pipe could not be created: "+e.Message);return 4;}
            host.StateChanged+=state=>_=server.SendAsync(new StateEvent(state));
            host.PreviewChanged+=e=>_=server.SendAsync(e);
            host.HubReadingsChanged+=e=>_=server.SendAsync(e);
            using var pipeCts=new CancellationTokenSource();
            using var hostCts=new CancellationTokenSource();
            var serving=server.RunAsync(pipeCts.Token);
            var running=host.RunAsync(hostCts.Token);
            var first=await Task.WhenAny(running,serving).ConfigureAwait(false);
            if(first==serving&&!running.IsCompleted)
            {
                // The pipe died: the window can no longer reach us. Exit non-zero so its supervisor restarts the host.
                log.Write("pipe server ended unexpectedly: "+(serving.Exception?.GetBaseException().Message??"no error"));
                hostCts.Cancel();
                try{await running.ConfigureAwait(false);}catch(OperationCanceledException){}
                return 1;
            }
            await running.ConfigureAwait(false);
            await server.WaitForStopReplyAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            pipeCts.Cancel();
            try{await serving.ConfigureAwait(false);}catch(OperationCanceledException){}
            return 0;
        }
        catch(Exception e)
        {
            log.Write("host crashed: "+e);
            return 1;
        }
    }
}
