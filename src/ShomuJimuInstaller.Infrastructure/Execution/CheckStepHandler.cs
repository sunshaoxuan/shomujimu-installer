using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;

namespace ShomuJimuInstaller.Infrastructure.Execution;

public sealed class CheckStepHandler(HttpClient httpClient) : IExecutionStepHandler
{
  public bool CanHandle(StepType type) => type is StepType.HttpCheck or StepType.BusinessCheckpoint;

  public async Task<StepExecutionResult> ExecuteAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
  {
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
}
