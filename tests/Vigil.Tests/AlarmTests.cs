using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public class AlarmTests
{
    [Fact]
    public void A_recorded_countdown_is_followed_second_by_second()
    {
        Assert.Equal([(3, 0.5), (2, 1.5), (1, 2.5), (0, 3.5)], Siren.Even(3.5));
        Assert.Equal((10, 0.0), Siren.Even(10)[0]);
        Assert.True(Siren.Even(25)[0] is (25, 0.0));
    }

    [Fact]
    public void How_loud_it_was_survives_a_crash()
    {
        SystemVolume.Was[] was = [new("{0.0.0.00000000}.{abc}", 0.35f, true)];
        Assert.Equal(was, SystemVolume.Read(System.Text.Json.JsonSerializer.Serialize(was)));
        Assert.Empty(SystemVolume.Read("""[null, {"Id":"","Level":0.5}, {"Id":"x","Level":7}]"""));
        if (!Setup.Scratch) return;
        string file = Path.Combine(Paths.DataDir, "volume.json");
        foreach (string json in new[] { "nonsense", "[]", """[{"Id":"a device that is gone","Level":0.2,"Mute":false}]""" })
        {
            File.WriteAllText(file, json);
            SystemVolume.Recover();
            Assert.False(json != "nonsense" && File.Exists(file));
        }
        File.Delete(file);
    }

    [Theory]
    [InlineData("[[2, 0.1], [1, 1.1], [0, 2.1]]", true)]
    [InlineData("[[0, 2.1], [2, 0.1], [1, 1.1]]", true)]
    [InlineData("[[2, 0.1], [1, 1.1]]", false), InlineData("[[1, 0.1], [2, 1.1], [0, 2.1]]", false), InlineData("[[40, 0.1], [0, 2.1]]", false), InlineData("[[5, 0.1], [0, 31]]", false), InlineData("{}", false), InlineData("nonsense", false)]
    public void A_file_of_marks_has_to_make_sense(string json, bool fine)
    {
        string file = Path.Combine(Setup.Data, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, json);
        Assert.Equal(fine, Siren.ReadMarks(file) is not null);
        Assert.Null(Siren.ReadMarks(file + ".missing"));
    }

    [Fact]
    public void Files_are_copied_in_once_and_never_over_each_other()
    {
        if (!Setup.Scratch) return;
        string a = Path.Combine(Setup.Data, "a"), b = Path.Combine(Setup.Data, "b");
        foreach (string f in new[] { a, b }) { Directory.CreateDirectory(f); File.WriteAllText(Path.Combine(f, "horn.mp3"), f); }
        Assert.Equal(("horn.mp3", null), AlarmFiles.AddSound(Path.Combine(a, "horn.mp3")));
        Assert.Equal(("horn.mp3", null), AlarmFiles.AddSound(Path.Combine(a, "horn.mp3")));
        Assert.Equal(("horn (2).mp3", null), AlarmFiles.AddSound(Path.Combine(b, "horn.mp3")));
        Assert.Equal(a, File.ReadAllText(AlarmFiles.Sound("horn.mp3")!));
        Assert.Equal(["horn (2).mp3", "horn.mp3"], AlarmFiles.ListSounds().Where(f => f.StartsWith("horn")).Order(StringComparer.Ordinal));
        Assert.NotNull(AlarmFiles.AddSound(Path.Combine(a, "gone.mp3")).Problem);
        Assert.NotNull(AlarmFiles.AddPicture(Path.Combine(a, "horn.mp3")).Problem);
        Assert.Null(AlarmFiles.Sound("nope.mp3"));
        foreach (string bad in new[] { "..", "../x.mp3", @"..\x.mp3", @"C:\x.mp3", "", " ", "a/b.mp3" }) Assert.Null(AlarmFiles.Name(bad));
    }

    [Fact]
    public async Task Windows_can_say_things()
    {
        if (!Setup.Scratch || (await Speech.VoicesAsync()).Count == 0) return;
        var voices = await Speech.VoicesAsync();
        Assert.Equal(voices.Count, voices.Select(v => v.Name).Distinct().Count());
        var c = new VigilConfig { Voice = AlarmVoice.Spoken, VoiceText = "Step away from the computer.", VoiceName = voices[^1].Id, CountSound = CountSound.Spoken };
        Assert.Null(Speech.Said(c));
        await Speech.PrepareAsync(c);
        Assert.True(new FileInfo(Speech.Said(c)!).Length > 20_000);
        byte[] count = Speech.Samples(File.ReadAllBytes(Speech.Counted(c)!));
        Assert.Equal(11 * 22050 * 2, count.Length);
        for (int n = 0; n < 10; n++) Assert.Contains(Enumerable.Range(0, 2205), i => Math.Abs((int)BitConverter.ToInt16(count, (n * 22050 + i) * 2)) > 400);
        c.VoiceName = "gone";
        await Speech.PrepareAsync(c);
        Assert.NotNull(Speech.Said(c));
    }

    [Theory]
    [InlineData("https://discord.com/api/webhooks/123456789/abc-DEF_123", true), InlineData(" https://discordapp.com/api/webhooks/1/x \n", true), InlineData("https://ptb.discord.com/api/webhooks/1/x", true)]
    [InlineData("http://discord.com/api/webhooks/1/x", false), InlineData("https://discord.com/channels/1/2", false), InlineData("https://evil.com/discord.com/api/webhooks/1/x", false)]
    [InlineData("https://discord.com.evil.com/api/webhooks/1/x", false), InlineData("look: https://discord.com/api/webhooks/1/x", false), InlineData("", false), InlineData(null, false)]
    public void Discord_links(string? text, bool fine) => Assert.Equal(fine, Alerts.DiscordLink(text) is not null);

    [Theory]
    [InlineData("#B42318", null, false), InlineData("#1D4F9E", null, false)]
    [InlineData("#FFEE00", null, true), InlineData("#FFFFFF", null, true), InlineData("#B42318", "#FFEE00", true)]
    public void Words_on_the_alarm_can_always_be_read(string color, string? flash, bool panel) =>
        Assert.Equal(panel, Views.AlarmBackdrop.NeedsPanel(new VigilConfig { AlarmColor = color, FlashColor = flash }));
}
