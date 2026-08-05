using System.IO.Compression;
using System.Security.Cryptography;

namespace ShomuJimuInstaller.Infrastructure.Adapters;

public sealed record SqlPhaseInspection(string Phase, IReadOnlyList<string> Scripts);

public sealed record LegacyInitialInspection(
    string StandaloneArchive,
    string StandaloneRootEntry,
    string ConfigurationEntry,
    string ConfigurationSha256,
    IReadOnlyList<string> ConfigurationKeys,
    IReadOnlyDictionary<string, string> DetectedParameters,
    IReadOnlyList<string> ServiceNames,
    string SuiteInstallEntry,
    string SuiteStartEntry,
    string SuiteStopEntry,
    string SuiteUninstallEntry,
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

    var configuration = RequiredSingleEntry(entries, "bin/kernel/config.ini");
    var install = RequiredSingleEntry(entries, "bin/standalone/suite.install.ps1");
    var start = RequiredSingleEntry(entries, "bin/standalone/suite.start.ps1");
    var stop = RequiredSingleEntry(entries, "bin/standalone/suite.stop.ps1");
    var uninstall = RequiredSingleEntry(entries, "bin/standalone/suite.uninstall.ps1");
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

    var configEntry = archive.Entries.Single(entry =>
        string.Equals(Normalize(entry.FullName), configuration, StringComparison.OrdinalIgnoreCase));
    var configurationValues = ReadIni(configEntry);
    var configurationSha256 = HashEntry(configEntry);
    var requiredConfigurationKeys = new[]
    {
      "MINIO_HOST", "MINIO_PORT", "MINIO_ROOT_USER", "MINIO_ROOT_PASSWORD", "MINIO_CONSOLE_PORT", "MINIO_STORAGE",
      "REDIS_HOST", "REDIS_PORT", "REDIS_PASSWORD", "POSTGRESQL_HOST", "POSTGRESQL_PORT", "POSTGRESQL_USER",
      "POSTGRESQL_PASS", "POSTGRESQL_DATABASE_TENANT", "POSTGRESQL_DATABASE_OHR", "OHR_DATA_DIR",
      "OHR_HOST_ADDRESS", "OHR_SERVICE_PORT", "PRO_FILE"
    };
    var missingConfigurationKeys = requiredConfigurationKeys.Where(key => !configurationValues.ContainsKey(key)).ToList();
    if (missingConfigurationKeys.Count > 0)
      throw new LegacyPackageInspectionException($"config.ini に必須キーがありません: {string.Join(", ", missingConfigurationKeys)}");
    var safeParameters = configurationValues
        .Where(item => !IsSecretKey(item.Key))
        .ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
    var standaloneRootEntry = install[..^"bin/standalone/suite.install.ps1".Length].TrimEnd('/');
    var serviceNames = DetectServiceNames(archive);

    return new LegacyInitialInspection(
        Normalize(Path.GetRelativePath(root, archivePath)), standaloneRootEntry, configuration, configurationSha256,
        configurationValues.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList(), safeParameters, serviceNames,
        install, start, stop, uninstall, upgrade, task,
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

  private static Dictionary<string, string> ReadIni(ZipArchiveEntry entry)
  {
    using var stream = entry.Open();
    using var reader = new StreamReader(stream);
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    while (reader.ReadLine() is { } line)
    {
      var trimmed = line.Trim();
      if (trimmed.Length == 0 || trimmed.StartsWith(';') || trimmed.StartsWith('#') || trimmed.StartsWith('[')) continue;
      var separator = trimmed.IndexOf('=');
      if (separator <= 0) continue;
      result[trimmed[..separator].Trim()] = trimmed[(separator + 1)..].Trim();
    }
    return result;
  }

  private static bool IsSecretKey(string key) =>
      key.Contains("PASS", StringComparison.OrdinalIgnoreCase)
      || key.Contains("SECRET", StringComparison.OrdinalIgnoreCase)
      || key.Contains("TOKEN", StringComparison.OrdinalIgnoreCase);

  private static string HashEntry(ZipArchiveEntry entry)
  {
    using var content = entry.Open();
    return Convert.ToHexString(SHA256.HashData(content));
  }

  private static IReadOnlyList<string> DetectServiceNames(ZipArchive archive)
  {
    var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
      "ohr-mid-minio", "ohr-mid-redis", "ohr-nginx"
    };
    var package = archive.Entries.Single(entry =>
        Normalize(entry.FullName).EndsWith("software/package.zip", StringComparison.OrdinalIgnoreCase));
    using var packageStream = package.Open();
    using var packageArchive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: false);
    foreach (var jar in packageArchive.Entries.Where(entry => entry.Name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)))
    {
      var name = Path.GetFileNameWithoutExtension(jar.Name);
      if (name.StartsWith("ohr-", StringComparison.OrdinalIgnoreCase)) name = name[4..];
      result.Add($"ohr-{name.ToLowerInvariant()}");
    }
    return result.Order(StringComparer.OrdinalIgnoreCase).ToList();
  }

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
