using System.IO;
using System.Text.RegularExpressions;

namespace Vigil.Core;

internal static partial class Recordings
{
    internal static string Kept(VigilConfig c)
    {
        if (!string.IsNullOrWhiteSpace(c.CaptureDir)) return c.CaptureDir;
        string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        return Path.Combine(videos.Length > 0 ? videos : Paths.DataDir, "Vigil");
    }

    internal static string Folder(VigilConfig c) => c.KeepRecordings ? Kept(c) : Passing;

    private static string Passing => Path.Combine(Paths.DataDir, "recordings");

    internal const string Prefix = "Vigil-";

    internal static bool Copy(VigilConfig c, IEnumerable<string> files)
    {
        if (c.CopyDir is not { } to) return false;
        bool all = true;
        foreach (string file in files)
        {
            try
            {
                Directory.CreateDirectory(to);
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
            }
            catch (Exception ex)
            {
                all = false;
                Log.Write($"Couldn't copy {Path.GetFileName(file)} to {to}: {ex.GetType().Name}");
            }
        }
        return all;
    }

    internal static List<string> Of(string folder, string stamp)
    {
        try { return Directory.Exists(folder) ? Directory.GetFiles(folder, stamp + "*").Where(f => Ours().IsMatch(Path.GetFileName(f))).ToList() : []; }
        catch (Exception ex) { Log.Write("Recordings: " + ex.GetType().Name); return []; }
    }

    internal static void Discard(IEnumerable<string> files)
    {
        foreach (string file in files)
            try { File.Delete(file); } catch (Exception ex) { Log.Write($"Couldn't delete {Path.GetFileName(file)}: {ex.GetType().Name}"); }
    }

    internal static void Tidy(VigilConfig c, DateTime now)
    {
        if (c.KeepDays <= 0) return;
        try
        {
            string folder = Kept(c);
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder))
            {
                var m = Ours().Match(Path.GetFileName(file));
                if (!m.Success || !DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd_HH-mm-ss", null, System.Globalization.DateTimeStyles.None, out var at)) continue;
                if (now - at > TimeSpan.FromDays(c.KeepDays)) Discard([file]);
            }
        }
        catch (Exception ex) { Log.Write("Tidying recordings: " + ex.GetType().Name); }
    }

    internal static void Sweep(VigilConfig c, DateTime now)
    {
        try
        {
            bool Old(string file) => now - File.GetLastWriteTimeUtc(file) > TimeSpan.FromMinutes(10);
            string photo = Path.Combine(Paths.DataDir, "test-photo.jpg");
            if (File.Exists(photo) && Old(photo)) Discard([photo]);
            if (!Directory.Exists(Passing)) return;
            foreach (string file in Directory.GetFiles(Passing))
                if (Ours().IsMatch(Path.GetFileName(file)) && Old(file) && (c.CopyDir is null || Copy(c, [file]))) Discard([file]);
        }
        catch (Exception ex) { Log.Write("Sweeping recordings: " + ex.GetType().Name); }
    }

    [GeneratedRegex(@"^Vigil-(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d)(?:-\d\d)?\.(?:mp4|jpg)$", RegexOptions.CultureInvariant)]
    private static partial Regex Ours();
}
