using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GitDiffInspect.Core
{
    /// <summary>
    /// unified diff 解析：hunk 行号跟踪、增删行、二进制占位、\ No newline 标记。
    /// 输入为 `git diff --no-ext-diff --no-color -U3 A B -- path` 的 stdout。
    /// </summary>
    public static class DiffParser
    {
        private static readonly Regex HunkRegex =
            new Regex(@"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@", RegexOptions.Compiled);

        public static DiffDocument Parse(string text)
        {
            var doc = new DiffDocument();
            if (string.IsNullOrEmpty(text)) return doc;

            string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            int oldNext = 0;
            int newNext = 0;
            bool inBody = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0 && i == lines.Length - 1) break; // 末尾空行

                if (line.StartsWith("diff --git ", StringComparison.Ordinal))
                {
                    inBody = false;
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Meta, Text = line });
                    continue;
                }

                if (line.StartsWith("Binary files ", StringComparison.Ordinal) &&
                    line.IndexOf("differ", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    doc.IsBinary = true;
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Meta, Text = line });
                    continue;
                }

                if (line.StartsWith("--- ", StringComparison.Ordinal))
                {
                    doc.OldPath = ExtractPath(line.Substring(4));
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Meta, Text = line });
                    continue;
                }

                if (line.StartsWith("+++ ", StringComparison.Ordinal))
                {
                    doc.NewPath = ExtractPath(line.Substring(4));
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Meta, Text = line });
                    continue;
                }

                Match m = HunkRegex.Match(line);
                if (m.Success)
                {
                    inBody = true;
                    oldNext = ParseInt(m.Groups[1].Value);
                    newNext = ParseInt(m.Groups[3].Value);
                    doc.HunkIndexes.Add(doc.Lines.Count);
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Hunk, Text = line });
                    continue;
                }

                if (!inBody)
                {
                    // index/mode/rename 等头部元信息
                    if (line.Length > 0)
                        doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Meta, Text = line });
                    continue;
                }

                if (line.StartsWith("\\ ", StringComparison.Ordinal))
                {
                    doc.Lines.Add(new DiffLine
                    {
                        Kind = DiffLineKind.NoNewline,
                        Text = line + (line.Contains("newline") ? "（无结尾换行符）" : string.Empty)
                    });
                    continue;
                }

                if (line.StartsWith("+", StringComparison.Ordinal))
                {
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Add, OldNo = 0, NewNo = newNext++, Text = line.Substring(1) });
                    doc.Added++;
                    continue;
                }

                if (line.StartsWith("-", StringComparison.Ordinal))
                {
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Del, OldNo = oldNext++, NewNo = 0, Text = line.Substring(1) });
                    doc.Deleted++;
                    continue;
                }

                if (line.StartsWith(" ", StringComparison.Ordinal))
                {
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Context, OldNo = oldNext++, NewNo = newNext++, Text = line.Substring(1) });
                    continue;
                }

                // 空上下文行（行首空格被 git 输出保留，但防御空行）
                if (line.Length == 0)
                {
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Context, OldNo = oldNext++, NewNo = newNext++, Text = string.Empty });
                }
                else
                {
                    doc.Lines.Add(new DiffLine { Kind = DiffLineKind.Meta, Text = line });
                }
            }

            return doc;
        }

        /// <summary>原始 diff 头：git diff 的机械输出，不含文件语义，左右对比视图不显示。</summary>
        private static bool IsRawDiffHeader(string text)
        {
            return text != null && (
                text.StartsWith("diff --git ", StringComparison.Ordinal) ||
                text.StartsWith("index ", StringComparison.Ordinal) ||
                text.StartsWith("--- ", StringComparison.Ordinal) ||
                text.StartsWith("+++ ", StringComparison.Ordinal));
        }

        /// <summary>
        /// 把 unified diff 行序列加工成左右对比视图的配对行模型。
        /// hunk 内连续删除块与连续新增块按出现顺序逐一配对成 Modified 行，
        /// 多余的一侧落为 OnlyA / OnlyB；上下文、hunk 头、NoNewline 原样传递。
        /// 原始 diff 头（diff --git / index / --- / +++）不进入左右视图——列头已标明两侧来源；
        /// 有语义的说明行（new file mode / deleted file mode / rename / Binary files）保留为全宽元信息行。
        /// </summary>
        public static List<DiffPair> BuildPairs(DiffDocument doc)
        {
            var pairs = new List<DiffPair>();
            if (doc == null) return pairs;

            int i = 0;
            while (i < doc.Lines.Count)
            {
                DiffLine line = doc.Lines[i];
                switch (line.Kind)
                {
                    case DiffLineKind.Meta:
                        if (!IsRawDiffHeader(line.Text))
                            pairs.Add(new DiffPair { Kind = DiffPairKind.Meta, OldText = line.Text, SourceLineIndex = i });
                        i++;
                        break;
                    case DiffLineKind.Hunk:
                        pairs.Add(new DiffPair { Kind = DiffPairKind.Hunk, OldText = line.Text, SourceLineIndex = i });
                        i++;
                        break;
                    case DiffLineKind.NoNewline:
                        pairs.Add(new DiffPair { Kind = DiffPairKind.NoNewline, OldText = line.Text, SourceLineIndex = i });
                        i++;
                        break;
                    case DiffLineKind.Context:
                        pairs.Add(new DiffPair
                        {
                            Kind = DiffPairKind.Context,
                            OldNo = line.OldNo,
                            NewNo = line.NewNo,
                            OldText = line.Text,
                            NewText = line.Text,
                            SourceLineIndex = i
                        });
                        i++;
                        break;
                    case DiffLineKind.Del:
                    case DiffLineKind.Add:
                    {
                        int delStart = i;
                        while (i < doc.Lines.Count && doc.Lines[i].Kind == DiffLineKind.Del) i++;
                        int addStart = i;
                        while (i < doc.Lines.Count && doc.Lines[i].Kind == DiffLineKind.Add) i++;
                        int delCount = addStart - delStart;
                        int addCount = i - addStart;
                        int n = Math.Min(delCount, addCount);
                        for (int t = 0; t < n; t++)
                        {
                            DiffLine dl = doc.Lines[delStart + t];
                            DiffLine al = doc.Lines[addStart + t];
                            pairs.Add(new DiffPair
                            {
                                Kind = DiffPairKind.Modified,
                                OldNo = dl.OldNo,
                                NewNo = al.NewNo,
                                OldText = dl.Text,
                                NewText = al.Text,
                                SourceLineIndex = delStart + t
                            });
                        }
                        for (int t = n; t < delCount; t++)
                        {
                            DiffLine dl = doc.Lines[delStart + t];
                            pairs.Add(new DiffPair
                            {
                                Kind = DiffPairKind.OnlyA,
                                OldNo = dl.OldNo,
                                OldText = dl.Text,
                                SourceLineIndex = delStart + t
                            });
                        }
                        for (int t = n; t < addCount; t++)
                        {
                            DiffLine al = doc.Lines[addStart + t];
                            pairs.Add(new DiffPair
                            {
                                Kind = DiffPairKind.OnlyB,
                                NewNo = al.NewNo,
                                NewText = al.Text,
                                SourceLineIndex = addStart + t
                            });
                        }
                        break;
                    }
                    default:
                        i++;
                        break;
                }
            }
            return pairs;
        }

        private static string ExtractPath(string value)
        {
            string p = value ?? string.Empty;
            int tab = p.IndexOf('\t');
            if (tab >= 0) p = p.Substring(0, tab);
            if (p == "/dev/null") return "(不存在)";
            if (p.StartsWith("a/", StringComparison.Ordinal) || p.StartsWith("b/", StringComparison.Ordinal))
                p = p.Substring(2);
            return p;
        }

        private static int ParseInt(string value)
        {
            int n;
            return int.TryParse(value, out n) ? n : 0;
        }
    }
}
