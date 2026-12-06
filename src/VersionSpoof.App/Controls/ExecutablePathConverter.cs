using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;

namespace VersionSpoof.App.Controls;

public sealed class ExecutablePathConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var path = value as string ?? string.Empty;
        return parameter switch
        {
            "Missing" when Path.IsPathFullyQualified(path) && !File.Exists(path) => Visibility.Visible,
            "FullPath" when Path.IsPathFullyQualified(path) => Visibility.Visible,
            "Missing" or "FullPath" => Visibility.Collapsed,
            _ => Path.GetFileName(path)
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
