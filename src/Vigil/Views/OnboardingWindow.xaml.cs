using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Vigil.Core;

namespace Vigil.Views;

public partial class OnboardingWindow : Window, IOpensLock
{
    private enum Step { Welcome, Secret, Monitors, WrongTries, Alarm, Notify, Camera, Look, Locking, Review, Done }

    private static readonly string[] Names = ["Welcome", "PIN or password", "Monitors", "Wrong tries", "Alarm", "Get notified", "Camera", "Look", "Locking", "Review"];
    private static readonly Step[] QuickPath = [Step.Welcome, Step.Secret, Step.Review];
    private static readonly Step[] FullPath = Enum.GetValues<Step>()[..^1];
    private static readonly string[] Nth = ["", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];

    private readonly VigilConfig draft;
    private readonly SettingsSession session;
    private readonly string firstTheme;
    private Step[] path = QuickPath;
    private Step step = Step.Welcome;
    private int furthest;
    private SettingsView? settings;
    private bool lockAfter, busy;
    private bool guided, customizing;
    private bool fromReview;

    bool IOpensLock.LockAfter => lockAfter;

    internal OnboardingWindow(VigilConfig config)
    {
        draft = ConfigStore.Clone(config);
        session = new SettingsSession(draft, draft: true);
        firstTheme = draft.Theme;
        Look.Apply(draft);
        InitializeComponent();
        Look.Fit(this);

        Quick.Click += (_, _) => Take(QuickPath);
        Full.Click += (_, _) => Take(FullPath);
        NextButton.Click += async (_, _) => await NextAsync();
        BackButton.Click += (_, _) => GoBack();
        SkipButton.Click += (_, _) => Skip();
        LockButton.Click += (_, _) => { lockAfter = true; Close(); };
        TryIt.Click += async (_, _) => await TryAsync();

        foreach (var part in new SettingsPage[] { Unlocking, Also, Basics, Custom, AlertDetails, CameraDetails, Screen, Locking }) part.Session = session;
        Basics.GoTo += _ => Customizing(true);

        WelcomePicture.Show(draft);
        Form.Kind = draft.Credential;
        Form.Changed += () => { draft.Credential = Form.Kind; Unlocking.Load(); };
        Unlocking.First = () => Form.Secret;
        Picker.Edited += edit => { session.Change(edit); Picker.Show(draft); };
        Idle.Range(SettingsRules.MinIdle, SettingsRules.MaxIdle, 5);
        Idle.Number = draft.IdleSeconds;
        Idle.Changed += n => draft.IdleSeconds = n;
        Tries.Range(SettingsRules.MinAttempts, SettingsRules.MaxAttempts);
        Tries.Number = draft.Attempts;
        Tries.Moving += Explain;
        Tries.Changed += n => draft.Attempts = n;
        Explain(draft.Attempts);
        Seconds.Range(SettingsRules.MinCountdown, SettingsRules.MaxCountdown, 5);
        Seconds.Number = draft.CountdownSeconds;
        Seconds.Changed += n => draft.CountdownSeconds = n;
        Expiry.Value = draft.Expiry;
        Expiry.Picked += a => draft.Expiry = a;
        NotifyStart.Click += (_, _) => { Guide.Start(draft); Guided(true); };
        NotifySkip.Click += (_, _) => Skip();
        Guide.Moved += Buttons;
        CameraStart.Click += (_, _) => Film(true);
        CameraOff.Click += (_, _) => Film(false);
        CameraSkip.Click += (_, _) => Skip();
        Themes.Picked += PickTheme;
        Screen.Altered += () => { Look.Apply(draft); Themes.Show(draft); LookPicture.Show(draft); };
        if (SelfInstall.RunningInstalled) Locking.WantsStartup = StartupEntry.Enabled;

        foreach (var button in new[] { AddPassword, AddPassword2 }) button.Click += (_, _) => OpenSignInOptions();
        Loaded += async (_, _) => { if (await Task.Run(Power.NoWindowsPassword)) WarnNoPassword(); };
        Activated += (_, _) => settings?.Refresh();
        Closing += (_, _) => { Preview.StopAlarm(); settings?.Leave(); };
        Mark();
        Show(Step.Welcome);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Look.Caption(this);
    }

