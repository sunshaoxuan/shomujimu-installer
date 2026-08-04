using PhrInstaller.Core.Models;
using PhrInstaller.Core.Planning;

namespace PhrInstaller.Core.Tests;

public sealed class PackagePlannerTests
{
    private readonly PackagePlanner _planner = new();

    private static InstalledEnvironment Current(IReadOnlySet<Guid>? packages = null) => new(
        ManifestFactory.CustomerId,
        ManifestFactory.EnvironmentId,
        ManifestFactory.ProductId,
        "1.5.0",
        "2026.06.26.0",
        packages ?? new HashSet<Guid>());

    [Fact]
    public void ConsecutivePatches_AreOrdered()
    {
        var july = ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0");
        var august = ManifestFactory.Patch("2026.07.26.0", "2026.08.26.0",
            requires: [new PackageRequirement { PackageId = july.PackageId }]);
        var plan = _planner.CreatePlan(Current(), [august, july], "1.0.0");
        Assert.Equal([july.PackageId, august.PackageId], plan.Packages.Select(package => package.PackageId));
    }

    [Fact]
    public void MultiplePatchesFromSameRelease_AreAmbiguous()
    {
        var first = ManifestFactory.Patch("2026.06.26.0", "2026.07.20.0");
        var second = ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0");
        var exception = Assert.Throws<PackagePlanningException>(() => _planner.CreatePlan(Current(), [first, second], "1.0.0"));
        Assert.Equal("CHAIN_AMBIGUOUS", exception.Code);
    }

    [Fact]
    public void LaterPatchWithoutIntermediate_IsGap()
    {
        var august = ManifestFactory.Patch("2026.07.26.0", "2026.08.26.0");
        var exception = Assert.Throws<PackagePlanningException>(() => _planner.CreatePlan(Current(), [august], "1.0.0"));
        Assert.Equal("CHAIN_GAP", exception.Code);
    }

    [Fact]
    public void WrongCustomer_IsRejected()
    {
        var patch = ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0") with { CustomerId = Guid.NewGuid() };
        var exception = Assert.Throws<PackagePlanningException>(() => _planner.CreatePlan(Current(), [patch], "1.0.0"));
        Assert.Equal("TARGET_MISMATCH", exception.Code);
    }
}

