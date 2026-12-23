namespace ShomuJimuInstaller.Infrastructure.Adapters;

public static class InitialInstallationAssets
{
  public const string SuiteActionScript = """
      param(
        [Parameter(Mandatory=$true)][ValidateSet('install','start','stop','uninstall','verifyUninstall')][string]$Action,
        [Parameter(Mandatory=$true)][string]$InstallRoot,
        [Parameter(Mandatory=$true)][string]$StateRoot,
        [string]$ServiceNamesJson='[]'
      )
      $ErrorActionPreference = 'Stop'
      Set-StrictMode -Version Latest
      New-Item -ItemType Directory -Force -Path $StateRoot | Out-Null
      $statePath = Join-Path $StateRoot 'suite-machine-state.json'

      function Invoke-SuiteScript([string]$Name) {
        $script = Join-Path $InstallRoot "bin\standalone\$Name"
        if (-not (Test-Path -LiteralPath $script -PathType Leaf)) { throw "Suite スクリプトがありません: $Name" }
        $powerShell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $powerShell
        $start.WorkingDirectory = Split-Path -Parent $script
        $start.UseShellExecute = $false
        $start.RedirectStandardInput = $true
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $start.CreateNoWindow = $true
        foreach ($argument in @('-NoLogo','-NoProfile','-NonInteractive','-ExecutionPolicy','Bypass','-File',$script)) {
          [void]$start.ArgumentList.Add($argument)
        }
        $process = [Diagnostics.Process]::new()
        $process.StartInfo = $start
        if (-not $process.Start()) { throw "Suite スクリプトを起動できません: $Name" }
        $process.StandardInput.WriteLine('y')
        $process.StandardInput.WriteLine('')
        $process.StandardInput.Close()
        $stdout = $process.StandardOutput.ReadToEnd()
        $stderr = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "Suite スクリプトが失敗しました: $Name exit=$($process.ExitCode) $stderr" }
        Write-Output $stdout
      }

      function Read-RegistryValue([string]$Name) {
        $path = 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters'
        $item = Get-ItemProperty -LiteralPath $path -Name $Name -ErrorAction SilentlyContinue
        if ($null -eq $item) { return @{ exists=$false; value=$null } }
        return @{ exists=$true; value=$item.$Name }
      }

      function Read-DynamicPortRange {
        $numbers = (& netsh int ipv4 show dynamicport tcp | Select-String -Pattern '\d+' -AllMatches).Matches.Value
        if ($numbers.Count -lt 2) { throw '動的 TCP ポート範囲を取得できません。' }
        return @{ start=[int]$numbers[0]; count=[int]$numbers[1] }
      }

      function Assert-RestoredMachineState {
        if (-not (Test-Path -LiteralPath $statePath)) { throw 'Suite の復元情報がありません。' }
        $state = Get-Content -Raw -LiteralPath $statePath | ConvertFrom-Json
        foreach ($entry in @(@('MaxUserPort',$state.maxUserPort), @('TcpTimedWaitDelay',$state.tcpTimedWaitDelay))) {
          $actual = Read-RegistryValue $entry[0]
          if ([bool]$actual.exists -ne [bool]$entry[1].exists) { throw "レジストリの復元確認に失敗しました: $($entry[0])" }
          if ($actual.exists -and [int]$actual.value -ne [int]$entry[1].value) { throw "レジストリの復元値が異なります: $($entry[0])" }
        }
        $ports = Read-DynamicPortRange
        if ($ports.start -ne [int]$state.dynamicPortStart -or $ports.count -ne [int]$state.dynamicPortCount) {
          throw '動的 TCP ポート範囲の復元確認に失敗しました。'
        }
        foreach ($serviceName in @($ServiceNamesJson | ConvertFrom-Json)) {
          & sc.exe query $serviceName *> $null
          if ($LASTEXITCODE -eq 0) { throw "復元後もサービスが残っています: $serviceName" }
        }
      }

      if ($Action -eq 'verifyUninstall') { Assert-RestoredMachineState; exit 0 }

      if ($Action -eq 'install') {
        if (-not (Test-Path -LiteralPath $statePath)) {
          $ports = Read-DynamicPortRange
          $state = @{
            maxUserPort = Read-RegistryValue 'MaxUserPort'
            tcpTimedWaitDelay = Read-RegistryValue 'TcpTimedWaitDelay'
            dynamicPortStart = $ports.start
            dynamicPortCount = $ports.count
          }
          $state | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $statePath -Encoding UTF8
        }
        Invoke-SuiteScript 'suite.install.ps1'
        exit 0
      }

      if ($Action -eq 'start') { Invoke-SuiteScript 'suite.start.ps1'; exit 0 }
      if ($Action -eq 'stop') { Invoke-SuiteScript 'suite.stop.ps1'; exit 0 }

      Invoke-SuiteScript 'suite.uninstall.ps1'
      if (Test-Path -LiteralPath $statePath) {
        $state = Get-Content -Raw -LiteralPath $statePath | ConvertFrom-Json
        $registryPath = 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters'
        foreach ($entry in @(@('MaxUserPort',$state.maxUserPort), @('TcpTimedWaitDelay',$state.tcpTimedWaitDelay))) {
          if ($entry[1].exists) {
            New-ItemProperty -LiteralPath $registryPath -Name $entry[0] -Value ([int]$entry[1].value) -PropertyType DWord -Force | Out-Null
          } else {
            Remove-ItemProperty -LiteralPath $registryPath -Name $entry[0] -ErrorAction SilentlyContinue
          }
        }
        & netsh int ipv4 set dynamicport tcp start=$($state.dynamicPortStart) num=$($state.dynamicPortCount) | Out-Null
      }
      """;

