# 開発環境

1. Windows x64、Git、PowerShell 7、[固定 .NET SDK](../global.json) 10.0.302、Windows PowerShell 5.1 を準備します。IDE は任意です。.NET 10 と WPF 対応の Visual Studio で slnx を開けます。初回は NuGet 取得が必要です。
2. [リポジトリ](https://github.com/sunshaoxuan/shomujimu-installer) の main を Git で取得し、ルートで `dotnet --version` と [README の復元・ビルド・試験](../README.md)を順に実行します。SDK はロールフォワード無効です。主要依存は Microsoft.Data.Sqlite、Npgsql、SQLitePCLRaw、System.Security.Cryptography.Pkcs、試験は xUnit と Microsoft.NET.Test.Sdk です。実際の版は各 csproj と packages.lock.json を確認します。
3. 空の artifacts を使い、次を管理者の PowerShell 7 で実行します。

```powershell
dotnet run --project src/ShomuJimuPack -c Release --no-build -- help
dotnet publish src/ShomuJimuInstaller.App -c Release --no-restore -o artifacts/publish/installer
dotnet publish src/ShomuJimuPack -c Release --no-restore -o artifacts/publish/packager
$env:SHOMU_JIMU_INSTALLER_DATA_ROOT = Join-Path $PWD "artifacts/smoke"
$exe = "artifacts/publish/installer/庶務事務システムインストーラー.exe"
Start-Process $exe -ArgumentList '--ui-smoke' -Wait
./scripts/Verify.ps1 -DataRoot $env:SHOMU_JIMU_INSTALLER_DATA_ROOT
```

通常操作は専用の空のデータ領域で同じ EXE を引数なしで起動します。デバッグは App を開始プロジェクトにし MainWindow_OnLoaded、RunCustomerFlowAsync、ExecutionEngine.ExecuteAsync にブレークポイントを置きます。Debug のみ `--ui-review=progress` 等の表示用データに対応します。実行判定には Release の署名サンプルを使用してください。

既存のデータ領域は再利用しません。テスト証明書は隔離したアプリのみに配置し、試験終了時に破棄します。変更は[拡張手順](EXTENSION_GUIDE.md)、公開判断は[発行手順](RELEASE.md)を参照します。
