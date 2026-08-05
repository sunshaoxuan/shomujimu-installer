# テスト結果

## 2026-08-04 文書基線

1. 要求キーワード確認: 成功
2. 追跡対象の Excel、秘密鍵、PFX、DB バックアップ検査: 0 件
3. Git 履歴を保持した通常削除として旧試作を置換: 成功

コードテストは後続の実装コミットで追記します。

## 2026-08-04 Core

コマンド: `dotnet test tests/ShomuJimuInstaller.Core.Tests -c Release --no-restore`

結果: 19 件成功、0 件失敗

対象: SemVer、CalVer、Manifest、ZIP 相対パス、ステップ DAG、ロールバック必須、パッチチェーン、逆順補償、RecoveryRequired

## 2026-08-04 Infrastructure と ShomuJimuPack

コマンド: `dotnet test ShomuJimuInstaller.slnx -c Release --no-restore`

結果: Core 19 件成功、Infrastructure 12 件成功、合計 31 件成功

追加確認:

1. `ShomuJimuPack help` 起動成功
2. CMS 署名、未知署名者、改ざん payload のテスト成功
3. SQLite 状態、JSONL 秘密値マスク、ファイル復元、旧環境発見のテスト成功
4. 全プロジェクトの直接および推移的 NuGet 脆弱性 0 件
5. `SQLitePCLRaw 2.1.11` の高危険度通知を検出し、修正版 `2.1.12` に固定

## 2026-08-04 実行プローブ、旧資材適配、移行基線

コマンド: `dotnet build ShomuJimuInstaller.slnx -c Release --no-restore`

結果: 0 警告、0 エラー

コマンド: `dotnet test ShomuJimuInstaller.slnx -c Release --no-build --no-restore`

結果: Core 24 件成功、Infrastructure 16 件成功、合計 40 件成功

対象:

1. 冪等性プローブによる変更省略
2. 成功プローブと逆順ロールバック後の復元プローブ
3. 初期導入アーカイブ必須スクリプトとデータ連携段階順
4. ForeignTable、Function、Procedure、その他のパッチ SQL 順序
5. backend 単側と web 単側パッチ
6. 管理者確認済み移行基線と平文設定値の非保存

## 2026-08-04 WPF UI

実行環境: Windows 11 Pro 10.0.26200、x64、実 DPI 100 パーセント

結果:

1. Release build は 0 警告、0 エラー
2. 全 40 テスト成功
3. 管理者 manifest で実画面起動成功
4. 八画面の Windows UI Automation 名と画面遷移を確認
5. 上下矢印によるキーボードページ遷移を確認
6. 事前検証ボタンの操作と結果表示を確認
7. `ui.log` に起動、画面準備、ページ遷移、正常終了を記録
8. 修正後の起動時刻以降に Application Error または .NET Runtime エラーなし
9. self-contained single-file 発行成功、サイズ 66,157,913 bytes、SHA-256 `EA7D69B3C4F89B05B7980F1817A5CFCD842A82A8E9484617292E7C71599E710C`

この時点のスクリーンショットは旧名称を含むため、正式名称移行時にリポジトリから削除しました。

未完了の実機検証:

1. Windows Server 2022 Desktop Experience VM
2. 150 パーセントと 200 パーセントの実 DPI
3. Authenticode 正式署名後の単一ファイル起動
4. 実顧客を含まない合成パッケージを使った全工程

現在端末のアプリケーション制御は未署名の発行用単一ファイルを拒否しました。複数ファイルの Release build は正常起動しています。正式署名後に発行用 smoke test を再実行します。

## 2026-08-04 CI と発行プレビュー

1. `windows-2022` workflow を追加
2. locked restore、Release build、40 テスト、脆弱性検査、ShomuJimuPack help を workflow に固定
3. `庶務事務システムインストーラー.exe` と `庶務事務パッケージツール.exe` の single-file publish をローカルで確認
4. 発行プレビューの出力は二つとも EXE 一ファイルだけであることを確認
5. `庶務事務パッケージツール.exe help` の発行物起動成功
6. GitHub 上の workflow 実行結果は push 後に追記

