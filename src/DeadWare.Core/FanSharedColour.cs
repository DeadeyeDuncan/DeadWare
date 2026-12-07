namespace DeadWare.Core;

// The fans' shared colour as the scene uses it (FanScenes.Build): the colour of the box's zone 0 as the host lists it, else the desk's default colour.
public static class FanSharedColour
{
    public static string Of(DeviceView? fans,string defaultColor)
        =>fans?.Zones?.FirstOrDefault(z=>z is not null&&z.Index==0) is{Color:{Length:>0} c}?c:defaultColor;
}
