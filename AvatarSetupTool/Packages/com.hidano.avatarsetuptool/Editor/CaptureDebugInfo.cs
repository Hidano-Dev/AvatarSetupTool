using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Hidano.AvatarSetupTool.Editor
{
    /// <summary>
    /// キャプチャのデバッグ情報 (モデルの出所) を収集し、出力フォルダの md ファイルと
    /// 各 PNG の iTXt メタデータへ記録する。
    /// - 撮影対象のアセットパス (シーン上のオブジェクトは元プレハブをたどる)
    /// - Prefab の場合は git の直近コミット (日時・作者・メッセージ)
    /// - Unity プロジェクト名 / Unity バージョンとレンダーパイプライン
    /// - git のブランチと origin URL / 撮影に使った設定
    /// - ターゲットごとの元 FBX (配下の全 Renderer のメッシュの多数決で特定) と
    ///   そのヘッダメタデータ (いつ・どのツール・どのファイルからエクスポートされたか)、
    ///   SHA-256 ハッシュ、描画物の規模 (三角形/ボーン/BlendShape/マテリアル/シェーダ)
    /// 取れない項目は黙って省略し、収集の失敗で撮影自体を止めない。
    /// </summary>
    internal static class CaptureDebugInfo
    {
        private const int MaxValueLength = 120;

        /// <summary>
        /// 全ターゲット分のデバッグ情報を収集して md ファイルへ書き出し、
        /// 各 PNG の iTXt へ埋め込むターゲットごとのテキストを返す。
        /// md の書き込みに失敗しても警告ログのみで撮影は続行する。
        /// </summary>
        public static string[] CollectAndWriteMarkdown(
            string mdPath, GameObject source, string modelName, Animator[] targets, DateTime timestamp,
            CaptureSettings settings)
        {
            var sourceLines = CollectSourceLines(source);
            sourceLines.Add(UnityProjectLine());
            sourceLines.Add(UnityVersionLine());
            sourceLines.AddRange(GitContextLines(source));
            sourceLines.Add(SettingsLine(settings));
            var capturedLine = CapturedLine(timestamp);

            var texts = new string[targets.Length];
            var sections = new List<(string Name, List<string> Lines)>();
            for (var t = 0; t < targets.Length; t++)
            {
                var fbxLines = CollectFbxLines(targets[t]);
                fbxLines.AddRange(CollectStatsLines(targets[t]));
                sections.Add((targets[t].gameObject.name, fbxLines));
                var all = new List<string>(sourceLines);
                all.AddRange(fbxLines);
                all.Add(capturedLine);
                texts[t] = string.Join("\n", all);
            }

            try
            {
                WriteMarkdown(mdPath, modelName, sourceLines, sections, capturedLine);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AvatarSetupTool] デバッグ情報の md 書き出しに失敗しました: {e.Message}");
            }

            return texts;
        }

        private static void WriteMarkdown(
            string path, string modelName, List<string> sourceLines,
            List<(string Name, List<string> Lines)> sections, string capturedLine)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"# Capture Debug Info: {modelName}");
            sb.AppendLine();
            foreach (var line in sourceLines)
            {
                sb.AppendLine("- " + line);
            }

            sb.AppendLine("- " + capturedLine);
            foreach (var (name, lines) in sections)
            {
                sb.AppendLine();
                sb.AppendLine("## " + name);
                sb.AppendLine();
                foreach (var line in lines)
                {
                    sb.AppendLine("- " + line);
                }
            }

            File.WriteAllText(path, sb.ToString());
        }

        /// <summary>Unity プロジェクト名 (プロジェクトフォルダ名。productName が異なる場合は併記)。</summary>
        public static string UnityProjectLine()
        {
            var projectDir = Path.GetFileName(Path.GetDirectoryName(Application.dataPath));
            var product = PlayerSettings.productName;
            return "Unity project: " + (string.IsNullOrEmpty(product) || product == projectDir
                ? projectDir
                : $"{projectDir} ({product})");
        }

        /// <summary>Unity のバージョンとレンダーパイプライン。</summary>
        private static string UnityVersionLine()
        {
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            string rp;
            if (pipeline == null)
            {
                rp = "Built-in RP";
            }
            else
            {
                var typeName = pipeline.GetType().Name;
                rp = typeName.Contains("Universal") ? "URP"
                    : typeName.Contains("HDRenderPipeline") ? "HDRP"
                    : typeName;
            }

            return $"Unity: {Application.unityVersion} ({rp})";
        }

        /// <summary>
        /// 撮影対象が属する git リポジトリのブランチ名と origin の URL。
        /// アセットパスが無い (シーン上のみの) 対象は Unity プロジェクトのリポジトリを見る。
        /// リポジトリ外なら空を返す。
        /// </summary>
        private static List<string> GitContextLines(GameObject source)
        {
            var lines = new List<string>();
            try
            {
                var assetPath = AvatarSourceAssetResolver.FindAssetPath(source);
                var directory = string.IsNullOrEmpty(assetPath)
                    ? Path.GetDirectoryName(Application.dataPath)
                    : Path.GetDirectoryName(Path.GetFullPath(assetPath));
                var branch = RunGit(directory, "rev-parse --abbrev-ref HEAD")?.Trim();
                if (string.IsNullOrEmpty(branch))
                {
                    return lines;
                }

                var remote = RunGit(directory, "remote get-url origin")?.Trim();
                lines.Add("Git: " + branch
                    + (string.IsNullOrEmpty(remote) ? string.Empty : $" (origin: {remote})"));
            }
            catch (Exception)
            {
                // git が無い場合などは項目ごと省略
            }

            return lines;
        }

        /// <summary>撮影に使った設定 (解像度・SSAA 倍率・出力形式・撮影範囲)。</summary>
        private static string SettingsLine(CaptureSettings settings)
        {
            var size = settings.NormalizedImageSize;
            var ssaa = size <= 2048 ? 4 : 2;
            var parts = new List<string>(2);
            if (settings.exportStillImages)
            {
                parts.Add($"PNG {size}px (SSAA x{ssaa})");
            }

            switch (settings.VideoFormat)
            {
                case CaptureVideoFormat.Mp4:
                    parts.Add($"MP4 {settings.NormalizedVideoSize}px ({settings.SecondsPerRotation:0.#}s/rot)");
                    break;
                case CaptureVideoFormat.Gif:
                    parts.Add($"GIF {settings.NormalizedVideoSize}px");
                    break;
                case CaptureVideoFormat.ProRes422:
                    parts.Add($"ProRes 422 {settings.NormalizedVideoSize}px ({settings.SecondsPerRotation:0.#}s/rot)");
                    break;
            }

            if (parts.Count == 0)
            {
                // デバッグ情報単体の書き出し (静止画・動画とも無効)
                return "Capture settings: debug info only";
            }

            var view = settings.viewMode == CaptureViewMode.FullOnly ? "full"
                : settings.viewMode == CaptureViewMode.FaceOnly ? "BS"
                : "full+BS";
            return $"Capture settings: {string.Join(" + ", parts)}, view {view}";
        }

        /// <summary>
        /// ターゲット配下の描画物の規模 (メッシュ / 三角形 / ボーン / BlendShape) と
        /// マテリアル数・使用シェーダ一覧。重さの変化や見た目差の切り分け用。
        /// 三角形数などは Renderer ごとの合計 (同じメッシュを複数の Renderer が
        /// 使っていれば、実際に描画される回数ぶん数える)。
        /// </summary>
        public static List<string> CollectStatsLines(Animator animator)
        {
            var lines = new List<string>();
            try
            {
                long triangles = 0;
                var meshCount = 0;
                var blendShapes = 0;
                var bones = new HashSet<Transform>();
                var materialCount = 0;
                var shaders = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var renderer in animator.GetComponentsInChildren<Renderer>(true))
                {
                    var mesh = MeshOf(renderer);
                    if (mesh != null)
                    {
                        meshCount++;
                        for (var i = 0; i < mesh.subMeshCount; i++)
                        {
                            triangles += (long)mesh.GetIndexCount(i) / 3;
                        }

                        blendShapes += mesh.blendShapeCount;
                    }

                    if (renderer is SkinnedMeshRenderer skinned)
                    {
                        foreach (var bone in skinned.bones)
                        {
                            if (bone != null)
                            {
                                bones.Add(bone);
                            }
                        }
                    }

                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null)
                        {
                            continue;
                        }

                        materialCount++;
                        if (material.shader != null)
                        {
                            shaders.Add(material.shader.name);
                        }
                    }
                }

                lines.Add($"Meshes: {meshCount}"
                    + $" (triangles {triangles:N0} / bones {bones.Count} / blendshapes {blendShapes})");
                lines.Add($"Materials: {materialCount}"
                    + (shaders.Count == 0
                        ? string.Empty
                        : $" (shaders: {Truncate(string.Join(", ", shaders))})"));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AvatarSetupTool] デバッグ情報 (統計) の収集に失敗しました: {e.Message}");
            }

            return lines;
        }

        private static Mesh MeshOf(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned)
            {
                return skinned.sharedMesh;
            }

            var filter = renderer.GetComponent<MeshFilter>();
            return filter == null ? null : filter.sharedMesh;
        }

        /// <summary>撮影対象そのもの (アセットパス + Prefab なら git コミット) の情報行。</summary>
        public static List<string> CollectSourceLines(GameObject source)
        {
            var lines = new List<string>();
            try
            {
                var path = AvatarSourceAssetResolver.FindAssetPath(source);
                if (string.IsNullOrEmpty(path))
                {
                    lines.Add("Source: (scene object)");
                    return lines;
                }

                lines.Add("Source: " + path);
                if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                {
                    var commit = GitLastCommit(Path.GetFullPath(path));
                    lines.Add("Prefab commit: " + (commit ?? "(no git history)"));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AvatarSetupTool] デバッグ情報 (Source) の収集に失敗しました: {e.Message}");
            }

            return lines;
        }

        /// <summary>
        /// FBX ヘッダメタデータの表示用サマリー。ウィンドウ上のデバッグ情報表示と
        /// md / iTXt の情報行 (<see cref="CollectFbxLines"/>) で共用する。
        /// 取れなかった項目は null のまま。
        /// </summary>
        internal sealed class FbxSummary
        {
            public string FbxPath;

            /// <summary>エクスポート日時の表示文字列 (エクスポート元のローカル時刻)。</summary>
            public string Exported;

            /// <summary><see cref="Exported"/> を日時として解釈できた場合の値。</summary>
            public DateTime? ExportedTime;

            /// <summary>エクスポートに使ったアプリケーション (ベンダ・名前・バージョン)。</summary>
            public string Application;

            /// <summary>エクスポート元のファイル / プロジェクトのフルパス。</summary>
            public string SourceFile;

            public string Creator;

            /// <summary>最終保存日時 (GMT)。Original と同じ場合は null。</summary>
            public string LastSavedGmt;
        }

        /// <summary>
        /// ターゲットが参照する元 FBX のヘッダメタデータを表示用サマリーとして読み取る。
        /// 元 FBX を特定できなければ null を返す。
        /// </summary>
        internal static FbxSummary ReadFbxSummary(Animator animator)
        {
            var (fbxPath, _, _) = AvatarSourceAssetResolver.FindModelAssetPath(animator);
            return fbxPath == null ? null : ReadFbxSummary(fbxPath);
        }

        /// <summary>指定した FBX アセットのヘッダメタデータを表示用サマリーとして読み取る。</summary>
        internal static FbxSummary ReadFbxSummary(string fbxPath)
        {
            var meta = FbxHeaderReader.Read(Path.GetFullPath(fbxPath));
            var exported = FormatTimeStamp(meta) ?? Get(meta, "CreationTime");
            var lastSaved = Get(meta, "LastSaved|DateTime_GMT");
            return new FbxSummary
            {
                FbxPath = fbxPath,
                Exported = exported,
                ExportedTime = ParseExportedTime(meta, exported),
                Application = JoinNonEmpty(" ",
                    Get(meta, "Original|ApplicationVendor"),
                    Get(meta, "Original|ApplicationName"),
                    Get(meta, "Original|ApplicationVersion")),
                // エクスポート元のファイル / プロジェクトのフルパス。
                // ここに含まれるユーザー名などが「誰がどの PC から」の手がかりになる
                SourceFile = Get(meta, "Original|FileName")
                    ?? Get(meta, "Original|ApplicationNativeFile")
                    ?? Get(meta, "Original|ApplicationActiveProject"),
                Creator = Get(meta, "Creator"),
                LastSavedGmt = lastSaved != null && lastSaved != Get(meta, "Original|DateTime_GMT")
                    ? lastSaved
                    : null,
            };
        }

        /// <summary>ターゲットが参照する元 FBX をたどり、そのヘッダメタデータの情報行を返す。</summary>
        public static List<string> CollectFbxLines(Animator animator)
        {
            var lines = new List<string>();
            try
            {
                var (fbxPath, meshCount, totalMeshes) = AvatarSourceAssetResolver.FindModelAssetPath(animator);
                if (fbxPath == null)
                {
                    lines.Add("FBX: (not found)");
                    return lines;
                }

                lines.Add($"FBX: {fbxPath} (meshes {meshCount}/{totalMeshes})");
                var hashLine = FileHashLine(Path.GetFullPath(fbxPath));
                if (hashLine != null)
                {
                    lines.Add(hashLine);
                }

                var summary = ReadFbxSummary(fbxPath);
                if (summary.Exported != null || summary.Application != null)
                {
                    lines.Add("FBX exported: " + JoinNonEmpty(" ",
                        summary.Exported,
                        summary.Application == null ? null : $"({summary.Application})"));
                }

                if (summary.SourceFile != null)
                {
                    lines.Add("FBX source: " + Truncate(summary.SourceFile));
                }

                if (summary.Creator != null)
                {
                    lines.Add("FBX creator: " + Truncate(summary.Creator));
                }

                if (summary.LastSavedGmt != null)
                {
                    lines.Add("FBX last saved: " + summary.LastSavedGmt + " (GMT)");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[AvatarSetupTool] デバッグ情報 (FBX) の収集に失敗しました: {e.Message}");
            }

            return lines;
        }

        /// <summary>
        /// エクスポート日時を DateTime として解釈する。バイナリ FBX は CreationTimeStamp の
        /// 各要素から、ASCII FBX は CreationTime 文字列 ("yyyy-MM-dd HH:mm:ss:fff" など) から
        /// 組み立てる。いずれもエクスポート元のローカル時刻として扱う。
        /// </summary>
        private static DateTime? ParseExportedTime(Dictionary<string, string> meta, string exported)
        {
            try
            {
                if (meta.TryGetValue("TimeStamp/Year", out var year)
                    && meta.TryGetValue("TimeStamp/Month", out var month)
                    && meta.TryGetValue("TimeStamp/Day", out var day))
                {
                    return new DateTime(
                        int.Parse(year), int.Parse(month), int.Parse(day),
                        meta.TryGetValue("TimeStamp/Hour", out var hour) ? int.Parse(hour) : 0,
                        meta.TryGetValue("TimeStamp/Minute", out var minute) ? int.Parse(minute) : 0,
                        meta.TryGetValue("TimeStamp/Second", out var second) ? int.Parse(second) : 0);
                }
            }
            catch (Exception)
            {
                // 範囲外の値などは文字列からの解釈へフォールバック
            }

            if (exported == null)
            {
                return null;
            }

            if (DateTime.TryParseExact(
                exported, "yyyy-MM-dd HH:mm:ss:fff", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var exact))
            {
                return exact;
            }

            return DateTime.TryParse(
                exported, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var parsed)
                ? parsed
                : (DateTime?)null;
        }

        /// <summary>撮影そのものの情報行 (いつ・誰が・どの PC で・どのバージョンで撮ったか)。</summary>
        public static string CapturedLine(DateTime timestamp)
        {
            var version = UnityEditor.PackageManager.PackageInfo
                .FindForAssembly(typeof(CaptureDebugInfo).Assembly)?.version;
            return $"Captured: {timestamp:yyyy-MM-dd HH:mm:ss}"
                + $" by {Environment.UserName}@{Environment.MachineName}"
                + $" (AvatarSetupTool {version ?? "?"})";
        }

        /// <summary>
        /// 撮影対象のアセットパス。シーン上のオブジェクトはプレハブ元 (最内の原本) をたどる。
        /// </summary>

        /// <summary>
        /// ターゲットが参照する元モデルアセット (FBX 等、ModelImporter で読まれたもの) のパス。
        /// 配下の全 Renderer が使うメッシュのアセットファイルを数え、最も多くのメッシュを
        /// 保有するモデルアセットを元 FBX とみなす (衣装などの追加 FBX が混ざっていても、
        /// 本体のメッシュ数が最多のものが選ばれる)。あわせて採用したアセットのメッシュ数と
        /// 配下の総メッシュ数も返す。
        /// </summary>

        /// <summary>
        /// アセットの直近コミットを "日時  ハッシュ  メッセージ  (作者)" 形式で返す。
        /// 未コミットの変更があれば [+uncommitted] を付ける。git が無い / リポジトリ外なら null。
        /// </summary>
        private static string GitLastCommit(string fullPath)
        {
            try
            {
                var directory = Path.GetDirectoryName(fullPath);
                var fileName = Path.GetFileName(fullPath);
                var log = RunGit(directory, $"log -1 --format=%ci%x09%h%x09%an%x09%s -- \"{fileName}\"");
                if (string.IsNullOrWhiteSpace(log))
                {
                    return null;
                }

                var parts = log.Trim().Split('\t');
                var commit = parts.Length >= 4
                    ? $"{parts[0]}  {parts[1]}  {Truncate(parts[3])}  ({parts[2]})"
                    : log.Trim();

                var status = RunGit(directory, $"status --porcelain -- \"{fileName}\"");
                if (!string.IsNullOrWhiteSpace(status))
                {
                    commit += "  [+uncommitted]";
                }

                return commit;
            }
            catch (Exception)
            {
                return null; // git が PATH に無いなど
            }
        }

        private static string RunGit(string workingDirectory, string arguments)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            using (var process = System.Diagnostics.Process.Start(startInfo))
            {
                var output = process.StandardOutput.ReadToEnd();
                process.StandardError.ReadToEnd();
                if (!process.WaitForExit(5000))
                {
                    process.Kill();
                    return null;
                }

                return process.ExitCode == 0 ? output : null;
            }
        }

        /// <summary>
        /// ファイルの SHA-256 ハッシュとサイズ。「この画像はどの FBX から作られたか」を
        /// パス表記よりも厳密に照合するための同一性情報。読めなければ null。
        /// </summary>
        private static string FileHashLine(string fullPath)
        {
            try
            {
                long size;
                byte[] hash;
                using (var stream = new FileStream(
                    fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    size = stream.Length;
                    hash = sha.ComputeHash(stream);
                }

                var hex = BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
                return $"FBX SHA-256: {hex} ({size:N0} bytes)";
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>バイナリ FBX の CreationTimeStamp (エクスポート元のローカル時刻) を整形する。</summary>
        private static string FormatTimeStamp(Dictionary<string, string> meta)
        {
            if (!meta.TryGetValue("TimeStamp/Year", out var year)
                || !meta.TryGetValue("TimeStamp/Month", out var month)
                || !meta.TryGetValue("TimeStamp/Day", out var day))
            {
                return null;
            }

            var time = meta.TryGetValue("TimeStamp/Hour", out var hour)
                && meta.TryGetValue("TimeStamp/Minute", out var minute)
                ? $" {int.Parse(hour):D2}:{int.Parse(minute):D2}"
                    + (meta.TryGetValue("TimeStamp/Second", out var second)
                        ? $":{int.Parse(second):D2}"
                        : string.Empty)
                : string.Empty;
            return $"{int.Parse(year):D4}-{int.Parse(month):D2}-{int.Parse(day):D2}{time}";
        }

        private static string Get(Dictionary<string, string> meta, string key)
        {
            return meta.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                ? value
                : null;
        }

        private static string JoinNonEmpty(string separator, params string[] values)
        {
            var parts = new List<string>();
            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    parts.Add(value);
                }
            }

            return parts.Count == 0 ? null : string.Join(separator, parts);
        }

        private static string Truncate(string value)
        {
            return value.Length <= MaxValueLength ? value : value.Substring(0, MaxValueLength) + "…";
        }
    }
}
