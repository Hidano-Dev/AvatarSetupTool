using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>カタログ上で解決されたチェック項目を表します。</summary>
    internal sealed class ResolvedCheckItem
    {
        public AvatarCheckDefinition Definition { get; }
        public CheckSeverity AppliedSeverity { get; }
        public bool SeverityOverridden { get; }
        public string SourceAssetPath { get; }

        internal ResolvedCheckItem(
            AvatarCheckDefinition definition,
            CheckSeverity appliedSeverity,
            bool severityOverridden,
            string sourceAssetPath)
        {
            Definition = definition;
            AppliedSeverity = appliedSeverity;
            SeverityOverridden = severityOverridden;
            SourceAssetPath = sourceAssetPath;
        }
    }

    /// <summary>チェック定義と上書きアセットを収集するカタログです。</summary>
    internal sealed class CheckItemCatalog
    {
        private const string LogPrefix = "[AvatarCheck] ";
        private static readonly Type[] BuiltinDefinitionTypes =
        {
            typeof(UpdateWhenOffscreenCheck),
            typeof(FbxImportSettingsCheck),
            typeof(TextureMaxSizeCheck),
            typeof(MissingReferenceCheck),
            typeof(MaterialMissingTextureCheck),
            typeof(TextureCompressionCheck),
            typeof(TextureAlphaTransparencyCheck),
            typeof(DuplicateNodeNameCheck),
            typeof(BlendShapeNonZeroCheck)
        };
        private static readonly List<AvatarCheckDefinition> PreviousBuiltins = new List<AvatarCheckDefinition>();

        private CheckItemCatalog(IReadOnlyList<ResolvedCheckItem> items, IReadOnlyList<string> warnings)
        {
            Items = items;
            Warnings = warnings;
        }

        public IReadOnlyList<ResolvedCheckItem> Items { get; }
        public IReadOnlyList<string> Warnings { get; }

        /// <summary>Assets と参照中の全パッケージからチェック項目を収集します。</summary>
        public static CheckItemCatalog Load()
        {
            return Load(null);
        }

        /// <summary>テスト用に検索フォルダを限定してカタログを構築します。</summary>
        internal static CheckItemCatalog Load(string[] searchInFolders)
        {
            var warnings = new List<string>();
            var items = new List<ResolvedCheckItem>();
            DestroyPreviousBuiltins();

            foreach (var builtinType in BuiltinDefinitionTypes)
            {
                var definition = (AvatarCheckDefinition)ScriptableObject.CreateInstance(builtinType);
                definition.hideFlags = HideFlags.HideAndDontSave;
                PreviousBuiltins.Add(definition);
                items.Add(new ResolvedCheckItem(
                    definition,
                    definition.DefaultSeverity,
                    false,
                    null));
            }

            var definitionGuids = FindAssets("t:AvatarCheckDefinition", searchInFolders);
            Array.Sort(definitionGuids, CompareAssetPaths);

            foreach (var guid in definitionGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var definition = AssetDatabase.LoadAssetAtPath<AvatarCheckDefinition>(path);
                if (definition == null)
                {
                    AddWarning(warnings, "チェック項目をロードできないため除外しました: " + path);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(definition.CheckId))
                {
                    AddWarning(warnings, "チェック項目 ID が空のため除外しました: " + path);
                    continue;
                }

                items.Add(new ResolvedCheckItem(
                    definition,
                    definition.DefaultSeverity,
                    false,
                    path));
            }

            var acceptedIds = new HashSet<string>(StringComparer.Ordinal);
            var uniqueItems = new List<ResolvedCheckItem>(items.Count);
            foreach (var item in items)
            {
                if (acceptedIds.Add(item.Definition.CheckId))
                {
                    uniqueItems.Add(item);
                    continue;
                }

                AddWarning(warnings, "チェック項目 ID が重複しているため除外しました: " + item.SourceAssetPath);
            }

            var overrideGuids = FindAssets("t:CheckSeverityOverride", searchInFolders);
            Array.Sort(overrideGuids, CompareAssetPaths);
            var resolvedOverrides = new Dictionary<string, CheckSeverityOverride>(StringComparer.Ordinal);
            foreach (var guid in overrideGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var overrideAsset = AssetDatabase.LoadAssetAtPath<CheckSeverityOverride>(path);
                if (overrideAsset == null)
                {
                    AddWarning(warnings, "重要度上書きをロードできないため除外しました: " + path);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(overrideAsset.TargetCheckId))
                    AddWarning(warnings, "重要度上書きの対象 ID が空のため除外しました: " + path);
            }

            foreach (var guid in overrideGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var overrideAsset = AssetDatabase.LoadAssetAtPath<CheckSeverityOverride>(path);
                if (overrideAsset == null || string.IsNullOrWhiteSpace(overrideAsset.TargetCheckId))
                    continue;

                if (!acceptedIds.Contains(overrideAsset.TargetCheckId))
                {
                    AddWarning(warnings, "未解決の重要度上書き ID のため適用しません: " + path);
                    continue;
                }

                if (resolvedOverrides.ContainsKey(overrideAsset.TargetCheckId))
                {
                    AddWarning(warnings, "重要度上書きが競合したため無視しました: " + path);
                    continue;
                }

                resolvedOverrides.Add(overrideAsset.TargetCheckId, overrideAsset);
            }

            for (var i = 0; i < uniqueItems.Count; i++)
            {
                var item = uniqueItems[i];
                CheckSeverityOverride overrideAsset;
                if (!resolvedOverrides.TryGetValue(item.Definition.CheckId, out overrideAsset))
                    continue;

                uniqueItems[i] = new ResolvedCheckItem(
                    item.Definition,
                    overrideAsset.Severity,
                    true,
                    item.SourceAssetPath);
            }

            return new CheckItemCatalog(uniqueItems, warnings);
        }

        private static void DestroyPreviousBuiltins()
        {
            foreach (var definition in PreviousBuiltins)
            {
                if (definition != null)
                    UnityEngine.Object.DestroyImmediate(definition);
            }

            PreviousBuiltins.Clear();
        }

        private static string[] FindAssets(string filter, string[] searchInFolders)
        {
            return searchInFolders == null
                ? AssetDatabase.FindAssets(filter)
                : AssetDatabase.FindAssets(filter, searchInFolders);
        }

        private static int CompareAssetPaths(string leftGuid, string rightGuid)
        {
            return StringComparer.Ordinal.Compare(
                AssetDatabase.GUIDToAssetPath(leftGuid),
                AssetDatabase.GUIDToAssetPath(rightGuid));
        }

        private static void AddWarning(ICollection<string> warnings, string message)
        {
            warnings.Add(message);
            Debug.LogWarning(LogPrefix + message);
        }
    }
}
