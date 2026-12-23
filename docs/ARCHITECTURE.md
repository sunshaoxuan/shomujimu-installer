# 設計と実行境界

```mermaid
flowchart TD
  M[日本語メニュー] --> R[Invoke-Request]
  C[CLI] --> R
  R --> L[環境別の排他と入力照合]
  L --> A[Invoke-PhaseA]
  A --> H[ZIP・SQL・設定の検査]
  H --> P[プレビュー作成と再読込]
  P --> S[検査チェックポイント]
  S -->|B / All / Resume| B[Invoke-PhaseB]
  B --> O[端末の読取と未実行の計画]
  O --> J[report.json]
  S -->|A| J
  H -->|例外| F[中断・記録]
```

|ファイル|責務|
|---|---|
|Install-OHR.ps1|引数、版表示、例外の安全な通知、終了コード|
|utils/Menu-Handler.ps1|顧客と環境の選択、パス指定。CLI と同じ処理へ渡す|
|utils/Common-Functions.ps1|入力履歴、排他、ログ、JSON の一時書込みと置換、指摘一覧|
|utils/PhaseA-Logic.ps1|Test-Profile、Test-Distribution、Register-Asset、入力指紋とプレビュー照合|
|utils/Operations.ps1|New-Preview、Get-ServerObservations、New-PlanStep。外部資材を実行しない|
|utils/PhaseB-Logic.ps1|手順順の工程、必要ファイル、事後条件、障害対応を列挙|
|resources/strings.ja.psd1|メニュー表示用の日本語文字列|

## 判断の記録

- PowerShell 優先。実際の手順を先に確定し、実行権限と成否判定を一か所に集めます。WPF 先行案は保留です。将来の画面はスクリプトの結果を読み、同じ業務処理を再実装しません。
- 検査は読み取りと専用作業先に限定します。実行フラグは提供しません。`DryRun` の明示的な無効化は拒否します。ユーザーによる変更指示が根拠です。
- 状態は環境ごとの JSON と入力指紋で管理します。追加 DB が不要で監査しやすい反面、外部操作の取引保証はありません。実適用向けの永続化は別途設計が必要です。
- 旧版の多言語メニューと完了の仮表示を見直し、日本語と未実行表示を採用しました。実測済みの静的検査と、将来実施する工程を別に記録します。
- WPF の署名検査、逆順補償、サービス停止後の DB 復元に関する知見は[保存された資料](https://github.com/sunshaoxuan/shomujimu-installer/tree/e624679/docs)に残します。現行版には適用していません。
