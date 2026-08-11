using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>自動修正の実行対象と保存戦略を提供するコンテキストです。</summary>
    public sealed class CheckFixContext
    {
        private readonly Action<UnityEngine.Object> registerComponentEdit;

        /// <summary>修正対象の検査コンテキストです。</summary>
        public CheckContext Context { get; }

        /// <summary>コンポーネント編集を保存できるかどうかです。</summary>
        public bool CanPersistComponentEdits { get; }

        /// <summary>
        /// 修正対象のコンポーネントを変更前に登録します。
        /// シーンでは Undo 登録、プレハブでは Dirty 化など、呼び出し側の保存戦略が適用されます。
        /// </summary>
        public void RegisterComponentEdit(UnityEngine.Object target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            registerComponentEdit(target);
        }

        /// <summary>自動修正コンテキストを作成します。</summary>
        public CheckFixContext(
            CheckContext context,
            bool canPersistComponentEdits,
            Action<UnityEngine.Object> registerComponentEdit)
        {
            Context = context ?? throw new ArgumentNullException(nameof(context));
            this.registerComponentEdit = registerComponentEdit
                ?? throw new ArgumentNullException(nameof(registerComponentEdit));
            CanPersistComponentEdits = canPersistComponentEdits;
        }
    }

    /// <summary>自動修正 1 項目分の実行結果です。</summary>
    public sealed class CheckFixResult
    {
        private CheckFixResult(int fixedCount, IReadOnlyList<CheckFinding> skipped)
        {
            if (fixedCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(fixedCount), fixedCount, "修正件数は負にできません。");
            }

            if (skipped == null)
            {
                throw new ArgumentNullException(nameof(skipped));
            }

            var copy = new CheckFinding[skipped.Count];
            for (var i = 0; i < skipped.Count; i++)
            {
                copy[i] = skipped[i];
            }

            FixedCount = fixedCount;
            Skipped = Array.AsReadOnly(copy);
        }

        /// <summary>修正した指摘数です。</summary>
        public int FixedCount { get; }

        /// <summary>保存不能などで見送った指摘です。</summary>
        public IReadOnlyList<CheckFinding> Skipped { get; }

        /// <summary>スキップなしの修正結果を作成します。</summary>
        public static CheckFixResult Done(int fixedCount)
        {
            return new CheckFixResult(fixedCount, Array.Empty<CheckFinding>());
        }

        /// <summary>修正結果を作成します。</summary>
        public static CheckFixResult Done(int fixedCount, IReadOnlyList<CheckFinding> skipped)
        {
            return new CheckFixResult(fixedCount, skipped);
        }
    }
}
