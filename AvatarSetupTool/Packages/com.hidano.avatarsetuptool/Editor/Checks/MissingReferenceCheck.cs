using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// 対象配下に Missing なコンポーネント (スクリプト欠落) や、シリアライズ済み
    /// パラメータの参照が Missing になっているコンポーネントが無いかを検査する
    /// ビルトインチェックです。
    /// </summary>
    internal sealed class MissingReferenceCheck : AvatarCheckDefinition
    {
        public override string CheckId => "com.hidano.avatarsetuptool.missing-reference";
        public override string DisplayName => "Missing コンポーネント / 参照";
        public override string Description => "Prefab 内にスクリプトが Missing のコンポーネントや、パラメータの参照が Missing のコンポーネントが無いことを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Recommended;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var findings = new List<CheckFinding>();
            foreach (var transform in context.Root.GetComponentsInChildren<Transform>(true))
            {
                var gameObject = transform.gameObject;
                var path = CheckHierarchyPath.Get(transform, context.Root.transform);

                var missingScripts = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(gameObject);
                if (missingScripts > 0)
                {
                    findings.Add(new CheckFinding(
                        path,
                        $"スクリプトが Missing のコンポーネントが {missingScripts} 件あります"));
                }

                foreach (var component in gameObject.GetComponents<Component>())
                {
                    if (component == null)
                        continue;

                    CollectMissingReferences(component, path, findings);
                }
            }

            return findings.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Fail(findings);
        }

        /// <summary>
        /// シリアライズ済みプロパティを走査し、参照先が破棄済み (Missing) の
        /// ObjectReference を指摘へ追加します。未割り当て (None) は対象外です。
        /// </summary>
        private static void CollectMissingReferences(
            Component component, string path, List<CheckFinding> findings)
        {
            using (var serialized = new SerializedObject(component))
            {
                var property = serialized.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference)
                        continue;

                    if (property.objectReferenceValue != null
                        || property.objectReferenceInstanceIDValue == 0)
                        continue;

                    findings.Add(new CheckFinding(
                        path,
                        $"{component.GetType().Name} のパラメータ {property.displayName} の参照が Missing です"));
                }
            }
        }
    }
}
