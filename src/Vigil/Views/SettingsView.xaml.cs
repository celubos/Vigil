using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Vigil.Core;

namespace Vigil.Views;

public partial class SettingsView : UserControl
{
    private readonly SettingsSession session;
    private readonly Dictionary<string, SettingsPage> pages = [];
    private readonly DispatcherTimer quiet = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer wait = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private SettingsPage? page;
    private bool matching;

    internal SettingsView(VigilConfig config, bool unlocked)
    {
        InitializeComponent();
        session = new SettingsSession(config);
        session.Saved += Say;
        quiet.Tick += (_, _) => { quiet.Stop(); Fx.To(SavedNote, 0, 200); };
        LockNow.Click += (_, _) => LockRequested?.Invoke();
        GateLock.Click += (_, _) => LockRequested?.Invoke();
        Nav.SelectionChanged += (_, _) => { if (!matching && Nav.SelectedItem is ListBoxItem { Content: string name }) Show(name); };
        BackTo.Click += (_, _) => GoBack();
        Nav.PreviewMouseLeftButtonUp += (_, e) => { if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(Nav, d) is ListBoxItem { IsSelected: true }) GoBack(); };
        Nav.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) GoBack(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.System && e.SystemKey == Key.Left && page?.From is not null) { GoBack(); e.Handled = true; } };
        Reset.Confirmed += ResetPage;
        Scroll.ScrollChanged += (_, _) => Fx.SetShown(HeadLine, Scroll.VerticalOffset > 0);

        bool word = config.Credential == CredentialKind.Password;
        GateBox.Digits = !word;
        GateBox.Label = word ? "Password" : "PIN";
        GateWords.Text = word ? "Enter your password to change them." : "Enter your PIN to change them.";
        GateOpen.Click += async (_, _) => await TryAsync();
        GateBox.Changed += () => { if (GateBox.Secret.Length > 0 && !wait.IsEnabled) GateNote.Clear(); };
        wait.Tick += (_, _) => Wait();
        ForgotWords.Text = $"Vigil will lock Windows. Sign in again, and you can choose a new {(word ? "password" : "PIN")}.";
        Forgot.Click += (_, _) => ShowForgot(true);
        ForgotNo.Click += (_, _) => ShowForgot(false);
        ForgotGo.Click += (_, _) => AskWindows();
        signIn.Tick += (_, _) => Watch();
        if (unlocked) Enter();
        else Loaded += (_, _) => { if (Gate.IsVisible) { Wait(); GateBox.FocusBox(); } };
    }

    internal event Action? LockRequested;

    internal SettingsPage? Current => page;

    internal void Refresh()
    {
        if (page is null) return;
        session.Refresh();
        if (page is SecurityPage or GeneralPage) page.Load();
    }

    internal void Leave() => page?.Leave();

    private async Task TryAsync()
    {
        string secret = GateBox.Secret;
        if (secret.Length == 0) { GateBox.FocusBox(); return; }
        if (SettingsGate.Wait > TimeSpan.Zero) { Wait(); return; }
        GateBox.IsEnabled = GateOpen.IsEnabled = false;
        GateOpen.Content = "Checking";
        var check = await Task.Run(() => ConfigStore.CheckPin(session.Config, secret));
        GateOpen.Content = "Open";
        GateBox.IsEnabled = GateOpen.IsEnabled = true;
        switch (check)
        {
            case PinCheck.Correct:
                SettingsGate.Right();
                Enter();
                return;
            case PinCheck.Unavailable:
                GateNote.Say("Vigil can't read what it saved. Close this and open Vigil again to set a new one.", NoteKind.Bad);
                return;
            default:
                SettingsGate.Wrong();
                GateBox.Clear();
                GateNote.Say(GateBox.Digits ? "Wrong PIN." : "Wrong password.", NoteKind.Bad);
                Wait();
                GateBox.FocusBox();
                return;
        }
    }

    private readonly DispatcherTimer signIn = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool sawLocked;
    private long askedAt;

    private void ShowForgot(bool on)
    {
        Forgot.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        ForgotPart.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        (on ? ForgotNo : Forgot).Focus();
    }

    private void AskWindows()
    {
        sawLocked = false;
        askedAt = Environment.TickCount64;
        Power.LockWindows("forgotten PIN");
        signIn.Start();
    }

    private void Watch()
    {
        bool? locked = Power.SessionLocked();
        if (locked == true) sawLocked = true;
        if (sawLocked && locked == false || TestMode.On)
        {
            Log.Write("Settings opened with a Windows sign-in.");
            SettingsGate.Right();
            Enter();
            GoTo("Security");
            if (page is SecurityPage security) Dispatcher.BeginInvoke(() => security.StartChange(), DispatcherPriority.Background);
        }
        else if (!sawLocked && Environment.TickCount64 - askedAt > 10_000)
        {
            signIn.Stop();
            GateNote.Say("Windows didn't lock.", NoteKind.Bad);
        }
    }

    internal void Wait()
    {
        var left = SettingsGate.Wait;
        bool waiting = left > TimeSpan.Zero, was = wait.IsEnabled;
        GateBox.IsEnabled = GateOpen.IsEnabled = !waiting;
        wait.IsEnabled = waiting;
        if (waiting) GateNote.Say($"Too many wrong tries. Try again in {Math.Ceiling(left.TotalSeconds)} s.", NoteKind.Bad);
        else if (was) { GateNote.Clear(); GateBox.FocusBox(); }
    }

    internal void Enter()
    {
        wait.Stop();
        signIn.Stop();
        GateBox.Clear();
        Gate.Visibility = Visibility.Collapsed;
        GateOpen.IsDefault = false;
        Main.Visibility = Visibility.Visible;
        Nav.SelectedIndex = 0;
        Fx.Arrive(Main);
        Dispatcher.BeginInvoke(() => (Nav.SelectedItem as ListBoxItem)?.Focus(), DispatcherPriority.Input);
    }

    private void Show(string name)
    {
        page?.Leave();
        if (!pages.TryGetValue(name, out var next))
        {
            next = name switch
            {
                "Alarm" => new AlarmPage(),
                "Alerts" => new AlertsPage(),
                "Camera" => new CameraPage(),
                "Monitors" => new MonitorsPage(),
                "Appearance" => new AppearancePage(),
                "General" => new GeneralPage(),
                "About" => new AboutPage(),
                "Customize alarm" => new CustomAlarmPage(),
                "Get notified" => new NotifyPage(),
                _ => new SecurityPage(),
            };
            next.Session = session;
            next.GoTo += GoTo;
            pages[name] = next;
        }
        page = next;
        page.Load();
        matching = true;
        Nav.SelectedItem = Item(page.From ?? name);
        matching = false;
        PageTitle.Text = name;
        BackTo.Visibility = page.From is null ? Visibility.Collapsed : Visibility.Visible;
        BackTo.ToolTip = "Back to " + page.From;
        System.Windows.Automation.AutomationProperties.SetName(BackTo, "Back to " + page.From);
        Page.Content = page;
        Pinned.Content = page.Pinned;
        PinnedPart.Visibility = page.Pinned is null ? Visibility.Collapsed : Visibility.Visible;
        Reset.Visibility = page.Group is null ? Visibility.Collapsed : Visibility.Visible;
        Reset.Back();
        Reset.Words = () => page.ResetWords;
        Scroll.ScrollToTop();
        Fx.Arrive(Sheet);
    }

    internal void GoTo(string name)
    {
        var item = Item(name);
        if (item is null)
        {
            Show(name);
            Dispatcher.BeginInvoke(() => BackTo.Focus(), DispatcherPriority.Input);
            return;
        }
        if (item.IsSelected && page?.From is not null) Show(name);
        else Nav.SelectedItem = item;
        item.Focus();
    }

    private ListBoxItem? Item(string name) => Nav.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Content is string s && s == name);

    private void GoBack()
    {
        if (page?.From is { } parent) GoTo(parent);
    }

    private void ResetPage()
    {
        if (page?.Group is null) return;
        page.Leave();
        if (!session.Change(page.Restore)) return;
        page.WasReset();
        page.Load();
    }

    private void Say(string? problem)
    {
        quiet.Stop();
        SavedNote.Say(problem ?? "Saved", problem is null ? NoteKind.Good : NoteKind.Bad);
        Fx.To(SavedNote, 1, 120);
        if (problem is null) quiet.Start();
    }
}

