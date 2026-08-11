using System;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>キャプチャの出力形式。EditorPrefs に int で保存されるため既存値の順序は変えないこと。</summary>
    public enum CaptureOutputFormat
    {
        ImagesOnly,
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

        public CaptureOutputFormat format = CaptureOutputFormat.ImagesOnly;

        public CaptureViewMode viewMode = CaptureViewMode.Both;

        public const int AllDirectionsMask = 0xFF;

        /// <summary>全身の方向選択。bit i は Directions 配列の i 番目 (000, 045, …, 315) に対応する。</summary>
        public int fullDirectionMask = AllDirectionsMask;

        /// <summary>顔アップの方向選択。bit i は Directions 配列の i 番目 (000, 045, …, 315) に対応する。</summary>
        public int faceDirectionMask = AllDirectionsMask;

        /// <summary>PNG の高さ (px)。幅はモデルのアスペクト比に応じて自動で広がる。</summary>
        public int imageSize = 2048;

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
        /// </summary>
        public bool includeDebugInfo;

        public bool CaptureFull => (fullDirectionMask & AllDirectionsMask) != 0;

        public bool CaptureFace => (faceDirectionMask & AllDirectionsMask) != 0;

        /// <summary>撮影する構図の数 (0〜2)。</summary>
        public int ViewCount => (CaptureFull ? 1 : 0) + (CaptureFace ? 1 : 0);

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
        /// <see cref="imageSize"/> を範囲内かつ 4 の倍数に丸めた値。
        /// GIF/MP4/ProRes は PNG の 1/2 解像度で、H.264 が偶数解像度を要求するため 4 の倍数に揃える。
        /// </summary>
        public int NormalizedImageSize => Mathf.Clamp((imageSize + 2) / 4 * 4, MinImageSize, MaxImageSize);
    }
}
