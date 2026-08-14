using System;
using NUnit.Framework;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class MissingReferenceCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.MissingReferenceCheck";

        [Test]
        public void Metadata_UsesBuiltinIdAndRecommendedSeverity()
        {
            var check = CreateCheck();
            try
            {
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.missing-reference"));
                Assert.That(check.DefaultSeverity, Is.EqualTo(CheckSeverity.Recommended));
                Assert.That(check.SupportsFix, Is.False);
                Assert.That(check.GetType().IsSealed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void Evaluate_ReportsDestroyedObjectReferenceAsMissing()
        {
            var root = new GameObject("Avatar");
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            var renderer = body.AddComponent<SkinnedMeshRenderer>();
            var mesh = new Mesh();
            renderer.sharedMesh = mesh;
            UnityEngine.Object.DestroyImmediate(mesh);

            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.GreaterThanOrEqualTo(1));
                Assert.That(result.Findings, Has.Some.Matches<CheckFinding>(finding =>
                    finding.TargetPath == "Avatar/Body"
                    && finding.Message.Contains("SkinnedMeshRenderer")
                    && finding.Message.Contains("Missing")));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Evaluate_PassesForUnassignedAndValidReferences()
        {
            var root = new GameObject("Avatar");
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            // 未割り当て (None) の参照は Missing とは区別して合格にする
            body.AddComponent<SkinnedMeshRenderer>();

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
