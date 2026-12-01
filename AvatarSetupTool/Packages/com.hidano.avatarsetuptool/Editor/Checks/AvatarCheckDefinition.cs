using System;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// アバターチェック項目のユーザー拡張用抽象基底クラスです。
    /// </summary>
    public abstract class AvatarCheckDefinition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField, TextArea] private string description;
        [SerializeField] private CheckSeverity defaultSeverity = CheckSeverity.Recommended;

        /// <summary>
        /// 一意なチェック項目 ID です。空の場合はカタログから除外されます。
        /// ビルトイン項目は必要に応じてプロパティを override して固定値を返せます。
        /// </summary>
        public virtual string CheckId => id;

        /// <summary>ユーザー向けに表示するチェック項目名です。</summary>
        public virtual string DisplayName => displayName;

        /// <summary>チェック項目の説明です。</summary>
        public virtual string Description => description;

        /// <summary>ラベル上書きがない場合に適用する重要度です。</summary>
        public virtual CheckSeverity DefaultSeverity => defaultSeverity;

        /// <summary>この項目が自動修正に対応するかどうかです。既定値は false です。</summary>
        public virtual bool SupportsFix => false;

        /// <summary>
        /// 検査観点を再走査し、現時点の不適合を修正します。
        /// SupportsFix が true の場合のみ呼び出されます。
        /// </summary>
        public virtual CheckFixResult ApplyFix(CheckFixContext context)
        {
            throw new NotSupportedException("このチェック項目は自動修正に対応していません。");
        }

        /// <summary>
        /// 指定された検査コンテキストを読み取り、検査結果を返します。
        /// 事前条件: context は null ではありません。Targets は 1 件以上ですが、プロップなど
        /// Avatar 付き Animator を持たない対象では Avatars が空 (IsProp が true) になります。
        /// 事後条件: null ではない CheckEvaluation を返します。
        /// 不変条件: 検査対象および参照アセットを変更してはなりません。
        /// </summary>
        public abstract CheckEvaluation Evaluate(CheckContext context);
    }
}
