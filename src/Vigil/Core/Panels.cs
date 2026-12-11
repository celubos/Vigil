using System.IO;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Vigil.Core;

internal sealed class PanelPower : IDisposable
{
    private const byte PowerMode = 0xD6;
    private const uint On = 1, Off = 4;

    private readonly Func<DisplayInfo, bool> allowed;
    private readonly BlockingCollection<Action> queue = new();
    private readonly Thread worker;
    private readonly HashSet<string> offNow = new(StringComparer.OrdinalIgnoreCase);

    internal PanelPower(Func<DisplayInfo, bool>? allowed = null)
    {
        this.allowed = allowed ?? (_ => false);
        worker = new Thread(Run) { IsBackground = true, Name = "Vigil panels" };
        worker.Start();
    }

    internal bool Controls(DisplayInfo d) => TestMode.AllowDdc && allowed(d);

    internal long LastChange { get; private set; } = long.MinValue / 2;

    internal void Request(DisplayInfo display, bool on, Action<bool>? done = null)
    {
        if (!Controls(display)) { done?.Invoke(false); return; }
        LastChange = Environment.TickCount64;
        queue.Add(() =>
        {
            bool ok = on ? Wake(display) : Sleep(display);
            done?.Invoke(ok);
        });
    }

    internal bool WakeAll(TimeSpan timeout)
    {
        using var finished = new ManualResetEventSlim();
        bool result = true;
        queue.Add(() =>
        {
            try { result = WakePending(); }
            finally { finished.Set(); }
        });
        return finished.Wait(timeout) && result;
    }

    private void Run()
    {
        foreach (var action in queue.GetConsumingEnumerable())
        {
            try { action(); }
            catch (Exception ex) { Log.Write("Panel command failed: " + ex.Message); }
        }
    }

    private bool Sleep(DisplayInfo d)
    {
        using var handle = PhysicalHandle.Open(d.Handle);
        if (handle is null) return false;
        lock (offNow)
        {
            offNow.Add(d.Id);
            SavePending(offNow);
        }
        bool ok = Native.SetVCPFeature(handle.Value, PowerMode, Off);
        Log.Write($"Panel {d.Edid} standby {(ok ? "sent" : "rejected")}.");
        if (!ok)
        {
            lock (offNow) { offNow.Remove(d.Id); SavePending(offNow); }
        }
        return ok;
    }

    private bool Wake(DisplayInfo d)
    {
        bool ok = WakeById(d.Id, d.Handle);
        lock (offNow)
        {
            if (ok) offNow.Remove(d.Id);
            SavePending(offNow);
        }
        return ok;
    }

    private bool WakePending()
    {
        HashSet<string> pending;
        lock (offNow)
        {
            pending = LoadPending();
            pending.UnionWith(offNow);
        }
        if (pending.Count == 0) return true;
        var displays = Displays.Enumerate();
        bool all = true;
        foreach (string id in pending.ToArray())
        {
            var d = displays.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            bool ok = d is not null && WakeById(d.Id, d.Handle);
            if (ok) pending.Remove(id); else all = false;
        }
        lock (offNow)
        {
            offNow.Clear();
            offNow.UnionWith(pending);
            SavePending(offNow);
        }
        return all;
    }

    private static bool WakeById(string id, nint monitor)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            using (var handle = PhysicalHandle.Open(monitor))
            {
                if (handle is not null)
                {
                    Native.SetVCPFeature(handle.Value, PowerMode, On);
                    Thread.Sleep(200 * (attempt + 1));
                    if (Native.GetVCPFeatureAndVCPFeatureReply(handle.Value, PowerMode, 0, out uint mode, out _) && mode == On)
                    {
                        Log.Write($"Panel {Edid(id)} awake.");
                        return true;
                    }
                }
            }
            var again = Displays.Enumerate().FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (again is not null) monitor = again.Handle;
        }
        Log.Write($"Panel {Edid(id)} did not confirm wake.");
        return false;
    }

    private static string Edid(string id) { var p = id.Split('#'); return p.Length > 1 ? p[1] : id; }

    private static HashSet<string> LoadPending()
    {
        try
        {
            if (File.Exists(Paths.PendingPanelsFile))
                return JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(Paths.PendingPanelsFile)) is { } set
                    ? new HashSet<string>(set, StringComparer.OrdinalIgnoreCase)
                    : new(StringComparer.OrdinalIgnoreCase);
        }
        catch { }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    private static void SavePending(IEnumerable<string> ids)
    {
        try
        {
            string tmp = Paths.PendingPanelsFile + ".new";
            File.WriteAllText(tmp, JsonSerializer.Serialize(ids.ToArray()));
            File.Move(tmp, Paths.PendingPanelsFile, overwrite: true);
        }
        catch (Exception ex) { Log.Write("Could not save panel state: " + ex.Message); }
    }

    internal static bool AnyPending() => LoadPending().Count > 0;

    public void Dispose() => queue.CompleteAdding();

    private sealed class PhysicalHandle : IDisposable
    {
        internal nint Value { get; }
        private PhysicalHandle(nint value) => Value = value;

        internal static PhysicalHandle? Open(nint monitor)
        {
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint count) || count != 1) return null;
            var arr = new Native.PhysicalMonitor[1];
            return Native.GetPhysicalMonitorsFromHMONITOR(monitor, 1, arr) ? new PhysicalHandle(arr[0].Handle) : null;
        }

        public void Dispose() => Native.DestroyPhysicalMonitor(Value);
    }
}
