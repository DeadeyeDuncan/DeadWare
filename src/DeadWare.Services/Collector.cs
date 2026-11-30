using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using DeadWare.Core;
using LibreHardwareMonitor.Hardware;

namespace DeadWare.App;
public record SensorReading(string Id,string Hardware,string Name,string Unit,double? Value,
    string HardwareId="",string HardwareType="",string SensorType="",string Validity="Unknown");
public record Reading(Snapshot Sample,IReadOnlyList<Device> Gpus,IReadOnlyList<SensorReading> Sensors,[property: System.Text.Json.Serialization.JsonIgnore] IReadOnlyList<ProcessTraffic> Processes,string CpuName,string HardwareStatus,string NetworkStatus,string EtwStatus,bool Elevated,IReadOnlyDictionary<string,double>? ProviderMilliseconds=null,DiagnosticFailure? EtwFailure=null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ConnectionSample? Connections {get;init;}
    public BatteryReading Battery {get;init;}=BatteryReading.Unavailable;
    public int CpuCoreCount {get;init;}
    public StorageReading Storage {get;init;}=StorageReading.Empty;
    [System.Text.Json.Serialization.JsonIgnore]
    public ProcessActivity ProcessActivity {get;init;}=ProcessActivity.None;
    public ProcessSummary? ProcessSummary {get;init;}
    /// <summary>For diagnostics: how many processes have attributed network traffic (the rows of <see cref="Processes"/>, which is never serialized), with no names.</summary>
    public int NetworkApplications=>Processes.Count;
}

public sealed record StorageReading(IReadOnlyList<StorageDrive> Drives,IReadOnlyList<StorageHealth> Health,string Status)
{
    public static StorageReading Empty {get;}=new([],[],"");
}

/// <summary>Reads the first GPU RPM fan from existing publications and keeps its source through outages.</summary>
public sealed class GpuFanSpeed
{
    private readonly Dictionary<string,string> sources=new(StringComparer.Ordinal);
    public double? Read(string hardwareId,IReadOnlyList<SensorReading> sensors)
    {
        var fans=sensors.Where(s=>s.HardwareId==hardwareId&&s.SensorType=="Fan"&&s.Unit=="RPM"&&
            s.HardwareType is "GpuAmd" or "GpuNvidia" or "GpuIntel").ToArray();
        if(!sources.TryGetValue(hardwareId,out var source))
        {
            // Choose metadata rather than a live value, so an unavailable first fan
            // never changes which physical fan the graph represents.
            var first=fans.OrderBy(s=>s.Id,StringComparer.Ordinal).FirstOrDefault();
            if(first is null)return null;
            sources[hardwareId]=source=first.Id;
        }
        double? value=fans.FirstOrDefault(s=>s.Id==source)?.Value;
        return value is >=0&&double.IsFinite(value.Value)?value:null;
    }
}

/// <summary>Reads the CPU cooler's pump (or CPU Fan header) RPM and keeps its source through outages.</summary>
public sealed class CpuPumpSpeed
{
    private string? source;
    /// <summary>The identifier of the hardware holding the chosen header, once one is chosen: the collector updates that hardware every poll.</summary>
    public string? HardwareId {get;private set;}
    /// <summary>Board and AIO headers are machine-wide, so they describe the CPU cooler only on single-socket hosts.</summary>
    public static SensorReading? Select(IEnumerable<SensorReading> sensors)
    {
        var fans=sensors.Where(s=>s.SensorType=="Fan"&&s.Unit=="RPM"&&s.HardwareType is "SuperIO" or "Cooler" or "EmbeddedController")
            .OrderBy(s=>s.Id,StringComparer.Ordinal).ToArray();
        // Unlabeled headers such as "Fan #2" cannot be attributed to the CPU cooler.
        return fans.FirstOrDefault(s=>s.Name.Contains("Pump",StringComparison.OrdinalIgnoreCase))
            ??fans.FirstOrDefault(s=>s.Name.Equals("CPU Fan",StringComparison.OrdinalIgnoreCase));
    }
    public double? Read(IReadOnlyList<SensorReading> sensors,int cpuCount)
    {
        if(cpuCount!=1)return null;
        if(source is null&&Select(sensors) is {} chosen){source=chosen.Id;HardwareId=chosen.HardwareId;}
        if(source is null)return null;
        double? value=sensors.FirstOrDefault(s=>s.Id==source)?.Value;
        return value is >=0&&double.IsFinite(value.Value)?value:null;
    }
}

