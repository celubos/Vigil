using System.Diagnostics;
using System.IO;
using Vigil.Core;

namespace Vigil.Views;

internal static class DiscordLink
{
    internal static string Mask(string link) =>
        Alerts.DiscordLink(link) is not null ? "https://discord.com/api/webhooks/••••••••"
        : Uri.TryCreate(link, UriKind.Absolute, out var u) ? $"https://{u.Host}/••••••••" : "••••••••";

    internal static string? OnClipboard()
    {
        try
        {
            if (TestMode.On)
                return Path.Combine(Paths.DataDir, "clipboard.txt") is var f && File.Exists(f) ? Alerts.DiscordLink(File.ReadAllText(f)) : null;
            return System.Windows.Clipboard.ContainsText() ? Alerts.DiscordLink(System.Windows.Clipboard.GetText()) : null;
        }
        catch (Exception ex)
        {
            Log.Write("Clipboard: " + ex.GetType().Name);
            return null;
        }
    }

    internal static void OpenDiscord()
    {
        if (TestMode.On) { Log.Write("TEST: Discord not opened."); return; }
        try
        {
            using var app = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey("discord");
            string where = app?.GetValue("URL Protocol") is not null ? "discord://" : "https://discord.com/app";
            Process.Start(new ProcessStartInfo(where) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) { Log.Write("Couldn't open Discord: " + ex.GetType().Name); }
    }
}
