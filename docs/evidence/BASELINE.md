# 継続開発基盤の確認記録

調査開始時の公開 main は 20c2c92、rebuild/wpf-installer-v1 は a0c1543。git ls-remote と git log で直系 15 件、タグなし、GitHub REST で公開 Release なしを確認しました。[旧 CI](https://github.com/sunshaoxuan/shomujimu-installer/actions/runs/32962653728) は成功です。新しい実行は [Actions](https://github.com/sunshaoxuan/shomujimu-installer/actions/workflows/ci.yml) で対象 SHA と照合します。

## 受入記録

|番号・項目|方法と証跡|判定範囲|
|---|---|---|
|1 トップ|[README](../../README.md) 表と画像を確認|GitHub 表示は統合後確認|
|2 基準枝|git branch とリモート HEAD|main、反映は push 後照合|
|3 新旧関係|[移行比較](../MIGRATION.md) と旧 Phase A/B|旧実行部の TODO を確認|
|4 版一元化|[共通設定](../../Directory.Build.props) と両 EXE の FileVersion、ProductVersion|1.0.0.0 と 1.0.0-alpha.1 + Git ID|
|5 画面版|[選択](screenshots/alpha-selection.png) と UI Automation|右上に先行版を確認|
|6 正式版と開発版|[版規則](../VERSIONING.md) とリモートタグ一覧|正式版なし|
|7 履歴|git log と [変更履歴](../../CHANGELOG.md)を比較|未リリースに分類|
|8 環境|[開発手順](../DEVELOPMENT.md) の SDK とコマンド|Windows x64 のローカル検証|
|9 構成と処理|[構成](../ARCHITECTURE.md) と [実行経路](../INSTALLATION_FLOW.md) を MainWindow と比較|初期導入と更新の分岐を確認|
|10 変更箇所|[11 例](../EXTENSION_GUIDE.md) の宣言と呼出元を照合|静的確認|
|11 復元|[復元画面](screenshots/alpha-recovery.png)、ROLLBACK_SUCCEEDED|合成ファイルの補償|
|12 公開|[発行条件](../RELEASE.md) と CI の権限を比較|正式公開保留|
|13 AI 入口|[規約](../../AGENTS.md) から手順と禁止事項を確認|文書確認のみ|
|14 計画|[計画](../../ROADMAP.md) と未接続経路を照合|候補と実装を区別|
|15 回帰|dotnet test の Core 35、既存 Infrastructure 34|全件成功|
|16 新規|DocumentedPackageTests 3 件と [照合処理](../../scripts/Verify.ps1)|合成入力、版、文書を対象|
|17 整合|Manifest の必須項目、DB 処理順、画面を照合|実機の同等性は未確認|
|18 機密|追跡差分・履歴テキスト・旧ブック XML のパターン検査と画面目視|[旧履歴の確認事項](../../SECURITY.md)が残る|
|19 日本語|文書、UI、生成スクリプト、エラーを確認|機械識別子・外部出力は維持|
|20 Git|git diff --check、履歴と対象 SHA を照合|リモート反映は別途記録|

## Windows 10.0.26300、DPI 100% での実行

Release 単一 EXE と一時 CA を使用し、[合成例](../examples/manifest.json)を別々のデータ領域で受信しました。開始操作後の[進捗](screenshots/alpha-progress.png)、[成功](screenshots/alpha-success.png)は SUCCESS_PROBE、STEP_SUCCEEDED、succeeded=True と一致しました。署名後の payload 欠落は LISTED_FILE_MISSING と[隔離画面](screenshots/alpha-error.png)、成功確認に pathAbsent を指定した再署名品は ROLLBACK_PROBE、restored=True を確認しました。初回撮影の待機が短かったため新規領域で結果表示を待つ方式で再試験しました。画面は作業中のビルドです。

顧客環境、実 DB、実サービス、Server 2022 / 2025 の全工程、正式署名は検証対象外です。
