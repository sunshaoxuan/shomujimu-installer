using ShomuJimuInstaller.Core.Models;

namespace ShomuJimuInstaller.Infrastructure.Tests;

internal static class TestManifest
{
  public static PackageManifest Patch() => new()
  {
    SchemaVersion = "1.0",
    PackageId = Guid.NewGuid(),
    PackageKind = PackageKind.Patch,
    CustomerId = Guid.NewGuid(),
    EnvironmentId = Guid.NewGuid(),
    ProductId = Guid.NewGuid(),
    ProductVersion = "1.5.0",
    DisplayVersion = "1.5.0+20260726",
    SourceReleaseSequence = "2026.06.26.0",
    ReleaseSequence = "2026.07.26.0",
    MinimumInstallerVersion = "1.0.0",
    Target = new PackageTarget()
  };
}
