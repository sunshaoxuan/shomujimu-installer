# 設定一覧

[初期導入 JSON](examples/initial-install-parameters.example.json) は作成時に InitialInstallationParameters.Parse と InitialInstallationParameterValidator.Validate で読み、検証後に署名対象に含めます。未知項目は拒否します。以下の JSON はすべて秘密値禁止です。URL、ホスト、パスは環境情報として扱います。「必須」は明示が必要、「実質必須」は省略時の既定値が検査に失敗する項目です。名前は英数字開始、以後は英数字・点・下線・ハイフン、全長 1～63 です。

|項目・用途|型、要否、既定|例・制限と使用時点|
|---|---|---|
|schemaVersion 形式|string 必須|1.0 固定、取込|
|installRoot 展開先|string 必須|D:/Lab/App、ルート以外の絶対パス、実行前に不在|
|certificate 証明書設定|object 任意、下記既定|suite 導入後|
|certificate.mode 配置方式|enum 任意 preProvisioned|packageFiles は同梱配置、既定は事前配置扱い|
|certificate.destinationRelativePath 配置先|string 任意 WebServer/nginx/ohr-cicd/conf_prod|例 certs、安全な相対パス|
|certificate.files 配置対象|配列 任意 空|packageFiles 時は 1 件以上|
|files[].sourcePath / fileName 元と先|string 各必須|例 certs/lab.cer / lab.cer、安全な相対パスと単一名|
|minio ストレージ|object 必須|起動後の設定|
|minio.enabled 実行可否|bool 任意 true|false で処理省略|
|minio.clientSourcePath 同梱元|string 必須|tools/mc.exe、有効時に相対パス・実在確認|
|minio.user 対象|string 任意 public|例 lab、名前規則|
|minio.policies 権限|string[] 任意、例 JSON の 6 件|有効時 1 件以上、例 readonly、名前規則。付与権限を審査|
|minio.buckets 作成先|string[] 任意 空|例 lab-data、名前規則。運用上は承認済みの一覧を明記|
|tenant 顧客設定|object 必須|SQL 適用時|
|tenant.publicUrl 公開先|string 必須|https://app.example.invalid、HTTP(S) 絶対 URL|
|tenant.employeeNumberLength 職員番号長|int 実質必須 0|例 8、1～64|
|tenant.enableLecture 講義|bool 任意 true|例 false|
|tenant.resourceDistribution 資源割当|object 必須|以下 3 項目|
|hostAddress ホスト|string 必須|例 LAB01、空白不可|
|cpuCores コア数|int 実質必須 0|例 4、1～4096|
|ramMegabytes メモリ|int 実質必須 0|例 8192、128～16777216|
|startupTask 起動設定|object 任意、下記既定|サービス起動後|
|startupTask.enabled 登録|bool 任意 true|例 false で省略|
|startupTask.taskName 名称|string 任意 OhrStandaloneAutoStart|例 LabStart、有効時は名前規則|
|healthCheck 最終確認|object 必須|SQL 後|
|healthCheck.url 接続先|string 必須|https://app.example.invalid/login、HTTP(S) 絶対 URL|
|healthCheck.expectedStatus 期待値|int 任意 200|例 204、100～599|

## 実行環境

`SHOMU_JIMU_INSTALLER_DATA_ROOT` は起動時の任意のパス文字列です。例 D:/Lab/Run01。未指定なら受信・状態・実行ログは EXE 側、UI ログと版レポートは ProgramData 内の正式製品名配下です。`trust/roots` は常にアプリ基準です。`SHOMU_JIMU_INSTALLER_UI_REVIEW` は Debug 専用の任意文字列で既定は未設定、例 progress。両方とも秘密値禁止です。`--password-env` に渡す環境変数名は任意、値は作成時のみの秘密です。

## config.ini

`bin/kernel/config.ini` は旧出荷 ZIP 取込時と展開後に確認します。以下は全て必須の文字列キー、既定値なしです。必須キーの存在確認と値の妥当性確認は区別します。秘密は出荷物のみで管理します。

|キー|用途・架空例と制約|区分|
|---|---|---|
|MINIO_HOST / MINIO_PORT / MINIO_CONSOLE_PORT|MinIO 接続、lab01 / 9000 / 9001。到達可能なホストとポート|環境|
|MINIO_ROOT_USER / MINIO_ROOT_PASSWORD|MinIO 認証、承認済みアカウントと秘密値|機密|
|MINIO_STORAGE|保存先 D:/Lab/Storage、権限確認|環境|
|REDIS_HOST / REDIS_PORT / REDIS_PASSWORD|Redis 接続、lab01 / 6379 / 秘密値|環境、末尾は機密|
|POSTGRESQL_HOST / POSTGRESQL_PORT|DB 接続、lab01 / 5432、ポートは整数変換|環境|
|POSTGRESQL_USER / POSTGRESQL_PASS|DB 所有者と秘密値、基線操作権限を確認|機密|
|POSTGRESQL_DATABASE_TENANT / POSTGRESQL_DATABASE_OHR|DB 名 lab_tenant / lab_ohr、既存名と照合|環境|
|OHR_DATA_DIR / OHR_HOST_ADDRESS / OHR_SERVICE_PORT|データとサービス先 D:/Lab/Data / lab01 / 8080|環境|
|PRO_FILE|出荷設定の識別値、例 lab、出荷仕様と照合|環境|
