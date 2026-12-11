using System.Windows.Media;
using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public class ThemeTests
{
    public static TheoryData<string, string?> Looks()
    {
        var data = new TheoryData<string, string?>();
        foreach (var t in Themes.All)
            foreach (string? accent in new[] { null, "#000000", "#FFFFFF", "#FFEE00", "#0000FF", "#1F1F1F" })
                data.Add(t.Id, accent);
        return data;
    }

    [Theory, MemberData(nameof(Looks))]
    public void Everything_can_be_read_whatever_the_accent(string theme, string? accent)
    {
        foreach (bool black in new[] { false, true })
            foreach (var (_, alarm) in Themes.AlarmColors)
            {
                var p = Themes.Resolve(new VigilConfig { Theme = theme, Accent = accent, BlackBackground = black, AlarmColor = Themes.Hex(alarm) });
                foreach (var back in new[] { p.Board, p.Surface })
                {
                    Assert.True(Themes.Contrast(p.Ink, back) >= 7);
                    Assert.True(Themes.Contrast(p.InkMuted, back) >= 4.5);
                    Assert.True(Themes.Contrast(p.ErrorText, back) >= 4.5);
                    Assert.True(Themes.Contrast(p.Accent, back) >= 3);
                }
                Assert.True(Themes.Contrast(p.Accent, p.Input) >= 3);
                Assert.True(Themes.Contrast(Colors.White, p.AccentStrong) >= 4.5);
                Assert.True(Themes.Contrast(Colors.White, p.Alarm) >= 4.5 && Themes.Contrast(Colors.White, p.AlarmHot) >= 3
                    || Views.AlarmBackdrop.NeedsPanel(new VigilConfig { AlarmColor = Themes.Hex(alarm) }));
            }
    }

    [Theory]
    [InlineData("#4EC9B0", true), InlineData("4ec9b0", true), InlineData(" #4EC9B0 ", true)]
    [InlineData("", false), InlineData(null, false), InlineData("#FFF", false), InlineData("#GGGGGG", false), InlineData("rebecca", false), InlineData("-12345", false)]
    public void Colours_typed_in(string? text, bool fine) => Assert.Equal(fine, Themes.TryParse(text, out _));

    [Fact]
    public void Names_are_unique() => Assert.Equal(Themes.All.Count, Themes.All.Select(t => t.Id).Distinct().Count());
}
