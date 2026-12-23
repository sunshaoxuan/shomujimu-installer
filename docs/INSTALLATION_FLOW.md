# 実行経路

```mermaid
flowchart TD
  I[選択・起動時の受信検査] -->|不適合| Q[保留または隔離]
  I -->|適合| S[組合せ・権限・OS]
  S -->|月次| P[適用前に停止]
  S -->|単一 Initial| X[展開・SQLite 照合]
  X --> A[導入先確認・ZIP 展開・設定検査]
  A --> B[suite 導入・証明書・DB 基線]
  B --> C[サービス起動・MinIO・タスク]
  C --> D[Tenant SQL・HTTP]
  D -->|成功| E[状態更新・アーカイブ]
  A -->|失敗| R[完了分を逆順補償]
  B -->|失敗| R
  C -->|失敗| R
  D -->|失敗| R
  R -->|復元確認成功| F[原因除去・再検査]
  F --> I
  R -->|復元確認失敗| H[RecoveryRequired]
```

図の導入先確認から HTTP までは `import-initial` が生成する列です。`build-sign` は与えた列を使います。以下で App は MainWindow.xaml.cs、処理名は[構成](ARCHITECTURE.md)の対応層を指します。

|条件・入力|実行箇所|成功時の出力|失敗条件と対応|
|---|---|---|---|
|起動・選択、incoming と CA|App.ScanPackagesAsync → PackageInboxService.ScanAsync|検証済み一覧|CA なしは保留、署名・内容不整合は隔離。再発行|
|開始操作、選択一覧|UpdatePackageSelection / RunCustomerFlowAsync|管理者、64 bit、Build 20348 以上で分岐|混在や権限不足は開始不可。OS 条件を再確認|
|Patch、導入版と候補|Core の PackagePlanner.CreatePlan は単独の計算経路|一意の前進列。UI は EXECUTION_HANDOFF_UNAVAILABLE|欠落・競合は候補再確認。画面から更新不可|
|Initial 1 件|App.ExecuteInitialInstallationAsync → PackageArchive.ExtractVerifiedAsync|実行別作業領域、未導入基線|復旧待ち・導入済みは停止。状態確認|
|未使用パス、出荷 ZIP|InitialInstallationPackageAdapter.BuildSteps 01～03、FileStepHandler、CheckStepHandler|単一ルート展開、設定ハッシュ・キー一致|残存パス・設定違いで停止。残留物と退避を確認|
|suite と条件付き証明書|04～05、ProcessStepHandler、FileStepHandler|サービス登録、指定時ファイル配置|登録・ハッシュ確認失敗時に逆順補償|
|Tenant、起動用資材|06～09、PostgreSqlStepHandler、InitialInstallationAssets|クローン、起動、任意の MinIO・タスク設定|接続やプローブ失敗で完了分を復元|
|SQL と検査 URL|10～11、MutateAsync、CheckStepHandler.ExecuteAsync|設定照合と期待 HTTP ステータス|SQL 例外は取引取消、後続失敗は基線復元|
|全ステップ成功|UpsertEnvironmentAsync、Archive、ShowResult|導入版・ID 保存と受信物移動|保存・移動途中の例外は実状態を照合して停止|
|ステップ失敗|ExecutionEngine.RollbackAsync|RolledBack または RecoveryRequired|[復元手順](ROLLBACK.md)に従い再実行を判断|

障害後は自動再開しません。手動確認を終えた未導入環境だけで入力を再検査し、新しい実行 UUID で先頭から開始します。
