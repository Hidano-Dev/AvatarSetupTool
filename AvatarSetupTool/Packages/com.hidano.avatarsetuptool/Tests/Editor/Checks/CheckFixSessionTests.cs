using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using System.Text.RegularExpressions;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class CheckFixSessionTests
    {
        [Test]
        public void Run_ContinuesAfterItemException_AndReturnsEachOutcome()
        {
            var root = new GameObject("FixSessionRoot");
            try
            {
                var definitions = new List<ResolvedCheckItem>
                {
                    CreateItem<SessionFixDefinition>(false),
                    CreateItem<ThrowingFixDefinition>(false),
                    CreateItem<SessionFixDefinition>(false)
                };

                LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: expected"));
                var result = CheckFixSession.Run(root, definitions);

                Assert.That(result.SessionException, Is.Null);
                Assert.That(result.Items, Has.Count.EqualTo(3));
                Assert.That(result.Items[0].Succeeded, Is.True);
                Assert.That(result.Items[1].Exception, Is.TypeOf<InvalidOperationException>());
                Assert.That(result.Items[2].Succeeded, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Run_SceneTarget_RegistersUndoForComponentEdit()
        {
            var root = new GameObject("FixSessionSceneRoot");
            try
            {
                var renderer = root.AddComponent<SkinnedMeshRenderer>();
                renderer.updateWhenOffscreen = false;

                Undo.IncrementCurrentGroup();
                var result = CheckFixSession.Run(
                    root, new List<ResolvedCheckItem> { CreateItem<OffscreenFixDefinition>(false) });

                Assert.That(result.SessionException, Is.Null);
                Assert.That(result.Items, Has.Count.EqualTo(1));
                Assert.That(result.Items[0].Succeeded, Is.True);
                Assert.That(renderer.updateWhenOffscreen, Is.True, "Fix でコンポーネントが変更されること");

                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(renderer.updateWhenOffscreen, Is.False, "シーン対象の修正が Undo で戻せること");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Run_PrefabTarget_SavesFixIntoPrefabAsset()
        {
            const string assetPath = "Assets/CheckFixSessionTests.prefab";
            var temp = new GameObject("FixSessionPrefab");
            try
            {
                var renderer = temp.AddComponent<SkinnedMeshRenderer>();
                renderer.updateWhenOffscreen = false;
                PrefabUtility.SaveAsPrefabAsset(temp, assetPath);
                UnityEngine.Object.DestroyImmediate(temp);
                temp = null;

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                var result = CheckFixSession.Run(
                    prefab, new List<ResolvedCheckItem> { CreateItem<OffscreenFixDefinition>(false) });

                Assert.That(result.SessionException, Is.Null);
                Assert.That(result.Items, Has.Count.EqualTo(1));
                Assert.That(result.Items[0].Succeeded, Is.True);

                var reloaded = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                Assert.That(
                    reloaded.GetComponent<SkinnedMeshRenderer>().updateWhenOffscreen, Is.True,
                    "LoadPrefabContents → SaveAsPrefabAsset で修正がプレハブアセットへ保存されること");
            }
            finally
            {
                if (temp != null)
                {
                    UnityEngine.Object.DestroyImmediate(temp);
                }

                AssetDatabase.DeleteAsset(assetPath);
            }
        }

        private static ResolvedCheckItem CreateItem<T>(bool overridden) where T : AvatarCheckDefinition
        {
            var definition = ScriptableObject.CreateInstance<T>();
            definition.hideFlags = HideFlags.HideAndDontSave;
            return new ResolvedCheckItem(definition, CheckSeverity.Recommended, overridden, null);
        }

        private sealed class SessionFixDefinition : AvatarCheckDefinition
        {
            public override bool SupportsFix => true;
            public override CheckEvaluation Evaluate(CheckContext context) => CheckEvaluation.Pass();
            public override CheckFixResult ApplyFix(CheckFixContext context) => CheckFixResult.Done(1);
        }

        private sealed class ThrowingFixDefinition : AvatarCheckDefinition
        {
            public override bool SupportsFix => true;
            public override CheckEvaluation Evaluate(CheckContext context) => CheckEvaluation.Pass();
            public override CheckFixResult ApplyFix(CheckFixContext context) => throw new InvalidOperationException("expected");
        }

        /// <summary>保存戦略テスト用: SkinnedMeshRenderer.updateWhenOffscreen を true へ修正する。</summary>
        private sealed class OffscreenFixDefinition : AvatarCheckDefinition
        {
            public override bool SupportsFix => true;
            public override CheckEvaluation Evaluate(CheckContext context) => CheckEvaluation.Pass();

            public override CheckFixResult ApplyFix(CheckFixContext context)
            {
                var renderer = context.Context.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                context.RegisterComponentEdit(renderer);
                renderer.updateWhenOffscreen = true;
                return CheckFixResult.Done(1);
            }
        }
    }
}
