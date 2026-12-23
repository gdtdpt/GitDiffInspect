using System;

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
}
