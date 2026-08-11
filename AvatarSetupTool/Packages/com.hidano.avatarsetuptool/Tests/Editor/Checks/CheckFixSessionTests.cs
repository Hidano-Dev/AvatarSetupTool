using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using System.Text.RegularExpressions;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class CheckFixSessionTests
    {
        [Test]
        public void Run_ContinuesAfterItemException_AndReturnsEachOutcome()
        {
            var root = new GameObject("FixSessionRoot");
            try
            {
                var definitions = new List<ResolvedCheckItem>
                {
                    CreateItem<SessionFixDefinition>(false),
                    CreateItem<ThrowingFixDefinition>(false),
                    CreateItem<SessionFixDefinition>(false)
                };

                LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: expected"));
                var result = CheckFixSession.Run(root, definitions);

                Assert.That(result.SessionException, Is.Null);
                Assert.That(result.Items, Has.Count.EqualTo(3));
                Assert.That(result.Items[0].Succeeded, Is.True);
                Assert.That(result.Items[1].Exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(result.Items[2].Succeeded, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static ResolvedCheckItem CreateItem<T>(bool overridden) where T : AvatarCheckDefinition
        {
            var definition = ScriptableObject.CreateInstance<T>();
            definition.hideFlags = HideFlags.HideAndDontSave;
            return new ResolvedCheckItem(definition, CheckSeverity.Recommended, overridden, null);
        }

        private sealed class SessionFixDefinition : AvatarCheckDefinition
        {
            public override bool SupportsFix => true;
            public override CheckEvaluation Evaluate(CheckContext context) => CheckEvaluation.Pass();
            public override CheckFixResult ApplyFix(CheckFixContext context) => CheckFixResult.Done(1);
        }

        private sealed class ThrowingFixDefinition : AvatarCheckDefinition
        {
            public override bool SupportsFix => true;
            public override CheckEvaluation Evaluate(CheckContext context) => CheckEvaluation.Pass();
            public override CheckFixResult ApplyFix(CheckFixContext context) => throw new InvalidOperationException("expected");
        }
    }
}
