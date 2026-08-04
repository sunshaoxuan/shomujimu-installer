# テスト結果

## 2026-08-04 文書基線

1. 要求キーワード確認: 成功
2. 追跡対象の Excel、秘密鍵、PFX、DB バックアップ検査: 0 件
3. Git 履歴を保持した通常削除として旧試作を置換: 成功

コードテストは後続の実装コミットで追記します。

## 2026-08-04 Core

コマンド: `dotnet test tests/PhrInstaller.Core.Tests -c Release --no-restore`

結果: 19 件成功、0 件失敗

対象: SemVer、CalVer、Manifest、ZIP 相対パス、ステップ DAG、ロールバック必須、パッチチェーン、逆順補償、RecoveryRequired

## 2026-08-04 Infrastructure と PhrPack

コマンド: `dotnet test PhrInstaller.slnx -c Release --no-restore`

結果: Core 19 件成功、Infrastructure 12 件成功、合計 31 件成功

追加確認:

1. `PhrPack help` 起動成功
2. CMS 署名、未知署名者、改ざん payload のテスト成功
3. SQLite 状態、JSONL 脱敏、ファイル復元、旧環境発見のテスト成功
4. 全プロジェクトの直接および推移的 NuGet 脆弱性 0 件
5. `SQLitePCLRaw 2.1.11` の高危険度通知を検出し、修正版 `2.1.12` に固定

## 2026-08-04 実行プローブ、旧資材適配、移行基線

コマンド: `dotnet build PhrInstaller.slnx -c Release --no-restore`

結果: 0 警告、0 エラー

コマンド: `dotnet test PhrInstaller.slnx -c Release --no-build --no-restore`

結果: Core 24 件成功、Infrastructure 16 件成功、合計 40 件成功

対象:

1. 冪等性プローブによる変更省略
2. 成功プローブと逆順ロールバック後の復元プローブ
3. 初期導入アーカイブ必須スクリプトとデータ連携段階順
4. ForeignTable、Function、Procedure、その他のパッチ SQL 順序
5. backend 単側と web 単側パッチ
6. 管理者確認済み移行基線と平文設定値の非保存
