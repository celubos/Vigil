using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public sealed class LockTests : IDisposable
{
    private const string Pin = "246810", Password = "Correct horse 9!";
    private readonly Runner vigil = new();

    private string Log => vigil.Log;

    public void Dispose() => vigil.Dispose();

    [Fact]
    public void The_right_PIN_unlocks() => Run(New(), () =>
    {
        Type(Pin);
        Enter();
        Expect("Unlocking: correct PIN");
        Gone();
    });

    [Fact]
    public void The_right_password_unlocks_and_a_wrong_one_does_not() => Run(New(CredentialKind.Password), () =>
    {
        Type(Password.ToLowerInvariant());
        Enter();
        Expect("Wrong PIN entered (1).");
        Thread.Sleep(1300);
        Type(Password);
        Enter();
        Expect("Unlocking: correct PIN");
        Gone();
    });

    [Fact]
    public void Mistakes_that_are_not_a_PIN_never_count() => Run(New(c => c.Attempts = 1), () =>
    {
        Type("12345"); Enter();
        Key("Key"); Type("999999"); Enter();
        Enter();
        Type("999999"); Key("Escape");
        Type("2468109"); Key("Backspace"); Key("Quiet"); Enter();
        Expect("Unlocking: correct PIN");
        Assert.DoesNotContain("Wrong PIN", Log);
        Assert.DoesNotContain("Countdown", Log);
        Gone();
    });

    [Fact]
    public void Far_too_much_typing_is_harmless() => Run(New(CredentialKind.Password), () =>
    {
        Type(new string('x', 500)); Enter();
        Expect("Wrong PIN entered (1).");
        Thread.Sleep(1300);
        Type(Password); Enter();
        Expect("Unlocking: correct PIN");
    });

    [Fact]
    public void A_PIN_changed_while_locked_works_and_the_old_one_stops()
    {
        Run(New(), () =>
        {
            Save(New(pin: "975311"));
            Type(Pin); Enter();
            Expect("Wrong PIN entered (1).");
            Thread.Sleep(1300);
            Type("975311"); Enter();
            Expect("Unlocking: correct PIN");
        });
    }

    [Fact]
    public void Switching_to_a_password_while_locked_waits_for_the_next_lock() => Run(New(), () =>
    {
        Save(New(CredentialKind.Password));
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
    });

    [Fact]
    public void The_countdown_waits_for_as_many_wrong_tries_as_chosen() => Run(New(c => c.Attempts = 3), () =>
    {
        Wrong(1);
        Thread.Sleep(1300);
        Wrong(2);
        Thread.Sleep(1300);
        Assert.DoesNotContain("Countdown started", Log);
        Wrong(3);
        Expect("Countdown started");
    });

    [Fact]
    public void One_wrong_try_is_enough_if_chosen() => Run(New(c => c.Attempts = 1), () =>
    {
        Wrong(1);
        Expect("Countdown started");
    });

    [Fact]
    public void The_right_PIN_stops_the_countdown() => Run(New(c => { c.Attempts = 1; c.Expiry = ExpiryAction.ShutDown; }), () =>
    {
        Wrong(1);
        Expect("Countdown started (4 s");
        Thread.Sleep(1300);
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
        Gone();
        Assert.DoesNotContain("Countdown expired", Log);
        Assert.DoesNotContain("Shutdown requested", Log);
    });

    [Fact]
    public void The_countdown_lasts_as_long_as_chosen() => Run(New(c => { c.Attempts = 1; c.CountdownSeconds = 75; }), () =>
    {
        Wrong(1);
        Expect("Countdown started (75 s, then LockWindows)");
        Expect("Count 74");
    }, countdown: null);

    [Fact]
    public void At_zero_Windows_locks() => Run(New(c => { c.Attempts = 1; c.Expiry = ExpiryAction.LockWindows; }), () =>
    {
        Wrong(1);
        Expect("Countdown expired.", 12);
        Expect("TEST: LockWorkStation skipped");
        Gone(12);
        Assert.DoesNotContain("Shutdown requested", Log);
        Assert.DoesNotContain("Sign-out requested", Log);
    });

    [Fact]
    public void At_zero_it_signs_out() => Run(New(c => { c.Attempts = 1; c.Expiry = ExpiryAction.SignOut; }), () =>
    {
        Wrong(1);
        Expect("TEST: sign-out skipped", 20);
        Gone(12);
        Assert.DoesNotContain("Shutdown requested", Log);
    });

    [Fact]
    public void At_zero_it_shuts_down() => Run(New(c => { c.Attempts = 1; c.Expiry = ExpiryAction.ShutDown; }), () =>
    {
        Wrong(1);
        Expect("TEST: shutdown skipped", 20);
        Gone(12);
        Assert.DoesNotContain("Sign-out requested", Log);
    });

    [Fact]
    public void At_zero_it_can_just_keep_going() => Run(New(c => { c.Attempts = 1; c.Expiry = ExpiryAction.KeepAlarm; }), () =>
    {
        Wrong(1);
        Expect("Countdown expired.", 12);
        Thread.Sleep(3000);
        Assert.DoesNotContain("requested", Log);
        Assert.Single(Log.Split("Countdown expired.")[1..]);
        Assert.False(vigil.Process.HasExited);
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
        Gone();
    });

    [Fact]
    public void Ctrl_Alt_Del_at_zero_does_not_start_zero_again() => Run(New(c => { c.Attempts = 1; c.Expiry = ExpiryAction.ShutDown; }), () =>
    {
        Wrong(1);
        Expect("Countdown expired.", 12);
        Drive("secure");
        Expect("Tamper: ");
        Expect("TEST: shutdown skipped", 10);
        Gone(12);
        Assert.Single(Log.Split("Countdown expired.")[1..]);
        Assert.Single(Log.Split("Shutdown requested")[1..]);
    });

    [Theory, InlineData(ExpiryActionShutDown), InlineData(ExpiryActionSignOut)]
    public void Signing_in_to_Windows_at_zero_stops_what_was_coming(int expiry) => Run(New(c => { c.Attempts = 1; c.Expiry = (ExpiryAction)expiry; }), () =>
    {
        Wrong(1);
        Expect("Countdown expired.", 12);
        Drive("secure");
        Drive("signin");
        Expect("Unlocking: Windows sign-in");
        Gone(12);
        Assert.DoesNotContain("requested: wrong PIN", Log);
    });

    private const int ExpiryActionSignOut = (int)ExpiryAction.SignOut, ExpiryActionShutDown = (int)ExpiryAction.ShutDown;

    [Fact]
    public void Ctrl_Alt_Del_and_a_Windows_sign_in_always_end_it() => Run(New(), () =>
    {
        Drive("secure");
        Expect("TEST: LockWorkStation skipped");
        Drive("signin");
        Expect("Unlocking: Windows sign-in");
        Gone(12);
    });

    [Fact]
    public void And_during_the_countdown() => Run(New(c => { c.Attempts = 1; c.Expiry = ExpiryAction.ShutDown; c.CountdownSeconds = 60; }), () =>
    {
        Wrong(1);
        Expect("Countdown started");
        Drive("secure");
        Drive("signin");
        Expect("Unlocking: Windows sign-in");
        Gone(12);
        Assert.DoesNotContain("Countdown expired", Log);
        Assert.DoesNotContain("Shutdown requested", Log);
    }, countdown: null);

    [Fact]
    public void Any_key_wakes_it_without_counting() => Run(New(), () =>
    {
        Key("Key");
        Expect("Woken by input.");
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
        Gone();
    });

    [Fact]
    public void Windows_own_lock_gets_the_keyboard_and_mouse()
    {
        using var sentinel = new Sentinel();
        nint enter = System.Runtime.InteropServices.Marshal.AllocHGlobal(64);
        for (int i = 0; i < 64; i++) System.Runtime.InteropServices.Marshal.WriteByte(enter, i, 0);
        System.Runtime.InteropServices.Marshal.WriteInt32(enter, 0x0D);
        nint Press() => sentinel.OnKeyboard(0, 0x0100, enter);
        nint Click() => sentinel.OnMouse(0, 0x0201, enter);
        sentinel.Arm();
        Assert.Equal((1, 1), (Press(), Click()));
        sentinel.Look(null);
        Assert.Equal((1, 1), (Press(), Click()));
        sentinel.Look(true);
        Assert.Equal((0, 0), (Press(), Click()));
        sentinel.Look(null);
        Assert.Equal((0, 0), (Press(), Click()));
        sentinel.Look(false);
        Assert.Equal((1, 1), (Press(), Click()));
    }

    [Fact]
    public void Unlocking_without_Enter() => Run(New(c => c.AutoUnlock = true), () =>
    {
        Type(Pin);
        Expect("Unlocking: correct PIN");
        Gone();
    });

    [Fact]
    public void A_longer_second_PIN_is_not_cut_off() => Run(Alerting(c => { c.AutoUnlock = true; c.Attempts = 1; ConfigStore.SetSecond(c, Pin + "1357"); }), () =>
    {
        Type(Pin + "1357"); Enter();
        Expect("TEST: alert 'Second PIN used' not sent.");
        Gone(20);
        Assert.DoesNotContain("Wrong PIN", Log);
    });

    [Fact]
    public void It_can_be_locked_again_right_after_unlocking() => Run(New(), () =>
    {
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
        using var again = vigil.Again("--lock");
        try
        {
            for (int i = 0; i < 200 && Log.Split("Locked:").Length < 3; i++) Thread.Sleep(100);
            Assert.Equal(3, Log.Split("Locked:").Length);
        }
        finally { if (!again.WaitForExit(15_000)) again.Kill(entireProcessTree: true); }
    });

    [Fact]
    public void The_second_PIN_unlocks_and_tells_the_owner() => Run(Alerting(c => ConfigStore.SetSecond(c, "135799")), () =>
    {
        Type("135799"); Enter();
        Expect("Unlocking: correct PIN");
        Expect("TEST: alert 'Second PIN used' not sent.");
        Gone(20);
        Assert.DoesNotContain("Wrong PIN", Log);
    });

    [Theory, InlineData("usb"), InlineData("unplugged")]
    public void Something_else_can_set_off_the_alarm(string what) => Run(Alerting(c => c.OnUsb = c.OnUnplugged = TriggerAction.Alarm), () =>
    {
        Drive(what);
        Expect("Countdown started");
        Expect(what == "usb" ? "TEST: alert 'USB plugged in'" : "TEST: alert 'Charger unplugged'");
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
    }, countdown: 20);

    [Fact]
    public void Or_only_send_an_alert() => Run(Alerting(c => c.OnUsb = TriggerAction.Alert), () =>
    {
        Drive("unplugged");
        Drive("usb");
        Expect("TEST: alert 'USB plugged in' not sent.");
        Assert.DoesNotContain("Countdown started", Log);
        Assert.DoesNotContain("Charger", Log);
    });

    [Fact]
    public void The_owner_hears_what_they_asked_to() => Run(Alerting(c => { c.TellLocked = c.TellUnlocked = c.TellWrongTry = c.TellTouched = true; }), () =>
    {
        Expect("TEST: alert 'Locked' not sent.");
        Thread.Sleep(3500);
        Wrong(1);
        Expect("TEST: alert 'Someone's there' not sent.");
        Expect("TEST: alert 'Wrong PIN' not sent.");
        Thread.Sleep(1300);
        Type(Pin); Enter();
        Expect("TEST: alert 'Unlocked' not sent.");
        Gone();
    });

    [Fact]
    public void And_nothing_they_did_not() => Run(Alerting(), () =>
    {
        Wrong(1);
        Thread.Sleep(1300);
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
        Gone();
        Assert.DoesNotContain("TEST: alert", Log);
    });

    private static VigilConfig Alerting(Action<VigilConfig>? change = null) => New(c =>
    {
        ConfigStore.WriteAlertUrl(c, "https://example.com/hook");
        change?.Invoke(c);
    });

    private const string Three = "MAIN 0 0 1920 1080;LEFT -1280 0 1280 1024;TV 1920 0 3840 2160";

    [Fact]
    public void Every_monitor_is_covered() => Run(New(), () =>
    {
        Expect("Locked: 3 displays covered; guard");
        Covers("LEFT; MAIN*; TV");
    }, monitors: Three);

    [Fact]
    public void A_monitor_can_be_left_alone_and_the_prompt_moved() => Run(New(c =>
    {
        c.PromptMonitor = "TV";
        c.Monitors = [new() { Id = "LEFT", Mode = MonitorMode.Leave }];
    }), () =>
    {
        Expect("Locked: 2 displays covered, 1 left visible; guard");
        Covers("LEFT~; MAIN; TV*");
    }, monitors: Three);

    [Fact]
    public void The_prompts_monitor_is_covered_whatever_was_chosen() => Run(New(c =>
        c.Monitors = [.. new[] { "MAIN", "LEFT", "TV" }.Select(id => new MonitorSetting { Id = id, Mode = MonitorMode.Leave })]), () =>
    {
        Covers("LEFT~; MAIN*; TV~");
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
    }, monitors: Three);

    [Fact]
    public void A_monitor_can_show_a_clock_or_a_picture() => Run(New(c =>
    {
        Directory.CreateDirectory(Path.Combine(vigil.Folder, "pictures"));
        File.WriteAllBytes(Path.Combine(vigil.Folder, "pictures", "dot.png"), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        c.IdlePicture = "dot.png";
        c.Note = "Back at 3";
        c.Monitors = [new() { Id = "LEFT", Mode = MonitorMode.Clock }, new() { Id = "MAIN", Mode = MonitorMode.Clock }, new() { Id = "TV", Mode = MonitorMode.Picture }];
        c.Attempts = 1;
    }), () =>
    {
        Expect("Locked: 3 displays covered; guard");
        Covers("LEFT+; MAIN*+; TV+");
        Wrong(1);
        Expect("Countdown started");
        Covers("LEFT+!; MAIN*+; TV+!");
        Thread.Sleep(1300);
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
    }, countdown: 30, monitors: Three);

    [Fact]
    public void A_picture_that_is_gone_leaves_it_black() => Run(New(c => { c.IdlePicture = "gone.png"; c.Backdrop = "gone.png"; c.Monitors = [new() { Id = "TV", Mode = MonitorMode.Picture }]; }), () =>
    {
        Covers("LEFT; MAIN*; TV");
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
    }, monitors: Three);

    [Fact]
    public void Monitors_can_come_and_go() => Run(New(c => c.PromptMonitor = "TV"), () =>
    {
        Covers("LEFT; MAIN; TV*");
        Drive("monitors MAIN 0 0 1920 1080");
        Covers("MAIN*");
        Drive("monitors MAIN 0 0 1920 1080;NEW 1920 0 2560 1440;TV 0 1080 3840 2160");
        Covers("MAIN; NEW; TV*");
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
        Gone();
    }, monitors: Three);

    [Theory]
    [InlineData("All", "LEFT!; MAIN*; TV!"), InlineData("Main", "LEFT; MAIN*; TV"), InlineData("Chosen", "LEFT; MAIN*; TV!")]
    public void The_alarm_shows_where_it_was_told_to(string screens, string expected) => Run(New(c =>
    {
        c.Attempts = 1;
        c.AlarmScreens = Enum.Parse<AlarmScreens>(screens);
        c.AlarmMonitors = ["tv"];
    }), () =>
    {
        Wrong(1);
        Expect("Countdown started");
        Covers(expected);
    }, monitors: Three);

    [Fact]
    public void Nothing_wrong_with_the_owners_files_stops_the_lock() => Run(New(c =>
    {
        c.Attempts = 1;
        c.AlarmSound = true;
        Directory.CreateDirectory(Path.Combine(vigil.Folder, "sounds"));
        Directory.CreateDirectory(Path.Combine(vigil.Folder, "pictures"));
        File.WriteAllText(Path.Combine(vigil.Folder, "sounds", "broken.mp3"), "this isn't a sound");
        File.WriteAllText(Path.Combine(vigil.Folder, "pictures", "broken.png"), "this isn't a picture");
        c.AlarmClip = c.VoiceClip = "broken.mp3";
        c.Voice = AlarmVoice.Clip;
        (c.CountSound, c.CountClip) = (CountSound.Clip, "missing.mp3");
        c.AlarmPicture = "broken.png";
        c.AlarmBigHeadline = c.AlarmWordsEverywhere = true;
        c.FlashesPerSecond = 2;
        c.FlashColor = "#FFEE00";
    }), () =>
    {
        Wrong(1);
        Expect("Countdown started");
        Expect("Alarm sound: ", 8);
        Thread.Sleep(1500);
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
        Gone();
        Assert.DoesNotContain("Unhandled", Log);
        Assert.DoesNotContain("Tamper", Log);
    }, countdown: 30, monitors: Three);

    [Fact]
    public void A_recording_never_ends_the_countdown_early() => Run(New(c =>
    {
        c.Attempts = 1;
        c.AlarmSound = true;
        c.Expiry = ExpiryAction.KeepAlarm;
        string sounds = Directory.CreateDirectory(Path.Combine(vigil.Folder, "sounds")).FullName;
        File.WriteAllBytes(Path.Combine(sounds, "count.wav"), Silence(2));
        File.WriteAllText(Path.Combine(sounds, "count.json"), "[[13, 0.1], [0, 0.5]]");
        (c.CountSound, c.CountClip) = (CountSound.Clip, "count.wav");
    }), () =>
    {
        Wrong(1);
        Expect("Countdown started");
        var since = System.Diagnostics.Stopwatch.StartNew();
        Expect("Countdown expired.", 16);
        Assert.InRange(since.Elapsed.TotalSeconds, 7, 11);
    }, countdown: 8);

    private static byte[] Silence(int seconds)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        int size = seconds * 8000 * 2;
        w.Write("RIFF"u8); w.Write(36 + size); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(size); w.Write(new byte[size]);
        return m.ToArray();
    }

    [Fact]
    public void Trying_the_alarm_is_only_a_try() => Run(New(c => { c.AlarmSound = false; c.Expiry = ExpiryAction.ShutDown; c.CameraOn = true; }), () =>
    {
        Expect("Countdown started");
        Gone(25);
        Assert.Contains("TEST: time limit reached.", Log);
        Assert.DoesNotContain("Guard started", Log);
        Assert.DoesNotContain("requested", Log);
    }, arguments: "--try-alarm", countdown: null);

    [Fact]
    public void Esc_ends_it() => Run(New(), () =>
    {
        Expect("Countdown started");
        Key("Escape");
        Expect("Unlocking: just a try");
        Gone();
    }, arguments: "--try-alarm", countdown: null);

    [Fact]
    public void The_prompt_goes_dark_again_by_itself() => Run(New(c => c.IdleSeconds = 5), () =>
    {
        Thread.Sleep(1000);
        Key("Pointer");
        Expect("Woken by input.");
        Expect("No input for 5 s; back to black.", 9);
        Type(Pin); Enter();
        Expect("Unlocking: correct PIN");
    });

    [Fact]
    public void Killing_the_lock_hands_over_to_Windows() => Run(New(), () =>
    {
        Expect("Guard started for");
        Thread.Sleep(500);
        vigil.Process.Kill();
        Expect("Guard taking over: Vigil got killed or crashed.", 10);
        Expect("TEST: LockWorkStation skipped", 10);
    });

    [Fact]
    public void A_try_ends_by_itself_and_never_counts_down() => Run(New(c => c.Attempts = 1), () =>
    {
        Type("999999"); Enter();
        Expect("Wrong PIN entered (1).");
        Assert.DoesNotContain("Guard started", Log);
        Gone(30);
        Assert.Contains("TEST: time limit reached.", Log);
        Assert.DoesNotContain("Countdown started", Log);
    }, arguments: "--try");

    [Fact]
    public void Without_a_PIN_nothing_locks_at_sign_in()
    {
        if (Paths.Elevated) return;
        Start("--startup", new VigilConfig());
        Gone();
        Assert.DoesNotContain("Locked:", Log);
    }

    [Fact]
    public void A_PIN_that_cannot_be_read_never_locks_anyone_out()
    {
        if (Paths.Elevated) return;
        Start("", New(c => c.Pin!.Hash = Convert.ToBase64String(new byte[230])));
        Expect("Not locking: the saved PIN can't be read.");
        Expect("TEST: LockWorkStation skipped");
        Gone();
        Assert.DoesNotContain("Locked:", Log);
    }

    [Fact]
    public void Someones_own_settings_still_lock()
    {
        if (Paths.Elevated || Environment.GetEnvironmentVariable("VIGIL_CHECK_CONFIG") is not { Length: > 0 } file) return;
        var c = ConfigStore.Parse(File.ReadAllText(file));
        Assert.True(ConfigStore.PinReadable(c));
        c.AlertProtected = null;
        Start("", null, ConfigStore.ToJson(c));
        Expect("Locked:", 15);
        Drive("secure");
        Drive("signin");
        Expect("Unlocking: Windows sign-in");
        Gone(12);
    }

    private static VigilConfig New(Action<VigilConfig>? change = null) => New(CredentialKind.Pin, Pin, change);
    private static VigilConfig New(string pin) => New(CredentialKind.Pin, pin, null);
    private static VigilConfig New(CredentialKind kind) => New(kind, kind == CredentialKind.Pin ? Pin : Password, null);

    private static VigilConfig New(CredentialKind kind, string secret, Action<VigilConfig>? change)
    {
        var c = new VigilConfig { Onboarded = true, AlarmSound = false };
        ConfigStore.SetSecret(c, kind, secret);
        change?.Invoke(c);
        return c;
    }

    private void Run(VigilConfig config, Action then, string arguments = "", int? countdown = 4, string? monitors = null)
    {
        if (Paths.Elevated) return;
        Start(arguments, config, countdown: countdown, monitors: monitors);
        Expect("Locked:", 15);
        then();
    }

    private void Save(VigilConfig config) => File.WriteAllText(vigil.ConfigFile, ConfigStore.ToJson(config));

    private void Start(string arguments, VigilConfig? config, string? json = null, int? countdown = 4, string? monitors = null)
    {
        File.WriteAllText(vigil.ConfigFile, json ?? ConfigStore.ToJson(config!));
        vigil.Start(arguments, countdown, monitors);
    }

    private void Drive(string line) => vigil.Drive(line);
    private void Type(string text) => Drive("type " + text);
    private void Key(string kind) => Drive("key " + kind);
    private void Enter() => Key("Enter");

    private void Wrong(int nth)
    {
        Type("999999");
        Enter();
        Expect($"Wrong PIN entered ({nth}).");
    }

    private void Covers(string expected)
    {
        Drive("covers");
        Expect("Covers: " + expected + "\r\n");
    }

    private void Expect(string text, int seconds = 6) => vigil.Expect(text, seconds);
    private void Gone(int seconds = 8) => vigil.Gone(seconds);
}
