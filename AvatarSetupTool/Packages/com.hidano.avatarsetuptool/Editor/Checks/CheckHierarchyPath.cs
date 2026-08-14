using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>チェック指摘に載せる Hierarchy パス (ルートからの相対) を組み立てる共有ヘルパーです。</summary>
    internal static class CheckHierarchyPath
    {
        public static string Get(Transform transform, Transform root)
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
