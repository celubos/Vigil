using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Vigil.Core;

namespace Vigil.Views;

internal sealed class AlarmBackdrop : Grid
{
    private static readonly IEasingFunction Out = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
    private readonly VigilConfig config;
    private readonly Palette palette;
    private readonly SolidColorBrush fill;
    private readonly DispatcherTimer half;
    private Rectangle? wash;
    private TextBlock? number;
    private MediaElement? video;
    private bool second;

    internal AlarmBackdrop(VigilConfig config, bool words = false)
    {
        this.config = config;
        palette = Themes.Resolve(config);
        Background = fill = new SolidColorBrush(palette.Alarm);
        half = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        half.Tick += (_, _) => { half.Stop(); Hit(); };
        if (AlarmFiles.Picture(config.AlarmPicture) is { } file) Fill(file);
        if (words) Write();
        Loaded += (_, _) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
    }

    internal static bool NeedsPanel(VigilConfig c)
    {
        var p = Themes.Resolve(c);
        return AlarmFiles.Picture(c.AlarmPicture) is not null || Themes.Contrast(Colors.White, p.Alarm) < 4.5
            || c.AlarmFlash && Themes.Contrast(Colors.White, p.AlarmHot) < 3;
    }

    internal static Brush Panel { get; } = Frozen(Color.FromArgb(0xB8, 0, 0, 0));

    internal void Second(int left)
    {
        if (number is not null) number.Text = left > 0 ? left.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
        if (!config.AlarmFlash) return;
        Hit();
        if (config.FlashesPerSecond > 1) half.Start();
    }

    internal void Settle()
    {
        half.Stop();
        fill.BeginAnimation(SolidColorBrush.ColorProperty, null);
        wash?.BeginAnimation(OpacityProperty, null);
        video?.Pause();
        if (NeedsPanel(config)) Children.Add(new Rectangle { Fill = Panel });
    }

    private void Hit()
    {
        var fade = TimeSpan.FromMilliseconds(config.FlashesPerSecond > 1 ? 400 : 650);
        second = !second;
        bool two = config.FlashColor is not null;
        var color = two && !second ? palette.Alarm : palette.AlarmHot;
        if (wash is not null)
        {
            wash.Fill = Frozen(two ? color : palette.Alarm);
            wash.BeginAnimation(OpacityProperty, new DoubleAnimation(0.7, 0, fade) { EasingFunction = Out });
        }
        else if (two) fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(color, TimeSpan.FromMilliseconds(90)));
        else fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(palette.AlarmHot, palette.Alarm, fade) { EasingFunction = Out });
    }

    private void Fill(string file)
    {
        var picture = Pictures.Open(file, "alarm picture", failed: () =>
        {
            Children.Remove(wash);
            wash = null;
        });
        if (picture is null) return;
        video = picture as MediaElement;
        Children.Add(picture);
        Children.Add(wash = new Rectangle { Fill = Frozen(palette.Alarm), Opacity = 0 });
        ClipToBounds = true;
    }

    private void Write()
    {
        var font = new FontFamily("Segoe UI");
        var lines = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(new Viewbox
        {
            StretchDirection = StretchDirection.DownOnly, MaxWidth = 1240,
            Child = new TextBlock { Text = config.AlarmHeadline ?? "ACCESS DENIED", FontFamily = font, FontWeight = FontWeights.Light, FontSize = 72, Foreground = Brushes.White },
        });
        if (config.AlarmNumber)
            lines.Children.Add(number = new TextBlock { FontFamily = font, FontWeight = FontWeights.Light, FontSize = 150, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
        var panel = new Border { Padding = new Thickness(56, 32, 56, 32), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = lines };
        if (NeedsPanel(config)) panel.Background = Panel;
        Children.Add(new Viewbox { Child = new Grid { Width = 1600, Height = 900, Children = { panel } } });
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
