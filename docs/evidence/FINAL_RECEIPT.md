# 調査完了レシート

要求、アーキテクチャ、パッケージ仕様、運用境界を作成し、公開リポジトリの秘密資材排除を確認しました。Core、署名パッケージ、状態、実行基盤、旧資材適配、移行の 40 テストが成功しています。日本語 WPF の八画面を実装し、現在端末の 100 パーセント DPI で実起動、UI Automation、キーボード、ログ、スクリーンショットを確認しました。

Windows Server 2022 VM、150 と 200 パーセント実 DPI、正式 Authenticode 署名、合成パッケージの全工程は未検証です。現在端末のアプリケーション制御は未署名の発行用 single-file を拒否するため、正式完了判定はこれらの検証後に行います。

顧客向け UI は三段階へ変更しました。顧客はパッケージ選択、開始、待機、結果確認だけを行います。内部処理は七段階へ集約し、動作確認テスト、完全ログ、成功結論、復元結論を可視化しました。100 パーセント DPI の実画面、UI Automation、Tab と Enter、ログ、四つの screenshot を確認しました。

Core 30 件と Infrastructure Debug 22 件が成功し、WPF Release build と起動 smoke test が成功しました。`windows-2022` CI 実行 `30910515194` では Release の Core 30 件と Infrastructure 22 件、合計 52 件、二つの single-file publish、smoke test、脆弱性検査、Artifact upload が成功しました。進捗と結果の screenshot は UI fixture であり、実インストール成功の証拠には使用しません。

正式表示名称を「庶務事務システムインストーラー」へ統一しました。表示名称は共通の `ProductIdentity` から WPF タイトル、Automation 名、ヘッダー、診断レポートへ供給します。配布実行ファイルは `庶務事務システムインストーラー.exe`、署名パッケージは `.sjpkg`、制包ツールは `庶務事務パッケージツール.exe` です。

内部 solution、project、namespace、CI、lock file を `ShomuJimuInstaller` と `ShomuJimuPack` へ移行しました。Core Release 31 件と Infrastructure Release 23 件が成功し、追跡対象の内容とファイル名に旧略称が 0 件であることを確認しました。

GitHub リポジトリは `https://github.com/sunshaoxuan/shomujimu-installer` へ移行しました。commit `73544f4` に対する `windows-2022` CI 実行 `30917992412` は、restore、Release build、54 tests、脆弱性検査、二つの single-file publish、二つの smoke test、Artifact upload を含めて成功しました。

2026-08-05 に ONPREMISE の「４．OHRサービスをインストール手順」を初期導入パッケージへ変換する実装を追加しました。対象サーバーは Excel を解析しません。制包側の `initial-install-parameters.json`、出荷物インスペクター、署名済み依存ステップ、三つのオフライン PowerShell asset、PostgreSQL handler、WPF 実行接続によって九項目を自動化します。

合成初期導入資材による制包、署名、検証、表示、秘密値配置走査は成功しました。Core 35 件と ONPREMISE focused 10 件は成功しています。ローカルで拒否された SQLite 2 件を含む Infrastructure 34 件は GitHub Actions run `31011728296` の `windows-2022` で成功しました。CI 全体は Core 35 件と Infrastructure 34 件、合計 69 件、Release build、脆弱性検査、二つの single-file publish、二つの smoke test、artifact upload が成功しました。WPF Debug fixture は 100 パーセント DPI の progress と success 画面、UI Automation、UI log、Application event を確認しました。Windows Server 2022 隔離 VM 全新規導入と故障注入は未完了です。このレシートは実装候補と CI の証拠であり、正式完成または正式発行の判定ではありません。
