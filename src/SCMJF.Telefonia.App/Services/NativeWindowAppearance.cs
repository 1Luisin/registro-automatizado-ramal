using System.Runtime.InteropServices;

namespace SCMJF.Telefonia.App.Services;

internal static class NativeWindowAppearance
{
    private const int WindowCornerPreference = 33;
    private const int WindowBorderColor = 34;
    private const int RoundCornerPreference = 2;
    private const int ColorNone = unchecked((int)0xFFFFFFFE);

    internal static void ApplyMainWindowShadow(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero ||
            DwmIsCompositionEnabled(out var compositionEnabled) < 0 ||
            !compositionEnabled)
        {
            return;
        }

        var borderColor = ColorNone;
        _ = DwmSetWindowAttribute(
            windowHandle,
            WindowBorderColor,
            ref borderColor,
            sizeof(int));

        var cornerPreference = RoundCornerPreference;
        _ = DwmSetWindowAttribute(
            windowHandle,
            WindowCornerPreference,
            ref cornerPreference,
            sizeof(int));

        // Um pixel de frame estendido mantém a sombra nativa do DWM sem desenhar
        // a antiga linha clara dentro do conteúdo do aplicativo.
        var margins = new DwmMargins(1, 1, 1, 1);
        _ = DwmExtendFrameIntoClientArea(windowHandle, ref margins);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmIsCompositionEnabled(
        [MarshalAs(UnmanagedType.Bool)] out bool enabled);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr windowHandle,
        int attribute,
        ref int attributeValue,
        int attributeSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(
        IntPtr windowHandle,
        ref DwmMargins margins);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct DwmMargins(
        int Left,
        int Right,
        int Top,
        int Bottom);
}
