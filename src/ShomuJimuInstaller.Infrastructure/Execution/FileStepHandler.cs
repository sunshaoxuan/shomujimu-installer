using System.IO.Compression;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;

namespace ShomuJimuInstaller.Infrastructure.Execution;

public sealed class FileStepHandler : IExecutionStepHandler
{
  public bool CanHandle(StepType type) => type is StepType.ExtractArchive or StepType.ReplacePath;

  public async Task<StepExecutionResult> ExecuteAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
  {
    var destination = ResolveDestination(step.Arguments, context);
    var snapshot = SnapshotPath(step, context);
    await SnapshotAsync(destination, snapshot, cancellationToken).ConfigureAwait(false);

    return step.Type switch
    {
      StepType.ExtractArchive => await ExtractAsync(step.Arguments, context, destination, cancellationToken).ConfigureAwait(false),
      StepType.ReplacePath => await ReplaceAsync(step.Arguments, context, destination, cancellationToken).ConfigureAwait(false),
      _ => throw new InvalidOperationException()
    };
  }

  public async Task<StepExecutionResult> RollbackAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
  {
    var destination = ResolveDestination(step.Arguments, context);
    var snapshot = SnapshotPath(step, context);
    DeletePath(destination);
    var existedMarker = snapshot + ".existed";
    if (File.Exists(existedMarker))
    {
      if (Directory.Exists(snapshot)) await CopyDirectoryAsync(snapshot, destination, cancellationToken).ConfigureAwait(false);
      else if (File.Exists(snapshot))
      {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(snapshot, destination, overwrite: true);
      }
    }
    return StepExecutionResult.Success("ファイルを復元しました。");
  }

  private static async Task<StepExecutionResult> ExtractAsync(
      IReadOnlyDictionary<string, string> arguments,
      StepExecutionContext context,
      string destination,
      CancellationToken cancellationToken)
  {
    var source = ArgumentResolver.ResolvePackagePath(context.PackageRoot,
        ArgumentResolver.Resolve(ArgumentResolver.Required(arguments, "source"), context.Variables));
    if (!File.Exists(source)) return StepExecutionResult.Failure($"アーカイブがありません: {source}");
    Directory.CreateDirectory(destination);
    using var archive = ZipFile.OpenRead(source);
    var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
    var stripRoot = arguments.TryGetValue("stripRootDirectory", out var stripRootValue)
        ? ArgumentResolver.Resolve(stripRootValue, context.Variables).Replace('\\', '/').Trim('/')
        : null;
    foreach (var entry in archive.Entries)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var relativeEntry = entry.FullName.Replace('\\', '/').TrimStart('/');
      if (!string.IsNullOrEmpty(stripRoot))
      {
        if (string.Equals(relativeEntry.TrimEnd('/'), stripRoot, StringComparison.OrdinalIgnoreCase)) continue;
        var prefix = stripRoot + "/";
        if (!relativeEntry.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
          return StepExecutionResult.Failure($"stripRootDirectory 外の entry です: {entry.FullName}");
        relativeEntry = relativeEntry[prefix.Length..];
      }
      if (relativeEntry.Length == 0) continue;
      var target = Path.GetFullPath(Path.Combine(destination, relativeEntry));
      if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        return StepExecutionResult.Failure($"アーカイブ entry が展開先を逸脱します: {entry.FullName}");
      if (string.IsNullOrEmpty(entry.Name))
      {
        Directory.CreateDirectory(target);
        continue;
      }
      Directory.CreateDirectory(Path.GetDirectoryName(target)!);
      await using var input = entry.Open();
      await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
      await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }
    return StepExecutionResult.Success("アーカイブを展開しました。");
  }

  private static async Task<StepExecutionResult> ReplaceAsync(
      IReadOnlyDictionary<string, string> arguments,
      StepExecutionContext context,
      string destination,
      CancellationToken cancellationToken)
  {
    var source = ArgumentResolver.ResolvePackagePath(context.PackageRoot,
        ArgumentResolver.Resolve(ArgumentResolver.Required(arguments, "source"), context.Variables));
    DeletePath(destination);
    if (Directory.Exists(source))
    {
      await CopyDirectoryAsync(source, destination, cancellationToken).ConfigureAwait(false);
    }
    else if (File.Exists(source))
    {
      Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
      File.Copy(source, destination, overwrite: true);
    }
    else
    {
      return StepExecutionResult.Failure($"置換元がありません: {source}");
    }
    return StepExecutionResult.Success("ファイルを置換しました。");
  }

  private static async Task SnapshotAsync(string destination, string snapshot, CancellationToken cancellationToken)
  {
    Directory.CreateDirectory(Path.GetDirectoryName(snapshot)!);
    DeletePath(snapshot);
    File.Delete(snapshot + ".existed");
    if (Directory.Exists(destination))
    {
      await CopyDirectoryAsync(destination, snapshot, cancellationToken).ConfigureAwait(false);
      await File.WriteAllTextAsync(snapshot + ".existed", "directory", cancellationToken).ConfigureAwait(false);
    }
    else if (File.Exists(destination))
    {
      File.Copy(destination, snapshot, overwrite: true);
      await File.WriteAllTextAsync(snapshot + ".existed", "file", cancellationToken).ConfigureAwait(false);
    }
  }

  private static async Task CopyDirectoryAsync(string source, string destination, CancellationToken cancellationToken)
  {
    Directory.CreateDirectory(destination);
    foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
    {
      cancellationToken.ThrowIfCancellationRequested();
      Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
    }
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
      cancellationToken.ThrowIfCancellationRequested();
      var target = Path.Combine(destination, Path.GetRelativePath(source, file));
      Directory.CreateDirectory(Path.GetDirectoryName(target)!);
      await using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
      await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
      await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }
  }

  private static string ResolveDestination(IReadOnlyDictionary<string, string> arguments, StepExecutionContext context)
  {
    var value = ArgumentResolver.Resolve(ArgumentResolver.Required(arguments, "destination"), context.Variables);
    if (!Path.IsPathRooted(value)) throw new InvalidOperationException("destination は絶対パスである必要があります。");
    return Path.GetFullPath(value);
  }

  private static string SnapshotPath(PackageStep step, StepExecutionContext context) =>
      Path.Combine(context.WorkingRoot, "snapshots", step.StepId.ToString("N"), "content");

  private static void DeletePath(string path)
  {
    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    else if (File.Exists(path)) File.Delete(path);
  }
}
