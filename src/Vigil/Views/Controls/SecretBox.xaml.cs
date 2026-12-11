using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Vigil.Views;

public partial class SecretBox : UserControl
{
    private bool digits, syncing;

    public SecretBox()
    {
        InitializeComponent();
        Hidden.PasswordChanged += (_, _) => Sync(fromPlain: false);
        Plain.TextChanged += (_, _) => Sync(fromPlain: true);
        Eye.Checked += (_, _) => Reveal(true);
        Eye.Unchecked += (_, _) => Reveal(false);
        Eye.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Eye.IsChecked = Eye.IsChecked != true;
            FocusBox();
        };
        foreach (Control box in new Control[] { Hidden, Plain })
        {
            box.PreviewTextInput += (_, e) => e.Handled = digits && !e.Text.All(char.IsAsciiDigit);
            box.PreviewKeyDown += (_, e) => { if (digits && e.Key == Key.Space) e.Handled = true; };
            box.PreviewKeyUp += (_, _) => CheckCaps();
            box.GotKeyboardFocus += (_, _) => CheckCaps();
            box.LostKeyboardFocus += (_, _) => Caps.Clear();
            DataObject.AddPastingHandler(box, OnPaste);
        }
    }

    internal event Action? Changed;

    internal string Secret => Plain.Visibility == Visibility.Visible ? Plain.Text : Hidden.Password;

    internal string Label { set { AutomationProperties.SetName(Hidden, value); AutomationProperties.SetName(Plain, value); } }

    internal bool Digits { get => digits; set => digits = value; }

    internal bool NoPaste { get; set; }

    internal int MaxLength { set => Hidden.MaxLength = Plain.MaxLength = value; }

    internal bool Bad { set { Fx.SetBad(Hidden, value); Fx.SetBad(Plain, value); } }

    internal void Clear()
    {
        Hidden.Clear();
        Plain.Clear();
    }

    internal void FocusBox() => (Plain.Visibility == Visibility.Visible ? (Control)Plain : Hidden).Focus();

    internal void Reveal(bool show)
    {
        if (show == (Plain.Visibility == Visibility.Visible)) return;
        bool focused = IsKeyboardFocusWithin;
        syncing = true;
        if (show) Plain.Text = Hidden.Password; else { Hidden.Password = Plain.Text; Plain.Clear(); }
        syncing = false;
        Plain.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Hidden.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Eye.IsChecked = show;
        Eye.Content = FindResource(show ? "IconEyeOff" : "IconEye");
        Eye.ToolTip = show ? "Hide" : "Show";
        AutomationProperties.SetName(Eye, show ? "Hide what you type" : "Show what you type");
        if (focused && !Eye.IsKeyboardFocused) FocusBox();
        if (show) Plain.CaretIndex = Plain.Text.Length;
    }

    private void Sync(bool fromPlain)
    {
        if (syncing) return;
        syncing = true;
        if (fromPlain) Hidden.Password = Plain.Text;
        syncing = false;
        Changed?.Invoke();
    }

    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        bool fine = !NoPaste && e.DataObject.GetData(typeof(string)) is string s && (!digits || s.All(char.IsAsciiDigit));
        if (!fine) e.CancelCommand();
    }

    private void CheckCaps()
    {
        if (!digits && IsKeyboardFocusWithin && Keyboard.IsKeyToggled(Key.CapsLock)) Caps.Say("Caps Lock is on.", NoteKind.Caps);
        else Caps.Clear();
    }
}
