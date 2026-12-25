using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Workbench.App.Services;

namespace Workbench.App;

public sealed class BoolVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (string.Equals(parameter as string, "Invert", StringComparison.OrdinalIgnoreCase))
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class NoteColorBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var index = value is int i ? i : 0;
        var kind = (parameter as string)?.ToLowerInvariant();
        return kind switch
        {
            "accent" => NotePalettes.GetAccentBrush(index),
            "ink" => NotePalettes.GetInkBrush(index),
            "inksoft" => NotePalettes.GetInkSoftBrush(index),
            _ => NotePalettes.GetBackgroundBrush(index),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public sealed class EmptyTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var text = value as string;
        return string.IsNullOrWhiteSpace(text) ? (parameter as string ?? string.Empty) : text;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}
