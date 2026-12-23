# 庶務事務システムインストーラー

**PowerShell 開発版 `0.1.0`　｜　Dry Run 専用　｜　正式版なし**

庶務事務の導入手順をサーバー変更前に点検するスクリプトです。現行版は製品 ZIP、設定、SQL の静的検査と実行計画の作成まで行います。実際のインストール、DB 接続、サービスやタスクの登録、動作確認は実行しません。終了コード 0 もインストール完了を意味しません。

基準枝は `main`、起点は `20c2c92` です。Windows x64 と PowerShell 7.2 以上を使用し、独自 GUI、WPF、Excel、.NET SDK は不要です。資材を読み取る権限と専用作業先への書込み権限が必要です。管理者権限の有無は検査対象です。

## まず動かす

```powershell
pwsh -NoProfile -File ./Install-OHR.ps1 -Version
pwsh -NoProfile -File ./Install-OHR.ps1 -DryRun
```

対話メニューで「1」から顧客・環境コード、「2」から入力場所を指定し、「A」で検査・プレビュー作成、「B」で検査と計画表示、「R」で検査再開、「S」で前回結果を確認します。「Q」で終了します。

### 非対話の実行例

[入力配置](docs/CONFIGURATION.md)を確認し、下記の架空パスを手元の検証用資材に合わせてください。

```powershell
$options = @{
  CustomerName = 'LAB'
  EnvName = 'Demo'
  ConfigPath = './docs/examples/lab.json'
  Archive = 'D:/Lab/Base/OneHrStandalone.zip'
  ProductRoot = 'D:/Lab/Product'
  SqlRoot = 'D:/Lab/Sql'
  WorkRoot = './work'
}
./Install-OHR.ps1 @options -Action All -DryRun
```

履歴からの再開は `./Install-OHR.ps1 -CustomerName LAB -EnvName Demo -Action Resume -DryRun` です。設定ファイルと資材の変更時は A からやり直します。`work/LAB/Demo/report.json` の `issues`、`steps`、`installed` を照合します。

|終了値|意味|
|---|---|
|0|指定した検査の指摘なし、版表示またはメニュー終了|
|1|入力不正、再開条件不一致、読込・保存エラー等で中断|
|2|要確認事項あり。空の SQL 等を実行済みにしない|

## 実行画面

![PowerShell の実資材検査と全工程の未実行表示](docs/evidence/screenshots/All.png)

[メニュー](docs/evidence/screenshots/Menu.png) ・ [再開画面](docs/evidence/screenshots/Resume.png) ・ [実施条件と判定](docs/evidence/README.md)

## 開発する

```powershell
pwsh -NoProfile -File ./tests/Verify.ps1
```

`Install-OHR.ps1` が入口、`utils/` が検査・計画、`resources/` が日本語表示、`VERSION` がスクリプト版の正本です。`tests/` の試験は合成資材だけで実行できます。

[手順書との照合](docs/REQUIREMENTS.md) ・ [設計](docs/ARCHITECTURE.md) ・ [開発と試験](docs/DEVELOPMENT.md) ・ [運用と復旧](docs/OPERATIONS.md) ・ [文書一覧](docs/README.md) ・ [変更履歴](CHANGELOG.md) ・ [開発計画](ROADMAP.md) ・ [作業規約](AGENTS.md) ・ [機密管理](SECURITY.md)

旧 WPF 系列は [保存枝](https://github.com/sunshaoxuan/shomujimu-installer/tree/archive/wpf-e624679) で参照できます。スクリプトの正式版判断まで GUI 開発は保留します。
