using ShomuJimuInstaller.Core.Models;

namespace ShomuJimuInstaller.Core.Presentation;

public static class ExecutionVerificationPlan
{
  public static int Count(IReadOnlyList<PackageStep> steps) => steps.Count(IsVerificationStep);

  public static bool IsVerificationStep(PackageStep step) =>
      step.SuccessProbe is not null || step.Type is StepType.ConfigurationCheck or StepType.HttpCheck or StepType.DatabaseObjectCheck;
}
