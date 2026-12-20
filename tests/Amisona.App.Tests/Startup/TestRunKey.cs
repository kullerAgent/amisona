using Microsoft.Win32;

namespace Amisona.App.Tests.Startup;

/// <summary>
/// Stands in for Windows' Run key: a throwaway key under the current user's Software key, never the real one, removed
/// afterwards. Test classes that use it share <see cref="Collection"/>, so they run one at a time and one can't
/// remove the shared root while another is adding to it.
/// </summary>
internal sealed class TestRunKey : IDisposable
{
    public const string Collection = "Test Run key";
    private const string Root = @"Software\Amisona.Tests";

    public string KeyPath { get; } = Root + @"\" + Guid.NewGuid().ToString("N");

    /// <summary>The names of the values in it; empty when the key doesn't exist.</summary>
    public string[] Names
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValueNames().Order().ToArray() ?? [];
        }
    }

    public object? this[string valueName]
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(valueName);
        }
    }

    public void Set(string valueName, object value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        key.SetValue(valueName, value);
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        using var root = Registry.CurrentUser.OpenSubKey(Root);
        if (root is { SubKeyCount: 0, ValueCount: 0 })
        {
            Registry.CurrentUser.DeleteSubKey(Root, throwOnMissingSubKey: false);
        }
    }
}
