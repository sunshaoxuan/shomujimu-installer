using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Principal;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ShomuJimuInstaller.Core.Execution;
using ShomuJimuInstaller.Core.Models;
using ShomuJimuInstaller.Core.Planning;
using ShomuJimuInstaller.Core.Presentation;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Execution;
using ShomuJimuInstaller.Infrastructure.Logging;
using ShomuJimuInstaller.Infrastructure.Packages;
using ShomuJimuInstaller.Infrastructure.Security;
using ShomuJimuInstaller.Infrastructure.State;
using ShomuJimuInstaller.Infrastructure.Workspace;

namespace ShomuJimuInstaller.App;

public partial class MainWindow : Window
{
  private readonly SecretRedactor _redactor = new();
  private readonly Brush _pendingBrush = new SolidColorBrush(Color.FromRgb(183, 188, 198));
  private readonly Brush _failureBrush = new SolidColorBrush(Color.FromRgb(196, 62, 51));
  private readonly Brush _warningBrush = new SolidColorBrush(Color.FromRgb(224, 145, 43));
  private string _dataRoot = string.Empty;
  private string _incomingDirectory = string.Empty;
  private string _trustRootDirectory = string.Empty;
  private PackageInboxService? _inboxService;
  private PackageArchive? _packageArchive;
  private PackageInboxScanResult? _lastScan;
  private CustomerInstallationFlow _flow = new();
  private readonly HashSet<Guid> _verifiedExecutionSteps = [];
  private int _verificationTotal;
  private CustomerPackagePresentation _packagePresentation =
      CustomerInstallationFlow.DescribePackages([]);

  public MainWindow()
  {
    InitializeComponent();
    InstallerVersionText.Text = $"インストーラー {BuildInfo.Version}";
    InstallerVersionText.ToolTip = BuildInfo.Details;
    Loaded += MainWindow_OnLoaded;
  }

  private async void MainWindow_OnLoaded(object sender, RoutedEventArgs e)
  {
    var configuredRoot = Environment.GetEnvironmentVariable(ProductIdentity.DataRootEnvironmentVariable);
    _dataRoot = string.IsNullOrWhiteSpace(configuredRoot) ? AppContext.BaseDirectory : Path.GetFullPath(configuredRoot);
    _incomingDirectory = Path.Combine(_dataRoot, "packages", "incoming");
    _trustRootDirectory = Path.Combine(AppContext.BaseDirectory, "trust", "roots");
    _packageArchive = new PackageArchive(new CmsSignatureService(), new ManifestValidator());
    _inboxService = new PackageInboxService(
        _incomingDirectory,
        Path.Combine(_dataRoot, "packages", "archive"),
        Path.Combine(_dataRoot, "packages", "quarantine"),
        _packageArchive,
        _redactor);
    Directory.CreateDirectory(_incomingDirectory);
    RefreshStages();
    ShowPage(CustomerFlowPage.PackageSelection);
    await ScanPackagesAsync();
    WriteEvent("WINDOW_READY", $"dpi={VisualTreeHelper.GetDpi(this).DpiScaleX:0.00}", "画面を準備しました。");

    var reviewMode = GetUiReviewMode();
    if (!string.IsNullOrWhiteSpace(reviewMode)) await ApplyUiReviewModeAsync(reviewMode);

    if (Environment.GetCommandLineArgs().Contains("--ui-smoke", StringComparer.OrdinalIgnoreCase))
    {
      await Task.Delay(TimeSpan.FromSeconds(2));
      Close();
    }
  }

  private async void SelectPackages_OnClick(object sender, RoutedEventArgs e)
  {
    var dialog = new OpenFileDialog
    {
      Title = "庶務事務インストールパッケージを選択",
      Filter = $"庶務事務パッケージ (*{ProductIdentity.PackageExtension})|*{ProductIdentity.PackageExtension}",
      Multiselect = true,
      CheckFileExists = true
    };
    if (dialog.ShowDialog(this) != true) return;
    await ImportSelectedPackagesAsync(dialog.FileNames);
  }

