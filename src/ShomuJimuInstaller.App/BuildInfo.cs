using System.Reflection;
using System.Runtime.InteropServices;

namespace ShomuJimuInstaller.App;

internal static class BuildInfo
{
  private static readonly Assembly Source = typeof(App).Assembly;
  private static readonly string[] Parts = Source.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
      .InformationalVersion.Split('+', 2);
  private static readonly string Number = Source.GetCustomAttributes<AssemblyMetadataAttribute>()
      .FirstOrDefault(item => item.Key == "BuildNumber")?.Value ?? "未設定";

  public static string Version => Parts[0];
  public static string Details =>
      $"インストーラー {Version}　ビルド番号 {Number}　コミットID {Parts.ElementAtOrDefault(1) ?? "不明"}　{RuntimeInformation.ProcessArchitecture}";
}
