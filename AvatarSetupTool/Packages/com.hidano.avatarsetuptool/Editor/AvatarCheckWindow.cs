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
        private const string WindowTitle = "Avatar Check";
        private const string WindowPrefsKey = "Hidano.AvatarSetupTool.AvatarCheck.Window";

        [Serializable]
        private sealed class WindowState
        {
            public bool checkSectionExpanded = true;
            public bool captureSectionExpanded = true;
            public string jsonOutputDirectory = string.Empty;
        }

        private GameObject target;
        private CheckItemCatalog catalog;
        private CheckRunReport report;
        private string validationMessage;
        private Vector2 resultScroll;
        private readonly WindowState windowState = new WindowState();
        private CaptureSectionView captureSection;
        private readonly HashSet<string> expandedFindings = new HashSet<string>(StringComparer.Ordinal);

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
            captureSection = new CaptureSectionView();
            LoadCatalog();
        }

        private void OnDisable()
        {
            SaveWindowState();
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
                expandedFindings.Clear();
            }

            DrawSummary();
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

            var message = report.RequiredFailCount == 0
                ? "修正必須: なし"
                : $"修正必須: {report.RequiredFailCount} 件不合格";
            var type = report.RequiredFailCount == 0 ? MessageType.Info : MessageType.Error;
            EditorGUILayout.HelpBox(
                $"{message}  /  合格 {report.PassedCount}  /  不合格 {report.FailedCount}  /  エラー {report.ErrorCount}  /  全 {report.TotalCount}",
                type);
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
                var color = CheckSeverityUi.GetColor(result.AppliedSeverity);
                var previous = GUI.color;
                GUI.color = color;
                EditorGUILayout.LabelField("●", GUILayout.Width(18f));
                GUI.color = previous;

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var status = result.Status == CheckStatus.Passed ? "合格" :
                            result.Status == CheckStatus.Failed ? "不合格" : "エラー";
                        EditorGUILayout.LabelField(result.DisplayName, EditorStyles.boldLabel);
                        GUILayout.FlexibleSpace();
                        EditorGUILayout.LabelField(status, GUILayout.Width(55f));
                    }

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
            EditorGUILayout.EndScrollView();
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
