using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;

namespace ShomuJimuInstaller.Infrastructure.Adapters;

public static class InitialInstallationPackageAdapter
{
  private static readonly string[] GuideTenantScripts =
  [
    "i18n_svc_message.sql", "i18n_web_message.sql", "url_info.sql", "ohr_help.sql"
  ];

  public static async Task<PackageManifest> PrepareAsync(
      string stagingRoot,
      LegacyInitialInspection inspection,
      InitialInstallationParameters parameters,
      PackageManifest template,
      CancellationToken cancellationToken = default)
  {
    if (template.PackageKind != PackageKind.Initial)
      throw new LegacyPackageInspectionException("初期導入パラメータは Initial manifest にのみ適用できます。");
    if (template.Steps.Count > 0)
      throw new LegacyPackageInspectionException("import-initial の manifest.steps は空である必要があります。");
    var validation = new InitialInstallationParameterValidator().Validate(parameters);
    if (!validation.IsValid)
      throw new LegacyPackageInspectionException(string.Join(" | ", validation.Issues.Select(item => $"{item.Code}:{item.Message}")));

    var payloadRoot = Path.Combine(stagingRoot, "payload");
    var legacyRoot = Path.Combine(payloadRoot, "legacy");
    var installAssets = Path.Combine(payloadRoot, "install");
    Directory.CreateDirectory(installAssets);
    await File.WriteAllBytesAsync(Path.Combine(installAssets, "initial-install-parameters.json"),
        JsonSerializer.SerializeToUtf8Bytes(parameters, InitialInstallationParameters.JsonOptions), cancellationToken).ConfigureAwait(false);
    await File.WriteAllTextAsync(Path.Combine(installAssets, "invoke-suite.ps1"), InitialInstallationAssets.SuiteActionScript, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
    await File.WriteAllTextAsync(Path.Combine(installAssets, "configure-minio.ps1"), InitialInstallationAssets.MinioProvisioningScript, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
    await File.WriteAllTextAsync(Path.Combine(installAssets, "configure-startup-task.ps1"), InitialInstallationAssets.ScheduledTaskScript, Encoding.UTF8, cancellationToken).ConfigureAwait(false);

    RequireLegacyFile(legacyRoot, inspection.StandaloneArchive);
    if (parameters.Minio.Enabled) RequireLegacyFile(legacyRoot, parameters.Minio.ClientSourcePath);
    foreach (var certificate in parameters.Certificate.Files) RequireLegacyFile(legacyRoot, certificate.SourcePath);

    var tenantScripts = GuideTenantScripts.Select(fileName =>
        inspection.TenantScripts.SingleOrDefault(path => path.EndsWith('/' + fileName, StringComparison.OrdinalIgnoreCase))
        ?? throw new LegacyPackageInspectionException($"手順書で指定された Tenant SQL がありません: {fileName}"))
        .Select(path => PackagePath("payload/legacy", path)).ToList();

    var steps = BuildSteps(inspection, parameters, tenantScripts, legacyRoot);
    return template with { Steps = steps };
  }

  private static IReadOnlyList<PackageStep> BuildSteps(
      LegacyInitialInspection inspection,
      InitialInstallationParameters parameters,
      IReadOnlyList<string> tenantScripts,
      string legacyRoot)
  {
    var steps = new List<PackageStep>();
    var installRoot = Path.GetFullPath(parameters.InstallRoot);
    var configPath = Path.Combine(installRoot, "bin", "kernel", "config.ini");
    var servicesJson = JsonSerializer.Serialize(inspection.ServiceNames);
    var requiredKeysJson = JsonSerializer.Serialize(inspection.ConfigurationKeys);
    var backupDatabase = "sj_install_${executionIdN}";

    var preflight = ReadOnly("01-preflight", "インストール先を確認", StepType.ConfigurationCheck,
        new Dictionary<string, string> { ["mode"] = "pathAbsent", ["path"] = installRoot });
    steps.Add(preflight);

    var extractArguments = new Dictionary<string, string>
    {
      ["source"] = PackagePath("payload/legacy", inspection.StandaloneArchive),
      ["destination"] = installRoot,
      ["stripRootDirectory"] = inspection.StandaloneRootEntry
    };
    var extract = Mutable("02-extract", "出荷アーカイブを展開", StepType.ExtractArchive, [preflight.StepId], extractArguments,
        Check("fileHash", ("path", configPath), ("sha256", inspection.ConfigurationSha256)),
        Check("fileHash", ("path", configPath), ("sha256", inspection.ConfigurationSha256)),
        new StepAction { Type = StepType.ExtractArchive, Arguments = extractArguments },
        Check("pathAbsent", ("path", installRoot)));
    steps.Add(extract);

    var config = ReadOnly("03-config", "インストール設定を確認", StepType.ConfigurationCheck,
        new Dictionary<string, string> { ["mode"] = "requiredIniKeys", ["path"] = configPath, ["keys"] = requiredKeysJson }, [extract.StepId]);
    steps.Add(config);

    var suiteState = "${workRoot}\\suite";
    var installSuiteArgs = PowerShellArgs("payload/install/invoke-suite.ps1",
        "-Action", "install", "-InstallRoot", installRoot, "-StateRoot", suiteState);
    var uninstallSuiteArgs = PowerShellArgs("payload/install/invoke-suite.ps1",
        "-Action", "uninstall", "-InstallRoot", installRoot, "-StateRoot", suiteState);
    var verifyUninstallSuite = PowerShellAction("payload/install/invoke-suite.ps1",
        "-Action", "verifyUninstall", "-InstallRoot", installRoot, "-StateRoot", suiteState,
        "-ServiceNamesJson", servicesJson);
    var installSuite = Mutable("04-install-suite", "サービスをインストール", StepType.RunPowerShell, [config.StepId], installSuiteArgs,
        ServiceCheck(servicesJson, "installed"), ServiceCheck(servicesJson, "installed"),
        new StepAction { Type = StepType.RunPowerShell, Arguments = uninstallSuiteArgs },
        verifyUninstallSuite, 3600);
    steps.Add(installSuite);

    var lastCertificateDependency = installSuite.StepId;
    if (parameters.Certificate.Mode == CertificateProvisioningMode.PackageFiles)
    {
      var index = 0;
      foreach (var certificate in parameters.Certificate.Files)
      {
        index++;
        var source = PackagePath("payload/legacy", certificate.SourcePath);
        var sourceFile = Path.Combine(legacyRoot, certificate.SourcePath.Replace('/', Path.DirectorySeparatorChar));
        var destination = Path.Combine(installRoot,
            parameters.Certificate.DestinationRelativePath.Replace('/', Path.DirectorySeparatorChar), certificate.FileName);
        var fileArgs = new Dictionary<string, string> { ["source"] = source, ["destination"] = destination };
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sourceFile)));
        var certificateStep = Mutable($"05-certificate-{index}", $"証明書を配置 {index}", StepType.ReplacePath,
            [lastCertificateDependency], fileArgs,
            Check("fileHash", ("path", destination), ("sha256", hash)),
            Check("fileHash", ("path", destination), ("sha256", hash)),
            new StepAction { Type = StepType.ReplacePath, Arguments = fileArgs }, Check("pathAbsent", ("path", destination)));
        steps.Add(certificateStep);
        lastCertificateDependency = certificateStep.StepId;
      }
    }

