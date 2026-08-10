using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CheckReportWriterTests
    {
        private string outputPath;

        [SetUp]
        public void SetUp()
        {
            outputPath = Path.Combine(Path.GetTempPath(), "avatar-check-report-" + Guid.NewGuid().ToString("N") + ".json");
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(outputPath))
                File.Delete(outputPath);
        }

        [Test]
        public void Write_EmitsSchemaMetadataAndStringEnums()
        {
            var report = new CheckRunReport(
                new DateTime(2026, 8, 10, 12, 34, 56, DateTimeKind.Utc),
                "MyAvatar",
                null,
                new[]
                {
                    new CheckItemResult(
                        "check.id", "Check", CheckSeverity.Recommended, CheckSeverity.Required, true,
                        CheckStatus.Failed,
                        new[] { new CheckFinding("MyAvatar/Body", "Needs attention") }, null)
                });

            CheckReportWriter.Write(report, outputPath);
            var json = File.ReadAllText(outputPath, Encoding.UTF8);
            var parsed = JsonUtility.FromJson<CheckReportJson>(json);

            Assert.That(json.Length, Is.GreaterThan(0));
            Assert.That(json[0], Is.Not.EqualTo('\uFEFF'));
            Assert.That(parsed.schemaVersion, Is.EqualTo(1));
            Assert.That(parsed.generatedAt, Is.EqualTo("2026-08-10T12:34:56Z"));
            Assert.That(parsed.targetName, Is.EqualTo("MyAvatar"));
            Assert.That(parsed.targetAssetPath, Is.EqualTo(string.Empty));
            Assert.That(parsed.failedCount, Is.EqualTo(1));
            Assert.That(parsed.results[0].severity, Is.EqualTo("recommended"));
            Assert.That(parsed.results[0].defaultSeverity, Is.EqualTo("required"));
            Assert.That(parsed.results[0].status, Is.EqualTo("failed"));
            Assert.That(parsed.results[0].findings[0].targetPath, Is.EqualTo("MyAvatar/Body"));
        }
    }
}
