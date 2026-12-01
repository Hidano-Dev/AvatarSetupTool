using System;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// 動画の形式。EditorPrefs に int で保存されるため既存値の順序は変えないこと。
    /// <see cref="CaptureSettings.VideoFormat"/> は動画が無効なとき None を返す。
    /// </summary>
    public enum CaptureVideoFormat
    {
        None,
        Mp4,
        Gif,
        ProRes422,
    }

    /// <summary>撮影する構図の範囲 (全身 / 顔アップ)。</summary>
    public enum CaptureViewMode
    {
        FullOnly,
        FaceOnly,
        Both,
    }

    /// <summary>ターンテーブル動画の回転速度(1 周にかける秒数)。</summary>
    public enum RotationSpeedPreset
    {
        Seconds5,
        Seconds10,
        Seconds20,
        Custom,
    }

    /// <summary>
    /// モデルキャプチャの設定。統合チェックウィンドウの撮影セクションとロジック
    /// (<see cref="ModelCaptureService"/>) の間で受け渡す純粋なデータで、
    /// 将来 CLI から実行する場合もこのクラスを組み立てて
    /// <see cref="ModelCaptureService.Capture"/> へ渡せばよい。
    /// </summary>
    [Serializable]
    public sealed class CaptureSettings
    {
        public const int MinImageSize = 256;
        public const int MaxImageSize = 8192;
        public const string DefaultFileNamePattern = "<Target>_<View>_<Direction>_t<Take>";

        /// <summary>
        /// 旧デフォルトパターン。EditorPrefs にこの値が保存されている場合のみ
        /// 新デフォルトへ自動移行する (カスタムパターンには触らない)。
        /// </summary>
        public const string LegacyFileNamePattern = "<Target>_<Direction>";

        /// <summary>静止画 (PNG) を書き出すか。</summary>
        public bool exportStillImages = true;

        /// <summary>動画を書き出すか。形式は <see cref="videoFormat"/> で選ぶ。</summary>
        public bool exportVideo;

        /// <summary>
        /// 動画の形式。<see cref="exportVideo"/> が false の間も保持され、
        /// 再び有効にしたときに選び直さずに済む。実際の出力形式は <see cref="VideoFormat"/> を見ること。
        /// </summary>
        public CaptureVideoFormat videoFormat = CaptureVideoFormat.Mp4;

        public CaptureViewMode viewMode = CaptureViewMode.Both;

        public const int AllDirectionsMask = 0xFF;

        /// <summary>全身の方向選択。bit i は Directions 配列の i 番目 (000, 045, …, 315) に対応する。</summary>
        public int fullDirectionMask = AllDirectionsMask;

        /// <summary>顔アップの方向選択。bit i は Directions 配列の i 番目 (000, 045, …, 315) に対応する。</summary>
        public int faceDirectionMask = AllDirectionsMask;

        /// <summary>PNG の高さ (px)。幅はモデルのアスペクト比に応じて自動で広がる。</summary>
        public int imageSize = 2048;

        public const int DefaultVideoSize = 1024;

        /// <summary>
        /// 動画 (MP4 / GIF / ProRes) の高さ (px)。静止画とは独立に指定する。
        /// 幅は PNG と同じアスペクト比で自動的に広がる。
        /// </summary>
        public int videoSize = DefaultVideoSize;

        public RotationSpeedPreset rotationSpeed = RotationSpeedPreset.Seconds10;

        /// <summary><see cref="rotationSpeed"/> が Custom のときの 1 周あたりの秒数。</summary>
        public float customSecondsPerRotation = 10f;

        /// <summary>出力ファイル名のパターン。<see cref="CaptureFileName.Wildcards"/> を使用可能。</summary>
        public string fileNamePattern = DefaultFileNamePattern;

        public string outputRoot = string.Empty;

        /// <summary>ファイル名の &lt;Take&gt; に使う連番。撮影が成功するたびに +1 される。</summary>
        public int take = 1;

        /// <summary>
        /// 出所デバッグ情報 (元 FBX のエクスポート情報や Prefab の git コミットなど) を
        /// 出力フォルダの debug_info.md へ書き出し、PNG のメタデータ (iTXt) にも埋め込む。
        /// 静止画・動画と同列の出力グループで、これだけを有効にして単体で書き出すこともできる。
        /// </summary>
        public bool includeDebugInfo;

        /// <summary>実際に出力する動画の形式 (動画が無効なら None)。</summary>
        public CaptureVideoFormat VideoFormat => exportVideo ? videoFormat : CaptureVideoFormat.None;

        /// <summary>動画 (MP4 / GIF / ProRes) を出力するか。</summary>
        public bool CaptureVideo => VideoFormat != CaptureVideoFormat.None;

        public bool CaptureFull => (fullDirectionMask & AllDirectionsMask) != 0;

        public bool CaptureFace => (faceDirectionMask & AllDirectionsMask) != 0;

        /// <summary>撮影する構図の数 (0〜2)。</summary>
        public int ViewCount => (CaptureFull ? 1 : 0) + (CaptureFace ? 1 : 0);

        /// <summary>
        /// 顔アップの方向選択だけを外した複製を返す。首ボーンが無い対象 (プロップなど) で
        /// 全身だけを撮るための、ターゲット単位の実効設定に使う。元の設定は変更しない。
        /// </summary>
        internal CaptureSettings WithoutFace()
        {
            var copy = (CaptureSettings)MemberwiseClone();
            copy.faceDirectionMask = 0;
            return copy;
        }

        /// <summary>指定ビューで選択されている方向数。</summary>
        public int SelectedDirectionCount(bool face)
        {
            var mask = (face ? faceDirectionMask : fullDirectionMask) & AllDirectionsMask;
            var count = 0;
            for (var i = 0; i < 8; i++)
            {
                count += (mask >> i) & 1;
            }
            return count;
        }

        /// <summary>指定ビューの方向が選択されているか。方向 index は Directions 配列順 (000〜315)。</summary>
        public bool IsDirectionSelected(bool face, int index)
        {
            return index >= 0 && index < 8
                && (((face ? faceDirectionMask : fullDirectionMask) & (1 << index)) != 0);
        }

        public float SecondsPerRotation => rotationSpeed switch
        {
            RotationSpeedPreset.Seconds5 => 5f,
            RotationSpeedPreset.Seconds10 => 10f,
            RotationSpeedPreset.Seconds20 => 20f,
            _ => Mathf.Clamp(customSecondsPerRotation, 1f, 300f),
        };

        /// <summary>
        /// 解像度を範囲内かつ 4 の倍数に丸める。H.264 が偶数解像度を要求するため 4 の倍数に揃え、
        /// 静止画も同じ丸め方にして両者の構図 (アスペクト比) のずれを最小にする。
        /// </summary>
        public static int NormalizeSize(int size)
        {
            return Mathf.Clamp((size + 2) / 4 * 4, MinImageSize, MaxImageSize);
        }

        /// <summary><see cref="imageSize"/> を丸めた実際の撮影解像度。</summary>
        public int NormalizedImageSize => NormalizeSize(imageSize);

        /// <summary><see cref="videoSize"/> を丸めた実際の動画解像度。</summary>
        public int NormalizedVideoSize => NormalizeSize(videoSize);
    }
}
