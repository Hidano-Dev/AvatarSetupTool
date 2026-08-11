using System;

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
    }
}
