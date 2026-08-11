using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    internal enum CheckStatus
    {
        Passed,
        Failed,
        Error
    }

    internal sealed class CheckItemResult
    {
        internal CheckItemResult(
            string id,
            string displayName,
            CheckSeverity appliedSeverity,
            CheckSeverity defaultSeverity,
            bool severityOverridden,
            CheckStatus status,
            IReadOnlyList<CheckFinding> findings,
            string errorMessage)
        {
            Id = id;
            DisplayName = displayName;
            AppliedSeverity = appliedSeverity;
            DefaultSeverity = defaultSeverity;
            SeverityOverridden = severityOverridden;
            Status = status;
            Findings = CopyFindings(findings);
            ErrorMessage = errorMessage;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public CheckSeverity AppliedSeverity { get; }
        public CheckSeverity DefaultSeverity { get; }
        public bool SeverityOverridden { get; }
        public CheckStatus Status { get; }
        public IReadOnlyList<CheckFinding> Findings { get; }
        public string ErrorMessage { get; }

        private static IReadOnlyList<CheckFinding> CopyFindings(IReadOnlyList<CheckFinding> findings)
        {
            if (findings == null || findings.Count == 0)
                return Array.Empty<CheckFinding>();

            var copy = new CheckFinding[findings.Count];
            for (var i = 0; i < findings.Count; i++)
                copy[i] = findings[i];

            return Array.AsReadOnly(copy);
        }
    }

    internal sealed class CheckRunReport
    {
        internal CheckRunReport(
            DateTime timestampUtc,
            string targetName,
            string targetAssetPath,
            IReadOnlyList<CheckItemResult> results)
        {
            TimestampUtc = timestampUtc.Kind == DateTimeKind.Utc
                ? timestampUtc
                : timestampUtc.ToUniversalTime();
            TargetName = targetName;
            TargetAssetPath = targetAssetPath;
            Results = CopyResults(results);

            TotalCount = Results.Count;
            foreach (var result in Results)
            {
                if (result.Status == CheckStatus.Passed)
                    PassedCount++;
                else if (result.Status == CheckStatus.Failed)
                    FailedCount++;
                else
                    ErrorCount++;

                if (result.AppliedSeverity == CheckSeverity.Required && result.Status != CheckStatus.Passed)
                    RequiredFailCount++;

                if (result.Status == CheckStatus.Failed && result.AppliedSeverity != CheckSeverity.Required)
                    AdvisoryFailCount++;
            }
        }

        public DateTime TimestampUtc { get; }
        public string TargetName { get; }
        public string TargetAssetPath { get; }
        public IReadOnlyList<CheckItemResult> Results { get; }
        public int TotalCount { get; }
        public int PassedCount { get; }
        public int FailedCount { get; }
        public int ErrorCount { get; }
        public int RequiredFailCount { get; }
        internal int AdvisoryFailCount { get; }

        private static IReadOnlyList<CheckItemResult> CopyResults(IReadOnlyList<CheckItemResult> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            var copy = new CheckItemResult[results.Count];
            for (var i = 0; i < results.Count; i++)
                copy[i] = results[i] ?? throw new ArgumentException("結果一覧に null が含まれています。", nameof(results));

            return Array.AsReadOnly(copy);
        }
    }

    internal static class CheckRunner
    {
        public static CheckRunReport Run(
            IReadOnlyList<ResolvedCheckItem> items,
            CheckContext context)
        {
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            if (context == null)
                throw new ArgumentNullException(nameof(context));

            var results = new List<CheckItemResult>(items.Count);
            foreach (var item in items)
            {
                if (item == null || item.Definition == null)
                {
                    var error = new InvalidOperationException("チェック項目が null です。");
                    Debug.LogException(error);
                    results.Add(new CheckItemResult(
                        string.Empty, string.Empty, CheckSeverity.Info, CheckSeverity.Info, false,
                        CheckStatus.Error, Array.Empty<CheckFinding>(), error.Message));
                    continue;
                }

                var definition = item.Definition;
                try
                {
                    var evaluation = definition.Evaluate(context);
                    if (evaluation == null)
                        throw new InvalidOperationException("チェック項目が null を返しました。");

                    results.Add(new CheckItemResult(
                        definition.CheckId,
                        definition.DisplayName,
                        item.AppliedSeverity,
                        definition.DefaultSeverity,
                        item.SeverityOverridden,
                        evaluation.Passed ? CheckStatus.Passed : CheckStatus.Failed,
                        evaluation.Findings,
                        null));
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    results.Add(new CheckItemResult(
                        definition.CheckId,
                        definition.DisplayName,
                        item.AppliedSeverity,
                        definition.DefaultSeverity,
                        item.SeverityOverridden,
                        CheckStatus.Error,
                        Array.Empty<CheckFinding>(),
                        exception.Message));
                }
            }

            return new CheckRunReport(
                DateTime.UtcNow,
                context.Root.name,
                context.SourceAssetPath,
                results);
        }
    }
}
