# 実装計画: avatar-check-framework

- ファイルパスはパッケージルート `AvatarSetupTool/Packages/com.hidano.avatarsetuptool/` からの相対パスで表記する
- 各サブタスクは 1 TDD サイクル (テスト作成 → 実装 → green 確認) で完結させ、全段階でコンパイルと既存 EditMode テストの成功を維持する
- 削除タスク (タスク 8) は代替機能 (タスク 7) の動作確認後にのみ着手する (design Migration Strategy: メニュー消失期間を作らない)

## タスク一覧

- [ ] 1. コアモデルと共有基盤の構築
- [x] 1.1 重要度 3 段階と検査結果の値契約を定義する
  - 作成: `Editor/Checks/CheckSeverity.cs`、`Editor/Checks/CheckEvaluation.cs`、テスト `Tests/Editor/Checks/CheckEvaluationTests.cs`
  - 修正必須・修正推奨・情報の 3 段階の重要度 (public enum) と、赤 `#E5534B` / 黄 `#D4A72C` / グレー `#8B949E` の表示色対応 (internal な UI ヘルパー) を定義する
  - 指摘対象パスと利用者向けメッセージを持つ検査指摘 (CheckFinding) と、合否 + 指摘一覧を持つ検査結果 (CheckEvaluation) を public な不変契約として定義する。不合格は 1 件以上の指摘を必須とする
  - 完了状態: 合格 (指摘なし / 情報付き)・不合格の各生成パターンと不変条件を検証する EditMode テストが green になり、Editor asmdef 内でコンパイルが通る
  - _Requirements: 1.3, 2.1, 2.3, 8.1_

- [ ] 1.2 FBX/アセットパス解決ロジックを共有ユーティリティへ抽出する
  - 作成: `Editor/AvatarSourceAssetResolver.cs`、修正: `Editor/CaptureDebugInfo.cs`
  - `CaptureDebugInfo` の private メソッド `FindModelAssetPath` / `FindAssetPath` (メッシュ多数決による元モデル特定) をロジック変更なしで internal 静的ユーティリティへ移動し、`CaptureDebugInfo` は新ユーティリティ呼び出しへ置換する
  - 撮影デバッグ出力 (debug_info.md / iTXt) の内容が不変であることを担保する (挙動不変のリファクタリング)
  - 完了状態: 既存の全 EditMode テスト (キャプチャ系含む) が変更なしで green のまま維持される
  - _Requirements: 1.4, 3.3_

- [x] 1.3 検査対象コンテキストと参照テクスチャ収集を実装する
  - 作成: `Editor/Checks/CheckContext.cs`、`Editor/Checks/AvatarTextureCollector.cs`、テスト `Tests/Editor/Checks/CheckContextTests.cs`
  - 検査対象ルート・Avatar 付き Animator 一覧・元アセットパス (シーン対象は null) を公開し、Animator からの元モデルアセット解決 (1.2 のユーティリティへ委譲) と、配下 Renderer のマテリアルが参照する全テクスチャパスの重複除去済み列挙を提供する
  - 変更系 API を一切公開せず、読み取り専用の境界を構造的に表現する
  - 完了状態: 構築済み GameObject (Animator + Renderer + マテリアル) に対しテクスチャ列挙・Avatar 列挙が期待どおり動作する EditMode テストが green になる
  - _Requirements: 1.4, 6.6_

- [x] 1.4 チェック定義の抽象基底クラス (ユーザー拡張点) を定義する
  - 作成: `Editor/Checks/AvatarCheckDefinition.cs`、テスト `Tests/Editor/Checks/AvatarCheckDefinitionTests.cs`
  - ID・表示名・説明・既定重要度 (serialized フィールド + virtual プロパティ) と抽象検査メソッド `Evaluate(CheckContext)` を持つ public 抽象 ScriptableObject を定義する。ビルトイン項目が property override で固定値を返せる構造とする
  - 公開 API 方針を確立する: 本クラスと CheckContext / CheckEvaluation / CheckFinding / CheckSeverity のみ public、他は internal 既定 (design: validate-design Minor 1)
  - 事前条件・事後条件・読み取り専用の不変条件を XML doc コメント (日本語) で明記する
  - 完了状態: テスト asmdef 側の派生クラスが継承・Evaluate 実装・任意の重要度指定を行えることを検証するテストが green になる
  - _Requirements: 1.1, 1.2, 2.2, 2.4, 5.1_

