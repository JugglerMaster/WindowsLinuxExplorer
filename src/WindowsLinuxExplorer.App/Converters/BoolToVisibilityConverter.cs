using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace WindowsLinuxExplorer.App.Converters;

/// <summary>Shows an element when the bound <see cref="bool"/> is true.</summary>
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
        var visible = value is Visibility.Visible;
        return Invert ? !visible : visible;
    }
}
