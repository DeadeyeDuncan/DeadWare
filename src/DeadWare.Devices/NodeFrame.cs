using DeadWare.Core;
namespace DeadWare.Devices;

// The three colour planes of the Lighting Node Pro's direct mode.
internal enum NodePlane:byte{Red=0,Green=1,Blue=2}

// One 65-byte output report to the Lighting Node Pro: report number 00, then the command. The constructor is private, a frame's bytes cannot change once
// it is built and Bytes hands out a copy, so the array behind it never leaves the type. The factories below are the whole list of what DeadWare says to
// the box: every one of them names plug 00, and none takes a plug, a start, a count or a command byte.
internal sealed class NodeFrame
{
    public const int Length=65,Lights=48;
    // Byte 8 of a stored group (ruling 4 of 2026-12-04: what OpenRGB 1.0rc3 sends).
    public const byte StoredByte8=0x00;
    readonly byte[] bytes;

    NodeFrame(string name,ReadOnlySpan<byte> command)
    {
        Name=name;
        bytes=new byte[Length];
        command.CopyTo(bytes.AsSpan(1));
    }

    // A copy: the frame's own array is never handed out, not even through MemoryMarshal.TryGetArray.
    public ReadOnlyMemory<byte> Bytes=>bytes.ToArray();
    public byte Command=>bytes[1];
    // For the log.
    public string Name{get;}

    public static NodeFrame Firmware()=>new("firmware",[0x02]);
    public static NodeFrame Software()=>new("software",[0x38,0x00,0x02]);
    public static NodeFrame Commit()=>new("commit",[0x33,0xFF]);
    public static NodeFrame Reset()=>new("reset",[0x37,0x00]);
    public static NodeFrame Begin()=>new("begin",[0x34,0x00]);
    public static NodeFrame Hardware()=>new("hardware",[0x38,0x00,0x01]);

    // 32 00 00 30 pp v0...v47. Any byte casts to the enum, so the factory itself checks.
    public static NodeFrame Plane(NodePlane plane,ReadOnlySpan<byte> values)
    {
        if(plane is not(NodePlane.Red or NodePlane.Green or NodePlane.Blue)) throw new ArgumentOutOfRangeException(nameof(plane));
        if(values.Length!=Lights) throw new ArgumentException("a plane carries exactly 48 values",nameof(values));
        var command=new byte[5+Lights];
        command[0]=0x32;command[3]=0x30;command[4]=(byte)plane;
        values.CopyTo(command.AsSpan(5));
        return new(plane switch{NodePlane.Red=>"plane red",NodePlane.Green=>"plane green",_=>"plane blue"},command);
    }

    // 35 00 00 30 mm sp dd 00 xx R1 G1 B1 R2 G2 B2 00 00 00, then zeros. The box ignores what a mode does not use.
    public static NodeFrame Stored(FanStore store)
    {
        byte mode,speed,direction=0x01;
        Rgb a=default,b=default;
        switch(store.Kind)
        {
            case FanStoreKind.Rainbow:mode=0x00;speed=0x01;break;
            case FanStoreKind.ColorShift:mode=0x01;speed=0x02;a=store.A;b=store.B;break;
            case FanStoreKind.Static:mode=0x04;speed=0x01;a=store.A;break;
            default:throw new ArgumentOutOfRangeException(nameof(store));
        }
        byte[] command=[0x35,0x00,0x00,0x30,mode,speed,direction,0x00,StoredByte8,a.R,a.G,a.B,b.R,b.G,b.B,0x00,0x00,0x00];
        return new("stored",command);
    }
}
