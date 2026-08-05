# アーキテクチャ

## 構成

1. `ShomuJimuInstaller.App`
   「庶務事務システムインストーラー」の WPF UI、画面状態、管理者実行、受信フォルダー監視を担当します。配布実行ファイル名は `庶務事務システムインストーラー.exe` とします。
2. `ShomuJimuInstaller.Core`
   Manifest、バージョン、依存グラフ、実行プラン、ステップ契約を担当します。
3. `ShomuJimuInstaller.Infrastructure`
   ZIP、CMS、SQLite、ファイル、プロセス、PowerShell、SQL、Windows 操作、ログを担当します。
4. `ShomuJimuPack`
   旧資材取込、Manifest 生成、署名、検証、表示を担当します。
5. テストプロジェクト
   単体、統合、UI、故障注入を担当します。

## データフロー

受信フォルダーから候補を取得し、ZIP パス検査、署名検査、Manifest Schema、payload ハッシュ、対象環境、依存グラフ、ロールバック可能性の順に検証します。検証済みプランだけを実行キューへ渡します。

実行エンジンは各ステップの開始前と完了後に SQLite と JSONL イベントログを更新します。失敗時は完了済みステップを逆順に補償し、復元検証を行います。

## ONPREMISE 初期導入アダプター

`ShomuJimuPack import-initial` は Excel を対象サーバーへ持ち込みません。制包機で旧出荷物と `initial-install-parameters.json` を読み、`LegacyPackageInspector` がアーカイブ構造、`config.ini`、サービス名、四つの Tenant SQL を検査します。`InitialInstallationPackageAdapter` が安定 UUID を持つ依存ステップへ変換し、三つのオフライン PowerShell asset とパラメーター JSON を payload に追加します。最後に全 payload ハッシュを再計算して CMS 署名します。

対象サーバーでは WPF が署名とハッシュを再検証して安全な作業領域へ展開し、`ExecutionEngine` が File、Process、PostgreSQL、Check の強い型を持つ handler だけを実行します。イベントは SQLite、秘密値マスク済み JSONL、顧客向け七段階画面へ同時に送ります。成功確認に失敗した現在ステップも補償対象へ含めます。

PostgreSQL 基線復元はサービス停止後に実行されるよう、Tenant SQL ステップの補償を基線復元へ委譲します。逆順は Tenant 補償予約、起動タスク復元、MinIO 復元、サービス停止、Tenant DB 復元、suite uninstall、展開先復元です。

## 顧客向け画面投影

WPF は内部の Manifest 検証、依存グラフ、実行ステップ、プローブ、ロールバックイベントを顧客向けの七段階へ投影します。内部イベントは削減せず JSONL と UI ログへ追記し、画面では現在の段階、全体進捗、動作確認テスト、最終結論を優先表示します。

通常操作は三画面のウィザードとします。パッケージ選択画面はファイル選択と自動判定、実行画面は七段階と折りたたみログ、結果画面は成功または復元状態を表示します。専門情報は詳細領域から参照でき、実行可否の判断は常に Core と Infrastructure の検証結果を使用します。

## セキュリティ境界

1. パッケージ内パスは正規化し、payload または evidence 外への展開を拒否します。
2. Manifest のコマンドは定義済みステップ型だけを許可します。
3. 任意プロセスと PowerShell は署名済み payload 内の相対パスだけを許可します。
4. ログ値はキー名と実値の両方からマスクします。
5. 状態、バックアップ、アーカイブは Administrators と SYSTEM の ACL を前提とします。

初期導入では `config.ini` 必須キー確認時に秘密キーの値をメモリ上の `SecretRedactor` へ登録します。登録値は保存しません。以降の suite、MinIO、PostgreSQL の標準出力、標準エラー、例外、SQLite event、JSONL、UI event はキー表記がない単独値もマスクします。

## 全自動ロールバック

変更ステップは `rollback` と `rollbackProbe` を必須とします。既存 DB はバックアップ復元、本実行で作成した DB は所有 UUID の一致確認後に削除します。Oracle DDL は補償 SQL を必須とします。復旧失敗時は追加変更を禁止します。

## 旧環境移行

移行スキャナーはインストールパス、サービス、設定、バージョン、旧アップグレード記録、バックアップ記録を読み取ります。証拠と推定値を分離し、管理者確認後に新しい物理 ID を割り当てます。

確認済み移行基線は専用 UUID で SQLite に保存します。設定はキー名だけを保存し、平文値は状態 DB に保存しません。旧ファイルは読み取り専用で保持します。
