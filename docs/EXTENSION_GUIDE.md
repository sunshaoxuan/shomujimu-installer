# 機能変更の実践ガイド

以下は変更例です。最初に[要求](REQUIREMENTS.md)と[実装差分](MIGRATION.md)を確認します。パスの C は `src/ShomuJimuInstaller.Core/`、I は `src/ShomuJimuInstaller.Infrastructure/`、A は `src/ShomuJimuInstaller.App/` です。各行のファイルは拡張子 .cs を省略します。全例で CHANGELOG と版判定を更新し、[回帰試験](TESTING.md)を実行します。

## 1. インストールステップを追加

例として展開後にもう一つのファイルを配置する場合、I/Adapters/InitialInstallationPackageAdapter.BuildSteps で既存 ReplacePath の Mutable 呼出しを参照します。StableStepId 用の一意のコードを決め、先行 ID を渡し、後続の dependsOn も差し替えます。配置前後のハッシュ、復元先、復元確認を宣言します。既存 ID の変更は避け、既存パッケージの順序を維持します。新型なら C/Models/PackageManifest の StepType、C/Validation/ManifestValidator.ValidateSteps、I/Execution の CanHandle、A/MainWindow.xaml.cs の ExecuteInitialInstallationAsync 登録まで確認します。循環・二重実行・途中失敗を InitialInstallationPackageAdapterTests と ExecutionEngineTests で検査し PACKAGE_SPEC と INSTALLATION_FLOW を更新します。

## 2. 事前確認を追加

空き容量確認なら I/Execution/CheckStepHandler.CheckConfigurationAsync に副作用のない mode と境界判定を追加し、BuildSteps の ReadOnly を展開前に接続します。既存の pathAbsent 判定を残し、不明 mode を旧版が扱えない場合は最低版を上げます。ConfigurationCheckStepHandlerTests に不足・一致・取得不能を追加し CONFIGURATION と TROUBLESHOOTING を更新します。

## 3. SQL を追加

Tenant スクリプトなら I/Adapters/LegacyPackageInspector.InspectInitial と InitialInstallationPackageAdapter の GuideTenantScripts、PrepareAsync、BuildSteps の列を合わせます。I/Execution/PostgreSqlStepHandler.MutateAsync の applyTenant 取引内で実行し CheckAsync と補償の基線を確認します。旧出荷物の必須本数が変わる場合は形式を分けます。旧 4 本、追加分欠落、途中例外、基線復元をアダプター試験と隔離 DB で確認し DATABASE と PACKAGE_SPEC を更新します。

## 4. Windows サービスを追加

I/Adapters/LegacyPackageInspector.DetectServiceNames は固定名と software/package.zip 内の JAR から導出します。まず既存導出との重複を確認し、出荷物が実際に登録する場合だけ対象化します。BuildSteps の ServiceCheck、I/Adapters/InitialInstallationAssets.SuiteActionScript、CheckConfigurationAsync の services を追跡します。旧出荷物への無条件追加は起動失敗を招きます。未登録、停止、起動、uninstall 後の不在を LegacyPackageInspectorTests と VM で確認し OPERATIONS を更新します。

## 5. 設定項目を追加

Tenant の任意値なら C/Models/InitialInstallationParameters の TenantProvisioning に旧動作を保つ既定値を置き、C/Validation/InitialInstallationParameterValidator.ValidateTenant、BuildSteps、利用側の順に接続します。未知項目は旧パーサーで拒否されるため作成ツール版を確認します。InitialInstallationParameterValidatorTests で省略・境界・不正値・秘密値非投影を確認し CONFIGURATION と examples を更新します。

## 6. 形式を拡張

C/Models/PackageManifest.Parse と ToJsonBytes、ManifestValidator.ValidateIdentity、I/Packages/PackageBuilder.BuildAndSignAsync、PackageArchive.VerifyAsync、作成ツール Program.cs の BuildSignAsync を対で確認します。署名検査前のバイト変換を避け、旧 1.0 の読取分岐を維持します。非互換は MAJOR 候補です。PackageArchiveTests で旧版、新版、未知形式、改変、一覧外を検査し PACKAGE_SPEC と VERSIONING を更新します。

## 7. 画面を追加

通常三画面の要件変更を先に承認します。C/Presentation/CustomerInstallationFlow の CustomerFlowPage と遷移、A/MainWindow.xaml の領域と自動化名、MainWindow.xaml.cs の ShowPage、RefreshStages、ShowResult を確認します。画面の列挙順は進捗表示に影響します。パッケージ契約に触れず CustomerInstallationFlowTests と実機の Tab 順、DPI、失敗後の終了を試験し REQUIREMENTS、OPERATIONS、README 画像を更新します。

## 8. エラー処理を追加

例として受信拒否条件を追加する場合、I/Packages/PackageArchive.VerifyAsync に重複しない PackageVerificationException のコードと日本語理由を定義します。PackageInboxService.ScanAsync の隔離、A/MainWindow.xaml.cs の WriteEvent、I/Logging/SecretRedactor.Redact を通ることを確認します。既存イベント ID の改名は解析に影響します。PackageInboxServiceTests で混在、隔離不能、秘密値マスクを確認し TROUBLESHOOTING を更新します。

## 9. 復元処理を追加

C/Execution/ExecutionContracts の IExecutionStepHandler と ExecutionEngine.RollbackAsync を起点に、I/Execution/FileStepHandler の SnapshotAsync、ExecuteAsync、RollbackAsync を参照します。変更前に有無と内容を保存し、途中失敗時の処理と復元後の独立プローブを用意します。旧退避形式の読取を維持し、FileStepHandlerTests、ExecutionEngineTests で既存・新規、成功確認失敗、復元不能時の停止を確認します。ROLLBACK を更新します。

## 10. テストケースを追加

`tests/ShomuJimuInstaller.Infrastructure.Tests/DocumentedPackageTests.cs` の SignedSample_ExecutesInWorkspace を参照し、TestWorkspace、TestCertificates.Create、実ハンドラーを使用します。復元確認失敗の例なら成功確認を意図的に失敗させ、復元確認にも存在しないファイルを指定し RecoveryRequired と残留状態を検査します。通常ケースの期待値と旧サンプルを維持します。単独試験後に全件を実行し TESTING を更新します。テスト限定なら製品互換性に変更はありません。

## 11. 別製品の検討

C/Presentation/ProductIdentity、C/Planning/PackagePlanner.CreatePlan の ProductId、I/Adapters/LegacyPackageInspector.InspectInitial、BuildSteps、PostgreSqlStepHandler.MutateAsync、I/State/InstallerStateStore.UpsertEnvironmentAsync を棚卸しします。共通の署名・実行契約と固有の設定、ブランド、DB、サービス、復元先を分けて見積もります。異製品の誤適用と ID 衝突は非互換リスクです。承認後に製品違い拒否と両製品の復旧試験を計画し、事前に ROADMAP、REQUIREMENTS、設計判断を更新します。今回の対象は評価までです。
