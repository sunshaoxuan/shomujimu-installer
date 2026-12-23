# 開発・試験・発行

Windows x64 の Git と PowerShell 7.2 以上で main を取得し、リポジトリのルートで次を実行します。追加モジュールやコンパイルは不要です。

```powershell
pwsh -NoProfile -File ./Install-OHR.ps1 -Version
pwsh -NoProfile -File ./tests/Verify.ps1
```

Verify.ps1 は版、相対リンク、構文を確認して Test-DryRun.ps1 を呼びます。テストは専用の .work 配下で ZIP、架空の設定と SQL を作成し、終了時にテスト所有のフォルダーを片付けます。既存環境の情報は読取だけです。デバッグ時は Invoke-Request、Invoke-PhaseA、Invoke-PhaseB を追跡します。

|変更対象|更新箇所と確認|
|---|---|
|入力とメニュー|Install-OHR.ps1、Menu-Handler、strings.ja.psd1、Test-Profile。対話・非対話の一致、型、予約名、秘密値の混入を試験|
|新しい資材と形式|Test-Distribution、Test-ZipEntries、Test-Component。旧版の読取、補完 ZIP、重複・逸脱・欠落、指紋への反映を確認|
|事前確認・サービス|Get-ServerObservations と JAR 名の導出を変更。端末の照合だけとし、未接続・権限不足を区別|
|SQL・設定|PhaseA の必須列、New-Preview、PhaseB の順序を同期。SQL の全行コメント、値の境界、未設定値、事後条件を試験|
|工程・障害・再開|New-PlanStep の操作、事後条件、復旧方法を埋める。入力差、既存出力改変、中断、排他を検証。実行器は別途承認後に開発|
|試験と資料|tests/Test-DryRun.ps1 の合成入力と Assert-Result を追加。要件・設計・設定例・操作・証跡・変更履歴を更新|

## 版と配布

PowerShell 版の正本は VERSION です。互換修正、互換機能追加、非互換変更で PATCH、MINOR、MAJOR を判断します。README と CHANGELOG を同期します。製品版、配布資材の年月、DB スキーマ、旧 WPF の版は別に管理します。

Windows CI は main の push、PR、手動起動で検査し、追跡ファイルの ZIP と SHA-256 を生成、再展開後の版表示を確認します。成果物は検証用です。正式公開の自動処理はありません。

全手順実装、両 DB と実サービス、復元・再実行、署名と機密、隔離環境での受入が揃った後に 1.0.0 を判断します。承認後のみ v1.0.0 形式の日本語注釈付きタグを作り、対象コミット、日付、変更、環境、既知問題、更新と復旧手順、署名情報、配布 ZIP とハッシュを GitHub Release に記載します。
