# PowerShell 開発の入口

庶務事務システムインストーラーは `main` の `20c2c92` を起点とする PowerShell 単独の製品です。まず [README](README.md)、[手順照合](docs/REQUIREMENTS.md)、[設計](docs/ARCHITECTURE.md)、[開発計画](ROADMAP.md) と実装を読みます。

- 今回の受入は Dry Run です。インストール、DB 接続、サービス操作、タスク登録を検査に混ぜません。実行していない工程に成功を表示しません。
- `Install-OHR.ps1` と `utils/` を共通入口にします。Phase 5 まで GUI 開発を進めず、WPF 版のコードと履歴は保存枝に保持します。将来の GUI は検証済みスクリプトを再利用します。
- PowerShell 7.2 以上、UTF-8、空白 2 文字。説明、表示、エラー、文書、コミット、タグ注釈、発行文は日本語です。CLI、ログ解析用 ID、終了値、復旧互換性を維持します。
- 変更時は入力、事後条件、障害時の中断と復元、再実行を設計し、`tests/`、`docs/`、CHANGELOG と VERSION の要否を確認します。既存機能の無断削除、履歴改変、強制 push、無断公開は禁止です。
- 実顧客環境を使わず、出荷物・履歴・秘密鍵・顧客データを登録しません。[開発手順](docs/DEVELOPMENT.md)に従って `pwsh -NoProfile -File ./tests/Verify.ps1` を実行します。
- 差分、テスト、影響する画面と証拠を照合し、実施結果と未検証事項を報告します。
