using System.Diagnostics;
using System.Text.Json;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Infrastructure.Logging;

namespace ShomuJimuInstaller.Infrastructure.Execution;

public sealed class ProcessStepHandler(SecretRedactor redactor) : IExecutionStepHandler
{
  private static readonly HashSet<StepType> Supported =
  [
      StepType.RunPowerShell,
        StepType.RunProcess,
        StepType.RunOracleSql,
        StepType.ManageWindowsService,
        StepType.ManageScheduledTask,
        StepType.ConfigureFirewall,
        StepType.InstallCertificate,
        StepType.ConfigureMinio
  ];

  public bool CanHandle(StepType type) => Supported.Contains(type);

  public Task<StepExecutionResult> ExecuteAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken) =>
      ExecuteActionAsync(step.Type, step.Arguments, context, cancellationToken);

  public Task<StepExecutionResult> RollbackAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
  {
    if (step.Rollback is null) return Task.FromResult(StepExecutionResult.Failure("rollback がありません。"));
    return ExecuteActionAsync(step.Rollback.Type, step.Rollback.Arguments, context, cancellationToken);
  }

  private async Task<StepExecutionResult> ExecuteActionAsync(
      StepType type,
      IReadOnlyDictionary<string, string> arguments,
      StepExecutionContext context,
      CancellationToken cancellationToken)
  {
    var (fileName, commandArguments) = BuildCommand(type, arguments, context);
    var startInfo = new ProcessStartInfo
    {
      FileName = fileName,
      WorkingDirectory = arguments.TryGetValue("workingDirectory", out var working)
            ? ResolveWorkingDirectory(working, context)
            : context.PackageRoot,
      UseShellExecute = false,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      RedirectStandardInput = arguments.ContainsKey("stdin"),
      CreateNoWindow = true
    };
    foreach (var argument in commandArguments) startInfo.ArgumentList.Add(ArgumentResolver.Resolve(argument, context.Variables));
    if (arguments.TryGetValue("environment", out var environmentJson))
    {
      var environment = JsonSerializer.Deserialize<Dictionary<string, string>>(environmentJson) ?? [];
      foreach (var item in environment) startInfo.Environment[item.Key] = ArgumentResolver.Resolve(item.Value, context.Variables);
    }

    using var process = new Process { StartInfo = startInfo };
    if (!process.Start()) return StepExecutionResult.Failure("プロセスを開始できませんでした。");
    if (arguments.TryGetValue("stdin", out var input))
    {
      await process.StandardInput.WriteAsync(ArgumentResolver.Resolve(input, context.Variables)).ConfigureAwait(false);
      process.StandardInput.Close();
    }
    var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
    var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
    await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
    var stdout = redactor.Redact(await stdoutTask.ConfigureAwait(false));
    var stderr = redactor.Redact(await stderrTask.ConfigureAwait(false));
    var output = new Dictionary<string, string>
    {
      ["exitCode"] = process.ExitCode.ToString(),
      ["stdout"] = Truncate(stdout),
      ["stderr"] = Truncate(stderr)
    };
    return process.ExitCode == 0
        ? StepExecutionResult.Success("プロセスが完了しました。", output)
        : StepExecutionResult.Failure($"終了コード {process.ExitCode}: {Truncate(stderr)}");
  }

  private static (string FileName, IReadOnlyList<string> Arguments) BuildCommand(
      StepType type,
      IReadOnlyDictionary<string, string> arguments,
      StepExecutionContext context)
  {
    var suppliedArguments = ParseArguments(arguments);
    if (type == StepType.RunPowerShell)
    {
      var scriptValue = ArgumentResolver.Resolve(ArgumentResolver.Required(arguments, "script"), context.Variables);
      var script = arguments.TryGetValue("scriptScope", out var scope) && scope == "absolute"
          ? Path.GetFullPath(scriptValue)
          : ArgumentResolver.ResolvePackagePath(context.PackageRoot, scriptValue);
      if (scope == "absolute" && !Path.IsPathRooted(scriptValue))
        throw new InvalidOperationException("absolute script は絶対パスである必要があります。");
      var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
          "WindowsPowerShell", "v1.0", "powershell.exe");
      return (powershell, ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, .. suppliedArguments]);
    }

    var executable = arguments.TryGetValue("executable", out var executableValue)
        ? ArgumentResolver.Resolve(executableValue, context.Variables)
        : throw new InvalidOperationException($"{type} には executable が必要です。");
    if (!Path.IsPathRooted(executable)) executable = ArgumentResolver.ResolvePackagePath(context.PackageRoot, executable);
    return (Path.GetFullPath(executable), suppliedArguments);
  }

  private static IReadOnlyList<string> ParseArguments(IReadOnlyDictionary<string, string> arguments)
  {
    if (!arguments.TryGetValue("arguments", out var json)) return [];
    return JsonSerializer.Deserialize<List<string>>(json) ?? [];
  }

  private static string ResolveWorkingDirectory(string value, StepExecutionContext context)
  {
    var resolved = ArgumentResolver.Resolve(value, context.Variables);
    return Path.IsPathRooted(resolved)
        ? Path.GetFullPath(resolved)
        : ArgumentResolver.ResolvePackagePath(context.PackageRoot, resolved);
  }

  private static string Truncate(string value) => value.Length <= 8_192 ? value : value[..8_192] + "…";
}
