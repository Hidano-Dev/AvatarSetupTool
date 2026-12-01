using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>検査対象と参照元アセットへの読み取り専用の到達点です。</summary>
    public sealed class CheckContext
    {
        private readonly IReadOnlyList<Animator> avatars;
        private readonly IReadOnlyList<GameObject> targets;

        /// <summary>検査対象のルート GameObject です。</summary>
        public GameObject Root { get; }

        /// <summary>Root 配下の Avatar 付き Animator です。プロップなど Avatar を持たない対象では空です。</summary>
        public IReadOnlyList<Animator> Avatars => avatars;

        /// <summary>
        /// 検査の単位となる GameObject です。Avatar 付き Animator があればその GameObject、
        /// 無ければ Root 自身の 1 件です (常に 1 件以上)。
        /// </summary>
        public IReadOnlyList<GameObject> Targets => targets;

        /// <summary>Avatar 付き Animator を 1 つも持たない対象 (プロップなど) かどうかです。</summary>
        public bool IsProp => avatars.Count == 0;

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
            avatars = Array.AsReadOnly(InspectionTargetResolver.FindAvatarAnimators(root).ToArray());
            targets = Array.AsReadOnly(InspectionTargetResolver.Resolve(root));
        }

        /// <summary>Animator が参照する元モデルアセットのパスを解決します。</summary>
        public string ResolveModelAssetPath(Animator avatar)
        {
            return avatar == null ? null : ResolveModelAssetPath(avatar.gameObject);
        }

        /// <summary>対象 GameObject 配下のメッシュが参照する元モデルアセットのパスを解決します。</summary>
        public string ResolveModelAssetPath(GameObject target)
        {
            if (target == null)
            {
                return null;
            }

            return AvatarSourceAssetResolver.FindModelAssetPath(target).Path;
        }

        /// <summary>Root 配下の Renderer が参照するテクスチャのパスを重複なく返します。</summary>
        public IReadOnlyList<string> CollectReferencedTexturePaths()
        {
            return AvatarTextureCollector.Collect(Root);
        }
    }
}
