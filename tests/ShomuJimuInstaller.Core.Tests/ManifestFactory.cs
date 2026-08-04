using ShomuJimuInstaller.Core.Models;

namespace ShomuJimuInstaller.Core.Tests;

internal static class ManifestFactory
{
  public static readonly Guid CustomerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
  public static readonly Guid EnvironmentId = Guid.Parse("22222222-2222-2222-2222-222222222222");
  public static readonly Guid ProductId = Guid.Parse("33333333-3333-3333-3333-333333333333");

  public static PackageManifest Patch(
      string source,
      string target,
      Guid? packageId = null,
      IReadOnlyList<PackageRequirement>? requires = null,
      IReadOnlyList<PackageStep>? steps = null) => new()
      {
        SchemaVersion = "1.0",
        PackageId = packageId ?? Guid.NewGuid(),
        PackageKind = PackageKind.Patch,
        CustomerId = CustomerId,
        EnvironmentId = EnvironmentId,
        ProductId = ProductId,
        ProductVersion = "1.5.0",
        DisplayVersion = $"1.5.0+{target.Replace(".", string.Empty)}",
        SourceReleaseSequence = source,
        ReleaseSequence = target,
        MinimumInstallerVersion = "1.0.0",
        Target = new PackageTarget(),
        Requires = requires ?? [],
        Steps = steps ?? []
      };

  public static PackageStep ReadOnlyStep(Guid? id = null, IReadOnlyList<Guid>? dependencies = null) => new()
  {
    StepId = id ?? Guid.NewGuid(),
    Type = StepType.HttpCheck,
    Name = "ヘルスチェック",
    DependsOn = dependencies ?? []
  };

  public static PackageStep MutableStep(Guid? id = null, IReadOnlyList<Guid>? dependencies = null) => new()
  {
    StepId = id ?? Guid.NewGuid(),
    Type = StepType.ReplacePath,
    Name = "ファイル更新",
    DependsOn = dependencies ?? [],
    Probe = new StepAction { Type = StepType.HttpCheck },
    SuccessProbe = new StepAction { Type = StepType.HttpCheck },
    Rollback = new StepAction { Type = StepType.ReplacePath },
    RollbackProbe = new StepAction { Type = StepType.HttpCheck }
  };
}

