using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>アバターのチェック対象指定、実行、結果表示を行う統合ウィンドウ。</summary>
    internal sealed class AvatarCheckWindow : EditorWindow
    {
        private const string WindowTitle = "Avatar Check";

        private GameObject target;
        private CheckItemCatalog catalog;
        private CheckRunReport report;
        private string validationMessage;
        private Vector2 resultScroll;
        private bool checkSectionExpanded = true;
        private readonly HashSet<string> expandedFindings = new HashSet<string>(StringComparer.Ordinal);

        [MenuItem("Tools/Hidano/AvatarSetupTool/Avatar Check")]
        private static void Open()
        {
            GetWindow<AvatarCheckWindow>(WindowTitle);
        }

        private void OnEnable()
        {
            LoadCatalog();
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
            checkSectionExpanded = EditorGUILayout.Foldout(
                checkSectionExpanded, "チェック", true, EditorStyles.foldoutHeader);
            if (checkSectionExpanded)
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
            }

            DrawResults();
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
