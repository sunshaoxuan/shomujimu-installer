using ShomuJimuInstaller.Infrastructure.Execution;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class PostgreSqlStepHandlerTests
{
  [Fact]
  public void BackupPrerequisites_AcceptOnlyCompleteSafeBaseline()
  {
    Assert.Empty(PostgreSqlStepHandler.BackupPrerequisiteFailures([true, true, true, true, true, true]));

    var failures = PostgreSqlStepHandler.BackupPrerequisiteFailures([false, true, true, true, false, true]);

    Assert.Equal(["owner", "databaseAcl"], failures);
  }
}