  public const string ScheduledTaskScript = """
      param(
        [Parameter(Mandatory=$true)][ValidateSet('apply','verify','rollback','verifyRollback')][string]$Action,
        [Parameter(Mandatory=$true)][string]$InstallRoot,
        [Parameter(Mandatory=$true)][string]$TaskName,
        [Parameter(Mandatory=$true)][string]$StatePath
      )
      $ErrorActionPreference = 'Stop'
      Set-StrictMode -Version Latest
      $executor = Join-Path $InstallRoot 'bin\standalone\schedule\win-executor-at-start.bat'
      if (-not (Test-Path -LiteralPath $executor -PathType Leaf)) { throw '起動用プログラムがありません。' }

      function Test-Task { & schtasks.exe /query /tn $TaskName 2>$null | Out-Null; return $LASTEXITCODE -eq 0 }
      function Read-TaskXml {
        $content = & schtasks.exe /query /tn $TaskName /xml 2>$null
        if ($LASTEXITCODE -ne 0) { throw "タスク XML を読み取れません: $TaskName" }
        return ([xml]($content -join [Environment]::NewLine)).OuterXml
      }
      if ($Action -eq 'verify') {
        if (-not (Test-Task)) { throw "タスクがありません: $TaskName" }
        exit 0
      }

      if ($Action -eq 'verifyRollback') {
        if (-not (Test-Path -LiteralPath $StatePath)) { throw 'タスクの復元情報がありません。' }
        $state = Get-Content -Raw -LiteralPath $StatePath | ConvertFrom-Json
        if ([bool](Test-Task) -ne [bool]$state.existed) { throw 'タスクの復元確認に失敗しました。' }
        if ($state.existed) {
          $expected = ([xml](Get-Content -Raw -LiteralPath $state.xmlPath)).OuterXml
          if ((Read-TaskXml) -cne $expected) { throw 'タスク XML が保存内容と異なります。' }
        }
        exit 0
      }

      New-Item -ItemType Directory -Force -Path (Split-Path -Parent $StatePath) | Out-Null
      if ($Action -eq 'apply') {
        if (-not (Test-Path -LiteralPath $StatePath)) {
          $existing = Test-Task
          $xmlPath = "$StatePath.xml"
          if ($existing) { & schtasks.exe /query /tn $TaskName /xml | Set-Content -LiteralPath $xmlPath -Encoding Unicode }
          @{ existed=$existing; xmlPath=$xmlPath } | ConvertTo-Json | Set-Content -LiteralPath $StatePath -Encoding UTF8
        }
        & schtasks.exe /create /tn $TaskName /tr $executor /sc onstart /rl highest /ru system /f /np
        if ($LASTEXITCODE -ne 0) { throw "タスクを作成できません: $TaskName" }
        exit 0
      }

      if (-not (Test-Path -LiteralPath $StatePath)) { throw 'タスクの復元情報がありません。' }
      $state = Get-Content -Raw -LiteralPath $StatePath | ConvertFrom-Json
      if ($state.existed) {
        & schtasks.exe /create /tn $TaskName /xml $state.xmlPath /f
      } else {
        & schtasks.exe /delete /tn $TaskName /f 2>$null
        if ($LASTEXITCODE -notin 0,1) { throw "タスクを削除できません: $TaskName" }
      }
      """;

