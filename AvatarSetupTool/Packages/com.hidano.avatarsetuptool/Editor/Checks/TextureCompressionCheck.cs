using System;
using System.Collections.Generic;
using UnityEditor;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>参照テクスチャの Compression が None (無圧縮) になっていないかを検査するビルトインチェックです。</summary>
    internal sealed class TextureCompressionCheck : AvatarCheckDefinition
    {
        public override string CheckId => "com.hidano.avatarsetuptool.texture-compression";
        public override string DisplayName => "Texture Compression";
        public override string Description => "参照テクスチャの Compression が None (無圧縮) になっていないことを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Recommended;
        public override bool SupportsFix => true;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var findings = new List<CheckFinding>();
            foreach (var path in CollectUncompressedPaths(context))
                findings.Add(new CheckFinding(path, "Compression が None (無圧縮) です"));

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
                foreach (var path in CollectUncompressedPaths(context.Context))
                {
                    try
                    {
                        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                        importer.textureCompression = TextureImporterCompression.Compressed;
                        importer.SaveAndReimport();
                        fixedCount++;
                    }
                    catch (Exception exception)
                    {
                        skipped.Add(new CheckFinding(
                            path,
                            $"Compression の修正中にエラーが発生したためスキップしました: {exception.Message}"));
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return CheckFixResult.Done(fixedCount, skipped);
        }

        private static List<string> CollectUncompressedPaths(CheckContext context)
        {
            var paths = new List<string>();
            foreach (var path in context.CollectReferencedTexturePaths())
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer != null
                    && importer.textureCompression == TextureImporterCompression.Uncompressed)
                    paths.Add(path);
            }

            return paths;
        }
    }
}
