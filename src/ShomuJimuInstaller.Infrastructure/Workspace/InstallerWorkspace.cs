using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ShomuJimuInstaller.Infrastructure.Workspace;

public sealed record WorkspacePaths(
    string Root,
    string Incoming,
    string Archive,
    string Quarantine,
    string State,
    string Backup,
    string Logs,
    string Reports,
    string Work);

public static class InstallerWorkspace
{
  public static WorkspacePaths Create(string root, bool applyWindowsAcl = true)
  {
    var fullRoot = Path.GetFullPath(root);
    var paths = new WorkspacePaths(
        fullRoot,
        Path.Combine(fullRoot, "packages", "incoming"),
        Path.Combine(fullRoot, "packages", "archive"),
        Path.Combine(fullRoot, "packages", "quarantine"),
        Path.Combine(fullRoot, "state"),
        Path.Combine(fullRoot, "backup"),
        Path.Combine(fullRoot, "logs"),
        Path.Combine(fullRoot, "reports"),
        Path.Combine(fullRoot, ".work"));

    foreach (var path in new[] { paths.Incoming, paths.Archive, paths.Quarantine, paths.State, paths.Backup, paths.Logs, paths.Reports, paths.Work })
      Directory.CreateDirectory(path);

    if (applyWindowsAcl && OperatingSystem.IsWindows()) ApplyRestrictedAcl(paths);
    return paths;
  }

  [SupportedOSPlatform("windows")]
  private static void ApplyRestrictedAcl(WorkspacePaths paths)
  {
    foreach (var path in new[] { paths.Archive, paths.Quarantine, paths.State, paths.Backup, paths.Logs, paths.Reports, paths.Work })
    {
      var security = new DirectorySecurity();
      security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
      var inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
      security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
          FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
      security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
          FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
      new DirectoryInfo(path).SetAccessControl(security);
    }
  }
}
