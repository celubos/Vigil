using System.IO;

namespace Vigil.Core;

internal sealed record Tone(string Id, string Name);

internal static class Tones
{
    internal static readonly IReadOnlyList<Tone> All =
    [
        new("fire", "Fire alarm"), new("siren", "Siren"), new("yelp", "Fast siren"), new("klaxon", "Klaxon"),
        new("buzzer", "Buzzer"), new("bell", "Bell"), new("two-tone", "Two-tone"), new("chime", "Soft chime"),
    ];

    internal static string Default => All[0].Id;

    internal static Tone? Find(string? id) => All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    internal static string File(string? id) => Unpack((Find(id) ?? All[0]).Id + ".mp3");

    internal static string Beep() => Unpack("beep.mp3");

    private static string Unpack(string name)
    {
        string dir = Path.Combine(AlarmFiles.Sounds, "builtin"), dest = Path.Combine(dir, name);
        using var src = typeof(Tones).Assembly.GetManifestResourceStream("Vigil.Sounds." + name);
        if (src is null) { Log.Write("Missing sound " + name); return dest; }
        if (System.IO.File.Exists(dest) && new FileInfo(dest).Length == src.Length) return dest;
        Directory.CreateDirectory(dir);
        using var file = System.IO.File.Create(dest);
        src.CopyTo(file);
        return dest;
    }
}

internal sealed record AlarmPreset(string Id, string Name, string About, string Tone, AlarmVoice Voice, CountSound Count);

internal static class AlarmPresets
{
    internal static readonly IReadOnlyList<AlarmPreset> All =
    [
        new("fire", "Fire alarm", "A fire alarm, a warning, and the countdown out loud.", "fire", AlarmVoice.Spoken, CountSound.Spoken),
        new("siren", "Siren", "A siren, a warning, and the countdown out loud.", "siren", AlarmVoice.Spoken, CountSound.Spoken),
        new("klaxon", "Klaxon", "A klaxon, then beeps. Says nothing.", "klaxon", AlarmVoice.None, CountSound.Beeps),
        new("buzzer", "Buzzer", "A harsh buzzer, then beeps. Says nothing.", "buzzer", AlarmVoice.None, CountSound.Beeps),
        new("two-tone", "Two-tone", "Two tones, then beeps. Says nothing.", "two-tone", AlarmVoice.None, CountSound.Beeps),
        new("chime", "Soft chime", "Gentle. For where a loud alarm would be too much.", "chime", AlarmVoice.None, CountSound.None),
    ];

    internal static void Apply(VigilConfig c, AlarmPreset p)
    {
        c.AlarmSound = true;
        c.AlarmTone = p.Tone;
        c.AlarmClip = null;
        c.Voice = p.Voice;
        c.CountSound = p.Count;
        if (p.Voice == AlarmVoice.Spoken) c.VoiceText = null;
    }

    internal static AlarmPreset? Current(VigilConfig c) => !c.AlarmSound || c.AlarmClip is not null || c.Voice == AlarmVoice.Spoken && c.VoiceText is not null ? null
        : All.FirstOrDefault(p => string.Equals(p.Tone, c.AlarmTone, StringComparison.OrdinalIgnoreCase) && p.Voice == c.Voice && p.Count == c.CountSound);
}
