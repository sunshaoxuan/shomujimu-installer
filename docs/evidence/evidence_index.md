# 証拠索引

| 主張 | 証拠 | 信頼度 | 制約 |
|---|---|---|---|
| 初期導入順序 | PMDA の三つの Excel と出荷物 | 高 | 顧客固有値を含むためリポジトリ外 |
| suite install と start | OneHrStandalone.zip 内 PowerShell | 高 | 実サーバー実行は未検証 |
| 月次パッチ順序 | Standard の仕様、実装、テスト | 高 | サンプル upgrade_pack は空 |
| Windows Server 2022 対応 | .NET 10 supported OS metadata | 高 | WPF 実画面は実装後に検証 |
| データ連携段階 | `環境構築手順書_データ連携関連_V7.xlsx` の UPDS と PHR シート | 高 | Excel 原本は公開リポジトリ外 |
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
| 正式表示名称 | `ProductIdentity.DisplayName`、WPF UI Automation、README、要求仕様、`customer-wizard-selection-renamed-100.png` | 高 | 実行ファイル名は互換性のため `PHRInstaller.exe` |
