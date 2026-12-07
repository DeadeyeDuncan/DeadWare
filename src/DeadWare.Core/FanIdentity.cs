namespace DeadWare.Core;

// Lighting 6: the front fans' box (the Corsair Lighting Node Pro) is one device under one fixed key, whether OpenRGB lists it (by this name)
// or the helper drives it. Adopt is the one migration: a copy, never a move, of the box's old serial|location entries (zone colours and tuning
// without the hardware mode), so a rollback to 0.23.0 still finds them.
public static class FanIdentity
{
    public const string Key="nodepro",Name="Corsair Lighting Node Pro",ZoneName="Corsair Channel 1";
    public const int Type=4,Lights=48;

    public static bool Is(string? deviceName)=>deviceName is not null&&string.Equals(deviceName,Name,StringComparison.Ordinal);

    static bool Mine(string zoneKey)=>zoneKey.StartsWith(Key+"#",StringComparison.Ordinal);
    static bool OfOld(string zoneKey,string oldKey)=>LightingKeys.TrySplitZone(zoneKey,out var d,out _)&&d==oldKey;

    static bool ZonesToCopy(LightingSettings s,string oldKey)
        =>s.ZoneColors is{} z&&!z.Keys.Any(Mine)&&z.Any(e=>e.Value is not null&&OfOld(e.Key,oldKey));
    // The old tuning without its mode; null when nothing but a mode (or nothing) is left, or when nodepro already has one.
    static DeviceTuning? TuningToCopy(LightingSettings s,string oldKey)
    {
        if(s.Devices is not{} d||d.ContainsKey(Key)||!d.TryGetValue(oldKey,out var t)||t is null) return null;
        var c=DeviceTunings.Clone(new(){[oldKey]=t})[oldKey];
        c.Mode=null;
        return c.Brightness is null&&c.Correction is null&&!DeviceLayers.Has(c)?null:c;
    }
    static bool Usable(string? oldKey)=>oldKey is not null&&oldKey!=Key;

    // Whether Adopt could copy anything. Cheap, so a caller can skip its copy.
    public static bool CanAdopt(LightingSettings s,string? oldKey)=>Usable(oldKey)&&(ZonesToCopy(s,oldKey!)||TuningToCopy(s,oldKey!) is not null);

    // True when anything was copied.
    public static bool Adopt(LightingSettings s,string? oldKey)
    {
        if(!Usable(oldKey)) return false;
        var copied=false;
        if(ZonesToCopy(s,oldKey!))
        {
            foreach(var (k,e) in s.ZoneColors.Where(e=>e.Value is not null&&OfOld(e.Key,oldKey!)).ToList())
            {
                LightingKeys.TrySplitZone(k,out _,out var i);
                s.ZoneColors[LightingKeys.Zone(Key,i)]=new ZoneColorEntry{Color=e.Color,ZoneName=e.ZoneName};
            }
            copied=true;
        }
        if(TuningToCopy(s,oldKey!) is{} t){s.Devices[Key]=t;copied=true;}
        return copied;
    }

    // The box as the helper lists it: one zone of 48 lights, and Direct only.
    public static LightingDevice Device()=>new(Key,Name,Type,[new LightingZone(0,ZoneName,Lights)],[LightingPaint.DirectMode],0);
}
