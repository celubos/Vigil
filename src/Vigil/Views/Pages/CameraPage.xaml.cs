using System.Windows;
using Vigil.Core;

namespace Vigil.Views;

public partial class CameraPage : SettingsPage
{
    public CameraPage()
    {
        InitializeComponent();
        Use(Details);
        Details.Unfold();
        Bind(On, (c, on) => c.CameraOn = on);
        On.Checked += (_, _) => { if (!Filling) Load(); };
        On.Unchecked += (_, _) => { if (!Filling) Load(); };
    }

    internal override SettingsGroup? Group => SettingsGroup.Alarm;
    internal override string ResetWords => "Reset the camera, and where recordings go?";

    internal override void Restore(VigilConfig c)
    {
        var d = new VigilConfig();
        (c.CameraOn, c.CameraDevice, c.Photos) = (d.CameraOn, d.CameraDevice, d.Photos);
        (c.CaptureDir, c.SendPhoto, c.SendVideo, c.KeepRecordings, c.CopyDir, c.KeepDays) = (d.CaptureDir, d.SendPhoto, d.SendVideo, d.KeepRecordings, d.CopyDir, d.KeepDays);
    }

    private protected override void Fill()
    {
        On.IsChecked = Config.CameraOn;
        Details.Visibility = Config.CameraOn ? Visibility.Visible : Visibility.Collapsed;
        OnRow.Last = !Config.CameraOn;
    }
}
