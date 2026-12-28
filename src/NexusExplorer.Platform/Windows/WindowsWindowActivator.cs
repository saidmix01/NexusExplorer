using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace NexusExplorer.Platform.Windows;

/// <summary>
/// Reliably brings an Avalonia window to the foreground on Windows (e.g. when restored
/// from the system tray via a global hotkey).
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsWindowActivator
{
    private const int SW_SHOW = 5;
    private const int SW_RESTORE = 9;

    public static void BringToForeground(IntPtr hwnd, bool isMinimized)
    {
        if (hwnd == IntPtr.Zero) return;

        ShowWindow(hwnd, isMinimized ? SW_RESTORE : SW_SHOW);

        var fgHwnd = GetForegroundWindow();
        if (fgHwnd == hwnd)
        {
            SetForegroundWindow(hwnd);
            return;
        }

        var fgThread = fgHwnd != IntPtr.Zero ? GetWindowThreadProcessId(fgHwnd, IntPtr.Zero) : 0;
        var curThread = GetCurrentThreadId();
        bool attached = false;

        try
        {
            if (fgThread != 0 && fgThread != curThread)
                attached = AttachThreadInput(curThread, fgThread, true);

            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached)
                AttachThreadInput(curThread, fgThread, false);
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
