# ONPREMISE 初期導入 最終受入チェックリスト

基準日: 2026-08-26

この表は「４．OHRサービスをインストール手順」、秘密値契約、自動ロールバック、顧客向け画面を最初の要求へ対応付けます。`ローカル合格` は合成資材、コード、単体検証の証拠です。`実機待ち` は Windows Server 2022 と Windows Server 2025 の隔離 VM での正式受入が必要です。

| 要求 | 成果物 | ローカル証拠 | 状態 | 実機証拠 |
|---|---|---|---|---|
| 1. 出荷 ZIP 展開 | `InitialInstallationPackageAdapter`、`FileStepHandler.stripRootDirectory` | adapter と file handler test | ローカル合格 | 実機待ち |
| 2. `config.ini` 確認 | `LegacyPackageInspector`、`ConfigurationCheck` | 必須 19 キー、SHA-256、秘密値非出力 test | ローカル合格 | 実機待ち |
| 3. PowerShell 実行許可 | 子プロセス `ExecutionPolicy Bypass` | 三 asset parser test | ローカル合格 | 実機待ち |
| 4. suite install | `invoke-suite.ps1`、サービス成功 probe | Manifest step と parser test | ローカル合格 | 実機待ち |
| 5. 条件付き証明書 | `preProvisioned`、`packageFiles` parameter | validator と adapter test | ローカル合格 | 実機待ち |
| 6. suite start | start、running probe、stop compensation | Manifest 依存順 test | ローカル合格 | 実機待ち |
| 7. MinIO | offline `mc.exe`、policy と bucket 差分 state | parameter と asset test、公式構文確認 | ローカル合格 | 実機待ち |
| 8. Tenant SQL と顧客値 | 四 SQL 固定順、Npgsql transaction、parameter command | adapter test と合成 inspect | ローカル合格 | 実機待ち |
| 9. Windows 起動タスク | 既存 XML 保存、作成、復元、XML 比較 | asset parser test | ローカル合格 | 実機待ち |
| パラメーター化 | `initial-install-parameters.json` Schema と例 | validator test、example JSON | ローカル合格 | 制包レビュー待ち |
| Excel 非依存 | `import-initial` で手順 graph 生成 | 合成 import、verify、inspect | ローカル合格 | 実機待ち |
| 秘密値隔離 | 原 `config.ini` のみ秘密値を保持、実値をメモリ上のマスク対象へ登録 | Manifest、evidence、install asset 0 件、単独秘密値 redactor test | ローカル合格 | 実ツールログ走査待ち |
| Tenant DB 基線 | 六条件確認、実行 UUID 名、接続終了 | handler build と公式仕様対応 | ローカル合格 | DB restore 待ち |
| 自動ロールバック | 逆順補償と rollback probe | engine fault test、Manifest compensation | ローカル合格 | 各故障点待ち |
| HTTP 動作確認 | Manifest `HttpCheck` | 合成 inspect | ローカル合格 | 実 URL 待ち |
| 顧客可視進捗 | 七段階と実検証件数 | WPF build、UI Automation、progress と success screenshot | ローカル合格 | VM screenshot 待ち |
| 署名とハッシュ | CMS detached signature、全 file SHA-256 | 合成 `verify` 成功 | ローカル合格 | 正式証明書待ち |
| Windows CI | Release build、全 test、脆弱性、single-file、smoke | run `31011728296`、69 件成功 | CI 合格 | 正式署名待ち |

## 正式完成ゲート

現在の結論は `実機待ち` です。Windows Server 2022 と Windows Server 2025 の隔離 VM における全新規導入、実パッケージに基づく WPF screenshot、各故障点ロールバックが揃った後に、この表を先頭から全項目再確認します。全項目が合格した時点だけ正式完成へ変更します。
