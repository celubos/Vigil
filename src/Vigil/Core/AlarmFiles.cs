using System.IO;

namespace Vigil.Core;

internal static class AlarmFiles
{
    internal static readonly string[] SoundTypes = [".mp3", ".wav", ".m4a", ".wma", ".aac", ".flac"];
    internal static readonly string[] PictureTypes = [".jpg", ".jpeg", ".png", ".bmp", ".gif"];
    internal static readonly string[] VideoTypes = [".mp4", ".mov", ".wmv", ".m4v"];
    private const long MaxBytes = 200L << 20;

    internal static string Sounds => Path.Combine(Paths.DataDir, "sounds");
    internal static string Pictures => Path.Combine(Paths.DataDir, "pictures");

    internal static string? Sound(string? name) => Existing(Sounds, name);

    internal static string? Picture(string? name) => Existing(Pictures, name);

    internal static bool IsVideo(string file) => VideoTypes.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    internal static List<string> ListSounds() => List(Sounds, SoundTypes);

    internal static List<string> ListPictures() => List(Pictures, [.. PictureTypes, .. VideoTypes]);

    internal static (string? Name, string? Problem) AddSound(string file) => Add(file, Sounds, SoundTypes, "sound");

    internal static (string? Name, string? Problem) AddPicture(string file) => Add(file, Pictures, [.. PictureTypes, .. VideoTypes], "picture or video");

    internal static string? Name(string? name) =>
        string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Trim('.', ' ').Length == 0 ? null : name;

    private static string? Existing(string folder, string? name)
    {
        if (Name(name) is not { } safe) return null;
        string path = Path.Combine(folder, safe);
        return File.Exists(path) ? path : null;
    }

    private static List<string> List(string folder, string[] types)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.GetFiles(folder).Select(f => Path.GetFileName(f)).Where(f => types.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).Order(StringComparer.CurrentCultureIgnoreCase).ToList()
                : [];
        }
        catch (Exception ex) { Log.Write("Alarm files: " + ex.GetType().Name); return []; }
    }

    private static (string?, string?) Add(string file, string folder, string[] types, string what)
    {
        try
        {
            string name = Path.GetFileName(file);
            if (!types.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)) return (null, $"That isn't a {what} Vigil can use. Try {string.Join(", ", types.Select(t => t[1..]).Take(4))}.");
            var info = new FileInfo(file);
            if (!info.Exists) return (null, "That file isn't there any more.");
            if (info.Length > MaxBytes) return (null, "That file is too big. The most is 200 MB.");
            Directory.CreateDirectory(folder);
            string there = Path.Combine(folder, name);
            if (string.Equals(Path.GetFullPath(file), Path.GetFullPath(there), StringComparison.OrdinalIgnoreCase)) return (name, null);
            for (int n = 2; File.Exists(there) && !Same(file, there); n++) there = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}");
            if (!File.Exists(there)) File.Copy(file, there);
            return (Path.GetFileName(there), null);
        }
        catch (Exception ex)
        {
            Log.Write("Alarm file not added: " + ex.GetType().Name);
            return (null, "Couldn't copy that file. " + ex.Message);
        }
    }

    private static bool Same(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        using var x = File.OpenRead(a);
        using var y = File.OpenRead(b);
        return System.Security.Cryptography.SHA256.HashData(x).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(y));
    }
}