/// <summary>One serial background loop owns all hardware updates; windows only read immutable publications.</summary>
public sealed class Collector : IAsyncDisposable
{
    private readonly CollectorOptions options;
    private volatile string stage="Not started";
    public string Stage=>stage;
    public Task Completion=>worker??Task.CompletedTask;
    private readonly IStorageFastSource? storage;
    private readonly IStorageHealthSource? healthSource;
    private StorageSensorLoop? healthLoop;
    private readonly TimeSpan healthPeriod;
    private IReadOnlyList<StorageDrive> storageDrives=[];
    internal static readonly TimeSpan StorageHealthPeriod=TimeSpan.FromSeconds(30);
    private const string StorageSensorsOff="Unavailable · storage sensors off";
    // Diagnostic isolation (HardwareEnabled:false) keeps WMI and disk counters off the poll thread.
    public Collector(CollectorOptions? options=null):this(options,options is {HardwareEnabled:false}?null:new WindowsStorage(),processes:new WindowsProcesses(),gpuCounters:new WindowsGpuCounters()) {}
    internal Collector(CollectorOptions? options,IStorageFastSource? storage,IStorageHealthSource? healthSource=null,TimeSpan? healthPeriod=null,IProcessSource? processes=null,Func<IDiskTrace>? diskTrace=null,IGpuCounterSource? gpuCounters=null)
    {
        this.storage=storage;this.healthSource=healthSource;this.healthPeriod=healthPeriod??StorageHealthPeriod;this.processes=processes??new WindowsProcesses();gpu=gpuCounters;this.options=options??new();SetPollingInterval(this.options.PollingIntervalSeconds);SetProcessMonitoring(this.options.ProcessMonitoring);SetExcludeVirtualAdapters(this.options.ExcludeVirtualAdapters);etw=new(this.options.DiagnosticTimings);
        // ProcessDiskTracing only permits a session; it runs while monitoring is on.
        if(this.options.ProcessDiskTracing)disk=new(diskTrace??(()=>new EtwDisk(EtwDisk.BufferSizeMB)));
    }
    private double pollingIntervalSeconds=1;
    public double PollingIntervalSeconds=>Volatile.Read(ref pollingIntervalSeconds);
    public void SetPollingInterval(double intervalSeconds)=>Volatile.Write(ref pollingIntervalSeconds,PollingPolicy.Normalize(intervalSeconds));
    private volatile bool processMonitoring;
    /// <summary>Read once at the start of each pass, so a change applies from the next poll.</summary>
    public bool ProcessMonitoring=>processMonitoring;
    public void SetProcessMonitoring(bool enabled)=>processMonitoring=enabled;
    private volatile bool excludeVirtualAdapters;
    /// <summary>Read at each network read, so a change applies from the next poll.</summary>
    public bool ExcludeVirtualAdapters=>excludeVirtualAdapters;
    public void SetExcludeVirtualAdapters(bool enabled)=>excludeVirtualAdapters=enabled;
    /// <summary>
    /// Held by a page or window while it shows live per-app GPU values (the Processes page). With <see cref="CollectorOptions.IdleGpuCadence"/>
    /// the GPU counters are read at the full cadence (every poll, or once a second in their own loop) only while one is held, and every
    /// <see cref="GpuCounterLoop.IdlePeriodSeconds"/> otherwise: history still gets every GPU-second, in coarser steps. Dispose it when the
    /// view hides; disposing twice is harmless. Safe from any thread; the next poll or loop step follows the change.
    /// </summary>
    public IDisposable ShowLiveGpu() {Interlocked.Increment(ref gpuViewers);return new GpuViewer(this);}
    private sealed class GpuViewer(Collector owner) : IDisposable
    {
        private int disposed;
        public void Dispose() {if(Interlocked.Exchange(ref disposed,1)==0)Interlocked.Decrement(ref owner.gpuViewers);}
    }
    /// <summary>Whether the GPU counters run at the full cadence.</summary>
    internal bool GpuShown=>!options.IdleGpuCadence||Volatile.Read(ref gpuViewers)>0;
    private readonly IProcessSource processes;
    private long processSequence;
    // Null without ProcessDiskTracing, and in the shutdown fixtures built with GetUninitializedObject.
    private readonly DiskTraceController? disk;
    // The monitoring flag last sent to the disk lifecycle; null before the first pass. Read and written only by the worker.
    private bool? diskRequested;
    // Null without a source, where monitoring joins an unavailable read, and in the shutdown fixtures built with GetUninitializedObject.
    private readonly IGpuCounterSource? gpu;
    // The running GPU loop (own-loop placement), and the Stopped task of the last loop disposed: while it is pending, that loop's read may still be
    // in flight, so nothing else uses the source. Written only by the worker; disposal only reads them.
    private GpuCounterLoop? gpuLoop;
    private Task? gpuLoopStop;
    // ShowLiveGpu leases held: pages showing live per-app GPU values.
    private int gpuViewers;
    // Every-poll placement's last read and when it ran, joined again for display between idle-cadence reads. Worker only.
    private GpuCounterRead? pollGpuRead;
    private double pollGpuReadAt;
    private readonly CancellationTokenSource cancellation=new();
    private readonly Stopwatch clock=Stopwatch.StartNew();
    private readonly WindowsCounters windows=new();
    private readonly WindowsCpuCores windowsCores=new();
    private bool hardwareCores;
    private int heldCores;
    private readonly GpuFanSpeed gpuFanSpeed=new();
    private readonly CpuPumpSpeed cpuPumpSpeed=new();
    private readonly HardwareCadence hardwareCadence=new();
    internal HardwareCadence Cadence=>hardwareCadence;
    // Worker only: the health loop's rows last entered into the history, and the last poll's value count for presizing the next.
    private IReadOnlyList<SensorReading>? storageRowsSeen;
    private int valuesCapacity=64;
    private readonly WindowsThermalZones thermalZones=new();
    private readonly EtwNetwork etw;
    private bool lowLevelAvailable;
    private Task? worker;
    private Reading? latest;
    private sealed record HubHeld(HubReadings Readings,TimeSpan Age,long At,bool RadiatorNames);
    private HubHeld? hubHeld;
    /// <summary>Hands the collector the hub's last readings and their age now, and whether the saved picture names the radiator fans; any thread, the newest wins. Null clears them.</summary>
    public void SetHub((HubReadings Readings,TimeSpan Age)? hub,bool radiatorNames)=>Volatile.Write(ref hubHeld,hub is {} h?new HubHeld(h.Readings,h.Age,Stopwatch.GetTimestamp(),radiatorNames):null);
    public Reading? Latest=>Volatile.Read(ref latest);
    public double ElapsedSeconds=>clock.Elapsed.TotalSeconds;
    public SampleHistory History {get;}=new();
    public event Action<Reading>? SampleAvailable;
    public event Action<ConnectionSample>? FinalConnectionsAvailable;
    private readonly object etwStopGate=new(),publicationGate=new();
    private Task? etwStop,disposal;
    public static bool IsElevated {get;}=CheckElevation();
    private string EtwStatus=>options.EtwEnabled?etw.Status:"Per-app accounting disabled for diagnostic isolation";
    private static bool CheckElevation() {using var identity=WindowsIdentity.GetCurrent();return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);}
    public void Start()=>worker??=Task.Run(RunAsync);
    private async Task RunAsync()
    {
        Computer? computer=null;
        string initialization="";
        double hardwareOpenMilliseconds=0,etwOpenMilliseconds=0;
        double intervalSeconds=PollingIntervalSeconds;
        try
        {
            long initializationStarted=Stopwatch.GetTimestamp();
            stage="Starting ETW";
            if(options.EtwEnabled)etw.Start();
            etwOpenMilliseconds=Stopwatch.GetElapsedTime(initializationStarted).TotalMilliseconds;
            if(options.HardwareEnabled)
            {
                stage="Opening hardware providers";initializationStarted=Stopwatch.GetTimestamp();
                lowLevelAvailable=IsElevated&&WindowsCounters.CanAccessPawnIo();
                var sources=options.Sources;
                // Drives are never updated here: the storage health loop reads them every 30 s, and Extended sensors shows its rows. Updating
                // them in this Computer as well read every drive (SMART included) twice, once every poll.
                computer=new Computer {IsCpuEnabled=sources.Cpu,IsGpuEnabled=sources.Gpu,IsMemoryEnabled=sources.Memory,IsMotherboardEnabled=sources.Motherboard,IsControllerEnabled=sources.Controllers,IsStorageEnabled=false,IsNetworkEnabled=false};
                try { computer.Open(); } catch(Exception e) { initialization=$"Hardware discovery failed ({e.GetType().Name}). Windows counters remain available."; }
                hardwareOpenMilliseconds=Stopwatch.GetElapsedTime(initializationStarted).TotalMilliseconds;
            }
            // Health has its own Computer and loop so slow SMART reads never touch the per-poll hardware read.
            if(options.StorageSensors&&(healthSource is not null||options.HardwareEnabled)&&!cancellation.IsCancellationRequested)
            {
                var loop=new StorageSensorLoop(healthSource??new LibreStorageHealth(),healthPeriod,()=>Volatile.Read(ref storageDrives));
                Volatile.Write(ref healthLoop,loop);loop.Start();
            }
            // Built once, outside the pass, so a source that cannot even count processors stops the collector visibly.
            int processorCount=processes.ProcessorCount;
            var tracker=new ProcessActivityTracker(processorCount);
            // Fed by every successful pass's take, monitoring on or off, so a loss marks only the take that reset attribution. A loss first
            // seen by a failed pass's take marks the next successful one, whose attribution was also reset since the previous successful take.
            var networkLoss=new NetworkLossWatch();
            // Decides the GPU read's placement; reset whenever monitoring is off.
            var gpuGuard=new GpuPlacementGuard();
            while(!cancellation.IsCancellationRequested)
            {
                intervalSeconds=PollingIntervalSeconds;
                double started=clock.Elapsed.TotalSeconds;
                bool monitoring=processMonitoring;
                if(options.EtwEnabled)etw.Flush();
                // Queued on the disk lifecycle's own pool task on the first pass and on every change, so the poll never waits on it.
                if(disk is not null&&diskRequested!=monitoring){diskRequested=monitoring;disk.Request(monitoring);}
                try
                {
                    Dictionary<string,double>? timings=options.DiagnosticTimings?new(){["open/hardware"]=hardwareOpenMilliseconds,["open/etw"]=etwOpenMilliseconds}:null;
                    // Presized from the last poll, so the map is not regrown about eight times on the way to its few hundred entries.
                    var values=new Dictionary<string,double?>(valuesCapacity);
                    // Every row the Sensors page shows, and the rows read on this poll: only those enter the history, so slow hardware
                    // and drives add one sample per update instead of repeating the same value every poll.
                    var sensors=new List<SensorReading>();
                    var fresh=new List<SensorReading>();
                    var gpus=new List<Device>();
                    var errors=new List<string>();
                    string cpuName="Windows processor";
                    double? cpuLoad=null,cpuTemp=null;
                    foreach(var hardware in computer?.Hardware??[])
                    {
                        stage=$"Polling {hardware.HardwareType}";
                        var hardwareSensors=new List<SensorReading>();
                        ReadHardware(hardware,hardwareSensors,fresh,errors,started,intervalSeconds,timings);
                        sensors.AddRange(hardwareSensors);
                        if(hardware.HardwareType==HardwareType.Cpu)
                        {
                            cpuName=hardware.Name;
                            cpuLoad??=Choose(hardwareSensors,"%","CPU Total");
                            cpuTemp??=Choose(hardwareSensors,"°C","CPU Package","Core (Tctl/Tdie)","CPU (Tctl/Tdie)","Core (Tdie)","Core Average");
                        }
                        if(hardware.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                        {
                            var id=hardware.Identifier.ToString();gpus.Add(new(id,hardware.Name,hardwareSensors.Any(s=>s.Unit=="°C"&&s.Name is "GPU Core" or "GPU Temperature")));
                            values[id+"/usage"]=Choose(hardwareSensors,"%","GPU Core","GPU D3D 3D");
                            values[id+"/temperature"]=Choose(hardwareSensors,"°C","GPU Core","GPU Temperature");
                            values[id+"/fan"]=gpuFanSpeed.Read(id,hardwareSensors);
                        }
                    }
                    // Extended sensors shows each drive's rows from the storage health loop's last read; they enter the history once per read.
                    // (Diagnostic isolation runs no health loop.)
                    if(options.ExtendedSensors&&Volatile.Read(ref healthLoop) is {} storageLoop)
                    {
                        var storageRows=storageLoop.Sensors;
                        sensors.AddRange(storageRows);
                        if(!ReferenceEquals(storageRows,storageRowsSeen)){fresh.AddRange(storageRows);storageRowsSeen=storageRows;}
                    }
                    var battery=WindowsBattery.Read();
                    // No processor sensor gave a temperature: Windows' thermal zones may stand in on a laptop or tablet. Read only
                    // then, so machines whose CPU sensors work pay nothing, and not in diagnostic isolation.
                    ThermalZoneFallback? zoneTemp=null;
                    if(cpuTemp is null&&options.HardwareEnabled)
                    {
                        stage="Reading thermal zones";
                        var zones=thermalZones.Read(timings);
                        var zoneRows=WindowsThermalZones.Sensors(zones).ToArray();
                        sensors.AddRange(zoneRows);fresh.AddRange(zoneRows);
                        zoneTemp=ThermalZones.CpuFallback(zones,ThermalZones.IsPortable(battery.PowerState));
                        cpuTemp=zoneTemp?.Celsius;
                    }
                    // The hub's rows, as old as the reading was when it was handed over plus the time since; too old, and there are none.
                    HubReadings? hubReadings=null;TimeSpan hubAge=default;bool hubRadiators=false;
                    if(Volatile.Read(ref hubHeld) is {} held){hubReadings=held.Readings;hubAge=held.Age+Stopwatch.GetElapsedTime(held.At);hubRadiators=held.RadiatorNames;}
                    var hubRows=HubSensors.Sensors(hubReadings,hubAge,hubRadiators);
                    sensors.AddRange(hubRows);fresh.AddRange(hubRows);
                    stage="Reading Windows counters";
                    long providerStarted=Stopwatch.GetTimestamp();var fallbackCpu=windows.Cpu();
                    if(timings is not null)timings["windows/cpu"]=Stopwatch.GetElapsedTime(providerStarted).TotalMilliseconds;
                    values["cpu/usage"]=cpuLoad??fallbackCpu;
                    var cores=CpuCoreUsage.FromSensors(sensors,out int droppedCores);
                    if(cores.Count>0)hardwareCores=true;else if(!hardwareCores){cores=windowsCores.Read(out int windowsDropped);droppedCores=windowsDropped;}
                    cores=HoldCores(cores,ref heldCores);
                    PublishCores(values,cores);
                    values["cpu/temperature"]=cpuTemp;
                    values[HubSensors.CoolantKey]=HubSensors.Coolant(hubReadings,hubAge);
                    values["cpu/pump"]=cpuPumpSpeed.Read(sensors,sensors.Where(s=>s.HardwareType=="Cpu"&&s.HardwareId.Length>0).Select(s=>s.HardwareId).Distinct(StringComparer.Ordinal).Count());
                    // The chip the pump reading comes from keeps updating every poll, whatever else is slow.
                    hardwareCadence.PumpHardwareId=cpuPumpSpeed.HardwareId;
                    providerStarted=Stopwatch.GetTimestamp();var memory=windows.Memory();values["memory/used"]=memory.Used;values["memory/total"]=memory.Total;
                    values["memory/usage"]=MemoryUsage.Percentage(memory.Used,memory.Total);
                    if(timings is not null)timings["windows/memory"]=Stopwatch.GetElapsedTime(providerStarted).TotalMilliseconds;
                    providerStarted=Stopwatch.GetTimestamp();var network=windows.Network(clock.Elapsed.TotalSeconds,excludeVirtualAdapters);
                    if(timings is not null)timings["windows/network"]=Stopwatch.GetElapsedTime(providerStarted).TotalMilliseconds;
                    values["network/download"]=network.Down;values["network/upload"]=network.Up;
                    stage="Reading storage counters";
                    providerStarted=Stopwatch.GetTimestamp();
                    var drives=storage?.Drives(clock.Elapsed.TotalSeconds)??[];string? storageError=null;
                    storage?.Read(drives,values,out storageError);
                    foreach(string metric in new[]{"read","write"})
                    {
                        // A total of zero would claim idle disks when no drive actually reported.
                        var known=drives.Select(d=>values.GetValueOrDefault(StorageMetrics.Key(d.Id,metric))).OfType<double>().ToList();
                        values[StorageMetrics.Key("total",metric)]=known.Count==0?null:known.Sum();
                    }
                    if(timings is not null)timings["windows/storage"]=Stopwatch.GetElapsedTime(providerStarted).TotalMilliseconds;
                    Volatile.Write(ref storageDrives,drives);
                    bool beyondEight=drives.Count(d=>d.Persistable)>StorageMetrics.MaximumPersistedDrives;
                    var storageReading=new StorageReading(drives,StorageHealthFor(drives),StorageStatus(storageError,Volatile.Read(ref healthLoop)?.Status,beyondEight));
                    foreach(var sensor in fresh) values[sensor.Id]=sensor.Value;
                    foreach(var health in storageReading.Health)
                    {
                        if(!drives.Any(d=>d.Id==health.DriveId))continue;
                        values[StorageMetrics.Key(health.DriveId,"temperature")]=health.Temperature;
                        values[StorageMetrics.Key(health.DriveId,"life")]=health.LifePercent;
                        values[StorageMetrics.Key(health.DriveId,"used")]=health.UsedPercent;
                    }
                    string hardwareStatus=initialization.Length>0?initialization:!options.HardwareEnabled?"Hardware collection disabled for diagnostic isolation":$"{sensors.Count} sensors · {(IsElevated?"Administrator":"Standard user")} · {(options.ExtendedSensors?"Extended sensors enabled":"CPU/GPU sensors")}";
                    // Diagnostic isolation reads no temperature at all, and its status already says so.
                    if(options.HardwareEnabled&&(zoneTemp is not null||cpuTemp is null)) hardwareStatus+=ThermalZones.StatusNote(zoneTemp,lowLevelAvailable);
                    if(gpus.Count==0&&options.HardwareEnabled) hardwareStatus+=" · No supported GPU discovered.";
                    if(droppedCores>0) hardwareStatus+=$" · Showing the first {CpuCoreUsage.MaximumCores} of {CpuCoreUsage.MaximumCores+droppedCores} CPU cores.";
                    if(errors.Count>0) hardwareStatus+=" · "+string.Join("; ",errors.Distinct());
                    if(storageError is not null) hardwareStatus+=" · "+storageError;
                    if(beyondEight) hardwareStatus+=" · "+BeyondEightNote;
                    // Process block 1: a scan failure becomes the published activity and never fails the pass.
                    TrackedScan? tracked=null;string? processFailure=null;
                    GpuCounterRead? gpuRead=null;double? gpuMilliseconds=null,gpuReturned=null;bool gpuOwnLoop=false;double gpuStaleAfter=0;
                    if(!monitoring)
                    {
                        tracker.Reset();
                        // The query closes within this poll, or in loop placement once the loop's read in flight returns.
                        ReleaseGpu();gpuGuard.Reset();
                    }
                    else
                    {
                        // Before the scan, in a try of its own: windows/processes still times only the scan and the tracker update, and a GPU
                        // failure stays in the GPU columns instead of reaching the scan's catch.
                        stage="Reading GPU counters";
                        // Before the read: the poll on which the guard latches still reads on this thread, so it is an every-poll read.
                        gpuOwnLoop=gpuLoop is not null;
                        double gpuPeriod=1;
                        try {gpuRead=ReadGpu(gpuGuard,intervalSeconds,out gpuMilliseconds,out gpuReturned,out gpuPeriod);}
                        catch(Exception) {gpuRead=GpuCounterRead.Unavailable(GpuCounterStatus.Unavailable,clock.Elapsed.TotalSeconds,DateTimeOffset.UtcNow);gpuMilliseconds=null;gpuReturned=null;}
                        // A loop read is stale two periods after it returned: the period it was read under, or the current one if longer.
                        gpuStaleAfter=2*Math.Max(gpuPeriod,GpuCounterLoop.Period(intervalSeconds,GpuShown));
                        if(timings is not null&&gpuMilliseconds is {} gpuTime)timings["windows/gpucounters"]=gpuTime;
                        stage="Scanning processes";providerStarted=Stopwatch.GetTimestamp();
                        try
                        {
                            var scan=processes.Scan(clock.Elapsed.TotalSeconds,intervalSeconds);
                            if(scan is null)processFailure=processes.Failure is {Length:>0} failure?failure:ProcessScanUnavailable;
                            else tracked=tracker.Update(scan,gpuRead);
                            if(processes.Status is {Length:>0} processStatus) hardwareStatus+=" · "+processStatus;
                        }
                        catch(Exception e) {processFailure=e.GetType().Name;}
                        if(timings is not null)timings["windows/processes"]=Stopwatch.GetElapsedTime(providerStarted).TotalMilliseconds;
                    }
                    stage="Reading ETW counters";
                    // Snapshot and delivery are one step, so the final drain never overtakes (and
                    // makes ConnectionService drop) a sample whose observations were already taken.
                    lock(publicationGate)
                    {
                        providerStarted=Stopwatch.GetTimestamp();
                        var timestamp=DateTimeOffset.Now;var now=clock.Elapsed.TotalSeconds;
                        var capture=etw.TakeSnapshot(timestamp,now,options.EtwEnabled,tracked?.Index);
                        bool networkLossy=networkLoss.Lossy(capture.Connections.LostEvents);
                        // The local-network share comes from the per-app capture, so it joins the sample after the ETW snapshot.
                        var local=NetworkTrafficSplit.Local(capture.Connections,network.Down,network.Up);
                        values["network/download/local"]=local.Down;values["network/upload/local"]=local.Up;
                        if(timings is not null)timings["etw/snapshot"]=Stopwatch.GetElapsedTime(providerStarted).TotalMilliseconds;
                        var processActivity=PublishProcesses(monitoring,tracked,processFailure,processorCount,capture,networkLossy,now,timings,gpuRead,gpuMilliseconds,gpuReturned,gpuOwnLoop,gpuStaleAfter);
                        var sample=new Snapshot(timestamp,now,new System.Collections.ObjectModel.ReadOnlyDictionary<string,double?>(values)) {PollingIntervalSeconds=intervalSeconds};
                        valuesCapacity=values.Count;
                        if(timings is not null)timings["poll/total"]=(clock.Elapsed.TotalSeconds-started)*1000;
                        double elapsed=clock.Elapsed.TotalSeconds-started;
                        if(elapsed>=intervalSeconds)hardwareStatus+=$" · Slow sample ({elapsed:0.0}s); pausing before the next poll.";
                        var reading=new Reading(sample,gpus.AsReadOnly(),sensors.AsReadOnly(),capture.Processes,cpuName,hardwareStatus,network.Status,EtwStatus,IsElevated,timings,etw.Failure) {Battery=battery,Connections=capture.Connections,CpuCoreCount=cores.Count,Storage=storageReading,ProcessActivity=processActivity,ProcessSummary=Summary(processActivity)};
                        History.Add(sample);Volatile.Write(ref latest,reading);SampleAvailable?.Invoke(reading);
                    }
                }
                catch(Exception e)
                {
                    var sample=new Snapshot(DateTimeOffset.Now,clock.Elapsed.TotalSeconds,new Dictionary<string,double?>()) {PollingIntervalSeconds=intervalSeconds};
                    lock(publicationGate)
                    {
                        var failed=new Reading(sample,Latest?.Gpus??[],[],[],Latest?.CpuName??"Processor",$"Collection failed ({e.GetType().Name}); retrying at the selected polling interval.","Interface readings unavailable",EtwStatus,IsElevated,EtwFailure:etw.Failure) {Connections=etw.TakeSnapshot(sample.Timestamp,sample.MonotonicSeconds,available:false).Connections,ProcessActivity=FailedActivity(monitoring,e),ProcessSummary=Summary(FailedActivity(monitoring,e))};
                        History.Add(sample);Volatile.Write(ref latest,failed);SampleAvailable?.Invoke(failed);
                    }
                }
                stage="Idle between samples";
                await Task.Delay(PollingPolicy.DelayAfter(clock.Elapsed.TotalSeconds-started,PollingIntervalSeconds),cancellation.Token).ConfigureAwait(false);
            }
        }
        catch(OperationCanceledException) when(cancellation.IsCancellationRequested) { }
        catch(Exception e)
        {
            var sample=new Snapshot(DateTimeOffset.Now,clock.Elapsed.TotalSeconds,new Dictionary<string,double?>()) {PollingIntervalSeconds=intervalSeconds};
            lock(publicationGate)
            {
                var failed=new Reading(sample,[],[],[],"Processor",$"Collector stopped ({e.GetType().Name}). Restart DeadWare to retry.","Interface readings unavailable",EtwStatus,IsElevated,EtwFailure:etw.Failure) {Connections=etw.TakeSnapshot(sample.Timestamp,sample.MonotonicSeconds,available:false).Connections,ProcessActivity=FailedActivity(processMonitoring,e),ProcessSummary=Summary(FailedActivity(processMonitoring,e))};
                History.Add(sample);Volatile.Write(ref latest,failed);SampleAvailable?.Invoke(failed);
            }
        }
        finally
        {
            stage="Stopping providers";
            // Requested before Close, as disposal does, so a worker that ends for any reason leaves no disk session; disposal shares this stop.
            var diskStop=disk?.StopAsync()??Task.CompletedTask;
            try
            {
                // No GPU read starts after the worker ends: a running loop is cancelled without waiting, its read in flight returns on its own
                // and the loop then closes the query. The finally never waits on a GPU read; disposal bounds that wait by HardwareStopBudget.
                try {thermalZones.Close();ReleaseGpu();windows.Dispose();}
                finally {computer?.Close();}
            }
            finally {await Task.WhenAll(StopEtwAsync(),diskStop);}
            stage="Stopped";
        }
    }
    private ProcessSummary? Summary(ProcessActivity activity)=>options.DiagnosticTimings?ProcessSummary.From(activity):null;
    private const string ProcessScanUnavailable="Process scan unavailable";
    private static ProcessActivity FailedActivity(bool monitoring,Exception e)=>monitoring?ProcessActivity.Unavailable(e.GetType().Name):ProcessActivity.Off;
    /// <summary>
    /// Process block 1's GPU step (spec, Placement and cost). Every poll reads and times the source and feeds the guard, and starts the loop once the
    /// guard latches; that poll keeps its own read. In loop placement the poll takes the loop's latest read. While a disposed loop's read may still
    /// be in flight, the poll joins no read (null) and does not read, so one thread at a time uses the source. <paramref name="milliseconds"/> is
    /// set only when a read ran on this poll or the take is fresh; <paramref name="returnedSeconds"/>, when the loop's read returned, and
    /// <paramref name="periodSeconds"/>, the loop period it was read under, only for a take. While nothing shows live per-app GPU values
    /// (<see cref="GpuShown"/>), every-poll placement also reads only every idle period, and the polls between join its last read for
    /// display only, without credit, as a loop placement's polls do.
    /// </summary>
    private GpuCounterRead? ReadGpu(GpuPlacementGuard guard,double intervalSeconds,out double? milliseconds,out double? returnedSeconds,out double periodSeconds)
    {
        milliseconds=null;returnedSeconds=null;periodSeconds=1;
        if(gpu is null)return GpuCounterRead.Unavailable(GpuCounterStatus.Unavailable,clock.Elapsed.TotalSeconds,DateTimeOffset.UtcNow);
        if(gpuLoop is {} loop)
        {
            var take=loop.Take();
            if(take is {Fresh:true})milliseconds=take.ReadMilliseconds;
            returnedSeconds=take?.ReturnedSeconds;periodSeconds=take?.PeriodSeconds??1;
            return take?.Read;
        }
        if(gpuLoopStop is {IsCompleted:false})return null;
        bool shown=GpuShown;double now=clock.Elapsed.TotalSeconds;
        double period=shown?intervalSeconds:GpuCounterLoop.Period(intervalSeconds,shown:false);
        // Due half a poll early, so poll jitter cannot push each idle read a whole poll later.
        if(!shown&&pollGpuRead is {} last&&now>=pollGpuReadAt&&now-pollGpuReadAt<period-intervalSeconds/2)return last with {Credit=false};
        long started=Stopwatch.GetTimestamp();
        // The period is the read's freshness bound, so an idle read still forms a rate over its longer gap.
        var read=gpu.Read(now,period);
        double elapsed=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        milliseconds=elapsed;
        guard.Record(elapsed,gpu.LastReadOpened);
        pollGpuRead=read;pollGpuReadAt=now;
        if(guard.OwnLoop)
        {
            var own=new GpuCounterLoop(gpu,()=>clock.Elapsed.TotalSeconds,()=>PollingIntervalSeconds,()=>processMonitoring,()=>GpuShown);
            Volatile.Write(ref gpuLoop,own);own.Start();pollGpuRead=null;
        }
        return read;
    }
    /// <summary>
    /// Monitoring off and the worker's finally: a running loop is cancelled without waiting for its read, which returns on its own before the loop
    /// closes the query. Otherwise the query is closed here, unless a disposed loop's read may still be in flight. Close is idempotent, so closing
    /// after a loop has closed is harmless.
    /// </summary>
    private void ReleaseGpu()
    {
        pollGpuRead=null;
        if(gpuLoop is {} loop)
        {
            _=loop.DisposeAsync().AsTask();
            // The stop is published before the loop is cleared, so disposal always finds one or the other.
            Volatile.Write(ref gpuLoopStop,loop.Stopped);
            Volatile.Write(ref gpuLoop,null);
        }
        if(gpuLoopStop is not {IsCompleted:false})gpu?.Close();
    }
    /// <summary>Process block 2, inside the publication lock after the poll's only ETW snapshot: takes the disk trace and joins the scan to per-app traffic and disk. It never throws, so the reading is always published.</summary>
    private ProcessActivity PublishProcesses(bool monitoring,TrackedScan? tracked,string? failure,int processorCount,NetworkCaptureSnapshot capture,bool networkLossy,double now,Dictionary<string,double>? timings,GpuCounterRead? gpuRead,double? gpuMilliseconds,double? gpuReturned,bool gpuOwnLoop,double gpuStaleAfter)
    {
        if(!monitoring)return ProcessActivity.Off;
        if(failure is not null||tracked is null)return ProcessActivity.Unavailable(failure??ProcessScanUnavailable);
        long started=Stopwatch.GetTimestamp();
        try
        {
            var diskTake=DiskTake.Off;
            if(disk is not null)
            {
                long diskStarted=Stopwatch.GetTimestamp();
                diskTake=disk.Take(now,tracked.Index);
                // Only once a session has opened, so the keys mean the disk session ran.
                if(timings is not null&&disk.LastOpenMilliseconds is {} opened) {timings["open/etwdisk"]=opened;timings["etw/disk"]=Stopwatch.GetElapsedTime(diskStarted).TotalMilliseconds;}
            }
            var network=ProcessJoins.Network(tracked.Processes,capture.Processes,capture.Connections.Available,EtwStatus,networkLossy);
            var joined=ProcessJoins.Disk(network.Processes,diskTake);
            var scan=tracked.Scan;
            // Only a loop read can age: every-poll placement reads on the poll. Its age runs from when it returned, so a healthy loop whose reads
            // take most of a period never shows "stale reading", while a stuck read turns stale two periods after the last one returned.
            bool gpuStale=gpuOwnLoop&&gpuReturned is {} returned&&now-returned>gpuStaleAfter;
            var gpuSummary=options.DiagnosticTimings?new GpuCounterSummary(gpuRead?.Instances??0,gpuRead?.Skipped??0,gpuRead?.Adapters.Count??0,gpuMilliseconds,tracked.Gpu,
                gpuOwnLoop?GpuCounterSummary.OwnLoop:GpuCounterSummary.EveryPoll):null;
            return new ProcessActivity(ProcessActivityKind.Available,++processSequence,scan.UtcTime,scan.MonotonicSeconds,scan.PollingIntervalSeconds,processorCount,joined.Processes,tracked.Omitted,tracked.TotalProcesses,tracked.DeltaSeconds)
                {Network=network.State,NetworkMisses=network.Misses,Disk=joined.State,DiskMisses=joined.Misses,UnattributedDiskEvents=diskTake.UnattributedEvents,
                 Gpu=tracked.Gpu,GpuIntervalSeconds=tracked.GpuIntervalSeconds,GpuStale=gpuStale,GpuSummary=gpuSummary};
        }
        catch(Exception e) {return ProcessActivity.Unavailable(e.GetType().Name);}
        finally {if(timings is not null)timings["processes/join"]=Stopwatch.GetElapsedTime(started).TotalMilliseconds;}
    }
    /// <summary>Holds the last good core count for one empty poll (as nulls) so a transient sensor miss shows a gap, not a disappearance.</summary>
    internal static IReadOnlyList<double?> HoldCores(IReadOnlyList<double?> read,ref int held)
    {
        if(read.Count>0){held=read.Count;return read;}
        if(held==0)return read;
        int count=held;held=0;return new double?[count];
    }
    internal static int PublishCores(Dictionary<string,double?> values,IReadOnlyList<double?> cores)
    {
        for(int i=0;i<cores.Count;i++)values[CpuCoreUsage.Key(i)]=cores[i];
        return cores.Count;
    }
    private static double? Choose(List<SensorReading> sensors,string unit,params string[] names)
    {
        foreach(var name in names)
        {
            var found=sensors.FirstOrDefault(s=>s.Unit==unit&&s.Name.Equals(name,StringComparison.OrdinalIgnoreCase)&&s.Value.HasValue);
            if(found is not null) return found.Value;
        }
        // Temperatures may have model-specific names. Core sensors are safer than unrelated hotspot/memory sensors.
        if(unit=="°C") return sensors.FirstOrDefault(s=>s.Unit==unit&&s.Name.Contains("Core",StringComparison.OrdinalIgnoreCase)&&s.Value.HasValue)?.Value;
        return null;
    }
    /// <summary>
    /// Updates <paramref name="h"/> and its sub-hardware when <see cref="HardwareCadence"/> says so, adding their rows to
    /// <paramref name="sensors"/> and the rows read on this poll to <paramref name="fresh"/>. Slow hardware between updates adds its last
    /// rows and error again, so the Sensors page and the status keep showing them.
    /// </summary>
    internal void ReadHardware(IHardware h,List<SensorReading> sensors,List<SensorReading> fresh,List<string> errors,double now,double intervalSeconds,Dictionary<string,double>? timings)
    {
        string id=h.Identifier.ToString();
        if(!hardwareCadence.Due(id,h.HardwareType,now,intervalSeconds)&&hardwareCadence.TryRecall(id,out var kept,out var keptError))
        {
            sensors.AddRange(kept);
            if(keptError is not null)errors.Add(keptError);
        }
        else
        {
            long started=Stopwatch.GetTimestamp();
            var rows=new List<SensorReading>();string? error=null;
            try {h.Update();AddReadings(h,id,rows,lowLevelAvailable);}
            catch(Exception e) {error=$"{h.Name}: {e.GetType().Name}";}
            finally {if(timings is not null)timings["hardware"+id]=Stopwatch.GetElapsedTime(started).TotalMilliseconds;}
            hardwareCadence.Keep(id,rows,error);
            sensors.AddRange(rows);fresh.AddRange(rows);
            if(error is not null)errors.Add(error);
        }
        foreach(var sub in h.SubHardware) ReadHardware(sub,sensors,fresh,errors,now,intervalSeconds,timings);
    }
    /// <summary>One row per sensor of <paramref name="h"/>, after its update; shared with the storage health loop's own Computer.</summary>
    internal static void AddReadings(IHardware h,string hardwareId,List<SensorReading> into,bool lowLevelAvailable)
    {
        // Read once: the hardware builds a new array on every read of Sensors.
        var all=h.Sensors;
        into.EnsureCapacity(into.Count+all.Length);
        foreach(var s in all)
        {
            // LibreHardwareMonitor logs a day of values per sensor unless told not to; DeadWare keeps its own history and never reads that log.
            if(s.ValuesTimeWindow!=TimeSpan.Zero)s.ValuesTimeWindow=TimeSpan.Zero;
            bool lowLevel=h.HardwareType==HardwareType.Cpu && s.SensorType is SensorType.Temperature or SensorType.Power or SensorType.Voltage or SensorType.Clock;
            double? v=SensorValidity.Normalize(s.Value,lowLevel,lowLevelAvailable);
            if(s.SensorType==SensorType.Load && (v<0||v>100)) v=null;
            into.Add(new(SensorId(s),h.Name,s.Name,Unit(s.SensorType),v,
                hardwareId,h.HardwareType.ToString(),s.SensorType.ToString(),
                v.HasValue?"Available":lowLevel&&!lowLevelAvailable?"Low-level access unavailable":"Missing or invalid provider value"));
        }
    }
    // A sensor's Identifier is built anew (with its lowercased type and index text) on every read of the property, so each sensor's id
    // text is made once. Weak keys: a sensor a closed Computer drops takes its entry with it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ISensor,string> sensorIds=new();
    private static string SensorId(ISensor s)=>sensorIds.GetValue(s,static sensor=>sensor.Identifier.ToString());
    private static string Unit(SensorType t)=>t switch {SensorType.Load=>"%",SensorType.Temperature=>"°C",SensorType.Clock=>"MHz",SensorType.Fan=>"RPM",SensorType.Voltage=>"V",SensorType.Current=>"A",SensorType.Power=>"W",SensorType.Data=>"GB",SensorType.SmallData=>"MB",SensorType.Throughput=>"B/s",SensorType.Control=>"%",SensorType.Frequency=>"Hz",_=>t.ToString()};
    internal const string BeyondEightNote="Drives beyond eight are not recorded.";
    /// <summary>The fast-path error, else the health loop's status, plus the more-than-eight-drives note.</summary>
    internal static string StorageStatus(string? storageError,string? loopStatus,bool beyondEight)
    {
        var first=!string.IsNullOrWhiteSpace(storageError)?storageError:loopStatus;
        return string.Join(" · ",new[]{first,beyondEight?BeyondEightNote:null}.Where(p=>!string.IsNullOrWhiteSpace(p)));
    }
    private IReadOnlyList<StorageHealth> StorageHealthFor(IReadOnlyList<StorageDrive> drives)
    {
        if(Volatile.Read(ref healthLoop) is {} loop)return loop.Latest;
        if(!options.StorageSensors)return drives.Where(d=>d.Persistable).Select(d=>StorageProjection.Health(d.Id,null,StorageSensorsOff)).ToList();
        return [];
    }
    public ValueTask DisposeAsync()
    {
        // Stop our trace even if a hardware provider is stuck. Native stop never runs on the UI thread.
        lock(etwStopGate)return new(disposal??=Task.Run(DisposeCoreAsync));
    }
    private static readonly TimeSpan HardwareStopBudget=TimeSpan.FromSeconds(5);
    private async Task DisposeCoreAsync()
    {
        long stopStarted=Stopwatch.GetTimestamp();
        // Started alongside the worker join so both run against one deadline.
        _=cancellation.CancelAsync();
        var healthStop=Volatile.Read(ref healthLoop)?.DisposeAsync().AsTask();
        // A worker stuck in a hardware provider never reaches its finally, so its GPU loop is cancelled here as well; the loop closes the query once
        // its read in flight returns.
        var gpuStopping=Volatile.Read(ref gpuLoop);
        _=gpuStopping?.DisposeAsync().AsTask();
        try
        {
            var networkStop=StopNetworkCaptureAsync();
            // Requested before the worker join, so a stuck hardware provider cannot delay it; HardwareStopBudget does not bound it.
            var diskStop=disk?.StopAsync()??Task.CompletedTask;
            try {if(worker is not null)await worker.ConfigureAwait(false);}
            finally {await Task.WhenAll(networkStop,diskStop).ConfigureAwait(false);}
        }
        finally
        {
            // A loop the worker created after cancellation began is still released.
            healthStop??=Volatile.Read(ref healthLoop)?.DisposeAsync().AsTask();
            gpuStopping??=Volatile.Read(ref gpuLoop);
            _=gpuStopping?.DisposeAsync().AsTask();
            // The worker never waits on the loops, so their joins share the hardware budget that began at cancellation: the storage-health loop,
            // and the GPU loop's Stopped or a stop the worker left pending. On a timeout the GPU loop still closes the query once its read returns.
            Task[] stops=new[]{healthStop,gpuStopping?.Stopped,Volatile.Read(ref gpuLoopStop)}.OfType<Task>().ToArray();
            try {await Task.WhenAll(stops).WaitAsync(HardwareStopBudget-Stopwatch.GetElapsedTime(stopStarted) is var left&&left>TimeSpan.Zero?left:TimeSpan.Zero).ConfigureAwait(false);}
            catch(TimeoutException) {}
            // windows is null in the shutdown fixtures built with GetUninitializedObject.
            finally {cancellation.Dispose();(storage as IDisposable)?.Dispose();windows?.Dispose();}
        }
    }
    /// <summary>Cancels collection and stops network capture (final drain, publication, disposal) without waiting for the hardware worker.</summary>
    internal Task StopNetworkCaptureAsync()
    {
        // Callbacks run on the pool, so a worker resuming into a stuck provider Close never blocks this caller.
        lock(etwStopGate) {if(etwStop is null)_=cancellation.CancelAsync();return StopEtwAsync();}
    }
    private Task StopEtwAsync()
    {
        // Publish the shared stop under the short lock; native stop runs on the pool so no caller blocks on it.
        lock(etwStopGate)return etwStop??=Task.Run(StopEtwCoreAsync);
    }
    private async Task StopEtwCoreAsync()
    {
        try
        {
            await etw.StopAsync().ConfigureAwait(false);
            lock(publicationGate)FinalConnectionsAvailable?.Invoke(etw.TakeSnapshot(DateTimeOffset.UtcNow,clock.Elapsed.TotalSeconds,options.EtwEnabled).Connections);
        }
        finally {await etw.DisposeAsync().ConfigureAwait(false);}
    }
}

