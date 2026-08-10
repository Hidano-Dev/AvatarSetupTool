# Technical Design Document: avatar-check-framework

## Overview

**Purpose**: 本機能は、アバター品質管理者とアバターセットアップ作業者に対し、チーム・企業ごとに異なるアバターデータのチェック観点を拡張可能なチェック項目として定義・収集・実行できるフレームワークを提供する。チェック結果は 3 段階の重要度ラベル (修正必須=赤 / 修正推奨=黄 / 情報=グレー) で分類され、統合 EditorWindow 上での実行・結果表示・JSON レポート書き出し・確認用画像書き出しまでを一つのフローで完結させる。

**Users**: アバター品質管理者はチェック項目の追加 (C# 継承またはデータ駆動ルール SO)・ラベル上書き・チーム配布に利用する。アバターセットアップ作業者はセットアップ後のアバターに対するチェック実行・結果確認・提出物 (JSON + 画像) の作成に利用する。

**Impact**: 本パッケージ `com.hidano.avatarsetuptool` を「AssetImport 系の自動変換」から「Unity 実装後の読み取り専用チェックフロー」へ再構成する。既存の 3 ポストプロセッサと手動修正メニューは削除され、対応する観点はビルトインチェック項目として引き継がれる。`ModelCaptureWindow` は廃止され、撮影機能は新統合ウィンドウのセクションとして提供される (撮影ロジック `ModelCaptureService` は無変更で再利用)。

### Goals

- チェック項目の汎用データ構造 (ID・表示名・説明・重要度・検査ロジック) と、C# 継承／データ駆動ルールのハイブリッド拡張ポイントを提供する
- ビルトイン 3 系統 (UpdateWhenOffscreen・FBX インポータ設定・テクスチャ maxTextureSize) を追加作業なしで実行可能にする
- チェックポイント・ラベル上書きアセットを Assets + 全パッケージ (リモート含む) から決定的規則で収集・解決する
- 統合 EditorWindow でチェック実行・結果表示・JSON レポート・確認用画像書き出しを完結させる
- 主要ロジックを EditMode テストで検証可能にする

### Non-Goals

- AssetImport 系の自動変換の新規開発・拡張 (別パッケージへ移管)
- チェック結果に基づく自動修正 (オートフィックス)。パッケージは読み取り専用の検査に徹する
- ランタイム (ビルド同梱) 処理、CI 等エディタ外からのチェック実行基盤
- モデルキャプチャの撮影ロジック (構図・タイル分割・エンコード) の変更
- データ駆動ルールの AND/OR 論理結合 (複雑な条件は C# 継承方式へ誘導)

## Boundary Commitments

### This Spec Owns

- チェック項目のデータ構造・実行エンジン・結果 DTO (`AvatarCheckDefinition` / `CheckContext` / `CheckEvaluation` / `CheckRunner`)
- ビルトインチェック項目 3 系統の実装 (コード定義、アセット非依存)
- データ駆動ルール SO (`PropertyRuleCheck`) とラベル上書き SO (`CheckSeverityOverride`) の契約
- チェックポイント／上書きアセットの収集・重複解決・競合解決の決定的規則
- 統合 EditorWindow (`AvatarCheckWindow`) とメニュー項目、JSON レポートスキーマ
- 既存機能の整理: 3 ポストプロセッサ + 統合テスト + `TextureMaxSizeContextMenu` + `ApplyFixes` + `ModelCaptureWindow` の削除

### Out of Boundary

- `ModelCaptureService` の公開契約・撮影仕様 (`Capture(GameObject, CaptureSettings, progress)` を無変更で呼び出すのみ)
- `TextureMaxSizeCalculator` / `TextureHeaderReader` / `FbxHeaderReader` のロジック変更 (読み取り再利用のみ)
- 移管先パッケージ (自動変換系) の導入・移行手順 (リリースノートでの告知は運用課題として実装外)

### Allowed Dependencies

- Unity 6000.3 Editor API のみ (AssetDatabase・SerializedObject・EditorJsonUtility・PreviewScene 等)。**新規パッケージ依存を追加しない** (package.json の dependencies は空のまま)
- 既存 Editor asmdef 内部の再利用: `ModelCaptureService`・`CaptureSettings`・`TextureMaxSizeValidator.Validate`・`TextureMaxSizeCalculator`・`TextureHeaderReader`・`CaptureDebugInfo` (共有ユーティリティ抽出)
- 依存方向 (左からのみ参照可): コアモデル → ビルトイン/データ駆動ルール → 収集・解決 (カタログ) → 実行 (ランナー) → レポート → UI (ウィンドウ)。撮影系 (`ModelCaptureService`) は独立系統で UI からのみ参照する

### Revalidation Triggers

- `AvatarCheckDefinition` / `CheckContext` / `CheckEvaluation` の public シグネチャ変更 (ユーザー継承コードが破壊される)
- JSON レポートの schemaVersion 変更 (外部ツール連携が破壊される)
- チェック項目 ID の命名規則・ビルトイン ID の変更 (ラベル上書きアセットの参照が切れる)
- `ModelCaptureService.Capture` の契約変更 (本設計の前提: アセット直接指定対応・自己完結のプレビューシーン管理)

## Architecture

### Existing Architecture Analysis

- **単一 Editor asmdef 構成**: `Hidano.AvatarSetupTool.Editor` (includePlatforms: Editor、autoReferenced: true、依存パッケージなし)。テストは `Hidano.AvatarSetupTool.Editor.Tests` から `InternalsVisibleTo` で internal に到達する。本機能も同一 asmdef 内に実装する (8.1)
- **UI とロジックの分離パターン**: `ModelCaptureWindow` (UI) と `ModelCaptureService` (UI 非依存ロジック) の分離が確立済み。チェック機能も同様に Window とロジック層 (カタログ・ランナー・レポート) を分離する
- **`ModelCaptureService.Capture` はアセット直接指定に対応済み**: `EditorUtility.IsPersistent` 分岐で FBX/Prefab を `PreviewRenderUtility` のシーンへ自己完結でインスタンス化・破棄する。したがって撮影時は呼び出し側での一時インスタンス生成が不要 (二重インスタンス化の回避、D-10)
- **`CaptureDebugInfo` の private メソッド `FindModelAssetPath` / `FindAssetPath`**: FBX 参照元解決ロジックが private に埋まっており、ビルトイン FBX チェックが同じ解決を必要とするため、共有 internal ユーティリティへ抽出する
- **`TextureMaxSizeValidator.Validate`**: 読み取り専用の検証ロジックとして完成しており、テクスチャビルトインチェックからそのまま再利用する。`ApplyFixes` と `TextureMaxSizeContextMenu` は削除する (G-1)
- **技術的負債の解消**: 削除対象の 3 ポストプロセッサは「インポート時の自動書き換え」であり、読み取り専用チェックフローという新しい役割と両立しないため本 spec で削除する (D-2)

**Note**: `.kiro/steering/` は未整備のため、既存コードベースの規約 (命名・XML doc コメント日本語・internal 既定 + InternalsVisibleTo テスト・UI/ロジック分離) を準拠基準とした。

### Architecture Pattern & Boundary Map

```mermaid
graph TB
    subgraph UI
        Window[AvatarCheckWindow]
        CaptureSection[CaptureSectionView]
    end
    subgraph ReportLayer[Report]
        ReportWriter[CheckReportWriter]
    end
    subgraph ExecutionLayer[Execution]
        Runner[CheckRunner]
        TempInstance[TemporaryAvatarInstance]
    end
    subgraph CatalogLayer[Collection and Resolution]
        Catalog[CheckItemCatalog]
    end
    subgraph Definitions
        Builtin[Builtin Checks x3]
        PropertyRule[PropertyRuleCheck]
        Override[CheckSeverityOverride]
        UserCheck[User Derived Checks]
    end
    subgraph CoreModel[Core Model]
        Base[AvatarCheckDefinition]
        Context[CheckContext]
        Evaluation[CheckEvaluation]
        Severity[CheckSeverity]
    end
    subgraph ExistingReuse[Existing Reuse]
        CaptureService[ModelCaptureService]
        TexValidator[TextureMaxSizeValidator Validate]
        Resolver[AvatarSourceAssetResolver]
    end

    Window --> Runner
    Window --> Catalog
    Window --> ReportWriter
    Window --> CaptureSection
    CaptureSection --> CaptureService
    Runner --> TempInstance
    Runner --> Base
    Catalog --> Builtin
    Catalog --> Override
    Catalog --> UserCheck
    Catalog --> PropertyRule
    Builtin --> Base
    PropertyRule --> Base
    UserCheck --> Base
    Base --> Context
    Base --> Evaluation
    Builtin --> TexValidator
    Builtin --> Resolver
    Context --> Resolver
```

**Architecture Integration**:

- **選択パターン**: レイヤードなプラグイン型レジストリ。チェック項目 (ビルトイン=コード定義、ユーザー=アセット) を単一の基底型 `AvatarCheckDefinition` に統一し、カタログが決定的順序で収集・解決、ランナーが例外隔離つきで実行する
- **境界**: コアモデル (public、ユーザー拡張契約) と、収集・実行・UI (internal、パッケージ内部実装) を分離。public API は最小化する
- **既存パターンの維持**: UI/ロジック分離、internal 既定 + `InternalsVisibleTo`、EditorPrefs への設定永続化 (EditorJsonUtility)、日本語ユーザーメッセージ
- **新規コンポーネントの根拠**: 各コンポーネントは Requirements の 1 領域 (拡張構造 / 収集 / 実行 / レポート / UI) に 1:1 対応する
- **ビルトイン項目はアセットではなくコード定義**: `AvatarCheckDefinition` 派生の internal クラスをカタログが `ScriptableObject.CreateInstance` でメモリ上に生成する (hideFlags = HideAndDontSave)。パッケージ更新だけで項目が最新化され、.asset の同梱・GUID 管理が不要になる (3.1)

### Technology Stack

| Layer | Choice / Version | Role in Feature | Notes |
|-------|------------------|-----------------|-------|
| Editor UI | UnityEditor IMGUI (EditorWindow) | 統合ウィンドウ・結果表示・警告表示 | 既存 `ModelCaptureWindow` と同一技術。UI Toolkit へは移行しない (既存資産再利用のため) |
| 拡張データ | ScriptableObject + CreateAssetMenu | チェックポイント / ルール / 上書きアセット | ユーザー配布はアセットのみで完結 |
| 収集 | AssetDatabase.FindAssets `t:型名` | Assets + 全パッケージ (immutable / リモート含む) の全件検索 | searchInFolders 未指定で AssetDatabase 全域 (Packages 含む) が対象になる |
| 検査 | SerializedObject / SerializedProperty (読み取り専用) | データ駆動ルールのプロパティ値比較 | `ApplyModifiedProperties` を呼ばない (6.6) |
| 型解決 | UnityEditor.TypeCache | データ駆動ルールのコンポーネント型解決 | リフレクション全走査より高速・決定的 |
| 一時インスタンス | EditorSceneManager.NewPreviewScene + PrefabUtility.InstantiatePrefab(obj, scene) | アセット指定時の検査用インスタンス | 開いているシーンを汚さない・Dirty 化しない (6.7) |
| JSON | EditorJsonUtility / JsonUtility + [Serializable] DTO | レポート書き出し・設定永続化 | 新規パッケージ依存なし (D-9, validate-gap) |
| 撮影 | 既存 ModelCaptureService | 確認用画像書き出し | 公開契約無変更・アセット直接渡し (7.3) |
| テスト | Unity Test Runner (EditMode) + NUnit | 主要ロジック検証 | 既存 Tests/Editor パターンを踏襲 (8.4) |

## File Structure Plan

### Directory Structure

```
AvatarSetupTool/Packages/com.hidano.avatarsetuptool/
├── Editor/
│   ├── Checks/                            # 新設: チェックフレームワーク一式
│   │   ├── CheckSeverity.cs               # 重要度 enum + 表示色定義
│   │   ├── CheckEvaluation.cs             # CheckFinding / CheckEvaluation (検査結果契約)
│   │   ├── CheckContext.cs                # 検査対象コンテキスト (public)
│   │   ├── AvatarCheckDefinition.cs       # 抽象 SO 基底クラス (public、ユーザー継承点)
│   │   ├── PropertyRuleCheck.cs           # データ駆動ルール SO + RuleComparison enum (public)
│   │   ├── CheckSeverityOverride.cs       # ラベル上書き SO (public)
│   │   ├── UpdateWhenOffscreenCheck.cs    # ビルトイン (1) SkinnedMeshRenderer UWO
│   │   ├── FbxImportSettingsCheck.cs      # ビルトイン (2) ModelImporter 設定
│   │   ├── TextureMaxSizeCheck.cs         # ビルトイン (3) maxTextureSize 整合
│   │   ├── CheckItemCatalog.cs            # 収集 + ID 重複解決 + 上書き競合解決
│   │   ├── CheckRunner.cs                 # 実行エンジン + CheckItemResult / CheckRunReport
│   │   ├── CheckReportWriter.cs           # JSON DTO 定義とファイル書き出し
│   │   ├── TemporaryAvatarInstance.cs     # アセット指定時の一時インスタンス (IDisposable)
│   │   └── AvatarTextureCollector.cs      # アバター参照テクスチャのアセットパス列挙
│   ├── AvatarSourceAssetResolver.cs       # 新設: FBX/アセットパス解決 (CaptureDebugInfo から抽出)
│   ├── AvatarCheckWindow.cs               # 新設: 統合 EditorWindow + メニュー項目
│   └── CaptureSectionView.cs              # 新設: 撮影セクション UI (ModelCaptureWindow から移設)
└── Tests/Editor/
    ├── Checks/                            # 新設: チェック系テスト
    └── Fixtures/                          # 新設: 最小バイナリ FBX 等のテストフィクスチャ
```

### Modified Files

- `Editor/CaptureDebugInfo.cs` — private の `FindModelAssetPath` / `FindAssetPath` を削除し、新設 `AvatarSourceAssetResolver` の呼び出しへ置換 (挙動不変)
- `Editor/TextureMaxSizeValidator.cs` — `ApplyFixes` と `TextureMaxSizeFixResult` を削除。`Validate` / `CollectTextureAssetPaths` / `TextureMaxSizeProgress` / report 型は残置 (8.5)

### Deleted Files

| ファイル | 理由 |
|---------|------|
| `Editor/FbxSkinnedMeshPostprocessor.cs` | 自動変換の廃止 (D-2)。観点は `UpdateWhenOffscreenCheck` へ |
| `Editor/FbxImportSettingsPostprocessor.cs` | 同上。観点は `FbxImportSettingsCheck` へ |
| `Editor/TextureImportSettingsPostprocessor.cs` | 同上。観点は `TextureMaxSizeCheck` へ |
| `Tests/Editor/TextureImportSettingsPostprocessorIntegrationTests.cs` | 削除対象の自動変換テスト (8.3)。「Assets へコピー→インポート→検証→掃除」のパターンは新テストで再利用 |
| `Editor/TextureMaxSizeContextMenu.cs` | 手動一括修正メニューの廃止 (G-1) |
| `Editor/ModelCaptureWindow.cs` | 統合ウィンドウへ一本化 (D-3)。UI 実装は `CaptureSectionView` へ移設 |

## System Flows

### チェック実行フロー (アセット指定時)

```mermaid
sequenceDiagram
    participant User
    participant Window as AvatarCheckWindow
    participant Catalog as CheckItemCatalog
    participant Temp as TemporaryAvatarInstance
    participant Runner as CheckRunner
    participant Def as AvatarCheckDefinition

    User->>Window: 対象アセット指定 + チェック実行
    Window->>Catalog: Load
    Catalog-->>Window: 解決済み項目一覧 + 警告
    Window->>Window: 対象検証 (未指定 / Avatar Animator なし → エラー表示で中断)
    Window->>Temp: Create (プレビューシーンへインスタンス化)
    Window->>Runner: Run (項目一覧, CheckContext)
    loop 各チェック項目
        Runner->>Def: Evaluate (CheckContext)
        alt 正常終了
            Def-->>Runner: CheckEvaluation (合否 + Findings)
        else 例外送出
            Runner->>Runner: catch し Status=Error として記録・続行
        end
    end
    Runner-->>Window: CheckRunReport
    Window->>Temp: Dispose (finally で必ず破棄 + プレビューシーン Close)
    Window-->>User: 結果一覧 + サマリ表示 (赤/黄/グレー)
```

- シーン上 GameObject 指定時は `TemporaryAvatarInstance` を作らず、そのオブジェクトを `CheckContext.Root` として直接検査する (読み取り専用のため複製不要)
- 撮影は本フローと独立で、`CaptureSectionView` が対象 (アセットまたはシーンオブジェクト) をそのまま `ModelCaptureService.Capture` へ渡す。アセット指定時も呼び出し側でのインスタンス化は行わない (二重インスタンス化の回避、D-10)
- JSON 書き出しは直近の `CheckRunReport` を保持した状態でのみ有効化される (10.3)

### カタログ解決フロー (収集・重複・競合)

```mermaid
flowchart TB
    Start[カタログ構築] --> BuiltinStep[ビルトイン項目を CreateInstance で生成]
    BuiltinStep --> FindStep[FindAssets t AvatarCheckDefinition と t CheckSeverityOverride]
    FindStep --> LoadStep[各 GUID をロード]
    LoadStep --> BrokenCheck{ロード失敗 or ID 空か}
    BrokenCheck -->|はい| Exclude[除外して警告リストへ追加]
    BrokenCheck -->|いいえ| Order[決定的順序に整列 ビルトイン先頭 続いてアセットパス Ordinal 昇順]
    Order --> DupCheck{同一 ID が複数か}
    DupCheck -->|はい| KeepFirst[先頭 1 件のみ採用 残りは除外して警告]
    DupCheck -->|いいえ| OverrideStep[上書き解決]
    KeepFirst --> OverrideStep
    OverrideStep --> ConflictCheck{同一 ID への上書きが複数か}
    ConflictCheck -->|はい| PickFirst[アセットパス Ordinal 昇順の先頭 1 件を適用 残りは警告]
    ConflictCheck -->|いいえ| Apply[適用済み重要度を確定]
    PickFirst --> Apply
    Apply --> Done[項目一覧と警告一覧を返す]
```

## Requirements Traceability

| Requirement | Summary | Components | Interfaces | Flows |
|-------------|---------|------------|------------|-------|
| 1.1 | チェック項目の汎用データ構造 | AvatarCheckDefinition, CheckSeverity | `AvatarCheckDefinition` public 契約 | — |
| 1.2 | C# 継承拡張ポイント (SO 基底) | AvatarCheckDefinition | `Evaluate(CheckContext)` 抽象メソッド | — |
| 1.3 | 検査結果 (対象・合否・詳細) | CheckEvaluation, CheckFinding | `CheckEvaluation` | チェック実行フロー |
| 1.4 | 検査対象と参照アセットへの到達 | CheckContext, AvatarSourceAssetResolver, AvatarTextureCollector | `CheckContext` ヘルパー | チェック実行フロー |
| 1.5 | 例外の隔離と続行 | CheckRunner | `CheckItemResult.Status = Error` | チェック実行フロー |
| 2.1–2.2 | 3 段階重要度の定義・必須割当 | CheckSeverity, AvatarCheckDefinition | `DefaultSeverity` (enum のため常に 1 値) | — |
| 2.3 | 赤/黄/グレー配色表示 | AvatarCheckWindow, CheckSeverity | `CheckSeverityUi.Color` | — |
| 2.4 | ユーザー項目への任意ラベル指定 | AvatarCheckDefinition (serialized field) | インスペクタ編集 | — |
| 3.1 | ビルトイン同梱 (追加作業なし) | CheckItemCatalog (コード定義生成) | `CheckItemCatalog.Load` | カタログ解決フロー |
| 3.2 | UWO チェック | UpdateWhenOffscreenCheck | — | — |
| 3.3 | FBX ModelImporter チェック | FbxImportSettingsCheck, AvatarSourceAssetResolver | — | — |
| 3.4 | maxTextureSize チェック | TextureMaxSizeCheck, TextureMaxSizeValidator.Validate, AvatarTextureCollector | — | — |
| 3.5 | 変換ではなく検査として提供 | ビルトイン 3 クラス + 削除計画 | — | — |
| 3.6 | 不合格の詳細メッセージ | ビルトイン 3 クラス, CheckFinding | `CheckFinding.TargetPath / Message` | — |
| 4.1–4.2 | ID 指定のラベルのみ上書き | CheckSeverityOverride | `TargetCheckId / Severity` のみ保持 | カタログ解決フロー |
| 4.3 | 個別 SO アセット保存・適用 | CheckSeverityOverride, CheckItemCatalog | CreateAssetMenu | カタログ解決フロー |
| 4.4 | 上書き削除で既定へ復帰 | CheckItemCatalog (毎回再解決) | — | カタログ解決フロー |
| 4.5 | 競合の決定的解決と警告 | CheckItemCatalog | 警告一覧 + Console ログ | カタログ解決フロー |
| 5.1 | チェックポイントの SO 保存 | AvatarCheckDefinition, PropertyRuleCheck | CreateAssetMenu / ユーザー派生クラス | — |
| 5.2 | Assets + 全パッケージから全件収集 | CheckItemCatalog | `AssetDatabase.FindAssets` | カタログ解決フロー |
| 5.3 | ビルトインと統合して一覧・実行 | CheckItemCatalog, AvatarCheckWindow | — | — |
| 5.4 | 一覧の再読み込み | AvatarCheckWindow (再読み込みボタン + OnFocus) | — | — |
| 5.5 | 壊れたアセットの除外と警告 | CheckItemCatalog | 警告一覧 | カタログ解決フロー |
| 6.1 | 統合 EditorWindow とメニュー | AvatarCheckWindow | MenuItem 2 箇所 | — |
| 6.2 | 対象指定 (シーン / アセット) と全項目実行 | AvatarCheckWindow, CheckRunner | — | チェック実行フロー |
| 6.3–6.4 | 結果一覧・配色・サマリ | AvatarCheckWindow | — | — |
| 6.5 | 対象不正時のエラー提示 | AvatarCheckWindow | 実行前検証 | チェック実行フロー |
| 6.6 | 読み取り専用検査 | CheckContext (変更 API 非公開), SerializedObject 読み取り | — | — |
| 6.7 | 一時インスタンスの確実な破棄 | TemporaryAvatarInstance | `IDisposable` + try/finally | チェック実行フロー |
| 7.1 | 撮影機能の統合と旧 Window 廃止 | CaptureSectionView, AvatarCheckWindow, 削除計画 | — | — |
| 7.2 | シーン配置なしの撮影 | CaptureSectionView → ModelCaptureService | アセット直接渡し | — |
| 7.3 | 撮影ロジックの無変更再利用 | ModelCaptureService (無変更) | `Capture` 既存契約 | — |
| 7.4–7.5 | 出力先提示・失敗時の継続 | CaptureSectionView | `CaptureResult` | — |
| 8.1–8.2 | Editor asmdef 内・変換なし | 全コンポーネント | — | — |
| 8.3 | ポストプロセッサ削除 | 削除計画 (File Structure Plan) | — | — |
| 8.4 | EditMode テスト可能性 | Testing Strategy 全体 | — | — |
| 8.5 | 手動修正メニュー削除・Validate 再利用 | 削除計画, TextureMaxSizeCheck | — | — |
| 9.1–9.2 | データ駆動ルール SO + 比較演算子 | PropertyRuleCheck, RuleComparison | serialized フィールド契約 | — |
| 9.3 | 全該当コンポーネント比較・不一致報告 | PropertyRuleCheck | `CheckFinding` | — |
| 9.4 | 解決不能時の実行エラー化 | PropertyRuleCheck, CheckRunner | `CheckConfigurationException` | チェック実行フロー |
| 9.5 | bool/int/float/enum/string 比較 | PropertyRuleCheck | SerializedPropertyType 分岐 | — |
| 10.1–10.2 | JSON レポート (結果 + メタ情報) | CheckReportWriter | JSON スキーマ | — |
| 10.3 | 未実行時の書き出し拒否 | AvatarCheckWindow | ボタン無効化 + メッセージ | — |
| 10.4 | 出力先の提示 | AvatarCheckWindow | `EditorUtility.RevealInFinder` | — |

## Components and Interfaces

### サマリ

| Component | Layer | Intent | Req Coverage | Key Dependencies | Contracts |
|-----------|-------|--------|--------------|------------------|-----------|
| CheckSeverity / CheckSeverityUi | コアモデル | 重要度 3 段階と表示色 | 2.1, 2.3 | なし | State |
| CheckEvaluation / CheckFinding | コアモデル | 検査結果の値契約 | 1.3 | なし | State |
| CheckContext | コアモデル | 検査対象と参照アセット到達点 | 1.4, 6.6 | AvatarSourceAssetResolver (P0) | Service |
| AvatarCheckDefinition | コアモデル | チェック項目の抽象基底 (public 拡張点) | 1.1, 1.2, 2.2, 2.4, 5.1 | CheckContext (P0) | Service |
| PropertyRuleCheck | 定義 | データ駆動ルール SO | 9.1–9.5 | TypeCache (P1) | Service |
| CheckSeverityOverride | 定義 | ラベル上書き SO | 4.1–4.3 | なし | State |
| UpdateWhenOffscreenCheck | 定義 | UWO 検査 | 3.2, 3.6 | なし | — |
| FbxImportSettingsCheck | 定義 | ModelImporter 設定検査 | 3.3, 3.6 | AvatarSourceAssetResolver (P0) | — |
| TextureMaxSizeCheck | 定義 | maxTextureSize 整合検査 | 3.4, 3.6, 8.5 | TextureMaxSizeValidator (P0), AvatarTextureCollector (P0) | — |
| CheckItemCatalog | 収集・解決 | 収集 / 重複解決 / 上書き競合解決 | 3.1, 4.4, 4.5, 5.2, 5.3, 5.5 | AssetDatabase (P0) | Service |
| CheckRunner | 実行 | 例外隔離つき一括実行 | 1.5, 6.2 | CheckItemCatalog (P0) | Service |
| TemporaryAvatarInstance | 実行 | アセット指定時の一時インスタンス | 6.7 | PreviewScene API (P0) | Service |
| CheckReportWriter | レポート | JSON スキーマと書き出し | 10.1, 10.2 | EditorJsonUtility (P0) | Batch |
| AvatarCheckWindow | UI | 統合ウィンドウ・メニュー・結果表示 | 2.3, 5.4, 6.1–6.5, 7.1, 10.3, 10.4 | 全上位層 (P0) | — |
| CaptureSectionView | UI | 撮影セクション (旧 Window から移設) | 7.1, 7.2, 7.4, 7.5 | ModelCaptureService (P0) | — |
| AvatarSourceAssetResolver | 共有基盤 | FBX / アセットパス解決の共有化 | 1.4, 3.3 | AssetDatabase (P0) | Service |

### コアモデル (public API)

#### AvatarCheckDefinition

| Field | Detail |
|-------|--------|
| Intent | 全チェック項目の抽象基底 ScriptableObject。ユーザーが C# で継承する唯一の拡張点 |
| Requirements | 1.1, 1.2, 2.2, 2.4, 5.1 |

**Responsibilities & Constraints**

- ID・表示名・説明・既定重要度・検査ロジックの契約を定義する。ラベル上書きの解決はカタログの責務であり、本クラスは既定値のみを持つ (4.2)
- serialized フィールド (`id` / `displayName` / `description` / `defaultSeverity`) を既定実装とし、ビルトイン項目は property override で固定値を返す (アセット不要のコード定義を可能にする)
- ユーザー派生クラスのスクリプトは Editor コンテキスト (Assets/Editor 配下、または `Hidano.AvatarSetupTool.Editor` を参照する Editor 用 asmdef) に置く必要がある。**公開 API 化方針**: 本クラスと `CheckContext` / `CheckEvaluation` / `CheckFinding` / `CheckSeverity` / `RuleComparison`、およびユーザーがアセット作成・継承の起点とする 2 つの SO (`PropertyRuleCheck` / `CheckSeverityOverride`) のみ public とし、他はすべて internal (validate-design Minor 1 で統一)。外部 asmdef からの参照方法 (references に `Hidano.AvatarSetupTool.Editor` を追加、includePlatforms を Editor に限定) はパッケージ README に記載する (validate-gap Minor 3)

**Contracts**: Service [x]

##### Service Interface

```csharp
public abstract class AvatarCheckDefinition : ScriptableObject
{
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [SerializeField, TextArea] private string description;
    [SerializeField] private CheckSeverity defaultSeverity = CheckSeverity.Recommended;

    /// <summary>一意なチェック項目 ID。空の場合カタログから除外される (壊れたアセット扱い)。</summary>
    public virtual string CheckId => id;
    public virtual string DisplayName => displayName;
    public virtual string Description => description;
    public virtual CheckSeverity DefaultSeverity => defaultSeverity;

    /// <summary>検査を実行する。例外はランナーが捕捉し実行エラーとして記録する。</summary>
    public abstract CheckEvaluation Evaluate(CheckContext context);
}
```

- 事前条件: `context` は非 null で、`context.Avatars` に 1 体以上の Avatar 付き Animator を含む (ランナーが保証)
- 事後条件: 非 null の `CheckEvaluation` を返す (null 返却は実行エラー扱い)
- 不変条件: `Evaluate` は検査対象・アセットを変更してはならない (6.6)。ビルトイン・データ駆動ルールは実装で保証し、ユーザー実装には XML doc とドキュメントで要求する

#### CheckSeverity / CheckEvaluation / CheckFinding

**Contracts**: State [x]

```csharp
public enum CheckSeverity
{
    Required,     // 修正必須 (赤)
    Recommended,  // 修正推奨 (黄)
    Info,         // 情報 (グレー)
}

public readonly struct CheckFinding
{
    public CheckFinding(string targetPath, string message);
    /// <summary>指摘対象 (Hierarchy パスまたはアセットパス)。</summary>
    public string TargetPath { get; }
    /// <summary>利用者向けの詳細メッセージ。</summary>
    public string Message { get; }
}

public sealed class CheckEvaluation
{
    public bool Passed { get; }
    public IReadOnlyList<CheckFinding> Findings { get; }
    public static CheckEvaluation Pass();                                  // 合格
    public static CheckEvaluation Pass(IReadOnlyList<CheckFinding> notes); // 合格 + 情報メッセージ
    public static CheckEvaluation Fail(IReadOnlyList<CheckFinding> findings); // 不合格 (1 件以上必須)
}
```

- 表示色は internal `CheckSeverityUi` が enum → Color を一元定義する (Required = 赤系 `#E5534B`、Recommended = 黄系 `#D4A72C`、Info = グレー系 `#8B949E`。Pro/Light スキン双方で視認可能な値をタスクフェーズで微調整可)

#### CheckContext

| Field | Detail |
|-------|--------|
| Intent | 検査対象 (インスタンス) と参照元アセットへの読み取り専用の到達点 |
| Requirements | 1.4, 6.6 |

**Contracts**: Service [x]

##### Service Interface

```csharp
public sealed class CheckContext
{
    /// <summary>検査対象のルート GameObject (アセット指定時は一時インスタンス)。</summary>
    public GameObject Root { get; }

    /// <summary>Root 配下の Avatar 付き Animator (1 体以上)。</summary>
    public IReadOnlyList<Animator> Avatars { get; }

    /// <summary>アセット指定時の元アセットパス。シーン上の対象では null。</summary>
    public string SourceAssetPath { get; }

    /// <summary>Animator が参照する元モデルアセット (FBX 等) のパス。特定できなければ null。</summary>
    public string ResolveModelAssetPath(Animator avatar);

    /// <summary>Root 配下の Renderer のマテリアルが参照する全テクスチャのアセットパス (重複除去済み)。</summary>
    public IReadOnlyList<string> CollectReferencedTexturePaths();
}
```

- `ResolveModelAssetPath` は `AvatarSourceAssetResolver` (CaptureDebugInfo から抽出したメッシュ多数決ロジック) へ委譲。`CollectReferencedTexturePaths` は `AvatarTextureCollector` (`Material.GetTexturePropertyNames` + `AssetDatabase.GetAssetPath`) へ委譲
- 変更系 API を一切公開しないことで読み取り専用の境界を構造的に表現する (6.6)

### 定義 (ビルトイン + データ駆動 + 上書き)

#### ビルトインチェック 3 クラス (internal sealed)

| クラス | ID (固定文字列) | 既定重要度 | 検査内容 |
|--------|----------------|-----------|---------|
| UpdateWhenOffscreenCheck | `com.hidano.avatarsetuptool.update-when-offscreen` | Recommended | Root 配下の全 SkinnedMeshRenderer で `updateWhenOffscreen == true`。不合格 Finding は Hierarchy パス + 「Update When Offscreen が無効です」 |
| FbxImportSettingsCheck | `com.hidano.avatarsetuptool.fbx-import-settings` | Recommended | Avatar ごとに `ResolveModelAssetPath` で元 FBX の ModelImporter を取得し、`isReadable == true`・`animationType == Human`・`importBlendShapeNormals == Import` の 3 点を検査。各違反を個別 Finding (アセットパス + 設定名 + 現在値/期待値) で報告 |
| TextureMaxSizeCheck | `com.hidano.avatarsetuptool.texture-max-size` | Recommended | `CollectReferencedTexturePaths` の結果を `TextureMaxSizeValidator.Validate` (既存・無変更) に渡し、Issue を Finding (アセットパス + 「maxTextureSize {現在値} → 最適値 {算出値} ({W}x{H})」) へ変換 |

**Implementation Notes**

- ビルトイン ID は上記固定文字列を公開仕様とする (ラベル上書きアセットが参照するため、変更は Revalidation Trigger)
- FbxImportSettingsCheck: 元 FBX を特定できない Avatar (シーン直組みでメッシュがモデルアセット由来でない等) は、その Avatar について「元 FBX を特定できないため検査をスキップ」の情報 Finding を付けて合格扱いにする (誤検出よりスキップの明示を優先)
- Humanoid リグ違反の詳細メッセージには「Generic アバターとして運用する場合は、ラベル上書きアセット (Check Severity Override) で本項目を情報へ変更できます」の案内を含める (validate-gap Minor 6)
- TextureMaxSizeCheck はテクスチャ 0 件なら情報 Finding 付きで合格。`Validate` の progress は null (件数規模的にプログレス不要)

#### PropertyRuleCheck

| Field | Detail |
|-------|--------|
| Intent | C# 不要のデータ駆動プロパティ検査ルール SO |
| Requirements | 9.1, 9.2, 9.3, 9.4, 9.5 |

**Contracts**: Service [x] (基底の `Evaluate` を実装)

```csharp
public enum RuleComparison { Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual }

[CreateAssetMenu(menuName = "Avatar Setup Tool/Property Rule Check")]
public sealed class PropertyRuleCheck : AvatarCheckDefinition
{
    [SerializeField] private string componentTypeName; // 完全修飾名 例 "UnityEngine.SkinnedMeshRenderer"
    [SerializeField] private string propertyPath;      // SerializedProperty パス 例 "m_UpdateWhenOffscreen"
    [SerializeField] private RuleComparison comparison = RuleComparison.Equal;
    [SerializeField] private string expectedValue;     // 型に応じて解釈する文字列表現

    public override CheckEvaluation Evaluate(CheckContext context);
}
```

- **評価アルゴリズム (WHAT)**: (1) `TypeCache.GetTypesDerivedFrom<Component>()` から `FullName == componentTypeName` の型を解決 (2) `Root.GetComponentsInChildren(type, true)` の全件について `new SerializedObject(component).FindProperty(propertyPath)` を読み取り (3) `SerializedPropertyType` に応じて `expectedValue` を解釈し比較 (4) 不一致コンポーネントごとに Finding (Hierarchy パス + 実際値/期待値/演算子) を生成
- **型サポート (9.5)**: Boolean (`==`/`!=` のみ)・Integer・Float・Enum (enum 名または整数値で照合、`==`/`!=` のみ)・String (`==`/`!=` のみ、Ordinal 比較)。大小比較 (`<` 系) は Integer / Float のみ許可
- **設定エラー (9.4)**: 型解決不能・プロパティパス不能・expectedValue の解釈不能・非数値型への大小比較指定は、原因を明示した `InvalidOperationException` を送出し、ランナーの例外隔離により当該項目のみ実行エラー (Status=Error) となる
- SerializedObject は読み取りのみで `ApplyModifiedProperties` を呼ばない (6.6)
- インスペクタは初版では既定のまま (文字列入力)。型名・パスのバリデーション付きカスタムインスペクタは将来拡張とする

#### CheckSeverityOverride

| Field | Detail |
|-------|--------|
| Intent | 任意のチェック項目 ID に対する重要度ラベルのみの上書きアセット |
| Requirements | 4.1, 4.2, 4.3 |

**Contracts**: State [x]

```csharp
[CreateAssetMenu(menuName = "Avatar Setup Tool/Check Severity Override")]
public sealed class CheckSeverityOverride : ScriptableObject
{
    [SerializeField] private string targetCheckId;
    [SerializeField] private CheckSeverity severity;

    public string TargetCheckId { get; }
    public CheckSeverity Severity { get; }
}
```

- 保持するのは対象 ID と上書きラベルのみ。検査ロジック・識別子・表示名には一切干渉できない構造とする (4.2)
- `AvatarCheckDefinition` を継承しない独立 SO のため、チェック項目収集 (`t:AvatarCheckDefinition`) に混入しない

### 収集・実行・レポート (internal)

#### CheckItemCatalog

| Field | Detail |
|-------|--------|
| Intent | ビルトイン + アセットの全件収集、ID 重複解決、ラベル上書き競合解決 |
| Requirements | 3.1, 4.3, 4.4, 4.5, 5.2, 5.3, 5.5 |

**Contracts**: Service [x]

##### Service Interface

```csharp
internal sealed class ResolvedCheckItem
{
    public AvatarCheckDefinition Definition { get; }
    public CheckSeverity AppliedSeverity { get; }   // 上書き解決後の適用ラベル
    public bool SeverityOverridden { get; }
    public string SourceAssetPath { get; }          // ビルトインは null
}

internal sealed class CheckItemCatalog
{
    public IReadOnlyList<ResolvedCheckItem> Items { get; }
    public IReadOnlyList<string> Warnings { get; }  // 除外・競合の警告文 (UI 表示用)

    /// <summary>ビルトイン生成 + 全パッケージ収集 + 決定的解決を行いカタログを構築する。</summary>
    public static CheckItemCatalog Load();
}
```

- **収集 (5.2)**: `AssetDatabase.FindAssets("t:AvatarCheckDefinition")` および `AssetDatabase.FindAssets("t:CheckSeverityOverride")` を searchInFolders 未指定で実行する。これにより Assets と参照中の全パッケージ (ローカル・埋め込み・immutable なリモートパッケージ含む) が対象となる。派生型は `t:` 基底型検索に自動で含まれる
- **ビルトイン生成 (3.1)**: 3 つのビルトインクラスを `ScriptableObject.CreateInstance` でメモリ上に生成 (`hideFlags = HideFlags.HideAndDontSave`)。アセット化しない。再 Load 時 (ウィンドウの OnEnable/OnFocus/再読み込みボタン) には、旧カタログが保持するビルトインインスタンスを `Object.DestroyImmediate` で破棄してから新カタログを構築し、ドメインリロードまでのインスタンス蓄積を防ぐ (validate-design Minor 2)
- **壊れたアセットの除外 (5.5)**: GUID からのロード結果が null (スクリプト欠落等)、または `CheckId` が null/空白の項目は除外し、アセットパス付きの警告を `Warnings` へ追加する
- **ID 重複の決定的解決 (validate-gap 申し送り)**: 項目を「(1) ビルトイン (固定順) → (2) アセット (アセットパスの `StringComparer.Ordinal` 昇順)」に整列し、同一 `CheckId` は先頭 1 件のみ採用する。除外された項目はパス付き警告を出す。**帰結**: ビルトイン ID と同 ID のアセットは常にビルトインが勝ち、アセット同士の重複 (コピー作成等) はパス順で決定的に 1 件へ収束する
- **上書き競合の決定的解決 (4.5)**: 同一 `TargetCheckId` の上書きが複数ある場合、アセットパスの `StringComparer.Ordinal` 昇順で先頭 1 件を適用し、無視した各アセットを警告する。対象 ID がどの項目とも一致しない上書きは「未解決の上書き」として警告する (適用はしない)
- **既定への復帰 (4.4)**: カタログは実行・再読み込みのたびに再構築されるため、上書きアセットの削除は次回 Load で自動的に既定ラベルへ反映される
- 警告は `Warnings` (UI の HelpBox 表示用) と `Debug.LogWarning` (プレフィックス `[AvatarCheck]`) の両方へ出す

#### CheckRunner

| Field | Detail |
|-------|--------|
| Intent | 全項目の一括実行と例外隔離、実行レポートの生成 |
| Requirements | 1.5, 6.2, 6.3, 6.4 |

**Contracts**: Service [x]

##### Service Interface

```csharp
internal enum CheckStatus { Passed, Failed, Error }

internal sealed class CheckItemResult
{
    public string Id { get; }
    public string DisplayName { get; }
    public CheckSeverity AppliedSeverity { get; }
    public CheckSeverity DefaultSeverity { get; }
    public bool SeverityOverridden { get; }
    public CheckStatus Status { get; }
    public IReadOnlyList<CheckFinding> Findings { get; } // Error 時は空
    public string ErrorMessage { get; }                  // Error 時のみ非 null
}

internal sealed class CheckRunReport
{
    public DateTime TimestampUtc { get; }
    public string TargetName { get; }
    public string TargetAssetPath { get; }               // シーン対象は null
    public IReadOnlyList<CheckItemResult> Results { get; }
    public int TotalCount { get; }
    public int PassedCount { get; }
    public int FailedCount { get; }
    public int ErrorCount { get; }
    public int RequiredFailCount { get; }                // 修正必須の不合格数 (サマリ表示用)
}

internal static class CheckRunner
{
    public static CheckRunReport Run(
        IReadOnlyList<ResolvedCheckItem> items, CheckContext context);
}
```

- 各項目の `Evaluate` を個別 try/catch で包み、例外時は `Status = Error` + `ErrorMessage` (例外メッセージ) として記録し残り項目を続行する (1.5, 9.4)。例外は `Debug.LogException` にも出力し原因調査を可能にする
- `Evaluate` が null を返した場合も「null を返しました」という ErrorMessage で Error 扱いにする (防衛)
- `RequiredFailCount` は `AppliedSeverity == Required && Status != Passed` (Error 含む) の件数とし、サマリの合否判定 (6.4) の根拠にする

#### TemporaryAvatarInstance

| Field | Detail |
|-------|--------|
| Intent | プレハブ/FBX アセット指定時の検査用一時インスタンスのライフサイクル管理 |
| Requirements | 6.7 |

**Contracts**: Service [x]

```csharp
internal sealed class TemporaryAvatarInstance : System.IDisposable
{
    public GameObject Root { get; }

    /// <summary>プレビューシーンを作成しアセットをインスタンス化する。失敗時は例外前に自己クリーンアップする。</summary>
    public static TemporaryAvatarInstance Create(GameObject asset);

    /// <summary>インスタンスを破棄しプレビューシーンを閉じる (多重呼び出し安全)。</summary>
    public void Dispose();
}
```

- **方式**: `EditorSceneManager.NewPreviewScene()` で独立シーンを作成し、`PrefabUtility.InstantiatePrefab(asset, previewScene)` でその中へ展開する。開いているシーンには一切触れず、Dirty 化・Hierarchy への露出が発生しない
- `Dispose` は `DestroyImmediate(Root)` → `EditorSceneManager.ClosePreviewScene(scene)` の順で確実に実行する。ウィンドウ側は `using` / try-finally で例外時も破棄を保証する (6.7)
- 撮影 (`ModelCaptureService`) はこのクラスを使わない。アセットをそのまま `Capture` に渡す (D-10、二重インスタンス化の禁止)

#### CheckReportWriter

| Field | Detail |
|-------|--------|
| Intent | JSON レポートのスキーマ定義と書き出し |
| Requirements | 10.1, 10.2, 10.4 |

**Contracts**: Batch [x]

##### Batch / Job Contract

- Trigger: ウィンドウの「JSON レポート書き出し」操作 (直近の `CheckRunReport` 保持時のみ有効)
- Input / validation: `CheckRunReport` (非 null 保証はウィンドウ側)、出力先パス (`EditorUtility.SaveFilePanel`、既定ファイル名 `{対象名}_check_{yyyyMMdd_HHmmss}.json`)
- Output / destination: UTF-8 (BOM なし) の JSON ファイル。書き出し後 `EditorUtility.RevealInFinder` で出力先を提示 (10.4)
- Idempotency & recovery: 同一レポートの再書き出しは同一内容 (generatedAt はレポートの実行時刻由来で不変)。書き込み失敗は例外を捕捉しダイアログで理由を提示、ウィンドウの他機能は継続

**JSON スキーマ (schemaVersion 1)**:

```json
{
  "schemaVersion": 1,
  "generatedAt": "2026-08-10T12:34:56Z",
  "toolVersion": "0.9.0",
  "targetName": "MyAvatar",
  "targetAssetPath": "Assets/Models/MyAvatar.fbx",
  "totalCount": 5,
  "passedCount": 3,
  "failedCount": 1,
  "errorCount": 1,
  "requiredFailCount": 0,
  "results": [
    {
      "id": "com.hidano.avatarsetuptool.update-when-offscreen",
      "displayName": "Update When Offscreen",
      "severity": "recommended",
      "defaultSeverity": "recommended",
      "severityOverridden": false,
      "status": "failed",
      "errorMessage": "",
      "findings": [
        { "targetPath": "MyAvatar/Body", "message": "Update When Offscreen が無効です" }
      ]
    }
  ]
}
```

- **実装方針**: `[Serializable]` な internal DTO クラス群 (`CheckReportJson` / `CheckReportItemJson` / `CheckReportFindingJson`) を `EditorJsonUtility.ToJson(dto, prettyPrint: true)` で直列化する。新規パッケージ依存なし (D-9)
- enum は数値化を避けるため DTO では小文字固定文字列で持つ: severity = `"required" | "recommended" | "info"`、status = `"passed" | "failed" | "error"`
- `generatedAt` は UTC ISO 8601 (`yyyy-MM-ddTHH:mm:ssZ`)。`toolVersion` は `PackageInfo.FindForAssembly` から取得 (CaptureDebugInfo と同方式)。`targetAssetPath` はシーン対象では空文字列
- スキーマ変更時は `schemaVersion` を増分する (Revalidation Trigger)

### UI 層 (internal)

#### AvatarCheckWindow

| Field | Detail |
|-------|--------|
| Intent | チェック実行・結果表示・JSON 書き出し・撮影を統合する EditorWindow |
| Requirements | 2.3, 5.4, 6.1–6.5, 7.1, 10.3, 10.4 |

**Responsibilities & Constraints**

- **メニュー項目 (旧 2 箇所の差し替え、validate-gap Minor 5)**:
  - `Tools/Hidano/AvatarSetupTool/Avatar Check` — ウィンドウを開く (旧 `.../Model Capture` を置換)
  - `Assets/Avatar Setup Tool/Check Avatar...` (priority 1000、GameObject 選択時のみ有効) — ウィンドウを開き選択アセットを対象に設定 (旧 `.../Capture Model Images...` を置換)
- **レイアウト**: 上部に共通の対象指定 (`ObjectField`、シーン GameObject / Prefab / FBX を受け付ける) を置き、その下に「チェック」「画像書き出し」の 2 セクション (折りたたみ式 Foldout)。検査対象と撮影対象は常に同一 (7.2)
- **チェックセクション**: 実行ボタン / 再読み込みボタン (5.4) / カタログ警告の HelpBox / サマリバー (修正必須の不合格の有無と件数を最上部に明示、6.4) / 項目別の結果リスト (重要度色のアイコンまたはラベル背景 + 合否 + Finding 展開、2.3, 6.3) / JSON 書き出しボタン (未実行時は disabled + 「チェックを実行してください」表示、10.3)
- **実行前検証 (6.5)**: 対象未指定、または対象 (アセット時は一時インスタンス化前にアセット内容) に Avatar 付き Animator が存在しない場合はチェックを実行せず HelpBox でエラー提示。Animator 存在確認はアセットの場合 `GetComponentsInChildren` をアセットオブジェクト上で直接行う (インスタンス化不要の読み取り)
- **カタログ更新 (5.4)**: `OnEnable`・`OnFocus`・再読み込みボタンで `CheckItemCatalog.Load()` を再実行する
- **EditorPrefs 戦略 (validate-gap Minor 5)**: 撮影設定は既存キー `Hidano.AvatarSetupTool.ModelCapture.Settings` を継続使用する (`CaptureSettings` の形状は不変のため、既存ユーザーの設定がそのまま引き継がれる)。ウィンドウ固有状態 (セクション開閉・JSON 出力先ディレクトリ) は新キー `Hidano.AvatarSetupTool.AvatarCheck.Window` に EditorJsonUtility で保存する。`Hidano.AvatarSetupTool.ModelCapture.TimeCalibration` も不変

#### CaptureSectionView

| Field | Detail |
|-------|--------|
| Intent | 旧 ModelCaptureWindow の設定 UI・実行フローをセクションとして移設 |
| Requirements | 7.1, 7.2, 7.4, 7.5 |

**Responsibilities & Constraints**

- 旧 `ModelCaptureWindow` の描画 (解像度・形式・回転速度・ファイル名・出力先・メモリ/時間見積もり・H.264 警告)・検証・実行・ディスク空き確認のロジックを、対象フィールドを持たないビュークラスとして移設する。対象はウィンドウから引数で受け取る
- 実行は `ModelCaptureService.Capture(target, settings, progressCallback)` の既存契約のみ使用 (7.3)。対象がアセットでもそのまま渡す (7.2)
- 成功時は `EditorUtility.RevealInFinder(result.OutputDirectory)` で出力先を提示 (7.4)。失敗はダイアログ、キャンセルは通知で提示し、ウィンドウ状態 (チェック結果等) には影響しない (7.5)

### 共有基盤

#### AvatarSourceAssetResolver

| Field | Detail |
|-------|--------|
| Intent | 撮影デバッグ情報とチェックが共用する FBX / アセットパス解決 |
| Requirements | 1.4, 3.3 |

**Contracts**: Service [x]

```csharp
internal static class AvatarSourceAssetResolver
{
    /// <summary>対象のアセットパス。シーン上のオブジェクトはプレハブ原本をたどる。なければ null。</summary>
    public static string FindAssetPath(GameObject source);

    /// <summary>Animator 配下のメッシュの多数決で元モデルアセット (ModelImporter 管理) を特定する。</summary>
    public static (string Path, int MeshCount, int TotalMeshes) FindModelAssetPath(Animator animator);
}
```

- 実装は `CaptureDebugInfo` の既存 private メソッドを移動 (ロジック変更なし)。`CaptureDebugInfo` は本クラスの呼び出しへ書き換え、出力 (debug_info.md / iTXt) の内容は不変

## Data Models

### Domain Model

- **チェック項目 (集約ルート)**: `AvatarCheckDefinition`。不変条件: `CheckId` は非空かつカタログ内で一意 (一意性はカタログが決定的規則で強制)
- **ラベル上書き (独立エンティティ)**: `CheckSeverityOverride`。チェック項目とは ID 文字列による疎結合参照 (直接参照を持たないため、リモート配布項目にも適用可能、D-7)
- **実行結果 (値オブジェクト)**: `CheckRunReport` / `CheckItemResult` / `CheckFinding` はすべて不変。実行後の再解釈は行わない (レポートには実行時点の適用ラベルが固定される)
- **重要度解決の規則**: `適用ラベル = 上書きアセット (競合解決後の 1 件) ?? 既定ラベル`。解決はカタログ構築時に確定し、実行・表示・JSON はすべて `AppliedSeverity` を参照する (2.2, 4.3)

### Physical Data Model

**ScriptableObject アセット (ユーザー作成分のみディスク保存)**:

| アセット型 | 保存場所 | シリアライズ内容 |
|-----------|---------|-----------------|
| ユーザー派生チェック / PropertyRuleCheck | Assets または配布パッケージ内 | id, displayName, description, defaultSeverity (+ ルール固有: componentTypeName, propertyPath, comparison, expectedValue) |
| CheckSeverityOverride | Assets または配布パッケージ内 | targetCheckId, severity |

- ビルトイン項目はディスクに保存しない (コード定義 + メモリ上インスタンス)
- EditorPrefs: `Hidano.AvatarSetupTool.ModelCapture.Settings` (既存・撮影設定)、`Hidano.AvatarSetupTool.AvatarCheck.Window` (新規・ウィンドウ状態)、`Hidano.AvatarSetupTool.ModelCapture.TimeCalibration` (既存・不変)

### Data Contracts & Integration

- JSON レポートスキーマは CheckReportWriter の Batch Contract に定義 (schemaVersion 1)。後方互換方針: フィールド追加は非破壊 (バージョン据え置き)、意味変更・削除・リネームは schemaVersion 増分

## Error Handling

### Error Strategy

チェックフレームワークは「1 項目の失敗が全体を止めない」を原則とし、項目単位の例外隔離 (Error ステータス化) と、カタログ単位の除外 + 警告で部分的継続を保証する。ユーザー起因の状態不正は実行前に検出してアクション可能なメッセージで提示する。

### Error Categories and Responses

**ユーザーエラー (実行前検証・操作起因)**

- 検査対象未指定 / Avatar 付き Animator なし → チェック・撮影とも実行せず HelpBox でエラー提示 (6.5)。撮影は `ModelCaptureService` 側の同等チェックが二重の防衛線になる
- チェック未実行での JSON 書き出し → ボタン無効化 + 「チェックを実行してください」の常時表示 (10.3)
- データ駆動ルールの設定不正 (型名・パス・期待値・演算子と型の不整合) → 当該項目のみ Status=Error、原因 (どのフィールドが解決できないか) を ErrorMessage に明示 (9.4)

**システムエラー (実行時・環境起因)**

- チェックロジックの例外 → ランナーが捕捉し Error として記録・続行 (1.5)。`Debug.LogException` で詳細を Console に残す
- 壊れたチェックポイント / 上書きアセット → カタログから除外し、アセットパス付き警告を UI (HelpBox) と Console (`[AvatarCheck]` プレフィックス) の両方に提示、残り項目は利用継続 (5.5)
- JSON 書き出しの IO 失敗 → ダイアログで理由提示、ウィンドウの他機能は継続
- 一時インスタンス生成失敗 (アセット破損等) → プレビューシーンを閉じてからエラー提示。finally によりシーンリークしない (6.7)
- 撮影失敗 / キャンセル → `CaptureResult` の既存契約 (Error / Canceled) をダイアログ・通知で提示し、チェック機能の利用を妨げない (7.5)

**ビジネスルール警告 (決定的解決の通知)**

- ID 重複・上書き競合・未解決の上書き → 決定的規則で 1 件へ解決した上で、「どれが採用され、どれが無視されたか」をパス付きで警告する (4.5)

### Monitoring

- 本フレームワークのログはプレフィックス `[AvatarCheck]`、撮影系は既存の `[AvatarSetupTool]` を維持する。エディタ拡張のためテレメトリは持たない

## Testing Strategy

**テスト分離性の方針 (validate-design Minor 3)**: `CheckItemCatalog.Load()` は searchInFolders 未指定の全域検索であるため、テスト実行プロジェクトに存在する無関係なチェックアセットの影響を受け得る。カタログ系テストは (a) `Load(string[] searchInFolders)` の internal オーバーロード (テスト用シーム) を設けて一時フォルダに検索範囲を限定するか、(b) 全域 Load の場合は「テストが作成した特定アセットの包含・採用順序のみを検証し、総件数はアサートしない」方針とする。件数系アサーションは (a) のスコープ限定時のみ許可する。

### Unit Tests (EditMode)

1. **CheckItemCatalog — ID 重複の決定的解決**: 一時フォルダに同一 ID の SO アセットを複数作成し、アセットパス Ordinal 昇順の先頭のみ採用・警告生成を検証。ビルトインと同 ID のアセットがビルトインに敗れることも検証
2. **CheckItemCatalog — 上書き競合解決**: 同一 targetCheckId の Override を複数作成し、決定的な 1 件適用 + 警告、削除後の既定復帰 (4.4)、未知 ID への上書き警告を検証
3. **CheckRunner — 例外隔離**: 例外を送出するテスト用チェック定義を混在させ、当該項目のみ Error・残件続行・RequiredFailCount 集計を検証 (1.5, 6.4)
4. **PropertyRuleCheck — 比較マトリクス**: 一時 GameObject + コンポーネントに対し bool/int/float/enum/string × 各演算子の合否、非数値型への大小比較・型/パス解決不能時の Error 化を検証 (9.2–9.5)
5. **CheckReportWriter — スキーマ検証**: 生成 JSON を再パースし、schemaVersion・メタ情報・severity/status 文字列・findings 構造を検証 (10.1, 10.2)

### Integration Tests (EditMode)

1. **UpdateWhenOffscreenCheck**: SkinnedMeshRenderer を持つ構築済み GameObject で有効/無効の合否と Finding のパス・メッセージを検証 (3.2, 3.6)
2. **TextureMaxSizeCheck**: 既存 `TextureMaxSizeValidatorTests` のフィクスチャパターン (一時テクスチャを Assets へ生成・インポート・掃除) を用い、maxTextureSize 不一致の検出とメッセージを検証 (3.4)
3. **FbxImportSettingsCheck**: 最小バイナリ FBX フィクスチャを Assets 一時フォルダへコピー・インポートし、ModelImporter 設定 (isReadable / animationType / importBlendShapeNormals) の各違反の検出を検証 (3.3)。削除する旧統合テストの「コピー→インポート→検証→掃除」パターンを踏襲
4. **TemporaryAvatarInstance ライフサイクル**: 正常系 / Evaluate 中の例外系の双方で、Dispose 後にインスタンスとプレビューシーンが残存しないことを検証 (6.7)
5. **収集フロー**: 一時アセット (正常・壊れ・上書き) を混在させて `CheckItemCatalog.Load` → `CheckRunner.Run` → `CheckReportWriter` のエンドツーエンドを検証 (5.2, 5.5)

### Research Needed (テストフィクスチャ)

- **最小バイナリ FBX フィクスチャ (validate-gap Minor 4)**: `Tests/Editor/Fixtures/` に数 KB 級の FBX (単一キューブ、Generic リグで十分 — Humanoid 違反の検出テストにも使える) をコミットする。タスクフェーズで (a) DCC ツールからの最小エクスポート、(b) 既知の最小バイナリ FBX サンプル利用のいずれかで作成し、Unity 6000.3 でのインポート可否を実機確認する。Humanoid 合格系のテストにはボーン付きフィクスチャが追加で必要になるため、初版は「違反検出」側のテストを優先し、合格系はフィクスチャ整備状況に応じて追加する
- Unity の `Search` 系 API ではなく `AssetDatabase.FindAssets` がテスト実行時 (バッチモード含む) にパッケージ内アセットを返すことの確認テストを最初に置く (収集の前提検証)

## Migration Strategy

段階的移行は行わない (D-2: 共存期間を作らない)。1 リリース内で「新フレームワーク追加 + 旧機能削除」を完結させる。

- 削除順序の制約: `CaptureSectionView` / `AvatarCheckWindow` が動作してから `ModelCaptureWindow` を削除する (メニュー消失期間を作らない)。`TextureMaxSizeValidator.ApplyFixes` の削除は `TextureMaxSizeContextMenu` の削除と同時に行う (参照元が唯一のため)
- ロールバック: 単一パッケージバージョンの revert で完結する (データ移行なし。EditorPrefs は既存キーを破壊しない)
- 運用告知 (実装外): 「本バージョンから FBX/テクスチャの自動変換は行われない。移管先パッケージ導入までは手動設定 + チェック項目での検出になる」旨を CHANGELOG / リリースノートに明記する (D-2 リスクの吸収)
