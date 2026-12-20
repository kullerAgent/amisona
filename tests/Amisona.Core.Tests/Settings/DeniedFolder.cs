using System.Security.AccessControl;
using System.Security.Principal;

namespace Amisona.Core.Tests.Settings;

/// <summary>
/// Until disposed, Windows doesn't let this user list <paramref name="path"/> or read the files in it. They can still be
/// written, and File.Exists says false for them, as if they weren't there. Only for a test's own temp folder.
/// </summary>
internal sealed class DeniedFolder : IDisposable
{
    private readonly DirectoryInfo folder;
    private readonly FileSystemAccessRule rule = new(
        WindowsIdentity.GetCurrent().User!,
        FileSystemRights.ReadData | FileSystemRights.ReadAttributes,
        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
        PropagationFlags.None,
        AccessControlType.Deny);

    public DeniedFolder(string path)
    {
        folder = new DirectoryInfo(path);
        var security = folder.GetAccessControl(AccessControlSections.Access);
        security.AddAccessRule(rule);
        folder.SetAccessControl(security);
    }

    public void Dispose()
    {
        var security = folder.GetAccessControl(AccessControlSections.Access);
        security.RemoveAccessRuleSpecific(rule);
        folder.SetAccessControl(security);
    }
}