internal sealed class WindowsCounters : IDisposable
{
    public static bool CanAccessPawnIo()
    {
        if(!LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled)return false;
        // Open the existing device under normal Windows access checks; never install or modify a driver.
        using var handle=CreateFile(@"\\?\GLOBALROOT\Device\PawnIO",0xC0000000,3,IntPtr.Zero,3,0x80,IntPtr.Zero);
        return !handle.IsInvalid;
    }
    private ulong? idle,kernel,user;
    private readonly NetworkTotals network=new();
    public double? Cpu()
    {
        if(!GetSystemTimes(out var i,out var k,out var u)) return null;
        double? result=null;
        if(idle.HasValue && i>=idle.Value && k>=kernel!.Value && u>=user!.Value)
        {
            ulong total=(k-kernel.Value)+(u-user.Value),unused=i-idle.Value;
            if(total>0 && unused<=total) result=100d*(total-unused)/total;
        }
        idle=i;kernel=k;user=u;return result;
    }
    public (double? Used,double? Total) Memory()
    {
        var state=new MemoryStatus {Length=(uint)Marshal.SizeOf<MemoryStatus>()};
        return GlobalMemoryStatusEx(ref state)?(state.TotalPhysical-state.AvailablePhysical,state.TotalPhysical):(null,null);
    }
    public (double? Down,double? Up,string Status) Network(double now,bool excludeVirtual=false)=>network.Read(now,excludeVirtual);
    /// <summary>Stops listening for address changes. Idempotent.</summary>
    public void Dispose()=>network.Dispose();
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus {public uint Length,Load;public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,AvailableExtendedVirtual;}
}
