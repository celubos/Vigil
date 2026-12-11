using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Vigil.Core;

namespace Vigil.Views;

public class MonitorTile : RadioButton
{
    public static readonly DependencyProperty NumberProperty = Dp.Text<MonitorTile>(nameof(Number));
    public static readonly DependencyProperty MonitorNameProperty = Dp.Text<MonitorTile>(nameof(MonitorName));
    public static readonly DependencyProperty TurnsOffProperty = Dp.Flag<MonitorTile>(nameof(TurnsOff));
    public static readonly DependencyProperty LeftVisibleProperty = Dp.Flag<MonitorTile>(nameof(LeftVisible));
    public static readonly DependencyProperty HasPromptProperty = Dp.Flag<MonitorTile>(nameof(HasPrompt));
    public static readonly DependencyProperty NarrowProperty = Dp.Flag<MonitorTile>(nameof(Narrow));

    public static readonly DependencyProperty ShortProperty = Dp.Flag<MonitorTile>(nameof(Short));

    public static readonly DependencyProperty ShowsClockProperty = Dp.Flag<MonitorTile>(nameof(ShowsClock));
    public static readonly DependencyProperty ShowsPictureProperty = Dp.Flag<MonitorTile>(nameof(ShowsPicture));
    public static readonly DependencyProperty TimeProperty = Dp.Text<MonitorTile>(nameof(Time));
    public static readonly DependencyProperty PictureProperty = DependencyProperty.Register(nameof(Picture), typeof(ImageSource), typeof(MonitorTile), new PropertyMetadata(null));

    public bool ShowsClock { get => (bool)GetValue(ShowsClockProperty); set => SetValue(ShowsClockProperty, value); }
    public bool ShowsPicture { get => (bool)GetValue(ShowsPictureProperty); set => SetValue(ShowsPictureProperty, value); }
    public string Time { get => (string)GetValue(TimeProperty); set => SetValue(TimeProperty, value); }
    public ImageSource? Picture { get => (ImageSource?)GetValue(PictureProperty); set => SetValue(PictureProperty, value); }
    public string Number { get => (string)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }
    public string MonitorName { get => (string)GetValue(MonitorNameProperty); set => SetValue(MonitorNameProperty, value); }
    public bool TurnsOff { get => (bool)GetValue(TurnsOffProperty); set => SetValue(TurnsOffProperty, value); }
    public bool LeftVisible { get => (bool)GetValue(LeftVisibleProperty); set => SetValue(LeftVisibleProperty, value); }
    public bool HasPrompt { get => (bool)GetValue(HasPromptProperty); set => SetValue(HasPromptProperty, value); }
    public bool Narrow { get => (bool)GetValue(NarrowProperty); set => SetValue(NarrowProperty, value); }

    public bool Short { get => (bool)GetValue(ShortProperty); set => SetValue(ShortProperty, value); }

    internal DisplayInfo? Display { get => MonitorMap.DisplayOf(this); init => MonitorMap.SetDisplay(this, value); }
}

public class MonitorMap : Panel
{
    private const double Gap = 6;

    public bool Snug { get; set; }

    private static readonly DependencyProperty DisplayProperty = DependencyProperty.RegisterAttached("Display", typeof(object), typeof(MonitorMap), new PropertyMetadata(null));

    internal static DisplayInfo? DisplayOf(DependencyObject d) => d.GetValue(DisplayProperty) as DisplayInfo;
    internal static void SetDisplay(DependencyObject d, DisplayInfo? value) => d.SetValue(DisplayProperty, value);

    private IEnumerable<UIElement> Tiles => InternalChildren.OfType<UIElement>().Where(t => DisplayOf(t) is not null);

    private (Rect All, double Scale) Fit(Size room)
    {
        var all = Rect.Empty;
        foreach (var t in Tiles) all.Union(Bounds(t));
        if (all.IsEmpty || all.Width <= 0 || all.Height <= 0) return (new Rect(0, 0, 1, 1), 0);
        double biggest = Tiles.Count() == 1 ? 0.8 : 1;
        return (all, biggest * Math.Min(room.Width / all.Width, room.Height / all.Height));
    }

    private static Rect Bounds(UIElement t)
    {
        var b = DisplayOf(t)!.Bounds;
        return new Rect(b.Left, b.Top, Math.Max(1, b.Width), Math.Max(1, b.Height));
    }

    protected override Size MeasureOverride(Size room)
    {
        double width = double.IsInfinity(room.Width) ? 500 : room.Width;
        var (all, _) = Fit(new Size(width, 1));
        var size = new Size(width, Math.Min(room.Height, Snug ? all.Height * width / all.Width : Math.Clamp(all.Height * width / all.Width, 150, 280)));
        var (_, scale) = Fit(size);
        if (Snug) size = new Size(all.Width * scale, all.Height * scale);
        foreach (var t in Tiles)
        {
            var b = Bounds(t);
            if (t is MonitorTile tile)
            {
                tile.Narrow = b.Width * scale < 96;
                tile.Short = b.Height * scale < 86 || b.Width * scale < 86;
            }
            t.Measure(new Size(Math.Max(0, b.Width * scale - Gap), Math.Max(0, b.Height * scale - Gap)));
        }
        return size;
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (all, scale) = Fit(size);
        double dx = (size.Width - all.Width * scale) / 2, dy = (size.Height - all.Height * scale) / 2;
        foreach (var t in Tiles)
        {
            var b = Bounds(t);
            t.Arrange(new Rect(dx + (b.Left - all.Left) * scale + Gap / 2, dy + (b.Top - all.Top) * scale + Gap / 2,
                Math.Max(0, b.Width * scale - Gap), Math.Max(0, b.Height * scale - Gap)));
        }
        return size;
    }
}
