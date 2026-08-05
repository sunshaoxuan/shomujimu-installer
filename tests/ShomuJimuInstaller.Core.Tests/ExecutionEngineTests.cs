using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Validation;

namespace ShomuJimuInstaller.Core.Tests;

public sealed class ExecutionEngineTests
{
  [Fact]
  public async Task Failure_RollsBackCompletedStepsInReverseOrder()
  {
    var first = ManifestFactory.MutableStep();
    var second = ManifestFactory.MutableStep(dependencies: [first.StepId]);
    var third = ManifestFactory.MutableStep(dependencies: [second.StepId]);
    var handler = new RecordingHandler(third.StepId);
    var journal = new InMemoryExecutionJournal();
    var engine = new ExecutionEngine([handler], journal, new ManifestValidator());
    var context = new StepExecutionContext(Guid.NewGuid(), "package", "work", new Dictionary<string, string>());

    var result = await engine.ExecuteAsync(
        ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [third, first, second]), context);

    Assert.Equal(ExecutionStatus.RolledBack, result.Status);
    Assert.Equal([first.StepId, second.StepId], handler.Executed);
    Assert.Equal([second.StepId, first.StepId], handler.RolledBack);
  }

  [Fact]
  public async Task RollbackFailure_SetsRecoveryRequired()
  {
    var first = ManifestFactory.MutableStep();
    var second = ManifestFactory.MutableStep(dependencies: [first.StepId]);
    var handler = new RecordingHandler(second.StepId, failRollback: true);
    var engine = new ExecutionEngine([handler], new InMemoryExecutionJournal(), new ManifestValidator());
    var context = new StepExecutionContext(Guid.NewGuid(), "package", "work", new Dictionary<string, string>());

    var result = await engine.ExecuteAsync(
        ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [first, second]), context);

    Assert.Equal(ExecutionStatus.RecoveryRequired, result.Status);
  }

  [Fact]
  public async Task Probes_AreExecutedAroundMutationAndRollback()
  {
    var first = ManifestFactory.MutableStep();
    var second = ManifestFactory.MutableStep(dependencies: [first.StepId]);
    var handler = new RecordingHandler(second.StepId, idempotencySatisfied: false);
    var journal = new InMemoryExecutionJournal();
    var engine = new ExecutionEngine([handler], journal, new ManifestValidator());
    var context = new StepExecutionContext(Guid.NewGuid(), "package", "work", new Dictionary<string, string>());

    var result = await engine.ExecuteAsync(
        ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [first, second]), context);

    Assert.Equal(ExecutionStatus.RolledBack, result.Status);
    Assert.Contains(journal.Events, item => item.EventType == "IDEMPOTENCY_PROBE");
    Assert.Contains(journal.Events, item => item.EventType == "SUCCESS_PROBE");
    Assert.Contains(journal.Events, item => item.EventType == "ROLLBACK_PROBE");
  }

  [Fact]
  public async Task SatisfiedIdempotencyProbe_SkipsMutation()
  {
    var step = ManifestFactory.MutableStep();
    var handler = new RecordingHandler(Guid.Empty, idempotencySatisfied: true);
    var engine = new ExecutionEngine([handler], new InMemoryExecutionJournal(), new ManifestValidator());
    var context = new StepExecutionContext(Guid.NewGuid(), "package", "work", new Dictionary<string, string>());

    var result = await engine.ExecuteAsync(
        ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [step]), context);

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Empty(handler.Executed);
  }

  [Fact]
  public async Task FailedSuccessProbe_RollsBackTheCurrentMutatedStep()
  {
    var step = ManifestFactory.MutableStep();
    var handler = new RecordingHandler(Guid.Empty, failSuccessProbe: true);
    var engine = new ExecutionEngine([handler], new InMemoryExecutionJournal(), new ManifestValidator());
    var context = new StepExecutionContext(Guid.NewGuid(), "package", "work", new Dictionary<string, string>());

    var result = await engine.ExecuteAsync(
        ManifestFactory.Patch("2026.06.26.0", "2026.07.26.0", steps: [step]), context);

    Assert.Equal(ExecutionStatus.RolledBack, result.Status);
    Assert.Equal([step.StepId], handler.RolledBack);
  }

  private sealed class RecordingHandler(
      Guid failStep,
      bool failRollback = false,
      bool idempotencySatisfied = false,
      bool failSuccessProbe = false) : IExecutionStepHandler
  {
    public List<Guid> Executed { get; } = [];
    public List<Guid> RolledBack { get; } = [];

    public bool CanHandle(StepType type) => true;

    public Task<StepExecutionResult> ExecuteAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
    {
      if (step.Name.EndsWith("IDEMPOTENCY_PROBE", StringComparison.Ordinal))
        return Task.FromResult(idempotencySatisfied ? StepExecutionResult.Success("already applied") : StepExecutionResult.Failure("not applied"));
      if (step.Name.EndsWith("SUCCESS_PROBE", StringComparison.Ordinal))
        return Task.FromResult(failSuccessProbe ? StepExecutionResult.Failure("success probe injected") : StepExecutionResult.Success("verified"));
      if (step.Name.EndsWith("ROLLBACK_PROBE", StringComparison.Ordinal)) return Task.FromResult(StepExecutionResult.Success("verified"));
      if (step.StepId == failStep) return Task.FromResult(StepExecutionResult.Failure("injected"));
      Executed.Add(step.StepId);
      return Task.FromResult(StepExecutionResult.Success("ok"));
    }

    public Task<StepExecutionResult> RollbackAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
    {
      RolledBack.Add(step.StepId);
      return Task.FromResult(failRollback ? StepExecutionResult.Failure("rollback injected") : StepExecutionResult.Success("rolled back"));
    }
  }
}
