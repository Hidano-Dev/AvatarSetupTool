using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>アバターが参照するテクスチャのアセットパスを読み取り専用で収集します。</summary>
    internal static class AvatarTextureCollector
    {
        internal static IReadOnlyList<string> Collect(GameObject root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            var paths = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null)
                    {
                        continue;
                    }

                    foreach (var propertyName in material.GetTexturePropertyNames())
                    {
                        var texture = material.GetTexture(propertyName);
                        var path = texture == null ? null : AssetDatabase.GetAssetPath(texture);
                        if (!string.IsNullOrEmpty(path) && seen.Add(path))
                        {
                            paths.Add(path);
                        }
                    }
                }
            }

            return Array.AsReadOnly(paths.ToArray());
        }
    }
}
