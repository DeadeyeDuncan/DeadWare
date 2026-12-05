using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanBytesTests
{
    [Theory]
    [InlineData(1.2,0.6,0.0,100,0xFF,0xB5,0x1C)]
    [InlineData(1.2,0.6,0.0,50,0x80,0x5B,0x0E)]
    [InlineData(0.5,0.5,0.5,100,0x80,0x80,0x80)]
    [InlineData(-0.2,2.0,0.5,100,0x59,0xFF,0xFF)]
    public void Sent(double r,double g,double b,int page,int er,int eg,int eb)=>Assert.Equal(new Rgb((byte)er,(byte)eg,(byte)eb),FanBytes.Sent(new(r,g,b),false,null,page));
    [Fact]
    public void Sent_when_dark_is_black()=>Assert.Equal(new Rgb(0,0,0),FanBytes.Sent(new(1.2,0.6,0),true,null,100));
    [Fact]
    public void Sent_uses_the_devices_tuning()=>Assert.Equal(new Rgb(0x80,0x40,0x00),FanBytes.Sent(new(1,0.5,0),false,new DeviceTuning{Brightness=50},100));
    [Theory]
    [InlineData(1.2,0.6,0.0,0xFF,0xB5,0x1C)]
    [InlineData(0.002,0.0,0.0,0x01,0x00,0x00)]
    [InlineData(0.5,0.5,0.5,0x80,0x80,0x80)]
    public void Shown(double r,double g,double b,int er,int eg,int eb)=>Assert.Equal(new Rgb((byte)er,(byte)eg,(byte)eb),FanBytes.Shown(new(r,g,b)));
}
