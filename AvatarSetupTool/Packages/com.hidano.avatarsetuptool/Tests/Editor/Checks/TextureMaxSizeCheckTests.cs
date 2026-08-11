using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class TextureMaxSizeCheckTests
    {
        private const string AssetPath = "Assets/TextureMaxSizeCheckTest.png";
        private string absolutePath;

        [SetUp]
        public void SetUp()
        {
            absolutePath = Path.Combine(Application.dataPath, "TextureMaxSizeCheckTest.png");
            AssetDatabase.DeleteAsset(AssetPath);
            File.WriteAllBytes(absolutePath, BuildPngHeader(4096, 2048));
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
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.texture-max-size"));
                Assert.That(check.DefaultSeverity, Is.EqualTo(CheckSeverity.Recommended));
                Assert.That(check.GetType().IsSealed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void Evaluate_ReportsMaxTextureSizeMismatch()
        {
            var importer = AssetImporter.GetAtPath(AssetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();

            var root = new GameObject("Avatar");
            var renderer = root.AddComponent<MeshRenderer>();
            var material = new Material(Shader.Find("Standard"));
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetPath);
            renderer.sharedMaterial = material;
            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].TargetPath, Is.EqualTo(AssetPath));
                Assert.That(result.Findings[0].Message, Does.Contain("maxTextureSize 2048"));
                Assert.That(result.Findings[0].Message, Does.Contain("最適値 4096"));
                Assert.That(result.Findings[0].Message, Does.Contain("4096x2048"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ApplyFix_RepairsMaxTextureSizeAndEvaluatePasses()
        {
            var importer = AssetImporter.GetAtPath(AssetPath) as TextureImporter;
            Assert.That(importer, Is.Not.Null);
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();

            var root = new GameObject("Avatar");
            var renderer = root.AddComponent<MeshRenderer>();
            var material = new Material(Shader.Find("Standard"));
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetPath);
            renderer.sharedMaterial = material;
            var check = CreateCheck();
            try
            {
                var fixResult = check.ApplyFix(new CheckFixContext(
                    new CheckContext(root),
                    canPersistComponentEdits: false,
                    registerComponentEdit: _ => { }));

                Assert.That(fixResult.FixedCount, Is.EqualTo(1));
                Assert.That(fixResult.Skipped, Is.Empty);

                importer = AssetImporter.GetAtPath(AssetPath) as TextureImporter;
                Assert.That(importer.maxTextureSize, Is.EqualTo(4096));
                var result = check.Evaluate(new CheckContext(root));
                Assert.That(result.Passed, Is.True);
                Assert.That(result.Findings, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Evaluate_PassesWithInfoWhenNoTexturesAreReferenced()
        {
            var root = new GameObject("Avatar");
            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.True);
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].Message, Does.Contain("テクスチャ"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static AvatarCheckDefinition CreateCheck()
        {
            var type = typeof(AvatarCheckDefinition).Assembly.GetType(
                "Hidano.AvatarSetupTool.Editor.TextureMaxSizeCheck");
            Assert.That(type, Is.Not.Null);
            return (AvatarCheckDefinition)Activator.CreateInstance(type, true);
        }

        private static byte[] BuildPngHeader(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                return texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
