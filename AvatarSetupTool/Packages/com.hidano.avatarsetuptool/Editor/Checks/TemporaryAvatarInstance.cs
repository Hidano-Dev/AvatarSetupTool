using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>アセット指定時の検査用一時インスタンスとプレビューシーンを管理します。</summary>
    internal sealed class TemporaryAvatarInstance : IDisposable
    {
        private Scene previewScene;
        private bool disposed;

        private TemporaryAvatarInstance(Scene previewScene, GameObject root)
        {
            this.previewScene = previewScene;
            Root = root;
        }

        public GameObject Root { get; }

        /// <summary>プレビューシーンを作成し、アセットをそのシーンへインスタンス化します。</summary>
        public static TemporaryAvatarInstance Create(GameObject asset)
        {
            if (asset == null)
                throw new ArgumentNullException(nameof(asset));

            var scene = EditorSceneManager.NewPreviewScene();
            GameObject root = null;
            try
            {
                root = PrefabUtility.InstantiatePrefab(asset, scene) as GameObject;
                if (root == null)
                    throw new InvalidOperationException("アセットをプレビューシーンへインスタンス化できませんでした。");

                return new TemporaryAvatarInstance(scene, root);
            }
            catch
            {
                if (root != null)
                    UnityEngine.Object.DestroyImmediate(root);

                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.ClosePreviewScene(scene);

                throw;
            }
        }

        /// <summary>インスタンスを破棄し、プレビューシーンを閉じます。複数回呼び出しても安全です。</summary>
        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            if (Root != null)
                UnityEngine.Object.DestroyImmediate(Root);

            if (previewScene.IsValid() && previewScene.isLoaded)
                EditorSceneManager.ClosePreviewScene(previewScene);

            previewScene = default(Scene);
        }
    }
}
