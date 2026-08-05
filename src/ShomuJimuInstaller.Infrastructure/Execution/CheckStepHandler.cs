using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Infrastructure.Logging;

namespace ShomuJimuInstaller.Infrastructure.Execution;

public sealed class CheckStepHandler(HttpClient httpClient, SecretRedactor? redactor = null) : IExecutionStepHandler
{
  public bool CanHandle(StepType type) => type is StepType.HttpCheck or StepType.BusinessCheckpoint or StepType.ConfigurationCheck;

  public async Task<StepExecutionResult> ExecuteAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
  {
    if (step.Type == StepType.ConfigurationCheck)
      return await CheckConfigurationAsync(step.Arguments, context, cancellationToken).ConfigureAwait(false);

    if (step.Type == StepType.BusinessCheckpoint)
    {
      if (context.CheckpointHandler is null) return StepExecutionResult.Failure("業務確認ハンドラーがありません。");
      var result = await context.CheckpointHandler(step, cancellationToken).ConfigureAwait(false);
      return result.Confirmed
          ? StepExecutionResult.Success("業務確認が完了しました。", result.Values)
          : StepExecutionResult.Failure("業務確認が未完了です。");
    }

    var url = ArgumentResolver.Resolve(ArgumentResolver.Required(step.Arguments, "url"), context.Variables);
    using var request = new HttpRequestMessage(HttpMethod.Get, url);
    using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    var expected = step.Arguments.TryGetValue("expectedStatus", out var expectedText) && int.TryParse(expectedText, out var parsed)
        ? parsed
        : 200;
    return (int)response.StatusCode == expected
        ? StepExecutionResult.Success($"HTTP {(int)response.StatusCode} を確認しました。")
        : StepExecutionResult.Failure($"HTTP {(int)response.StatusCode}、期待値 {expected} です。");
  }

  public Task<StepExecutionResult> RollbackAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken) =>
      Task.FromResult(StepExecutionResult.Success("読み取り専用ステップです。"));

  private async Task<StepExecutionResult> CheckConfigurationAsync(
      IReadOnlyDictionary<string, string> arguments,
      StepExecutionContext context,
      CancellationToken cancellationToken)
  {
    var mode = ArgumentResolver.Required(arguments, "mode");
    if (mode == "always") return StepExecutionResult.Success("確認済みです。");
    if (mode is "fileHash" or "fileExists" or "pathAbsent" or "requiredIniKeys")
    {
      var path = ResolveAbsolutePath(ArgumentResolver.Required(arguments, "path"), context);
      if (mode == "pathAbsent")
        return !File.Exists(path) && !Directory.Exists(path)
            ? StepExecutionResult.Success("対象パスが存在しないことを確認しました。")
            : StepExecutionResult.Failure("対象パスが残っています。");
      if (!File.Exists(path)) return StepExecutionResult.Failure("確認対象ファイルがありません。");
      if (mode == "fileExists") return StepExecutionResult.Success("ファイルを確認しました。");
      if (mode == "fileHash")
      {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        return string.Equals(actual, ArgumentResolver.Required(arguments, "sha256"), StringComparison.OrdinalIgnoreCase)
            ? StepExecutionResult.Success("ファイルハッシュを確認しました。")
            : StepExecutionResult.Failure("ファイルハッシュが一致しません。");
      }

      var required = JsonSerializer.Deserialize<List<string>>(ArgumentResolver.Required(arguments, "keys")) ?? [];
      var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var line in File.ReadLines(path))
      {
        var trimmed = line.Trim();
        var separator = trimmed.IndexOf('=');
        if (separator > 0 && !trimmed.StartsWith(';') && !trimmed.StartsWith('#') && !trimmed.StartsWith('['))
        {
          var key = trimmed[..separator].Trim();
          keys.Add(key);
          if (IsSecretKey(key)) redactor?.Register(trimmed[(separator + 1)..].Trim());
        }
      }
      var missing = required.Where(key => !keys.Contains(key)).ToList();
      return missing.Count == 0
          ? StepExecutionResult.Success("設定キーを確認しました。")
          : StepExecutionResult.Failure($"設定キーが不足しています: {string.Join(", ", missing)}");
    }

    if (mode == "services")
    {
      if (!OperatingSystem.IsWindows()) return StepExecutionResult.Failure("Windows サービス確認は Windows 上で実行します。");
      var names = JsonSerializer.Deserialize<List<string>>(ArgumentResolver.Required(arguments, "names")) ?? [];
      var expected = ArgumentResolver.Required(arguments, "expected");
      foreach (var name in names)
      {
        var result = await QueryServiceAsync(name, cancellationToken).ConfigureAwait(false);
        if (expected == "absent" && result.Exists) return StepExecutionResult.Failure($"サービスが残っています: {name}");
        if (expected != "absent" && !result.Exists) return StepExecutionResult.Failure($"サービスがありません: {name}");
        if (expected == "running" && result.State != 4) return StepExecutionResult.Failure($"サービスが起動していません: {name}");
        if (expected == "stopped" && result.State != 1) return StepExecutionResult.Failure($"サービスが停止していません: {name}");
      }
      return StepExecutionResult.Success("Windows サービス状態を確認しました。");
    }

    return StepExecutionResult.Failure($"未対応の configuration check です: {mode}");
  }

  private static string ResolveAbsolutePath(string value, StepExecutionContext context)
  {
    var resolved = ArgumentResolver.Resolve(value, context.Variables);
    if (!Path.IsPathRooted(resolved)) resolved = ArgumentResolver.ResolvePackagePath(context.PackageRoot, resolved);
    return Path.GetFullPath(resolved);
  }

  private static async Task<(bool Exists, int? State)> QueryServiceAsync(string name, CancellationToken cancellationToken)
  {
    var sc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe");
    var start = new ProcessStartInfo(sc)
    {
      UseShellExecute = false,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      CreateNoWindow = true
    };
    start.ArgumentList.Add("query");
    start.ArgumentList.Add(name);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("sc.exe を開始できませんでした。");
    var output = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
    if (process.ExitCode == 1060) return (false, null);
    if (process.ExitCode != 0) throw new InvalidOperationException($"Windows サービスを確認できませんでした: {name} exit={process.ExitCode}");
    return (true, ParseServiceState(output));
  }

  internal static int ParseServiceState(string output)
  {
    var match = Regex.Match(output,
        @"^\s*[^:]+:\s*(\d+)\s+(?:STOPPED|START_PENDING|STOP_PENDING|RUNNING|CONTINUE_PENDING|PAUSE_PENDING|PAUSED)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline);
    return match.Success && int.TryParse(match.Groups[1].Value, out var state)
        ? state
        : throw new InvalidOperationException("Windows サービス状態を解析できませんでした。");
  }

  private static bool IsSecretKey(string key) =>
      key.Contains("PASS", StringComparison.OrdinalIgnoreCase)
      || key.Contains("PASSWORD", StringComparison.OrdinalIgnoreCase)
      || key.Contains("SECRET", StringComparison.OrdinalIgnoreCase)
      || key.Contains("TOKEN", StringComparison.OrdinalIgnoreCase)
      || key.Contains("ACCESS_KEY", StringComparison.OrdinalIgnoreCase);
}
