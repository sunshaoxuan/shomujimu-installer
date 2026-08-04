using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;

namespace ShomuJimuInstaller.Core.Tests;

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
  [InlineData("probe", "IDEMPOTENCY_PROBE_REQUIRED")]
  [InlineData("successProbe", "SUCCESS_PROBE_REQUIRED")]
  [InlineData("rollbackProbe", "ROLLBACK_PROBE_REQUIRED")]
  public void MutableStepWithoutRequiredProbe_IsRejected(string field, string issueCode)
  {
    var original = ManifestFactory.MutableStep();
    var step = field switch
    {
      "probe" => original with { Probe = null },
      "successProbe" => original with { SuccessProbe = null },
      _ => original with { RollbackProbe = null }
    };
    var result = _validator.Validate(ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [step]));
    Assert.Contains(result.Issues, issue => issue.Code == issueCode);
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

