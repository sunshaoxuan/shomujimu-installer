# 生成物は検査用。外部の SQL や製品スクリプトを読み込んで実行しない。
function New-Preview($ProfileData) {
  $ini = $ProfileData.ini
  $lines = @('[env]')
  foreach ($key in $IniKeys) {
    $v = if ($key -in $SecretKeys) { '<未設定>' } else { $ini[$key] }
    $lines += "$key=$v"
  }
  $lecture = $ProfileData.enableLecture.ToString().ToLowerInvariant()
  $server = $ini.OHR_HOST_ADDRESS
  $database = @"
-- 検討用。既存 DB には適用禁止。
CREATE DATABASE "$($ini.POSTGRESQL_DATABASE_TENANT)";
CREATE DATABASE "$($ini.POSTGRESQL_DATABASE_OHR)";
"@
  $tenant = @"
-- Tenant の基礎テーブルと public 行の存在が前提。対象行数を確認すること。
UPDATE tenant
SET url='$($ProfileData.publicUrl)',
    system_config=jsonb_set(jsonb_set(system_config::jsonb,'{shainnoLength}',to_jsonb('$($ProfileData.employeeNumberLength)'::text)),'{enableLecture}',to_jsonb($lecture::boolean))
WHERE tenant_id='public';
DELETE FROM async_task_resource_distribution WHERE host_address='$server';
INSERT INTO async_task_resource_distribution(cpu_cores,ram,host_address)
VALUES ($($ProfileData.cpuCores),$($ProfileData.ramMegabytes),'$server');
"@
  $output = [ordered]@{'config.ini.preview'=($lines -join [Environment]::NewLine)}
  foreach ($item in @{ 'create.sql.preview'=$database; 'tenant.sql.preview'=$tenant }.GetEnumerator()) {
    # 誤投入を防ぐため全行をコメントとして出力する。
    $output[$item.Key] = ($item.Value -replace '\r\n', [string][char]10) -replace '(?m)^','-- '
  }
  return $output
}

function New-PlanStep([string]$Name,[string]$Operation,[string]$Check,[string]$Recovery,[string[]]$RequiredFiles=@()) {
  $missing = @($RequiredFiles | Where-Object { !$Session.Files.Contains($_) })
  $status = if ($missing.Count) { '資材不足' } else { '未実行' }
  return [ordered]@{ name=$Name; operation=$Operation; postcondition=$Check
    recovery=$Recovery; status=$status; missing=$missing; executed=$false }
}

function Get-ServerObservations($ProfileData) {
  $admin = $false
  if ($IsWindows) {
    $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    $admin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  }
  $drive = [IO.DriveInfo]::GetDrives() | Where-Object { $_.Name -eq [IO.Path]::GetPathRoot($ProfileData.installRoot) -and $_.IsReady } | Select-Object -First 1
  $free = if ($drive) { [Math]::Floor($drive.AvailableFreeSpace/1GB) } else { $null }
  $names = @()
  $ports = @()
  if ($IsWindows) {
    $names = @(Get-Service -Name 'ohr-*' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name)
    $listeners = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
    $ini = $ProfileData.ini
    $ports = @($ini.MINIO_PORT,$ini.MINIO_CONSOLE_PORT,$ini.REDIS_PORT,$ini.OHR_SERVICE_PORT |
      Where-Object { $_ -in @($listeners | Select-Object -ExpandProperty Port) })
  }
  return [ordered]@{
    windows=$IsWindows; x64=[Environment]::Is64BitOperatingSystem; admin=$admin
    build=[Environment]::OSVersion.Version.Build; freeGiB=$free
    destinationExists=(Test-Path -LiteralPath $ProfileData.installRoot)
    existingServiceCount=$names.Count; occupiedPorts=$ports
    psqlAvailable=($null -ne (Get-Command psql.exe -CommandType Application -ErrorAction SilentlyContinue))
    databaseAccess='未確認'; target='検査端末のみ'
  }
}
