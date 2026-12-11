using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Vigil.Views;

public class SettingRow : ContentControl
{
    public static readonly DependencyProperty TitleProperty = Dp.Text<SettingRow>(nameof(Title));
    public static readonly DependencyProperty DescriptionProperty = Dp.Text<SettingRow>(nameof(Description));
    public static readonly DependencyProperty WarningProperty = Dp.Text<SettingRow>(nameof(Warning));
    public static readonly DependencyProperty StackedProperty = Dp.Flag<SettingRow>(nameof(Stacked));
    public static readonly DependencyProperty LastProperty = Dp.Flag<SettingRow>(nameof(Last));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    public string Warning { get => (string)GetValue(WarningProperty); set => SetValue(WarningProperty, value); }

    public bool Stacked { get => (bool)GetValue(StackedProperty); set => SetValue(StackedProperty, value); }

    public bool Last { get => (bool)GetValue(LastProperty); set => SetValue(LastProperty, value); }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if ((e.Property == ContentProperty || e.Property == TitleProperty || e.Property == DescriptionProperty || e.Property == WarningProperty) && Content is DependencyObject c)
        {
            if (Title.Length > 0) AutomationProperties.SetName(c, c is Button { Content: string word } ? $"{word.Replace("_", "")}, {Title}" : Title);
            if (Description.Length > 0) AutomationProperties.SetHelpText(c, (Description + " " + Warning).Trim());
        }
    }
}

public class Choice : RadioButton
{
    public static readonly DependencyProperty DescriptionProperty = Dp.Text<Choice>(nameof(Description));
    public static readonly DependencyProperty CautionProperty = Dp.Flag<Choice>(nameof(Caution));

    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    public bool Caution { get => (bool)GetValue(CautionProperty); set => SetValue(CautionProperty, value); }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == DescriptionProperty) AutomationProperties.SetHelpText(this, Description);
    }
}

public class StepMark : Button
{
    public static readonly DependencyProperty NumberProperty = Dp.Text<StepMark>(nameof(Number));
    public static readonly DependencyProperty DoneProperty = Dp.Flag<StepMark>(nameof(Done));
    public static readonly DependencyProperty CurrentProperty = Dp.Flag<StepMark>(nameof(Current));

    public string Number { get => (string)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }
    public bool Done { get => (bool)GetValue(DoneProperty); set => SetValue(DoneProperty, value); }
    public bool Current { get => (bool)GetValue(CurrentProperty); set => SetValue(CurrentProperty, value); }
}

public enum NoteKind { Plain, Good, Bad, Warn, Caps }

public class Note : Control
{
    public static readonly DependencyProperty TextProperty = Dp.Text<Note>(nameof(Text), (d, _) => ((Note)d).Announce());
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(NoteKind), typeof(Note), new PropertyMetadata(NoteKind.Plain));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public NoteKind Kind { get => (NoteKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }

    internal void Say(string text, NoteKind kind = NoteKind.Plain)
    {
        Kind = kind;
        Text = text;
    }

    internal void Clear() => Say("");

    private void Announce()
    {
        AutomationProperties.SetName(this, Text);
        if (Text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Note owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(Note);
    }
}

internal static class Dp
{
    internal static DependencyProperty Text<T>(string name, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, typeof(string), typeof(T), new PropertyMetadata("", changed));

    internal static DependencyProperty Flag<T>(string name, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, typeof(bool), typeof(T), new PropertyMetadata(false, changed));
}
