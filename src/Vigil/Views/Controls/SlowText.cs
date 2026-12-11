using System.Windows.Controls;
using System.Windows.Threading;

namespace Vigil.Views;

internal sealed class SlowText
{
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly TextBox box;
    private readonly Action<string?> save;
    private bool filling;

    internal SlowText(TextBox box, Action<string?> save)
    {
        (this.box, this.save) = (box, save);
        settle.Tick += (_, _) => Flush();
        box.TextChanged += (_, _) => { if (!filling) { settle.Stop(); settle.Start(); } };
        box.LostKeyboardFocus += (_, _) => Flush();
    }

    internal void Show(string? words)
    {
        if (box.IsKeyboardFocused || settle.IsEnabled || box.Text == (words ?? "")) return;
        filling = true;
        box.Text = words ?? "";
        filling = false;
    }

    internal void Flush()
    {
        if (!settle.IsEnabled) return;
        settle.Stop();
        save(box.Text.Trim() is { Length: > 0 } words ? words : null);
    }
}
