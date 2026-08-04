using System.IO;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PhrInstaller.App;

public partial class MainWindow : Window
{
  private readonly Grid[] _pages;
  private readonly string[] _titles =
  [
    "環境サマリー", "受信パッケージ", "事前検証", "実施プラン",
    "実行進捗", "業務確認", "完了と復元", "履歴と診断"
  ];
  private readonly string[] _descriptions =
  [
    "現在の環境、製品版、コンポーネントと健康状態を確認します。",
    "packages\\incoming に置かれた署名済み .phrpkg を確認します。",
    "署名、ハッシュ、対象環境、依存関係、補償可能性を実行前に検証します。",
    "現在状態から最高互換リリースまでの一意な実施チェーンを確認します。",
    "追加式イベントと各ステップの進捗を表示します。",
    "顧客固有の選択を日本語で一項目ずつ確認します。",
    "完了検証または自動ロールバックの結果を確認します。",
    "実行、バックアップ、移行証拠と脱敏診断を確認します。"
  ];
  private string _incomingDirectory = string.Empty;

  public MainWindow()
  {
    InitializeComponent();
    _pages = [OverviewPage, PackagesPage, PreflightPage, PlanPage, ProgressPage, CheckpointPage, ResultPage, HistoryPage];
    Loaded += MainWindow_OnLoaded;
  }

  private void MainWindow_OnLoaded(object sender, RoutedEventArgs e)
  {
    var root = Environment.GetEnvironmentVariable("PHR_INSTALLER_DATA_ROOT");
    root = string.IsNullOrWhiteSpace(root) ? AppContext.BaseDirectory : Path.GetFullPath(root);
    _incomingDirectory = Path.Combine(root, "packages", "incoming");
    Directory.CreateDirectory(_incomingDirectory);
    IncomingPathText.Text = _incomingDirectory;
    AdministratorStatusText.Text = IsAdministrator() ? "Administrators で実行中" : "管理者権限が必要です";
    ScanPackages();
    UiJournal.Write("WINDOW_READY", $"dpi={VisualTreeHelper.GetDpi(this).DpiScaleX:0.00}");

    if (Environment.GetCommandLineArgs().Contains("--ui-smoke", StringComparer.OrdinalIgnoreCase))
    {
      var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
      timer.Tick += (_, _) => { timer.Stop(); Close(); };
      timer.Start();
    }
  }

  private void NavigationList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
  {
    if (!IsLoaded || NavigationList.SelectedIndex < 0) return;
    ShowPage(NavigationList.SelectedIndex);
  }

  private void ShowPage(int index)
  {
    for (var pageIndex = 0; pageIndex < _pages.Length; pageIndex++)
      _pages[pageIndex].Visibility = pageIndex == index ? Visibility.Visible : Visibility.Collapsed;
    PageTitleText.Text = _titles[index];
    PageDescriptionText.Text = _descriptions[index];
    UiJournal.Write("PAGE_CHANGED", _titles[index]);
  }

  private void ScanPackages_OnClick(object sender, RoutedEventArgs e)
  {
    ScanPackages();
    NavigationList.SelectedIndex = 1;
  }

  private void ScanPackages()
  {
    PackageList.Items.Clear();
    var files = Directory.Exists(_incomingDirectory)
        ? Directory.EnumerateFiles(_incomingDirectory, "*.phrpkg", SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase).ToList()
        : [];
    foreach (var file in files) PackageList.Items.Add($"{Path.GetFileName(file)}    署名検証待ち");
    if (files.Count == 0) PackageList.Items.Add("受信パッケージはありません。");
    PackageCountText.Text = files.Count.ToString();
    UiJournal.Write("PACKAGE_SCAN", $"count={files.Count}");
  }

  private void Migration_OnClick(object sender, RoutedEventArgs e)
  {
    NavigationList.SelectedIndex = 7;
    UiJournal.Write("MIGRATION_DISCOVERY_REQUESTED", "ui");
  }

  private void Preflight_OnClick(object sender, RoutedEventArgs e)
  {
    PreflightProgress.Value = 100;
    PreflightStatusText.Text = "画面確認用の検証項目を表示しました。実パッケージの選択後に署名検証を実行します。";
    UiJournal.Write("PREFLIGHT_UI_REVIEW", "completed");
  }

  private void ApprovePlan_OnClick(object sender, RoutedEventArgs e)
  {
    ExecuteButton.IsEnabled = PackageCountText.Text != "0";
    ExecutionLogList.Items.Clear();
    ExecutionLogList.Items.Add(ExecuteButton.IsEnabled ? "実施プランが承認されました。" : "実行可能な検証済みパッケージがありません。");
    NavigationList.SelectedIndex = 4;
    UiJournal.Write("PLAN_REVIEWED", $"executable={ExecuteButton.IsEnabled}");
  }

  private void Execute_OnClick(object sender, RoutedEventArgs e)
  {
    ExecuteButton.IsEnabled = false;
    ExecutionProgress.Value = 5;
    ExecutionPercentText.Text = "5%";
    ExecutionLogList.Items.Add("実行エンジンへの引き渡しを開始しました。");
    UiJournal.Write("EXECUTION_REQUESTED", "validated-package");
  }

  private void BusinessCheckpoint_OnClick(object sender, RoutedEventArgs e)
  {
    if (BusinessConfirmedCheck.IsChecked != true)
    {
      MessageBox.Show(this, "API または DB プローブの確認結果を選択してください。", "業務確認", MessageBoxButton.OK, MessageBoxImage.Information);
      return;
    }
    UiJournal.Write("BUSINESS_CHECKPOINT_CONFIRMED", "public-prerequisite");
    NavigationList.SelectedIndex = 4;
  }

  private static bool IsAdministrator()
  {
    using var identity = WindowsIdentity.GetCurrent();
    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
  }
}
