using System.IO;
using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Storage;

namespace Vigil.Core;

internal sealed class Webcam : IDisposable
{
    private readonly MediaCapture capture;
    private LowLagMediaRecording? recording;
    private Task? finishing;

    internal string Name { get; }

    private Webcam(MediaCapture capture, string name) => (this.capture, Name) = (capture, name);

    internal static async Task<List<string>> ListAsync()
    {
        try { return (await Devices().ConfigureAwait(false)).Select(d => d.Name).Distinct().ToList(); }
        catch (Exception ex) { Log.Write("Camera list: " + ex.GetType().Name); return []; }
    }

    private static async Task<List<DeviceInformation>> Devices() =>
        (await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture).AsTask().WaitAsync(TimeSpan.FromSeconds(6)).ConfigureAwait(false)).Where(d => d.IsEnabled).ToList();

    internal static async Task<(Webcam? Camera, string? Problem)> OpenAsync(string name)
    {
        MediaCapture? capture = null;
        try
        {
            var all = await Devices().ConfigureAwait(false);
            var device = name.Length == 0 ? all.FirstOrDefault() : all.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));
            if (device is null) return (null, all.Count == 0 ? "There's no camera on this PC." : $"{name} isn't connected.");
            capture = new MediaCapture();
            capture.Failed += (_, e) => Log.Write("Camera: " + e.Message);
            await capture.InitializeAsync(new MediaCaptureInitializationSettings { VideoDeviceId = device.Id, StreamingCaptureMode = StreamingCaptureMode.Video })
                .AsTask().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            return (new Webcam(capture, device.Name), null);
        }
        catch (Exception ex)
        {
            try { capture?.Dispose(); } catch { }
            Log.Write($"Camera did not open: {ex.GetType().Name} 0x{ex.HResult:X8}");
            return (null, Explain(ex));
        }
    }

    internal static string Explain(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "Windows isn't letting apps use the camera. Turn it on in Windows Settings > Privacy & security > Camera.",
        TimeoutException => "The camera didn't answer.",
        _ when (uint)ex.HResult is 0xC00D3704 or 0xC00D3EA3 => "Another program is using the camera. Close it, or pick another camera.",
        _ => "The camera couldn't be started.",
    };

    internal async Task PhotoAsync(string path)
    {
        var file = await FileAt(path).ConfigureAwait(false);
        await capture.CapturePhotoToStorageFileAsync(ImageEncodingProperties.CreateJpeg(), file).AsTask().WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
    }

    internal async Task RecordAsync(string path, double seconds)
    {
        var file = await FileAt(path).ConfigureAwait(false);
        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        profile.Audio = null;
        profile.Video.Bitrate = (uint)Math.Clamp(9.0 * 1024 * 1024 * 8 / Math.Max(10, seconds), 700_000, 3_000_000);
        recording = await capture.PrepareLowLagRecordToStorageFileAsync(profile, file).AsTask().WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
        await recording.StartAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
    }

    internal Task StopAsync()
    {
        lock (capture)
        {
            if (finishing is null && recording is { } r) finishing = Finish(r);
            return finishing ?? Task.CompletedTask;
        }

        static async Task Finish(LowLagMediaRecording r)
        {
            await r.StopAsync().AsTask().ConfigureAwait(false);
            await r.FinishAsync().AsTask().ConfigureAwait(false);
        }
    }

    internal Task Close() => Task.Run(() =>
    {
        try { capture.Dispose(); }
        catch (Exception ex) { Log.Write("Camera close: " + ex.GetType().Name); }
    });

    public void Dispose() => _ = Close();

    private static async Task<StorageFile> FileAt(string path)
    {
        var folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(Path.GetFullPath(path))!).AsTask().ConfigureAwait(false);
        return await folder.CreateFileAsync(Path.GetFileName(path), CreationCollisionOption.ReplaceExisting).AsTask().ConfigureAwait(false);
    }
}
