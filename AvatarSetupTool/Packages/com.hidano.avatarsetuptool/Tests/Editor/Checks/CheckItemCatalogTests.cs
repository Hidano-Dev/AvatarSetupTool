using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CheckItemCatalogTests
    {
        private const string Folder = "Assets/CheckItemCatalogTests";

        /// <summary>ビルトインチェックの件数。アセット由来の項目はこの直後から並ぶ。</summary>
        private const int BuiltinCount = 9;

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

            Assert.That(catalog.Items, Has.Count.EqualTo(BuiltinCount + 1));
            Assert.That(catalog.Items[0].SourceAssetPath, Is.Null);
            Assert.That(catalog.Items[BuiltinCount].Definition.CheckId, Is.EqualTo("test.valid"));
            Assert.That(catalog.Items[BuiltinCount].SourceAssetPath, Is.EqualTo("Assets/CheckItemCatalogTests/valid.asset"));
            Assert.That(catalog.Warnings.Count, Is.EqualTo(1));
            Assert.That(catalog.Warnings[0], Does.Contain("Assets/CheckItemCatalogTests/empty.asset"));
        }

        [Test]
        public void Load_IncludesBuiltinsInFixedOrder()
        {
            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(BuiltinCount));
            var expectedIds = new[]
            {
                "com.hidano.avatarsetuptool.update-when-offscreen",
                "com.hidano.avatarsetuptool.fbx-import-settings",
                "com.hidano.avatarsetuptool.texture-max-size",
                "com.hidano.avatarsetuptool.missing-reference",
                "com.hidano.avatarsetuptool.material-missing-texture",
                "com.hidano.avatarsetuptool.texture-compression",
                "com.hidano.avatarsetuptool.texture-alpha-transparency",
                "com.hidano.avatarsetuptool.duplicate-node-name",
                "com.hidano.avatarsetuptool.blendshape-nonzero",
            };
            for (var i = 0; i < expectedIds.Length; i++)
            {
                Assert.That(catalog.Items[i].Definition.CheckId, Is.EqualTo(expectedIds[i]));
                Assert.That(catalog.Items[i].SourceAssetPath, Is.Null);
            }
        }

        [Test]
        public void Load_ResolvesDuplicateAssetIdsByOrdinalPath()
        {
            CreateDefinition("Assets/CheckItemCatalogTests/z-duplicate.asset", "test.duplicate");
            CreateDefinition("Assets/CheckItemCatalogTests/a-duplicate.asset", "test.duplicate");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(BuiltinCount + 1));
            Assert.That(catalog.Items[BuiltinCount].SourceAssetPath, Is.EqualTo("Assets/CheckItemCatalogTests/a-duplicate.asset"));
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

            Assert.That(catalog.Items, Has.Count.EqualTo(BuiltinCount));
            Assert.That(catalog.Items[1].Definition, Is.TypeOf<FbxImportSettingsCheck>());
            Assert.That(catalog.Items[1].SourceAssetPath, Is.Null);
            Assert.That(catalog.Warnings, Has.Some.Contains("Assets/CheckItemCatalogTests/builtin-duplicate.asset"));
        }

        [Test]
        public void Load_CollectsSeverityOverridesFromTheSameScope()
        {
            CreateDefinition("Assets/CheckItemCatalogTests/valid.asset", "test.valid");
            CreateOverride("Assets/CheckItemCatalogTests/override.asset", "test.valid", CheckSeverity.Info);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items, Has.Count.EqualTo(BuiltinCount + 1));
            Assert.That(catalog.Items[BuiltinCount].AppliedSeverity, Is.EqualTo(CheckSeverity.Info));
            Assert.That(catalog.Items[BuiltinCount].SeverityOverridden, Is.True);
        }

        [Test]
        public void Load_ResolvesDuplicateOverridesByOrdinalPathAndWarnsIgnoredAssets()
        {
            CreateDefinition("Assets/CheckItemCatalogTests/valid.asset", "test.valid");
            CreateOverride("Assets/CheckItemCatalogTests/z-override.asset", "test.valid", CheckSeverity.Required);
            CreateOverride("Assets/CheckItemCatalogTests/a-override.asset", "test.valid", CheckSeverity.Info);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Items[BuiltinCount].AppliedSeverity, Is.EqualTo(CheckSeverity.Info));
            Assert.That(catalog.Items[BuiltinCount].SeverityOverridden, Is.True);
            Assert.That(catalog.Warnings, Has.Some.Contains("z-override.asset"));
        }

        [Test]
        public void Load_WarnsForUnknownOverrideId()
        {
            CreateOverride("Assets/CheckItemCatalogTests/unknown-override.asset", "missing.id", CheckSeverity.Info);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });

            Assert.That(catalog.Warnings, Has.Some.Contains("unknown-override.asset"));
            Assert.That(catalog.Items, Has.None.Matches<ResolvedCheckItem>(item => item.SeverityOverridden));
        }

        [Test]
        public void Load_ReturnsToDefaultSeverityAfterOverrideIsDeleted()
        {
            CreateDefinition("Assets/CheckItemCatalogTests/valid.asset", "test.valid");
            CreateOverride("Assets/CheckItemCatalogTests/override.asset", "test.valid", CheckSeverity.Info);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var overridden = CheckItemCatalog.Load(new[] { Folder });
            Assert.That(overridden.Items[BuiltinCount].AppliedSeverity, Is.EqualTo(CheckSeverity.Info));

            AssetDatabase.DeleteAsset("Assets/CheckItemCatalogTests/override.asset");
            AssetDatabase.Refresh();

            var restored = CheckItemCatalog.Load(new[] { Folder });
            Assert.That(restored.Items[BuiltinCount].AppliedSeverity, Is.EqualTo(CheckSeverity.Recommended));
            Assert.That(restored.Items[BuiltinCount].SeverityOverridden, Is.False);
        }

        private static void CreateDefinition(string path, string id)
        {
            var definition = ScriptableObject.CreateInstance<CatalogTestDefinition>();
            var serialized = new SerializedObject(definition);
            serialized.FindProperty("id").stringValue = id;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(definition, path);
        }

        private static void CreateOverride(string path, string targetCheckId, CheckSeverity severity)
        {
            var overrideAsset = ScriptableObject.CreateInstance<CheckSeverityOverride>();
            var serialized = new SerializedObject(overrideAsset);
            serialized.FindProperty("targetCheckId").stringValue = targetCheckId;
            serialized.FindProperty("severity").enumValueIndex = (int)severity;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(overrideAsset, path);
        }
    }
}
