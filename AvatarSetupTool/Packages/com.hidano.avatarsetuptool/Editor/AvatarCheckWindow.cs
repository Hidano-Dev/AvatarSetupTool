using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>アバターのチェック対象指定、実行、結果表示を行う統合ウィンドウ。</summary>
    internal sealed class AvatarCheckWindow : EditorWindow
    {
        private const string WindowTitle = "Avatar Post Check Tools";
        private const string WindowPrefsKey = "Hidano.AvatarSetupTool.AvatarCheck.Window";

        [Serializable]
        private sealed class WindowState
        {
            public int selectedTab;
            public string jsonOutputDirectory = string.Empty;
        }

        private GameObject target;
        private CheckItemCatalog catalog;
        private CheckRunReport report;
        private string validationMessage;
        private string fixMessage;
        private MessageType fixMessageType = MessageType.Info;
        private Vector2 resultScroll;
        private readonly WindowState windowState = new WindowState();
        private CaptureSectionView captureSection;
        private readonly DebugInfoSectionView debugInfoSection = new DebugInfoSectionView();
        private readonly HashSet<string> expandedFindings = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// 「無視」がチェックされた項目 ID。意図的に永続化せず、ウィンドウの開き直しや
        /// ドメインリロード、再読み込みボタンで解除される。
        /// </summary>
        private readonly HashSet<string> ignoredCheckIds = new HashSet<string>(StringComparer.Ordinal);

        [MenuItem("Tools/Hidano/AvatarSetupTool/Avatar Check")]
        private static void Open()
        {
            GetWindow<AvatarCheckWindow>(WindowTitle);
        }

        [MenuItem("Assets/Avatar Setup Tool/Check Avatar...", false, 1000)]
        private static void OpenFromAssets()
        {
            var window = GetWindow<AvatarCheckWindow>(WindowTitle);
            window.target = Selection.activeObject as GameObject;
            window.report = null;
            window.validationMessage = null;
            window.fixMessage = null;
            window.Repaint();
        }

        [MenuItem("Assets/Avatar Setup Tool/Check Avatar...", true)]
        private static bool ValidateOpenFromAssets()
        {
            return Selection.activeObject is GameObject;
        }

        private void OnEnable()
        {
            LoadWindowState();
            captureSection = new CaptureSectionView(Repaint);
            LoadCatalog();
        }

        private void OnDisable()
        {
            SaveWindowState();
            captureSection?.Dispose();
            captureSection = null;
        }

        private void OnFocus()
        {
            LoadCatalog();
            Repaint();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4f);
            EditorGUI.BeginChangeCheck();
            var selected = (GameObject)EditorGUILayout.ObjectField(
                new GUIContent("チェック対象", "シーン上の GameObject、Prefab、FBX を指定します"),
                target, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck())
            {
                target = selected;
                report = null;
                validationMessage = null;
                fixMessage = null;
                expandedFindings.Clear();
                debugInfoSection.Invalidate();
            }

            debugInfoSection.OnGUI(target);

            EditorGUI.BeginChangeCheck();
            var selectedTab = GUILayout.Toolbar(
                windowState.selectedTab,
                new[] { "チェック", "撮影" });
            if (EditorGUI.EndChangeCheck())
            {
                windowState.selectedTab = Mathf.Clamp(selectedTab, 0, 1);
                SaveWindowState();
            }

            if (windowState.selectedTab == 0)
            {
                DrawSummary();
                EditorGUILayout.Space(4f);
                DrawCheckContent();
                DrawFixAll();
                DrawResults();
            }
            else if (captureSection != null)
            {
                captureSection.OnGUI(target);
            }

            return;

        }

