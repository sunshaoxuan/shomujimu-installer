param(
  [Parameter(Mandatory)][string]$DataRoot,
  [string]$Publish = 'artifacts/publish'
)
$ErrorActionPreference = 'Stop'
$props = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup
$base = $props.VersionPrefix
$version = $base
if ($props.VersionSuffix) { $version += "-$($props.VersionSuffix)" }
if ($version -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-(alpha|beta|rc)\.(0|[1-9]\d*))?$') {
  throw "版番号の形式が不正です $version"
}
$commit = git rev-parse HEAD
if ($LASTEXITCODE) { throw 'コミットを確認できません。' }
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version") { throw 'タグが一致しません。' }
foreach ($name in 'README.md','CHANGELOG.md') {
  if (!(Get-Content $name -Raw).Contains(([char]96 + $version + [char]96))) { throw "$name の版を確認してください。" }
}
foreach ($file in @(Get-ChildItem -File -Filter *.md; Get-ChildItem docs -Recurse -File -Filter *.md)) {
  foreach ($link in [regex]::Matches((Get-Content $file -Raw), '\]\(([^)\s]+)\)')) {
    $path = $link.Groups[1].Value.Split('#')[0]
    if (!$path -or $path -match '^https?://') { continue }
    if (!(Test-Path -LiteralPath (Join-Path $file.DirectoryName ([uri]::UnescapeDataString($path))))) {
      throw "$file からのリンク切れ $path"
    }
  }
}
foreach ($binary in Get-ChildItem src/*/bin/Release/*/win-x64/庶*.dll) {
  if ([Reflection.AssemblyName]::GetAssemblyName($binary.FullName).Version.ToString() -ne "$base.0") {
    throw "$binary の AssemblyVersion が一致しません。"
  }
}
foreach ($path in 'installer/庶務事務システムインストーラー.exe','packager/庶務事務パッケージツール.exe') {
  $info = (Get-Item (Join-Path $Publish $path)).VersionInfo
  if ($info.FileVersion -cne "$base.0" -or $info.ProductVersion -cne "$version+$commit") {
    throw "$path の版が一致しません。$($info.FileVersion) $($info.ProductVersion)"
  }
}
$log = Get-Content (Join-Path $DataRoot 'logs/ui.log') -Raw
$report = (Get-Content (Join-Path $DataRoot 'reports/installer-version.txt') -Raw).Trim()
if (!$log.Contains("APPLICATION_STARTED`tversion=$base.0") -or !$log.Contains("APPLICATION_BUILD`t$report") -or
    !$report.Contains("インストーラー $version　") -or !$report.Contains($commit) -or !$report.Contains('X64') -or
    ($env:GITHUB_RUN_NUMBER -and !$report.Contains("ビルド番号 $env:GITHUB_RUN_NUMBER　"))) {
  throw '起動ログと診断情報を確認してください。'
}
Write-Output "版と文書の照合に成功しました。$report"
