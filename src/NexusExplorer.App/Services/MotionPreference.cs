using System.Runtime.InteropServices;

namespace NexusExplorer.App.Services;

/// <summary>Reads whether the user wants interface animations.</summary>
internal static class MotionPreference
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    public static bool AnimationsEnabled()
    {
        if (!OperatingSystem.IsWindows()) return true;
        return !SystemParametersInfo(SpiGetClientAreaAnimation, 0, out var enabled, 0) || enabled;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(
        uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);
}
