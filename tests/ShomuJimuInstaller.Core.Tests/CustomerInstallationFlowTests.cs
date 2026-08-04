using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Presentation;

namespace ShomuJimuInstaller.Core.Tests;

public sealed class CustomerInstallationFlowTests
{
  [Fact]
  public void DefaultFlow_UsesSevenCustomerFacingStages_WithVisibleTests()
  {
    Assert.Equal(7, CustomerInstallationFlow.DefaultStages.Count);
    var test = Assert.Single(CustomerInstallationFlow.DefaultStages, item => item.IsTest);
    Assert.Equal("tests", test.Code);
  }

  [Fact]
  public void SuccessfulFlow_ProducesClearTerminalResult()
  {
    var flow = new CustomerInstallationFlow();

    flow.Start();
    flow.BeginStage("package");
    flow.CompleteStage("package");
    flow.Complete("インストールが完了しました。");

    Assert.Equal(CustomerFlowPage.Result, flow.Page);
    Assert.Equal(CustomerResultState.Succeeded, flow.Result);
    Assert.Equal(CustomerStageState.Succeeded, flow.Stages[0].State);
  }

  [Theory]
  [InlineData(true, CustomerResultState.RolledBack, CustomerStageState.Restored)]
  [InlineData(false, CustomerResultState.RecoveryRequired, CustomerStageState.Failed)]
  public void FailedFlow_DistinguishesRestoredAndRecoveryRequired(
      bool restored,
      CustomerResultState expectedResult,
      CustomerStageState expectedStage)
  {
    var flow = new CustomerInstallationFlow();
    flow.Start();

    flow.Fail("install", "失敗しました。", restored);

    Assert.Equal(expectedResult, flow.Result);
    Assert.Equal(expectedStage, flow.Stages.Single(item => item.Definition.Code == "install").State);
  }

  [Fact]
  public void DescribePackages_ExplainsContinuousPatchChain()
  {
    var first = ManifestFactory.Patch("2026.06.30.0", "2026.07.31.0") with
    {
      PackageKind = PackageKind.Patch,
      DisplayVersion = "1.5.1+20260731",
      ReleaseSequence = "2026.07.31.0"
    };
    var second = ManifestFactory.Patch("2026.07.31.0", "2026.08.31.0") with
    {
      PackageId = Guid.NewGuid(),
      PackageKind = PackageKind.Patch,
      DisplayVersion = "1.5.2+20260831",
      ReleaseSequence = "2026.08.31.0"
    };

    var result = CustomerInstallationFlow.DescribePackages([first, second]);

    Assert.True(result.IsSupportedSelection);
    Assert.Equal("連続アップデート 2 件", result.KindLabel);
    Assert.Equal("対象バージョン 1.5.2+20260831", result.VersionLabel);
  }

  [Fact]
  public void DescribePackages_RejectsMixedInitialAndPatchSelection()
  {
    var initial = ManifestFactory.Patch("2026.06.30.0", "2026.07.31.0") with { PackageKind = PackageKind.Initial };
    var patch = ManifestFactory.Patch("2026.07.31.0", "2026.08.31.0") with { PackageKind = PackageKind.Patch };

    var result = CustomerInstallationFlow.DescribePackages([initial, patch]);

    Assert.False(result.IsSupportedSelection);
    Assert.Equal("異なる種類のパッケージ", result.KindLabel);
  }
}
