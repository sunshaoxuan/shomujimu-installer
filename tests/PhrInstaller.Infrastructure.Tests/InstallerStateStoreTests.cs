using PhrInstaller.Core.Execution;
using PhrInstaller.Core.Planning;
using PhrInstaller.Infrastructure.State;

namespace PhrInstaller.Infrastructure.Tests;

public sealed class InstallerStateStoreTests
{
  [Fact]
  public async Task EnvironmentAndExecution_AreTransactional()
  {
    using var workspace = new TestWorkspace();
    var store = new InstallerStateStore(workspace.PathOf("state", "installer.db"));
    await store.InitializeAsync();
    var manifest = TestManifest.Patch();
    var installed = new InstalledEnvironment(manifest.CustomerId, manifest.EnvironmentId, manifest.ProductId,
        manifest.ProductVersion, manifest.SourceReleaseSequence!, new HashSet<Guid>());
    await store.UpsertEnvironmentAsync(installed);
    var executionId = Guid.NewGuid();
    await store.BeginAsync(executionId, manifest, default);
    await store.AppendAsync(new ExecutionEvent(executionId, DateTimeOffset.UtcNow, "TEST", null, "ok"), default);
    await store.CompleteAsync(executionId, ExecutionStatus.RecoveryRequired, "failure", default);

    var loaded = await store.GetEnvironmentAsync(manifest.EnvironmentId);
    var events = await store.GetEventsAsync(executionId);
    Assert.NotNull(loaded);
    Assert.True(loaded.RecoveryRequired);
    Assert.Single(events);
  }
}