#if false
            DrawSummary();
            DrawFixAll();
            EditorGUILayout.Space(4f);
            var checkExpanded = EditorGUILayout.Foldout(
                windowState.checkSectionExpanded, "チェック", true, EditorStyles.foldoutHeader);
            if (checkExpanded != windowState.checkSectionExpanded)
            {
                windowState.checkSectionExpanded = checkExpanded;
                SaveWindowState();
            }

            if (windowState.checkSectionExpanded)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(target == null || catalog == null))
                    {
                        if (GUILayout.Button("チェックを実行", GUILayout.Height(28f)))
                        {
                            RunChecks();
                            GUIUtility.ExitGUI();
                        }
                    }

                    if (GUILayout.Button("再読み込み", GUILayout.Height(28f), GUILayout.Width(100f)))
                    {
                        LoadCatalog();
                        GUIUtility.ExitGUI();
                    }
                }

                if (catalog != null)
                {
                    foreach (var warning in catalog.Warnings)
                        EditorGUILayout.HelpBox(warning, MessageType.Warning);
                }

                if (!string.IsNullOrEmpty(validationMessage))
                    EditorGUILayout.HelpBox(validationMessage, MessageType.Error);

                DrawJsonExport();
            }

            DrawResults();

            var captureExpanded = EditorGUILayout.Foldout(
                windowState.captureSectionExpanded, "画像書き出し", true, EditorStyles.foldoutHeader);
            if (captureExpanded != windowState.captureSectionExpanded)
            {
                windowState.captureSectionExpanded = captureExpanded;
                SaveWindowState();
            }

            if (windowState.captureSectionExpanded && captureSection != null)
                captureSection.OnGUI(target);
        }

