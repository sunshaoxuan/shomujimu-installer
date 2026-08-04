# `.sjpkg` パッケージ仕様 1.1

## コンテナー

`.sjpkg` は ZIP 形式です。ルート直下は `manifest.json`、`manifest.p7s`、`payload`、`evidence` に限定します。

以前の拡張子は受信対象外です。既存資材は `庶務事務パッケージツール.exe` で `.sjpkg` として再生成し、再署名します。

## Manifest の主要フィールド

```json
{
  "schemaVersion": "1.0",
  "packageId": "00000000-0000-0000-0000-000000000000",
  "packageKind": "Initial",
  "customerId": "00000000-0000-0000-0000-000000000000",
  "environmentId": "00000000-0000-0000-0000-000000000000",
  "productId": "00000000-0000-0000-0000-000000000000",
  "productVersion": "1.5.0",
  "displayVersion": "1.5.0+20260626",
  "releaseSequence": "2026.06.26.0",
  "minimumInstallerVersion": "1.0.0",
  "target": { "minimumWindowsBuild": 20348, "architecture": "x64" },
  "requires": [],
  "conflicts": [],
  "components": [],
  "files": [],
  "steps": []
}
```

## ファイル

各 file は `path`、`sha256`、`size` を持ちます。相対パス区切りは `/` を使用し、絶対パス、空セグメント、`.`、`..`、代替データストリームを拒否します。

## ステップ

各 step は UUID、type、name、dependsOn、timeoutSeconds、maxAttempts、arguments、probe、successProbe、rollback、rollbackProbe を持ちます。`probe` は変更前の冪等性確認です。変更を伴う type は四つの検査または補償項目を必須とし、実行エンジンが実際に評価します。

対応 type は `ExtractArchive`、`ReplacePath`、`RunPowerShell`、`RunProcess`、`RunPostgreSql`、`RunOracleSql`、`ManageWindowsService`、`ManageScheduledTask`、`ConfigureFirewall`、`InstallCertificate`、`ConfigureMinio`、`HttpCheck`、`DatabaseObjectCheck`、`BusinessCheckpoint` です。

## 署名

`manifest.p7s` は `manifest.json` の detached CMS 署名です。署名後の Manifest 変更は許可しません。信頼ストア更新は既存信頼鍵で署名された専用パッケージとして配布します。

## バージョンチェーン

`requires` は package UUID と releaseSequence 範囲を指定します。候補集合から最高 releaseSequence まで一意なチェーンを作れない場合、実行を拒否します。

## 旧資材の取込

`import-initial` は `OneHrStandalone.zip` 内の install、start、stop、upgrade、起動タスク、backend、web を検査します。データ連携 SQL は Sequence、Function、Table、Extension、FDW、Schema、ForeignTable、Function 再実行、View、Procedure、初期同期の順序でインベントリ化します。

`import-patch` は SQL、`package.zip`、`web.zip` を検査します。SQL は ForeignTable、Function、Procedure、その他の順序で並べ、backend または web の片側のみのパッチを許可します。検査結果は秘密値を含まない `evidence/legacy-inspection.json` に保存します。