    var backupArgs = DatabaseArgs("backupDatabase", configPath, ("backupDatabase", backupDatabase));
    var restoreArgs = DatabaseArgs("restoreDatabaseIfExists", configPath, ("backupDatabase", backupDatabase));
    var backup = Mutable("06-database-backup", "Tenant データベースをバックアップ", StepType.RunPostgreSql,
        [lastCertificateDependency], backupArgs,
        DatabaseCheck("databaseExists", configPath, ("database", backupDatabase)),
        DatabaseCheck("databaseExists", configPath, ("database", backupDatabase)),
        new StepAction { Type = StepType.RunPostgreSql, Arguments = restoreArgs },
        DatabaseCheck("databaseAbsent", configPath, ("database", backupDatabase)), 3600);
    steps.Add(backup);

    var startArgs = PowerShellArgs("payload/install/invoke-suite.ps1",
        "-Action", "start", "-InstallRoot", installRoot, "-StateRoot", suiteState);
    var stopArgs = PowerShellArgs("payload/install/invoke-suite.ps1",
        "-Action", "stop", "-InstallRoot", installRoot, "-StateRoot", suiteState);
    var start = Mutable("07-start-services", "サービスを起動", StepType.RunPowerShell, [backup.StepId], startArgs,
        ServiceCheck(servicesJson, "running"), ServiceCheck(servicesJson, "running"),
        new StepAction { Type = StepType.RunPowerShell, Arguments = stopArgs }, ServiceCheck(servicesJson, "stopped"), 1800);
    steps.Add(start);

