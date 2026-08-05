using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;

namespace ShomuJimuInstaller.Core.Tests;

public sealed class InitialInstallationParameterValidatorTests
{
  [Fact]
  public void Validate_AcceptsCompleteOfflineInstallationParameters()
  {
    var result = new InitialInstallationParameterValidator().Validate(ValidParameters());

    Assert.True(result.IsValid, string.Join(" | ", result.Issues.Select(item => item.Message)));
  }

  [Fact]
  public void Validate_RejectsUnsafeAndIncompleteParameters()
  {
    var parameters = ValidParameters() with
    {
      InstallRoot = "relative",
      Certificate = new CertificateProvisioning
      {
        Mode = CertificateProvisioningMode.PackageFiles,
        DestinationRelativePath = "../outside"
      },
      Minio = ValidParameters().Minio with { ClientSourcePath = "../mc.exe", Policies = [] },
      Tenant = ValidParameters().Tenant with { EmployeeNumberLength = 0 },
      HealthCheck = new HealthCheckProvisioning { Url = "file:///local", ExpectedStatus = 700 }
    };

    var result = new InitialInstallationParameterValidator().Validate(parameters);

    Assert.Contains(result.Issues, item => item.Code == "INSTALL_ROOT_INVALID");
    Assert.Contains(result.Issues, item => item.Code == "CERTIFICATE_FILES_REQUIRED");
    Assert.Contains(result.Issues, item => item.Code == "MINIO_CLIENT_PATH_INVALID");
    Assert.Contains(result.Issues, item => item.Code == "EMPLOYEE_NUMBER_LENGTH_INVALID");
    Assert.Contains(result.Issues, item => item.Code == "URL_INVALID");
  }

  internal static InitialInstallationParameters ValidParameters() => new()
  {
    SchemaVersion = "1.0",
    InstallRoot = @"C:\OneHrStandalone",
    Minio = new MinioProvisioning
    {
      ClientSourcePath = "tools/mc.exe"
    },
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
    HealthCheck = new HealthCheckProvisioning
    {
      Url = "https://example.invalid:9434/login"
    }
  };
}
