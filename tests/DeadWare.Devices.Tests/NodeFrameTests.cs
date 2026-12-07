using System.Reflection;
using System.Runtime.InteropServices;
using DeadWare.Core;
using Xunit;

namespace DeadWare.Devices.Tests;

// Lighting 6: every frame the Lighting Node Pro can be sent. What is not on this list cannot be built.
public sealed class NodeFrameTests
{
    static byte[] Hex(string hex)=>NodeFixtures.Hex(hex);
    static void StartsWith(string hex,NodeFrame frame)
    {
        var expected=Hex(hex);
        Assert.Equal(65,frame.Bytes.Length);
        Assert.Equal(expected,frame.Bytes.Span[..expected.Length].ToArray());
        Assert.All(frame.Bytes.Span[expected.Length..].ToArray(),b=>Assert.Equal(0,b));
    }
    static byte[] Values(byte v)=>Enumerable.Repeat(v,48).ToArray();

    [Fact] public void Firmware_is_02(){var f=NodeFrame.Firmware();StartsWith("00 02",f);Assert.Equal(0x02,f.Command);Assert.Equal("firmware",f.Name);}
    [Fact] public void Software_is_38_00_02(){var f=NodeFrame.Software();StartsWith("00 38 00 02",f);Assert.Equal(0x38,f.Command);Assert.Equal("software",f.Name);}
    [Fact] public void Commit_is_33_FF(){var f=NodeFrame.Commit();StartsWith("00 33 FF",f);Assert.Equal(0x33,f.Command);Assert.Equal("commit",f.Name);}
    [Fact] public void Reset_is_37_00(){var f=NodeFrame.Reset();StartsWith("00 37 00",f);Assert.Equal(0x37,f.Command);Assert.Equal("reset",f.Name);}
    [Fact] public void Begin_is_34_00(){var f=NodeFrame.Begin();StartsWith("00 34 00",f);Assert.Equal(0x34,f.Command);Assert.Equal("begin",f.Name);}
    [Fact] public void Hardware_is_38_00_01(){var f=NodeFrame.Hardware();StartsWith("00 38 00 01",f);Assert.Equal(0x38,f.Command);Assert.Equal("hardware",f.Name);}

    [Fact] public void A_plane_carries_48_values()
    {
        var f=NodeFrame.Plane(NodePlane.Green,Values(0x82));
        Assert.Equal(65,f.Bytes.Length);
        Assert.Equal(Hex("00 32 00 00 30 01"),f.Bytes.Span[..6].ToArray());
        Assert.All(f.Bytes.Span[6..54].ToArray(),b=>Assert.Equal(0x82,b));
        Assert.Equal(11,f.Bytes.Span[54..].Length);
        Assert.All(f.Bytes.Span[54..].ToArray(),b=>Assert.Equal(0,b));
        Assert.Equal(0x32,f.Command);Assert.Equal("plane green",f.Name);
    }
    [Fact] public void Planes_name_and_number_themselves()
    {
        StartsWith("00 32 00 00 30 00",NodeFrame.Plane(NodePlane.Red,Values(0)));
        StartsWith("00 32 00 00 30 02",NodeFrame.Plane(NodePlane.Blue,Values(0)));
        Assert.Equal("plane red",NodeFrame.Plane(NodePlane.Red,Values(0)).Name);
        Assert.Equal("plane blue",NodeFrame.Plane(NodePlane.Blue,Values(0)).Name);
    }
    [Fact] public void A_plane_keeps_each_value_in_its_place()
    {
        var v=Enumerable.Range(1,48).Select(i=>(byte)i).ToArray();
        Assert.Equal(v,NodeFrame.Plane(NodePlane.Red,v).Bytes.Span[6..54].ToArray());
    }

    [Theory,InlineData(47),InlineData(49),InlineData(0)]
    public void A_plane_needs_exactly_48_values(int n)=>Assert.Throws<ArgumentException>(()=>NodeFrame.Plane(NodePlane.Red,new byte[n]));
    [Fact] public void A_plane_above_blue_throws()=>Assert.Throws<ArgumentOutOfRangeException>(()=>NodeFrame.Plane((NodePlane)3,Values(0)));

