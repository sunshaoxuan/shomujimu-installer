# 入力と検査範囲

[lab.json](examples/lab.json) は架空値です。環境ごとにリポジトリ外でコピーを作り、メニュー 2 または CLI から指定します。設定ファイル自体は上書きしません。

|引数|入力|
|---|---|
|CustomerName、EnvName|英数字で始まる 40 文字以内の英数字・下線・ハイフン。Windows 予約名を避ける|
|ConfigPath|UTF-8 JSON。下記全項目を指定|
|Archive|OneHrStandalone.zip。ルート直下の OneHrStandalone に bin/kernel、bin/standalone、software が必要|
|ProductRoot|内包の package.zip、web.zip がない場合の補完元ディレクトリ。内包版を優先|
|SqlRoot|1.tenant と 2.ohr を置く親。ファイル名と順序は[照合表](REQUIREMENTS.md)参照|
|WorkRoot|既定はスクリプト横の work。専用のローカル作業先を指定|

|JSON 項目|型・制約・用途|
|---|---|
|installRoot|ドライブ付きの専用パス。既存導入先の読取確認|
|publicUrl、healthUrl|HTTP(S) の絶対 URL 文字列。認証情報、クエリは不可。前者は SQL 予覧、後者は将来の検査先|
|employeeNumberLength、enableLecture|1～64 の整数と真偽値。Tenant 設定|
|cpuCores、ramMegabytes|1～4096、128～16777216 の整数。ホスト別資源|
|buckets|文字列配列。小文字英数字・点・ハイフン、3～63 文字。空は要確認|
|startupTask|真偽値。false で起動タスクの計画を省略|
|ini|下記 15 項目。未知のキー、認証秘密の追加は禁止|

- MINIO_HOST、REDIS_HOST、POSTGRESQL_HOST、OHR_HOST_ADDRESS はホスト名、POSTGRESQL_USER は接続ユーザー、PRO_FILE は製品プロファイル。英数字・下線で開始し点・ハイフンも可、最長 63 文字です。
- MINIO_PORT、MINIO_CONSOLE_PORT、REDIS_PORT、POSTGRESQL_PORT、OHR_SERVICE_PORT は 1～65535 の整数です。
- MINIO_STORAGE、OHR_DATA_DIR は専用パスです。POSTGRESQL_DATABASE_TENANT、POSTGRESQL_DATABASE_OHR は別の DB 名で、小文字または下線で始まる小文字英数字と下線に限定します。
- MINIO_ROOT_USER、MINIO_ROOT_PASSWORD、REDIS_PASSWORD、POSTGRESQL_PASS は出荷設定内のキーだけ確認し、予覧は未設定です。

ZIP パスの逸脱と重複を拒否し、内包された補完 ZIP は 2 GiB までとします。SQL 本文の意味、出荷署名、DB 接続、実サーバー構成、異なる資材同士の動作互換性は未検証です。
