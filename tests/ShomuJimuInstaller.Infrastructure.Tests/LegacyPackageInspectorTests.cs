using System.IO.Compression;
using ShomuJimuInstaller.Infrastructure.Adapters;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class LegacyPackageInspectorTests
{
  [Fact]
  public void InitialInspection_UsesGuidePhaseOrderAndRequiredStandaloneScripts()
  {
    using var workspace = new TestWorkspace();
    var archivePath = Path.Combine(workspace.Root, "出荷", "製品", "OneHrStandalone.zip");
    Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
    using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
    {
      foreach (var entry in new[]
      {
        "OneHrStandalone/bin/standalone/suite.install.ps1",
        "OneHrStandalone/bin/standalone/suite.start.ps1",
        "OneHrStandalone/bin/standalone/suite.stop.ps1",
        "OneHrStandalone/bin/standalone/suite.uninstall.ps1",
        "OneHrStandalone/bin/standalone/package.upgrade.ps1",
        "OneHrStandalone/bin/standalone/schedule/win-create-task-job.bat",
        "OneHrStandalone/bin/kernel/config.ini",
        "OneHrStandalone/software/package.zip",
        "OneHrStandalone/software/web.zip"
      })
      {
        var created = archive.CreateEntry(entry);
        if (entry.EndsWith("software/package.zip", StringComparison.OrdinalIgnoreCase))
        {
          using var nestedBytes = new MemoryStream();
          using (var nested = new ZipArchive(nestedBytes, ZipArchiveMode.Create, leaveOpen: true))
            nested.CreateEntry("package/standalone.jar");
          using var target = created.Open();
          nestedBytes.Position = 0;
          nestedBytes.CopyTo(target);
          continue;
        }
        if (!entry.EndsWith("config.ini", StringComparison.OrdinalIgnoreCase)) continue;
        using var writer = new StreamWriter(created.Open());
        foreach (var key in RequiredConfigKeys) writer.WriteLine($"{key}=value");
      }
    }
    WriteSql(workspace.Root, "出荷", "データ連携_V7", "Sequence", "2-second.sql");
    WriteSql(workspace.Root, "出荷", "データ連携_V7", "Sequence", "1-first.sql");
    WriteSql(workspace.Root, "出荷", "データ連携_V7", "Function", "function.sql");
    WriteSql(workspace.Root, "出荷", "データ連携_V7", "ForeignTable", "foreign.sql");
    WriteSql(workspace.Root, "出荷", "製品", "1.tenant", "tenant.sql");
    WriteSql(workspace.Root, "出荷", "製品", "2.ohr", "ohr.sql");

    var result = LegacyPackageInspector.InspectInitial(workspace.Root);

    Assert.Equal(
        ["Sequence", "Function", "Table", "Extension", "FDW", "Schema", "ForeignTable", "FunctionReapply", "View", "Procedure", "InitialSync"],
        result.DataLinkagePhases.Select(item => item.Phase));
    Assert.EndsWith("1-first.sql", result.DataLinkagePhases[0].Scripts[0]);
    Assert.Equal(result.DataLinkagePhases[1].Scripts, result.DataLinkagePhases[7].Scripts);
    Assert.True(result.HasBackend);
    Assert.True(result.HasWeb);
    Assert.Single(result.TenantScripts);
    Assert.Single(result.OhrScripts);
    Assert.Contains("POSTGRESQL_PASS", result.ConfigurationKeys);
    Assert.DoesNotContain("POSTGRESQL_PASS", result.DetectedParameters.Keys);
    Assert.Equal("OneHrStandalone", result.StandaloneRootEntry);
    Assert.Contains("ohr-standalone", result.ServiceNames);
    Assert.Matches("^[0-9A-F]{64}$", result.ConfigurationSha256);
  }

  [Fact]
  public void PatchInspection_PreservesSqlPriorityAndSingleSidedPackages()
  {
    using var workspace = new TestWorkspace();
    WriteSql(workspace.Root, "データベース資材", "製品", "ohr", "Other", "1-other.sql");
    WriteSql(workspace.Root, "データベース資材", "製品", "ohr", "Procedure", "10-procedure.sql");
    WriteSql(workspace.Root, "データベース資材", "製品", "ohr", "Function", "2-function.sql");
    WriteSql(workspace.Root, "データベース資材", "製品", "ohr", "ForeignTable", "3-foreign.sql");
    var backend = Path.Combine(workspace.Root, "実行環境資材", "OneHrStandalone", "software", "package.zip");
    Directory.CreateDirectory(Path.GetDirectoryName(backend)!);
    File.WriteAllBytes(backend, []);

    var result = LegacyPackageInspector.InspectPatch(workspace.Root);

    Assert.True(result.HasBackend);
    Assert.False(result.HasWeb);
    Assert.Collection(result.OrderedOhrScripts,
        item => Assert.Contains("ForeignTable", item),
        item => Assert.Contains("Function", item),
        item => Assert.Contains("Procedure", item),
        item => Assert.Contains("Other", item));
  }

  [Fact]
  public void PatchInspection_AcceptsWebOnlyPackage()
  {
    using var workspace = new TestWorkspace();
    var web = Path.Combine(workspace.Root, "実行環境資材", "OneHrStandalone", "software", "web.zip");
    Directory.CreateDirectory(Path.GetDirectoryName(web)!);
    File.WriteAllBytes(web, []);

    var result = LegacyPackageInspector.InspectPatch(workspace.Root);

    Assert.False(result.HasBackend);
    Assert.True(result.HasWeb);
    Assert.Empty(result.OrderedOhrScripts);
  }

  private static void WriteSql(string root, params string[] parts)
  {
    var path = parts.Aggregate(root, Path.Combine);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, "select 1;");
  }

  private static readonly string[] RequiredConfigKeys =
  [
    "MINIO_HOST", "MINIO_PORT", "MINIO_ROOT_USER", "MINIO_ROOT_PASSWORD", "MINIO_CONSOLE_PORT", "MINIO_STORAGE",
    "REDIS_HOST", "REDIS_PORT", "REDIS_PASSWORD", "POSTGRESQL_HOST", "POSTGRESQL_PORT", "POSTGRESQL_USER",
    "POSTGRESQL_PASS", "POSTGRESQL_DATABASE_TENANT", "POSTGRESQL_DATABASE_OHR", "OHR_DATA_DIR",
    "OHR_HOST_ADDRESS", "OHR_SERVICE_PORT", "PRO_FILE"
  ];
}