    [Fact] public void Stored_color_shift()
    {
        var f=NodeFrame.Stored(new FanStore(FanStoreKind.ColorShift,new Rgb(0x46,0x82,0xB4),new Rgb(0xFF,0x8A,0x3D)));
        StartsWith("00 35 00 00 30 01 02 01 00 00 46 82 B4 FF 8A 3D 00 00 00",f);
        Assert.Equal(0x35,f.Command);Assert.Equal("stored",f.Name);
    }
    [Fact] public void Stored_rainbow()=>StartsWith("00 35 00 00 30 00 01 01 00 00",NodeFrame.Stored(new FanStore(FanStoreKind.Rainbow)));
    [Fact] public void Stored_rainbow_ignores_colours()=>StartsWith("00 35 00 00 30 00 01 01 00 00",NodeFrame.Stored(new FanStore(FanStoreKind.Rainbow,new Rgb(1,2,3),new Rgb(4,5,6))));
    [Fact] public void Stored_black()=>StartsWith("00 35 00 00 30 04 01 01 00 00 00 00 00",NodeFrame.Stored(FanStore.Black));
    [Fact] public void Stored_static()=>StartsWith("00 35 00 00 30 04 01 01 00 00 46 82 B4",NodeFrame.Stored(new FanStore(FanStoreKind.Static,new Rgb(0x46,0x82,0xB4),new Rgb(9,9,9))));
    [Fact] public void A_store_kind_off_the_list_throws()=>Assert.Throws<ArgumentOutOfRangeException>(()=>NodeFrame.Stored(new FanStore((FanStoreKind)3)));

    [Fact] public void Byte_eight_of_a_stored_group_is_00()=>Assert.Equal(0x00,NodeFrame.StoredByte8);

    [Fact] public void The_bytes_cannot_be_changed()
    {
        var f=NodeFrame.Reset();
        Assert.True(MemoryMarshal.TryGetArray(f.Bytes,out var seg));
        seg.Array![1]=0xFF;seg.Array[2]=0xAA;
        Assert.Equal(0x37,f.Bytes.Span[1]);
        Assert.Equal(0x00,f.Bytes.Span[2]);
        Assert.Equal(0x37,f.Command);
        StartsWith("00 37 00",f);
        var p=NodeFrame.Plane(NodePlane.Red,Values(5));
        var again=p.Bytes.ToArray();again[10]=0x99;
        Assert.Equal(5,p.Bytes.Span[10]);
    }

