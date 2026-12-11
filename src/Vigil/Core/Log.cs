using System.IO;
namespace Vigil.Core;

internal static class Log
{
    private static readonly object Gate = new();

    internal static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                string file = Path.Combine(Paths.DataDir, "vigil.log");
                var info = new FileInfo(file);
                if (info.Exists && info.Length > 512 * 1024)
                    File.Move(file, file + ".old", overwrite: true);
                File.AppendAllText(file, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{Environment.ProcessId}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
        }
    }
}

internal static class Paths
{
    internal static bool Elevated { get; } = CheckElevated();

    internal static string DataDir { get; } = Resolve();

    private static bool CheckElevated()
    {
        try
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            return id.IsSystem || new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return true; }
    }

    internal static string? Env(string name) => Elevated ? null : Environment.GetEnvironmentVariable(name);

    private static string Resolve()
    {
        string? overrideDir = Env("VIGIL_DATA");
        string dir = string.IsNullOrWhiteSpace(overrideDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vigil")
            : overrideDir;
        Directory.CreateDirectory(dir);
        return dir;
    }

    internal static string ConfigFile => Path.Combine(DataDir, "vigil.json");
    internal static string PendingPanelsFile => Path.Combine(DataDir, "panels-off.json");
}

internal static class TestMode
{
    internal static bool On { get; private set; } = Paths.Env("VIGIL_TEST") == "1";

    internal static string Suffix { get; } = On ? "-test-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Paths.DataDir)))[..12] : "";

    internal static bool Trying { get; private set; }

    internal static bool TryingAlarm { get; private set; }

    internal static void BeginTry(bool alarm)
    {
        On = Trying = true;
        TryingAlarm = alarm;
        MaxSeconds = alarm ? 12 : 20;
        new Thread(() => { Thread.Sleep((MaxSeconds + 10) * 1000); Environment.Exit(1); }) { IsBackground = true }.Start();
    }

    internal static bool AllowDdc { get; } = !On || Paths.Env("VIGIL_TEST_DDC") == "1";

    internal static int MaxSeconds { get; private set; } =
        int.TryParse(Paths.Env("VIGIL_TEST_MAXSEC"), out int s) && s > 0 ? s : 45;

    internal static bool HideFromCapture { get; } = Paths.Env("VIGIL_TEST") != "1" || Paths.Env("VIGIL_TEST_REMOTE") == "1";

    internal static int RemoteHoldMs { get; } = On && Paths.Env("VIGIL_TEST_REMOTE") is "1" or "2" ? 5_000 : 120_000;

    internal static int? CountdownSeconds { get; } =
        On && int.TryParse(Paths.Env("VIGIL_TEST_COUNTDOWN"), out int c) && c > 0 ? c : null;
}
