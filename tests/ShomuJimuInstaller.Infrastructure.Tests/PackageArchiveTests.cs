using System.IO.Compression;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Packages;
using ShomuJimuInstaller.Infrastructure.Security;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class PackageArchiveTests
{
  [Fact]
  public async Task SignedPackage_VerifiesAndExtracts()
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    var source = workspace.PathOf("source");
    Directory.CreateDirectory(Path.Combine(source, "payload"));
    Directory.CreateDirectory(Path.Combine(source, "evidence"));
    await File.WriteAllTextAsync(Path.Combine(source, "payload", "data.txt"), "payload");
    await File.WriteAllTextAsync(Path.Combine(source, "evidence", "source.txt"), "synthetic");
    var signature = new CmsSignatureService();
    var validator = new ManifestValidator();
    var builder = new PackageBuilder(signature, validator);
    var packagePath = workspace.PathOf("test.sjpkg");
    var manifest = await builder.BuildAndSignAsync(source, TestManifest.Patch(), packagePath, certificate);

    var archive = new PackageArchive(signature, validator);
    var verified = await archive.VerifyAsync(packagePath, [certificate]);
    var extract = workspace.PathOf("extract");
    await archive.ExtractVerifiedAsync(verified, extract);

    Assert.Equal(manifest.PackageId, verified.Manifest.PackageId);
    Assert.Equal("payload", await File.ReadAllTextAsync(Path.Combine(extract, "payload", "data.txt")));
  }

  [Fact]
  public async Task ModifiedPayload_IsRejected()
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    var source = workspace.PathOf("source");
    Directory.CreateDirectory(Path.Combine(source, "payload"));
    await File.WriteAllTextAsync(Path.Combine(source, "payload", "data.txt"), "original");
    var signature = new CmsSignatureService();
    var validator = new ManifestValidator();
    var packagePath = workspace.PathOf("test.sjpkg");
    await new PackageBuilder(signature, validator).BuildAndSignAsync(source, TestManifest.Patch(), packagePath, certificate);

    using (var zip = ZipFile.Open(packagePath, ZipArchiveMode.Update))
    {
      zip.GetEntry("payload/data.txt")!.Delete();
      var entry = zip.CreateEntry("payload/data.txt");
      await using var writer = new StreamWriter(entry.Open());
      await writer.WriteAsync("tampered");
    }

    var exception = await Assert.ThrowsAsync<PackageVerificationException>(() =>
        new PackageArchive(signature, validator).VerifyAsync(packagePath, [certificate]));
    Assert.Contains(exception.Code, new[] { "FILE_SIZE_MISMATCH", "FILE_HASH_MISMATCH" });
  }
}
