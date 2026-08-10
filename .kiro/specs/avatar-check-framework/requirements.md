# Requirements Document

## Project Description (Input)
現在のスクショを撮る機能を、チェックツールの確認用画像書き出し機能として移管する。アバターデータのチェックすべきポイント（UpdateWhenOffscreenなど）はチームや企業によって異なるので、ユーザー側で追加可能なチェック項目のデータ構造として汎用化する。チェック項目には修正必須（赤）、修正推奨（黄）、情報（グレーなど）の3段階にラベリングできるようにする。既存のUpdateWhenOffscreenなどの設定は修正推奨項目として最初から登録しておく。また、ユーザー側でラベリングだけ上書き変更できるような構造とする。チェックポイントの確認やスクリーンショットの書き出しはEditorWindowメニュー上で提供される。ユーザーが作成したチェックポイントはScriptableObjectなどでプロジェクトに保存され、プロジェクト内にあるものは（リモートパッケージも含め）全て取得されてEditorWindow内で利用可能となる。背景: 本パッケージのAssetImport系の変換作業は別パッケージに移管され、本パッケージの役割はUnity実装後のチェックフローに集中する。

## Requirements
<!-- Will be generated in /kiro-spec-requirements phase -->
