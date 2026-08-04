using PhrInstaller.Core.Models;

namespace PhrInstaller.Core.Execution;

public enum ExecutionStatus
{
    Running,
    Succeeded,
    RolledBack,
    RecoveryRequired
}

public sealed record ExecutionEvent(
    Guid ExecutionId,
    DateTimeOffset Timestamp,
    string EventType,
    Guid? StepId,
    string Message,
    IReadOnlyDictionary<string, string>? Data = null);

public sealed record StepExecutionContext(
    Guid ExecutionId,
    string PackageRoot,
    string WorkingRoot,
    IReadOnlyDictionary<string, string> Variables,
    Func<PackageStep, CancellationToken, Task<BusinessCheckpointResult>>? CheckpointHandler = null);

public sealed record BusinessCheckpointResult(bool Confirmed, IReadOnlyDictionary<string, string> Values);

public sealed record StepExecutionResult(bool Succeeded, string Message, IReadOnlyDictionary<string, string>? Output = null)
{
    public static StepExecutionResult Success(string message, IReadOnlyDictionary<string, string>? output = null) => new(true, message, output);
    public static StepExecutionResult Failure(string message) => new(false, message);
}

public sealed record ExecutionResult(Guid ExecutionId, ExecutionStatus Status, string Message, IReadOnlyList<Guid> CompletedSteps);

public interface IExecutionStepHandler
{
    bool CanHandle(StepType type);
    Task<StepExecutionResult> ExecuteAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken);
    Task<StepExecutionResult> RollbackAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken);
}

public interface IExecutionJournal
{
    Task BeginAsync(Guid executionId, PackageManifest manifest, CancellationToken cancellationToken);
    Task AppendAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken);
    Task CompleteAsync(Guid executionId, ExecutionStatus status, string message, CancellationToken cancellationToken);
}

public sealed class InMemoryExecutionJournal : IExecutionJournal
{
    private readonly List<ExecutionEvent> _events = [];
    public IReadOnlyList<ExecutionEvent> Events => _events;
    public ExecutionStatus? FinalStatus { get; private set; }

    public Task BeginAsync(Guid executionId, PackageManifest manifest, CancellationToken cancellationToken)
    {
        _events.Add(new ExecutionEvent(executionId, DateTimeOffset.UtcNow, "EXECUTION_STARTED", null, manifest.DisplayVersion));
        return Task.CompletedTask;
    }

    public Task AppendAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken)
    {
        _events.Add(executionEvent);
        return Task.CompletedTask;
    }

    public Task CompleteAsync(Guid executionId, ExecutionStatus status, string message, CancellationToken cancellationToken)
    {
        FinalStatus = status;
        _events.Add(new ExecutionEvent(executionId, DateTimeOffset.UtcNow, "EXECUTION_COMPLETED", null, message,
            new Dictionary<string, string> { ["status"] = status.ToString() }));
        return Task.CompletedTask;
    }
}

