using System.Text.Json;
using Microsoft.Data.Sqlite;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Planning;
using ShomuJimuInstaller.Infrastructure.Migration;

namespace ShomuJimuInstaller.Infrastructure.State;

public sealed class InstallerStateStore(string databasePath) : IExecutionJournal
{
  private readonly string _connectionString = new SqliteConnectionStringBuilder
  {
    DataSource = Path.GetFullPath(databasePath),
    Mode = SqliteOpenMode.ReadWriteCreate,
    Cache = SqliteCacheMode.Shared,
    ForeignKeys = true,
    Pooling = false
  }.ToString();

  public async Task InitializeAsync(CancellationToken cancellationToken = default)
  {
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = Schema;
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
  }

  public async Task UpsertEnvironmentAsync(InstalledEnvironment environment, CancellationToken cancellationToken = default)
  {
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
    await ExecuteAsync(connection, transaction,
        "INSERT INTO customers(id) VALUES($customer) ON CONFLICT(id) DO NOTHING;",
        cancellationToken, ("$customer", environment.CustomerId.ToString())).ConfigureAwait(false);
    await ExecuteAsync(connection, transaction,
        "INSERT INTO products(id) VALUES($product) ON CONFLICT(id) DO NOTHING;",
        cancellationToken, ("$product", environment.ProductId.ToString())).ConfigureAwait(false);
    await ExecuteAsync(connection, transaction,
        """
            INSERT INTO environments(id, customer_id, product_id, product_version, release_sequence, recovery_required, updated_at)
            VALUES($id, $customer, $product, $version, $release, $recovery, $updated)
            ON CONFLICT(id) DO UPDATE SET
              customer_id=excluded.customer_id,
              product_id=excluded.product_id,
              product_version=excluded.product_version,
              release_sequence=excluded.release_sequence,
              recovery_required=excluded.recovery_required,
              updated_at=excluded.updated_at;
            """,
        cancellationToken,
        ("$id", environment.EnvironmentId.ToString()),
        ("$customer", environment.CustomerId.ToString()),
        ("$product", environment.ProductId.ToString()),
        ("$version", environment.ProductVersion),
        ("$release", environment.ReleaseSequence),
        ("$recovery", environment.RecoveryRequired ? 1 : 0),
        ("$updated", DateTimeOffset.UtcNow.ToString("O"))).ConfigureAwait(false);

    foreach (var packageId in environment.InstalledPackageIds)
    {
      await ExecuteAsync(connection, transaction,
          "INSERT INTO installed_packages(environment_id, package_id) VALUES($environment, $package) ON CONFLICT DO NOTHING;",
          cancellationToken, ("$environment", environment.EnvironmentId.ToString()), ("$package", packageId.ToString())).ConfigureAwait(false);
    }

    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
  }

  public async Task<InstalledEnvironment?> GetEnvironmentAsync(Guid environmentId, CancellationToken cancellationToken = default)
  {
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = "SELECT customer_id, product_id, product_version, release_sequence, recovery_required FROM environments WHERE id=$id;";
    command.Parameters.AddWithValue("$id", environmentId.ToString());
    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
    if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;
    var customer = Guid.Parse(reader.GetString(0));
    var product = Guid.Parse(reader.GetString(1));
    var version = reader.GetString(2);
    var release = reader.GetString(3);
    var recovery = reader.GetBoolean(4);
    await reader.DisposeAsync().ConfigureAwait(false);

    var packages = new HashSet<Guid>();
    var packageCommand = connection.CreateCommand();
    packageCommand.CommandText = "SELECT package_id FROM installed_packages WHERE environment_id=$id;";
    packageCommand.Parameters.AddWithValue("$id", environmentId.ToString());
    await using var packageReader = await packageCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
    while (await packageReader.ReadAsync(cancellationToken).ConfigureAwait(false)) packages.Add(Guid.Parse(packageReader.GetString(0)));
    return new InstalledEnvironment(customer, environmentId, product, version, release, packages, recovery);
  }

