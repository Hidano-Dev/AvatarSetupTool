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
        public void GetStatusColor_PassedIsGreen_FailedUsesSeverityColor()
        {
            var green = Parse("#3FB950");
            var red = Parse("#E5534B");
            var yellow = Parse("#D4A72C");
            var gray = Parse("#8B949E");

            var cases = new (CheckStatus Status, CheckSeverity Severity, UnityEngine.Color Expected)[]
            {
                (CheckStatus.Passed, CheckSeverity.Required, green),
                (CheckStatus.Passed, CheckSeverity.Recommended, green),
                (CheckStatus.Passed, CheckSeverity.Info, green),
                (CheckStatus.Error, CheckSeverity.Recommended, red),
                (CheckStatus.Failed, CheckSeverity.Required, red),
                (CheckStatus.Failed, CheckSeverity.Recommended, yellow),
                (CheckStatus.Failed, CheckSeverity.Info, gray)
            };

            foreach (var (status, severity, expected) in cases)
            {
                Assert.That(
                    CheckStatusUi.GetStatusColor(status, severity),
                    Is.EqualTo(expected),
                    $"status={status}, severity={severity}");
            }
        }

        private static UnityEngine.Color Parse(string html)
        {
            Assert.That(UnityEngine.ColorUtility.TryParseHtmlString(html, out var color), Is.True);
            return color;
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
