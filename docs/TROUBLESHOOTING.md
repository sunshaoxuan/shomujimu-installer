# 症状からの切り分け

[保存場所](CONFIGURATION.md)を確認し `logs/ui.log` の APPLICATION_BUILD、WINDOW_READY、直近の PACKAGE 系コードを時刻順に読みます。開始後は `logs/execution-<実行ID>.jsonl` と SQLite の executions、execution_events を照合します。整形されたイベントは複数行になり得ます。

|症状・コード|切り分けと次の操作|
|---|---|
|開始できない|管理者権限、拡張子、受信箱、初期導入と更新の混在を確認。起動かファイル選択で再走査|
|TRUST_STORE_EMPTY|有効な CA、EXE 横の配置、時計を確認。保留のため隔離表示だけで移動済みと判断しない|
|LISTED_FILE_MISSING / FILE_HASH_MISMATCH|quarantine の記録と発行元のハッシュを照合。検証失敗品は戻さず再発行|
|EXECUTION_HANDOFF_UNAVAILABLE|更新経路の未接続。繰返し実行せず対象外として記録|
|INITIAL_EXECUTION_PREPARE_FAILED|状態保存・移動段階も確認。導入済み判定や途中変更があれば作業停止|
|ROLLBACK_FAILED / RecoveryRequired|利用を止めて[復旧手順](ROLLBACK.md)へ。DB や退避物を削除しない|
|起動不能・ログなし|Windows イベント、署名、作業先権限、アプリ制御を確認。制御を無効化しない|
|NU1902 / NU1903|依存と実ランタイムを確認。修正版で lock を更新し監査を再実行|
