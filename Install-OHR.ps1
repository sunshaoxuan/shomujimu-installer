#Requires -Version 7.2
[CmdletBinding()]
param(
  [ValidateSet('Menu','A','B','All','Resume','Status')][string]$Action = 'Menu',
  [string]$CustomerName, [string]$EnvName,
  [string]$ConfigPath, [string]$Archive, [string]$ProductRoot, [string]$SqlRoot,
  [string]$WorkRoot = (Join-Path $PSScriptRoot 'work'),
  [switch]$DryRun = $true,
  [switch]$Version
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:VersionNumber = (Get-Content -LiteralPath "$PSScriptRoot/VERSION" -Raw).Trim()
$script:TStrings = Import-PowerShellDataFile "$PSScriptRoot/resources/strings.ja.psd1"
$script:Session = $null
foreach ($file in 'Common-Functions','Menu-Handler','PhaseA-Logic','PhaseB-Logic','Operations') {
  . "$PSScriptRoot/utils/$file.ps1"
}

function Start-Installer {
  Write-Host "$(T MenuTitle)   PowerShell $VersionNumber" -ForegroundColor Cyan
  if ($Version) { return 0 }
  if (!$DryRun) { Stop-Installer 'この開発版では実インストールを実行できません。' }
  Write-Host 'DRY RUN   |   導入先への書込み・DB 接続・サービス操作なし' -ForegroundColor Yellow
  if ($Action -eq 'Menu') { return Show-MainMenu }
  return Invoke-Request $Action $CustomerName $EnvName
}

try { $code = Start-Installer }
catch {
  $reason = if ($_.Exception.Message.StartsWith('OHR:')) { $_.Exception.Message.Substring(4) } else { "処理を中断しました。$($_.Exception.GetType().Name) / $($_.InvocationInfo.ScriptLineNumber) 行" }
  Write-Host "[ERR] $reason" -ForegroundColor Red
  exit 1
}
exit $code
