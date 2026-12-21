using BdoBossTimerz.Ui;

namespace BdoBossTimerz.Tests.Ui;

public class IconColorTests
{
    [Theory]
    [InlineData("!", "Hot")]
    [InlineData("?", "Hot")]
    [InlineData("3", "Hot")]
    [InlineData("5", "Hot")]
    [InlineData("12", "Magenta")]
    [InlineData("15", "Magenta")]
    [InlineData("16", "Cyan")]
    [InlineData("2h", "Cyan")]
    [InlineData("9+", "Cyan")]
    public void Color_ByRemainingTime(string text, string expected)
    {
        var c = IconRenderer.ColorFor(text);
        string name = c.G > 200 ? "Cyan" : c.B > 200 ? "Magenta" : "Hot";
        Assert.Equal(expected, name);
    }
}
