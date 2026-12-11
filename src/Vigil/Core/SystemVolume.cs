using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Vigil.Core;

internal static class SystemVolume
{
    internal sealed record Was(string Id, float Level, bool Mute);

    private static readonly Dictionary<string, Was> before = [];
    private static string RecordFile => Path.Combine(Paths.DataDir, "volume.json");

    internal static void Raise(float target) => Set(target, again: false);

    internal static void Hold(float target)
    {
        if (before.Count > 0) Set(target, again: true);
    }

    private static void Set(float target, bool again)
    {
        try
        {
            if (Endpoint(Default(), out string id) is not { } vol) return;
            vol.GetMasterVolumeLevelScalar(out float level);
            vol.GetMute(out bool mute);
            bool first = !before.ContainsKey(id);
            if (first) Remember(new Was(id, level, mute));
            if (again && !first && !mute && level >= target - 0.02f) return;
            var ctx = Guid.Empty;
            vol.SetMute(false, ref ctx);
            vol.SetMasterVolumeLevelScalar(Math.Clamp(target, 0f, 1f), ref ctx);
            Log.Write($"{(again ? "Someone changed the speakers; back" : "Speaker volume set")} to {target:P0} (was {level:P0}{(mute ? ", muted" : "")}).");
        }
        catch (Exception ex) { Log.Write("Could not set volume: " + ex.Message); }
    }

    private static void Remember(Was was)
    {
        before[was.Id] = was;
        try { File.WriteAllText(RecordFile, JsonSerializer.Serialize(before.Values)); }
        catch (Exception ex) { Log.Write("Volume file: " + ex.GetType().Name); }
    }

    internal static void Restore()
    {
        if (before.Count == 0) return;
        foreach (var was in before.Values) PutBack(was);
        before.Clear();
        try { File.Delete(RecordFile); } catch (Exception ex) { Log.Write("Volume file: " + ex.GetType().Name); }
    }

    internal static void Recover()
    {
        try
        {
            if (!File.Exists(RecordFile)) return;
            var left = Read(File.ReadAllText(RecordFile));
            File.Delete(RecordFile);
            foreach (var was in left) PutBack(was);
        }
        catch (Exception ex) { Log.Write("Volume file: " + ex.GetType().Name); }
    }

    internal static Was[] Read(string json) =>
        (JsonSerializer.Deserialize<Was[]>(json) ?? []).Where(w => w is { Id.Length: > 0, Level: >= 0 and <= 1 }).ToArray();

    private static void PutBack(Was was)
    {
        try
        {
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (devices.GetDevice(was.Id, out IMMDevice device) != 0 || Endpoint(device, out _) is not { } vol) return;
            var ctx = Guid.Empty;
            vol.SetMasterVolumeLevelScalar(was.Level, ref ctx);
            vol.SetMute(was.Mute, ref ctx);
            Log.Write($"Speaker volume restored to {was.Level:P0}.");
        }
        catch (Exception ex) { Log.Write("Could not restore volume: " + ex.Message); }
    }

    private static IMMDevice? Default() =>
        ((IMMDeviceEnumerator)new MMDeviceEnumeratorComObject()).GetDefaultAudioEndpoint(0, 1, out IMMDevice device) == 0 ? device : null;

    private static IAudioEndpointVolume? Endpoint(IMMDevice? device, out string id)
    {
        id = "";
        if (device is null || device.GetId(out id) != 0) return null;
        var iid = typeof(IAudioEndpointVolume).GUID;
        return device.Activate(ref iid, 0x17, 0, out object o) == 0 ? (IAudioEndpointVolume)o : null;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out object devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out nint properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(nint notify);
        [PreserveSig] int UnregisterControlChangeNotify(nint notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
