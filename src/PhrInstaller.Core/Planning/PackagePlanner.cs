using PhrInstaller.Core.Models;

namespace PhrInstaller.Core.Planning;

public sealed record InstalledEnvironment(
    Guid CustomerId,
    Guid EnvironmentId,
    Guid ProductId,
    string ProductVersion,
    string ReleaseSequence,
    IReadOnlySet<Guid> InstalledPackageIds,
    bool RecoveryRequired = false);

public sealed record PackagePlan(IReadOnlyList<PackageManifest> Packages)
{
    public bool IsEmpty => Packages.Count == 0;
    public string? TargetReleaseSequence => Packages.LastOrDefault()?.ReleaseSequence;
}

public sealed class PackagePlanningException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class PackagePlanner
{
    public PackagePlan CreatePlan(
        InstalledEnvironment current,
        IEnumerable<PackageManifest> candidates,
        string installerVersion)
    {
        if (current.RecoveryRequired)
            throw new PackagePlanningException("RECOVERY_REQUIRED", "環境は RecoveryRequired です。");

        var installer = SemVersion.Parse(installerVersion);
        var currentRelease = ReleaseSequence.Parse(current.ReleaseSequence);
        var installed = new HashSet<Guid>(current.InstalledPackageIds);
        var eligible = candidates
            .Where(package => package.PackageKind == PackageKind.Patch)
            .Where(package => package.CustomerId == current.CustomerId
                && package.EnvironmentId == current.EnvironmentId
                && package.ProductId == current.ProductId)
            .Where(package => SemVersion.Parse(package.MinimumInstallerVersion).CompareTo(installer) <= 0)
            .Where(package => ReleaseSequence.Parse(package.ReleaseSequence).CompareTo(currentRelease) > 0)
            .ToList();

        var incompatibleTargetCount = candidates.Count(package => package.PackageKind == PackageKind.Patch
            && (package.CustomerId != current.CustomerId || package.EnvironmentId != current.EnvironmentId || package.ProductId != current.ProductId));
        if (incompatibleTargetCount > 0)
            throw new PackagePlanningException("TARGET_MISMATCH", "異なる顧客、環境、製品向けのパッケージが含まれています。");

        var plan = new List<PackageManifest>();
        var cursor = currentRelease;
        var seenReleases = new HashSet<ReleaseSequence> { cursor };

        while (true)
        {
            var next = eligible
                .Where(package => ReleaseSequence.Parse(package.SourceReleaseSequence!).Equals(cursor))
                .OrderBy(package => ReleaseSequence.Parse(package.ReleaseSequence))
                .ToList();

            if (next.Count == 0) break;
            if (next.Count > 1)
                throw new PackagePlanningException("CHAIN_AMBIGUOUS", $"{cursor} からのパッチが複数あります。");

            var selected = next[0];
            if (selected.Conflicts.Any(installed.Contains))
                throw new PackagePlanningException("PACKAGE_CONFLICT", $"競合パッケージがあります: {selected.PackageId}");
            if (!RequirementsSatisfied(selected, current, installed))
                throw new PackagePlanningException("REQUIREMENT_UNSATISFIED", $"前提パッケージまたはバージョンが不足しています: {selected.PackageId}");

            var target = ReleaseSequence.Parse(selected.ReleaseSequence);
            if (!seenReleases.Add(target))
                throw new PackagePlanningException("CHAIN_CYCLE", "パッチチェーンに循環があります。");

            plan.Add(selected);
            installed.Add(selected.PackageId);
            cursor = target;
            eligible.Remove(selected);
        }

        if (eligible.Count > 0)
            throw new PackagePlanningException("CHAIN_GAP", $"{cursor} 以降のパッチチェーンに欠落があります。");

        return new PackagePlan(plan);
    }

    private static bool RequirementsSatisfied(PackageManifest package, InstalledEnvironment current, HashSet<Guid> installed)
    {
        var currentRelease = ReleaseSequence.Parse(current.ReleaseSequence);
        var product = SemVersion.Parse(current.ProductVersion);
        foreach (var requirement in package.Requires)
        {
            if (requirement.PackageId is { } id && !installed.Contains(id)) return false;
            if (requirement.MinimumReleaseSequence is { } minRelease && currentRelease.CompareTo(ReleaseSequence.Parse(minRelease)) < 0) return false;
            if (requirement.MaximumReleaseSequence is { } maxRelease && currentRelease.CompareTo(ReleaseSequence.Parse(maxRelease)) > 0) return false;
            if (requirement.MinimumProductVersion is { } minProduct && product.CompareTo(SemVersion.Parse(minProduct)) < 0) return false;
            if (requirement.MaximumProductVersion is { } maxProduct && product.CompareTo(SemVersion.Parse(maxProduct)) > 0) return false;
        }

        return true;
    }
}
