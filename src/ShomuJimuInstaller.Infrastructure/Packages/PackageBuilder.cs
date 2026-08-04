using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Security;

namespace ShomuJimuInstaller.Infrastructure.Packages;

public sealed class PackageBuilder(CmsSignatureService signatureService, ManifestValidator validator)
{
  private static readonly DateTimeOffset DeterministicTimestamp = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

  public async Task<PackageManifest> BuildAndSignAsync(
      string sourceRoot,
      PackageManifest template,
      string outputPath,
      X509Certificate2 signingCertificate,
      CancellationToken cancellationToken = default)
  {
    var root = Path.GetFullPath(sourceRoot);
    var files = new List<PackageFile>();
    foreach (var directoryName in new[] { "payload", "evidence" })
    {
      var directory = Path.Combine(root, directoryName);
      if (!Directory.Exists(directory)) continue;
      foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
      {
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        files.Add(new PackageFile
        {
          Path = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'),
          Sha256 = hash,
          Size = stream.Length
        });
      }
    }

    var manifest = template with { Files = files };
    validator.Validate(manifest).ThrowIfInvalid();
    var manifestBytes = manifest.ToJsonBytes();
    var signatureBytes = signatureService.SignDetached(manifestBytes, signingCertificate);

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
    var temporary = outputPath + $".{Guid.NewGuid():N}.building";
    try
    {
      await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
      using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: false))
      {
        await WriteBytesAsync(archive, "manifest.json", manifestBytes, cancellationToken).ConfigureAwait(false);
        await WriteBytesAsync(archive, "manifest.p7s", signatureBytes, cancellationToken).ConfigureAwait(false);
        foreach (var file in files)
        {
          var entry = archive.CreateEntry(file.Path, CompressionLevel.Optimal);
          entry.LastWriteTime = DeterministicTimestamp;
          await using var entryStream = entry.Open();
          await using var source = new FileStream(Path.Combine(root, file.Path.Replace('/', Path.DirectorySeparatorChar)), FileMode.Open, FileAccess.Read, FileShare.Read);
          await source.CopyToAsync(entryStream, cancellationToken).ConfigureAwait(false);
        }
      }
      File.Move(temporary, outputPath, overwrite: true);
      return manifest;
    }
    finally
    {
      if (File.Exists(temporary)) File.Delete(temporary);
    }
  }

  private static async Task WriteBytesAsync(ZipArchive archive, string name, byte[] bytes, CancellationToken cancellationToken)
  {
    var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
    entry.LastWriteTime = DeterministicTimestamp;
    await using var stream = entry.Open();
    await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
  }
}
