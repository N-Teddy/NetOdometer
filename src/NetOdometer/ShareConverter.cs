using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace NetOdometer;

/// <summary>Turns a share from 0 to 1 into a column width; with the parameter "rest", the remainder.</summary>
public sealed class ShareConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture) =>
        new GridLength(parameter is "rest" ? 1 - (double)value : (double)value, GridUnitType.Star);

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
