using System.Collections.Generic;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    /// <summary>
    /// キャプチャテスト用の小型モデル。
    /// - <see cref="BuildHumanoid"/>: Humanoid の必須ボーンだけを持つ骨格 + 箱メッシュ。Head ボーンがあるため顔アップを撮れる
    /// - <see cref="BuildProp"/>: Animator を持たない箱だけのプロップ。ルート全体が 1 体として撮影され、顔アップは省略される
    /// </summary>
    internal static class CaptureTestModels
    {
        /// <summary>(Humanoid ボーン名, 親のボーン名, ワールド位置)。T ポーズ相当の配置。</summary>
        private static readonly (string Bone, string Parent, Vector3 Position)[] HumanoidSkeleton =
        {
            ("Hips", null, new Vector3(0f, 1.0f, 0f)),
            ("Spine", "Hips", new Vector3(0f, 1.15f, 0f)),
            ("Head", "Spine", new Vector3(0f, 1.55f, 0f)),
            ("LeftUpperArm", "Spine", new Vector3(-0.2f, 1.45f, 0f)),
            ("LeftLowerArm", "LeftUpperArm", new Vector3(-0.45f, 1.45f, 0f)),
            ("LeftHand", "LeftLowerArm", new Vector3(-0.7f, 1.45f, 0f)),
            ("RightUpperArm", "Spine", new Vector3(0.2f, 1.45f, 0f)),
            ("RightLowerArm", "RightUpperArm", new Vector3(0.45f, 1.45f, 0f)),
            ("RightHand", "RightLowerArm", new Vector3(0.7f, 1.45f, 0f)),
            ("LeftUpperLeg", "Hips", new Vector3(-0.1f, 0.95f, 0f)),
            ("LeftLowerLeg", "LeftUpperLeg", new Vector3(-0.1f, 0.5f, 0f)),
            ("LeftFoot", "LeftLowerLeg", new Vector3(-0.1f, 0.08f, 0f)),
            ("RightUpperLeg", "Hips", new Vector3(0.1f, 0.95f, 0f)),
            ("RightLowerLeg", "RightUpperLeg", new Vector3(0.1f, 0.5f, 0f)),
            ("RightFoot", "RightLowerLeg", new Vector3(0.1f, 0.08f, 0f)),
        };

        /// <summary>Humanoid アバター付きの小型モデルを組む。avatar は呼び出し側で破棄すること。</summary>
        public static GameObject BuildHumanoid(string name, out Avatar avatar)
        {
            var root = new GameObject(name);
            var bones = new Dictionary<string, Transform>();
            foreach (var (bone, parent, position) in HumanoidSkeleton)
            {
                var transform = new GameObject(bone).transform;
                transform.SetParent(parent == null ? root.transform : bones[parent], false);
                transform.position = position;
                bones[bone] = transform;
            }

            AddBox(root.transform, new Vector3(0.4f, 1.8f, 0.3f), new Vector3(0f, 0.9f, 0f));

            var human = new List<HumanBone>();
            foreach (var (bone, _, _) in HumanoidSkeleton)
            {
                human.Add(new HumanBone
                {
                    boneName = bone,
                    humanName = ToHumanName(bone),
                    limit = new HumanLimit { useDefaultValues = true },
                });
            }

            var skeleton = new List<SkeletonBone>();
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                skeleton.Add(new SkeletonBone
                {
                    name = transform.name,
                    position = transform.localPosition,
                    rotation = transform.localRotation,
                    scale = transform.localScale,
                });
            }

            var description = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = skeleton.ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };

            avatar = AvatarBuilder.BuildHumanAvatar(root, description);
            avatar.name = name + "Avatar";
            var animator = root.AddComponent<Animator>();
            animator.avatar = avatar;
            return root;
        }

        /// <summary>Animator を持たない箱だけのプロップを組む。</summary>
        public static GameObject BuildProp(string name)
        {
            var root = new GameObject(name);
            AddBox(root.transform, new Vector3(0.6f, 0.4f, 0.6f), new Vector3(0f, 0.2f, 0f));
            return root;
        }

        private static void AddBox(Transform parent, Vector3 scale, Vector3 position)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(parent, false);
            body.transform.localScale = scale;
            body.transform.localPosition = position;
        }

        /// <summary>ボーン名を HumanTrait.BoneName の表記 (空白の有無の違いを吸収) へ合わせる。</summary>
        private static string ToHumanName(string bone)
        {
            foreach (var humanName in HumanTrait.BoneName)
            {
                if (humanName.Replace(" ", string.Empty) == bone)
                {
                    return humanName;
                }
            }

            throw new System.ArgumentException("Humanoid ボーン名ではありません: " + bone);
        }
    }
}
