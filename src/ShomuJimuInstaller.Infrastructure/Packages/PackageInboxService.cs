using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Presentation;
using ShomuJimuInstaller.Infrastructure.Logging;

namespace ShomuJimuInstaller.Infrastructure.Packages;

public enum PackageIntakeState
{
  Verified,
  Blocked,
  Quarantined
}

public sealed record PackageInboxSummary(
    string FileName,
    PackageIntakeState State,
    Guid? PackageId,
    PackageKind? PackageKind,
    string? DisplayVersion,
    string Code,
    string Message);

public sealed record PackageInboxScanResult(
    IReadOnlyList<PackageInboxSummary> Packages,
    IReadOnlyList<VerifiedPackage> VerifiedPackages,
    bool TrustStoreReady);

public sealed class PackageInboxService(
    string incomingDirectory,
    string archiveDirectory,
    string quarantineDirectory,
    PackageArchive packageArchive,
    SecretRedactor redactor)
{
  private readonly string _incomingDirectory = Path.GetFullPath(incomingDirectory);
  private readonly string _archiveDirectory = Path.GetFullPath(archiveDirectory);
  private readonly string _quarantineDirectory = Path.GetFullPath(quarantineDirectory);

  public async Task<PackageInboxScanResult> ScanAsync(
      IReadOnlyCollection<X509Certificate2> trustRoots,
      CancellationToken cancellationToken = default)
  {
    Directory.CreateDirectory(_incomingDirectory);
    Directory.CreateDirectory(_archiveDirectory);
    Directory.CreateDirectory(_quarantineDirectory);
    var paths = Directory.EnumerateFiles(_incomingDirectory, ProductIdentity.PackageSearchPattern, SearchOption.TopDirectoryOnly)
        .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
        .ToList();

    if (trustRoots.Count == 0)
    {
      var blocked = paths.Select(path => new PackageInboxSummary(
          Path.GetFileName(path), PackageIntakeState.Blocked, null, null, null,
          "TRUST_STORE_EMPTY", "正式な信頼ルートが配置されていません。")).ToList();
      return new PackageInboxScanResult(blocked, [], false);
    }

    var summaries = new List<PackageInboxSummary>();
    var verified = new List<VerifiedPackage>();
    foreach (var path in paths)
    {
      cancellationToken.ThrowIfCancellationRequested();
      try
      {
        var package = await packageArchive.VerifyAsync(path, trustRoots, cancellationToken).ConfigureAwait(false);
        verified.Add(package);
      }
      catch (Exception exception) when (exception is PackageVerificationException or IOException or UnauthorizedAccessException)
      {
        var code = exception is PackageVerificationException verification ? verification.Code : "PACKAGE_READ_FAILED";
        var safeMessage = redactor.Redact(exception.Message);
        summaries.Add(await QuarantineAsync(path, code, safeMessage, cancellationToken).ConfigureAwait(false));
      }
    }

    foreach (var duplicate in verified.GroupBy(item => item.Manifest.PackageId).Where(group => group.Count() > 1).ToList())
    {
      foreach (var package in duplicate)
      {
        summaries.Add(await QuarantineAsync(
            package.PackagePath, "PACKAGE_ID_DUPLICATE", "同じ packageId の受信パッケージが複数あります。",
            cancellationToken).ConfigureAwait(false));
        verified.Remove(package);
      }
    }

    summaries.AddRange(verified.Select(package => new PackageInboxSummary(
        Path.GetFileName(package.PackagePath), PackageIntakeState.Verified,
        package.Manifest.PackageId, package.Manifest.PackageKind, package.Manifest.DisplayVersion,
        "VERIFIED", $"署名者 {ShortThumbprint(package.SignerThumbprint)} を検証しました。")));
    return new PackageInboxScanResult(
        summaries.OrderBy(item => item.FileName, StringComparer.OrdinalIgnoreCase).ToList(),
        verified.OrderBy(item => item.Manifest.ReleaseSequence, StringComparer.Ordinal).ToList(),
        true);
  }

  public string Archive(VerifiedPackage package)
  {
    var destinationDirectory = Path.Combine(_archiveDirectory, package.Manifest.PackageId.ToString("D"));
    Directory.CreateDirectory(destinationDirectory);
    var destination = UniqueDestination(destinationDirectory, Path.GetFileName(package.PackagePath));
    File.Move(package.PackagePath, destination);
    return destination;
  }

  private async Task<PackageInboxSummary> QuarantineAsync(
      string packagePath,
      string code,
      string message,
      CancellationToken cancellationToken)
  {
    try
    {
      var destination = UniqueDestination(_quarantineDirectory, Path.GetFileName(packagePath));
      File.Move(packagePath, destination);
      var reason = new
      {
        code,
        message,
        originalFileName = Path.GetFileName(packagePath),
        quarantinedAt = DateTimeOffset.UtcNow
      };
      await File.WriteAllTextAsync(destination + ".reason.json",
          JsonSerializer.Serialize(reason, new JsonSerializerOptions { WriteIndented = true }), cancellationToken).ConfigureAwait(false);
      return new PackageInboxSummary(
          Path.GetFileName(packagePath), PackageIntakeState.Quarantined, null, null, null, code, message);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
      return new PackageInboxSummary(
          Path.GetFileName(packagePath), PackageIntakeState.Blocked, null, null, null,
          "QUARANTINE_FAILED", redactor.Redact(exception.Message));
    }
  }

  private static string UniqueDestination(string directory, string fileName)
  {
    var candidate = Path.Combine(directory, fileName);
    if (!File.Exists(candidate)) return candidate;
    return Path.Combine(directory,
        $"{Path.GetFileNameWithoutExtension(fileName)}.{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.{Guid.NewGuid():N}{Path.GetExtension(fileName)}");
  }

  private static string ShortThumbprint(string thumbprint) =>
      thumbprint.Length <= 12 ? thumbprint : $"{thumbprint[..6]}…{thumbprint[^6..]}";
}
