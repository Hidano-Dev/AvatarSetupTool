using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    /// <summary>最小 FBX を実際にインポートして FBX 設定チェックを検証します。</summary>
    public class FbxImportSettingsCheckIntegrationTests
    {
        private const string FixturePath = "Packages/com.hidano.avatarsetuptool/Tests/Editor/Fixtures/MinimalCubeBinary.fbx";
        private const string AssetPath = "Assets/FbxImportSettingsCheckIntegrationTests.fbx";
        private const string GeneratedMaterialPath = "Assets/Materials/FbxImportSettingsCheckIntegrationTests-cubeMat.mat";

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(AssetPath);
            Assert.That(AssetDatabase.CopyAsset(FixturePath, AssetPath), Is.True);
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceUpdate);
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(AssetPath);
            AssetDatabase.DeleteAsset(GeneratedMaterialPath);
            AssetDatabase.DeleteAsset("Assets/Materials");
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        }

        [Test]
        public void Evaluate_ReportsAllThreeMisconfiguredFbxSettings()
        {
            var importer = AssetImporter.GetAtPath(AssetPath) as ModelImporter;
            Assert.That(importer, Is.Not.Null);

            importer.isReadable = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importBlendShapeNormals = ModelImporterNormals.None;
            importer.SaveAndReimport();

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPath);
            Assert.That(asset, Is.Not.Null);

            var check = CreateCheck();
            try
            {
                using (var instance = TemporaryAvatarInstance.Create(asset))
                {
                    // Model アセットのルートはインポート済みプレハブのため直接コンポーネントを追加せず、
                    // 同じプレビューシーン内のラッパーを Avatar ルートとして使用します。
                    var avatarRoot = new GameObject("AvatarRoot");
                    SceneManager.MoveGameObjectToScene(avatarRoot, instance.Root.scene);
                    instance.Root.transform.SetParent(avatarRoot.transform, false);
                    var animator = avatarRoot.AddComponent<Animator>();
                    var avatar = AvatarBuilder.BuildGenericAvatar(avatarRoot, string.Empty);
                    animator.avatar = avatar;

                    var result = check.Evaluate(new CheckContext(avatarRoot));

                    Assert.That(result.Passed, Is.False);
                    Assert.That(result.Findings, Has.Count.EqualTo(3));
                    Assert.That(result.Findings.All(finding => finding.TargetPath == AssetPath), Is.True);
                    Assert.That(result.Findings.Select(finding => finding.Message), Has.Some.Contains("isReadable"));
                    Assert.That(result.Findings.Select(finding => finding.Message), Has.Some.Contains("animationType"));
                    Assert.That(result.Findings.Select(finding => finding.Message), Has.Some.Contains("importBlendShapeNormals"));
                    Assert.That(result.Findings.Single(finding => finding.Message.Contains("animationType")).Message,
                        Does.Contain("Generic アバターとして運用する場合"));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void ApplyFix_RepairsAllThreeSettingsAndEvaluatePasses()
        {
            var importer = AssetImporter.GetAtPath(AssetPath) as ModelImporter;
            Assert.That(importer, Is.Not.Null);

            importer.isReadable = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importBlendShapeNormals = ModelImporterNormals.None;
            importer.SaveAndReimport();

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPath);
            Assert.That(asset, Is.Not.Null);

            var check = CreateCheck();
            try
            {
                using (var instance = TemporaryAvatarInstance.Create(asset))
                {
                    var avatarRoot = new GameObject("AvatarRoot");
                    SceneManager.MoveGameObjectToScene(avatarRoot, instance.Root.scene);
                    instance.Root.transform.SetParent(avatarRoot.transform, false);
                    var animator = avatarRoot.AddComponent<Animator>();
                    var avatar = AvatarBuilder.BuildGenericAvatar(avatarRoot, string.Empty);
                    animator.avatar = avatar;

                    LogAssert.ignoreFailingMessages = true;
                    CheckFixResult fixResult;
                    try
                    {
                        fixResult = check.ApplyFix(new CheckFixContext(
                            new CheckContext(avatarRoot),
                            canPersistComponentEdits: false,
                            registerComponentEdit: _ => { }));
                    }
                    finally
                    {
                        LogAssert.ignoreFailingMessages = false;
                    }

                    Assert.That(fixResult.FixedCount, Is.EqualTo(3));
                    Assert.That(fixResult.Skipped.Count, Is.EqualTo(0));

                    var result = check.Evaluate(new CheckContext(avatarRoot));
                    Assert.That(result.Passed, Is.True,
                        string.Join(" | ", result.Findings.Select(finding => finding.Message)));
                    Assert.That(result.Findings.Count, Is.EqualTo(0));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void Prop_DoesNotRequireHumanoidRig_AndFixKeepsAnimationType()
        {
            var importer = AssetImporter.GetAtPath(AssetPath) as ModelImporter;
            Assert.That(importer, Is.Not.Null);

            importer.isReadable = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importBlendShapeNormals = ModelImporterNormals.None;
            importer.SaveAndReimport();

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(AssetPath);
            Assert.That(asset, Is.Not.Null);

            var check = CreateCheck();
            try
            {
                using (var instance = TemporaryAvatarInstance.Create(asset))
                {
                    // Avatar 付き Animator を持たないプロップとしてルート全体を検査する
                    var context = new CheckContext(instance.Root);
                    Assert.That(context.IsProp, Is.True);

                    var result = check.Evaluate(context);
                    Assert.That(result.Passed, Is.False);
                    Assert.That(result.Findings, Has.Count.EqualTo(2));
                    Assert.That(result.Findings.Select(finding => finding.Message), Has.None.Contains("animationType"),
                        "プロップではリグ (animationType) を検査しないこと");

                    LogAssert.ignoreFailingMessages = true;
                    CheckFixResult fixResult;
                    try
                    {
                        fixResult = check.ApplyFix(new CheckFixContext(
                            new CheckContext(instance.Root),
                            canPersistComponentEdits: false,
                            registerComponentEdit: _ => { }));
                    }
                    finally
                    {
                        LogAssert.ignoreFailingMessages = false;
                    }

                    Assert.That(fixResult.FixedCount, Is.EqualTo(2));
                    var reimported = AssetImporter.GetAtPath(AssetPath) as ModelImporter;
                    Assert.That(reimported.animationType, Is.EqualTo(ModelImporterAnimationType.None),
                        "プロップの Fix で Humanoid へ変換しないこと");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        private static AvatarCheckDefinition CreateCheck()
        {
            var type = typeof(AvatarCheckDefinition).Assembly.GetType(
                "Hidano.AvatarSetupTool.Editor.FbxImportSettingsCheck");
            Assert.That(type, Is.Not.Null);
            return (AvatarCheckDefinition)Activator.CreateInstance(type, true);
        }
    }
}
