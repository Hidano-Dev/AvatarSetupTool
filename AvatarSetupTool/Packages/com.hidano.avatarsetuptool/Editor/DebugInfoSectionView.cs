using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// チェック対象モデルの出所デバッグ情報 (元 FBX のパス・エクスポート情報・作成者) を
    /// 統合チェックウィンドウへ表示するセクション。FBX ヘッダの読み取りは対象が変わった
    /// ときだけ行い、結果をキャッシュする。
    /// exported が古い場合は文字色で強調する (30 分以上=黄 / 24 時間以上=赤太字)。
    /// </summary>
    internal sealed class DebugInfoSectionView
    {
        /// <summary>exported の経過時間による強調レベル。</summary>
        internal enum ExportedAge
        {
            Fresh,
            Stale,
            VeryStale,
        }

        internal static readonly TimeSpan StaleThreshold = TimeSpan.FromMinutes(30);
        internal static readonly TimeSpan VeryStaleThreshold = TimeSpan.FromHours(24);

        private sealed class Entry
        {
            public string TargetName;
            public CaptureDebugInfo.FbxSummary Summary;
        }

        private GameObject cachedTarget;
        private List<Entry> entries;

        private static GUIStyle freshValueStyle;
        private static GUIStyle staleValueStyle;
        private static GUIStyle veryStaleValueStyle;

        /// <summary>キャッシュを破棄し、次の描画で FBX ヘッダを読み直させる。</summary>
        public void Invalidate()
        {
            cachedTarget = null;
            entries = null;
        }

        public void OnGUI(GameObject target)
        {
            if (target == null)
            {
                Invalidate();
                return;
            }

            if (!ReferenceEquals(target, cachedTarget))
                Collect(target);

            if (entries.Count == 0)
                return;

            EditorGUILayout.Space(2f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("デバッグ情報", EditorStyles.boldLabel);
                for (var i = 0; i < entries.Count; i++)
                {
                    if (entries.Count > 1)
                        EditorGUILayout.LabelField(entries[i].TargetName, EditorStyles.miniBoldLabel);

                    DrawEntry(entries[i].Summary);
                    if (i < entries.Count - 1)
                        EditorGUILayout.Space(2f);
                }
            }
        }

        /// <summary>Avatar 付き Animator ごとに元 FBX のヘッダメタデータを読み取ってキャッシュする。</summary>
        private void Collect(GameObject target)
        {
            cachedTarget = target;
            entries = new List<Entry>();
            foreach (var animator in target.GetComponentsInChildren<Animator>(true))
            {
                if (animator == null || animator.avatar == null)
                    continue;

                CaptureDebugInfo.FbxSummary summary;
                try
                {
                    summary = CaptureDebugInfo.ReadFbxSummary(animator);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[AvatarSetupTool] デバッグ情報 (FBX) の収集に失敗しました: {e.Message}");
                    summary = null;
                }

                entries.Add(new Entry
                {
                    TargetName = animator.gameObject.name,
                    Summary = summary,
                });
            }
        }

        private static void DrawEntry(CaptureDebugInfo.FbxSummary summary)
        {
            if (summary == null)
            {
                DrawRow("FBX", "(not found)", FreshValueStyle);
                return;
            }

            DrawRow("FBX", summary.FbxPath, FreshValueStyle);
            DrawExportedRow(summary);
            if (summary.SourceFile != null)
                DrawRow("Source", summary.SourceFile, FreshValueStyle);
            if (summary.Creator != null)
                DrawRow("Creator", summary.Creator, FreshValueStyle);
        }

        private static void DrawExportedRow(CaptureDebugInfo.FbxSummary summary)
        {
            if (summary.Exported == null && summary.Application == null)
                return;

            var value = summary.Exported ?? "(不明)";
            if (summary.Application != null)
                value += $" ({summary.Application})";

            var style = FreshValueStyle;
            if (summary.ExportedTime.HasValue)
            {
                var age = ClassifyExportedAge(summary.ExportedTime.Value, DateTime.Now);
                style = age == ExportedAge.VeryStale ? VeryStaleValueStyle
                    : age == ExportedAge.Stale ? StaleValueStyle
                    : FreshValueStyle;
                value += $" — {FormatElapsed(DateTime.Now - summary.ExportedTime.Value)}";
            }

            DrawRow("Exported", value, style);
        }

        private static void DrawRow(string label, string value, GUIStyle valueStyle)
        {
            EditorGUILayout.LabelField(new GUIContent(label), new GUIContent(value, value), valueStyle);
        }

        /// <summary>エクスポート日時の経過時間を強調レベルへ分類する。</summary>
        internal static ExportedAge ClassifyExportedAge(DateTime exported, DateTime now)
        {
            var age = now - exported;
            if (age >= VeryStaleThreshold)
                return ExportedAge.VeryStale;

            return age >= StaleThreshold ? ExportedAge.Stale : ExportedAge.Fresh;
        }

        internal static string FormatElapsed(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero)
                return "未来の日時";
            if (elapsed < TimeSpan.FromHours(1))
                return $"{(int)elapsed.TotalMinutes} 分前";
            if (elapsed < TimeSpan.FromHours(48))
                return $"{(int)elapsed.TotalHours} 時間前";

            return $"{(int)elapsed.TotalDays} 日前";
        }

        private static GUIStyle FreshValueStyle
            => freshValueStyle ?? (freshValueStyle = new GUIStyle(EditorStyles.label)
            {
                wordWrap = true,
            });

        private static GUIStyle StaleValueStyle
            => staleValueStyle ?? (staleValueStyle = MakeColoredStyle(
                CheckSeverityUi.GetColor(CheckSeverity.Recommended), FontStyle.Normal));

        private static GUIStyle VeryStaleValueStyle
            => veryStaleValueStyle ?? (veryStaleValueStyle = MakeColoredStyle(
                CheckSeverityUi.GetColor(CheckSeverity.Required), FontStyle.Bold));

        private static GUIStyle MakeColoredStyle(Color color, FontStyle fontStyle)
        {
            var style = new GUIStyle(EditorStyles.label)
            {
                wordWrap = true,
                fontStyle = fontStyle,
            };
            style.normal.textColor = color;
            style.hover.textColor = color;
            return style;
        }
    }
}
