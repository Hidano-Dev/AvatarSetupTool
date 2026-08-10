using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CheckItemCatalogTests
    {
        private const string Folder = "Assets/CheckItemCatalogTests";

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.CreateFolder("Assets", "CheckItemCatalogTests");
            AssetDatabase.Refresh();
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.Refresh();
        }

        [Test]
        public void Load_CollectsValidDefinitionsAndExcludesEmptyIdsWithWarning()
        {
            CreateDefinition("Assets/CheckItemCatalogTests/valid.asset", "test.valid");
            CreateDefinition("Assets/CheckItemCatalogTests/empty.asset", string.Empty);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(4));
            Assert.That(catalog.Items[0].SourceAssetPath, Is.Null);
            Assert.That(catalog.Items[3].Definition.CheckId, Is.EqualTo("test.valid"));
            Assert.That(catalog.Items[3].SourceAssetPath, Is.EqualTo("Assets/CheckItemCatalogTests/valid.asset"));
            Assert.That(catalog.Warnings.Count, Is.EqualTo(1));
            Assert.That(catalog.Warnings[0], Does.Contain("Assets/CheckItemCatalogTests/empty.asset"));
        }

        [Test]
        public void Load_IncludesBuiltinsInFixedOrder()
        {
            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(3));
            Assert.That(catalog.Items[0].Definition.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.update-when-offscreen"));
            Assert.That(catalog.Items[1].Definition.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.fbx-import-settings"));
            Assert.That(catalog.Items[2].Definition.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.texture-max-size"));
            Assert.That(catalog.Items[0].SourceAssetPath, Is.Null);
            Assert.That(catalog.Items[1].SourceAssetPath, Is.Null);
            Assert.That(catalog.Items[2].SourceAssetPath, Is.Null);
        }

        [Test]
        public void Load_ResolvesDuplicateAssetIdsByOrdinalPath()
        {
            CreateDefinition("Assets/CheckItemCatalogTests/z-duplicate.asset", "test.duplicate");
            CreateDefinition("Assets/CheckItemCatalogTests/a-duplicate.asset", "test.duplicate");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(4));
            Assert.That(catalog.Items[3].SourceAssetPath, Is.EqualTo("Assets/CheckItemCatalogTests/a-duplicate.asset"));
            Assert.That(catalog.Warnings, Has.Some.Contains("Assets/CheckItemCatalogTests/z-duplicate.asset"));
        }

        [Test]
        public void Load_BuiltinWinsWhenAssetHasSameId()
        {
            CreateDefinition(
                "Assets/CheckItemCatalogTests/builtin-duplicate.asset",
                "com.hidano.avatarsetuptool.fbx-import-settings");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(3));
            Assert.That(catalog.Items[1].Definition, Is.TypeOf<FbxImportSettingsCheck>());
            Assert.That(catalog.Items[1].SourceAssetPath, Is.Null);
            Assert.That(catalog.Warnings, Has.Some.Contains("Assets/CheckItemCatalogTests/builtin-duplicate.asset"));
        }

        [Test]
        public void Load_CollectsSeverityOverridesFromTheSameScope()
        {
            CreateDefinition("Assets/CheckItemCatalogTests/valid.asset", "test.valid");
            var overrideAsset = ScriptableObject.CreateInstance<CheckSeverityOverride>();
            var serialized = new SerializedObject(overrideAsset);
            serialized.FindProperty("targetCheckId").stringValue = "test.valid";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(overrideAsset, "Assets/CheckItemCatalogTests/override.asset");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(4));
            Assert.That(catalog.Items[0].AppliedSeverity, Is.EqualTo(CheckSeverity.Recommended));
        }

        private static void CreateDefinition(string path, string id)
        {
            var definition = ScriptableObject.CreateInstance<CatalogTestDefinition>();
            var serialized = new SerializedObject(definition);
            serialized.FindProperty("id").stringValue = id;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(definition, path);
        }
    }
}
