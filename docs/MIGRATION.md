# 移行と実装差分

`20c2c92` の Install-OHR.ps1、utils、旧要求書と、そこから 15 コミット進んだ `a0c1543` を比較しました。WPF 系列を main の基準とし、旧手順の実行に戻す操作は行いません。

|旧版・要求|現状|残作業|
|---|---|---|
|Common-Functions のディレクトリとログ|実装済み・合成検証済み。Workspace、UI ログ、SQLite|旧ログを新規 DB に直接流用しない|
|Menu-Handler の言語切替と手入力|日中英メニューを廃止、日本語 WPF。顧客・環境は UUID|旧名称と新 ID の対応を管理者が承認|
|Phase A の SQL 生成・設定置換・梱包|旧関数は TODO。作成ツール、署名、設定投影は部分実装|汎用 SQL 生成と旧パラメータ補完は未実装|
|Phase B の DB、SQL、suite、タスク|旧関数は完了ログだけ。新規の手順生成は試験済み、実サービス操作は実装済み・未検証|両サーバー OS で復旧を含む受入|
|パッチとバックアップ|片側 ZIP、SQL 検査、経路計算は部分実装|WPF 適用、複数月、OHR DB 保全は未完|
|業務設定、連携全工程、再起動後の途中再開、失効確認|未実装または検査のみ|要件ごとにテストと設計が必要|
|旧記録と環境|移行対象。LegacyEnvironmentScanner.ScanAsync と InstallerStateStore.AcceptMigrationBaselineAsync を合成試験|画面からの移行承認経路と実データ検証は未完|

移行準備では旧パス、サービス、版、`upgrade_record.json`、`backup_log.json` を読み取り専用で保全します。確認値と推定値を区別し、管理者確認後に ID と基線を対応付けます。旧パッケージの拡張子変更だけでの再利用は禁止です。旧 Excel・抽出物の扱いは[安全管理](../SECURITY.md)に従います。
