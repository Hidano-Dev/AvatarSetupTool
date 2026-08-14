using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class TextureCompressionCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.TextureCompressionCheck";
        private const string AssetPath = "Assets/TextureCompressionCheckTest.png";
        private string absolutePath;

        [SetUp]
        public void SetUp()
        {
            absolutePath = Path.Combine(Application.dataPath, "TextureCompressionCheckTest.png");
            AssetDatabase.DeleteAsset(AssetPath);
            File.WriteAllBytes(absolutePath, BuildPng(64, 64));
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
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.texture-compression"));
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
        public void Evaluate_ReportsUncompressedTexture()
        {
            SetCompression(TextureImporterCompression.Uncompressed);
            var root = CreateRootReferencingTexture(out var material);
            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].TargetPath, Is.EqualTo(AssetPath));
                Assert.That(result.Findings[0].Message, Does.Contain("None"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Evaluate_PassesForCompressedTexture()
        {
            SetCompression(TextureImporterCompression.Compressed);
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
        public void ApplyFix_EnablesCompressionAndEvaluatePasses()
        {
            SetCompression(TextureImporterCompression.Uncompressed);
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
                Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Compressed));
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void SetCompression(TextureImporterCompression compression)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetPath);
            importer.textureCompression = compression;
            importer.SaveAndReimport();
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

        private static byte[] BuildPng(int width, int height)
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
