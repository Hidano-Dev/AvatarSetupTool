using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>撮影・検査対象から元アセットのパスを解決する共有ユーティリティ。</summary>
    internal static class AvatarSourceAssetResolver
    {
        internal static string FindAssetPath(GameObject source)
        {
            if (source == null)
            {
                return null;
            }

            if (EditorUtility.IsPersistent(source))
            {
                return AssetDatabase.GetAssetPath(source);
            }

            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(source);
            return original == null ? null : AssetDatabase.GetAssetPath(original);
        }

        internal static (string Path, int MeshCount, int TotalMeshes) FindModelAssetPath(Animator animator)
        {
            var counts = new Dictionary<string, int>();
            var total = 0;
            if (animator == null)
            {
                return (null, 0, 0);
            }

            foreach (var renderer in animator.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = MeshOf(renderer);
                if (mesh == null)
                {
                    continue;
                }

                total++;
                var path = AssetDatabase.GetAssetPath(mesh);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                counts.TryGetValue(path, out var count);
                counts[path] = count + 1;
            }

            string best = null;
            var bestCount = 0;
            foreach (var pair in counts)
            {
                if (pair.Value > bestCount && AssetImporter.GetAtPath(pair.Key) is ModelImporter)
                {
                    best = pair.Key;
                    bestCount = pair.Value;
                }
            }

            return (best, bestCount, total);
        }

        private static Mesh MeshOf(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned)
            {
                return skinned.sharedMesh;
            }

            var filter = renderer.GetComponent<MeshFilter>();
            return filter == null ? null : filter.sharedMesh;
        }
    }
}
