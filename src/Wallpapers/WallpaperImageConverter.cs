using System.Globalization;
using System.Security;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace DaywardGallery.Wallpapers;

internal sealed class WallpaperImageConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (parameter is string width && int.TryParse(width, CultureInfo.InvariantCulture, out var pixels))
            {
                image.DecodePixelWidth = pixels;
            }

            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or FileFormatException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or SecurityException)
        {
            return null;
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
