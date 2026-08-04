namespace ShomuJimuInstaller.Infrastructure.Tests;

internal sealed class TestWorkspace : IDisposable
{
  public TestWorkspace()
  {
    var repository = FindRepositoryRoot();
    Root = Path.Combine(repository, ".work", "tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Root);
  }

  public string Root { get; }
  public string PathOf(params string[] parts) => parts.Aggregate(Root, Path.Combine);

  public void Dispose()
  {
    if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
  }

  private static string FindRepositoryRoot()
  {
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json"))) directory = directory.Parent;
    return directory?.FullName ?? throw new InvalidOperationException("repository root が見つかりません。");
  }
}
