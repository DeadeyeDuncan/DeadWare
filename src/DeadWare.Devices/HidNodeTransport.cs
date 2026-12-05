using HidSharp;

namespace DeadWare.Devices;

// Lighting 6: the Lighting Node Pro through HidSharp, the only HidSharp code for the box. The interface is the one whose report descriptor lists usage
// page 0xFFC0, usage 1 and whose reports are 65 bytes out and 17 in; a device whose descriptor cannot be read is skipped, never chosen by its path.
// The open is HidSharp's default, which is shared (never exclusive), with no configuration opened, the write limit at 50 ms and the read limit set
// by each read (HidSharp's default for both is 3 s). HidSharp puts the report number at [0] of every report: a frame's [0] is already report number
// 0, and a reply loses it here, so the core sees the 16 bytes after it. Not unit-tested: it opens real hardware.
internal sealed class HidNodeTransport:INodeTransport
{
    public const int Vendor=0x1B1C,Product=0x0C0B,UsagePage=0xFFC0,Usage=1,OutLength=65,InLength=17,WriteLimitMs=50;
    const uint VendorUsage=(uint)UsagePage<<16|(uint)Usage;                  // 0xFFC00001

    // Reads descriptors and lengths from Windows' list; opens no stream and takes no lock.
    public int Count()=>Boxes().Count;

    // Exactly one box or nothing: with two listed, neither is opened.
    public INodePort Open()
    {
        var boxes=Boxes();
        if(boxes.Count!=1) throw new InvalidOperationException(boxes.Count==0?"no Lighting Node Pro is connected":"more than one Lighting Node Pro is listed");
        var stream=boxes[0].Open();
        try{stream.WriteTimeout=WriteLimitMs;stream.ReadTimeout=WriteLimitMs;}
        catch{stream.Dispose();throw;}
        return new Port(stream);
    }

    static List<HidDevice> Boxes()=>DeviceList.Local.GetHidDevices(Vendor,Product).Where(Matches).ToList();

    static bool Matches(HidDevice d)
    {
        try{return d.GetReportDescriptor().DeviceItems.Any(i=>i.Usages.GetAllValues().Contains(VendorUsage))&&d.GetMaxOutputReportLength()==OutLength&&d.GetMaxInputReportLength()==InLength;}
        catch{return false;}
    }

    // The two report buffers below are the only 65-byte buffers in src beside NodeFrame's own. Dispose may come from another thread: HidSharp then
    // ends a blocked call at once with ObjectDisposedException.
    sealed class Port(HidStream stream):INodePort
    {
        readonly byte[] output=new byte[OutLength],input=new byte[InLength];

        // The frame is copied whole into this port's own buffer, report number 0 at [0]. Bytes hands out a copy, so it is read once.
        public void Write(NodeFrame frame)
        {
            var bytes=frame.Bytes.Span;
            if(bytes.Length!=output.Length) throw new ArgumentException("a node frame is "+output.Length+" bytes",nameof(frame));
            bytes.CopyTo(output);
            stream.Write(output);
        }

        // The 16 bytes after the report number; null when nothing came within the limit. HidSharp has no read that does not wait, so a drain read
        // passes 1 ms and each empty one ends in a TimeoutException here: that costs CPU only.
        public byte[]? Read(int limitMs)
        {
            stream.ReadTimeout=Math.Max(1,limitMs);
            int n;
            try{n=stream.Read(input);}
            catch(TimeoutException){return null;}
            return n==InLength?input[1..]:null;
        }

        public void Dispose()=>stream.Dispose();
    }
}
