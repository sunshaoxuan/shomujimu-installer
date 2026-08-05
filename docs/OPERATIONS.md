# 運用手順

## 初回起動

1. 「庶務事務システムインストーラー」の `庶務事務システムインストーラー.exe` を管理者として起動します。
2. `packages\incoming`、`archive`、`quarantine`、`state`、`backup`、`logs`、`reports` が作成されたことを確認します。
3. 信頼証明書一覧を確認します。

画面は 1280x800 を標準、1120x720 を最小とします。Tab、Shift+Tab、Enter、Space で主要操作を実行できます。画面読み上げ向けに画面、進捗、一覧、ボタンへ UI Automation 名を設定しています。

## パッケージ受入

1. 「インストールパッケージを選択」を押し、初期導入または更新の `.sjpkg` を選択します。連続更新時は複数選択できます。
2. 画面に表示された種類、対象版、ファイル数を確認し、「インストールを開始」を押します。
3. インストールと動作確認の七段階が完了するまで画面を閉じずに待機します。
4. 結果画面で完了、製品版、リリース版、テスト結果を確認します。

署名、ハッシュ、対象、依存関係、バックアップ可能性は自動確認されます。保守担当が調査する場合は「詳細ログを表示」を開くか、「ログを開く」を使用します。

以前の拡張子で作成されたパッケージは受け付けません。`庶務事務パッケージツール.exe` で `.sjpkg` として再生成し、承認済み証明書で再署名します。

## 初期導入パッケージの作成

発行担当者は顧客出荷物を隔離された制包機へ配置し、`docs/examples/initial-install-parameters.example.json` をコピーして承認済み値へ置き換えます。`buckets` は現場で作成する bucket を必ず明示します。秘密値は既存出荷物の `config.ini` に保持し、パラメーター JSON へ転記しません。

```powershell
庶務事務パッケージツール.exe import-initial `
  --source <出荷物ルート> `
  --manifest <初期導入Manifestテンプレート> `
  --install-parameters <initial-install-parameters.json> `
  --output <顧客初期導入.sjpkg> `
  --certificate <正式制包証明書.pfx> `
  --password-env <PFXパスワード環境変数名>
```

作成後は `verify` で承認済み公開証明書に対する署名と全ファイルハッシュを確認し、`inspect` で手順順序、対象 UUID、版、パラメーターを確認します。Manifest、evidence、`payload\install` に `PASS`、`PASSWORD`、`SECRET`、`TOKEN` の実値がないことを確認します。対象サーバーは Excel を必要としません。

## 障害

失敗画面で「環境は元の状態に復元されました」と表示された場合、診断レポートとログを保守担当へ渡します。`RecoveryRequired` が表示された場合は環境を使用せず、診断パッケージとイベントログを保守担当へ渡します。復旧完了まで次のパッケージを実行しません。

## 秘密値

初期導入パッケージの設定ファイルは平文を含む可能性があります。パッケージ、展開先、アーカイブ、バックアップへのアクセスを Administrators と SYSTEM に限定します。診断パッケージを外部へ渡す前にマスク結果を確認します。

## 配布

`dotnet publish src/ShomuJimuInstaller.App/ShomuJimuInstaller.App.csproj -c Release` は self-contained single-file の `庶務事務システムインストーラー.exe` を生成します。正式配布物は Authenticode 署名後にハッシュを確定します。署名前の単一ファイルは対象サーバーのアプリケーション制御ポリシーで拒否される場合があります。
