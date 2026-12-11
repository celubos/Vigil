using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Vigil.Views;

internal sealed class Ask : Window
{
    private Ask(string heading, string text, string yes, string? no, string? tick)
    {
        Title = "Vigil";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = Application.Current.MainWindow is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        if (WindowStartupLocation == WindowStartupLocation.CenterOwner) Owner = Application.Current.MainWindow;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "Surface");
        System.Windows.Media.TextOptions.SetTextFormattingMode(this, System.Windows.Media.TextFormattingMode.Display);

        var yesButton = new Button { Content = yes, IsDefault = true, IsCancel = no is null, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0), Style = (Style)FindResource("AccentButton") };
        yesButton.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        if (no is not null) buttons.Children.Add(new Button { Content = no, IsCancel = true, MinWidth = 96, Style = (Style)FindResource("QuietButton") });
        buttons.Children.Add(yesButton);

        var all = new StackPanel();
        all.Children.Add(new TextBlock { Text = heading, Style = (Style)FindResource("Section"), Margin = new Thickness(0) });
        if (text.Length > 0) all.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Body"), Margin = new Thickness(0, 8, 0, 0) });
        if (tick is not null) all.Children.Add(Tick = new CheckBox { Content = tick, Style = (Style)FindResource("Check"), Margin = new Thickness(0, 16, 0, 0) });
        all.Children.Add(buttons);
        Content = new Border { Padding = new Thickness(24, 20, 24, 24), Child = all };

        SourceInitialized += (_, _) => Look.Caption(this);
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => { Activate(); yesButton.Focus(); }, DispatcherPriority.Input);
        if (Core.TestDrive.On) Core.TestDrive.Drive(this);
    }

    private CheckBox? Tick { get; }

    internal static bool Question(string heading, string text, string yes, string no) => new Ask(heading, text, yes, no, null).ShowDialog() == true;

    internal static bool Question(string heading, string text, string yes, string no, string tick, out bool ticked)
    {
        var ask = new Ask(heading, text, yes, no, tick);
        bool answer = ask.ShowDialog() == true;
        ticked = ask.Tick!.IsChecked == true;
        return answer;
    }

    internal static void Tell(string heading, string text = "") => new Ask(heading, text, "OK", null, null).ShowDialog();
}
