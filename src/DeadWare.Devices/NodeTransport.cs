namespace DeadWare.Devices;

// Lighting 6: the Lighting Node Pro's HID link, behind interfaces so the core is tested against fakes. The Corsair lock is the hub's IHubLock.
internal interface INodeTransport
{
    // The boxes Windows lists: 1B1C:0C0B with usage page FFC0, usage 1, reports of 65 bytes out and 17 in. Never opens one.
    int Count();
    // That box, shared; throws when there is none or more than one.
    INodePort Open();
}

// Dispose may be called from another thread and ends a call in progress.
internal interface INodePort:IDisposable
{
    // The only way to send anything: the frame's 65 bytes. Throws TimeoutException past 50 ms, IOException on a device error.
    void Write(NodeFrame frame);
    // The 16 bytes after the report number; null at the limit.
    byte[]? Read(int limitMs);
}
