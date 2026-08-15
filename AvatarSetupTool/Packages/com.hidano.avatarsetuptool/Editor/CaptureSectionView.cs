using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// 統合チェックウィンドウに表示するモデル撮影セクション。
    /// 撮影対象は呼び出し元から受け取り、設定と撮影の状態は既存の EditorPrefs キーで共有する。
    /// </summary>
    public sealed class CaptureSectionView
    {
        private const string SettingsPrefsKey = "Hidano.AvatarSetupTool.ModelCapture.Settings";
        private static readonly int[] SizePresets = { 256, 512, 1024, 2048, 4096, 8192 };

        /// <summary>動画形式のドロップダウン。None は選ばせないため個別に並べる。</summary>
        private static readonly CaptureVideoFormat[] VideoFormats =
            { CaptureVideoFormat.Mp4, CaptureVideoFormat.Gif, CaptureVideoFormat.ProRes422 };
        private static readonly string[] VideoFormatLabels =
            { "MP4", "GIF (8 方向のコマ送り)", "ProRes 422 (MOV)" };
        private static readonly string[] RotationLabels =
            { "5 秒で 1 周", "10 秒で 1 周", "20 秒で 1 周", "カスタム" };
        private static readonly string[] ViewModeLabels = { "全身のみ", "顔のみ", "全部" };

        /// <summary>
        /// 方向トグルの表示ラベル。index は ModelCaptureService.Directions (000〜315) と対応し、
        /// カメラ固定・モデル yaw 回転の配置からモデル自身の向きで表す (ファイル名は従来どおり度数)。
        /// </summary>
        private static readonly GUIContent[] DirectionLabels =
        {
            new GUIContent("正面", "ファイル名: 000"),
            new GUIContent("左前", "ファイル名: 045"),
            new GUIContent("左", "ファイル名: 090"),
            new GUIContent("左後", "ファイル名: 135"),
            new GUIContent("背面", "ファイル名: 180"),
            new GUIContent("右後", "ファイル名: 225"),
            new GUIContent("右", "ファイル名: 270"),
            new GUIContent("右前", "ファイル名: 315"),
        };
        private const float DirectionToggleWidth = 48f;

        /// <summary>EditorGUI.indentLevel 1 段分の字下げ幅 (px)。</summary>
        private const float IndentWidth = 15f;

        private CaptureSettings settings = new CaptureSettings();
        private bool customImageSize;
        private bool customVideoSize;
        private Vector2 scroll;
        private FileNamePatternUndoProxy patternUndoProxy;

        /// <summary>
        /// 次の描画でファイル名 TextField のフォーカスを外すフラグ。
        /// フォーカス中の TextField は編集セッションの文字列を表示し続けるため、
        /// 外部からの値変更 (ワイルドカード追加や Undo) を反映するにはフォーカス解除が必要。
        /// </summary>
        private bool clearFileNameFocus;

        /// <summary>
        /// ワイルドカード追加を Unity の Undo 履歴に載せるためのプロキシ。
        /// 設定本体 (<see cref="CaptureSettings"/>) は UnityEngine.Object ではなく
        /// Undo.RecordObject に渡せないため、パターン文字列だけをこれに写して記録する。
        /// </summary>
        private sealed class FileNamePatternUndoProxy : ScriptableObject
        {
            public string pattern;
        }

        /// <summary>OnGUI の外 (Undo 通知など) から呼び出し元ウィンドウの再描画を要求する。</summary>
        private readonly Action repaintRequested;

        public CaptureSectionView(Action repaintRequested = null)
        {
            this.repaintRequested = repaintRequested;
            LoadSettings();
            patternUndoProxy = ScriptableObject.CreateInstance<FileNamePatternUndoProxy>();
            patternUndoProxy.hideFlags = HideFlags.HideAndDontSave;
            patternUndoProxy.pattern = settings.fileNamePattern;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
        }

        /// <summary>Undo 購読とプロキシを破棄する。ウィンドウの OnDisable から呼ぶ。</summary>
        public void Dispose()
        {
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            if (patternUndoProxy != null)
            {
                UnityEngine.Object.DestroyImmediate(patternUndoProxy);
                patternUndoProxy = null;
            }
        }

        private void OnUndoRedoPerformed()
        {
            if (patternUndoProxy == null || patternUndoProxy.pattern == settings.fileNamePattern)
            {
                return;
            }

            settings.fileNamePattern = patternUndoProxy.pattern;
            SaveSettings();
            clearFileNameFocus = true;
            repaintRequested?.Invoke();
        }

        /// <summary>撮影セクションを描画する。対象は一時インスタンス化せずそのまま撮影サービスへ渡す。</summary>
        public void OnGUI(GameObject target)
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.Space();
            DrawStillOutput();
            DrawVideoOutput();
            DrawH264LimitWarning();
            DrawDebugInfoOutput();

            DrawFileName();
            DrawOutputRoot();
            settings.take = Mathf.Max(1, EditorGUILayout.IntField(
                new GUIContent("テイク番号", "撮影が成功すると +1 されます"), settings.take));

            if (EditorGUI.EndChangeCheck())
            {
                SaveSettings();
            }

            DrawMemoryEstimate();
            EditorGUILayout.Space();
            var error = ValidationError(target);
            using (new EditorGUI.DisabledScope(error != null))
            {
                if (GUILayout.Button("撮影開始", GUILayout.Height(32f)))
                {
                    Run(target);
                    GUIUtility.ExitGUI();
                }
            }

            if (error != null)
            {
                EditorGUILayout.HelpBox(error, MessageType.Info);
            }

            EditorGUILayout.EndScrollView();
        }

        /// <summary>
        /// 撮影範囲 (全身 / 顔 × 8 方向) のマトリクス。静止画のグループに属し、
        /// 静止画が無効なら全体をグレーアウトする (選択自体は動画の本数にも適用される)。
        /// GIF は方向選択をフレームとして使うため、GIF を出力する間も操作できるようにする。
        /// </summary>
        private void DrawCaptureRangeMatrix()
        {
            var used = settings.exportStillImages || settings.VideoFormat == CaptureVideoFormat.Gif;
            using (new EditorGUI.DisabledScope(!used))
            {
                EditorGUILayout.LabelField(
                    new GUIContent("撮影範囲", "全身 / 顔の選択は動画にも適用されます"));
                DrawDirectionRow("全身", false);
                DrawDirectionRow("顔", true);
            }
        }

        private void DrawDirectionRow(string label, bool face)
        {
            var mask = (face ? settings.faceDirectionMask : settings.fullDirectionMask) & CaptureSettings.AllDirectionsMask;
            var selectedCount = CountBits(mask);
            var allSelected = selectedCount == DirectionLabels.Length;
            var mixed = selectedCount > 0 && !allSelected;

            using (new EditorGUILayout.HorizontalScope())
            {
                // トグルごとにインデントが入るとラベルが幅からはみ出るため、行頭でまとめて字下げする
                var indentLevel = EditorGUI.indentLevel;
                EditorGUI.indentLevel = 0;
                GUILayout.Space(indentLevel * IndentWidth);

                EditorGUI.showMixedValue = mixed;
                EditorGUI.BeginChangeCheck();
                var master = EditorGUILayout.ToggleLeft(label, allSelected, GUILayout.Width(DirectionToggleWidth));
                var masterChanged = EditorGUI.EndChangeCheck();
                EditorGUI.showMixedValue = false;
                if (masterChanged)
                {
                    SetDirectionMask(face, master ? CaptureSettings.AllDirectionsMask : 0);
                    mask = master ? CaptureSettings.AllDirectionsMask : 0;
                }

                for (var i = 0; i < DirectionLabels.Length; i++)
                {
                    var selected = (mask & (1 << i)) != 0;
                    var next = EditorGUILayout.ToggleLeft(
                        DirectionLabels[i], selected, GUILayout.Width(DirectionToggleWidth));
                    if (next != selected)
                    {
                        mask = next ? mask | (1 << i) : mask & ~(1 << i);
                        SetDirectionMask(face, mask);
                    }
                }

                EditorGUI.indentLevel = indentLevel;
            }
        }

        private void SetDirectionMask(bool face, int mask)
        {
            if (face) settings.faceDirectionMask = mask & CaptureSettings.AllDirectionsMask;
            else settings.fullDirectionMask = mask & CaptureSettings.AllDirectionsMask;
        }

        private static int CountBits(int mask)
        {
            var count = 0;
            for (var i = 0; i < DirectionLabels.Length; i++) count += (mask >> i) & 1;
            return count;
        }

        private void LoadSettings()
        {
            var json = EditorPrefs.GetString(SettingsPrefsKey, string.Empty);
            settings.fullDirectionMask = -1;
            settings.faceDirectionMask = -1;
            var migrated = false;
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    EditorJsonUtility.FromJsonOverwrite(json, settings);
                    migrated = MigrateLegacySettings(json);

                    if (settings.fullDirectionMask == -1 || settings.faceDirectionMask == -1)
                    {
                        switch (settings.viewMode)
                        {
                            case CaptureViewMode.FullOnly:
                                settings.fullDirectionMask = CaptureSettings.AllDirectionsMask;
                                settings.faceDirectionMask = 0;
                                break;
                            case CaptureViewMode.FaceOnly:
                                settings.fullDirectionMask = 0;
                                settings.faceDirectionMask = CaptureSettings.AllDirectionsMask;
                                break;
                            default:
                                settings.fullDirectionMask = CaptureSettings.AllDirectionsMask;
                                settings.faceDirectionMask = CaptureSettings.AllDirectionsMask;
                                break;
                        }
                        migrated = true;
                    }

                    settings.fullDirectionMask &= CaptureSettings.AllDirectionsMask;
                    settings.faceDirectionMask &= CaptureSettings.AllDirectionsMask;
                }
                catch (Exception) { settings = new CaptureSettings(); }
            }
            else
            {
                settings.fullDirectionMask = CaptureSettings.AllDirectionsMask;
                settings.faceDirectionMask = CaptureSettings.AllDirectionsMask;
            }

            if (settings.fileNamePattern == CaptureSettings.LegacyFileNamePattern)
            {
                settings.fileNamePattern = CaptureSettings.DefaultFileNamePattern;
            }

            if (string.IsNullOrEmpty(settings.outputRoot))
            {
                settings.outputRoot = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            }

            customImageSize = Array.IndexOf(SizePresets, settings.imageSize) < 0;
            customVideoSize = Array.IndexOf(SizePresets, settings.videoSize) < 0;
            if (migrated)
            {
                SaveSettings();
            }
        }

        /// <summary>
        /// 旧「出力形式」(静止画と動画をひとつの列挙で持っていた頃) と、静止画・動画で
        /// 共通だった解像度を、現在のフィールドへ移行する。移行した場合は true を返す。
        /// </summary>
        private bool MigrateLegacySettings(string json)
        {
            var legacy = new LegacySettings();
            EditorJsonUtility.FromJsonOverwrite(json, legacy);
            var migrated = false;
            if (legacy.format >= 0)
            {
                ApplyLegacyOutputFormat((LegacyOutputFormat)legacy.format);
                migrated = true;
            }

            if (legacy.videoSize < 0)
            {
                // 静止画と動画の解像度を分ける前は、動画が PNG の 1/2 固定だった
                settings.videoSize = CaptureSettings.NormalizeSize(settings.NormalizedImageSize / 2);
                migrated = true;
            }

            return migrated;
        }

        private void ApplyLegacyOutputFormat(LegacyOutputFormat format)
        {
            switch (format)
            {
                case LegacyOutputFormat.Mp4:
                case LegacyOutputFormat.Mp4Only:
                    settings.videoFormat = CaptureVideoFormat.Mp4;
                    break;
                case LegacyOutputFormat.Gif:
                case LegacyOutputFormat.GifOnly:
                    settings.videoFormat = CaptureVideoFormat.Gif;
                    break;
                case LegacyOutputFormat.ProRes422:
                case LegacyOutputFormat.ProRes422Only:
                    settings.videoFormat = CaptureVideoFormat.ProRes422;
                    break;
            }

            settings.exportVideo = format != LegacyOutputFormat.ImagesOnly;
            // Mp4Only 以降は「動画のみ」を表す値だった
            settings.exportStillImages = format < LegacyOutputFormat.Mp4Only;
        }

        /// <summary>移行専用の旧フィールド。JSON に無ければ番兵値 (-1) のまま残る。</summary>
        [Serializable]
        private sealed class LegacySettings
        {
            public int format = -1;
            public int videoSize = -1;
        }

        /// <summary>旧「出力形式」の列挙値 (EditorPrefs に int で保存されていた並び)。</summary>
        private enum LegacyOutputFormat
        {
            ImagesOnly,
            Mp4,
            Gif,
            ProRes422,
            Mp4Only,
            GifOnly,
            ProRes422Only,
        }

        private void SaveSettings()
        {
            EditorPrefs.SetString(SettingsPrefsKey, EditorJsonUtility.ToJson(settings));
        }

        /// <summary>
        /// 静止画の出力設定。無効にしても設定は消さずグレーアウトで残し、
        /// 何を撮る設定になっているかが常に見えるようにする (動画側も同じ)。
        /// </summary>
        private void DrawStillOutput()
        {
            settings.exportStillImages = EditorGUILayout.ToggleLeft(
                new GUIContent("静止画 (PNG) を書き出す", "選択した方向ごとに PNG を書き出します"),
                settings.exportStillImages, EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            using (new EditorGUI.DisabledScope(!settings.exportStillImages))
            {
                settings.imageSize = DrawSizeField(
                    new GUIContent("解像度 (高さ)",
                        "PNG の高さ。横に広いモデルは幅が自動で拡張されます (最大 8 倍)"),
                    settings.imageSize, ref customImageSize);
            }

            DrawCaptureRangeMatrix();
            EditorGUI.indentLevel--;
        }

        /// <summary>動画の出力設定 (形式・解像度・回転速度)。</summary>
        private void DrawVideoOutput()
        {
            EditorGUILayout.Space();
            settings.exportVideo = EditorGUILayout.ToggleLeft(
                new GUIContent("動画を書き出す",
                    "ターンテーブル動画 (MP4 / ProRes) または 8 方向のコマ送り GIF を書き出します"),
                settings.exportVideo, EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!settings.exportVideo))
            {
                EditorGUI.indentLevel++;
                var selected = EditorGUILayout.Popup(
                    new GUIContent("形式"),
                    Mathf.Max(0, Array.IndexOf(VideoFormats, settings.videoFormat)), VideoFormatLabels);
                settings.videoFormat = VideoFormats[selected];

                settings.videoSize = DrawSizeField(
                    new GUIContent("解像度 (高さ)", "動画の高さ。静止画とは別に指定できます"),
                    settings.videoSize, ref customVideoSize);

                // GIF は 8 方向のコマ送りのため回転速度を持たない
                using (new EditorGUI.DisabledScope(settings.videoFormat == CaptureVideoFormat.Gif))
                {
                    DrawRotationSpeed();
                }

                EditorGUI.indentLevel--;
            }
        }

        /// <summary>プリセットとカスタム入力を切り替えられる解像度フィールド。丸めた値を予告する。</summary>
        private static int DrawSizeField(GUIContent label, int size, ref bool custom)
        {
            var presetIndex = custom ? -1 : Array.IndexOf(SizePresets, size);
            var options = SizePresets.Select(preset => new GUIContent($"{preset} px"))
                .Append(new GUIContent("カスタム")).ToArray();
            var selected = EditorGUILayout.Popup(
                label, presetIndex < 0 ? SizePresets.Length : presetIndex, options);
            if (selected < SizePresets.Length)
            {
                custom = false;
                return SizePresets[selected];
            }

            custom = true;
            EditorGUI.indentLevel++;
            size = EditorGUILayout.DelayedIntField(
                $"カスタム ({CaptureSettings.MinImageSize}〜{CaptureSettings.MaxImageSize})", size);
            var normalized = CaptureSettings.NormalizeSize(size);
            if (size != normalized)
            {
                EditorGUILayout.LabelField(" ", $"→ {normalized} px に丸めて撮影します (4 の倍数)");
            }

            EditorGUI.indentLevel--;
            return size;
        }

        private void DrawH264LimitWarning()
        {
            if (settings.VideoFormat != CaptureVideoFormat.Mp4) return;
            var videoSize = (long)settings.NormalizedVideoSize;
            var exceeds = ModelCaptureService.ExceedsH264Limit(settings.NormalizedVideoSize);
            var mayExceed = !exceeds && videoSize * 2 >= ModelCaptureService.H264MaxDimension;
            if (!exceeds && !mayExceed) return;

            EditorGUILayout.HelpBox(
                exceeds
                    ? $"この動画解像度では {videoSize}px 四方以上になり、MP4 (H.264) エンコーダの上限 (4096x2304 相当) を超えるため撮影できません。ProRes 422 (MOV) に切り替えるか、動画の解像度を下げてください。"
                    : "横に広いモデルでは全身動画の幅が自動拡張され、MP4 (H.264) エンコーダの上限を超えることがあります。確実に出力するには ProRes 422 (MOV) を使ってください。",
                exceeds ? MessageType.Error : MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("ProRes 422 (MOV) に切り替える", GUILayout.Width(220f)))
                {
                    settings.videoFormat = CaptureVideoFormat.ProRes422;
                    GUI.FocusControl(null);
                }
            }
        }

        /// <summary>
        /// デバッグ情報の出力設定。静止画・動画と同列のグループで、
        /// これだけを有効にしてデバッグ情報 (debug_info.md) を単体で書き出すこともできる。
        /// </summary>
        private void DrawDebugInfoOutput()
        {
            EditorGUILayout.Space();
            settings.includeDebugInfo = EditorGUILayout.ToggleLeft(
                new GUIContent("デバッグ情報 (md) を書き出す",
                    "出所情報 (元 FBX のエクスポート情報や Prefab の git コミットなど) を debug_info.md へ書き出し、PNG のメタデータ (iTXt) にも埋め込みます"),
                settings.includeDebugInfo, EditorStyles.boldLabel);
        }

        private void DrawRotationSpeed()
        {
            settings.rotationSpeed = (RotationSpeedPreset)EditorGUILayout.Popup("回転速度", (int)settings.rotationSpeed, RotationLabels);
            if (settings.rotationSpeed == RotationSpeedPreset.Custom)
            {
                EditorGUI.indentLevel++;
                settings.customSecondsPerRotation = EditorGUILayout.FloatField(
                    new GUIContent("1 周にかける秒数 (1〜300)"), settings.customSecondsPerRotation);
                EditorGUI.indentLevel--;
            }
        }

        private void DrawFileName()
        {
            EditorGUILayout.Space();
            if (clearFileNameFocus)
            {
                GUI.FocusControl(null);
                clearFileNameFocus = false;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                settings.fileNamePattern = EditorGUILayout.TextField("ファイル名", settings.fileNamePattern);
                // 手入力もプロキシへ追随させ、次のワイルドカード追加の Undo が直前の状態へ戻るようにする
                patternUndoProxy.pattern = settings.fileNamePattern;
                if (GUILayout.Button("+ ワイルドカード", GUILayout.Width(110f)))
                {
                    // メニュー選択のコールバックは OnGUI の外で走るため、再描画先をここで捕まえておく
                    var owner = EditorWindow.focusedWindow;
                    var menu = new GenericMenu();
                    foreach (var (token, description) in CaptureFileName.Wildcards)
                    {
                        menu.AddItem(new GUIContent($"{token}  —  {description}"), false, () =>
                        {
                            Undo.RecordObject(patternUndoProxy, "ファイル名にワイルドカードを追加");
                            patternUndoProxy.pattern += token;
                            settings.fileNamePattern = patternUndoProxy.pattern;
                            SaveSettings();
                            clearFileNameFocus = true;
                            if (owner != null)
                            {
                                owner.Repaint();
                            }
                        });
                    }
                    menu.ShowAsContext();
                }
            }

            // デバッグ情報のみの設定ではファイル名パターンは使われない (md の名前は固定)
            if (!settings.exportStillImages && !settings.CaptureVideo)
            {
                EditorGUILayout.LabelField(" ", "例: debug_info.md", EditorStyles.miniLabel);
                return;
            }

            // 静止画を出さない設定では動画のファイル名を例示する
            var forStill = settings.exportStillImages;
            var effectivePattern = ModelCaptureService.EffectivePattern(
                settings.fileNamePattern, false, forStill, settings.CaptureFull && settings.CaptureFace);
            // 撮影は方向マスクを正とする (viewMode は移行元の旧設定)。実出力と同じラベルを例示する
            var viewLabel = !settings.CaptureFull && settings.CaptureFace ? "BS" : "full";
            var size = forStill ? settings.NormalizedImageSize : settings.NormalizedVideoSize;
            var preview = CaptureFileName.Resolve(effectivePattern, "Model", "Target",
                forStill ? "000" : null, viewLabel, size, size, DateTime.Now, settings.take);
            EditorGUILayout.LabelField(" ", $"例: {preview}{PreviewExtension()}", EditorStyles.miniLabel);
        }

        /// <summary>ファイル名の例に付ける拡張子。静止画を出す設定では PNG を代表として示す。</summary>
        private string PreviewExtension()
        {
            if (settings.exportStillImages) return ".png";
            return settings.VideoFormat switch
            {
                CaptureVideoFormat.Mp4 => ".mp4",
                CaptureVideoFormat.Gif => ".gif",
                _ => ".mov",
            };
        }

        private void DrawOutputRoot()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                settings.outputRoot = EditorGUILayout.TextField("出力先", settings.outputRoot);
                if (GUILayout.Button("...", GUILayout.Width(30f)))
                {
                    var selected = EditorUtility.OpenFolderPanel("キャプチャの出力先を選択", settings.outputRoot, string.Empty);
                    if (!string.IsNullOrEmpty(selected))
                    {
                        settings.outputRoot = selected;
                        SaveSettings();
                        GUI.FocusControl(null);
                    }
                }
            }
        }

        private void DrawMemoryEstimate()
        {
            // デバッグ情報のみの書き出しは描画を伴わないため見積もりを表示しない
            if (!settings.exportStillImages && !settings.CaptureVideo)
                return;

            EditorGUILayout.Space();
            var required = ModelCaptureService.EstimateRequiredBytes(settings);
            var budget = ModelCaptureService.MemoryBudgetBytes;
            var requiredMb = required / (1024 * 1024);
            if (required > budget)
            {
                EditorGUILayout.HelpBox($"推定メモリ使用量 約 {requiredMb} MB が上限の目安 ({budget / (1024 * 1024)} MB) を超えるため、撮影は実行前のチェックで中断されます。解像度を下げてください。", MessageType.Warning);
            }
            else
            {
                var note = settings.VideoFormat == CaptureVideoFormat.Gif ? " GIF は全フレームを保持するため多めになります。" : string.Empty;
                var output = ModelCaptureService.EstimateOutputBytes(settings);
                EditorGUILayout.HelpBox(
                    $"推定メモリ使用量: 約 {requiredMb} MB (正方形想定の概算。横に広いモデルでは増加します)。{note}\n"
                    + $"推定出力サイズ: 約 {FormatSize(output)}・出力時間: 約 {FormatDuration(ModelCaptureService.EstimateCaptureSeconds(settings))}",
                    MessageType.Info);
            }
        }

        private string ValidationError(GameObject target)
        {
            if (!settings.exportStillImages && !settings.CaptureVideo && !settings.includeDebugInfo)
            {
                return "静止画・動画・デバッグ情報のいずれかを有効にしてください。";
            }

            // デバッグ情報のみの書き出しでは撮影範囲の選択は不要
            if (target != null && (settings.exportStillImages || settings.CaptureVideo)
                && settings.ViewCount == 0)
            {
                return "撮影範囲を 1 つ以上選択してください。";
            }
            if (target == null) return "撮影対象を指定してください。";
            if (string.IsNullOrEmpty(settings.outputRoot)) return "出力先フォルダを指定してください。";
            if (!Directory.Exists(settings.outputRoot)) return $"出力先フォルダが存在しません: {settings.outputRoot}";
            if (settings.VideoFormat == CaptureVideoFormat.Mp4
                && ModelCaptureService.ExceedsH264Limit(settings.NormalizedVideoSize))
            {
                return "MP4 (H.264) では出力できない動画解像度です。ProRes 422 (MOV) に切り替えるか、動画の解像度を下げてください。";
            }
            return null;
        }

        private void Run(GameObject target)
        {
            if (!ConfirmDiskSpace()) return;
            try
            {
                var result = ModelCaptureService.Capture(target, settings,
                    (text, ratio) => EditorUtility.DisplayCancelableProgressBar("Capture Model Images", text, ratio));
                if (result.Canceled)
                {
                    EditorWindow.focusedWindow?.ShowNotification(new GUIContent("撮影をキャンセルしました"));
                    return;
                }
                if (!result.Success)
                {
                    EditorUtility.DisplayDialog("Capture Model Images", result.Error, "OK");
                    return;
                }
                settings.take++;
                SaveSettings();
                EditorUtility.RevealInFinder(result.OutputDirectory);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Capture Model Images", $"撮影に失敗しました。\n{e.Message}", "OK");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        private bool ConfirmDiskSpace()
        {
            long available;
            try
            {
                var driveRoot = Path.GetPathRoot(Path.GetFullPath(settings.outputRoot));
                if (string.IsNullOrEmpty(driveRoot)) return true;
                available = new DriveInfo(driveRoot).AvailableFreeSpace;
            }
            catch (Exception) { return true; }

            var estimated = ModelCaptureService.EstimateOutputBytes(settings);
            const long ReserveBytes = 256L * 1024 * 1024;
            if (estimated + ReserveBytes <= available) return true;
            return EditorUtility.DisplayDialog(
                "Capture Model Images",
                "出力先ドライブの空き容量が不足する可能性があります。\n"
                + $"推定出力サイズ: 約 {FormatSize(estimated)}\n空き容量: {FormatSize(available)}\n\n続行しますか?",
                "続行", "中止");
        }

        private static string FormatSize(long bytes) => bytes >= 1L << 30
            ? $"{bytes / (double)(1L << 30):F1} GB" : $"{bytes / (1L << 20)} MB";

        private static string FormatDuration(double seconds)
        {
            if (seconds < 90.0) return $"{Mathf.Max(5, Mathf.CeilToInt((float)seconds / 5f) * 5)} 秒";
            var minutes = seconds / 60.0;
            return minutes < 10.0 ? $"{minutes:F1} 分" : $"{Mathf.CeilToInt((float)minutes)} 分";
        }
    }
}
