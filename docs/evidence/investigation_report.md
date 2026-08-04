# 調査レポート

## 検証済み事項

1. PMDA 出荷物は OneHrStandalone、tenant と ohr SQL、データ連携 SQL、顧客導入 SQL を含みます。
2. OneHrStandalone は suite install、suite start、package upgrade、Windows 起動タスクを含みます。
3. 旧パッチツールは DB と環境バックアップ、SQL、package と web 更新、ロールバック記録を持ちます。
4. 初期導入の設定ファイルには平文接続情報が含まれ、月次パッチは通常その設定を再利用します。

## 制約

実顧客環境でのインストール、DB 復元、サービス操作は未実施です。正式完成には隔離された Windows Server 2022 検証環境が必要です。
