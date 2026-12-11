using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Threading;

namespace Vigil.Core;

[Flags]
internal enum AlarmPart { Alarm = 1, Voice = 2, Count = 4, All = Alarm | Voice | Count }

internal sealed class Siren
{
    private const double UnderVoice = 0.6, Full = 1.0, UnderCount = 0.8;
    private const int RiseMs = 10_000;

    private readonly double master = TestMode.On && !TestMode.Trying ? 0.12 : 1.0;
    private readonly MediaPlayer voice = new(), alarm = new(), count = new(), beep = new();
    private readonly VigilConfig config;
    private readonly DispatcherTimer mixer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private DispatcherTimer? wait, again, most;
    private (int Number, double At)[] marks = [];
    private bool started, sounding, countStarted, beepReady, alarmPlaying;
    private double level, levelTo, levelStep;
    private long soundingSince, lastHold;

    internal Siren(VigilConfig config)
    {
        this.config = config;
        mixer.Tick += (_, _) => Mix();
    }

    internal double ZeroAt => marks.Length == 0 ? 0 : marks[^1].At;

    internal bool CountStarted => countStarted;
    internal double ClipPosition => countStarted ? count.Position.TotalSeconds : 0;

    internal void Start(AlarmPart parts = AlarmPart.All, bool delay = true)
    {
        if (started || !config.AlarmSound) return;
        started = true;
        if (parts.HasFlag(AlarmPart.Count)) Try(LoadCount);
        bool waits = delay && config.AlarmDelay > 0;
        if (waits)
        {
            wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(config.AlarmDelay) };
            wait.Tick += (_, _) => { wait.Stop(); Try(() => Sound(parts)); };
            wait.Start();
        }
        else Try(() => Sound(parts));
        Log.Write($"Siren started ({config.AlarmClip ?? config.AlarmTone}; voice {config.Voice}; countdown {config.CountSound}{(waits ? $"; in {config.AlarmDelay} s" : "")}).");
    }

    private static void Try(Action what)
    {
        try { what(); }
        catch (Exception ex) { Log.Write("Siren: " + ex.Message); }
    }

    private void Sound(AlarmPart parts)
    {
        sounding = true;
        soundingSince = Environment.TickCount64;
        if (Aloud) SystemVolume.Raise(config.AlarmVolume / 100f);
        string? said = parts.HasFlag(AlarmPart.Voice) && !countStarted ? VoiceFile() : null;
        bool withAlarm = parts.HasFlag(AlarmPart.Alarm);
        level = levelTo = said is not null ? UnderVoice : countStarted ? UnderCount : Full;
        if (withAlarm)
        {
            string plain = Tones.File(config.AlarmTone), own = AlarmFiles.Sound(config.AlarmClip) ?? plain;
            alarm.MediaEnded += (_, _) => { alarm.Position = TimeSpan.Zero; alarm.Play(); };
            alarm.MediaFailed += (_, e) =>
            {
                Log.Write("Alarm sound: " + e.ErrorException?.Message);
                if (own == plain) return;
                own = plain;
                alarm.Open(new Uri(plain));
                if (alarmPlaying) alarm.Play();
            };
            alarm.Open(new Uri(own));
            if (said is null || !config.AlarmWaits) PlayAlarm();
        }
        if (said is not null) Speak(said, withAlarm);
        Mix();
        mixer.Start();
    }

    private void PlayAlarm()
    {
        if (alarmPlaying) return;
        alarmPlaying = true;
        alarm.Play();
    }

    private void Speak(string file, bool withAlarm)
    {
        voice.MediaEnded += (_, _) => Said(1500, failed: false);
        voice.MediaFailed += (_, e) => { Log.Write("Voice: " + e.ErrorException?.Message); Said(300, failed: true); };
        voice.Open(new Uri(file));
        voice.Volume = master * config.VoiceLevel / 100;
        voice.Play();
        if (withAlarm && config.AlarmWaits)
        {
            most = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            most.Tick += (_, _) => { most.Stop(); if (sounding) PlayAlarm(); };
            most.Start();
        }

        void Said(int swell, bool failed)
        {
            if (!sounding) return;
            if (withAlarm) PlayAlarm();
            if (countStarted) return;
            Step(Full, swell);
            if (failed || config.VoiceEvery <= 0) return;
            again?.Stop();
            again = new DispatcherTimer { Interval = TimeSpan.FromSeconds(config.VoiceEvery) };
            again.Tick += (_, _) =>
            {
                again.Stop();
                if (!sounding || countStarted) return;
                Step(UnderVoice, 400);
                voice.Position = TimeSpan.Zero;
                voice.Play();
            };
            again.Start();
        }
    }

    private bool Aloud => (!TestMode.On || TestMode.Trying) && config.AlarmVolume > 0;

    internal TimeSpan? Length(AlarmPart part)
    {
        var player = part == AlarmPart.Voice ? voice : count;
        return player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan : null;
    }

    private string? VoiceFile() => config.Voice switch
    {
        AlarmVoice.Clip => AlarmFiles.Sound(config.VoiceClip),
        AlarmVoice.Spoken => Speech.Said(config),
        _ => null,
    };

    private void LoadCount()
    {
        string? file = config.CountSound switch
        {
            CountSound.Clip => AlarmFiles.Sound(config.CountClip),
            CountSound.Spoken => Speech.Counted(config),
            _ => null,
        };
        if (file is not null)
        {
            marks = config.CountSound switch
            {
                CountSound.Clip => ReadMarks(Path.ChangeExtension(file, ".json")) ?? Even(config.CountClipZero),
                _ => Even(Speech.CountFrom),
            };
            count.MediaFailed += (_, e) => { Log.Write("Countdown sound: " + e.ErrorException?.Message); marks = []; Beeps(); };
            count.Open(new Uri(file));
            count.Volume = 0;
        }
        else if (config.CountSound != CountSound.None) Beeps();

        void Beeps()
        {
            beep.Open(new Uri(Tones.Beep()));
            beep.Volume = master;
            beepReady = true;
        }
    }

    internal void StartCount()
    {
        if (!started || countStarted || marks.Length == 0) return;
        countStarted = true;
        voice.Pause();
        if (sounding && config.AlarmWaits) PlayAlarm();
        count.Position = TimeSpan.Zero;
        count.Volume = master;
        count.Play();
        Step(UnderCount, 600);
    }

    internal void Beep()
    {
        if (!started || !beepReady) return;
        beep.Position = TimeSpan.Zero;
        beep.Play();
    }

    internal int? ClipNumber(out double position)
    {
        position = ClipPosition;
        if (!countStarted || marks.Length == 0 || position <= 0.02) return null;
        int shown = marks[0].Number;
        foreach (var (n, at) in marks) if (position >= at) shown = n;
        return shown;
    }

    internal void Stop()
    {
        if (!started) return;
        foreach (var t in new[] { mixer, wait, again, most }) t?.Stop();
        bool raised = sounding && Aloud;
        started = sounding = countStarted = beepReady = alarmPlaying = false;
        foreach (var p in new[] { voice, alarm, count, beep }) { p.Stop(); p.Close(); }
        if (raised) SystemVolume.Restore();
        Log.Write("Siren stopped.");
    }

    private void Step(double to, int ms)
    {
        levelTo = to;
        levelStep = Math.Abs(to - level) / Math.Max(1, ms / 40.0);
    }

    private void Mix()
    {
        level = level < levelTo ? Math.Min(levelTo, level + levelStep) : Math.Max(levelTo, level - levelStep);
        long now = Environment.TickCount64;
        double rise = config.AlarmRises ? Math.Clamp(0.12 + 0.88 * (now - soundingSince) / RiseMs, 0.12, 1) : 1;
        alarm.Volume = master * level * rise * config.AlarmLevel / 100;
        if (config.AlarmHolds && Aloud && now - lastHold > 700)
        {
            lastHold = now;
            SystemVolume.Hold(config.AlarmVolume / 100f);
        }
    }

    internal static (int Number, double At)[] Even(double zero) =>
        Enumerable.Range(0, (int)Math.Floor(zero) + 1).Reverse().Select(n => (n, zero - n)).ToArray();

    internal static (int Number, double At)[]? ReadMarks(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var read = JsonSerializer.Deserialize<double[][]>(File.ReadAllText(file)) ?? [];
            var result = read.Where(m => m.Length == 2).Select(m => ((int)m[0], m[1])).OrderBy(m => m.Item2).ToArray();
            bool good = result.Length >= 2 && result[^1].Item1 == 0 && result[^1].Item2 < SettingsRules.MinCountdown && result[0].Item1 < SettingsRules.MinCountdown
                && result.Zip(result.Skip(1)).All(p => p.First.Item1 > p.Second.Item1);
            if (!good) Log.Write(Path.GetFileName(file) + " doesn't count down to 0; ignoring it.");
            return good ? result : null;
        }
        catch (Exception ex)
        {
            Log.Write(Path.GetFileName(file) + " unreadable: " + ex.GetType().Name);
            return null;
        }
    }
}
