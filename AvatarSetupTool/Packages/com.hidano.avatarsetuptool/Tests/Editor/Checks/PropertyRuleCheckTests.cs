using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class PropertyRuleCheckTests
    {
        [Test]
        public void BoolProperty_Equal_ReturnsPassOrFinding()
        {
            var root = new GameObject("Avatar");
            var child = new GameObject("Body");
            child.transform.SetParent(root.transform);
            child.AddComponent<BoxCollider>().isTrigger = true;
            var check = ScriptableObject.CreateInstance<PropertyRuleCheck>();
            try
            {
                SetRule(check, typeof(BoxCollider).FullName, "m_IsTrigger", RuleComparison.Equal, "true");

                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.True);
                Assert.That(result.Findings, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void FloatProperty_GreaterOrEqual_ReportsEveryMismatch()
        {
            var root = new GameObject("Avatar");
            root.transform.localScale = Vector3.one * 2f;
            var first = new GameObject("First");
            first.transform.SetParent(root.transform);
            first.transform.localScale = Vector3.one;
            var second = new GameObject("Second");
            second.transform.SetParent(root.transform);
            second.transform.localScale = Vector3.one;
            var check = ScriptableObject.CreateInstance<PropertyRuleCheck>();
            try
            {
                SetRule(check, typeof(Transform).FullName, "m_LocalScale.x", RuleComparison.GreaterOrEqual, "2");

                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.EqualTo(2));
                Assert.That(result.Findings[0].TargetPath, Does.Contain("First"));
                Assert.That(result.Findings[0].Message, Does.Contain("m_LocalScale.x"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void UnsupportedComparison_ThrowsConfigurationError()
        {
            var root = new GameObject("Avatar");
            root.AddComponent<BoxCollider>();
            var check = ScriptableObject.CreateInstance<PropertyRuleCheck>();
            try
            {
                SetRule(check, typeof(BoxCollider).FullName, "m_IsTrigger", RuleComparison.Less, "true");
                Assert.Throws<InvalidOperationException>(() => check.Evaluate(new CheckContext(root)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void SetRule(PropertyRuleCheck check, string typeName, string path, RuleComparison comparison, string expected)
        {
            var serialized = new SerializedObject(check);
            serialized.FindProperty("componentTypeName").stringValue = typeName;
            serialized.FindProperty("propertyPath").stringValue = path;
            serialized.FindProperty("comparison").enumValueIndex = (int)comparison;
            serialized.FindProperty("expectedValue").stringValue = expected;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
