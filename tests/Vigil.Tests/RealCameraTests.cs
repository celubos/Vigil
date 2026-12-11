using Vigil.Core;
using Xunit;
using Xunit.Abstractions;

namespace Vigil.Tests;

public class RealCameraTests(ITestOutputHelper output)
{
    private static bool Wanted => Environment.GetEnvironmentVariable("VIGIL_TEST_CAM") == "1" && Environment.GetEnvironmentVariable("VIGIL_CAM_OUT") is { Length: > 0 };

    private static VigilConfig Config() => new()
    {
        CameraOn = true, CountdownSeconds = 30, CaptureDir = Environment.GetEnvironmentVariable("VIGIL_CAM_OUT"),
        CameraDevice = Environment.GetEnvironmentVariable("VIGIL_CAM") ?? "",
    };

    private void ShowLog()
    {
        string log = Path.Combine(Setup.Data, "vigil.log");
        if (File.Exists(log)) foreach (string line in File.ReadAllLines(log).Where(l => l.Contains("Camera") || l.Contains("photo"))) output.WriteLine(line);
    }

    [Fact]
    public async Task A_test_photo()
    {
        if (!Wanted) return;
        output.WriteLine("Cameras: " + string.Join(", ", await Webcam.ListAsync()));
        var (file, problem) = await Camera.TestPhotoAsync(Config());
        ShowLog();
        Assert.True(problem is null, problem);
        File.Copy(file!, Path.Combine(Environment.GetEnvironmentVariable("VIGIL_CAM_OUT")!, "test-photo.jpg"), overwrite: true);
    }

    [Fact]
    public async Task An_alarm()
    {
        if (!Wanted) return;
        await Task.Delay(3000);
        var camera = new Camera(Config());
        Assert.True(camera.Start());
        string? first = null;
        var since = System.Diagnostics.Stopwatch.StartNew();
        while (first is null && since.Elapsed.TotalSeconds < 15)
        {
            await Task.Delay(250);
            first = camera.LatestSnapshot();
        }
        output.WriteLine($"First photo after {since.Elapsed.TotalSeconds:0.0} s.");
        await Task.Delay(TimeSpan.FromSeconds(12));
        since.Restart();
        string? video = await camera.StopAsync(TimeSpan.FromSeconds(3));
        output.WriteLine($"Stopped in {since.Elapsed.TotalSeconds:0.0} s: {video is not null}.");
        foreach (string f in camera.Files.Order()) output.WriteLine($"{Path.GetFileName(f)}: {new FileInfo(f).Length / 1024} KB");
        ShowLog();
        Assert.NotNull(first);
        Assert.NotNull(video);
        Assert.True(camera.Files.Count >= 4);
    }
}
