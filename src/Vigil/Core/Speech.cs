using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Vigil.Core;

internal static class Speech
{
    internal sealed record Voice(string Id, string Name);

    private const string NewerVoices = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices";
    private const int Rate = 22050;
    internal const int CountFrom = 10;

    internal const string Usual = "Warning. This computer is protected. You have been recorded, and the owner has been alerted. Step away now.";

    private static string Folder => Path.Combine(AlarmFiles.Sounds, "spoken");

    internal static Task<List<Voice>> VoicesAsync() => Apart(() =>
    {
        var found = new List<Voice>();
        foreach (dynamic token in Tokens())
        {
            string name = token.GetDescription(0);
            name = name.Replace("Microsoft ", "").Replace(" Desktop", "");
            int dash = name.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0) name = $"{name[..dash]} ({name[(dash + 3)..].Replace(" (", ", ").TrimEnd(')')})";
            string id = token.Id;
            if (found.All(v => v.Name != name)) found.Add(new Voice(id, name));
        }
        return found;
    }, []);

    internal static Task<string?> SayAsync(string text, string? voice, int rate)
    {
        string file = Path.Combine(Folder, Key("say", text, voice, rate) + ".wav");
        if (File.Exists(file)) return Task.FromResult<string?>(file);
        return Apart<string?>(() =>
        {
            using var made = new Draft(file);
            Say(text, voice, rate, made.Path);
            return made.Keep();
        }, null);
    }

    internal static Task<string?> CountAsync(string? voice)
    {
        string file = Path.Combine(Folder, Key("count", "", voice, 0) + ".wav");
        if (File.Exists(file)) return Task.FromResult<string?>(file);
        return Apart<string?>(() =>
        {
            byte[] sound = new byte[(CountFrom + 1) * Rate * 2];
            using (var one = new Draft(file))
                for (int n = CountFrom; n >= 1; n--)
                {
                    Say(n.ToString(CultureInfo.InvariantCulture), voice, 2, one.Path);
                    byte[] said = Trim(Samples(File.ReadAllBytes(one.Path)));
                    said.AsSpan(0, Math.Min(said.Length, Rate * 2 * 95 / 100 & ~1)).CopyTo(sound.AsSpan((CountFrom - n) * Rate * 2));
                }
            using var made = new Draft(file);
            File.WriteAllBytes(made.Path, Wave(sound));
            return made.Keep();
        }, null);
    }

    internal static async Task PrepareAsync(VigilConfig c)
    {
        if (!c.AlarmSound) return;
        if (c.Voice == AlarmVoice.Spoken) await SayAsync(c.VoiceText ?? Usual, c.VoiceName, c.VoiceRate).ConfigureAwait(false);
        if (c.CountSound == CountSound.Spoken) await CountAsync(c.VoiceName).ConfigureAwait(false);
    }

    internal static string? Said(VigilConfig c) => Path.Combine(Folder, Key("say", c.VoiceText ?? Usual, c.VoiceName, c.VoiceRate) + ".wav") is var f && File.Exists(f) ? f : null;

    internal static string? Counted(VigilConfig c) => Path.Combine(Folder, Key("count", "", c.VoiceName, 0) + ".wav") is var f && File.Exists(f) ? f : null;

    private static IEnumerable<object> Tokens()
    {
        dynamic voice = Make("SAPI.SpVoice");
        foreach (object t in voice.GetVoices()) yield return t;
        object? newer = null;
        try
        {
            dynamic category = Make("SAPI.SpObjectTokenCategory");
            category.SetId(NewerVoices, false);
            newer = category.EnumerateTokens();
        }
        catch (Exception ex) { Log.Write("Newer voices: " + ex.GetType().Name); }
        if (newer is null) yield break;
        foreach (object t in (dynamic)newer) yield return t;
    }

    private static void Say(string text, string? voiceId, int rate, string file)
    {
        dynamic voice = Make("SAPI.SpVoice"), stream = Make("SAPI.SpFileStream");
        try
        {
            if (voiceId is not null)
                foreach (dynamic token in Tokens())
                    if (string.Equals((string)token.Id, voiceId, StringComparison.OrdinalIgnoreCase)) { voice.Voice = token; break; }
            stream.Format.Type = 22;
            stream.Open(file, 3, false);
            voice.AudioOutputStream = stream;
            voice.Rate = Math.Clamp(rate, -10, 10);
            voice.Speak(text, 16);
            stream.Close();
        }
        finally
        {
            Marshal.FinalReleaseComObject(stream);
            Marshal.FinalReleaseComObject(voice);
        }
    }

    private static object Make(string what) => Activator.CreateInstance(Type.GetTypeFromProgID(what) ?? throw new InvalidOperationException("no " + what))!;

    private static Task<T> Apart<T>(Func<T> work, T otherwise)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { Directory.CreateDirectory(Folder); done.SetResult(work()); }
            catch (Exception ex) { Log.Write("Speech: " + ex.GetType().Name + ": " + ex.Message); done.SetResult(otherwise); }
        }) { IsBackground = true, Name = "Vigil speech" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static string Key(string what, string text, string? voice, int rate) =>
        what + "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{text}\n{voice}\n{rate}")))[..16].ToLowerInvariant();

    private sealed class Draft(string file) : IDisposable
    {
        internal string Path { get; } = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";

        internal string Keep()
        {
            File.Move(Path, file, overwrite: true);
            return file;
        }

        public void Dispose() { try { File.Delete(Path); } catch (IOException) { } }
    }

    internal static byte[] Samples(byte[] wave)
    {
        for (int at = 12; at + 8 <= wave.Length;)
        {
            int size = BitConverter.ToInt32(wave, at + 4);
            if (size < 0) break;
            if (Encoding.ASCII.GetString(wave, at, 4) == "data") return wave[(at + 8)..Math.Min(wave.Length, at + 8 + size)];
            at += 8 + size + (size & 1);
        }
        return [];
    }

    private static byte[] Trim(byte[] samples)
    {
        int first = -1, last = -1;
        for (int i = 0; i + 1 < samples.Length; i += 2)
            if (Math.Abs((int)BitConverter.ToInt16(samples, i)) > 400) { if (first < 0) first = i; last = i; }
        if (first < 0) return [];
        return samples[first..Math.Min(samples.Length & ~1, last + Rate / 10 * 2)];
    }

    private static byte[] Wave(byte[] samples)
    {
        using var m = new MemoryStream();
        using (var w = new BinaryWriter(m, Encoding.ASCII, leaveOpen: true))
        {
            w.Write("RIFF"u8); w.Write(36 + samples.Length); w.Write("WAVE"u8);
            w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write("data"u8); w.Write(samples.Length); w.Write(samples);
        }
        return m.ToArray();
    }
}
