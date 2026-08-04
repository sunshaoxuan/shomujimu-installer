using PhrInstaller.Core.Presentation;

namespace PhrInstaller.Core.Tests;

public sealed class ProductIdentityTests
{
  [Fact]
  public void DisplayName_UsesOfficialJapaneseProductName()
  {
    Assert.Equal("庶務事務システムインストーラー", ProductIdentity.DisplayName);
    Assert.Equal("PHRInstaller.exe", ProductIdentity.ExecutableFileName);
  }
}
