using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public class MonitorTests
{
    private static DisplayInfo Mon(string id, bool primary = false) => new(0, @"\\.\DISPLAY1", $@"\\?\DISPLAY#{id}#5&1&0&UID1#{{x}}", new Native.Rect { Right = 1920, Bottom = 1080 }, primary);

    [Fact]
    public void Monitors_are_black_unless_told_otherwise()
    {
        var c = new VigilConfig();
        Assert.Equal(MonitorMode.Black, Displays.ModeFor(c, Mon("ABC1234")));
        c.Monitors = [new() { Id = Mon("ABC1234").Id.ToUpperInvariant(), Mode = MonitorMode.Leave }];
        Assert.Equal(MonitorMode.Leave, Displays.ModeFor(c, Mon("ABC1234")));
        Assert.Equal(MonitorMode.Black, Displays.ModeFor(c, Mon("XYZ9876")));
    }

    [Fact]
    public void The_prompt_goes_to_the_chosen_monitor_or_the_main_one()
    {
        var a = Mon("AAA0001");
        var b = Mon("BBB0002", primary: true);
        var c = new VigilConfig();
        Assert.Equal(b, Displays.PromptFor(c, [a, b]));
        c.PromptMonitor = a.Id;
        Assert.Equal(a, Displays.PromptFor(c, [a, b]));
        Assert.Equal(b, Displays.PromptFor(c, [b]));
        Assert.Equal(a, Displays.PromptFor(new VigilConfig(), [a]));
        Assert.Null(Displays.PromptFor(c, []));
    }

    [Fact]
    public void This_PCs_monitors_have_names() => Assert.All(Displays.Enumerate(), d => Assert.NotEqual("", d.Name));
}
