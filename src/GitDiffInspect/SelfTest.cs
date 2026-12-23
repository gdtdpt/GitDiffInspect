using System;
using System.IO;
using System.Text;
using System.Threading;
using GitDiffInspect.Core;

namespace GitDiffInspect
{
    internal static class SelfTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _passed;
        private static int _failed;

        public static int Run()
        {
            _passed = 0;
            _failed = 0;
            Log.Length = 0;
            Log.AppendLine("GitDiffInspect 无界面自测");
            Log.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            string overrideGit = Environment.GetEnvironmentVariable("GDI_GIT_PATH");
            if (!string.IsNullOrEmpty(overrideGit)) GitRunner.GitPath = overrideGit;
            Log.AppendLine("git.exe: " + (GitRunner.FindGitExecutable() ?? "未找到"));
            Log.AppendLine();

            TestGitArgs();
            TestGitRunner();
            TestRepositoryValidation();

            Log.AppendLine();
            Log.AppendLine(string.Format("结果：通过 {0}，失败 {1}", _passed, _failed));
            string resultPath = Path.Combine(Environment.CurrentDirectory, "selftest-result.txt");
            File.WriteAllText(resultPath, Log.ToString(), new UTF8Encoding(false));
            Console.WriteLine(Log.ToString());
            Console.WriteLine("结果已写入：" + resultPath);
            return _failed == 0 ? 0 : 1;
        }

        private static string Describe(GitResult r)
        {
            return string.Format("ExitCode={0}, Out=[{1}], Err=[{2}]",
                r.ExitCode, (r.StandardOutput ?? "").Trim().Replace("\r", "").Replace("\n", " | "),
                (r.StandardError ?? "").Trim().Replace("\r", "").Replace("\n", " | "));
        }

        private static void Check(string name, bool condition, string detail = "")
        {
            if (condition)
            {
                _passed++;
                Log.AppendLine("[PASS] " + name + (string.IsNullOrEmpty(detail) ? "" : " — " + detail));
            }
            else
            {
                _failed++;
                Log.AppendLine("[FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : " — " + detail));
            }
        }

        private static void TestGitArgs()
        {
            Check("Quote: 普通串不加引号", GitArgs.Quote("plain") == "plain");
            Check("Quote: 空串", GitArgs.Quote("") == "\"\"");
            Check("Quote: null", GitArgs.Quote(null) == "\"\"");
            Check("Quote: 含空格", GitArgs.Quote("a b") == "\"a b\"");
            Check("Quote: 含引号", GitArgs.Quote("a\"b") == "\"a\\\"b\"");
            Check("Quote: 含空格且结尾反斜杠加倍",
                GitArgs.Quote("C:\\my repo\\") == "\"C:\\my repo\\\\\"");
            Check("Quote: 中文加空格", GitArgs.Quote("中文 目录") == "\"中文 目录\"");
            Check("WithRepository: 统一前缀",
                GitArgs.WithRepository("C:\\my repo", "rev-parse --show-toplevel")
                == "-c core.quotepath=false -C \"C:\\my repo\" rev-parse --show-toplevel");
        }

        private static void TestGitRunner()
        {
            string git = GitRunner.FindGitExecutable();
            Check("FindGitExecutable: 找到 git.exe", !string.IsNullOrEmpty(git), git ?? "未找到");

            GitResult version = GitRunner.RunDirect("--version");
            Check("RunDirect: git --version",
                version.ExitCode == 0 && (version.StandardOutput ?? "").IndexOf("git version", StringComparison.OrdinalIgnoreCase) >= 0,
                Describe(version));
        }

        private static void TestRepositoryValidation()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "gdi-selftest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                string repo = Path.Combine(tempRoot, "repo");
                Directory.CreateDirectory(repo);

                GitResult init = GitRunner.Run(repo, "init -q");
                Check("git init", init.ExitCode == 0, Describe(init));

                File.WriteAllText(Path.Combine(repo, "a.txt"), "hello\n", new UTF8Encoding(false));
                GitRunner.Run(repo, "add -A");
                GitResult commit = GitRunner.Run(repo,
                    "-c user.name=Selftest -c user.email=selftest@example.com commit -q -m init");
                Check("git commit", commit.ExitCode == 0, Describe(commit));

                RepoInfo valid = GitRunner.ValidateRepository(repo);
                Check("ValidateRepository: 合法仓库", valid.IsValid &&
                    string.Equals(valid.RootPath, Path.GetFullPath(repo), StringComparison.OrdinalIgnoreCase),
                    valid.RootPath + " / " + valid.ErrorMessage);

                string sub = Path.Combine(repo, "sub");
                Directory.CreateDirectory(sub);
                RepoInfo subdir = GitRunner.ValidateRepository(sub);
                Check("ValidateRepository: 仓库子目录", subdir.IsValid &&
                    string.Equals(subdir.RootPath, Path.GetFullPath(repo), StringComparison.OrdinalIgnoreCase),
                    subdir.RootPath);

                RepoInfo missing = GitRunner.ValidateRepository(Path.Combine(tempRoot, "not-exists"));
                Check("ValidateRepository: 不存在的目录", !missing.IsValid, missing.ErrorMessage);

                RepoInfo notRepo = GitRunner.ValidateRepository(tempRoot);
                Check("ValidateRepository: 非仓库目录", !notRepo.IsValid, notRepo.ErrorMessage);

                GitResult missingObject = GitRunner.Run(repo, "cat-file -e 0000000000000000000000000000000000000000");
                Check("退出码语义: cat-file -e 不存在返回非零不抛异常", missingObject.ExitCode != 0,
                    "ExitCode=" + missingObject.ExitCode);

                GitResult cancelled = GitRunner.Run(repo, "rev-parse --show-toplevel", 60000,
                    new CancellationToken(true));
                Check("取消令牌: 已取消时安全返回", cancelled.Cancelled || cancelled.ExitCode != 0,
                    "Cancelled=" + cancelled.Cancelled + " ExitCode=" + cancelled.ExitCode);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }
    }
}
