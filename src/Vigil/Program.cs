using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using Vigil.Core;
using Vigil.Views;

namespace Vigil;

internal static class Program
{
    private static readonly string SettingsShow = @"Local\Vigil-settings-show" + TestMode.Suffix;

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--guard") return Guard.Run(args);
        if (args.Contains("--uninstall")) return Uninstall();
        if (args.Contains("--tray")) return Tray.Run();

        bool tryAlarm = args.Contains("--try-alarm"), trying = tryAlarm || args.Contains("--try");
        if (trying) TestMode.BeginTry(tryAlarm);

        bool startup = args.Contains("--startup");
        bool shift = !startup && !trying && (GetKeyState(0x10) & 0x8000) != 0 && Hotkey.Parse(ConfigStore.Load().Hotkey) is not { Shift: true };
        if (args.Contains("--settings") || args.Contains("--setup") || shift) return Settings();

        if (!startup && !trying && !args.Contains("--lock") && Offer()) return 0;

        using var single = new Mutex(true, @"Local\Vigil-lock-3b0c5d17" + TestMode.Suffix, out bool first);
        if (!first && !(LockController.Leaving && Wait(single)))
        {
            if (!startup && EventWaitHandle.TryOpenExisting(LockController.PromptEvent, out var prompt))
            {
                Native.AllowSetForegroundWindow(Native.ASFW_ANY);
                prompt.Set();
                prompt.Dispose();
                Thread.Sleep(1500);
            }
            return 0;
        }

        var config = ConfigStore.Load();
        if (PanelPower.AnyPending())
        {
            Log.Write("Recovering panels left off by a previous run.");
            using var recover = new PanelPower();
            recover.WakeAll(TimeSpan.FromSeconds(6));
        }
        SystemVolume.Recover();
        if (!config.HasPin)
        {
            single.Dispose();
            return startup ? 0 : Settings();
        }
        if (startup) Log.Write("Started at sign-in.");

        var app = NewApp(config, ShutdownMode.OnExplicitShutdown);
        LockController? controller = null;

        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Write("Unhandled UI error: " + e.Exception);
            if (controller is not null)
            {
                controller.Emergency(e.Exception.GetType().Name);
                e.Handled = true;
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Fatal error: " + e.ExceptionObject);

        app.Startup += (_, _) =>
        {
            if (!ConfigStore.PinReadable(config))
            {
                Log.Write("Not locking: the saved PIN can't be read.");
                Power.LockWindows("the saved PIN can't be read");
                if (!TestMode.On && Ask.Question("Set a new PIN or password", "Vigil can't read the one it saved, so it used the Windows lock instead.", "Set a new one", "Not now"))
                    Start("--settings");
                app.Shutdown();
                return;
            }
            controller = new LockController(config);
            controller.Freed += () =>
            {
                try { single.ReleaseMutex(); single.Dispose(); }
                catch (Exception ex) { Log.Write("Mutex: " + ex.GetType().Name); }
            };
            try
            {
                controller.Start();
            }
            catch (Exception ex)
            {
                Log.Write("Lock failed to start: " + ex);
                controller.Abort();
                controller = null;
                Ask.Tell("Vigil couldn't lock this PC", ex.Message);
                app.Shutdown();
            }
        };
        return app.Run();
    }

    private static bool Wait(Mutex single)
    {
        try { return single.WaitOne(20_000); }
        catch (AbandonedMutexException) { return true; }
    }

    private static bool Offer()
    {
        if (TestMode.On || SelfInstall.RunningInstalled || SelfInstall.SourceBuild) return false;
        var config = ConfigStore.Load();
        if (!config.HasPin) return false;
        bool update = SelfInstall.IsUpdate;
        if (!update && SelfInstall.IsInstalled) return false;
        var app = NewApp(config, ShutdownMode.OnExplicitShutdown);
        bool done = update
            ? Ask.Question("Update Vigil?", $"You have version {SelfInstall.InstalledVersion!.ToString(3)}. This is {SelfInstall.Version}. Your settings stay as they are.", "Update", "Not now")
            : Ask.Question("Install Vigil?", "Your settings from before are still on this PC.", "Install", "Just lock");
        if (!done) return Leave(finished: update);
        string? problem = update ? SelfInstall.Update() : SelfInstall.Install(desktopShortcut: true, startWithWindows: false);
        if (problem is null) Ask.Tell(update ? "Vigil is up to date" : "Vigil is installed", "Press Ctrl+Alt+L, or open it from the Start menu.");
        else Ask.Tell(update ? "Vigil wasn't updated" : "Vigil wasn't installed", problem);
        return Leave(true);

        bool Leave(bool finished)
        {
            app.Shutdown();
            if (!finished) Start("--lock");
            return true;
        }
    }

    private static Application NewApp(VigilConfig config, ShutdownMode mode)
    {
        var app = new Application { ShutdownMode = mode };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Vigil;component/Views/Theme.xaml") });
        Themes.Apply(app.Resources, config);
        return app;
    }

    private static int Settings()
    {
        using var single = new Mutex(true, @"Local\Vigil-settings-3b0c5d17" + TestMode.Suffix, out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, SettingsShow);
        if (!first)
        {
            Native.AllowSetForegroundWindow(Native.ASFW_ANY);
            show.Set();
            Thread.Sleep(500);
            return 0;
        }

        var config = ConfigStore.Load();
        var app = NewApp(config, ShutdownMode.OnMainWindowClose);
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Write("Unhandled UI error: " + e.Exception);
            e.Handled = true;
            MessageBox.Show("Something went wrong: " + e.Exception.Message, "Vigil", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        Window window = AppWindows.Create(config);
        var wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.BeginInvoke(() =>
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }), null, Timeout.Infinite, executeOnlyOnce: false);
        if (TestDrive.On) TestDrive.Drive(window);
        int code = app.Run(window);
        wait.Unregister(null);
        if (window is IOpensLock { LockAfter: true }) Start("--lock");
        return code;
    }

    private static void Start(string arguments)
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = false })?.Dispose(); }
        catch (Exception ex) { Log.Write("Could not start Vigil " + arguments + ": " + ex.Message); }
    }

    private static int Uninstall()
    {
        NewApp(ConfigStore.Load(), ShutdownMode.OnExplicitShutdown);
        if (!Ask.Question("Uninstall Vigil?", "Camera recordings stay where they are.", "Uninstall", "Cancel", "Delete my settings, PIN and own alarm sounds too", out bool settingsToo)) return 1;
        string? error = SelfInstall.Uninstall(settingsToo);
        Ask.Tell(error is null ? "Vigil is uninstalled" : "Vigil wasn't uninstalled", error ?? "");
        return error is null ? 0 : 1;
    }
}
