using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public enum PropertyRuleTestMode
    {
        First = 2,
        Second = 5
    }

    public sealed class PropertyRuleTestComponent : MonoBehaviour
    {
        public int integerValue = 5;
        public float floatValue = 1.5f;
        public string stringValue = "avatar";
        public PropertyRuleTestMode mode = PropertyRuleTestMode.Second;
    }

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

        [TestCase("integerValue", RuleComparison.Equal, "5")]
        [TestCase("integerValue", RuleComparison.NotEqual, "4")]
        [TestCase("integerValue", RuleComparison.Less, "6")]
        [TestCase("integerValue", RuleComparison.LessOrEqual, "5")]
        [TestCase("integerValue", RuleComparison.Greater, "4")]
        [TestCase("integerValue", RuleComparison.GreaterOrEqual, "5")]
        [TestCase("floatValue", RuleComparison.Equal, "1.5")]
        [TestCase("floatValue", RuleComparison.NotEqual, "2")]
        [TestCase("floatValue", RuleComparison.Less, "2")]
        [TestCase("floatValue", RuleComparison.LessOrEqual, "1.5")]
        [TestCase("floatValue", RuleComparison.Greater, "1")]
        [TestCase("floatValue", RuleComparison.GreaterOrEqual, "1.5")]
        [TestCase("stringValue", RuleComparison.Equal, "avatar")]
        [TestCase("stringValue", RuleComparison.NotEqual, "Avatar")]
        public void SupportedTypesAndOperators_ReturnPass(string path, RuleComparison comparison, string expected)
        {
            var root = new GameObject("Avatar");
            root.AddComponent<PropertyRuleTestComponent>();
            var check = ScriptableObject.CreateInstance<PropertyRuleCheck>();
            try
            {
                SetRule(check, typeof(PropertyRuleTestComponent).FullName, path, comparison, expected);
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [TestCase("Second")]
        [TestCase("5")]
        public void EnumNameOrUnderlyingValue_ReturnsPass(string expected)
        {
            var root = new GameObject("Avatar");
            root.AddComponent<PropertyRuleTestComponent>();
            var check = ScriptableObject.CreateInstance<PropertyRuleCheck>();
            try
            {
                SetRule(check, typeof(PropertyRuleTestComponent).FullName, "mode", RuleComparison.Equal, expected);
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void InvalidTypePathAndExpectedValue_ThrowConfigurationError()
        {
            var root = new GameObject("Avatar");
            root.AddComponent<PropertyRuleTestComponent>();
            var check = ScriptableObject.CreateInstance<PropertyRuleCheck>();
            try
            {
                SetRule(check, "Missing.Component", "integerValue", RuleComparison.Equal, "5");
                Assert.Throws<InvalidOperationException>(() => check.Evaluate(new CheckContext(root)));

                SetRule(check, typeof(PropertyRuleTestComponent).FullName, "missingValue", RuleComparison.Equal, "5");
                Assert.Throws<InvalidOperationException>(() => check.Evaluate(new CheckContext(root)));

                SetRule(check, typeof(PropertyRuleTestComponent).FullName, "integerValue", RuleComparison.Equal, "not-an-integer");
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
