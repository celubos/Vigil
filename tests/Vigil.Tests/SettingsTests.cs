using System.Text.Json;
using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public class SettingsTests
{
    private const string InUse = """
        { "onboarded": true, "attempts": 1, "cameraOn": true, "pin": { "alg": "PBKDF2-SHA256", "iter": 600000, "salt": "AAAAAAAAAAAAAAAAAAAAAA==", "hash": "AAAA", "sealed": true },
          "alert": "sealed-link", "idleSeconds": 12 }
        """;

    [Fact]
    public void New_owners_get_gentle_defaults()
    {
        var c = new VigilConfig();
        Assert.Equal(3, c.Attempts);
        Assert.Equal(60, c.CountdownSeconds);
        Assert.Equal(ExpiryAction.LockWindows, c.Expiry);
        Assert.False(c.CameraOn || c.RemoteControl || c.Onboarded);
        Assert.Equal(100, c.AlarmVolume);
        Assert.Equal(AlarmPresets.All[0], AlarmPresets.Current(c));
    }

    [Theory]
    [InlineData(0, 30), InlineData(29, 30), InlineData(-5, 30), InlineData(30, 30), InlineData(45, 45), InlineData(600, 600), InlineData(99999, 600)]
    public void The_countdown_is_never_under_30_seconds(int wanted, int kept) =>
        Assert.Equal(kept, ConfigStore.Parse($$"""{ "countdown": {{wanted}} }""").CountdownSeconds);

    [Theory]
    [InlineData(0, 1), InlineData(1, 1), InlineData(10, 10), InlineData(50, 10)]
    public void Attempts_stay_in_range(int wanted, int kept) =>
        Assert.Equal(kept, ConfigStore.Parse($$"""{ "attempts": {{wanted}} }""").Attempts);

    [Theory]
    [InlineData("\"Explode\""), InlineData("7"), InlineData("null"), InlineData("{\"a\":1}"), InlineData("[1,2]")]
    public void A_choice_this_version_does_not_know_never_costs_the_PIN(string expiry)
    {
        var c = ConfigStore.Parse($$"""{ "expiry": {{expiry}}, "pin": { "iter": 1, "salt": "AAAA", "hash": "AAAA" }, "attempts": 5 }""");
        Assert.True(c.HasPin);
        Assert.Equal(5, c.Attempts);
    }

    [Fact]
    public void Nulls_and_nonsense_are_tidied()
    {
        var c = ConfigStore.Parse("""{ "theme": "nope", "accent": "zzz", "alarmColor": "12", "monitors": [ null, { "id": "" }, { "id": "x", "mode": "Leave" } ], "camera": null }""");
        Assert.Equal("vigil", c.Theme);
        Assert.Null(c.Accent);
        Assert.Null(c.AlarmColor);
        Assert.Equal("", c.CameraDevice);
        Assert.Equal(MonitorMode.Leave, Assert.Single(c.Monitors).Mode);
    }

    [Fact]
    public void Everything_survives_saving_and_loading()
    {
        if (!Setup.Scratch) return;
        var c = new VigilConfig
        {
            Onboarded = true, Credential = CredentialKind.Password, Attempts = 4, CountdownSeconds = 95, Expiry = ExpiryAction.SignOut,
            AlarmSound = false, AlarmVolume = 70, CameraOn = true, PromptMonitor = "mon-1",
            Theme = "plum", Accent = "#FF8800", AlarmColor = "#1D4F9E", BlackBackground = true, ShowClock = false, ShowDate = false,
            KeepAwake = false, RemoteControl = true, IdleSeconds = 25, Keyboard = "4090409",
            Monitors = [new() { Id = "mon-2", Name = "Two", Mode = MonitorMode.PowerOff }],
        };
        ConfigStore.Save(c);
        Assert.Equal(JsonSerializer.Serialize(c), JsonSerializer.Serialize(ConfigStore.Load()));
        Assert.Contains("\"SignOut\"", File.ReadAllText(Paths.ConfigFile));
    }

    [Fact]
    public void A_damaged_file_is_kept_to_look_at()
    {
        if (!Setup.Scratch) return;
        File.WriteAllText(Paths.ConfigFile, "{ \"attempts\": ");
        Assert.False(ConfigStore.Load().HasPin);
        Assert.Contains("attempts", File.ReadAllText(Paths.ConfigFile + ".damaged"));
    }

    [Fact]
    public void A_customized_alarm_stays_within_reason()
    {
        var c = ConfigStore.Parse("""
            { "flashesPerSecond": 9, "flashColor": "nope", "alarmHeadline": "  Smile!\n\tYou're  on camera ", "alarmMessage": "   ", "voiceRate": 99, "countClipZero": 400,
              "alarmScreens": "Sideways", "alarmMonitors": [null, "", "TV"], "alarmClip": "..\\..\\secret.mp3", "voiceClip": "C:\\Windows\\Media\\tada.wav", "countClip": "..", "alarmPicture": "mine.png" }
            """);
        Assert.Equal(2, c.FlashesPerSecond);
        Assert.Null(c.FlashColor);
        Assert.Equal("Smile! You're on camera", c.AlarmHeadline);
        Assert.Null(c.AlarmMessage);
        Assert.Equal(5, c.VoiceRate);
        Assert.Equal(25, c.CountClipZero);
        Assert.Equal(AlarmScreens.All, c.AlarmScreens);
        Assert.Equal(["TV"], c.AlarmMonitors);
        Assert.Null(c.AlarmClip);
        Assert.Null(c.VoiceClip);
        Assert.Null(c.CountClip);
        Assert.Equal("mine.png", c.AlarmPicture);
        Assert.Equal(SettingsRules.MaxHeadline, ConfigStore.Parse($$"""{ "alarmHeadline": "{{new string('x', 500)}}" }""").AlarmHeadline!.Length);
    }

    [Fact]
    public void Everything_new_stays_in_range()
    {
        var c = ConfigStore.Parse("""
            { "alarmTone": "nope", "alarmLevel": 1, "voiceLevel": 900, "voiceEvery": 1, "alarmDelay": 99, "photos": 40, "keepDays": -3, "copyDir": "  ", "backdropDim": 400,
              "textSize": 137, "autoLock": 9999, "hotkey": "L", "note": "Back\nat 3", "credential": "Password", "autoUnlock": true, "idlePicture": "..\\\\x.png" }
            """);
        Assert.Equal(Tones.Default, c.AlarmTone);
        Assert.Equal((10, 100, 3, 15, 5, 0), (c.AlarmLevel, c.VoiceLevel, c.VoiceEvery, c.AlarmDelay, c.Photos, c.KeepDays));
        Assert.Null(c.CopyDir);
        Assert.Equal((90, 125, 240, "Ctrl+Alt+L"), (c.BackdropDim, c.TextSize, c.AutoLockMinutes, c.Hotkey));
        Assert.Equal("Back at 3", c.Note);
        Assert.False(c.AutoUnlock);
        Assert.Null(c.IdlePicture);
    }

    [Theory]
    [InlineData("Ctrl+Alt+L", 0x064C), InlineData("ctrl + shift + f9", 0x0378), InlineData("Ctrl+Alt+Shift+5", 0x0735)]
    [InlineData("L", 0), InlineData("Ctrl+L", 0), InlineData("Ctrl+Alt", 0), InlineData("Ctrl+Alt+Del", 0), InlineData("Ctrl+Alt+L+K", 0), InlineData("", 0), InlineData(null, 0)]
    public void Keys_to_lock_with(string? text, int code) => Assert.Equal(code, (int?)Hotkey.Parse(text)?.ShortcutCode ?? 0);

    [Fact]
    public void Resetting_a_group_leaves_the_rest_and_the_PIN_alone()
    {
        foreach (var group in Enum.GetValues<SettingsGroup>())
        {
            var c = ConfigStore.Parse(InUse);
            c.Theme = "ember";
            c.ShowClock = false;
            c.Monitors.Add(new() { Id = "m", Mode = MonitorMode.Leave });
            c.KeepAwake = false;
            (c.AlarmHeadline, c.AlarmColor, c.AlarmScreens, c.CountSound) = ("Hi", "#00FF00", AlarmScreens.Main, CountSound.None);
            string pin = c.Pin!.Hash;
            SettingsRules.Reset(c, group);
            Assert.Equal(pin, c.Pin!.Hash);
            Assert.Equal("sealed-link", c.AlertProtected);
            Assert.Equal(CredentialKind.Pin, c.Credential);
            Assert.True(c.Onboarded);
            Assert.Equal(group == SettingsGroup.Security ? 3 : 1, c.Attempts);
            Assert.Equal(group == SettingsGroup.Alarm, !c.CameraOn);
            Assert.Equal(group == SettingsGroup.Monitors, c.Monitors.Count == 0);
            Assert.Equal(group == SettingsGroup.Appearance ? "vigil" : "ember", c.Theme);
            Assert.Equal(group == SettingsGroup.General, c.KeepAwake);
            Assert.Equal(group == SettingsGroup.CustomAlarm, c.AlarmHeadline is null && c.AlarmColor is null && c.AlarmScreens == AlarmScreens.All && c.CountSound == new VigilConfig().CountSound);
        }
    }
}
