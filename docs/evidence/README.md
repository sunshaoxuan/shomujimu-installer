# PowerShell 0.1.0 検査記録

2026-12-23、Windows Build 26300、PowerShell 7.7.0。顧客・環境コードは架空の LAB / Demo です。標準ランタイムの OneHrStandalone.zip と 20261130 の package.zip、web.zip、共通 SQL、[架空設定](../examples/lab.json)を読み取りました。DB 接続、資材展開、インストール、サービス変更、タスク登録は実施していません。

|確認|方法・証拠|結果|
|---|---|---|
|対話入口|[メニュー画面](screenshots/Menu.png)|日本語、版、Dry Run を表示|
|非対話計画|[All 画面](screenshots/All.png)|サービス候補 4 件、計画 20 件、実行 0 件、事後条件実測 0 件|
|検査再開|[Resume 画面](screenshots/Resume.png)|指紋 E09DF0725FED6273 が一致。再開後も終了値 2|
|入力差と安全性|[合成テスト](../../tests/Test-DryRun.ps1)|設定と SQL、秘密値非転記、SQL 順、再検査、改変、空 SQL、DB 名重複、ZIP 逸脱、メニュー、改行差を確認|
|実機の合否|[未完工程](../../ROADMAP.md)|今回の受入対象外|

検査の指摘は 3 件です。共通 ohr_help.sql は 0 バイト、MinIO bucket は未指定、検査端末の PATH に psql.exe がありません。別の月次製品資材に Help 関連 SQL が存在しても、初期導入用の代替可否は未確定です。

初回の再検査ではソース改行差により予覧の照合が停止しました。生成時の改行を揃えた後に再実行し、同一入力を認識することと実変更時に停止することを再確認しました。
