using System.IO;
using System.Windows;
using ShomuJimuInstaller.Core.Presentation;

namespace ShomuJimuInstaller.App;

public partial class App : Application
{
  protected override void OnStartup(StartupEventArgs e)
  {
    UiJournal.Write("APPLICATION_STARTED", $"version={typeof(App).Assembly.GetName().Version}");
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

  public static string LogPath
  {
    get
    {
      var configured = Environment.GetEnvironmentVariable(ProductIdentity.DataRootEnvironmentVariable);
      var root = string.IsNullOrWhiteSpace(configured)
          ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ProductIdentity.DataDirectoryName)
          : Path.GetFullPath(configured);
      return Path.Combine(root, "logs", "ui.log");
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
        System.Diagnostics.Debug.WriteLine($"UI journal unavailable: {exception.GetType().Name}");
      }
    }
  }
}