  private void PackageDropArea_OnDragOver(object sender, DragEventArgs e)
  {
    e.Effects = HasPackageFiles(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
    e.Handled = true;
  }

  private async void PackageDropArea_OnDrop(object sender, DragEventArgs e)
  {
    if (!HasPackageFiles(e.Data)) return;
    var paths = (string[])e.Data.GetData(DataFormats.FileDrop)!;
    await ImportSelectedPackagesAsync(paths);
  }

  private static bool HasPackageFiles(IDataObject data)
  {
    if (!data.GetDataPresent(DataFormats.FileDrop)) return false;
    return data.GetData(DataFormats.FileDrop) is string[] paths
        && paths.Length > 0
        && paths.All(path => File.Exists(path)
            && string.Equals(Path.GetExtension(path), ProductIdentity.PackageExtension, StringComparison.OrdinalIgnoreCase));
  }

  private async Task ImportSelectedPackagesAsync(IReadOnlyCollection<string> paths)
  {
    SelectionErrorPanel.Visibility = Visibility.Collapsed;
    try
    {
      foreach (var source in paths)
      {
        var fullSource = Path.GetFullPath(source);
        var destination = Path.Combine(_incomingDirectory, Path.GetFileName(source));
        if (string.Equals(fullSource, Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)) continue;
        destination = UniqueDestination(destination);
        File.Copy(fullSource, destination, overwrite: false);
      }
      WriteEvent("PACKAGE_SELECTED", $"count={paths.Count}", $"{paths.Count} 件のパッケージを受け付けました。");
      await ScanPackagesAsync();
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
      ShowSelectionError("パッケージを読み込めませんでした。ファイルの場所とアクセス権を確認してください。");
      WriteEvent("PACKAGE_IMPORT_FAILED", exception.GetType().Name, "パッケージを読み込めませんでした。");
    }
  }

  private async Task ScanPackagesAsync()
  {
    if (_inboxService is null) return;
    using var trustRoots = TrustedRootProvider.Load(typeof(App).Assembly, _trustRootDirectory);
    foreach (var issue in trustRoots.Issues)
      WriteEvent("TRUST_ROOT_REJECTED", $"{issue.Source};{issue.Code}", "信頼情報を確認できませんでした。");

    try
    {
      _lastScan = await _inboxService.ScanAsync(trustRoots.Certificates);
      foreach (var package in _lastScan.Packages)
        WriteEvent($"PACKAGE_{package.State.ToString().ToUpperInvariant()}",
            $"file={package.FileName};code={package.Code};message={package.Message}",
            package.State == PackageIntakeState.Verified
                ? $"{package.FileName} を確認しました。"
                : $"{package.FileName} は使用できません。コード: {package.Code}");

      _packagePresentation = CustomerInstallationFlow.DescribePackages(
          _lastScan.VerifiedPackages.Select(item => item.Manifest).ToList());
      UpdatePackageSelection();
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
      _lastScan = null;
      ShowSelectionError("パッケージを確認できませんでした。ログを保守担当へ渡してください。");
      WriteEvent("PACKAGE_SCAN_FAILED", exception.GetType().Name, "パッケージの確認に失敗しました。");
    }
  }

  private void UpdatePackageSelection()
  {
    var hasVerifiedPackages = _packagePresentation.PackageCount > 0;
    SelectedPackagePanel.Visibility = hasVerifiedPackages ? Visibility.Visible : Visibility.Collapsed;
    PackageKindText.Text = _packagePresentation.KindLabel;
    PackageVersionText.Text = _packagePresentation.VersionLabel;
    PackageFileCountText.Text = _packagePresentation.FileCountLabel;

    var rejected = _lastScan?.Packages.Count(item => item.State != PackageIntakeState.Verified) ?? 0;
    if (rejected > 0)
      ShowSelectionError("使用できないパッケージがありました。安全のため対象ファイルを隔離しました。詳細はログで確認できます。");
    else if (hasVerifiedPackages && !_packagePresentation.IsSupportedSelection)
      ShowSelectionError("初期導入と更新は同時に実行できません。どちらか一方を選択してください。");
    else
      SelectionErrorPanel.Visibility = Visibility.Collapsed;

    StartButton.IsEnabled = hasVerifiedPackages
        && _packagePresentation.IsSupportedSelection
        && IsAdministrator();
    FooterStatusText.Text = StartButton.IsEnabled
        ? "パッケージの準備ができました"
        : hasVerifiedPackages
            ? "パッケージの組み合わせを確認してください"
            : "パッケージを選択してください";
  }

  private async void StartInstallation_OnClick(object sender, RoutedEventArgs e)
  {
    if (_lastScan?.VerifiedPackages.Count is null or 0) return;
    StartButton.IsEnabled = false;
    _flow = new CustomerInstallationFlow();
    _flow.Start();
    ShowPage(CustomerFlowPage.Installation);
    WriteEvent("CUSTOMER_FLOW_STARTED", $"packages={_lastScan.VerifiedPackages.Count}", "インストールを開始しました。");
    await RunCustomerFlowAsync();
  }

  private async Task RunCustomerFlowAsync()
  {
    await RunStageAsync("package", "パッケージの安全性を確認しています", "署名、内容、更新順序を確認しました。", 12);

    BeginStage("server", "サーバーを確認しています", "Windows、管理者権限、システム構成を確認します。", 20);
    await Task.Delay(250);
    var supportedServer = Environment.Is64BitOperatingSystem
        && Environment.OSVersion.Version.Build >= 20348
        && IsAdministrator();
    if (!supportedServer)
    {
      _flow.Fail("server", "このサーバーではインストールを開始できませんでした。", restored: true);
      RefreshStages();
      ShowResult(false, true, "このサーバーではインストールを開始できませんでした。", "サーバーの設定を保守担当へ確認してください。");
      return;
    }
    CompleteStage("server", "サーバーを確認しました", 28);

    var reviewMode = GetUiReviewMode();
    if (string.Equals(reviewMode, "success", StringComparison.OrdinalIgnoreCase))
    {
      WriteEvent("UI_REVIEW_FIXTURE_STARTED", "success", "画面検証用の実行を開始しました。");
      await RunStageAsync("backup", "バックアップしています", "復元用バックアップを確認しました。", 40);
      await RunStageAsync("install", "システムを更新しています", "ファイルとデータベースの更新が完了しました。", 68);
      await RunStageAsync("services", "サービスを起動しています", "庶務事務サービスが起動しました。", 78);
      await RunStageAsync("tests", "動作確認テストを実行しています", "データベース、サービス、ログイン画面の 3 件が成功しました。", 94);
      await RunStageAsync("complete", "最終確認をしています", "バージョンとシステム状態を確認しました。", 100);
      _verificationTotal = 3;
      _verifiedExecutionSteps.Clear();
      _verifiedExecutionSteps.UnionWith([Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()]);
      _flow.Complete("インストールが完了しました。");
      ShowResult(true, false, "インストールが完了しました", "庶務事務を利用できる状態です。");
      WriteEvent("UI_REVIEW_FIXTURE_COMPLETED", "success", "画面検証用の実行が完了しました。");
      return;
    }

    var verified = _lastScan!.VerifiedPackages;
    if (verified.Count == 1 && verified[0].Manifest.PackageKind == PackageKind.Initial)
    {
      await ExecuteInitialInstallationAsync(verified[0]);
      return;
    }

    {
      BeginStage("backup", "実行構成を確認しています", "インストール前の最終準備を確認します。", 32);
      await Task.Delay(200);
      _flow.Fail("backup", "インストール実行機能がまだ構成されていません。環境への変更はありません。", restored: true);
      RefreshStages();
      WriteEvent("EXECUTION_HANDOFF_UNAVAILABLE", "development-build", "実行構成が未完了のため開始前に停止しました。");
      ShowResult(false, true, "インストールを開始できませんでした", "環境への変更はありません。ログを保守担当へ渡してください。");
      return;
    }
  }

  private async Task ExecuteInitialInstallationAsync(VerifiedPackage package)
  {
    if (_packageArchive is null || _inboxService is null) throw new InvalidOperationException("パッケージサービスが初期化されていません。");
    var executionId = Guid.NewGuid();
    var paths = InstallerWorkspace.Create(_dataRoot);
    var executionWorkRoot = Path.Combine(paths.Work, executionId.ToString("N"));
    var packageRoot = Path.Combine(executionWorkRoot, "package");
    var retainWork = false;
    _verifiedExecutionSteps.Clear();
    _verificationTotal = ExecutionVerificationPlan.Count(package.Manifest.Steps);
    BeginStage("backup", "復元準備を開始しています", "ファイルとデータベースの基線を保存します。", 32);
    try
    {
      await _packageArchive.ExtractVerifiedAsync(package, packageRoot);
      var stateStore = new InstallerStateStore(Path.Combine(paths.State, "installer.db"));
      await stateStore.InitializeAsync();
      var existing = await stateStore.GetEnvironmentAsync(package.Manifest.EnvironmentId);
      if (existing?.RecoveryRequired == true) throw new InvalidOperationException("復旧確認が必要な環境です。保守担当へ連絡してください。");
      if (existing is not null && existing.InstalledPackageIds.Count > 0)
        throw new InvalidOperationException("初期導入済みの環境です。更新パッケージを使用してください。");
      if (existing is null)
        await stateStore.UpsertEnvironmentAsync(new InstalledEnvironment(
            package.Manifest.CustomerId,
            package.Manifest.EnvironmentId,
            package.Manifest.ProductId,
            "0.0.0",
            "0001.01.01.0",
            new HashSet<Guid>(),
            false));
      using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
      var journal = new CompositeExecutionJournal(
          new RedactingExecutionJournal(stateStore, _redactor),
          new JsonLinesExecutionJournal(paths.Logs, _redactor),
          new UiExecutionJournal(this, package.Manifest));
      var engine = new ExecutionEngine(
          [new FileStepHandler(), new ProcessStepHandler(_redactor), new PostgreSqlStepHandler(), new CheckStepHandler(httpClient, _redactor)],
          journal,
          new ManifestValidator());
      var context = new StepExecutionContext(
          executionId,
          packageRoot,
          executionWorkRoot,
          new Dictionary<string, string>
          {
            ["executionId"] = executionId.ToString("D"),
            ["executionIdN"] = executionId.ToString("N"),
            ["workRoot"] = executionWorkRoot
          });
      var result = await engine.ExecuteAsync(package.Manifest, context);
      if (result.Status == ExecutionStatus.Succeeded)
      {
        await stateStore.UpsertEnvironmentAsync(new InstalledEnvironment(
            package.Manifest.CustomerId,
            package.Manifest.EnvironmentId,
            package.Manifest.ProductId,
            package.Manifest.ProductVersion,
            package.Manifest.ReleaseSequence,
            new HashSet<Guid> { package.Manifest.PackageId },
            false));
        _inboxService.Archive(package);
        foreach (var stage in CustomerInstallationFlow.DefaultStages.Where(stage => stage.Code is "backup" or "install" or "services" or "tests" or "complete"))
          _flow.CompleteStage(stage.Code);
        SetProgress(100);
        _flow.Complete("インストールが完了しました。");
        ShowResult(true, false, "インストールが完了しました", "庶務事務を利用できる状態です。");
      }
      else
      {
        var restored = result.Status == ExecutionStatus.RolledBack;
        retainWork = result.Status == ExecutionStatus.RecoveryRequired;
        _flow.Fail("install", result.Message, restored);
        ShowResult(false, restored,
            restored ? "インストールを完了できませんでした" : "環境の復旧に確認が必要です",
            restored ? "変更を自動復元しました。ログを保守担当へ渡してください。" : "庶務事務を使用せず、保守担当へ連絡してください。");
      }
    }
    catch (Exception exception)
    {
      var message = _redactor.Redact(exception.Message);
      _flow.Fail("backup", message, restored: true);
      WriteEvent("INITIAL_EXECUTION_PREPARE_FAILED", exception.GetType().Name, "インストール開始前の準備に失敗しました。");
      ShowResult(false, true, "インストールを開始できませんでした", "環境への変更はありません。ログを保守担当へ渡してください。");
    }
    finally
    {
      if (!retainWork && Directory.Exists(executionWorkRoot))
      {
        try { Directory.Delete(executionWorkRoot, recursive: true); }
        catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
        {
          WriteEvent("EXECUTION_WORK_CLEANUP_FAILED", cleanup.GetType().Name, "一時作業領域の後処理をログへ記録しました。");
        }
      }
    }
  }

  private void ApplyExecutionEvent(PackageManifest manifest, ExecutionEvent executionEvent)
  {
    var step = executionEvent.StepId is { } stepId ? manifest.Steps.FirstOrDefault(item => item.StepId == stepId) : null;
    WriteEvent(executionEvent.EventType, step?.Name ?? executionEvent.Message, executionEvent.Message);
    if (executionEvent.EventType == "STEP_SUCCEEDED" && step is not null && ExecutionVerificationPlan.IsVerificationStep(step))
      _verifiedExecutionSteps.Add(step.StepId);
    if (executionEvent.EventType == "ROLLBACK_STARTED")
    {
      _flow.BeginRestore("install", "自動復元中");
      CurrentStageText.Text = "自動復元しています";
      CurrentStageDescriptionText.Text = step?.Name ?? "変更前の状態へ戻しています。";
      RefreshStages();
      return;
    }
    if (executionEvent.EventType != "STEP_STARTED" || step is null) return;
    var index = manifest.Steps.ToList().FindIndex(item => item.StepId == step.StepId);
    var progress = 34 + (int)Math.Round((index + 1) * 58d / manifest.Steps.Count);
    var stage = step.Type == StepType.HttpCheck || step.Type == StepType.DatabaseObjectCheck
        ? "tests"
        : step.Name.Contains("起動", StringComparison.Ordinal) ? "services"
        : step.Name.Contains("バックアップ", StringComparison.Ordinal) ? "backup"
        : "install";
    BeginStage(stage, step.Name, "自動で処理しています。画面を閉じずにお待ちください。", progress);
  }

  private async Task RunStageAsync(string code, string current, string complete, int progress)
  {
    BeginStage(code, current, CustomerInstallationFlow.DefaultStages.Single(item => item.Code == code).Description,
        Math.Max(0, progress - 8));
    await Task.Delay(280);
    CompleteStage(code, complete, progress);
  }

  private void BeginStage(string code, string current, string description, int progress)
  {
    _flow.BeginStage(code, "実行中");
    CurrentStageText.Text = current;
    CurrentStageDescriptionText.Text = description;
    SetProgress(progress);
    RefreshStages();
    WriteEvent("CUSTOMER_STAGE_STARTED", code, current);
  }

  private void CompleteStage(string code, string message, int progress)
  {
    _flow.CompleteStage(code, "完了");
    CurrentStageDescriptionText.Text = message;
    SetProgress(progress);
    RefreshStages();
    WriteEvent("CUSTOMER_STAGE_SUCCEEDED", code, message);
  }

  private void RefreshStages()
  {
    StageList.ItemsSource = _flow.Stages.Select(item => new CustomerStageRow(
        item.Definition.Title,
        item.Definition.Description,
        StatusLabel(item.State),
        StateMark(item.State),
        StateBrush(item.State),
        item.Definition.IsTest ? Visibility.Visible : Visibility.Collapsed)).ToList();
  }

  private void SetProgress(int progress)
  {
    OverallProgress.Value = progress;
    OverallProgressText.Text = $"{progress}%";
    FooterStatusText.Text = $"インストール中  {progress}%";
  }

  private void ShowResult(bool succeeded, bool restored, string title, string description)
  {
    ShowPage(CustomerFlowPage.Result);
    ResultTitleText.Text = title;
    ResultDescriptionText.Text = description;
    ResultIconCircle.Background = succeeded ? SuccessBrush : restored ? _warningBrush : _failureBrush;
    ResultIconText.Text = succeeded ? "✓" : "!";
    RecoveryPanel.Visibility = succeeded ? Visibility.Collapsed : Visibility.Visible;
    DiagnosticButton.Visibility = succeeded ? Visibility.Collapsed : Visibility.Visible;
    RecoveryTitleText.Text = restored
        ? "環境はインストール開始前の状態です"
        : "環境の復旧には保守担当の確認が必要です";
    RecoveryDescriptionText.Text = restored
        ? "変更前に停止したか、自動復元と復元確認が完了しました。"
        : "RecoveryRequired のため、庶務事務を使用せず保守担当へ連絡してください。";
    ResultProductVersionText.Text = _lastScan?.VerifiedPackages.LastOrDefault()?.Manifest.ProductVersion ?? "変更なし";
    ResultReleaseText.Text = _lastScan?.VerifiedPackages.LastOrDefault()?.Manifest.ReleaseSequence ?? "変更なし";
    ResultTestsText.Text = $"{_verifiedExecutionSteps.Count} / {_verificationTotal} 成功";
    ResultEnvironmentText.Text = succeeded ? "正常" : restored ? "変更なし" : "確認が必要";
    ResultEnvironmentText.Foreground = succeeded ? SuccessBrush : restored ? _warningBrush : _failureBrush;
    FooterStatusText.Text = succeeded ? "インストールが完了しました" : "インストール結果を確認してください";
    WriteEvent("CUSTOMER_RESULT_SHOWN", $"succeeded={succeeded};restored={restored}", title);
  }

  private void ShowPage(CustomerFlowPage page)
  {
    SelectionPage.Visibility = page == CustomerFlowPage.PackageSelection ? Visibility.Visible : Visibility.Collapsed;
    ProgressPage.Visibility = page == CustomerFlowPage.Installation ? Visibility.Visible : Visibility.Collapsed;
    ResultPage.Visibility = page == CustomerFlowPage.Result ? Visibility.Visible : Visibility.Collapsed;
    SetStepState(StepOneCircle, StepOneLabel, page >= CustomerFlowPage.PackageSelection, page > CustomerFlowPage.PackageSelection);
    SetStepState(StepTwoCircle, StepTwoLabel, page >= CustomerFlowPage.Installation, page > CustomerFlowPage.Installation);
    SetStepState(StepThreeCircle, StepThreeLabel, page >= CustomerFlowPage.Result, false);
    StepLineOne.Background = page >= CustomerFlowPage.Installation ? SuccessBrush : _pendingBrush;
    StepLineTwo.Background = page >= CustomerFlowPage.Result ? SuccessBrush : _pendingBrush;
  }

  private static void SetStepState(System.Windows.Controls.Border circle, System.Windows.Controls.TextBlock label, bool active, bool completed)
  {
    circle.Background = active ? (completed ? SuccessBrush : BrandBrush) : PendingBrush;
    label.Foreground = active ? TextBrush : MutedBrush;
    label.FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
  }

  private async Task ApplyUiReviewModeAsync(string mode)
  {
    if (string.Equals(mode, "selection", StringComparison.OrdinalIgnoreCase)) return;
    _packagePresentation = new CustomerPackagePresentation("月次アップデート", "対象バージョン 1.5.2+20260831", "1 ファイル", 1, true);
    PackageKindText.Text = _packagePresentation.KindLabel;
    PackageVersionText.Text = _packagePresentation.VersionLabel;
    PackageFileCountText.Text = _packagePresentation.FileCountLabel;
    SelectedPackagePanel.Visibility = Visibility.Visible;
    StartButton.IsEnabled = true;
    if (string.Equals(mode, "progress", StringComparison.OrdinalIgnoreCase))
    {
      _flow = new CustomerInstallationFlow();
      _flow.Start();
      _flow.CompleteStage("package");
      _flow.CompleteStage("server");
      _flow.BeginStage("backup");
      RefreshStages();
      ShowPage(CustomerFlowPage.Installation);
      CurrentStageText.Text = "バックアップしています";
      CurrentStageDescriptionText.Text = "元の状態へ戻せるように保存しています。";
      SetProgress(36);
    }
    else if (string.Equals(mode, "success", StringComparison.OrdinalIgnoreCase))
    {
      _flow = new CustomerInstallationFlow();
      _flow.Start();
      foreach (var stage in CustomerInstallationFlow.DefaultStages) _flow.CompleteStage(stage.Code);
      _verificationTotal = 3;
      _verifiedExecutionSteps.Clear();
      _verifiedExecutionSteps.UnionWith([Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()]);
      _flow.Complete("インストールが完了しました。");
      ShowResult(true, false, "インストールが完了しました", "庶務事務を利用できる状態です。");
      ResultProductVersionText.Text = "1.5.2";
      ResultReleaseText.Text = "2026.08.31.0";
    }
    else if (string.Equals(mode, "failure", StringComparison.OrdinalIgnoreCase))
    {
      _flow = new CustomerInstallationFlow();
      _flow.Start();
      _flow.CompleteStage("package");
      _flow.CompleteStage("server");
      _flow.Fail("backup", "バックアップ確認に失敗しました。", restored: true);
      ShowResult(false, true, "インストールを開始できませんでした", "環境への変更はありません。ログを保守担当へ渡してください。");
    }
    await Task.CompletedTask;
  }

  private void OpenLogs_OnClick(object sender, RoutedEventArgs e)
  {
    var directory = Path.GetDirectoryName(UiJournal.LogPath)!;
    Directory.CreateDirectory(directory);
    Process.Start(new ProcessStartInfo("explorer.exe", directory) { UseShellExecute = true });
    WriteEvent("LOG_FOLDER_OPENED", "ui", "ログフォルダーを開きました。");
  }

  private void SaveDiagnostic_OnClick(object sender, RoutedEventArgs e)
  {
    var dialog = new SaveFileDialog
    {
      Title = "診断レポートを保存",
      Filter = "テキストファイル (*.txt)|*.txt",
      FileName = $"{ProductIdentity.DisplayName}-diagnostic-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.txt"
    };
    if (dialog.ShowDialog(this) != true) return;
    var report = string.Join(Environment.NewLine,
        $"{ProductIdentity.DisplayName} 診断レポート",
        BuildInfo.Details,
        $"作成日時: {DateTimeOffset.Now:O}",
        $"結果: {ResultTitleText.Text}",
        $"環境: {ResultEnvironmentText.Text}",
        $"UI ログ: {UiJournal.LogPath}");
    File.WriteAllText(dialog.FileName, report);
    WriteEvent("DIAGNOSTIC_SAVED", Path.GetExtension(dialog.FileName), "診断レポートを保存しました。");
  }

  private void Finish_OnClick(object sender, RoutedEventArgs e) => Close();

  private void ShowSelectionError(string message)
  {
    SelectionErrorText.Text = message;
    SelectionErrorPanel.Visibility = Visibility.Visible;
  }

  private void WriteEvent(string eventType, string detail, string customerMessage)
  {
    UiJournal.Write(eventType, _redactor.Redact(detail));
    DetailLogText.AppendText($"{DateTimeOffset.Now:HH:mm:ss}  {customerMessage}{Environment.NewLine}");
    DetailLogText.ScrollToEnd();
  }

  private static bool IsAdministrator()
  {
    using var identity = WindowsIdentity.GetCurrent();
    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
  }

  private static string UniqueDestination(string path)
  {
    if (!File.Exists(path)) return path;
    return Path.Combine(Path.GetDirectoryName(path)!,
        $"{Path.GetFileNameWithoutExtension(path)}.{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.{Guid.NewGuid():N}{Path.GetExtension(path)}");
  }

  private static string? GetUiReviewMode()
  {
#if DEBUG
    var configured = Environment.GetEnvironmentVariable(ProductIdentity.UiReviewEnvironmentVariable);
    if (!string.IsNullOrWhiteSpace(configured)) return configured;
    const string prefix = "--ui-review=";
    return Environment.GetCommandLineArgs()
        .FirstOrDefault(argument => argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..];
#else
    return null;
#endif
  }

  private string StatusLabel(CustomerStageState state) => state switch
  {
    CustomerStageState.Running => "実行中",
    CustomerStageState.Succeeded => "完了",
    CustomerStageState.Failed => "失敗",
    CustomerStageState.Restoring => "自動復元中",
    CustomerStageState.Restored => "復元済み",
    _ => "待機中"
  };

  private string StateMark(CustomerStageState state) => state switch
  {
    CustomerStageState.Succeeded => "✓",
    CustomerStageState.Running => "●",
    CustomerStageState.Restoring => "↻",
    CustomerStageState.Restored => "✓",
    CustomerStageState.Failed => "!",
    _ => string.Empty
  };

  private Brush StateBrush(CustomerStageState state) => state switch
  {
    CustomerStageState.Succeeded => SuccessBrush,
    CustomerStageState.Running => BrandBrush,
    CustomerStageState.Restoring => _warningBrush,
    CustomerStageState.Restored => _warningBrush,
    CustomerStageState.Failed => _failureBrush,
    _ => _pendingBrush
  };

  private static Brush BrandBrush => (Brush)Application.Current.Resources["BrandBrush"];
  private static Brush SuccessBrush => (Brush)Application.Current.Resources["SuccessBrush"];
  private static Brush PendingBrush => new SolidColorBrush(Color.FromRgb(183, 188, 198));
  private static Brush TextBrush => (Brush)Application.Current.Resources["TextBrush"];
  private static Brush MutedBrush => (Brush)Application.Current.Resources["MutedBrush"];

  private sealed class UiExecutionJournal(MainWindow owner, PackageManifest manifest) : IExecutionJournal
  {
    public Task BeginAsync(Guid executionId, PackageManifest packageManifest, CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task AppendAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken)
    {
      await owner.Dispatcher.InvokeAsync(() => owner.ApplyExecutionEvent(manifest, executionEvent),
          System.Windows.Threading.DispatcherPriority.Normal, cancellationToken);
    }

    public async Task CompleteAsync(Guid executionId, ExecutionStatus status, string message, CancellationToken cancellationToken)
    {
      await owner.Dispatcher.InvokeAsync(
          () => owner.ApplyExecutionEvent(manifest,
              new ExecutionEvent(executionId, DateTimeOffset.UtcNow, "EXECUTION_COMPLETED", null, message,
                  new Dictionary<string, string> { ["status"] = status.ToString() })),
          System.Windows.Threading.DispatcherPriority.Normal, cancellationToken);
    }
  }

  private sealed record CustomerStageRow(
      string Title,
      string Description,
      string StatusLabel,
      string StateMark,
      Brush StateBrush,
      Visibility TestBadgeVisibility);
}
