# 庶務事務システムインストーラー

庶務事務システムインストーラーは、Windows Server 2022 以降の Desktop Experience x64 で動作する、PHR の初期導入と月次パッチを統合したオフライン対応ツールです。互換性を維持するため、実行ファイル名は `PHRInstaller.exe` とします。

## 現場での利用

1. 署名済みの `.phrpkg` を `packages\incoming` に配置します。
2. `PHRInstaller.exe` を管理者として実行します。
3. パッケージを選択して「インストールを開始」を押します。
4. 自動処理と動作確認が完了するまで待機し、結果と現在バージョンを確認します。

初期導入パッケージには、顧客向け出荷物に含まれる平文設定ファイルを格納できます。ログ、画面、診断レポートでは秘密値をマスクします。月次パッチは通常、導入済み環境の設定を参照します。

## 開発

固定 SDK は `global.json` に定義されています。

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
```

パッケージ仕様、運用手順、移行仕様は `docs` を参照してください。顧客資材、Excel、証明書秘密鍵、実データバックアップはリポジトリへ登録しません。
