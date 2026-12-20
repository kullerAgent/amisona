using System.IO;
using Amisona.Core;
using Microsoft.Win32;

namespace Amisona.App.Startup;

/// <summary>"Start with Windows" (spec 6.8).</summary>
public interface IAutostart
{
    /// <summary>Turns autostart on or off for this exe. False when the setting couldn't be written.</summary>
    bool SetEnabled(bool enabled);
}

/// <summary>
/// Autostart through the current user's Run key: value "Amisona" = "&lt;exe&gt;" --minimized. Turning it on again
/// rewrites the path, so a moved exe keeps starting. It also removes the old version's value, so Windows starts only
/// this version. Turning it off never touches the old version's value.
/// </summary>
public sealed class RegistryAutostart(string runKeyPath, string valueName, string oldValueName, string exePath) : IAutostart
{
    public const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal string RunKeyPath { get; } = runKeyPath;

    internal string ValueName { get; } = valueName;

    internal string OldValueName { get; } = oldValueName;

    public string Command => $"\"{exePath}\" {StartupOptions.MinimizedSwitch}";

    /// <summary>The real Run key, with this exe. Tests must never read or write through it.</summary>
    public static RegistryAutostart ForThisApp() => new(WindowsRunKey, "Amisona", OldName.RunValue, Environment.ProcessPath!);

    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is string;
        }
    }

    /// <summary>
    /// Whether Windows starts both versions at sign-in. That happens when someone went back to the old version: it
    /// writes its value again when it starts, while this version's is still there. The one used last goes first, so at
    /// sign-in this version should close and leave it to the old one. False if the old exe is gone, so that one of them
    /// still starts. This only reads the Run key.
    /// </summary>
    public bool OldVersionStartsInstead
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
                return key?.GetValue(ValueName) is string
                    && key.GetValue(OldValueName) is string oldCommand
                    && File.Exists(QuotedExe(oldCommand));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                return false;
            }
        }
    }

    public bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (enabled)
            {
                // This version's value first: if that fails, Windows still starts the old version.
                key.SetValue(ValueName, Command, RegistryValueKind.String);
                key.DeleteValue(OldValueName, throwOnMissingValue: false);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return false;
        }
    }

    /// <summary>The exe in a command like the ones both versions write, where it is in quotes; otherwise null.</summary>
    private static string? QuotedExe(string command)
    {
        var parts = command.Split('"');
        return parts.Length >= 3 && parts[0].Length == 0 ? parts[1] : null;
    }
}
