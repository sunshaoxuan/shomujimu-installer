using System.Text.Json;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Infrastructure.Logging;

namespace ShomuJimuInstaller.Infrastructure.State;

public sealed class JsonLinesExecutionJournal(string logDirectory, SecretRedactor redactor) : IExecutionJournal
{
  private readonly SemaphoreSlim _gate = new(1, 1);

  public Task BeginAsync(Guid executionId, PackageManifest manifest, CancellationToken cancellationToken) =>
      AppendAsync(new ExecutionEvent(executionId, DateTimeOffset.UtcNow, "EXECUTION_STARTED", null, manifest.DisplayVersion), cancellationToken);

  public async Task AppendAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken)
  {
    Directory.CreateDirectory(logDirectory);
    var safeEvent = executionEvent with
    {
      Message = redactor.Redact(executionEvent.Message),
      Data = executionEvent.Data?.ToDictionary(item => item.Key, item => redactor.Redact(item.Value))
    };
    var line = JsonSerializer.Serialize(safeEvent, PackageManifest.JsonOptions) + Environment.NewLine;
    await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
    try
    {
      await File.AppendAllTextAsync(Path.Combine(logDirectory, $"execution-{executionEvent.ExecutionId:N}.jsonl"), line, cancellationToken).ConfigureAwait(false);
    }
    finally
    {
      _gate.Release();
    }
  }

  public Task CompleteAsync(Guid executionId, ExecutionStatus status, string message, CancellationToken cancellationToken) =>
      AppendAsync(new ExecutionEvent(executionId, DateTimeOffset.UtcNow, "EXECUTION_COMPLETED", null, message,
          new Dictionary<string, string> { ["status"] = status.ToString() }), cancellationToken);
}

public sealed class CompositeExecutionJournal(params IExecutionJournal[] journals) : IExecutionJournal
{
  public Task BeginAsync(Guid executionId, PackageManifest manifest, CancellationToken cancellationToken) =>
      Task.WhenAll(journals.Select(journal => journal.BeginAsync(executionId, manifest, cancellationToken)));

  public Task AppendAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken) =>
      Task.WhenAll(journals.Select(journal => journal.AppendAsync(executionEvent, cancellationToken)));

  public Task CompleteAsync(Guid executionId, ExecutionStatus status, string message, CancellationToken cancellationToken) =>
      Task.WhenAll(journals.Select(journal => journal.CompleteAsync(executionId, status, message, cancellationToken)));
}

public sealed class RedactingExecutionJournal(IExecutionJournal inner, SecretRedactor redactor) : IExecutionJournal
{
  public Task BeginAsync(Guid executionId, PackageManifest manifest, CancellationToken cancellationToken) =>
      inner.BeginAsync(executionId, manifest, cancellationToken);

  public Task AppendAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken) =>
      inner.AppendAsync(executionEvent with
      {
        Message = redactor.Redact(executionEvent.Message),
        Data = executionEvent.Data?.ToDictionary(item => item.Key, item => redactor.Redact(item.Value))
      }, cancellationToken);

  public Task CompleteAsync(Guid executionId, ExecutionStatus status, string message, CancellationToken cancellationToken) =>
      inner.CompleteAsync(executionId, status, redactor.Redact(message), cancellationToken);
}
