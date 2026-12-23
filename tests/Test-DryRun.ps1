#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot
$entry = Join-Path $repo 'Install-OHR.ps1'
$parent = Join-Path $repo '.work'
$root = Join-Path $parent ("test-" + [guid]::NewGuid().ToString('N'))
$work = "$root/work"
$target = "$work/LAB/Test"
$count = 0

function Assert-Result([bool]$Ok,[string]$Label) {
  if (!$Ok) { throw "検証失敗 $Label" }
  $script:count++
  Write-Host "確認 $script:count  $Label"
}

function Write-Zip([string]$File,$Items) {
  $zip = [IO.Compression.ZipFile]::Open($File,'Create')
  try {
    foreach ($path in $Items.Keys) {
      $writer = [IO.StreamWriter]::new($zip.CreateEntry($path).Open())
      try { $writer.Write($Items[$path]) } finally { $writer.Dispose() }
    }
  } finally { $zip.Dispose() }
}

function Invoke-Case([string]$Mode,[int[]]$Expected,[string[]]$Options=@()) {
  $output = & pwsh -NoProfile -NonInteractive -File $entry -Action $Mode -CustomerName LAB -EnvName Test -WorkRoot $work -DryRun @Options
  if ($LASTEXITCODE -notin $Expected) { throw "終了値が不正です $Mode $LASTEXITCODE $output" }
  return ($output -join ' ')
}

