using ShomuJimuInstaller.Infrastructure.Logging;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class SecretRedactorTests
{
  [Theory]
  [InlineData("PASSWORD=plainValue", "plainValue")]
  [InlineData("Host=db;Pwd=plainValue;Port=5432", "plainValue")]
  [InlineData("access_key:plainValue", "plainValue")]
  public void StructuredSecrets_AreMasked(string input, string forbidden)
  {
    var result = new SecretRedactor().Redact(input);
    Assert.DoesNotContain(forbidden, result);
    Assert.Contains("********", result);
  }

  [Fact]
  public void RegisteredSecret_IsMaskedEverywhere()
  {
    var redactor = new SecretRedactor();
    redactor.Register("custom-secret-value");
    Assert.Equal("value=********", redactor.Redact("value=custom-secret-value"));
  }
}
