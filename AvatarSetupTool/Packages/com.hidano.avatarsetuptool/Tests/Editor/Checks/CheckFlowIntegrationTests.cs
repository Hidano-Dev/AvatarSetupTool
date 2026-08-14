using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CheckFlowIntegrationTests
    {
        private const string Folder = "Assets/CheckFlowIntegrationTests";

        /// <summary>ビルトインチェックの件数。アセット由来の項目はこの直後から並ぶ。</summary>
        private const int BuiltinCount = 8;
        private GameObject root;
        private string outputPath;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.CreateFolder("Assets", "CheckFlowIntegrationTests");
            AssetDatabase.Refresh();
            outputPath = Path.Combine(Path.GetTempPath(), "avatar-check-flow-" + Guid.NewGuid().ToString("N") + ".json");
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null)
                UnityEngine.Object.DestroyImmediate(root);

            if (File.Exists(outputPath))
                File.Delete(outputPath);

            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.Refresh();
        }

        [Test]
        public void CollectRunAndWriteReport_CompletesWithWarningsOverridesAndContinuation()
        {
            CreateDefinition("Assets/CheckFlowIntegrationTests/valid.asset", "integration.valid");
            CreateDefinition("Assets/CheckFlowIntegrationTests/broken.asset", string.Empty);
            CreateOverride("Assets/CheckFlowIntegrationTests/override.asset", "integration.valid", CheckSeverity.Required);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var catalog = CheckItemCatalog.Load(new[] { Folder });
            Assert.That(catalog.Items, Has.Count.EqualTo(BuiltinCount + 1));
            Assert.That(catalog.Items[BuiltinCount].Definition.CheckId, Is.EqualTo("integration.valid"));
            Assert.That(catalog.Items[BuiltinCount].AppliedSeverity, Is.EqualTo(CheckSeverity.Required));
            Assert.That(catalog.Items[BuiltinCount].SeverityOverridden, Is.True);
            Assert.That(catalog.Warnings, Has.Some.Contains("broken.asset"));

            root = new GameObject("IntegrationTarget");
            var rendererObject = new GameObject("NeedsUpdateWhenOffscreen");
            rendererObject.transform.SetParent(root.transform);
            rendererObject.AddComponent<SkinnedMeshRenderer>();

            var report = CheckRunner.Run(catalog.Items, new CheckContext(root, "Assets/integration.prefab"));
            Assert.That(report.TotalCount, Is.EqualTo(BuiltinCount + 1));
            Assert.That(report.Results, Has.Some.Matches<CheckItemResult>(result => result.Id == "integration.valid" && result.Status == CheckStatus.Passed));
            Assert.That(report.FailedCount, Is.GreaterThan(0));

            CheckReportWriter.Write(report, outputPath);
            var parsed = JsonUtility.FromJson<CheckReportJson>(File.ReadAllText(outputPath));
            Assert.That(parsed.schemaVersion, Is.EqualTo(1));
            Assert.That(parsed.targetName, Is.EqualTo("IntegrationTarget"));
            Assert.That(parsed.targetAssetPath, Is.EqualTo("Assets/integration.prefab"));
            Assert.That(parsed.totalCount, Is.EqualTo(BuiltinCount + 1));
            Assert.That(parsed.results, Has.Some.Matches<CheckReportItemJson>(result =>
                result.id == "integration.valid" &&
                result.severity == "required" &&
                result.status == "passed" &&
                result.severityOverridden));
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
