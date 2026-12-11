using System.Windows;
using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

internal sealed class SettingsSession(VigilConfig config, bool draft = false)
{
    internal VigilConfig Config { get; private set; } = config;

    internal bool Draft { get; } = draft;

    internal event Action<string?>? Saved;

    internal bool Change(Action<VigilConfig> edit)
    {
        if (Draft)
        {
            edit(Config);
            SettingsRules.Normalize(Config);
            Saved?.Invoke(null);
            return true;
        }
        var next = Fresh();
        try
        {
            edit(next);
            ConfigStore.Save(next);
        }
        catch (Exception ex)
        {
            Log.Write("Settings not saved: " + ex.Message);
            Saved?.Invoke("Couldn't save that. Try again.");
            return false;
        }
        Config = next;
        Saved?.Invoke(null);
        return true;
    }

    internal async Task<bool> ChangeSecretAsync(CredentialKind kind, string secret, string keyboard)
    {
        var next = Fresh();
        try
        {
            await Task.Run(() =>
            {
                ConfigStore.SetSecret(next, kind, secret, keyboard);
                ConfigStore.Save(next);
            });
        }
        catch (Exception ex)
        {
            Log.Write("PIN or password not saved: " + ex.Message);
            Saved?.Invoke("Couldn't save that. Try again.");
            return false;
        }
        Config = next;
        Log.Write(kind == CredentialKind.Pin ? "PIN changed." : "Password changed.");
        Saved?.Invoke(null);
        return true;
    }

    internal async Task<string?> ChangeSecondAsync(string? secret)
    {
        var next = Fresh();
        try
        {
            bool fine = await Task.Run(() =>
            {
                if (!ConfigStore.SetSecond(next, secret)) return false;
                ConfigStore.Save(next);
                return true;
            });
            if (!fine) return "That's your first one. Pick another.";
        }
        catch (Exception ex)
        {
            Log.Write("Second PIN or password not saved: " + ex.Message);
            return "Couldn't save that. Try again.";
        }
        Config = next;
        Saved?.Invoke(null);
        return null;
    }

    internal void Announce(string? problem) => Saved?.Invoke(problem);

    internal bool Refresh()
    {
        if (Draft) return false;
        var now = Fresh();
        bool changed = now.Pin?.Hash != Config.Pin?.Hash || now.Credential != Config.Credential;
        Config = now;
        return changed;
    }

    private VigilConfig Fresh()
    {
        return ConfigStore.Latest(Config);
    }
}

public abstract class SettingsPage : UserControl
{
    private readonly List<SettingsPage> parts = [];
    private SettingsSession session = null!;

    internal SettingsSession Session
    {
        get => session;
        set
        {
            session = value;
            foreach (var part in parts) part.Session = value;
        }
    }

    private protected void Use(params SettingsPage[] with)
    {
        foreach (var part in with)
        {
            parts.Add(part);
            part.GoTo += Open;
        }
    }

    internal VigilConfig Config => Session.Config;

    internal virtual SettingsGroup? Group => null;

    internal virtual void Restore(VigilConfig c)
    {
        if (Group is { } group) SettingsRules.Reset(c, group);
    }

    internal virtual void WasReset() { }

    internal virtual string ResetWords => "Put this page back to its defaults?";

    internal virtual string? From => null;

    internal virtual UIElement? Pinned => null;

    internal event Action<string>? GoTo;

    internal void Load()
    {
        Filling = true;
        try { Fill(); }
        finally { Filling = false; }
        foreach (var part in parts) part.Load();
    }

    private protected abstract void Fill();

    private protected bool Filling { get; set; }

    private protected bool Change(Action<VigilConfig> edit)
    {
        if (Filling) return false;
        if (Session.Change(edit)) return true;
        Load();
        return false;
    }

    private protected void Open(string page) => GoTo?.Invoke(page);

    private protected void Bind(CheckBox box, Action<VigilConfig, bool> set)
    {
        box.Checked += (_, _) => Change(c => set(c, true));
        box.Unchecked += (_, _) => Change(c => set(c, false));
    }

    internal virtual void Leave()
    {
        foreach (var part in parts) part.Leave();
    }
}
