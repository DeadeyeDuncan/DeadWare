using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanSharedColourTests
{
    static DeviceView Box(params ZoneView[] zones)=>new("nodepro","Corsair Lighting Node Pro",4,PaintKind.Direct,null,null,false,zones,Fans:FanRoutes.Driven);

    [Fact] public void Zone_0s_colour_is_the_shared_colour()
        =>Assert.Equal("#112233",FanSharedColour.Of(Box(new ZoneView("nodepro:1",1,"b",48,"#AABBCC",false),new ZoneView("nodepro:0",0,"Corsair Channel 1",48,"#112233",true)),"#4682B4"));
    [Fact] public void Without_zone_0_or_a_device_it_is_the_default_colour()
    {
        Assert.Equal("#4682B4",FanSharedColour.Of(Box(new ZoneView("nodepro:1",1,"b",48,"#AABBCC",false)),"#4682B4"));
        Assert.Equal("#4682B4",FanSharedColour.Of(null,"#4682B4"));
        Assert.Equal("#4682B4",FanSharedColour.Of(Box(new ZoneView("nodepro:0",0,"z",48,"",false)),"#4682B4"));
    }
}
