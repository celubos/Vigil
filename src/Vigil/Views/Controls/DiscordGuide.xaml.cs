using System.Windows;
using System.Windows.Controls;
using Vigil.Core;

namespace Vigil.Views;

public partial class DiscordGuide : UserControl
{
    private static readonly (string Do, string Why)[] Screens =
    [
        ("Click the + in your list of servers", "It's at the bottom of the icons down the left side of Discord. Alerts get a server of their own, that only you can see."),
        ("Make a server of your own", "Click Create My Own, then For me and my friends. Give it any name, then Create."),
        ("Point at #general and click the gear", "The gear shows up when the pointer is on the line."),
        ("Make a link for Vigil", "Click Integrations, then Create Webhook. A webhook is a link that can post in your channel."),
        ("Copy the link", "Click the new webhook, then Copy Webhook URL. Then come back here."),
        ("Paste it here", "Keep it to yourself: anyone who has the link can post in your channel."),
    ];
    private const int Channel = 2, Paste = 5;

    private Window? window;
    private string? link;
    private bool fromStart = true;

    public DiscordGuide()
    {
        InitializeComponent();
        OpenDiscord.Click += (_, _) => DiscordLink.OpenDiscord();
        HaveOne.Click += (_, _) => { fromStart = false; Show(Channel); };
        LinkBox.TextChanged += (_, _) => Typed();
        LinkBox.LostKeyboardFocus += (_, _) => Judge(left: true);
        SendTest.Click += async (_, _) => await TestAsync();
        Arrived.Click += (_, _) => { AskPart.Visibility = Visibility.Collapsed; LinkNote.Say("That's it. You'll hear from Vigil there.", NoteKind.Good); };
        NotArrived.Click += (_, _) => { AskPart.Visibility = Visibility.Collapsed; LinkNote.Say("Look in the channel you made the webhook in. If it's not there, copy the link again and paste it here.", NoteKind.Warn); LinkBox.Focus(); };
        Loaded += (_, _) =>
        {
            if (window is not null || (window = Window.GetWindow(this)) is null) return;
            window.Activated += OnFront;
        };
        Unloaded += (_, _) =>
        {
            if (window is not null) window.Activated -= OnFront;
            window = null;
        };
    }

    internal event Action? Moved;

    internal int At { get; private set; }

    internal string? Link => link;

    internal bool AtPaste => At == Paste;

    internal void Start(VigilConfig c)
    {
        Alerts.Use(c);
        fromStart = true;
        link = null;
        LinkBox.Clear();
        LinkNote.Clear();
        AskPart.Visibility = Visibility.Collapsed;
        Show(0);
    }

    internal bool Back()
    {
        if (At == 0) return false;
        Show(At == Channel && !fromStart ? 0 : At - 1);
        return true;
    }

    internal bool Next()
    {
        if (At < Paste) { Show(At + 1); return false; }
        if (link is not null) return true;
        Judge(left: true);
        if (LinkBox.Text.Trim().Length == 0) LinkNote.Say("Paste the link you copied.", NoteKind.Bad);
        Fx.SetBad(LinkBox, true);
        LinkBox.Focus();
        return false;
    }

    internal void Show(int screen)
    {
        At = screen;
        (Do.Text, Why.Text) = Screens[screen];
        Where.Text = $"{screen + 1} of {Screens.Length}";
        Picture.Show(screen);
        StartPart.Visibility = screen == 0 ? Visibility.Visible : Visibility.Collapsed;
        PastePart.Visibility = screen == Paste ? Visibility.Visible : Visibility.Collapsed;
        Typed();
        Fx.Arrive(this);
        if (screen == Paste) Dispatcher.BeginInvoke(() => LinkBox.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        Moved?.Invoke();
    }

    private void OnFront(object? sender, EventArgs e) => LookAtClipboard();

    internal void LookAtClipboard()
    {
        if (!IsVisible || DiscordLink.OnClipboard() is not { } found || found == link) return;
        LinkBox.Text = found;
        if (At != Paste) Show(Paste);
        LinkNote.Say("Found the link you copied.", NoteKind.Good);
    }

    private void Typed()
    {
        string? was = link;
        link = Alerts.DiscordLink(LinkBox.Text);
        if (link != was) AskPart.Visibility = Visibility.Collapsed;
        Judge(left: false);
        if (link != was) Moved?.Invoke();
    }

    private void Judge(bool left)
    {
        bool empty = LinkBox.Text.Trim().Length == 0, bad = link is null && !empty && left;
        SendTest.IsEnabled = link is not null;
        Fx.SetBad(LinkBox, bad);
        if (bad) LinkNote.Say("That isn't a Discord webhook link. They start with https://discord.com/api/webhooks/", NoteKind.Bad);
        else if (link is null || LinkNote.Kind != NoteKind.Good) LinkNote.Clear();
    }

    private async Task TestAsync()
    {
        if (link is not { } to) return;
        SendTest.IsEnabled = false;
        SendTest.Content = "Sending";
        AskPart.Visibility = Visibility.Collapsed;
        LinkNote.Say("Sending a test message.");
        bool ok = await Alerts.SendAsync(to, "Test", "Alerts are working.", urgent: false);
        SendTest.Content = "Send a test";
        SendTest.IsEnabled = link is not null;
        if (link != to) return;
        if (ok) LinkNote.Say("Sent.", NoteKind.Good);
        else LinkNote.Say("Couldn't send it. Check the link and your connection.", NoteKind.Bad);
        AskPart.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
        if (ok) Arrived.Focus();
    }
}
