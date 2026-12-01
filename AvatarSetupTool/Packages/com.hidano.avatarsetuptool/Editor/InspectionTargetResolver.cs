using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// チェック・撮影・デバッグ情報で共通に使う「対象単位」を解決する。
    /// - ルート配下に Avatar 付き Animator があれば、その Animator の GameObject をすべて対象にする (アバター)
    /// - 1 つも無ければ、ルート全体を 1 つの対象として扱う (Humanoid リグを持たないプロップなど)
    /// </summary>
    internal static class InspectionTargetResolver
    {
        /// <summary>ルート配下の Avatar 付き Animator を列挙する。</summary>
        public static List<Animator> FindAvatarAnimators(GameObject root)
        {
            var found = new List<Animator>();
            if (root == null)
            {
                return found;
            }

            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                if (animator != null && animator.avatar != null)
                {
                    found.Add(animator);
                }
            }

            return found;
        }

        /// <summary>
        /// 対象単位の GameObject を返す。Avatar 付き Animator があればそれらの GameObject、
        /// 無ければルート自身を 1 件だけ返す。root が null なら空。
        /// </summary>
        public static GameObject[] Resolve(GameObject root)
        {
            if (root == null)
            {
                return new GameObject[0];
            }

            var avatars = FindAvatarAnimators(root);
            if (avatars.Count == 0)
            {
                return new[] { root };
            }

            var targets = new GameObject[avatars.Count];
            for (var i = 0; i < avatars.Count; i++)
            {
                targets[i] = avatars[i].gameObject;
            }

            return targets;
        }
    }
}
