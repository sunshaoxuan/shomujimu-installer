$script:IniKeys = @(
  'MINIO_HOST','MINIO_PORT','MINIO_ROOT_USER','MINIO_ROOT_PASSWORD','MINIO_CONSOLE_PORT','MINIO_STORAGE',
  'REDIS_HOST','REDIS_PORT','REDIS_PASSWORD','POSTGRESQL_HOST','POSTGRESQL_PORT','POSTGRESQL_USER',
  'POSTGRESQL_PASS','POSTGRESQL_DATABASE_TENANT','POSTGRESQL_DATABASE_OHR','OHR_DATA_DIR',
  'OHR_HOST_ADDRESS','OHR_SERVICE_PORT','PRO_FILE'
)
$script:SecretKeys = 'MINIO_ROOT_USER','MINIO_ROOT_PASSWORD','REDIS_PASSWORD','POSTGRESQL_PASS'
$script:TenantFiles = 'i18n_svc_message.sql','i18n_web_message.sql','url_info.sql','ohr_help.sql'
$script:OhrFiles = '1.ds-create.sql','2.code.sql','3.scheduled_task.sql','4.account.sql','5.ohr.sql'

function Test-Profile($ProfileData) {
  $fields = 'installRoot','publicUrl','healthUrl','employeeNumberLength','enableLecture','cpuCores','ramMegabytes','buckets','startupTask','ini'
  if ($ProfileData -isnot [Collections.IDictionary] -or $ProfileData.Count -ne $fields.Count) { Stop-Installer '設定項目数が不正です。' }
  foreach ($key in $fields) {
    if (!$ProfileData.Contains($key)) { Stop-Installer "設定がありません。$key" }
  }
  $ini = $ProfileData.ini
  if ($ini -isnot [Collections.IDictionary] -or $ini.Count -ne ($IniKeys.Count - $SecretKeys.Count)) {
    Stop-Installer 'ini の項目数が不正です。認証情報は指定できません。'
  }
  foreach ($key in $IniKeys) {
    if ($key -in $SecretKeys) { continue }
    $value = $ini[$key]
    if ($key -like '*_PORT') {
      if ($value -isnot [long] -and $value -isnot [int] -or $value -lt 1 -or $value -gt 65535) { Stop-Installer "$key のポートが不正です。" }
    } elseif ($value -isnot [string] -or $value -notmatch '^[a-z0-9_][a-z0-9_.-]{0,62}$' -and $key -notin 'MINIO_STORAGE','OHR_DATA_DIR') {
      Stop-Installer "$key の値が不正です。"
    }
  }
  foreach ($path in $ProfileData.installRoot,$ini.MINIO_STORAGE,$ini.OHR_DATA_DIR) {
    if ($path -isnot [string] -or $path -notmatch '^[a-z]:\\[\w.-]+(\\[\w.-]+)*$' -or $path -match '\\\.\.?($|\\)') {
      Stop-Installer '専用の絶対パスを指定してください。'
    }
  }
  foreach ($name in $ini.POSTGRESQL_DATABASE_TENANT,$ini.POSTGRESQL_DATABASE_OHR) {
    if ($name -cnotmatch '^[a-z_][a-z0-9_]{0,62}$' -or $name -in 'postgres','template0','template1') { Stop-Installer 'DB 名が不正です。' }
  }
  if ($ini.POSTGRESQL_DATABASE_TENANT -eq $ini.POSTGRESQL_DATABASE_OHR) { Stop-Installer 'DB 名が重複しています。' }
  foreach ($key in 'publicUrl','healthUrl') {
    $u = $ProfileData[$key]
    if ($u -isnot [string] -or $u -notmatch '^https?://[a-z0-9.-]+(:[0-9]+)?(/[a-z0-9._/-]*)?$' -or ![uri]::IsWellFormedUriString($u,'Absolute')) { Stop-Installer "$key の URL が不正です。" }
  }
  $range = @{employeeNumberLength=@(1,64);cpuCores=@(1,4096);ramMegabytes=@(128,16777216)}
  foreach ($key in $range.Keys) {
    $v = $ProfileData[$key]
    if ($v -isnot [long] -and $v -isnot [int] -or $v -lt $range[$key][0] -or $v -gt $range[$key][1]) { Stop-Installer "$key が範囲外です。" }
  }
  if ($ProfileData.enableLecture -isnot [bool] -or $ProfileData.startupTask -isnot [bool] -or $ProfileData.buckets -isnot [array]) { Stop-Installer 'フラグまたは bucket 配列が不正です。' }
  foreach ($bucket in $ProfileData.buckets) {
    if ($bucket -isnot [string] -or $bucket -cnotmatch '^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$') { Stop-Installer 'bucket 名が不正です。' }
  }
}

