using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Vigil.Core;

namespace Vigil.Views;

public partial class HotkeyBox : UserControl
{
    private string keys = "";
    private bool filling;

    public HotkeyBox()
    {
        InitializeComponent();
        Box.PreviewKeyDown += OnKey;
        Box.GotKeyboardFocus += (_, _) => { Draw([]); Problem.Clear(); Fill(""); };
        Box.LostKeyboardFocus += (_, _) => { Problem.Clear(); Show(keys); };
        Box.TextChanged += (_, _) => { if (!filling) Take(Core.Hotkey.Parse(Box.Text)); };
    }

    internal event Action<string>? Picked;

    internal void Show(string hotkey)
    {
        keys = hotkey;
        if (Box.IsKeyboardFocused) return;
        Fill(hotkey);
        Draw(hotkey.Split('+'));
        AutomationProperties.SetHelpText(Box, hotkey);
    }

    private void Fill(string text)
    {
        filling = true;
        Box.Text = text;
        filling = false;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var held = Keyboard.Modifiers;
        if (key == Key.Tab && (held & ~ModifierKeys.Shift) == 0) return;
        e.Handled = true;
        if (key == Key.Escape) { Leave(); return; }
        bool ctrl = held.HasFlag(ModifierKeys.Control), alt = held.HasFlag(ModifierKeys.Alt), shift = held.HasFlag(ModifierKeys.Shift);
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            Draw(new[] { ctrl ? "Ctrl" : "", alt ? "Alt" : "", shift ? "Shift" : "" }.Where(k => k.Length > 0));
            return;
        }
        string name = key switch
        {
            >= Key.A and <= Key.Z => key.ToString(),
            >= Key.D0 and <= Key.D9 => key.ToString()[1..],
            >= Key.NumPad0 and <= Key.NumPad9 => key.ToString()[6..],
            >= Key.F1 and <= Key.F12 => key.ToString(),
            _ => "",
        };
        var made = new Hotkey(ctrl, alt, shift, name);
        if (made.Problem is { } wrong) { Draw([]); Problem.Say(wrong, NoteKind.Bad); }
        else Take(made);
    }

    private void Take(Hotkey? made)
    {
        if (made is null) return;
        Problem.Clear();
        bool other = made.ToString() != keys;
        keys = made.ToString();
        Leave();
        if (other) Picked?.Invoke(keys);
    }

    private void Leave()
    {
        if (Box.IsKeyboardFocused) Box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        Show(keys);
    }

    private void Draw(IEnumerable<string> caps)
    {
        Caps.Children.Clear();
        foreach (string cap in caps)
        {
            var word = new TextBlock { Text = cap, FontSize = 12, Margin = new Thickness(7, 1, 7, 2) };
            word.SetResourceReference(TextBlock.FontFamilyProperty, "Ui");
            word.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            var key = new Border { Child = word, CornerRadius = new CornerRadius(2), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0) };
            key.SetResourceReference(Border.BorderBrushProperty, "Outline");
            key.SetResourceReference(Border.BackgroundProperty, "Surface");
            Caps.Children.Add(key);
        }
        Box.Opacity = 1;
        Fx.SetHint(Box, Caps.Children.Count == 0 ? "Press the keys" : "");
    }
}
