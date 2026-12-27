using Avalonia.Controls;

namespace NexusExplorer.App.Helpers;

/// <summary>
/// Gives windows with custom chrome the standard Windows open, close, minimize and maximize
/// animations. Windows only animates windows that declare a caption, and
/// SystemDecorations="None" removes it. Avalonia still hides the native frame for these windows,
/// so declaring the styles again does not draw a title bar.
/// </summary>
internal static class NativeWindowAnimations
{
    private const uint WsCaption = 0x00C00000;

    // Needed together with the caption: otherwise its fixed frame leaves edges that cannot resize.
    private const uint WsThickFrame = 0x00040000;

    /// <summary>Call it in the window constructor, before the window is shown.</summary>
    public static void Enable(Window window)
    {
        if (!OperatingSystem.IsWindows()) return;

        Win32Properties.AddWindowStylesCallback(
            window,
            static (style, exStyle) => (style | WsCaption | WsThickFrame, exStyle));
    }
}
