# Technical Design Document: check-ui-refinement

## Overview

**Purpose**: 実機検証フィードバックに基づき、統合チェックウィンドウの (1) 重要度別の結果表記、(2) チェック項目単位の Fix / 全体 Fix All、(3) チェック/撮影のタブ分割、(4) 撮影範囲のマトリクス選択 (全身/顔 × 8 方向) を実装する。

**Users**: アバターセットアップ作業者が、チェック → ワンクリック修正 → 再チェック → 必要カットのみ撮影、という短い往復で作業を完結できるようになる。

**Impact**: `avatar-check-framework` が確立した「読み取り専用チェックフロー」の原則を、**ユーザーの明示操作時に限り修正を許可する**形に改訂する (requirements D-2)。チェックの実行 (`Evaluate`) は引き続き読み取り専用。JSON レポートスキーマ・チェック項目 ID・収集/上書き機構は不変。

### Goals

- 失敗表記を重要度で出し分ける (Required=不合格 / Recommended・Info=要確認) — UI のみ、JSON 契約不変
- `AvatarCheckDefinition` に後方互換な自動修正拡張ポイントを追加し、ビルトイン 3 系統 + `PropertyRuleCheck` (== のみ) が実装する
- 項目 Fix・全体 Fix All → 自動再チェックのフローを `AvatarCheckWindow` に統合する
- ウィンドウをタブ 2 枚 (チェック / 撮影) に再構成する (対象指定は共通ヘッダ)
- `CaptureSettings` をビュー別 8bit 方向マスクへ拡張し、撮影ループ・概算・ファイル名・検証を選択範囲ベースへ更新する

### Non-Goals

- チェック実行エンジン・カタログ収集・JSON スキーマの変更
- 撮影コアロジック (構図計算・タイル分割・エンコード) の変更 — 選択された (ビュー, 方向) のスキップのみ
- ユーザー派生チェッククラスへの Fix 実装義務付け (既定 = 修正非対応で従来どおり動作)
- 指摘 1 件単位の部分 Fix (Fix はチェック項目単位、requirements D-3)

## Boundary Commitments

### This Spec Owns

- `AvatarCheckWindow` の UI 構成 (タブ・サマリ・状態ラベル・Fix/Fix All ボタン・修正結果通知)
- `AvatarCheckDefinition` の Fix 拡張ポイントと `CheckFixContext` / `CheckFixResult` の契約
- ビルトイン 3 系統 + `PropertyRuleCheck` の Fix 実装
- 修正セッション (シーン / プレハブ / FBX の対象種別に応じた保存戦略) の実装
- `CaptureSettings` の方向マスク拡張・移行と、`CaptureSectionView` のマトリクス UI
- `ModelCaptureService` の撮影ループ・概算・ファイル名規則の選択範囲対応

### Out of Boundary

- `CheckRunner` / `CheckItemCatalog` / `CheckSeverityOverride` / `CheckReportWriter` の契約 (サマリ用の internal 集計プロパティ追加を除き不変)
- `TextureMaxSizeCalculator` / `TextureHeaderReader` / `AvatarSourceAssetResolver` のロジック
- 撮影の構図 (`ViewSpec`)・タイル分割・スーパーサンプリング・各エンコーダ

### Allowed Dependencies

- Unity 6000.3 Editor API のみ。新規パッケージ依存を追加しない
- 追加で使用する既存 API: `Undo.RecordObject`、`PrefabUtility.LoadPrefabContents` / `SaveAsPrefabAsset` / `UnloadPrefabContents`、`AssetImporter.SaveAndReimport`、`AssetDatabase.StartAssetEditing` / `StopAssetEditing`、`EditorGUI.showMixedValue`、`GUILayout.Toolbar`
- 依存方向は avatar-check-framework 設計を踏襲: コアモデル → 定義 → カタログ → ランナー → レポート → UI。Fix 契約はコアモデル層 (`CheckFixContext` / `CheckFixResult`) に置き、修正セッションは UI 層 (`CheckFixSession`) に置く

