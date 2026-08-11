using System;
using NUnit.Framework;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class CheckFixContractTests
    {
        [Test]
        public void DefaultDefinition_DoesNotSupportFix_AndApplyFixThrows()
        {
            var definition = ScriptableObject.CreateInstance<TestCheckDefinition>();
            var root = new GameObject("Root");
            try
            {
                var context = new CheckFixContext(new CheckContext(root), true, _ => { });

                Assert.That(definition.SupportsFix, Is.False);
                Assert.Throws<NotSupportedException>(() => definition.ApplyFix(context));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void CheckFixContext_ExposesValuesAndRegistersTarget()
        {
            var root = new GameObject("Root");
            var component = root.AddComponent<BoxCollider>();
            UnityEngine.Object registered = null;
            try
            {
                var context = new CheckContext(root);
                var fixContext = new CheckFixContext(context, false, target => registered = target);

                fixContext.RegisterComponentEdit(component);

                Assert.That(fixContext.Context, Is.SameAs(context));
                Assert.That(fixContext.CanPersistComponentEdits, Is.False);
                Assert.That(registered, Is.SameAs(component));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void CheckFixResult_DoneCopiesSkippedFindingsAndRejectsInvalidValues()
        {
            var skipped = new[] { new CheckFinding("Root/Renderer", "保存できません") };
            var result = CheckFixResult.Done(2, skipped);

            skipped[0] = new CheckFinding("Changed", "Changed");

            Assert.That(result.FixedCount, Is.EqualTo(2));
            Assert.That(result.Skipped, Has.Count.EqualTo(1));
            Assert.That(result.Skipped[0].TargetPath, Is.EqualTo("Root/Renderer"));
            Assert.That(CheckFixResult.Done(0).Skipped, Is.Empty);
            Assert.Throws<ArgumentOutOfRangeException>(() => CheckFixResult.Done(-1));
            Assert.Throws<ArgumentNullException>(() => CheckFixResult.Done(0, null));
        }

        private sealed class TestCheckDefinition : AvatarCheckDefinition
        {
            public override CheckEvaluation Evaluate(CheckContext context)
            {
                return CheckEvaluation.Pass();
            }
        }
    }
}
