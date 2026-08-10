using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Text.RegularExpressions;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public sealed class CheckRunnerTests
    {
        private GameObject root;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("RunnerTarget");
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(root);
        }

        [Test]
        public void Run_IsolatesExceptionsAndAggregatesRequiredFailures()
        {
            var pass = ScriptableObject.CreateInstance<RunnerPassingDefinition>();
            var fail = ScriptableObject.CreateInstance<RunnerFailingDefinition>();
            var throws = ScriptableObject.CreateInstance<RunnerThrowingDefinition>();
            try
            {
                var items = new[]
                {
                    new ResolvedCheckItem(pass, CheckSeverity.Required, false, null),
                    new ResolvedCheckItem(throws, CheckSeverity.Required, false, null),
                    new ResolvedCheckItem(fail, CheckSeverity.Recommended, false, null)
                };

                LogAssert.Expect(LogType.Exception, new Regex("テスト例外"));
                var report = CheckRunner.Run(items, new CheckContext(root, "Assets/avatar.prefab"));

                Assert.That(report.TargetName, Is.EqualTo("RunnerTarget"));
                Assert.That(report.TargetAssetPath, Is.EqualTo("Assets/avatar.prefab"));
                Assert.That(report.TotalCount, Is.EqualTo(3));
                Assert.That(report.PassedCount, Is.EqualTo(1));
                Assert.That(report.FailedCount, Is.EqualTo(1));
                Assert.That(report.ErrorCount, Is.EqualTo(1));
                Assert.That(report.RequiredFailCount, Is.EqualTo(1));
                Assert.That(report.Results[1].Status, Is.EqualTo(CheckStatus.Error));
                Assert.That(report.Results[1].ErrorMessage, Does.Contain("テスト例外"));
                Assert.That(report.Results[2].Status, Is.EqualTo(CheckStatus.Failed));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(pass);
                UnityEngine.Object.DestroyImmediate(fail);
                UnityEngine.Object.DestroyImmediate(throws);
            }
        }

        [Test]
        public void Run_TreatsNullEvaluationAsErrorAndContinues()
        {
            var nullResult = ScriptableObject.CreateInstance<RunnerNullDefinition>();
            var pass = ScriptableObject.CreateInstance<RunnerPassingDefinition>();
            try
            {
                LogAssert.Expect(LogType.Exception, new Regex("チェック項目が null を返しました。"));
                var report = CheckRunner.Run(new[]
                {
                    new ResolvedCheckItem(nullResult, CheckSeverity.Required, false, null),
                    new ResolvedCheckItem(pass, CheckSeverity.Info, false, null)
                }, new CheckContext(root));

                Assert.That(report.Results[0].Status, Is.EqualTo(CheckStatus.Error));
                Assert.That(report.Results[0].ErrorMessage, Does.Contain("null を返しました"));
                Assert.That(report.Results[1].Status, Is.EqualTo(CheckStatus.Passed));
                Assert.That(report.RequiredFailCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(nullResult);
                UnityEngine.Object.DestroyImmediate(pass);
            }
        }
    }

    public sealed class RunnerPassingDefinition : AvatarCheckDefinition
    {
        public override string CheckId => "runner.pass";
        public override string DisplayName => "Pass";
        public override CheckEvaluation Evaluate(CheckContext context) => CheckEvaluation.Pass();
    }

    public sealed class RunnerFailingDefinition : AvatarCheckDefinition
    {
        public override string CheckId => "runner.fail";
        public override string DisplayName => "Fail";
        public override CheckEvaluation Evaluate(CheckContext context) =>
            CheckEvaluation.Fail(new[] { new CheckFinding("RunnerTarget", "失敗") });
    }

    public sealed class RunnerThrowingDefinition : AvatarCheckDefinition
    {
        public override string CheckId => "runner.throw";
        public override string DisplayName => "Throw";
        public override CheckEvaluation Evaluate(CheckContext context) => throw new InvalidOperationException("テスト例外");
    }

    public sealed class RunnerNullDefinition : AvatarCheckDefinition
    {
        public override string CheckId => "runner.null";
        public override string DisplayName => "Null";
        public override CheckEvaluation Evaluate(CheckContext context) => null;
    }
}
