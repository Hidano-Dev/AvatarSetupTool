# 実装計画: check-ui-refinement

- ファイルパスはパッケージルート `AvatarSetupTool/Packages/com.hidano.avatarsetuptool/` からの相対パスで表記する
- 各サブタスクは 1 TDD サイクル (テスト作成 → 実装 → green 確認) で完結させ、全段階でコンパイルと既存 EditMode テストの成功を維持する
- Fix 系 (タスク 2〜4) は既存挙動への追加のみで進め、UI 統合 (タスク 5) までウィンドウの見た目を変えない (design Migration Strategy)

## タスク一覧

- [x] 1. 重要度別の結果表記
- [x] 1.1 状態ラベルとサマリ集計のヘルパーを実装する
  - 作成: `Editor/Checks/CheckStatusUi.cs`、テスト `Tests/Editor/Checks/CheckStatusUiTests.cs`、修正: `Editor/Checks/CheckRunner.cs`
  - `GetStatusLabel(CheckStatus, CheckSeverity)` を実装する: Passed=「合格」/ Error=「エラー」/ Failed かつ Required=「不合格」/ Failed かつ Recommended・Info=「要確認」
  - `CheckRunReport` に internal 算出プロパティ `AdvisoryFailCount` (Failed かつ AppliedSeverity != Required) を追加する。JSON レポート (`CheckReportWriter`) は変更しない
  - 完了状態: 状態 × 重要度の全組み合わせのラベルと AdvisoryFailCount の集計を検証する EditMode テストが green になる
  - _Requirements: 1.1, 1.2, 1.3, 1.4_

- [x] 1.2 ウィンドウの結果表示とサマリを新表記へ差し替える
  - 修正: `Editor/AvatarCheckWindow.cs`
  - `DrawResults` の状態表示と `DrawSummary` を `CheckStatusUi` ベースへ置換する。サマリは「修正必須 n 件 / 要確認 m 件 / 合格 p / エラー e / 全 t」形式とし、RequiredFailCount > 0 のときのみエラー配色にする
  - 完了状態: コンパイルが通り、既存の全 EditMode テストが green のまま維持される
  - _Requirements: 1.1, 1.2, 1.3_

- [x] 2. Fix 拡張ポイント (コアモデル契約)
- [x] 2.1 CheckFixContext / CheckFixResult と基底クラスの拡張を実装する
  - 作成: `Editor/Checks/CheckFix.cs`、テスト `Tests/Editor/Checks/CheckFixContractTests.cs`、修正: `Editor/Checks/AvatarCheckDefinition.cs`
  - public な `CheckFixContext` (CheckContext・CanPersistComponentEdits・RegisterComponentEdit) と `CheckFixResult` (FixedCount・Skipped、Done ファクトリ) を定義する
  - `AvatarCheckDefinition` に `virtual bool SupportsFix => false` と `virtual CheckFixResult ApplyFix(CheckFixContext)` (既定は NotSupportedException) を追加する。既存派生クラスがコード変更なしでコンパイル・動作することを保つ
  - 完了状態: 既定値・例外・CheckFixResult の不変条件を検証する EditMode テストが green になり、既存テストが全て green のまま維持される
  - _Requirements: 2.1_

- [x] 3. ビルトイン Fix の実装
- [x] 3.1 (P) UpdateWhenOffscreen の Fix を実装する
  - 修正: `Editor/Checks/UpdateWhenOffscreenCheck.cs`、テスト追加: `Tests/Editor/Checks/UpdateWhenOffscreenCheckTests.cs`
  - 再走査方式で `updateWhenOffscreen == false` の SkinnedMeshRenderer を検出し、`RegisterComponentEdit` 後に true へ設定する。`CanPersistComponentEdits == false` の場合は修正せず理由付き Skipped として報告する
  - 完了状態: Fix 後の再 Evaluate が合格になること、保存不能コンテキストで全件スキップされることを検証する EditMode テストが green になる
  - _Requirements: 2.2, 2.4, 2.6_

