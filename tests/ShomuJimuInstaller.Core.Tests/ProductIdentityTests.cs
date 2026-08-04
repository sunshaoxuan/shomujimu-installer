using ShomuJimuInstaller.Core.Presentation;

namespace ShomuJimuInstaller.Core.Tests;

public sealed class ProductIdentityTests
{
  [Fact]
  public void DisplayName_UsesOfficialJapaneseProductName()
  {
    Assert.Equal("庶務事務システムインストーラー", ProductIdentity.DisplayName);
    Assert.Equal("庶務事務システムインストーラー.exe", ProductIdentity.ExecutableFileName);
    Assert.Equal("庶務事務パッケージツール.exe", ProductIdentity.PackagerFileName);
    Assert.Equal(".sjpkg", ProductIdentity.PackageExtension);
    Assert.DoesNotContain(string.Concat('P', 'H', 'R'), ProductIdentity.ExecutableFileName, StringComparison.OrdinalIgnoreCase);
  }
}
