using System.Globalization;
using System.IO;

namespace Vigil.Core;

internal sealed class Camera(VigilConfig config)
{
    private const double LongestVideo = 90;

    private readonly object gate = new();
    private readonly CancellationTokenSource stopSignal = new();
    private string folder = "", stamp = "";
    private Webcam? webcam;
    private Task? watch;
    private Task<string?>? stopping;

    private string VideoPath => Path.Combine(folder, stamp + ".mp4");

    internal List<string> Files => stamp.Length == 0 ? [] : Recordings.Of(folder, stamp);

    internal bool Start()
    {
        if (TestMode.On && Paths.Env("VIGIL_TEST_CAM") != "1")
        {
            Log.Write("TEST: camera skipped (VIGIL_TEST_CAM not set).");
            return false;
        }
        try
        {
            folder = Recordings.Folder(config);
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            Log.Write("Camera: capture folder unusable: " + ex.GetType().Name);
            return false;
        }
        stamp = Recordings.Prefix + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        watch = Task.Run(RecordAsync);
        return true;
    }

    internal string? LatestSnapshot()
    {
        if (stamp.Length == 0) return null;
        DateTime cutoff = DateTime.UtcNow - TimeSpan.FromMilliseconds(300);
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles(stamp + "-*.jpg")
                .OrderByDescending(f => f.Name, StringComparer.Ordinal)
                .FirstOrDefault(f => f.Length > 2 && f.LastWriteTimeUtc <= cutoff && EndsJpeg(f.FullName))?.FullName;
        }
        catch { return null; }
    }

    internal Task<string?> StopAsync(TimeSpan timeout)
    {
        lock (gate)
        {
            if (stopping is null)
            {
                stopSignal.Cancel();
                stopping = webcam is { } w ? Task.Run(() => FinishAsync(w, timeout)) : Task.FromResult<string?>(null);
            }
            return stopping;
        }
    }

    internal static async Task<(string? File, string? Problem)> TestPhotoAsync(VigilConfig config)
    {
        string file = Path.Combine(Paths.DataDir, "test-photo.jpg");
        try
        {
            File.Delete(file);
            var (webcam, problem) = await Webcam.OpenAsync(config.CameraDevice.Trim()).ConfigureAwait(false);
            if (webcam is null) return (null, problem);
            using (webcam)
            {
                await Task.Delay(1500).ConfigureAwait(false);
                await webcam.PhotoAsync(file).ConfigureAwait(false);
            }
            return File.Exists(file) && new FileInfo(file).Length > 0 ? (file, null) : (null, "The camera took an empty photo.");
        }
        catch (Exception ex)
        {
            Log.Write($"Test photo: {ex.GetType().Name} 0x{ex.HResult:X8}");
            return (null, Webcam.Explain(ex));
        }
    }

    private async Task RecordAsync()
    {
        string wanted = config.CameraDevice.Trim();
        var (opened, problem) = await Webcam.OpenAsync(wanted).ConfigureAwait(false);
        if (opened is null && wanted.Length > 0)
        {
            Log.Write($"Camera: '{wanted}': {problem}");
            (opened, problem) = await Webcam.OpenAsync("").ConfigureAwait(false);
        }
        if (opened is null) { Log.Write("Camera: " + problem); return; }
        lock (gate)
        {
            if (stopping is not null) { opened.Dispose(); return; }
            webcam = opened;
        }
        try
        {
            int photo = 0;
            async Task Photo()
            {
                try { await opened.PhotoAsync(Path.Combine(folder, $"{stamp}-{++photo:00}.jpg")).ConfigureAwait(false); }
                catch (Exception ex) { Log.Write("Camera: photo: " + ex.GetType().Name); }
            }
            await Task.Delay(900, stopSignal.Token).ConfigureAwait(false);
            await Photo().ConfigureAwait(false);
            stopSignal.Token.ThrowIfCancellationRequested();
            await opened.RecordAsync(VideoPath, Math.Min(LongestVideo, config.CountdownSeconds + 5)).ConfigureAwait(false);
            Log.Write($"Camera: recording '{opened.Name}' to {VideoPath}.");
            var since = System.Diagnostics.Stopwatch.StartNew();
            while (since.Elapsed.TotalSeconds < LongestVideo)
            {
                await Task.Delay(3000, stopSignal.Token).ConfigureAwait(false);
                await Photo().ConfigureAwait(false);
            }
            await opened.StopAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Write($"Camera: {Webcam.Explain(ex)} ({ex.GetType().Name} 0x{ex.HResult:X8})"); }
    }

    private async Task<string?> FinishAsync(Webcam w, TimeSpan timeout)
    {
        try { await watch!.WaitAsync(timeout).ConfigureAwait(false); }
        catch (Exception ex) { Log.Write("Camera: " + ex.GetType().Name); }
        bool whole = false;
        try { await w.StopAsync().WaitAsync(timeout).ConfigureAwait(false); whole = true; }
        catch (Exception ex) { Log.Write("Camera: stop: " + ex.GetType().Name); }
        await Task.WhenAny(w.Close(), Task.Delay(1500)).ConfigureAwait(false);
        var video = new FileInfo(VideoPath);
        bool ok = whole && video is { Exists: true, Length: > 0 };
        Log.Write(ok ? $"Camera: stopped; {video.FullName} is {video.Length / 1024} KB." : "Camera: stopped; no video.");
        return ok ? video.FullName : null;
    }

    private static bool EndsJpeg(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        f.Seek(-2, SeekOrigin.End);
        return f.ReadByte() == 0xFF && f.ReadByte() == 0xD9;
    }
}
