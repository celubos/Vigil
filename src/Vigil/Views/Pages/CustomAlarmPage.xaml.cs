using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Vigil.Core;

namespace Vigil.Views;

public partial class CustomAlarmPage : SettingsPage
{
    private sealed record Voices(string? Id, string Name) { public override string ToString() => Name; }

    private readonly AlarmPreview preview = new();
    private readonly List<(TextBox Box, DispatcherTimer Settle, Action Save)> texts = [];
    private readonly DispatcherTimer rate = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private List<Speech.Voice>? voices;
    private Button? playing;

    public CustomAlarmPage()
    {
        InitializeComponent();
        preview.Trying += Leave;

        foreach (var (button, where) in new[] { (EveryScreen, AlarmScreens.All), (MainScreen, AlarmScreens.Main), (ChosenScreens, AlarmScreens.Chosen) })
            button.Checked += (_, _) => Set(c => c.AlarmScreens = where);
        Tint.Offer("Alarm color", [.. Themes.AlarmColors.Skip(1).Select(a => (a.Name, Themes.Hex(a.Color)))]);
        Tint.Picked += hex => Set(c => c.AlarmColor = hex);
        FlashOff.Checked += (_, _) => Set(c => c.AlarmFlash = false);
        FlashShade.Checked += (_, _) => Set(c => { c.AlarmFlash = true; c.FlashColor = null; });
        FlashSecond.Checked += (_, _) => Set(c => { c.AlarmFlash = true; c.FlashColor ??= SecondColor(c); });
        Second.Offer("Second color", ("Blue", "#1D4F9E"), ("White", "#FFFFFF"), ("Black", "#000000"), ("Yellow", "#DCC36A"));
        Second.Picked += hex => Set(c => c.FlashColor = hex ?? SecondColor(c));
        Once.Checked += (_, _) => Set(c => c.FlashesPerSecond = 1);
        Twice.Checked += (_, _) => Set(c => c.FlashesPerSecond = 2);
        Picture.Set("Background", "The color", "It's gone from Vigil's folder, so the color shows instead.", picture: true);
        Picture.Picked += name => Set(c => c.AlarmPicture = name);

        Headline.MaxLength = SettingsRules.MaxHeadline;
        Message.MaxLength = SettingsRules.MaxMessage;
        Says.MaxLength = SettingsRules.MaxVoiceText;
        Slowly(Headline, () => Keep(Headline, c => c.AlarmHeadline, (c, t) => c.AlarmHeadline = t));
        Slowly(Message, () => Keep(Message, c => c.AlarmMessage, (c, t) => c.AlarmMessage = t));
        Slowly(Says, () => Keep(Says, c => c.VoiceText, (c, t) => c.VoiceText = t));
        Slowly(Zero, SaveZero);
        Switch(BigHeadline, (c, on) => c.AlarmBigHeadline = on);
        Switch(Number, (c, on) => c.AlarmNumber = on);
        Switch(Tells, (c, on) => c.AlarmTells = on);
        Switch(Everywhere, (c, on) => c.AlarmWordsEverywhere = on);

        SoundOn.Click += (_, _) => Set(c => c.AlarmSound = true);
        Alarm.Set("Alarm sound", "", "It's gone from Vigil's folder, so the built-in alarm plays instead.");
        Alarm.Picked += name => Set(c => c.AlarmClip = name);
        Alarm.TonePicked += tone => Set(c => { c.AlarmClip = null; c.AlarmTone = tone; });
        AlarmLevel.Range(10, 100, 5);
        AlarmLevel.Changed += n => Set(c => c.AlarmLevel = n);
        VoiceLevel.Range(10, 100, 5);
        VoiceLevel.Changed += n => Set(c => c.VoiceLevel = n);
        Switch(Waits, (c, on) => c.AlarmWaits = on);
        SayOnce.Checked += (_, _) => Set(c => c.VoiceEvery = 0);
        foreach (var again in new[] { Say5, Say15, Say30 }) again.Checked += (_, _) => Set(c => c.VoiceEvery = int.Parse((string)again.Tag, CultureInfo.InvariantCulture));
        Fx.SetHint(Says, Speech.Usual);
        foreach (var (button, voice) in new[] { (VoiceNone, AlarmVoice.None), (VoiceClip, AlarmVoice.Clip), (VoiceSpoken, AlarmVoice.Spoken) })
            button.Checked += (_, _) => Set(c => c.Voice = voice);
        Voice.Set("Voice recording", "None chosen yet", "It's gone from Vigil's folder, so nothing is said.");
        Voice.Picked += name => Set(c => c.VoiceClip = name);
        foreach (var (button, count) in new[] { (CountBeeps, CountSound.Beeps), (CountSpoken, CountSound.Spoken), (CountClip, CountSound.Clip), (CountNone, CountSound.None) })
            button.Checked += (_, _) => Set(c => c.CountSound = count);
        Count.Set("Countdown recording", "None chosen yet", "It's gone from Vigil's folder, so it beeps instead.");
        Count.Picked += name => Set(c => c.CountClip = name);
        Speaker.SelectionChanged += (_, _) => { if (!Filling && Speaker.SelectedItem is Voices v && v.Id != Config.VoiceName) Set(c => c.VoiceName = v.Id); };
        Rate.ValueChanged += (_, _) => { if (!Filling) { rate.Stop(); rate.Start(); } };
        rate.Tick += (_, _) => SaveRate();
        Plays(PlayAlarm, AlarmPart.Alarm, "alarm");
        Plays(PlayVoice, AlarmPart.Voice, "voice");
        Plays(PlayCount, AlarmPart.Count, "countdown");
    }

