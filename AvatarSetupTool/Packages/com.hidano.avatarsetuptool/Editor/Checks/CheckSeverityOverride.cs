using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>チェック項目の重要度ラベルを上書きするアセットです。</summary>
    [CreateAssetMenu(menuName = "Avatar Setup Tool/Check Severity Override")]
    public sealed class CheckSeverityOverride : ScriptableObject
    {
        [SerializeField] private string targetCheckId;
        [SerializeField] private CheckSeverity severity;

        /// <summary>重要度を上書きするチェック項目 ID です。</summary>
        public string TargetCheckId => targetCheckId;

        /// <summary>適用する上書き重要度です。</summary>
        public CheckSeverity Severity => severity;
    }
}
