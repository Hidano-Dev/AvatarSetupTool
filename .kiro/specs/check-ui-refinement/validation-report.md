# 実装検証レポート: check-ui-refinement

## 概要 (PASS/FAIL per requirement)

指定された Unity EditMode 全体テストは PASS（222 件中 222 件成功、失敗 0、スキップ 0）だった。

| 要件 | 判定 | 概要 |
|---|---|---|
| Req 1 | PASS | 重要度別ラベル、サマリ集計、Required のみのエラー配色を実装。 |
| Req 2 | PASS | Fix 契約、4 系統の Fix、再チェック、保存戦略、スキップ・例外通知を実装。 |
| Req 3 | PASS | Fix All の対象数表示、確認ダイアログ、継続実行、再チェック、結果通知を実装。 |
| Req 4 | FAIL | タブ分割と状態保存は実装済みだが、撮影タブ内に対象 ObjectField が重複している。 |
| Req 5 | FAIL | マトリクス選択と撮影処理は実装済みだが、ファイル名プレビューが旧 `viewMode` に依存する。選択範囲ベースの撮影テストも不足。 |
| Req 6 | PASS | JSON・ID・カタログ／上書き契約を維持し、EditorPrefs 移行を実装。 |

## 要件カバレッジ表

判定は、実装、設計契約、タスクで要求されたテストの三点を確認した結果である。行番号は検証時点の実装ファイルに基づく。

