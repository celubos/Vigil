using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

public partial class CredentialForm : UserControl
{
    private bool left;

    public CredentialForm()
    {
        InitializeComponent();
        Again.NoPaste = true;
        UsePin.Checked += (_, _) => Switch();
        UsePassword.Checked += (_, _) => Switch();
        New.Changed += () => { Keyboard = Typist.CurrentKeyboard(); Guide(); Changed?.Invoke(); };
        Again.Changed += () => { Guide(); Changed?.Invoke(); };
        New.LostKeyboardFocus += (_, _) => { if (New.Secret.Length > 0) { left = true; Guide(); } };
        Switch();
    }

    internal event Action? Changed;

    internal CredentialKind Kind
    {
        get => UsePassword.IsChecked == true ? CredentialKind.Password : CredentialKind.Pin;
        set => (value == CredentialKind.Password ? UsePassword : UsePin).IsChecked = true;
    }

    internal string Secret => New.Secret;

    internal string Keyboard { get; private set; } = "";

    internal bool Ready => SettingsRules.Problem(Kind, New.Secret) is null && New.Secret == Again.Secret;

    internal bool Check()
    {
        if (Ready) return true;
        left = true;
        Guide();
        if (SettingsRules.Problem(Kind, New.Secret) is not null) New.FocusBox();
        else
        {
            AgainNote.Say(Again.Secret.Length == 0 ? "Type it again here." : "Doesn't match.", NoteKind.Bad);
            Again.Bad = true;
            Again.FocusBox();
        }
        return false;
    }

    internal void Start()
    {
        Clear();
        New.FocusBox();
    }

    internal void FocusFirst() => (SettingsRules.Problem(Kind, New.Secret) is null && !Ready ? Again : New).FocusBox();

    internal void Clear()
    {
        left = false;
        New.Clear();
        Again.Clear();
        New.Reveal(false);
        Again.Reveal(false);
        Guide();
    }

    private void Switch()
    {
        if (Again is null) return;
        bool pin = Kind == CredentialKind.Pin;
        string word = pin ? "PIN" : "Password";
        New.Digits = Again.Digits = pin;
        New.MaxLength = Again.MaxLength = pin ? ConfigStore.MaxPinLength : ConfigStore.MaxPasswordLength;
        NewLabel.Text = New.Label = word;
        AgainLabel.Text = Again.Label = word + " again";
        Clear();
        Changed?.Invoke();
    }

    private void Guide()
    {
        string secret = New.Secret, again = Again.Secret;
        string? problem = SettingsRules.Problem(Kind, secret);
        int least = Kind == CredentialKind.Pin ? ConfigStore.MinPinLength : ConfigStore.MinPasswordLength;
        bool complain = problem is not null && (left || secret.Length >= least);
        if (problem is null) NewNote.Say("Good.", NoteKind.Good);
        else NewNote.Say(problem, complain ? NoteKind.Bad : NoteKind.Plain);
        New.Bad = complain;

        bool wrong = again.Length > 0 && !secret.StartsWith(again, StringComparison.Ordinal);
        Again.Bad = wrong;
        if (wrong) AgainNote.Say("Doesn't match.", NoteKind.Bad);
        else if (again.Length > 0 && again == secret && problem is null) AgainNote.Say("Matches.", NoteKind.Good);
        else AgainNote.Clear();
    }
}
