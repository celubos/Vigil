using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Vigil.Core;
using Vigil.Views;
using TriggerAction = Vigil.Core.TriggerAction;

namespace Vigil;

internal sealed class LockController
{
    private enum Phase { Arming, Dark, Awake, Countdown, Final, WindowsLocked, Unlocking }

    private readonly object gate = new();
    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    private readonly VigilConfig config;
    private readonly string? alertUrl;
    private readonly PanelPower panels;
    private readonly Sentinel sentinel;
    private readonly bool words;
    private readonly List<CoverWindow> covers = new();
    private readonly char[] pin = new char[ConfigStore.MaxPasswordLength];
    private readonly long startedAt = Environment.TickCount64;
    private readonly uint ownPid = (uint)Environment.ProcessId;
    private readonly Siren siren;
    internal static readonly string PromptEvent = @"Local\Vigil-show-prompt" + TestMode.Suffix;
    private EventWaitHandle? promptEvent;

    private static readonly string LeavingEvent = @"Local\Vigil-leaving" + TestMode.Suffix;
    private EventWaitHandle? leaving;

    internal static bool Leaving
    {
        get
        {
            if (!EventWaitHandle.TryOpenExisting(LeavingEvent, out var e)) return false;
            e.Dispose();
            return true;
        }
    }

    internal event Action? Freed;
    private RegisteredWaitHandle? promptWait;
    private bool remotePrompt;
    private bool spoiled;
    private long lastPointerHide;
    private Camera? camera;
    private bool sideWoken;
    private int lastAlarmSecond = int.MaxValue;
    private bool lastStretch, expired;
    private long lastWrongAt, lastTouched, lastPlugged;
    private readonly Triggers triggers = new();

    private volatile Phase phase = Phase.Arming;
    private List<DisplayInfo> displays = new();
    private string layout = "";
    private CoverWindow? stageWindow;
    private StageView? stage;
    private GuardLink? link;
    private Process? guard;
    private DispatcherTimer? tick, upkeep;
    private int pinLength, wrongTries;
    private bool verifying;
    private long inputBlockedUntil, lastInput, foreignSince, lastReclaim, lastClock;
    private DateTime? deadline;
    private DateTime latestZero;
    private bool sawSessionLocked;
    private bool remoteActive;
    private long uacUntil;

    internal LockController(VigilConfig config)
    {
        this.config = config;
        siren = new Siren(config);
        _ = Speech.PrepareAsync(config);
        words = config.Credential == CredentialKind.Password;
        sentinel = new Sentinel(words, config.Keyboard);
        alertUrl = TestMode.Trying ? null : ConfigStore.ReadAlertUrl(config);
        Alerts.Use(config);
        panels = new PanelPower(d => Displays.ModeFor(config, d) == MonitorMode.PowerOff);
    }

