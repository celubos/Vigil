using System.IO;

namespace Vigil.Core;

internal sealed record SavePlace(string Name, string Folder, string About);

internal static class SavePlaces
{
    internal const string Subfolder = "Vigil recordings";
    private const string Uploads = "Uploads by itself. If the PC shuts down first, it finishes the next time it's on.";

    internal static List<SavePlace> Find()
    {
        var found = new List<SavePlace>();
        void Add(string name, string? folder, string about)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
            string into = Path.Combine(folder, Subfolder);
            if (found.All(p => !string.Equals(p.Folder, into, StringComparison.OrdinalIgnoreCase))) found.Add(new SavePlace(name, into, about));
        }
        try
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady) continue;
                    string my = Path.Combine(drive.Name, "My Drive");
                    if (drive.VolumeLabel.Contains("Google Drive", StringComparison.OrdinalIgnoreCase) || Directory.Exists(my)) Add("Google Drive", Directory.Exists(my) ? my : drive.Name, Uploads);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            Add("Google Drive", Path.Combine(home, "Google Drive", "My Drive"), Uploads);
            Add("Google Drive", Path.Combine(home, "My Drive"), Uploads);
            Add("OneDrive", Environment.GetEnvironmentVariable("OneDrive"), Uploads);
            Add("OneDrive", Environment.GetEnvironmentVariable("OneDriveCommercial"), Uploads);
            Add("Dropbox", Path.Combine(home, "Dropbox"), Uploads);
            string windows = Path.GetPathRoot(Environment.SystemDirectory) ?? "";
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Network)) continue;
                    if (string.Equals(drive.Name, windows, StringComparison.OrdinalIgnoreCase) || Directory.Exists(Path.Combine(drive.Name, "My Drive"))) continue;
                    string letter = drive.Name.TrimEnd('\\');
                    Add(drive.VolumeLabel.Length > 0 ? $"{drive.VolumeLabel} ({letter})" : $"Drive {letter}", drive.Name,
                        drive.DriveType == DriveType.Removable ? "Only while it's plugged in." : "");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) { Log.Write("Looking for places to save: " + ex.GetType().Name); }
        return found;
    }

    internal const string GoogleDriveDownload = "https://www.google.com/drive/download/";

    internal static string? Problem(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string probe = Path.Combine(folder, "vigil-" + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) { return "Vigil can't save there. " + ex.Message; }
    }
}
