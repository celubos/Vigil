using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public sealed class RecordingTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(Path.Combine(Setup.Data, "rec-" + Guid.NewGuid().ToString("N")[..8])).FullName;

    public void Dispose() { try { Directory.Delete(root, recursive: true); } catch { } }

    private string Make(string folder, string name)
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, folder)).FullName, name);
        File.WriteAllText(path, name);
        return path;
    }

    [Fact]
    public void One_alarms_files_are_found_and_copied()
    {
        string video = Make("kept", "Vigil-2026-12-10_14-01-51.mp4"), photo = Make("kept", "Vigil-2026-12-10_14-01-51-01.jpg");
        Make("kept", "Vigil-2026-12-10_14-01-52.mp4");
        Make("kept", "Vigil-2026-12-10_14-01-51 holiday.jpg");
        var files = Recordings.Of(Path.Combine(root, "kept"), "Vigil-2026-12-10_14-01-51");
        Assert.Equal([photo, video], files.Order());

        var c = new VigilConfig { CopyDir = Path.Combine(root, "drive", "Vigil recordings") };
        Assert.True(Recordings.Copy(c, files));
        Assert.Equal(2, Directory.GetFiles(c.CopyDir).Length);
        Assert.False(Recordings.Copy(c, [Path.Combine(root, "gone.mp4")]));
        Assert.False(Recordings.Copy(new VigilConfig { CopyDir = Path.Combine(video, "not a folder") }, files));
        Assert.False(Recordings.Copy(new VigilConfig(), files));
    }

    [Fact]
    public void Only_old_recordings_are_tidied_away_and_nothing_else()
    {
        string folder = Path.Combine(root, "kept");
        string[] old = [Make("kept", "Vigil-2026-11-01_10-00-00.mp4"), Make("kept", "Vigil-2026-11-01_10-00-00-03.jpg")];
        string[] stay =
        [
            Make("kept", "Vigil-2026-12-09_10-00-00.mp4"), Make("kept", "holiday.mp4"), Make("kept", "Vigil-2026-11-01 birthday.mp4"), Make("kept", "Vigil-2026-11-01_10-00-00.txt"),
            Make("kept", "Vigil-2026-99-99_10-00-00.mp4"), Make("kept", "2026-11-01_10-00-00.mp4"),
            Make(Path.Combine("kept", "sub"), "Vigil-2026-11-01_10-00-00.mp4"),
        ];
        var now = new DateTime(2026, 12, 10);
        Recordings.Tidy(new VigilConfig { CaptureDir = folder }, now);
        Assert.All(old, f => Assert.True(File.Exists(f)));
        Recordings.Tidy(new VigilConfig { CaptureDir = folder, KeepDays = 30 }, now);
        Assert.All(old, f => Assert.False(File.Exists(f)));
        Assert.All(stay, f => Assert.True(File.Exists(f)));
    }

    [Fact]
    public void What_was_left_behind_goes_unless_it_still_has_to_be_copied()
    {
        if (!Setup.Scratch) return;
        string folder = Directory.CreateDirectory(Recordings.Folder(new VigilConfig { KeepRecordings = false })).FullName;
        string video = Path.Combine(folder, "Vigil-2026-12-10_14-01-51.mp4"), other = Path.Combine(folder, "notes.txt"), test = Path.Combine(Paths.DataDir, "test-photo.jpg");
        foreach (string f in new[] { video, other, test }) File.WriteAllText(f, "x");
        var soon = DateTime.UtcNow.AddHours(1);
        Recordings.Sweep(new VigilConfig(), DateTime.UtcNow);
        Assert.True(File.Exists(video) && File.Exists(test));
        Recordings.Sweep(new VigilConfig { CopyDir = Path.Combine(Make("kept", "file.txt"), "not a folder") }, soon);
        Assert.True(File.Exists(video));
        Assert.False(File.Exists(test));
        string to = Path.Combine(root, "drive");
        Recordings.Sweep(new VigilConfig { CopyDir = to }, soon);
        Assert.False(File.Exists(video));
        Assert.True(File.Exists(Path.Combine(to, Path.GetFileName(video))));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Places_to_save_are_real_and_named_once()
    {
        var places = SavePlaces.Find();
        Assert.Equal(places.Count, places.Select(p => p.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(places, p => Assert.True(Directory.Exists(Path.GetDirectoryName(p.Folder))));
        Assert.Null(SavePlaces.Problem(Path.Combine(root, "new folder")));
        Assert.NotNull(SavePlaces.Problem(Path.Combine(Make("kept", "file.txt"), "in a file")));
    }
}
