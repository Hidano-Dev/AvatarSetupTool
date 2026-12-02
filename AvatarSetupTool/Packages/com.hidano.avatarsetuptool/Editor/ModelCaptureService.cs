using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>キャプチャ実行の結果。</summary>
    public sealed class CaptureResult
    {
        public bool Success;
        public bool Canceled;
        public string Error;
        public string OutputDirectory;

        public static CaptureResult Fail(string error) => new CaptureResult { Error = error };

        public static CaptureResult Cancel() => new CaptureResult { Canceled = true, Error = "キャンセルされました。" };
    }

    /// <summary>
    /// リトライ後も黒フレームだった描画失敗。原因究明用の診断情報 (構図/方向・出力解像度・
    /// SSAA 倍率・タイル位置と総数・レンダサイズ・環境値) をメッセージに含める。
    /// <see cref="ModelCaptureService.Capture"/> が捕捉して <see cref="CaptureResult.Fail"/> へ
    /// 変換するため、呼び出し元へは公開契約 (Result) の失敗として届く。
    /// 送出は PNG 保存前のため、黒い PNG がディスクに書かれることはない。
    /// </summary>
    internal sealed class CaptureRenderFailedException : Exception
    {
        public CaptureRenderFailedException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// モデルを 8 方向 × 撮影範囲 (全身 / 顔アップ / 両方) の PNG としてキャプチャし、
    /// 設定に応じてターンテーブル動画 (MP4 / GIF / ProRes 422) も生成するロジック層。
    /// 出力形式によっては動画だけを生成し、静止画と動画の解像度は独立に指定できる。
    /// UI (EditorWindow・ダイアログ・プログレスバー) には依存せず、
    /// <see cref="Capture"/> を直接呼べば CLI (-executeMethod 等) からも実行できる。
    ///
    /// - 撮影対象: Project の FBX / Prefab、または Hierarchy 上の GameObject (編集中の状態を複製して撮影)
    /// - 対象内の Avatar 付き Animator をすべて撮影。1 つも無ければルート全体を 1 体として撮影する (プロップ等)
    /// - 首 (Neck / Head) ボーンが取れないターゲットは顔アップを省略し、全身だけを撮影する
    /// - カメラは並行投影。背景はグレー一色に、1m 間隔の主線 + 10cm 間隔の細線のグリッドを描画
    /// - 全身は高さ基準の固定構図で、横に広いモデルは画像のアスペクト比を横に広げて収める
    /// - 実行前に GPU テクスチャ上限とメモリ使用量を見積もり、超過する場合は撮影せずエラーを返す
    /// </summary>
    public static class ModelCaptureService
    {
        private const int VideoFrameRate = 30;
        private const int GifFrameDelayCentiseconds = 200;

        /// <summary>
        /// ターンテーブル動画の開始ヨー角の正面からのオフセット (度)。正面の 90 度手前 (側面) から始める。
        /// </summary>
        private const float TurntableStartOffsetDegrees = -90f;

        /// <summary>
        /// ターンテーブル動画で回す総角度 (度)。側面 → 正面 (90 度) → 1 周 (360 度) → 反対側の側面 (90 度)。
        /// 一番見たい正面付近が動画の先頭・末尾に来ないよう、正面を挟む位置から始めて終わる。
        /// </summary>
        private const float TurntableSweepDegrees = 540f;

        /// <summary>
        /// ターンテーブル動画のフレーム数。回転速度 (1 周あたりの秒数) を保ったまま
        /// <see cref="TurntableSweepDegrees"/> を回し、終端の側面も含めるため 1 フレーム足す。
        /// </summary>
        internal static int TurntableFrameCount(float secondsPerRotation)
        {
            return TurntableSweepFrames(secondsPerRotation) + 1;
        }

        private static int TurntableSweepFrames(float secondsPerRotation)
        {
            return Mathf.Max(1, Mathf.RoundToInt(
                VideoFrameRate * secondsPerRotation * TurntableSweepDegrees / 360f));
        }

        /// <summary>
        /// H.264 の実装上の解像度上限。規格上は Level 6 で 8192x4320 まで定義されているが、
        /// Unity の MediaEncoder が使う Windows の Media Foundation エンコーダは
        /// Level 5.2 相当 (4096x2304、約 940 万ピクセル) までしか受け付けない。
        /// </summary>
        internal const int H264MaxDimension = 4096;
        internal const long H264MaxPixels = 4096L * 2304L;
        private const float FullBodyMargin = 1.05f;
        private const float MaxFullBodyAspect = 8f; // 幅の暴走防止
        private const float FacePaddingRatio = 0.1f;
        private const float FaceFallbackHeightRatio = 0.15f;
        internal const int SuperSampleFactor = 2; // 動画フレームの描画倍率 (ボックス平均で縮小 = SSAA)

        private static readonly Color32 BackgroundColor = new Color32(184, 184, 184, 255);
        private static readonly Color32 SubLineColor = new Color32(144, 144, 144, 255);
        private static readonly Color32 MainLineColor = new Color32(96, 96, 96, 255);
        private const float SubLineSpacing = 0.1f; // 10cm 間隔の細線。10 本ごと (1m) に主線
        private const int SubLinesPerMainLine = 10;

        // 10cm 線は破線にして 1m の実線の主線と区別する。周期をグリッド間隔の約数にすることで
        // 破線の点が必ず 1cm の倍数の位置 (= 線どうしの交点を含む) に来るようにする
        private const float SubLineDashPeriod = 0.01f;
        private const float SubLineDashLength = 0.005f;

        /// <summary>
        /// カメラは -Z 側に固定し、モデル側を Y 回転させて 8 方向を撮る。
        /// yaw=180 でモデルの正面がカメラを向く。
        /// 名前は正面を 0 とした度数表記 (正面から左向きへ 45 度刻み)。
        /// 3 桁ゼロ埋めなので、ファイル名順に並べたとき回転順になる (GIF のフレーム順も同じ)。
        /// </summary>
        private static readonly (string Name, float Yaw)[] Directions =
        {
            ("000", 180f),
            ("045", -135f),
            ("090", -90f),
            ("135", -45f),
            ("180", 0f),
            ("225", 45f),
            ("270", 90f),
            ("315", 135f),
        };

        /// <summary>
        /// ターゲット 1 体分の固定構図。8 方向の静止画とターンテーブル動画のすべてで共用する。
        /// 静止画と動画は出力解像度を独立に指定できるが、画角 (OrthoSize・Center) は共通のため
        /// 同じ構図のまま解像度だけが変わる。
        /// </summary>
        internal readonly struct ViewSpec
        {
            public ViewSpec(
                Vector3 center, float orthoSize, float depthExtent,
                int stillWidth, int stillHeight, int videoWidth, int videoHeight)
            {
                Center = center;
                OrthoSize = orthoSize;
                DepthExtent = depthExtent;
                StillWidth = stillWidth;
                StillHeight = stillHeight;
                VideoWidth = videoWidth;
                VideoHeight = videoHeight;
            }

            public Vector3 Center { get; }
            public float OrthoSize { get; }
            public float DepthExtent { get; }

            /// <summary>静止画 (PNG) の出力解像度。</summary>
            public int StillWidth { get; }
            public int StillHeight { get; }

            /// <summary>動画 (MP4 / GIF / ProRes) の出力解像度。</summary>
            public int VideoWidth { get; }
            public int VideoHeight { get; }

            /// <summary>動画フレームの描画解像度 (SSAA 用に出力の <see cref="SuperSampleFactor"/> 倍)。</summary>
            public int VideoRenderWidth => VideoWidth * SuperSampleFactor;
            public int VideoRenderHeight => VideoHeight * SuperSampleFactor;
        }

        /// <summary>
        /// キャプチャを実行する。progress には表示用テキストと 0〜1 の進捗率が渡され、
        /// true を返すとキャンセル要求として撮影を中断する (書きかけの動画は削除される)。
        /// </summary>
        public static CaptureResult Capture(
            GameObject source, CaptureSettings settings, Func<string, float, bool> progress = null)
        {
            if (source == null)
            {
                return CaptureResult.Fail("撮影対象が指定されていません。");
            }

            if (string.IsNullOrEmpty(settings.outputRoot))
            {
                return CaptureResult.Fail("出力先フォルダが指定されていません。");
            }

            if (!settings.exportStillImages && !settings.CaptureVideo && !settings.includeDebugInfo)
            {
                return CaptureResult.Fail("静止画・動画・デバッグ情報のいずれも無効になっています。");
            }

            var stillHeight = settings.NormalizedImageSize;
            var videoHeight = settings.NormalizedVideoSize;
            var preview = new PreviewRenderUtility();
            try
            {
                SetupCameraAndLights(preview);

                var instance = InstantiateSource(preview, source, out var modelName);
                if (instance == null)
                {
                    return CaptureResult.Fail($"モデルを読み込めませんでした: {source.name}");
                }

                instance.transform.position = Vector3.zero;

                if (instance.GetComponentsInChildren<Renderer>(true).Length == 0)
                {
                    return CaptureResult.Fail($"描画できる Renderer が見つかりませんでした: {modelName}");
                }

                // Avatar 付き Animator ごとに撮影する。無ければルート全体を 1 体として撮影する (プロップ等)
                var targets = InspectionTargetResolver.Resolve(instance);

                // 事前チェック: 全ターゲットの構図を先に確定し、GPU 上限とメモリ見積もりを検証する。
                // 首ボーンが取れないターゲットは顔アップを外した実効設定で全身だけを撮る
                var views = new (ViewSpec Full, ViewSpec Face, CaptureSettings Settings)[targets.Length];
                for (var i = 0; i < targets.Length; i++)
                {
                    var (full, face, hasFace) = ComputeViews(targets[i], stillHeight, videoHeight);
                    var targetSettings = settings;
                    if (!hasFace && settings.CaptureFace)
                    {
                        targetSettings = settings.WithoutFace();
                        Debug.LogWarning(
                            $"[AvatarSetupTool] 首 (Neck / Head) ボーンが取得できないため、顔アップを省略して全身のみ撮影します: {targets[i].name}");
                    }

                    views[i] = (full, face, targetSettings);
                }

                if ((settings.exportStillImages || settings.CaptureVideo)
                    && settings.ViewCount > 0
                    && views.All(view => view.Settings.ViewCount == 0))
                {
                    return CaptureResult.Fail(
                        "顔アップのみが選択されていますが、首 (Neck / Head) ボーンが見つからないため撮影できません。"
                        + "全身の方向を選択してください。");
                }

                var memoryError = ValidateMemory(views);
                if (memoryError != null)
                {
                    return CaptureResult.Fail(memoryError);
                }

                var outputDir = UniqueOutputDirectory(settings.outputRoot, CaptureFileName.Sanitize(modelName));
                Directory.CreateDirectory(outputDir);

                var stopwatch = System.Diagnostics.Stopwatch.StartNew();

                var allRenderers = instance.GetComponentsInChildren<Renderer>(true);

                // SRP では最初のレンダリングが空になることがあるため、1 回捨てレンダリングする
                Warmup(preview, CalculateBounds(instance));

                var timestamp = DateTime.Now;

                // デバッグ情報は撮影前にターゲット分まとめて収集し、md ファイルとして先に書き出す
                // (キャンセルしても残った PNG と突き合わせられる)。各 PNG の iTXt にも同じ内容が入る
                string[] debugTexts = null;
                if (settings.includeDebugInfo)
                {
                    debugTexts = CaptureDebugInfo.CollectAndWriteMarkdown(
                        Path.Combine(outputDir, "debug_info.md"), source, modelName, targets, timestamp,
                        settings);
                }

                var videoFormat = settings.VideoFormat;
                var captureStills = settings.exportStillImages;
                var makeGif = videoFormat == CaptureVideoFormat.Gif;
                var isTurntable = videoFormat == CaptureVideoFormat.Mp4
                    || videoFormat == CaptureVideoFormat.ProRes422;
                var usedNames = new HashSet<string>();
                var videoFrameCount = TurntableFrameCount(settings.SecondsPerRotation);

                // 方向ごとに PNG と GIF フレームをそれぞれ 1 ステップとして数える。
                // 顔アップを省略するターゲットがあるため、ターゲットごとの実効設定で合算する
                var pngCount = 0;
                var videoCount = 0;
                var total = 0;
                foreach (var view in views)
                {
                    var directions = view.Settings.SelectedDirectionCount(false)
                        + view.Settings.SelectedDirectionCount(true);
                    pngCount += captureStills ? directions : 0;
                    videoCount += settings.CaptureVideo ? view.Settings.ViewCount : 0;
                    total += directions * ((captureStills ? 1 : 0) + (makeGif ? 1 : 0))
                        + (isTurntable ? videoFrameCount * view.Settings.ViewCount : 0);
                }

                var step = 0;
                for (var t = 0; t < targets.Length; t++)
                {
                    var target = targets[t];
                    var captureName = MakeUniqueName(CaptureFileName.Sanitize(target.name), usedNames);

                    // 対象の Animator 配下だけを描画し、他の Animator と混ざらないようにする
                    // (プロップとしてルート全体を撮る場合はすべて描画される)
                    foreach (var renderer in allRenderers)
                    {
                        renderer.enabled = renderer.transform.IsChildOf(target.transform);
                    }

                    var (fullView, faceView, targetSettings) = views[t];
                    var bothViews = targetSettings.CaptureFull && targetSettings.CaptureFace;
                    var stillPattern = EffectivePattern(
                        settings.fileNamePattern, targets.Length > 1, forStill: true, bothViews: bothViews);
                    var videoPattern = EffectivePattern(
                        settings.fileNamePattern, targets.Length > 1, forStill: false, bothViews: bothViews);

                    string ResolveName(string pattern, string direction, string viewLabel, int width, int height)
                        => CaptureFileName.Resolve(
                            pattern, modelName, captureName, direction, viewLabel,
                            width, height, timestamp, settings.take);

                    var debugText = debugTexts?[t];

                    using (var backdrop = new GridBackdrop(
                        preview, fullView, faceView, forStills: captureStills, forVideo: settings.CaptureVideo))
                    {
                        var fullGifFrames = new List<Color32[]>(targetSettings.SelectedDirectionCount(false));
                        var faceGifFrames = new List<Color32[]>(targetSettings.SelectedDirectionCount(true));

                        // 方向ごとの描画が要るのは静止画と GIF だけ。
                        // ターンテーブル動画 (MP4 / ProRes) は下の連続回転で撮るためこのループを回さない
                        for (var directionIndex = 0;
                            (captureStills || makeGif) && directionIndex < Directions.Length;
                            directionIndex++)
                        {
                            var (dirName, yaw) = Directions[directionIndex];
                            var fullSelected = targetSettings.IsDirectionSelected(false, directionIndex);
                            var faceSelected = targetSettings.IsDirectionSelected(true, directionIndex);
                            if (!fullSelected && !faceSelected)
                            {
                                continue;
                            }

                            target.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                            var progressText = $"{captureName}: {dirName}";
                            var progressRatio = step / (float)total;
                            if (CancelRequested(progress, progressText, progressRatio))
                            {
                                return CaptureResult.Cancel();
                            }

                            // タイルループ内のキャンセル判定用。直前と同一のテキスト・進捗値で
                            // 問い合わせるため、進捗表示のコールバック契約は変えずに応答性だけ高める
                            bool CheckCancel() => CancelRequested(progress, progressText, progressRatio);

                            if (fullSelected)
                            {
                                if (captureStills)
                                {
                                    backdrop.Show(showFull: true, forVideo: false);
                                    var fullName = ResolveName(stillPattern, dirName, "full",
                                        fullView.StillWidth, fullView.StillHeight);
                                    CaptureShot(preview, fullView,
                                        Path.Combine(outputDir, fullName + ".png"),
                                        CheckCancel, $"{captureName} full {dirName}", debugText);
                                    step++;
                                }

                                if (makeGif)
                                {
                                    backdrop.Show(showFull: true, forVideo: true);
                                    fullGifFrames.Add(RenderVideoFrame(preview, fullView, topDown: true));
                                    step++;
                                }
                            }

                            if (faceSelected)
                            {
                                if (captureStills)
                                {
                                    backdrop.Show(showFull: false, forVideo: false);
                                    var faceName = ResolveName(stillPattern, dirName, "BS",
                                        faceView.StillWidth, faceView.StillHeight);
                                    CaptureShot(preview, faceView,
                                        Path.Combine(outputDir, faceName + ".png"),
                                        CheckCancel, $"{captureName} BS {dirName}", debugText);
                                    step++;
                                }

                                if (makeGif)
                                {
                                    backdrop.Show(showFull: false, forVideo: true);
                                    faceGifFrames.Add(RenderVideoFrame(preview, faceView, topDown: true));
                                    step++;
                                }
                            }
                        }

                        if (makeGif)
                        {
                            if (CancelRequested(progress, $"{captureName}: GIF を書き出し中", step / (float)total))
                            {
                                return CaptureResult.Cancel();
                            }

                            if (targetSettings.CaptureFull)
                            {
                                GifWriter.Write(
                                    Path.Combine(outputDir, ResolveName(videoPattern, null, "full",
                                        fullView.VideoWidth, fullView.VideoHeight) + ".gif"),
                                    fullGifFrames, fullView.VideoWidth, fullView.VideoHeight,
                                    GifFrameDelayCentiseconds);
                            }

                            if (targetSettings.CaptureFace)
                            {
                                GifWriter.Write(
                                    Path.Combine(outputDir, ResolveName(videoPattern, null, "BS",
                                        faceView.VideoWidth, faceView.VideoHeight) + ".gif"),
                                    faceGifFrames, faceView.VideoWidth, faceView.VideoHeight,
                                    GifFrameDelayCentiseconds);
                            }
                        }
                        else if (isTurntable)
                        {
                            var extension = videoFormat == CaptureVideoFormat.Mp4 ? ".mp4" : ".mov";
                            var fullPath = targetSettings.CaptureFull
                                ? Path.Combine(outputDir, ResolveName(videoPattern, null, "full",
                                    fullView.VideoWidth, fullView.VideoHeight) + extension)
                                : null;
                            var facePath = targetSettings.CaptureFace
                                ? Path.Combine(outputDir, ResolveName(videoPattern, null, "BS",
                                    faceView.VideoWidth, faceView.VideoHeight) + extension)
                                : null;
                            var canceled = CaptureTurntableVideos(
                                preview, target, backdrop, fullView, faceView, videoFormat,
                                fullPath, facePath, captureName, videoFrameCount, total, progress, ref step);
                            if (canceled)
                            {
                                return CaptureResult.Cancel();
                            }
                        }
                    }
                }

                Debug.Log($"[AvatarSetupTool] {modelName}: "
                    + $"{OutputSummary(settings, pngCount, videoCount)}を保存しました: {outputDir}");
                UpdateTimeCalibration(stopwatch.Elapsed.TotalSeconds, EstimateSecondsForViews(views));
                return new CaptureResult { Success = true, OutputDirectory = outputDir };
            }
            catch (OperationCanceledException)
            {
                // タイルループ内でのキャンセル検出。PNG 保存前に脱出しているため書きかけのファイルは残らない
                return CaptureResult.Cancel();
            }
            catch (CaptureRenderFailedException e)
            {
                // 描画失敗 (リトライ後も黒フレーム)。PNG 保存前に送出されるため黒い PNG は残らない。
                // UI はダイアログ (result.Error)、CLI はエラーログと戻り値の双方で失敗を判別できる
                Debug.LogError($"[AvatarSetupTool] {e.Message}");
                return CaptureResult.Fail(e.Message);
            }
            finally
            {
                preview.Cleanup();
            }
        }

        /// <summary>保存内容のログ用サマリー (例: "PNG 8 枚と MP4 1 本")。</summary>
        private static string OutputSummary(CaptureSettings settings, int pngCount, int videoCount)
        {
            var parts = new List<string>(3);
            if (settings.exportStillImages)
            {
                parts.Add($"PNG {pngCount} 枚");
            }

            switch (settings.VideoFormat)
            {
                case CaptureVideoFormat.Mp4:
                    parts.Add($"MP4 {videoCount} 本");
                    break;
                case CaptureVideoFormat.Gif:
                    parts.Add($"GIF {videoCount} 本");
                    break;
                case CaptureVideoFormat.ProRes422:
                    parts.Add($"ProRes MOV {videoCount} 本");
                    break;
            }

            if (settings.includeDebugInfo)
            {
                parts.Add("デバッグ情報 (debug_info.md)");
            }

            return string.Join("と", parts);
        }

        /// <summary>
        /// UI 表示用のメモリ使用量見積もり (バイト)。モデルのアスペクト比が判明する前の
        /// 概算のため正方形を仮定する。実行時には実際の構図で再検証される。
        /// GIF は全フレームを保持してから書き出すため、フレームを 1 枚ずつ逐次エンコードする
        /// MP4 / ProRes より見積もりが大きくなる (これは仕様)。
        /// </summary>
        public static long EstimateRequiredBytes(CaptureSettings settings)
        {
            return EstimateRequiredBytes(
                settings, SystemInfo.maxTextureSize, SystemInfo.graphicsMemorySize);
        }

        /// <summary>
        /// 環境値 (maxTextureSize / graphicsMemoryMb) を引数で受ける実体。
        /// タイルサイズと適用倍率は実行時と同じレイアウト計算 (<see cref="TileLayout"/>) から取り、
        /// 見積もりと実行を一致させる。静止画と動画は解像度が独立なので、それぞれの設定値で算定する。
        /// </summary>
        internal static long EstimateRequiredBytes(
            CaptureSettings settings, int maxTextureSize, int graphicsMemoryMb)
        {
            long bytes = 0;
            if (settings.exportStillImages)
            {
                var imageSize = settings.NormalizedImageSize;
                var layout = TileLayout.Compute(
                    imageSize, imageSize, TileLayout.PreferredFactor(imageSize, imageSize),
                    TileSideLimits.Compute(maxTextureSize, graphicsMemoryMb));
                bytes += StillPeakBytes((long)imageSize * imageSize, layout);
            }

            var videoPixels = (long)settings.NormalizedVideoSize * settings.NormalizedVideoSize;
            if (settings.CaptureVideo)
            {
                // フレームは SSAA 付きで描画してから縮小するため、読み戻し 1 枚分を常に確保する
                bytes += videoPixels * (SuperSampleFactor * SuperSampleFactor) * 4;
            }

            if (settings.VideoFormat == CaptureVideoFormat.Gif)
            {
                // 構図ごとに 8 フレームを保持し、量子化でさらに数フレーム分使う
                var selectedFrames = settings.SelectedDirectionCount(false)
                    + settings.SelectedDirectionCount(true);
                bytes += videoPixels * 4 * (selectedFrames + settings.ViewCount * 2);
            }
            else if (settings.CaptureVideo)
            {
                // 逐次エンコードのため縮小済みフレーム 1 枚分のバッファのみ
                bytes += videoPixels * 4 * settings.ViewCount;
            }

            return bytes;
        }

        /// <summary>
        /// 静止画 1 枚のピークメモリ (バイト)。新エンコード経路の実バッファ構成に基づく:
        /// RGB24 合成バッファ (3 bytes/px) + PNG エンコード出力と iTXt コピー
        /// (圧縮後サイズの安全側概算で 1 byte/px × 2)、加えてタイル読み戻し
        /// (GetPixels32 配列 + Texture2D の CPU 側コピーで 4 bytes/px × 2)。
        /// </summary>
        private static long StillPeakBytes(long renderPixels, TileLayout layout)
        {
            return renderPixels * (3 + 1 * 2) + layout.MaxTileRenderPixels * 4 * 2;
        }

        /// <summary>メモリ見積もりに対して許容する上限 (実装メモリの半分)。</summary>
        public static long MemoryBudgetBytes => (long)SystemInfo.systemMemorySize * 1024 * 1024 / 2;

        /// <summary>
        /// 正方形構図を仮定しても H.264 の上限を確実に超える動画解像度かどうか (UI の事前判定用)。
        /// 横に広いモデルで幅だけ超えるケースは実行前チェック (<see cref="Capture"/> 内) が検出する。
        /// </summary>
        public static bool ExceedsH264Limit(int normalizedVideoSize)
        {
            long size = normalizedVideoSize;
            return size > H264MaxDimension || size * size > H264MaxPixels;
        }

        /// <summary>
        /// 出力ファイル合計サイズの概算 (バイト)。ディスク空き容量チェック用の目安で、
        /// ターゲット 1 体・正方形構図を仮定する (横に広いモデルや複数ターゲットでは増える)。
        /// 係数は実測 (グリッド背景 + テストモデル、1024px) の 1.5〜2 倍程度の安全率。
        /// </summary>
        public static long EstimateOutputBytes(CaptureSettings settings)
        {
            var stillSize = (long)settings.NormalizedImageSize;
            var stillPixels = stillSize * stillSize;
            var videoSize = (long)settings.NormalizedVideoSize;
            var videoPixels = videoSize * videoSize;
            var fullDirectionCount = settings.SelectedDirectionCount(false);
            var faceDirectionCount = settings.SelectedDirectionCount(true);

            // PNG: 実測 0.15 bytes/px 程度 → 0.25 bytes/px で見積もる
            var bytes = settings.exportStillImages
                ? stillPixels / 4 * (fullDirectionCount + faceDirectionCount)
                : 0L;

            var frames = (long)TurntableFrameCount(settings.SecondsPerRotation);
            switch (settings.VideoFormat)
            {
                case CaptureVideoFormat.Gif:
                    // 実測 0.16 bytes/px/フレーム程度 → 0.25 bytes/px
                    bytes += videoPixels / 4 * (fullDirectionCount + faceDirectionCount);
                    break;
                case CaptureVideoFormat.Mp4:
                    // MediaEncoder (High) のビットレートは解像度基準でコンテンツ依存が小さい。
                    // 実測 0.04 bit/px/フレーム程度 → 0.1 bit/px
                    bytes += videoPixels * frames / 80 * settings.ViewCount;
                    break;
                case CaptureVideoFormat.ProRes422:
                    // 固定品質 (qScale 2) の実測 2.3 bit/px/フレーム程度 → 3 bit/px
                    bytes += videoPixels * 3 / 8 * frames * settings.ViewCount;
                    break;
            }

            return bytes;
        }

        // 実測ベースのスループット (px/秒)。8K 静止画の実測 (Ryzen 9 9900X) で較正。
        // 静止画は新経路 (8K・SSAA x2・4096px タイル 4x4) の実測で、タイル切替・読み戻し・
        // RGB24 縮小合成のオーバーヘッドを含む。PNG は EncodeArrayToPNG 経路の実測
        private const double StillRenderRate = 90e6; // SSAA タイル描画 + 読み戻し + RGB24 縮小合成
        private const double PngEncodeRate = 26e6; // EncodeArrayToPNG + iTXt 挿入 + 書き込み
        private const double VideoRenderRate = 90e6; // 動画フレームの描画 + 読み戻し + 縮小
        private const double GifEncodeRate = 14e6; // GIF 量子化 + エンコード
        private const double Mp4EncodeRate = 50e6; // H.264 エンコード
        private const double ProResEncodeRate = 5e6; // ProRes エンコード

        private const string TimeCalibrationPrefsKey = "Hidano.AvatarSetupTool.ModelCapture.TimeCalibration";

        /// <summary>
        /// 実測時間 ÷ モデル推定時間の平滑値。撮影が成功するたびに更新され、
        /// 環境 (CPU/GPU/モデルの重さ) の差を見積もりへ反映する。
        /// </summary>
        internal static float TimeCalibrationFactor
        {
            get => Mathf.Clamp(EditorPrefs.GetFloat(TimeCalibrationPrefsKey, 1f), 0.25f, 4f);
            private set => EditorPrefs.SetFloat(TimeCalibrationPrefsKey, Mathf.Clamp(value, 0.25f, 4f));
        }

        /// <summary>
        /// 撮影にかかる時間の概算 (秒)。実測スループットに基づく推定へ、過去の撮影の
        /// 実測から得た較正係数 (<see cref="TimeCalibrationFactor"/>) を掛けて返す。
        /// ターゲット 1 体・正方形構図を仮定する。
        /// </summary>
        public static double EstimateCaptureSeconds(CaptureSettings settings)
        {
            var stillSize = settings.NormalizedImageSize;
            var videoSize = settings.NormalizedVideoSize;
            var view = new ViewSpec(Vector3.zero, 1f, 0f, stillSize, stillSize, videoSize, videoSize);
            return EstimateSecondsForViews(new[] { (view, view, settings) }) * TimeCalibrationFactor;
        }

        /// <summary>
        /// 実際の構図での較正前の時間推定 (秒)。<see cref="EstimateCaptureSeconds"/> と
        /// 撮影後の較正 (<see cref="UpdateTimeCalibration"/>) が同じモデルを共有する。
        /// </summary>
        private static double EstimateSecondsForViews(
            (ViewSpec Full, ViewSpec Face, CaptureSettings Settings)[] views)
        {
            var seconds = 0.0;
            foreach (var (full, face, settings) in views)
            {
                var frames = TurntableFrameCount(settings.SecondsPerRotation);
                foreach (var (view, capture, isFace) in new[]
                {
                    (full, settings.CaptureFull, false),
                    (face, settings.CaptureFace, true),
                })
                {
                    if (!capture)
                    {
                        continue;
                    }

                    var directionCount = settings.SelectedDirectionCount(isFace);
                    if (settings.exportStillImages)
                    {
                        var stillPixels = (double)view.StillWidth * view.StillHeight;
                        var stillFactor = StillLayout(view).Factor;
                        seconds += directionCount
                            * (stillPixels * stillFactor * stillFactor / StillRenderRate
                                + stillPixels / PngEncodeRate);
                    }

                    // 動画フレームは SSAA 付きで描画してから出力解像度へ縮小する
                    var videoPixels = (double)view.VideoWidth * view.VideoHeight;
                    var videoRenderPixels = (double)view.VideoRenderWidth * view.VideoRenderHeight;
                    switch (settings.VideoFormat)
                    {
                        case CaptureVideoFormat.Gif:
                            seconds += directionCount
                                * (videoRenderPixels / VideoRenderRate + videoPixels / GifEncodeRate);
                            break;
                        case CaptureVideoFormat.Mp4:
                            seconds += frames * (videoRenderPixels / VideoRenderRate + videoPixels / Mp4EncodeRate);
                            break;
                        case CaptureVideoFormat.ProRes422:
                            seconds += frames * (videoRenderPixels / VideoRenderRate + videoPixels / ProResEncodeRate);
                            break;
                    }
                }
            }

            return seconds;
        }

        /// <summary>
        /// 撮影の実測時間で見積もり係数を較正する。短時間の撮影は
        /// ウォームアップ等の固定コストの比率が大きくノイズになるため無視する。
        /// </summary>
        private static void UpdateTimeCalibration(double actualSeconds, double predictedSeconds)
        {
            if (actualSeconds < 5.0 || predictedSeconds <= 0.0)
            {
                return;
            }

            var raw = (float)(actualSeconds / predictedSeconds);
            TimeCalibrationFactor = Mathf.Lerp(TimeCalibrationFactor, raw, 0.5f);
        }

        /// <summary>
        /// 出力先フォルダ名を決める。同名フォルダに中身がある場合は
        /// "名前 (1)"、"名前 (2)" … と連番を付けて別フォルダにする (上書き防止)。
        /// </summary>
        private static string UniqueOutputDirectory(string root, string name)
        {
            var dir = Path.Combine(root, name);
            for (var i = 1; Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(); i++)
            {
                dir = Path.Combine(root, $"{name} ({i})");
            }

            return dir;
        }

        /// <summary>
        /// ワイルドカードの不足でファイル名が衝突しないよう、必要なトークンを補ったパターンを返す。
        /// &lt;View&gt; は全身と顔アップの両方を撮る場合のみ補完する (片方だけなら衝突しない)。
        /// </summary>
        internal static string EffectivePattern(string pattern, bool multipleTargets, bool forStill, bool bothViews)
        {
            if (string.IsNullOrWhiteSpace(pattern))
            {
                pattern = CaptureSettings.DefaultFileNamePattern;
            }

            if (multipleTargets && !pattern.Contains("<Target>"))
            {
                pattern = "<Target>_" + pattern;
            }

            if (bothViews && !pattern.Contains("<View>"))
            {
                pattern += "_<View>";
            }

            if (forStill && !pattern.Contains("<Direction>"))
            {
                pattern += "_<Direction>";
            }

            return pattern;
        }

        /// <summary>
        /// 撮影対象をプレビューシーンへ配置する。Project のアセット (FBX / Prefab) は
        /// プレハブとして、Hierarchy 上の GameObject は現在の編集状態を複製して配置する。
        /// </summary>
        private static GameObject InstantiateSource(
            PreviewRenderUtility preview, GameObject source, out string modelName)
        {
            if (EditorUtility.IsPersistent(source))
            {
                var path = AssetDatabase.GetAssetPath(source);
                modelName = Path.GetFileNameWithoutExtension(path);
                var prefab = AssetDatabase.LoadMainAssetAtPath(path) as GameObject;
                return prefab == null ? null : preview.InstantiatePrefabInScene(prefab);
            }

            modelName = source.name;
            var clone = Object.Instantiate(source);
            clone.name = source.name;
            clone.transform.rotation = Quaternion.identity;
            // 複製で親から外れるため、見た目のスケールを維持する
            clone.transform.localScale = source.transform.lossyScale;
            clone.SetActive(true);

            // プレビューシーンの描画に影響するコンポーネントは無効化する
            foreach (var camera in clone.GetComponentsInChildren<Camera>(true))
            {
                camera.enabled = false;
            }

            foreach (var light in clone.GetComponentsInChildren<Light>(true))
            {
                light.enabled = false;
            }

            preview.AddSingleGO(clone);
            return clone;
        }

        /// <summary>
        /// GPU のテクスチャ上限と、処理中に確保するメモリの見積もりを検証する。
        /// 問題があればエラーメッセージを、無ければ null を返す。
        /// </summary>
        private static string ValidateMemory((ViewSpec Full, ViewSpec Face, CaptureSettings Settings)[] views)
        {
            var maxTextureSize = SystemInfo.maxTextureSize;
            long peak = 0;
            long gifAccumulated = 0;
            foreach (var (full, face, settings) in views)
            {
                long gifFramePixels = 0;
                foreach (var (view, capture) in new[]
                {
                    (full, settings.CaptureFull),
                    (face, settings.CaptureFace),
                })
                {
                    if (!capture)
                    {
                        continue;
                    }

                    if (settings.exportStillImages)
                    {
                        if (view.StillWidth > maxTextureSize || view.StillHeight > maxTextureSize)
                        {
                            return $"静止画の解像度 {view.StillWidth}x{view.StillHeight} が"
                                + $"この環境のテクスチャ上限 ({maxTextureSize}px) を超えています。"
                                + "解像度を下げてください (横に広いモデルは幅が自動拡張されるため、より小さい解像度が必要です)。";
                        }

                        // 静止画ピークは新エンコード経路の実バッファ構成で算定する。
                        // タイルサイズ・適用倍率は実行時と同じレイアウト計算から取り、見積もりと実行を一致させる
                        peak = Math.Max(peak, StillPeakBytes((long)view.StillWidth * view.StillHeight, StillLayout(view)));
                    }

                    if (!settings.CaptureVideo)
                    {
                        continue;
                    }

                    // 動画フレームはタイル分割せず 1 パスで描画するため、SSAA 後のサイズが上限に収まる必要がある
                    if (view.VideoRenderWidth > maxTextureSize || view.VideoRenderHeight > maxTextureSize)
                    {
                        return $"動画のレンダリング解像度 {view.VideoRenderWidth}x{view.VideoRenderHeight}"
                            + $" (出力 {view.VideoWidth}x{view.VideoHeight} の {SuperSampleFactor} 倍) が"
                            + $"この環境のテクスチャ上限 ({maxTextureSize}px) を超えています。"
                            + "動画の解像度を下げてください (横に広いモデルは幅が自動拡張されます)。";
                    }

                    var videoPixels = (long)view.VideoWidth * view.VideoHeight;
                    gifFramePixels += videoPixels;

                    // 動画フレーム 1 枚分のピーク: 読み戻し (SSAA 込み) + 縮小後のフレーム
                    peak = Math.Max(
                        peak,
                        ((long)view.VideoRenderWidth * view.VideoRenderHeight + videoPixels) * 4);

                    if (settings.VideoFormat == CaptureVideoFormat.Mp4
                        && (view.VideoWidth > H264MaxDimension || view.VideoHeight > H264MaxDimension
                            || (long)view.VideoWidth * view.VideoHeight > H264MaxPixels))
                    {
                        return $"MP4 (H.264) の動画解像度 {view.VideoWidth}x{view.VideoHeight} が"
                            + $"エンコーダの上限 ({H264MaxDimension}x2304 相当) を超えています。"
                            + "ProRes 422 (MOV) を使うか、解像度を下げてください"
                            + " (横に広いモデルは幅が自動拡張されるため、より小さい解像度が必要です)。";
                    }
                }

                if (settings.VideoFormat == CaptureVideoFormat.Gif)
                {
                    var selectedFrames = settings.SelectedDirectionCount(false)
                        + settings.SelectedDirectionCount(true);
                    gifAccumulated = Math.Max(
                        gifAccumulated, gifFramePixels * 4 * (selectedFrames + settings.ViewCount * 2));
                }
            }

            var required = peak + gifAccumulated;
            var budget = MemoryBudgetBytes;
            if (required > budget)
            {
                return $"推定メモリ使用量 {required / (1024 * 1024)} MB が上限の目安"
                    + $" ({budget / (1024 * 1024)} MB = 実装メモリの半分) を超えています。解像度を下げてください。";
            }

            return null;
        }

        private static string MakeUniqueName(string name, HashSet<string> usedNames)
        {
            var unique = name;
            for (var i = 2; !usedNames.Add(unique); i++)
            {
                unique = $"{name}_{i}";
            }

            return unique;
        }

        internal static void SetupCameraAndLights(PreviewRenderUtility preview)
        {
            var camera = preview.camera;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = BackgroundColor;

            // モデル側を回転させるため、ライトはカメラ基準で固定になる。
            // カメラは常に +Z を向くので、rotation = identity で真正面からの照射になる
            preview.lights[0].color = Color.white;
            preview.lights[0].intensity = 1f;
            preview.lights[0].transform.rotation = Quaternion.identity;
            preview.lights[1].intensity = 0f;
            preview.ambientColor = Color.white;
        }

        private static Bounds CalculateBounds(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                return new Bounds(instance.transform.position, Vector3.one);
            }

            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return bounds;
        }

        /// <summary>
        /// ターゲット 1 体分の撮影構図 (全身 / 顔アップ) を求める。
        /// 方向ごとにバウンズを取り直すと構図が揺れて GIF/MP4 のフレーム間で
        /// ジッターになるため、正面向きのバウンズと回転掃引半径から
        /// 全方向共通の固定構図を作る。
        /// 全身は高さ基準 (頭上・足元の余白が常に一定) で、横に広いモデルは
        /// 縮小せず画像のアスペクト比を横に広げて収める。高さの解像度は常に固定。
        /// 静止画と動画は同じ画角のまま、それぞれの指定高さ (stillHeight / videoHeight) で出力する。
        /// </summary>
        private static (ViewSpec Full, ViewSpec Face, bool HasFace) ComputeViews(
            GameObject target, int stillHeight, int videoHeight)
        {
            target.transform.rotation = Quaternion.Euler(0f, Directions[0].Yaw, 0f);
            var bounds = CalculateBounds(target);
            var axis = target.transform.position;
            var radius = HorizontalRadiusAroundAxis(bounds, axis);

            var fullOrtho = Mathf.Max(bounds.extents.y, 0.001f) * FullBodyMargin;
            var aspect = Mathf.Clamp(radius * FullBodyMargin / fullOrtho, 1f, MaxFullBodyAspect);
            var full = new ViewSpec(
                new Vector3(axis.x, bounds.center.y, axis.z), fullOrtho, radius,
                ToEven(Mathf.RoundToInt(stillHeight * aspect)), stillHeight,
                ToEven(Mathf.RoundToInt(videoHeight * aspect)), videoHeight);

            var (faceCenter, faceSize, hasFace) = GetFaceView(target.GetComponent<Animator>(), bounds);
            var face = new ViewSpec(
                new Vector3(axis.x, faceCenter.y, axis.z), faceSize, radius,
                stillHeight, stillHeight, videoHeight, videoHeight);

            return (full, face, hasFace);
        }

        /// <summary>H.264 は解像度が偶数である必要があるため、最も近い偶数へ切り上げる。</summary>
        private static int ToEven(int value)
        {
            return (value + 1) / 2 * 2;
        }

        /// <summary>
        /// Y 軸回転でバウンズが水平方向に掃く範囲の半径 (回転軸からの最大距離)。
        /// 回転中のどの向きでもモデルが画面と近クリップ面に収まるサイズの根拠になる。
        /// </summary>
        private static float HorizontalRadiusAroundAxis(Bounds bounds, Vector3 axis)
        {
            var dx = Mathf.Max(Mathf.Abs(bounds.min.x - axis.x), Mathf.Abs(bounds.max.x - axis.x));
            var dz = Mathf.Max(Mathf.Abs(bounds.min.z - axis.z), Mathf.Abs(bounds.max.z - axis.z));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// 顔アップの構図を求める。
        /// 首 (Neck) ジョイントを画像中心に置き、頭頂のメッシュ (バウンズ上端) が
        /// 画像上端から高さの <see cref="FacePaddingRatio"/> 分の余白に収まるサイズを返す。
        /// 首ボーンが取れない (Humanoid でない・Animator が無い) 場合は Found=false を返す。
        /// このとき呼び出し側は顔アップを撮らないが、構図自体はバウンズ上部からの推定値で埋めておく。
        /// </summary>
        private static (Vector3 Center, float OrthoSize, bool Found) GetFaceView(Animator animator, Bounds bounds)
        {
            Transform neck = null;
            if (animator != null && animator.isHuman)
            {
                neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                if (neck == null)
                {
                    neck = animator.GetBoneTransform(HumanBodyBones.Head);
                }
            }

            Vector3 neckPosition;
            if (neck != null)
            {
                neckPosition = neck.position;
            }
            else
            {
                neckPosition = new Vector3(
                    bounds.center.x,
                    bounds.max.y - bounds.size.y * FaceFallbackHeightRatio,
                    bounds.center.z);
            }

            // 中心 (首) から画像上端までは orthoSize。頭頂の上に画像高さの
            // FacePaddingRatio (= 2 * orthoSize * FacePaddingRatio) の余白を確保する。
            var neckToTop = Mathf.Max(bounds.max.y - neckPosition.y, bounds.size.y * 0.05f);
            var orthoSize = neckToTop / (1f - FacePaddingRatio * 2f);
            return (neckPosition, orthoSize, neck != null);
        }

        private static void Warmup(PreviewRenderUtility preview, Bounds bounds)
        {
            var texture = RenderView(
                preview, bounds.center, bounds.extents.magnitude, bounds.extents.z, 256, 256);
            Object.DestroyImmediate(texture);
        }

        /// <summary>
        /// 背景のグリッド (1m 間隔の主線 + 10cm 間隔の細線) を、構図ごとにメッシュとして生成する。
        /// カメラは並行投影かつ -Z 固定なので、ワールド XY 平面上の線をモデルの後方に
        /// 置くだけで、画面上でワールド座標に一致したグリッドになる。y=0 (床) は主線。
        /// モデル側が回転してもグリッドは静止したままになる。
        /// 線の太さは出力ピクセル基準で決まるため、静止画用と動画用を解像度ごとに作り分ける
        /// (どちらも出力しない側は生成しない)。
        /// </summary>
        private sealed class GridBackdrop : IDisposable
        {
            private readonly GameObject stillFull;
            private readonly GameObject stillFace;
            private readonly GameObject videoFull;
            private readonly GameObject videoFace;

            public GridBackdrop(
                PreviewRenderUtility preview, ViewSpec fullView, ViewSpec faceView,
                bool forStills, bool forVideo)
            {
                if (forStills)
                {
                    stillFull = CreateGridObject(preview, fullView, fullView.StillWidth, fullView.StillHeight);
                    stillFace = CreateGridObject(preview, faceView, faceView.StillWidth, faceView.StillHeight);
                }

                if (forVideo)
                {
                    videoFull = CreateGridObject(preview, fullView, fullView.VideoWidth, fullView.VideoHeight);
                    videoFace = CreateGridObject(preview, faceView, faceView.VideoWidth, faceView.VideoHeight);
                }
            }

            /// <summary>撮影する構図 (全身 / 顔) と出力先 (静止画 / 動画) のグリッドだけを表示する。</summary>
            public void Show(bool showFull, bool forVideo)
            {
                SetActive(stillFull, !forVideo && showFull);
                SetActive(stillFace, !forVideo && !showFull);
                SetActive(videoFull, forVideo && showFull);
                SetActive(videoFace, forVideo && !showFull);
            }

            public void Dispose()
            {
                Destroy(stillFull);
                Destroy(stillFace);
                Destroy(videoFull);
                Destroy(videoFace);
            }

            private static void SetActive(GameObject go, bool active)
            {
                if (go != null)
                {
                    go.SetActive(active);
                }
            }

            private static void Destroy(GameObject go)
            {
                if (go == null)
                {
                    return;
                }

                var filter = go.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                {
                    Object.DestroyImmediate(filter.sharedMesh);
                }

                var renderer = go.GetComponent<MeshRenderer>();
                if (renderer != null && renderer.sharedMaterial != null)
                {
                    Object.DestroyImmediate(renderer.sharedMaterial);
                }

                Object.DestroyImmediate(go);
            }

            /// <summary>
            /// 構図 (view) の画角に合わせたグリッドを、指定の出力解像度基準の線幅で作る。
            /// </summary>
            private static GameObject CreateGridObject(
                PreviewRenderUtility preview, ViewSpec view, int outputWidth, int outputHeight)
            {
                var halfHeight = view.OrthoSize;
                var halfWidth = view.OrthoSize * outputWidth / outputHeight;
                // モデルの回転掃引より奥、ファークリップ (DepthExtent + 1) より手前に置く
                var z = view.Center.z + view.DepthExtent + 0.5f;

                // 線の太さは画面ピクセル基準 (主線 3px / 細線 1.5px) をワールド単位へ換算する
                var worldPerPixel = 2f * halfHeight / outputHeight;
                var mainWidth = worldPerPixel * 3f;
                var subWidth = worldPerPixel * 1.5f;

                var vertices = new List<Vector3>();
                var colors = new List<Color32>();
                var triangles = new List<int>();

                var minX = view.Center.x - halfWidth - mainWidth;
                var maxX = view.Center.x + halfWidth + mainWidth;
                var minY = view.Center.y - halfHeight - mainWidth;
                var maxY = view.Center.y + halfHeight + mainWidth;

                // 細線 → 主線の順に追加する。マテリアルは ZWrite Off の半透明キューなので
                // 後から追加した三角形が上に描かれ、交点では主線が勝つ
                foreach (var isMainPass in new[] { false, true })
                {
                    var width = isMainPass ? mainWidth : subWidth;
                    var color = GridLineColor(isMainPass ? MainLineColor : SubLineColor);

                    // 縦線 (x = n * 0.1m)。10cm の細線は破線
                    for (var i = Mathf.CeilToInt(minX / SubLineSpacing);
                        i <= Mathf.FloorToInt(maxX / SubLineSpacing); i++)
                    {
                        if (IsMainLine(i) != isMainPass)
                        {
                            continue;
                        }

                        var x = i * SubLineSpacing;
                        if (isMainPass)
                        {
                            AddQuad(vertices, triangles, colors, color, z,
                                x - width / 2f, minY, x + width / 2f, maxY);
                        }
                        else
                        {
                            AddDashes(vertices, triangles, colors, color, z,
                                vertical: true, x, width, minY, maxY);
                        }
                    }

                    // 横線 (y = n * 0.1m)。y=0 の床線も主線になる
                    for (var i = Mathf.CeilToInt(minY / SubLineSpacing);
                        i <= Mathf.FloorToInt(maxY / SubLineSpacing); i++)
                    {
                        if (IsMainLine(i) != isMainPass)
                        {
                            continue;
                        }

                        var y = i * SubLineSpacing;
                        if (isMainPass)
                        {
                            AddQuad(vertices, triangles, colors, color, z,
                                minX, y - width / 2f, maxX, y + width / 2f);
                        }
                        else
                        {
                            AddDashes(vertices, triangles, colors, color, z,
                                vertical: false, y, width, minX, maxX);
                        }
                    }
                }

                var mesh = new Mesh { name = "CaptureGrid" };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);

                var go = new GameObject("CaptureGrid");
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                // 頂点カラーをそのまま描くアンリットとして Sprites/Default を使う (URP でも動作する)
                renderer.sharedMaterial = new Material(Shader.Find("Sprites/Default"))
                {
                    hideFlags = HideFlags.HideAndDontSave,
                };
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                preview.AddSingleGO(go);
                go.SetActive(false);
                return go;
            }

            private static bool IsMainLine(int index)
            {
                return index % SubLinesPerMainLine == 0;
            }

            /// <summary>
            /// 破線を追加する。点は座標 0 を基準に <see cref="SubLineDashPeriod"/> ごとに置かれるため、
            /// どの線でも点の位置がワールド座標で揃い、線どうしの交点は必ず点の中心になる。
            /// vertical が真なら linePos は x 座標で from..to は y の範囲、偽ならその逆。
            /// </summary>
            private static void AddDashes(
                List<Vector3> vertices, List<int> triangles, List<Color32> colors, Color32 color,
                float z, bool vertical, float linePos, float width, float from, float to)
            {
                for (var i = Mathf.CeilToInt((from - SubLineDashLength / 2f) / SubLineDashPeriod);
                    i <= Mathf.FloorToInt((to + SubLineDashLength / 2f) / SubLineDashPeriod); i++)
                {
                    var center = i * SubLineDashPeriod;
                    var start = Mathf.Max(from, center - SubLineDashLength / 2f);
                    var end = Mathf.Min(to, center + SubLineDashLength / 2f);
                    if (end <= start)
                    {
                        continue;
                    }

                    if (vertical)
                    {
                        AddQuad(vertices, triangles, colors, color, z,
                            linePos - width / 2f, start, linePos + width / 2f, end);
                    }
                    else
                    {
                        AddQuad(vertices, triangles, colors, color, z,
                            start, linePos - width / 2f, end, linePos + width / 2f);
                    }
                }
            }

            /// <summary>
            /// 頂点カラーを描画用に変換する。Sprites/Default は頂点カラーを色空間変換せずに
            /// そのまま使うため、リニア色空間では sRGB 値をリニアへ変換してから渡さないと
            /// 線が明るく化けてしまう (10cm 線が背景より明るくなり、1m の主線が背景と
            /// ほぼ同じ値になって消える)。
            /// </summary>
            private static Color32 GridLineColor(Color32 srgb)
            {
                var color = (Color)srgb;
                if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                {
                    color = color.linear;
                }

                return color;
            }

            private static void AddQuad(
                List<Vector3> vertices, List<int> triangles, List<Color32> colors, Color32 color,
                float z, float minX, float minY, float maxX, float maxY)
            {
                var start = vertices.Count;
                vertices.Add(new Vector3(minX, minY, z));
                vertices.Add(new Vector3(minX, maxY, z));
                vertices.Add(new Vector3(maxX, maxY, z));
                vertices.Add(new Vector3(maxX, minY, z));
                for (var i = 0; i < 4; i++)
                {
                    colors.Add(color);
                }

                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
            }
        }

        /// <summary>progress がキャンセルを要求したら true を返す (進捗表示を兼ねる)。</summary>
        private static bool CancelRequested(Func<string, float, bool> progress, string text, float ratio)
        {
            return progress != null && progress(text, ratio);
        }

        /// <summary>
        /// モデルを連続回転させながらターンテーブル動画 (MP4 / ProRes MOV) を書き出す。
        /// 側面から始めて正面 → 1 周 → 反対側の側面まで (計 1.5 周) 回す。
        /// 構図は ComputeViews が返した固定構図をそのまま使う。パスが null の構図はスキップする。
        /// キャンセルされた場合は書きかけの動画ファイルを削除して true を返す。
        /// </summary>
        private static bool CaptureTurntableVideos(
            PreviewRenderUtility preview, GameObject target, GridBackdrop backdrop,
            ViewSpec fullView, ViewSpec faceView, CaptureVideoFormat format, string fullPath, string facePath,
            string captureName, int frameCount, int total, Func<string, float, bool> progress, ref int step)
        {
            var label = format == CaptureVideoFormat.Mp4 ? "MP4" : "ProRes";
            var canceled = false;
            // 終端フレーム (反対側の側面) を含むため、総角度はフレーム間隔 (frameCount - 1) で割る
            var sweepFrames = Mathf.Max(1, frameCount - 1);
            using (var fullWriter = fullPath == null ? null : CreateVideoWriter(format, fullPath, fullView))
            using (var faceWriter = facePath == null ? null : CreateVideoWriter(format, facePath, faceView))
            {
                for (var i = 0; i < frameCount; i++)
                {
                    if (CancelRequested(progress, $"{captureName}: {label} {i + 1}/{frameCount}", step / (float)total))
                    {
                        canceled = true;
                        break;
                    }

                    // PNG/GIF と同じく左向きへ回転する向き (ヨー角の増加方向)。
                    // 正面の 90 度手前の側面から始め、正面 → 1 周 → 反対側の側面で終わる
                    var yaw = Directions[0].Yaw + TurntableStartOffsetDegrees
                        + TurntableSweepDegrees * i / sweepFrames;
                    target.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

                    if (fullWriter != null)
                    {
                        backdrop.Show(showFull: true, forVideo: true);
                        fullWriter.AddFrame(RenderVideoFrame(preview, fullView, topDown: false));
                        step++;
                    }

                    if (faceWriter != null)
                    {
                        backdrop.Show(showFull: false, forVideo: true);
                        faceWriter.AddFrame(RenderVideoFrame(preview, faceView, topDown: false));
                        step++;
                    }
                }
            }

            if (canceled)
            {
                DeleteIfExists(fullPath);
                DeleteIfExists(facePath);
            }

            return canceled;
        }

        private static void DeleteIfExists(string path)
        {
            if (path != null && File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private static IVideoFrameWriter CreateVideoWriter(CaptureVideoFormat format, string path, ViewSpec view)
        {
            try
            {
                return format == CaptureVideoFormat.Mp4
                    ? (IVideoFrameWriter)new Mp4Writer(path, view.VideoWidth, view.VideoHeight, VideoFrameRate)
                    : new ProResWriter(path, view.VideoWidth, view.VideoHeight, VideoFrameRate);
            }
            catch (InvalidOperationException e)
            {
                // MediaEncoder は解像度超過などで初期化に失敗すると素の例外を投げる
                throw new InvalidOperationException(
                    $"動画エンコーダの初期化に失敗しました ({view.VideoWidth}x{view.VideoHeight})。"
                    + "H.264 の解像度上限を超えているか、出力先に書き込めない可能性があります。"
                    + "ProRes 422 (MOV) を使うか、解像度を下げてください。", e);
            }
        }

        /// <summary>
        /// 動画 1 フレームを描画し、ボックス平均 (SSAA) で動画の出力解像度へ縮小した画素を返す。
        /// GIF は top-down 行順を、MP4 / ProRes (SetPixels32) はボトムアップ行順を要求する。
        /// 静止画とは解像度が独立なので、フレームは静止画の描画結果を流用せず個別に描画する。
        /// </summary>
        private static Color32[] RenderVideoFrame(PreviewRenderUtility preview, ViewSpec view, bool topDown)
        {
            var texture = RenderView(
                preview, view.Center, view.OrthoSize, view.DepthExtent,
                view.VideoRenderWidth, view.VideoRenderHeight);
            var pixels = texture.GetPixels32();
            Object.DestroyImmediate(texture);
            return Downscale(pixels, view.VideoRenderWidth, view.VideoWidth, view.VideoHeight, topDown);
        }

        /// <summary>
        /// 1 方向分をスーパーサンプリング付きで描画して PNG に保存する。
        /// RGB24 合成バッファを <see cref="ImageConversion.EncodeArrayToPNG"/> で直接 PNG 化する
        /// (Texture2D の全面中間コピーを経由しない省メモリ経路)。エンコード結果が null/空の場合は
        /// 防衛的に検出し、黒フレームと同経路 (<see cref="CaptureRenderFailedException"/>) で
        /// 失敗報告して壊れたファイルを残さない。
        /// debugText があれば PNG の iTXt メタデータとしても埋め込む。
        /// checkCancel はタイルループのキャンセル判定として RenderStill へ渡す。
        /// shotLabel は描画失敗時の診断メッセージに使う構図/方向の識別子 (例 "Avatar full 045")。
        /// </summary>
        internal static void CaptureShot(
            PreviewRenderUtility preview, ViewSpec view, string filePath,
            Func<bool> checkCancel, string shotLabel, string debugText = null)
        {
            var pixels = RenderStill(preview, view, checkCancel, shotLabel);
            var bytes = ImageConversion.EncodeArrayToPNG(
                pixels, GraphicsFormat.R8G8B8_SRGB,
                (uint)view.StillWidth, (uint)view.StillHeight, (uint)(view.StillWidth * 3));
            if (bytes == null || bytes.Length == 0)
            {
                throw new CaptureRenderFailedException(
                    $"PNG エンコードに失敗しました (EncodeArrayToPNG が空の結果を返しました): {shotLabel}、"
                    + $"出力解像度 {view.StillWidth}x{view.StillHeight}。");
            }

            if (!string.IsNullOrEmpty(debugText))
            {
                bytes = PngMetadata.WithText(bytes, "Comment", debugText);
            }

            File.WriteAllBytes(filePath, bytes);
        }

        /// <summary>
        /// 静止画のタイル分割レイアウト。環境値 (maxTextureSize / graphicsMemorySize) を注入して
        /// 算出し、描画 (<see cref="RenderStill"/>) と見積もり (ValidateMemory /
        /// EstimateSecondsForViews) が同一のレイアウト結果を参照する。
        /// SSAA 倍率は解像度既定 (最長辺 2048px 以下は 4、超は 2) で、VRAM 制約はタイル分割が
        /// 吸収するため VRAM を理由とする降格は行わない。
        /// </summary>
        private static TileLayout StillLayout(ViewSpec view)
        {
            return TileLayout.Compute(
                view.StillWidth, view.StillHeight,
                TileLayout.PreferredFactor(view.StillWidth, view.StillHeight),
                TileSideLimits.Compute(SystemInfo.maxTextureSize, SystemInfo.graphicsMemorySize));
        }

        /// <summary>
        /// 静止画 1 枚をスーパーサンプリング付きで描画し、出力解像度の RGB24 (3 bytes/px)・
        /// ボトムアップ行順の合成バッファを返す (EncodeArrayToPNG がそのまま受け取れる形式)。
        /// <see cref="TileLayout"/> の決定に従い、正射影カメラをずらしながら非一様タイル
        /// (端タイルは剰余サイズ) で分割描画する (正射影なので分割しても結果は一致する。
        /// 単一パスは 1×1 タイルとして同一フローで扱う)。タイル用テクスチャは各タイル処理後に
        /// 即破棄し、同時生存を 1 枚に保つ。
        /// checkCancel は各タイルの描画前に呼ばれ、true でキャンセル要求として
        /// OperationCanceledException を送出する (PNG 保存前に脱出するため書きかけのファイルは残らない)。
        /// タイル読み戻し直後 (合成前) に全画素黒を検査し、黒検出時は同一タイルを同一プレビューで
        /// 1 回だけ再描画・再検査する。再失敗時は診断情報付きの
        /// <see cref="CaptureRenderFailedException"/> を送出し、部分結果を返さない。
        /// </summary>
        private static byte[] RenderStill(
            PreviewRenderUtility preview, ViewSpec view, Func<bool> checkCancel, string shotLabel)
        {
            return RenderStill(preview, view, StillLayout(view), checkCancel, shotLabel);
        }

        /// <summary>
        /// テスト用フック。タイル読み戻し直後のピクセルをこの関数で差し替え、GPU の実失敗を
        /// 起こさずに黒フレーム失敗経路 (検出 → リトライ → 失敗伝搬) を再現する。
        /// 製品経路では常に null (呼び出しごとのオーバーヘッドは null チェックのみ)。
        /// </summary>
        internal static Func<Color32[], Color32[]> TileReadbackHook;

        /// <summary>
        /// レイアウトを引数で受ける実体。製品経路は <see cref="StillLayout"/> の結果を渡し、
        /// 等価性テストは辺長上限を強制的に絞ったレイアウトを注入して
        /// 多タイル描画と単一パス描画を同一フローで比較する。
        /// </summary>
        internal static byte[] RenderStill(
            PreviewRenderUtility preview, ViewSpec view, TileLayout layout,
            Func<bool> checkCancel, string shotLabel)
        {
            if (layout.Factor < layout.RequestedFactor)
            {
                Debug.LogWarning(
                    $"[AvatarSetupTool] SSAA 倍率を要求値 {layout.RequestedFactor} から {layout.Factor} に下げました"
                    + $" ({view.StillWidth}x{view.StillHeight}、レンダ辺長上限が極端に小さい環境のため)。");
            }

            var width = view.StillWidth;
            var height = view.StillHeight;
            var factor = layout.Factor;
            var result = new byte[width * height * 3];

            // タイル矩形 (出力 px) → カメラ矩形 (orthoSize・中心座標) の換算は double で計算し、
            // カメラへ設定する直前に float 化する。端の剰余タイルでもピクセル境界に正確に一致させる
            var worldPerPixel = 2.0 * view.OrthoSize / height;

            for (var ty = 0; ty < layout.TilesY; ty++)
            {
                for (var tx = 0; tx < layout.TilesX; tx++)
                {
                    if (checkCancel != null && checkCancel())
                    {
                        throw new OperationCanceledException();
                    }

                    var rect = layout.GetTile(tx, ty);
                    var tileOrtho = view.OrthoSize * (double)rect.Height / height;
                    var tileCenter = new Vector3(
                        (float)(view.Center.x + (rect.X + rect.Width * 0.5 - width * 0.5) * worldPerPixel),
                        (float)(view.Center.y + (rect.Y + rect.Height * 0.5 - height * 0.5) * worldPerPixel),
                        view.Center.z);

                    Color32[] RenderTilePixels()
                    {
                        var texture = RenderView(preview, tileCenter, (float)tileOrtho, view.DepthExtent,
                            rect.Width * factor, rect.Height * factor);
                        var tilePixels = texture.GetPixels32();
                        Object.DestroyImmediate(texture);
                        return TileReadbackHook == null ? tilePixels : TileReadbackHook(tilePixels);
                    }

                    // 背景は常に不透明グレーのため全画素黒は描画失敗 (TDR / 確保失敗など)。
                    // 合成前に検査し、同一タイルを同一プレビューで 1 回だけ再描画・再検査する
                    var pixels = RenderTilePixels();
                    if (IsAllBlack(pixels))
                    {
                        Debug.LogWarning(
                            $"[AvatarSetupTool] 黒フレームを検出したためタイルを再描画します: {shotLabel}"
                            + $" タイル ({tx}, {ty}) / {layout.TilesX}x{layout.TilesY}");
                        pixels = RenderTilePixels();
                        if (IsAllBlack(pixels))
                        {
                            throw new CaptureRenderFailedException(
                                $"レンダリングに失敗しました (リトライ後も全画素が黒のままです): {shotLabel}、"
                                + $"出力解像度 {width}x{height}、"
                                + $"SSAA 要求 x{layout.RequestedFactor} / 適用 x{factor}、"
                                + $"タイル ({tx}, {ty}) / {layout.TilesX}x{layout.TilesY}、"
                                + $"タイルレンダサイズ {rect.Width * factor}x{rect.Height * factor}、"
                                + $"maxTextureSize={SystemInfo.maxTextureSize}、"
                                + $"graphicsMemorySize={SystemInfo.graphicsMemorySize}MB。"
                                + "GPU ドライバの応答停止 (TDR) や VRAM 不足が原因の可能性があります。");
                        }
                    }

                    DownscaleIntoRgb24(pixels, rect.Width * factor, factor,
                        result, width, rect.X, rect.Y, rect.Width, rect.Height);
                }
            }

            return result;
        }

        /// <summary>
        /// 全画素が RGB=(0,0,0) なら true (アルファ無視)。描画失敗 (黒フレーム) の判定に使う。
        /// 背景は常に不透明グレーのため、正常フレームに全画素黒はあり得ない。
        /// 非黒画素の発見で早期終了する (正常系はほぼ先頭で終了する)。
        /// </summary>
        internal static bool IsAllBlack(Color32[] pixels)
        {
            for (var i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                if (p.r != 0 || p.g != 0 || p.b != 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// source (ボトムアップ行順) をボックス平均で 1/factor に縮小し、dest の指定位置へ書き込む。
        /// </summary>
        internal static void DownscaleInto(
            Color32[] source, int sourceWidth, int factor,
            Color32[] dest, int destStride, int destX, int destY, int blockWidth, int blockHeight)
        {
            var samples = factor * factor;
            for (var y = 0; y < blockHeight; y++)
            {
                for (var x = 0; x < blockWidth; x++)
                {
                    var r = 0;
                    var g = 0;
                    var b = 0;
                    for (var dy = 0; dy < factor; dy++)
                    {
                        var rowStart = (y * factor + dy) * sourceWidth + x * factor;
                        for (var dx = 0; dx < factor; dx++)
                        {
                            var p = source[rowStart + dx];
                            r += p.r;
                            g += p.g;
                            b += p.b;
                        }
                    }

                    dest[(destY + y) * destStride + destX + x] = new Color32(
                        (byte)((r + samples / 2) / samples),
                        (byte)((g + samples / 2) / samples),
                        (byte)((b + samples / 2) / samples),
                        255);
                }
            }
        }

        /// <summary>
        /// キャプチャ画像をアニメーション解像度へボックス平均で縮小する (スーパーサンプリングを兼ねる)。
        /// source は下端の行から始まる (ボトムアップ)。GIF はトップダウンの行順が
        /// 必要なため topDown 指定で上下反転し、MP4 (SetPixels32) はそのままの行順で返す。
        /// </summary>
        internal static Color32[] Downscale(
            Color32[] source, int sourceWidth, int destWidth, int destHeight, bool topDown)
        {
            var factor = sourceWidth / destWidth;
            var result = new Color32[destWidth * destHeight];
            DownscaleInto(source, sourceWidth, factor, result, destWidth, 0, 0, destWidth, destHeight);
            if (topDown)
            {
                var row = new Color32[destWidth];
                for (var y = 0; y < destHeight / 2; y++)
                {
                    var top = y * destWidth;
                    var bottom = (destHeight - 1 - y) * destWidth;
                    Array.Copy(result, top, row, 0, destWidth);
                    Array.Copy(result, bottom, result, top, destWidth);
                    Array.Copy(row, 0, result, bottom, destWidth);
                }
            }

            return result;
        }

        /// <summary>
        /// source (Color32[]、ボトムアップ行順のタイル読み戻し) をボックス平均で 1/factor に縮小し、
        /// dest (RGB24・3 bytes/px の静止画合成バッファ) の出力矩形
        /// (destX, destY, blockWidth, blockHeight) へ書き込む。destStride は dest の行幅 (px)。
        /// 丸めは <see cref="DownscaleInto"/> と同一 (samples/2 加算の四捨五入) で、
        /// タイル分割合成の結果は全域を一括縮小した結果とチャネル値が一致する。
        /// EncodeArrayToPNG はバッファをボトムアップ行順で解釈する (PngEncodeTests で確定。
        /// design.md の top-down 推定は反証済み) ため、合成バッファもボトムアップとし、
        /// 読み戻しと同じ行順のまま行反転なしで書き込む。
        /// </summary>
        internal static void DownscaleIntoRgb24(
            Color32[] source, int sourceWidth, int factor,
            byte[] dest, int destStride, int destX, int destY, int blockWidth, int blockHeight)
        {
            var samples = factor * factor;
            for (var y = 0; y < blockHeight; y++)
            {
                for (var x = 0; x < blockWidth; x++)
                {
                    var r = 0;
                    var g = 0;
                    var b = 0;
                    for (var dy = 0; dy < factor; dy++)
                    {
                        var rowStart = (y * factor + dy) * sourceWidth + x * factor;
                        for (var dx = 0; dx < factor; dx++)
                        {
                            var p = source[rowStart + dx];
                            r += p.r;
                            g += p.g;
                            b += p.b;
                        }
                    }

                    var offset = ((destY + y) * destStride + destX + x) * 3;
                    dest[offset] = (byte)((r + samples / 2) / samples);
                    dest[offset + 1] = (byte)((g + samples / 2) / samples);
                    dest[offset + 2] = (byte)((b + samples / 2) / samples);
                }
            }
        }

        private static Texture2D RenderView(
            PreviewRenderUtility preview, Vector3 center, float orthoSize, float depthExtent,
            int imageWidth, int imageHeight)
        {
            var camera = preview.camera;
            var distance = depthExtent + 1f;
            camera.orthographicSize = orthoSize;
            camera.aspect = imageWidth / (float)imageHeight;
            camera.transform.SetPositionAndRotation(center + Vector3.back * distance, Quaternion.identity);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = distance + depthExtent + 1f;

            preview.BeginStaticPreview(new Rect(0f, 0f, imageWidth, imageHeight));
            preview.Render(true);
            return preview.EndStaticPreview();
        }
    }
}
