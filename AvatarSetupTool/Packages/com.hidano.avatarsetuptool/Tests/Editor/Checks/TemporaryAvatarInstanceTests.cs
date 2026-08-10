using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class TemporaryAvatarInstanceTests
    {
        [Test]
        public void Create_InstantiatesAssetInPreviewScene_AndDisposeCleansItUp()
        {
            var asset = new GameObject("TemporaryAvatarAsset");
            var assetPath = "Assets/TemporaryAvatarInstanceTests.prefab";
            PrefabUtility.SaveAsPrefabAsset(asset, assetPath);
            Object.DestroyImmediate(asset);
            var originalScene = SceneManager.GetActiveScene();

            try
            {
                var instance = TemporaryAvatarInstance.Create(AssetDatabase.LoadAssetAtPath<GameObject>(assetPath));

                Assert.That(instance.Root, Is.Not.Null);
                Assert.That(instance.Root, Is.Not.SameAs(asset));
                Assert.That(instance.Root.scene.IsValid(), Is.True);
                Assert.That(EditorSceneManager.IsPreviewScene(instance.Root.scene), Is.True);
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(originalScene));

                var previewScene = instance.Root.scene;
                instance.Dispose();
                instance.Dispose();

                Assert.That(instance.Root == null, Is.True);
                Assert.That(previewScene.IsValid() && previewScene.isLoaded, Is.False);
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(originalScene));
                Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(assetPath), Is.Not.Null);
            }
            finally
            {
                AssetDatabase.DeleteAsset(assetPath);
                AssetDatabase.Refresh();
            }
        }

        [Test]
        public void Create_NullAsset_ThrowsArgumentNullException()
        {
            Assert.Throws<System.ArgumentNullException>(() => TemporaryAvatarInstance.Create(null));
        }

        [Test]
        public void Dispose_CleansUpWhenEvaluationThrows()
        {
            var asset = new GameObject("TemporaryAvatarAsset");
            var assetPath = "Assets/TemporaryAvatarInstanceTests.prefab";
            PrefabUtility.SaveAsPrefabAsset(asset, assetPath);
            Object.DestroyImmediate(asset);
            var sceneCount = SceneManager.sceneCount;

            try
            {
                using (var instance = TemporaryAvatarInstance.Create(AssetDatabase.LoadAssetAtPath<GameObject>(assetPath)))
                {
                    Assert.Throws<System.InvalidOperationException>(() => throw new System.InvalidOperationException("test"));
                }

                Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCount));
            }
            finally
            {
                AssetDatabase.DeleteAsset(assetPath);
                AssetDatabase.Refresh();
            }
        }
    }
}