### Revalidation Triggers

- `AvatarCheckDefinition` の public シグネチャ変更 (ユーザー継承コードが破壊される) — 本 spec は **追加のみ** (virtual 既定実装付き) を許可する
- JSON レポート schemaVersion の変更 (禁止。変更が必要になったら要件から再検討)
- `CaptureSettings` の既存フィールドの削除・型変更 (EditorPrefs 移行が壊れる)

## Architecture

### Architecture Pattern & Boundary Map

```mermaid
graph TB
    subgraph UI
        Window[AvatarCheckWindow<br/>タブ + Fix UI]
        CaptureSection[CaptureSectionView<br/>マトリクス選択]
        FixSession[CheckFixSession<br/>対象種別ごとの保存戦略]
    end
    subgraph CoreModel[Core Model 追加分]
        FixContext[CheckFixContext]
        FixResult[CheckFixResult]
    end
    subgraph Definitions
        Base[AvatarCheckDefinition<br/>+ SupportsFix / ApplyFix]
        Builtin[Builtin Checks x3<br/>+ Fix 実装]
        PropertyRule[PropertyRuleCheck<br/>+ Fix 実装 == のみ]
    end
    subgraph Capture
        Settings[CaptureSettings<br/>+ 方向マスク]
        Service[ModelCaptureService<br/>選択範囲スキップ]
    end

    Window --> FixSession
    FixSession --> Base
    FixSession --> FixContext
    Base --> FixContext
    Base --> FixResult
    Builtin --> Base
    PropertyRule --> Base
    Window --> CaptureSection
    CaptureSection --> Settings
    CaptureSection --> Service
    Service --> Settings
```

## Detailed Design

### 1. 重要度別の結果表記 (Req 1)

`AvatarCheckWindow` 内のハードコード文字列を internal 静的ヘルパー `CheckStatusUi` (新規、`Editor/Checks/CheckStatusUi.cs`) に抽出してテスト可能にする。

- 状態ラベル: `GetStatusLabel(CheckStatus status, CheckSeverity severity)`
  - `Passed` → 「合格」 / `Error` → 「エラー」
  - `Failed` かつ `Required` → 「不合格」
  - `Failed` かつ `Recommended` または `Info` → 「要確認」
- サマリ: `CheckRunReport` に internal 算出プロパティ `AdvisoryFailCount` (Failed かつ AppliedSeverity != Required の件数) を追加。表示は
  `修正必須 {RequiredFailCount} 件 / 要確認 {AdvisoryFailCount} 件 / 合格 {PassedCount} / エラー {ErrorCount} / 全 {TotalCount}`
  で、`RequiredFailCount > 0` のときのみ `MessageType.Error`、それ以外は `Info`。
- `CheckReportWriter` (JSON) は一切変更しない。status 値は passed/failed/error のまま (Req 1.4, 6.1)。

### 2. Fix 拡張ポイント (Req 2)

#### コアモデル契約 (public、`Editor/Checks/CheckFix.cs`)

```csharp
/// <summary>自動修正の実行対象と保存戦略を提供するコンテキスト。</summary>
public sealed class CheckFixContext
{
    public CheckContext Context { get; }              // 修正対象 (シーン root / prefab contents root / 一時インスタンス)
    public bool CanPersistComponentEdits { get; }     // シーン・プレハブ = true、FBX アセット = false
    public void RegisterComponentEdit(UnityEngine.Object target); // 変更前に呼ぶ。シーン: Undo 登録、プレハブ: Dirty 化
}

/// <summary>自動修正 1 項目分の実行結果。</summary>
public sealed class CheckFixResult
{
    public int FixedCount { get; }                    // 修正した指摘数
    public IReadOnlyList<CheckFinding> Skipped { get; } // 保存不能などで見送った指摘 (理由付き)
    public static CheckFixResult Done(int fixedCount);
    public static CheckFixResult Done(int fixedCount, IReadOnlyList<CheckFinding> skipped);
}
```

