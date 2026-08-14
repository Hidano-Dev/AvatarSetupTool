using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>SkinnedMeshRenderer の BlendShape に 0 以外の値が入っていないかを検査するビルトインチェックです。</summary>
    internal sealed class BlendShapeNonZeroCheck : AvatarCheckDefinition
    {
        public override string CheckId => "com.hidano.avatarsetuptool.blendshape-nonzero";
        public override string DisplayName => "BlendShape 非ゼロ値";
        public override string Description => "SkinnedMeshRenderer の BlendShape に 0 以外の値が入っていないことを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Info;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var findings = new List<CheckFinding>();
            foreach (var renderer in context.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (mesh == null)
                    continue;

                var path = CheckHierarchyPath.Get(renderer.transform, context.Root.transform);
                for (var i = 0; i < mesh.blendShapeCount; i++)
                {
                    var weight = renderer.GetBlendShapeWeight(i);
                    if (Mathf.Approximately(weight, 0f))
                        continue;

                    findings.Add(new CheckFinding(
                        path,
                        $"BlendShape '{mesh.GetBlendShapeName(i)}' に {weight:0.##} が設定されています"));
                }
            }

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Fail(findings);
        }
    }
}