既存 UI 実装の CI 実行 `30891508837` は成功しました。locked restore、Release build、40 テスト、脆弱性検査、二つの single-file publish、起動 smoke test、Artifact upload が成功しています。

## 2026-08-04 顧客向け三段階 UI とパッケージ受入

1. locked restore: 成功
2. Core Release test: 30 件成功、0 件失敗
3. Infrastructure Debug test: 22 件成功、0 件失敗
4. WPF Release build: 0 警告、0 エラー
5. WPF Release 起動 smoke test: 成功、`APPLICATION_STARTED`、`WINDOW_READY dpi=1.00`、`APPLICATION_EXITED code=0` を確認
6. UI Automation: ファイル選択ボタン、OpenFileDialog、Tab、Enter、七段階一覧、自動テスト表示、ログ展開、完了ボタン、診断保存入口を確認
7. UI fixture: 進捗、成功、復元の結果を確認
8. 当時のスクリーンショットは正式名称移行時にリポジトリから削除
9. Release review guard: `--ui-review=success --ui-smoke` を指定しても結果 fixture を表示せず、起動、画面準備、正常終了だけを記録

ローカルの Infrastructure Release testhost は再生成後も Windows アプリケーション制御により `0x800711C7` で拒否されました。同一ソースの Debug 22 件は成功しています。

`windows-2022` CI 実行 `30910515194` は成功しました。Release で Core 30 件、Infrastructure 22 件、合計 52 件が成功し、0 件失敗でした。locked restore、Release build、NuGet 脆弱性検査、ShomuJimuPack command surface、二つの self-contained single-file publish、ファイル構成とハッシュ、インストーラーと ShomuJimuPack の smoke test、テスト結果と未署名検証 Artifact の upload も成功しました。

この UI 増分では実パッケージによるファイル、DB、サービス変更を実行していません。Release build の UI review 分岐は無効です。実行エンジン接続と隔離 VM の全工程は正式完成前の未完了項目です。

## 2026-08-04 正式表示名称

1. 共通定義: `ProductIdentity.DisplayName` を「庶務事務システムインストーラー」として追加
2. Core Release test: 31 件成功、0 件失敗
3. Infrastructure Release test: 23 件成功、0 件失敗
4. Solution Release build: 0 警告、0 エラー
5. NuGet 脆弱性検査: 直接および推移的依存に既知脆弱性なし
6. 命名走査: README、要求、運用、アーキテクチャ、変更履歴、WPF、診断レポートから旧表示名称を除去
7. 実画面: Release WPF のタイトル、Automation 名、ヘッダー、フッターに「庶務事務システムインストーラー」を確認
8. 配布契約: `庶務事務システムインストーラー.exe`、`.sjpkg`、`庶務事務パッケージツール.exe` へ統一
9. UI ログ: `APPLICATION_STARTED`、`WINDOW_READY dpi=1.00`、`APPLICATION_EXITED code=0` を確認
10. 内部移行: solution、六つの project、namespace、CI、lock file を `ShomuJimuInstaller` と `ShomuJimuPack` へ移行
11. 発行物: `庶務事務システムインストーラー.exe` 66,184,297 bytes、SHA-256 `7CE5DF31CBA75F5BBA17304B91D09C34297FA59B87FAEC6E0DF55F5E18876DB6`、`庶務事務パッケージツール.exe` 76,449,139 bytes、SHA-256 `9D1C1397E4ED0BE2D8C13EF97D04E4D4C2E615AB5E72FA3E5B50CFD2A09D5067`
12. パッケージ契約: `.sjpkg` のみを受信し、制包ツールの全コマンド表示も `.sjpkg` に統一
13. UI Automation tree: 旧略称 0 件
14. スクリーンショット:
    1. `docs/evidence/screenshots/customer-wizard-selection-shomujimu-100.png`
    2. `docs/evidence/screenshots/customer-wizard-progress-shomujimu-100.png`
    3. `docs/evidence/screenshots/customer-wizard-success-shomujimu-100.png`
    4. `docs/evidence/screenshots/customer-wizard-recovered-shomujimu-100.png`
