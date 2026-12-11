using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Vigil.Views;

public partial class ResetBar : UserControl
{
    public ResetBar()
    {
        InitializeComponent();
        Ask.Click += (_, _) => Confirm();
        No.Click += (_, _) => { Back(); Ask.Focus(); };
        Yes.Click += (_, _) => { Back(); Ask.Focus(); Confirmed?.Invoke(); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || Sure.Visibility != Visibility.Visible) return;
            Back();
            Ask.Focus();
            e.Handled = true;
        };
    }

    internal event Action? Confirmed;

    internal Func<string> Words { private get; set; } = () => "";

    internal void Confirm()
    {
        Question.Text = Words();
        Ask.Visibility = Visibility.Collapsed;
        Sure.Visibility = Visibility.Visible;
        Fx.Arrive(Sure);
        No.Focus();
    }

    internal void Back()
    {
        Sure.Visibility = Visibility.Collapsed;
        Ask.Visibility = Visibility.Visible;
    }
}
