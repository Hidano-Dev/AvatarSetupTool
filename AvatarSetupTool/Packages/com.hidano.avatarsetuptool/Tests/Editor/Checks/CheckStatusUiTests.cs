using NUnit.Framework;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CheckStatusUiTests
    {
        [Test]
        public void GetStatusLabel_UsesSeverityAwareLabels()
        {
            // internal 型 (CheckStatus) は public シグネチャに出せないため、本体でマトリクスを検証する
            var cases = new (CheckStatus Status, CheckSeverity Severity, string Expected)[]
            {
                (CheckStatus.Passed, CheckSeverity.Required, "合格"),
                (CheckStatus.Passed, CheckSeverity.Recommended, "合格"),
                (CheckStatus.Passed, CheckSeverity.Info, "合格"),
                (CheckStatus.Error, CheckSeverity.Required, "エラー"),
                (CheckStatus.Error, CheckSeverity.Recommended, "エラー"),
                (CheckStatus.Error, CheckSeverity.Info, "エラー"),
                (CheckStatus.Failed, CheckSeverity.Required, "不合格"),
                (CheckStatus.Failed, CheckSeverity.Recommended, "要確認"),
                (CheckStatus.Failed, CheckSeverity.Info, "要確認")
            };

            foreach (var (status, severity, expected) in cases)
            {
                Assert.That(
                    CheckStatusUi.GetStatusLabel(status, severity),
                    Is.EqualTo(expected),
                    $"status={status}, severity={severity}");
            }
        }

        [Test]
        public void CheckRunReport_CountsFailedNonRequiredItemsAsAdvisory()
        {
            var report = new CheckRunReport(
                System.DateTime.UtcNow,
                "Avatar",
                null,
                new[]
                {
                    CreateResult(CheckSeverity.Required, CheckStatus.Failed),
                    CreateResult(CheckSeverity.Recommended, CheckStatus.Failed),
                    CreateResult(CheckSeverity.Info, CheckStatus.Failed),
                    CreateResult(CheckSeverity.Recommended, CheckStatus.Passed),
                    CreateResult(CheckSeverity.Info, CheckStatus.Error)
                });

            Assert.That(report.RequiredFailCount, Is.EqualTo(1));
            Assert.That(report.AdvisoryFailCount, Is.EqualTo(2));
            Assert.That(report.PassedCount, Is.EqualTo(1));
            Assert.That(report.ErrorCount, Is.EqualTo(1));
            Assert.That(report.TotalCount, Is.EqualTo(5));
        }

        private static CheckItemResult CreateResult(CheckSeverity severity, CheckStatus status)
        {
            return new CheckItemResult(
                "check.id",
                "Check",
                severity,
                severity,
                false,
                status,
                System.Array.Empty<CheckFinding>(),
                null);
        }
    }
}