  public async Task AcceptMigrationBaselineAsync(
      Guid migrationId,
      InstalledEnvironment environment,
      LegacyEnvironmentCandidate candidate,
      string confirmedBy,
      bool confirmed,
      CancellationToken cancellationToken = default)
  {
    if (!confirmed) throw new InvalidOperationException("管理者確認が必要です。");
    if (migrationId == Guid.Empty) throw new ArgumentException("migrationId が空です。", nameof(migrationId));
    if (string.IsNullOrWhiteSpace(confirmedBy)) throw new ArgumentException("確認者が必要です。", nameof(confirmedBy));
    await UpsertEnvironmentAsync(environment, cancellationToken).ConfigureAwait(false);

    var safeEvidence = candidate.Evidence.Select(item => new
    {
      item.Kind,
      item.Path,
      item.Value,
      item.Confidence
    });
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = """
        INSERT INTO migration_baselines(id, environment_id, install_root, source_product_version, source_release_sequence,
          evidence_json, configuration_keys_json, confirmed_by, confirmed_at)
        VALUES($id, $environment, $root, $version, $release, $evidence, $keys, $confirmedBy, $confirmedAt);
        """;
    command.Parameters.AddWithValue("$id", migrationId.ToString());
    command.Parameters.AddWithValue("$environment", environment.EnvironmentId.ToString());
    command.Parameters.AddWithValue("$root", candidate.InstallRoot);
    command.Parameters.AddWithValue("$version", (object?)candidate.ProductVersion ?? DBNull.Value);
    command.Parameters.AddWithValue("$release", (object?)candidate.ReleaseSequence ?? DBNull.Value);
    command.Parameters.AddWithValue("$evidence", JsonSerializer.Serialize(safeEvidence));
    command.Parameters.AddWithValue("$keys", JsonSerializer.Serialize(candidate.Configuration.Keys.Order(StringComparer.OrdinalIgnoreCase)));
    command.Parameters.AddWithValue("$confirmedBy", confirmedBy.Trim());
    command.Parameters.AddWithValue("$confirmedAt", DateTimeOffset.UtcNow.ToString("O"));
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
  }

  public async Task<int> GetMigrationBaselineCountAsync(Guid environmentId, CancellationToken cancellationToken = default)
  {
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = "SELECT COUNT(*) FROM migration_baselines WHERE environment_id=$environment;";
    command.Parameters.AddWithValue("$environment", environmentId.ToString());
    return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
  }

  public async Task BeginAsync(Guid executionId, PackageManifest manifest, CancellationToken cancellationToken)
  {
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = """
            INSERT INTO executions(id, package_id, environment_id, status, started_at, message)
            VALUES($id, $package, $environment, 'Running', $started, '');
            """;
    command.Parameters.AddWithValue("$id", executionId.ToString());
    command.Parameters.AddWithValue("$package", manifest.PackageId.ToString());
    command.Parameters.AddWithValue("$environment", manifest.EnvironmentId.ToString());
    command.Parameters.AddWithValue("$started", DateTimeOffset.UtcNow.ToString("O"));
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
  }

