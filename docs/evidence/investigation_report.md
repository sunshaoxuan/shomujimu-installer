# 調査レポート

## 2026-08-04 初期導入と月次パッチの適配根拠

初期導入ディレクトリには ONPREMISE、データ連携、庶務事務導入ガイドの三つの Excel が存在します。ONPREMISE は `OneHrStandalone.zip`、`suite.install.ps1`、`suite.start.ps1`、tenant と ohr SQL、起動タスク、再起動を規定しています。データ連携ガイドは Sequence、Function、Table、Extension、FDW、Schema、ForeignTable、依存 Function 再実行、View、Procedure、初期同期の順序を規定しています。業務導入ガイドは権限、IdP、メール、給与、源泉徴収、発令、Workflow、申請区分、参照と取込、現況確認を規定しています。

月次パッチ仕様と `System-Upgrade.ps1` は ohr と tenant のバックアップ、対象ファイルバックアップ、製品およびデータ連携 SQL、`package.zip` と `web.zip` の存在側のみの置換、`package.upgrade.ps1`、サービス再起動を規定しています。パッチ SQL の現行優先順は ForeignTable、Function、Procedure、その他です。

## 検証済み事項

1. PMDA 出荷物は OneHrStandalone、tenant と ohr SQL、データ連携 SQL、顧客導入 SQL を含みます。
2. OneHrStandalone は suite install、suite start、package upgrade、Windows 起動タスクを含みます。
3. 旧パッチツールは DB と環境バックアップ、SQL、package と web 更新、ロールバック記録を持ちます。
4. 初期導入の設定ファイルには平文接続情報が含まれ、月次パッチは通常その設定を再利用します。

## 制約

実顧客環境でのインストール、DB 復元、サービス操作は未実施です。正式完成には隔離された Windows Server 2022 検証環境が必要です。

## 2026-08-04 顧客向け操作再設計

従来の八画面は署名、依存、移行、バックアップなどの内部構造を顧客へ直接見せていました。顧客操作をファイル選択、開始、待機、結果確認へ限定するため、通常画面を三段階のウィザードへ変更しました。

内部イベントは七つの顧客向け段階へ集約して表示します。データベースと画面の動作確認は独立した自動テスト段階です。完全ログは折りたたみ領域とファイルに残ります。成功結果は製品版、リリース版、テスト件数、環境状態を表示します。失敗結果は変更有無、自動復元結果、診断レポート入口を表示します。

100 パーセント DPI の実画面でファイル選択、Tab と Enter、進捗、ログ展開、成功結果、復元結果、診断保存入口を確認しました。進捗と結果の画面は UI 専用 fixture です。実パッケージの変更処理を行った証拠ではありません。

## 2026-08-04 正式表示名称

正式表示名称を「庶務事務システムインストーラー」へ統一します。WPF のウィンドウタイトル、Automation 名、ヘッダー、フッター、診断レポート、README、要求、運用、アーキテクチャ、変更履歴を対象とします。配布実行ファイルは `庶務事務システムインストーラー.exe`、署名パッケージは `.sjpkg`、制包ツールは `庶務事務パッケージツール.exe` とします。内部プロジェクトと命名空間は `ShomuJimuInstaller` へ移行します。

## 2026-08-05 ONPREMISE サービス導入手順

「４．OHRサービスをインストール手順」と参照先の MinIO 手順を再確認しました。一次資料が規定する処理は `OneHrStandalone.zip` 展開、`config.ini` 確認、PowerShell 実行許可、suite install、条件付き証明書、suite start、MinIO、四つの Tenant SQL と顧客値、Windows 起動タスクの九項目です。

`config.ini` には MinIO、Redis、PostgreSQL、データディレクトリ、ホスト、ポート、profile の必須 19 キーがあります。秘密値は従来形式の `config.ini` に残し、検査結果にはファイルハッシュ、キー名、非秘密パラメーターだけを保存します。Tenant SQL は `i18n_svc_message.sql`、`i18n_web_message.sql`、`url_info.sql`、`ohr_help.sql` の順です。顧客パラメーターは公開 URL、職員番号長、講義機能、ホスト、CPU、メモリです。起動タスク既定名は `OhrStandaloneAutoStart` です。

手順書の図だけでは bucket 名を確定できません。`initial-install-parameters.json` の `buckets` は制包担当者の承認入力としました。MinIO client は署名 payload に同梱し、対象サーバーからダウンロードしません。PowerShell は子プロセス単位の `ExecutionPolicy Bypass` とし、機械単位の設定を変更しません。ファイアウォール補助処理は今回の自動導入対象に含めません。

PostgreSQL 公式仕様では `CREATE DATABASE ... TEMPLATE` は database level ACL と設定を複製しません。初期導入で安全に使用できる条件を所有者、接続許可、接続上限、template flag、database ACL、database role setting の六項目として実行前に確認します。条件外は停止します。クローン前に接続を終了し、失敗時はアプリケーションサービスを停止してから復元します。

合成出荷物で `import-initial`、署名、`verify`、`inspect` を実行しました。証明書事前配置モードの Manifest は 10 ステップ、12 ファイルでした。三つの合成秘密値は Manifest、evidence、`payload/install` で 0 件、入れ子出荷アーカイブ内の `config.ini` だけで 1 ファイル検出されました。これは秘密値を元設定のみに保持する契約と一致します。

現在端末では Core 34 件が成功しました。Infrastructure は SQLite 関係 2 件だけが Windows アプリケーション制御 `0x800711C7` で読み込みを拒否されました。ONPREMISE asset と adapter の focused test は 5 件成功しました。正式判断には `windows-2022` CI と隔離 VM の実サービス、PostgreSQL、MinIO、起動タスク、HTTP、完全ロールバック検証が必要です。
