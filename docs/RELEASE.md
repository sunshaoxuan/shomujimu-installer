# 発行手順

## CI 検証

GitHub Actions は `windows-2022` で locked restore、Release build、全自動テストと版・文書リンク照合、NuGet 脆弱性検査、ShomuJimuPack command 検査、二つの single-file publish、SHA-256、起動 smoke test を実行します。

CI の package builder テストは実顧客情報を含まない合成 payload、合成 `config.ini`、四つの Tenant SQL、一時テスト証明書を使います。パラメーター検証、ONPREMISE ステップ順、PowerShell parser、秘密値非投影、署名、改ざん拒否を確認します。テスト証明書の秘密鍵はテストプロセス内でだけ生成し、Artifact に保存しません。

## 正式署名

1. CI の同一コミットを隔離された Windows 発行機へ取得します。
2. `dotnet restore ShomuJimuInstaller.slnx --locked-mode` を実行します。
3. `dotnet publish` で `庶務事務システムインストーラー.exe` と `庶務事務パッケージツール.exe` を生成します。
4. 組織の Authenticode コード署名証明書で両 EXE を署名し、タイムスタンプを付与します。
5. `Get-AuthenticodeSignature` で Valid、署名者、タイムスタンプを確認します。
6. 署名後の SHA-256 を生成します。
7. ネットワークを使わない隔離 VM で二つの EXE を起動します。

`.sjpkg` の CMS 署名証明書と EXE の Authenticode 証明書は別の信頼用途です。どちらの秘密鍵も GitHub、一般 CI、対象サーバーへ配置しません。

## 正式受入

Windows Server 2022 と Windows Server 2025 の Desktop Experience x64 VM で 100、150、200 パーセント DPI、ONPREMISE 九項目を含む初期導入、二か月連続パッチ、強制失敗、完全ロールバック、旧環境移行、再起動継続を検証します。将来の Windows Server を対応対象へ追加する場合は、使用する .NET の公式対応を確認したうえで同じ受入を実施します。初期導入では suite service、MinIO policy と bucket、四つの Tenant SQL、顧客パラメーター、起動タスク、HTTP、実テスト件数表示、ログの秘密値マスクを確認します。結果、スクリーンショット、イベントログ、ハッシュを release receipt に添付します。

## 公開判定と記録

正式署名、両 OS の受入、月次実行接続、再起動継続、失効確認が未達です。正式公開は保留します。CI 成果物は未署名の検証用です。自動公開処理はありません。

1. 上記ゲート、機密審査、既知問題と復旧手順の承認を記録し、対象コミットの [版](VERSIONING.md)、CHANGELOG、両 EXE とハッシュを照合します。
2. 公開承認後に限り同一コミットへ日本語注釈付きタグ（例 v1.0.0、v1.0.1、v1.1.0、v2.0.0、候補は v1.0.0-rc.1）を作成します。既存タグは動かしません。
3. GitHub Release の日本語本文に版、実際の公開日、完全なコミット ID、変更、対応環境、既知問題、更新時の注意、署名者・証明書識別情報・タイムスタンプを記載します。署名済み両 EXE と署名後の SHA256SUMS.txt を添付し、再取得後に照合します。候補版は先行版として区別します。
4. 取消時は配布停止と影響調査を行い、検証済みの前版がある場合だけ署名・ハッシュを照合して戻します。適用先は[復旧手順](ROLLBACK.md)に従い個別に判断します。
