using System.IO.Compression;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Logging;
using ShomuJimuInstaller.Infrastructure.Packages;
using ShomuJimuInstaller.Infrastructure.Security;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class PackageInboxServiceTests
{
  [Fact]
  public async Task Scan_VerifiesGoodPackageAndQuarantinesTamperedPackage()
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    var incoming = workspace.PathOf("packages", "incoming");
    Directory.CreateDirectory(incoming);
    var good = Path.Combine(incoming, "good.sjpkg");
    var bad = Path.Combine(incoming, "bad.sjpkg");
    await BuildPackageAsync(workspace.PathOf("good-source"), good, certificate);
    await BuildPackageAsync(workspace.PathOf("bad-source"), bad, certificate);
    using (var zip = ZipFile.Open(bad, ZipArchiveMode.Update))
    {
      zip.GetEntry("payload/data.txt")!.Delete();
      var entry = zip.CreateEntry("payload/data.txt");
      await using var writer = new StreamWriter(entry.Open());
      await writer.WriteAsync("tampered");
    }
    var service = CreateService(workspace);

    var result = await service.ScanAsync([certificate]);

    Assert.Single(result.VerifiedPackages);
    Assert.Contains(result.Packages, item => item.FileName == "good.sjpkg" && item.State == PackageIntakeState.Verified);
    Assert.Contains(result.Packages, item => item.FileName == "bad.sjpkg" && item.State == PackageIntakeState.Quarantined);
    Assert.False(File.Exists(bad));
    Assert.Single(Directory.EnumerateFiles(workspace.PathOf("packages", "quarantine"), "*.reason.json"));
  }

  [Fact]
  public async Task Scan_WithoutTrustRootBlocksAndPreservesPackage()
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    var incoming = workspace.PathOf("packages", "incoming");
    Directory.CreateDirectory(incoming);
    var package = Path.Combine(incoming, "waiting.sjpkg");
    await BuildPackageAsync(workspace.PathOf("source"), package, certificate);

    var result = await CreateService(workspace).ScanAsync([]);

    Assert.False(result.TrustStoreReady);
    Assert.Equal(PackageIntakeState.Blocked, Assert.Single(result.Packages).State);
    Assert.True(File.Exists(package));
    Assert.Empty(Directory.EnumerateFiles(workspace.PathOf("packages", "quarantine")));
  }

  [Fact]
  public async Task Scan_WithoutPackagesStillReportsMissingTrustStore()
  {
    using var workspace = new TestWorkspace();

    var result = await CreateService(workspace).ScanAsync([]);

    Assert.False(result.TrustStoreReady);
    Assert.Empty(result.Packages);
    Assert.Empty(result.VerifiedPackages);
  }

  [Fact]
  public async Task Scan_IgnoresPreviousPackageExtension()
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    var incoming = workspace.PathOf("packages", "incoming");
    Directory.CreateDirectory(incoming);
    var previousExtension = $".{string.Concat('p', 'h', 'r')}pkg";
    await File.WriteAllTextAsync(Path.Combine(incoming, $"legacy{previousExtension}"), "legacy");

    var result = await CreateService(workspace).ScanAsync([certificate]);

    Assert.True(result.TrustStoreReady);
    Assert.Empty(result.Packages);
    Assert.Empty(result.VerifiedPackages);
  }

  [Fact]
  public async Task Scan_QuarantinesEveryDuplicatePackageId()
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    var incoming = workspace.PathOf("packages", "incoming");
    Directory.CreateDirectory(incoming);
    var manifest = TestManifest.Patch();
    await BuildPackageAsync(workspace.PathOf("source-a"), Path.Combine(incoming, "a.sjpkg"), certificate, manifest);
    await BuildPackageAsync(workspace.PathOf("source-b"), Path.Combine(incoming, "b.sjpkg"), certificate, manifest);

    var result = await CreateService(workspace).ScanAsync([certificate]);

    Assert.Empty(result.VerifiedPackages);
    Assert.Equal(2, result.Packages.Count(item => item.Code == "PACKAGE_ID_DUPLICATE"));
  }

  private static PackageInboxService CreateService(TestWorkspace workspace)
  {
    var signature = new CmsSignatureService();
    return new PackageInboxService(
        workspace.PathOf("packages", "incoming"),
        workspace.PathOf("packages", "archive"),
        workspace.PathOf("packages", "quarantine"),
        new PackageArchive(signature, new ManifestValidator()),
        new SecretRedactor());
  }

  private static async Task BuildPackageAsync(
      string source,
      string output,
      System.Security.Cryptography.X509Certificates.X509Certificate2 certificate,
      ShomuJimuInstaller.Core.Models.PackageManifest? manifest = null)
  {
    Directory.CreateDirectory(Path.Combine(source, "payload"));
    await File.WriteAllTextAsync(Path.Combine(source, "payload", "data.txt"), "payload");
    var signature = new CmsSignatureService();
    await new PackageBuilder(signature, new ManifestValidator()).BuildAndSignAsync(
        source, manifest ?? TestManifest.Patch(), output, certificate);
  }
}
