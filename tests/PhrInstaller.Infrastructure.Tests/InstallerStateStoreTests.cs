using PhrInstaller.Core.Execution;
using PhrInstaller.Core.Planning;
using PhrInstaller.Infrastructure.Migration;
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

  [Fact]
  public async Task ConfirmedMigration_PersistsBaselineWithoutConfigurationValues()
  {
    using var workspace = new TestWorkspace();
    var database = workspace.PathOf("state", "installer.db");
    var store = new InstallerStateStore(database);
    await store.InitializeAsync();
    var manifest = TestManifest.Patch();
    var environment = new InstalledEnvironment(
        manifest.CustomerId, manifest.EnvironmentId, manifest.ProductId,
        manifest.ProductVersion, manifest.ReleaseSequence, new HashSet<Guid>(), false);
    var candidate = new LegacyEnvironmentCandidate(
        @"C:\PHR", "1.5.0", "2026.07.26.0",
        new Dictionary<string, string> { ["DB_PASSWORD"] = "plain-secret" },
        [], [new MigrationEvidence("configuration", @"C:\PHR\config.ini", "1 keys", "high")]);

    await store.AcceptMigrationBaselineAsync(Guid.NewGuid(), environment, candidate, "Administrator", true);

    Assert.Equal(1, await store.GetMigrationBaselineCountAsync(environment.EnvironmentId));
    var bytes = await File.ReadAllBytesAsync(database);
    Assert.DoesNotContain("plain-secret", System.Text.Encoding.UTF8.GetString(bytes));
  }
}