| 要件 / 受入基準 | 実装箇所 | テスト | 判定 |
|---|---|---|---|
| Req 1.1 Required の失敗を「不合格」 | `Editor/Checks/CheckStatusUi.cs:7-18` | `Tests/Editor/Checks/CheckStatusUiTests.cs:7-31` | PASS |
| Req 1.2 Recommended/Info の失敗を「要確認」 | `Editor/Checks/CheckStatusUi.cs:15-17` | `Tests/Editor/Checks/CheckStatusUiTests.cs:19-21` | PASS |
| Req 1.3 重要度別サマリと Required のみエラー配色 | `Editor/AvatarCheckWindow.cs:354-363`, `Editor/Checks/CheckRunner.cs:73-100` | `Tests/Editor/Checks/CheckStatusUiTests.cs:33-54` | PASS |
| Req 1.4 JSON schema/status 不変 | `Editor/Checks/CheckReportWriter.cs:10-24,46-56,114-128,142-145` | `Tests/Editor/Checks/CheckReportWriterTests.cs:27-57`, `CheckFlowIntegrationTests.cs:62-72` | PASS |
| Req 2.1 基底 Fix 拡張点を既定非対応で追加 | `Editor/Checks/CheckFix.cs:8-87`, `Editor/Checks/AvatarCheckDefinition.cs:32-42` | `Tests/Editor/Checks/CheckFixContractTests.cs:9-65` | PASS |
| Req 2.2 4 系統の Fix | `Editor/Checks/UpdateWhenOffscreenCheck.cs:12-65`, `FbxImportSettingsCheck.cs:11-133`, `TextureMaxSizeCheck.cs:10-86`, `PropertyRuleCheck.cs:30-115` | 各ビルトイン Fix テスト、および `PropertyRuleCheckTests.cs:24-88` | PASS |
| Req 2.3 失敗かつ Fix 対応の項目に Fix | `Editor/AvatarCheckWindow.cs:487-493` | 専用 UI 自動テストなし（タスク上は Unity 上の確認） | PASS（実装確認） |
| Req 2.4 Fix 後に全体を再実行 | `Editor/AvatarCheckWindow.cs:422-455` | `Tests/Editor/Checks/CheckFixSessionTests.cs:13-39`、各 Fix 再評価テスト | PASS |
| Req 2.5 シーン Undo／Prefab 保存 | `Editor/Checks/CheckFixSession.cs:52-69,88-106,145-152` | 専用のシーン Undo／Prefab 保存テストは不足 | PASS（実装）／テスト不足 |
| Req 2.6 保存不能時のスキップと理由 | `Editor/Checks/CheckFixSession.cs:109-141`, 各 Fix の `CanPersistComponentEdits` 処理 | `UpdateWhenOffscreenCheckTests.cs:112-134`、各 Fix テスト | PASS |
| Req 2.7 Fix 例外を提示し他機能を継続 | `Editor/Checks/CheckFixSession.cs:120-141`, `AvatarCheckWindow.cs:432-455` | `Tests/Editor/Checks/CheckFixSessionTests.cs:13-39` | PASS |
| Req 3.1 Fix All の有効表示 | `Editor/AvatarCheckWindow.cs:365-381,388-405` | 専用 UI 自動テストなし | PASS（実装確認） |
| Req 3.2 対象数付き確認ダイアログ | `Editor/AvatarCheckWindow.cs:370-378` | 専用 UI 自動テストなし | PASS（実装確認） |
| Req 3.3 Fix All 後の再実行と件数通知 | `Editor/AvatarCheckWindow.cs:427-455` | `CheckFixSessionTests.cs:13-39` | PASS |
| Req 3.4 途中失敗後も継続して報告 | `Editor/Checks/CheckFixSession.cs:120-141` | `CheckFixSessionTests.cs:13-39` | PASS |
| Req 4.1 チェック／撮影タブへの分割 | `Editor/AvatarCheckWindow.cs:73-110,176-206` | 専用 UI 自動テストなし | PASS（実装確認） |
| Req 4.2 対象 ObjectField を共通ヘッダに配置し共有 | 共通ヘッダ `Editor/AvatarCheckWindow.cs:77-87`、重複 `Editor/CaptureSectionView.cs:42-46` | 専用 UI 自動テストなし | FAIL |
| Req 4.3 選択タブの EditorPrefs 保存・復元 | `Editor/AvatarCheckWindow.cs:245-260`, `73-97` | 専用 UI 自動テストなし | PASS（実装確認） |
| Req 4.4 タブ切替で結果・設定を保持 | `Editor/AvatarCheckWindow.cs:83-87,99-110`、`CaptureSectionView` のインスタンス保持 | 専用 UI 自動テストなし | PASS（実装確認） |
| Req 5.1 全身／顔 × 8 方向チェックボックス | `Editor/CaptureSectionView.cs:23-24,91-129` | `CaptureSettingsMigrationTests.cs:48-65` ほか全体テスト | PASS |
| Req 5.2 マスターの mixed 表示 | `Editor/CaptureSectionView.cs:101-116` | 専用 UI 自動テストなし | PASS（実装確認） |
| Req 5.3 PNG／GIF を選択組合せだけ出力 | `Editor/ModelCaptureService.cs:235-299` | `CaptureSelectionTests.cs:7-22` は概算のみ。実出力・フレーム数テスト不足 | PASS（実装）／テスト不足 |
| Req 5.4 動画は有効ビューのみ、方向選択は回転へ影響なし | `Editor/ModelCaptureService.cs:197-209,318-337,1093-1137` | `CaptureSelectionTests.cs:25-42`、全体テスト | PASS |
| Req 5.5 初期値を全方向 ON | `Editor/CaptureSettings.cs:55-61`, `CaptureSectionView.cs:181-185` | `CaptureSettingsMigrationTests.cs:32-45` | PASS |
| Req 5.6 0 件時の開始無効化・提示 | `Editor/CaptureSectionView.cs:71-86,341-352` | `CaptureSettingsMigrationTests.cs:67-79` | PASS |
| Req 5.7 選択範囲ベースの概算・ファイル名プレビュー | `Editor/CaptureSectionView.cs:294-299,320-337`, `ModelCaptureService.cs:378-412,503-548` | `CaptureSelectionTests.cs:7-42` | FAIL |
| Req 6.1 JSON schema/status 不変 | `Editor/Checks/CheckReportWriter.cs:10-24,48,101-128,142-145` | `CheckReportWriterTests.cs:27-57`, `CheckFlowIntegrationTests.cs:62-72` | PASS |
| Req 6.2 ID・ラベル上書き・収集機構不変 | `Editor/Checks/CheckItemCatalog.cs:75-167`, `CheckSeverityOverride.cs:6-16` | `CheckItemCatalogTests.cs:26-143`, `CheckSeverityOverrideTests.cs:18-55`, `CheckFlowIntegrationTests.cs:39-50` | PASS |
| Req 6.3 旧 viewMode から方向マスクへ一度だけ移行 | `Editor/CaptureSectionView.cs:145-206` | `CaptureSettingsMigrationTests.cs:32-65` | PASS |
| Req 6.4 主要ロジックを EditMode テスト可能に提供 | `CheckStatusUi`, Fix 契約／各 Fix、`CaptureSettings`、`ModelCaptureService` の internal API | 指定全体テスト 222/222 PASS | PASS |

