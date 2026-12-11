using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace UnoFileDownloader.Presentation.Converters;

public sealed class FileTypeBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Archive = Brush(0x715577);
    private static readonly SolidColorBrush Image = Brush(0x485C7D);
    private static readonly SolidColorBrush Config = Brush(0x526963);
    private static readonly SolidColorBrush Program = Brush(0x3F6770);
    private static readonly SolidColorBrush Document = Brush(0x80556A);
    private static readonly SolidColorBrush Default = Brush(0x585168);

    public object Convert(object value, Type targetType, object parameter, string language) =>
        Path.GetExtension(value as string)?.ToLowerInvariant() switch
        {
            ".zip" or ".7z" or ".rar" or ".gz" => Archive,
            ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".svg" => Image,
            ".ini" or ".cfg" or ".json" or ".yaml" or ".toml" or ".xml" => Config,
            ".exe" or ".msi" or ".dmg" or ".deb" => Program,
            ".pdf" or ".txt" or ".docx" => Document,
            _ => Default,
        };

    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();

    private static SolidColorBrush Brush(int rgb) => new(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
}
