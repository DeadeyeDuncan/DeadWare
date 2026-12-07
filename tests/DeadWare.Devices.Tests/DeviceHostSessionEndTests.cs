using System.Text.Json.Nodes;
using DeadWare.Core;
using DeadWare.Devices;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static DeadWare.Devices.Tests.Waits;

namespace DeadWare.Devices.Tests;

// Fix wave 5 (F5): the Windows session ends while the host runs. The fake signals raise it as the watcher's window would; the host's answer is
// what the window's thread waits for (at most 3 s, EverydayWatcherTests). The hub is FakeHub, or a real HubCore over the hub fakes on its worker's
// thread with a clock of its own that never moves; the detector goes to a temp OpenRGB.json. No test reaches a real hub or lock.
public sealed partial class DeviceHostTests
{
    const string SessionEndLine="session ending: handing the devices back",AnsweredLine="session ending: answering the window";
    // Fix wave 5b (D4): the answer's own line is written on the stop's thread just before the answer completes, so the detector's line
    // before it proves the write came first, on every run.
    void DetectorBeforeAnswer(){var lines=AllLines();var d=Array.IndexOf(lines,"openrgb hub detector: on (at stop)");Assert.InRange(d,0,Array.IndexOf(lines,AnsweredLine)-1);}
    // The log's lines without their time prefix, in order.
    string[] AllLines()=>LogLines("").Select(l=>l.TrimEnd('\r')).Where(l=>l.Length>0).Select(l=>l[(l.IndexOf(' ')+1)..]).ToArray();
    int LineCount(string line)=>AllLines().Count(l=>l==line);
    string DetectorFile()
    {
        var cfg=Path.Combine(dir,"openrgb-cfg");Directory.CreateDirectory(cfg);
        var file=Path.Combine(cfg,"OpenRGB.json");
        File.WriteAllText(file,"{\"Detectors\":{\"detectors\":{\"Corsair iCUE Link System Hub\":false}}}");
        return file;
    }
    static bool DetectorOn(string file)=>(bool)JsonNode.Parse(File.ReadAllText(file))!["Detectors"]!["detectors"]!["Corsair iCUE Link System Hub"]!;
    // A real hub core over the fakes, stepped by its worker; the watchdog's looks are left to nobody.
    (HubCore Core,FakeHubTransport Transport,FakeHubLock Lock,HubWorker Worker) RealHub()
    {
        var hubTime=new FakeTimeProvider();var hubLock=new FakeHubLock();var transport=new FakeHubTransport(hubTime,hubLock);
        var core=new HubCore(transport,hubLock,hubTime,log);
        return (core,transport,hubLock,new HubWorker(core,log,()=>{},Timeout.InfiniteTimeSpan));
    }

    [Fact]
    public async Task The_session_end_hands_the_hub_back_before_OpenRGB_is_stopped()
    {
        SaveMode("driven");
        var file=DetectorFile();
        var (core,transport,hubLock,worker)=RealHub();
        try
        {
            var signals=new FakeSignals();
            var h=Build(signals:signals,hub:core,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!);Start(h);
            await Until(()=>h.State.Status==HostStatus.Running);
            await AdvanceUntil(()=>core.Snapshot.State=="driving");
            runner.At(0).IgnoresKill=true;        // OpenRGB's stop is held open: its exit wait is on fake time that does not move
            var answer=signals.EndSession();
            Assert.NotNull(answer);
            await answer.WaitAsync(RealTimeCap);
            Assert.False(run!.IsCompleted);
            Assert.False(runner.At(0).HasExited);
            var lines=AllLines();
            var order=new[]{SessionEndLine,"host stopping","hub: let go (lighting has stopped)","hub: hardware mode sent","openrgb hub detector: on (at stop)",AnsweredLine}
                .Select(l=>Array.IndexOf(lines,l)).ToArray();
            Assert.DoesNotContain(-1,order);
            Assert.Equal(order.OrderBy(i=>i),order);
            Assert.DoesNotContain("host stopped",lines);
            Assert.True(DetectorOn(file));
            Assert.Equal(1,transport.Count(0x01,0x03,0x00,0x01));
            runner.At(0).Exit();
            await run.WaitAsync(RealTimeCap);
            Assert.Equal(1,LineCount("host stopping"));
            Assert.Equal(1,LineCount("host stopped"));
            Assert.Equal(1,LineCount(SessionEndLine));
        }
        finally{await Task.Run(worker.Dispose).WaitAsync(RealTimeCap);}
        Assert.False(hubLock.Held);
        Assert.Equal(hubLock.Enters,hubLock.Exits);
    }

