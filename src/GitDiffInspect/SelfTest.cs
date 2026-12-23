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
            TestM1Features();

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

        private static void TestM1Features()
        {
            // 解析规则单测
            string commitLine = "d3e60bef552448e9506bccabb66b9462ed8f9ac2\u001fd3e60be\u001f2026-12-23\u001fAlice\u001falice@example.com\u001fO: 共同起点\u001f";
            System.Collections.Generic.List<CommitItem> parsed = CompareService.ParseCommitLog(commitLine);
            Check("ParseCommitLog: %x1f 字段与中文摘要", parsed.Count == 1 &&
                parsed[0].ShortHash == "d3e60be" && parsed[0].AuthorName == "Alice" &&
                parsed[0].Subject == "O: 共同起点" && !parsed[0].IsMerge);

            string mergeLine = "0192bce\u001f0192bce\u001f2026-12-23\u001fBob\u001fbob@example.com\u001fMerge branchA\u001faaa111 bbb222";
            Check("ParseCommitLog: 双父判定合并提交", CompareService.ParseCommitLog(mergeLine)[0].IsMerge);

            string nameStatus = "M\tfile1.txt\n\nA\t中文 目录/含空格 文件.txt\nR100\told.txt\tnew.txt\nD\tgone.txt\n";
            System.Collections.Generic.List<NameStatusEntry> entries = CompareService.ParseNameStatus(nameStatus);
            Check("ParseNameStatus: A/M/D/R 与中文空格路径", entries.Count == 4 &&
                entries[0].Status == "M" && entries[0].Path == "file1.txt" &&
                entries[1].Path == "中文 目录/含空格 文件.txt" &&
                entries[2].Path == "new.txt" && entries[2].OldPath == "old.txt" &&
                entries[3].Status == "D");

            string tempRoot = Path.Combine(Path.GetTempPath(), "gdi-m1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                string repo = Path.Combine(tempRoot, "sample-repo");
                BuildSampleRepo(repo);
                CancellationToken ct = CancellationToken.None;

                System.Collections.Generic.List<BranchItem> branches = CompareService.LoadBranches(repo, ct);
                Check("LoadBranches: 过滤 HEAD 并列出三分支", branches.Count == 3 &&
                    branches.Exists(b => b.Name == "main") &&
                    branches.Exists(b => b.Name == "branchA") &&
                    branches.Exists(b => b.Name == "branchB"), branches.Count + " 个分支");

                System.Collections.Generic.List<CommitItem> commits = CompareService.LoadCommits(repo, "branchA", "branchB", ct);
                Check("LoadCommits: 合并标记与共同祖先标记", commits.Exists(c => c.IsMerge) &&
                    commits.Exists(c => c.IsCommonAncestor), commits.Count + " 条提交");

                CommitItem o = FindBySubject(commits, "O: ");
                CommitItem a2 = FindBySubject(commits, "A2: ");
                CommitItem b3 = FindBySubject(commits, "B3: ");
                Check("ResolveCommit: 短 hash 解析完整 hash", o != null &&
                    CompareService.ResolveCommit(repo, o.ShortHash, ct) != null &&
                    CompareService.ResolveCommit(repo, o.ShortHash, ct).FullHash == o.FullHash);

                System.Collections.Generic.HashSet<string> common = CompareService.LoadCommonAncestors(repo, "branchA", "branchB", ct);
                Check("LoadCommonAncestors: merge 后 LCA 落在 A2", common.Count == 1 &&
                    a2 != null && common.Contains(a2.FullHash));

                if (o == null || a2 == null || b3 == null)
                {
                    Check("样本仓库提交定位", false, "未找到 O/A2/B3");
                    return;
                }

                Check("IsAncestor: O 是 A/B 共同祖先",
                    CompareService.IsAncestor(repo, o.FullHash, "branchA", ct) &&
                    CompareService.IsAncestor(repo, o.FullHash, "branchB", ct));
                Check("IsAncestor: B3 不是 A 的祖先",
                    !CompareService.IsAncestor(repo, b3.FullHash, "branchA", ct));

                System.Collections.Generic.List<AuthorItem> authors = CompareService.LoadAuthors(repo, "branchA", "branchB", o.FullHash, ct);
                Check("LoadAuthors: X=O 时两位作者", authors.Count == 2 &&
                    authors.Exists(a => a.Name == "Alice") && authors.Exists(a => a.Name == "Bob"));
                System.Collections.Generic.List<AuthorItem> authorsA2 = CompareService.LoadAuthors(repo, "branchA", "branchB", a2.FullHash, ct);
                Check("LoadAuthors: X=A2 时为 Alice 与 Bob", authorsA2.Count == 2 &&
                    authorsA2.Exists(a => a.Name == "Alice") && authorsA2.Exists(a => a.Name == "Bob"));

                CompareResult all = CompareService.GenerateFileList(repo, "branchA", "branchB", o.FullHash, null, ct, null);
                Check("清单: 全部作者覆盖作者改动文件", HasPath(all, "file1.txt") &&
                    HasPath(all, "中文 目录/含空格 文件.txt") && HasPath(all, "binary.bin") &&
                    !HasPath(all, "common.txt"), all.Files.Count + " 个文件");
                Check("清单: file1 两分支有差异", GetFile(all, "file1.txt") != null &&
                    GetFile(all, "file1.txt").DiffState == "有差异");
                Check("清单: file3/file4 仅 B 有",
                    GetFile(all, "file3.txt") != null && GetFile(all, "file3.txt").DiffState == "仅 B 有" &&
                    GetFile(all, "file4.txt") != null && GetFile(all, "file4.txt").DiffState == "仅 B 有");
                Check("清单: onlyA 合并后两分支一致",
                    GetFile(all, "onlyA.txt") != null && GetFile(all, "onlyA.txt").DiffState == "一致");
                Check("清单: O 为共同祖先时无警告", string.IsNullOrEmpty(all.Warning));

                CompareResult alice = CompareService.GenerateFileList(repo, "branchA", "branchB", o.FullHash, AliceAuthor(), ct, null);
                Check("清单: 按作者 Alice 精确过滤", alice.Files.Count == 4 &&
                    HasPath(alice, "file1.txt") && HasPath(alice, "file2.txt") &&
                    HasPath(alice, "file3.txt") && HasPath(alice, "file4.txt") &&
                    !HasPath(alice, "onlyA.txt") && !HasPath(alice, "binary.bin"),
                    alice.Files.Count + " 个文件");

                CompareResult aliceA2 = CompareService.GenerateFileList(repo, "branchA", "branchB", a2.FullHash, AliceAuthor(), ct, null);
                Check("清单: X=A2 时 A1 的 file2 被合并吞并", aliceA2.Files.Count == 3 &&
                    HasPath(aliceA2, "file1.txt") && HasPath(aliceA2, "file3.txt") &&
                    HasPath(aliceA2, "file4.txt") && !HasPath(aliceA2, "file2.txt"),
                    aliceA2.Files.Count + " 个文件");

                CompareResult nonAncestor = CompareService.GenerateFileList(repo, "branchA", "branchB", b3.FullHash, null, ct, null);
                Check("清单: X 非共同祖先时产生警告", !string.IsNullOrEmpty(nonAncestor.Warning));
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static AuthorItem AliceAuthor()
        {
            return new AuthorItem { Name = "Alice", Email = "alice@example.com" };
        }

        private static bool HasPath(CompareResult r, string path)
        {
            return GetFile(r, path) != null;
        }

        private static CommitItem FindBySubject(System.Collections.Generic.List<CommitItem> commits, string prefix)
        {
            for (int i = 0; i < commits.Count; i++)
            {
                if (commits[i].Subject.StartsWith(prefix, StringComparison.Ordinal))
                    return commits[i];
            }
            return null;
        }

        private static FileItem GetFile(CompareResult r, string path)
        {
            if (r == null) return null;
            for (int i = 0; i < r.Files.Count; i++)
            {
                if (string.Equals(r.Files[i].Path, path, StringComparison.Ordinal))
                    return r.Files[i];
            }
            return null;
        }

        private static void BuildSampleRepo(string repo)
        {
            Directory.CreateDirectory(repo);
            Git(repo, "init -q");
            Git(repo, "symbolic-ref HEAD refs/heads/main");

            WriteFile(repo, "common.txt", "common line 1\ncommon line 2\n");
            WriteFile(repo, "file1.txt", "f1 line 1\nf1 line 2\nf1 line 3\n");
            WriteFile(repo, "file2.txt", "f2 line 1\nf2 line 2\nf2 line 3\n");
            WriteFile(repo, "中文 目录/含空格 文件.txt", "中文内容 第一行\n中文内容 第二行\n");
            File.WriteAllBytes(Path.Combine(repo, "binary.bin"), new byte[] { 0x00, 0x01, 0x7F, 0xFF, 0x41, 0x42 });
            Commit(repo, "Alice", "alice@example.com", "O: 共同起点");

            Git(repo, "checkout -q -b branchA");
            WriteFile(repo, "file2.txt", "f2 line 1\nf2 line 2\nf2 line 3\nf2 added by A\n");
            Commit(repo, "Alice", "alice@example.com", "A1: 修改 file2");
            WriteFile(repo, "onlyA.txt", "only on branch A\n");
            Commit(repo, "Bob", "bob@example.com", "A2: 仅 A 新增 onlyA");

            GitResult o = GitRunner.Run(repo, "rev-parse main");
            Git(repo, "checkout -q -b branchB " + o.StandardOutput.Trim());
            WriteFile(repo, "file1.txt", "f1 line 1\nf1 line 2\nf1 line 3\nf1 added by B\n");
            WriteFile(repo, "file3.txt", "file3 created on B\n");
            WriteFile(repo, "file4.txt", "file4 created on B\n");
            Commit(repo, "Alice", "alice@example.com", "B1: 修改 file1 并新增 file3/file4");
            WriteFile(repo, "中文 目录/含空格 文件.txt", "中文内容 第一行\n中文内容 第二行\nB 侧新增中文行\n");
            File.WriteAllBytes(Path.Combine(repo, "binary.bin"), new byte[] { 0x00, 0x01, 0x7F, 0xFF, 0x43, 0x44, 0x45 });
            Commit(repo, "Bob", "bob@example.com", "B2: 修改中文文件与二进制文件");

            Git(repo, "-c user.name=Bob -c user.email=bob@example.com merge -q --no-ff branchA -m \"Merge branchA into branchB\"");

            Git(repo, "checkout -q branchA");
            WriteFile(repo, "file1.txt", "f1 line 1\nf1 line 2\nf1 line 3\nf1 final on A\n");
            Commit(repo, "Alice", "alice@example.com", "A3: file1 最终改动 A");

            Git(repo, "checkout -q branchB");
            WriteFile(repo, "file1.txt", "f1 line 1\nf1 line 2\nf1 line 3\nf1 added by B\nf1 final on B\n");
            Commit(repo, "Alice", "alice@example.com", "B3: file1 最终改动 B");
        }

        private static void Git(string repo, string args)
        {
            GitResult r = GitRunner.Run(repo, "-c core.autocrlf=false " + args);
            if (r.ExitCode != 0 || r.HasFatalError)
                throw new InvalidOperationException("git " + args + " 失败：" + r.StandardError.Trim());
        }

        private static void WriteFile(string repo, string rel, string text)
        {
            string full = Path.Combine(repo, rel.Replace('/', Path.DirectorySeparatorChar));
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, text, new UTF8Encoding(false));
        }

        private static void Commit(string repo, string name, string email, string message)
        {
            Git(repo, "add -A");
            Git(repo, "-c user.name=" + name + " -c user.email=" + email + " commit -q -m \"" + message + "\"");
        }
    }
}
