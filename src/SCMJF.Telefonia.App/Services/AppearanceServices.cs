using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace SCMJF.Telefonia.App.Services;

public sealed class ThemeService
{
    public void Apply(string theme)
    {
        var useDark = theme.Equals("Escuro", StringComparison.OrdinalIgnoreCase) ||
                      (theme.Equals("System", StringComparison.OrdinalIgnoreCase) && SystemUsesDarkTheme());
        var resources = Application.Current.Resources;
        resources["AppBackgroundBrush"] = Brush(useDark ? "#111820" : "#F5F7FA");
        resources["SurfaceBrush"] = Brush(useDark ? "#18232D" : "#FFFFFFFF");
        resources["BorderBrush"] = Brush(useDark ? "#344552" : "#DCE3E9");
        resources["TextPrimaryBrush"] = Brush(useDark ? "#F4F7FA" : "#18242C");
        resources["TextSecondaryBrush"] = Brush(useDark ? "#B4C0C8" : "#5C6B75");
    }

    private static SolidColorBrush Brush(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }

    private static bool SystemUsesDarkTheme()
    {
        try
        {
            var value = Registry.GetValue(
                "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
                "AppsUseLightTheme", 1);
            return value is int number && number == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

public static class DurationDisplay
{
    private static string _format = "hh:mm:ss";

    public static string FormatMode
    {
        get => Volatile.Read(ref _format);
        set => Volatile.Write(ref _format, value == "compacto" ? "compacto" : "hh:mm:ss");
    }

    public static string Format(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        if (FormatMode == "compacto")
        {
            var hours = (int)value.TotalHours;
            if (hours > 0) return $"{hours}h {value.Minutes}min {value.Seconds}s";
            if (value.Minutes > 0) return $"{value.Minutes}min {value.Seconds}s";
            return $"{value.Seconds}s";
        }

        return $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}";
    }
}

public sealed class DurationDisplayConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is TimeSpan duration ? DurationDisplay.Format(duration) : "00:00:00";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}
