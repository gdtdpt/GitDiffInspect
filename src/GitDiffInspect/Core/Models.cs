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
}