internal static class SettingsGate
{
    private static readonly int[] Seconds = [0, 0, 0, 5, 15, 30, 60];

    private static string Where => System.IO.Path.Combine(Paths.DataDir, "settings-wait.txt");

    internal static TimeSpan Wait
    {
        get
        {
            var left = Read().Until - DateTime.UtcNow;
            return left <= TimeSpan.Zero ? TimeSpan.Zero : left.TotalSeconds > Seconds[^1] ? TimeSpan.FromSeconds(Seconds[^1]) : left;
        }
    }

    internal static void Wrong()
    {
        int wrong = Math.Min(Read().Count + 1, 1000);
        try { System.IO.File.WriteAllText(Where, $"{wrong} {DateTime.UtcNow.AddSeconds(Seconds[Math.Min(wrong, Seconds.Length - 1)]).Ticks}"); }
        catch (Exception ex) { Log.Write("Settings wait: " + ex.GetType().Name); }
    }

    internal static void Right()
    {
        try { System.IO.File.Delete(Where); }
        catch (Exception ex) { Log.Write("Settings wait: " + ex.GetType().Name); }
    }

    private static (int Count, DateTime Until) Read()
    {
        try
        {
            if (System.IO.File.Exists(Where) && System.IO.File.ReadAllText(Where).Split(' ') is [var n, var t])
                return (int.Parse(n), new DateTime(long.Parse(t), DateTimeKind.Utc));
        }
        catch (Exception ex) { Log.Write("Settings wait: " + ex.GetType().Name); }
        return (0, DateTime.MinValue);
    }
}
