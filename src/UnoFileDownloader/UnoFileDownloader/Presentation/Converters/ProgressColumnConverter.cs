using Microsoft.UI.Xaml.Data;

namespace UnoFileDownloader.Presentation.Converters;

internal sealed class ProgressColumnConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var percent = value is double number ? number : 0;
        return new GridLength(parameter is "Remaining" ? 100 - percent : percent, GridUnitType.Star);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}
