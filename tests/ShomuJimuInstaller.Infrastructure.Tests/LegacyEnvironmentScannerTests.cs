using ShomuJimuInstaller.Infrastructure.Migration;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class LegacyEnvironmentScannerTests
{
  [Fact]
  public async Task ExistingConfigurationAndRecords_AreDiscoveredReadOnly()
  {
    using var workspace = new TestWorkspace();
    var root = workspace.PathOf("OneHrStandalone");
    Directory.CreateDirectory(Path.Combine(root, "bin", "kernel"));
    await File.WriteAllTextAsync(Path.Combine(root, "bin", "kernel", "config.ini"), "[env]\nPOSTGRESQL_HOST=localhost\nPOSTGRESQL_PASS=secret\n");
    await File.WriteAllTextAsync(Path.Combine(root, "version.txt"), "資材:20260626\n製品:1.5.0\n");
    var releaseId = Guid.NewGuid();
    await File.WriteAllTextAsync(Path.Combine(root, "upgrade_record.json"), $"[{{\"releaseid\":\"{releaseId}\"}}]");

    var candidate = await new LegacyEnvironmentScanner().ScanAsync(root);

    Assert.Equal("2026.06.26.0", candidate.ReleaseSequence);
    Assert.Equal("1.5.0", candidate.ProductVersion);
    Assert.Equal("localhost", candidate.Configuration["POSTGRESQL_HOST"]);
    Assert.Contains(releaseId, candidate.LegacyPackageIds);
  }
}
