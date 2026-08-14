using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    public class CaptureSelectionTests
    {
        [Test]
        public void EstimateOutputBytes_UsesSelectedDirectionsPerView()
        {
            var settings = new CaptureSettings
            {
                imageSize = CaptureSettings.MinImageSize,
                exportStillImages = true,
                exportVideo = false,
                fullDirectionMask = 1,
                faceDirectionMask = 0,
            };

            var oneDirection = ModelCaptureService.EstimateOutputBytes(settings);
            settings.fullDirectionMask = CaptureSettings.AllDirectionsMask;
            var allDirections = ModelCaptureService.EstimateOutputBytes(settings);

            Assert.That(allDirections, Is.EqualTo(oneDirection * 8));
        }

        [Test]
        public void EstimateCaptureSeconds_UsesSelectedDirectionsPerView()
        {
            var settings = new CaptureSettings
            {
                imageSize = CaptureSettings.MinImageSize,
                exportStillImages = true,
                exportVideo = false,
                fullDirectionMask = 1,
                faceDirectionMask = 0,
            };

            var oneDirection = ModelCaptureService.EstimateCaptureSeconds(settings);
            settings.fullDirectionMask = CaptureSettings.AllDirectionsMask;
            var allDirections = ModelCaptureService.EstimateCaptureSeconds(settings);

            Assert.That(allDirections, Is.EqualTo(oneDirection * 8).Within(0.000001));
        }

        [Test]
        public void Capture_PartialSelection_WritesOnlySelectedPngs_AndProgressUsesSelectedStepCount()
        {
            // 全身 = 000・090 の 2 方向 / 顔 = 000 の 1 方向 → PNG は計 3 枚、進捗も 3 ステップ
            RunCapture(
                new CaptureSettings
                {
                    exportStillImages = true,
                    exportVideo = false,
                    fullDirectionMask = (1 << 0) | (1 << 2),
                    faceDirectionMask = 1 << 0,
                    imageSize = CaptureSettings.MinImageSize,
                },
                out var pngNames, out _, out var progressRatios);

            Assert.That(pngNames, Has.Length.EqualTo(3), "選択した (ビュー, 方向) の数だけ PNG が出力されること");
            Assert.That(pngNames.Count(n => n.Contains("_full_000_")), Is.EqualTo(1));
            Assert.That(pngNames.Count(n => n.Contains("_full_090_")), Is.EqualTo(1));
            Assert.That(pngNames.Count(n => n.Contains("_BS_000_")), Is.EqualTo(1));
            Assert.That(pngNames.Any(n => n.Contains("_full_045_")), Is.False, "未選択方向の PNG が出力されないこと");
            Assert.That(pngNames.Any(n => n.Contains("_BS_090_")), Is.False, "未選択 (ビュー, 方向) の PNG が出力されないこと");

            Assert.That(progressRatios, Is.Not.Empty, "進捗コールバックが呼ばれること");
            foreach (var ratio in progressRatios)
            {
                Assert.That(ratio, Is.InRange(0f, 1f));
                // 総ステップ数が選択数 (3) ベースなら、進捗率は必ず 1/3 の倍数になる
                var scaled = ratio * 3f;
                Assert.That(scaled, Is.EqualTo(Mathf.Round(scaled)).Within(0.0001f),
                    "進捗率の分母が全方向数ではなく選択ステップ数 (3) であること");
            }
        }

        [Test]
        public void Capture_Gif_WritesGifOnlyForSelectedViews()
        {
            // 全身 000 のみ選択 → 全身の GIF だけが出力され、顔 (BS) の GIF・PNG は出力されない
            RunCapture(
                new CaptureSettings
                {
                    exportVideo = true,
                    videoFormat = CaptureVideoFormat.Gif,
                    fullDirectionMask = 1 << 0,
                    faceDirectionMask = 0,
                    imageSize = CaptureSettings.MinImageSize,
                    videoSize = CaptureSettings.MinImageSize,
                },
                out var pngNames, out var gifNames, out _);

            Assert.That(pngNames, Has.Length.EqualTo(1), "選択した方向の PNG だけが出力されること");
            Assert.That(pngNames[0], Does.Contain("_full_"));
            Assert.That(gifNames, Has.Length.EqualTo(1), "選択のあるビューの GIF だけが出力されること");
            Assert.That(gifNames[0], Does.Contain("_full_"));
            Assert.That(gifNames.Concat(pngNames).Any(n => n.Contains("_BS_")), Is.False,
                "未選択ビュー (顔) のファイルが出力されないこと");
        }

        [Test]
        public void Capture_GifOnly_WritesGifWithoutPng()
        {
            RunCapture(
                new CaptureSettings
                {
                    exportStillImages = false,
                    exportVideo = true,
                    videoFormat = CaptureVideoFormat.Gif,
                    fullDirectionMask = 1 << 0,
                    faceDirectionMask = 0,
                    imageSize = CaptureSettings.MinImageSize,
                    videoSize = CaptureSettings.MinImageSize,
                },
                out var pngNames, out var gifNames, out _);

            Assert.That(pngNames, Is.Empty, "「GIF のみ」では PNG を出力しないこと");
            Assert.That(gifNames, Has.Length.EqualTo(1), "GIF は出力されること");
        }

        [Test]
        public void Capture_SeparateSizes_WritesStillAndVideoAtTheirOwnResolution()
        {
            // 静止画 512px / 動画 256px。それぞれの設定どおりの高さで出力される
            const int stillSize = 512;
            var videoSize = CaptureSettings.MinImageSize;
            int pngHeight = 0;
            int gifHeight = 0;

            RunCapture(
                new CaptureSettings
                {
                    exportVideo = true,
                    videoFormat = CaptureVideoFormat.Gif,
                    fullDirectionMask = 1 << 0,
                    faceDirectionMask = 0,
                    imageSize = stillSize,
                    videoSize = videoSize,
                },
                out _, out _, out _,
                outputDir =>
                {
                    pngHeight = ReadPngHeight(Directory.GetFiles(outputDir, "*.png").Single());
                    gifHeight = ReadGifHeight(Directory.GetFiles(outputDir, "*.gif").Single());
                });

            Assert.That(pngHeight, Is.EqualTo(stillSize), "PNG は静止画の解像度で出力されること");
            Assert.That(gifHeight, Is.EqualTo(videoSize), "GIF は動画の解像度で出力されること");
        }

        /// <summary>PNG の IHDR から高さを読む。</summary>
        private static int ReadPngHeight(string path)
        {
            var bytes = File.ReadAllBytes(path);
            // シグネチャ 8 + チャンク長 4 + タイプ 4 + 幅 4 の直後が高さ (ビッグエンディアン)
            return (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
        }

        /// <summary>GIF の論理画面記述子から高さを読む。</summary>
        private static int ReadGifHeight(string path)
        {
            var bytes = File.ReadAllBytes(path);
            // シグネチャ 6 バイト + 幅 2 バイトの直後が高さ (リトルエンディアン)
            return bytes[8] | (bytes[9] << 8);
        }

        /// <summary>
        /// 小型テストモデルで実キャプチャを実行し、出力ファイル名と進捗率を収集する。
        /// inspectOutput には出力フォルダを削除する前に検査する処理を渡せる。
        /// </summary>
        private static void RunCapture(
            CaptureSettings settings, out string[] pngNames, out string[] gifNames,
            out List<float> progressRatios, Action<string> inspectOutput = null)
        {
            var outputRoot = Path.Combine(
                Path.GetTempPath(), "AvatarSetupToolTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outputRoot);
            settings.outputRoot = outputRoot;
            GameObject source = null;
            Avatar avatar = null;
            try
            {
                source = BuildSmallTestModel(out avatar);

                // 汎用アバターは Neck ボーンを持たないため、顔アップ構図のフォールバック警告が出る
                LogAssert.Expect(LogType.Warning, new Regex("Neck ボーンが取得できない"));

                var ratios = new List<float>();
                var result = ModelCaptureService.Capture(source, settings, (text, ratio) =>
                {
                    ratios.Add(ratio);
                    return false;
                });

                Assert.That(result.Error, Is.Null, "成功時はエラーメッセージを持たないこと");
                Assert.That(result.Success, Is.True, "成功結果 (CaptureResult.Success) が返ること");

                pngNames = Directory.GetFiles(result.OutputDirectory, "*.png")
                    .Select(Path.GetFileName).OrderBy(n => n).ToArray();
                gifNames = Directory.GetFiles(result.OutputDirectory, "*.gif")
                    .Select(Path.GetFileName).OrderBy(n => n).ToArray();
                progressRatios = ratios;
                inspectOutput?.Invoke(result.OutputDirectory);
            }
            finally
            {
                if (source != null)
                {
                    Object.DestroyImmediate(source);
                }

                if (avatar != null)
                {
                    Object.DestroyImmediate(avatar);
                }

                if (Directory.Exists(outputRoot))
                {
                    Directory.Delete(outputRoot, recursive: true);
                }
            }
        }

        /// <summary>
        /// 小型テストモデルを組む。Capture は「Avatar 付き Animator」を撮影対象として検出するため、
        /// 骨格を持たない箱モデルに実行時生成の汎用アバターを付けて条件を満たす。
        /// </summary>
        private static GameObject BuildSmallTestModel(out Avatar avatar)
        {
            var root = new GameObject("CaptureSelectionModel");
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.4f, 1f, 0.4f);
            body.transform.localPosition = new Vector3(0f, 0.5f, 0f);

            var animator = root.AddComponent<Animator>();
            avatar = AvatarBuilder.BuildGenericAvatar(root, string.Empty);
            avatar.name = "CaptureSelectionAvatar";
            animator.avatar = avatar;
            return root;
        }
    }
}