    var current = start.StepId;
    if (parameters.Minio.Enabled)
    {
      var minioState = "${workRoot}\\minio\\state.json";
      var minioCommon = new[]
      {
        "-InstallRoot", installRoot,
        "-ClientPath", PackagePath("payload/legacy", parameters.Minio.ClientSourcePath),
        "-User", parameters.Minio.User,
        "-PoliciesJson", JsonSerializer.Serialize(parameters.Minio.Policies),
        "-BucketsJson", JsonSerializer.Serialize(parameters.Minio.Buckets),
        "-StatePath", minioState
      };
      var minioApply = PowerShellArgs("payload/install/configure-minio.ps1", ["-Action", "apply", .. minioCommon]);
      var minioVerify = PowerShellAction("payload/install/configure-minio.ps1", ["-Action", "verify", .. minioCommon]);
      var minioRollback = PowerShellAction("payload/install/configure-minio.ps1", ["-Action", "rollback", .. minioCommon]);
      var minioRollbackVerify = PowerShellAction("payload/install/configure-minio.ps1", ["-Action", "verifyRollback", .. minioCommon]);
      var minio = Mutable("08-minio", "ストレージ権限と bucket を設定", StepType.RunPowerShell, [current], minioApply,
          minioVerify, minioVerify, minioRollback, minioRollbackVerify, 900);
      steps.Add(minio);
      current = minio.StepId;
    }

    if (parameters.StartupTask.Enabled)
    {
      var taskState = "${workRoot}\\scheduled-task\\state.json";
      var taskCommon = new[] { "-InstallRoot", installRoot, "-TaskName", parameters.StartupTask.TaskName, "-StatePath", taskState };
      var taskApply = PowerShellArgs("payload/install/configure-startup-task.ps1", ["-Action", "apply", .. taskCommon]);
      var taskVerify = PowerShellAction("payload/install/configure-startup-task.ps1", ["-Action", "verify", .. taskCommon]);
      var taskRollback = PowerShellAction("payload/install/configure-startup-task.ps1", ["-Action", "rollback", .. taskCommon]);
      var taskRollbackVerify = PowerShellAction("payload/install/configure-startup-task.ps1", ["-Action", "verifyRollback", .. taskCommon]);
      var task = Mutable("09-startup-task", "Windows 起動タスクを設定", StepType.RunPowerShell, [current], taskApply,
          taskVerify, taskVerify, taskRollback, taskRollbackVerify);
      steps.Add(task);
      current = task.StepId;
    }

    var tenant = parameters.Tenant;
    var tenantArguments = DatabaseArgs("applyTenant", configPath,
        ("scripts", JsonSerializer.Serialize(tenantScripts)),
        ("publicUrl", tenant.PublicUrl),
        ("employeeNumberLength", tenant.EmployeeNumberLength.ToString()),
        ("enableLecture", tenant.EnableLecture.ToString()),
        ("hostAddress", tenant.ResourceDistribution.HostAddress),
        ("cpuCores", tenant.ResourceDistribution.CpuCores.ToString()),
        ("ramMegabytes", tenant.ResourceDistribution.RamMegabytes.ToString()));
    var tenantProbe = DatabaseCheck("tenantConfigured", configPath,
        ("publicUrl", tenant.PublicUrl),
        ("employeeNumberLength", tenant.EmployeeNumberLength.ToString()),
        ("enableLecture", tenant.EnableLecture.ToString()),
        ("hostAddress", tenant.ResourceDistribution.HostAddress),
        ("cpuCores", tenant.ResourceDistribution.CpuCores.ToString()),
        ("ramMegabytes", tenant.ResourceDistribution.RamMegabytes.ToString()));
    var tenantStep = Mutable("10-tenant", "Tenant 初期 SQL と顧客パラメータを適用", StepType.RunPostgreSql,
        [current], tenantArguments, tenantProbe, tenantProbe,
        new StepAction { Type = StepType.RunPostgreSql, Arguments = DatabaseArgs("noop", configPath) },
        DatabaseCheck("databaseExists", configPath, ("database", backupDatabase)), 3600);
    steps.Add(tenantStep);

