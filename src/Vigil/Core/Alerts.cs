using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Vigil.Core;

internal static class Alerts
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly HttpClient Uploads = new() { Timeout = TimeSpan.FromSeconds(60) };
    private const long DiscordMaxBytes = 9_961_472;
    private const long NtfyMaxBytes = 15L * 1024 * 1024;

    private enum Target { Discord, Ntfy, Other }

    internal static string? DiscordLink(string? text)
    {
        text = text?.Trim();
        return text is { Length: < 300 } && System.Text.RegularExpressions.Regex.IsMatch(text, @"^https://(?:(?:ptb|canary)\.)?discord(?:app)?\.com/api/(?:v\d+/)?webhooks/\d+/[\w-]+/?$") ? text : null;
    }

    internal static Task<bool> SendAsync(string? url, string title, string message, bool urgent) =>
        TryParse(url, out Uri? uri) ? Task.Run(() => Post(uri, Kind(uri), title, message, urgent)) : Task.FromResult(false);

    internal static Task<bool> SendFileAsync(string? url, string title, string message, string? filePath, bool urgent)
    {
        if (!TryParse(url, out Uri? uri)) return Task.FromResult(false);
        Target target = Kind(uri);
        if (TestMode.On || target == Target.Other || string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            return Task.Run(() => Post(uri, target, title, message, urgent));
        return Task.Run(() => Upload(uri, target, title, message, filePath, urgent));
    }

    private static bool TryParse(string? url, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        return !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps;
    }

    private static Target Kind(Uri uri)
    {
        string host = uri.Host.ToLowerInvariant();
        if ((host.EndsWith("discord.com") || host.EndsWith("discordapp.com")) && uri.AbsolutePath.Contains("/api/webhooks/")) return Target.Discord;
        return host.Contains("ntfy") ? Target.Ntfy : Target.Other;
    }

    private static string? name;
    private static AlertPing ping;

    internal static void Use(VigilConfig c) => (name, ping) = (c.AlertName, c.AlertPing);

    private static string FullTitle(string title) => $"{name ?? "Vigil on " + Environment.MachineName}: {title}";

    private static object Discord(string title, string message, bool urgent)
    {
        string who = !urgent ? "" : ping switch { AlertPing.Everyone => "@everyone ", AlertPing.Here => "@here ", _ => "" };
        return new { username = "Vigil", content = $"{who}**{FullTitle(title)}**\n{message}", allowed_mentions = new { parse = who.Length > 0 ? new[] { "everyone" } : [] } };
    }

    private static async Task<bool> Post(Uri uri, Target target, string title, string message, bool urgent)
    {
        string fullTitle = FullTitle(title);
        if (TestMode.On) { Log.Write($"TEST: alert '{title}' not sent."); return true; }
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Post, uri);
            if (target == Target.Discord)
            {
                request.Content = JsonContent.Create(Discord(title, message, urgent));
            }
            else if (target == Target.Ntfy)
            {
                request.Content = new StringContent(message, Encoding.UTF8, "text/plain");
                request.Headers.Add("Title", Header(fullTitle));
                request.Headers.Add("Priority", urgent ? "urgent" : "default");
                request.Headers.Add("Tags", urgent ? "rotating_light" : "lock");
            }
            else
            {
                request.Content = JsonContent.Create(new { title = fullTitle, message });
            }
            using var response = await Http.SendAsync(request).ConfigureAwait(false);
            Log.Write($"Alert '{title}' sent: {(int)response.StatusCode}.");
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Log.Write($"Alert '{title}' failed: {ex.GetType().Name}.");
            return false;
        }
    }

    private static async Task<bool> Upload(Uri uri, Target target, string title, string message, string path, bool urgent)
    {
        string name = Path.GetFileName(path);
        string what = path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ? "video" : "file";
        long size;
        try { size = new FileInfo(path).Length; }
        catch { return await Post(uri, target, title, message, urgent).ConfigureAwait(false); }
        string mb = (size / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
        if (size > (target == Target.Discord ? DiscordMaxBytes : NtfyMaxBytes))
        {
            Log.Write($"Alert '{title}': {name} is {mb} MB, too big for {target}; sending text only.");
            return await Post(uri, target, title, $"{message}\n({what} too big to attach: {mb} MB, saved on the PC)", urgent).ConfigureAwait(false);
        }
        try
        {
            using HttpRequestMessage request = new(target == Target.Discord ? HttpMethod.Post : HttpMethod.Put, uri);
            var file = new StreamContent(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan));
            file.Headers.ContentType = new MediaTypeHeaderValue(ContentType(path));
            if (target == Target.Discord)
            {
                string payload = JsonSerializer.Serialize(Discord(title, message, urgent));
                request.Content = new MultipartFormDataContent
                {
                    { new StringContent(payload, Encoding.UTF8, "application/json"), "payload_json" },
                    { file, "files[0]", name },
                };
            }
            else
            {
                request.Content = file;
                request.Headers.Add("Filename", name);
                request.Headers.Add("Title", Header(FullTitle(title)));
                request.Headers.Add("Message", Header(message));
                request.Headers.Add("Priority", urgent ? "urgent" : "default");
                request.Headers.Add("Tags", urgent ? "rotating_light" : "lock");
            }
            using var response = await Uploads.SendAsync(request).ConfigureAwait(false);
            Log.Write($"Alert '{title}' with {name} ({size / 1024} KB) sent: {(int)response.StatusCode}.");
            if (response.IsSuccessStatusCode) return true;
        }
        catch (Exception ex)
        {
            Log.Write($"Alert '{title}' with {name} failed: {ex.GetType().Name}.");
        }
        return await Post(uri, target, title, $"{message}\n({what} didn't upload; saved on the PC)", urgent).ConfigureAwait(false);
    }

    private static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".mp4" => "video/mp4",
        _ => "application/octet-stream",
    };

    private static string Header(string value)
    {
        value = value.Replace("\r\n", "\n").Replace("\n", "\\n");
        return value.All(c => c >= 0x20 && c < 0x7F) ? value : "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) + "?=";
    }
}