  public const string MinioProvisioningScript = """
      param(
        [Parameter(Mandatory=$true)][ValidateSet('apply','verify','rollback','verifyRollback')][string]$Action,
        [Parameter(Mandatory=$true)][string]$InstallRoot,
        [Parameter(Mandatory=$true)][string]$ClientPath,
        [Parameter(Mandatory=$true)][string]$User,
        [Parameter(Mandatory=$true)][string]$PoliciesJson,
        [Parameter(Mandatory=$true)][string]$BucketsJson,
        [Parameter(Mandatory=$true)][string]$StatePath
      )
      $ErrorActionPreference = 'Stop'
      Set-StrictMode -Version Latest
      if (-not (Test-Path -LiteralPath $ClientPath -PathType Leaf)) { throw 'MinIO クライアントがありません。' }
      $configPath = Join-Path $InstallRoot 'bin\kernel\config.ini'
      $config = @{}
      foreach ($line in Get-Content -LiteralPath $configPath) {
        if ($line -match '^\s*([^;#\[][A-Za-z0-9_]*)\s*=\s*(.*)$') { $config[$matches[1]] = $matches[2] }
      }
      foreach ($key in @('MINIO_HOST','MINIO_PORT','MINIO_ROOT_USER','MINIO_ROOT_PASSWORD')) {
        if (-not $config.ContainsKey($key)) { throw "MinIO 設定キーがありません: $key" }
      }
      $endpoint = "http://$($config.MINIO_HOST):$($config.MINIO_PORT)"
      $encodedUser = [Uri]::EscapeDataString($config.MINIO_ROOT_USER)
      $encodedPassword = [Uri]::EscapeDataString($config.MINIO_ROOT_PASSWORD)
      $env:MC_HOST_shomuinstall = "http://${encodedUser}:${encodedPassword}@$($config.MINIO_HOST):$($config.MINIO_PORT)"
      $policies = @($PoliciesJson | ConvertFrom-Json)
      $buckets = @($BucketsJson | ConvertFrom-Json)

      function Invoke-Mc([string[]]$Arguments, [switch]$AllowFailure) {
        $output = & $ClientPath @Arguments 2>&1
        if ($LASTEXITCODE -ne 0 -and -not $AllowFailure) { throw "MinIO クライアントが失敗しました。終了コード $LASTEXITCODE" }
        return @{ exitCode=$LASTEXITCODE; output=($output -join "`n") }
      }
      function Existing-Policies {
        $info = Invoke-Mc @('--json','admin','user','info','shomuinstall',$User)
        $json = $info.output | ConvertFrom-Json
        $values = @($json.policyName) + @($json.policyNames) + @($json.policies)
        return @($values | ForEach-Object { "$_" -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ } | Select-Object -Unique)
      }

      if ($Action -eq 'verify') {
        $current = Existing-Policies
        foreach ($policy in $policies) { if ($policy -notin $current) { throw "MinIO ポリシーがありません: $policy" } }
        foreach ($bucket in $buckets) { Invoke-Mc @('stat',"shomuinstall/$bucket") | Out-Null }
        exit 0
      }

      if ($Action -eq 'verifyRollback') {
        if (-not (Test-Path -LiteralPath $StatePath)) { throw 'MinIO の復元情報がありません。' }
        $state = Get-Content -Raw -LiteralPath $StatePath | ConvertFrom-Json
        $current = Existing-Policies
        foreach ($policy in @($state.policies)) { if ($policy -notin $current) { throw "MinIO の元のポリシーがありません: $policy" } }
        foreach ($policy in $policies) { if ($policy -notin @($state.policies) -and $policy -in $current) { throw "追加した MinIO ポリシーが残っています: $policy" } }
        foreach ($bucket in $buckets) {
          if ($bucket -notin @($state.buckets) -and (Invoke-Mc @('stat',"shomuinstall/$bucket") -AllowFailure).exitCode -eq 0) {
            throw "追加した MinIO バケットが残っています: $bucket"
          }
        }
        exit 0
      }

      New-Item -ItemType Directory -Force -Path (Split-Path -Parent $StatePath) | Out-Null
      if ($Action -eq 'apply') {
        if (-not (Test-Path -LiteralPath $StatePath)) {
          $beforePolicies = Existing-Policies
          $existingBuckets = @()
          foreach ($bucket in $buckets) {
            if ((Invoke-Mc @('stat',"shomuinstall/$bucket") -AllowFailure).exitCode -eq 0) { $existingBuckets += $bucket }
          }
          @{ policies=$beforePolicies; buckets=$existingBuckets } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $StatePath -Encoding UTF8
        }
        if ($policies.Count -gt 0) { Invoke-Mc (@('admin','policy','attach','shomuinstall') + $policies + @('--user',$User)) | Out-Null }
        foreach ($bucket in $buckets) { Invoke-Mc @('mb','--ignore-existing',"shomuinstall/$bucket") | Out-Null }
        exit 0
      }

      if (-not (Test-Path -LiteralPath $StatePath)) { throw 'MinIO の復元情報がありません。' }
      $state = Get-Content -Raw -LiteralPath $StatePath | ConvertFrom-Json
      $beforePolicies = @($state.policies)
      foreach ($policy in $policies) {
        if ($policy -notin $beforePolicies) { Invoke-Mc @('admin','policy','detach','shomuinstall',$policy,'--user',$User) -AllowFailure | Out-Null }
      }
      foreach ($policy in $beforePolicies) {
        if ($policy -notin (Existing-Policies)) { Invoke-Mc @('admin','policy','attach','shomuinstall',$policy,'--user',$User) | Out-Null }
      }
      foreach ($bucket in $buckets) {
        if ($bucket -notin @($state.buckets)) { Invoke-Mc @('rb','--force',"shomuinstall/$bucket") -AllowFailure | Out-Null }
      }
      """;
}
