using DeadWare.Core;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 6: a Lighting Node Pro. It answers each written frame: the firmware question with the capture, the stream frames (38 00 02, the planes,
// the 33 FF of a stream) with Zero and the hand-back frames (37 00, 34 00, 38 00 01, 35 and the 33 FF after them) with AssumedZero; Status[command]
// replaces the first byte of a reply. It guards every test that uses it (Assert.Fail, kept by the lock as for the hub):
//   - a Write or a Read unless the calling thread holds the lock (drain reads included), through the lock's own checks;
//   - a frame unless it is 65 bytes, starts 00, has one of the commands 02 32 33 34 35 37 38, names plug 00 where it has a plug byte, is a 32 with
//     00 30 and a plane up to 2, a 35 with 00 30, a mode 00, 01 or 04 and a speed up to 2, a 38 00 01 or 38 00 02, a 33 FF, and has zeros after its
//     command where the command is a fixed one.
// WriteRaw is the one way past NodeFrame, here only to prove the guard.
// A reply later than the read's limit is gone with that read (the fake's choice: the brief gives no stray late replies; Stale is the way to model them).
sealed class FakeNodeTransport:INodeTransport
{
    static readonly byte[] StaleReport=Enumerable.Repeat((byte)0xEE,16).ToArray();

    readonly FakeTimeProvider time;
    readonly ITestLock corsairLock;
    readonly long start;
    readonly object sync=new();
    readonly List<byte[]> writes=new();
    readonly List<int> limits=new();
    readonly List<Rgb[]> pictures=new();
    readonly List<(TimeSpan At,byte[] Bytes)> stores=new();
    readonly byte[]?[] planes=new byte[]?[3];
    int opens,closes,stale;
    bool software,gone;
    TimeSpan latency;
    Exception? throwOnRead;
    byte? silentAt;

    public FakeNodeTransport(FakeTimeProvider time,ITestLock corsairLock)
    {
        this.time=time;this.corsairLock=corsairLock;start=time.GetTimestamp();
    }

    // How many boxes Windows lists; Open opens only when it is 1.
    public volatile int Boxes=1;
    // The status byte (the reply's first) a command's reply carries; a command not in the map: the fixture's own.
    public readonly Dictionary<byte,byte> Status=new();
    // Silent: writes are recorded and no reply ever comes. ThrowOnWrite: each write is recorded, then throws TimeoutException. ThrowOnOpen: Open throws IOException.
    public volatile bool Silent,ThrowOnWrite,ThrowOnOpen;
    // A command byte whose reply never comes.
    public byte? SilentAt{get{lock(sync)return silentAt;}set{lock(sync)silentAt=value;}}
    // True: the next write is recorded, then throws IOException, once.
    public bool Gone{get{lock(sync)return gone;}set{lock(sync)gone=value;}}
    // The exception the next read throws (that read only).
    public Exception? ThrowOnRead{get{lock(sync)return throwOnRead;}set{lock(sync)throwOnRead=value;}}
    // While HangRead is set to an unset event, each read waits for it, setting ReadEntered first; a waiting read ends with ObjectDisposedException
    // when its port is disposed. A test that hangs a read must set the event or dispose the port in its cleanup.
    public volatile ManualResetEventSlim? HangRead,ReadEntered;
    // Reports another program left in the queue, handed out by the coming reads before any reply, drain reads included.
    public int Stale{get{lock(sync)return stale;}set{lock(sync)stale=value;}}
    // Fake time a reply takes: a read that returns a reply advances it; a reply later than the limit is null after the limit; a read whose reply is
    // withheld advances its limit; a drain read that finds nothing waiting advances the smaller of this and its limit.
    public TimeSpan Latency{get{lock(sync)return latency;}set{lock(sync)latency=value;}}

    public int Opens{get{corsairLock.Check();lock(sync)return opens;}}
    public int Closes{get{corsairLock.Check();lock(sync)return closes;}}
    // Each frame's 65 bytes.
    public List<byte[]> Writes{get{corsairLock.Check();lock(sync)return writes.Select(w=>w.ToArray()).ToList();}}
    // Each frame's bytes from offset 1 at their whole command length (see Command).
    public List<byte[]> Commands{get{corsairLock.Check();lock(sync)return writes.Select(Command).ToList();}}
    // Each read's limit in milliseconds.
    public List<int> Limits{get{corsairLock.Check();lock(sync)return limits.ToList();}}
    // Each committed picture: the last red, green and blue plane before a 33 FF that came while the box was in software mode (after 38 00 02).
    public List<Rgb[]> Pictures{get{corsairLock.Check();lock(sync)return pictures.Select(p=>p.ToArray()).ToList();}}
    // Each 35 frame as Commands has it, with the fake time since the fake was made at which it was written.
    public List<(TimeSpan At,byte[] Bytes)> Stores{get{corsairLock.Check();lock(sync)return stores.Select(s=>(s.At,s.Bytes.ToArray())).ToList();}}
    // Frames whose bytes from offset 1 start with prefix.
    public int CountWrites(params byte[] prefix){corsairLock.Check();lock(sync)return writes.Count(w=>w.AsSpan(1).StartsWith(prefix));}

    public int Count()=>Boxes;

    public INodePort Open()
    {
        if(ThrowOnOpen) throw new IOException("the box could not be opened");
        int boxes=Boxes;
        if(boxes!=1) throw new InvalidOperationException(boxes==0?"no Lighting Node Pro is connected":"more than one Lighting Node Pro is listed");
        var port=new Port(this);
        lock(sync) opens++;
        return port;
    }

    // The frame's bytes from offset 1: 02 1 byte, 33 FF, 34 00 and 37 00 2, 38 00 0x 3, a plane 53; a 35 trimmed at its last non-zero byte, never below 7.
    static byte[] Command(byte[] frame)
    {
        int length=frame[1] switch{0x02=>1,0x33 or 0x34 or 0x37=>2,0x38=>3,0x32=>53,_=>0};
        if(length==0)
        {
            int end=frame.Length;
            while(end>8&&frame[end-1]==0) end--;
            length=end-1;
        }
        return frame[1..(1+length)];
    }

    // The test-only way past NodeFrame: the bytes go to the box as they are, through every check a frame meets.
    public void WriteRaw(INodePort port,byte[] bytes)=>((Port)port).WriteBytes(bytes);

    static string? Off(byte[] b)
    {
        if(b.Length!=65) return $"a node frame of {b.Length} bytes, not 65";
        if(b[0]!=0) return "a node frame whose report number is not 00: "+Convert.ToHexString(b,0,1);
        var rest=b.AsSpan(3);
        switch(b[1])
        {
            case 0x02:return b.AsSpan(2).ContainsAnyExcept((byte)0)?"a node 02 frame with more than the command":null;
            case 0x33:return b[2]!=0xFF||rest.ContainsAnyExcept((byte)0)?"a node 33 frame that is not 33 FF":null;
            case 0x34:case 0x37:
                return b[2]!=0?"a node frame with a plug byte other than 00: "+Convert.ToHexString(b,1,2):rest.ContainsAnyExcept((byte)0)?"a node "+Convert.ToHexString(b,1,1)+" frame with more than the command":null;
            case 0x38:
                return b[2]!=0?"a node frame with a plug byte other than 00: "+Convert.ToHexString(b,1,2)
                    :b[3]is not(1 or 2)?"a node 38 frame that is neither 38 00 01 nor 38 00 02":b.AsSpan(4).ContainsAnyExcept((byte)0)?"a node 38 frame with more than the command":null;
            case 0x32:
                return b[2]!=0?"a node frame with a plug byte other than 00: "+Convert.ToHexString(b,1,2)
                    :b[3]!=0||b[4]!=0x30?"a node 32 frame without 00 30":b[5]>2?"a node 32 frame with a plane above 2":b.AsSpan(54).ContainsAnyExcept((byte)0)?"a node 32 frame with more than its 48 values":null;
            case 0x35:
                return b[2]!=0?"a node frame with a plug byte other than 00: "+Convert.ToHexString(b,1,2)
                    :b[3]!=0||b[4]!=0x30?"a node 35 frame without 00 30":b[5]is not(0 or 1 or 4)?"a node 35 frame with mode "+b[5].ToString("X2"):b[6]>2?"a node 35 frame with speed above 2":null;
            default:return "a node frame off the list: "+Convert.ToHexString(b,1,1);
        }
    }

    void Receive(Port port,byte[] frame)
    {
        var why=corsairLock.NotHeldHere("a box write",out _)??Off(frame);
        if(why is not null) corsairLock.Fail(why);
        ObjectDisposedException.ThrowIf(port.IsDisposed,port);
        bool goneNow;
        lock(sync)
        {
            writes.Add(frame);
            goneNow=gone;gone=false;
            Apply(frame);
        }
        if(goneNow) throw new IOException("the box was removed");
        if(ThrowOnWrite) throw new TimeoutException("the box did not take the write");
        lock(sync)
        {
            byte cmd=frame[1];
            if(Silent||silentAt==cmd){port.Replies.Enqueue(null);return;}
            byte[] reply=cmd switch
            {
                0x02=>NodeFixtures.Firmware(),
                0x38 when frame[3]==2=>NodeFixtures.Zero(),
                0x32=>NodeFixtures.Zero(),
                0x33 when software=>NodeFixtures.Zero(),
                _=>NodeFixtures.AssumedZero(),
            };
            if(Status.TryGetValue(cmd,out var status)) reply[0]=status;
            port.Replies.Enqueue(reply);
        }
    }

    // Under sync: what the frame does to the box's own state.
    void Apply(byte[] f)
    {
        switch(f[1])
        {
            case 0x38:software=f[3]==2;break;
            case 0x32:planes[f[5]]=f[6..54];break;
            case 0x35:stores.Add((time.GetElapsedTime(start),Command(f)));break;
            case 0x33:
                if(software&&planes[0] is {} r&&planes[1] is {} g&&planes[2] is {} b)
                    pictures.Add(Enumerable.Range(0,NodeFrame.Lights).Select(i=>new Rgb(r[i],g[i],b[i])).ToArray());
                break;
        }
    }

    sealed class Port(FakeNodeTransport t):INodePort
    {
        readonly CancellationTokenSource gone=new();
        int disposed;
        // null: a reply that is withheld.
        public readonly Queue<byte[]?> Replies=new();
        public bool IsDisposed=>Volatile.Read(ref disposed)!=0;

        public void Write(NodeFrame frame)=>WriteBytes(frame.Bytes.ToArray());
        public void WriteBytes(byte[] bytes)=>t.Receive(this,bytes);

        public byte[]? Read(int limitMs)
        {
            if(t.corsairLock.NotHeldHere("a box read",out _) is {} why) t.corsairLock.Fail(why);
            ObjectDisposedException.ThrowIf(IsDisposed,this);
            lock(t.sync) t.limits.Add(limitMs);
            var hang=t.HangRead;
            if(hang is not null&&!hang.IsSet)
            {
                t.ReadEntered?.Set();
                try{hang.Wait(gone.Token);}
                catch(OperationCanceledException){throw new ObjectDisposedException(nameof(Port),"the port was closed while a read waited");}
            }
            Exception? thrown;
            lock(t.sync){thrown=t.throwOnRead;t.throwOnRead=null;}
            if(thrown is not null) throw thrown;
            TimeSpan advance;byte[]? result;
            lock(t.sync)
            {
                var limit=TimeSpan.FromMilliseconds(limitMs);
                if(t.stale>0){t.stale--;return StaleReport.ToArray();}
                if(Replies.Count==0){advance=t.latency<limit?t.latency:limit;result=null;}
                else
                {
                    var reply=Replies.Dequeue();
                    if(reply is null){advance=limit;result=null;}
                    else if(t.latency>limit){advance=limit;result=null;}
                    else{advance=t.latency;result=reply;}
                }
            }
            if(advance>TimeSpan.Zero) t.time.Advance(advance);
            return result;
        }

        public void Dispose()
        {
            if(Interlocked.Exchange(ref disposed,1)!=0) return;
            lock(t.sync) t.closes++;
            gone.Cancel();
        }
    }
}

// Lighting 6: the front fans' worker as the host and the device service see it. It records each call; Snapshot is settable and Raise() raises
// Changed. Seen follows every Allow at once unless HoldSeen is true (ruling P10). HoldLetGo, when set, is the task LetGoAsync returns. AutoLetGo (on
// by default): an Allow with a reason, or a LetGoAsync, while the snapshot is driving makes it letGo with that reason (noLighting for a LetGoAsync),
// Holds chosen and Sent as the real worker's table gives it outside the minute (full for a LetGoAsync, none for another program), and raises. Drive sets a driving snapshot with a clock at 0 and raises.
sealed class FakeNode:INode
{
    readonly object sync=new();
    readonly List<FanScene> posts=new();
    readonly List<(string? Reason,string? Detail)> allows=new();
    readonly List<TimeSpan> letGos=new();
    int quiets,resumes,rechecks,takeOvers,plays,seen,boxes=1,counts;
    bool portOpen;
    volatile NodeSnapshot snapshot=NodeSnapshot.Idle;
    public volatile TaskCompletionSource? HoldLetGo;
    public volatile bool AutoLetGo=true,HoldSeen;

    public NodeSnapshot Snapshot{get=>snapshot;set=>snapshot=value;}
    public event Action? Changed;
    public void Raise()=>Changed?.Invoke();

    public List<FanScene> Posts{get{lock(sync)return posts.ToList();}}
    public List<(string? Reason,string? Detail)> Allows{get{lock(sync)return allows.ToList();}}
    public List<TimeSpan> LetGos{get{lock(sync)return letGos.ToList();}}
    public int Quiets{get{lock(sync)return quiets;}}
    public int Resumes{get{lock(sync)return resumes;}}
    public int Rechecks{get{lock(sync)return rechecks;}}
    public int TakeOvers{get{lock(sync)return takeOvers;}}
    public int Plays{get{lock(sync)return plays;}}
    // How many times Count() was called.
    public int Counts{get{lock(sync)return counts;}}
    // What Count() returns.
    public int Boxes{get{lock(sync)return boxes;}set{lock(sync)boxes=value;}}
    // Whether the snapshot says the core has the box open; settable.
    public bool PortOpen{get{lock(sync)return portOpen;}set{lock(sync){portOpen=value;snapshot=snapshot with{PortOpen=value};}}}

    public void Post(FanScene scene){lock(sync)posts.Add(scene);}
    public void Allow(string? forbidden,string? detail=null)
    {
        bool raise=false;
        lock(sync)
        {
            allows.Add((forbidden,detail));
            if(!HoldSeen){seen++;snapshot=snapshot with{Seen=seen};}
            // Final review D10: Sent as the real worker's table gives it outside the minute (NodeCore.LetGoFor): another program, a wake, the start
            // and sleep send nothing; every other reason the full hand-back.
            if(AutoLetGo&&forbidden is not null&&snapshot.State==FanStates.Driving)
            {
                var sent=NodeCore.LetGoFor(forbidden,insideMinute:false)==NodeLetGo.Full?FanSent.Full:FanSent.None;
                snapshot=snapshot with{State=FanStates.LetGo,Reason=forbidden,Detail=detail,Sent=sent,Holds=FanHolds.Chosen};raise=true;
            }
        }
        if(raise) Raise();
    }
    public void Quiet(){lock(sync)quiets++;}
    public void Resume(){lock(sync)resumes++;}
    public void Recheck(){lock(sync)rechecks++;}
    public void TakeOver(){lock(sync)takeOvers++;}
    public void Play(){lock(sync)plays++;}
    public int Count(){lock(sync){counts++;return boxes;}}
    public Task LetGoAsync(TimeSpan left)
    {
        bool raise=false;
        lock(sync)
        {
            letGos.Add(left);
            if(AutoLetGo&&snapshot.State==FanStates.Driving){snapshot=snapshot with{State=FanStates.LetGo,Reason=FanReasons.NoLighting,Sent="full",Holds=FanHolds.Chosen};raise=true;}
        }
        if(raise) Raise();
        return HoldLetGo?.Task??Task.CompletedTask;
    }

    public void Drive()
    {
        lock(sync) snapshot=snapshot with{State=FanStates.Driving,Reason=null,Detail=null,Clock=new FanClock(0,0,1,0)};
        Raise();
    }
}
