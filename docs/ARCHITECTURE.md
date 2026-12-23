# 構成と依存方向

```mermaid
flowchart TD
  A[App / MainWindow] --> C[Core]
  B[ShomuJimuPack] --> C
  A --> I[Infrastructure]
  B --> I
  I --> C
  T[Core.Tests] --> C
  U[Infrastructure.Tests] --> I
  U --> C
  I --> D[(SQLite / PostgreSQL)]
  I --> W[ファイル・子プロセス・HTTP]
```

`ShomuJimuInstaller.slnx` の App、Core、Infrastructure は `src/ShomuJimuInstaller.` を接頭辞とします。作成ツールは `src/ShomuJimuPack`、試験は `tests` に置きます。

|層|責務とデータの受け渡し|
|---|---|
|作成|Program.cs の ShomuJimuPackProgram が旧出荷物を LegacyPackageInspector で検査。InitialInstallationPackageAdapter がパラメーターから安定したステップ ID と依存列を生成。PackageBuilder が内容を列挙し CmsSignatureService で署名|
|受信|MainWindow が起動・選択時に PackageInboxService を呼ぶ。TrustedRootProvider の CA と PackageArchive による検査後に VerifiedPackage を渡す。常時監視はしない|
|判断|Core の PackageManifest、ManifestValidator が契約を確認。PackagePlanner はパッチ専用。CustomerInstallationFlow は表示用の状態、ExecutionVerificationPlan は検査対象の計数を担当|
|実行|MainWindow.ExecuteInitialInstallationAsync が実行 UUID、作業パス、ハンドラーとジャーナルを組み立てる。Core の ExecutionEngine が DAG を整列し IExecutionStepHandler を型で選択|
|永続化|InstallerStateStore が SQLite の環境、導入済み ID、実行、イベント、移行基線を管理。CompositeExecutionJournal がマスク付き状態記録、JsonLinesExecutionJournal、UiExecutionJournal に通知|

## 境界

WPF は三画面と七段階、ダイアログ、管理者判定、処理の接続を担当します。依存解決・補償判定は Core に置き、IO は Infrastructure に閉じます。表示上の進捗だけで完了を判定せず、実行結果と保存状態を確認します。

署名は内容の真正性を扱い、機密性を提供しません。展開パス・一覧・ハッシュ検査に加え、作成者が実行先、スクリプト、絶対パスを審査します。InstallerWorkspace は実行時に退避先、状態、ログ、作業領域等の ACL を管理者と SYSTEM に限定します。受信箱と信頼ルートは運用で別途保護します。SecretRedactor の対象外となる外部出力にも注意してください。

ハンドラー例外・失敗はエンジンが捕捉し[逆順復元](ROLLBACK.md)へ移ります。展開、状態保存、アーカイブ等の外側の例外は画面側で捕捉します。各媒体の書込みと OS の変更は単一トランザクションではありません。詳細は[フロー](INSTALLATION_FLOW.md)と[設計判断](decisions/README.md)を参照してください。
