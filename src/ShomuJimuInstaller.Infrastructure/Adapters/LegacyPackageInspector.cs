using System.IO.Compression;

namespace ShomuJimuInstaller.Infrastructure.Adapters;

public sealed record SqlPhaseInspection(string Phase, IReadOnlyList<string> Scripts);

public sealed record LegacyInitialInspection(
    string StandaloneArchive,
    string SuiteInstallEntry,
    string SuiteStartEntry,
    string SuiteStopEntry,
    string UpgradeEntry,
    string ScheduledTaskEntry,
    bool HasBackend,
    bool HasWeb,
    IReadOnlyList<SqlPhaseInspection> DataLinkagePhases,
    IReadOnlyList<string> TenantScripts,
    IReadOnlyList<string> OhrScripts);

public sealed record LegacyPatchInspection(
    bool HasBackend,
    bool HasWeb,
    IReadOnlyList<string> OrderedOhrScripts,
    IReadOnlyList<string> OrderedTenantScripts,
    IReadOnlyList<string> OrderedDataLinkageScripts);

public sealed class LegacyPackageInspectionException(string message) : Exception(message);

public static class LegacyPackageInspector
{
  private static readonly string[] InitialSqlPhases =
  [
    "Sequence", "Function", "Table", "Extension", "FDW", "Schema",
    "ForeignTable", "FunctionReapply", "View", "Procedure", "InitialSync"
  ];

  public static LegacyInitialInspection InspectInitial(string sourceRoot)
  {
    var root = Path.GetFullPath(sourceRoot);
    var archivePath = Directory.EnumerateFiles(root, "OneHrStandalone.zip", SearchOption.AllDirectories).SingleOrDefault()
        ?? throw new LegacyPackageInspectionException("OneHrStandalone.zip が一つだけ必要です。");
    using var archive = ZipFile.OpenRead(archivePath);
    var entries = archive.Entries.Select(entry => Normalize(entry.FullName)).ToList();

    var install = RequiredSingleEntry(entries, "bin/standalone/suite.install.ps1");
    var start = RequiredSingleEntry(entries, "bin/standalone/suite.start.ps1");
    var stop = RequiredSingleEntry(entries, "bin/standalone/suite.stop.ps1");
    var upgrade = RequiredSingleEntry(entries, "bin/standalone/package.upgrade.ps1");
    var task = RequiredSingleEntry(entries, "bin/standalone/schedule/win-create-task-job.bat");
    var hasBackend = entries.Any(entry => entry.EndsWith("/software/package.zip", StringComparison.OrdinalIgnoreCase));
    var hasWeb = entries.Any(entry => entry.EndsWith("/software/web.zip", StringComparison.OrdinalIgnoreCase));
    if (!hasBackend || !hasWeb)
      throw new LegacyPackageInspectionException("初期導入アーカイブには package.zip と web.zip が必要です。");

    var linkageRoot = Directory.EnumerateDirectories(root, "データ連携*", SearchOption.AllDirectories).FirstOrDefault();
    var phases = InitialSqlPhases.Select(phase =>
    {
      var sourcePhase = phase == "FunctionReapply" ? "Function" : phase;
      var scripts = linkageRoot is null || phase == "InitialSync"
          ? []
          : EnumerateSql(linkageRoot)
              .Where(path => PathParts(path).Any(part => part.Equals(sourcePhase, StringComparison.OrdinalIgnoreCase)))
              .Select(path => Normalize(Path.GetRelativePath(root, path)))
              .OrderBy(path => path, NaturalPathComparer.Instance)
              .ToList();
      return new SqlPhaseInspection(phase, scripts);
    }).ToList();

    return new LegacyInitialInspection(
        Normalize(Path.GetRelativePath(root, archivePath)), install, start, stop, upgrade, task,
        hasBackend, hasWeb, phases,
        FindSqlUnder(root, "1.tenant", "tenant"),
        FindSqlUnder(root, "2.ohr", "ohr"));
  }

