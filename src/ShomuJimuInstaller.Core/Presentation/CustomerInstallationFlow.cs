using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Planning;

namespace ShomuJimuInstaller.Core.Presentation;

public enum CustomerFlowPage
{
  PackageSelection,
  Installation,
  Result
}

public enum CustomerStageState
{
  Pending,
  Running,
  Succeeded,
  Failed,
  Restoring,
  Restored
}

public enum CustomerResultState
{
  None,
  Succeeded,
  RolledBack,
  RecoveryRequired
}

public sealed record CustomerStageDefinition(string Code, string Title, string Description, bool IsTest = false);

public sealed record CustomerStageStatus(CustomerStageDefinition Definition, CustomerStageState State, string Message);

public sealed record CustomerPackagePresentation(
    string KindLabel,
    string VersionLabel,
    string FileCountLabel,
    int PackageCount,
    bool IsSupportedSelection);

public sealed class CustomerInstallationFlow
{
  public static IReadOnlyList<CustomerStageDefinition> DefaultStages { get; } =
  [
    new("package", "インストールパッケージの確認", "署名と内容を安全に確認します。"),
    new("server", "サーバー環境の確認", "インストールできる状態か確認します。"),
    new("backup", "インストール前バックアップ", "元の状態へ戻せるように保存します。"),
    new("install", "システムのインストール", "必要なファイルとデータベースを更新します。"),
    new("services", "サービスの起動", "庶務事務のサービスを起動します。"),
    new("tests", "データベースと画面の動作確認", "インストール結果を自動テストします。", true),
    new("complete", "完了確認", "バージョンとシステム状態を確認します。")
  ];

  private readonly List<CustomerStageStatus> _stages = DefaultStages
      .Select(stage => new CustomerStageStatus(stage, CustomerStageState.Pending, "待機中"))
      .ToList();

  public CustomerFlowPage Page { get; private set; } = CustomerFlowPage.PackageSelection;
  public CustomerResultState Result { get; private set; }
  public IReadOnlyList<CustomerStageStatus> Stages => _stages;
  public string ResultMessage { get; private set; } = string.Empty;

  public void Start()
  {
    if (Page != CustomerFlowPage.PackageSelection)
      throw new InvalidOperationException("インストールはパッケージ選択画面から開始します。");
    Page = CustomerFlowPage.Installation;
  }

  public void BeginStage(string code, string message = "実行中") =>
      Replace(code, CustomerStageState.Running, message);

  public void CompleteStage(string code, string message = "完了") =>
      Replace(code, CustomerStageState.Succeeded, message);

  public void BeginRestore(string code, string message = "自動復元中") =>
      Replace(code, CustomerStageState.Restoring, message);

  public void CompleteRestore(string code, string message = "復元済み") =>
      Replace(code, CustomerStageState.Restored, message);

  public void Complete(string message)
  {
    EnsureRunning();
    Result = CustomerResultState.Succeeded;
    ResultMessage = message;
    Page = CustomerFlowPage.Result;
  }

  public void Fail(string code, string message, bool restored)
  {
    EnsureRunning();
    Replace(code, restored ? CustomerStageState.Restored : CustomerStageState.Failed,
        restored ? "自動復元が完了しました" : "復元に確認が必要です");
    Result = restored ? CustomerResultState.RolledBack : CustomerResultState.RecoveryRequired;
    ResultMessage = message;
    Page = CustomerFlowPage.Result;
  }

  public static CustomerPackagePresentation DescribePackages(IReadOnlyCollection<PackageManifest> manifests)
  {
    if (manifests.Count == 0)
      return new CustomerPackagePresentation("未選択", "選択してください", "0 ファイル", 0, false);

    var kinds = manifests.Select(item => item.PackageKind).Distinct().ToList();
    var supported = kinds.Count == 1 && kinds[0] is PackageKind.Initial or PackageKind.Patch;
    var kind = kinds.Count == 1
        ? kinds[0] switch
        {
          PackageKind.Initial when manifests.Count == 1 => "初期導入",
          PackageKind.Patch when manifests.Count == 1 => "月次アップデート",
          PackageKind.Patch => $"連続アップデート {manifests.Count} 件",
          _ => "信頼情報の更新"
        }
        : "異なる種類のパッケージ";
    var target = manifests
        .OrderBy(item => ReleaseSequence.Parse(item.ReleaseSequence))
        .Last();
    return new CustomerPackagePresentation(
        kind,
        $"対象バージョン {target.DisplayVersion}",
        $"{manifests.Count} ファイル",
        manifests.Count,
        supported && !(kinds[0] == PackageKind.Initial && manifests.Count > 1));
  }

  private void Replace(string code, CustomerStageState state, string message)
  {
    EnsureRunning();
    var index = _stages.FindIndex(item => string.Equals(item.Definition.Code, code, StringComparison.Ordinal));
    if (index < 0) throw new ArgumentOutOfRangeException(nameof(code), code, "顧客向け段階がありません。");
    _stages[index] = _stages[index] with { State = state, Message = message };
  }

  private void EnsureRunning()
  {
    if (Page != CustomerFlowPage.Installation)
      throw new InvalidOperationException("インストール実行中だけ段階を更新できます。");
  }
}
