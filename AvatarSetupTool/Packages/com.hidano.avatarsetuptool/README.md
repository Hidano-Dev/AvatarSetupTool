# Avatar Setup Tool

Unity 実装後のアバター品質チェックと確認用画像の書き出しを行う Editor 専用パッケージです。

## 機能

- Update When Offscreen、FBX インポータ設定、テクスチャ `maxTextureSize` のビルトインチェック
- 修正必須・修正推奨・情報の 3 段階ラベルと、チェック項目単位の上書きアセット
- ScriptableObject を使った C# 拡張チェックと、プロパティ比較によるデータ駆動チェック
- チェック結果の JSON 書き出しと、確認用画像の書き出し
- Humanoid リグを持たないプロップにも対応 (Avatar 付き Animator が無ければルート全体を 1 対象として扱い、首ボーンが無い対象は全身のみ撮影)

本パッケージは読み取り専用のチェックフローです。FBX / テクスチャのインポート設定を自動変換する機能は提供しません。必要な自動変換は移管先パッケージを導入してください。

## ユーザー拡張

公開されるチェック拡張 API は `AvatarCheckDefinition`、`CheckContext`、`CheckEvaluation`、`CheckFinding`、`CheckSeverity`、`RuleComparison`、`PropertyRuleCheck`、`CheckSeverityOverride` です。その他の実装型は内部 API です。

`AvatarCheckDefinition` を継承するチェック定義は Editor コンテキストで実装してください。単純なプロパティ検査は `PropertyRuleCheck` アセットで追加できます。

## 外部 asmdef から参照する場合

ユーザーの Editor 用 asmdef の `references` に `Hidano.AvatarSetupTool.Editor` を追加し、`includePlatforms` を `Editor` のみに設定してください。ランタイム asmdef からは参照できません。

## メニュー

- `Tools/Hidano/AvatarSetupTool/Avatar Check`
- `Assets/Avatar Setup Tool/Check Avatar...`
