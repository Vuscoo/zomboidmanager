using System.Runtime.InteropServices;

namespace ZomboidManager;

/// <summary>
/// Forces the native window frame into dark mode and, on Windows 11, tints the
/// caption, border and title text to the app theme. Older Windows builds simply
/// keep the standard dark frame; every call is best-effort.
/// </summary>
internal static class DarkTitleBar
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    public static void Apply(Form form)
    {
        try
        {
            IntPtr hwnd = form.Handle;

            int enabled = 1;
            if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));

            // Caption tinting exists on Windows 11; failures on older builds are harmless.
            int caption = ColorTranslator.ToWin32(AppTheme.BackgroundDark);
            DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref caption, sizeof(int));

            int border = ColorTranslator.ToWin32(AppTheme.BorderColor);
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));

            int text = ColorTranslator.ToWin32(AppTheme.TextPrimary);
            DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
        }
        catch
        {
            // Best-effort only: unsupported builds keep the default frame.
        }
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
