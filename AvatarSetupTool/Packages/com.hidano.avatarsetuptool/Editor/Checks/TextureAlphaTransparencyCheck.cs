using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// アルファチャンネルを持つ参照テクスチャが Alpha Is Transparency に設定されているか、
    /// または参照元マテリアルがすべて Cutout として扱っているかを検査するビルトインチェックです。
    /// </summary>
    internal sealed class TextureAlphaTransparencyCheck : AvatarCheckDefinition
    {
        public override string CheckId => "com.hidano.avatarsetuptool.texture-alpha-transparency";
        public override string DisplayName => "Texture Alpha Is Transparency";
        public override string Description => "アルファチャンネルを持つ参照テクスチャが Alpha Is Transparency、または Cutout マテリアル専用として設定されていることを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Recommended;
        public override bool SupportsFix => true;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var findings = new List<CheckFinding>();
            foreach (var path in CollectIssuePaths(context))
                findings.Add(new CheckFinding(
                    path,
                    "アルファチャンネルがありますが Alpha Is Transparency が無効で、Cutout 以外のマテリアルから参照されています"));

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Fail(findings);
        }

        public override CheckFixResult ApplyFix(CheckFixContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var skipped = new List<CheckFinding>();
            var fixedCount = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var path in CollectIssuePaths(context.Context))
                {
                    try
                    {
                        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                        importer.alphaIsTransparency = true;
                        importer.SaveAndReimport();
                        fixedCount++;
                    }
                    catch (Exception exception)
                    {
                        skipped.Add(new CheckFinding(
                            path,
                            $"Alpha Is Transparency の修正中にエラーが発生したためスキップしました: {exception.Message}"));
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return CheckFixResult.Done(fixedCount, skipped);
        }

        /// <summary>
        /// 指摘対象のテクスチャパスを収集します。アルファチャンネルが無い、アルファ入力を
        /// 使わない、Alpha Is Transparency が有効、参照元がすべて Cutout のものは対象外です。
        /// </summary>
        private static List<string> CollectIssuePaths(CheckContext context)
        {
            var issues = new List<string>();
            foreach (var pair in CollectTextureUsage(context.Root))
            {
                var importer = AssetImporter.GetAtPath(pair.Key) as TextureImporter;
                if (importer == null
                    || !importer.DoesSourceTextureHaveAlpha()
                    || importer.alphaSource == TextureImporterAlphaSource.None
                    || importer.alphaIsTransparency)
                    continue;

                var allCutout = true;
                foreach (var material in pair.Value)
                {
                    if (!IsCutoutMaterial(material))
                    {
                        allCutout = false;
                        break;
                    }
                }

                if (!allCutout)
                    issues.Add(pair.Key);
            }

            issues.Sort(StringComparer.Ordinal);
            return issues;
        }

        /// <summary>参照テクスチャのアセットパスごとに、参照元マテリアルの一覧を集めます。</summary>
        private static Dictionary<string, List<Material>> CollectTextureUsage(GameObject root)
        {
            var usage = new Dictionary<string, List<Material>>(StringComparer.Ordinal);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                        continue;

                    foreach (var propertyName in material.GetTexturePropertyNames())
                    {
                        var texture = material.GetTexture(propertyName);
                        var path = texture == null ? null : AssetDatabase.GetAssetPath(texture);
                        if (string.IsNullOrEmpty(path))
                            continue;

                        if (!usage.TryGetValue(path, out var materials))
                        {
                            materials = new List<Material>();
                            usage.Add(path, materials);
                        }

                        if (!materials.Contains(material))
                            materials.Add(material);
                    }
                }
            }

            return usage;
        }

        /// <summary>
        /// マテリアルがアルファテスト (Cutout) として描画するかどうか。
        /// Built-in / URP のキーワードと RenderType タグ、AlphaTest 帯のレンダーキューで判定します。
        /// </summary>
        private static bool IsCutoutMaterial(Material material)
        {
            if (material.IsKeywordEnabled("_ALPHATEST_ON"))
                return true;

            if (material.GetTag("RenderType", false) == "TransparentCutout")
                return true;

            return material.renderQueue >= 2450 && material.renderQueue < 2500;
        }
    }
}
