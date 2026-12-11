using System.Diagnostics;
using System.IO.MemoryMappedFiles;

namespace Vigil.Core;

internal enum GuardPhase { Armed = 0, Disarmed = 1, WindowsLocked = 2 }

internal sealed class GuardLink : IDisposable
{
    private const int PhaseOffset = 0, DeadlineOffset = 8, BeatOffset = 16, Size = 64;
    private readonly MemoryMappedFile map;
    private readonly MemoryMappedViewAccessor view;
    internal string Token { get; }

    private GuardLink(string token, MemoryMappedFile map)
    {
        Token = token;
        this.map = map;
        view = map.CreateViewAccessor(0, Size);
    }

    internal static GuardLink Create()
    {
        string token = Guid.NewGuid().ToString("N");
        return new GuardLink(token, MemoryMappedFile.CreateNew(Name(token), Size));
    }

    internal static GuardLink Open(string token) => new(token, MemoryMappedFile.OpenExisting(Name(token)));

    private static string Name(string token) => @"Local\Vigil-" + token;

    internal GuardPhase Phase
    {
        get => (GuardPhase)view.ReadInt32(PhaseOffset);
        set => view.Write(PhaseOffset, (int)value);
    }

    internal long Deadline
    {
        get => view.ReadInt64(DeadlineOffset);
        set => view.Write(DeadlineOffset, value);
    }

    internal long Beat
    {
        get => view.ReadInt64(BeatOffset);
        set => view.Write(BeatOffset, value);
    }

    public void Dispose()
    {
        view.Dispose();
        map.Dispose();
    }
}

internal static class Guard
{
    internal static Process? Spawn(GuardLink link)
    {
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!, $"--guard {Environment.ProcessId} {link.Token}")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            return Process.Start(psi);
        }
        catch (Exception ex)
        {
            Log.Write("Guard did not start: " + ex.Message);
            return null;
        }
    }

    private static long AwakeTime() => Native.QueryUnbiasedInterruptTime(out ulong t) ? (long)(t / 10_000) : Environment.TickCount64;

    internal static int Run(string[] args)
    {
        if (args.Length < 3 || !int.TryParse(args[1], out int mainPid)) return 2;
        Log.Write("Guard started for " + mainPid + ".");
        nint main = Native.OpenProcess(Native.SYNCHRONIZE | Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.PROCESS_TERMINATE, false, mainPid);
        if (main == 0) return 3;
        using var link = GuardLink.Open(args[2]);
        if (ConfigStore.Load().KeepAwake) Power.KeepAwake(displays: false);
        long started = Environment.TickCount64;
        long lastBeat = link.Beat, lastBeatAt = AwakeTime();
        string? reason = null;
        bool hung = false;

        while (reason is null)
        {
            if (Native.WaitForSingleObject(main, 250) == Native.WAIT_OBJECT_0)
            {
                if (link.Phase == GuardPhase.Disarmed) { Log.Write("Guard: lock ended cleanly."); return 0; }
                reason = "Vigil got killed or crashed.";
                break;
            }
            if (link.Phase == GuardPhase.Disarmed) continue;
            long beat = link.Beat;
            if (beat != lastBeat) { lastBeat = beat; lastBeatAt = AwakeTime(); }
            else if (AwakeTime() - lastBeatAt > 10_000 && link.Phase == GuardPhase.Armed)
            {
                reason = "Vigil froze.";
                hung = true;
            }
            if (TestMode.On && Environment.TickCount64 - started > (TestMode.MaxSeconds + 30) * 1000L) return 0;
        }

        Log.Write("Guard taking over: " + reason);
        if (!hung) SystemVolume.Recover();
        var config = ConfigStore.Load();
        using (var panels = new PanelPower()) panels.WakeAll(TimeSpan.FromSeconds(6));
        bool wasLocked = link.Phase == GuardPhase.WindowsLocked;
        if (!wasLocked) Power.LockWindows(reason);
        string? url = ConfigStore.ReadAlertUrl(config);
        Alerts.Use(config);
        long deadline = link.Deadline;
        string tail = deadline > 0 ? " The countdown is still running." : "";
        Alerts.SendAsync(url, "Lock bypass attempt", reason + " Windows lock is up." + tail, urgent: true).Wait(TimeSpan.FromSeconds(9));

        bool sawLocked = false;
        long lockAt = Environment.TickCount64;
        while (true)
        {
            Thread.Sleep(250);
            bool? locked = Power.SessionLocked();
            if (locked == true) sawLocked = true;
            if (sawLocked && locked == false)
            {
                Log.Write("Guard: owner signed in to Windows.");
                if (hung) { Native.TerminateProcess(main, 1); SystemVolume.Recover(); }
                return 0;
            }
            if (!sawLocked && !TestMode.On && Environment.TickCount64 - lockAt > 5000)
            {
                Power.LockWindows("retry: " + reason);
                lockAt = Environment.TickCount64;
            }
            deadline = link.Deadline;
            bool mainAlive = Native.WaitForSingleObject(main, 0) != Native.WAIT_OBJECT_0;
            if (deadline > 0 && !mainAlive && DateTime.UtcNow.Ticks >= deadline)
            {
                bool off = config.Expiry == ExpiryAction.ShutDown;
                if (off || config.Expiry == ExpiryAction.SignOut)
                {
                    Alerts.SendAsync(url, off ? "Shutting down" : "Signing out", "The countdown ran out.", urgent: true).Wait(TimeSpan.FromSeconds(6));
                    if (off) Power.ForceShutdown("countdown expired (guard)"); else Power.ForceSignOut("countdown expired (guard)");
                }
                return 0;
            }
            if (TestMode.On && Environment.TickCount64 - started > (TestMode.MaxSeconds + 30) * 1000L) return 0;
        }
    }
}
