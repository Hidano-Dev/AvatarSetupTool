using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CheckSeverityOverrideTests
    {
        private const string AssetPath = "Assets/CheckSeverityOverrideTests.asset";

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(AssetPath);
            AssetDatabase.Refresh();
        }

        [Test]
        public void AssetCreation_ExposesTargetIdAndSeverity()
        {
            var overrideAsset = ScriptableObject.CreateInstance<CheckSeverityOverride>();
            try
            {
                var serialized = new SerializedObject(overrideAsset);
                serialized.FindProperty("targetCheckId").stringValue = "com.example.check";
                serialized.FindProperty("severity").enumValueIndex = (int)CheckSeverity.Required;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(overrideAsset, AssetPath);
                AssetDatabase.SaveAssets();

                var loaded = AssetDatabase.LoadAssetAtPath<CheckSeverityOverride>(AssetPath);
                Assert.That(loaded, Is.Not.Null);
                Assert.That(loaded.TargetCheckId, Is.EqualTo("com.example.check"));
                Assert.That(loaded.Severity, Is.EqualTo(CheckSeverity.Required));
            }
            finally
            {
                if (AssetDatabase.LoadAssetAtPath<CheckSeverityOverride>(AssetPath) == null)
                {
                    Object.DestroyImmediate(overrideAsset);
                }
            }
        }

        [Test]
        public void OverrideAsset_IsNotIncludedInDefinitionTypeSearch()
        {
            var overrideAsset = ScriptableObject.CreateInstance<CheckSeverityOverride>();
            try
            {
                AssetDatabase.CreateAsset(overrideAsset, AssetPath);
                AssetDatabase.SaveAssets();

                var guids = AssetDatabase.FindAssets("t:AvatarCheckDefinition");
                Assert.That(guids, Has.None.Matches<string>(guid => AssetDatabase.GUIDToAssetPath(guid) == AssetPath));
            }
            finally
            {
                // The asset is removed by TearDown after Unity has released its database handle.
            }
        }
    }
}
