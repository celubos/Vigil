using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Vigil.Core;

internal sealed record Theme(string Id, string Name, Color Accent, Color Board, Color Surface, Color Input, Color Edge);

internal sealed record Palette(
    Color Board, Color Surface, Color Input, Color Edge, Color Ink, Color InkBright, Color InkMuted,
    Color Accent, Color AccentStrong, Color AccentStrongHover, Color QuietHover, Color QuietPressed,
    Color Alarm, Color AlarmHot, Color ErrorText, Color Selection);

internal static class Themes
{
    internal static readonly Theme Default = New("vigil", "Vigil", "#4EC9B0", "#181818", "#1F1F1F", "#313131", "#3C3C3C");

    internal static readonly IReadOnlyList<Theme> All =
    [
        Default,
        New("harbor", "Harbor", "#7FB2E5", "#15181C", "#1B1F24", "#2A3038", "#38404A"),
        New("ember", "Ember", "#E0A066", "#1A1715", "#211D1A", "#332D28", "#423A33"),
        New("fern", "Fern", "#9CC27A", "#161915", "#1C201B", "#2B312A", "#394137"),
        New("plum", "Plum", "#C3A1DC", "#191619", "#201C21", "#312B33", "#403843"),
        New("graphite", "Graphite", "#C9CDD2", "#161718", "#1D1E20", "#2D2F32", "#3B3D41"),
    ];

    internal static readonly IReadOnlyList<(string Name, Color Color)> AlarmColors =
    [
        ("Red", Parse("#B42318")), ("Orange", Parse("#A8480C")), ("Blue", Parse("#1D4F9E")),
        ("Purple", Parse("#6B35A8")), ("Pink", Parse("#B0286E")), ("Green", Parse("#1F6F3A")), ("Yellow", Parse("#F2C230")),
    ];

    internal static Theme? Find(string? id) => All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    internal static Palette Resolve(VigilConfig c)
    {
        var t = Find(c.Theme) ?? Default;
        Color accent = TryParse(c.Accent, out var own) ? Readable(own, t.Input, 3.0) : t.Accent;
        Color strong = Darken(accent, Colors.White, 4.6);
        Color alarm = TryParse(c.AlarmColor, out var a) ? a : AlarmColors[0].Color;
        Color hot = TryParse(c.FlashColor, out var f) ? f
            : alarm == AlarmColors[0].Color ? Parse("#E0382B")
            : Mix(alarm, Contrast(Colors.White, alarm) < 3 ? Colors.Black : Colors.White, 0.18);
        return new Palette(
            Board: c.BlackBackground ? Colors.Black : t.Board, Surface: t.Surface, Input: t.Input, Edge: t.Edge,
            Ink: Parse("#CCCCCC"), InkBright: Colors.White, InkMuted: Parse("#9D9D9D"),
            Accent: accent, AccentStrong: strong, AccentStrongHover: Mix(strong, Colors.Black, 0.14),
            QuietHover: t.Edge, QuietPressed: Mix(t.Edge, Colors.White, 0.06),
            Alarm: alarm, AlarmHot: hot, ErrorText: Parse("#F14C4C"),
            Selection: Mix(t.Surface, accent, 0.35));
    }

    internal static Palette Apply(ResourceDictionary resources, VigilConfig c)
    {
        var p = Resolve(c);
        void Set(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
            resources[key + "Color"] = color;
        }
        Set("Board", p.Board); Set("Surface", p.Surface); Set("Input", p.Input); Set("Edge", p.Edge);
        Set("Ink", p.Ink); Set("InkBright", p.InkBright); Set("InkMuted", p.InkMuted);
        Set("Accent", p.Accent); Set("AccentStrong", p.AccentStrong); Set("AccentStrongHover", p.AccentStrongHover);
        Set("QuietHover", p.QuietHover); Set("QuietPressed", p.QuietPressed);
        Set("Alarm", p.Alarm); Set("AlarmHot", p.AlarmHot); Set("ErrorText", p.ErrorText); Set("Selection", p.Selection);
        return p;
    }

    internal static bool TryParse(string? text, out Color color)
    {
        color = default;
        string s = (text ?? "").Trim().TrimStart('#');
        if (s.Length != 6 || !uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint v)) return false;
        color = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    internal static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    internal static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double L(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    internal static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    private static Color Darken(Color c, Color text, double contrast)
    {
        for (double t = 0; t < 1; t += 0.02)
        {
            var d = Mix(c, Colors.Black, t);
            if (Contrast(d, text) >= contrast) return d;
        }
        return Colors.Black;
    }

    private static Color Readable(Color c, Color background, double contrast)
    {
        for (double t = 0; t < 1; t += 0.02)
        {
            var l = Mix(c, Colors.White, t);
            if (Contrast(l, background) >= contrast) return l;
        }
        return Colors.White;
    }

    private static Color Parse(string hex) => TryParse(hex, out var c) ? c : throw new FormatException(hex);

    private static Theme New(string id, string name, string accent, string board, string surface, string input, string edge) =>
        new(id, name, Parse(accent), Parse(board), Parse(surface), Parse(input), Parse(edge));
}