#### `AvatarCheckDefinition` への追加 (後方互換)

```csharp
/// <summary>この項目が自動修正に対応するかどうか。既定は false。</summary>
public virtual bool SupportsFix => false;

/// <summary>検査観点を再走査し、現時点の不適合を修正する。SupportsFix が true の場合のみ呼ばれる。</summary>
public virtual CheckFixResult ApplyFix(CheckFixContext context)
    => throw new NotSupportedException(...);
```

- **再走査方式**: `ApplyFix` は直前の `CheckFinding` に依存せず、`Evaluate` と同じ列挙をやり直して不適合を検出・修正する (requirements D-3)。結果表示とアバターの実状態がずれていても安全。
- 例外はランナー同様に呼び出し側 (`CheckFixSession`) が捕捉し、当該項目の失敗として報告して残りを継続する (Req 2.7, 3.4)。

#### ビルトインの Fix 実装

| チェック | SupportsFix | 修正内容 | 保存経路 |
|---|---|---|---|
| UpdateWhenOffscreenCheck | true | `updateWhenOffscreen = true` | コンポーネント編集 (`RegisterComponentEdit`)。`CanPersistComponentEdits == false` なら全件スキップ |
| FbxImportSettingsCheck | true | `isReadable = true`・`animationType = Human`・`importBlendShapeNormals = Import` の不適合分のみ設定し `SaveAndReimport` | インポータ (対象種別に依存しない)。元 FBX 不明の Avatar はスキップ報告 |
| TextureMaxSizeCheck | true | `TextureImporter.maxTextureSize` を `TextureMaxSizeCalculator` の算出値へ設定し再インポート (複数枚は `StartAssetEditing` で束ねる) | インポータ (対象種別に依存しない) |
| PropertyRuleCheck | comparison == Equal のとき true | `SerializedProperty` に期待値を書き込み `ApplyModifiedProperties` | コンポーネント編集。Equal 以外は SupportsFix = false (一意な目標値がない) |

- FBX の `animationType = Human` 適用は Avatar 定義の再生成を伴う。Generic 運用者は従来どおりラベル上書きで本項目を情報化して Fix 対象から外す運用とし、Fix は検査の期待値をそのまま適用する (検査と修正の基準を一致させる)。

#### `CheckFixSession` (internal、UI 層)

対象種別ごとの修正コンテキスト構築と保存を一元化する:

- **シーン上の GameObject**: `CheckContext(root)` をそのまま使用。`RegisterComponentEdit` = `Undo.RecordObject` (Req 2.5)
- **プレハブアセット**: `PrefabUtility.LoadPrefabContents` で開いた root に `CheckContext(contentsRoot, assetPath)` を構築 → 修正後 `SaveAsPrefabAsset` → `UnloadPrefabContents` (成功・失敗とも finally で解放)
- **FBX アセット**: `TemporaryAvatarInstance` 上に構築し `CanPersistComponentEdits = false`。インポータ系修正のみ有効で、コンポーネント系修正は各チェックがスキップ報告する (Req 2.6)
- 1 回のセッションで複数項目 (Fix All) を順に実行し、`(項目, CheckFixResult | 例外)` のリストを返す。完了後にウィンドウが `RunChecks()` を自動実行する (Req 2.4, 3.3)

### 3. Fix / Fix All の UI (Req 2, 3)