- [x] 3.2 (P) FBX インポータ設定の Fix を実装する
  - 修正: `Editor/Checks/FbxImportSettingsCheck.cs`、テスト追加: `Tests/Editor/Checks/FbxImportSettingsCheckIntegrationTests.cs`
  - 不適合の設定 (isReadable / animationType=Human / importBlendShapeNormals=Import) のみを ModelImporter へ適用し `SaveAndReimport` する。元 FBX を特定できない Avatar は Skipped として報告する
  - 完了状態: 最小バイナリ FBX フィクスチャで設定不適合 → Fix → 再 Evaluate 合格の統合テストが green になる
  - _Requirements: 2.2, 2.4, 2.6_

- [x] 3.3 (P) テクスチャ maxTextureSize の Fix を実装する
  - 修正: `Editor/Checks/TextureMaxSizeCheck.cs`、テスト追加: `Tests/Editor/Checks/TextureMaxSizeCheckTests.cs`
  - `TextureMaxSizeValidator.Validate` の Issue に基づき `TextureImporter.maxTextureSize` を算出値へ設定する。複数枚は `StartAssetEditing`/`StopAssetEditing` (try/finally) で束ねて再インポートする
  - 完了状態: 一時テクスチャフィクスチャで不一致 → Fix → 再 Evaluate 合格の統合テストが green になる
  - _Requirements: 2.2, 2.4_

- [x] 3.4 (P) PropertyRuleCheck の Fix (== のみ) を実装する
  - 修正: `Editor/Checks/PropertyRuleCheck.cs`、テスト追加: `Tests/Editor/Checks/PropertyRuleCheckTests.cs`
  - `comparison == Equal` のときのみ `SupportsFix` を true とし、不一致コンポーネントの `SerializedProperty` へ期待値を書き込み `ApplyModifiedProperties` する (書き込み前に `RegisterComponentEdit`)。Equal 以外は SupportsFix = false
  - 完了状態: 5 型 (bool/int/float/enum/string) の等値 Fix と、Equal 以外で SupportsFix が false であることを検証する EditMode テストが green になる
  - _Requirements: 2.2, 2.4, 2.6_

- [ ] 4. 修正セッション (対象種別ごとの保存戦略)
- [ ] 4.1 CheckFixSession を実装する
  - 作成: `Editor/Checks/CheckFixSession.cs`、テスト `Tests/Editor/Checks/CheckFixSessionTests.cs`
  - 対象種別で分岐する: シーン = そのまま + Undo 登録 / プレハブ = `LoadPrefabContents` → 修正 → `SaveAsPrefabAsset` → finally で `UnloadPrefabContents` / FBX = `TemporaryAvatarInstance` + `CanPersistComponentEdits = false`
  - 複数項目を順に実行し、項目ごとの `CheckFixResult` または例外を収集して返す (例外は項目単位で隔離し残りを継続する)
  - 完了状態: シーン対象の Undo 可能な修正、プレハブアセットへの保存反映、例外項目の隔離を検証する EditMode テストが green になる
  - _Requirements: 2.4, 2.5, 2.6, 2.7, 3.4_

- [ ] 5. ウィンドウ UI 統合 (Fix ボタン + タブ分割)
- [ ] 5.1 Fix / Fix All ボタンと修正結果通知を実装する
  - 修正: `Editor/AvatarCheckWindow.cs`
  - 失敗中かつ SupportsFix の結果行に「Fix」ボタンを表示し、押下で当該 1 項目の CheckFixSession を実行 → 完了後にチェックを自動再実行する。定義参照はカタログの ResolvedCheckItem を ID で引き、解決できない項目はボタンを出さない
  - サマリ直下に「Fix All ({n} 項目)」ボタンを表示し、対象項目数とインポータ変更が Undo 不可である旨の確認ダイアログを経て全対象を実行する。実行後は「{fixed} 件修正 / {skipped} 件スキップ」を通知し、スキップ・失敗詳細を HelpBox で表示する
  - 完了状態: コンパイルが通り既存テストが green のまま、Unity 上で Fix → 自動再チェック → 合格への遷移が確認できる
  - _Requirements: 2.3, 2.4, 2.6, 2.7, 3.1, 3.2, 3.3, 3.4_

