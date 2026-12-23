# 開発エージェントの入口

庶務事務システムインストーラーは Windows x64 向けのオフライン初期導入・月次更新を目指す .NET 10 / WPF ツールです。作業前に [概要](README.md)、[要件](docs/REQUIREMENTS.md)、[実装との差分](docs/MIGRATION.md)、[拡張手順](docs/EXTENSION_GUIDE.md) と対象コードを確認します。

- src の Core は判定と契約、Infrastructure は IO、App は表示と接続、ShomuJimuPack は作成を担当します。tests、docs、scripts、.github/workflows を変更と同期します。
- .editorconfig と既存 C# スタイルに従い、説明、画面、エラー、文書、コミット、タグ注釈、発行文は日本語にします。識別子、外部 API、解析対象コードは互換性を保ちます。
- 既存機能を無断削除せず、導入変更では中断と復元の両方を試験します。顧客環境での試験、顧客情報・認証情報・秘密鍵の登録は禁止です。
- main 起点の作業枝を使い、未コミット変更と履歴を保護します。強制 push、無断の枝削除・公開は禁止です。[版管理](docs/VERSIONING.md)に従い CHANGELOG、関連仕様、テスト、必要な設計判断を更新します。

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
```

[試験](docs/TESTING.md)と影響範囲の実動作、UI 変更時の実画面・ログ・画像、差分と機密を点検します。変更、検証、残課題を報告し、未試験の項目は検証済みに含めません。
