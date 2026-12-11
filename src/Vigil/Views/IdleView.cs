using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Vigil.Core;

namespace Vigil.Views;

internal sealed class IdleView : Grid
{
    private static readonly Random Wander = new();
    private readonly VigilConfig config;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TranslateTransform place = new();
    private TextBlock? time, date;
    private int minute = -1;

    private IdleView(VigilConfig config, MonitorMode mode)
    {
        this.config = config;
        Background = Brushes.Black;
        ClipToBounds = true;
        if (mode == MonitorMode.Picture && AlarmFiles.Picture(config.IdlePicture) is { } file && Pictures.Open(file, "idle picture") is { } picture) Children.Add(picture);
        else Clock(mode == MonitorMode.Clock);
        Unloaded += (_, _) => timer.Stop();
    }

    internal static IdleView? For(VigilConfig config, MonitorMode mode)
    {
        if (mode is not (MonitorMode.Clock or MonitorMode.Picture)) return null;
        if (mode == MonitorMode.Picture && AlarmFiles.Picture(config.IdlePicture) is null) return null;
        try { return new IdleView(config, mode); }
        catch (Exception ex) { Log.Write("Idle screen: " + ex.GetType().Name); return null; }
    }

    private void Clock(bool wanted)
    {
        if (!wanted) return;
        var font = new FontFamily("Segoe UI");
        var dim = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C));
        dim.Freeze();
        time = new TextBlock { FontFamily = font, FontWeight = FontWeights.Light, FontSize = 170, Foreground = dim, HorizontalAlignment = HorizontalAlignment.Center };
        date = new TextBlock { FontFamily = font, FontSize = 26, Foreground = dim, HorizontalAlignment = HorizontalAlignment.Center };
        var all = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = place, Children = { time, date } };
        if (config.Note is { } note)
            all.Children.Add(new TextBlock { Text = note, FontFamily = font, FontWeight = FontWeights.Light, FontSize = 44, Foreground = dim, MaxWidth = 1300, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 56, 0, 0) });
        Children.Add(new Viewbox { Child = new Grid { Width = 1600, Height = 900, Children = { all } } });
        timer.Tick += (_, _) => Tick();
        timer.Start();
        Tick();
    }

    private void Tick()
    {
        var now = DateTime.Now;
        time!.Text = ClockText.Time(config, now);
        date!.Text = ClockText.Date(now);
        if (now.Minute == minute) return;
        minute = now.Minute;
        place.X = Wander.Next(-120, 121);
        place.Y = Wander.Next(-90, 91);
    }
}

internal static class ClockText
{
    internal static string Time(VigilConfig c, DateTime now)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        string pattern = c.ClockHours switch
        {
            ClockHours.Twelve => "h:mm",
            ClockHours.TwentyFour => "HH:mm",
            _ => culture.DateTimeFormat.ShortTimePattern.Replace("tt", "").Replace("t", "").Trim(),
        };
        return now.ToString(c.ClockSeconds ? pattern + ":ss" : pattern, culture);
    }

    internal static string Date(DateTime now) => now.ToString("dddd, MMMM d", System.Globalization.CultureInfo.CurrentCulture);
}

internal static class Pictures
{
    internal static FrameworkElement? Open(string file, string what, Action? failed = null)
    {
        try
        {
            if (AlarmFiles.IsVideo(file) || file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            {
                var video = new MediaElement { Source = new Uri(file), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, IsMuted = true, Stretch = Stretch.UniformToFill };
                video.MediaEnded += (_, _) => { video.Position = TimeSpan.FromMilliseconds(1); video.Play(); };
                video.MediaFailed += (_, e) =>
                {
                    Log.Write($"The {what} won't play: {e.ErrorException?.Message}");
                    (video.Parent as Panel)?.Children.Remove(video);
                    failed?.Invoke();
                };
                video.Play();
                return video;
            }
            var picture = new System.Windows.Media.Imaging.BitmapImage();
            picture.BeginInit();
            picture.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            picture.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile;
            picture.DecodePixelWidth = 2560;
            picture.UriSource = new Uri(file);
            picture.EndInit();
            picture.Freeze();
            return new Image { Source = picture, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        catch (Exception ex)
        {
            Log.Write($"The {what} won't open: {ex.GetType().Name}");
            return null;
        }
    }
}
