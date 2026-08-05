using System.Text.RegularExpressions;
using ShomuJimuInstaller.Core.Models;

namespace ShomuJimuInstaller.Core.Validation;

public sealed partial class InitialInstallationParameterValidator
{
  [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,62}$")]
  private static partial Regex SafeNamePattern();

  public ValidationResult Validate(InitialInstallationParameters parameters)
  {
    var result = new ValidationResult();
    if (parameters.SchemaVersion != "1.0")
      result.Add("INITIAL_PARAMETERS_SCHEMA_UNSUPPORTED", "schemaVersion は 1.0 である必要があります。", "schemaVersion");

    ValidateInstallRoot(parameters.InstallRoot, result);
    ValidateCertificate(parameters.Certificate, result);
    ValidateMinio(parameters.Minio, result);
    ValidateTenant(parameters.Tenant, result);
    ValidateStartupTask(parameters.StartupTask, result);
    ValidateUrl(parameters.HealthCheck.Url, "healthCheck.url", result);
    if (parameters.HealthCheck.ExpectedStatus is < 100 or > 599)
      result.Add("HEALTH_STATUS_INVALID", "expectedStatus は 100 から 599 の範囲です。", "healthCheck.expectedStatus");
    return result;
  }

  private static void ValidateInstallRoot(string value, ValidationResult result)
  {
    if (string.IsNullOrWhiteSpace(value) || !Path.IsPathRooted(value))
    {
      result.Add("INSTALL_ROOT_INVALID", "installRoot は絶対パスである必要があります。", "installRoot");
      return;
    }

    var full = Path.GetFullPath(value);
    if (string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar),
        StringComparison.OrdinalIgnoreCase))
      result.Add("INSTALL_ROOT_IS_VOLUME", "installRoot にドライブ直下は指定できません。", "installRoot");
  }

  private static void ValidateCertificate(CertificateProvisioning certificate, ValidationResult result)
  {
    if (!ManifestValidator.IsSafePackagePath(certificate.DestinationRelativePath.Replace('\\', '/')))
      result.Add("CERTIFICATE_DESTINATION_INVALID", "証明書配置先は安全な相対パスである必要があります。", "certificate.destinationRelativePath");
    if (certificate.Mode == CertificateProvisioningMode.PackageFiles && certificate.Files.Count == 0)
      result.Add("CERTIFICATE_FILES_REQUIRED", "packageFiles では証明書ファイルが必要です。", "certificate.files");
    foreach (var file in certificate.Files)
    {
      if (!ManifestValidator.IsSafePackagePath(file.SourcePath.Replace('\\', '/')))
        result.Add("CERTIFICATE_SOURCE_INVALID", "証明書 sourcePath が不正です。", file.SourcePath);
      if (Path.GetFileName(file.FileName) != file.FileName || string.IsNullOrWhiteSpace(file.FileName))
        result.Add("CERTIFICATE_NAME_INVALID", "証明書 fileName が不正です。", file.FileName);
    }
  }

  private static void ValidateMinio(MinioProvisioning minio, ValidationResult result)
  {
    if (!minio.Enabled) return;
    if (!ManifestValidator.IsSafePackagePath(minio.ClientSourcePath.Replace('\\', '/')))
      result.Add("MINIO_CLIENT_PATH_INVALID", "MinIO clientSourcePath が不正です。", "minio.clientSourcePath");
    if (!SafeNamePattern().IsMatch(minio.User)) result.Add("MINIO_USER_INVALID", "MinIO user が不正です。", "minio.user");
    if (minio.Policies.Count == 0) result.Add("MINIO_POLICIES_REQUIRED", "MinIO policy が必要です。", "minio.policies");
    foreach (var name in minio.Policies.Concat(minio.Buckets))
      if (!SafeNamePattern().IsMatch(name)) result.Add("MINIO_NAME_INVALID", "MinIO 名称が不正です。", name);
  }

  private static void ValidateTenant(TenantProvisioning tenant, ValidationResult result)
  {
    ValidateUrl(tenant.PublicUrl, "tenant.publicUrl", result);
    if (tenant.EmployeeNumberLength is < 1 or > 64)
      result.Add("EMPLOYEE_NUMBER_LENGTH_INVALID", "employeeNumberLength は 1 から 64 の範囲です。", "tenant.employeeNumberLength");
    if (string.IsNullOrWhiteSpace(tenant.ResourceDistribution.HostAddress))
      result.Add("RESOURCE_HOST_REQUIRED", "resourceDistribution.hostAddress が必要です。", "tenant.resourceDistribution.hostAddress");
    if (tenant.ResourceDistribution.CpuCores is < 1 or > 4096)
      result.Add("RESOURCE_CPU_INVALID", "cpuCores は 1 から 4096 の範囲です。", "tenant.resourceDistribution.cpuCores");
    if (tenant.ResourceDistribution.RamMegabytes is < 128 or > 16_777_216)
      result.Add("RESOURCE_RAM_INVALID", "ramMegabytes は 128 から 16777216 の範囲です。", "tenant.resourceDistribution.ramMegabytes");
  }

  private static void ValidateStartupTask(StartupTaskProvisioning task, ValidationResult result)
  {
    if (task.Enabled && !SafeNamePattern().IsMatch(task.TaskName))
      result.Add("STARTUP_TASK_NAME_INVALID", "startupTask.taskName が不正です。", "startupTask.taskName");
  }

  private static void ValidateUrl(string value, string location, ValidationResult result)
  {
    if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
      result.Add("URL_INVALID", "http または https の絶対 URL が必要です。", location);
  }
}
