using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class TextureAlphaTransparencyCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.TextureAlphaTransparencyCheck";
        private const string AssetPath = "Assets/TextureAlphaTransparencyCheckTest.png";
        private string absolutePath;

        [SetUp]
        public void SetUp()
        {
            absolutePath = Path.Combine(Application.dataPath, "TextureAlphaTransparencyCheckTest.png");
            AssetDatabase.DeleteAsset(AssetPath);
            File.WriteAllBytes(absolutePath, BuildPngWithAlpha(64, 64));
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceUpdate);
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(AssetPath);
            if (File.Exists(absolutePath)) File.Delete(absolutePath);
            if (File.Exists(absolutePath + ".meta")) File.Delete(absolutePath + ".meta");
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        }

        [Test]
        public void Metadata_UsesBuiltinIdAndRecommendedSeverity()
        {
            var check = CreateCheck();
            try
            {
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.texture-alpha-transparency"));
                Assert.That(check.DefaultSeverity, Is.EqualTo(CheckSeverity.Recommended));
                Assert.That(check.SupportsFix, Is.True);
                Assert.That(check.GetType().IsSealed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void Evaluate_ReportsAlphaTextureWithoutAlphaIsTransparency()
        {
            var root = CreateRootReferencingTexture(out var material);
            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].TargetPath, Is.EqualTo(AssetPath));
                Assert.That(result.Findings[0].Message, Does.Contain("Alpha Is Transparency"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Evaluate_PassesWhenAlphaIsTransparencyIsEnabled()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetPath);
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();

            var root = CreateRootReferencingTexture(out var material);
            var check = CreateCheck();
            try
            {
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Evaluate_PassesWhenAllReferencingMaterialsAreCutout()
        {
            var root = CreateRootReferencingTexture(out var material);
            material.EnableKeyword("_ALPHATEST_ON");
            var check = CreateCheck();
            try
            {
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ApplyFix_EnablesAlphaIsTransparencyAndEvaluatePasses()
        {
            var root = CreateRootReferencingTexture(out var material);
            var check = CreateCheck();
            try
            {
                var fixResult = check.ApplyFix(new CheckFixContext(
                    new CheckContext(root),
                    canPersistComponentEdits: false,
                    registerComponentEdit: _ => { }));

                Assert.That(fixResult.FixedCount, Is.EqualTo(1));
                Assert.That(fixResult.Skipped, Is.Empty);

                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetPath);
                Assert.That(importer.alphaIsTransparency, Is.True);
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject CreateRootReferencingTexture(out Material material)
        {
            var root = new GameObject("Avatar");
            var renderer = root.AddComponent<MeshRenderer>();
            material = new Material(Shader.Find("Standard"));
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetPath);
            renderer.sharedMaterial = material;
            return root;
        }

        private static AvatarCheckDefinition CreateCheck()
        {
            var type = typeof(AvatarCheckDefinition).Assembly.GetType(CheckTypeName);
            Assert.That(type, Is.Not.Null);
            return (AvatarCheckDefinition)Activator.CreateInstance(type, true);
        }

        /// <summary>半透明ピクセルを含む PNG (アルファチャンネルあり) を作る。</summary>
        private static byte[] BuildPngWithAlpha(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[width * height];
                for (var i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color32(255, 255, 255, 128);

                texture.SetPixels32(pixels);
                texture.Apply();
                return texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
