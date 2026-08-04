using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Security;

namespace ShomuJimuInstaller.Infrastructure.Packages;

public sealed record PackageVerificationOptions(
    int MaximumFileCount = 100_000,
    long MaximumUncompressedBytes = 128L * 1024 * 1024 * 1024,
    double MaximumCompressionRatio = 2_000);

public sealed record VerifiedPackage(string PackagePath, PackageManifest Manifest, string SignerThumbprint);

public sealed class PackageVerificationException(string code, string message) : Exception(message)
{
  public string Code { get; } = code;
}
public sealed class PackageArchive(
    CmsSignatureService signatureService,
    ManifestValidator manifestValidator,
    PackageVerificationOptions? options = null)
{
  private readonly PackageVerificationOptions _options = options ?? new PackageVerificationOptions();
  private static readonly HashSet<string> AllowedRootEntries = new(StringComparer.OrdinalIgnoreCase)
    {
        "manifest.json", "manifest.p7s", "payload", "evidence"
    };

  public async Task<VerifiedPackage> VerifyAsync(
      string packagePath,
      IReadOnlyCollection<X509Certificate2> trustRoots,
      CancellationToken cancellationToken = default)
  {
    if (!File.Exists(packagePath)) throw new PackageVerificationException("PACKAGE_MISSING", "パッケージがありません。");

    await using var stream = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
    using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
    var entries = archive.Entries.Where(entry => !string.IsNullOrEmpty(entry.Name)).ToList();
    if (entries.Count > _options.MaximumFileCount) throw new PackageVerificationException("FILE_COUNT_EXCEEDED", "パッケージ内ファイル数が上限を超えています。");

    var duplicateNames = entries.GroupBy(entry => NormalizeEntry(entry.FullName), StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1);
    if (duplicateNames is not null) throw new PackageVerificationException("ENTRY_DUPLICATE", $"ZIP entry が重複しています: {duplicateNames.Key}");

    foreach (var entry in archive.Entries)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var normalized = NormalizeEntry(entry.FullName);
      if (!ManifestValidator.IsSafePackagePath(normalized))
        throw new PackageVerificationException("ENTRY_PATH_UNSAFE", $"安全でない ZIP entry です: {entry.FullName}");
      var root = normalized.Split('/')[0];
      if (!AllowedRootEntries.Contains(root))
        throw new PackageVerificationException("ENTRY_ROOT_INVALID", $"許可されていないルート entry です: {entry.FullName}");
      if (entry.Length > 0 && entry.CompressedLength > 0 && entry.Length / (double)entry.CompressedLength > _options.MaximumCompressionRatio)
        throw new PackageVerificationException("COMPRESSION_RATIO_EXCEEDED", $"圧縮率が上限を超えています: {entry.FullName}");
    }

    var totalLength = entries.Aggregate(0L, (total, entry) => checked(total + entry.Length));
    if (totalLength > _options.MaximumUncompressedBytes)
      throw new PackageVerificationException("PACKAGE_SIZE_EXCEEDED", "展開後サイズが上限を超えています。");

    var manifestEntry = GetUniqueEntry(archive, "manifest.json");
    var signatureEntry = GetUniqueEntry(archive, "manifest.p7s");
    var manifestBytes = await ReadEntryAsync(manifestEntry, cancellationToken).ConfigureAwait(false);
    var signatureBytes = await ReadEntryAsync(signatureEntry, cancellationToken).ConfigureAwait(false);

    var signatureResult = signatureService.VerifyDetached(manifestBytes, signatureBytes, trustRoots);
    if (!signatureResult.IsValid)
      throw new PackageVerificationException("SIGNATURE_INVALID", signatureResult.Message);

    PackageManifest manifest;
    try
    {
      manifest = PackageManifest.Parse(manifestBytes);
    }
    catch (Exception exception) when (exception is System.Text.Json.JsonException or NotSupportedException)
    {
      throw new PackageVerificationException("MANIFEST_PARSE_FAILED", exception.Message);
    }

    var validation = manifestValidator.Validate(manifest);
    if (!validation.IsValid)
      throw new PackageVerificationException("MANIFEST_INVALID", string.Join(" | ", validation.Issues.Select(issue => $"{issue.Code}:{issue.Message}")));

    var listed = new HashSet<string>(manifest.Files.Select(file => file.Path), StringComparer.OrdinalIgnoreCase);
    foreach (var entry in entries.Where(entry => entry.FullName.StartsWith("payload/", StringComparison.OrdinalIgnoreCase)
        || entry.FullName.StartsWith("evidence/", StringComparison.OrdinalIgnoreCase)))
    {
      var normalized = NormalizeEntry(entry.FullName);
      if (!listed.Contains(normalized)) throw new PackageVerificationException("UNLISTED_FILE", $"Manifest にないファイルです: {normalized}");
    }

    foreach (var file in manifest.Files)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var entry = archive.Entries.SingleOrDefault(candidate => string.Equals(NormalizeEntry(candidate.FullName), file.Path, StringComparison.OrdinalIgnoreCase))
          ?? throw new PackageVerificationException("LISTED_FILE_MISSING", $"Manifest のファイルがありません: {file.Path}");
      if (entry.Length != file.Size) throw new PackageVerificationException("FILE_SIZE_MISMATCH", $"サイズが一致しません: {file.Path}");
      await using var content = entry.Open();
      var hash = Convert.ToHexString(await SHA256.HashDataAsync(content, cancellationToken).ConfigureAwait(false));
      if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
        throw new PackageVerificationException("FILE_HASH_MISMATCH", $"SHA-256 が一致しません: {file.Path}");
    }

    return new VerifiedPackage(packagePath, manifest, signatureResult.SignerThumbprint!);
  }

  public async Task<string> ExtractVerifiedAsync(
      VerifiedPackage package,
      string destination,
      CancellationToken cancellationToken = default)
  {
    Directory.CreateDirectory(destination);
    var destinationRoot = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
    await using var stream = new FileStream(package.PackagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
    using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
    foreach (var file in package.Manifest.Files)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var entry = archive.Entries.Single(candidate => string.Equals(NormalizeEntry(candidate.FullName), file.Path, StringComparison.OrdinalIgnoreCase));
      var target = Path.GetFullPath(Path.Combine(destination, file.Path.Replace('/', Path.DirectorySeparatorChar)));
      if (!target.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
        throw new PackageVerificationException("EXTRACT_PATH_ESCAPE", $"展開先を逸脱します: {file.Path}");
      Directory.CreateDirectory(Path.GetDirectoryName(target)!);
      await using var input = entry.Open();
      await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
      await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }

    return destination;
  }

  private static ZipArchiveEntry GetUniqueEntry(ZipArchive archive, string name) =>
      archive.Entries.SingleOrDefault(entry => string.Equals(NormalizeEntry(entry.FullName), name, StringComparison.OrdinalIgnoreCase))
      ?? throw new PackageVerificationException("ENTRY_REQUIRED", $"{name} がありません。");

  private static string NormalizeEntry(string entry) => entry.Replace('\\', '/').TrimEnd('/');

  private static async Task<byte[]> ReadEntryAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
  {
    await using var stream = entry.Open();
    using var memory = new MemoryStream(checked((int)Math.Min(entry.Length, int.MaxValue)));
    await stream.CopyToAsync(memory, cancellationToken).ConfigureAwait(false);
    return memory.ToArray();
  }
}
