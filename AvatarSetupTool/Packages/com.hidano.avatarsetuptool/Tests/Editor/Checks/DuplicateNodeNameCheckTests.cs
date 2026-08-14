using System;
using NUnit.Framework;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class DuplicateNodeNameCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.DuplicateNodeNameCheck";

        [Test]
        public void Metadata_UsesBuiltinIdAndInfoSeverity()
        {
            var check = CreateCheck();
            try
            {
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.duplicate-node-name"));
                Assert.That(check.DefaultSeverity, Is.EqualTo(CheckSeverity.Info));
                Assert.That(check.SupportsFix, Is.False);
                Assert.That(check.GetType().IsSealed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void Evaluate_ReportsNodesSharingTheSameNameWithPaths()
        {
            var root = new GameObject("Avatar");
            var left = new GameObject("Arm");
            left.transform.SetParent(root.transform);
            var container = new GameObject("Body");
            container.transform.SetParent(root.transform);
            var right = new GameObject("Arm");
            right.transform.SetParent(container.transform);

            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].TargetPath, Is.EqualTo("Arm"));
                Assert.That(result.Findings[0].Message, Does.Contain("2 個"));
                Assert.That(result.Findings[0].Message, Does.Contain("Avatar/Arm"));
                Assert.That(result.Findings[0].Message, Does.Contain("Avatar/Body/Arm"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Evaluate_PassesWhenAllDescendantNamesAreUnique()
        {
            var root = new GameObject("Avatar");
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            var head = new GameObject("Head");
            head.transform.SetParent(body.transform);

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
        public void Evaluate_IgnoresRootSharingANameWithADescendant()
        {
            var root = new GameObject("Avatar");
            var child = new GameObject("Avatar");
            child.transform.SetParent(root.transform);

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

        private static AvatarCheckDefinition CreateCheck()
        {
            var type = typeof(AvatarCheckDefinition).Assembly.GetType(CheckTypeName);
            Assert.That(type, Is.Not.Null);
            return (AvatarCheckDefinition)Activator.CreateInstance(type, true);
        }
    }
}
