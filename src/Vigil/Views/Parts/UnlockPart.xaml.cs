using System.Windows;
using Vigil.Core;

namespace Vigil.Views;

public partial class UnlockPart : SettingsPage
{
    private string? pending;

    public UnlockPart()
    {
        InitializeComponent();
        Again.NoPaste = true;
        Bind(Auto, (c, on) => c.AutoUnlock = on);
        Bind(Hide, (c, on) => c.HideTyping = on);
        AddSecond.Click += (_, _) => Edit(true);
        CancelSecond.Click += (_, _) => { Edit(false); AddSecond.Focus(); };
        RemoveSecond.Click += async (_, _) => await KeepAsync(null);
        SaveSecond.Click += async (_, _) => await SaveAsync();
        SecondPart.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || CancelSecond.IsKeyboardFocused) return;
            e.Handled = true;
            await SaveAsync();
        };
        New.Changed += () => { New.Bad = Again.Bad = false; Problem.Clear(); };
        Again.Changed += () => { Again.Bad = false; Problem.Clear(); };
    }

    internal Func<string>? First { get; set; }

    internal string? Pending => pending is not null && pending != First?.Invoke() && SettingsRules.Problem(Config.Credential, pending) is null ? pending : null;

    private bool Has => Session.Draft ? Pending is not null : Config.SecondPin is not null;

    private protected override void Fill()
    {
        bool pin = Config.Credential == CredentialKind.Pin;
        string word = pin ? "PIN" : "password";
        AutoRow.Visibility = pin ? Visibility.Visible : Visibility.Collapsed;
        Auto.IsChecked = Config.AutoUnlock;
        Hide.IsChecked = Config.HideTyping;
        SecondRow.Title = "A second " + word;
        SecondRow.Description = $"For someone you trust, or if someone makes you unlock it. It unlocks as usual, and quietly tells you.";
        AddSecond.Content = Has ? "Change" : "Add";
        RemoveSecond.Visibility = Has ? Visibility.Visible : Visibility.Collapsed;
        NewLabel.Text = New.Label = "Second " + word;
        AgainLabel.Text = Again.Label = $"Second {word} again";
        New.Digits = Again.Digits = pin;
        New.MaxLength = Again.MaxLength = pin ? ConfigStore.MaxPinLength : ConfigStore.MaxPasswordLength;
        NotTold.Say(Has && !Session.Draft && Config.AlertProtected is null ? "Set up alerts, or nothing tells you it was used." : "", NoteKind.Warn);
    }

    internal bool Unfinished()
    {
        if (SecondPart.Visibility != Visibility.Visible || New.Secret.Length == 0) return false;
        Problem.Say("Save this one first, or cancel it.", NoteKind.Bad);
        SaveSecond.Focus();
        return true;
    }

    private void Edit(bool on)
    {
        New.Clear();
        Again.Clear();
        New.Reveal(false);
        Again.Reveal(false);
        Problem.Clear();
        SecondPart.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        AddSecond.IsEnabled = !on;
        if (on) New.FocusBox();
    }

    internal override void Leave()
    {
        base.Leave();
        Edit(false);
    }

    private async Task SaveAsync()
    {
        string secret = New.Secret;
        string? wrong = SettingsRules.Problem(Config.Credential, secret) ?? (secret == First?.Invoke() ? "That's your first one. Pick another." : null);
        if (wrong is not null) { New.Bad = true; Problem.Say(wrong, NoteKind.Bad); New.FocusBox(); return; }
        if (secret != Again.Secret) { Again.Bad = true; Problem.Say("Doesn't match.", NoteKind.Bad); Again.FocusBox(); return; }
        await KeepAsync(secret);
    }

    private async Task KeepAsync(string? secret)
    {
        if (Session.Draft) pending = secret;
        else
        {
            IsEnabled = false;
            string? wrong = await Session.ChangeSecondAsync(secret);
            IsEnabled = true;
            if (wrong is not null) { Problem.Say(wrong, NoteKind.Bad); New.FocusBox(); return; }
        }
        Edit(false);
        Load();
        AddSecond.Focus();
    }
}
