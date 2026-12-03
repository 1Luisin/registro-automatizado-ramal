using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace SCMJF.Telefonia.App.Services;

public sealed class ThemeService
{
    private static readonly (string Key, string Light, string Dark)[] Palette =
    [
        ("AppBackgroundBrush", "#F2F5F8", "#0E1720"),
        ("SurfaceBrush", "#FFFFFFFF", "#182630"),
        ("BorderBrush", "#CBD4DA", "#344652"),
        ("TextPrimaryBrush", "#10212D", "#F5F8FA"),
        ("TextSecondaryBrush", "#465966", "#C3CDD4"),
        ("InstitutionalBlueBrush", "#087A9F", "#5CC2EE"),
        ("AccentForegroundBrush", "#087A9F", "#5CC2EE"),
        ("AccentHoverBrush", "#06658A", "#79D3F7"),
        ("AccentPressedBrush", "#064A70", "#3CA8D4"),
        ("PrimaryActionBrush", "#075985", "#075985"),
        ("DangerActionBrush", "#B4232D", "#A91F2A"),
        ("ActionTextBrush", "#FFFFFFFF", "#FFFFFFFF"),
        ("SuccessBrush", "#137A4B", "#52D397"),
        ("DangerBrush", "#B4232D", "#FF7B83"),
        ("WarningBrush", "#8A5200", "#F4BF56"),
        ("FocusRingBrush", "#087A9F", "#67CDF5"),
        ("InfoSurfaceBrush", "#26087A9F", "#335CC2EE"),
        ("SuccessSurfaceBrush", "#26137A4B", "#2E52D397"),
        ("DangerSurfaceBrush", "#26B4232D", "#2EFF7B83"),
        ("WarningSurfaceBrush", "#268A5200", "#2EF4BF56"),
        ("InteractionOverlayBrush", "#18087A9F", "#305CC2EE"),
        ("PressedOverlayBrush", "#26000000", "#2EFFFFFF"),
        ("TextSelectionBrush", "#800E749F", "#AA1D6F91"),
        ("DarkBlueBrush", "#0B2638", "#0B2638"),
        ("SidebarBrush", "#0B2638", "#0B2638"),
        ("SidebarHoverBrush", "#173D54", "#173D54"),
        ("SidebarSelectedBrush", "#096A9D", "#096A9D"),
        ("SidebarTextBrush", "#FFFFFFFF", "#FFFFFFFF"),
        ("SidebarSelectedTextBrush", "#FFFFFFFF", "#FFFFFFFF"),
        ("SidebarMutedTextBrush", "#C6DCE8", "#C6DCE8")
    ];

    public void Apply(string theme)
    {
        var useDark = theme.Equals("Escuro", StringComparison.OrdinalIgnoreCase) ||
                      (theme.Equals("System", StringComparison.OrdinalIgnoreCase) && SystemUsesDarkTheme());
        var resources = Application.Current.Resources;
        if (SystemParameters.HighContrast)
        {
            ApplyHighContrast(resources);
            return;
        }

        foreach (var (key, light, dark) in Palette)
        {
            resources[key] = Brush(useDark ? dark : light);
        }
    }

    private static void ApplyHighContrast(ResourceDictionary resources)
    {
        resources["AppBackgroundBrush"] = SystemColors.WindowBrush;
        resources["SurfaceBrush"] = SystemColors.WindowBrush;
        resources["BorderBrush"] = SystemColors.WindowTextBrush;
        resources["TextPrimaryBrush"] = SystemColors.WindowTextBrush;
        resources["TextSecondaryBrush"] = SystemColors.GrayTextBrush;
        resources["InstitutionalBlueBrush"] = SystemColors.HighlightBrush;
        resources["AccentForegroundBrush"] = SystemColors.HighlightBrush;
        resources["AccentHoverBrush"] = SystemColors.HighlightBrush;
        resources["AccentPressedBrush"] = SystemColors.HighlightBrush;
        resources["PrimaryActionBrush"] = SystemColors.HighlightBrush;
        resources["DangerActionBrush"] = SystemColors.HighlightBrush;
        resources["ActionTextBrush"] = SystemColors.HighlightTextBrush;
        resources["SuccessBrush"] = SystemColors.WindowTextBrush;
        resources["DangerBrush"] = SystemColors.WindowTextBrush;
        resources["WarningBrush"] = SystemColors.WindowTextBrush;
        resources["FocusRingBrush"] = SystemColors.HighlightBrush;
        resources["InfoSurfaceBrush"] = SystemColors.ControlBrush;
        resources["SuccessSurfaceBrush"] = SystemColors.ControlBrush;
        resources["DangerSurfaceBrush"] = SystemColors.ControlBrush;
        resources["WarningSurfaceBrush"] = SystemColors.ControlBrush;
        resources["InteractionOverlayBrush"] = Brushes.Transparent;
        resources["PressedOverlayBrush"] = Brushes.Transparent;
        resources["TextSelectionBrush"] = SystemColors.HighlightBrush;
        resources["DarkBlueBrush"] = SystemColors.WindowBrush;
        resources["SidebarBrush"] = SystemColors.WindowBrush;
        resources["SidebarHoverBrush"] = SystemColors.ControlBrush;
        resources["SidebarSelectedBrush"] = SystemColors.HighlightBrush;
        resources["SidebarTextBrush"] = SystemColors.WindowTextBrush;
        resources["SidebarSelectedTextBrush"] = SystemColors.HighlightTextBrush;
        resources["SidebarMutedTextBrush"] = SystemColors.GrayTextBrush;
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
