using System.Diagnostics;
using System.IO;
using Vigil.Core;

namespace Vigil.Views;

public partial class GeneralPage : SettingsPage
{
    public GeneralPage()
    {
        InitializeComponent();
        Use(Locking);
        Bind(Remote, (c, on) => c.RemoteControl = on);
        OpenLog.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(LogFile) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { Log.Write("Couldn't open the log: " + ex.GetType().Name); }
        };
    }

    internal override SettingsGroup? Group => SettingsGroup.General;
    internal override string ResetWords => "Reset the keys, locking by itself, staying awake and RustDesk?";

    private static string LogFile => Path.Combine(Paths.DataDir, "vigil.log");

    private protected override void Fill()
    {
        Remote.IsChecked = Config.RemoteControl;
        OpenLog.IsEnabled = File.Exists(LogFile);
    }

    internal override void WasReset()
    {
        Tray.Apply(Config);
        if (Core.Hotkey.Parse(Config.Hotkey) is { } keys) SelfInstall.SetHotkey(keys);
    }
}