    private void Take(Step[] way)
    {
        if (path != way)
        {
            path = way;
            furthest = 0;
            Mark();
        }
        Go(Step.Secret);
    }

    private void Mark()
    {
        Marks.Children.Clear();
        for (int i = 0; i < path.Length; i++)
        {
            var to = path[i];
            var mark = new StepMark { Number = (i + 1).ToString(), Content = Names[(int)to] };
            mark.Click += (_, _) => Go(to);
            Marks.Children.Add(mark);
        }
    }

    private void Change(Step to)
    {
        if (!path.Contains(to))
        {
            path = FullPath;
            Mark();
            furthest = path.Length - 1;
        }
        Go(to);
        fromReview = step == to;
        Buttons();
    }

    private async Task NextAsync()
    {
        switch (step)
        {
            case Step.Done:
                OpenSettings();
                break;
            case Step.Review:
                await FinishAsync();
                break;
            case Step.Alarm when customizing:
                Customizing(false);
                break;
            case Step.Notify when guided:
                if (!Guide.Next()) return;
                ConfigStore.WriteAlertUrl(draft, Guide.Link);
                Guided(false);
                break;
            default:
                Onward();
                break;
        }
    }

    private int At => Array.IndexOf(path, step);

    private void Onward() { if (fromReview) Go(Step.Review); else if (At >= 0 && At + 1 < path.Length) Go(path[At + 1]); }

    private void GoBack()
    {
        if (customizing) Customizing(false);
        else if (guided) { if (!Guide.Back()) Guided(false); }
        else if (fromReview) Go(Step.Review);
        else if (At > 0) Go(path[At - 1]);
    }

    private void Skip()
    {
        if (step == Step.Look) PickTheme(firstTheme);
        else if (step == Step.Camera) draft.CameraOn = false;
        else if (step == Step.Notify && !guided && draft.AlertProtected is not null) draft.AlertProtected = null;
        guided = false;
        Onward();
    }

    private void Go(Step to)
    {
        int where = Array.IndexOf(path, to);
        if (busy || step == Step.Done || where < 0 || where > furthest + 1) return;
        if (step == Step.Secret && Unlocking.Unfinished()) return;
        Leave();
        fromReview = false;
        if (to > Step.Secret && !Form.Ready)
        {
            if (step != Step.Secret) Show(Step.Secret);
            Form.Check();
            return;
        }
        Show(to);
    }

    private void Leave()
    {
        Idle.Flush();
        Tries.Flush();
        Seconds.Flush();
        Picker.Flush();
        foreach (var part in new SettingsPage[] { Unlocking, Also, Basics, Custom, AlertDetails, CameraDetails, Screen, Locking }) part.Leave();
        if (step == Step.Notify && guided && Guide.Link is { } link) ConfigStore.WriteAlertUrl(draft, link);
    }