15. 以前のパッケージ拡張子を受信対象外とする回帰テスト: 成功
16. `windows-2022` CI 実行 `30917992412`: commit `73544f4` に対する restore、build、54 tests、脆弱性検査、二つの single-file publish、二つの smoke test、Artifact upload がすべて成功

## 2026-08-05 ONPREMISE 初期導入増分

Release build:

1. Solution build 成功
2. 警告 0、エラー 0
3. 固定 SDK 10.0.302、locked package を使用

ローカル test:

1. Core Release 35 件成功、0 件失敗
2. ONPREMISE、構成確認、PostgreSQL 基線の focused test 10 件成功、0 件失敗
3. Infrastructure の SQLite 2 件は `SQLitePCLRaw.batteries_v2.dll` が Windows アプリケーション制御 `0x800711C7` で拒否され失敗
4. PowerShell asset parser と初期導入 adapter の focused test 5 件成功、0 件失敗
5. suite、起動タスク、MinIO の三つの生成 PowerShell asset は Windows PowerShell parser で構文エラー 0 件
6. 現在端末で拒否される SQLite 2 件を除外した全 test は Core 35 件、Infrastructure 32 件、合計 67 件成功
7. NuGet の直接および推移的依存に現在の公式 source で既知脆弱性 0 件

合成制包:

1. `import-initial` 成功
2. CMS detached signature と全 payload hash の `verify` 成功
3. `inspect` は package kind `initial`、10 steps、12 files、release `2026.08.05.0`
4. 手順はインストール先、展開、設定、suite install、DB 基線、suite start、MinIO、起動タスク、Tenant、HTTP の順
5. 証明書は `preProvisioned` のため配置ステップなし
6. 合成秘密値は Manifest、evidence、`payload/install` で 0 件
7. 合成秘密値は入れ子出荷アーカイブの `config.ini` だけで 1 ファイル

未完了:

1. 実初期導入パッケージの実行結果に基づく WPF 進捗、テスト件数、結果 screenshot
2. Windows Server 2022 隔離 VM の suite、PostgreSQL、MinIO、起動タスク、HTTP
3. 各故障点の実環境自動ロールバック

WPF Debug UI fixture:

1. 100 パーセント DPI、1266 x 793 の実ウィンドウを確認
2. 進捗画面に七段階、動作確認の自動テスト表示、バックアップ実行中、36 パーセントを確認
3. 成功画面に正式名称、製品版、リリース版、`3 / 3 成功`、環境正常を確認
4. Windows UI Automation tree で結果タイトル、テスト件数、環境状態、主要ボタンを確認
5. UI log で二回の `APPLICATION_STARTED`、`WINDOW_READY dpi=1.00`、`APPLICATION_EXITED code=0` を確認
6. 同一時刻の Application Error、.NET Runtime、Windows Error Reporting 関連イベント 0 件
7. screenshot は `onpremise-initial-progress-100.jpg` と `onpremise-initial-success-100.jpg`

画面は Debug fixture であり、実サーバー処理の成功証拠には使用しません。WPF 変更の表示、Automation、ログ、異常終了の有無を確認する証拠です。

`windows-2022` CI:

1. GitHub Actions run `31011728296`、commit `4adb910`、結論 success
2. locked SDK setup と locked restore 成功
3. Release build は警告 0、エラー 0
4. Core 35 件、Infrastructure 34 件、合計 69 件成功、失敗 0、skip 0
5. 6 project の直接および推移的 NuGet 依存に既知脆弱性 0 件
6. 制包ツール command surface 成功
7. 二つの self-contained single-file publish と file layout、SHA-256 作成成功
8. インストーラーと制包ツールの smoke test 成功
9. test results と unsigned verification artifacts の upload 成功
