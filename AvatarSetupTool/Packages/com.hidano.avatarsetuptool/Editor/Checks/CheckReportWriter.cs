using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    [Serializable]
    internal sealed class CheckReportJson
    {
        public int schemaVersion;
        public string generatedAt;
        public string toolVersion;
        public string targetName;
        public string targetAssetPath;
        public int totalCount;
        public int passedCount;
        public int failedCount;
        public int errorCount;
        public int requiredFailCount;
        public CheckReportItemJson[] results;
    }

    [Serializable]
    internal sealed class CheckReportItemJson
    {
        public string id;
        public string displayName;
        public string severity;
        public string defaultSeverity;
        public bool severityOverridden;
        public string status;
        public string errorMessage;
        public CheckReportFindingJson[] findings;
    }

    [Serializable]
    internal sealed class CheckReportFindingJson
    {
        public string targetPath;
        public string message;
    }

    internal static class CheckReportWriter
    {
        private const int SchemaVersion = 1;
        private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

        public static string ToJson(CheckRunReport report)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));

            return EditorJsonUtility.ToJson(CreateDto(report), true);
        }

        public static void Write(CheckRunReport report, string outputPath)
        {
            if (report == null)
                throw new ArgumentNullException(nameof(report));
            if (string.IsNullOrWhiteSpace(outputPath))
                throw new ArgumentException("Output path must not be empty.", nameof(outputPath));

            File.WriteAllText(outputPath, ToJson(report), new UTF8Encoding(false));
        }

        public static bool TryWrite(CheckRunReport report, string outputPath, out string errorMessage)
        {
            try
            {
                Write(report, outputPath);
                errorMessage = null;
                return true;
            }
            catch (Exception exception)
            {
                errorMessage = exception.Message;
                return false;
            }
        }

        private static CheckReportJson CreateDto(CheckRunReport report)
        {
            var results = new CheckReportItemJson[report.Results.Count];
            for (var i = 0; i < report.Results.Count; i++)
            {
                var result = report.Results[i];
                var findings = new CheckReportFindingJson[result.Findings.Count];
                for (var j = 0; j < result.Findings.Count; j++)
                {
                    var finding = result.Findings[j];
                    findings[j] = new CheckReportFindingJson
                    {
                        targetPath = finding.TargetPath,
                        message = finding.Message
                    };
                }

                results[i] = new CheckReportItemJson
                {
                    id = result.Id,
                    displayName = result.DisplayName,
                    severity = SeverityToString(result.AppliedSeverity),
                    defaultSeverity = SeverityToString(result.DefaultSeverity),
                    severityOverridden = result.SeverityOverridden,
                    status = StatusToString(result.Status),
                    errorMessage = result.ErrorMessage ?? string.Empty,
                    findings = findings
                };
            }

            var packageInfo = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CheckReportWriter).Assembly);
            return new CheckReportJson
            {
                schemaVersion = SchemaVersion,
                generatedAt = report.TimestampUtc.ToUniversalTime().ToString(TimestampFormat, System.Globalization.CultureInfo.InvariantCulture),
                toolVersion = packageInfo == null ? string.Empty : packageInfo.version,
                targetName = report.TargetName,
                targetAssetPath = report.TargetAssetPath ?? string.Empty,
                totalCount = report.TotalCount,
                passedCount = report.PassedCount,
                failedCount = report.FailedCount,
                errorCount = report.ErrorCount,
                requiredFailCount = report.RequiredFailCount,
                results = results
            };
        }

        private static string SeverityToString(CheckSeverity severity)
        {
            switch (severity)
            {
                case CheckSeverity.Required: return "required";
                case CheckSeverity.Recommended: return "recommended";
                case CheckSeverity.Info: return "info";
                default: throw new ArgumentOutOfRangeException(nameof(severity), severity, null);
            }
        }

        private static string StatusToString(CheckStatus status)
        {
            switch (status)
            {
                case CheckStatus.Passed: return "passed";
                case CheckStatus.Failed: return "failed";
                case CheckStatus.Error: return "error";
                default: throw new ArgumentOutOfRangeException(nameof(status), status, null);
            }
        }
    }
}