    private void Show(Step to)
    {
        step = to;
        guided = customizing = false;
        furthest = Math.Max(furthest, At);
        for (int i = 0; i < Steps.Children.Count; i++) Steps.Children[i].Visibility = i == (int)to ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < Marks.Children.Count; i++)
        {
            var mark = (StepMark)Marks.Children[i];
            mark.Current = path[i] == to;
            mark.Done = to == Step.Done || i < furthest && !mark.Current;
            mark.IsEnabled = i <= furthest && to != Step.Done;
            AutomationProperties.SetName(mark, $"Step {i + 1} of {path.Length}, {mark.Content}" + (mark.Current ? ", current" : mark.Done ? ", done" : ""));
        }
        FootNote.Clear();
        switch (to)
        {
            case Step.Secret: Unlocking.Load(); break;
            case Step.Monitors:
                Picker.Show(draft);
                bool one = MonitorPicker.InOrder().Count == 1;
                MonitorTitle.Text = one ? "Your monitor" : "Your monitors";
                MonitorWords.Text = one ? "What happens to it while the PC is locked." : "Select one to choose what happens to it while the PC is locked.";
                break;
            case Step.WrongTries: Also.Load(); break;
            case Step.Alarm: Customizing(false); break;
            case Step.Notify: Guided(false); break;
            case Step.Camera: Film(draft.CameraOn); break;
            case Step.Look:
                Themes.Show(draft);
                Screen.Load();
                LookPicture.Show(draft);
                break;
            case Step.Locking: Locking.Load(); break;
            case Step.Review: Summarize(); break;
        }
        Buttons();
        Scroll.ScrollToTop();
        Fx.Arrive(Steps);
        Dispatcher.BeginInvoke(() =>
        {
            if (step != to) return;
            if (to == Step.Secret) Form.FocusFirst();
            else if (to is Step.Locking or Step.Review or Step.Done || Steps.Children[(int)to] is not FrameworkElement s || !s.MoveFocus(new TraversalRequest(FocusNavigationDirection.First))) NextButton.Focus();
        }, DispatcherPriority.Input);
    }

    private void Buttons()
    {
        bool choosing = step == Step.Welcome || step == Step.Notify && !guided && draft.AlertProtected is null || step == Step.Camera && !draft.CameraOn;
        BackButton.Visibility = step is Step.Welcome or Step.Done || customizing ? Visibility.Collapsed : Visibility.Visible;
        SkipButton.Visibility = step == Step.Look && !fromReview || step == Step.Notify && guided ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Visibility = choosing ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Content = step switch { Step.Review => "_Finish", Step.Done => "Open _Settings", _ => customizing || fromReview && !guided ? "_Done" : "_Next" };
    }

    internal void WarnNoPassword()
    {
        Recover.Text = "There's no way to recover it. If you forget it, press Ctrl+Alt+Del and sign in to Windows.";
        NoPassword.Visibility = NoPassword2.Visibility = Visibility.Visible;
    }

    private static void OpenSignInOptions()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:signinoptions") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { Log.Write("Couldn't open sign-in options: " + ex.GetType().Name); }
    }

    private void Explain(int tries) => TriesRow.Description = $"The {Nth[Math.Clamp(tries, 1, 10)]} wrong try starts it.";

    private void Customizing(bool on)
    {
        (customizing ? (SettingsPage)Custom : Basics).Leave();
        customizing = on;
        AlarmMain.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Custom.Visibility = PinnedPart.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Pinned.Content = on ? Custom.Pinned : null;
        if (on) Custom.Load(); else Basics.Load();
        Buttons();
        Scroll.ScrollToTop();
        if (on) NextButton.Focus();
    }

    private void Guided(bool on)
    {
        guided = on;
        NotifyChoice.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Guide.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        bool set = draft.AlertProtected is not null;
        NotifyState.Say(set ? "Set up. Vigil will message you." : "", NoteKind.Good);
        NotifyStart.Content = set ? "Use another channel" : "Set it up";
        NotifyStart.Tag = set ? "Goes through it again." : "About two minutes. You need Discord, which is free.";
        NotifySkip.Content = set ? "Turn it off" : "Skip";
        NotifySkip.Tag = set ? "No messages. You can set it up again in Settings." : "You can do it later, in Settings.";
        NotifyMore.Visibility = set ? Visibility.Visible : Visibility.Collapsed;
        AlertDetails.Load();
        Buttons();
        Scroll.ScrollToTop();
        if (on || set) NextButton.Focus();
    }

    private void Film(bool on)
    {
        draft.CameraOn = on;
        CameraChoice.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        CameraOn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) CameraDetails.Load();
        Buttons();
        Scroll.ScrollToTop();
    }

    private void PickTheme(string id)
    {
        draft.Theme = id;
        Look.Apply(draft);
        Themes.Show(draft);
        WelcomePicture.Show(draft);
        LookPicture.Show(draft);
    }

    private void Summarize()
    {
        ReviewWords.Text = path == QuickPath ? "Vigil has picked the rest. Change anything you like, or finish." : "Check it over, then finish.";
        Summary.Children.Clear();
        int length = Form.Secret.Length;
        Line("Unlock with", (Form.Kind == CredentialKind.Pin ? $"A PIN of {length} digits" : $"A password of {length} characters") + (Unlocking.Pending is null ? "" : ", and a second one"), Step.Secret);
        Line("Monitors", MonitorsNow(), Step.Monitors);
        Line("Wrong tries", $"{(draft.Attempts == 1 ? "One wrong try" : draft.Attempts + " wrong tries")}, then {draft.CountdownSeconds} seconds, then {ExpiryPicker.Words(draft.Expiry)}", Step.WrongTries);
        Line("Alarm", AlarmNow(), Step.Alarm);
        Line("Get notified", draft.AlertProtected is null ? "Off" : Alerts.DiscordLink(ConfigStore.ReadAlertUrl(draft)) is null ? "On" : "On Discord", Step.Notify);
        Line("Camera", CameraNow(), Step.Camera);
        Line("Look", Core.Themes.Find(draft.Theme)?.Name ?? "", Step.Look);
        string keys = draft.Hotkey;
        Line("Locking", keys + (draft.AutoLockMinutes > 0 ? $", or by itself after {draft.AutoLockMinutes} minutes" : "") + (Locking.WantsStartup ? ", and when Windows starts" : ""), Step.Locking);
    }

    private void Line(string title, string value, Step to)
    {
        var change = new Button { Style = (Style)FindResource("LinkButton"), Content = "Change", VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(change, "Change, " + title);
        change.Click += (_, _) => Change(to);
        var name = new TextBlock { Text = title, Style = (Style)FindResource("Help"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        var now = new TextBlock { Text = value, Style = (Style)FindResource("Body"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        AutomationProperties.SetName(now, $"{title}: {value}");
        var row = new Grid { MinHeight = 42 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(now, 1);
        Grid.SetColumn(change, 2);
        row.Children.Add(name);
        row.Children.Add(now);
        row.Children.Add(change);
        var line = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 4, 0, 4) };
        line.SetResourceReference(Border.BorderBrushProperty, "Line");
        Summary.Children.Add(line);
    }

    private string MonitorsNow()
    {
        var all = MonitorPicker.InOrder();
        var prompt = Displays.PromptFor(draft, all);
        var seen = all.Where(d => d.Id != prompt?.Id && Displays.ModeFor(draft, d) == MonitorMode.Leave).ToList();
        int Count(MonitorMode mode) => all.Count(d => Displays.ModeFor(draft, d) == mode);
        string what = seen.Count switch
        {
            0 => all.Count switch { 1 => "Covered", 2 => "Both covered", _ => $"All {all.Count} covered" },
            1 => $"{seen[0].Name} stays visible, the rest covered",
            _ => $"{all.Count - seen.Count} covered, {seen.Count} left visible",
        };
        int off = Count(MonitorMode.PowerOff), clocks = Count(MonitorMode.Clock), pictures = Count(MonitorMode.Picture);
        return what + (off == 0 ? "" : off == all.Count ? " and turned off" : $", {off} turned off")
            + (clocks == 0 ? "" : clocks == 1 ? ", one with a clock" : $", {clocks} with a clock") + (pictures == 0 ? "" : pictures == 1 ? ", one with a picture" : $", {pictures} with a picture");
    }

    private string AlarmNow()
    {
        if (!draft.AlarmSound) return "Silent";
        string which = AlarmPresets.Current(draft)?.Name ?? "Your own";
        return which + (draft.AlarmVolume switch { 0 => "", 100 => ", as loud as it goes", var v => $", at {v}%" });
    }

    private string CameraNow()
    {
        if (!draft.CameraOn) return "Off";
        var where = new List<string>();
        if (draft.AlertProtected is not null && (draft.SendPhoto || draft.SendVideo)) where.Add("sent to you");
        if (draft.KeepRecordings) where.Add("kept on this PC");
        if (draft.CopyDir is not null) where.Add("copied");
        return "On" + (where.Count == 0 ? "" : ", " + (where.Count == 1 ? where[0] : string.Join(", ", where[..^1]) + " and " + where[^1]));
    }

    private async Task FinishAsync()
    {
        Busy(true);
        FootNote.Say("Setting up.");
        string? problem, smaller = null;
        try
        {
            string secret = Form.Secret, keyboard = Form.Keyboard;
            string? second = Unlocking.Pending;
            var kind = Form.Kind;
            await Task.Run(() =>
            {
                ConfigStore.SetSecret(draft, kind, secret, keyboard);
                ConfigStore.SetSecond(draft, second);
            });
            draft.Onboarded = true;
            ConfigStore.Save(draft);
            Log.Write("Set up.");
            problem = null;
            if (!SelfInstall.RunningInstalled) problem = await InstallAsync(Locking.WantsShortcut, Locking.WantsStartup);
            else if (StartupEntry.Enabled != Locking.WantsStartup) StartupEntry.Enabled = Locking.WantsStartup;
            if (problem is null)
            {
                if (Core.Hotkey.Parse(draft.Hotkey) is { } keys) smaller = SelfInstall.SetHotkey(keys);
                smaller ??= Tray.Apply(draft);
            }
        }
        catch (Exception ex)
        {
            Log.Write("Setup not finished: " + ex);
            problem = "Couldn't save that. Try again.";
        }
        Busy(false);
        if (problem is not null)
        {
            FootNote.Say(problem, NoteKind.Bad);
            NextButton.Content = "_Try again";
            return;
        }
        Finished();
        if (smaller is not null) FootNote.Say(smaller, NoteKind.Warn);
    }

    internal void Finished()
    {
        DoneLock.Description = $"Press {draft.Hotkey}, or open Vigil from the {(Locking.WantsShortcut || SelfInstall.HasDesktopShortcut ? "desktop or the Start menu" : "Start menu")}.";
        DoneUnlock.Description = $"Type your {(Form.Kind == CredentialKind.Pin ? "PIN" : "password")}{(draft.AutoUnlock ? "." : ", then Enter.")}";
        Show(Step.Done);
    }

    private static Task<string?> InstallAsync(bool shortcut, bool startup)
    {
        var done = new TaskCompletionSource<string?>();
        var thread = new Thread(() =>
        {
            try { done.SetResult(SelfInstall.Install(shortcut, startup)); }
            catch (Exception ex) { done.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private void Busy(bool on)
    {
        busy = on;
        NextButton.IsEnabled = BackButton.IsEnabled = Steps.IsEnabled = Marks.IsEnabled = !on;
        Cursor = on ? Cursors.Wait : null;
    }

    private async Task TryAsync()
    {
        TryIt.IsEnabled = LockButton.IsEnabled = NextButton.IsEnabled = false;
        TryIt.Content = "Locked";
        try { await Preview.TryLockAsync(); }
        finally
        {
            TryIt.Content = "Try again";
            TryIt.IsEnabled = LockButton.IsEnabled = NextButton.IsEnabled = true;
        }
    }

    internal void OpenSettings()
    {
        settings = new SettingsView(draft, unlocked: true);
        settings.LockRequested += () => { lockAfter = true; Close(); };
        Title = "Vigil";
        Content = settings;
        Fx.Arrive(settings);
    }
}
