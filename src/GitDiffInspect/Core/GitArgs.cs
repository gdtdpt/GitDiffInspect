using System;
using System.Text;

namespace GitDiffInspect.Core
{
    /// <summary>
    /// .NET 4.6.2 没有 ProcessStartInfo.ArgumentList，统一在此拼接与转义 git 命令行参数。
    /// </summary>
    public static class GitArgs
    {
        public static string Quote(string value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            if (!NeedsQuoting(value)) return value;

            var sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                    continue;
                }
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }
                sb.Append(c);
            }
            if (backslashes > 0) sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        private static bool NeedsQuoting(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\v' || c == '"' || c < 0x20 || c == 0x7f)
                    return true;
            }
            return false;
        }

        /// <summary>统一前缀：-c core.quotepath=false -C &lt;repo&gt;</summary>
        public static string WithRepository(string repoPath, string arguments)
        {
            return "-c core.quotepath=false -C " + Quote(repoPath ?? string.Empty)
                + (string.IsNullOrEmpty(arguments) ? string.Empty : " " + arguments);
        }
    }
}
