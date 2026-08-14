using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>子階層の全 GameObject に完全に同じ名前のノードが無いかを検査するビルトインチェックです。</summary>
    internal sealed class DuplicateNodeNameCheck : AvatarCheckDefinition
    {
        /// <summary>指摘メッセージに列挙するパスの上限。超過分は件数だけ示す。</summary>
        private const int MaxListedPaths = 5;

        public override string CheckId => "com.hidano.avatarsetuptool.duplicate-node-name";
        public override string DisplayName => "同名ノード";
        public override string Description => "子階層の全 GameObject に完全に同じ名前のノードが無いことを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Info;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var root = context.Root.transform;
            var pathsByName = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var names = new List<string>();
            foreach (var transform in context.Root.GetComponentsInChildren<Transform>(true))
            {
                if (transform == root)
                    continue;

                if (!pathsByName.TryGetValue(transform.name, out var paths))
                {
                    paths = new List<string>();
                    pathsByName.Add(transform.name, paths);
                    names.Add(transform.name);
                }

                paths.Add(CheckHierarchyPath.Get(transform, root));
            }

            var findings = new List<CheckFinding>();
            foreach (var name in names)
            {
                var paths = pathsByName[name];
                if (paths.Count < 2)
                    continue;

                var listed = string.Join(", ", paths.GetRange(0, Math.Min(paths.Count, MaxListedPaths)));
                if (paths.Count > MaxListedPaths)
                    listed += $" 他 {paths.Count - MaxListedPaths} 件";

                findings.Add(new CheckFinding(
                    name,
                    $"同じ名前のノードが {paths.Count} 個あります: {listed}"));
            }

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Fail(findings);
        }
    }
}
