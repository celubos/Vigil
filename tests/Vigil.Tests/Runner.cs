using System.Diagnostics;
using Xunit;

namespace Vigil.Tests;

internal sealed class Runner : IDisposable
{
    private static string Exe => Environment.GetEnvironmentVariable("VIGIL_EXE") ?? Path.Combine(AppContext.BaseDirectory, "Vigil.exe");

    private readonly List<Process> started = [];

    internal string Folder { get; } = Path.Combine(Setup.Data, "run-" + Guid.NewGuid().ToString("N")[..8]);
    internal string ConfigFile => Path.Combine(Folder, "vigil.json");
    private string Script => Path.Combine(Folder, "drive.txt");
    internal Process Process => started[^1];

    internal Runner() => Directory.CreateDirectory(Folder);

    public void Dispose()
    {
        foreach (var p in started)
        {
            try { p.Kill(entireProcessTree: true); p.WaitForExit(3000); } catch { }
            p.Dispose();
        }
        try { Directory.Delete(Folder, recursive: true); } catch { }
    }

    internal string Log
    {
        get
        {
            try
            {
                using var f = new FileStream(Path.Combine(Folder, "vigil.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return new StreamReader(f).ReadToEnd();
            }
            catch (IOException) { return ""; }
        }
    }

    internal void Start(string arguments, int? countdown = 4, string? monitors = null)
    {
        File.Delete(Script);
        File.Delete(Path.Combine(Folder, "vigil.log"));
        started.Add(Again(arguments, countdown, monitors));
    }

    internal Process Again(string arguments, int? countdown = 4, string? monitors = null) =>
        HiddenDesktop.Start(Exe, arguments, new Dictionary<string, string?>
        {
            ["VIGIL_TEST"] = "1",
            ["VIGIL_DATA"] = Folder,
            ["VIGIL_TEST_DRIVE"] = Script,
            ["VIGIL_TEST_MAXSEC"] = "45",
            ["VIGIL_TEST_COUNTDOWN"] = countdown?.ToString(),
            ["VIGIL_TEST_MONITORS"] = monitors ?? "MAIN 0 0 1600 900",
        });

    internal void Drive(string line) => File.AppendAllText(Script, line + "\n");

    internal void Expect(string text, int seconds = 6)
    {
        var until = Stopwatch.StartNew();
        while (!Log.Contains(text))
        {
            Assert.True(until.Elapsed.TotalSeconds < seconds, $"Never logged \"{text}\". The log:\n{Log}");
            Thread.Sleep(40);
        }
    }

    internal void Gone(int seconds = 8)
    {
        Assert.True(Process.WaitForExit(seconds * 1000), "Still running. The log:\n" + Log);
        Assert.Equal(0, Process.ExitCode);
    }
}
