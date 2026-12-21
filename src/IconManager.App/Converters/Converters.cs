using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace IconManager.App.Converters;

/// <summary>bool → Visibility (с возможностью инверсии).</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var flag = value is bool b && b;
        if (Invert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        var visible = value is Visibility v && v == Visibility.Visible;
        return Invert ? !visible : visible;
    }
}

/// <summary>true → false, false → true.</summary>
public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) => !(value is bool b && b);

    public object ConvertBack(object value, Type targetType, object parameter, string language) => !(value is bool b && b);
}

/// <summary>Строка пустая/не заданная → Collapsed, иначе Visible (или наоборот при Invert).</summary>
public sealed class StringToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var hasText = value is string s && !string.IsNullOrWhiteSpace(s);
        if (Invert)
        {
            hasText = !hasText;
        }

        return hasText ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) => throw new NotSupportedException();
}