    internal override string? From => "Alarm";
    internal override UIElement? Pinned => preview;
    internal override SettingsGroup? Group => SettingsGroup.CustomAlarm;
    internal override string ResetWords => "Put the alarm back to how it came?";

    private protected override void Fill()
    {
        var c = Config;
        preview.CanTry = !Session.Draft;
        var all = MonitorPicker.InOrder();
        var prompt = Displays.PromptFor(c, all);
        ScreensRow.Visibility = EverywhereRow.Visibility = all.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        TellsRow.Last = all.Count < 2;
        (c.AlarmScreens switch { AlarmScreens.Main => MainScreen, AlarmScreens.Chosen => ChosenScreens, _ => EveryScreen }).IsChecked = true;
        List(all, prompt);
        ScreensHelp.Text = c.AlarmScreens switch
        {
            AlarmScreens.Main => "The one with the unlock prompt. The others stay black.",
            AlarmScreens.Chosen => "And always the one with the unlock prompt.",
            _ => "",
        };
        ScreensHelp.Visibility = ScreensHelp.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Everywhere.IsEnabled = c.AlarmScreens != AlarmScreens.Main;

        Tint.Show(c.AlarmColor, Themes.Hex(Themes.AlarmColors[0].Color), "Red", !Hard(c.AlarmColor) ? "" : "White doesn't show up well on this one, so the words get a dark panel.");
        (!c.AlarmFlash ? FlashOff : c.FlashColor is null ? FlashShade : FlashSecond).IsChecked = true;
        Second.Visibility = c.AlarmFlash && c.FlashColor is not null ? Visibility.Visible : Visibility.Collapsed;
        Second.Show(Like(c.FlashColor, SecondColor(c)) ? null : c.FlashColor, SecondColor(c), SecondColor(c) == "#FFFFFF" ? "White" : "Blue");
        SpeedRow.Visibility = c.AlarmFlash ? Visibility.Visible : Visibility.Collapsed;
        (c.FlashesPerSecond > 1 ? Twice : Once).IsChecked = true;
        Picture.Show(c.AlarmPicture);

        Write(Headline, c.AlarmHeadline);
        Write(Message, c.AlarmMessage);
        Fx.SetHint(Message, AlarmPreview.AtZero(c));
        BigHeadline.IsChecked = c.AlarmBigHeadline;
        Number.IsChecked = c.AlarmNumber;
        Tells.IsChecked = c.AlarmTells;
        Everywhere.IsChecked = c.AlarmWordsEverywhere;

        Silent.Visibility = c.AlarmSound ? Visibility.Collapsed : Visibility.Visible;
        Alarm.Show(c.AlarmClip, c.AlarmTone);
        AlarmLevel.Number = c.AlarmLevel;
        VoiceLevel.Number = c.VoiceLevel;
        Waits.IsChecked = c.AlarmWaits;
        (c.VoiceEvery switch { 0 => SayOnce, <= 9 => Say5, <= 22 => Say15, _ => Say30 }).IsChecked = true;
        VoicePart.Visibility = c.Voice == AlarmVoice.None ? Visibility.Collapsed : Visibility.Visible;
        (c.Voice switch { AlarmVoice.Clip => VoiceClip, AlarmVoice.Spoken => VoiceSpoken, _ => VoiceNone }).IsChecked = true;
        Voice.Visibility = c.Voice == AlarmVoice.Clip ? Visibility.Visible : Visibility.Collapsed;
        Voice.Show(c.VoiceClip);
        Says.Visibility = c.Voice == AlarmVoice.Spoken ? Visibility.Visible : Visibility.Collapsed;
        Write(Says, c.VoiceText);
        (c.CountSound switch { CountSound.Spoken => CountSpoken, CountSound.Clip => CountClip, CountSound.None => CountNone, _ => CountBeeps }).IsChecked = true;
        CountPart.Visibility = c.CountSound == CountSound.Clip ? Visibility.Visible : Visibility.Collapsed;
        Count.Show(c.CountClip);
        Write(Zero, c.CountClipZero.ToString("0.##", CultureInfo.CurrentCulture));
        PlayVoice.IsEnabled = c.Voice != AlarmVoice.None && (c.Voice != AlarmVoice.Clip || AlarmFiles.Sound(c.VoiceClip) is not null);
        PlayCount.IsEnabled = c.CountSound != CountSound.None && (c.CountSound != CountSound.Clip || AlarmFiles.Sound(c.CountClip) is not null);

        bool speaks = c.Voice == AlarmVoice.Spoken;
        SpeakerRow.Visibility = speaks || c.CountSound == CountSound.Spoken ? Visibility.Visible : Visibility.Collapsed;
        RateRow.Visibility = speaks ? Visibility.Visible : Visibility.Collapsed;
        CountRow.Last = SpeakerRow.Visibility != Visibility.Visible;
        SpeakerRow.Last = !speaks;
        Rate.Value = c.VoiceRate;
        ShowVoices();
        if (SpeakerRow.Visibility == Visibility.Visible && voices is null) _ = FindVoicesAsync();
        preview.Show(c);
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

    private static bool Like(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string SecondColor(VigilConfig c) => Like(c.AlarmColor, "#1D4F9E") ? "#FFFFFF" : "#1D4F9E";

    private static bool Hard(string? hex) => AlarmBackdrop.NeedsPanel(new VigilConfig { AlarmColor = hex, AlarmFlash = false });

    private void List(List<DisplayInfo> all, DisplayInfo? prompt)
    {
        Monitors.Visibility = Config.AlarmScreens == AlarmScreens.Chosen ? Visibility.Visible : Visibility.Collapsed;
        Monitors.Children.Clear();
        for (int i = 0; i < all.Count; i++)
        {
            var d = all[i];
            if (d.Id == prompt?.Id) continue;
            bool seen = Displays.ModeFor(Config, d) == MonitorMode.Leave;
            var box = new CheckBox
            {
                Style = (Style)FindResource("Check"), Margin = new Thickness(0, 0, 0, 8), Content = $"{i + 1}  {d.Name}" + (seen ? ", left visible" : ""),
                IsChecked = !seen && Config.AlarmMonitors.Contains(d.Id, StringComparer.OrdinalIgnoreCase), IsEnabled = !seen,
            };
            AutomationProperties.SetName(box, $"Alarm on monitor {i + 1}, {d.Name}");
            box.Checked += (_, _) => Pick(d, true);
            box.Unchecked += (_, _) => Pick(d, false);
            Monitors.Children.Add(box);
        }
    }

    private void Pick(DisplayInfo d, bool on)
    {
        if (Filling || !Change(c =>
            {
                c.AlarmMonitors.RemoveAll(id => Like(id, d.Id));
                if (on) c.AlarmMonitors.Add(d.Id);
            })) return;
        preview.Show(Config);
    }

    private void Slowly(TextBox box, Action save)
    {
        var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        settle.Tick += (_, _) => { settle.Stop(); save(); };
        box.TextChanged += (_, _) => { if (!Filling) { settle.Stop(); settle.Start(); } };
        box.LostKeyboardFocus += (_, _) => { if (settle.IsEnabled) { settle.Stop(); save(); } };
        texts.Add((box, settle, save));
    }

    private static void Write(TextBox box, string? text)
    {
        if (!box.IsKeyboardFocused && box.Text != (text ?? "")) box.Text = text ?? "";
    }

    private void Keep(TextBox box, Func<VigilConfig, string?> now, Action<VigilConfig, string?> set)
    {
        string? text = box.Text.Trim() is { Length: > 0 } t ? t : null;
        if (text != now(Config)) Set(c => set(c, text));
    }

    private void SaveZero()
    {
        bool good = double.TryParse(Zero.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out double at) && at is >= 1 and <= 25;
        Fx.SetBad(Zero, !good);
        if (good) ZeroNote.Clear(); else ZeroNote.Say("1 to 25", NoteKind.Bad);
        if (good && at != Config.CountClipZero) Set(c => c.CountClipZero = at);
    }

    private void SaveRate()
    {
        rate.Stop();
        int to = (int)Math.Round(Rate.Value);
        if (to != Config.VoiceRate) Set(c => c.VoiceRate = to);
    }

    private async Task FindVoicesAsync()
    {
        voices = [];
        voices = await Speech.VoicesAsync();
        Load();
    }

    private void ShowVoices()
    {
        var items = new List<Voices> { new(null, "The usual one") };
        items.AddRange((voices ?? []).Select(v => new Voices(v.Id, v.Name)));
        if (items.All(v => v.Id != Config.VoiceName)) items.Add(new Voices(Config.VoiceName, voices is { Count: > 0 } ? "One that's gone" : "Looking for voices"));
        Speaker.ItemsSource = items;
        Speaker.SelectedItem = items.First(v => v.Id == Config.VoiceName);
    }

    private void Plays(Button button, AlarmPart part, string what)
    {
        AutomationProperties.SetName(button, "Play the " + what);
        button.Click += async (_, _) =>
        {
            if (playing == button) { Preview.StopAlarm(); return; }
            Flush();
            if (playing is { } other) other.Content = "Play";
            playing = button;
            button.Content = "Stop";
            AutomationProperties.SetName(button, "Stop the " + what);
            await Preview.PlayAsync(Config, part);
            AutomationProperties.SetName(button, "Play the " + what);
            if (playing != button) return;
            playing = null;
            button.Content = "Play";
        };
    }

    private void Flush()
    {
        foreach (var (_, settle, save) in texts)
            if (settle.IsEnabled) { settle.Stop(); save(); }
        if (rate.IsEnabled) SaveRate();
        AlarmLevel.Flush();
        VoiceLevel.Flush();
    }

    internal override void Leave()
    {
        base.Leave();
        Preview.StopAlarm();
        Flush();
    }
}
