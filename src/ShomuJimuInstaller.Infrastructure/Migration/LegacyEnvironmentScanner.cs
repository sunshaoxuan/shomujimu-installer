using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace ShomuJimuInstaller.Infrastructure.Migration;

public sealed record MigrationEvidence(string Kind, string Path, string Value, string Confidence);

public sealed record LegacyEnvironmentCandidate(
    string InstallRoot,
    string? ProductVersion,
    string? ReleaseSequence,
    IReadOnlyDictionary<string, string> Configuration,
    IReadOnlyList<Guid> LegacyPackageIds,
    IReadOnlyList<MigrationEvidence> Evidence);

public sealed class LegacyEnvironmentScanner
{
  public async Task<LegacyEnvironmentCandidate> ScanAsync(string installRoot, CancellationToken cancellationToken = default)
  {
    var root = Path.GetFullPath(installRoot);
    var evidence = new List<MigrationEvidence>();
    var configuration = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    string? productVersion = null;
    string? releaseSequence = null;

    var configPath = Path.Combine(root, "bin", "kernel", "config.ini");
    if (File.Exists(configPath))
    {
      foreach (var rawLine in await File.ReadAllLinesAsync(configPath, cancellationToken).ConfigureAwait(false))
      {
        var line = rawLine.Trim();
        if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('[')) continue;
        var separator = line.IndexOf('=');
        if (separator <= 0) continue;
        configuration[line[..separator].Trim()] = line[(separator + 1)..].Trim();
      }
      evidence.Add(new MigrationEvidence("configuration", configPath, $"{configuration.Count} keys", "high"));
    }

    var versionCandidates = new[]
    {
            Path.Combine(root, "version.txt"),
            Path.Combine(Path.GetDirectoryName(root) ?? root, "version.txt")
        };
    foreach (var versionPath in versionCandidates.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists))
    {
      var text = await File.ReadAllTextAsync(versionPath, cancellationToken).ConfigureAwait(false);
      var dateMatch = System.Text.RegularExpressions.Regex.Match(text, @"(?<!\d)(20\d{6})(?!\d)");
      if (dateMatch.Success)
      {
        var date = dateMatch.Groups[1].Value;
        releaseSequence = $"{date[..4]}.{date.Substring(4, 2)}.{date.Substring(6, 2)}.0";
      }
      var versionMatch = System.Text.RegularExpressions.Regex.Match(text, @"(?<!\d)(\d+\.\d+\.\d+)(?!\d)");
      if (versionMatch.Success) productVersion = versionMatch.Groups[1].Value;
      evidence.Add(new MigrationEvidence("version", versionPath, text.Trim(), "medium"));
      break;
    }

    var legacyPackages = new List<Guid>();
    foreach (var recordPath in FindRecordFiles(root, "upgrade_record.json"))
    {
      try
      {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(recordPath, cancellationToken).ConfigureAwait(false));
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
          foreach (var item in document.RootElement.EnumerateArray())
          {
            if (item.TryGetProperty("releaseid", out var releaseId) && Guid.TryParse(releaseId.GetString(), out var parsed))
              legacyPackages.Add(parsed);
          }
        }
        evidence.Add(new MigrationEvidence("upgrade-record", recordPath, $"{legacyPackages.Count} records", "high"));
      }
      catch (JsonException exception)
      {
        evidence.Add(new MigrationEvidence("upgrade-record-error", recordPath, exception.Message, "low"));
      }
    }

    var backupLog = FindRecordFiles(root, "backup_log.json").FirstOrDefault();
    if (backupLog is not null) evidence.Add(new MigrationEvidence("backup-log", backupLog, "found", "high"));
    DiscoverFileVersions(root, evidence);
    DiscoverWindowsServices(root, evidence);
    return new LegacyEnvironmentCandidate(root, productVersion, releaseSequence, configuration, legacyPackages.Distinct().ToList(), evidence);
  }

  private static void DiscoverFileVersions(string root, ICollection<MigrationEvidence> evidence)
  {
    var bin = Path.Combine(root, "bin");
    if (!Directory.Exists(bin)) return;
    foreach (var path in Directory.EnumerateFiles(bin, "*", SearchOption.AllDirectories)
        .Where(path => Path.GetExtension(path) is ".exe" or ".dll")
        .Take(100))
    {
      try
      {
        var version = FileVersionInfo.GetVersionInfo(path).FileVersion;
        if (!string.IsNullOrWhiteSpace(version))
          evidence.Add(new MigrationEvidence("file-version", path, version, "high"));
      }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
      {
        evidence.Add(new MigrationEvidence("file-version-error", path, exception.Message, "low"));
      }
    }
  }

  private static void DiscoverWindowsServices(string root, ICollection<MigrationEvidence> evidence)
  {
    if (!OperatingSystem.IsWindows()) return;
    try
    {
      using var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
      if (services is null) return;
      foreach (var serviceName in services.GetSubKeyNames())
      {
        using var service = services.OpenSubKey(serviceName);
        var imagePath = service?.GetValue("ImagePath") as string;
        if (imagePath?.Contains(root, StringComparison.OrdinalIgnoreCase) == true)
          evidence.Add(new MigrationEvidence("windows-service", serviceName, "registered", "high"));
      }
    }
    catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
    {
      evidence.Add(new MigrationEvidence("windows-service-error", "HKLM/SYSTEM/CurrentControlSet/Services", exception.Message, "low"));
    }
  }

  private static IEnumerable<string> FindRecordFiles(string root, string name)
  {
    var candidates = new[] { Path.Combine(root, name), Path.Combine(root, "backup", name), Path.Combine(Path.GetDirectoryName(root) ?? root, name) };
    return candidates.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists);
  }
}
