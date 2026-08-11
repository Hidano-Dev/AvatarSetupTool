using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>Avatar が参照する FBX の ModelImporter 設定を検査するビルトインチェックです。</summary>
    internal sealed class FbxImportSettingsCheck : AvatarCheckDefinition
    {
        public override string CheckId => "com.hidano.avatarsetuptool.fbx-import-settings";
        public override string DisplayName => "FBX Import Settings";
        public override string Description => "Avatar の元 FBX に必要な ModelImporter 設定を検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Recommended;
        public override bool SupportsFix => true;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var findings = new List<CheckFinding>();
            var hasFailure = false;
            foreach (var avatar in context.Avatars)
            {
                var assetPath = context.ResolveModelAssetPath(avatar);
                if (string.IsNullOrEmpty(assetPath))
                {
                    findings.Add(new CheckFinding(
                        GetHierarchyPath(avatar.transform, context.Root.transform),
                        "元 FBX を特定できないため検査をスキップします。"));
                    continue;
                }

                var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (importer == null)
                {
                    findings.Add(new CheckFinding(
                        assetPath,
                        $"ModelImporter を取得できないため検査をスキップします (現在値: {assetPath})。"));
                    continue;
                }

                if (!importer.isReadable)
                {
                    hasFailure = true;
                    findings.Add(new CheckFinding(
                        assetPath,
                        $"isReadable が無効です (現在値: false / 期待値: true)。"));
                }

                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    hasFailure = true;
                    findings.Add(new CheckFinding(
                        assetPath,
                        $"animationType が Human ではありません (現在値: {importer.animationType} / 期待値: Human)。Generic アバターとして運用する場合は、ラベル上書きアセット (Check Severity Override) で本項目を情報へ変更できます。"));
                }

                if (importer.importBlendShapeNormals != ModelImporterNormals.Import)
                {
                    hasFailure = true;
                    findings.Add(new CheckFinding(
                        assetPath,
                        $"importBlendShapeNormals が Import ではありません (現在値: {importer.importBlendShapeNormals} / 期待値: Import)。"));
                }
            }

            if (hasFailure)
                return CheckEvaluation.Fail(findings);

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Pass(findings);
        }

        public override CheckFixResult ApplyFix(CheckFixContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var fixedCount = 0;
            var skipped = new List<CheckFinding>();
            var processedAssetPaths = new HashSet<string>(StringComparer.Ordinal);

            foreach (var avatar in context.Context.Avatars)
            {
                var assetPath = context.Context.ResolveModelAssetPath(avatar);
                if (string.IsNullOrEmpty(assetPath))
                {
                    skipped.Add(new CheckFinding(
                        GetHierarchyPath(avatar.transform, context.Context.Root.transform),
                        "元 FBX を特定できないため修正をスキップしました。"));
                    continue;
                }

                if (!processedAssetPaths.Add(assetPath))
                    continue;

                var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                if (importer == null)
                {
                    skipped.Add(new CheckFinding(
                        assetPath,
                        $"ModelImporter を取得できないため修正をスキップしました (現在値: {assetPath})。"));
                    continue;
                }

                var changed = false;
                if (!importer.isReadable)
                {
                    importer.isReadable = true;
                    fixedCount++;
                    changed = true;
                }

                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    fixedCount++;
                    changed = true;
                }

                if (importer.importBlendShapeNormals != ModelImporterNormals.Import)
                {
                    importer.importBlendShapeNormals = ModelImporterNormals.Import;
                    fixedCount++;
                    changed = true;
                }

                if (changed)
                    importer.SaveAndReimport();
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
