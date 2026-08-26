# 発行手順

## CI 検証

GitHub Actions は `windows-2022` で locked restore、Release build、40 件以上のテスト、NuGet 脆弱性検査、ShomuJimuPack command 検査、二つの single-file publish、SHA-256、起動 smoke test を実行します。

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

## ロールバック

発行の取消時は Release と配布先から対象バイナリを隔離し、直前の署名済み EXE とハッシュへ戻します。適用済み環境の製品状態は installer のバックアップと実行 UUID に基づく自動ロールバックで戻します。
