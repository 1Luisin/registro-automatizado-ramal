using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace SCMJF.Telefonia.App.Services;

public static class DialogWindowPlacement
{
    public static void FitAndCenterOnOwner(
        Window window,
        Size preferredSize,
        Size preferredMinimumSize,
        double workAreaMargin = 8)
    {
        ArgumentNullException.ThrowIfNull(window);
        ValidateMinimumSize(preferredMinimumSize);

        var bounds = WindowBoundsCalculator.CenterWithinWorkingArea(
            preferredSize,
            GetOwnerMonitorWorkArea(window),
            workAreaMargin);

        window.MinWidth = Math.Min(preferredMinimumSize.Width, bounds.Width);
        window.MinHeight = Math.Min(preferredMinimumSize.Height, bounds.Height);
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        window.Left = bounds.Left;
        window.Top = bounds.Top;
    }

    private static Rect GetOwnerMonitorWorkArea(Window window)
    {
        var windowHandle = new WindowInteropHelper(window).Handle;
        if (windowHandle == IntPtr.Zero)
        {
            return SystemParameters.WorkArea;
        }

        var ownerHandle = window.Owner is null
            ? IntPtr.Zero
            : new WindowInteropHelper(window.Owner).Handle;
        var referenceHandle = ownerHandle == IntPtr.Zero ? windowHandle : ownerHandle;
        var screen = Forms.Screen.FromHandle(referenceHandle);
        var compositionTarget = HwndSource.FromHwnd(windowHandle)?.CompositionTarget;
        if (compositionTarget is null)
        {
            return SystemParameters.WorkArea;
        }

        var fromDevice = compositionTarget.TransformFromDevice;
        var topLeft = fromDevice.Transform(new Point(
            screen.WorkingArea.Left,
            screen.WorkingArea.Top));
        var bottomRight = fromDevice.Transform(new Point(
            screen.WorkingArea.Right,
            screen.WorkingArea.Bottom));
        return new Rect(topLeft, bottomRight);
    }

    private static void ValidateMinimumSize(Size size)
    {
        if (!double.IsFinite(size.Width) || !double.IsFinite(size.Height) ||
            size.Width <= 0 || size.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size));
        }
    }
}