    [Fact] public void The_type_can_build_nothing_off_the_list()
    {
        var t=typeof(NodeFrame);
        const BindingFlags every=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance|BindingFlags.DeclaredOnly;
        Assert.All(t.GetConstructors(every),c=>Assert.True(c.IsPrivate,"constructor "+c));
        var open=t.GetMethods(every).Where(m=>!m.IsPrivate&&!m.IsSpecialName).ToArray();
        Assert.All(open,m=>Assert.True(m.IsStatic&&m.IsPublic,"not a public static: "+m));
        var expected=new Dictionary<string,Type[]>
        {
            ["Firmware"]=[],["Software"]=[],["Commit"]=[],["Reset"]=[],["Begin"]=[],["Hardware"]=[],
            ["Plane"]=[typeof(NodePlane),typeof(ReadOnlySpan<byte>)],["Stored"]=[typeof(FanStore)],
        };
        Assert.Equal(expected.Keys.Order().ToArray(),open.Select(m=>m.Name).Order().ToArray());
        foreach(var m in open)
        {
            var ps=m.GetParameters();
            Assert.Equal(expected[m.Name],ps.Select(p=>p.ParameterType).ToArray());
            Assert.DoesNotContain(ps,p=>p.IsOptional||p.HasDefaultValue);
            Assert.Equal(typeof(NodeFrame),m.ReturnType);
        }
        Assert.Equal(new[]{"get_Bytes","get_Command","get_Name"},t.GetMethods(every).Where(m=>m.IsSpecialName).Select(m=>m.Name).Order().ToArray());
        var props=t.GetProperties(every);
        Assert.Equal(new[]{"Bytes","Command","Name"},props.Select(p=>p.Name).Order().ToArray());
        Assert.All(props,p=>{Assert.Null(p.GetSetMethod(true));Assert.True(p.GetGetMethod(false) is not null);});
        Assert.Equal(typeof(ReadOnlyMemory<byte>),props.Single(p=>p.Name=="Bytes").PropertyType);
        Assert.Equal(typeof(byte),props.Single(p=>p.Name=="Command").PropertyType);
        Assert.Equal(typeof(string),props.Single(p=>p.Name=="Name").PropertyType);
        var fields=t.GetFields(every).Where(f=>!f.IsPrivate).ToArray();
        Assert.Equal(new[]{"Length","Lights","StoredByte8"},fields.Select(f=>f.Name).Order().ToArray());
        Assert.All(fields,f=>Assert.True(f.IsLiteral));
        Assert.Empty(t.GetEvents(every));
        Assert.DoesNotContain(t.GetNestedTypes(every),n=>!n.IsNestedPrivate);
        Type[] forbidden=[typeof(NodeFrame),typeof(byte[]),typeof(Span<byte>),typeof(Memory<byte>)];
        Assert.DoesNotContain(t.GetMembers(every).Where(m=>m is not MethodBase{IsPrivate:true}&&!(m is FieldInfo{IsPrivate:true})&&!(m is MethodInfo{IsStatic:true,IsPublic:true})),m=>m switch
        {
            PropertyInfo pi=>forbidden.Contains(pi.PropertyType),
            FieldInfo fi=>forbidden.Contains(fi.FieldType),
            MethodInfo mi=>forbidden.Contains(mi.ReturnType),
            _=>false,
        });

        var all=Built();
        byte[] commands=[0x02,0x32,0x33,0x34,0x35,0x37,0x38];
        foreach(var f in all)
        {
            var b=f.Bytes.Span;
            Assert.Equal(65,b.Length);
            Assert.Equal(0,b[0]);
            Assert.Contains(b[1],commands);
            Assert.Equal(b[1],f.Command);
        }
    }

    static List<NodeFrame> Built()
    {
        var all=new List<NodeFrame>{NodeFrame.Firmware(),NodeFrame.Software(),NodeFrame.Commit(),NodeFrame.Reset(),NodeFrame.Begin(),NodeFrame.Hardware()};
        foreach(var plane in new[]{NodePlane.Red,NodePlane.Green,NodePlane.Blue})
        {
            var v=new byte[48];
            all.Add(NodeFrame.Plane(plane,v));
            for(int i=0;i<48;i++) v[i]=(byte)i;
            all.Add(NodeFrame.Plane(plane,v));
        }
        foreach(var kind in new[]{FanStoreKind.Rainbow,FanStoreKind.ColorShift,FanStoreKind.Static}) all.Add(NodeFrame.Stored(new FanStore(kind,new Rgb(1,2,3),new Rgb(4,5,6))));
        all.Add(NodeFrame.Stored(FanStore.Black));
        return all;
    }

    [Fact] public void Every_frame_with_a_plug_byte_has_plug_00()
    {
        int seen=0;
        foreach(var f in Built())
        {
            var b=f.Bytes.Span;
            if(b[1] is 0x32 or 0x34 or 0x35 or 0x37 or 0x38){Assert.Equal(0,b[2]);seen++;}
            if(b[1]==0x32){Assert.Equal(0x00,b[3]);Assert.Equal(0x30,b[4]);Assert.InRange(b[5],0,2);}
            if(b[1]==0x35){Assert.Equal(0x00,b[3]);Assert.Equal(0x30,b[4]);Assert.Contains(b[5],new byte[]{0,1,4});Assert.InRange(b[6],0,2);}
        }
        Assert.Equal(14,seen);
    }

    [Fact] public void Fixtures_hold_their_literals()
    {
        Assert.Equal(Hex("00 00 0A 04 00 00 00 00 00 00 00 00 00 00 00 00"),NodeFixtures.Firmware());
        Assert.Equal(new byte[16],NodeFixtures.Zero());
        Assert.Equal(new byte[16],NodeFixtures.AssumedZero());
    }
}
