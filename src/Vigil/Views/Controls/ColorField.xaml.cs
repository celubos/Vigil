using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Vigil.Core;

namespace Vigil.Views;

public partial class ColorField : UserControl
{
    private readonly List<(RadioButton Button, string? Hex)> swatches = [];
    private string? value;
    private string fallback = "#000000", remark = "";
    private bool filling;

    public ColorField()
    {
        InitializeComponent();
        Hex.TextChanged += (_, _) => Typed(left: false);
        Hex.LostKeyboardFocus += (_, _) => Typed(left: true);
    }

    internal event Action<string?>? Picked;

    internal void Offer(string label, params (string Name, string Hex)[] colors)
    {
        AutomationProperties.SetName(Hex, label + " as a hex value, like #4EC9B0");
        string group = "Colors" + GetHashCode();
        Add(colors.Length > 0 ? "The usual" : label, null);
        foreach (var (name, hex) in colors) Add(name, hex);

        void Add(string name, string? hex)
        {
            var button = new RadioButton { GroupName = group, ToolTip = name, Style = (Style)FindResource("Swatch") };
            AutomationProperties.SetName(button, name);
            button.Checked += (_, _) => { if (!filling) Picked?.Invoke(hex); };
            swatches.Add((button, hex));
            Swatches.Children.Add(button);
        }
    }

    internal void Show(string? chosen, string usual, string usualName, string note = "")
    {
        filling = true;
        value = chosen;
        fallback = usual;
        remark = note;
        string now = chosen ?? usual;
        foreach (var (button, hex) in swatches)
        {
            string color = hex ?? usual;
            Themes.TryParse(color, out var c);
            button.Background = new SolidColorBrush(c);
            button.Foreground = Themes.Contrast(c, Colors.Black) > Themes.Contrast(c, Colors.White) ? Brushes.Black : Brushes.White;
            button.Visibility = hex is not null && Same(hex, usual) ? Visibility.Collapsed : Visibility.Visible;
            button.IsChecked = button.Visibility == Visibility.Visible && Same(color, now);
            if (hex is null) { button.ToolTip = usualName; AutomationProperties.SetName(button, usualName); }
        }
        if (!Hex.IsKeyboardFocused) Hex.Text = now;
        Fx.SetBad(Hex, false);
        Words.Say(note);
        filling = false;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Typed(bool left)
    {
        if (filling) return;
        string text = Hex.Text.Trim();
        if (Themes.TryParse(text, out var color))
        {
            string hex = Themes.Hex(color);
            Fx.SetBad(Hex, false);
            Words.Say(remark);
            if (!Same(hex, value ?? fallback)) Picked?.Invoke(Same(hex, fallback) ? null : hex);
        }
        else if (left) Show(value, fallback, AutomationProperties.GetName(swatches[0].Button), remark);
        else
        {
            bool bad = text.Length >= 7 || text.TrimStart('#').Any(ch => !char.IsAsciiHexDigit(ch));
            Fx.SetBad(Hex, bad);
            Words.Say("Six digits, like #4EC9B0.", bad ? NoteKind.Bad : NoteKind.Plain);
        }
    }
}
