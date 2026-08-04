using PhrInstaller.Core.Models;
using PhrInstaller.Core.Validation;

namespace PhrInstaller.Core.Tests;

public sealed class ManifestValidatorTests
{
    private readonly ManifestValidator _validator = new();

    [Fact]
    public void ValidManifest_Passes()
    {
        var manifest = ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [ManifestFactory.MutableStep()]);
        Assert.True(_validator.Validate(manifest).IsValid);
    }

    [Fact]
    public void MutableStepWithoutRollback_IsRejected()
    {
        var step = ManifestFactory.MutableStep() with { Rollback = null };
        var result = _validator.Validate(ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [step]));
        Assert.Contains(result.Issues, issue => issue.Code == "ROLLBACK_REQUIRED");
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("payload\\secret.txt")]
    [InlineData("C:/secret.txt")]
    [InlineData("payload/../secret.txt")]
    public void UnsafePackagePath_IsRejected(string path)
    {
        var manifest = ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0") with
        {
            Files = [new PackageFile { Path = path, Sha256 = new string('a', 64), Size = 1 }]
        };
        Assert.Contains(_validator.Validate(manifest).Issues, issue => issue.Code == "FILE_PATH_UNSAFE");
    }

    [Fact]
    public void StepCycle_IsRejected()
    {
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var manifest = ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps:
        [
            ManifestFactory.ReadOnlyStep(firstId, [secondId]),
            ManifestFactory.ReadOnlyStep(secondId, [firstId])
        ]);
        Assert.Contains(_validator.Validate(manifest).Issues, issue => issue.Code == "STEP_CYCLE");
    }
}

