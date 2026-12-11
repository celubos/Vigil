using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public sealed class WindowTests : IDisposable
{
    private const string Pin = "246810", Password = "Correct horse 9!";
    private readonly Runner vigil = new();

    public void Dispose() => vigil.Dispose();

    [Fact]
    public void From_a_new_PC_to_locked_and_back()
    {
        if (Paths.Elevated) return;
        Begin("Quick");
        Secret("PIN", Pin);
        Next(); See("Step 3 of 3, Review, current");
        Assert.False(File.Exists(vigil.ConfigFile));
        Next(); vigil.Expect("Set up.");

        var c = Saved();
        Assert.True(c.Onboarded);
        Assert.Equal(CredentialKind.Pin, c.Credential);
        Assert.Equal(PinCheck.Correct, ConfigStore.CheckPin(c, Pin));
        Assert.Equal(3, c.Attempts);
        Assert.Equal(60, c.CountdownSeconds);
        Assert.Equal(ExpiryAction.LockWindows, c.Expiry);
        Assert.False(c.CameraOn || c.RemoteControl || c.AutoUnlock);
        Assert.Equal(AlarmPresets.All[0], AlarmPresets.Current(c));
        Assert.Equal(100, c.AlarmVolume);
        Assert.Equal((0, "Ctrl+Alt+L"), (c.AutoLockMinutes, c.Hotkey));
        Assert.Null(c.SecondPin);
        Assert.Null(c.AlertProtected);
        Assert.DoesNotContain(Pin, File.ReadAllText(vigil.ConfigFile));
        Assert.DoesNotContain(Pin, vigil.Log);

        Restart("");
        vigil.Expect("Locked:", 15);
        vigil.Drive("type " + Pin);
        vigil.Drive("key Enter");
        vigil.Expect("Unlocking: correct PIN");
        vigil.Gone();
    }

    [Fact]
    public void Going_through_every_step_without_changing_anything_is_the_same_as_the_quick_way()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        foreach (string step in Steps[2..]) { Onward(); See(step + ", current"); }
        Next(); vigil.Expect("Set up.");
        Assert.Equal(Plain(new VigilConfig { Onboarded = true }), Plain(Saved()));

        static string Plain(VigilConfig c)
        {
            (c.Pin, c.SecretLength, c.Keyboard) = (null, 0, null);
            return ConfigStore.ToJson(c);
        }
    }

    [Fact]
    public void Everything_chosen_is_kept()
    {
        if (Paths.Elevated) return;
        const string two = "MAIN 0 0 1920 1080;TV 1920 0 3840 2160", other = "Another horse 8!";
        Begin("Full", two);
        Click("Password");
        Secret("Password", Password);
        More(); Click("Hide what's typed");
        Click("AddSecond"); Secret("Second password", Password); Click("SaveSecond");
        Thread.Sleep(300); See("SaveSecond");
        Next(); See("PIN or password, current");
        Secret("Second password", other); Click("SaveSecond"); See("RemoveSecond");
        Next(); See("Monitors, current");
        Click("Monitor 2, TV, blacked out"); Click("Show a clock"); Fill("Note under the clock", "Back at 3");
        Next();
        Fill("Tries before the alarm", "5"); Fill("Countdown", "95"); Click("Keep the alarm going");
        More(); Click("USB: Sound the alarm");
        Next(); See("Alarm, current");
        Click("Klaxon"); Fill("Volume", "85");
        More(); Click("Get louder"); Fill("Silence first", "4"); Fill("Headline", "Not yours");
        Next(); Click("NotifySkip");
        See("Camera, current"); Click("CameraSkip");
        See("Look, current"); Click("Plum");
        More(); See("Note"); Click("Clock in the center"); Click("24 hours"); Click("Text 125%");
        Next(); See("Locking, current");
        Fill("Keys that lock", "Ctrl+Shift+F9"); Click("Lock by itself"); Fill("After", "20"); Click("Keep awake");
        Next(); See("Review, current");
        Assert.False(File.Exists(vigil.ConfigFile));
        Next(); vigil.Expect("Set up."); vigil.Expect("TEST: tray wanted.");

        var c = Saved();
        Assert.Equal(CredentialKind.Password, c.Credential);
        Assert.Equal(PinCheck.Correct, ConfigStore.CheckPin(c, Password));
        Assert.NotNull(c.Keyboard);
        Assert.True(c.HideTyping);
        Assert.NotNull(c.SecondPin);
        Assert.DoesNotContain("horse", File.ReadAllText(vigil.ConfigFile));
        Assert.Equal(MonitorMode.Clock, Assert.Single(c.Monitors, m => m.Id == "TV").Mode);
        Assert.Equal("Back at 3", c.Note);
        Assert.Equal((5, 95, ExpiryAction.KeepAlarm, TriggerAction.Alarm), (c.Attempts, c.CountdownSeconds, c.Expiry, c.OnUsb));
        Assert.Equal("Klaxon", AlarmPresets.Current(c)?.Name);
        Assert.Equal((85, true, 4, "Not yours"), (c.AlarmVolume, c.AlarmRises, c.AlarmDelay, c.AlarmHeadline));
        Assert.Null(c.AlertProtected);
        Assert.False(c.CameraOn);
        Assert.Equal(("plum", ClockPlace.Center, ClockHours.TwentyFour, 125), (c.Theme, c.ClockPlace, c.ClockHours, c.TextSize));
        Assert.Equal(("Ctrl+Shift+F9", 20, false), (c.Hotkey, c.AutoLockMinutes, c.KeepAwake));

        Restart("", two);
        vigil.Expect("Locked: 2 displays covered", 15);
        vigil.Drive("type " + other);
        vigil.Drive("key Enter");
        vigil.Expect("Unlocking:");
        vigil.Gone();
    }

    [Fact]
    public void Changing_something_from_the_review_of_the_quick_way_opens_up_the_rest()
    {
        if (Paths.Elevated) return;
        Begin("Quick");
        Secret("PIN", Pin);
        Next(); See("Step 3 of 3, Review, current");
        Click("Change, Alarm"); See("Step 5 of 10, Alarm, current");
        Click("Silent");
        Next(); See("Review, current");
        Click("Change, Camera"); Click("CameraSkip"); See("Review, current");
        Click("Change, Unlock with"); See("Step 2 of 10, PIN or password, current");
        Next(); See("Review, current");
        Next(); vigil.Expect("Set up.");
        Assert.False(Saved().AlarmSound);
    }

    [Fact]
    public void The_whole_alarm_can_be_customized_from_the_setup()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        for (int i = 0; i < 3; i++) Next();
        See("Alarm, current");
        Fill("Volume", "40"); More(); Click("Everything"); See("FlashOff");
        Click("FlashOff"); Click("Beeps"); Fill("Alarm loudness", "70");
        Next(); See("Alarm, current"); See("Your own/Import (on)");
        Click("BackButton"); See("Wrong tries, current");
        Click("Step 5 of 10, Alarm"); See("Your own/Import (on)");
        Click("Siren");
        for (int i = 0; i < 5; i++) Onward();
        See("Review, current"); Next(); vigil.Expect("Set up.");
        var c = Saved();
        Assert.Equal("Siren", AlarmPresets.Current(c)?.Name);
        Assert.False(c.AlarmFlash);
        Assert.Equal((40, 70), (c.AlarmVolume, c.AlarmLevel));
    }

    [Fact]
    public void The_camera_can_be_set_up_and_turned_off_again()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        for (int i = 0; i < 4; i++) Next();
        Click("NotifySkip"); See("Camera, current");
        Click("CameraStart"); See("Which camera");
        Click("Take a test photo");
        More(); Click("30 days");
        Next(); See("Look, current");
        Click("BackButton"); Click("CameraOff"); See("CameraStart");
        Click("CameraStart");
        for (int i = 0; i < 3; i++) Next();
        See("Review, current"); Next(); vigil.Expect("Set up.");
        var c = Saved();
        Assert.True(c.CameraOn && c.KeepRecordings);
        Assert.Equal(30, c.KeepDays);
    }

    [Theory]
    [InlineData("", ""), InlineData("2468", "2468"), InlineData("246810", "246811"), InlineData("123456", "123456"), InlineData("246810", "")]
    public void There_is_no_getting_past_a_PIN_that_will_not_do(string first, string again)
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", first, again);
        for (int i = 0; i < 6; i++) Next();
        See("PIN or password, current");
        Assert.False(File.Exists(vigil.ConfigFile));
    }

    [Fact]
    public void Going_back_keeps_what_was_chosen()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        Next(); Next();
        Fill("Tries before the alarm", "7");
        Next(); Fill("Volume", "65");
        for (int i = 0; i < 5; i++) Onward();
        See("Review, current");
        for (int i = Steps.Length - 2; i >= 0; i--) { Click("BackButton"); See(Steps[i] + ", current"); }
        Click("Full");
        for (int i = 0; i < 8; i++) Onward();
        See("Review, current");
        Next(); vigil.Expect("Set up.");
        Assert.Equal((7, 65), (Saved().Attempts, Saved().AlarmVolume));
    }

    [Fact]
    public void Nothing_is_past_the_PIN_until_there_is_one()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        Next(); See("Monitors, current");
        Click("Step 2 of 10, PIN or password, done");
        Secret("PIN", "", "");
        Click("Step 3 of 10, Monitors");
        See("PIN or password, current");
    }

    private const string Link = "https://discord.com/api/webhooks/123456789012345678/Sec-ret_0123456789";

    [Fact]
    public void Being_shown_how_to_get_alerts_on_Discord()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        for (int i = 0; i < 4; i++) Next();
        See("Get notified, current");
        Click("NotifyStart"); See("OpenDiscord");
        Click("OpenDiscord"); vigil.Expect("TEST: Discord not opened.");
        Click("HaveOne");
        Next(); Next(); Next(); See("SendTest/Send a test (disabled)");
        Next(); See("LinkBox");
        Fill("LinkBox", "https://discord.com/channels/1/2");
        Next(); See("SendTest/Send a test (disabled)");
        Fill("LinkBox", Link);
        Click("SendTest"); vigil.Expect("TEST: alert 'Test' not sent."); See("Arrived");
        Click("Arrived");
        Next(); See("Use another channel");
        More(); Click("It's locked"); Click("@here"); Fill("Call this PC", "The office");
        Next(); See("Camera, current");
        Click("CameraStart"); See("SendPhoto");
        Next(); Next(); Next(); See("Review, current");
        Assert.False(File.Exists(vigil.ConfigFile));
        Next(); vigil.Expect("Set up.");

        var c = Saved();
        Assert.Equal(Link, ConfigStore.ReadAlertUrl(c));
        Assert.Equal((true, false, AlertPing.Here, "The office"), (c.TellLocked, c.TellUnlocked, c.AlertPing, c.AlertName));
        Assert.DoesNotContain("Sec-ret", File.ReadAllText(vigil.ConfigFile));
        Assert.DoesNotContain(vigil.Log.Split('\n'), l => !l.Contains("Drive: ") && l.Contains("Sec-ret"));
    }

    [Fact]
    public void Skipping_out_of_it_leaves_alerts_off()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        for (int i = 0; i < 4; i++) Next();
        Click("NotifyStart"); Next(); Next();
        Click("SkipButton"); See("Camera, current");
        for (int i = 0; i < 3; i++) Onward();
        See("Review, current"); Next(); vigil.Expect("Set up.");
        Assert.Null(Saved().AlertProtected);
    }

    [Fact]
    public void Closing_it_half_way_changes_nothing()
    {
        if (Paths.Elevated) return;
        Begin("Full");
        Secret("PIN", Pin);
        Next(); Next(); See("Wrong tries, current");
        vigil.Drive("close");
        vigil.Gone();
        Assert.False(File.Exists(vigil.ConfigFile));
        vigil.Start("--startup");
        vigil.Gone();
    }

    [Fact]
    public void Settings_ask_for_the_PIN_first()
    {
        if (Paths.Elevated) return;
        Configure();
        vigil.Start("--settings");
        See("GateOpen");
        vigil.Drive("fill Hidden=999999");
        Click("GateOpen");
        Thread.Sleep(1500);
        See("GateOpen");
        Assert.DoesNotContain("Tries before the alarm", vigil.Log);
        vigil.Drive("fill Hidden=" + Pin);
        Click("GateOpen");
        See("Tries before the alarm");
    }

    [Fact]
    public void Wrong_PINs_make_it_wait_even_after_reopening()
    {
        if (Paths.Elevated) return;
        Configure();
        vigil.Start("--settings");
        See("GateOpen");
        for (int i = 0; i < 3; i++) { vigil.Drive("fill Hidden=99999" + i); Click("GateOpen"); Thread.Sleep(900); }
        Restart("--settings");
        See("GateOpen/Open (disabled)");
    }

    [Fact]
    public void A_forgotten_PIN_is_replaced_by_signing_in_to_Windows()
    {
        if (Paths.Elevated) return;
        Configure();
        vigil.Start("--settings");
        See("Forgot");
        Click("Forgot"); See("ForgotGo");
        Click("ForgotNo"); See("Forgot it?");
        Click("Forgot"); Click("ForgotGo");
        vigil.Expect("TEST: LockWorkStation skipped");
        vigil.Expect("Settings opened with a Windows sign-in.");
        See("Tries before the alarm");
    }

    [Fact]
    public void Changes_are_saved_as_they_are_made_and_stay()
    {
        if (Paths.Elevated) return;
        Configure();
        Open();
        Fill("Tries before the alarm", "2"); Fill("Countdown", "120"); Click("Shut down");
        Click("Alarm"); Click("Silent"); Click("Customize alarm"); Click("FlashOff");
        Click("Appearance"); Click("Ember");
        Click("General"); Click("Keep awake"); Click("Lock by itself"); vigil.Expect("TEST: tray wanted.");
        Fill("Keys that lock", "Ctrl+Alt+F12");
        Until(() => Saved().Hotkey == "Ctrl+Alt+F12");

        var c = Saved();
        Assert.Equal(2, c.Attempts);
        Assert.Equal(120, c.CountdownSeconds);
        Assert.Equal(ExpiryAction.ShutDown, c.Expiry);
        Assert.False(c.AlarmSound);
        Assert.False(c.AlarmFlash);
        Assert.Equal("ember", c.Theme);
        Assert.False(c.KeepAwake);
        Assert.True(c.AutoLockMinutes > 0);
        Assert.Equal(PinCheck.Correct, ConfigStore.CheckPin(c, Pin));

        vigil.Process.Kill();
        vigil.Process.WaitForExit();
        Open();
        See("Tries before the alarm = 2");
        Click("Reset to defaults"); Click("Yes");
        Until(() => Saved().Attempts == 3);
        c = Saved();
        Assert.Equal(60, c.CountdownSeconds);
        Assert.Equal(ExpiryAction.LockWindows, c.Expiry);
        Assert.Equal("ember", c.Theme);
        Assert.Equal(PinCheck.Correct, ConfigStore.CheckPin(c, Pin));
    }

    [Fact]
    public void The_alarm_can_be_customized_and_put_back()
    {
        if (Paths.Elevated) return;
        Configure();
        Open("MAIN 0 0 1920 1080;TV 1920 0 3840 2160");
        Click("Alarm"); Click("Customize alarm");
        Click("Choose"); Click("Alarm on monitor 2, TV");
        Fill("Alarm color as a hex value, like #4EC9B0", "#FFD400");
        Click("A second color"); Click("Twice");
        Fill("Headline", "Not yours"); Fill("Message", "Walk away"); Click("Big headline"); Click("Show the countdown"); Click("Words on every monitor");
        Click("Windows says it"); Fill("What Windows says", "Go away"); Click("Spoken");
        Until(() => Saved().CountSound == CountSound.Spoken);

        var c = Saved();
        Assert.Equal(AlarmScreens.Chosen, c.AlarmScreens);
        Assert.Equal(["TV"], c.AlarmMonitors);
        Assert.Equal("#FFD400", c.AlarmColor);
        Assert.True(c.AlarmFlash);
        Assert.NotNull(c.FlashColor);
        Assert.Equal(2, c.FlashesPerSecond);
        Assert.Equal("Not yours", c.AlarmHeadline);
        Assert.Equal("Walk away", c.AlarmMessage);
        Assert.True(c.AlarmBigHeadline && c.AlarmWordsEverywhere && !c.AlarmNumber);
        Assert.Equal(AlarmVoice.Spoken, c.Voice);
        Assert.Equal("Go away", c.VoiceText);

        Click("Reset to defaults"); Click("Yes");
        Until(() => Saved().AlarmColor is null);
        var fresh = new VigilConfig();
        c = Saved();
        Assert.Equal((fresh.AlarmScreens, fresh.FlashesPerSecond, fresh.Voice, fresh.CountSound), (c.AlarmScreens, c.FlashesPerSecond, c.Voice, c.CountSound));
        Assert.Null(c.AlarmHeadline);

        Click("Back to Alarm"); See("Customize alarm");
    }

    [Fact]
    public void Sounds_and_pictures_already_there_can_be_picked()
    {
        if (Paths.Elevated) return;
        Configure();
        foreach (string f in new[] { "sounds", "pictures" }) Directory.CreateDirectory(Path.Combine(vigil.Folder, f));
        File.WriteAllText(Path.Combine(vigil.Folder, "sounds", "horn.mp3"), "not really");
        File.WriteAllText(Path.Combine(vigil.Folder, "pictures", "keep out.png"), "not really");
        Open();
        Click("Alarm"); Click("Customize alarm");
        Fill("Background", "1"); Fill("Alarm sound", Tones.All.Count.ToString());
        Click("CountClip"); Fill("Countdown recording", "1"); Fill("Seconds until zero is heard", "13.85");
        Until(() => Saved().CountClipZero == 13.85);
        var c = Saved();
        Assert.Equal(("keep out.png", "horn.mp3", "horn.mp3"), (c.AlarmPicture, c.AlarmClip, c.CountClip));
        Fill("Seconds until zero is heard", "26");
        Thread.Sleep(600);
        Assert.Equal(13.85, Saved().CountClipZero);
        Assert.DoesNotContain("Unhandled", vigil.Log);
    }

    [Fact]
    public void The_alarm_is_picked_turned_up_and_put_back()
    {
        if (Paths.Elevated) return;
        Configure(c => { c.TellLocked = true; c.Photos = 3; });
        Open();
        Click("Alarm"); Click("Buzzer"); Fill("Volume", "0"); Click("Get louder"); Fill("Silence first", "6");
        Until(() => Saved() is { AlarmDelay: 6, AlarmVolume: 0 });
        var c = Saved();
        Assert.Equal("Buzzer", AlarmPresets.Current(c)?.Name);
        Assert.Equal((0, true), (c.AlarmVolume, c.AlarmRises));
        Click("Reset to defaults"); Click("Yes");
        Until(() => Saved().AlarmVolume == 100);
        c = Saved();
        Assert.Equal(AlarmPresets.All[0], AlarmPresets.Current(c));
        Assert.Equal((false, 0), (c.AlarmRises, c.AlarmDelay));
        Assert.Equal((true, 3), (c.TellLocked, c.Photos));
    }

    [Fact]
    public void A_second_PIN_can_be_added_and_removed()
    {
        if (Paths.Elevated) return;
        Configure();
        Open();
        Click("AddSecond");
        Secret("Second PIN", Pin); Click("SaveSecond");
        Thread.Sleep(1200);
        Assert.Null(Saved().SecondPin);
        Secret("Second PIN", "135791"); Click("SaveSecond");
        Until(() => Saved().SecondPin is not null);
        See("RemoveSecond"); Click("RemoveSecond");
        Until(() => Saved().SecondPin is null);
        Assert.DoesNotContain("135791", vigil.Log);
    }

    [Fact]
    public void What_else_sets_it_off_is_kept()
    {
        if (Paths.Elevated) return;
        Configure();
        Open();
        Click("USB: Alert me"); Click("Unlock without Enter");
        Until(() => Saved() is { OnUsb: TriggerAction.Alert, AutoUnlock: true });
        Click("Reset to defaults"); Click("Yes");
        Until(() => Saved() is { OnUsb: TriggerAction.Nothing, AutoUnlock: false });
    }

    [Fact]
    public void What_monitors_and_the_lock_screen_show_is_kept()
    {
        if (Paths.Elevated) return;
        Configure();
        Directory.CreateDirectory(Path.Combine(vigil.Folder, "pictures"));
        File.WriteAllText(Path.Combine(vigil.Folder, "pictures", "beach.png"), "not really");
        Open("MAIN 0 0 1920 1080;TV 1920 0 3840 2160");
        Click("Monitors"); Click("Monitor 2, TV, blacked out"); Click("Show a picture"); Fill("Picture", "1");
        Until(() => Saved().IdlePicture == "beach.png");
        Assert.Equal(MonitorMode.Picture, Assert.Single(Saved().Monitors, m => m.Id == "TV").Mode);
        Click("Appearance"); Fill("Note", "Out until noon"); Fill("Picture behind the prompt", "1"); Fill("Darken it", "70"); Click("12 hours"); Click("Seconds"); Click("Text 150%");
        Until(() => Saved().TextSize == 150);
        var c = Saved();
        Assert.Equal(("Out until noon", "beach.png", 70), (c.Note, c.Backdrop, c.BackdropDim));
        Assert.Equal((ClockHours.Twelve, true), (c.ClockHours, c.ClockSeconds));
        Assert.DoesNotContain("Unhandled", vigil.Log);
    }

    [Fact]
    public void Where_recordings_go_is_kept()
    {
        if (Paths.Elevated) return;
        Configure();
        Open();
        Click("Camera"); Click("On"); See("Which camera");
        Click("90 days");
        Until(() => Saved() is { CameraOn: true, KeepDays: 90 });
        Click("Reset to defaults"); Click("Yes");
        Until(() => Saved() is { CameraOn: false, KeepDays: 0 });
    }

    [Fact]
    public void A_saved_alert_link_is_only_shown_masked()
    {
        if (Paths.Elevated) return;
        Configure();
        Open();
        Click("Alerts"); Fill("Alert link", "https://ntfy.sh/my-secret-topic");
        Until(() => ConfigStore.ReadAlertUrl(Saved()) == "https://ntfy.sh/my-secret-topic");
        Click("General"); Click("Alerts"); See("https://ntfy.sh/••••••••");
        Assert.DoesNotContain("secret-topic", vigil.Log.Split('\n').Last(l => l.Contains(" | ")));
        Click("Test"); vigil.Expect("TEST: alert 'Test' not sent.");
        Click("Someone gets it wrong"); Fill("The alarm message", "Come quick");
        Until(() => Saved() is { TellWrongTry: true, AlertText: "Come quick" });
        Click("RemoveLink"); Until(() => Saved().AlertProtected is null);
        Assert.True(Saved().TellWrongTry);
        Click("ShowHow"); See("OpenDiscord");
        Click("Back to Alerts"); See("ShowHow");
    }

    [Theory, InlineData("0"), InlineData("11"), InlineData(""), InlineData("999999999999")]
    public void A_number_out_of_range_is_never_saved(string number)
    {
        if (Paths.Elevated) return;
        Configure();
        Open();
        Fill("Tries before the alarm", number);
        Thread.Sleep(1000);
        Assert.Equal(3, Saved().Attempts);
    }

    [Fact]
    public void The_countdown_cannot_go_under_30_seconds()
    {
        if (Paths.Elevated) return;
        Configure(c => c.CountdownSeconds = 60);
        Open();
        Fill("Countdown", "5");
        Until(() => Saved().CountdownSeconds == 30);
    }

    [Fact]
    public void The_PIN_can_be_changed()
    {
        if (Paths.Elevated) return;
        Configure(c => c.Credential = CredentialKind.Password);
        Open();
        Click("ChangeButton");
        Click("PIN");
        Secret("PIN", "975311");
        Click("SaveSecret");
        vigil.Expect("PIN changed.");
        var c = Saved();
        Assert.Equal(CredentialKind.Pin, c.Credential);
        Assert.Equal(PinCheck.Correct, ConfigStore.CheckPin(c, "975311"));
        Assert.Equal(PinCheck.Wrong, ConfigStore.CheckPin(c, Pin));
    }

    [Fact]
    public void Opening_it_twice_opens_one()
    {
        if (Paths.Elevated) return;
        Configure();
        vigil.Start("--settings");
        See("GateOpen");
        using var second = vigil.Again("--settings");
        Assert.True(second.WaitForExit(5000));
        Assert.False(vigil.Process.HasExited);
    }

    private static readonly string[] Steps = ["Welcome", "PIN or password", "Monitors", "Wrong tries", "Alarm", "Get notified", "Camera", "Look", "Locking", "Review"];

    private void Begin(string way, string? monitors = null)
    {
        vigil.Start("", monitors: monitors);
        See("Welcome, current");
        Click(way);
        See("PIN or password, current");
    }

    private void Onward()
    {
        string now = Now();
        Click(now.Contains("NextButton") ? "NextButton" : now.Contains("NotifySkip") ? "NotifySkip" : "CameraSkip");
    }

    private void More() => Click("More options");

    private void Configure(Action<VigilConfig>? change = null)
    {
        var c = new VigilConfig { Onboarded = true };
        ConfigStore.SetSecret(c, CredentialKind.Pin, Pin);
        change?.Invoke(c);
        File.WriteAllText(vigil.ConfigFile, ConfigStore.ToJson(c));
    }

    private void Open(string? monitors = null)
    {
        vigil.Start("--settings", monitors: monitors);
        See("GateOpen");
        vigil.Drive("fill Hidden=" + Pin);
        Click("GateOpen");
        See("Tries before the alarm");
    }

    private void Restart(string arguments, string? monitors = null)
    {
        vigil.Process.Kill();
        vigil.Process.WaitForExit();
        vigil.Start(arguments, monitors: monitors);
    }

    private VigilConfig Saved() => ConfigStore.Parse(File.ReadAllText(vigil.ConfigFile));

    private void Next() => Click("NextButton");

    private void Click(string what)
    {
        vigil.Drive("click " + what);
        Thread.Sleep(250);
    }

    private void Fill(string box, string text)
    {
        vigil.Drive($"fill {box}={text}");
        Thread.Sleep(500);
    }

    private void Secret(string kind, string first, string? again = null)
    {
        vigil.Drive($"fill {kind}={first}");
        vigil.Drive($"fill {kind} again={again ?? first}");
        Thread.Sleep(200);
    }

    private string Now()
    {
        string[] Seen() => [.. vigil.Log.Split('\n').Where(l => l.Contains("Drive: ") && l.Contains(" | "))];
        int before = Seen().Length;
        vigil.Drive("dump");
        for (int i = 0; i < 60; i++)
        {
            Thread.Sleep(30);
            if (Seen() is var now && now.Length > before) return now[^1];
        }
        return "";
    }

    private void See(string text)
    {
        for (int i = 0; i < 60; i++)
        {
            if (Now().Contains(text)) return;
            Thread.Sleep(50);
        }
        Assert.Fail($"Never saw \"{text}\". The log:\n{vigil.Log}");
    }

    private void Until(Func<bool> met)
    {
        for (int i = 0; i < 60; i++)
        {
            try { if (met()) return; } catch (IOException) { }
            Thread.Sleep(50);
        }
        Assert.Fail("Never happened. The log:\n" + vigil.Log);
    }
}