- [ ] 5.2 チェック / 撮影のタブ分割を実装する
  - 修正: `Editor/AvatarCheckWindow.cs`
  - `WindowState` の 2 つの foldout フラグを `int selectedTab` へ置き換え、対象 ObjectField を共通ヘッダに残したまま `GUILayout.Toolbar` で「チェック」「撮影」を切り替える。チェックタブに実行/結果/JSON 書き出し、撮影タブに `CaptureSectionView` を配置する
  - タブ切り替えで `report` や撮影設定などの状態を失わず、選択タブを EditorPrefs (既存キー) へ保存・復元する
  - 完了状態: コンパイルが通り既存テストが green のまま、タブ切り替え・状態保持・再起動後の復元が Unity 上で確認できる
  - _Requirements: 4.1, 4.2, 4.3, 4.4_

- [ ] 6. 撮影範囲のマトリクス選択
- [ ] 6.1 CaptureSettings の方向マスクと移行を実装する
  - 修正: `Editor/CaptureSettings.cs`、`Editor/CaptureSectionView.cs` (LoadSettings のみ)、テスト `Tests/Editor/CaptureSettingsMigrationTests.cs`
  - `fullDirectionMask` / `faceDirectionMask` (既定 0xFF、bit 順 = Directions 配列順) と派生プロパティ (CaptureFull / CaptureFace / ViewCount / SelectedDirectionCount / IsDirectionSelected) を追加する
  - LoadSettings で読み込み前に両マスクへ番兵 -1 を設定し、読み込み後も -1 なら旧 viewMode から導出する (FullOnly → face=0 / FaceOnly → full=0 / Both → 両方 0xFF)。範囲外 bit は & 0xFF で正規化する
  - 完了状態: 旧 JSON 3 通りの移行・新 JSON の往復・正規化を検証する EditMode テストが green になる
  - _Requirements: 5.5, 6.3_

- [ ] 6.2 ModelCaptureService を選択範囲ベースへ更新する
  - 修正: `Editor/ModelCaptureService.cs`、テスト更新: `Tests/Editor/MemoryEstimateTests.cs`、`Tests/Editor/CaptureSmokeTests.cs`、テスト追加: `Tests/Editor/CaptureSelectionTests.cs`
  - 静止画/GIF ループで (ビュー, 方向) の選択を判定してスキップし、動画はビュー有効時のみ出力する。PNG 出力枚数・進捗ステップ数を選択数ベースへ変更する
  - 概算 API (`EstimateRequiredBytes` / `EstimateOutputBytes` / `EstimateCaptureSeconds`) の `CaptureViewMode` 依存を選択数ベースへ変更し、呼び出し側とテストを同時更新する。`EffectivePattern` の bothViews 判定は `CaptureFull && CaptureFace` へ置き換える
  - 完了状態: 部分選択時の PNG 枚数・概算の対応と全選択時の従来同等出力を検証する EditMode テストが green になり、既存キャプチャ系テストが更新後すべて green になる
  - _Requirements: 5.3, 5.4, 5.7_

- [ ] 6.3 撮影範囲マトリクス UI と検証を実装する
  - 修正: `Editor/CaptureSectionView.cs`
  - 撮影範囲ドロップダウンを、全身・顔 各行のマスターチェックボックス (部分選択は showMixedValue で mixed 表示) + 000〜315 の固定幅個別トグルへ置き換える。変更は既存の SaveSettings フローで保存する
  - 選択 0 件時は ValidationError で撮影開始を無効化し「撮影範囲を 1 つ以上選択してください。」を表示する。ファイル名プレビューと概算表示を選択範囲ベースへ更新する
  - 完了状態: コンパイルが通り全テスト green のまま、Unity 上でマスター/個別トグルの連動・mixed 表示・0 件無効化・デフォルト全 ON が確認できる
  - _Requirements: 5.1, 5.2, 5.5, 5.6, 5.7_

- [ ] 7. 最終検証とリリース整合
- [ ] 7.1 全体テストと CHANGELOG 更新を行う
  - 修正: `CHANGELOG.md`
  - 全 EditMode テストを実行して green を確認し、JSON レポートスキーマ・チェック項目 ID・収集/上書き機構が不変であることを確認する
  - CHANGELOG に表記変更・Fix/Fix All (読み取り専用原則の改訂)・タブ分割・撮影範囲選択 (設定自動移行を含む) を記載する
  - 完了状態: 全テスト green、CHANGELOG 更新済み、コンパイル警告なし
  - _Requirements: 1.4, 6.1, 6.2, 6.4_
