using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Vigil.Core;

namespace Vigil.Views;

internal static class Look
{
    internal static void Apply(VigilConfig c)
    {
        if (Application.Current is not { } app) return;
        var p = Themes.Apply(app.Resources, c);
        Color rail = (Themes.Find(c.Theme) ?? Themes.Default).Board;
        Set("Rail", rail);
        Set("Line", Themes.Mix(p.Surface, Colors.White, 0.06));
        Set("Hover", Themes.Mix(p.Surface, Colors.White, 0.05));
        Set("Outline", Lighten(p.Edge, p.Surface, 3.2));
        Set("AccentText", Lighten(p.Accent, p.Input, 4.6));
        Set("AccentStrongHover", Themes.Mix(p.AccentStrong, Colors.Black, 0.14));
        foreach (Window w in app.Windows) Caption(w);

        void Set(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            app.Resources[key] = brush;
        }
    }

    private static Color Lighten(Color c, Color on, double contrast)
    {
        for (double t = 0; t < 1; t += 0.02)
        {
            var l = Themes.Mix(c, Colors.White, t);
            if (Themes.Contrast(l, on) >= contrast) return l;
        }
        return Colors.White;
    }

    internal static void Caption(Window w)
    {
        if (w is not (OnboardingWindow or SettingsWindow or Ask)) return;
        nint hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == 0 || Application.Current?.TryFindResource("Rail") is not SolidColorBrush rail) return;
        int dark = 1, caption = rail.Color.R | rail.Color.G << 8 | rail.Color.B << 16;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
    }

    internal static void Fit(Window w)
    {
        var area = SystemParameters.WorkArea;
        w.MinWidth = Math.Min(w.MinWidth, area.Width);
        w.MinHeight = Math.Min(w.MinHeight, area.Height);
        w.Width = Math.Min(w.Width, area.Width);
        w.Height = Math.Min(w.Height, area.Height);
    }
}

public static class Fx
{
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static bool Moving(UIElement e) => SystemParameters.ClientAreaAnimation && e is FrameworkElement { IsLoaded: true };

    public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached("Shown", typeof(bool), typeof(Fx),
        new PropertyMetadata(false, (d, e) => { if (d is UIElement el) To(el, (bool)e.NewValue ? 1 : 0, 120); }));
    public static bool GetShown(DependencyObject d) => (bool)d.GetValue(ShownProperty);
    public static void SetShown(DependencyObject d, bool value) => d.SetValue(ShownProperty, value);

    public static readonly DependencyProperty SlideProperty = DependencyProperty.RegisterAttached("Slide", typeof(double), typeof(Fx),
        new PropertyMetadata(0.0, (d, e) => { if (d is FrameworkElement el) SlideTo(el, (double)e.NewValue); }));
    public static double GetSlide(DependencyObject d) => (double)d.GetValue(SlideProperty);
    public static void SetSlide(DependencyObject d, double value) => d.SetValue(SlideProperty, value);

    public static readonly DependencyProperty BadProperty = DependencyProperty.RegisterAttached("Bad", typeof(bool), typeof(Fx), new PropertyMetadata(false));
    public static bool GetBad(DependencyObject d) => (bool)d.GetValue(BadProperty);
    public static void SetBad(DependencyObject d, bool value) => d.SetValue(BadProperty, value);

    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(Fx), new PropertyMetadata(""));
    public static string GetHint(DependencyObject d) => (string)d.GetValue(HintProperty);
    public static void SetHint(DependencyObject d, string value) => d.SetValue(HintProperty, value);

    public static readonly DependencyProperty ArrivesProperty = DependencyProperty.RegisterAttached("Arrives", typeof(bool), typeof(Fx),
        new PropertyMetadata(false, (d, e) => { if (d is UIElement el && (bool)e.NewValue) el.IsVisibleChanged += (_, _) => { if (el.IsVisible) Arrive(el); }; }));
    public static bool GetArrives(DependencyObject d) => (bool)d.GetValue(ArrivesProperty);
    public static void SetArrives(DependencyObject d, bool value) => d.SetValue(ArrivesProperty, value);

    public static readonly DependencyProperty GroupProperty = DependencyProperty.RegisterAttached("Group", typeof(bool), typeof(Fx),
        new PropertyMetadata(false, (d, e) => { if (d is Panel p && (bool)e.NewValue) MakeGroup(p); }));
    public static bool GetGroup(DependencyObject d) => (bool)d.GetValue(GroupProperty);
    public static void SetGroup(DependencyObject d, bool value) => d.SetValue(GroupProperty, value);

    private static void MakeGroup(Panel panel)
    {
        panel.Loaded += (_, _) => TabStop();
        panel.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) => TabStop()));
        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.OriginalSource is not RadioButton from || Keyboard.Modifiers != ModifierKeys.None) return;
            int columns = panel is UniformGrid { Columns: > 1 } g ? g.Columns : 1;
            int by = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -columns, Key.Down => columns, _ => 0 };
            if (by == 0) return;
            e.Handled = true;
            var open = panel.Children.OfType<RadioButton>().Where(r => r is { IsEnabled: true, Visibility: Visibility.Visible }).ToList();
            int at = open.IndexOf(from) + by;
            if (open.Count == 0 || (columns > 1 && (at < 0 || at >= open.Count))) return;
            var to = open[(at + open.Count) % open.Count];
            to.IsChecked = true;
            to.Focus();
        };

        void TabStop()
        {
            var all = panel.Children.OfType<RadioButton>().ToList();
            var chosen = all.FirstOrDefault(r => r.IsChecked == true) ?? all.FirstOrDefault(r => r.IsEnabled);
            foreach (var r in all) r.IsTabStop = r == chosen;
        }
    }

    internal static void Sized(FrameworkElement e, Action<Window> fit)
    {
        Window? window = null;
        void Fit(object sender, SizeChangedEventArgs _) => fit(window!);
        e.Loaded += (_, _) =>
        {
            if (window is not null || (window = Window.GetWindow(e)) is null) return;
            window.SizeChanged += Fit;
            fit(window);
        };
        e.Unloaded += (_, _) =>
        {
            if (window is null) return;
            window.SizeChanged -= Fit;
            window = null;
        };
    }

    internal static void To(UIElement e, double opacity, int ms)
    {
        if (!Moving(e))
        {
            e.BeginAnimation(UIElement.OpacityProperty, null);
            e.Opacity = opacity;
            return;
        }
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Out });
    }

    internal static void Arrive(UIElement e)
    {
        if (!Moving(e)) return;
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.3, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = Out });
    }

    private static void SlideTo(FrameworkElement e, double x)
    {
        if (e.RenderTransform is not TranslateTransform { IsFrozen: false } t) e.RenderTransform = t = new TranslateTransform();
        if (!Moving(e))
        {
            t.BeginAnimation(TranslateTransform.XProperty, null);
            t.X = x;
        }
        else t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(120)) { EasingFunction = Out });
    }
}
