# 運用手順

## 初回起動

1. `PHRInstaller.exe` を管理者として起動します。
2. `packages\incoming`、`archive`、`quarantine`、`state`、`backup`、`logs`、`reports` が作成されたことを確認します。
3. 信頼証明書一覧を確認します。

画面は 1280x800 を標準、1120x720 を最小とします。左側ナビゲーションは上下矢印と Tab で移動できます。画面読み上げ向けに主要ページ、一覧、ボタンへ UI Automation 名を設定しています。

## パッケージ受入

1. `.phrpkg` を `packages\incoming` に配置します。
2. 画面の再スキャンを実行します。
3. 署名、ハッシュ、対象、依存関係、ロールバック可能性を確認します。
4. 実行プランを確認して開始します。

## 障害

自動ロールバック完了時は、原因と復元検証をレポートで確認します。`RecoveryRequired` の場合は、診断パッケージとイベントログを保守担当へ渡します。復旧完了まで次のパッケージを実行しません。

## 秘密値

初期導入パッケージの設定ファイルは平文を含む可能性があります。パッケージ、展開先、アーカイブ、バックアップへのアクセスを Administrators と SYSTEM に限定します。診断パッケージを外部へ渡す前にマスク結果を確認します。

## 配布

`dotnet publish src/PhrInstaller.App/PhrInstaller.App.csproj -c Release` は self-contained single-file の `PHRInstaller.exe` を生成します。正式配布物は Authenticode 署名後にハッシュを確定します。署名前の単一ファイルは対象サーバーのアプリケーション制御ポリシーで拒否される場合があります。
