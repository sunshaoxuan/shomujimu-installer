# `.phrpkg` パッケージ仕様 1.0

## コンテナー

`.phrpkg` は ZIP 形式です。ルート直下は `manifest.json`、`manifest.p7s`、`payload`、`evidence` に限定します。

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

各 step は UUID、type、name、dependsOn、timeoutSeconds、maxAttempts、arguments、probe、rollback、rollbackProbe を持ちます。変更を伴う type は rollback を必須とします。

対応 type は `ExtractArchive`、`ReplacePath`、`RunPowerShell`、`RunProcess`、`RunPostgreSql`、`RunOracleSql`、`ManageWindowsService`、`ManageScheduledTask`、`ConfigureFirewall`、`InstallCertificate`、`ConfigureMinio`、`HttpCheck`、`DatabaseObjectCheck`、`BusinessCheckpoint` です。

## 署名

`manifest.p7s` は `manifest.json` の detached CMS 署名です。署名後の Manifest 変更は許可しません。信頼ストア更新は既存信頼鍵で署名された専用パッケージとして配布します。

## バージョンチェーン

`requires` は package UUID と releaseSequence 範囲を指定します。候補集合から最高 releaseSequence まで一意なチェーンを作れない場合、実行を拒否します。
