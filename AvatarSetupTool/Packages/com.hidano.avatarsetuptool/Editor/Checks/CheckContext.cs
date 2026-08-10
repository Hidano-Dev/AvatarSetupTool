using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>検査対象と参照元アセットへの読み取り専用の到達点です。</summary>
    public sealed class CheckContext
    {
        private readonly IReadOnlyList<Animator> avatars;

        /// <summary>検査対象のルート GameObject です。</summary>
        public GameObject Root { get; }

        /// <summary>Root 配下の Avatar 付き Animator です。</summary>
        public IReadOnlyList<Animator> Avatars => avatars;

        /// <summary>アセット指定時の元アセットパスです。シーン上の対象では null です。</summary>
        public string SourceAssetPath { get; }

        /// <summary>
        /// 検査コンテキストを作成します。
        /// 事前条件: root は null ではありません。sourceAssetPath はアセット指定時のみ設定します。
        /// 不変条件: 生成後に対象 GameObject や収集済み一覧を変更する API は提供されません。
        /// </summary>
        public CheckContext(GameObject root, string sourceAssetPath = null)
        {
            Root = root ?? throw new ArgumentNullException(nameof(root));
            SourceAssetPath = sourceAssetPath;

            var found = new List<Animator>();
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                if (animator != null && animator.avatar != null)
                {
                    found.Add(animator);
                }
            }

            avatars = Array.AsReadOnly(found.ToArray());
        }

        /// <summary>Animator が参照する元モデルアセットのパスを解決します。</summary>
        public string ResolveModelAssetPath(Animator avatar)
        {
            if (avatar == null)
            {
                return null;
            }

            return AvatarSourceAssetResolver.FindModelAssetPath(avatar).Path;
        }

        /// <summary>Root 配下の Renderer が参照するテクスチャのパスを重複なく返します。</summary>
        public IReadOnlyList<string> CollectReferencedTexturePaths()
        {
            return AvatarTextureCollector.Collect(Root);
        }
    }
}