    var health = ReadOnly("11-health", "ログイン画面の動作を確認", StepType.HttpCheck,
        new Dictionary<string, string>
        {
          ["url"] = parameters.HealthCheck.Url,
          ["expectedStatus"] = parameters.HealthCheck.ExpectedStatus.ToString()
        }, [tenantStep.StepId]);
    steps.Add(health);
    return steps;
  }

  private static PackageStep ReadOnly(
      string code,
      string name,
      StepType type,
      IReadOnlyDictionary<string, string> arguments,
      IReadOnlyList<Guid>? dependsOn = null) => new()
      {
        StepId = StableStepId(code),
        Type = type,
        Name = name,
        DependsOn = dependsOn ?? [],
        Arguments = arguments
      };

  private static PackageStep Mutable(
      string code,
      string name,
      StepType type,
      IReadOnlyList<Guid> dependsOn,
      IReadOnlyDictionary<string, string> arguments,
      StepAction probe,
      StepAction successProbe,
      StepAction rollback,
      StepAction rollbackProbe,
      int timeoutSeconds = 900) => new()
      {
        StepId = StableStepId(code),
        Type = type,
        Name = name,
        DependsOn = dependsOn,
        Arguments = arguments,
        Probe = probe,
        SuccessProbe = successProbe,
        Rollback = rollback,
        RollbackProbe = rollbackProbe,
        TimeoutSeconds = timeoutSeconds
      };

  private static StepAction Check(string mode, params (string Key, string Value)[] arguments)
  {
    var values = arguments.ToDictionary(item => item.Key, item => item.Value);
    values["mode"] = mode;
    return new StepAction { Type = StepType.ConfigurationCheck, Arguments = values };
  }

  private static StepAction ServiceCheck(string namesJson, string expected) => Check("services", ("names", namesJson), ("expected", expected));

  private static Dictionary<string, string> PowerShellArgs(string script, params string[] arguments) => new()
  {
    ["script"] = script,
    ["arguments"] = JsonSerializer.Serialize(arguments)
  };

  private static StepAction PowerShellAction(string script, params string[] arguments) => new()
  {
    Type = StepType.RunPowerShell,
    Arguments = PowerShellArgs(script, arguments)
  };

  private static Dictionary<string, string> DatabaseArgs(
      string operation,
      string configPath,
      params (string Key, string Value)[] arguments)
  {
    var values = arguments.ToDictionary(item => item.Key, item => item.Value);
    values["operation"] = operation;
    values["configPath"] = configPath;
    return values;
  }

  private static StepAction DatabaseCheck(
      string operation,
      string configPath,
      params (string Key, string Value)[] arguments) => new()
      {
        Type = StepType.DatabaseObjectCheck,
        Arguments = DatabaseArgs(operation, configPath, arguments)
      };

  private static Guid StableStepId(string code)
  {
    var hash = SHA256.HashData(Encoding.UTF8.GetBytes("shomujimu-initial-install/" + code));
    return new Guid(hash.AsSpan(0, 16));
  }

  private static void RequireLegacyFile(string legacyRoot, string relativePath)
  {
    var root = Path.GetFullPath(legacyRoot) + Path.DirectorySeparatorChar;
    var target = Path.GetFullPath(Path.Combine(legacyRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
      throw new LegacyPackageInspectionException($"初期導入ファイルがありません: {relativePath}");
  }

  private static string PackagePath(string prefix, string relative) =>
      $"{prefix.TrimEnd('/')}/{relative.Replace('\\', '/').TrimStart('/')}";
}
