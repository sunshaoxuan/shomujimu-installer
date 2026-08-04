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
        "OneHrStandalone/bin/standalone/package.upgrade.ps1",
        "OneHrStandalone/bin/standalone/schedule/win-create-task-job.bat",
        "OneHrStandalone/software/package.zip",
        "OneHrStandalone/software/web.zip"
      }) archive.CreateEntry(entry);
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
}
