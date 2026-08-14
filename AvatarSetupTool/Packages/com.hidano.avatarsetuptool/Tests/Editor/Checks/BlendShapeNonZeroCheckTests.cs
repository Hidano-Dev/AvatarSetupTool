using System;
using NUnit.Framework;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class BlendShapeNonZeroCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.BlendShapeNonZeroCheck";

        [Test]
        public void Metadata_UsesBuiltinIdAndInfoSeverity()
        {
            var check = CreateCheck();
            try
            {
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.blendshape-nonzero"));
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
        public void Evaluate_ReportsNonZeroBlendShapeWeightsWithShapeName()
        {
            var root = new GameObject("Avatar");
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform);
            var renderer = body.AddComponent<SkinnedMeshRenderer>();
            var mesh = CreateMeshWithBlendShapes("smile", "blink");
            renderer.sharedMesh = mesh;
            renderer.SetBlendShapeWeight(0, 50f);

            var check = CreateCheck();
            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.False);
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].TargetPath, Is.EqualTo("Avatar/Body"));
                Assert.That(result.Findings[0].Message, Does.Contain("smile"));
                Assert.That(result.Findings[0].Message, Does.Contain("50"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Evaluate_PassesWhenAllBlendShapeWeightsAreZero()
        {
            var root = new GameObject("Avatar");
            var renderer = root.AddComponent<SkinnedMeshRenderer>();
            var mesh = CreateMeshWithBlendShapes("smile");
            renderer.sharedMesh = mesh;

            var check = CreateCheck();
            try
            {
                Assert.That(check.Evaluate(new CheckContext(root)).Passed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Evaluate_PassesWhenRendererHasNoMesh()
        {
            var root = new GameObject("Avatar");
            root.AddComponent<SkinnedMeshRenderer>();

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

        private static Mesh CreateMeshWithBlendShapes(params string[] shapeNames)
        {
            var mesh = new Mesh
            {
                vertices = new[] { Vector3.zero, Vector3.up, Vector3.right },
            };
            foreach (var shapeName in shapeNames)
                mesh.AddBlendShapeFrame(shapeName, 100f, new Vector3[3], null, null);

            return mesh;
        }

        private static AvatarCheckDefinition CreateCheck()
        {
            var type = typeof(AvatarCheckDefinition).Assembly.GetType(CheckTypeName);
            Assert.That(type, Is.Not.Null);
            return (AvatarCheckDefinition)Activator.CreateInstance(type, true);
        }
    }
}
