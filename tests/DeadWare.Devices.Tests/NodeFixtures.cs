namespace DeadWare.Devices.Tests;

// Lighting 6: the replies the fake transport gives, built from literal bytes. A reply is the 16 bytes after the report number.
internal static class NodeFixtures
{
    // "00 00 0A 04" -> bytes
    public static byte[] Hex(string hex)=>hex.Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(h=>Convert.ToByte(h,16)).ToArray();

    // Captured (gate T1): the reply to 02.
    public static byte[] Firmware()=>Hex("00 00 0A 04 00 00 00 00 00 00 00 00 00 00 00 00");
    // Captured (gates T2 and T2m): every reply to 38 00 02, the three planes and 33 FF.
    public static byte[] Zero()=>new byte[16];
    // assumed, not captured (gate HB skipped, ruling 2 of 2026-12-04): the replies to 37 00, 34 00, 38 00 01, 35 ... and the 33 FF after a store.
    public static byte[] AssumedZero()=>new byte[16];
}
