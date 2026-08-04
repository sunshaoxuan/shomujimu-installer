using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhrInstaller.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter<PackageKind>))]
public enum PackageKind
{
    Initial,
    Patch,
    TrustUpdate
}

[JsonConverter(typeof(JsonStringEnumConverter<StepType>))]
public enum StepType
{
    ExtractArchive,
    ReplacePath,
    RunPowerShell,
    RunProcess,
    RunPostgreSql,
    RunOracleSql,
    ManageWindowsService,
    ManageScheduledTask,
    ConfigureFirewall,
    InstallCertificate,
    ConfigureMinio,
    HttpCheck,
    DatabaseObjectCheck,
    BusinessCheckpoint
}

public sealed record PackageManifest
{
    public required string SchemaVersion { get; init; }
    public required Guid PackageId { get; init; }
    public required PackageKind PackageKind { get; init; }
    public required Guid CustomerId { get; init; }
    public required Guid EnvironmentId { get; init; }
    public required Guid ProductId { get; init; }
    public required string ProductVersion { get; init; }
    public required string DisplayVersion { get; init; }
    public required string ReleaseSequence { get; init; }
    public string? SourceReleaseSequence { get; init; }
    public required string MinimumInstallerVersion { get; init; }
    public required PackageTarget Target { get; init; }
    public IReadOnlyList<PackageRequirement> Requires { get; init; } = [];
    public IReadOnlyList<Guid> Conflicts { get; init; } = [];
    public IReadOnlyList<ComponentVersion> Components { get; init; } = [];
    public IReadOnlyList<PackageFile> Files { get; init; } = [];
    public IReadOnlyList<PackageStep> Steps { get; init; } = [];

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static PackageManifest Parse(ReadOnlySpan<byte> json)
    {
        return JsonSerializer.Deserialize<PackageManifest>(json, JsonOptions)
            ?? throw new JsonException("manifest.json が空です。");
    }

    public byte[] ToJsonBytes() => JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions);
}

public sealed record PackageTarget
{
    public int MinimumWindowsBuild { get; init; } = 20348;
    public string Architecture { get; init; } = "x64";
}

public sealed record PackageRequirement
{
    public Guid? PackageId { get; init; }
    public string? MinimumReleaseSequence { get; init; }
    public string? MaximumReleaseSequence { get; init; }
    public string? MinimumProductVersion { get; init; }
    public string? MaximumProductVersion { get; init; }
}

public sealed record ComponentVersion
{
    public required Guid ComponentId { get; init; }
    public required string Code { get; init; }
    public required string Version { get; init; }
}

public sealed record PackageFile
{
    public required string Path { get; init; }
    public required string Sha256 { get; init; }
    public required long Size { get; init; }
}

public sealed record PackageStep
{
    public required Guid StepId { get; init; }
    public required StepType Type { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<Guid> DependsOn { get; init; } = [];
    public int TimeoutSeconds { get; init; } = 900;
    public int MaxAttempts { get; init; } = 1;
    public IReadOnlyDictionary<string, string> Arguments { get; init; } = new Dictionary<string, string>();
    public StepAction? Probe { get; init; }
    public StepAction? Rollback { get; init; }
    public StepAction? RollbackProbe { get; init; }
}

public sealed record StepAction
{
    public required StepType Type { get; init; }
    public IReadOnlyDictionary<string, string> Arguments { get; init; } = new Dictionary<string, string>();
}

