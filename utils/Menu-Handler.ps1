function Get-CustomerEnvSelection {
  param([ref]$Customer,[ref]$EnvironmentCode)
  $customers = @(Get-ChildItem -LiteralPath $WorkRoot -Directory -ErrorAction SilentlyContinue)
  for ($i=0; $i -lt $customers.Count; $i++) { Write-Host "$($i+1). $($customers[$i].Name)" }
  $entry = Read-Host (T InputCustomerName)
  $index = 0
  if ([int]::TryParse($entry,[ref]$index) -and $index -gt 0 -and $index -le $customers.Count) {
    $entry = $customers[$index-1].Name
  }
  Assert-Code $entry
  $Customer.Value = $entry
  $EnvironmentCode.Value = Read-Host (T InputEnvName)
  Assert-Code $EnvironmentCode.Value
}

function Show-MainMenu {
  $customer = $CustomerName
  $environmentCode = $EnvName
  while ($true) {
    Write-Host "顧客 $customer   環境 $environmentCode"
    Write-Host (T ChooseCustomer)
    Write-Host '2. 入力ファイルと資材の場所を指定'
    Write-Host (T OperationPhaseA)
    Write-Host (T OperationPhaseB)
    Write-Host 'R. 検査再開   S. 前回の結果'
    Write-Host (T Exit)
    $choice = Read-Host '選択'
    switch ($choice) {
      '1' { Get-CustomerEnvSelection ([ref]$customer) ([ref]$environmentCode) }
      '2' {
        $script:ConfigPath = Read-Host '設定 JSON'
        $script:Archive = Read-Host 'OneHrStandalone.zip'
        $script:ProductRoot = Read-Host '補完用の製品ディレクトリ'
        $script:SqlRoot = Read-Host 'SQL ルート'
      }
      'Q' { Write-Host '導入未実行で終了します。'; return 0 }
      { $_ -in 'A','B','R','S' } {
        $mode = switch ($choice) { 'R' {'Resume'} 'S' {'Status'} default {$choice} }
        return Invoke-Request $mode $customer $environmentCode
      }
      default { Write-Host 'メニューの記号を入力してください。' }
    }
  }
}
