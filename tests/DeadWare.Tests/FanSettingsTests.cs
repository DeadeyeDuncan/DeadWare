using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanSettingsTests
{
    [Fact]
    public void The_defaults_are_openrgb_follow_desk_and_count_as_default()
    {
        var f=new FanSettings();
        Assert.Equal("openrgb",f.Mode);Assert.Equal("follow",f.Effect);Assert.Equal("desk",f.WhenLetGo);
        Assert.Empty(f.Settings);Assert.Equal(new string?[]{null,null,null},f.OwnColors);
        Assert.True(Fans.IsDefault(f));Assert.Null(Fans.Validate(f));
    }
    [Theory]
    [InlineData("openrgb",true)]
    [InlineData("driven",true)]
    [InlineData("Driven",false)]
    [InlineData("",false)]
    [InlineData(null,false)]
    [InlineData("stopped",false)]
    public void Only_two_modes_are_known(string? mode,bool known)=>Assert.Equal(known,FanModes.Known(mode));
    [Fact]
    public void The_two_let_go_choices_are_desk_and_rainbow()
    {
        Assert.Equal("desk",FanLetGoChoices.Desk);Assert.Equal("rainbow",FanLetGoChoices.Rainbow);
    }
    static FanSettings Bad(int which)
    {
        var f=new FanSettings();
        switch(which)
        {
            case 0:f.Mode="x";break;
            case 1:f.Effect="ripple";break;
            case 2:f.OwnColors=[null,null];break;
            case 3:f.OwnColors=[null,"#12345",null];break;
            case 4:f.OwnColors=[null,"red",null];break;
            case 5:f.WhenLetGo="off";break;
            case 6:f.Settings=new(){["gears"]=new(){["n"]="4"}};break;
            case 7:f.Settings=new(){["ripple"]=new()};break;
            case 8:f.Settings=null!;break;
            case 9:f.Settings=new(){["gears"]=null!};break;
            case 10:f.OwnColors=null!;break;
            case 11:f.Effect=null!;break;
            case 12:f.Mode=null!;break;
            case 13:f.WhenLetGo=null!;break;
        }
        return f;
    }
    [Theory]
    [InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)][InlineData(5)][InlineData(6)]
    [InlineData(7)][InlineData(8)][InlineData(9)][InlineData(10)][InlineData(11)][InlineData(12)][InlineData(13)]
    public void Invalid_values_are_refused(int which)
    {
        var f=Bad(which);
        Assert.Equal("The saved front fans settings aren't ones DeadWare knows.",Fans.Validate(f));
    }
    [Fact]
    public void Valid_values_are_accepted()
    {
        var f=new FanSettings{Mode="driven",Effect="gears",WhenLetGo="rainbow",OwnColors=[null,"#52e08a","#A1B2C3"]};
        f.Settings["gears"]=new(){["n"]="3",["speed"]="0",["tail"]="100"};
        Assert.Null(Fans.Validate(f));Assert.False(Fans.IsDefault(f));
    }
    [Fact]
    public void Null_members_are_not_default_and_clone_as_null()
    {
        var f=new FanSettings{OwnColors=null!};
        Assert.False(Fans.IsDefault(f));Assert.Null(Fans.Clone(f).OwnColors);
        var g=new FanSettings{Settings=null!};
        Assert.False(Fans.IsDefault(g));Assert.Null(Fans.Clone(g).Settings);
    }
    [Fact]
    public void Empty_inner_settings_are_default_and_a_stored_value_is_not()
    {
        var f=new FanSettings();f.Settings["gears"]=new();
        Assert.True(Fans.IsDefault(f));
        f.Settings["gears"]["n"]="1";
        Assert.False(Fans.IsDefault(f));
    }
    [Fact]
    public void Clone_copies_every_member_and_shares_nothing()
    {
        var f=new FanSettings{Mode="driven",Effect="scanner",WhenLetGo="rainbow",OwnColors=["#010203",null,"#AABBCC"]};
        f.Settings["scanner"]=new(){["thick"]="80"};
        var c=Fans.Clone(f);
        Assert.Equal("driven",c.Mode);Assert.Equal("scanner",c.Effect);Assert.Equal("rainbow",c.WhenLetGo);
        Assert.Equal(new string?[]{"#010203",null,"#AABBCC"},c.OwnColors);Assert.Equal("80",c.Settings["scanner"]["thick"]);
        f.Mode="openrgb";f.OwnColors[0]=null;f.Settings["scanner"]["thick"]="1";f.Settings["gears"]=new();
        Assert.Equal("driven",c.Mode);Assert.Equal("#010203",c.OwnColors[0]);Assert.Equal("80",c.Settings["scanner"]["thick"]);Assert.False(c.Settings.ContainsKey("gears"));
    }
}