    internal void Start()
    {
        Log.Write("Lock starting." + (TestMode.On ? " (test mode)" : ""));
        if (config.KeepAwake && !Power.KeepAwake(displays: true)) Log.Write("SetThreadExecutionState failed.");

        sentinel.Input += e => ui.BeginInvoke(() => OnInput(e));
        sentinel.SecureDesktop += OnSecureDesktop;
        sentinel.SessionLockChanged += OnSessionLockChanged;
        sentinel.Tick += OnSentinelTick;
        Remote.Allowed = true;
        Remote.Start(config.RemoteControl);
        sentinel.Start();
        sentinel.Arm();

        displays = Displays.Enumerate();
        layout = Displays.Layout(displays);
        BuildCovers();
        Pointer.Hide();

        link = GuardLink.Create();
        link.Phase = GuardPhase.Armed;
        link.Beat = Environment.TickCount64;
        guard = TestMode.Trying ? null : Guard.Spawn(link);

        tick = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, (_, _) => OnTick(), ui);
        upkeep = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Normal, (_, _) => OnUpkeep(), ui);
        tick.Start();
        upkeep.Start();
        promptEvent = new EventWaitHandle(false, EventResetMode.AutoReset, PromptEvent);
        promptWait = ThreadPool.RegisterWaitForSingleObject(promptEvent, (_, _) => ui.BeginInvoke(ShowRemotePrompt), null, Timeout.Infinite, executeOnlyOnce: false);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => ui.BeginInvoke(OnDisplaysChanged);

        TestDrive.Run(Drive);

        triggers.PluggedIn += OnPluggedIn;
        triggers.Unplugged += () => React(config.OnUnplugged, "Charger unplugged", "Someone unplugged your PC's charger while it was locked.");
        triggers.Start(config);
        if (!TestMode.Trying) _ = Task.Run(() => { Recordings.Tidy(config, DateTime.Now); Recordings.Sweep(config, DateTime.UtcNow); });
        if (config.TellLocked) _ = Alerts.SendAsync(alertUrl, "Locked", "Your PC is locked.", urgent: false);

        foreach (var d in displays.Where(d => !IsPrompt(d))) panels.Request(d, on: false);
        EnsureForeground();
        stage!.ShowLockIn(() => { if (phase == Phase.Arming) GoDark(); });
        if (TestMode.TryingAlarm) ui.BeginInvoke(TryAlarm);
        int seen = covers.Count(c => c.SeeThrough);
        Log.Write($"Locked: {covers.Count - seen} displays covered{(seen > 0 ? $", {seen} left visible" : "")}; guard {(guard is null ? "missing" : "pid " + guard.Id)}.");
    }

    private void BuildCovers()
    {
        var prompt = Displays.PromptFor(config, displays);
        foreach (var d in displays)
        {
            CoverWindow w = d == prompt ? MakeStage(d) : MakeCover(d);
            covers.Add(w);
            w.Show();
        }
    }

    private CoverWindow MakeCover(DisplayInfo d)
    {
        var mode = Displays.ModeFor(config, d);
        var w = new CoverWindow(d, seeThrough: mode == MonitorMode.Leave);
        w.Idle(IdleView.For(config, mode));
        return w;
    }

    private async void TryAlarm()
    {
        await Task.WhenAny(Speech.PrepareAsync(config), Task.Delay(3000));
        if (phase is Phase.Unlocking) return;
        Wake();
        StartCountdown();
    }

    private bool Joins(CoverWindow w) => w != stageWindow && !w.SeeThrough && Displays.AlarmOn(config, w.Display);

    private bool IsPrompt(DisplayInfo d) => stageWindow?.Display.Id == d.Id;

    private CoverWindow MakeStage(DisplayInfo d)
    {
        stage = new StageView(config);
        stage.Fit(d.Bounds);
        stageWindow = new CoverWindow(d) { Content = stage, ShowActivated = true };
        stageWindow.Idle(IdleView.For(config, Displays.ModeFor(config, d)), stage);
        return stageWindow;
    }

    private void OnInput(InputEvent e)
    {
        if (phase is Phase.WindowsLocked or Phase.Unlocking or Phase.Final) return;
        lastInput = Environment.TickCount64;
        if (phase is Phase.Dark or Phase.Arming)
        {
            bool dark = phase == Phase.Dark;
            Wake();
            Log.Write("Wake source: " + e.Kind + ".");
            if (dark && config.TellTouched && Environment.TickCount64 - lastTouched > 60_000)
            {
                lastTouched = Environment.TickCount64;
                _ = Alerts.SendAsync(alertUrl, "Someone's there", "Something on your PC was touched.", urgent: false);
            }
            if (e.Kind is not (InputKind.Digit or InputKind.Char)) return;
        }
        if (verifying || Environment.TickCount64 < inputBlockedUntil) return;

        switch (e.Kind)
        {
            case InputKind.Digit or InputKind.Char when pinLength < pin.Length:
                pin[pinLength++] = e.Text;
                stage!.SetEntered(pinLength);
                if (phase == Phase.Awake) stage.SetHint("");
                if (!spoiled && pinLength == config.UnlocksAt) _ = Submit();
                break;
            case InputKind.Backspace when spoiled:
                ClearPin();
                break;
            case InputKind.Backspace when pinLength > 0:
                pin[--pinLength] = '\0';
                stage!.SetEntered(pinLength);
                break;
            case InputKind.Escape when TestMode.TryingAlarm:
                _ = Unlock("just a try");
                break;
            case InputKind.Escape:
                if (remotePrompt && pinLength == 0 && deadline is null) { GoDark(); break; }
                ClearPin();
                break;
            case InputKind.Key when !words:
                spoiled = true;
                break;
            case InputKind.Enter when spoiled:
                ClearPin();
                if (phase == Phase.Awake) stage!.SetHint("Digits only");
                break;
            case InputKind.Enter:
                _ = Submit();
                break;
        }
        if (words) stage!.SetCapsLock(sentinel.CapsLock);
    }

    private void ShowRemotePrompt()
    {
        if (phase is not (Phase.Dark or Phase.Awake) || !Remote.Active) return;
        Log.Write("Opened over RustDesk: showing the PIN prompt there.");
        remotePrompt = true;
        Remote.Allowed = false;
        ClearPin();
        foreach (var w in covers) { w.ClickThrough(false); w.HideFromCapture(false); }
        lastInput = Environment.TickCount64;
        if (phase == Phase.Dark) Wake();
        EnsureForeground();
        _ = Task.Delay(700).ContinueWith(_ => ui.BeginInvoke(() =>
        {
            if (!remotePrompt || deadline is not null || phase != Phase.Awake) return;
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
            if (pid == ownPid) return;
            Log.Write("Could not bring the PIN prompt to the front; going back.");
            GoDark();
        }));
    }

    private void Wake()
    {
        phase = Phase.Awake;
        var primary = PrimaryDisplay();
        if (primary is not null) panels.Request(primary, on: true);
        stage!.Reveal();
        if (!Remote.Active) EnsureForeground();
        WakeSidePanels();
        Log.Write("Woken by input.");
    }

    private void WakeSidePanels()
    {
        if (sideWoken) return;
        sideWoken = true;
        foreach (var w in covers.Where(Joins)) panels.Request(w.Display, on: true);
    }

    private void GoDark()
    {
        phase = Phase.Dark;
        ClearPin();
        if (remotePrompt)
        {
            remotePrompt = false;
            Remote.Allowed = true;
            foreach (var w in covers) { w.HideFromCapture(CoverWindow.CanHide); w.ClickThrough(Remote.Active); }
        }
        if (sideWoken && deadline is null)
        {
            sideWoken = false;
            foreach (var d in displays.Where(d => !IsPrompt(d))) panels.Request(d, on: false);
        }
        stage!.Conceal(() =>
        {
            if (phase != Phase.Dark) return;
            var primary = PrimaryDisplay();
            if (primary is not null) panels.Request(primary, on: false);
        });
    }

    private async Task Submit()
    {
        if (pinLength == 0) return;
        if (pinLength < (words ? ConfigStore.MinPasswordLength : ConfigStore.MinPinLength))
        {
            ClearPin();
            if (phase == Phase.Awake) stage!.SetHint(words ? $"Passwords have at least {ConfigStore.MinPasswordLength} characters" : $"PIN is at least {ConfigStore.MinPinLength} digits");
            return;
        }
        string attempt = new(pin, 0, pinLength);
        ClearPin();
        verifying = true;
        bool second = false;
        PinCheck result = await Task.Run(() =>
        {
            var saved = ConfigStore.Load();
            if (ConfigStore.PinReadable(saved) && saved.Credential == config.Credential) { config.Pin = saved.Pin; config.SecondPin = saved.SecondPin; config.SecretLength = saved.SecretLength; config.SecondLength = saved.SecondLength; }
            var r = ConfigStore.CheckPin(config, attempt);
            if (r == PinCheck.Wrong && config.SecondPin is { } other && ConfigStore.CheckRecord(other, attempt) == PinCheck.Correct)
            {
                second = true;
                r = PinCheck.Correct;
            }
            return r;
        });
        verifying = false;
        if (phase is Phase.WindowsLocked or Phase.Unlocking or Phase.Final) return;
        if (result == PinCheck.Correct)
        {
            await Unlock("correct PIN", second);
            return;
        }
        if (result == PinCheck.Unavailable)
        {
            Log.Write("PIN check unavailable.");
            inputBlockedUntil = Environment.TickCount64 + 1200;
            lastInput = Environment.TickCount64;
            stage!.PinCheckUnavailable();
            return;
        }
        if (deadline is null && Environment.TickCount64 - lastWrongAt > 15 * 60_000) wrongTries = 0;
        lastWrongAt = Environment.TickCount64;
        wrongTries++;
        Log.Write($"Wrong PIN entered ({wrongTries}).");
        inputBlockedUntil = Environment.TickCount64 + (wrongTries >= 3 ? 4000 : 1200);
        lastInput = Environment.TickCount64;
        if (deadline is not null) stage!.WrongDuringCountdown();
        else if (wrongTries < config.Attempts)
        {
            stage!.ShowWrong(config.Attempts - wrongTries);
            if (config.TellWrongTry) _ = Alerts.SendAsync(alertUrl, words ? "Wrong password" : "Wrong PIN", $"Try {wrongTries} of {config.Attempts}.", urgent: false);
        }
        else if (TestMode.Trying) stage!.SetHint("The countdown would start now");
        else StartCountdown();
    }

    private void ClearPin()
    {
        Array.Clear(pin);
        pinLength = 0;
        spoiled = false;
        stage?.SetEntered(0);
    }

    private void OnPluggedIn(bool seen)
    {
        long now = Environment.TickCount64;
        if (now - lastPlugged < 5_000) return;
        if (seen && (now - startedAt < 12_000 || now - panels.LastChange < 12_000)) { Log.Write("USB: something this PC knows came back with a monitor."); return; }
        lastPlugged = now;
        React(config.OnUsb, "USB plugged in", "Someone plugged something in to your PC while it was locked.");
    }

    private void React(TriggerAction action, string what, string message)
    {
        if (action == TriggerAction.Nothing || phase is Phase.Unlocking or Phase.Final || TestMode.Trying) return;
        Log.Write(what + ".");
        if (action == TriggerAction.Alarm && deadline is null && phase is Phase.Arming or Phase.Dark or Phase.Awake)
        {
            if (phase != Phase.Awake) Wake();
            StartCountdown(what, message);
        }
        else _ = Alerts.SendAsync(alertUrl, what, message, urgent: true);
    }

    private void StartCountdown(string? what = null, string? message = null)
    {
        int seconds = TestMode.CountdownSeconds ?? config.CountdownSeconds;
        phase = Phase.Countdown;
        Remote.Allowed = false;
        foreach (var w in covers) { w.ClickThrough(false); w.HideFromCapture(false); }
        deadline = DateTime.UtcNow.AddSeconds(seconds);
        latestZero = deadline.Value.AddSeconds(2);
        if (link is not null) link.Deadline = deadline.Value.Ticks;
        bool recording = false;
        if (config.CameraOn && !TestMode.Trying)
        {
            camera = new Camera(config);
            recording = camera.Start();
        }
        stage!.ShowCountdown(seconds, alerted: alertUrl is not null, recording);
        foreach (var w in covers.Where(Joins)) w.Alarm(config);
        WakeSidePanels();
        siren.Start();
        Log.Write($"Countdown started ({seconds} s, then {config.Expiry}). Camera {(recording ? "recording" : "not recording")}.");
        what ??= words ? "Wrong password" : "Wrong PIN";
        message ??= config.Attempts == 1 ? $"Someone typed a {what.ToLowerInvariant().Replace("pin", "PIN")}." : $"{config.Attempts} wrong tries.";
        _ = Alerts.SendAsync(alertUrl, what,
            (config.AlertText ?? message) + " " + config.Expiry switch
            {
                ExpiryAction.ShutDown => $"Shutting down in {seconds}s unless the right one goes in.",
                ExpiryAction.SignOut => $"Signing out in {seconds}s unless the right one goes in.",
                ExpiryAction.LockWindows => $"Windows locks in {seconds}s unless the right one goes in.",
                _ => "The alarm is on until the right one goes in."
            }, urgent: true);
        if (recording) _ = SendPhotos(what);
    }

    private async Task SendPhotos(string what)
    {
        string? last = null;
        for (int sent = 0; sent < config.Photos; sent++)
        {
            string? photo = null;
            for (int tries = 0; photo is null && tries < 40; tries++)
            {
                await Task.Delay(500);
                if (phase is Phase.Unlocking || camera is null) return;
                photo = camera.LatestSnapshot();
                if (photo == last) photo = null;
            }
            if (photo is null) return;
            last = photo;
            string now = photo;
            _ = Task.Run(() => Recordings.Copy(config, [now]));
            if (!config.SendPhoto || alertUrl is null) continue;
            await Alerts.SendFileAsync(alertUrl, what + ": photo", config.SendVideo ? "This is who. A video follows if the time runs out." : "This is who.", photo, urgent: true);
        }
    }

    private Task PutAway() => camera is not { } c ? Task.CompletedTask : Task.Run(() =>
    {
        var files = c.Files;
        bool copied = Recordings.Copy(config, files);
        if (!config.KeepRecordings && (copied || config.CopyDir is null)) Recordings.Discard(files);
    });

    private async Task Expire()
    {
        expired = true;
        if (link is not null) link.Deadline = 0;
        Log.Write("Countdown expired.");
        bool lockNow = config.Expiry == ExpiryAction.LockWindows;
        if (!lockNow) stage!.ShowExpired();
        else
        {
            siren.Stop();
            Tamper("The countdown ran out.", alreadyLocked: false, title: "Countdown ran out");
        }
        string? video = await StopCamera();
        if (video is not null && config.SendVideo) await Alerts.SendFileAsync(alertUrl, "Time ran out", "Here's the video.", video, urgent: true);
        else if (!lockNow) await Alerts.SendAsync(alertUrl, "Time ran out", "The alarm is still on.", urgent: true);
        await PutAway();
        if (TestMode.On && lockNow) await Unlock("test: Windows lock simulated");
    }

    private async Task<string?> StopCamera()
    {
        if (camera is null) return null;
        var stop = camera.StopAsync(TimeSpan.FromSeconds(3));
        if (await Task.WhenAny(stop, Task.Delay(9000)) == stop) return await stop;
        Log.Write("Camera: still not stopped.");
        return null;
    }

    private async Task Final()
    {
        phase = Phase.Final;
        expired = true;
        Log.Write("Countdown expired.");
        bool off = config.Expiry == ExpiryAction.ShutDown;
        string ending = off ? "Shutting down" : "Signing out";
        bool visible = stage!.IsShowing;
        if (visible) stage.ShowFinal();
        string? video = await StopCamera();
        var copy = Task.Run(() => Recordings.Copy(config, camera?.Files ?? []));
        Task<bool> message = video is not null && config.SendVideo
            ? Alerts.SendFileAsync(alertUrl, ending, "Time ran out. Here's the video.", video, urgent: true)
            : Alerts.SendAsync(alertUrl, ending, "Time ran out.", urgent: true);
        Task send = Task.WhenAll(message, copy);
        await Task.WhenAll(Task.Delay(visible ? 3400 : 0), Task.WhenAny(send, Task.Delay(15000)));
        if (phase == Phase.Unlocking) return;
        if (link is not null) link.Phase = GuardPhase.Disarmed;
        siren.Stop();
        if (off) Power.ForceShutdown("wrong PIN countdown expired"); else Power.ForceSignOut("wrong PIN countdown expired");
        if (TestMode.On) { await Unlock("test: shutdown simulated"); return; }
        await Task.Delay(20_000);
        if (phase == Phase.Final) Tamper("Windows would not " + (off ? "shut down." : "sign out."), alreadyLocked: false, title: ending);
    }

    private async Task Unlock(string reason, bool second = false)
    {
        lock (gate)
        {
            if (phase == Phase.Unlocking) return;
            phase = Phase.Unlocking;
        }
        Log.Write("Unlocking: " + reason + ".");
        leaving = new EventWaitHandle(true, EventResetMode.ManualReset, LeavingEvent);
        promptWait?.Unregister(null);
        promptEvent?.Dispose();
        Pointer.Show();
        triggers.Dispose();
        if (link is not null) { link.Phase = GuardPhase.Disarmed; link.Deadline = 0; }
        sentinel.Disarm();
        siren.Stop();
        var stopCamera = StopCamera();
        tick?.Stop();
        upkeep?.Stop();
        bool alarmed = deadline is not null && reason != "test: shutdown simulated";
        Task alert = second ? TellSecond()
            : alarmed ? Alerts.SendAsync(alertUrl, "All clear", reason == "correct PIN" ? $"The right {(words ? "password" : "PIN")} went in." : "You signed in to Windows.", urgent: false)
            : config.TellUnlocked && !TestMode.Trying ? Alerts.SendAsync(alertUrl, "Unlocked", reason == "correct PIN" ? "Your PC is unlocked." : "Someone signed in to Windows.", urgent: false)
            : Task.CompletedTask;
        deadline = null;
        var wake = Task.Run(() => panels.WakeAll(TimeSpan.FromSeconds(6)));

        var done = new TaskCompletionSource();
        if (stage is not null && stage.IsShowing) stage.Dissolve(() => done.TrySetResult());
        else done.TrySetResult();
        await Task.WhenAny(done.Task, Task.Delay(800));
        foreach (var w in covers) w.CloseForReal();
        covers.Clear();
        Power.Release();

        await Task.WhenAll(wake, stopCamera);
        sentinel.Dispose();
        Remote.Stop();
        panels.Dispose();
        Log.Write("Unlocked.");
        Freed?.Invoke();
        await Task.WhenAny(alert, Task.Delay(second ? 14_000 : 5000));
        if (alarmed) await Task.WhenAny(PutAway(), Task.Delay(10_000));
        Application.Current.Shutdown();
    }

    private async Task TellSecond()
    {
        string what = $"Second {(words ? "password" : "PIN")} used", message = "Your PC was unlocked with it.";
        bool look = config.CameraOn && config.SendPhoto && camera is null;
        await Alerts.SendAsync(alertUrl, what, message, urgent: true);
        if (!look || alertUrl is null) return;
        var (photo, _) = await Camera.TestPhotoAsync(config);
        if (photo is null) return;
        await Alerts.SendFileAsync(alertUrl, what + ": photo", "This is who.", photo, urgent: true);
        Recordings.Discard([photo]);
    }

    private void Tamper(string reason, bool alreadyLocked, string title = "Lock bypass attempt")
    {
        if (TestMode.Trying) { ui.BeginInvoke(() => _ = Unlock("just a try: " + reason.TrimEnd('.'))); return; }
        lock (gate)
        {
            if (phase is Phase.WindowsLocked or Phase.Unlocking) return;
            phase = Phase.WindowsLocked;
            sawSessionLocked = alreadyLocked;
        }
        if (link is not null) link.Phase = GuardPhase.WindowsLocked;
        if (!alreadyLocked) Power.LockWindows(reason);
        Log.Write("Tamper: " + reason);
        ui.BeginInvoke(() =>
        {
            stage?.Blackout();
            Pointer.Show();
            ClearPin();
            if (config.KeepAwake) Power.KeepAwake(displays: false);
            foreach (var d in displays) panels.Request(d, on: true);
        });
        string tail = deadline is not null && !expired ? " The countdown is still running." : "";
        _ = Alerts.SendAsync(alertUrl, title, reason + " Windows lock is up." + tail, urgent: true);
        if (!alreadyLocked && !TestMode.On)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(5000);
                if (phase == Phase.WindowsLocked && Power.SessionLocked() != true) Power.LockWindows("retry: " + reason);
            });
        }
    }

    private void OnSecureDesktop(string name)
    {
        if (phase is Phase.WindowsLocked or Phase.Unlocking) return;
        if (Power.SessionLocked() == true)
        {
            Tamper("Win+L or a user switch.", alreadyLocked: true);
            return;
        }
        bool uac = Power.UacPromptRunning();
        if (uac && Remote.SinceInput < 60_000 && deadline is null)
        {
            Log.Write("UAC prompt during a RustDesk session; waiting for an answer.");
            uacUntil = Environment.TickCount64 + 45_000;
            return;
        }
        Tamper(uac ? "A UAC prompt popped up (probably a background installer)." : "Ctrl+Alt+Del pressed.", alreadyLocked: false);
    }

    private void OnSessionLockChanged(bool locked)
    {
        if (locked)
        {
            sawSessionLocked = true;
            if (phase is not (Phase.WindowsLocked or Phase.Unlocking))
                Tamper("Win+L or a user switch.", alreadyLocked: true);
        }
        else if (phase == Phase.WindowsLocked && sawSessionLocked)
        {
            Log.Write("Owner signed in to Windows.");
            ui.BeginInvoke(() => _ = Unlock("Windows sign-in"));
            _ = Task.Run(async () =>
            {
                await Task.Delay(9000);
                panels.WakeAll(TimeSpan.FromSeconds(5));
                if (link is not null) link.Phase = GuardPhase.Disarmed;
                Environment.Exit(0);
            });
        }
    }

    private void OnSentinelTick()
    {
        if (phase is Phase.WindowsLocked or Phase.Unlocking or Phase.Final) return;
        long now = Environment.TickCount64;

        if (guard is not null && guard.HasExited && link?.Phase == GuardPhase.Armed)
        {
            Tamper("Vigil's guard process got killed.", alreadyLocked: false);
            return;
        }

        if (uacUntil != 0)
        {
            if (!sentinel.OnSecureDesktop) uacUntil = 0;
            else if (now > uacUntil)
            {
                uacUntil = 0;
                if (Power.SessionLocked() == true) Tamper("Win+L or a user switch.", alreadyLocked: true);
                else Tamper("The secure screen stayed up.", alreadyLocked: false);
                return;
            }
            else
            {
                if (!Power.UacPromptRunning()) uacUntil = Math.Min(uacUntil, now + 1500);
                return;
            }
        }

        bool remote = Remote.Active;
        if (remote != remoteActive)
        {
            remoteActive = remote;
            foreignSince = 0;
            Log.Write(remote ? "RustDesk session: its input goes to the desktop, screens stay black." : "RustDesk session over.");
            ui.BeginInvoke(() => { if (deadline is null && !remotePrompt) foreach (var w in covers) w.ClickThrough(remote); });
        }

        nint fg = Native.GetForegroundWindow();
        if (fg == 0) return;
        Native.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == ownPid) { foreignSince = 0; return; }
        if (remote && deadline is null && (!Remote.IsElevated(pid) || Remote.SinceInput < 60_000)) { foreignSince = 0; return; }
        if (Remote.IsRustDesk(pid))
        {
            if (now - lastReclaim > 400) { lastReclaim = now; ui.BeginInvoke(EnsureForeground); }
            return;
        }
        if (foreignSince == 0)
        {
            foreignSince = now;
            Log.Write($"Focus: {Remote.NameOf(pid)} came to the front; taking it back.");
        }
        long patience = Remote.IsElevated(pid) ? 3000 : 15_000;
        if (now - foreignSince > patience)
        {
            Tamper($"{Remote.NameOf(pid)} came to the front and wouldn't go.", alreadyLocked: false, title: "A window got in the way");
            return;
        }
        if (now - lastReclaim > 400)
        {
            lastReclaim = now;
            ui.BeginInvoke(EnsureForeground);
        }
    }

    private void OnTick()
    {
        long now = Environment.TickCount64;
        if (deadline is { } end && phase is Phase.Countdown or Phase.WindowsLocked)
        {
            double left = (end - DateTime.UtcNow).TotalSeconds;
            if (left <= siren.ZeroAt) siren.StartCount();
            if (left <= 13 && !lastStretch)
            {
                lastStretch = true;
                foreach (var w in covers) if (w == stageWindow || Joins(w)) panels.Request(w.Display, on: true);
            }
            int remaining = (int)Math.Ceiling(left);
            if (!expired && siren.ClipNumber(out double pos) is int heard)
            {
                remaining = heard;
                deadline = DateTime.UtcNow.AddSeconds(Math.Max(0, siren.ZeroAt - pos));
                if (deadline > latestZero) { deadline = latestZero; remaining = Math.Min(remaining, (int)Math.Ceiling((latestZero - DateTime.UtcNow).TotalSeconds)); }
                if (link is not null) link.Deadline = deadline.Value.Ticks;
            }
            if (phase == Phase.Countdown)
            {
                stage!.UpdateCountdown(Math.Max(0, remaining));
                if (remaining >= 1 && remaining != lastAlarmSecond)
                {
                    lastAlarmSecond = remaining;
                    Log.Write($"Count {remaining} (clip {siren.ClipPosition:0.00}s).");
                    stage.AlarmSecond(remaining);
                    if (remaining <= 10) siren.Beep();
                    foreach (var w in covers) w.AlarmSecond(remaining);
                }
            }
            if (remaining <= 0 && !expired)
            {
                _ = config.Expiry is ExpiryAction.ShutDown or ExpiryAction.SignOut ? Final() : Expire();
                return;
            }
            if (expired && phase == Phase.Countdown && now / 1000 != lastClock / 1000)
            {
                lastClock = now;
                stage!.AlarmSecond(0);
                foreach (var w in covers) w.AlarmSecond(0);
            }
        }
        if (phase == Phase.Awake && !verifying && now - lastInput > (remotePrompt ? 30 : config.IdleSeconds) * 1000L)
        {
            Log.Write("No input for " + (remotePrompt ? 30 : config.IdleSeconds) + " s; back to black.");
            GoDark();
        }
        if (now - lastClock > (config.ClockSeconds ? 200 : 1000) && stage is not null && stage.IsShowing)
        {
            lastClock = now;
            stage.UpdateClock();
        }
        if (TestMode.On && now - startedAt > TestMode.MaxSeconds * 1000L && phase != Phase.Unlocking)
        {
            Log.Write("TEST: time limit reached.");
            _ = Unlock("test time limit");
        }
    }

    private void OnUpkeep()
    {
        if (link is not null) link.Beat = Environment.TickCount64;
        triggers.Look();
        if (phase is Phase.WindowsLocked or Phase.Unlocking) return;
        var pace = TimeSpan.FromMilliseconds(Remote.Active ? 60 : 500);
        if (upkeep!.Interval != pace) upkeep.Interval = pace;
        if (Environment.TickCount64 - lastPointerHide > 2000) { lastPointerHide = Environment.TickCount64; Pointer.Hide(); }
        foreach (var w in covers)
            if (!w.IsPlaced()) w.Place();
        if (!OursOnTop()) foreach (var w in covers) w.ReassertTopmost();
    }

    private bool OursOnTop()
    {
        var ours = covers.Select(c => c.Handle).ToHashSet();
        int seen = 0;
        for (nint w = Native.GetTopWindow(0); w != 0; w = Native.GetWindow(w, Native.GW_HWNDNEXT))
        {
            if (!Native.IsWindowVisible(w)) continue;
            if (!ours.Contains(w)) return false;
            if (++seen == ours.Count) return true;
        }
        return seen == ours.Count;
    }

    private void OnDisplaysChanged()
    {
        if (phase is Phase.Unlocking) return;
        var now = Displays.Enumerate();
        string l = Displays.Layout(now);
        if (l == layout) return;
        Log.Write($"Display layout changed ({displays.Count} → {now.Count}).");
        layout = l;
        displays = now;
        var primary = Displays.PromptFor(config, now);
        if (primary is not null)
        {
            stageWindow?.Retarget(primary);
            stage?.Fit(primary.Bounds);
            if (phase is Phase.Awake or Phase.Countdown) panels.Request(primary, on: true);
        }
        var others = covers.Where(c => c != stageWindow).ToList();
        foreach (var d in now.Where(d => d != primary))
        {
            var existing = others.FirstOrDefault(c => c.Display.Id == d.Id);
            if (existing is not null) { existing.Retarget(d); others.Remove(existing); }
            else
            {
                var w = MakeCover(d);
                covers.Add(w);
                w.Show();
                if (deadline is not null) { w.HideFromCapture(false); if (Joins(w)) w.Alarm(config); }
                else if (Remote.Active) w.ClickThrough(true);
            }
        }
        foreach (var gone in others) { gone.CloseForReal(); covers.Remove(gone); }
    }

    private void EnsureForeground()
    {
        if (stageWindow is null || stageWindow.Handle == 0) return;
        nint me = stageWindow.Handle;
        nint fg = Native.GetForegroundWindow();
        if (fg == me) return;
        uint fgThread = fg == 0 ? 0 : Native.GetWindowThreadProcessId(fg, out _);
        uint thisThread = Native.GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != thisThread && Native.AttachThreadInput(thisThread, fgThread, true);
        try
        {
            Native.SetForegroundWindow(me);
            Native.BringWindowToTop(me);
            stageWindow.Activate();
            if (Native.GetForegroundWindow() != me) Native.SwitchToThisWindow(me, true);
        }
        finally
        {
            if (attached) Native.AttachThreadInput(thisThread, fgThread, false);
        }
    }

    private DisplayInfo? PrimaryDisplay() => stageWindow?.Display;

    private void Drive(string line)
    {
        string[] p = line.Split(' ', 2);
        switch (p[0])
        {
            case "type": foreach (char c in p[1]) OnInput(new InputEvent(words ? InputKind.Char : InputKind.Digit, c)); break;
            case "key": OnInput(new InputEvent(Enum.Parse<InputKind>(p[1]))); break;
            case "monitors": TestDrive.SetMonitors(p[1]); OnDisplaysChanged(); break;
            case "secure": OnSecureDesktop("test"); break;
            case "usb": React(config.OnUsb, "USB plugged in", "test"); break;
            case "unplugged": React(config.OnUnplugged, "Charger unplugged", "test"); break;
            case "signin": OnSessionLockChanged(true); OnSessionLockChanged(false); break;
            case "covers": Log.Write("Covers: " + string.Join("; ", covers.Select(c => c.Display.Id + (c == stageWindow ? "*" : c.SeeThrough ? "~" : "") + (c.Shows ? "+" : "") + (c.Alarming ? "!" : "")).Order())); break;
        }
    }

    internal void Emergency(string reason) => Tamper("Vigil hit an error (" + reason + ").", alreadyLocked: false);

    internal void Abort()
    {
        try
        {
            tick?.Stop();
            upkeep?.Stop();
            sentinel.Disarm();
            triggers.Dispose();
            Pointer.Show();
            if (link is not null) link.Phase = GuardPhase.Disarmed;
            foreach (var w in covers) w.CloseForReal();
            covers.Clear();
            panels.WakeAll(TimeSpan.FromSeconds(5));
            Power.Release();
            sentinel.Dispose();
        }
        catch (Exception ex) { Log.Write("Abort error: " + ex.Message); }
    }
}
