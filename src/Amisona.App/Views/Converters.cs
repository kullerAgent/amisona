using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Amisona.App.Views;

/// <summary>True → Visible, false → Collapsed; the other way round with <see cref="Invert"/>.</summary>
public sealed class BoolToVisibility : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool flag && flag != Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>A non-empty string → Visible, anything else → Collapsed.</summary>
public sealed class TextToVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>True → false and back.</summary>
public sealed class Not : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

/// <summary>
/// A switch knob's place (addendum 2.5): 0 when off; 16 when on, or 12 while pressed, when the knob stretches from 14
/// to 18 px. Values: IsChecked, IsPressed.
/// </summary>
public sealed class KnobOffset : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [true, var pressed, ..] ? (pressed is true ? 12.0 : 16.0) : 0.0;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
