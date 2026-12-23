# 庶務事務システムインストーラー

庶務事務のサーバー導入手順を署名済みパッケージにまとめ、現場での手入力を減らし、結果と復旧経路を追跡するための Windows 向けツールです。

**開発版 `1.0.0-alpha.1` ・正式版なし**。開発基準は `main`。旧 PowerShell 試作と WPF の差は[移行表](docs/MIGRATION.md)を参照してください。顧客配布は[正式受入](docs/RELEASE.md)まで保留です。

設計対象は Windows Server 2022 / 2025 Desktop Experience x64、実行は管理者権限が必要です。両 OS の実機相当試験は未完了です。C# 14、.NET 10、WPF、SQLite、Npgsql、Windows PowerShell を使用します。

## どこまで動くか

|機能|確認範囲と制約|
|---|---|
|初期導入|単一 Initial の合成ファイル配置を WPF で実行。ONPREMISE 全工程は VM 待ち|
|月次パッチ|取込検査・経路計算を試験済み。画面からの適用は変更前に停止|
|パッケージ検証|ZIP パス、サイズ、SHA-256、欠落・改変拒否を合成試験|
|電子署名|detached CMS と専用 CA を試験。失効確認なし|
|環境事前確認|管理者、64 bit、OS ビルド下限。空き容量・ポート等は運用確認|
|DB 初期化|既存 Tenant DB 必須。空サーバーからの DB 一式作成は未実装|
|SQL 実行|Tenant 4 本と設定更新を実装。実 DB 未検証|
|Windows サービス制御|suite スクリプト生成・構文確認済み。実サービス未検証|
|バックアップ|ファイル退避を試験。PostgreSQL クローンは実機待ち|
|ロールバック|逆順補償、成功確認失敗時のファイル復元を試験。全資源は未検証|
|動作確認|プローブと件数表示を試験。実ログイン先 HTTP は未検証|
|ログ出力|UI ログ、実行イベント、SQLite、起動時の版情報を確認|
|障害復旧|RecoveryRequired による停止あり。中断点からの自動再開は未実装|
|オフライン実行|自己完結 EXE。接続先 DB 等は必要。完全閉域試験待ち|

## 利用者の開始手順

隔離検証機で[運用手順](docs/OPERATIONS.md)に従い、承認済み CA と署名済みの初期導入パッケージを用意します。`庶務事務システムインストーラー.exe` を管理者として起動し、対象と版を照合して「インストールを開始」を押します。失敗時は[復旧手順](docs/ROLLBACK.md)へ進んでください。

## 開発者の開始手順

Windows x64 で Git と SDK 10.0.302 を準備し、取得したリポジトリのルートで実行します。

```powershell
dotnet restore ShomuJimuInstaller.slnx --locked-mode
dotnet build ShomuJimuInstaller.slnx -c Release --no-restore
dotnet test ShomuJimuInstaller.slnx -c Release --no-build --no-restore
```

[環境構築と発行](docs/DEVELOPMENT.md) ・ [変更例 11 件](docs/EXTENSION_GUIDE.md) ・ [テスト仕様](docs/TESTING.md)

```mermaid
flowchart LR
  Pack[作成ツール] --> P[署名済み sjpkg]
  P --> App[WPF]
  App --> E[実行エンジン]
  E --> H[ファイル・サービス・DB]
  E --> S[SQLite・ログ]
```

`src/` に本体・作成ツール・共通層、`tests/` に単体・結合試験、`scripts/` に照合処理、`.github/workflows/` に Windows CI、`docs/` に設計と証跡を置きます。版は [Directory.Build.props](Directory.Build.props) から生成する [SemVer](docs/VERSIONING.md) です。

## 実行画面

合成パッケージを使った Release ビルドの画面です。結果欄は導入対象の版、右上はインストーラーの版です。

|パッケージ選択|進捗|
|---|---|
|![選択](docs/evidence/screenshots/alpha-selection.png)|![進捗](docs/evidence/screenshots/alpha-progress.png)|

|正常終了|ファイル欠落エラー|成功確認失敗後の復元|
|---|---|---|
|![正常](docs/evidence/screenshots/alpha-success.png)|![隔離](docs/evidence/screenshots/alpha-error.png)|![復旧](docs/evidence/screenshots/alpha-recovery.png)|

[文書一覧](docs/README.md) ・ [変更履歴](CHANGELOG.md) ・ [開発計画](ROADMAP.md) ・ [参加手順](CONTRIBUTING.md) ・ [安全管理](SECURITY.md) ・ [AI 作業規約](AGENTS.md)
