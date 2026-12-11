using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Vigil.Core;

internal static class TestDrive
{
    private static string? Script => TestMode.On ? Paths.Env("VIGIL_TEST_DRIVE") : null;

    internal static bool On => Script is not null;

    internal static void Run(Action<string> line)
    {
        if (Script is not { } file) return;
        int done = 0;
        new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.ContextIdle, (_, _) =>
        {
            string[] lines;
            try
            {
                using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                lines = new StreamReader(f).ReadToEnd().Split('\n')[..^1];
            }
            catch (IOException) { return; }
            if (done < lines.Length) line(lines[done++]);
        }, Dispatcher.CurrentDispatcher);
    }

    internal static void Drive(Window window) => Run(line =>
    {
        string[] p = line.Split(' ', 2);
        string what = p.Length > 1 ? p[1] : "";
        try
        {
            switch (p[0])
            {
                case "click": Click(Find(window, what)); Log.Write("Drive: clicked " + what); break;
                case "fill":
                    string[] f = what.Split('=', 2);
                    var box = Find(window, f[0], c => c is TextBox or PasswordBox or RangeBase or ComboBox);
                    if (box is PasswordBox pb) pb.Password = f[1];
                    else if (box is TextBox tb) { tb.Focus(); tb.Text = f[1]; tb.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent)); }
                    else if (box is RangeBase range) range.Value = double.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture);
                    else if (box is ComboBox combo) combo.SelectedIndex = int.Parse(f[1]);
                    Log.Write("Drive: filled " + f[0]);
                    break;
                case "dump": Log.Write("Drive: " + string.Join(" | ", Controls(window).Select(Describe))); break;
                case "close": window.Close(); break;
                case "size": (window.Width, window.Height) = (double.Parse(what.Split(' ')[0]), double.Parse(what.Split(' ')[1])); break;
            }
        }
        catch (Exception ex) { Log.Write($"Drive: \"{line}\" failed: {ex.Message}"); }
    });

    private static IEnumerable<FrameworkElement> Controls(DependencyObject under)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var child = VisualTreeHelper.GetChild(under, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is ButtonBase or TextBoxBase or PasswordBox or RangeBase or Selector and not ListBox || child is ListBoxItem) yield return (FrameworkElement)child;
            foreach (var deeper in Controls(child)) yield return deeper;
        }
    }

    private static string[] Names(FrameworkElement e) => new[] { e.Name, AutomationProperties.GetName(e), Text(e) }.Where(n => n.Length > 0).ToArray();

    private static string Text(DependencyObject e)
    {
        if (e is TextBoxBase or PasswordBox) return "";
        if (e is TextBlock t) return t.Text;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(e); i++)
            if (Text(VisualTreeHelper.GetChild(e, i)) is { Length: > 0 } found) return found;
        return "";
    }

    private static string Describe(FrameworkElement e) => e.GetType().Name + " " + string.Join("/", Names(e).Distinct())
        + (e.IsEnabled ? "" : " (disabled)") + (e is ToggleButton { IsChecked: true } or ListBoxItem { IsSelected: true } ? " (on)" : "") + (e is TextBox tb ? " = " + tb.Text : "");

    private static FrameworkElement Find(Window window, string name, Func<FrameworkElement, bool>? kind = null) =>
        Controls(window).FirstOrDefault(c => c.IsEnabled && kind?.Invoke(c) != false && Names(c).Contains(name, StringComparer.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("no such control to use");

    private static void Click(FrameworkElement e)
    {
        var peer = UIElementAutomationPeer.CreatePeerForElement(e);
        if (e is RadioButton r) r.IsChecked = true;
        if (e is ListBoxItem item) item.IsSelected = true;
        else if (peer?.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) invoke.Invoke();
        else if (peer?.GetPattern(PatternInterface.Toggle) is IToggleProvider toggle) toggle.Toggle();
        else if (e is RadioButton) { }
        else throw new InvalidOperationException("can't be clicked");
    }

    internal static List<DisplayInfo>? Monitors { get; private set; } = Script is null ? null : Parse(Paths.Env("VIGIL_TEST_MONITORS"));

    internal static void SetMonitors(string spec) => Monitors = Parse(spec);

    private static List<DisplayInfo>? Parse(string? spec) => string.IsNullOrWhiteSpace(spec) ? null : spec.Split(';').Select((m, i) =>
    {
        string[] p = m.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int x = int.Parse(p[1]), y = int.Parse(p[2]);
        return new DisplayInfo(0, @"\.\DISPLAY" + (i + 1), p[0], new Native.Rect { Left = x, Top = y, Right = x + int.Parse(p[3]), Bottom = y + int.Parse(p[4]) }, i == 0) { Name = p[0] };
    }).ToList();
}