  public static LegacyPatchInspection InspectPatch(string sourceRoot)
  {
    var root = Path.GetFullPath(sourceRoot);
    var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList();
    var hasBackend = files.Any(path => Path.GetFileName(path).Equals("package.zip", StringComparison.OrdinalIgnoreCase));
    var hasWeb = files.Any(path => Path.GetFileName(path).Equals("web.zip", StringComparison.OrdinalIgnoreCase));
    var sql = files.Where(path => Path.GetExtension(path).Equals(".sql", StringComparison.OrdinalIgnoreCase)).ToList();

    var ohr = sql.Where(path => PathParts(path).Any(part => part.Equals("ohr", StringComparison.OrdinalIgnoreCase))).ToList();
    var tenant = sql.Where(path => PathParts(path).Any(part => part.Equals("tenant", StringComparison.OrdinalIgnoreCase)
        || part.Equals("tenante", StringComparison.OrdinalIgnoreCase))).ToList();
    var classified = new HashSet<string>(ohr.Concat(tenant), StringComparer.OrdinalIgnoreCase);
    var linkage = sql.Where(path => !classified.Contains(path)).ToList();
    if (!hasBackend && !hasWeb && sql.Count == 0)
      throw new LegacyPackageInspectionException("パッチには SQL、package.zip、web.zip のいずれかが必要です。");

    return new LegacyPatchInspection(
        hasBackend,
        hasWeb,
        OrderPatchSql(root, ohr),
        OrderPatchSql(root, tenant),
        OrderPatchSql(root, linkage));
  }

  private static IReadOnlyList<string> FindSqlUnder(string root, params string[] directoryNames)
  {
    return EnumerateSql(root)
        .Where(path => PathParts(path).Any(part => directoryNames.Contains(part, StringComparer.OrdinalIgnoreCase)))
        .Select(path => Normalize(Path.GetRelativePath(root, path)))
        .OrderBy(path => path, NaturalPathComparer.Instance)
        .ToList();
  }

  private static IReadOnlyList<string> OrderPatchSql(string root, IEnumerable<string> files) => files
      .OrderBy(path => PatchPriority(path))
      .ThenBy(path => Normalize(Path.GetRelativePath(root, Path.GetDirectoryName(path)!)), NaturalPathComparer.Instance)
      .ThenBy(path => Path.GetFileName(path), NaturalPathComparer.Instance)
      .Select(path => Normalize(Path.GetRelativePath(root, path)))
      .ToList();

  private static int PatchPriority(string path)
  {
    var parts = PathParts(path);
    if (parts.Any(part => part.Equals("ForeignTable", StringComparison.OrdinalIgnoreCase))) return 0;
    if (parts.Any(part => part.Equals("Function", StringComparison.OrdinalIgnoreCase))) return 1;
    if (parts.Any(part => part.Equals("Procedure", StringComparison.OrdinalIgnoreCase))) return 2;
    return 3;
  }

  private static string RequiredSingleEntry(IReadOnlyList<string> entries, string suffix)
  {
    var matches = entries.Where(entry => entry.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)).ToList();
    return matches.Count == 1
        ? matches[0]
        : throw new LegacyPackageInspectionException($"{suffix} が一つだけ必要です。");
  }

  private static IEnumerable<string> EnumerateSql(string root) =>
      Directory.EnumerateFiles(root, "*.sql", SearchOption.AllDirectories);

  private static IEnumerable<string> PathParts(string path) =>
      Normalize(path).Split('/', StringSplitOptions.RemoveEmptyEntries);

  private static string Normalize(string path) => path.Replace('\\', '/').Trim('/');

  private sealed class NaturalPathComparer : IComparer<string>
  {
    public static NaturalPathComparer Instance { get; } = new();

    public int Compare(string? left, string? right)
    {
      if (ReferenceEquals(left, right)) return 0;
      if (left is null) return -1;
      if (right is null) return 1;
      var leftName = Path.GetFileName(left);
      var rightName = Path.GetFileName(right);
      var leftNumber = LeadingNumber(leftName);
      var rightNumber = LeadingNumber(rightName);
      if (leftNumber.HasValue != rightNumber.HasValue) return leftNumber.HasValue ? -1 : 1;
      if (leftNumber.HasValue)
      {
        var numeric = leftNumber.Value.CompareTo(rightNumber!.Value);
        if (numeric != 0) return numeric;
      }
      return StringComparer.OrdinalIgnoreCase.Compare(left, right);
    }

    private static int? LeadingNumber(string value)
    {
      var digits = new string(value.TakeWhile(char.IsDigit).ToArray());
      return int.TryParse(digits, out var parsed) ? parsed : null;
    }
  }
}
