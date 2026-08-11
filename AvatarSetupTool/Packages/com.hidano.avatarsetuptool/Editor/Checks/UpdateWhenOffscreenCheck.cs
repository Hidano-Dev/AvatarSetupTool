using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// 対象配下の SkinnedMeshRenderer で Update When Offscreen が有効かを検査するビルトインチェックです。
    /// </summary>
    internal sealed class UpdateWhenOffscreenCheck : AvatarCheckDefinition
    {
        public override string CheckId => "com.hidano.avatarsetuptool.update-when-offscreen";
        public override string DisplayName => "Update When Offscreen";
        public override string Description => "対象アバター内の SkinnedMeshRenderer で Update When Offscreen が有効であることを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Recommended;
        public override bool SupportsFix => true;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var findings = new List<CheckFinding>();
            var renderers = context.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer == null || renderer.updateWhenOffscreen)
                    continue;

                findings.Add(new CheckFinding(
                    GetHierarchyPath(renderer.transform, context.Root.transform),
                    "Update When Offscreen が無効です"));
            }

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Fail(findings);
        }

        public override CheckFixResult ApplyFix(CheckFixContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var fixedCount = 0;
            var skipped = new List<CheckFinding>();
            var renderers = context.Context.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (var renderer in renderers)
            {
                if (renderer == null || renderer.updateWhenOffscreen)
                    continue;

                var targetPath = GetHierarchyPath(renderer.transform, context.Context.Root.transform);
                if (!context.CanPersistComponentEdits)
                {
                    skipped.Add(new CheckFinding(
                        targetPath,
                        "コンポーネント編集を永続化できないためスキップしました"));
                    continue;
                }

                context.RegisterComponentEdit(renderer);
                renderer.updateWhenOffscreen = true;
                fixedCount++;
            }

            return CheckFixResult.Done(fixedCount, skipped);
        }

        private static string GetHierarchyPath(Transform transform, Transform root)
        {
            var names = new List<string>();
            for (var current = transform; current != null; current = current.parent)
            {
                names.Add(current.name);
                if (current == root)
                    break;
            }

            names.Reverse();
            return string.Join("/", names.ToArray());
        }
    }
}
