using System;
using System.Collections.Generic;

namespace GitDiffInspect.Core
{
    public sealed class GitResult
    {
        public int ExitCode { get; set; }
        public string StandardOutput { get; set; } = string.Empty;
        public string StandardError { get; set; } = string.Empty;
        public bool TimedOut { get; set; }
        public bool Cancelled { get; set; }

        /// <summary>
        /// 判定 stderr 是否包含致命错误行。
        /// 注意：非零退出码不一定是错误（如 cat-file -e 返回 1 表示对象不存在），
        /// 调用方应结合语义自行判定。
        /// </summary>
        public bool HasFatalError
        {
            get
            {
                if (string.IsNullOrEmpty(StandardError)) return false;
                string[] lines = StandardError.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].TrimStart();
                    if (line.StartsWith("fatal:", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
        }
    }

    public sealed class RepoInfo
    {
        public string InputPath { get; set; } = string.Empty;
        public string RootPath { get; set; } = string.Empty;
        public bool IsValid { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public sealed class BranchItem
    {
        public string Name { get; set; } = string.Empty;
        public string ShortHash { get; set; } = string.Empty;
        public override string ToString() { return Name + "  (" + ShortHash + ")"; }
    }

    public sealed class CommitItem
    {
        public string FullHash { get; set; } = string.Empty;
        public string ShortHash { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public string AuthorName { get; set; } = string.Empty;
        public string AuthorEmail { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public bool IsMerge { get; set; }
        public bool IsCommonAncestor { get; set; }

        public string MarkerText
        {
            get
            {
                if (IsCommonAncestor && IsMerge) return "共同祖先 · 合并";
                if (IsCommonAncestor) return "共同祖先";
                if (IsMerge) return "合并提交";
                return "非祖先";
            }
        }

        public string Summary
        {
            get { return ShortHash + " · " + Date + " · " + AuthorName + " · " + Subject; }
        }
    }

    public sealed class AuthorItem
    {
        public string Name { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool IsAll { get; set; }

        public string DisplayName
        {
            get { return IsAll ? "全部作者" : Name + " <" + Email + ">"; }
        }

        public override string ToString() { return DisplayName; }
    }

    public sealed class NameStatusEntry
    {
        public string Status { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string OldPath { get; set; } = string.Empty;
    }

    public sealed class FileItem
    {
        public string Path { get; set; } = string.Empty;
        public string OldPath { get; set; } = string.Empty;
        public string AState { get; set; } = string.Empty;
        public string BState { get; set; } = string.Empty;
        public string DiffState { get; set; } = string.Empty;
        public int CommitCount { get; set; }
    }

    public sealed class CompareResult
    {
        public List<FileItem> Files { get; set; } = new List<FileItem>();
        public string Warning { get; set; } = string.Empty;
    }

    public enum DiffLineKind
    {
        Meta,
        Hunk,
        Context,
        Add,
        Del,
        NoNewline
    }

    public sealed class DiffLine
    {
        public DiffLineKind Kind { get; set; }
        /// <summary>A 侧行号，0 表示该行不属于 A 侧（如新增行）。</summary>
        public int OldNo { get; set; }
        /// <summary>B 侧行号，0 表示该行不属于 B 侧（如删除行）。</summary>
        public int NewNo { get; set; }
        public string Text { get; set; } = string.Empty;
    }

    public sealed class DiffDocument
    {
        public List<DiffLine> Lines { get; set; } = new List<DiffLine>();
        public int Added { get; set; }
        public int Deleted { get; set; }
        public bool IsBinary { get; set; }
        public string OldPath { get; set; } = string.Empty;
        public string NewPath { get; set; } = string.Empty;
        /// <summary>Hunk 头在 Lines 中的索引，供「下一处/上一处差异」跳转。</summary>
        public List<int> HunkIndexes { get; set; } = new List<int>();
    }

    /// <summary>左右对比视图的行配对类型。</summary>
    public enum DiffPairKind
    {
        /// <summary>全宽元信息行（diff --git / index / --- / +++ 等）。</summary>
        Meta,
        /// <summary>hunk 头，全宽。</summary>
        Hunk,
        /// <summary>无结尾换行符标记，全宽。</summary>
        NoNewline,
        /// <summary>上下文行：A/B 两栏同一行。</summary>
        Context,
        /// <summary>仅 A 有（未配对的删除行），B 栏留空。</summary>
        OnlyA,
        /// <summary>仅 B 有（未配对的新增行），A 栏留空。</summary>
        OnlyB,
        /// <summary>修改行：hunk 内删除块与新增块按序配对，A/B 各占一格。</summary>
        Modified
    }

    /// <summary>左右对比视图的一行：A 侧文本与 B 侧文本同处一行（一方可为空）。</summary>
    public sealed class DiffPair
    {
        public DiffPairKind Kind { get; set; }
        /// <summary>A 侧行号，0 表示 A 侧此行不存在。</summary>
        public int OldNo { get; set; }
        /// <summary>B 侧行号，0 表示 B 侧此行不存在。</summary>
        public int NewNo { get; set; }
        public string OldText { get; set; } = string.Empty;
        public string NewText { get; set; } = string.Empty;
        /// <summary>来源 DiffDocument.Lines 索引（hunk 跳转 / 模式切换保持位置用）。</summary>
        public int SourceLineIndex { get; set; }
    }
}
