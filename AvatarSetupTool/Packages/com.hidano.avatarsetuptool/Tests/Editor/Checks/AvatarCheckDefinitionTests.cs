using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class AvatarCheckDefinitionTests
    {
        [Test]
        public void SerializedMetadata_IsExposedThroughVirtualProperties()
        {
            var definition = ScriptableObject.CreateInstance<TestCheckDefinition>();
            try
            {
                var serializedObject = new SerializedObject(definition);
                serializedObject.FindProperty("id").stringValue = "com.example.avatar-check";
                serializedObject.FindProperty("displayName").stringValue = "Example check";
                serializedObject.FindProperty("description").stringValue = "Example description";
                serializedObject.FindProperty("defaultSeverity").enumValueIndex = (int)CheckSeverity.Required;
                serializedObject.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(definition.CheckId, Is.EqualTo("com.example.avatar-check"));
                Assert.That(definition.DisplayName, Is.EqualTo("Example check"));
                Assert.That(definition.Description, Is.EqualTo("Example description"));
                Assert.That(definition.DefaultSeverity, Is.EqualTo(CheckSeverity.Required));
            }
            finally
            {
                Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void DerivedDefinition_CanOverrideMetadataAndEvaluate()
        {
            var definition = ScriptableObject.CreateInstance<FixedMetadataCheckDefinition>();
            try
            {
                Assert.That(definition.CheckId, Is.EqualTo("com.example.fixed-check"));
                Assert.That(definition.DisplayName, Is.EqualTo("Fixed check"));
                Assert.That(definition.Description, Is.EqualTo("Fixed description"));
                Assert.That(definition.DefaultSeverity, Is.EqualTo(CheckSeverity.Info));
                Assert.That(definition.Evaluate(null).Passed, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(definition);
            }
        }

        private sealed class TestCheckDefinition : AvatarCheckDefinition
        {
            public override CheckEvaluation Evaluate(CheckContext context)
            {
                return CheckEvaluation.Pass();
            }
        }

        private sealed class FixedMetadataCheckDefinition : AvatarCheckDefinition
        {
            public override string CheckId => "com.example.fixed-check";
            public override string DisplayName => "Fixed check";
            public override string Description => "Fixed description";
            public override CheckSeverity DefaultSeverity => CheckSeverity.Info;

            public override CheckEvaluation Evaluate(CheckContext context)
            {
                return CheckEvaluation.Pass();
            }
        }
    }
}
