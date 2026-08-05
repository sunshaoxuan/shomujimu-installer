using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShomuJimuInstaller.Core.Models;

public sealed record InitialInstallationParameters
{
  public required string SchemaVersion { get; init; }
  public required string InstallRoot { get; init; }
  public CertificateProvisioning Certificate { get; init; } = new();
  public required MinioProvisioning Minio { get; init; }
  public required TenantProvisioning Tenant { get; init; }
  public StartupTaskProvisioning StartupTask { get; init; } = new();
  public required HealthCheckProvisioning HealthCheck { get; init; }

  public static JsonSerializerOptions JsonOptions { get; } = new()
  {
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
  };

  public static InitialInstallationParameters Parse(ReadOnlySpan<byte> json) =>
      JsonSerializer.Deserialize<InitialInstallationParameters>(json, JsonOptions)
      ?? throw new JsonException("initial-install-parameters.json が空です。");
}

[JsonConverter(typeof(JsonStringEnumConverter<CertificateProvisioningMode>))]
public enum CertificateProvisioningMode
{
  PreProvisioned,
  PackageFiles
}

public sealed record CertificateProvisioning
{
  public CertificateProvisioningMode Mode { get; init; } = CertificateProvisioningMode.PreProvisioned;
  public string DestinationRelativePath { get; init; } = "WebServer/nginx/ohr-cicd/conf_prod";
  public IReadOnlyList<CertificatePayloadFile> Files { get; init; } = [];
}

public sealed record CertificatePayloadFile
{
  public required string SourcePath { get; init; }
  public required string FileName { get; init; }
}

public sealed record MinioProvisioning
{
  public bool Enabled { get; init; } = true;
  public required string ClientSourcePath { get; init; }
  public string User { get; init; } = "public";
  public IReadOnlyList<string> Policies { get; init; } =
      ["consoleAdmin", "diagnostics", "public-policy", "readonly", "readwrite", "writeonly"];
  public IReadOnlyList<string> Buckets { get; init; } = [];
}

public sealed record TenantProvisioning
{
  public required string PublicUrl { get; init; }
  public int EmployeeNumberLength { get; init; }
  public bool EnableLecture { get; init; } = true;
  public required ResourceDistributionProvisioning ResourceDistribution { get; init; }
}

public sealed record ResourceDistributionProvisioning
{
  public required string HostAddress { get; init; }
  public int CpuCores { get; init; }
  public int RamMegabytes { get; init; }
}

public sealed record StartupTaskProvisioning
{
  public bool Enabled { get; init; } = true;
  public string TaskName { get; init; } = "OhrStandaloneAutoStart";
}

public sealed record HealthCheckProvisioning
{
  public required string Url { get; init; }
  public int ExpectedStatus { get; init; } = 200;
}
