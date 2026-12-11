using System.IO;
using System.Windows.Media.Imaging;
using Vigil.Core;

namespace Vigil.Views;

internal static class Thumbnail
{
    private static readonly Dictionary<string, (DateTime When, BitmapSource? Picture)> seen = [];

    internal static BitmapSource? Small(string? name) => AlarmFiles.Picture(name) is { } file && !AlarmFiles.IsVideo(file) ? Open(file) : null;

    internal static BitmapSource? Open(string file, int width = 640)
    {
        try
        {
            var when = File.GetLastWriteTimeUtc(file);
            if (seen.TryGetValue(file, out var had) && had.When == when) return had.Picture;
            BitmapImage? picture = new();
            try
            {
                picture.BeginInit();
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.CreateOptions = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.IgnoreImageCache;
                picture.DecodePixelWidth = width;
                picture.UriSource = new Uri(file);
                picture.EndInit();
                picture.Freeze();
            }
            catch (Exception ex)
            {
                Log.Write("Picture: " + ex.GetType().Name);
                picture = null;
            }
            seen[file] = (when, picture);
            return picture;
        }
        catch (IOException) { return null; }
    }
}
