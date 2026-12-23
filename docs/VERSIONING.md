# 版と互換性

公開契約には CLI、ファイル、イベント ID、受入形式を含めます。SemVer 2.0.0 に従い破壊的変更は MAJOR、後方互換の機能追加は MINOR、互換修正は PATCH を上げます。接尾辞は alpha.1、beta.1、rc.1 の系列です。正式版だけ空にします。

|管理単位|定義・判定|
|---|---|
|本体|Directory.Build.props の VersionPrefix と VersionSuffix を SDK が結合。画面右上は SemVer、詳細と診断はコミットと実行アーキテクチャを併記|
|作成ツール|現在は同一ソース版で同時ビルド。別 EXE として help、ハッシュ、対応形式を記録。互換性は生成物の読取試験で判定|
|パッケージ|schemaVersion 1.0 固定。未知フィールドを拒否。minimumInstallerVersion は先行版優先順位も含めて比較|
|導入製品|productId と productVersion、必要に応じ components を照合。displayVersion は表示用|
|月次|releaseSequence は yyyy.MM.dd.revision。sourceReleaseSequence から一意に前進し、要求範囲、競合、導入済み ID を PackagePlanner で確認|
|DB|SQLite は作成 DDL、Tenant は SQL と必要オブジェクトを比較。独立したスキーマ版番号・自動移行は未実装。発行記録に DDL 差分と対象基線を残す|

1.0.0-alpha.1 は 1.0.0 未満です。初期導入の画面は最低版の書式だけを検査し、パッチの CreatePlan を呼びません。発行担当が最低版、対象、DB、OS 下限を手動照合します。

AssemblyVersion と FileVersion は基底三数値に .0 を付けます。app.manifest の assemblyIdentity は Windows 側の固定識別子です。SDK の InformationalVersion と EXE の ProductVersion は Git 取得時に SemVer+コミット ID です。Git 情報のないビルドは発行対象外です。GITHUB_RUN_NUMBER はメタデータに格納し、ローカルは未設定と表示します。APPLICATION_STARTED の数値版を維持し、APPLICATION_BUILD、診断テキスト、reports/installer-version.txt に詳細を出します。

変更時は共通 props、README、CHANGELOG を一緒に更新し、`dotnet restore --force-evaluate` でプロジェクト間の lock 差分も確認します。[CI](TESTING.md) と[発行条件](RELEASE.md)を通し、タグは v と SemVer の連結にします。
