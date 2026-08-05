using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;

namespace ShomuJimuInstaller.Infrastructure.Execution;

public sealed partial class PostgreSqlStepHandler : IExecutionStepHandler
{
  [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,62}$")]
  private static partial Regex IdentifierPattern();

  public bool CanHandle(StepType type) => type is StepType.RunPostgreSql or StepType.DatabaseObjectCheck;

  public Task<StepExecutionResult> ExecuteAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken) =>
      ExecuteActionAsync(step.Type, step.Arguments, context, cancellationToken);

  public Task<StepExecutionResult> RollbackAsync(PackageStep step, StepExecutionContext context, CancellationToken cancellationToken)
  {
    if (step.Rollback is null) return Task.FromResult(StepExecutionResult.Failure("rollback がありません。"));
    return ExecuteActionAsync(step.Rollback.Type, step.Rollback.Arguments, context, cancellationToken);
  }

  private static async Task<StepExecutionResult> ExecuteActionAsync(
      StepType type,
      IReadOnlyDictionary<string, string> arguments,
      StepExecutionContext context,
      CancellationToken cancellationToken)
  {
    var operation = ArgumentResolver.Required(arguments, "operation");
    if (operation == "noop") return StepExecutionResult.Success("データベース補償を後続の基線復元に委譲しました。");
    var config = ReadConfiguration(ResolvePath(ArgumentResolver.Required(arguments, "configPath"), context));
    return type == StepType.DatabaseObjectCheck
        ? await CheckAsync(operation, arguments, config, context, cancellationToken).ConfigureAwait(false)
        : await MutateAsync(operation, arguments, config, context, cancellationToken).ConfigureAwait(false);
  }

  private static async Task<StepExecutionResult> MutateAsync(
      string operation,
      IReadOnlyDictionary<string, string> arguments,
      IReadOnlyDictionary<string, string> config,
      StepExecutionContext context,
      CancellationToken cancellationToken)
  {
    if (operation is "backupDatabase" or "restoreDatabase" or "restoreDatabaseIfExists")
    {
      var tenant = RequiredConfig(config, "POSTGRESQL_DATABASE_TENANT");
      var backup = ResolveIdentifier(ArgumentResolver.Resolve(ArgumentResolver.Required(arguments, "backupDatabase"), context.Variables));
      await using var connection = new NpgsqlConnection(ConnectionString(config, "postgres"));
      await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
      if (operation == "backupDatabase")
      {
        if (await DatabaseExistsAsync(connection, backup, cancellationToken).ConfigureAwait(false))
          return StepExecutionResult.Success("データベース基線バックアップを確認しました。", new Dictionary<string, string> { ["backupDatabase"] = backup });
        var unsupported = await GetUnsupportedBackupFeaturesAsync(connection, tenant, cancellationToken).ConfigureAwait(false);
        if (unsupported.Count > 0)
          return StepExecutionResult.Failure($"この Tenant データベースは安全なテンプレート基線バックアップの条件を満たしません: {string.Join(", ", unsupported)}");
        await TerminateConnectionsAsync(connection, tenant, cancellationToken).ConfigureAwait(false);
        await ExecuteAdminAsync(connection, $"CREATE DATABASE {QuoteIdentifier(backup)} WITH TEMPLATE {QuoteIdentifier(tenant)}", cancellationToken).ConfigureAwait(false);
        return StepExecutionResult.Success("データベース基線バックアップを作成しました。", new Dictionary<string, string> { ["backupDatabase"] = backup });
      }

      if (!await DatabaseExistsAsync(connection, backup, cancellationToken).ConfigureAwait(false))
        return operation == "restoreDatabaseIfExists"
            ? StepExecutionResult.Success("データベース基線は既に復元済みです。")
            : StepExecutionResult.Failure("復元用データベースがありません。");
      await TerminateConnectionsAsync(connection, tenant, cancellationToken).ConfigureAwait(false);
      await ExecuteAdminAsync(connection, $"DROP DATABASE IF EXISTS {QuoteIdentifier(tenant)}", cancellationToken).ConfigureAwait(false);
      await ExecuteAdminAsync(connection, $"CREATE DATABASE {QuoteIdentifier(tenant)} WITH TEMPLATE {QuoteIdentifier(backup)}", cancellationToken).ConfigureAwait(false);
      await TerminateConnectionsAsync(connection, backup, cancellationToken).ConfigureAwait(false);
      await ExecuteAdminAsync(connection, $"DROP DATABASE {QuoteIdentifier(backup)}", cancellationToken).ConfigureAwait(false);
      return StepExecutionResult.Success("データベース基線を復元しました。");
    }

    if (operation == "applyTenant")
    {
      var tenant = RequiredConfig(config, "POSTGRESQL_DATABASE_TENANT");
      await using var connection = new NpgsqlConnection(ConnectionString(config, tenant));
      await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
      await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
      try
      {
        var scripts = JsonSerializer.Deserialize<List<string>>(ArgumentResolver.Required(arguments, "scripts")) ?? [];
        foreach (var script in scripts)
        {
          var path = ArgumentResolver.ResolvePackagePath(context.PackageRoot, ArgumentResolver.Resolve(script, context.Variables));
          var sql = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
          await using var command = new NpgsqlCommand(sql, connection, transaction) { CommandTimeout = 900 };
          await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        const string tenantSql = """
            UPDATE tenant
            SET url=$1,
                system_config=jsonb_set(jsonb_set(system_config::jsonb, '{shainnoLength}', to_jsonb($2::text)), '{enableLecture}', to_jsonb($3::boolean))
            WHERE tenant_id='public';
            DELETE FROM async_task_resource_distribution WHERE host_address=$4;
            INSERT INTO async_task_resource_distribution(cpu_cores, ram, host_address) VALUES($5, $6, $4);
            """;
        await using var tenantCommand = new NpgsqlCommand(tenantSql, connection, transaction)
        {
          Parameters =
          {
            new() { Value = ArgumentResolver.Required(arguments, "publicUrl") },
            new() { Value = int.Parse(ArgumentResolver.Required(arguments, "employeeNumberLength")) },
            new() { Value = bool.Parse(ArgumentResolver.Required(arguments, "enableLecture")) },
            new() { Value = ArgumentResolver.Required(arguments, "hostAddress") },
            new() { Value = int.Parse(ArgumentResolver.Required(arguments, "cpuCores")) },
            new() { Value = int.Parse(ArgumentResolver.Required(arguments, "ramMegabytes")) }
          }
        };
        await tenantCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return StepExecutionResult.Success("Tenant SQL と初期パラメータを適用しました。");
      }
      catch
      {
        await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        throw;
      }
    }

    return StepExecutionResult.Failure($"未対応の PostgreSQL operation です: {operation}");
  }

  private static async Task<StepExecutionResult> CheckAsync(
      string operation,
      IReadOnlyDictionary<string, string> arguments,
      IReadOnlyDictionary<string, string> config,
      StepExecutionContext context,
      CancellationToken cancellationToken)
  {
    if (operation is "databaseExists" or "databaseAbsent")
    {
      var database = ResolveIdentifier(ArgumentResolver.Resolve(ArgumentResolver.Required(arguments, "database"), context.Variables));
      await using var connection = new NpgsqlConnection(ConnectionString(config, "postgres"));
      await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
      var exists = await DatabaseExistsAsync(connection, database, cancellationToken).ConfigureAwait(false);
      var expected = operation == "databaseExists";
      return exists == expected
          ? StepExecutionResult.Success("データベース状態を確認しました。")
          : StepExecutionResult.Failure("データベース状態が期待値と一致しません。");
    }

    if (operation == "tenantConfigured")
    {
      var tenant = RequiredConfig(config, "POSTGRESQL_DATABASE_TENANT");
      await using var connection = new NpgsqlConnection(ConnectionString(config, tenant));
      await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
      const string sql = """
          SELECT EXISTS(
            SELECT 1 FROM tenant
            WHERE tenant_id='public' AND url=$1
              AND system_config->>'shainnoLength'=$2
              AND (system_config->>'enableLecture')::boolean=$3
          ) AND EXISTS(
            SELECT 1 FROM async_task_resource_distribution
            WHERE host_address=$4 AND cpu_cores=$5 AND ram=$6
          );
          """;
      await using var command = new NpgsqlCommand(sql, connection)
      {
        Parameters =
        {
          new() { Value = ArgumentResolver.Required(arguments, "publicUrl") },
          new() { Value = ArgumentResolver.Required(arguments, "employeeNumberLength") },
          new() { Value = bool.Parse(ArgumentResolver.Required(arguments, "enableLecture")) },
          new() { Value = ArgumentResolver.Required(arguments, "hostAddress") },
          new() { Value = int.Parse(ArgumentResolver.Required(arguments, "cpuCores")) },
          new() { Value = int.Parse(ArgumentResolver.Required(arguments, "ramMegabytes")) }
        }
      };
      return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true
          ? StepExecutionResult.Success("Tenant 初期パラメータを確認しました。")
          : StepExecutionResult.Failure("Tenant 初期パラメータが一致しません。");
    }

    return StepExecutionResult.Failure($"未対応の database check です: {operation}");
  }

  private static string ConnectionString(IReadOnlyDictionary<string, string> config, string database) =>
      new NpgsqlConnectionStringBuilder
      {
        Host = RequiredConfig(config, "POSTGRESQL_HOST"),
        Port = int.Parse(RequiredConfig(config, "POSTGRESQL_PORT")),
        Username = RequiredConfig(config, "POSTGRESQL_USER"),
        Password = RequiredConfig(config, "POSTGRESQL_PASS"),
        Database = database,
        Pooling = false,
        Timeout = 15,
        CommandTimeout = 900
      }.ConnectionString;

  private static Dictionary<string, string> ReadConfiguration(string path)
  {
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var line in File.ReadLines(path))
    {
      var trimmed = line.Trim();
      var separator = trimmed.IndexOf('=');
      if (separator > 0 && !trimmed.StartsWith(';') && !trimmed.StartsWith('#') && !trimmed.StartsWith('['))
        result[trimmed[..separator].Trim()] = trimmed[(separator + 1)..].Trim();
    }
    return result;
  }

  private static string RequiredConfig(IReadOnlyDictionary<string, string> config, string name) =>
      config.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
          ? value
          : throw new InvalidOperationException($"config.ini に {name} がありません。");

  private static string ResolvePath(string value, StepExecutionContext context)
  {
    var resolved = ArgumentResolver.Resolve(value, context.Variables);
    return Path.IsPathRooted(resolved)
        ? Path.GetFullPath(resolved)
        : ArgumentResolver.ResolvePackagePath(context.PackageRoot, resolved);
  }

  private static string ResolveIdentifier(string value) => IdentifierPattern().IsMatch(value)
      ? value
      : throw new InvalidOperationException("データベース識別子が不正です。");

  private static string QuoteIdentifier(string value) => $"\"{value.Replace("\"", "\"\"")}\"";

  private static async Task<bool> DatabaseExistsAsync(NpgsqlConnection connection, string database, CancellationToken cancellationToken)
  {
    await using var command = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM pg_database WHERE datname=$1)", connection)
    {
      Parameters = { new() { Value = database } }
    };
    return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
  }

  private static async Task ExecuteAdminAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
  {
    await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 900 };
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
  }

  private static async Task TerminateConnectionsAsync(NpgsqlConnection connection, string database, CancellationToken cancellationToken)
  {
    await using var command = new NpgsqlCommand(
        "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname=$1 AND pid<>pg_backend_pid()", connection)
    {
      Parameters = { new() { Value = database } }
    };
    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
  }

  private static async Task<IReadOnlyList<string>> GetUnsupportedBackupFeaturesAsync(
      NpgsqlConnection connection,
      string database,
      CancellationToken cancellationToken)
  {
    const string sql = """
        SELECT pg_get_userbyid(d.datdba)=current_user,
               d.datallowconn,
               d.datconnlimit=-1,
               NOT d.datistemplate,
               d.datacl IS NULL,
               NOT EXISTS(SELECT 1 FROM pg_db_role_setting s WHERE s.setdatabase=d.oid)
        FROM pg_database d
        WHERE d.datname=$1;
        """;
    await using var command = new NpgsqlCommand(sql, connection)
    {
      Parameters = { new() { Value = database } }
    };
    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
    if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return ["databaseMissing"];
    return BackupPrerequisiteFailures(Enumerable.Range(0, 6).Select(reader.GetBoolean).ToArray());
  }

  internal static IReadOnlyList<string> BackupPrerequisiteFailures(IReadOnlyList<bool> checks)
  {
    if (checks.Count != 6) throw new ArgumentException("PostgreSQL 基線確認は 6 項目必要です。", nameof(checks));
    var labels = new[] { "owner", "allowConnections", "connectionLimit", "templateFlag", "databaseAcl", "databaseRoleSettings" };
    return Enumerable.Range(0, labels.Length).Where(index => !checks[index]).Select(index => labels[index]).ToList();
  }
}
