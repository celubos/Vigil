using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using Vigil.Core;

namespace Vigil.Views;

public partial class ClipPicker : UserControl
{
    private sealed record Item(string? Name, string Words, string? Tone = null) { public override string ToString() => Words; }

    private bool filling, pictures;
    private string none = "", gone = "";
    private string? value;

    public ClipPicker()
    {
        InitializeComponent();
        List.SelectionChanged += (_, _) =>
        {
            if (filling || List.SelectedItem is not Item i) return;
            if (i.Tone is not null) TonePicked?.Invoke(i.Tone);
            else if (i.Name != value) Picked?.Invoke(i.Name);
        };
        AddFile.Click += async (_, _) => await AddAsync();
    }

    internal event Action<string?>? Picked;

    internal event Action<string>? TonePicked;

    internal void Set(string label, string without, string missing, bool picture = false)
    {
        (none, gone, pictures) = (without, missing, picture);
        AutomationProperties.SetName(List, label);
        AutomationProperties.SetName(AddFile, "Choose a file, " + label);
    }

    internal void Show(string? name, string? tone = null)
    {
        filling = true;
        value = name;
        var files = pictures ? AlarmFiles.ListPictures() : AlarmFiles.ListSounds();
        List<Item> items = tone is null ? [new(null, none)] : [.. Tones.All.Select(t => new Item(null, t.Name, t.Id))];
        items.AddRange(files.Select(f => new Item(f, f)));
        bool missing = name is not null && !files.Contains(name, StringComparer.OrdinalIgnoreCase);
        if (missing) items.Add(new Item(name, name + " (gone)"));
        List.ItemsSource = items;
        List.SelectedItem = items.First(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase) && (name is not null || tone is null || string.Equals(i.Tone, tone, StringComparison.OrdinalIgnoreCase)));
        if (missing) Problem.Say(gone, NoteKind.Warn);
        else if (Problem.Kind == NoteKind.Warn) Problem.Clear();
        filling = false;
    }

    private async Task AddAsync()
    {
        string[] types = pictures ? [.. AlarmFiles.PictureTypes, .. AlarmFiles.VideoTypes] : AlarmFiles.SoundTypes;
        string all = string.Join(';', types.Select(t => "*" + t));
        var pick = new OpenFileDialog { Title = pictures ? "Choose a picture or video" : "Choose a sound", Filter = (pictures ? "Pictures and videos|" : "Sounds|") + all };
        if (pick.ShowDialog(Window.GetWindow(this)) == true) await AddAsync(pick.FileName);
    }

    internal async Task AddAsync(string file)
    {
        AddFile.IsEnabled = List.IsEnabled = false;
        AddFile.Content = "Copying";
        var (name, problem) = await Task.Run(() => pictures ? AlarmFiles.AddPicture(file) : AlarmFiles.AddSound(file));
        AddFile.Content = "Choose a file";
        AddFile.IsEnabled = List.IsEnabled = true;
        if (problem is not null) { Problem.Say(problem, NoteKind.Bad); return; }
        Problem.Clear();
        Picked?.Invoke(name);
    }
}