- [ ] 2. データ駆動ルールチェック (C# 不要の拡張方式)
- [x] 2.1 プロパティルールチェックの SO と評価エンジンを実装する
  - 作成: `Editor/Checks/PropertyRuleCheck.cs` (RuleComparison enum 含む)、テスト `Tests/Editor/Checks/PropertyRuleCheckTests.cs`
  - コンポーネント型名・シリアライズプロパティパス・比較演算子 (==/!=/</<=/>/>=)・期待値文字列をフィールドに持つ public な sealed SO を CreateAssetMenu 付きで定義する
  - TypeCache による型解決 → 対象配下の該当コンポーネント全件取得 → SerializedObject の読み取り専用比較 → 不一致ごとに Hierarchy パス + 実際値/期待値/演算子付きの指摘を生成する評価を実装する (ApplyModifiedProperties は呼ばない)
  - 完了状態: bool プロパティ (例: UpdateWhenOffscreen) の等値比較で合否と指摘メッセージが正しく返る EditMode テストが green になる
  - _Requirements: 9.1, 9.2, 9.3, 6.6_

- [x] 2.2 比較マトリクスと設定エラーの隔離を検証・実装する
  - 修正: `Editor/Checks/PropertyRuleCheck.cs`、テスト追加: `Tests/Editor/Checks/PropertyRuleCheckTests.cs`
  - 型サポートを確定する: bool (==/!= のみ)・int・float・enum (名前または整数値、==/!= のみ)・string (Ordinal、==/!= のみ)。大小比較は数値型のみ許可する
  - 設定不正 (型解決不能・プロパティパス不能・期待値解釈不能・非数値型への大小比較) は原因を明示した InvalidOperationException を送出する (ランナーの例外隔離で当該項目のみ Error 化される前提)
  - 完了状態: 一時 GameObject 上での「5 型 × 各演算子」の合否マトリクスと、設定不正 4 パターンの例外送出を網羅する EditMode テストが green になる
  - _Requirements: 9.2, 9.4, 9.5_

- [ ] 3. ビルトインチェック 3 系統の実装
- [x] 3.1 (P) UpdateWhenOffscreen チェックを実装する
  - 作成: `Editor/Checks/UpdateWhenOffscreenCheck.cs`、テスト `Tests/Editor/Checks/UpdateWhenOffscreenCheckTests.cs`
  - ID `com.hidano.avatarsetuptool.update-when-offscreen`・既定重要度「修正推奨」の internal sealed クラス (property override による固定値のコード定義) として実装する
  - 対象配下の全 SkinnedMeshRenderer の updateWhenOffscreen を検査し、無効なオブジェクトを Hierarchy パス + 「Update When Offscreen が無効です」の指摘で報告する
  - 完了状態: SkinnedMeshRenderer を持つ構築済み GameObject で有効/無効それぞれの合否と指摘内容を検証する EditMode テストが green になる
  - _Requirements: 3.1, 3.2, 3.5, 3.6_
  - _Boundary: UpdateWhenOffscreenCheck_

- [x] 3.2 (P) FBX インポータ設定チェックを実装する
  - 作成: `Editor/Checks/FbxImportSettingsCheck.cs`、テスト `Tests/Editor/Checks/FbxImportSettingsCheckTests.cs`
  - ID `com.hidano.avatarsetuptool.fbx-import-settings`・既定重要度「修正推奨」で、Avatar ごとに元 FBX の ModelImporter を解決し isReadable / animationType==Human / importBlendShapeNormals==Import の 3 点を検査、各違反をアセットパス + 設定名 + 現在値/期待値の個別指摘で報告する
  - 元 FBX を特定できない Avatar は「元 FBX を特定できないため検査をスキップ」の情報指摘付きで合格扱いとする。Humanoid 違反メッセージにはラベル上書きによる Generic 運用回避の案内を含める (design: validate-gap Minor 6)
  - 完了状態: シーン直組み (FBX 非由来) の対象でスキップ情報付き合格が返る EditMode テストが green になる (違反検出の統合テストは FBX フィクスチャ整備後のタスク 9.2 で追加)
  - _Requirements: 3.1, 3.3, 3.5, 3.6_
  - _Boundary: FbxImportSettingsCheck_
  - _Depends: 1.2_

- [x] 3.3 (P) テクスチャ maxTextureSize チェックを実装する
  - 作成: `Editor/Checks/TextureMaxSizeCheck.cs`、テスト `Tests/Editor/Checks/TextureMaxSizeCheckTests.cs`
  - ID `com.hidano.avatarsetuptool.texture-max-size`・既定重要度「修正推奨」で、参照テクスチャ一覧を既存 `TextureMaxSizeValidator.Validate` (無変更・progress は null) へ渡し、Issue を「maxTextureSize {現在値} → 最適値 {算出値} ({W}x{H})」形式の指摘へ変換する
  - テクスチャ 0 件の場合は情報指摘付きで合格とする
  - 完了状態: 既存 `TextureMaxSizeValidatorTests` のフィクスチャパターン (一時テクスチャを Assets へ生成・インポート・掃除) を用いて、maxTextureSize 不一致の検出と指摘メッセージを検証する統合テストが green になる
  - _Requirements: 3.1, 3.4, 3.5, 3.6, 8.5_
  - _Boundary: TextureMaxSizeCheck_

- [ ] 4. ラベル上書きと収集カタログ
- [x] 4.1 (P) 重要度ラベル上書きアセットを定義する
  - 作成: `Editor/Checks/CheckSeverityOverride.cs`、テスト `Tests/Editor/Checks/CheckSeverityOverrideTests.cs`
  - 対象チェック項目 ID と上書き重要度のみを保持する public sealed SO を CreateAssetMenu 付きで定義する。チェック定義基底を継承しない独立 SO とし、検査ロジック・識別子・表示名には構造的に干渉できないようにする
  - 完了状態: アセット作成 → ID と重要度の読み取りができ、`t:AvatarCheckDefinition` 検索に混入しないことを検証するテストが green になる
  - _Requirements: 4.1, 4.2, 4.3_
  - _Boundary: CheckSeverityOverride_
  - _Depends: 1.1_

- [x] 4.2 カタログの全件収集と壊れたアセットの除外を実装する
  - 作成: `Editor/Checks/CheckItemCatalog.cs`、テスト `Tests/Editor/Checks/CheckItemCatalogTests.cs`
  - `AssetDatabase.FindAssets` (`t:` 基底型検索、searchInFolders 未指定) で Assets + 全パッケージからチェックポイントと上書きアセットを収集する。テスト分離のため検索フォルダを限定できる internal オーバーロード (テスト用シーム) を設ける (design: validate-design Minor 3)
  - ロード失敗 (スクリプト欠落等) または ID が空の項目を除外し、アセットパス付き警告を警告一覧と Console (`[AvatarCheck]` プレフィックス) の両方へ出す
  - `AssetDatabase.FindAssets` がパッケージ内アセットを返すことの前提検証テストを最初に置く (design: Research Needed)
  - 完了状態: 一時フォルダ限定の Load で「正常アセットの包含・壊れアセットの除外と警告生成」を検証するテストが green になる。件数アサーションはフォルダ限定時のみ使用する
  - _Requirements: 5.2, 5.5_

- [ ] 4.3 ビルトイン生成と ID 重複の決定的解決を実装する
  - 修正: `Editor/Checks/CheckItemCatalog.cs`、テスト追加: `Tests/Editor/Checks/CheckItemCatalogTests.cs`
  - ビルトイン 3 項目を `ScriptableObject.CreateInstance` + `HideFlags.HideAndDontSave` でメモリ上に生成し、再 Load 時は旧カタログのビルトインインスタンスを `DestroyImmediate` で破棄してから再構築する (design: validate-design Minor 2 のインスタンス蓄積防止)
  - 「(1) ビルトイン固定順 → (2) アセットパスの Ordinal 昇順」に整列し、同一 ID は先頭 1 件のみ採用・除外分はパス付き警告とする (ビルトイン ID と同 ID のアセットは常にビルトインが勝つ)
  - 完了状態: 同一 ID アセット複数 / ビルトインと同 ID アセットの両ケースで、採用 1 件と警告の決定的な結果を検証するテストが green になり、追加作業なしでビルトイン 3 項目が一覧に含まれる
  - _Requirements: 3.1, 5.3_
  - _Depends: 3.1, 3.2, 3.3_

- [ ] 4.4 ラベル上書きの適用と競合の決定的解決を実装する
  - 修正: `Editor/Checks/CheckItemCatalog.cs`、テスト追加: `Tests/Editor/Checks/CheckItemCatalogTests.cs`
  - 適用ラベル = 「上書き (競合解決後の 1 件) ?? 既定ラベル」の解決規則で各項目の適用重要度と上書きフラグを確定する。同一対象 ID の上書きが複数ある場合はアセットパス Ordinal 昇順の先頭 1 件を適用し、無視した各アセットを警告する
  - どの項目とも一致しない上書きは「未解決の上書き」として警告する (適用しない)。カタログは Load のたびに再構築されるため、上書きアセット削除で次回 Load から既定ラベルへ自動復帰する
  - 完了状態: 競合時の決定的な 1 件適用 + 警告、未知 ID 警告、上書き削除後の既定復帰を検証するテストが green になる
  - _Requirements: 4.3, 4.4, 4.5_

- [ ] 5. 実行エンジンと一時インスタンス管理
- [ ] 5.1 アセット指定時の一時インスタンス管理を実装する
  - 作成: `Editor/Checks/TemporaryAvatarInstance.cs`、テスト `Tests/Editor/Checks/TemporaryAvatarInstanceTests.cs`
  - `EditorSceneManager.NewPreviewScene` + `PrefabUtility.InstantiatePrefab(asset, scene)` でプレハブ/FBX アセットをプレビューシーンへ展開する IDisposable クラスを実装する。開いているシーンを汚さず Dirty 化しない
  - Dispose はインスタンス破棄 → プレビューシーン Close の順で多重呼び出し安全に実行し、Create 失敗時は例外前に自己クリーンアップする
  - 完了状態: 正常系 / 検査中例外系の双方で、Dispose 後にインスタンスとプレビューシーンが残存しないことを検証する EditMode テストが green になる
  - _Requirements: 6.7_
  - _Boundary: TemporaryAvatarInstance_

- [ ] 5.2 (P) 例外隔離つき一括実行エンジンを実装する
  - 作成: `Editor/Checks/CheckRunner.cs` (CheckStatus / CheckItemResult / CheckRunReport 含む)、テスト `Tests/Editor/Checks/CheckRunnerTests.cs`
  - 解決済み項目一覧と検査コンテキストを受け取り、各項目の Evaluate を個別 try/catch で実行する。例外時は当該項目のみ Error + 例外メッセージ記録 (Debug.LogException 併用) とし残り項目を続行、null 返却も防衛的に Error 扱いとする
  - 実行日時 (UTC)・対象名・対象アセットパス・合否/エラー件数・修正必須不合格件数 (適用重要度が修正必須かつ非合格、Error 含む) を集計した不変の実行レポートを生成する
  - 完了状態: 例外送出するテスト用チェック定義を混在させ、当該項目のみ Error・残件続行・各種件数集計 (RequiredFailCount 含む) を検証するテストが green になる
  - _Requirements: 1.5, 6.2, 6.3, 6.4_
  - _Boundary: CheckRunner_
  - _Depends: 4.3_

- [ ] 6. JSON レポート書き出し
- [ ] 6.1 JSON レポートのスキーマ定義と書き出しを実装する
  - 作成: `Editor/Checks/CheckReportWriter.cs`、テスト `Tests/Editor/Checks/CheckReportWriterTests.cs`
  - schemaVersion 1 の JSON スキーマ (design 記載のフィールド構成) を `[Serializable]` internal DTO + `EditorJsonUtility.ToJson(prettyPrint)` で実装する。severity/status は小文字固定文字列、generatedAt は UTC ISO 8601、toolVersion は `PackageInfo.FindForAssembly` 取得、UTF-8 (BOM なし) で書き出す
  - 書き込み失敗は例外を捕捉して理由を返し、呼び出し側 (ウィンドウ) の他機能を妨げない契約とする
  - 完了状態: 生成 JSON を再パースし schemaVersion・メタ情報 (実行日時/対象名/件数)・severity/status 文字列・findings 構造を検証するテストが green になる
  - _Requirements: 10.1, 10.2_

- [ ] 6.2 収集→実行→レポートのエンドツーエンドを検証する
  - テスト作成: `Tests/Editor/Checks/CheckFlowIntegrationTests.cs`
  - 一時フォルダに正常チェックポイント・壊れたアセット・ラベル上書きを混在配置し、カタログ Load → ランナー実行 → JSON 書き出しの一連フローを UI なしで通す
  - 完了状態: 上書き後の適用重要度が JSON に反映され、壊れアセットの警告と残存項目の実行継続がエンドツーエンドで検証されるテストが green になる
  - _Requirements: 5.2, 5.5, 8.4_

- [ ] 7. 統合 EditorWindow (チェック + 画像書き出し)
- [ ] 7.1 (P) 撮影セクションビューを旧ウィンドウから移設する
  - 作成: `Editor/CaptureSectionView.cs` (この時点では `ModelCaptureWindow.cs` は削除しない)
  - 旧 `ModelCaptureWindow` の設定 UI (解像度・形式・回転速度・ファイル名・出力先・メモリ/時間見積もり・H.264 警告)・検証・実行・ディスク空き確認を、撮影対象を引数で受け取るビュークラスへ移設する
  - 撮影は既存 `ModelCaptureService.Capture(target, settings, progress)` の契約のみ使用し、アセット指定時もそのまま渡す (一時インスタンス生成禁止 = 二重インスタンス化回避)。撮影設定の EditorPrefs は既存キー `Hidano.AvatarSetupTool.ModelCapture.Settings` を継続使用する
  - 成功時は出力先フォルダを RevealInFinder で提示、失敗はダイアログ・キャンセルは通知で提示し、他機能の状態に影響しない
  - 完了状態: ビュークラスが対象 (シーン GameObject / Prefab / FBX アセット) を受け取って既存撮影仕様どおりに書き出せる (コンパイル + 既存キャプチャテスト green + エディタ手動確認)
  - _Requirements: 7.2, 7.3, 7.4, 7.5_
  - _Boundary: CaptureSectionView_

- [ ] 7.2 チェックウィンドウの対象指定・実行・結果表示を実装する
  - 作成: `Editor/AvatarCheckWindow.cs`
  - 上部に共通の対象指定 (ObjectField: シーン GameObject / Prefab / FBX)、チェックセクションに実行ボタン・再読み込みボタン・カタログ警告 HelpBox・サマリバー (修正必須不合格の有無と件数を最上部に明示)・重要度色 (赤/黄/グレー) 付きの項目別結果リスト (指摘展開付き) を実装する
  - 実行前検証: 対象未指定または Avatar 付き Animator なし (アセット時はインスタンス化せずアセット上で確認) の場合は実行せず HelpBox でエラー提示する。アセット指定時は一時インスタンス (5.1) を try/finally で確実に破棄して検査する
  - カタログは OnEnable・OnFocus・再読み込みボタンで再 Load し、アセットの追加・削除・変更を反映する
  - 完了状態: シーン対象とアセット対象の双方でチェック実行 → 色分き結果一覧とサマリ表示までがエディタ上で動作し、実行後のシーンに一時インスタンスの痕跡が残らない
  - _Requirements: 2.3, 5.3, 5.4, 6.2, 6.3, 6.4, 6.5, 6.6, 6.7_
  - _Depends: 4.4, 5.1, 5.2_

- [ ] 7.3 撮影セクション統合・JSON 書き出し・メニュー差し替えを行う
  - 修正: `Editor/AvatarCheckWindow.cs`
  - 撮影セクション (7.1) を折りたたみ式セクションとしてウィンドウへ組み込み、検査対象と撮影対象を常に同一とする。ウィンドウ固有状態 (セクション開閉・JSON 出力先) は新キー `Hidano.AvatarSetupTool.AvatarCheck.Window` に EditorJsonUtility で保存する
  - JSON 書き出しボタンを実装する: 直近の実行レポート保持時のみ有効 (未実行時は disabled + 「チェックを実行してください」表示)、SaveFilePanel (既定名 `{対象名}_check_{yyyyMMdd_HHmmss}.json`) → 書き出し → RevealInFinder で出力先提示
  - メニュー項目を新設する: `Tools/Hidano/AvatarSetupTool/Avatar Check` と `Assets/Avatar Setup Tool/Check Avatar...` (priority 1000、GameObject 選択時のみ有効、選択アセットを対象に設定)。旧メニューはタスク 8.3 の削除まで併存する
  - 完了状態: メニューからウィンドウを開き、対象指定 → チェック → JSON 書き出し → 画像書き出しの提出物一式フローがエディタ上で完結する
  - _Requirements: 6.1, 7.1, 7.2, 10.3, 10.4_
  - _Depends: 6.1, 7.1_

- [ ] 8. 旧機能の削除 (代替機能の動作確認後)
- [ ] 8.1 AssetImport 系ポストプロセッサと対応テストを削除する
  - 削除: `Editor/FbxSkinnedMeshPostprocessor.cs`、`Editor/FbxImportSettingsPostprocessor.cs`、`Editor/TextureImportSettingsPostprocessor.cs`、`Tests/Editor/TextureImportSettingsPostprocessorIntegrationTests.cs` (各 .meta 含む)
  - 削除前にビルトインチェック 3 系統 (タスク 3) が同観点を検査でカバーしていることを確認する (D-2: 観点の欠落なし)
  - 完了状態: インポート時の自動書き換えコードがパッケージから消え、コンパイルと残存全テストが green のまま維持される
  - _Requirements: 8.2, 8.3, 3.5_
  - _Depends: 7.3_

- [ ] 8.2 (P) 手動一括修正メニューと ApplyFixes を削除する
  - 削除: `Editor/TextureMaxSizeContextMenu.cs` (.meta 含む)、修正: `Editor/TextureMaxSizeValidator.cs`、`Tests/Editor/TextureMaxSizeValidatorTests.cs`
  - `TextureMaxSizeValidator` から `ApplyFixes` と `TextureMaxSizeFixResult` を削除し、`Validate` / `CollectTextureAssetPaths` / progress / report 型は残置する (ビルトインチェックが再利用中)。ApplyFixes 関連テストのみ削除する
  - 両者は同時に削除する (ApplyFixes の参照元は ContextMenu が唯一)
  - 完了状態: テクスチャ設定を書き換える API・メニューが消え、Validate 系テストとテクスチャチェック (3.3) のテストが green のまま維持される
  - _Requirements: 8.5_
  - _Boundary: TextureMaxSizeValidator, TextureMaxSizeContextMenu_
  - _Depends: 7.3_

- [ ] 8.3 (P) 旧モデルキャプチャウィンドウを削除する
  - 削除: `Editor/ModelCaptureWindow.cs` (.meta 含む)
  - 統合ウィンドウ (7.3) のメニューと撮影セクションが動作していることを確認した上で削除し、旧メニュー 2 箇所 (`.../Model Capture`・`Assets/.../Capture Model Images...`) を消失させる
  - 完了状態: メニューには新統合ウィンドウの導線のみが残り、撮影機能 (7.1) が退行なく利用できる
  - _Requirements: 7.1_
  - _Boundary: ModelCaptureWindow_
  - _Depends: 7.3_

- [ ] 9. FBX テストフィクスチャと FBX チェック統合テスト
- [ ] 9.1 (P) 最小バイナリ FBX フィクスチャを整備する 【Research】
  - 作成: `Tests/Editor/Fixtures/` 配下に数 KB 級の最小バイナリ FBX (単一キューブ、Generic リグで可) + .meta
  - (a) DCC ツールからの最小エクスポート、(b) 既知の最小バイナリ FBX サンプル利用のいずれかで作成し、Unity 6000.3 でインポート可能なことを実機確認する (design: validate-gap Minor 4 の Research タスク)
  - Humanoid 合格系テスト用のボーン付きフィクスチャは初版では必須としない (違反検出側を優先)
  - 完了状態: フィクスチャ FBX がリポジトリにコミットされ、テストコードから Assets 一時フォルダへコピー → インポートできることが確認される
  - _Requirements: 8.4_
  - _Boundary: Tests/Fixtures_

- [ ] 9.2 FBX インポータ設定チェックの統合テストを追加する
  - テスト作成: `Tests/Editor/Checks/FbxImportSettingsCheckIntegrationTests.cs`
  - 旧統合テストの「Assets へコピー → インポート → 検証 → 掃除」パターンを踏襲し、フィクスチャ FBX の ModelImporter 設定を変えて isReadable / animationType (Humanoid でない) / importBlendShapeNormals の各違反検出と指摘メッセージ (Generic 運用の案内含む) を検証する
  - 完了状態: 3 設定それぞれの違反検出を網羅する EditMode 統合テストが green になる
  - _Requirements: 3.3, 3.6, 8.4_
  - _Depends: 3.2, 9.1_

- [ ] 10. 最終検証とリリース整合
  - 修正: `CHANGELOG.md`、`README.md` (パッケージルート)
  - 全 EditMode テストスイートを実行し、新規・既存の全テストが green であること、削除済みシンボル (ポストプロセッサ・ContextMenu・ApplyFixes・ModelCaptureWindow) への参照が残っていないことを確認する
  - public API が方針どおり最小 (基底クラス・コンテキスト・結果契約・重要度・比較演算子・PropertyRuleCheck・CheckSeverityOverride のみ) であることを確認し、README に外部 asmdef からの参照方法 (references への追加・includePlatforms=Editor) を記載する
  - CHANGELOG に「本バージョンから FBX/テクスチャの自動変換は行われない。移管先パッケージ導入までは手動設定 + チェック項目での検出になる」旨の告知を明記する (design Migration Strategy / D-2 リスク吸収)
  - 完了状態: コンパイルエラーなし・全 EditMode テスト green・CHANGELOG/README 更新済みの状態で 1 リリース内の「新フレームワーク追加 + 旧機能削除」が完結する
  - _Requirements: 8.1, 8.2, 8.3, 8.4, 8.5_

## 要件カバレッジ

| 要件 | 対応タスク |
|------|-----------|
| 1.1–1.4 | 1.1, 1.2, 1.3, 1.4 |
| 1.5 | 5.2 |
| 2.1–2.4 | 1.1, 1.4, 7.2 |
| 3.1–3.6 | 3.1, 3.2, 3.3, 4.3, 8.1, 9.2 |
| 4.1–4.5 | 4.1, 4.4 |
| 5.1–5.5 | 1.4, 2.1, 4.2, 4.3, 4.4, 6.2, 7.2 |
| 6.1–6.7 | 5.1, 5.2, 7.2, 7.3, 1.3 |
| 7.1–7.5 | 7.1, 7.3, 8.3 |
| 8.1–8.5 | 1.1, 8.1, 8.2, 6.2, 9.1, 10 |
| 9.1–9.5 | 2.1, 2.2 |
| 10.1–10.4 | 6.1, 7.3 |
