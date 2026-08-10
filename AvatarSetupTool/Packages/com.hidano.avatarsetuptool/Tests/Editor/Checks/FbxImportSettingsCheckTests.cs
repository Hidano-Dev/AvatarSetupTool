using System;
using NUnit.Framework;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class FbxImportSettingsCheckTests
    {
        private const string CheckTypeName = "Hidano.AvatarSetupTool.Editor.FbxImportSettingsCheck";

        [Test]
        public void Metadata_UsesBuiltinIdAndRecommendedSeverity()
        {
            var check = CreateCheck();
            try
            {
                Assert.That(check.CheckId, Is.EqualTo("com.hidano.avatarsetuptool.fbx-import-settings"));
                Assert.That(check.DefaultSeverity, Is.EqualTo(CheckSeverity.Recommended));
                Assert.That(check.GetType().IsSealed, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(check);
            }
        }

        [Test]
        public void Evaluate_PassesWithInfoWhenSourceFbxCannotBeResolved()
        {
            var root = new GameObject("Avatar");
            var avatarObject = new GameObject("AvatarRoot");
            avatarObject.transform.SetParent(root.transform);
            var animator = avatarObject.AddComponent<Animator>();
            var avatar = AvatarBuilder.BuildGenericAvatar(avatarObject, string.Empty);
            animator.avatar = avatar;
            var check = CreateCheck();

            try
            {
                var result = check.Evaluate(new CheckContext(root));

                Assert.That(result.Passed, Is.True, string.Join(" | ", System.Linq.Enumerable.Select(result.Findings, finding => finding.Message)));
                Assert.That(result.Findings, Has.Count.EqualTo(1));
                Assert.That(result.Findings[0].TargetPath, Is.EqualTo("Avatar/AvatarRoot"));
                Assert.That(result.Findings[0].Message, Does.Contain("元 FBX を特定できないため検査をスキップ"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(avatar);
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
