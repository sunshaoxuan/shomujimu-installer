using System.IO;
using System.Windows;
using ShomuJimuInstaller.Core.Presentation;

namespace ShomuJimuInstaller.App;

public partial class App : Application
{
  protected override void OnStartup(StartupEventArgs e)
  {
    UiJournal.Write("APPLICATION_STARTED", $"version={typeof(App).Assembly.GetName().Version}");
    UiJournal.Write("APPLICATION_BUILD", BuildInfo.Details);
    try
    {
      var reports = Path.Combine(UiJournal.DataRoot, "reports");
      Directory.CreateDirectory(reports);
      File.WriteAllText(Path.Combine(reports, "installer-version.txt"), BuildInfo.Details);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
      UiJournal.Write("BUILD_REPORT_FAILED", $"版情報を保存できませんでした。{exception.GetType().Name}");
    }
    DispatcherUnhandledException += (_, args) =>
    {
      UiJournal.Write("UNHANDLED_EXCEPTION", args.Exception.GetType().Name);
    };
    base.OnStartup(e);
  }

  protected override void OnExit(ExitEventArgs e)
  {
    UiJournal.Write("APPLICATION_EXITED", $"code={e.ApplicationExitCode}");
    base.OnExit(e);
  }
}

internal static class UiJournal
{
  private static readonly object Gate = new();

  public static string LogPath => Path.Combine(DataRoot, "logs", "ui.log");

  public static string DataRoot
  {
    get
    {
      var configured = Environment.GetEnvironmentVariable(ProductIdentity.DataRootEnvironmentVariable);
      return string.IsNullOrWhiteSpace(configured)
          ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ProductIdentity.DataDirectoryName)
          : Path.GetFullPath(configured);
    }
  }

  public static void Write(string eventType, string message)
  {
    lock (Gate)
    {
      try
      {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        File.AppendAllText(LogPath, $"{DateTimeOffset.UtcNow:O}\t{eventType}\t{message}{Environment.NewLine}");
      }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
      {
        System.Diagnostics.Debug.WriteLine($"画面ログを書き込めません: {exception.GetType().Name}");
      }
    }
  }
}
