using System.Reflection;
using DeadWare.Core;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using Xunit.Sdk;

namespace DeadWare.Devices.Tests;

// Lighting 6: the fakes every later box test stands on. A fake that let an off-list frame or an unlocked write through would let the tests built on
// it pass for the wrong reason, so these pin its checks as well as its replies. Nothing here constructs the HID transport or lists a device.
public sealed class FakeNodeTests
{
    readonly FakeTimeProvider time=new();
    readonly FakeHubLock corsairLock;
    readonly FakeNodeTransport fake;

    public FakeNodeTests(){corsairLock=new(time);fake=new(time,corsairLock);}

    static byte[] Hex(string hex)=>NodeFixtures.Hex(hex);
    static byte[]? Send(INodePort port,NodeFrame frame,int limit=50){port.Write(frame);return port.Read(limit);}
    static byte[] Bytes(params byte[] b){var f=new byte[65];b.CopyTo(f,1);return f;}

    [Fact] public void It_answers_the_firmware_question_with_the_capture()
    {
        Assert.True(corsairLock.Enter(250));
        using(var port=fake.Open()) Assert.Equal(Hex("00 00 0A 04 00 00 00 00 00 00 00 00 00 00 00 00"),Send(port,NodeFrame.Firmware()));
        corsairLock.Exit();
        Assert.Equal(1,fake.Opens);Assert.Equal(1,fake.Closes);
        Assert.Equal([Hex("02")],fake.Commands);
    }

