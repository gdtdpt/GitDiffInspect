using System;
using System.Collections.Generic;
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
            TestM2Diff();
            TestM3Edge();
            TestM4Settings();
            TestM5Fixes();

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

        private static void TestM2Diff()
        {
            // 纯解析单测：构造 unified diff 文本
            string sample =
                "diff --git a/t.txt b/t.txt\n" +
                "new file mode 100644\n" +
                "index 111..222 100644\n" +
                "--- a/t.txt\n" +
                "+++ b/t.txt\n" +
                "@@ -1,4 +1,4 @@\n" +
                " keep1\n" +
                "-old2\n" +
                "+new2\n" +
                " keep3\n" +
                "-old4\n" +
                "\\ No newline at end of file\n";
            DiffDocument d = DiffParser.Parse(sample);
            Check("DiffParser: 增删计数", d.Added == 1 && d.Deleted == 2, "+" + d.Added + " -" + d.Deleted);
            Check("DiffParser: hunk 行号跟踪", d.Lines.Exists(l => l.Kind == DiffLineKind.Del && l.OldNo == 2 && l.NewNo == 0) &&
                d.Lines.Exists(l => l.Kind == DiffLineKind.Add && l.NewNo == 2 && l.OldNo == 0) &&
                d.Lines.Exists(l => l.Kind == DiffLineKind.Context && l.OldNo == 1 && l.NewNo == 1));
            Check("DiffParser: 路径提取与 hunk 索引", d.OldPath == "t.txt" && d.NewPath == "t.txt" &&
                d.HunkIndexes.Count == 1 && d.Lines[d.HunkIndexes[0]].Kind == DiffLineKind.Hunk);
            Check("DiffParser: No newline 标记", d.Lines.Exists(l => l.Kind == DiffLineKind.NoNewline));

            string binary = "diff --git a/x.bin b/x.bin\nindex 111..222 100644\nBinary files a/x.bin and b/x.bin differ\n";
            DiffDocument bd = DiffParser.Parse(binary);
            Check("DiffParser: 二进制占位", bd.IsBinary && bd.Lines.Exists(l =>
                l.Text.Contains("Binary files")), "IsBinary=" + bd.IsBinary);

            DiffDocument empty = DiffParser.Parse(string.Empty);
            Check("DiffParser: 空输入安全", empty.Lines.Count == 0 && !empty.IsBinary);

            // 左右对比配对模型：hunk 内删除块/新增块按序配对，多余一侧落 OnlyA/OnlyB
            List<DiffPair> pairs = DiffParser.BuildPairs(d);
            Check("BuildPairs: 修改行配对", pairs.Exists(p => p.Kind == DiffPairKind.Modified &&
                p.OldNo == 2 && p.NewNo == 2 && p.OldText == "old2" && p.NewText == "new2"));
            Check("BuildPairs: 未配对删除 → 仅A", pairs.Exists(p => p.Kind == DiffPairKind.OnlyA &&
                p.OldNo == 4 && p.OldText == "old4") &&
                !pairs.Exists(p => p.Kind == DiffPairKind.OnlyB));
            Check("BuildPairs: 上下文两栏同行", pairs.Exists(p => p.Kind == DiffPairKind.Context &&
                p.OldNo == 1 && p.NewNo == 1 && p.OldText == "keep1" && p.NewText == "keep1"));
            Check("BuildPairs: 全宽行传递", pairs.Exists(p => p.Kind == DiffPairKind.Meta) &&
                pairs.Exists(p => p.Kind == DiffPairKind.Hunk) &&
                pairs.Exists(p => p.Kind == DiffPairKind.NoNewline));
            Check("BuildPairs: 原始 diff 头被过滤（仅剩 new file mode）",
                pairs.FindAll(p => p.Kind == DiffPairKind.Meta).Count == 1 &&
                pairs.Exists(p => p.Kind == DiffPairKind.Meta && p.OldText == "new file mode 100644"));
            Check("BuildPairs: 行数 = 1说明+hunk+2上下文+1改+1仅A+1无换行符", pairs.Count == 7,
                "count=" + pairs.Count);

            List<DiffPair> emptyPairs = DiffParser.BuildPairs(empty);
            Check("BuildPairs: 空文档安全", emptyPairs.Count == 0);
            Check("BuildPairs: null 安全", DiffParser.BuildPairs(null).Count == 0);

            // 实仓库：sample 仓库 file1 A/B 互比（A: f1 final on A / B: f1 added by B + f1 final on B）
            string tempRoot = Path.Combine(Path.GetTempPath(), "gdi-m2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                string repo = Path.Combine(tempRoot, "sample-repo");
                BuildSampleRepo(repo);
                CancellationToken ct = CancellationToken.None;

                DiffDocument f1 = CompareService.LoadFileDiff(repo, "branchA", "branchB", "file1.txt", ct);
                Check("LoadFileDiff: file1 A/B 互比 +2 −1", !f1.IsBinary && f1.Added == 2 && f1.Deleted == 1,
                    "+" + f1.Added + " -" + f1.Deleted + " 行数 " + f1.Lines.Count);
                Check("LoadFileDiff: 增删行号与内容", f1.Lines.Exists(l => l.Kind == DiffLineKind.Del && l.OldNo == 4 && l.Text == "f1 final on A") &&
                    f1.Lines.Exists(l => l.Kind == DiffLineKind.Add && l.NewNo == 4 && l.Text == "f1 added by B") &&
                    f1.Lines.Exists(l => l.Kind == DiffLineKind.Add && l.NewNo == 5 && l.Text == "f1 final on B"));

                // 实仓差异的配对：1 删 + 2 增 → 1 个 Modified + 1 个 OnlyB
                List<DiffPair> f1Pairs = DiffParser.BuildPairs(f1);
                Check("BuildPairs: 实仓 file1 配对", f1Pairs.Exists(p => p.Kind == DiffPairKind.Modified &&
                    p.OldNo == 4 && p.NewNo == 4 && p.OldText == "f1 final on A" && p.NewText == "f1 added by B") &&
                    f1Pairs.Exists(p => p.Kind == DiffPairKind.OnlyB && p.NewNo == 5 && p.NewText == "f1 final on B"));

                DiffDocument bin = CompareService.LoadFileDiff(repo, "branchA", "branchB", "binary.bin", ct);
                Check("LoadFileDiff: 二进制文件占位", bin.IsBinary, "IsBinary=" + bin.IsBinary);

                DiffDocument zh = CompareService.LoadFileDiff(repo, "branchA", "branchB", "中文 目录/含空格 文件.txt", ct);
                Check("LoadFileDiff: 中文空格路径与 B 侧新增行", !zh.IsBinary && zh.Added == 1 && zh.Deleted == 0,
                    "+" + zh.Added + " -" + zh.Deleted);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static void TestM3Edge()
        {
            // 纯解析：A 侧删除文件（B 侧 /dev/null）→ 全部 OnlyA，B 栏空
            string deleted =
                "diff --git a/gone.txt b/gone.txt\n" +
                "deleted file mode 100644\n" +
                "index 111..000\n" +
                "--- a/gone.txt\n" +
                "+++ /dev/null\n" +
                "@@ -1,2 +0,0 @@\n" +
                "-g1\n" +
                "-g2\n";
            DiffDocument dd = DiffParser.Parse(deleted);
            Check("M3 解析: A 侧删除文件计数", dd.Deleted == 2 && dd.Added == 0 && !dd.IsBinary,
                "-" + dd.Deleted + " +" + dd.Added);
            List<DiffPair> dp = DiffParser.BuildPairs(dd);
            Check("M3 配对: A 侧删除 → 仅A×2 且 B 栏空",
                dp.FindAll(p => p.Kind == DiffPairKind.OnlyA).Count == 2 &&
                dp.Exists(p => p.Kind == DiffPairKind.OnlyA && p.OldNo == 1 && p.OldText == "g1") &&
                dp.Exists(p => p.Kind == DiffPairKind.OnlyA && p.OldNo == 2 && p.OldText == "g2") &&
                dp.Exists(p => p.Kind == DiffPairKind.Meta && p.OldText == "deleted file mode 100644") &&
                !dp.Exists(p => p.Kind == DiffPairKind.OnlyB) &&
                !dp.Exists(p => p.Kind == DiffPairKind.Modified));

            // 纯解析：仅权限变化（无 @@、无内容行）→ 不崩、无内容配对
            string modeOnly =
                "diff --git a/s.sh b/s.sh\n" +
                "old mode 100644\n" +
                "new mode 100755\n";
            DiffDocument md = DiffParser.Parse(modeOnly);
            List<DiffPair> mp = DiffParser.BuildPairs(md);
            Check("M3 解析: 仅 mode change 无内容行",
                md.Added == 0 && md.Deleted == 0 && md.HunkIndexes.Count == 0);
            Check("M3 配对: 仅 mode change → 仅语义说明行",
                mp.Count == 2 && mp.TrueForAll(p => p.Kind == DiffPairKind.Meta));

            // 实仓：只读性（V9）——跑遍核心只读功能，仓库 status 与 refs 必须无变化
            string tempRoot = Path.Combine(Path.GetTempPath(), "gdi-m3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                string repo = Path.Combine(tempRoot, "sample-repo");
                BuildSampleRepo(repo);
                CancellationToken ct = CancellationToken.None;
                string before = SnapshotRepoState(repo);

                CompareService.LoadBranches(repo, ct);
                List<CommitItem> commits = CompareService.LoadCommits(repo, "branchA", "branchB", ct);
                CommitItem x = FindBySubject(commits, "O:");
                CompareService.GenerateFileList(repo, "branchA", "branchB", x.FullHash, AliceAuthor(), ct, null);
                CompareService.LoadFileDiff(repo, "branchA", "branchB", "file1.txt", ct);
                CompareService.LoadFileDiff(repo, "branchA", "branchB", "binary.bin", ct);
                CompareService.LoadFileDiff(repo, "branchA", "branchB", "中文 目录/含空格 文件.txt", ct);

                string after = SnapshotRepoState(repo);
                Check("M3 只读性: status 与 refs 无变化（V9）", before == after,
                    "快照 " + before.Length + " 字符");
                Check("M3: 提交列表含合并标记", commits.Exists(c => c.IsMerge), "commits=" + commits.Count);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }

            // 性能门禁：2 万行大 diff 的解析与配对必须在时限内（无 UI 依赖）
            var big = new StringBuilder();
            big.Append("diff --git a/big.txt b/big.txt\n--- a/big.txt\n+++ b/big.txt\n");
            for (int n = 0; n < 20; n++)
            {
                big.Append("@@ -").Append(n * 1000 + 1).Append(",1000 +").Append(n * 1000 + 1).Append(",1000 @@\n");
                for (int k = 0; k < 500; k++) big.Append(" ctx ").Append(n).Append('-').Append(k).Append('\n');
                big.Append("-old ").Append(n).Append('\n');
                big.Append("+new ").Append(n).Append('\n');
                for (int k = 0; k < 498; k++) big.Append(" ctx2 ").Append(n).Append('-').Append(k).Append('\n');
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            DiffDocument bigDoc = DiffParser.Parse(big.ToString());
            List<DiffPair> bigPairs = DiffParser.BuildPairs(bigDoc);
            sw.Stop();
            Check("M3 性能: 2 万行 diff 解析+配对 < 2000ms", sw.ElapsedMilliseconds < 2000,
                sw.ElapsedMilliseconds + "ms，行=" + bigDoc.Lines.Count + "，配对=" + bigPairs.Count);
            Check("M3 性能: 大 diff 增删计数正确",
                bigDoc.Added == 20 && bigDoc.Deleted == 20 &&
                bigPairs.FindAll(p => p.Kind == DiffPairKind.Modified).Count == 20);
        }

        /// <summary>M4：AppSettings 读写往返、最近仓库去重/上限、清单筛选逻辑。</summary>
        private static void TestM4Settings()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "gdi-selftest-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                // MRU：去重、最新在前、上限 5、忽略尾部分隔符差异
                var s1 = new AppSettings(tempFile);
                s1.AddRecentRepo(@"C:\repos\alpha");
                s1.AddRecentRepo(@"C:\repos\beta\");
                s1.AddRecentRepo(@"C:\repos\alpha");
                Check("M4 MRU: 去重且最新在前",
                    s1.RecentRepos.Count == 2 && s1.RecentRepos[0] == @"C:\repos\alpha" &&
                    s1.RecentRepos[1] == @"C:\repos\beta");
                for (int i = 0; i < 7; i++) s1.AddRecentRepo(@"C:\repos\n" + i);
                Check("M4 MRU: 上限 5 且最旧被挤出",
                    s1.RecentRepos.Count == AppSettings.MaxRecentRepos &&
                    s1.RecentRepos[0] == @"C:\repos\n6" &&
                    !s1.RecentRepos.Contains(@"C:\repos\n0"));
                Check("M4 MRU: 空/空白路径拒绝", !s1.AddRecentRepo("  ") && !s1.AddRecentRepo(""));

                // 写读往返：中文路径、空格、反斜杠、列宽比例
                s1.WindowWidth = 2360;
                s1.WindowHeight = 1520;
                s1.ColumnFillWeights = new double[] { 36.5, 16, 16, 18.25, 14 };
                string cnRepo = @"D:\测试 仓库\my repo";
                s1.AddRecentRepo(cnRepo);
                Check("M4 保存: Save 成功", s1.Save());

                AppSettings s2 = AppSettings.Load(tempFile);
                Check("M4 往返: 窗口尺寸", s2.WindowWidth == 2360 && s2.WindowHeight == 1520);
                Check("M4 往返: 中文仓库路径最新在前",
                    s2.RecentRepos.Count > 0 && s2.RecentRepos[0] == cnRepo);
                Check("M4 往返: 列宽比例 5 列",
                    s2.ColumnFillWeights.Length == 5 && s2.ColumnFillWeights[0] == 36.5 &&
                    s2.ColumnFillWeights[4] == 14);

                // 损坏容错：乱内容文件应返回默认值而非抛异常
                File.WriteAllText(tempFile, "garbage line without equals\nrecent=\nwindowWidth=abc\n", Encoding.UTF8);
                AppSettings s3 = AppSettings.Load(tempFile);
                Check("M4 容错: 损坏文件不抛异常", s3.WindowWidth == 0 && s3.RecentRepos.Count == 0 &&
                    s3.ColumnFillWeights.Length == 0);
                Check("M4 容错: 不存在的文件返回默认", AppSettings.Load(tempFile + ".missing").WindowWidth == 0);
            }
            finally
            {
                try { File.Delete(tempFile); } catch { }
            }

            // 清单筛选逻辑
            var files = new List<FileItem>
            {
                new FileItem { Path = "same.txt", DiffState = "一致" },
                new FileItem { Path = "changed.txt", DiffState = "有差异" },
                new FileItem { Path = "onlyA.txt", DiffState = "仅 A 有" },
                new FileItem { Path = "onlyB.txt", DiffState = "仅 B 有" },
                new FileItem { Path = "changed2.txt", DiffState = "有差异" }
            };
            Check("M4 筛选: 全部=原样", FileListFilter.Apply(files, "全部").Count == 5);
            Check("M4 筛选: 有差异=2", FileListFilter.Apply(files, "有差异").Count == 2);
            Check("M4 筛选: 仅 A 有=1 且路径正确",
                FileListFilter.Apply(files, "仅 A 有").Count == 1 &&
                FileListFilter.Apply(files, "仅 A 有")[0].Path == "onlyA.txt");
            Check("M4 筛选: null 输入安全", FileListFilter.Apply(null, "一致").Count == 0);
            Check("M4 筛选: 未知类型=空", FileListFilter.Apply(files, "不存在").Count == 0);
        }

        /// <summary>仓库只读性快照：status --porcelain + 全部 ref 的哈希与名称。</summary>
        private static string SnapshotRepoState(string repo)
        {
            var sb = new StringBuilder();
            sb.Append(GitRunner.Run(repo, "status --porcelain").StandardOutput ?? "");
            sb.Append('|');
            sb.Append(GitRunner.Run(repo, "for-each-ref").StandardOutput ?? "");
            sb.Append('|');
            sb.Append(GitRunner.Run(repo, "stash list").StandardOutput ?? "");
            return sb.ToString();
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

        /// <summary>M5 修复回归：提交列表无 500 条截断（fast-import 快速造 520 个提交验证全量加载）。</summary>
        private static void TestM5Fixes()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "gdi-m5-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                string repo = Path.Combine(tempRoot, "sample-repo");
                BuildSampleRepo(repo);

                // fast-import 往 branchA 追加 520 个空提交（秒级），绕开逐个 git commit 的开销；
                // 先 reset 锚定原 tip，否则首个 commit 无父会成为独立 root 链而被拒（non-fast-forward）
                var sb = new StringBuilder();
                sb.Append("reset refs/heads/branchA\nfrom branchA^0\n");
                long ts = 1735000000;
                for (int i = 1; i <= 520; i++)
                {
                    string subject = "fill " + i.ToString("D4");
                    sb.Append("commit refs/heads/branchA\n");
                    sb.Append("author Alice <alice@example.com> ").Append(ts + i).Append(" +0800\n");
                    sb.Append("committer Alice <alice@example.com> ").Append(ts + i).Append(" +0800\n");
                    sb.Append("data ").Append(Encoding.UTF8.GetByteCount(subject)).Append('\n')
                      .Append(subject).Append('\n');
                }
                string streamFile = Path.Combine(tempRoot, "fast-import.txt");
                File.WriteAllText(streamFile, sb.ToString(), new UTF8Encoding(false));

                string gitExe = GitRunner.GitPath;
                if (string.IsNullOrEmpty(gitExe)) gitExe = GitRunner.FindGitExecutable();
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = gitExe,
                    Arguments = "-C \"" + repo + "\" fast-import --quiet",
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    using (FileStream fs = File.OpenRead(streamFile))
                        fs.CopyTo(p.StandardInput.BaseStream);
                    p.StandardInput.Close();
                    if (!p.WaitForExit(30000))
                        throw new InvalidOperationException("fast-import 超时");
                    if (p.ExitCode != 0)
                        throw new InvalidOperationException("fast-import 失败：" + p.StandardError.ReadToEnd().Trim());
                }

                List<CommitItem> commits = CompareService.LoadCommits(repo, "branchA", "branchB", CancellationToken.None);
                string countText = GitRunner.Run(repo, "rev-list --count branchA branchB").StandardOutput ?? "0";
                int expected;
                int.TryParse(countText.Trim(), out expected);
                Check("M5: 提交列表加载全量（无 500 条截断）",
                    commits.Count == expected && commits.Count > 500,
                    "加载 " + commits.Count + "，rev-list 全量 " + expected);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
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
