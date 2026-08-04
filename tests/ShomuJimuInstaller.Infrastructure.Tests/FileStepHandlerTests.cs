using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Infrastructure.Execution;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class FileStepHandlerTests
{
  [Fact]
  public async Task ReplacePath_RestoresOriginalContent()
  {
    using var workspace = new TestWorkspace();
    var package = workspace.PathOf("package");
    Directory.CreateDirectory(Path.Combine(package, "payload"));
    await File.WriteAllTextAsync(Path.Combine(package, "payload", "new.txt"), "new");
    var destination = workspace.PathOf("installed", "value.txt");
    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
    await File.WriteAllTextAsync(destination, "old");
    var step = new PackageStep
    {
      StepId = Guid.NewGuid(),
      Type = StepType.ReplacePath,
      Name = "replace",
      Arguments = new Dictionary<string, string> { ["source"] = "payload/new.txt", ["destination"] = destination },
      Rollback = new StepAction { Type = StepType.ReplacePath }
    };
    var context = new StepExecutionContext(Guid.NewGuid(), package, workspace.PathOf("work"), new Dictionary<string, string>());
    var handler = new FileStepHandler();

    Assert.True((await handler.ExecuteAsync(step, context, default)).Succeeded);
    Assert.Equal("new", await File.ReadAllTextAsync(destination));
    Assert.True((await handler.RollbackAsync(step, context, default)).Succeeded);
    Assert.Equal("old", await File.ReadAllTextAsync(destination));
  }
}
