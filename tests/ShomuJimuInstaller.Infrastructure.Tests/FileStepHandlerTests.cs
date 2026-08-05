using System.IO.Compression;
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

  [Fact]
  public async Task ExtractArchive_StripsDeclaredSingleRootAndRollsBackNewDirectory()
  {
    using var workspace = new TestWorkspace();
    var package = workspace.PathOf("package");
    Directory.CreateDirectory(Path.Combine(package, "payload"));
    var archivePath = Path.Combine(package, "payload", "standalone.zip");
    using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
    {
      var entry = archive.CreateEntry("OneHrStandalone/bin/kernel/config.ini");
      await using var writer = new StreamWriter(entry.Open());
      await writer.WriteAsync("KEY=value");
    }
    var destination = workspace.PathOf("installed", "OneHrStandalone");
    var step = new PackageStep
    {
      StepId = Guid.NewGuid(),
      Type = StepType.ExtractArchive,
      Name = "extract",
      Arguments = new Dictionary<string, string>
      {
        ["source"] = "payload/standalone.zip",
        ["destination"] = destination,
        ["stripRootDirectory"] = "OneHrStandalone"
      },
      Rollback = new StepAction { Type = StepType.ExtractArchive }
    };
    var context = new StepExecutionContext(Guid.NewGuid(), package, workspace.PathOf("work"), new Dictionary<string, string>());
    var handler = new FileStepHandler();

    Assert.True((await handler.ExecuteAsync(step, context, default)).Succeeded);
    Assert.True(File.Exists(Path.Combine(destination, "bin", "kernel", "config.ini")));
    Assert.False(Directory.Exists(Path.Combine(destination, "OneHrStandalone")));
    Assert.True((await handler.RollbackAsync(step, context, default)).Succeeded);
    Assert.False(Directory.Exists(destination));
  }
}