## 契約整合性

- JSON レポート: `CheckReportWriter` の `SchemaVersion = 1`、フィールド構造、`passed/failed/error` の status 変換は維持されている。`AdvisoryFailCount` は `CheckRunReport` 内部集計に限定され、JSON DTO には追加されていない。
- チェック項目 ID: ビルトイン定義の ID は既存値のままで、Fix 対応追加による変更はない。ウィンドウ側も結果 ID からカタログ項目を解決している。
- カタログ／上書き機構: `CheckItemCatalog` の収集、重複 ID 解決、`CheckSeverityOverride` の ID 対象解決・競合処理は維持されている。
- EditorPrefs 移行: `Hidano.AvatarSetupTool.ModelCapture.Settings` を同一キーで読み込み、`fullDirectionMask`／`faceDirectionMask` に番兵値 `-1` を設定して旧 `viewMode` を一度だけ導出し、移行後に保存している。範囲外 bit も `& 0xFF` で正規化される。
- 設計境界: Fix 契約は `Editor/Checks/CheckFix.cs`、保存戦略は `CheckFixSession`、UI は `AvatarCheckWindow`／`CaptureSectionView` に分離されており、主要な依存方向は設計どおり。ただし Req 4.2 と Req 5.7 の実装ドリフトがある。

## 指摘事項

### Major

1. **Req 4.2: 撮影対象 ObjectField が重複**（LOCAL）
   - 共通ヘッダの `AvatarCheckWindow.cs:77-79` に加えて、撮影タブの `CaptureSectionView.cs:42-46` でも ObjectField を描画している。
   - 設計は対象指定をタブ外の共通ヘッダへ一元化する契約であり、撮影タブの重複表示は UI 契約違反である。

2. **Req 5.7: ファイル名プレビューが方向マスクではなく旧 `viewMode` を参照**（LOCAL）
   - `CaptureSectionView.cs:294-299` の `bothViews` はマスクから求めている一方、`viewLabel` は `settings.viewMode` から求めている。
   - 新 UI は `viewMode` を書き換えず、方向マスクを正とするため、顔のみ／全身のみの選択時にプレビューのビュー名が実際の選択状態と一致しない可能性がある。

3. **タスクで要求された選択範囲ベースの撮影テストが不足**（LOCAL）
   - `CaptureSelectionTests.cs` は出力サイズ・所要時間の 2 テストが中心で、タスク 6.2 が要求する選択方向に応じた PNG 枚数・進捗、および実際の PNG/GIF 選択出力の検証がない。

4. **タスクで要求された Fix セッションの保存戦略テストが不足**（LOCAL）
   - `CheckFixSessionTests.cs` は複数項目の継続と例外隔離を検証するが、タスク 4.1 が要求するシーン Undo 登録および Prefab 保存を検証するテストがない。

### Minor

1. **親タスク 5 が未完了のまま**（LOCAL）
   - `tasks.md:64` は `- [ ] 5. ウィンドウ UI 統合` だが、配下の 5.1／5.2 は完了になっている。実装は存在するものの、仕様の完了管理と実装状態が一致していない。

## 総合判定

**VALIDATION PASSED WITH FINDINGS**

全体テストは green で、Req 1–3、Req 6 と Fix／移行／隣接契約の主要実装は設計に整合している。一方、Req 4.2 と Req 5.7 に実装上の Major 指摘があり、タスクが要求した保存戦略・選択範囲テストにも不足があるため、無条件の PASS とはしない。

