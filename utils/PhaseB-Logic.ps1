function Invoke-PhaseB($ProfileData) {
  $obs = Get-ServerObservations $ProfileData
  $Session.Observations = $obs
  Write-Log "B / 検査端末のみ   OS Build $($obs.build)   空き $($obs.freeGiB) GiB   管理者 $($obs.admin)"
  if (!$obs.windows -or !$obs.x64 -or !$obs.admin -or !$obs.freeGiB) { Add-Issue 'OS・権限・導入ドライブの確認が必要です。' }
  if ($obs.destinationExists -or $obs.existingServiceCount -or $obs.occupiedPorts.Count) { Add-Issue '既存の導入先、サービスまたは使用中ポートを確認してください。' }
  if (!$obs.psqlAvailable) { Add-Issue '検査端末の PATH に psql.exe がありません。' }
  $steps = @(
    New-PlanStep '事前確認' 'OS・容量・接続・権限・pg_hba.conf' '接続先と対象 DB が承認内容に一致' '変更前に停止'
    New-PlanStep 'DB 初期化' 'Tenant と OHR を個別作成' '所有者・文字コード・接続を確認' '既存 DB を削除せず保全'
    New-PlanStep '展開・設定' 'OneHrStandalone と config.ini' '構成と必須キーを照合' '今回の展開先を隔離' @('OneHrStandalone.zip')
    New-PlanStep 'サービス登録' 'suite.install.ps1' '全サービス、TCP 範囲、レジストリを照合' '登録前の状態と比較し復元'
    New-PlanStep '証明書' '事前配置または承認済み証明書の配置' '証明書名と有効期限を照合' '元の証明書を復元'
    New-PlanStep 'サービス起動' 'suite.start.ps1' '全サービスが稼働し基礎表が存在' 'suite.stop.ps1 と停止確認'
    New-PlanStep 'MinIO' '権限と bucket の設定' '承認済み一覧と比較' '差分だけを復元'
    foreach ($file in $TenantFiles) {
      New-PlanStep "Tenant / $file" "1.tenant/$file" '終了値、対象表の件数とキーを確認' '取引取消と基線照合' @("1.tenant/$file")
    }
    New-PlanStep 'Tenant 個別設定' '公開 URL・職員番号・講義・資源' 'public 行とホストの値を再取得' '取引取消と基線照合'
    if ($ProfileData.startupTask) {
      New-PlanStep '起動タスク' 'win-create-task-job.bat' 'OhrStandaloneAutoStart の SYSTEM・起動時・実行先を照合' '元 XML を復元'
    }
    foreach ($file in $OhrFiles) {
      New-PlanStep "OHR / $file" "2.ohr/$file" '終了値、対象表の件数とキーを確認' '取引取消と基線照合' @("2.ohr/$file")
    }
    New-PlanStep '再起動' 'suite.stop.ps1 → suite.start.ps1' '停止後に全サービスの再稼働を確認' '停止してログと状態を保全'
    New-PlanStep '動作確認' 'HTTP とログイン確認' '期待応答・認証・業務画面を確認' '利用を止めて調査'
  )
  $Session.Steps = $steps
  Write-Host '  番号   判定       導入予定の処理' -ForegroundColor Cyan
  $index = 0
  foreach ($step in $steps) {
    $index++
    Write-Host ('  {0:00}     {1}     {2}' -f $index,$step.status,$step.name)
  }
  Write-Log "計画 $index 件 / 実行 0 件 / 事後条件の実測 0 件"
}
