using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Presentation;

namespace ShomuJimuInstaller.Core.Tests;

public sealed class ExecutionVerificationPlanTests
{
  [Fact]
  public void Count_IncludesReadOnlyChecksAndMutableSuccessProbes()
  {
    var steps = new[]
    {
      Step(StepType.ConfigurationCheck),
      Step(StepType.HttpCheck),
      Step(StepType.RunPowerShell, new StepAction { Type = StepType.ConfigurationCheck }),
      Step(StepType.RunProcess)
    };

    Assert.Equal(3, ExecutionVerificationPlan.Count(steps));
  }

  private static PackageStep Step(StepType type, StepAction? successProbe = null) => new()
  {
    StepId = Guid.NewGuid(),
    Type = type,
    Name = "test",
    SuccessProbe = successProbe
  };
}
