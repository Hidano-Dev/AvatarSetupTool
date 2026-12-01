using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class CheckContextTests
    {
        private const string TempFolder = "Assets/CheckContextTests";

        [SetUp]
        public void SetUp()
        {
            if (!AssetDatabase.IsValidFolder(TempFolder))
            {
                AssetDatabase.CreateFolder("Assets", "CheckContextTests");
            }
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(TempFolder);
            AssetDatabase.Refresh();
        }

        [Test]
        public void CollectReferencedTexturePaths_ReturnsUniqueMaterialTextures()
        {
            var texture = new Texture2D(2, 2);
            var texturePath = TempFolder + "/texture.asset";
            AssetDatabase.CreateAsset(texture, texturePath);
            var material = new Material(Shader.Find("Sprites/Default"));
            var materialPath = TempFolder + "/material.mat";
            AssetDatabase.CreateAsset(material, materialPath);
            material.mainTexture = texture;

            var root = new GameObject("Root");
            var child = new GameObject("Child");
            child.transform.SetParent(root.transform);
            var first = child.AddComponent<MeshRenderer>();
            var second = root.AddComponent<MeshRenderer>();
            first.sharedMaterial = material;
            second.sharedMaterial = material;

            try
            {
                var context = new CheckContext(root);
                var paths = context.CollectReferencedTexturePaths();

                Assert.That(paths, Is.EqualTo(new[] { texturePath }));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Context_ExposesOnlyAvatarAnimators()
        {
            var root = new GameObject("Root");
            var child = new GameObject("Avatar");
            child.transform.SetParent(root.transform);
            var animator = child.AddComponent<Animator>();
            var avatar = AvatarBuilder.BuildGenericAvatar(child, string.Empty);
            animator.avatar = avatar;

            try
            {
                var context = new CheckContext(root, "Assets/avatar.prefab");

                Assert.That(context.SourceAssetPath, Is.EqualTo("Assets/avatar.prefab"));
                Assert.That(context.Avatars, Is.EqualTo(new[] { animator }));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Context_WithoutAvatar_TreatsRootAsSingleTarget()
        {
            var root = new GameObject("Prop");
            var child = new GameObject("Mesh");
            child.transform.SetParent(root.transform);
            child.AddComponent<Animator>(); // Avatar 無しの Animator は対象に数えない

            try
            {
                var context = new CheckContext(root);

                Assert.That(context.IsProp, Is.True);
                Assert.That(context.Avatars, Is.Empty);
                Assert.That(context.Targets, Is.EqualTo(new[] { root }));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Context_WithAvatar_TargetsAreAvatarObjects()
        {
            var root = new GameObject("Root");
            var child = new GameObject("Avatar");
            child.transform.SetParent(root.transform);
            var animator = child.AddComponent<Animator>();
            var avatar = AvatarBuilder.BuildGenericAvatar(child, string.Empty);
            animator.avatar = avatar;

            try
            {
                var context = new CheckContext(root);

                Assert.That(context.IsProp, Is.False);
                Assert.That(context.Targets, Is.EqualTo(new[] { child }));
            }
            finally
            {
                Object.DestroyImmediate(avatar);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Context_RejectsNullRoot()
        {
            Assert.Throws<System.ArgumentNullException>(() => new CheckContext(null));
        }
    }
}