- 結果一覧の各項目行: `Status == Failed && definition.SupportsFix` のとき「Fix」ボタンを状態ラベルの隣に表示。押下で当該 1 項目の修正セッションを実行。
- サマリ直下: 対象 (失敗中かつ修正対応) が 1 件以上あるとき「Fix All ({n} 項目)」ボタンを有効表示。押下で `EditorUtility.DisplayDialog` により対象項目数と「インポータ設定の変更は Undo できません」を明示して確認 (Req 3.2)。
- 実行後は自動再チェックし、`ShowNotification` で「{fixed} 件修正 / {skipped} 件スキップ」を通知。スキップ・失敗の詳細は `HelpBox` で次の再実行まで表示する (Req 2.6, 3.3, 3.4)。
- 結果表示には実行時の定義参照が必要になるため、`CheckItemResult` ⇔ 定義の対応を `AvatarCheckWindow` が保持する (カタログの `ResolvedCheckItem` を ID で引く。再読み込みで定義が消えた項目は Fix ボタンを非表示)。

### 4. タブ分割 (Req 4)

- `WindowState` の `checkSectionExpanded` / `captureSectionExpanded` を `int selectedTab` (0=チェック, 1=撮影) に置き換える。旧キーの JSON が残っていても `FromJsonOverwrite` で無害に無視される (EditorPrefs キーは同一のまま)。
- `OnGUI` 構成:
  1. 共通ヘッダ: 対象 ObjectField (両タブ共有、Req 4.2)
  2. `GUILayout.Toolbar(selectedTab, new[] { "チェック", "撮影" })`
  3. タブ 0: サマリ + Fix All + 実行/再読み込み + カタログ警告 + JSON 書き出し + 結果一覧
  4. タブ 1: `CaptureSectionView.OnGUI(target)`
- タブは表示の切り替えのみで、`report`・撮影設定などの状態はウィンドウ/ビューのフィールドに保持されたまま失われない (Req 4.4)。切り替え時に `SaveWindowState()` (Req 4.3)。

### 5. 撮影範囲マトリクス (Req 5, 6)

#### `CaptureSettings` の拡張

```csharp
public const int AllDirectionsMask = 0xFF;              // 8 方向すべて
public int fullDirectionMask = AllDirectionsMask;       // 全身: bit i = Directions[i] (000..315)
public int faceDirectionMask = AllDirectionsMask;       // 顔: 同上
// viewMode は旧 JSON からの移行元としてのみ残す (新規 UI からは書き換えない)

public bool CaptureFull => (fullDirectionMask & AllDirectionsMask) != 0;
public bool CaptureFace => (faceDirectionMask & AllDirectionsMask) != 0;
public int ViewCount => (CaptureFull ? 1 : 0) + (CaptureFace ? 1 : 0);
public int SelectedDirectionCount(bool face);           // ビュー別の選択方向数
public bool IsDirectionSelected(bool face, int index);
```

- 方向 bit の並びは `ModelCaptureService.Directions` の配列順 (000, 045, …, 315) と一致させ、対応を XML doc で明記する。
- **移行 (requirements D-6)**: `CaptureSectionView.LoadSettings` で `FromJsonOverwrite` の前に両マスクへ番兵値 `-1` を設定し、読み込み後も `-1` のままなら旧 JSON と判定して `viewMode` から導出する (FullOnly → face=0 / FaceOnly → full=0 / Both → 両方 0xFF)。導出後に保存すれば以後はマスクが正となる (Req 6.3)。範囲外 bit は読み込み時に `& 0xFF` で正規化する。

#### `CaptureSectionView` の UI

- 「撮影範囲」ブロック: 2 行 × (マスター + 8 方向) のトグル群。
  - 行頭マスター「全身」「顔」: `EditorGUI.showMixedValue` を部分選択時に立てた `Toggle`。クリックで当該ビューの 8 方向を一括 ON/OFF (Req 5.2)
  - 方向トグル: `000`〜`315` のラベル付きミニトグルを横並び (`ToggleLeft` / 幅固定)。ウィンドウ幅が狭い場合も 8 個 1 行を維持できる固定幅とする
- 選択 0 件 (`ViewCount == 0`) は `ValidationError` で「撮影範囲を 1 つ以上選択してください。」を返し撮影開始を無効化 (Req 5.6)
- ファイル名プレビュー・`EffectivePattern` の `bothViews` 判定は `CaptureFull && CaptureFace` に置き換える (Req 5.7)

