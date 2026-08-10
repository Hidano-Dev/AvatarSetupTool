using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor.Tests
{
    /// <summary>カタログ収集テスト用の最小チェック定義です。トップレベル型でないと t: 検索の索引に載らないため独立ファイルで定義します。</summary>
    internal sealed class CatalogTestDefinition : AvatarCheckDefinition
    {
        public override CheckEvaluation Evaluate(CheckContext context)
        {
            return CheckEvaluation.Pass();
        }
    }
}
