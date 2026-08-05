# 証拠索引

| 主張 | 証拠 | 信頼度 | 制約 |
|---|---|---|---|
| 初期導入順序 | PMDA の三つの Excel と出荷物 | 高 | 顧客固有値を含むためリポジトリ外 |
| suite install と start | OneHrStandalone.zip 内 PowerShell | 高 | 実サーバー実行は未検証 |
| 月次パッチ順序 | Standard の仕様、実装、テスト | 高 | サンプル upgrade_pack は空 |
| Windows Server 2022 対応 | .NET 10 supported OS metadata | 高 | WPF 実画面は実装後に検証 |
| データ連携段階 | `環境構築手順書_データ連携関連_V7.xlsx` の UPDS と 庶務事務シート | 高 | Excel 原本は公開リポジトリ外 |
| 単側パッチ | `includes/System-Upgrade.ps1` の存在ファイルだけを置換する実装 | 高 | 合成 fixture で検証 |
| 移行時の秘密値非保存 | `InstallerStateStoreTests.ConfirmedMigration_PersistsBaselineWithoutConfigurationValues` | 高 | 合成平文値で検証 |
| GitHub hosted Windows Server 2022 label | GitHub hosted runners reference、2026-08-04 参照 | 高 | CI 実行結果は push 後に確認 |
| Action 主版 | checkout v7、setup-dotnet v6、upload-artifact v7 の公式 release | 高 | Dependabot が更新 PR を作成 |
| 顧客向け三段階 UI | `MainWindow.xaml` と 100 パーセント DPI の四つの customer wizard screenshot | 高 | 150 と 200 パーセントは未検証 |
| 七段階と自動テスト表示 | `CustomerInstallationFlow.DefaultStages` と `CustomerInstallationFlowTests` | 高 | UI fixture による画面検証 |
| ファイル選択と完全ログ | OpenFileDialog、Expander、UI Automation tree、`ui.log` | 高 | 実顧客パッケージは使用していない |
| 成功と復元結論 | success と recovered screenshot、UI Automation tree | 高 | 結果画面は UI fixture |
| 受信パッケージ隔離 | `PackageInboxService` と 22 件の Infrastructure test | 高 | ローカル Release testhost は端末ポリシーで拒否、Debug と CI で検証 |
| 顧客向け UI 増分の Release CI | GitHub Actions `30910515194` | 高 | 未署名検証 Artifact、正式署名前 |
| 正式表示名称と配布契約 | `ProductIdentity`、WPF UI Automation、README、要求仕様、`customer-wizard-selection-shomujimu-100.png` | 高 | 旧ファイル名と旧パッケージ拡張子は非対応 |
| ONPREMISE 九項目 | `環境構築手順書_ONPREMISE.xlsx` の「４．OHRサービスをインストール手順」と参照 MinIO 画像 | 高 | 原本と抽出画像は顧客情報を含むためリポジトリ外 |
| 初期導入パラメーター契約 | `InitialInstallationParameters`、validator、`docs/examples/initial-install-parameters.example.json` | 高 | bucket は承認済み制包入力が必要 |
| Excel 非依存のステップ生成 | `LegacyPackageInspector`、`InitialInstallationPackageAdapter`、adapter tests | 高 | 実顧客出荷物は CI 対象外 |
| suite 機械状態の補償 | `invoke-suite.ps1` asset、PowerShell parser test | 中 | 実サービスと登録値の復元は隔離 VM 未検証 |
| MinIO 差分補償 | `configure-minio.ps1` asset、MinIO 公式 attach 構文 | 中 | 実 MinIO に対する apply と rollback は未検証 |
| Tenant DB 基線制限 | `PostgreSqlStepHandler`、PostgreSQL `CREATE DATABASE` と catalog 公式仕様 | 高 | 実 PostgreSQL の権限と接続競合は隔離 VM 未検証 |
| 合成初期導入制包 | `import-initial`、`verify`、`inspect` の 2026-08-05 実行結果 | 高 | インストール実行は行わず、制包と検査だけを実施 |
| 初期導入秘密値隔離 | 合成三秘密値走査、Manifest と evidence 0 件、入れ子 `config.ini` 1 ファイル | 高 | 合成値だけで検証、顧客値は使用していない |
| 初期導入 WPF 実行接続 | `MainWindow.ExecuteInitialInstallationAsync`、実行イベントから検証件数表示、ONPREMISE progress と success screenshot | 中 | screenshot は Debug fixture、VM 実行は未検証 |
| ONPREMISE 増分 CI | GitHub Actions run `31011728296`、commit `4adb910`、69 tests と全 publish smoke step 成功 | 高 | unsigned verification artifact、正式署名前 |
