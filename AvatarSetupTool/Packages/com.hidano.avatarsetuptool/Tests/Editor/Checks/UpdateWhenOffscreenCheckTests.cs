using System;
using NUnit.Framework;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class UpdateWhenOffscreenCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.UpdateWhenOffscreenCheck";

        [Test]
        public void Metadata_UsesBuiltinIdAndRecommendedSeverity()
        {
            var check = CreateCheck();
            try
            {
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.update-when-offscreen"));
                Assert.That(check.DefaultSeverity, Is.EqualTo(CheckSeverity.Recommended));
                Assert.That(check.GetType().IsSealed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void Evaluate_ReportsDisabledRenderersByHierarchyPath()
        {
            var root = new GameObject("Avatar");
            var valid = new GameObject("Visible");
            valid.transform.SetParent(root.transform);
            var invalid = new GameObject("Body");
            invalid.transform.SetParent(root.transform);

            var validRenderer = valid.AddComponent<SkinnedMeshRenderer>();
            validRenderer.updateWhenOffscreen = true;
            var invalidRenderer = invalid.AddComponent<SkinnedMeshRenderer>();
            invalidRenderer.updateWhenOffscreen = false;

            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].TargetPath, Is.EqualTo("Avatar/Body"));
                Assert.That(result.Findings[0].Message, Is.EqualTo("Update When Offscreen が無効です"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Evaluate_PassesWhenAllRenderersAreEnabled()
        {
            var root = new GameObject("Avatar");
            var child = new GameObject("Body");
            child.transform.SetParent(root.transform);
            child.AddComponent<SkinnedMeshRenderer>().updateWhenOffscreen = true;

            var check = CreateCheck();
            try
            {
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ApplyFix_EnablesDisabledRenderersAndRegistersEachEdit()
        {
            var root = new GameObject("Avatar");
            var first = root.AddComponent<SkinnedMeshRenderer>();
            var child = new GameObject("Body");
            child.transform.SetParent(root.transform);
            var second = child.AddComponent<SkinnedMeshRenderer>();
            var registered = 0;
            var check = CreateCheck();
            try
            {
                var fixContext = new CheckFixContext(
                    new CheckContext(root),
                    true,
                    _ => registered++);

                var result = check.ApplyFix(fixContext);

                Assert.That(check.SupportsFix, Is.True);
                Assert.That(result.FixedCount, Is.EqualTo(2));
                Assert.That(result.Skipped, Is.Empty);
                Assert.That(registered, Is.EqualTo(2));
                Assert.That(first.updateWhenOffscreen, Is.True);
                Assert.That(second.updateWhenOffscreen, Is.True);
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ApplyFix_SkipsAllRenderersWhenComponentEditsCannotPersist()
        {
            var root = new GameObject("Avatar");
            var first = root.AddComponent<SkinnedMeshRenderer>();
            var child = new GameObject("Body");
            child.transform.SetParent(root.transform);
            var second = child.AddComponent<SkinnedMeshRenderer>();
            var registered = 0;
            var check = CreateCheck();
            try
            {
                var fixContext = new CheckFixContext(
                    new CheckContext(root),
                    false,
                    _ => registered++);

                var result = check.ApplyFix(fixContext);

                Assert.That(result.FixedCount, Is.EqualTo(0));
                Assert.That(result.Skipped, Has.Count.EqualTo(2));
                Assert.That(result.Skipped[0].Message, Does.Contain("永続"));
                Assert.That(result.Skipped[1].Message, Does.Contain("永続"));
                Assert.That(registered, Is.EqualTo(0));
                Assert.That(first.updateWhenOffscreen, Is.False);
                Assert.That(second.updateWhenOffscreen, Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static AvatarCheckDefinition CreateCheck()
        {
            var type = typeof(AvatarCheckDefinition).Assembly.GetType(CheckTypeName);
            Assert.That(type, Is.Not.Null);
            return (AvatarCheckDefinition)Activator.CreateInstance(type, true);
        }
    }
}
