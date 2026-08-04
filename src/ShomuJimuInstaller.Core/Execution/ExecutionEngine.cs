using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;

namespace ShomuJimuInstaller.Core.Execution;

public sealed class ExecutionEngine(
    IEnumerable<IExecutionStepHandler> handlers,
    IExecutionJournal journal,
    ManifestValidator validator)
{
  private readonly IReadOnlyList<IExecutionStepHandler> _handlers = handlers.ToList();

  public async Task<ExecutionResult> ExecuteAsync(
      PackageManifest manifest,
      StepExecutionContext context,
      CancellationToken cancellationToken = default)
  {
    validator.Validate(manifest).ThrowIfInvalid();
    var orderedSteps = TopologicalOrder(manifest.Steps);
    var completed = new List<PackageStep>();
    await journal.BeginAsync(context.ExecutionId, manifest, cancellationToken).ConfigureAwait(false);

    try
    {
      foreach (var step in orderedSteps)
      {
        cancellationToken.ThrowIfCancellationRequested();
        var handler = ResolveHandler(step.Type);
        await Append(context, "STEP_STARTED", step, step.Name, cancellationToken).ConfigureAwait(false);

        if (step.Probe is not null)
        {
          var idempotency = await ExecuteActionAsync(step, step.Probe, "IDEMPOTENCY_PROBE", context, cancellationToken).ConfigureAwait(false);
          if (idempotency.Succeeded)
          {
            await Append(context, "STEP_SKIPPED", step, "冪等性プローブにより適用済みと判定しました。", cancellationToken).ConfigureAwait(false);
            continue;
          }
        }

        StepExecutionResult? result = null;
        for (var attempt = 1; attempt <= step.MaxAttempts; attempt++)
        {
          using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
          timeout.CancelAfter(TimeSpan.FromSeconds(step.TimeoutSeconds));
          try
          {
            result = await handler.ExecuteAsync(step, context, timeout.Token).ConfigureAwait(false);
          }
          catch (Exception exception) when (attempt < step.MaxAttempts && exception is not OperationCanceledException)
          {
            await Append(context, "STEP_RETRY", step, exception.Message, cancellationToken,
                new Dictionary<string, string> { ["attempt"] = attempt.ToString() }).ConfigureAwait(false);
            continue;
          }

          if (result.Succeeded || attempt == step.MaxAttempts) break;
          await Append(context, "STEP_RETRY", step, result.Message, cancellationToken,
              new Dictionary<string, string> { ["attempt"] = attempt.ToString() }).ConfigureAwait(false);
        }

        if (result is null || !result.Succeeded)
          throw new StepExecutionException(step.StepId, result?.Message ?? "ステップ結果がありません。");

        if (step.SuccessProbe is not null)
        {
          var successProbe = await ExecuteActionAsync(step, step.SuccessProbe, "SUCCESS_PROBE", context, cancellationToken).ConfigureAwait(false);
          if (!successProbe.Succeeded)
            throw new StepExecutionException(step.StepId, $"成功プローブに失敗しました: {successProbe.Message}");
        }

        completed.Add(step);
        await Append(context, "STEP_SUCCEEDED", step, result.Message, cancellationToken, result.Output).ConfigureAwait(false);
      }

      const string success = "すべてのステップが完了しました。";
      await journal.CompleteAsync(context.ExecutionId, ExecutionStatus.Succeeded, success, cancellationToken).ConfigureAwait(false);
      return new ExecutionResult(context.ExecutionId, ExecutionStatus.Succeeded, success, completed.Select(step => step.StepId).ToList());
    }
    catch (Exception failure)
    {
      await Append(context, "EXECUTION_FAILED", null, failure.Message, CancellationToken.None).ConfigureAwait(false);
      var rollbackFailures = await RollbackAsync(completed, context).ConfigureAwait(false);
      if (rollbackFailures.Count == 0)
      {
        var message = $"実行に失敗し、自動ロールバックが完了しました: {failure.Message}";
        await journal.CompleteAsync(context.ExecutionId, ExecutionStatus.RolledBack, message, CancellationToken.None).ConfigureAwait(false);
        return new ExecutionResult(context.ExecutionId, ExecutionStatus.RolledBack, message, completed.Select(step => step.StepId).ToList());
      }

      var recoveryMessage = $"自動ロールバックに失敗しました: {string.Join(" | ", rollbackFailures)}";
      await journal.CompleteAsync(context.ExecutionId, ExecutionStatus.RecoveryRequired, recoveryMessage, CancellationToken.None).ConfigureAwait(false);
      return new ExecutionResult(context.ExecutionId, ExecutionStatus.RecoveryRequired, recoveryMessage, completed.Select(step => step.StepId).ToList());
    }
  }

  private async Task<List<string>> RollbackAsync(IReadOnlyList<PackageStep> completed, StepExecutionContext context)
  {
    var failures = new List<string>();
    foreach (var step in completed.Reverse())
    {
      try
      {
        await Append(context, "ROLLBACK_STARTED", step, step.Name, CancellationToken.None).ConfigureAwait(false);
        var result = await ResolveHandler(step.Type).RollbackAsync(step, context, CancellationToken.None).ConfigureAwait(false);
        if (!result.Succeeded)
        {
          failures.Add($"{step.Name}: {result.Message}");
          await Append(context, "ROLLBACK_FAILED", step, result.Message, CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
          if (step.RollbackProbe is not null)
          {
            var rollbackProbe = await ExecuteActionAsync(step, step.RollbackProbe, "ROLLBACK_PROBE", context, CancellationToken.None).ConfigureAwait(false);
            if (!rollbackProbe.Succeeded)
            {
              failures.Add($"{step.Name}: ロールバックプローブ失敗: {rollbackProbe.Message}");
              await Append(context, "ROLLBACK_FAILED", step, rollbackProbe.Message, CancellationToken.None).ConfigureAwait(false);
              continue;
            }
          }
          await Append(context, "ROLLBACK_SUCCEEDED", step, result.Message, CancellationToken.None).ConfigureAwait(false);
        }
      }
      catch (Exception exception)
      {
        failures.Add($"{step.Name}: {exception.Message}");
        await Append(context, "ROLLBACK_FAILED", step, exception.Message, CancellationToken.None).ConfigureAwait(false);
      }
    }

    return failures;
  }

  private IExecutionStepHandler ResolveHandler(StepType type) =>
      _handlers.FirstOrDefault(handler => handler.CanHandle(type))
      ?? throw new InvalidOperationException($"ステップハンドラーがありません: {type}");

  private async Task<StepExecutionResult> ExecuteActionAsync(
      PackageStep owner,
      StepAction action,
      string phase,
      StepExecutionContext context,
      CancellationToken cancellationToken)
  {
    var probeStep = new PackageStep
    {
      StepId = owner.StepId,
      Type = action.Type,
      Name = $"{owner.Name} {phase}",
      Arguments = action.Arguments,
      TimeoutSeconds = owner.TimeoutSeconds
    };
    var result = await ResolveHandler(action.Type).ExecuteAsync(probeStep, context, cancellationToken).ConfigureAwait(false);
    await Append(context, phase, owner, result.Message, cancellationToken, result.Output).ConfigureAwait(false);
    return result;
  }

  private Task Append(
      StepExecutionContext context,
      string eventType,
      PackageStep? step,
      string message,
      CancellationToken cancellationToken,
      IReadOnlyDictionary<string, string>? data = null) =>
      journal.AppendAsync(new ExecutionEvent(context.ExecutionId, DateTimeOffset.UtcNow, eventType, step?.StepId, message, data), cancellationToken);

  public static IReadOnlyList<PackageStep> TopologicalOrder(IReadOnlyList<PackageStep> steps)
  {
    var map = steps.ToDictionary(step => step.StepId);
    var indegree = steps.ToDictionary(step => step.StepId, _ => 0);
    var dependents = steps.ToDictionary(step => step.StepId, _ => new List<Guid>());
    foreach (var step in steps)
    {
      foreach (var dependency in step.DependsOn)
      {
        if (!map.ContainsKey(dependency)) throw new InvalidOperationException($"依存ステップがありません: {dependency}");
        indegree[step.StepId]++;
        dependents[dependency].Add(step.StepId);
      }
    }

    var ready = new SortedSet<Guid>(indegree.Where(item => item.Value == 0).Select(item => item.Key));
    var result = new List<PackageStep>();
    while (ready.Count > 0)
    {
      var id = ready.Min;
      ready.Remove(id);
      result.Add(map[id]);
      foreach (var dependent in dependents[id])
      {
        indegree[dependent]--;
        if (indegree[dependent] == 0) ready.Add(dependent);
      }
    }

    if (result.Count != steps.Count) throw new InvalidOperationException("ステップに循環依存があります。");
    return result;
  }
}

public sealed class StepExecutionException(Guid stepId, string message) : Exception(message)
{
  public Guid StepId { get; } = stepId;
}
