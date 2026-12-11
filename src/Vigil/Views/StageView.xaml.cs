using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Vigil.Core;

namespace Vigil.Views;

public partial class StageView : UserControl
{
    private static readonly IEasingFunction Out = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
    private bool countdown;
    private int lockInId;
    private bool words;
    private ExpiryAction expiry;
    private VigilConfig config = new();
    private AlarmBackdrop? alarm;

    public StageView()
    {
        InitializeComponent();
        UpdateClock();
    }

    internal StageView(VigilConfig config) : this()
    {
        this.config = config;
        words = config.Credential == CredentialKind.Password;
        Placeholder.Text = words ? "Enter password" : "Enter PIN";
        if (!config.ShowClock) Time.Visibility = Visibility.Collapsed;
        if (!config.ShowDate) Date.Visibility = Visibility.Collapsed;
        if (!config.KeepAwake) Status.Visibility = Visibility.Collapsed;
        if (config.ClockPlace == ClockPlace.Center)
        {
            ClockGroup.HorizontalAlignment = HorizontalAlignment.Center;
            ClockGroup.VerticalAlignment = VerticalAlignment.Top;
            foreach (var t in new[] { Time, Date, Status }) t.HorizontalAlignment = HorizontalAlignment.Center;
            Status.Visibility = Visibility.Collapsed;
        }
        if (config.Note is { } note) (NoteText.Text, NoteText.Visibility) = (note, Visibility.Visible);
        if (size != 1) foreach (var e in new FrameworkElement[] { SlotGroup, NoteText, LockNote, ClockGroup }) e.LayoutTransform = new ScaleTransform(size, size);
        if (AlarmFiles.Picture(config.Backdrop) is { } file && Pictures.Open(file, "lock screen picture") is { } picture)
        {
            var dim = new System.Windows.Shapes.Rectangle { Fill = Brushes.Black, Opacity = config.BackdropDim / 100.0 };
            Root.Children.Insert(0, behind = new Grid { ClipToBounds = true, Children = { picture, dim } });
            foreach (var t in new[] { Date, LockNote, Hint }) t.Foreground = (Brush)FindResource("InkBright");
            foreach (var t in new[] { Time, Date, Status, NoteText, LockNote, Hint })
                t.Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 10, Opacity = 0.9, Color = Colors.Black };
        }
        UpdateClock();
    }

    private Grid? behind;
    private double size => config.TextSize / 100.0;

    private static (double Width, double Height) FrameFor(Native.Rect m) => m.Width < 1600 || m.Height < 900 ? (1280, 720) : (1600, 900);

    private double up;

    internal void Fit(Native.Rect monitor)
    {
        (Frame.Width, Frame.Height) = FrameFor(monitor);
        double up = (900 - Frame.Height) / 2;
        Count.Margin = new Thickness(0, 231 - up, 0, 0);
        LockNote.Margin = new Thickness(0, 447 - up, 0, 0);
        SlotGroup.Margin = new Thickness(0, 440 - up, 0, 0);
        NoteText.Margin = new Thickness(0, 0, 0, Frame.Height - (440 - up) + 40);
        if (config.ClockPlace == ClockPlace.Center) ClockGroup.Margin = new Thickness(0, 120 - up * 0.6, 0, 0);
        this.up = up;
        if (countdown) Arrange();
    }

    private string Secret => words ? "password" : "PIN";

    internal bool IsShowing => Root.Visibility == Visibility.Visible && Root.Opacity > 0.01;

    internal void ShowLockIn(Action done)
    {
        Reset();
        UpdateClock();
        SlotGroup.Visibility = Visibility.Hidden;
        LockNote.Visibility = Visibility.Visible;
        Root.Visibility = Visibility.Visible;
        Fade(Root, 1, 350);
        int id = ++lockInId;
        After(2400, () =>
        {
            if (id != lockInId) return;
            Conceal(() => { if (id == lockInId) done(); });
        });
    }

    internal void Reveal()
    {
        lockInId++;
        LockNote.Visibility = Visibility.Collapsed;
        if (FinalGroup.Visibility != Visibility.Visible) SlotGroup.Visibility = Visibility.Visible;
        UpdateClock();
        if (!countdown) SetHint("");
        Root.Visibility = Visibility.Visible;
        Fade(Root, 1, 300);
    }

    internal void Conceal(Action? done = null)
    {
        Fade(Root, 0, 700, () =>
        {
            if (Root.Opacity < 0.01) Root.Visibility = Visibility.Hidden;
            done?.Invoke();
        });
    }

    internal void Blackout()
    {
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 0;
        Root.Visibility = Visibility.Hidden;
    }

    internal void Dissolve(Action done) => Fade(Root, 0, 200, done);

    internal void SetEntered(int count)
    {
        if (config.HideTyping) count = 0;
        Placeholder.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Dots.Text = string.Join(" ", Enumerable.Repeat("●", Math.Min(count, 19)));
    }

    internal void SetHint(string text)
    {
        Hint.Foreground = (Brush)FindResource(behind is null ? "InkMuted" : "InkBright");
        Hint.Text = text;
    }

    internal void ShowWrong(int left)
    {
        Hint.Foreground = (Brush)FindResource("ErrorText");
        Hint.Text = $"Wrong {Secret}. {(left == 1 ? "1 try" : left + " tries")} left.";
    }

    private bool caps;
    private string Headline => config.AlarmHeadline ?? "ACCESS DENIED";
    private string Denied => string.Join(" · ", new[] { caps ? "CAPS LOCK IS ON" : "", config.AlarmBigHeadline ? "" : Headline }.Where(s => s.Length > 0));

    internal void SetCapsLock(bool on)
    {
        if (caps != on)
        {
            caps = on;
            if (countdown) Warn(Denied);
        }
        if (countdown) return;
        if (on && Hint.Text.Length == 0) SetHint("Caps Lock is on");
        else if (!on && Hint.Text == "Caps Lock is on") SetHint("");
    }

    private void Warn(string text)
    {
        WarnLine1.Text = text;
        WarnLine1.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void ShowCountdown(int seconds, bool alerted, bool recording)
    {
        countdown = true;
        expiry = config.Expiry;
        Root.Children.Remove(behind);
        NoteText.Visibility = Visibility.Collapsed;
        try { Root.Children.Insert(0, alarm = new AlarmBackdrop(config)); }
        catch (Exception ex)
        {
            Log.Write("Alarm backdrop: " + ex.GetType().Name);
            StageFill.Color = Themes.Resolve(config).Alarm;
        }
        var white = (Brush)FindResource("InkBright");
        ClockGroup.Visibility = Visibility.Collapsed;
        PinBox.Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0));
        PinBox.BorderBrush = white;
        Placeholder.Foreground = white;
        Placeholder.Opacity = 0.8;
        Dots.Foreground = white;
        Hint.Visibility = Visibility.Collapsed;
        Warning.Visibility = Visibility.Visible;
        Count.Visibility = config.AlarmNumber ? Visibility.Visible : Visibility.Collapsed;
        Arrange();
        Warn(Denied);
        WarnLine2.Text = TestMode.TryingAlarm ? "Only trying it. Esc ends it." : !config.AlarmTells ? "" : (alerted, recording) switch
        {
            (true, true) => "owner alerted · camera recording",
            (true, false) => "owner alerted",
            (false, true) => "camera recording",
            _ => ""
        };
        WarnLine2.Visibility = WarnLine2.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (config.AlarmMessage is not null) WarnLine3.TextWrapping = TextWrapping.Wrap;
        WarnLine3.Text = config.AlarmMessage ?? expiry switch
        {
            ExpiryAction.ShutDown => "at 0: this PC shuts down",
            ExpiryAction.SignOut => "at 0: Windows signs out",
            ExpiryAction.LockWindows => "at 0: Windows locks",
            _ => $"stops with the right {Secret}"
        };
        SetEntered(0);
        UpdateCountdown(seconds);
    }

    internal void UpdateCountdown(int seconds)
    {
        string text = seconds.ToString(CultureInfo.InvariantCulture);
        if (Count.Text == text) return;
        Count.Text = text;
    }

    internal void ShowExpired()
    {
        Count.Visibility = Visibility.Collapsed;
    }

    internal void AlarmSecond(int left) => alarm?.Second(left);

    private void Arrange()
    {
        bool number = config.AlarmNumber, big = config.AlarmBigHeadline;
        double top = big ? number ? 128 : 300 : number ? 226 : 412;
        BigHeadline.Visibility = big ? Visibility.Visible : Visibility.Collapsed;
        BigHeadlineText.Text = Headline;
        BigHeadline.Margin = new Thickness(0, top - up, 0, 0);
        Panel.Visibility = AlarmBackdrop.NeedsPanel(config) ? Visibility.Visible : Visibility.Collapsed;
        Panel.Margin = new Thickness(0, top - 32 - up, 0, 0);
        BigHeadlineText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Panel.Width = Math.Max(280 * size + 100, big ? Math.Min(BigHeadline.MaxWidth, BigHeadlineText.DesiredSize.Width) + 112 : 0);
        Panel.Height = 440 + 140 * size - (top - 32);
    }

    internal void PinCheckUnavailable()
    {
        if (countdown)
        {
            Warn(words ? "PASSWORD CHECK UNAVAILABLE" : "PIN CHECK UNAVAILABLE");
            After(2400, () => { if (countdown) Warn(Denied); });
        }
        else SetHint(words ? "Password check unavailable. Use Ctrl+Alt+Del." : "PIN check unavailable. Use Ctrl+Alt+Del.");
    }

    internal void WrongDuringCountdown()
    {
        Warn(config.AlarmHeadline is null ? "ACCESS DENIED (again)" : $"Wrong {Secret}");
        After(1600, () => { if (countdown) Warn(Denied); });
    }

    internal void ShowFinal()
    {
        Count.Visibility = Visibility.Collapsed;
        SlotGroup.Visibility = Visibility.Collapsed;
        ClockGroup.Visibility = Visibility.Collapsed;
        FinalGroup.Visibility = Visibility.Visible;
        BigHeadline.Visibility = Panel.Visibility = Visibility.Collapsed;
        alarm?.Settle();
        FinalTitle.Text = expiry == ExpiryAction.SignOut ? "Signing out" : "Shutting down";
    }

    internal void UpdateClock()
    {
        var now = DateTime.Now;
        Time.Text = ClockText.Time(config, now);
        Date.Text = ClockText.Date(now);
    }

    private void Reset()
    {
        countdown = false;
        SetEntered(0);
        Count.Visibility = Visibility.Collapsed;
        Warning.Visibility = Visibility.Collapsed;
        Hint.Visibility = Visibility.Visible;
        LockNote.Visibility = Visibility.Collapsed;
        FinalGroup.Visibility = Visibility.Collapsed;
        SlotGroup.Visibility = Visibility.Visible;
        ClockGroup.Visibility = Visibility.Visible;
    }

    private static void Fade(UIElement e, double to, int ms, Action? done = null)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Out };
        if (done is not null) a.Completed += (_, _) => done();
        e.BeginAnimation(OpacityProperty, a);
    }

    private void After(int ms, Action action)
    {
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); action(); };
        t.Start();
    }
}
