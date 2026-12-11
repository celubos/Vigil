using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Vigil.Core;

namespace Vigil.Views;

public partial class AlarmBasics : SettingsPage
{
    private readonly List<(Choice Row, AlarmPreset Preset)> presets = [];
    private readonly Choice own, silent;
    private readonly Button import;
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly SlowText headline;
    private Button? playing;

    public AlarmBasics()
    {
        InitializeComponent();
        foreach (var preset in AlarmPresets.All)
        {
            var row = Row(preset.Name, preset.About, PlayButton(preset.Name, c => AlarmPresets.Apply(c, preset)));
            row.Checked += (_, _) => Set(c => AlarmPresets.Apply(c, preset));
            presets.Add((row, preset));
        }
        import = new Button { Style = (Style)FindResource("QuietButton"), Content = "Import", Height = 28, Margin = new Thickness(0, 0, 4, 0) };
        AutomationProperties.SetName(import, "Import your own alarm sound");
        import.Click += async (_, _) => await ImportAsync();
        own = Row("Your own", "", new StackPanel { Orientation = Orientation.Horizontal, Children = { import, PlayButton("your own", _ => { }) } });
        own.Checked += async (_, _) => { if (!Filling && Config.AlarmClip is null) await ImportAsync(); };
        silent = Row("Silent", "No sound. The screens only.", null);
        silent.Checked += (_, _) => Set(c => c.AlarmSound = false);

        Volume.ValueChanged += (_, _) => { if (!Filling) { Level(); settle.Stop(); settle.Start(); } };
        settle.Tick += (_, _) => SaveVolume();
        Switch(Holds, (c, on) => c.AlarmHolds = on);
        Switch(Rises, (c, on) => c.AlarmRises = on);
        Wait.Range(0, SettingsRules.MaxAlarmDelay);
        Wait.Changed += n => Set(c => c.AlarmDelay = n);
        Tint.Offer("Alarm color", [.. Themes.AlarmColors.Skip(1).Select(a => (a.Name, Themes.Hex(a.Color)))]);
        Tint.Picked += hex => Set(c => c.AlarmColor = hex);
        EveryScreen.Checked += (_, _) => Set(c => c.AlarmScreens = AlarmScreens.All);
        MainScreen.Checked += (_, _) => Set(c => c.AlarmScreens = AlarmScreens.Main);
        Headline.MaxLength = SettingsRules.MaxHeadline;
        headline = new SlowText(Headline, words => Set(c => c.AlarmHeadline = words));
        Everything.Click += (_, _) => Open("Customize alarm");
    }

    private Choice Row(string name, string about, UIElement? side)
    {
        var row = new Choice { Style = (Style)FindResource("PickRow"), Content = name, Description = about, Tag = side, GroupName = "Alarm" + GetHashCode() };
        AutomationProperties.SetName(row, name);
        Presets.Children.Add(row);
        return row;
    }

    private protected override void Fill()
    {
        var c = Config;
        var now = AlarmPresets.Current(c);
        foreach (var (row, preset) in presets) row.IsChecked = preset == now;
        silent.IsChecked = !c.AlarmSound;
        own.IsChecked = c.AlarmSound && now is null;
        own.Description = c.AlarmClip is { } clip ? clip : own.IsChecked == true ? "One you've put together yourself." : "Any sound file.";
        Volume.Value = c.AlarmVolume;
        Level();
        HoldsRow.Visibility = c.AlarmVolume > 0 ? Visibility.Visible : Visibility.Collapsed;
        Holds.IsChecked = c.AlarmHolds;
        Rises.IsChecked = c.AlarmRises;
        Wait.Number = c.AlarmDelay;
        DelayRow.Description = $"Time to get your {(c.Credential == CredentialKind.Pin ? "PIN" : "password")} right before it sounds.";
        Looks.Visibility = Session.Draft ? Visibility.Visible : Visibility.Collapsed;
        DelayRow.Last = !Session.Draft;
        Tint.Show(c.AlarmColor, Themes.Hex(Themes.AlarmColors[0].Color), "Red");
        WhereRow.Visibility = MonitorPicker.InOrder().Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        EveryScreen.IsChecked = c.AlarmScreens == AlarmScreens.All;
        MainScreen.IsChecked = c.AlarmScreens == AlarmScreens.Main;
        headline.Show(c.AlarmHeadline);
        foreach (UIElement e in new UIElement[] { Volume, Holds, Rises, Wait }) e.IsEnabled = c.AlarmSound;
    }

