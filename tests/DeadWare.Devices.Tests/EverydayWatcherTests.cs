using System.Diagnostics;
using System.Runtime.InteropServices;
using DeadWare.Devices;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 4: the everyday watcher with its real hidden window. No global shortcut is ever registered here: only SetShortcut(null,...),
// which clears, so these are safe on any PC.
public sealed class EverydayWatcherTests
{
    [Fact]
    public void It_starts_and_stops_without_a_problem()
    {
        var w=new EverydayWatcher(new HostLog(null));
        Assert.Null(w.Problem);
        var sw=Stopwatch.StartNew();
        w.Dispose();
        Assert.True(sw.Elapsed<TimeSpan.FromSeconds(5),$"Dispose took {sw.Elapsed}");
    }

    [Fact]
    public void Clearing_the_shortcut_answers_true()
    {
        using var w=new EverydayWatcher(new HostLog(null));
        Assert.True(w.SetShortcut(null,TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void After_dispose_it_answers_null()
    {
        var w=new EverydayWatcher(new HostLog(null));
        w.Dispose();
        Assert.Null(w.SetShortcut(null,TimeSpan.FromSeconds(1)));
    }

    // Fix round 1, I1: a request that got no answer in time is withdrawn, so the thread never applies it later. The request is a clear
    // (null), so nothing ever reaches a real global-key registration; whether the thread took it is read from the test seam.
    [Fact]
    public void A_request_that_timed_out_is_never_applied_later()
    {
        using var w=new EverydayWatcher(new HostLog(null));
        using var gate=new ManualResetEventSlim();
        using var handled=new ManualResetEventSlim();
        var took=new List<bool>();
        var first=true;
        w.BeforeTake=()=>{if(first){first=false;gate.Wait(TimeSpan.FromSeconds(5));}};
        w.AfterTake=t=>{lock(took)took.Add(t);handled.Set();};
        Assert.Null(w.SetShortcut(null,TimeSpan.FromMilliseconds(100)));
        gate.Set();
        Assert.True(handled.Wait(TimeSpan.FromSeconds(5)));
        lock(took) Assert.Equal([false],took);
        Assert.True(w.SetShortcut(null,TimeSpan.FromSeconds(1)));
    }

    // Fix round 1, I1: a request the thread took just after the caller's wait ran out answers its real result, not null.
    [Fact]
    public void A_request_taken_late_answers_its_real_result()
    {
        using var w=new EverydayWatcher(new HostLog(null));
        w.AfterTake=t=>{if(t) Thread.Sleep(300);};             // fix wave 1, T-M10: well inside the caller's 100 ms plus the 1 s late wait
        Assert.True(w.SetShortcut(null,TimeSpan.FromMilliseconds(100)));
    }

    // Fix round 1, M3, ruling P15: wParam 4 suspend, 7 resume from suspend, 0x12 automatic resume.
    [Theory]
    [InlineData(false,4,true,true)]       // suspend raised
    [InlineData(true,4,false,true)]       // a second suspend is not
    [InlineData(false,7,false,false)]     // resume from suspend with no suspend since the last wake: ignored
    [InlineData(true,7,true,false)]       // resume from suspend after a suspend: raised
    [InlineData(false,0x12,true,false)]   // automatic resume: always raised
    [InlineData(true,0x12,true,false)]
    [InlineData(true,10,false,true)]      // anything else changes nothing
    [InlineData(false,10,false,false)]
    public void Power_follows_the_sleep_rule(bool suspended,int e,bool raise,bool after)
        =>Assert.Equal((raise,after),EverydayWatcher.Power(suspended,e));

    [Fact]
    public void Suspend_twice_then_both_resumes_raise_once_each()
    {
        var s=false;var raised=new List<int>();
        foreach(var e in new[]{4,4,0x12,7})
        {
            var (r,now)=EverydayWatcher.Power(s,e);s=now;
            if(r) raised.Add(e);
        }
        Assert.Equal([4,0x12],raised);
    }

    // Fix wave 5 (F5): 0x11 the query (answered 1, allowed), 0x16 the end (answered 0): wParam non-zero, the session ends; zero, the shut-down
    // was cancelled.
    [Theory]
    [InlineData(false,0x11,1,1,false,false)]   // the query: allowed, nothing raised
    [InlineData(true,0x11,1,1,false,true)]
    [InlineData(false,0x16,1,0,true,true)]     // the end: raised
    [InlineData(false,0x16,0,0,false,false)]   // cancelled: nothing
    [InlineData(true,0x16,1,0,false,true)]     // a second end: not raised again
    [InlineData(true,0x16,0,0,false,true)]
    public void The_session_end_follows_its_rule(bool ended,int message,int wParam,int answer,bool raise,bool after)
        =>Assert.Equal(((nint)answer,raise,after),EverydayWatcher.SessionEnd(ended,(uint)message,wParam));

    [Fact]
    public void The_session_end_is_raised_once_per_run()
    {
        var ended=false;var raised=0;
        foreach(var (m,w) in new (uint,nint)[]{(0x11,1),(0x16,0),(0x11,1),(0x16,1),(0x11,1),(0x16,1)})
        {
            var (_,r,now)=EverydayWatcher.SessionEnd(ended,m,w);ended=now;
            if(r) raised++;
        }
        Assert.Equal(1,raised);
    }

    // The window's thread waits for the hand-back at most SessionEndWait of real time; here through the seam with a short limit.
    [Fact]
    public void The_wait_for_the_hand_back_ends_at_its_limit()
    {
        Assert.Equal(TimeSpan.FromSeconds(3),EverydayWatcher.SessionEndWait);
        var never=new TaskCompletionSource();
        var raised=0;
        var sw=Stopwatch.StartNew();
        Assert.False(EverydayWatcher.WaitAnswer(()=>{raised++;return never.Task;},TimeSpan.FromMilliseconds(200)));
        Assert.Equal(1,raised);
        Assert.InRange(sw.ElapsedMilliseconds,180,2000);
    }

    // Fix wave 5b (D2): the two messages sent to this test's own watcher's hidden window, through its window procedure. Only a message to that
    // window: it ends nothing. The query is answered 1 and raises nothing; a cancelled end raises nothing; the end raises once and the window's
    // thread does not answer until the host's task completes; a second end raises nothing. What only the hardware test can show: that Windows
    // sends these to the helper's window at a real sign-out, restart or shut-down, and that it waits for the answer before ending the helper.
    [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern nint SendMessage(nint window,uint message,nint wParam,nint lParam);
    [Fact]
    public async Task The_window_answers_the_session_end_once_and_waits_for_the_host()
    {
        using var w=new EverydayWatcher(new HostLog(null));
        Assert.NotEqual(0,(nint)w.Window);
        var raised=0;
        var answer=new TaskCompletionSource();
        w.SessionEnding+=()=>{Interlocked.Increment(ref raised);return answer.Task;};
        Task<nint> Send(uint message,nint wParam)=>Task.Run(()=>SendMessage(w.Window,message,wParam,0));
        Assert.Equal(1,await Send(0x11,1).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0,await Send(0x16,0).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0,Volatile.Read(ref raised));
        var end=Send(0x16,1);
        await Task.Delay(300);
        Assert.Equal(1,Volatile.Read(ref raised));
        Assert.False(end.IsCompleted);                    // the window's thread waits for the host's answer
        answer.SetResult();
        Assert.Equal(0,await end.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0,await Send(0x16,1).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1,await Send(0x11,1).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1,Volatile.Read(ref raised));
    }

    [Fact]
    public void The_wait_ends_at_the_answer_and_without_a_listener()
    {
        var sw=Stopwatch.StartNew();
        Assert.True(EverydayWatcher.WaitAnswer(()=>Task.CompletedTask,TimeSpan.FromSeconds(10)));
        var later=new TaskCompletionSource();
        _=Task.Run(async()=>{await Task.Delay(100);later.SetResult();});
        Assert.True(EverydayWatcher.WaitAnswer(()=>later.Task,TimeSpan.FromSeconds(10)));
        Assert.True(EverydayWatcher.WaitAnswer(null,TimeSpan.FromSeconds(10)));
        Assert.True(sw.Elapsed<TimeSpan.FromSeconds(5),$"took {sw.Elapsed}");
    }
}

// Fix wave 1, D7: the real clock against live Windows state, so only bounds a broken body would break: idle time no longer than the time
// since boot (operands swapped, the unsigned difference wraps to about 49 days), and the pointer on the virtual screen.
public sealed class InputClockTests
{
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    const int VirtualLeft=76,VirtualTop=77,VirtualWidth=78,VirtualHeight=79;

    [Fact]
    public void Idle_time_is_within_the_uptime_and_the_pointer_is_on_the_virtual_screen()
    {
        var c=new InputClock();
        Assert.InRange(c.IdleMs(),0,Environment.TickCount64+1000);
        var (x,y)=c.Pointer();
        int left=GetSystemMetrics(VirtualLeft),top=GetSystemMetrics(VirtualTop),width=GetSystemMetrics(VirtualWidth),height=GetSystemMetrics(VirtualHeight);
        if(width<=0||height<=0) return;                          // no desktop to point at (a service session): nothing to compare
        Assert.InRange(x,left,left+width);
        Assert.InRange(y,top,top+height);
    }
}
