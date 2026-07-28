using System.Windows;

namespace SCMJF.Telefonia.App.Services;

public static class WindowBoundsCalculator
{
    public static Rect CenterWithinWorkingArea(
        Size preferredSize,
        Rect workingArea,
        double margin)
    {
        ValidateSize(preferredSize, nameof(preferredSize));
        var usableArea = CreateUsableArea(workingArea, margin);
        var width = Math.Min(preferredSize.Width, usableArea.Width);
        var height = Math.Min(preferredSize.Height, usableArea.Height);

        return new Rect(
            usableArea.Left + ((usableArea.Width - width) / 2),
            usableArea.Top + ((usableArea.Height - height) / 2),
            width,
            height);
    }

    public static Rect ClampToWorkingArea(
        Rect bounds,
        Rect workingArea,
        double margin)
    {
        ValidateRect(bounds, nameof(bounds));
        var usableArea = CreateUsableArea(workingArea, margin);
        var width = Math.Min(bounds.Width, usableArea.Width);
        var height = Math.Min(bounds.Height, usableArea.Height);
        var left = Math.Clamp(bounds.Left, usableArea.Left, usableArea.Right - width);
        var top = Math.Clamp(bounds.Top, usableArea.Top, usableArea.Bottom - height);
        return new Rect(left, top, width, height);
    }

    private static Rect CreateUsableArea(Rect workingArea, double margin)
    {
        ValidateRect(workingArea, nameof(workingArea));
        if (!double.IsFinite(margin) || margin < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(margin));
        }

        var horizontalMargin = Math.Min(margin, Math.Max(0, (workingArea.Width - 1) / 2));
        var verticalMargin = Math.Min(margin, Math.Max(0, (workingArea.Height - 1) / 2));
        return new Rect(
            workingArea.Left + horizontalMargin,
            workingArea.Top + verticalMargin,
            Math.Max(1, workingArea.Width - (2 * horizontalMargin)),
            Math.Max(1, workingArea.Height - (2 * verticalMargin)));
    }

    private static void ValidateSize(Size size, string parameterName)
    {
        if (!double.IsFinite(size.Width) || !double.IsFinite(size.Height) ||
            size.Width <= 0 || size.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(parameterName);
        }
    }

    private static void ValidateRect(Rect rect, string parameterName)
    {
        if (rect.IsEmpty ||
            !double.IsFinite(rect.Left) || !double.IsFinite(rect.Top) ||
            !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) ||
            rect.Width <= 0 || rect.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(parameterName);
        }
    }
}
