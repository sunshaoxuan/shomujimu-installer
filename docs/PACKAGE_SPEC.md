# `.sjpkg` パッケージ仕様 （Manifest 1.0）

## コンテナー

`.sjpkg` は ZIP 形式です。ルート直下は `manifest.json`、`manifest.p7s`、`payload`、`evidence` に限定します。

以前の拡張子は受信対象外です。既存資材は `庶務事務パッケージツール.exe` で `.sjpkg` として再生成し、再署名します。

## Manifest の主要フィールド

[実行可能な Manifest](examples/manifest.json) と [payload](examples/sample/payload/demo.txt) は `build-sign` 用です。次のコマンドで正常系と復元系を試せます。

```powershell
dotnet test -c Release --no-build --filter "FullyQualifiedName~DocumentedPackageTests"
```

テストは一時 CA をメモリ内で生成して PackageBuilder.BuildAndSignAsync、PackageArchive.VerifyAsync、展開、実行を行います。作成ツールでは `build-sign --source docs/examples/sample --manifest docs/examples/manifest.json --output sample.sjpkg --certificate <検証用PFX> --password-env <変数名>`、続いて `verify --package sample.sjpkg --trust <公開CA.cer>` を使用します。`inspect` は署名を検証しません。`import-initial` 向けには steps を空にして[取込手順](OPERATIONS.md)に従います。

|区分|内容|
|---|---|
|必須|schemaVersion は文字列 1.0、packageKind は Initial / Patch / TrustUpdate、packageId・customerId・environmentId・productId は空でない UUID|
|必須の版と対象|productVersion と minimumInstallerVersion は SemVer、displayVersion は表示文字列、releaseSequence は yyyy.MM.dd.revision、target はオブジェクトで minimumWindowsBuild は既定・下限 20348、architecture は x64|
|条件付き|Patch は前の releaseSequence を sourceReleaseSequence に指定。TrustUpdate の自動反映は未接続|
|任意配列|requires、conflicts（UUID）、components（componentId・code・version）、files、steps は既定が空。作成時 files は実ファイルから再計算。未知の JSON プロパティは拒否|

## ファイル

各 file は `path`、`sha256`、`size` を持ちます。相対パス区切りは `/` を使用し、絶対パス、空セグメント、`.`、`..`、代替データストリームを拒否します。

## ステップ

各 step は UUID、type、name、dependsOn、timeoutSeconds、maxAttempts、arguments、probe、successProbe、rollback、rollbackProbe を持ちます。`probe` は変更前の冪等性確認です。変更を伴う type は四つの検査または補償項目を必須とし、実行エンジンが実際に評価します。

stepId、type、name は必須。dependsOn は既定空の先行 ID 列で循環不可、timeoutSeconds は 1～86400（既定 900）、maxAttempts は 1～5（既定 1）。arguments は文字列辞書、各 action は type と任意の arguments を持ちます。変更前後の確認、補償、復元確認の実行条件は[復元契約](ROLLBACK.md)を参照してください。

定義済み type は `ExtractArchive`、`ReplacePath`、`RunPowerShell`、`RunProcess`、`RunPostgreSql`、`RunOracleSql`、`ManageWindowsService`、`ManageScheduledTask`、`ConfigureFirewall`、`InstallCertificate`、`ConfigureMinio`、`HttpCheck`、`DatabaseObjectCheck`、`BusinessCheckpoint`、`ConfigurationCheck` です。HttpCheck、DatabaseObjectCheck、BusinessCheckpoint、ConfigurationCheck は読取専用です。BusinessCheckpoint は画面側の確認ハンドラーが未接続です。

## 署名

`manifest.p7s` は `manifest.json` の detached CMS 署名です。署名後の Manifest 変更は許可しません。署名者は 1 件、有効期間と専用 CA チェーンを検査します。失効検査は NoCheck です。ZIP は既定 10 万件、展開 128 GiB、圧縮比 2000 までです。

## バージョンチェーン

`requires` は packageId、minimumReleaseSequence、maximumReleaseSequence、minimumProductVersion、maximumProductVersion を任意指定します。版範囲は計画開始時の環境、ID は先行分を含む集合に対して判定します。PackagePlanner では conflicts も照合します。計画時に候補集合から最高 releaseSequence まで一意なチェーンを作れない場合、実行を拒否します。

## 旧資材の取込

`import-initial` は `--install-parameters <initial-install-parameters.json>` を必須とします。`OneHrStandalone.zip` 内の `config.ini`、install、start、stop、uninstall、upgrade、起動タスク、backend、web を検査します。`config.ini` は必須 19 キーと SHA-256 だけを Manifest へ投影し、パスワード、secret、token の値を evidence と Manifest から除外します。対象サーバーの必須キー確認時に秘密値をメモリ上のマスク対象へ登録し、以降の出力にキー名がなくても同一値を遮蔽します。データ連携 SQL は Sequence、Function、Table、Extension、FDW、Schema、ForeignTable、Function 再実行、View、Procedure、初期同期の順序でインベントリ化します。

`initial-install-parameters.json` の Schema は `docs/examples/initial-install-parameters.example.json` を基準とします。対象サーバーが参照する値はインストール先、証明書、MinIO、Tenant、リソース配分、起動タスク、HTTP 動作確認です。MinIO client は `clientSourcePath` で payload 内ファイルを指定します。`buckets` は手順書から一意に確定できないため、制包担当者が承認値を明示します。

初期導入アダプターは ONPREMISE サービス導入を次の依存順で生成します。

1. インストール先不在確認
2. 単一ルート ZIP の展開
3. `config.ini` 必須キー確認
4. suite install
5. 条件付き証明書配置
6. Tenant データベース基線作成
7. suite start
8. MinIO policy と bucket
9. Windows 起動タスク
10. 四つの Tenant SQL と顧客パラメーター
11. HTTP 動作確認

証明書が事前配置済み、MinIO または起動タスクが無効の場合は該当変更ステップを生成しません。依存関係は残るステップ同士で再接続します。

Tenant データベース基線は PostgreSQL テンプレートクローンを使用します。現接続ユーザーが所有者、接続許可あり、接続上限なし、template 指定なし、database ACL なし、database role setting なしの環境だけを許可します。条件外は変更前確認で停止します。クローン前に対象 DB 接続を終了し、失敗時はアプリケーションサービス停止後に基線から復元します。この制限は `CREATE DATABASE ... TEMPLATE` が database level ACL と設定を複製しないことへの安全条件です。

suite の補償は uninstall 後に対象サービス不在、`MaxUserPort`、`TcpTimedWaitDelay`、動的 TCP port range を検証します。起動タスクは既存 XML を保存し、復元後の XML を比較します。MinIO は既存 policy と bucket を実行専用 state に保存し、本実行で追加したものだけを補償します。

`import-patch` は SQL、`package.zip`、`web.zip` を検査します。SQL は ForeignTable、Function、Procedure、その他の順序で並べ、backend または web の片側のみのパッチを許可します。検査結果は秘密値を含まない `evidence/legacy-inspection.json` に保存します。
