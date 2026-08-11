using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    internal sealed class CheckFixItemResult
    {
        internal CheckFixItemResult(ResolvedCheckItem item, CheckFixResult result, Exception exception)
        {
            Item = item ?? throw new ArgumentNullException(nameof(item));
            Result = result;
            Exception = exception;
        }

        public ResolvedCheckItem Item { get; }
        public CheckFixResult Result { get; }
        public Exception Exception { get; }
        public bool Succeeded => Exception == null;
    }

    internal sealed class CheckFixSessionResult
    {
        internal CheckFixSessionResult(IReadOnlyList<CheckFixItemResult> items, Exception exception)
        {
            Items = items ?? throw new ArgumentNullException(nameof(items));
            SessionException = exception;
        }

        public IReadOnlyList<CheckFixItemResult> Items { get; }
        public Exception SessionException { get; }
    }

    /// <summary>対象アセットの保存方式を隠蔽して Fix を実行するセッションです。</summary>
    internal sealed class CheckFixSession
    {
        private readonly GameObject target;
        private readonly IReadOnlyList<ResolvedCheckItem> items;

        internal CheckFixSession(GameObject target, IReadOnlyList<ResolvedCheckItem> items)
        {
            this.target = target ?? throw new ArgumentNullException(nameof(target));
            this.items = items ?? throw new ArgumentNullException(nameof(items));
        }

        internal CheckFixSessionResult Run()
        {
            var results = new List<CheckFixItemResult>(items.Count);
            Exception sessionException = null;

            try
            {
                if (!EditorUtility.IsPersistent(target))
                {
                    RunItems(target, null, true, results);
                }
                else
                {
                    var path = AssetDatabase.GetAssetPath(target);
                    if (PrefabUtility.GetPrefabAssetType(target) == PrefabAssetType.Model)
                    {
                        using (var temporary = TemporaryAvatarInstance.Create(target))
                            RunItems(temporary.Root, path, false, results);
                    }
                    else
                    {
                        RunPrefab(path, results);
                    }
                }
            }
            catch (Exception exception)
            {
                sessionException = exception;
                Debug.LogException(exception);
            }

            return new CheckFixSessionResult(results, sessionException);
        }

        internal static CheckFixSessionResult Run(
            GameObject target,
            IReadOnlyList<ResolvedCheckItem> items)
        {
            return new CheckFixSession(target, items).Run();
        }

        private void RunPrefab(string path, List<CheckFixItemResult> results)
        {
            if (string.IsNullOrEmpty(path))
                throw new InvalidOperationException("Prefab asset path is empty.");

            var contentsRoot = PrefabUtility.LoadPrefabContents(path);
            if (contentsRoot == null)
                throw new InvalidOperationException("Prefab contents could not be loaded: " + path);

            try
            {
                RunItems(contentsRoot, path, true, results);
                if (PrefabUtility.SaveAsPrefabAsset(contentsRoot, path) == null)
                    throw new InvalidOperationException("Prefab could not be saved: " + path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contentsRoot);
            }
        }

        private void RunItems(
            GameObject root,
            string sourceAssetPath,
            bool canPersistComponentEdits,
            List<CheckFixItemResult> results)
        {
            var context = new CheckFixContext(
                new CheckContext(root, sourceAssetPath),
                canPersistComponentEdits,
                targetObject => RegisterComponentEdit(targetObject, canPersistComponentEdits));

            foreach (var item in items)
            {
                if (item == null || item.Definition == null)
                {
                    var invalidItem = item ?? throw new InvalidOperationException("Fix item is null.");
                    results.Add(new CheckFixItemResult(
                        invalidItem, null, new InvalidOperationException("Fix definition is null.")));
                    continue;
                }

                try
                {
                    var result = item.Definition.ApplyFix(context);
                    if (result == null)
                        throw new InvalidOperationException("ApplyFix returned null.");
                    results.Add(new CheckFixItemResult(item, result, null));
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    results.Add(new CheckFixItemResult(item, null, exception));
                }
            }
        }

        private static void RegisterComponentEdit(UnityEngine.Object targetObject, bool canPersist)
        {
            if (!canPersist)
                return;

            Undo.RecordObject(targetObject, "Fix Avatar Checks");
            EditorUtility.SetDirty(targetObject);
        }
    }
}
