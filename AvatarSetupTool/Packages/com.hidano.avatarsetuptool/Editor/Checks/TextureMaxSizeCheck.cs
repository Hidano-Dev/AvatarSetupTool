using System;
using System.Collections.Generic;
using UnityEditor;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>参照テクスチャの maxTextureSize が実解像度に合っているかを検査するビルトインチェックです。</summary>
    internal sealed class TextureMaxSizeCheck : AvatarCheckDefinition
    {
        public override string CheckId => "com.hidano.avatarsetuptool.texture-max-size";
        public override string DisplayName => "Texture maxTextureSize";
        public override string Description => "参照テクスチャの maxTextureSize が実解像度に基づく基準値と一致することを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Recommended;
        public override bool SupportsFix => true;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var texturePaths = context.CollectReferencedTexturePaths();
            if (texturePaths.Count == 0)
            {
                return CheckEvaluation.Pass(new[]
                {
                    new CheckFinding(context.Root.name, "参照テクスチャがありません。")
                });
            }

            var report = TextureMaxSizeValidator.Validate(texturePaths, null);
            var findings = new List<CheckFinding>(report.Issues.Count);
            foreach (var issue in report.Issues)
            {
                findings.Add(new CheckFinding(
                    issue.AssetPath,
                    $"maxTextureSize {issue.CurrentMaxSize} → 最適値 {issue.OptimalMaxSize} ({issue.Width}x{issue.Height})"));
            }

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Fail(findings);
        }

        public override CheckFixResult ApplyFix(CheckFixContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var report = TextureMaxSizeValidator.Validate(
                context.Context.CollectReferencedTexturePaths(),
                null);
            var skipped = new List<CheckFinding>();
            var fixedCount = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var issue in report.Issues)
                {
                    try
                    {
                        var importer = AssetImporter.GetAtPath(issue.AssetPath) as TextureImporter;
                        if (importer == null)
                        {
                            skipped.Add(new CheckFinding(
                                issue.AssetPath,
                                "TextureImporter を取得できないため修正をスキップしました。"));
                            continue;
                        }

                        importer.maxTextureSize = issue.OptimalMaxSize;
                        importer.SaveAndReimport();
                        fixedCount++;
                    }
                    catch (Exception exception)
                    {
                        skipped.Add(new CheckFinding(
                            issue.AssetPath,
                            $"maxTextureSize の修正中にエラーが発生したためスキップしました: {exception.Message}"));
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return CheckFixResult.Done(fixedCount, skipped);
        }
    }
}
