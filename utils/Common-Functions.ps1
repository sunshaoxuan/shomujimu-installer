function T([string]$Key) { return $script:TStrings[$Key] }
function Stop-Installer([string]$Message) { throw "OHR:$Message" }

function Assert-Code([string]$Value) {
  if ($Value -notmatch '^[a-z0-9][a-z0-9_-]{0,39}$' -or $Value -match '^(con|nul|prn|aux|com[1-9]|lpt[1-9])$') {
    Stop-Installer '顧客・環境コードには英数字と下線、ハイフンを指定してください。'
  }
}

function Write-Log([string]$Message, [string]$Level = 'INF') {
  $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')][$Level] $Message"
  Add-Content -LiteralPath $Session.Log -Value $line -Encoding utf8
  $color = switch ($Level) { 'ERR' {'Red'} 'WRN' {'Yellow'} default {'White'} }
  Write-Host "[$Level] $Message" -ForegroundColor $color
}

function Save-Record([string]$Path, $Value) {
  $tmp = "$Path.$([guid]::NewGuid().ToString('N')).tmp"
  try {
    [IO.File]::WriteAllText($tmp, ($Value | ConvertTo-Json -Depth 16))
    [IO.File]::Move($tmp,$Path,$true)
  } finally {
    if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
  }
}

function Read-Record([string]$Path) {
  if (![IO.File]::Exists($Path)) { Stop-Installer '設定または保存記録が見つかりません。' }
  return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable)
}

function Initialize-FilesystemStructure([string]$Customer,[string]$EnvironmentCode) {
  Assert-Code $Customer
  Assert-Code $EnvironmentCode
  $base = [IO.Path]::GetFullPath($WorkRoot,$PWD.Path)
  foreach ($part in @($base,$Customer,$EnvironmentCode)) {
    if ($part -ne $base) { $base = Join-Path $base $part }
    if ([IO.Directory]::Exists($base) -and ([IO.File]::GetAttributes($base) -band [IO.FileAttributes]::ReparsePoint)) {
      Stop-Installer '作業先のリンクは使用できません。'
    }
    [void][IO.Directory]::CreateDirectory($base)
  }
  return $base
}

function Invoke-Request([string]$Mode,[string]$Customer,[string]$EnvironmentCode) {
  $base = Initialize-FilesystemStructure $Customer $EnvironmentCode
  $lock = [IO.File]::Open("$base/session.lock",'OpenOrCreate','ReadWrite','None')
  try {
    $history = "$base/history.json"
    $last = if (Test-Path -LiteralPath $history) { Read-Record $history } else { @{} }
    $paths = [ordered]@{}
    foreach ($key in 'ConfigPath','Archive','ProductRoot','SqlRoot') {
      $v = Get-Variable -Scope Script -Name $key -ValueOnly
      if (!$v) { $v = $last[$key] }
      if ($v) { $paths[$key] = [IO.Path]::GetFullPath($v,$PWD.Path) }
    }
    $script:Session = @{
      Root=$base; Log="$base/events.log"; Paths=$paths
      Report="$base/report.json"; State="$base/checkpoint.json"
      Issues=[Collections.Generic.List[string]]::new()
      Observations=$null; Files=[ordered]@{}; Services=@(); Steps=@()
    }
    if ($Mode -eq 'Status') {
      $report = Read-Record $Session.Report
      Write-Host "前回の検査記録 $($report.time) / $($report.status) / 導入未実行"
      return [int]$report.exitCode
    }
    if ($paths.Count -ne 4) { Stop-Installer 'ConfigPath、Archive、ProductRoot、SqlRoot を指定してください。' }
    Write-Log "版 $VersionNumber / 操作 $Mode / Dry Run"
    Save-Record $Session.Report @{time=[datetime]::UtcNow; status='検査中断'; exitCode=1; installed=$false}
    $profile = Read-Record $paths.ConfigPath
    Test-Profile $profile
    Invoke-PhaseA $profile $Mode
    Save-Record $history $paths
    if ($Mode -ne 'A') { Invoke-PhaseB $profile }
    $result = if ($Session.Issues.Count) { 2 } else { 0 }
    $label = if ($result) { '要確認' } else { '静的検査完了' }
    Save-Record $Session.Report ([ordered]@{
      time=[datetime]::UtcNow; version=$VersionNumber; mode=$Mode; dryRun=$true
      installed=$false; status=$label; exitCode=$result; issues=$Session.Issues
      observations=$Session.Observations; assets=$Session.Files; services=$Session.Services; steps=$Session.Steps
    })
    Write-Log "検査結果 $label $($Session.Issues.Count) 件 / 実インストール未実行 / 終了コード $result"
    return $result
  } catch {
    Write-Log "中断 / $($_.Exception.GetType().Name) / 実インストール未実行" ERR
    throw
  } finally { $lock.Dispose() }
}

function Add-Issue([string]$Issue) {
  $Session.Issues.Add($Issue)
  Write-Log $Issue WRN
}
