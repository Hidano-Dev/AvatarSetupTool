using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class MaterialMissingTextureCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.MaterialMissingTextureCheck";
        private const string FolderName = "MaterialMissingTextureCheckTests";
        private const string Folder = "Assets/" + FolderName;
        private const string TexturePath = Folder + "/Texture.png";
        private const string MaterialPath = Folder + "/Material.mat";

        private readonly List<UnityEngine.Object> temporaries = new List<UnityEngine.Object>();
        private AvatarCheckDefinition check;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets", FolderName);
            check = CreateCheck();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var temporary in temporaries)
            {
                if (temporary != null)
                    UnityEngine.Object.DestroyImmediate(temporary);
            }

            temporaries.Clear();
            UnityEngine.Object.DestroyImmediate(check);
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.Refresh();
        }

        [Test]
        public void Metadata_UsesBuiltinIdAndRecommendedSeverity()
        {
            Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.material-missing-texture"));
            Assert.That(check.DefaultSeverity, Is.EqualTo(CheckSeverity.Recommended));
            Assert.That(check.SupportsFix, Is.False);
            Assert.That(check.GetType().IsSealed, Is.True);
        }

        [Test]
        public void Evaluate_ReportsDeletedTextureOfMaterialAssetOncePerMaterial()
        {
            var textureGuid = CreateMaterialAssetWithDeletedTexture();
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            // 同じ Material を複数の Renderer が使っていても指摘は 1 件にまとめる
            var root = CreateRoot(material, material);

            var result = check.Evaluate(new CheckContext(root));

            Assert.That(result.Passed, Is.False);
            Assert.That(result.Findings, Has.Count.EqualTo(1));
            Assert.That(result.Findings[0].TargetPath, Is.EqualTo(MaterialPath));
            Assert.That(result.Findings[0].Message, Does.Contain("_MainTex"));
            Assert.That(result.Findings[0].Message, Does.Contain("Missing"));
            Assert.That(result.Findings[0].Message, Does.Contain(textureGuid));
            // メインアセットの Material は対象パスで特定できるので名前を重ねない
            Assert.That(result.Findings[0].Message, Does.Not.Contain("Material「"));
        }

        [Test]
        public void Evaluate_ReportsSceneMaterialWithRendererPathAndMaterialName()
        {
            var material = CreateMaterialWithDestroyedTexture("Standard");
            material.name = "BodyMat";
            var root = CreateRoot(material);

            var result = check.Evaluate(new CheckContext(root));

            Assert.That(result.Passed, Is.False);
            Assert.That(result.Findings, Has.Count.EqualTo(1));
            Assert.That(result.Findings[0].TargetPath, Is.EqualTo("Avatar/Renderer0"));
            Assert.That(result.Findings[0].Message, Does.Contain("BodyMat"));
            Assert.That(result.Findings[0].Message, Does.Contain("Missing"));
        }

        [Test]
        public void Evaluate_PassesForUnassignedAndValidTextures()
        {
            var texture = Track(new Texture2D(4, 4));
            var material = Track(new Material(Shader.Find("Standard")));
            // _MainTex は有効な参照、それ以外は未割り当て (None)。どちらも Missing とは区別して合格にする
            material.mainTexture = texture;
            var root = CreateRoot(material, null);

            var result = check.Evaluate(new CheckContext(root));

            Assert.That(result.Passed, Is.True);
            Assert.That(result.Findings, Is.Empty);
        }

        [Test]
        public void Evaluate_PassesWithNoteWhenPropertyIsUnusedByCurrentShader()
        {
            var material = CreateMaterialWithDestroyedTexture("Standard");
            // シェーダーを切り替えても旧シェーダーのプロパティ (_MainTex) は Material に残り続ける
            material.shader = Shader.Find("Unlit/Color");
            Assert.That(material.shader.FindPropertyIndex("_MainTex"), Is.LessThan(0));
            var root = CreateRoot(material);

            var result = check.Evaluate(new CheckContext(root));

            Assert.That(result.Passed, Is.True);
            Assert.That(result.Findings, Has.Count.EqualTo(1));
            Assert.That(result.Findings[0].Message, Does.Contain("_MainTex"));
            Assert.That(result.Findings[0].Message, Does.Contain("使わない"));
        }

        [Test]
        public void Evaluate_ReportsMissingTextureOfParentMaterial()
        {
            CreateMaterialAssetWithDeletedTexture();
            var parent = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            var variant = Track(new Material(Shader.Find("Standard")));
            variant.parent = parent;
            var root = CreateRoot(variant);

            var result = check.Evaluate(new CheckContext(root));

            Assert.That(result.Passed, Is.False);
            Assert.That(result.Findings, Has.Some.Matches<CheckFinding>(finding =>
                finding.TargetPath == MaterialPath && finding.Message.Contains("Missing")));
        }

        /// <summary>テクスチャを参照する Material アセットを作り、テクスチャだけを削除します。削除したテクスチャの GUID を返します。</summary>
        private string CreateMaterialAssetWithDeletedTexture()
        {
            var source = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            File.WriteAllBytes(Path.Combine(Application.dataPath, FolderName, "Texture.png"), source.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(source);
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);

            var material = new Material(Shader.Find("Standard"));
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            AssetDatabase.CreateAsset(material, MaterialPath);
            AssetDatabase.SaveAssets();

            var guid = AssetDatabase.AssetPathToGUID(TexturePath);
            Assert.That(guid, Is.Not.Empty);
            AssetDatabase.DeleteAsset(TexturePath);
            return guid;
        }

        /// <summary>_MainTex が破棄済みテクスチャを指す (= Missing) シーン上の Material を作ります。</summary>
        private Material CreateMaterialWithDestroyedTexture(string shaderName)
        {
            var material = Track(new Material(Shader.Find(shaderName)));
            var texture = new Texture2D(4, 4);
            material.mainTexture = texture;
            UnityEngine.Object.DestroyImmediate(texture);
            return material;
        }

        /// <summary>渡した Material を 1 つずつ持つ Renderer (Avatar/Renderer0, 1, ...) を作ります。</summary>
        private GameObject CreateRoot(params Material[] materials)
        {
            var root = Track(new GameObject("Avatar"));
            for (var i = 0; i < materials.Length; i++)
            {
                var child = new GameObject("Renderer" + i);
                child.transform.SetParent(root.transform);
                child.AddComponent<MeshRenderer>().sharedMaterial = materials[i];
            }

            return root;
        }

        private T Track<T>(T temporary) where T : UnityEngine.Object
        {
            temporaries.Add(temporary);
            return temporary;
        }

        private static AvatarCheckDefinition CreateCheck()
        {
            var type = typeof(AvatarCheckDefinition).Assembly.GetType(CheckTypeName);
            Assert.That(type, Is.Not.Null);
            return (AvatarCheckDefinition)Activator.CreateInstance(type, true);
        }
    }
}
