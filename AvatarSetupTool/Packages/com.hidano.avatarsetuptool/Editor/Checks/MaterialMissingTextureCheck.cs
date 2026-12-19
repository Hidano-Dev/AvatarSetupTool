using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// 対象配下の Renderer が参照する Material に、参照先が Missing のテクスチャが無いかを検査する
    /// ビルトインチェックです。Material Variant は親 Material も辿ります。
    /// 現在のシェーダーが使わないプロパティ (シェーダーを切り替える前の値が残ったもの) の Missing は、
    /// Inspector に表示されず描画にも使われないため、不合格にはせず情報として報告します。
    /// </summary>
    internal sealed class MaterialMissingTextureCheck : AvatarCheckDefinition
    {
        private const string TexEnvsPath = "m_SavedProperties.m_TexEnvs";

        /// <summary>シェーダーが見つからないときに Material へ割り当てられるシェーダー名。</summary>
        private const string ErrorShaderName = "Hidden/InternalErrorShader";

        public override string CheckId => "com.hidano.avatarsetuptool.material-missing-texture";
        public override string DisplayName => "Material の Missing Texture";
        public override string Description => "Renderer が参照する Material に、参照先が Missing のテクスチャが無いことを検査します。";
        public override CheckSeverity DefaultSeverity => CheckSeverity.Recommended;

        public override CheckEvaluation Evaluate(CheckContext context)
        {
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var findings = new List<CheckFinding>();
            var unusedNotes = new List<CheckFinding>();
            var seen = new HashSet<Material>();
            foreach (var renderer in context.Root.GetComponentsInChildren<Renderer>(true))
            {
                var rendererPath = CheckHierarchyPath.Get(renderer.transform, context.Root.transform);
                foreach (var material in renderer.sharedMaterials)
                {
                    // Material Variant は上書きしたプロパティしか保存しないため、親 Material も辿る
                    for (var current = material; current != null && seen.Add(current); current = current.parent)
                        CollectMissingTextures(current, rendererPath, findings, unusedNotes);
                }
            }

            if (findings.Count > 0)
            {
                findings.AddRange(unusedNotes);
                return CheckEvaluation.Fail(findings);
            }

            return unusedNotes.Count == 0 ? CheckEvaluation.Pass() : CheckEvaluation.Pass(unusedNotes);
        }

        /// <summary>
        /// Material の保存済みテクスチャプロパティを走査し、参照先が Missing のものを追加します。
        /// 未割り当て (None) は対象外です。
        /// </summary>
        private static void CollectMissingTextures(
            Material material,
            string rendererPath,
            List<CheckFinding> findings,
            List<CheckFinding> unusedNotes)
        {
            using (var serialized = new SerializedObject(material))
            {
                var texEnvs = serialized.FindProperty(TexEnvsPath);
                if (texEnvs == null || !texEnvs.isArray)
                    return;

                for (var i = 0; i < texEnvs.arraySize; i++)
                {
                    var element = texEnvs.GetArrayElementAtIndex(i);
                    var propertyName = element.FindPropertyRelative("first")?.stringValue;
                    var texture = element.FindPropertyRelative("second.m_Texture");
                    if (string.IsNullOrEmpty(propertyName) || !IsMissingReference(texture))
                        continue;

                    var unused = IsUnusedProperty(material, propertyName);
                    var finding = new CheckFinding(
                        GetTargetPath(material, rendererPath),
                        GetMaterialPrefix(material)
                        + (unused ? DescribeUnused(propertyName) : DescribeUsed(material, propertyName))
                        + DescribeGuid(texture));
                    (unused ? unusedNotes : findings).Add(finding);
                }
            }
        }

        /// <summary>参照先の instanceID が残っているのに解決できない (= Missing) かどうかです。None は false です。</summary>
        private static bool IsMissingReference(SerializedProperty property)
        {
            // objectReferenceValue は参照先のアセットを読み込むので、instanceID を先に見る
            return property != null
                && property.propertyType == SerializedPropertyType.ObjectReference
                && property.objectReferenceInstanceIDValue != 0
                && property.objectReferenceValue == null;
        }

        /// <summary>
        /// 保存済みプロパティを現在のシェーダーが使っていないかどうかです。
        /// シェーダーが無い / エラーシェーダーの場合は判定できないので false (= 通常の指摘) にします。
        /// </summary>
        private static bool IsUnusedProperty(Material material, string propertyName)
        {
            var shader = material.shader;
            if (shader == null || shader.name == ErrorShaderName)
                return false;

            return shader.FindPropertyIndex(propertyName) < 0;
        }

        /// <summary>アセットの Material はアセットパス、シーン上で生成された Material は Renderer の Hierarchy パスを返します。</summary>
        private static string GetTargetPath(Material material, string rendererPath)
        {
            var assetPath = AssetDatabase.GetAssetPath(material);
            return string.IsNullOrEmpty(assetPath) ? rendererPath : assetPath;
        }

        /// <summary>対象パスだけでは Material を特定できない場合 (FBX 埋め込みやシーン上の Material) に名前を添えます。</summary>
        private static string GetMaterialPrefix(Material material)
        {
            return AssetDatabase.IsMainAsset(material) ? string.Empty : $"Material「{material.name}」: ";
        }

        private static string DescribeUsed(Material material, string propertyName)
        {
            var shader = material.shader;
            var index = shader == null ? -1 : shader.FindPropertyIndex(propertyName);
            if (index < 0)
                return $"テクスチャ「{propertyName}」の参照が Missing です";

            if ((shader.GetPropertyFlags(index) & ShaderPropertyFlags.HideInInspector) != 0)
                return $"テクスチャ「{propertyName}」の参照が Missing です (Inspector に表示されないプロパティ)";

            // Inspector で探せるように、シェーダーで付けられた表示名 (例: _BumpMap → Normal Map) を併記する
            var displayName = shader.GetPropertyDescription(index);
            return string.IsNullOrEmpty(displayName) || displayName == propertyName
                ? $"テクスチャ「{propertyName}」の参照が Missing です"
                : $"テクスチャ「{displayName}」({propertyName}) の参照が Missing です";
        }

        private static string DescribeUnused(string propertyName)
        {
            return $"現在のシェーダーが使わないプロパティ「{propertyName}」のテクスチャ参照が Missing です (描画には影響しません)";
        }

        /// <summary>参照先が存在しなくても instanceID から引ける、元テクスチャの GUID を添えます。</summary>
        private static string DescribeGuid(SerializedProperty texture)
        {
            EntityId entityId = texture.objectReferenceInstanceIDValue;
            return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(entityId, out var guid, out long _)
                && !string.IsNullOrEmpty(guid)
                ? $" [GUID: {guid}]"
                : string.Empty;
        }
    }
}
