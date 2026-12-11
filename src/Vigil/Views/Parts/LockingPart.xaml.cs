using System.Windows;
using Vigil.Core;

namespace Vigil.Views;

public partial class LockingPart : SettingsPage
{
    private const int Usual = 10;

    public LockingPart()
    {
        InitializeComponent();
        Minutes.Range(1, SettingsRules.MaxAutoLock);
        Minutes.Changed += n => SetAuto(n);
        Auto.Checked += (_, _) => { if (!Filling) SetAuto(Usual); };
        Auto.Unchecked += (_, _) => { if (!Filling) SetAuto(0); };
        Keys.Picked += SetKeys;
        Startup.Checked += (_, _) => SetStartup(true);
        Startup.Unchecked += (_, _) => SetStartup(false);
        Shortcut.Checked += (_, _) => { if (!Filling) WantsShortcut = true; };
        Shortcut.Unchecked += (_, _) => { if (!Filling) WantsShortcut = false; };
        AddShortcut.Click += (_, _) => { Session.Announce(SelfInstall.AddDesktopShortcut()); Load(); };
        Bind(Awake, (c, on) => c.KeepAwake = on);
    }

    internal bool WantsShortcut { get; private set; } = true;

    internal bool WantsStartup { get; set; }

    private protected override void Fill()
    {
        bool setup = Session.Draft, there = SelfInstall.HasDesktopShortcut;
        Shortcut.Visibility = setup ? Visibility.Visible : Visibility.Collapsed;
        Shortcut.IsChecked = WantsShortcut;
        AddShortcut.Visibility = setup || there ? Visibility.Collapsed : Visibility.Visible;
        HasShortcut.Visibility = setup || !there ? Visibility.Collapsed : Visibility.Visible;
        ShortcutRow.Visibility = setup && SelfInstall.RunningInstalled ? Visibility.Collapsed : Visibility.Visible;
        Keys.Show(Config.Hotkey);
        Auto.IsChecked = Config.AutoLockMinutes > 0;
        MinutesRow.Visibility = Config.AutoLockMinutes > 0 ? Visibility.Visible : Visibility.Collapsed;
        Minutes.Number = Config.AutoLockMinutes > 0 ? Config.AutoLockMinutes : Usual;
        Startup.IsChecked = setup ? WantsStartup : StartupEntry.Enabled;
        Awake.IsChecked = Config.KeepAwake;
    }

    internal override void Leave()
    {
        base.Leave();
        Minutes.Flush();
    }

    private void SetAuto(int minutes)
    {
        if (!Change(c => c.AutoLockMinutes = minutes)) return;
        if (!Session.Draft) Tell(Tray.Apply(Config));
        Load();
    }

    private void SetKeys(string keys)
    {
        if (!Change(c => c.Hotkey = keys) || Session.Draft) return;
        if (Core.Hotkey.Parse(keys) is { } made) Tell(SelfInstall.SetHotkey(made));
    }

    private void SetStartup(bool on)
    {
        if (Filling) return;
        if (Session.Draft) { WantsStartup = on; return; }
        StartupEntry.Enabled = on;
        Tell(StartupEntry.Enabled == on ? null : "Windows didn't take that change.");
        Load();
    }

    private void Tell(string? problem)
    {
        Trouble.Say(problem ?? "", NoteKind.Bad);
        if (problem is null) Session.Announce(null);
    }
}
