using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

public partial class ThemePicker : UserControl
{
    private readonly List<(Theme Theme, RadioButton Tile, LockPreview Picture)> tiles = [];
    private bool filling;

    public ThemePicker()
    {
        InitializeComponent();
        foreach (var theme in Themes.All)
        {
            var picture = new LockPreview();
            var tile = new RadioButton
            {
                Style = (Style)FindResource("ThemeTile"), GroupName = "Themes", Tag = theme.Name, Content = picture, Margin = new Thickness(6, 0, 6, 12),
            };
            AutomationProperties.SetName(tile, theme.Name);
            tile.Checked += (_, _) => { if (!filling) Picked?.Invoke(theme.Id); };
            tiles.Add((theme, tile, picture));
            Tiles.Children.Add(tile);
        }
        Columns = 3;
    }

    internal event Action<string>? Picked;

    public int Columns { get => Tiles.Columns; set => Tiles.Columns = value; }

    internal void Show(VigilConfig c)
    {
        filling = true;
        foreach (var (theme, tile, picture) in tiles)
        {
            var own = ConfigStore.Clone(c);
            own.Theme = theme.Id;
            picture.Show(own, tiny: true);
            tile.IsChecked = string.Equals(theme.Id, c.Theme, StringComparison.OrdinalIgnoreCase);
        }
        filling = false;
    }
}
