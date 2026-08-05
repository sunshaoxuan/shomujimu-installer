using System.Security.Cryptography;
using System.Text.Json;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Infrastructure.Execution;
using ShomuJimuInstaller.Infrastructure.Logging;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class ConfigurationCheckStepHandlerTests
{
  [Theory]
  [InlineData("STATE              : 4  RUNNING", 4)]
  [InlineData("状態               : 1  STOPPED", 1)]
  public void ServiceStateParser_UsesNumericStateWithLocalizedLabel(string output, int expected)
  {
    Assert.Equal(expected, CheckStepHandler.ParseServiceState(output));
  }

  [Fact]
  public async Task ConfigurationChecks_ValidateHashAndRequiredKeysWithoutReadingSecretValuesIntoOutput()
  {
    using var workspace = new TestWorkspace();
    var path = workspace.PathOf("config.ini");
    await File.WriteAllTextAsync(path, "HOST=localhost\nPASSWORD=secret-value\n");
    var hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path)));
    var context = new StepExecutionContext(Guid.NewGuid(), workspace.Root, workspace.PathOf("work"), new Dictionary<string, string>());
    var redactor = new SecretRedactor();
    var handler = new CheckStepHandler(new HttpClient(), redactor);

    var hashResult = await handler.ExecuteAsync(Step("fileHash", path, ("sha256", hash)), context, default);
    var keysResult = await handler.ExecuteAsync(Step("requiredIniKeys", path,
        ("keys", JsonSerializer.Serialize(new[] { "HOST", "PASSWORD" }))), context, default);

    Assert.True(hashResult.Succeeded);
    Assert.True(keysResult.Succeeded);
    Assert.DoesNotContain("secret-value", hashResult.Message + keysResult.Message, StringComparison.Ordinal);
    Assert.Equal("********", redactor.Redact("secret-value"));
  }

  private static PackageStep Step(string mode, string path, params (string Key, string Value)[] extra)
  {
    var arguments = extra.ToDictionary(item => item.Key, item => item.Value);
    arguments["mode"] = mode;
    arguments["path"] = path;
    return new PackageStep
    {
      StepId = Guid.NewGuid(),
      Type = StepType.ConfigurationCheck,
      Name = "check",
      Arguments = arguments
    };
  }
}
