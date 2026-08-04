using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ShomuJimuInstaller.Core.Presentation;
using ShomuJimuInstaller.Core.Validation;
using ShomuJimuInstaller.Infrastructure.Logging;
using ShomuJimuInstaller.Infrastructure.Packages;
using ShomuJimuInstaller.Infrastructure.Security;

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
  private PackageInboxScanResult? _lastScan;
  private CustomerInstallationFlow _flow = new();
  private CustomerPackagePresentation _packagePresentation =
      CustomerInstallationFlow.DescribePackages([]);

  public MainWindow()
  {
    InitializeComponent();
    Loaded += MainWindow_OnLoaded;
  }

  private async void MainWindow_OnLoaded(object sender, RoutedEventArgs e)
  {
    var configuredRoot = Environment.GetEnvironmentVariable(ProductIdentity.DataRootEnvironmentVariable);
    _dataRoot = string.IsNullOrWhiteSpace(configuredRoot) ? AppContext.BaseDirectory : Path.GetFullPath(configuredRoot);
    _incomingDirectory = Path.Combine(_dataRoot, "packages", "incoming");
    _trustRootDirectory = Path.Combine(AppContext.BaseDirectory, "trust", "roots");
    _inboxService = new PackageInboxService(
        _incomingDirectory,
        Path.Combine(_dataRoot, "packages", "archive"),
        Path.Combine(_dataRoot, "packages", "quarantine"),
        new PackageArchive(new CmsSignatureService(), new ManifestValidator()),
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
    if (!string.Equals(reviewMode, "success", StringComparison.OrdinalIgnoreCase))
    {
      BeginStage("backup", "実行構成を確認しています", "インストール前の最終準備を確認します。", 32);
      await Task.Delay(200);
      _flow.Fail("backup", "インストール実行機能がまだ構成されていません。環境への変更はありません。", restored: true);
      RefreshStages();
      WriteEvent("EXECUTION_HANDOFF_UNAVAILABLE", "development-build", "実行構成が未完了のため開始前に停止しました。");
      ShowResult(false, true, "インストールを開始できませんでした", "環境への変更はありません。ログを保守担当へ渡してください。");
      return;
    }

    WriteEvent("UI_REVIEW_FIXTURE_STARTED", "success", "画面検証用の実行を開始しました。");
    await RunStageAsync("backup", "バックアップしています", "復元用バックアップを確認しました。", 40);
    await RunStageAsync("install", "システムを更新しています", "ファイルとデータベースの更新が完了しました。", 68);
    await RunStageAsync("services", "サービスを起動しています", "庶務事務サービスが起動しました。", 78);
    await RunStageAsync("tests", "動作確認テストを実行しています", "データベース、サービス、ログイン画面の 3 件が成功しました。", 94);
    await RunStageAsync("complete", "最終確認をしています", "バージョンとシステム状態を確認しました。", 100);
    _flow.Complete("インストールが完了しました。");
    ShowResult(true, false, "インストールが完了しました", "庶務事務を利用できる状態です。");
    WriteEvent("UI_REVIEW_FIXTURE_COMPLETED", "success", "画面検証用の実行が完了しました。");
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
    ResultTestsText.Text = succeeded ? "3 / 3 成功" : "0 / 0";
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

  private sealed record CustomerStageRow(
      string Title,
      string Description,
      string StatusLabel,
      string StateMark,
      Brush StateBrush,
      Visibility TestBadgeVisibility);
}
