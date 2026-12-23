using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace GitDiffInspect.Core
{
    /// <summary>
    /// 以只读方式调用 git.exe；不修改进程当前目录，不写任何 git 对象。
    /// </summary>
    public static class GitRunner
    {
        public const int DefaultTimeoutMs = 60000;

        /// <summary>用户可配置的 git.exe 路径；为空时自动从 PATH 探测。</summary>
        public static string GitPath { get; set; }

        public static string FindGitExecutable()
        {
            if (!string.IsNullOrEmpty(GitPath) && File.Exists(GitPath)) return GitPath;

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string rawDir in pathEnv.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string dir = rawDir.Trim().Trim('"');
                if (string.IsNullOrEmpty(dir)) continue;
                string candidate = Path.Combine(dir, "git.exe");
                if (File.Exists(candidate)) return candidate;
            }

            string[] common = new[]
            {
                @"C:\Program Files\Git\cmd\git.exe",
                @"C:\Program Files\Git\bin\git.exe",
                @"C:\Program Files (x86)\Git\cmd\git.exe"
            };
            for (int i = 0; i < common.Length; i++)
            {
                if (File.Exists(common[i])) return common[i];
            }
            return null;
        }

        public static GitResult Run(string repoPath, string arguments)
        {
            return Run(repoPath, arguments, DefaultTimeoutMs, CancellationToken.None);
        }

        public static GitResult Run(string repoPath, string arguments, int timeoutMs, CancellationToken cancellationToken)
        {
            string git = FindGitExecutable();
            if (string.IsNullOrEmpty(git))
                throw new InvalidOperationException("找不到 git.exe，请安装 Git for Windows 或在界面中指定 git.exe 路径。");

            string fullArgs = GitArgs.WithRepository(repoPath, arguments);
            return Execute(git, fullArgs, timeoutMs, cancellationToken);
        }

        public static GitResult RunDirect(string arguments)
        {
            string git = FindGitExecutable();
            if (string.IsNullOrEmpty(git))
                throw new InvalidOperationException("找不到 git.exe。");
            return Execute(git, arguments, DefaultTimeoutMs, CancellationToken.None);
        }

        private static GitResult Execute(string git, string arguments, int timeoutMs, CancellationToken cancellationToken)
        {
            var result = new GitResult();
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();
            object sync = new object();

            var psi = new ProcessStartInfo();
            psi.FileName = git;
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = new UTF8Encoding(false);
            psi.StandardErrorEncoding = new UTF8Encoding(false);

            using (var process = new Process())
            {
                process.StartInfo = psi;
                process.OutputDataReceived += (s, e) =>
                {
                    if (e.Data == null) return;
                    lock (sync) { stdout.AppendLine(e.Data); }
                };
                process.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data == null) return;
                    lock (sync) { stderr.AppendLine(e.Data); }
                };

                try
                {
                    if (!process.Start())
                        throw new InvalidOperationException("无法启动 git.exe 进程。");
                }
                catch (Exception ex)
                {
                    result.ExitCode = -1;
                    result.StandardError = ex.Message;
                    return result;
                }

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                using (cancellationToken.Register(() =>
                {
                    result.Cancelled = true;
                    try { if (!process.HasExited) process.Kill(); } catch { }
                }))
                {
                    bool finished = process.WaitForExit(timeoutMs);
                    if (!finished)
                    {
                        result.TimedOut = true;
                        try { if (!process.HasExited) process.Kill(); } catch { }
                        process.WaitForExit();
                    }
                    else
                    {
                        // 等待异步输出事件排空
                        process.WaitForExit();
                    }
                }

                result.ExitCode = process.HasExited ? process.ExitCode : -1;
            }

            lock (sync)
            {
                result.StandardOutput = stdout.ToString();
                result.StandardError = stderr.ToString();
            }
            return result;
        }

        /// <summary>校验目录是否为本地 Git 仓库，返回规范化后的仓库根路径。</summary>
        public static RepoInfo ValidateRepository(string path)
        {
            var info = new RepoInfo { InputPath = path ?? string.Empty };
            if (string.IsNullOrWhiteSpace(path))
            {
                info.ErrorMessage = "请选择本地仓库目录。";
                return info;
            }
            if (!Directory.Exists(path))
            {
                info.ErrorMessage = "目录不存在：" + path;
                return info;
            }

            GitResult result;
            try
            {
                result = Run(path, "rev-parse --show-toplevel");
            }
            catch (Exception ex)
            {
                info.ErrorMessage = ex.Message;
                return info;
            }

            string top = (result.StandardOutput ?? string.Empty).Trim();
            if (result.ExitCode == 0 && !string.IsNullOrEmpty(top))
            {
                try
                {
                    info.RootPath = Path.GetFullPath(top);
                    info.IsValid = true;
                    return info;
                }
                catch (Exception ex)
                {
                    info.ErrorMessage = "仓库路径规范化失败：" + ex.Message;
                    return info;
                }
            }

            info.ErrorMessage = string.IsNullOrWhiteSpace(result.StandardError)
                ? "不是有效的 Git 仓库（或未初始化）。"
                : result.StandardError.Trim();
            return info;
        }
    }
}