function Register-Asset([string]$Key,[string]$Path) {
  if (![IO.File]::Exists($Path)) { Add-Issue "$Key がありません。"; return $false }
  $file = Get-Item -LiteralPath $Path
  if ($file.Length -eq 0) { Add-Issue "$Key は空です。実行対象にできません。"; return $false }
  $Session.Files[$Key] = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
  return $true
}

function Test-ZipEntries($Zip) {
  $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
  foreach ($entry in $Zip.Entries) {
    $name = $entry.FullName
    if ($name -match '(^/|\\|:|(^|/)\.\.?(/|$)|//)' -or !$seen.Add($name)) { Stop-Installer 'ZIP 内のパスが不正または重複しています。' }
  }
}

function Read-ZipText($Zip,[string]$Path) {
  $entry = $Zip.GetEntry($Path)
  if (!$entry -or $entry.Length -gt 2MB) { Stop-Installer 'ZIP 内の必須ファイルを読み込めません。' }
  $reader = [IO.StreamReader]::new($entry.Open())
  try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Test-Component($Zip,[string]$Name) {
  Test-ZipEntries $Zip
  if ($Name -eq 'package.zip') {
    $jars = @($Zip.Entries | Where-Object { $_.FullName -match '^package/[\w.-]+\.jar$' -and $_.Length -gt 0 })
    if (!$jars.Count) { Add-Issue 'package.zip に JAR がありません。' }
    foreach ($jar in $jars) {
      $id = [IO.Path]::GetFileNameWithoutExtension($jar.Name) -replace '^ohr-',''
      $service = 'ohr-' + $id.ToLowerInvariant()
      if ($service -in $Session.Services) { Stop-Installer 'サービス名が重複しています。' }
      $Session.Services += $service
    }
  } elseif (!($Zip.Entries | Where-Object { $_.FullName -match '(^|/)index\.html$' -and $_.Length -gt 0 } | Select-Object -First 1)) {
    Add-Issue 'web.zip に index.html がありません。'
  }
}

function Test-Distribution {
  $Session.Services = @('ohr-mid-minio','ohr-mid-redis','ohr-nginx')
  if (!(Register-Asset 'OneHrStandalone.zip' $Session.Paths.Archive)) { return }
  $zip = [IO.Compression.ZipFile]::OpenRead($Session.Paths.Archive)
  try {
    Test-ZipEntries $zip
    $root = 'OneHrStandalone/'
    $required = @('bin/kernel/util.ps1','bin/kernel/install.ps1','bin/kernel/start.ps1',
      'bin/kernel/stop.ps1','bin/kernel/uninstall.ps1','bin/standalone/suite.install.ps1',
      'bin/standalone/suite.start.ps1','bin/standalone/suite.stop.ps1','bin/standalone/suite.uninstall.ps1',
      'bin/standalone/schedule/win-create-task-job.bat','bin/standalone/schedule/win-executor-at-start.bat',
      'software/jdk.zip','software/redis.zip','software/minio.zip','software/nssm.zip','software/nginx.zip')
    foreach ($path in $required) {
      $item = $zip.GetEntry($root+$path)
      if (!$item -or !$item.Length) { Add-Issue "ZIP 内の必須資材がありません。$path" }
    }
    $ini = Read-ZipText $zip ($root+'bin/kernel/config.ini')
    if ($ini -notmatch '(?m)^\[env\]\s*$') { Stop-Installer 'config.ini に env セクションがありません。' }
    foreach ($key in $IniKeys) {
      if ([regex]::Matches($ini,"(?m)^$key\s*=").Count -ne 1) { Add-Issue "config.ini の不足または重複 $key" }
    }
    foreach ($name in 'package.zip','web.zip') {
      $embedded = $zip.GetEntry($root+'software/'+$name)
      if ($embedded) {
        if ($embedded.Length -gt 2GB) { Stop-Installer '内包 ZIP の検査上限を超えました。' }
        $stream = $embedded.Open()
        try {
          $component = [IO.Compression.ZipArchive]::new($stream)
          try { Test-Component $component $name } finally { $component.Dispose() }
        } finally { $stream.Dispose() }
        Write-Log "$name は同梱版を検査しました。"
        continue
      } else {
        $path = Join-Path $Session.Paths.ProductRoot $name
        if (!(Register-Asset $name $path)) { continue }
        $component = [IO.Compression.ZipFile]::OpenRead($path)
        Write-Log "$name は外部資材を検査します。組合せの承認は別途必要です。"
      }
      try { Test-Component $component $name } finally { $component.Dispose() }
    }
  } finally { $zip.Dispose() }
}

function Invoke-PhaseA($ProfileData,[string]$Mode) {
  Write-Log 'A / ZIP 構造、設定キー、サービス候補、SQL を検査しています。'
  $resume = $Mode -eq 'Resume'
  if ($resume -and !(Test-Path -LiteralPath $Session.State)) { Stop-Installer '再開可能な検査記録がありません。' }
  $Session.Files['profile'] = (Get-FileHash -LiteralPath $Session.Paths.ConfigPath).Hash
  Test-Distribution
  foreach ($file in $TenantFiles) { [void](Register-Asset "1.tenant/$file" (Join-Path $Session.Paths.SqlRoot "1.tenant/$file")) }
  foreach ($file in $OhrFiles) { [void](Register-Asset "2.ohr/$file" (Join-Path $Session.Paths.SqlRoot "2.ohr/$file")) }
  if (!$ProfileData.buckets.Count) { Add-Issue 'MinIO bucket の承認値が未指定です。' }
  $inventory = [ordered]@{version=$VersionNumber; assets=$Session.Files; issues=$Session.Issues} | ConvertTo-Json -Depth 6 -Compress
  $id = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($inventory)))
  $dir = Join-Path $Session.Root $id
  $Session.Preview = $dir
  if ($resume -and (Read-Record $Session.State).id -ne $id) { Stop-Installer '入力が変わりました。A から再検査してください。' }
  $preview = New-Preview $ProfileData
  if (![IO.Directory]::Exists($dir)) { [void][IO.Directory]::CreateDirectory($dir) }
  if ([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint) { Stop-Installer 'プレビュー先がリンクです。' }
  foreach ($key in $preview.Keys) {
    $path = Join-Path $dir $key
    if (![IO.File]::Exists($path)) {
      $stream = [IO.File]::Open($path,'CreateNew','Write','None')
      try { $stream.Write([Text.Encoding]::UTF8.GetBytes($preview[$key])) } finally { $stream.Dispose() }
    }
    if (![string]::Equals([IO.File]::ReadAllText($path), $preview[$key], [StringComparison]::Ordinal)) { Stop-Installer 'プレビューの内容が一致しません。既存ファイルを保全してください。' }
  }
  Save-Record $Session.State @{id=$id; stage='Preview'; installed=$false}
  Write-Log "入力指紋 $($id.Substring(0,16)) / サービス候補 $($Session.Services.Count) 件"
  Write-Log '設定と SQL のプレビューを再読込して照合しました。'
  if ($resume) { Write-Log '保存済みの検査結果を照合し、計画作成から再開します。' }
}
