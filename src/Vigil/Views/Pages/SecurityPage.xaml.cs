using System.Windows;
using Vigil.Core;

namespace Vigil.Views;

public partial class SecurityPage : SettingsPage
{
    private static readonly string[] Nth = ["", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];

    public SecurityPage()
    {
        InitializeComponent();
        Use(Unlocking, Also);
        Tries.Range(SettingsRules.MinAttempts, SettingsRules.MaxAttempts);
        Seconds.Range(SettingsRules.MinCountdown, SettingsRules.MaxCountdown, 5);
        Tries.Moving += Explain;
        Tries.Changed += n => Change(c => c.Attempts = n);
        Seconds.Changed += n => Change(c => c.CountdownSeconds = n);
        Expiry.Picked += a => Change(c => c.Expiry = a);
        ChangeButton.Click += (_, _) => StartChange();
        CancelSecret.Click += (_, _) => EndChange();
        SaveSecret.Click += async (_, _) => await SaveAsync();
        Form.Changed += () => SaveSecret.Content = Form.Kind == CredentialKind.Pin ? "Save PIN" : "Save password";
    }

    internal override SettingsGroup? Group => SettingsGroup.Security;
    internal override string ResetWords => Config.Credential == CredentialKind.Pin ? "Reset wrong tries and the countdown? Your PIN stays." : "Reset wrong tries and the countdown? Your password stays.";

    private protected override void Fill()
    {
        SecretRow.Title = Config.Credential == CredentialKind.Pin ? "PIN" : "Password";
        Tries.Number = Config.Attempts;
        Explain(Config.Attempts);
        Seconds.Number = Config.CountdownSeconds;
        Expiry.Value = Config.Expiry;
    }

    internal override void Leave()
    {
        base.Leave();
        Tries.Flush();
        Seconds.Flush();
        EndChange();
    }

    private void Explain(int tries) => TriesRow.Description = $"The {Nth[Math.Clamp(tries, 1, 10)]} wrong try starts the alarm and a countdown.";

    internal void StartChange()
    {
        Form.Kind = Config.Credential;
        Form.Clear();
        ChangePart.Visibility = Visibility.Visible;
        ChangeButton.IsEnabled = false;
        SaveSecret.IsDefault = true;
        Fx.Arrive(ChangePart);
        Form.Start();
    }

    private void EndChange()
    {
        if (ChangePart.Visibility != Visibility.Visible) return;
        Form.Clear();
        ChangePart.Visibility = Visibility.Collapsed;
        ChangeButton.IsEnabled = true;
        SaveSecret.IsDefault = false;
        ChangeButton.Focus();
    }

    private async Task SaveAsync()
    {
        if (!Form.Check()) return;
        IsEnabled = false;
        SaveSecret.Content = "Saving";
        bool saved = await Session.ChangeSecretAsync(Form.Kind, Form.Secret, Form.Keyboard);
        IsEnabled = true;
        SaveSecret.Content = Form.Kind == CredentialKind.Pin ? "Save PIN" : "Save password";
        if (!saved) return;
        EndChange();
        Load();
    }
}
