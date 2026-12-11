using System.Windows;
using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

public partial class AppearancePage : SettingsPage
{
    private readonly LockPreview preview = new();
    private readonly Border frame;

    public AppearancePage()
    {
        InitializeComponent();
        Use(Lock);
        Accent.Offer("Accent", ("Teal", "#4EC9B0"), ("Blue", "#7FB2E5"), ("Purple", "#C3A1DC"), ("Pink", "#E29BBB"), ("Orange", "#E0A066"), ("Yellow", "#DCC36A"), ("Green", "#9CC27A"), ("Silver", "#C9CDD2"));
        Accent.Picked += hex => Set(c => c.Accent = hex);
        Picker.Picked += id => Set(c => c.Theme = id);
        Lock.Altered += () => { Look.Apply(Config); Draw(); };
        frame = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Height = 198, Child = preview };
        frame.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Fx.Sized(frame, w => frame.Height = w.ActualHeight < 560 ? 100 : 198);
    }

    internal override UIElement? Pinned => frame;
    internal override SettingsGroup? Group => SettingsGroup.Appearance;
    internal override string ResetWords => "Reset how Vigil looks?";

    private protected override void Fill()
    {
        Look.Apply(Config);
        string shown = Themes.Hex(Themes.Resolve(Config).Accent);
        bool changed = Config.Accent is { } asked && !string.Equals(asked.TrimStart('#'), shown[1..], StringComparison.OrdinalIgnoreCase);
        Accent.Show(Config.Accent, Themes.Hex((Themes.Find(Config.Theme) ?? Themes.Default).Accent), "The theme's own", changed ? $"Shown as {shown}, lightened so it can be read." : "");
        Draw();
    }

    private void Draw()
    {
        preview.Show(Config);
        Picker.Show(Config);
    }

    private void Set(Action<VigilConfig> edit)
    {
        if (!Filling && Change(edit)) Load();
    }
}
