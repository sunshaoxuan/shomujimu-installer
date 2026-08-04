using System.Text.Json;

namespace PhrInstaller.Infrastructure.Migration;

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
    return new LegacyEnvironmentCandidate(root, productVersion, releaseSequence, configuration, legacyPackages.Distinct().ToList(), evidence);
  }

  private static IEnumerable<string> FindRecordFiles(string root, string name)
  {
    var candidates = new[] { Path.Combine(root, name), Path.Combine(root, "backup", name), Path.Combine(Path.GetDirectoryName(root) ?? root, name) };
    return candidates.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists);
  }
}
