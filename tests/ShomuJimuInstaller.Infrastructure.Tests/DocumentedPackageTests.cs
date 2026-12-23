using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Execution;
using ShomuJimuInstaller.Infrastructure.Packages;
using ShomuJimuInstaller.Infrastructure.Security;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class DocumentedPackageTests
{
  private static readonly string Examples = Path.Combine(AppContext.BaseDirectory, "examples");

  [Fact]
  public void InitialParameters_AreValid()
  {
    var bytes = File.ReadAllBytes(Path.Combine(Examples, "initial-install-parameters.example.json"));
    new InitialInstallationParameterValidator().Validate(InitialInstallationParameters.Parse(bytes)).ThrowIfInvalid();
  }

  [Theory]
  [InlineData(false, ExecutionStatus.Succeeded)]
  [InlineData(true, ExecutionStatus.RolledBack)]
  public async Task SignedSample_ExecutesInWorkspace(bool fail, ExecutionStatus expected)
  {
    using var workspace = new TestWorkspace();
    using var certificate = TestCertificates.Create();
    using var client = new HttpClient();
    var template = PackageManifest.Parse(await File.ReadAllBytesAsync(Path.Combine(Examples, "manifest.json")));
    var step = Assert.Single(template.Steps);
    Assert.Equal(StepType.ReplacePath, step.Type);
    Assert.Equal("${workRoot}/demo.txt", step.Arguments["destination"]);
    if (fail) template = template with { Steps = [step with { SuccessProbe = step.RollbackProbe }] };

    var signature = new CmsSignatureService();
    var validator = new ManifestValidator();
    var package = workspace.PathOf("sample.sjpkg");
    await new PackageBuilder(signature, validator).BuildAndSignAsync(
        Path.Combine(Examples, "sample"), template, package, certificate);
    var archive = new PackageArchive(signature, validator);
    var verified = await archive.VerifyAsync(package, [certificate]);
    var root = workspace.PathOf("package");
    await archive.ExtractVerifiedAsync(verified, root);
    var work = workspace.PathOf("work");
    var engine = new ExecutionEngine([new FileStepHandler(), new CheckStepHandler(client)],
        new InMemoryExecutionJournal(), validator);
    var result = await engine.ExecuteAsync(verified.Manifest, new StepExecutionContext(
        Guid.NewGuid(), root, work, new Dictionary<string, string> { ["workRoot"] = work }));
    Assert.Equal(expected, result.Status);
    Assert.Contains(step.StepId, result.CompletedSteps);
    var destination = Path.Combine(work, "demo.txt");
    Assert.Equal(!fail, File.Exists(destination));
    if (!fail) Assert.Equal("庶務事務の動作確認用ファイル", (await File.ReadAllTextAsync(destination)).Trim());
  }
}
