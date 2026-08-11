using System;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    internal static class CheckStatusUi
    {
        public static string GetStatusLabel(CheckStatus status, CheckSeverity severity)
        {
            switch (status)
            {
                case CheckStatus.Passed:
                    return "合格";
                case CheckStatus.Error:
                    return "エラー";
                case CheckStatus.Failed:
                    return severity == CheckSeverity.Required ? "不合格" : "要確認";
                default:
                    throw new ArgumentOutOfRangeException(nameof(status), status, "未知のチェック状態です。");
            }
        }

        /// <summary>
        /// 結果行のドット色。合格は緑で完了を示し、失敗は重要度の色 (必須=赤 / 推奨=黄 / 情報=灰)、
        /// エラーは必須と同じ赤を返す。
        /// </summary>
        public static Color GetStatusColor(CheckStatus status, CheckSeverity severity)
        {
            switch (status)
            {
                case CheckStatus.Passed:
                    return PassedColor;
                case CheckStatus.Error:
                    return CheckSeverityUi.GetColor(CheckSeverity.Required);
                case CheckStatus.Failed:
                    return CheckSeverityUi.GetColor(severity);
                default:
                    throw new ArgumentOutOfRangeException(nameof(status), status, "未知のチェック状態です。");
            }
        }

        private static Color PassedColor
        {
            get
            {
                Color color;
                if (!ColorUtility.TryParseHtmlString("#3FB950", out color))
                {
                    throw new InvalidOperationException("合格の表示色を解析できません。");
                }

                return color;
            }
        }
    }
}
