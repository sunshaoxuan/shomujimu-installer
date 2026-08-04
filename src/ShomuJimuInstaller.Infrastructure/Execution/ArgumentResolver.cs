using System.Text.RegularExpressions;

namespace ShomuJimuInstaller.Infrastructure.Execution;

internal static partial class ArgumentResolver
{
  [GeneratedRegex(@"\$\{([A-Za-z0-9_.-]+)\}")]
  private static partial Regex VariablePattern();

  public static string Resolve(string value, IReadOnlyDictionary<string, string> variables) =>
      VariablePattern().Replace(value, match => variables.TryGetValue(match.Groups[1].Value, out var replacement)
          ? replacement
          : throw new InvalidOperationException($"変数がありません: {match.Groups[1].Value}"));

  public static string Required(IReadOnlyDictionary<string, string> arguments, string key) =>
      arguments.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
          ? value
          : throw new InvalidOperationException($"引数がありません: {key}");

  public static string ResolvePackagePath(string packageRoot, string relative)
  {
    var root = Path.GetFullPath(packageRoot) + Path.DirectorySeparatorChar;
    var target = Path.GetFullPath(Path.Combine(packageRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException($"パッケージ外のパスです: {relative}");
    return target;
  }
}
