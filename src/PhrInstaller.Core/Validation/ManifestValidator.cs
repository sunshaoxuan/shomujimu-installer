using System.Text.RegularExpressions;
using PhrInstaller.Core.Models;

namespace PhrInstaller.Core.Validation;

public sealed partial class ManifestValidator
{
    private static readonly HashSet<StepType> ReadOnlyStepTypes =
    [
        StepType.HttpCheck,
        StepType.DatabaseObjectCheck,
        StepType.BusinessCheckpoint
    ];

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Pattern();

    public ValidationResult Validate(PackageManifest manifest)
    {
        var result = new ValidationResult();
        ValidateIdentity(manifest, result);
        ValidateVersions(manifest, result);
        ValidateTarget(manifest, result);
        ValidateFiles(manifest, result);
        ValidateComponents(manifest, result);
        ValidateRequirements(manifest, result);
        ValidateSteps(manifest, result);
        return result;
    }

    public static bool IsSafePackagePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith('/') || path.StartsWith('\\')) return false;
        if (path.Contains('\\') || path.Contains(':')) return false;
        var parts = path.Split('/');
        return parts.All(part => !string.IsNullOrWhiteSpace(part) && part is not "." and not "..");
    }

    private static void ValidateIdentity(PackageManifest manifest, ValidationResult result)
    {
        if (manifest.SchemaVersion != "1.0") result.Add("SCHEMA_UNSUPPORTED", "schemaVersion は 1.0 である必要があります。", "schemaVersion");
        if (manifest.PackageId == Guid.Empty) result.Add("ID_EMPTY", "packageId が空です。", "packageId");
        if (manifest.CustomerId == Guid.Empty) result.Add("ID_EMPTY", "customerId が空です。", "customerId");
        if (manifest.EnvironmentId == Guid.Empty) result.Add("ID_EMPTY", "environmentId が空です。", "environmentId");
        if (manifest.ProductId == Guid.Empty) result.Add("ID_EMPTY", "productId が空です。", "productId");
    }

    private static void ValidateVersions(PackageManifest manifest, ValidationResult result)
    {
        if (!SemVersion.TryParse(manifest.ProductVersion, out _)) result.Add("PRODUCT_VERSION_INVALID", "productVersion が SemVer ではありません。", "productVersion");
        if (!SemVersion.TryParse(manifest.MinimumInstallerVersion, out _)) result.Add("INSTALLER_VERSION_INVALID", "minimumInstallerVersion が SemVer ではありません。", "minimumInstallerVersion");
        if (!ReleaseSequence.TryParse(manifest.ReleaseSequence, out var target)) result.Add("RELEASE_INVALID", "releaseSequence が yyyy.MM.dd.revision ではありません。", "releaseSequence");

        if (manifest.PackageKind == PackageKind.Patch)
        {
            if (!ReleaseSequence.TryParse(manifest.SourceReleaseSequence, out var source))
            {
                result.Add("SOURCE_RELEASE_REQUIRED", "Patch には sourceReleaseSequence が必要です。", "sourceReleaseSequence");
            }
            else if (ReleaseSequence.TryParse(manifest.ReleaseSequence, out target) && source.CompareTo(target) >= 0)
            {
                result.Add("RELEASE_NOT_FORWARD", "Patch の releaseSequence は sourceReleaseSequence より後である必要があります。", "releaseSequence");
            }
        }
    }

    private static void ValidateTarget(PackageManifest manifest, ValidationResult result)
    {
        if (!string.Equals(manifest.Target.Architecture, "x64", StringComparison.OrdinalIgnoreCase)) result.Add("ARCH_UNSUPPORTED", "architecture は x64 である必要があります。", "target.architecture");
        if (manifest.Target.MinimumWindowsBuild < 20348) result.Add("WINDOWS_BUILD_INVALID", "minimumWindowsBuild は 20348 以上である必要があります。", "target.minimumWindowsBuild");
    }

    private static void ValidateFiles(PackageManifest manifest, ValidationResult result)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            if (!IsSafePackagePath(file.Path) || !(file.Path.StartsWith("payload/", StringComparison.Ordinal) || file.Path.StartsWith("evidence/", StringComparison.Ordinal)))
                result.Add("FILE_PATH_UNSAFE", "file path は payload または evidence 配下の安全な相対パスである必要があります。", file.Path);
            if (!paths.Add(file.Path)) result.Add("FILE_DUPLICATE", "file path が重複しています。", file.Path);
            if (!Sha256Pattern().IsMatch(file.Sha256)) result.Add("FILE_HASH_INVALID", "SHA-256 は 64 桁の 16 進数である必要があります。", file.Path);
            if (file.Size < 0) result.Add("FILE_SIZE_INVALID", "file size は 0 以上である必要があります。", file.Path);
        }
    }

    private static void ValidateComponents(PackageManifest manifest, ValidationResult result)
    {
        var ids = new HashSet<Guid>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in manifest.Components)
        {
            if (component.ComponentId == Guid.Empty || !ids.Add(component.ComponentId)) result.Add("COMPONENT_ID_INVALID", "componentId が空または重複しています。", component.Code);
            if (string.IsNullOrWhiteSpace(component.Code) || !codes.Add(component.Code)) result.Add("COMPONENT_CODE_INVALID", "component code が空または重複しています。", component.Code);
            if (string.IsNullOrWhiteSpace(component.Version)) result.Add("COMPONENT_VERSION_EMPTY", "component version が空です。", component.Code);
        }
    }

    private static void ValidateRequirements(PackageManifest manifest, ValidationResult result)
    {
        foreach (var requirement in manifest.Requires)
        {
            if (requirement.PackageId == Guid.Empty) result.Add("REQUIREMENT_ID_EMPTY", "requires.packageId が空です。", "requires");
            ValidateOptionalRelease(requirement.MinimumReleaseSequence, "minimumReleaseSequence", result);
            ValidateOptionalRelease(requirement.MaximumReleaseSequence, "maximumReleaseSequence", result);
            ValidateOptionalSemVer(requirement.MinimumProductVersion, "minimumProductVersion", result);
            ValidateOptionalSemVer(requirement.MaximumProductVersion, "maximumProductVersion", result);
        }
    }

    private static void ValidateSteps(PackageManifest manifest, ValidationResult result)
    {
        var ids = new HashSet<Guid>();
        foreach (var step in manifest.Steps)
        {
            if (step.StepId == Guid.Empty || !ids.Add(step.StepId)) result.Add("STEP_ID_INVALID", "stepId が空または重複しています。", step.Name);
            if (string.IsNullOrWhiteSpace(step.Name)) result.Add("STEP_NAME_EMPTY", "step name が空です。", step.StepId.ToString());
            if (step.TimeoutSeconds is < 1 or > 86400) result.Add("STEP_TIMEOUT_INVALID", "timeoutSeconds は 1 から 86400 の範囲です。", step.Name);
            if (step.MaxAttempts is < 1 or > 5) result.Add("STEP_ATTEMPTS_INVALID", "maxAttempts は 1 から 5 の範囲です。", step.Name);
            if (!ReadOnlyStepTypes.Contains(step.Type) && step.Rollback is null) result.Add("ROLLBACK_REQUIRED", "変更ステップには rollback が必要です。", step.Name);
            if (step.Type == StepType.RunOracleSql && step.Rollback?.Type != StepType.RunOracleSql) result.Add("ORACLE_ROLLBACK_REQUIRED", "Oracle SQL には Oracle SQL の補償が必要です。", step.Name);
        }

        foreach (var step in manifest.Steps)
        {
            foreach (var dependency in step.DependsOn)
            {
                if (!ids.Contains(dependency)) result.Add("STEP_DEPENDENCY_MISSING", "dependsOn の stepId が存在しません。", step.Name);
                if (dependency == step.StepId) result.Add("STEP_SELF_DEPENDENCY", "step は自分自身に依存できません。", step.Name);
            }
        }

        if (HasCycle(manifest.Steps)) result.Add("STEP_CYCLE", "steps に循環依存があります。", "steps");
    }

    private static bool HasCycle(IReadOnlyList<PackageStep> steps)
    {
        var map = steps.ToDictionary(step => step.StepId);
        var state = new Dictionary<Guid, int>();
        bool Visit(Guid id)
        {
            if (state.TryGetValue(id, out var current)) return current == 1;
            state[id] = 1;
            if (map.TryGetValue(id, out var step))
            {
                foreach (var dependency in step.DependsOn)
                {
                    if (Visit(dependency)) return true;
                }
            }
            state[id] = 2;
            return false;
        }

        return steps.Any(step => Visit(step.StepId));
    }

    private static void ValidateOptionalRelease(string? value, string location, ValidationResult result)
    {
        if (value is not null && !ReleaseSequence.TryParse(value, out _)) result.Add("RELEASE_RANGE_INVALID", $"{location} が不正です。", location);
    }

    private static void ValidateOptionalSemVer(string? value, string location, ValidationResult result)
    {
        if (value is not null && !SemVersion.TryParse(value, out _)) result.Add("VERSION_RANGE_INVALID", $"{location} が不正です。", location);
    }
}

