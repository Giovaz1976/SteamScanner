using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace SteamScanner.Views;

/// <summary>Colors the "fits in destination" message: green when it fits, red when it doesn't, gray when unknown.</summary>
public sealed class FitsToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        true => Brushes.SeaGreen,
        false => Brushes.Firebrick,
        _ => Brushes.Gray,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
