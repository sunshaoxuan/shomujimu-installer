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

正式表示名称を「庶務事務システムインストーラー」へ統一します。WPF のウィンドウタイトル、Automation 名、ヘッダー、フッター、診断レポート、README、要求、運用、アーキテクチャ、変更履歴を対象とします。CI、既存の運用スクリプト、配布物参照との互換性を維持するため、実行ファイル名と内部 assembly 名は `PHRInstaller` を維持します。
