# 調査コマンド

1. Git remote と履歴確認
2. Excel workbook sheet とセル値の抽出
3. OneHrStandalone.zip と入れ子 ZIP の読み取り専用一覧
4. 旧 PowerShell の関数、設定、テスト検索
5. onehr.jp の DOM、色、フォント、画像 URL 確認
6. artifact-tool による三つの Excel の sheet、range、非空セル抽出
7. `dotnet build ShomuJimuInstaller.slnx -c Release --no-restore`
8. `dotnet test ShomuJimuInstaller.slnx -c Release --no-build --no-restore`
9. Windows UI Automation による八画面、ボタン、上下矢印ナビゲーションの確認
10. `dotnet publish src/ShomuJimuInstaller.App/ShomuJimuInstaller.App.csproj -c Release --no-restore`
11. Application イベントログと `C:\ProgramData\ShomuJimuInstaller\logs\ui.log` の確認
12. `dotnet restore ShomuJimuInstaller.slnx --locked-mode`
13. `dotnet test tests/ShomuJimuInstaller.Core.Tests/ShomuJimuInstaller.Core.Tests.csproj -c Release --no-restore`
14. `dotnet test tests/ShomuJimuInstaller.Infrastructure.Tests/ShomuJimuInstaller.Infrastructure.Tests.csproj -c Debug --no-restore`
15. `dotnet build src/ShomuJimuInstaller.App/ShomuJimuInstaller.App.csproj -c Release --no-restore`
16. Windows UI Automation によるファイル選択、Tab と Enter、七段階進捗、ログ展開、成功、復元、診断保存入口の確認
17. `.work/ui-review/logs/ui.log` と四つの customer wizard screenshot の確認
18. `rg` による旧表示名称と正式表示名称の全リポジトリ走査
19. Windows UI Automation による「庶務事務システムインストーラー」のウィンドウタイトル、Automation 名、ヘッダー、フッター確認
20. `git grep`、`rg`、追跡ファイル名走査による旧略称 0 件の確認
21. `dotnet publish` による日本語 EXE 二ファイルの single-file 発行と smoke test
22. ONPREMISE 対象シートと MinIO 参照画像の読み取り専用抽出
23. `dotnet build ShomuJimuInstaller.slnx -c Release --no-restore`
24. `dotnet test ShomuJimuInstaller.slnx -c Release --no-build --logger "trx;LogFileName=initial-install.trx"`
25. `InitialInstallationAssetTests` と `InitialInstallationPackageAdapterTests` の focused test
26. 合成 `OneHrStandalone.zip`、四つの Tenant SQL、偽 MinIO client、一時自己署名証明書の作成
27. `庶務事務パッケージツール import-initial`、`verify`、`inspect`
28. 合成 `.sjpkg` の展開、手順順序、Manifest file 数、秘密値配置の `rg --no-ignore` 検査
29. MinIO `mc admin policy attach` と `mc admin user info` の現行公式仕様確認
30. PostgreSQL `CREATE DATABASE`、`pg_database`、`pg_db_role_setting` の現行公式仕様確認