    [Fact] public void A_picture_is_decoded()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        Assert.Equal(new byte[16],Send(port,NodeFrame.Software()));
        Assert.Equal(new byte[16],Send(port,NodeFrame.Plane(NodePlane.Red,Enumerable.Repeat((byte)0x46,48).ToArray())));
        Send(port,NodeFrame.Plane(NodePlane.Green,Enumerable.Repeat((byte)0x82,48).ToArray()));
        Send(port,NodeFrame.Plane(NodePlane.Blue,Enumerable.Repeat((byte)0xB4,48).ToArray()));
        Assert.Empty(fake.Pictures);
        Send(port,NodeFrame.Commit());
        var picture=Assert.Single(fake.Pictures);
        Assert.Equal(Enumerable.Repeat(new Rgb(0x46,0x82,0xB4),48),picture);
        Assert.Equal([3,53,53,53,2],fake.Commands.Select(c=>c.Length).ToArray());
        Assert.Equal([Hex("33 FF")],fake.Commands.Skip(4).ToList());
        port.Dispose();corsairLock.Exit();
    }

    [Fact] public void A_commit_after_a_store_in_the_boxs_own_mode_is_no_picture()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        Send(port,NodeFrame.Software());
        foreach(var p in new[]{NodePlane.Red,NodePlane.Green,NodePlane.Blue}) Send(port,NodeFrame.Plane(p,new byte[48]));
        Send(port,NodeFrame.Hardware());
        Send(port,NodeFrame.Commit());
        Assert.Empty(fake.Pictures);
        corsairLock.Exit();
    }

    [Fact] public void The_commands_have_their_whole_lengths_and_a_store_is_trimmed_to_its_last_non_zero_byte()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        Send(port,NodeFrame.Reset());Send(port,NodeFrame.Begin());Send(port,NodeFrame.Hardware());
        Send(port,NodeFrame.Stored(new FanStore(FanStoreKind.Rainbow)));
        Send(port,NodeFrame.Stored(new FanStore(FanStoreKind.Static,new Rgb(0x46,0x82,0xB4))));
        Assert.Equal([Hex("37 00"),Hex("34 00"),Hex("38 00 01"),Hex("35 00 00 30 00 01 01"),Hex("35 00 00 30 04 01 01 00 00 46 82 B4")],fake.Commands);
        Assert.Equal(2,fake.CountWrites(0x35));
        Assert.Equal(1,fake.CountWrites(0x35,0x00,0x00,0x30,0x04));
        Assert.Equal(1,fake.Stores.Count(s=>s.Bytes[4]==0x04));
        corsairLock.Exit();
    }

    [Fact] public void A_store_is_recorded_with_the_fake_time_it_was_written()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        time.Advance(TimeSpan.FromSeconds(7));
        Send(port,NodeFrame.Stored(new FanStore(FanStoreKind.Rainbow)));
        var store=Assert.Single(fake.Stores);
        Assert.Equal(TimeSpan.FromSeconds(7),store.At);
        corsairLock.Exit();
    }

    [Fact] public void An_off_list_frame_fails_the_test()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        Assert.Throws<FailException>(()=>fake.WriteRaw(port,Bytes(0x37,0x01)));
        Assert.Throws<FailException>(()=>fake.Writes);
    }

    [Theory]
    [InlineData("37 01")]                              // plug byte 01
    [InlineData("36 00")]                              // a command off the list
    [InlineData("38 00 03")]                           // neither mode
    [InlineData("33 00")]                              // not 33 FF
    [InlineData("32 00 01 30 00")]                     // a 32 that is not 00 30 at its start
    [InlineData("32 00 00 31 00")]                     // a count other than 48
    [InlineData("32 00 00 30 03")]                     // a plane above 2
    [InlineData("32 01 00 30 00")]                     // plug 01
    [InlineData("35 00 01 30 00 01 01")]               // a 35 without 00 30
    [InlineData("35 00 00 30 02 01 01")]               // a mode off 00 01 04
    [InlineData("35 00 00 30 00 03 01")]               // a speed above 2
    [InlineData("35 01 00 30 00 01 01")]               // plug 01
    public void Each_kind_of_off_list_frame_fails_the_test(string hex)
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        Assert.Throws<FailException>(()=>fake.WriteRaw(port,Bytes(Hex(hex))));
    }

    [Theory]
    [InlineData(64)][InlineData(66)]
    public void A_frame_that_is_not_65_bytes_fails_the_test(int length)
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        Assert.Throws<FailException>(()=>fake.WriteRaw(port,new byte[length]));
    }

    [Fact] public void A_report_number_other_than_00_fails_the_test()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        var b=Bytes(0x02);b[0]=1;
        Assert.Throws<FailException>(()=>fake.WriteRaw(port,b));
    }

    [Fact] public void A_write_outside_the_lock_fails_the_test()
    {
        using var port=fake.Open();
        Assert.Throws<FailException>(()=>port.Write(NodeFrame.Firmware()));
        Assert.Throws<FailException>(()=>corsairLock.Held);
        Assert.Throws<FailException>(()=>fake.Commands);
    }

    [Fact] public void A_read_outside_the_lock_fails_the_test()
    {
        using var port=fake.Open();
        Assert.Throws<FailException>(()=>port.Read(1));
    }

    [Fact] public void A_write_from_another_thread_than_the_one_that_entered_fails_the_test()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        Exception? thrown=null;
        var t=new Thread(()=>{try{port.Write(NodeFrame.Firmware());}catch(Exception e){thrown=e;}});
        t.Start();t.Join();
        Assert.IsType<FailException>(thrown);
    }

    [Fact] public void Latency_moves_fake_time()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        var t0=time.GetUtcNow();
        fake.Latency=TimeSpan.FromMilliseconds(30);
        Assert.NotNull(Send(port,NodeFrame.Firmware(),50));
        Assert.Equal(TimeSpan.FromMilliseconds(30),time.GetUtcNow()-t0);
        fake.Latency=TimeSpan.FromMilliseconds(60);
        t0=time.GetUtcNow();
        Assert.Null(Send(port,NodeFrame.Firmware(),50));
        Assert.Equal(TimeSpan.FromMilliseconds(50),time.GetUtcNow()-t0);
        Assert.Equal([50,50],fake.Limits);
        corsairLock.Exit();
    }

    [Fact] public void A_withheld_reply_costs_the_whole_limit_and_an_empty_drain_the_smaller_of_latency_and_limit()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        fake.SilentAt=0x32;fake.Latency=TimeSpan.FromMilliseconds(30);
        var t0=time.GetUtcNow();
        Assert.Null(Send(port,NodeFrame.Plane(NodePlane.Red,new byte[48]),50));
        Assert.Equal(TimeSpan.FromMilliseconds(50),time.GetUtcNow()-t0);
        t0=time.GetUtcNow();
        Assert.Null(port.Read(1));                         // a drain that finds nothing
        Assert.Equal(TimeSpan.FromMilliseconds(1),time.GetUtcNow()-t0);
        t0=time.GetUtcNow();
        Assert.Null(port.Read(100));
        Assert.Equal(TimeSpan.FromMilliseconds(30),time.GetUtcNow()-t0);
        fake.Silent=true;t0=time.GetUtcNow();
        Assert.Null(Send(port,NodeFrame.Firmware(),40));
        Assert.Equal(TimeSpan.FromMilliseconds(40),time.GetUtcNow()-t0);
        corsairLock.Exit();
    }

    [Fact] public void A_status_is_carried_in_the_reply()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        fake.Status[0x32]=0x01;
        var reply=Send(port,NodeFrame.Plane(NodePlane.Green,new byte[48]));
        Assert.Equal(0x01,reply![0]);Assert.Equal(new byte[15],reply[1..]);
        Assert.Equal(0x00,Send(port,NodeFrame.Begin())![0]);
        corsairLock.Exit();
    }

    [Fact] public void The_lock_records_its_longest_hold()
    {
        Assert.True(corsairLock.Enter(250));
        time.Advance(TimeSpan.FromMilliseconds(120));
        corsairLock.Exit();
        Assert.True(corsairLock.Enter(250));
        time.Advance(TimeSpan.FromMilliseconds(40));
        time.Advance(TimeSpan.FromMilliseconds(10));
        corsairLock.Exit();
        Assert.Equal(TimeSpan.FromMilliseconds(120),corsairLock.LongestHeld);
        var holds=corsairLock.Holds;
        Assert.Equal(2,holds.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(120),holds[0].Exit-holds[0].Enter);
        Assert.Equal(TimeSpan.FromMilliseconds(50),holds[1].Exit-holds[1].Enter);
        Assert.Equal(TimeSpan.Zero,holds[1].Enter-holds[0].Exit);
    }

    [Fact] public void Gone_throws_on_the_next_write_only_and_a_timeout_on_every_write_while_set()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        fake.Gone=true;
        Assert.Throws<IOException>(()=>port.Write(NodeFrame.Firmware()));
        port.Write(NodeFrame.Firmware());
        fake.ThrowOnWrite=true;
        Assert.Throws<TimeoutException>(()=>port.Write(NodeFrame.Firmware()));
        Assert.Throws<TimeoutException>(()=>port.Write(NodeFrame.Firmware()));
        Assert.Equal(4,fake.Writes.Count);
        corsairLock.Exit();
    }

    [Fact] public void ThrowOnRead_throws_once_and_Stale_reports_come_before_any_reply()
    {
        Assert.True(corsairLock.Enter(250));
        using var port=fake.Open();
        port.Write(NodeFrame.Firmware());
        fake.ThrowOnRead=new IOException("x");
        Assert.Throws<IOException>(()=>port.Read(50));
        fake.Stale=2;
        Assert.Equal(Enumerable.Repeat((byte)0xEE,16),port.Read(1));
        Assert.Equal(Enumerable.Repeat((byte)0xEE,16),port.Read(1));
        Assert.Equal(Hex("00 00 0A 04 00 00 00 00 00 00 00 00 00 00 00 00"),port.Read(50));
        corsairLock.Exit();
    }

    [Fact] public void Open_throws_for_no_box_two_boxes_and_ThrowOnOpen_and_Count_never_opens()
    {
        fake.Boxes=0;Assert.Throws<InvalidOperationException>(()=>fake.Open());
        fake.Boxes=2;Assert.Throws<InvalidOperationException>(()=>fake.Open());
        Assert.Equal(2,fake.Count());
        fake.Boxes=1;fake.ThrowOnOpen=true;Assert.Throws<IOException>(()=>fake.Open());
        Assert.Equal(0,fake.Opens);
    }

    [Fact] public void A_held_read_ends_with_ObjectDisposedException_when_the_port_is_disposed()
    {
        Assert.True(corsairLock.Enter(250));
        var port=fake.Open();
        corsairLock.Exit();
        using var hang=new ManualResetEventSlim();using var entered=new ManualResetEventSlim();
        fake.HangRead=hang;fake.ReadEntered=entered;
        Exception? thrown=null;
        // The read must come from the thread that entered the lock, so the whole exchange runs on a thread that enters it.
        var t=new Thread(()=>
        {
            Assert.True(corsairLock.Enter(250));
            try{port.Read(50);}catch(Exception e){thrown=e;}
            corsairLock.Exit();
        });
        t.Start();
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        port.Dispose();
        Assert.True(t.Join(TimeSpan.FromSeconds(10)));
        Assert.IsType<ObjectDisposedException>(thrown);
        Assert.Equal(1,fake.Closes);
    }

    [Fact] public void The_fake_lock_still_serves_the_hub_fake_through_its_interface()
    {
        ITestLock asInterface=corsairLock;
        var hub=new FakeHubTransport(time,asInterface);
        Assert.True(asInterface.Enter(250));
        using(var port=hub.Open()) port.Write(HubFrame.Firmware());
        asInterface.Exit();
        Assert.False(asInterface.Held);
    }

    [Fact] public void FakeNode_follows_Allow_in_Seen_unless_it_is_held()
    {
        var node=new FakeNode();
        node.Allow(null);node.Allow(null);
        Assert.Equal(2,node.Snapshot.Seen);
        node.HoldSeen=true;node.Allow(null);
        Assert.Equal(2,node.Snapshot.Seen);Assert.Equal(3,node.Allows.Count);
        Assert.Equal(NodeSnapshot.Idle.State,node.Snapshot.State);
    }

    [Fact] public void FakeNode_lets_go_automatically_while_driving()
    {
        var node=new FakeNode();int changed=0;node.Changed+=()=>changed++;
        node.Allow(FanReasons.ICue);
        Assert.Equal(FanStates.Off,node.Snapshot.State);Assert.Equal(0,changed);   // not driving: nothing to let go
        node.Drive();
        Assert.Equal(FanStates.Driving,node.Snapshot.State);Assert.Equal(1,changed);
        node.Allow(FanReasons.ICue,"detail");
        Assert.Equal(FanStates.LetGo,node.Snapshot.State);Assert.Equal(FanReasons.ICue,node.Snapshot.Reason);
        Assert.Equal("none",node.Snapshot.Sent);Assert.Equal(FanHolds.Chosen,node.Snapshot.Holds);Assert.Equal(2,changed);   // final review D10: as the worker
        node.Drive();node.Allow(FanReasons.NoLighting);
        Assert.Equal("full",node.Snapshot.Sent);                              // outside the minute a lighting stop hands back in full
        node.Drive();
        var task=node.LetGoAsync(TimeSpan.FromMilliseconds(1500));
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(FanReasons.NoLighting,node.Snapshot.Reason);Assert.Equal([TimeSpan.FromMilliseconds(1500)],node.LetGos);
        node.AutoLetGo=false;node.Drive();node.Allow(FanReasons.ICue);
        Assert.Equal(FanStates.Driving,node.Snapshot.State);
        var hold=new TaskCompletionSource();node.HoldLetGo=hold;
        Assert.False(node.LetGoAsync(TimeSpan.Zero).IsCompleted);
        Assert.Equal(1,node.Count());node.Boxes=0;Assert.Equal(0,node.Count());
        node.PortOpen=true;Assert.True(node.Snapshot.PortOpen);
    }

    // Amendment 15, the port's side: a frame from the builder type is the only thing the transport's port can send. By reflection only: nothing here
    // constructs the HID transport or lists a device.
    [Fact] public void The_port_can_send_nothing_but_a_frame()
    {
        const BindingFlags every=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly;
        static string Sig(MethodInfo m)=>m.Name+"("+string.Join(",",m.GetParameters().Select(p=>p.ParameterType.Name))+")";
        Assert.Equal(new[]{"Read(Int32)","Write(NodeFrame)"},typeof(INodePort).GetMethods(every).Select(Sig).Order().ToArray());
        Assert.Equal(new[]{typeof(IDisposable)},typeof(INodePort).GetInterfaces());
        Assert.Empty(typeof(INodePort).GetProperties(every));Assert.Empty(typeof(INodePort).GetEvents(every));
        Assert.Equal(new[]{"Count()","Open()"},typeof(INodeTransport).GetMethods(every).Select(Sig).Order().ToArray());
        // The HID port: exactly the interface's three, and no other nested type in the transport.
        var nested=typeof(HidNodeTransport).GetNestedTypes(every).Where(n=>!n.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute))).ToArray();
        var port=Assert.Single(nested);
        Assert.Equal("Port",port.Name);
        Assert.Equal(new[]{"Dispose()","Read(Int32)","Write(NodeFrame)"},port.GetMethods(every).Where(m=>!m.IsPrivate).Select(Sig).Order().ToArray());
        Assert.Equal(new[]{"Count()","Open()"},typeof(HidNodeTransport).GetMethods(every).Where(m=>!m.IsPrivate).Select(Sig).Order().ToArray());
    }
}
