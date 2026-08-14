using System;
using NUnit.Framework;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    /// <summary>
    /// メモリ見積もり (環境値を引数化した EstimateRequiredBytes の実体) の検証。
    /// 新エンコード経路の実バッファ構成に基づく見積もりが現行 (旧経路) の見積もり式を
    /// 超えないこと、8K がメモリ予算比較で誤拒否されないこと、GIF 蓄積分が現行式の
    /// まま維持されることを代表設定で確認する。
    /// </summary>
    public class MemoryEstimateTests
    {
        // 代表環境: maxTextureSize 16384 / VRAM 8GB (tileSideLimit は安全上限 4096 になる)
        private const int MaxTextureSize = 16384;
        private const int GraphicsMemoryMb = 8192;

        /// <summary>
        /// 見積もり対象の設定。videoFormat が None なら動画は無効
        /// (フィールドとしての形式は既定のまま残す)。
        /// </summary>
        private static CaptureSettings Settings(
            CaptureViewMode viewMode, CaptureVideoFormat videoFormat, int imageSize, int videoSize,
            bool exportStillImages = true)
        {
            var settings = new CaptureSettings
            {
                exportStillImages = exportStillImages,
                exportVideo = videoFormat != CaptureVideoFormat.None,
                imageSize = imageSize,
                videoSize = videoSize,
                fullDirectionMask = viewMode == CaptureViewMode.FaceOnly ? 0 : CaptureSettings.AllDirectionsMask,
                faceDirectionMask = viewMode == CaptureViewMode.FullOnly ? 0 : CaptureSettings.AllDirectionsMask,
            };
            if (videoFormat != CaptureVideoFormat.None)
            {
                settings.videoFormat = videoFormat;
            }

            return settings;
        }

        /// <summary>
        /// 動画解像度が PNG の 1/2 固定だった頃と同じ条件での見積もり
        /// (<see cref="LegacyEstimate"/> との比較用)。
        /// </summary>
        private static long HalfSizeVideoEstimate(
            int imageSize, CaptureVideoFormat videoFormat, CaptureViewMode viewMode)
        {
            return ModelCaptureService.EstimateRequiredBytes(
                Settings(viewMode, videoFormat, imageSize, imageSize / 2), MaxTextureSize, GraphicsMemoryMb);
        }

        /// <summary>動画フレーム 1 枚の描画バッファ (SSAA 込みの読み戻し) のバイト数。</summary>
        private static long VideoReadbackBytes(int videoSize)
        {
            var supersample = ModelCaptureService.SuperSampleFactor;
            return (long)videoSize * videoSize * supersample * supersample * 4;
        }

        /// <summary>
        /// 旧経路 (Texture2D + EncodeToPNG) 時代の見積もり式。置換前の実装を比較基準として保持する:
        /// RT + 読み戻し Texture2D + GetPixels32 + PNG エンコードバッファ (4 bytes/px × 4)
        /// + タイル 1 枚分の読み戻し (辺長 = min(imageSize × SSAA, maxTextureSize))。
        /// </summary>
        private static long LegacyEstimate(int imageSize, CaptureVideoFormat videoFormat, CaptureViewMode viewMode)
        {
            var viewCount = viewMode == CaptureViewMode.Both ? 2 : 1;
            var renderPixels = (long)imageSize * imageSize;
            var stillFactor = imageSize <= 2048 ? 4 : 2;
            var tileSide = Math.Min((long)imageSize * stillFactor, MaxTextureSize);
            var bytes = renderPixels * 4 * 4 + tileSide * tileSide * 4 * 2;
            var animPixels = renderPixels
                / (ModelCaptureService.SuperSampleFactor * ModelCaptureService.SuperSampleFactor);
            if (videoFormat == CaptureVideoFormat.Gif)
            {
                // 8 方向 + 量子化 2 フレーム分 (現行実装の Directions.Length + 2 と同値)
                bytes += animPixels * 4 * (8 + 2) * viewCount;
            }
            else if (videoFormat != CaptureVideoFormat.None)
            {
                bytes += animPixels * 4 * viewCount;
            }

            return bytes;
        }

        [TestCase(8192, CaptureVideoFormat.Gif, CaptureViewMode.Both)]
        [TestCase(8192, CaptureVideoFormat.None, CaptureViewMode.Both)]
        [TestCase(8192, CaptureVideoFormat.ProRes422, CaptureViewMode.Both)]
        [TestCase(4096, CaptureVideoFormat.Mp4, CaptureViewMode.Both)]
        [TestCase(2048, CaptureVideoFormat.Gif, CaptureViewMode.FullOnly)]
        [TestCase(1024, CaptureVideoFormat.None, CaptureViewMode.FullOnly)]
        public void NewEstimate_RepresentativeSettings_NotLargerThanLegacy(
            int imageSize, CaptureVideoFormat videoFormat, CaptureViewMode viewMode)
        {
            var estimate = HalfSizeVideoEstimate(imageSize, videoFormat, viewMode);

            Assert.That(estimate, Is.LessThanOrEqualTo(LegacyEstimate(imageSize, videoFormat, viewMode)));
        }

        [Test]
        public void Estimate_8K_BothGif_NotRejectedBy8GbRamBudget()
        {
            // 実装メモリ 8GB → 予算はその半分 (MemoryBudgetBytes と同じ算定)。
            // 旧式では 8K/Both/GIF が予算超過で誤拒否されていた環境で、新式は予算内に収まる
            var budget = 8192L * 1024 * 1024 / 2;
            var estimate = HalfSizeVideoEstimate(8192, CaptureVideoFormat.Gif, CaptureViewMode.Both);

            Assert.That(estimate, Is.LessThanOrEqualTo(budget), "新見積もりが 8K を誤拒否しないこと");
            Assert.That(LegacyEstimate(8192, CaptureVideoFormat.Gif, CaptureViewMode.Both),
                Is.GreaterThan(budget), "旧式では拒否されていた設定であること (テスト前提の確認)");
        }

        [Test]
        public void Estimate_Still_MatchesNewBufferComposition()
        {
            // 8K の静止画ピーク = RGB24 合成バッファ (3 bytes/px) + PNG 出力 + iTXt コピー
            // (1 byte/px × 2) + タイル読み戻し (4096px 級タイル × 4 bytes/px × 2)。
            // タイルサイズはレイアウト計算 (blockSide 2048 × 適用倍率 2 = 4096) と一致する
            var renderPixels = 8192L * 8192L;
            var expected = renderPixels * (3 + 1 * 2) + 4096L * 4096L * 4 * 2;

            Assert.That(
                HalfSizeVideoEstimate(8192, CaptureVideoFormat.None, CaptureViewMode.FullOnly),
                Is.EqualTo(expected));
        }

        [Test]
        public void Estimate_GifAccumulation_KeepsLegacyFormula()
        {
            // GIF 蓄積分 (静止画のみとの差分) は現行式のまま維持される。
            // 動画フレームを静止画と別に描画するようになったぶん、読み戻し 1 枚分だけ増える
            long GifPart(Func<int, CaptureVideoFormat, CaptureViewMode, long> estimate)
            {
                return estimate(8192, CaptureVideoFormat.Gif, CaptureViewMode.Both)
                    - estimate(8192, CaptureVideoFormat.None, CaptureViewMode.Both);
            }

            var newGifPart = GifPart(HalfSizeVideoEstimate) - VideoReadbackBytes(4096);

            Assert.That(newGifPart, Is.EqualTo(GifPart(LegacyEstimate)));
        }

        [Test]
        public void Estimate_SmallMaxTextureSize_ShrinksTileTerm()
        {
            // タイル読み戻し項が環境値由来のレイアウト (辺長上限) に追随することを確認する。
            // maxTextureSize 2048 では 4096px 級タイルが確保できないため見積もりが小さくなる
            var settings = Settings(CaptureViewMode.FullOnly, CaptureVideoFormat.None, 8192, 4096);
            var constrained = ModelCaptureService.EstimateRequiredBytes(
                settings, maxTextureSize: 2048, graphicsMemoryMb: GraphicsMemoryMb);
            var normal = ModelCaptureService.EstimateRequiredBytes(
                settings, MaxTextureSize, GraphicsMemoryMb);

            var renderPixels = 8192L * 8192L;
            Assert.That(constrained, Is.EqualTo(renderPixels * (3 + 1 * 2) + 2048L * 2048L * 4 * 2));
            Assert.That(constrained, Is.LessThan(normal));
        }

        [Test]
        public void Estimate_VideoOnly_ExcludesStillBuffers()
        {
            // 静止画を無効にすると PNG を作らないため、静止画のバッファ
            // (合成 + エンコード + タイル) を含まない
            var videoPixels = 1024L * 1024L;
            var expected = VideoReadbackBytes(1024) + videoPixels * 4;

            Assert.That(
                ModelCaptureService.EstimateRequiredBytes(
                    Settings(CaptureViewMode.FullOnly, CaptureVideoFormat.Mp4, 8192, 1024,
                        exportStillImages: false),
                    MaxTextureSize, GraphicsMemoryMb),
                Is.EqualTo(expected), "静止画の解像度は動画だけの見積もりに影響しないこと");
        }

        [Test]
        public void Estimate_VideoSize_ChangesOnlyVideoTerm()
        {
            // 静止画と動画の解像度は独立。動画側を 2 倍にすると動画分だけが 4 倍になる
            long Estimate(int videoSize) => ModelCaptureService.EstimateRequiredBytes(
                Settings(CaptureViewMode.FullOnly, CaptureVideoFormat.Mp4, 2048, videoSize),
                MaxTextureSize, GraphicsMemoryMb);

            var stillOnly = ModelCaptureService.EstimateRequiredBytes(
                Settings(CaptureViewMode.FullOnly, CaptureVideoFormat.None, 2048, 512),
                MaxTextureSize, GraphicsMemoryMb);

            Assert.That(Estimate(1024) - stillOnly, Is.EqualTo((Estimate(512) - stillOnly) * 4));
        }
    }
}
