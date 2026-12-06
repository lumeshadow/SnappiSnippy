using Microsoft.Win32;

namespace SnappiSnippy.Services;

/// <summary>Registers/unregisters the app in HKCU\...\Run so it starts with Windows.</summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SnappiSnippy";

    public static void Apply(bool enabled)
    {
#if DEBUG
        // Debug builds sit in bin\Debug and are rebuilt or deleted all the time: never point the Windows
        // startup entry at one. Only Release / published builds register themselves.
        return;
#else
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;

        if (enabled && Environment.ProcessPath is { } exe)
            key.SetValue(ValueName, $"\"{exe}\"");
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
#endif
    }
}