try {
  foreach ($dir in '1.tenant','2.ohr') { [void][IO.Directory]::CreateDirectory("$root/$dir") }
  $profile = Get-Content "$repo/docs/examples/lab.json" -Raw | ConvertFrom-Json -AsHashtable
  $profile.buckets = @('lab-data')
  $profile | ConvertTo-Json -Depth 5 | Set-Content "$root/lab.json"
  $keys = @($profile.ini.Keys) + @('MINIO_ROOT_USER','MINIO_ROOT_PASSWORD','REDIS_PASSWORD','POSTGRESQL_PASS')
  $items = @{'OneHrStandalone/bin/kernel/config.ini'=("[env]" + [Environment]::NewLine + (($keys | ForEach-Object {"$_=TEST_ONLY_SENTINEL"}) -join [Environment]::NewLine))}
  foreach ($cmd in 'install','start','stop','uninstall') {
    $items["OneHrStandalone/bin/kernel/$cmd.ps1"] = "throw '実行禁止'"
    $items["OneHrStandalone/bin/standalone/suite.$cmd.ps1"] = "throw '実行禁止'"
  }
  $items['OneHrStandalone/bin/kernel/util.ps1'] = '# 合成'
  foreach ($cmd in 'win-create-task-job','win-executor-at-start') { $items["OneHrStandalone/bin/standalone/schedule/$cmd.bat"]='exit /b 9' }
  foreach ($name in 'jdk','redis','minio','nginx','nssm') { $items["OneHrStandalone/software/$name.zip"]='合成' }
  Write-Zip "$root/base.zip" $items
  Write-Zip "$root/package.zip" @{'package/standalone.jar'='合成'}
  Write-Zip "$root/web.zip" @{'web/index.html'='合成'}
  $files = '1.tenant/i18n_svc_message','1.tenant/i18n_web_message','1.tenant/url_info','1.tenant/ohr_help',
           '2.ohr/1.ds-create','2.ohr/2.code','2.ohr/3.scheduled_task','2.ohr/4.account','2.ohr/5.ohr'
  foreach ($file in $files) { 'SELECT 1;' | Set-Content "$root/$file.sql" }
  $options = @('-Archive',"$root/base.zip",'-ProductRoot',$root,'-SqlRoot',$root,'-ConfigPath',"$root/lab.json")
  $before = (Get-FileHash "$root/base.zip").Hash
  $out = Invoke-Case A 0 $options
  Assert-Result ($out.Contains('実インストール未実行')) '設定作成と導入結果の分離'
  $checkpoint = Get-Content "$target/checkpoint.json" -Raw | ConvertFrom-Json
  $preview = "$target/$($checkpoint.id)"
  $text = Get-Content "$preview/config.ini.preview" -Raw
  Assert-Result ($text.Contains('POSTGRESQL_PASS=<未設定>') -and $text.Contains('POSTGRESQL_PORT=5432')) '設定プレビュー'
  $sql = Get-Content "$preview/tenant.sql.preview"
  Assert-Result (@($sql | Where-Object { !$_.StartsWith('-- ') }).Count -eq 0) 'SQL は全行コメント'
  Assert-Result (!(Get-ChildItem $target -File -Recurse | Select-String -SimpleMatch 'TEST_ONLY_SENTINEL')) '出荷設定の値を転記しない'
  $out = Invoke-Case Resume @(0,2)
  $report = Get-Content "$target/report.json" -Raw | ConvertFrom-Json
  Assert-Result ($out.Contains('再開します') -and $report.steps.Count -eq 20 -and !$report.installed) '再開と履歴入力'
  Assert-Result (@($report.steps | Where-Object { $_.executed -or !$_.postcondition -or !$_.recovery }).Count -eq 0) '全段階の事後条件と未実行状態'
  Assert-Result (($report.steps.operation | Where-Object { $_ -match '\.sql$' }) -join ',' -eq (($files | ForEach-Object {"$_.sql"}) -join ',')) '手順書の SQL 順序'
  Assert-Result ($report.services -contains 'ohr-standalone') 'JAR からサービス候補を取得'
  $out = Invoke-Case Status @(0,2)
  Assert-Result ($out.Contains('前回の検査記録')) '前回記録の照会'
  $out = Invoke-Case All @(0,2)
  Assert-Result ((Get-FileHash "$root/base.zip").Hash -eq $before -and @(Get-ChildItem $target -Directory).Count -eq 1) '再検査で入力とプレビューを保全'
  '変更' | Add-Content "$preview/tenant.sql.preview"
  $out = Invoke-Case Resume 1
  Assert-Result ($out.Contains('一致しません')) 'プレビュー改変時に停止'
  [IO.File]::WriteAllText("$root/1.tenant/ohr_help.sql",'')
  $out = Invoke-Case Resume 1
  Assert-Result ($out.Contains('入力が変わりました')) '入力変更で再開を拒否'
  $out = Invoke-Case B 2
  Assert-Result ($out.Contains('資材不足') -and $out.Contains('実行 0 件')) '空 SQL を実行済みにしない'
  $profile.ini.POSTGRESQL_DATABASE_OHR = $profile.ini.POSTGRESQL_DATABASE_TENANT
  $profile | ConvertTo-Json -Depth 5 | Set-Content "$root/invalid.json"
  $out = Invoke-Case A 1 @('-ConfigPath',"$root/invalid.json")
  Assert-Result ($out.Contains('DB 名が重複')) 'DB 名衝突時に停止'
  $items['../escape'] = '禁止'
  Write-Zip "$root/invalid.zip" $items
  $out = Invoke-Case A 1 @('-Archive',"$root/invalid.zip")
  Assert-Result ($out.Contains('ZIP 内のパス')) 'ZIP パス逸脱時に停止'
  $out = 'Q' | & pwsh -NoProfile -File $entry -WorkRoot $work
  Assert-Result ($LASTEXITCODE -eq 0 -and ($out -join ' ').Contains('導入未実行')) '対話メニューから終了'
  foreach ($newline in [char]10,([string][char]13+[char]10)) {
    $source = (Get-Content "$repo/utils/Operations.ps1" -Raw) -replace '\r?\n',$newline
    . ([scriptblock]::Create($source))
    . "$repo/utils/PhaseA-Logic.ps1"
    $previewData = New-Preview $profile
    Assert-Result (!$previewData['tenant.sql.preview'].Contains([char]13)) '改行差に依存しない SQL'
  }
  Write-Host "検査完了 $count 件。インストール未実行。"
} finally {
  if ((Split-Path $root) -eq $parent -and (Split-Path $root -Leaf) -match '^test-[0-9a-f]{32}$' -and (Test-Path -LiteralPath $root)) {
    Remove-Item -LiteralPath $root -Recurse -Force
  }
}
