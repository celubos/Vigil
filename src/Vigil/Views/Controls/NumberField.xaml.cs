using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Vigil.Views;

public partial class NumberField : UserControl
{
    public static readonly DependencyProperty UnitProperty = Dp.Text<NumberField>(nameof(Unit), (d, e) =>
    {
        var f = (NumberField)d;
        f.UnitText.Text = (string)e.NewValue;
        f.UnitText.Visibility = f.UnitText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    });
    public static readonly DependencyProperty SlidesProperty = Dp.Flag<NumberField>(nameof(Slides), (d, e) =>
    {
        var f = (NumberField)d;
        bool on = (bool)e.NewValue;
        f.Track.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        f.Less.Visibility = f.More.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    });

    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private int min, max = 100, number, told;
    private bool filling;

    public NumberField()
    {
        InitializeComponent();
        UnitText.Visibility = Visibility.Collapsed;
        settle.Tick += (_, _) => Flush();
        Less.Click += (_, _) => Step(-1);
        More.Click += (_, _) => Step(1);
        Track.ValueChanged += (_, e) => { if (!filling) Take((int)Math.Round(e.NewValue)); };
        Box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        Box.PreviewKeyDown += OnKey;
        Box.TextChanged += (_, _) => Typed();
        Box.GotKeyboardFocus += (_, _) => { if (Keyboard.IsKeyDown(Key.Tab)) Box.SelectAll(); };
        Box.LostKeyboardFocus += (_, _) => { Show(); Flush(); };
        Track.LostMouseCapture += (_, _) => Flush();
        Unloaded += (_, _) => Flush();
        Fx.Sized(this, w => Track.Width = w.ActualWidth < 840 ? 110 : 180);
    }

    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    public bool Slides { get => (bool)GetValue(SlidesProperty); set => SetValue(SlidesProperty, value); }

    internal event Action<int>? Changed;

    internal event Action<int>? Moving;

    internal int Number
    {
        get => number;
        set
        {
            settle.Stop();
            number = told = Math.Clamp(value, min, max);
            Show();
        }
    }

    internal void Range(int from, int to, int step = 1)
    {
        min = from;
        max = to;
        filling = true;
        Track.Minimum = from;
        Track.Maximum = to;
        Track.SmallChange = step;
        Track.LargeChange = step * 5;
        Track.TickFrequency = step;
        Track.IsSnapToTickEnabled = true;
        filling = false;
        number = told = Math.Clamp(number, min, max);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (Box is null) return;
        if (e.Property == AutomationProperties.NameProperty)
        {
            AutomationProperties.SetName(Box, (string)e.NewValue);
            AutomationProperties.SetName(Track, (string)e.NewValue);
        }
        else if (e.Property == AutomationProperties.HelpTextProperty) AutomationProperties.SetHelpText(Box, (string)e.NewValue);
    }

    internal void Flush()
    {
        settle.Stop();
        if (number == told) return;
        told = number;
        Changed?.Invoke(number);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        int by = e.Key switch { Key.Up => 1, Key.Down => -1, Key.PageUp => 10, Key.PageDown => -10, _ => 0 };
        if (by != 0) { Step(by); e.Handled = true; }
        else if (e.Key == Key.Space) e.Handled = true;
        else if (e.Key == Key.Enter) { Show(); Flush(); }
    }

    private void Step(int by) => Take(Math.Clamp(number + by, min, max));

    private void Take(int value)
    {
        number = Math.Clamp(value, min, max);
        Show();
        Moving?.Invoke(number);
        settle.Stop();
        settle.Start();
    }

    private void Typed()
    {
        if (filling) return;
        if (int.TryParse(Box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= min && value <= max)
        {
            number = value;
            Complain(false);
            filling = true;
            Track.Value = value;
            filling = false;
            Less.IsEnabled = number > min;
            More.IsEnabled = number < max;
            Moving?.Invoke(number);
            settle.Stop();
            settle.Start();
        }
        else
        {
            settle.Stop();
            Complain(true);
        }
    }

    private void Show()
    {
        filling = true;
        string text = number.ToString(CultureInfo.InvariantCulture);
        if (Box.Text != text) { Box.Text = text; Box.CaretIndex = text.Length; }
        Track.Value = number;
        Less.IsEnabled = number > min;
        More.IsEnabled = number < max;
        filling = false;
        Complain(false);
    }

    private void Complain(bool bad)
    {
        Fx.SetBad(Box, bad);
        if (bad) Problem.Say($"{min} to {max}", NoteKind.Bad); else Problem.Clear();
    }
}
