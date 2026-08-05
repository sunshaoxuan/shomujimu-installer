using System.Diagnostics;
using ShomuJimuInstaller.Infrastructure.Adapters;

namespace ShomuJimuInstaller.Infrastructure.Tests;

public sealed class InitialInstallationAssetTests
{
  [Theory]
  [MemberData(nameof(Scripts))]
  public async Task GeneratedPowerShellAsset_ParsesWithoutErrors(string name, string content)
  {
    using var workspace = new TestWorkspace();
    var path = workspace.PathOf(name);
    var parserPath = workspace.PathOf("parse-script.ps1");
    await File.WriteAllTextAsync(path, content);
    await File.WriteAllTextAsync(parserPath, "param([Parameter(Mandatory=$true)][string]$Path)\n$errors=$null\n$tokens=$null\n[System.Management.Automation.Language.Parser]::ParseFile($Path,[ref]$tokens,[ref]$errors)|Out-Null\nif($errors.Count){$errors|ForEach-Object{Write-Error $_};exit 1}\n");
    var powerShell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
        "WindowsPowerShell", "v1.0", "powershell.exe");
    var start = new ProcessStartInfo(powerShell)
    {
      UseShellExecute = false,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      CreateNoWindow = true
    };
    start.ArgumentList.Add("-NoLogo");
    start.ArgumentList.Add("-NoProfile");
    start.ArgumentList.Add("-NonInteractive");
    start.ArgumentList.Add("-ExecutionPolicy");
    start.ArgumentList.Add("Bypass");
    start.ArgumentList.Add("-File");
    start.ArgumentList.Add(parserPath);
    start.ArgumentList.Add("-Path");
    start.ArgumentList.Add(path);
    using var process = Process.Start(start) ?? throw new InvalidOperationException("PowerShell を開始できませんでした。");
    var stdout = await process.StandardOutput.ReadToEndAsync();
    var stderr = await process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();

    Assert.True(process.ExitCode == 0, $"{name}: {stdout} {stderr}");
  }

  public static IEnumerable<object[]> Scripts()
  {
    yield return ["invoke-suite.ps1", InitialInstallationAssets.SuiteActionScript];
    yield return ["configure-startup-task.ps1", InitialInstallationAssets.ScheduledTaskScript];
    yield return ["configure-minio.ps1", InitialInstallationAssets.MinioProvisioningScript];
  }

  [Fact]
  public void GeneratedAssets_ContainCurrentCompensationAndMinioContracts()
  {
    Assert.Contains("verifyUninstall", InitialInstallationAssets.SuiteActionScript, StringComparison.Ordinal);
    Assert.Contains("Dynamic TCP port range rollback verification failed", InitialInstallationAssets.SuiteActionScript, StringComparison.Ordinal);
    Assert.Contains("Scheduled task XML differs", InitialInstallationAssets.ScheduledTaskScript, StringComparison.Ordinal);
    Assert.Contains("@('--json','admin','user','info','shomuinstall',$User)", InitialInstallationAssets.MinioProvisioningScript, StringComparison.Ordinal);
    Assert.Contains("@('admin','policy','attach','shomuinstall') + $policies + @('--user',$User)", InitialInstallationAssets.MinioProvisioningScript, StringComparison.Ordinal);
    Assert.Contains("@('admin','policy','detach','shomuinstall',$policy,'--user',$User)", InitialInstallationAssets.MinioProvisioningScript, StringComparison.Ordinal);
  }
}