#### `ModelCaptureService` の選択範囲対応

- 静止画/GIF ループ: `foreach (Directions)` 内でビューごとに `settings.IsDirectionSelected(face, i)` を判定してスキップ。GIF は選択方向のフレームのみで構成する (Req 5.3)
- 動画 (MP4/ProRes): ビューが有効 (`CaptureFull` / `CaptureFace`) な場合のみ出力。回転内容は不変 (Req 5.4)
- 進捗ステップ数・PNG 出力枚数を選択数 (`SelectedDirectionCount`) ベースへ変更
- 概算 (`EstimateRequiredBytes` / `EstimateOutputBytes` / `EstimateCaptureSeconds`): `CaptureViewMode` 引数を `CaptureSettings` (または ビュー数・方向数) ベースへ変更する。internal API のため呼び出し側 (`CaptureSectionView`・テスト) を同時に更新する。ピークメモリは 1 フレーム分が支配的なため主に GIF 蓄積・出力サイズ・時間の項が方向数に比例する (Req 5.7)

## Error Handling

- Fix 中の例外: 項目単位で捕捉し `Debug.LogException` + 結果リストへ記録。Fix All は継続 (Req 3.4)。プレハブセッションは finally で `UnloadPrefabContents` を保証
- プレハブ保存失敗 (`SaveAsPrefabAsset` が null / 例外): 当該セッション全体を失敗として報告し、再チェックは実行する (実状態を表示に反映するため)
- テクスチャ一括再インポートは `StartAssetEditing`/`StopAssetEditing` を try/finally で対にする
- 移行後の設定保存失敗・不正 JSON: 既存どおり既定値へフォールバック

## Testing Strategy

- **CheckStatusUiTests**: 状態 × 重要度の全組み合わせのラベル、サマリ文字列と MessageType (Req 1.1〜1.3)
- **CheckFixContractTests**: 既定 `SupportsFix == false`、未実装 `ApplyFix` の例外、`CheckFixResult` の不変条件 (Req 2.1)
- **各ビルトイン Fix テスト**: 構築済み GameObject / 一時アセットに対する修正 → 再 Evaluate で合格になること。UWO は `CanPersistComponentEdits == false` で全件スキップになること (Req 2.2, 2.6)。FBX インポータ Fix は既存の最小バイナリ FBX フィクスチャ、テクスチャ Fix は既存の一時テクスチャフィクスチャパターンを再利用
- **PropertyRuleCheckFixTests**: Equal での書き込みと型別 (bool/int/float/enum/string)、Equal 以外は `SupportsFix == false` (Req 2.2)
- **CheckFixSessionTests**: シーン対象 (Undo 登録)・プレハブ対象 (アセットへ保存)・複数項目連続実行と例外隔離 (Req 2.4, 2.5, 3.4)
- **CaptureSettingsMigrationTests**: 旧 JSON (viewMode 3 通り) からのマスク導出、新 JSON の往復、範囲外 bit の正規化 (Req 6.3)
- **CaptureSelectionTests**: 選択数と PNG 枚数・進捗・概算の対応、0 件時の検証エラー (Req 5.3, 5.6, 5.7)。既存 `MemoryEstimateTests`・`CaptureSmokeTests` は新シグネチャへ更新
- 既存全 EditMode テストが green のままであること (Req 6.1, 6.2, 6.4)

## Migration Strategy

1. Fix 拡張ポイントとビルトイン Fix (機能追加のみ、既存挙動不変) を先に実装する
2. UI 表記・タブ・Fix UI をウィンドウへ統合する
3. 撮影設定のマスク化と移行を実装し、最後に `ModelCaptureService` のループ/概算を切り替える (各段階でコンパイル + 全テスト green を維持)
4. CHANGELOG に「読み取り専用原則の改訂 (明示操作による Fix)」「撮影範囲の選択方式変更と設定自動移行」を記載する
