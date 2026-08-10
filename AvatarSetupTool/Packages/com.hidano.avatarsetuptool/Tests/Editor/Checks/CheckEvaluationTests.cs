using System;
using NUnit.Framework;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class CheckEvaluationTests
    {
        [Test]
        public void SeverityUi_MapsToContractColors()
        {
            Assert.That(CheckSeverityUi.GetColor(CheckSeverity.Required), Is.EqualTo(Parse("#E5534B")));
            Assert.That(CheckSeverityUi.GetColor(CheckSeverity.Recommended), Is.EqualTo(Parse("#D4A72C")));
            Assert.That(CheckSeverityUi.GetColor(CheckSeverity.Info), Is.EqualTo(Parse("#8B949E")));
        }

        [Test]
        public void Pass_HasNoFindings()
        {
            var result = CheckEvaluation.Pass();

            Assert.That(result.Passed, Is.True);
            Assert.That(result.Findings, Is.Empty);
        }

        [Test]
        public void PassWithNotes_PreservesFindings()
        {
            var note = new CheckFinding("Assets/avatar.prefab", "確認済みです。");
            var result = CheckEvaluation.Pass(new[] { note });

            Assert.That(result.Passed, Is.True);
            Assert.That(result.Findings, Has.Count.EqualTo(1));
            Assert.That(result.Findings[0].TargetPath, Is.EqualTo(note.TargetPath));
            Assert.That(result.Findings[0].Message, Is.EqualTo(note.Message));
        }

        [Test]
        public void Fail_RequiresAtLeastOneFinding()
        {
            Assert.Throws<ArgumentException>(() => CheckEvaluation.Fail(Array.Empty<CheckFinding>()));
        }

        [Test]
        public void Fail_SetsPassedFalse()
        {
            var result = CheckEvaluation.Fail(new[] { new CheckFinding("Root/Body", "設定が無効です。") });

            Assert.That(result.Passed, Is.False);
            Assert.That(result.Findings, Has.Count.EqualTo(1));
        }

        private static Color Parse(string html)
        {
            Color color;
            Assert.That(ColorUtility.TryParseHtmlString(html, out color), Is.True);
            return color;
        }
    }
}