#endif

        private void DrawCheckContent()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(target == null || catalog == null))
                {
                    if (GUILayout.Button("チェックを実行", GUILayout.Height(28f)))
                    {
                        RunChecks();
                        GUIUtility.ExitGUI();
                    }
                }

                if (GUILayout.Button("再読み込み", GUILayout.Height(28f), GUILayout.Width(100f)))
                {
                    LoadCatalog();
                    ignoredCheckIds.Clear();
                    debugInfoSection.Invalidate();
                    GUIUtility.ExitGUI();
                }
            }

            if (catalog != null)
            {
                foreach (var warning in catalog.Warnings)
                    EditorGUILayout.HelpBox(warning, MessageType.Warning);
            }

            if (!string.IsNullOrEmpty(validationMessage))
                EditorGUILayout.HelpBox(validationMessage, MessageType.Error);

            DrawJsonExport();
        }

        private void DrawJsonExport()
        {
            var canExport = report != null;
            using (new EditorGUI.DisabledScope(!canExport))
            {
                if (GUILayout.Button("JSON レポートを書き出す", GUILayout.Height(26f)))
                    ExportJsonReport();
            }

            if (!canExport)
                EditorGUILayout.HelpBox("チェックを実行してください", MessageType.Info);
        }

        private void ExportJsonReport()
        {
            if (report == null)
                return;

            var directory = string.IsNullOrEmpty(windowState.jsonOutputDirectory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : windowState.jsonOutputDirectory;
            var defaultName = $"{SanitizeFileName(report.TargetName)}_check_{DateTime.Now:yyyyMMdd_HHmmss}.json";
            var outputPath = EditorUtility.SaveFilePanel("JSON レポートを書き出す", directory, defaultName, "json");
            if (string.IsNullOrEmpty(outputPath))
                return;

            if (!CheckReportWriter.TryWrite(report, outputPath, out var errorMessage))
            {
                EditorUtility.DisplayDialog("JSON レポートの書き出しに失敗しました", errorMessage, "OK");
                return;
            }

            windowState.jsonOutputDirectory = Path.GetDirectoryName(outputPath) ?? directory;
            SaveWindowState();
            EditorUtility.RevealInFinder(outputPath);
        }

        private void LoadWindowState()
        {
            var json = EditorPrefs.GetString(WindowPrefsKey, string.Empty);
            if (string.IsNullOrEmpty(json))
                return;

            try { EditorJsonUtility.FromJsonOverwrite(json, windowState); }
            catch (Exception exception) { Debug.LogWarning("[AvatarCheck] ウィンドウ状態を読み込めませんでした: " + exception.Message); }
        }

        private void SaveWindowState()
        {
            EditorPrefs.SetString(WindowPrefsKey, EditorJsonUtility.ToJson(windowState));
        }

        private static string SanitizeFileName(string value)
        {
            var name = string.IsNullOrEmpty(value) ? "avatar" : value;
            foreach (var invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid.ToString(), "_");
            return name;
        }

        private void LoadCatalog()
        {
            try
            {
                catalog = CheckItemCatalog.Load();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                catalog = null;
                validationMessage = "チェック項目の読み込みに失敗しました。" + Environment.NewLine + exception.Message;
            }
        }

        private void RunChecks()
        {
            validationMessage = ValidateTarget();
            if (!string.IsNullOrEmpty(validationMessage))
                return;

            report = null;
            try
            {
                if (EditorUtility.IsPersistent(target))
                {
                    using (var temporary = TemporaryAvatarInstance.Create(target))
                    {
                        report = RunChecksOnRoot(temporary.Root, AssetDatabase.GetAssetPath(target));
                    }
                }
                else
                {
                    report = RunChecksOnRoot(target, null);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                validationMessage = "チェックの実行に失敗しました。" + Environment.NewLine + exception.Message;
            }

            Repaint();
        }

        private CheckRunReport RunChecksOnRoot(GameObject root, string sourceAssetPath)
        {
            var context = new CheckContext(root, sourceAssetPath);
            if (context.Avatars.Count == 0)
                throw new InvalidOperationException("Avatar 付き Animator が見つかりません。");

            return CheckRunner.Run(catalog.Items, context);
        }

        private string ValidateTarget()
        {
            if (target == null)
                return "チェック対象を指定してください。";
            if (catalog == null)
                return "チェック項目が読み込まれていません。再読み込みしてください。";

            if (EditorUtility.IsPersistent(target))
            {
                // アセット上の Animator を直接確認する。プレビューシーン生成は実行時だけ行う。
                if (CountAvatarAnimators(target) == 0)
                    return "チェック対象に Avatar 付き Animator がありません。";
            }
            else if (CountAvatarAnimators(target) == 0)
            {
                return "チェック対象に Avatar 付き Animator がありません。";
            }

            return null;
        }

        private static int CountAvatarAnimators(GameObject root)
        {
            var count = 0;
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                if (animator != null && animator.avatar != null)
                    count++;
            }

            return count;
        }

        private void DrawSummary()
        {
            if (report == null)
                return;

            var message =
                $"修正必須 {report.RequiredFailCount} 件 / 要確認 {report.AdvisoryFailCount} 件 / 合格 {report.PassedCount} / エラー {report.ErrorCount} / 全 {report.TotalCount}";
            var type = report.RequiredFailCount == 0 ? MessageType.Info : MessageType.Error;
            EditorGUILayout.HelpBox(message, type);
        }

        private void DrawFixAll()
        {
            var fixableItems = GetFixableFailedItems();
            using (new EditorGUI.DisabledScope(fixableItems.Count == 0))
            {
                if (GUILayout.Button($"Fix All ({fixableItems.Count} 項目)", GUILayout.Height(26f)))
                {
                    if (EditorUtility.DisplayDialog(
                        "Fix All",
                        $"{fixableItems.Count} 項目を修正します。\nインポータ設定の変更は Undo できません。",
                        "実行",
                        "キャンセル"))
                    {
                        RunFixes(fixableItems);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            if (!string.IsNullOrEmpty(fixMessage))
                EditorGUILayout.HelpBox(fixMessage, fixMessageType);
        }

        private List<ResolvedCheckItem> GetFixableFailedItems()
        {
            var items = new List<ResolvedCheckItem>();
            if (report == null || catalog == null)
                return items;

            foreach (var result in report.Results)
            {
                if (result.Status != CheckStatus.Failed || IsIgnored(result.Id))
                    continue;

                var item = FindCatalogItem(result.Id);
                if (item != null && item.Definition.SupportsFix)
                    items.Add(item);
            }

            return items;
        }

        private ResolvedCheckItem FindCatalogItem(string id)
        {
            if (catalog == null || string.IsNullOrEmpty(id))
                return null;

            foreach (var item in catalog.Items)
            {
                if (item != null && item.Definition != null &&
                    string.Equals(item.Definition.CheckId, id, StringComparison.Ordinal))
                    return item;
            }

            return null;
        }

        private void RunFixes(IReadOnlyList<ResolvedCheckItem> items)
        {
            if (items == null || items.Count == 0 || target == null)
                return;

            var result = CheckFixSession.Run(target, items);
            var fixedCount = 0;
            var skippedCount = 0;
            var details = new List<string>();

            foreach (var itemResult in result.Items)
            {
                if (!itemResult.Succeeded)
                {
                    details.Add($"{itemResult.Item.Definition.DisplayName}: {itemResult.Exception.Message}");
                    continue;
                }

                fixedCount += itemResult.Result.FixedCount;
                skippedCount += itemResult.Result.Skipped.Count;
                foreach (var skipped in itemResult.Result.Skipped)
                    details.Add($"{itemResult.Item.Definition.DisplayName}: {skipped.Message}");
            }

            if (result.SessionException != null)
                details.Add(result.SessionException.Message);

            fixMessage = $"{fixedCount} 件修正 / {skippedCount} 件スキップ";
            if (details.Count > 0)
                fixMessage += Environment.NewLine + string.Join(Environment.NewLine, details);

            // 1 件も修正できなかった場合 (FBX 対象のコンポーネント修正など) は理由を見落とさないよう警告にする
            fixMessageType = fixedCount == 0 && (skippedCount > 0 || details.Count > 0)
                ? MessageType.Warning
                : MessageType.Info;

            ShowNotification($"{fixedCount} 件修正 / {skippedCount} 件スキップ");
            RunChecks();
        }

        private void ShowNotification(string message)
        {
            ShowNotification(new GUIContent(message));
        }

        private void DrawResults()
        {
            if (report == null)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("チェック結果", EditorStyles.boldLabel);
            resultScroll = EditorGUILayout.BeginScrollView(resultScroll);
            foreach (var result in report.Results)
            {
                var ignored = IsIgnored(result.Id);
                var color = ignored
                    ? CheckSeverityUi.GetColor(CheckSeverity.Info)
                    : CheckStatusUi.GetStatusColor(result.Status, result.AppliedSeverity);
                var previous = GUI.color;
                GUI.color = color;
                EditorGUILayout.LabelField("●", GUILayout.Width(18f));
                GUI.color = previous;

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(ignored))
                        {
                            EditorGUILayout.LabelField(result.DisplayName, EditorStyles.boldLabel);
                        }

                        GUILayout.FlexibleSpace();
                        DrawIgnoreToggle(result.Id, ignored);
                        using (new EditorGUI.DisabledScope(ignored))
                        {
                            var status = CheckStatusUi.GetStatusLabel(result.Status, result.AppliedSeverity);
                            EditorGUILayout.LabelField(status, GUILayout.Width(55f));

                            var item = !ignored && result.Status == CheckStatus.Failed
                                ? FindCatalogItem(result.Id)
                                : null;
                            if (item != null && item.Definition.SupportsFix &&
                                GUILayout.Button("Fix", GUILayout.Width(48f)))
                            {
                                RunFixes(new[] { item });
                                GUIUtility.ExitGUI();
                            }
                        }
                    }

                    using (new EditorGUI.DisabledScope(ignored))
                    {
                        EditorGUILayout.LabelField(SeverityLabel(result.AppliedSeverity), EditorStyles.miniLabel);
                        if (result.Status == CheckStatus.Error)
                            EditorGUILayout.HelpBox(result.ErrorMessage ?? "チェック項目でエラーが発生しました。", MessageType.Error);

                        if (result.Findings.Count > 0)
                        {
                            var key = result.Id ?? string.Empty;
                            var expanded = expandedFindings.Contains(key);
                            var next = EditorGUILayout.Foldout(expanded, $"指摘 ({result.Findings.Count})", true);
                            if (next != expanded)
                            {
                                if (next) expandedFindings.Add(key);
                                else expandedFindings.Remove(key);
                            }

                            if (next)
                            {
                                foreach (var finding in result.Findings)
                                    EditorGUILayout.LabelField(finding.TargetPath, finding.Message, EditorStyles.wordWrappedMiniLabel);
                            }
                        }
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private bool IsIgnored(string id)
        {
            return !string.IsNullOrEmpty(id) && ignoredCheckIds.Contains(id);
        }

        /// <summary>
        /// 「無視」トグル。チェックすると項目をグレーアウトし、Fix All の対象から外す。
        /// 無視状態は保存されず、ウィンドウの開き直しや再読み込みで解除される。
        /// </summary>
        private void DrawIgnoreToggle(string id, bool ignored)
        {
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(id)))
            {
                var next = EditorGUILayout.ToggleLeft(
                    new GUIContent("無視", "チェックすると Fix All の対象から除外します (保存されません)"),
                    ignored, GUILayout.Width(48f));
                if (next == ignored || string.IsNullOrEmpty(id))
                    return;

                if (next)
                    ignoredCheckIds.Add(id);
                else
                    ignoredCheckIds.Remove(id);
            }
        }

        private static string SeverityLabel(CheckSeverity severity)
        {
            switch (severity)
            {
                case CheckSeverity.Required: return "修正必須";
                case CheckSeverity.Recommended: return "修正推奨";
                default: return "情報";
            }
        }
    }
}
