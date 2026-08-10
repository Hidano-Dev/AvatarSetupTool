using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>チェック指摘の重要度を表します。</summary>
    public enum CheckSeverity
    {
        /// <summary>修正が必須の指摘です。</summary>
        Required,

        /// <summary>修正を推奨する指摘です。</summary>
        Recommended,

        /// <summary>利用者への情報です。</summary>
        Info
    }

    /// <summary>重要度をエディター UI 用の色へ変換する内部ヘルパーです。</summary>
    internal static class CheckSeverityUi
    {
        public static Color GetColor(CheckSeverity severity)
        {
            switch (severity)
            {
                case CheckSeverity.Required:
                    return ParseColor("#E5534B");
                case CheckSeverity.Recommended:
                    return ParseColor("#D4A72C");
                case CheckSeverity.Info:
                    return ParseColor("#8B949E");
                default:
                    throw new System.ArgumentOutOfRangeException(nameof(severity), severity, "未知の重要度です。");
            }
        }

        private static Color ParseColor(string html)
        {
            Color color;
            if (!ColorUtility.TryParseHtmlString(html, out color))
            {
                throw new System.InvalidOperationException("重要度の表示色を解析できません。");
            }

            return color;
        }
    }
}
