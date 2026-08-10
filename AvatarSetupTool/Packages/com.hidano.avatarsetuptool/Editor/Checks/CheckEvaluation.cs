using System;
using System.Collections.Generic;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>検査で報告する対象パスと利用者向けメッセージです。</summary>
    public readonly struct CheckFinding
    {
        public CheckFinding(string targetPath, string message)
        {
            TargetPath = targetPath ?? throw new ArgumentNullException(nameof(targetPath));
            Message = message ?? throw new ArgumentNullException(nameof(message));
        }

        /// <summary>指摘対象の Hierarchy パスまたはアセットパスです。</summary>
        public string TargetPath { get; }

        /// <summary>利用者向けの詳細メッセージです。</summary>
        public string Message { get; }
    }

    /// <summary>検査の合否と指摘一覧を表す不変の値契約です。</summary>
    public sealed class CheckEvaluation
    {
        private CheckEvaluation(bool passed, IReadOnlyList<CheckFinding> findings)
        {
            Passed = passed;
            Findings = findings;
        }

        public bool Passed { get; }

        public IReadOnlyList<CheckFinding> Findings { get; }

        /// <summary>指摘のない合格結果を作成します。</summary>
        public static CheckEvaluation Pass()
        {
            return new CheckEvaluation(true, Array.Empty<CheckFinding>());
        }

        /// <summary>情報メッセージを含む合格結果を作成します。</summary>
        public static CheckEvaluation Pass(IReadOnlyList<CheckFinding> notes)
        {
            return new CheckEvaluation(true, CopyFindings(notes, nameof(notes)));
        }

        /// <summary>1 件以上の指摘を含む不合格結果を作成します。</summary>
        public static CheckEvaluation Fail(IReadOnlyList<CheckFinding> findings)
        {
            var copiedFindings = CopyFindings(findings, nameof(findings));
            if (copiedFindings.Count == 0)
            {
                throw new ArgumentException("不合格結果には 1 件以上の指摘が必要です。", nameof(findings));
            }

            return new CheckEvaluation(false, copiedFindings);
        }

        private static IReadOnlyList<CheckFinding> CopyFindings(
            IReadOnlyList<CheckFinding> findings,
            string parameterName)
        {
            if (findings == null)
            {
                throw new ArgumentNullException(parameterName);
            }

            var copy = new CheckFinding[findings.Count];
            for (var i = 0; i < findings.Count; i++)
            {
                copy[i] = findings[i];
            }

            return Array.AsReadOnly(copy);
        }
    }
}
