#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$v = (Get-Content VERSION -Raw).Trim()
if ($v -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') { throw '版番号が不正です。' }
$display = & pwsh -NoProfile -File ./Install-OHR.ps1 -Version
if ($LASTEXITCODE -or !$display.Contains("PowerShell $v")) { throw '表示版が一致しません。' }
foreach ($file in 'README.md','CHANGELOG.md') {
  if (!(Get-Content $file -Raw).Contains(([char]96 + $v + [char]96))) { throw "$file の版が一致しません。" }
}
foreach ($file in @(Get-ChildItem *.md; Get-ChildItem docs -Recurse -File -Filter '*.md')) {
  foreach ($m in [regex]::Matches((Get-Content -LiteralPath $file.FullName -Raw),'\]\(([^)\s]+)\)')) {
    $relative = $m.Groups[1].Value.Split('#')[0]
    if ($relative -and $relative -notmatch '^https?://' -and !(Test-Path -LiteralPath (Join-Path $file.DirectoryName $relative))) {
      throw "$($file.Name) のリンク先がありません。$relative"
    }
  }
}
foreach ($file in Get-ChildItem Install-OHR.ps1,utils/*.ps1,resources/*.psd1,tests/*.ps1) {
  $errors = $null
  $tokens = $null
  [void][Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$tokens,[ref]$errors)
  if ($errors.Count) { throw "$($file.Name) に構文エラーがあります。" }
}
Write-Host "PowerShell $v の構文・相対リンク・表示版を確認しました。"
& pwsh -NoProfile -File ./tests/Test-DryRun.ps1
exit $LASTEXITCODE