  public async Task AppendAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken)
  {
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = """
            INSERT INTO execution_events(execution_id, timestamp, event_type, step_id, message, data_json)
            VALUES($execution, $timestamp, $type, $step, $message, $data);
            """;
    command.Parameters.AddWithValue("$execution", executionEvent.ExecutionId.ToString());
    command.Parameters.AddWithValue("$timestamp", executionEvent.Timestamp.ToString("O"));
    command.Parameters.AddWithValue("$type", executionEvent.EventType);
    command.Parameters.AddWithValue("$step", (object?)executionEvent.StepId?.ToString() ?? DBNull.Value);
    command.Parameters.AddWithValue("$message", executionEvent.Message);
    command.Parameters.AddWithValue("$data", executionEvent.Data is null ? DBNull.Value : JsonSerializer.Serialize(executionEvent.Data));
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
  }

  public async Task CompleteAsync(Guid executionId, ExecutionStatus status, string message, CancellationToken cancellationToken)
  {
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = "UPDATE executions SET status=$status, completed_at=$completed, message=$message WHERE id=$id;";
    command.Parameters.AddWithValue("$status", status.ToString());
    command.Parameters.AddWithValue("$completed", DateTimeOffset.UtcNow.ToString("O"));
    command.Parameters.AddWithValue("$message", message);
    command.Parameters.AddWithValue("$id", executionId.ToString());
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

    if (status == ExecutionStatus.RecoveryRequired)
    {
      var recovery = connection.CreateCommand();
      recovery.CommandText = "UPDATE environments SET recovery_required=1, updated_at=$updated WHERE id=(SELECT environment_id FROM executions WHERE id=$id);";
      recovery.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O"));
      recovery.Parameters.AddWithValue("$id", executionId.ToString());
      await recovery.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
  }

  public async Task<IReadOnlyList<ExecutionEvent>> GetEventsAsync(Guid executionId, CancellationToken cancellationToken = default)
  {
    var events = new List<ExecutionEvent>();
    await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
    var command = connection.CreateCommand();
    command.CommandText = "SELECT timestamp, event_type, step_id, message, data_json FROM execution_events WHERE execution_id=$id ORDER BY rowid;";
    command.Parameters.AddWithValue("$id", executionId.ToString());
    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
    {
      var data = reader.IsDBNull(4) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(reader.GetString(4));
      events.Add(new ExecutionEvent(
          executionId,
          DateTimeOffset.Parse(reader.GetString(0), null, System.Globalization.DateTimeStyles.RoundtripKind),
          reader.GetString(1),
          reader.IsDBNull(2) ? null : Guid.Parse(reader.GetString(2)),
          reader.GetString(3),
          data));
    }
    return events;
  }

  private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
  {
    var connection = new SqliteConnection(_connectionString);
    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
    var pragma = connection.CreateCommand();
    pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
    await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    return connection;
  }

  private static async Task ExecuteAsync(
      SqliteConnection connection,
      System.Data.Common.DbTransaction transaction,
      string sql,
      CancellationToken cancellationToken,
      params (string Name, object Value)[] parameters)
  {
    var command = connection.CreateCommand();
    command.Transaction = (SqliteTransaction)transaction;
    command.CommandText = sql;
    foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Name, parameter.Value);
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
  }

  private const string Schema = """
        PRAGMA foreign_keys=ON;
        CREATE TABLE IF NOT EXISTS customers(
          id TEXT PRIMARY KEY
        );
        CREATE TABLE IF NOT EXISTS products(
          id TEXT PRIMARY KEY
        );
        CREATE TABLE IF NOT EXISTS environments(
          id TEXT PRIMARY KEY,
          customer_id TEXT NOT NULL REFERENCES customers(id),
          product_id TEXT NOT NULL REFERENCES products(id),
          product_version TEXT NOT NULL,
          release_sequence TEXT NOT NULL,
          recovery_required INTEGER NOT NULL DEFAULT 0,
          updated_at TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS installed_packages(
          environment_id TEXT NOT NULL REFERENCES environments(id),
          package_id TEXT NOT NULL,
          PRIMARY KEY(environment_id, package_id)
        );
        CREATE TABLE IF NOT EXISTS executions(
          id TEXT PRIMARY KEY,
          package_id TEXT NOT NULL,
          environment_id TEXT NOT NULL REFERENCES environments(id),
          status TEXT NOT NULL,
          started_at TEXT NOT NULL,
          completed_at TEXT NULL,
          message TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS execution_events(
          execution_id TEXT NOT NULL REFERENCES executions(id),
          timestamp TEXT NOT NULL,
          event_type TEXT NOT NULL,
          step_id TEXT NULL,
          message TEXT NOT NULL,
          data_json TEXT NULL
        );
        CREATE TABLE IF NOT EXISTS backups(
          id TEXT PRIMARY KEY,
          execution_id TEXT NOT NULL REFERENCES executions(id),
          source_path TEXT NOT NULL,
          backup_path TEXT NOT NULL,
          sha256 TEXT NOT NULL,
          verified INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS migration_baselines(
          id TEXT PRIMARY KEY,
          environment_id TEXT NOT NULL REFERENCES environments(id),
          install_root TEXT NOT NULL,
          source_product_version TEXT NULL,
          source_release_sequence TEXT NULL,
          evidence_json TEXT NOT NULL,
          configuration_keys_json TEXT NOT NULL,
          confirmed_by TEXT NOT NULL,
          confirmed_at TEXT NOT NULL
        );
        """;
}
