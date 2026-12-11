using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using Vigil.Core;

namespace Vigil.Views;

public partial class MonitorPicker : UserControl
{
    private readonly (RadioButton Button, MonitorMode Mode, string Words)[] modes;
    private readonly SlowText note;
    private VigilConfig config = new();
    private List<DisplayInfo> displays = [];
    private string? chosen;
    private bool filling;

    public MonitorPicker()
    {
        InitializeComponent();
        modes =
        [
            (Black, MonitorMode.Black, "Covered in black. If it still glows in the dark, pick Turned off."),
            (Off, MonitorMode.PowerOff, "Covered in black, and switched off if the monitor allows it."),
            (Clock, MonitorMode.Clock, "Covered, with the time on it."),
            (Picture, MonitorMode.Picture, "Covered, with a picture or video of yours."),
            (Leave, MonitorMode.Leave, "What's on it can be seen, but not used."),
        ];
        foreach (var (button, mode, _) in modes) button.Checked += (_, _) => SetMode(mode);
        NoteBox.MaxLength = SettingsRules.MaxNote;
        note = new SlowText(NoteBox, words => Edit(c => c.Note = words));
        File.Set("Picture", "None chosen yet", "It's gone from Vigil's folder, so it's black instead.", picture: true);
        File.Picked += name => Edit(c => c.IdlePicture = name);
        MovePrompt.Click += (_, _) => SetPrompt();
        IdentifyButton.Click += (_, _) => Identify.Show(displays);
        Fx.Sized(this, w => Map.MaxHeight = w.ActualHeight < 560 ? 112 : 250);
        Loaded += (_, _) => SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        Unloaded += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
    }

    internal event Action<Action<VigilConfig>>? Edited;

    internal static List<DisplayInfo> InOrder() => Displays.Enumerate().OrderBy(d => d.Bounds.Left).ThenBy(d => d.Bounds.Top).ToList();

    private void OnDisplaysChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => Show(config));

    internal void Show(VigilConfig c)
    {
        config = c;
        displays = InOrder();
        var prompt = Displays.PromptFor(c, displays);
        if (displays.All(d => d.Id != chosen)) chosen = prompt?.Id;

        var tiles = Map.Children.OfType<MonitorTile>().ToList();
        if (Displays.Layout(tiles.Select(t => t.Display!)) != Displays.Layout(displays) || tiles.Count == 0)
        {
            Map.Children.Clear();
            tiles = displays.Select((d, i) =>
            {
                var t = new MonitorTile { Display = d, Number = (i + 1).ToString(), MonitorName = d.Name, GroupName = "MonitorMap" };
                t.Checked += (_, _) => { if (!filling) { note!.Flush(); chosen = d.Id; Fill(); } };
                Map.Children.Add(t);
                return t;
            }).ToList();
        }
        filling = true;
        foreach (var t in tiles)
        {
            bool here = t.Display!.Id == prompt?.Id;
            var mode = ModeOf(t.Display, here);
            t.TurnsOff = mode == MonitorMode.PowerOff;
            t.LeftVisible = mode == MonitorMode.Leave;
            t.ShowsClock = mode == MonitorMode.Clock;
            t.ShowsPicture = mode == MonitorMode.Picture;
            t.Time = LockPreview.TimeText(c, brief: true);
            t.Picture = mode == MonitorMode.Picture ? Thumbnail.Small(c.IdlePicture) : null;
            t.HasPrompt = here;
            t.IsChecked = t.Display.Id == chosen;
            AutomationProperties.SetName(t, $"Monitor {t.Number}, {t.MonitorName}, " + (mode switch
            {
                MonitorMode.Leave => "left visible",
                MonitorMode.PowerOff => "blacked out and turned off",
                MonitorMode.Clock => "showing a clock",
                MonitorMode.Picture => "showing a picture",
                _ => "blacked out",
            }) + (here ? ", unlock prompt here" : ""));
        }
        filling = false;
        Fill();
        Warn();
    }

    internal void Flush() => note.Flush();

    private MonitorMode ModeOf(DisplayInfo d, bool prompt) =>
        Displays.ModeFor(config, d) is var m && prompt && m == MonitorMode.Leave ? MonitorMode.Black : m;

    private DisplayInfo? Current => displays.FirstOrDefault(d => d.Id == chosen);

    private void Fill()
    {
        Detail.Visibility = Current is null ? Visibility.Collapsed : Visibility.Visible;
        IdentifyButton.Visibility = displays.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (Current is not { } d) return;
        bool alone = displays.Count == 1, here = Displays.PromptFor(config, displays)?.Id == d.Id;
        filling = true;
        Title.Text = alone ? d.Name : $"{displays.IndexOf(d) + 1}  {d.Name}";
        Facts.Text = $"   {d.Bounds.Width} × {d.Bounds.Height}" + (d.Primary && !alone ? ", main monitor" : "");
        var now = ModeOf(d, here);
        foreach (var (button, mode, _) in modes) button.IsChecked = mode == now;
        Leave.IsEnabled = !here;
        Leave.Visibility = alone ? Visibility.Collapsed : Visibility.Visible;
        ModeWords.Text = modes.First(m => m.Mode == now).Words + (here && !alone ? " It can't be left visible, because the unlock prompt is here." : "");
        NoteBox.Visibility = now == MonitorMode.Clock ? Visibility.Visible : Visibility.Collapsed;
        note.Show(config.Note);
        File.Visibility = now == MonitorMode.Picture ? Visibility.Visible : Visibility.Collapsed;
        File.Show(config.IdlePicture);
        PromptPart.Visibility = alone ? Visibility.Collapsed : Visibility.Visible;
        PromptHere.Say(here ? "The unlock prompt shows on this monitor." : "", NoteKind.Good);
        MovePrompt.Visibility = here ? Visibility.Collapsed : Visibility.Visible;
        filling = false;
    }

    private void Warn()
    {
        var prompt = Displays.PromptFor(config, displays);
        var open = displays.Where(d => ModeOf(d, d.Id == prompt?.Id) == MonitorMode.Leave).ToList();
        if (displays.Count == 0) Warning.Say("No monitors found.", NoteKind.Warn);
        else if (open.Count == 1) Warning.Say($"Monitor {displays.IndexOf(open[0]) + 1}, {open[0].Name}, stays visible. Anyone nearby can read what's on it.", NoteKind.Warn);
        else if (open.Count > 1) Warning.Say($"{open.Count} monitors stay visible. Anyone nearby can read what's on them.", NoteKind.Warn);
        else Warning.Say(displays.Count == 1 ? "Your monitor is covered." : displays.Count == 2 ? "Both monitors are covered." : $"All {displays.Count} monitors are covered.", NoteKind.Good);
    }

    private void SetMode(MonitorMode mode)
    {
        if (filling || Current is not { } d) return;
        Edit(c => Put(c, d, mode));
    }

    private void SetPrompt()
    {
        if (Current is not { } d) return;
        Edit(c =>
        {
            c.PromptMonitor = d.Id;
            if (Displays.ModeFor(c, d) == MonitorMode.Leave) Put(c, d, MonitorMode.Black);
        });
        modes.First(m => m.Button.IsChecked == true).Button.Focus();
    }

    private void Edit(Action<VigilConfig> edit) => Edited?.Invoke(edit);

    private static void Put(VigilConfig c, DisplayInfo d, MonitorMode mode)
    {
        c.Monitors.RemoveAll(m => string.Equals(m.Id, d.Id, StringComparison.OrdinalIgnoreCase));
        c.Monitors.Add(new MonitorSetting { Id = d.Id, Name = d.Name, Mode = mode });
    }
}
