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
        private static readonly string[] FormatLabels =
            { "画像のみ (PNG)", "PNG + MP4", "PNG + GIF", "PNG + ProRes 422 (MOV)" };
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

        private CaptureSettings settings = new CaptureSettings();
        private bool customSize;
        private Vector2 scroll;

        public CaptureSectionView()
        {
            LoadSettings();
        }

        /// <summary>撮影セクションを描画する。対象は一時インスタンス化せずそのまま撮影サービスへ渡す。</summary>
        public void OnGUI(GameObject target)
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.Space();
            settings.format = (CaptureOutputFormat)EditorGUILayout.Popup("出力形式", (int)settings.format, FormatLabels);
            DrawCaptureRangeMatrix();
            settings.includeDebugInfo = EditorGUILayout.Toggle(
                new GUIContent("デバッグ情報を記録", "出所情報を debug_info.md と PNG メタデータへ記録します"),
                settings.includeDebugInfo);

            DrawResolution();
            DrawH264LimitWarning();
            if (settings.format == CaptureOutputFormat.Mp4 || settings.format == CaptureOutputFormat.ProRes422)
            {
                DrawRotationSpeed();
            }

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

        private void DrawCaptureRangeMatrix()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("撮影範囲", EditorStyles.boldLabel);
            DrawDirectionRow("全身", false);
            DrawDirectionRow("顔", true);
        }

        private void DrawDirectionRow(string label, bool face)
        {
            var mask = (face ? settings.faceDirectionMask : settings.fullDirectionMask) & CaptureSettings.AllDirectionsMask;
            var selectedCount = CountBits(mask);
            var allSelected = selectedCount == DirectionLabels.Length;
            var mixed = selectedCount > 0 && !allSelected;

            using (new EditorGUILayout.HorizontalScope())
            {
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
                    var next = EditorGUILayout.ToggleLeft(DirectionLabels[i], selected, GUILayout.Width(DirectionToggleWidth));
                    if (next != selected)
                    {
                        mask = next ? mask | (1 << i) : mask & ~(1 << i);
                        SetDirectionMask(face, mask);
                    }
                }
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

            customSize = Array.IndexOf(SizePresets, settings.imageSize) < 0;
            if (migrated)
            {
                SaveSettings();
            }
        }

        private void SaveSettings()
        {
            EditorPrefs.SetString(SettingsPrefsKey, EditorJsonUtility.ToJson(settings));
        }

        private void DrawResolution()
        {
            var presetIndex = customSize ? -1 : Array.IndexOf(SizePresets, settings.imageSize);
            var options = SizePresets.Select(size => new GUIContent($"{size} px"))
                .Append(new GUIContent("カスタム")).ToArray();
            var selected = EditorGUILayout.Popup(
                new GUIContent("解像度 (高さ)", "PNG の高さ。横に広いモデルは幅が自動で拡張されます (最大 8 倍)"),
                presetIndex < 0 ? SizePresets.Length : presetIndex, options);
            if (selected < SizePresets.Length)
            {
                customSize = false;
                settings.imageSize = SizePresets[selected];
            }
            else
            {
                customSize = true;
                EditorGUI.indentLevel++;
                settings.imageSize = EditorGUILayout.DelayedIntField(
                    $"カスタム ({CaptureSettings.MinImageSize}〜{CaptureSettings.MaxImageSize})", settings.imageSize);
                if (settings.imageSize != settings.NormalizedImageSize)
                {
                    EditorGUILayout.LabelField(" ", $"→ {settings.NormalizedImageSize} px に丸めて撮影します (4 の倍数)");
                }
                EditorGUI.indentLevel--;
            }
        }

        private void DrawH264LimitWarning()
        {
            if (settings.format != CaptureOutputFormat.Mp4) return;
            var videoSize = (long)(settings.NormalizedImageSize / ModelCaptureService.SuperSampleFactor);
            var exceeds = ModelCaptureService.ExceedsH264Limit(settings.NormalizedImageSize);
            var mayExceed = !exceeds && videoSize * 2 >= ModelCaptureService.H264MaxDimension;
            if (!exceeds && !mayExceed) return;

            EditorGUILayout.HelpBox(
                exceeds
                    ? $"この解像度では動画が {videoSize}px 四方以上になり、MP4 (H.264) エンコーダの上限 (4096x2304 相当) を超えるため撮影できません。ProRes 422 (MOV) に切り替えるか、解像度を下げてください。"
                    : "横に広いモデルでは全身動画の幅が自動拡張され、MP4 (H.264) エンコーダの上限を超えることがあります。確実に出力するには ProRes 422 (MOV) を使ってください。",
                exceeds ? MessageType.Error : MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("ProRes 422 (MOV) に切り替える", GUILayout.Width(220f)))
                {
                    settings.format = CaptureOutputFormat.ProRes422;
                    GUI.FocusControl(null);
                }
            }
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
            using (new EditorGUILayout.HorizontalScope())
            {
                settings.fileNamePattern = EditorGUILayout.TextField("ファイル名", settings.fileNamePattern);
                if (GUILayout.Button("+ ワイルドカード", GUILayout.Width(110f)))
                {
                    var menu = new GenericMenu();
                    foreach (var (token, description) in CaptureFileName.Wildcards)
                    {
                        menu.AddItem(new GUIContent($"{token}  —  {description}"), false, () =>
                        {
                            settings.fileNamePattern += token;
                            SaveSettings();
                            GUIUtility.ExitGUI();
                        });
                    }
                    menu.ShowAsContext();
                }
            }

            var effectivePattern = ModelCaptureService.EffectivePattern(
                settings.fileNamePattern, false, true, settings.CaptureFull && settings.CaptureFace);
            // 撮影は方向マスクを正とする (viewMode は移行元の旧設定)。実出力と同じラベルを例示する
            var viewLabel = !settings.CaptureFull && settings.CaptureFace ? "BS" : "full";
            var preview = CaptureFileName.Resolve(effectivePattern, "Model", "Target", "000", viewLabel,
                settings.NormalizedImageSize, settings.NormalizedImageSize, DateTime.Now, settings.take);
            EditorGUILayout.LabelField(" ", $"例: {preview}.png", EditorStyles.miniLabel);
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
            EditorGUILayout.Space();
            var required = ModelCaptureService.EstimateRequiredBytes(settings.NormalizedImageSize, settings.format, settings);
            var budget = ModelCaptureService.MemoryBudgetBytes;
            var requiredMb = required / (1024 * 1024);
            if (required > budget)
            {
                EditorGUILayout.HelpBox($"推定メモリ使用量 約 {requiredMb} MB が上限の目安 ({budget / (1024 * 1024)} MB) を超えるため、撮影は実行前のチェックで中断されます。解像度を下げてください。", MessageType.Warning);
            }
            else
            {
                var note = settings.format == CaptureOutputFormat.Gif ? " GIF は全フレームを保持するため多めになります。" : string.Empty;
                var output = ModelCaptureService.EstimateOutputBytes(settings);
                EditorGUILayout.HelpBox(
                    $"推定メモリ使用量: 約 {requiredMb} MB (正方形想定の概算。横に広いモデルでは増加します)。{note}\n"
                    + $"推定出力サイズ: 約 {FormatSize(output)}・出力時間: 約 {FormatDuration(ModelCaptureService.EstimateCaptureSeconds(settings))}",
                    MessageType.Info);
            }
        }

        private string ValidationError(GameObject target)
        {
            if (target != null && settings.ViewCount == 0) return "撮影範囲を 1 つ以上選択してください。";
            if (target == null) return "撮影対象を指定してください。";
            if (string.IsNullOrEmpty(settings.outputRoot)) return "出力先フォルダを指定してください。";
            if (!Directory.Exists(settings.outputRoot)) return $"出力先フォルダが存在しません: {settings.outputRoot}";
            if (settings.format == CaptureOutputFormat.Mp4 && ModelCaptureService.ExceedsH264Limit(settings.NormalizedImageSize))
            {
                return "MP4 (H.264) では出力できない解像度です。ProRes 422 (MOV) に切り替えるか、解像度を下げてください。";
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
