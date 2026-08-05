using System.IO.Compression;
using System.Text.Json;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Adapters;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class InitialInstallationPackageAdapterTests
{
  [Fact]
  public async Task Prepare_BuildsGuideOrderedPlanWithoutSecretManifestValues()
  {
    using var workspace = new TestWorkspace();
    var source = workspace.PathOf("source");
    CreateLegacySource(source);
    var inspection = LegacyPackageInspector.InspectInitial(source);
    var staging = workspace.PathOf("staging");
    CopyDirectory(source, Path.Combine(staging, "payload", "legacy"));
    var parameters = Parameters(workspace.PathOf("installed", "OneHrStandalone"));

    var manifest = await InitialInstallationPackageAdapter.PrepareAsync(staging, inspection, parameters, Template());

    Assert.True(new ManifestValidator().Validate(manifest).IsValid);
    Assert.Equal("インストール先を確認", manifest.Steps[0].Name);
    Assert.Contains(manifest.Steps, step => step.Name == "サービスをインストール");
    Assert.Contains(manifest.Steps, step => step.Name == "Tenant データベースをバックアップ");
    Assert.Contains(manifest.Steps, step => step.Name == "ストレージ権限と bucket を設定");
    Assert.Equal("ログイン画面の動作を確認", manifest.Steps[^1].Name);
    var suite = Assert.Single(manifest.Steps, step => step.Name == "サービスをインストール");
    Assert.Equal(StepType.RunPowerShell, suite.RollbackProbe?.Type);
    Assert.Contains("verifyUninstall", suite.RollbackProbe?.Arguments["arguments"], StringComparison.Ordinal);
    var backup = Assert.Single(manifest.Steps, step => step.Name == "Tenant データベースをバックアップ");
    var start = Assert.Single(manifest.Steps, step => step.Name == "サービスを起動");
    Assert.Contains(backup.StepId, start.DependsOn);
    var tenant = Assert.Single(manifest.Steps, step => step.Name == "Tenant 初期 SQL と顧客パラメータを適用");
    Assert.Equal("noop", tenant.Rollback?.Arguments["operation"]);
    Assert.Equal("databaseExists", tenant.RollbackProbe?.Arguments["operation"]);
    var json = JsonSerializer.Serialize(manifest, PackageManifest.JsonOptions);
    Assert.DoesNotContain("database-secret", json, StringComparison.Ordinal);
    Assert.DoesNotContain("storage-secret", json, StringComparison.Ordinal);
    Assert.True(File.Exists(Path.Combine(staging, "payload", "install", "initial-install-parameters.json")));
    Assert.True(File.Exists(Path.Combine(staging, "payload", "install", "invoke-suite.ps1")));
  }

  [Fact]
  public async Task Prepare_RejectsMissingOfflineMinioClient()
  {
    using var workspace = new TestWorkspace();
    var source = workspace.PathOf("source");
    CreateLegacySource(source);
    File.Delete(Path.Combine(source, "tools", "mc.exe"));
    var staging = workspace.PathOf("staging");
    CopyDirectory(source, Path.Combine(staging, "payload", "legacy"));

    await Assert.ThrowsAsync<LegacyPackageInspectionException>(() =>
        InitialInstallationPackageAdapter.PrepareAsync(
            staging, LegacyPackageInspector.InspectInitial(source),
            Parameters(workspace.PathOf("installed", "OneHrStandalone")), Template()));
  }

  private static InitialInstallationParameters Parameters(string installRoot) => new()
  {
    SchemaVersion = "1.0",
    InstallRoot = installRoot,
    Minio = new MinioProvisioning { ClientSourcePath = "tools/mc.exe", Buckets = ["documents"] },
    Tenant = new TenantProvisioning
    {
      PublicUrl = "https://example.invalid:9434",
      EmployeeNumberLength = 8,
      ResourceDistribution = new ResourceDistributionProvisioning
      {
        HostAddress = "APP-01",
        CpuCores = 16,
        RamMegabytes = 65_536
      }
    },
    HealthCheck = new HealthCheckProvisioning { Url = "https://example.invalid:9434/login" }
  };

  private static PackageManifest Template() => new()
  {
    SchemaVersion = "1.0",
    PackageId = Guid.NewGuid(),
    PackageKind = PackageKind.Initial,
    CustomerId = Guid.NewGuid(),
    EnvironmentId = Guid.NewGuid(),
    ProductId = Guid.NewGuid(),
    ProductVersion = "1.5.0",
    DisplayVersion = "1.5.0+20260805",
    ReleaseSequence = "2026.08.05.0",
    MinimumInstallerVersion = "1.0.0",
    Target = new PackageTarget()
  };

  private static void CreateLegacySource(string root)
  {
    var archivePath = Path.Combine(root, "出荷", "製品", "OneHrStandalone.zip");
    Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
    using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
    {
      foreach (var path in new[]
      {
        "OneHrStandalone/bin/standalone/suite.install.ps1",
        "OneHrStandalone/bin/standalone/suite.start.ps1",
        "OneHrStandalone/bin/standalone/suite.stop.ps1",
        "OneHrStandalone/bin/standalone/suite.uninstall.ps1",
        "OneHrStandalone/bin/standalone/package.upgrade.ps1",
        "OneHrStandalone/bin/standalone/schedule/win-create-task-job.bat",
        "OneHrStandalone/software/web.zip"
      }) archive.CreateEntry(path);
      var config = archive.CreateEntry("OneHrStandalone/bin/kernel/config.ini");
      using (var writer = new StreamWriter(config.Open()))
      {
        foreach (var item in Configuration()) writer.WriteLine($"{item.Key}={item.Value}");
      }
      var package = archive.CreateEntry("OneHrStandalone/software/package.zip");
      using var packageBytes = new MemoryStream();
      using (var nested = new ZipArchive(packageBytes, ZipArchiveMode.Create, leaveOpen: true))
        nested.CreateEntry("package/standalone.jar");
      using var packageTarget = package.Open();
      packageBytes.Position = 0;
      packageBytes.CopyTo(packageTarget);
    }
    foreach (var name in new[] { "i18n_svc_message.sql", "i18n_web_message.sql", "url_info.sql", "ohr_help.sql" })
    {
      var path = Path.Combine(root, "出荷", "製品", "1.tenant", name);
      Directory.CreateDirectory(Path.GetDirectoryName(path)!);
      File.WriteAllText(path, "select 1;");
    }
    Directory.CreateDirectory(Path.Combine(root, "tools"));
    File.WriteAllText(Path.Combine(root, "tools", "mc.exe"), "synthetic");
  }

  private static Dictionary<string, string> Configuration() => new()
  {
    ["MINIO_HOST"] = "localhost",
    ["MINIO_PORT"] = "19000",
    ["MINIO_ROOT_USER"] = "admin",
    ["MINIO_ROOT_PASSWORD"] = "storage-secret",
    ["MINIO_CONSOLE_PORT"] = "9001",
    ["MINIO_STORAGE"] = @"C:\data\minio",
    ["REDIS_HOST"] = "localhost",
    ["REDIS_PORT"] = "6379",
    ["REDIS_PASSWORD"] = "redis-secret",
    ["POSTGRESQL_HOST"] = "localhost",
    ["POSTGRESQL_PORT"] = "5432",
    ["POSTGRESQL_USER"] = "postgres",
    ["POSTGRESQL_PASS"] = "database-secret",
    ["POSTGRESQL_DATABASE_TENANT"] = "tenant",
    ["POSTGRESQL_DATABASE_OHR"] = "ohr",
    ["OHR_DATA_DIR"] = @"C:\data\package",
    ["OHR_HOST_ADDRESS"] = "APP-01",
    ["OHR_SERVICE_PORT"] = "3198",
    ["PRO_FILE"] = "prod"
  };

  private static void CopyDirectory(string source, string destination)
  {
    foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
      Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
      var target = Path.Combine(destination, Path.GetRelativePath(source, file));
      Directory.CreateDirectory(Path.GetDirectoryName(target)!);
      File.Copy(file, target);
    }
  }
}
