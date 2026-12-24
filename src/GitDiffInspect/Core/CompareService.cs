using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

namespace GitDiffInspect.Core
{
    /// <summary>
    /// 只读编排层：加载元数据、生成文件清单、取单文件 diff。
    /// 不引用任何 WinForms 类型，可在 --selftest 中无界面直接调用。
    /// </summary>
    public static class CompareService
    {
        private static string Q(string value) { return GitArgs.Quote(value ?? string.Empty); }

        private static GitResult RunChecked(string repo, string arguments, CancellationToken ct)
        {
            GitResult r = GitRunner.Run(repo, arguments, GitRunner.DefaultTimeoutMs, ct);
            if (r.Cancelled) throw new OperationCanceledException("git 操作已取消。");
            if (r.TimedOut) throw new TimeoutException("git 操作超时（60 秒）。");
            if (r.HasFatalError)
                throw new InvalidOperationException("git 命令失败：" + r.StandardError.Trim());
            return r;
        }

        public static List<BranchItem> LoadBranches(string repo, CancellationToken ct)
        {
            const string args = "for-each-ref --format=%(refname:short)%09%(objectname:short) refs/heads refs/remotes";
            GitResult r = RunChecked(repo, args, ct);
            var list = new List<BranchItem>();
            foreach (string raw in SplitLines(r.StandardOutput))
            {
                string[] parts = raw.Split(new[] { '\t' }, 2);
                if (parts.Length < 2) continue;
                string name = parts[0].Trim();
                if (string.IsNullOrEmpty(name) || name == "HEAD" || name.EndsWith("/HEAD", StringComparison.Ordinal))
                    continue;
                list.Add(new BranchItem { Name = name, ShortHash = parts[1].Trim() });
            }
            return list;
        }

        public static HashSet<string> LoadCommonAncestors(string repo, string a, string b, CancellationToken ct)
        {
            GitResult r = RunChecked(repo, "merge-base --all " + Q(a) + " " + Q(b), ct);
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in SplitLines(r.StandardOutput))
            {
                string h = line.Trim();
                if (h.Length > 0) set.Add(h);
            }
            return set;
        }

        public static List<CommitItem> LoadCommits(string repo, string a, string b, CancellationToken ct)
        {
            string args = "log --date=short --format=%H%x1f%h%x1f%ad%x1f%an%x1f%ae%x1f%s%x1f%P -n 500 "
                + Q(a) + " " + Q(b);
            GitResult r = RunChecked(repo, args, ct);
            List<CommitItem> commits = ParseCommitLog(r.StandardOutput);

            HashSet<string> common = LoadCommonAncestors(repo, a, b, ct);
            for (int i = 0; i < commits.Count; i++)
            {
                commits[i].IsCommonAncestor = common.Contains(commits[i].FullHash);
            }
            return commits;
        }

