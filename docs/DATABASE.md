# DB の境界

|対象|接続と初期化|保存・復旧|
|---|---|---|
|SQLite|InstallerStateStore.InitializeAsync が `state/installer.db` のテーブルを IF NOT EXISTS で作成|customers、products、environments、installed_packages、executions、execution_events、backups、migration_baselines。環境と実行単位で照合し、異常時は書込みを止めて付随ファイルも保全|
|PostgreSQL|PostgreSqlStepHandler が config.ini から Npgsql 接続。管理用 postgres と既存 Tenant を使用。プール無効、接続 15 秒、コマンド 900 秒|新規サーバーの構築、OHR 全体の初期化、無条件の再適用は対象外|
|Oracle|RunOracleSql は外部プロセス用の型。補償型を検査|専用接続と実 DB 受入は未確認|

## Tenant の境界

1. 保守時間帯と独立した復元可能なバックアップを確保します。`backupDatabase` は所有者、接続許可、無制限の接続数、非テンプレート、DB ACL とロール個別設定なしを確認します。接続を終了し `sj_install_<実行UUIDのN形式>` へテンプレート複製します。同名基線が存在すれば再利用します。
2. `applyTenant` は i18n_svc_message.sql → i18n_web_message.sql → url_info.sql → ohr_help.sql の順に実行し、tenant と async_task_resource_distribution をパラメーターで更新します。ここまでが一つのトランザクションです。例外時に取り消します。`tenantConfigured` で値を照合します。スクリプト単体の冪等性は保証されません。
3. DB 作成・削除は上記取引の外です。後続障害では SQL の補償を noop とし、サービス停止後に接続終了、Tenant 削除、基線から再作成、基線削除を行います。途中失敗や基線不明時は再実行せず DBA に引き継ぎます。成功導入後の残存基線の確認と保管期限は別途管理します。

実 DB の権限・接続競合・データ一致・復旧時間は隔離 VM の受入対象です。
