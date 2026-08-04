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