    internal override void Leave()
    {
        base.Leave();
        Preview.StopAlarm();
        if (settle.IsEnabled) SaveVolume();
        Wait.Flush();
        headline.Flush();
    }

    private void Set(Action<VigilConfig> edit)
    {
        if (!Filling && Change(edit)) Load();
    }

    private void Switch(CheckBox box, Action<VigilConfig, bool> set)
    {
        box.Checked += (_, _) => Set(c => set(c, true));
        box.Unchecked += (_, _) => Set(c => set(c, false));
    }

    private void Level()
    {
        int volume = (int)Math.Round(Volume.Value);
        Percent.Text = volume == 0 ? "" : volume + "%";
        Loudness.Text = volume switch
        {
            0 => "Your speakers stay as they are.",
            100 => "As loud as it goes.",
            >= 75 => "Very loud.",
            >= 45 => "Loud.",
            >= 20 => "Not very loud.",
            _ => "Quiet.",
        };
        Ears.Say(volume >= 60 ? "Never with headphones on. This loud, it can hurt." : "", NoteKind.Warn);
    }

    private void SaveVolume()
    {
        settle.Stop();
        int volume = (int)Math.Round(Volume.Value);
        if (volume != Config.AlarmVolume) Set(c => c.AlarmVolume = volume);
    }

    private Button PlayButton(string what, Action<VigilConfig> with)
    {
        var button = new Button { Style = (Style)FindResource("IconButton") };
        Show(false);
        button.Click += async (_, _) =>
        {
            if (playing == button) { Preview.StopAlarm(); return; }
            if (settle.IsEnabled) SaveVolume();
            if (playing is { } other) { playing = null; Reset(other); }
            playing = button;
            Show(true);
            var c = ConfigStore.Clone(Config);
            c.AlarmSound = true;
            with(c);
            await Preview.PlayAsync(c, AlarmPart.All);
            if (playing == button) playing = null;
            Show(false);
        };
        return button;

        void Show(bool on)
        {
            button.Content = (Geometry)FindResource(on ? "IconStop" : "IconPlay");
            button.ToolTip = on ? "Stop" : "Hear it";
            AutomationProperties.SetName(button, (on ? "Stop " : "Play ") + what);
        }

        void Reset(Button b) => b.Content = (Geometry)FindResource("IconPlay");
    }

    private async Task ImportAsync()
    {
        var pick = new OpenFileDialog { Title = "Choose an alarm sound", Filter = "Sounds|" + string.Join(';', AlarmFiles.SoundTypes.Select(t => "*" + t)) };
        if (pick.ShowDialog(Window.GetWindow(this)) != true) { Load(); return; }
        await ImportAsync(pick.FileName);
    }

    internal async Task ImportAsync(string file)
    {
        import.IsEnabled = false;
        import.Content = "Copying";
        var (name, problem) = await Task.Run(() => AlarmFiles.AddSound(file));
        import.Content = "Import";
        import.IsEnabled = true;
        if (problem is not null) Problem.Say(problem, NoteKind.Bad); else Problem.Clear();
        if (name is null) Load();
        else Set(c =>
        {
            c.AlarmSound = true;
            c.AlarmClip = name;
        });
    }

    internal void Unfold()
    {
        Fold.Content = null;
        Fold.Style = (Style)FindResource("Unfolded");
        Fold.Content = Extras;
    }
}
