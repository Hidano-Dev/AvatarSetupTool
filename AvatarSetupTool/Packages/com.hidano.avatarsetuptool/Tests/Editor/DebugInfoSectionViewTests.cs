using System;
using NUnit.Framework;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class DebugInfoSectionViewTests
    {
        private static readonly DateTime Now = new DateTime(2026, 8, 14, 12, 0, 0);

        [Test]
        public void ClassifyExportedAge_ReturnsFreshUnder30Minutes()
        {
            Assert.That(
                DebugInfoSectionView.ClassifyExportedAge(Now.AddMinutes(-29), Now),
                Is.EqualTo(DebugInfoSectionView.ExportedAge.Fresh));
        }

        [Test]
        public void ClassifyExportedAge_ReturnsStaleAt30Minutes()
        {
            Assert.That(
                DebugInfoSectionView.ClassifyExportedAge(Now.AddMinutes(-30), Now),
                Is.EqualTo(DebugInfoSectionView.ExportedAge.Stale));
        }

        [Test]
        public void ClassifyExportedAge_ReturnsStaleUnder24Hours()
        {
            Assert.That(
                DebugInfoSectionView.ClassifyExportedAge(Now.AddHours(-23), Now),
                Is.EqualTo(DebugInfoSectionView.ExportedAge.Stale));
        }

        [Test]
        public void ClassifyExportedAge_ReturnsVeryStaleAt24Hours()
        {
            Assert.That(
                DebugInfoSectionView.ClassifyExportedAge(Now.AddHours(-24), Now),
                Is.EqualTo(DebugInfoSectionView.ExportedAge.VeryStale));
        }

        [Test]
        public void FormatElapsed_FormatsMinutesHoursAndDays()
        {
            Assert.That(DebugInfoSectionView.FormatElapsed(TimeSpan.FromMinutes(5)), Is.EqualTo("5 分前"));
            Assert.That(DebugInfoSectionView.FormatElapsed(TimeSpan.FromHours(3)), Is.EqualTo("3 時間前"));
            Assert.That(DebugInfoSectionView.FormatElapsed(TimeSpan.FromDays(4)), Is.EqualTo("4 日前"));
        }
    }
}
