using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Vigil.Core;

namespace Vigil.Views;

public partial class CameraPart : SettingsPage
{
    private sealed record Item(string? Value, string Words, string About = "") { public override string ToString() => Words; }

    private List<string>? cameras;
    private List<SavePlace>? places;

    public CameraPart()
    {
        InitializeComponent();
        Device.SelectionChanged += (_, _) => { if (Device.SelectedItem is Item { Value: { } d } && d != Config.CameraDevice) Set(c => c.CameraDevice = d); };
        Snap.Click += async (_, _) => await SnapAsync();
        Flip(SendPhoto, (c, on) => c.SendPhoto = on);
        Flip(SendVideo, (c, on) => c.SendVideo = on);
        Flip(Keep, (c, on) => c.KeepRecordings = on);
        OpenFolder.Click += (_, _) => Show(Folder, create: true);
        PickFolder.Click += async (_, _) => { if (Ask("Where recordings go", Folder) is { } to && await Fine(to)) Set(c => c.CaptureDir = to); };
        Places.SelectionChanged += async (_, _) => { if (!Filling && Places.SelectedItem is Item i && i.Value != Config.CopyDir) await CopyToAsync(i.Value); };
        PickPlace.Click += async (_, _) => { if (Ask("Copy recordings to", Config.CopyDir) is { } to) await CopyToAsync(to); };
        GetDrive.Click += (_, _) => Show(SavePlaces.GoogleDriveDownload);
        Photos.Range(1, 5);
        Photos.Changed += n => Set(c => c.Photos = n);
        foreach (RadioButton days in Days.Children) days.Checked += (_, _) => Set(c => c.KeepDays = int.Parse((string)days.Tag));
        IsVisibleChanged += async (_, _) => { if (IsVisible) await LookAsync(); };
    }

    private string Folder => string.IsNullOrWhiteSpace(Config.CaptureDir)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Vigil") : Config.CaptureDir;

    private protected override void Fill()
    {
        var c = Config;
        bool link = c.AlertProtected is not null;
        ListCameras();
        SendPart.Visibility = link ? Visibility.Visible : Visibility.Collapsed;
        SendPhoto.IsChecked = c.SendPhoto;
        SendVideo.IsChecked = c.SendVideo;
        Keep.IsChecked = c.KeepRecordings;
        FolderRow.Visibility = c.KeepRecordings ? Visibility.Visible : Visibility.Collapsed;
        FolderRow.Description = Folder;
        ListPlaces();
        bool send = link && (c.SendPhoto || c.SendVideo);
        Lost.Say(c.KeepRecordings || c.CopyDir is not null || send ? "" : "Nothing keeps or sends the recordings, so they'll be deleted.", NoteKind.Warn);
        PhotosRow.Visibility = link && c.SendPhoto ? Visibility.Visible : Visibility.Collapsed;
        Photos.Number = c.Photos;
        DaysRow.Visibility = c.KeepRecordings ? Visibility.Visible : Visibility.Collapsed;
        foreach (RadioButton days in Days.Children) days.IsChecked = (string)days.Tag == c.KeepDays.ToString();
        Fold.Visibility = PhotosRow.Visibility == Visibility.Visible || DaysRow.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
    }

    internal override void Leave()
    {
        base.Leave();
        Photos.Flush();
    }

    private void Flip(CheckBox box, Action<VigilConfig, bool> set)
    {
        box.Checked += (_, _) => Set(c => set(c, true));
        box.Unchecked += (_, _) => Set(c => set(c, false));
    }

    private void Set(Action<VigilConfig> edit)
    {
        if (!Filling && Change(edit)) Load();
    }

    private async Task LookAsync()
    {
        if (cameras is not null || Session is null) return;
        cameras = [];
        var found = Webcam.ListAsync();
        var room = Task.Run(SavePlaces.Find);
        cameras = await found;
        places = await room;
        Load();
        if (cameras.Count == 0) PhotoNote.Say("No camera found. Plug one in, then take a test photo.", NoteKind.Warn);
    }

    private void ListCameras()
    {
        var items = new List<Item> { new("", cameras is null || cameras.Count > 0 ? "The first one found" : "No camera found") };
        items.AddRange((cameras ?? []).Select(c => new Item(c, c)));
        if (items.All(i => i.Value != Config.CameraDevice)) items.Add(new Item(Config.CameraDevice, Config.CameraDevice + (cameras is { Count: > 0 } ? " (not connected)" : "")));
        Device.ItemsSource = items;
        Device.SelectedItem = items.First(i => i.Value == Config.CameraDevice);
    }

    private async Task SnapAsync()
    {
        Snap.IsEnabled = false;
        Snap.Content = "Taking it";
        PhotoNote.Clear();
        var (file, problem) = TestMode.On ? (null, "Not in a test.") : await Core.Camera.TestPhotoAsync(Config);
        Snap.Content = "Take another";
        Snap.IsEnabled = true;
        var picture = file is null ? null : Thumbnail.Open(file, 960);
        Photo.Source = picture;
        Blank.Visibility = picture is null ? Visibility.Visible : Visibility.Collapsed;
        if (picture is null) PhotoNote.Say(problem ?? "That didn't work. Try again.", NoteKind.Bad);
        else PhotoNote.Say("That's what it'll send.", NoteKind.Good);
        if (picture is not null && !(Config.AlertProtected is not null && Config.SendPhoto)) PhotoNote.Say("It works.", NoteKind.Good);
    }

    private void ListPlaces()
    {
        var items = new List<Item> { new(null, "Nowhere else") };
        items.AddRange((places ?? []).Select(p => new Item(p.Folder, p.Name, p.About)));
        if (items.All(i => !string.Equals(i.Value, Config.CopyDir, StringComparison.OrdinalIgnoreCase))) items.Add(new Item(Config.CopyDir, Config.CopyDir!));
        Places.ItemsSource = items;
        var now = items.First(i => string.Equals(i.Value, Config.CopyDir, StringComparison.OrdinalIgnoreCase));
        Places.SelectedItem = now;
        PlaceNote.Say(now.About.Length > 0 ? now.About : now.Value is { } folder ? folder : "");
        NoDrive.Visibility = places is not null && places.All(p => p.Name != "Google Drive") ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task CopyToAsync(string? folder)
    {
        if (folder is not null && !await Fine(folder)) { string said = PlaceNote.Text; Load(); PlaceNote.Say(said, NoteKind.Bad); return; }
        Set(c => c.CopyDir = folder);
    }

    private async Task<bool> Fine(string folder)
    {
        string? problem = await Task.Run(() => SavePlaces.Problem(folder));
        if (problem is not null) PlaceNote.Say(problem, NoteKind.Bad);
        return problem is null;
    }

    private string? Ask(string title, string? from)
    {
        var pick = new OpenFolderDialog { Title = title };
        if (Directory.Exists(from)) pick.InitialDirectory = from;
        return pick.ShowDialog(Window.GetWindow(this)) == true ? pick.FolderName : null;
    }

    private static void Show(string what, bool create = false)
    {
        if (TestMode.On) { Log.Write("TEST: not opened."); return; }
        try
        {
            if (create) Directory.CreateDirectory(what);
            Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) { Log.Write("Couldn't open it: " + ex.GetType().Name); }
    }

    internal void Unfold()
    {
        Fold.Content = null;
        Fold.Style = (Style)FindResource("Unfolded");
        Fold.Content = Extras;
    }
}
