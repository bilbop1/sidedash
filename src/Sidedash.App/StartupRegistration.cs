using Microsoft.Win32;

namespace Sidedash.App;

/// <summary>"Start with Windows": the <c>Sidedash</c> value under HKCU\Software\Microsoft\Windows\CurrentVersion\Run.</summary>
internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Sidedash";
    private const string ExeName = "Sidedash.exe";

    /// <summary>This process's exe (the apphost), e.g. <c>…\Sidedash.exe</c>.</summary>
    public static string ExePath => Application.ExecutablePath;

    /// <summary>True when the Run value exists and points at this exe (a stale path from another build counts as off).</summary>
    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string s &&
                   string.Equals(s.Trim().Trim('"'), ExePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Enable(string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(ValueName, $"\"{exePath}\"", RegistryValueKind.String);
    }

    public static void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>The tray's "Start with Windows" click: flips the value for this exe and returns the new state.</summary>
    public static bool Toggle()
    {
        try
        {
            if (IsEnabled)
            {
                Disable();
            }
            else if (!string.Equals(Path.GetFileName(ExePath), ExeName, StringComparison.OrdinalIgnoreCase))
            {
                // e.g. launched as "dotnet Sidedash.dll": registering dotnet.exe would start the wrong thing.
                Log.Error($"start with Windows: not registering, this process is {Path.GetFileName(ExePath)}, not {ExeName}");
                return IsEnabled;
            }
            else
            {
                Enable(ExePath);
            }
            Log.Info($"start with Windows: {(IsEnabled ? "on" : "off")}");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("start with Windows: registry write failed", ex);
        }
        return IsEnabled;
    }
}