        public static CommitItem ResolveCommit(string repo, string rev, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(rev)) return null;
            string args = "log -1 --date=iso --format=%H%x1f%h%x1f%ad%x1f%an%x1f%ae%x1f%s%x1f%P " + Q(rev.Trim());
            GitResult r = GitRunner.Run(repo, args, GitRunner.DefaultTimeoutMs, ct);
            if (r.Cancelled) throw new OperationCanceledException("git 操作已取消。");
            if (r.ExitCode != 0 || r.HasFatalError) return null;
            List<CommitItem> list = ParseCommitLog(r.StandardOutput);
            return list.Count > 0 ? list[0] : null;
        }

        public static List<AuthorItem> LoadAuthors(string repo, string a, string b, string x, CancellationToken ct)
        {
            string args = "log --format=%an%x09%ae " + Q(a) + " " + Q(b) + " --not " + Q(x);
            GitResult r = RunChecked(repo, args, ct);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<AuthorItem>();
            foreach (string raw in SplitLines(r.StandardOutput))
            {
                string[] parts = raw.Split(new[] { '\t' }, 2);
                if (parts.Length < 2) continue;
                string name = parts[0].Trim();
                string email = parts[1].Trim();
                string key = name + "\n" + email;
                if (seen.Add(key))
                    list.Add(new AuthorItem { Name = name, Email = email });
            }
            list.Sort((l, r2) => string.Compare(l.DisplayName, r2.DisplayName, StringComparison.Ordinal));
            return list;
        }

        public static bool IsAncestor(string repo, string x, string rev, CancellationToken ct)
        {
            GitResult r = GitRunner.Run(repo, "merge-base --is-ancestor " + Q(x) + " " + Q(rev),
                GitRunner.DefaultTimeoutMs, ct);
            if (r.Cancelled) throw new OperationCanceledException("git 操作已取消。");
            if (r.TimedOut) throw new TimeoutException("git 操作超时（60 秒）。");
            return r.ExitCode == 0;
        }

        public static CompareResult GenerateFileList(string repo, string a, string b, string x,
            AuthorItem author, CancellationToken ct, Action<string> progress)
        {
            var result = new CompareResult();
            if (progress != null) progress("读取两分支差异状态…");
            Dictionary<string, NameStatusEntry> ab = IndexByPath(ParseNameStatus(
                RunChecked(repo, "diff --name-status -M " + Q(a) + " " + Q(b), ct).StandardOutput));

            if (progress != null) progress("读取基准点 X 到两分支的状态…");
            Dictionary<string, NameStatusEntry> xa = IndexByPath(ParseNameStatus(
                RunChecked(repo, "diff --name-status -M " + Q(x) + " " + Q(a), ct).StandardOutput));
            Dictionary<string, NameStatusEntry> xb = IndexByPath(ParseNameStatus(
                RunChecked(repo, "diff --name-status -M " + Q(x) + " " + Q(b), ct).StandardOutput));

            if (progress != null) progress("汇总作者改动文件…");
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var oldPaths = new Dictionary<string, string>(StringComparer.Ordinal);
            // git --author 匹配的是完整 "Name <email>" 行，不是单独的 %an
            string authorArg = (author == null || author.IsAll || string.IsNullOrEmpty(author.Name))
                ? string.Empty
                : " " + Q("--author=^" + Regex.Escape(author.Name) + " <" + Regex.Escape(author.Email) + ">$");

            string[] refs = new[] { a, b };
            for (int i = 0; i < refs.Length; i++)
            {
                string cmd = "log --format= --name-status -m --first-parent" + authorArg
                    + " " + Q(x) + ".." + Q(refs[i]);
                List<NameStatusEntry> entries = ParseNameStatus(
                    RunChecked(repo, cmd, ct).StandardOutput);
                for (int j = 0; j < entries.Count; j++)
                {
                    NameStatusEntry e = entries[j];
                    if (string.IsNullOrEmpty(e.Path)) continue;
                    int n;
                    counts.TryGetValue(e.Path, out n);
                    counts[e.Path] = n + 1;
                    if (!string.IsNullOrEmpty(e.OldPath) && !oldPaths.ContainsKey(e.Path))
                        oldPaths[e.Path] = e.OldPath;
                }
            }

            if (progress != null) progress("生成文件清单…");
            var paths = new List<string>(counts.Keys);
            paths.Sort(StringComparer.Ordinal);
            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i];
                string oldPath;
                oldPaths.TryGetValue(path, out oldPath);
                result.Files.Add(new FileItem
                {
                    Path = path,
                    OldPath = oldPath ?? string.Empty,
                    AState = MapRelativeState(xa, path),
                    BState = MapRelativeState(xb, path),
                    DiffState = MapDiffState(ab, path),
                    CommitCount = counts[path]
                });
            }

            if (!IsAncestor(repo, x, a, ct) || !IsAncestor(repo, x, b, ct))
            {
                result.Warning = "X 不是 A/B 的共同祖先，X..分支 可能包含分叉点之前的历史，请确认基准点。";
            }
            return result;
        }

        internal static List<CommitItem> ParseCommitLog(string output)
        {
            var list = new List<CommitItem>();
            foreach (string raw in SplitLines(output))
            {
                string line = raw.TrimEnd();
                if (line.Length == 0) continue;
                string[] f = line.Split('\u001f');
                if (f.Length < 6) continue;
                var item = new CommitItem
                {
                    FullHash = f[0].Trim(),
                    ShortHash = f[1].Trim(),
                    Date = f[2].Trim(),
                    AuthorName = f[3],
                    AuthorEmail = f[4],
                    Subject = f[5]
                };
                if (f.Length >= 7 && !string.IsNullOrWhiteSpace(f[6]))
                {
                    string[] parents = f[6].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    item.IsMerge = parents.Length >= 2;
                }
                list.Add(item);
            }
            return list;
        }

        internal static List<NameStatusEntry> ParseNameStatus(string output)
        {
            var list = new List<NameStatusEntry>();
            foreach (string raw in SplitLines(output))
            {
                string line = raw.TrimEnd();
                if (line.Length == 0) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 2) continue;
                string status = parts[0].Trim();
                if (status.Length == 0) continue;
                char kind = status[0];
                var entry = new NameStatusEntry { Status = status };
                if ((kind == 'R' || kind == 'C') && parts.Length >= 3)
                {
                    entry.OldPath = parts[1];
                    entry.Path = parts[2];
                }
                else
                {
                    entry.Path = parts[1];
                }
                list.Add(entry);
            }
            return list;
        }

        private static Dictionary<string, NameStatusEntry> IndexByPath(List<NameStatusEntry> entries)
        {
            var map = new Dictionary<string, NameStatusEntry>(StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                if (!string.IsNullOrEmpty(entries[i].Path))
                    map[entries[i].Path] = entries[i];
            }
            return map;
        }

        private static string MapRelativeState(Dictionary<string, NameStatusEntry> map, string path)
        {
            NameStatusEntry e;
            if (!map.TryGetValue(path, out e)) return "与基准一致";
            char c = e.Status.Length > 0 ? e.Status[0] : ' ';
            switch (c)
            {
                case 'A': return "新增";
                case 'M': return "修改";
                case 'T': return "类型变更";
                case 'D': return "删除";
                case 'R': return "重命名";
                case 'C': return "复制";
                case 'U': return "冲突";
                default: return e.Status;
            }
        }

        private static string MapDiffState(Dictionary<string, NameStatusEntry> map, string path)
        {
            NameStatusEntry e;
            if (!map.TryGetValue(path, out e)) return "一致";
            char c = e.Status.Length > 0 ? e.Status[0] : ' ';
            if (c == 'A') return "仅 B 有";
            if (c == 'D') return "仅 A 有";
            return "有差异";
        }

        private static IEnumerable<string> SplitLines(string text)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
                yield return lines[i];
        }

        /// <summary>取单文件 A/B 两分支互比的 unified diff（PROJECT.md §4.1：git diff -U3 A B -- path）。</summary>
        public static DiffDocument LoadFileDiff(string repo, string a, string b, string path, CancellationToken ct)
        {
            string args = "diff --no-ext-diff --no-color -U3 " + Q(a) + " " + Q(b) + " -- " + Q(path);
            GitResult r = RunChecked(repo, args, ct);
            return DiffParser.Parse(r.StandardOutput);
        }
    }
}
