using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>PropertyRuleCheck が使用する比較演算子です。</summary>
    public enum RuleComparison
    {
        Equal,
        NotEqual,
        Less,
        LessOrEqual,
        Greater,
        GreaterOrEqual
    }

    /// <summary>コンポーネントのシリアライズプロパティを検査するデータ駆動チェックです。</summary>
    [CreateAssetMenu(menuName = "Avatar Setup Tool/Property Rule Check")]
    public sealed class PropertyRuleCheck : AvatarCheckDefinition
    {
        [SerializeField] private string componentTypeName;
        [SerializeField] private string propertyPath;
        [SerializeField] private RuleComparison comparison = RuleComparison.Equal;
        [SerializeField] private string expectedValue;

        public override bool SupportsFix => comparison == RuleComparison.Equal;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            if (string.IsNullOrWhiteSpace(propertyPath))
                throw new InvalidOperationException("プロパティパスが指定されていません。");

            var componentType = ResolveComponentType(componentTypeName);
            var components = context.Root.GetComponentsInChildren(componentType, true);
            var findings = new List<CheckFinding>();

            for (var i = 0; i < components.Length; i++)
            {
                var component = components[i];
                if (component == null)
                    continue;

                var serializedObject = new SerializedObject(component);
                var property = serializedObject.FindProperty(propertyPath);
                if (property == null)
                    throw new InvalidOperationException(
                        "プロパティパスを解決できません: " + propertyPath);

                var actual = ReadValue(property, component);
                if (!Compare(actual, expectedValue, property, comparison, component))
                {
                    findings.Add(new CheckFinding(
                        GetHierarchyPath(component.transform, context.Root.transform),
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "{0} は {1} {2} を満たしません (実際の値: {3})。",
                            propertyPath,
                            GetOperatorText(comparison),
                            expectedValue,
                            GetValueText(actual))));
                }
            }

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Fail(findings);
        }

        public override CheckFixResult ApplyFix(CheckFixContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            if (!SupportsFix)
                throw new NotSupportedException("PropertyRuleCheck は == の比較のみ修正できます。");

            var componentType = ResolveComponentType(componentTypeName);
            var components = context.Context.Root.GetComponentsInChildren(componentType, true);
            var skipped = new List<CheckFinding>();
            var fixedCount = 0;

            for (var i = 0; i < components.Length; i++)
            {
                var component = components[i];
                if (component == null)
                    continue;

                var serializedObject = new SerializedObject(component);
                var property = serializedObject.FindProperty(propertyPath);
                if (property == null)
                    throw new InvalidOperationException("プロパティパスを解決できません: " + propertyPath);

                var actual = ReadValue(property, component);
                if (Compare(actual, expectedValue, property, comparison, component))
                    continue;

                var targetPath = GetHierarchyPath(component.transform, context.Context.Root.transform);
                if (!context.CanPersistComponentEdits)
                {
                    skipped.Add(new CheckFinding(targetPath, "コンポーネント編集を永続化できないためスキップしました"));
                    continue;
                }

                context.RegisterComponentEdit(component);
                WriteExpectedValue(property, component);
                serializedObject.ApplyModifiedProperties();
                fixedCount++;
            }

            return CheckFixResult.Done(fixedCount, skipped);
        }

        private void WriteExpectedValue(SerializedProperty property, Component component)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Boolean:
                    property.boolValue = ParseBoolean(expectedValue);
                    break;
                case SerializedPropertyType.Integer:
                    property.longValue = ParseInteger(expectedValue);
                    break;
                case SerializedPropertyType.Float:
                    property.doubleValue = ParseFloat(expectedValue);
                    break;
                case SerializedPropertyType.Enum:
                    property.enumValueIndex = ResolveEnumIndex(ParseEnum(expectedValue, property, component), property, component);
                    break;
                case SerializedPropertyType.String:
                    property.stringValue = expectedValue ?? string.Empty;
                    break;
                default:
                    throw new InvalidOperationException("サポートされていないプロパティ型です: " + property.propertyType);
            }
        }

        private static int ResolveEnumIndex(int enumValue, SerializedProperty property, Component component)
        {
            var enumType = ResolveFieldType(component.GetType(), property.propertyPath);
            if (enumType != null && enumType.IsEnum)
            {
                var values = Enum.GetValues(enumType);
                for (var i = 0; i < values.Length; i++)
                {
                    if (Convert.ToInt32(values.GetValue(i), CultureInfo.InvariantCulture) == enumValue)
                        return i;
                }
            }

            if (enumValue >= 0 && enumValue < property.enumNames.Length)
                return enumValue;

            throw new InvalidOperationException("enum の期待値を設定できません: " + enumValue);
        }

        private static Type ResolveComponentType(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
                throw new InvalidOperationException("コンポーネント型名が指定されていません。");

            Type resolved = null;
            foreach (var type in TypeCache.GetTypesDerivedFrom<Component>())
            {
                if (type.FullName == typeName)
                {
                    resolved = type;
                    break;
                }
            }

            if (resolved == null || !typeof(Component).IsAssignableFrom(resolved))
                throw new InvalidOperationException("コンポーネント型を解決できません: " + typeName);

            return resolved;
        }

        private static object ReadValue(SerializedProperty property, Component component)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Boolean: return property.boolValue;
                case SerializedPropertyType.Integer: return property.longValue;
                case SerializedPropertyType.Float: return property.doubleValue;
                case SerializedPropertyType.Enum: return ReadEnumValue(property, component);
                case SerializedPropertyType.String: return property.stringValue;
                default:
                    throw new InvalidOperationException(
                        "サポートされていないプロパティ型です: " + property.propertyType);
            }
        }

        private static int ReadEnumValue(SerializedProperty property, Component component)
        {
            var fieldType = ResolveFieldType(component.GetType(), property.propertyPath);
            if (fieldType != null && fieldType.IsEnum)
            {
                var field = ResolveField(component.GetType(), property.propertyPath);
                if (field != null)
                {
                    var value = field.GetValue(component);
                    return Convert.ToInt32(value, CultureInfo.InvariantCulture);
                }
            }

            // Unity's enumValueIndex is a stable fallback for enum properties whose
            // backing field cannot be reached through reflection.
            return property.enumValueIndex;
        }

        private static bool Compare(
            object actual,
            string expected,
            SerializedProperty property,
            RuleComparison comparison,
            Component component)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Boolean:
                    if (comparison != RuleComparison.Equal && comparison != RuleComparison.NotEqual)
                        throw new InvalidOperationException("bool では == と != のみ使用できます。");
                    return CompareValues((bool)actual, ParseBoolean(expected), comparison);
                case SerializedPropertyType.Integer:
                    return CompareValues((long)actual, ParseInteger(expected), comparison);
                case SerializedPropertyType.Float:
                    return CompareValues((double)actual, ParseFloat(expected), comparison);
                case SerializedPropertyType.Enum:
                    if (comparison != RuleComparison.Equal && comparison != RuleComparison.NotEqual)
                        throw new InvalidOperationException("enum では == と != のみ使用できます。");
                    return CompareValues(
                        (int)actual,
                        ParseEnum(expected, property, component),
                        comparison);
                case SerializedPropertyType.String:
                    if (comparison != RuleComparison.Equal && comparison != RuleComparison.NotEqual)
                        throw new InvalidOperationException("string では == と != のみ使用できます。");
                    return CompareValues((string)actual, expected ?? string.Empty, comparison);
                default:
                    throw new InvalidOperationException("サポートされていないプロパティ型です: " + property.propertyType);
            }
        }

        private static bool CompareValues<T>(T actual, T expected, RuleComparison comparison) where T : IComparable<T>
        {
            var result = actual.CompareTo(expected);
            switch (comparison)
            {
                case RuleComparison.Equal: return result == 0;
                case RuleComparison.NotEqual: return result != 0;
                case RuleComparison.Less: return result < 0;
                case RuleComparison.LessOrEqual: return result <= 0;
                case RuleComparison.Greater: return result > 0;
                case RuleComparison.GreaterOrEqual: return result >= 0;
                default: throw new ArgumentOutOfRangeException(nameof(comparison));
            }
        }

        private static bool ParseBoolean(string value)
        {
            bool result;
            if (!bool.TryParse(value, out result))
                throw new InvalidOperationException("bool の期待値を解釈できません: " + value);
            return result;
        }

        private static long ParseInteger(string value)
        {
            long result;
            if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
                throw new InvalidOperationException("整数の期待値を解釈できません: " + value);
            return result;
        }

        private static double ParseFloat(string value)
        {
            double result;
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result))
                throw new InvalidOperationException("浮動小数点数の期待値を解釈できません: " + value);
            return result;
        }

        private static int ParseEnum(string value, SerializedProperty property, Component component)
        {
            int result;
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
                return result;

            var enumType = ResolveFieldType(component.GetType(), property.propertyPath);
            if (enumType != null && enumType.IsEnum)
            {
                try
                {
                    var enumValue = Enum.Parse(enumType, value, false);
                    return Convert.ToInt32(enumValue, CultureInfo.InvariantCulture);
                }
                catch (ArgumentException)
                {
                    // Fall through to the serialized names for unusual property paths.
                }
            }

            var names = property.enumNames;
            for (var i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], value, StringComparison.Ordinal))
                    return i;
            }

            throw new InvalidOperationException("enum の期待値を解釈できません: " + value);
        }

        private static FieldInfo ResolveField(Type componentType, string propertyPath)
        {
            var type = componentType;
            var fieldName = propertyPath;
            var separator = fieldName.IndexOf('.');
            if (separator >= 0)
                fieldName = fieldName.Substring(0, separator);

            while (type != null)
            {
                var field = type.GetField(
                    fieldName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
                type = type.BaseType;
            }

            return null;
        }

        private static Type ResolveFieldType(Type componentType, string propertyPath)
        {
            var field = ResolveField(componentType, propertyPath);
            return field == null ? null : field.FieldType;
        }

        private static string GetOperatorText(RuleComparison value)
        {
            switch (value)
            {
                case RuleComparison.Equal: return "==";
                case RuleComparison.NotEqual: return "!=";
                case RuleComparison.Less: return "<";
                case RuleComparison.LessOrEqual: return "<=";
                case RuleComparison.Greater: return ">";
                case RuleComparison.GreaterOrEqual: return ">=";
                default: throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        private static string GetValueText(object value)
        {
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static string GetHierarchyPath(Transform transform, Transform root)
        {
            var names = new List<string>();
            for (var current = transform; current != null; current = current.parent)
            {
                names.Add(current.name);
                if (current == root)
                    break;
            }
            names.Reverse();
            return string.Join("/", names.ToArray());
        }
    }
}
