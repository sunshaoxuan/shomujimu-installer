# 試験仕様

[開発手順](DEVELOPMENT.md)を新規チェックアウトで実行します。Windows CI は main と再構築枝の push、PR、手動起動で同じソリューションを試験します。失敗時は TRX、対象コミット、OS、SDK、合成入力の再現手順を保存します。

|対象|入力と操作|合格条件|
|---|---|---|
|Core.Tests|ManifestValidatorTests、PackagePlannerTests、VersionTests で不正依存、版、欠落・競合を投入|不適合を拒否し正しい一意列だけ生成|
|ExecutionEngineTests|失敗、再試行、成功確認失敗、補償失敗を注入|逆順復元と RecoveryRequired を区別|
|Infrastructure.Tests|PackageArchiveTests、CmsSignatureServiceTests、PackageInboxServiceTests で署名、改変、受信箱を検査|正当な内容だけ展開し、不適合を拒否|
|初期導入|InitialInstallationPackageAdapterTests、InitialInstallationAssetTests、PostgreSqlStepHandlerTests|合成資材の手順とスクリプト構文、DB 基線条件を確認。実 DB は別途受入|
|文書サンプル|[サンプル試験](PACKAGE_SPEC.md)で成功確認を pathAbsent に変えたケースも実行|成功時は内容一致、失敗時は配置物が消え RolledBack|
|UI|隔離した各データルートで署名サンプル、署名後 payload 欠落品、成功確認を pathAbsent に変えて再署名した品を別々に受信。開始・完了を操作|版、進捗、成功、隔離、復元を画面とイベントで照合。障害時は保存した診断の版も点検|
|配布|両単一 EXE の起動、help、Verify.ps1、NuGet 監査、SHA-256|実ファイルの版、起動ログ、版レポート、README・履歴、相対リンク先の一致。見出しや Mermaid 表示は別途目視|

[今回の結果](evidence/BASELINE.md)と[正式受入](RELEASE.md)を区別します。
