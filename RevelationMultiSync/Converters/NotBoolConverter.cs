using Microsoft.UI.Xaml.Data;

namespace RevelationMultiSync;

/// <summary>XAML value converter: inverts a bool (true &lt;-&gt; false). Used to drive IsEnabled
/// from a "busy" flag.</summary>
public sealed class NotBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => value is bool b ? !b : false;
}