    [Fact]
    public async Task A_hand_back_that_hangs_answers_the_session_end_after_1_5_s()
    {
        SaveMode("driven");
        var file=DetectorFile();
        var hub=new FakeHub{HoldLetGo=new(TaskCreationOptions.RunContinuationsAsynchronously)};
        var signals=new FakeSignals();
        var h=Build(signals:signals,hub:hub,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!);Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub));
        var answer=signals.EndSession()!;
        await Until(()=>hub.LetGos==1);
        await Until(()=>time.Waiting(TimeSpan.FromMilliseconds(1500)));
        Assert.False(answer.IsCompleted);
        Assert.False(DetectorOn(file));
        await Elapse(TimeSpan.FromMilliseconds(1500));
        await answer.WaitAsync(RealTimeCap);
        Assert.Equal(1,LineCount("hub hand-back did not finish in time"));
        Assert.True(DetectorOn(file));
        DetectorBeforeAnswer();
        await run!.WaitAsync(RealTimeCap);
    }

    // One stop whichever comes first: one session line, one stopping, one let-go, one detector write.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_session_end_and_a_Stop_together_stop_once(bool endFirst)
    {
        SaveMode("driven");
        var file=DetectorFile();
        var hub=new FakeHub();
        var signals=new FakeSignals();
        var h=Build(signals:signals,hub:hub,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!);Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub));
        Task answer;
        if(endFirst){answer=signals.EndSession()!;Assert.True((await Send(h,new StopRequest())).Ok);}
        else{Assert.True((await Send(h,new StopRequest())).Ok);answer=signals.EndSession()!;}
        await answer.WaitAsync(RealTimeCap);
        await run!.WaitAsync(RealTimeCap);
        Assert.Equal(1,LineCount(SessionEndLine));
        Assert.Equal(1,LineCount("host stopping"));
        Assert.Equal(1,LineCount("host stopped"));
        Assert.Equal(1,hub.LetGos);
        Assert.Equal(1,LineCount("openrgb hub detector: on (at stop)"));
        Assert.True(DetectorOn(file));
    }

    // OpenRGB has just ended by itself and the engine waits to start it again: the session end starts nothing, and hands the hub back.
    [Fact]
    public async Task A_session_end_during_OpenRGBs_restart_delay_starts_nothing()
    {
        SaveMode("driven");
        var file=DetectorFile();
        var hub=new FakeHub();
        var signals=new FakeSignals();
        var h=Build(signals:signals,hub:hub,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!);Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub));
        hub.Drive(time);
        runner.At(0).Exit();
        await Until(()=>h.State.Status==HostStatus.Waiting);
        await signals.EndSession()!.WaitAsync(RealTimeCap);
        await run!.WaitAsync(RealTimeCap);
        await Advance(TimeSpan.FromSeconds(30),TimeSpan.FromSeconds(1));
        Assert.Equal(1,runner.Count);
        Assert.Equal(1,hub.LetGos);
        Assert.Equal("noLighting",LastAllow(hub).Reason);
        Assert.Equal(1,LineCount("openrgb hub detector: on (at stop)"));
    }

    // The hub not held (mode openrgb; or let go around sleep): the session end's stop sends the hub nothing.
    [Theory]
    [InlineData("openrgb")]
    [InlineData("quiet")]
    public async Task A_session_end_with_the_hub_not_held_sends_it_nothing(string how)
    {
        SaveMode(how=="openrgb"?"openrgb":"driven");
        var (core,transport,hubLock,worker)=RealHub();
        try
        {
            var signals=new FakeSignals();var input=new FakeInput();
            var h=Build(signals:signals,input:input,hub:core,detector:new HubDetector());Start(h);
            await Until(()=>h.State.Status==HostStatus.Running);
            if(how=="quiet")
            {
                await AdvanceUntil(()=>core.Snapshot.State=="driving");
                signals.Suspend();
                await Until(()=>core.Snapshot.Reason=="waking"&&!hubLock.Held);   // quiet sends nothing: the hub falls back by itself
            }
            else await AdvanceUntil(()=>Volatile.Read(ref scans)>=3);
            var frames=transport.Writes.Count;var opens=transport.Opens;
            await signals.EndSession()!.WaitAsync(RealTimeCap);
            await run!.WaitAsync(RealTimeCap);
            Assert.Equal(frames,transport.Writes.Count);
            Assert.Equal(opens,transport.Opens);
            if(how=="openrgb") Assert.Equal(0,opens);
            Assert.Equal(1,LineCount("host stopped"));
        }
        finally{await Task.Run(worker.Dispose).WaitAsync(RealTimeCap);}
        Assert.False(hubLock.Held);
        Assert.Equal(hubLock.Enters,hubLock.Exits);
    }

    // Fix wave 5b (D1): the session end stops as a Stop request does. A blocking conflict stopped OpenRGB more than its 4 s floor ago; it clears
    // in the very scan during which the session ends: the window gets Stopping before that scan returns, and the scan starts nothing.
    [Fact]
    public async Task A_session_end_during_a_conflict_check_is_Stopping_and_starts_nothing()
    {
        SaveMode("driven");
        var hub=new FakeHub();
        var signals=new FakeSignals();
        var h=Build(signals:signals,hub:hub,detector:new HubDetector());Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        lock(conflicts)conflicts.Add(DeadLight);
        await AdvanceUntil(()=>h.State.Status==HostStatus.Blocked);
        await Until(()=>runner.At(0).HasExited);
        await RunFor(TimeSpan.FromSeconds(6),DeviceHost.Tick);
        var states=Recorded(h);
        var hold=NewHold();
        Volatile.Write(ref scanHold,hold);
        await AdvanceUntil(()=>hold.Parked);
        lock(conflicts)conflicts.Clear();
        var answer=signals.EndSession()!;
        await Until(()=>Copy(states).Any(s=>s.Status==HostStatus.Stopping));
        Assert.False(run!.IsCompleted);                    // the scan is still parked: Stopping came first
        hold.Release();
        await answer.WaitAsync(RealTimeCap);
        await run.WaitAsync(RealTimeCap);
        Assert.Equal(1,runner.Count);
        Assert.DoesNotContain(Copy(states),s=>s.Status==HostStatus.Starting);
    }

    // Fix wave 5b (D3): a session end while the conflict gate waits for OpenRGB's stop, with an OpenRGB slower to exit than the window's 3 s:
    // the answer comes without waiting for that exit (the hub was let go before the stop), the detector is written, and OpenRGB's stop goes on.
    [Fact]
    public async Task A_session_end_during_the_conflict_stop_does_not_wait_for_OpenRGBs_exit()
    {
        SaveMode("driven");
        var file=DetectorFile();
        var hub=new FakeHub();
        var signals=new FakeSignals();
        var h=Build(signals:signals,hub:hub,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!);Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub));
        runner.At(0).IgnoresKill=true;
        lock(conflicts)conflicts.Add(DeadLight);
        await AdvanceUntil(()=>runner.At(0).Killed);
        await Until(()=>time.Waiting(OpenRgbEngine.ExitWait));   // the engine waits up to 5 s of fake time, which does not move
        var at=time.GetUtcNow();
        await signals.EndSession()!.WaitAsync(RealTimeCap);
        Assert.Equal(at,time.GetUtcNow());
        Assert.True(DetectorOn(file));
        DetectorBeforeAnswer();
        Assert.False(run!.IsCompleted);                    // the final engine stop waits for OpenRGB's exit
        runner.At(0).Exit();
        await run.WaitAsync(RealTimeCap);
        Assert.Equal(1,LineCount("host stopped"));
    }

    // Fix wave 5b (D6): a session end while an OpenRGB call hangs under the host's lock: the call is made to fail at once, so the answer comes
    // without the call's 3 s bound passing (its clock is the test's fake time, which does not move), and the hub is handed back.
    [Fact]
    public async Task A_session_end_during_a_hung_OpenRGB_call_does_not_wait_out_its_bound()
    {
        SaveMode("driven");
        var file=DetectorFile();
        var hub=new FakeHub();
        var signals=new FakeSignals();
        var h=Build(signals:signals,hub:hub,detector:new HubDetector(),configDir:Path.GetDirectoryName(file)!,callClock:time);Start(h);
        await Until(()=>h.State.Status==HostStatus.Running);
        await AdvanceUntil(()=>Allowed(hub));
        session.HangWhen=call=>call=="UpdateLeds";
        await AdvanceUntil(()=>session.Hanging);
        var at=time.GetUtcNow();
        await signals.EndSession()!.WaitAsync(RealTimeCap);
        Assert.Equal(at,time.GetUtcNow());
        Assert.Equal(1,hub.LetGos);
        Assert.Equal("noLighting",LastAllow(hub).Reason);
        Assert.True(DetectorOn(file));
        session.HangWhen=null;
        await run!.WaitAsync(RealTimeCap);
    }
}