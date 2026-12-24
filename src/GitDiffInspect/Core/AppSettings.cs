using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GitDiffInspect.Core
{
    /// <summary>
    /// 应用设置持久化：零依赖手写 INI，存 %APPDATA%\GitDiffInspect\settings.ini。
    /// 内容：最近仓库列表（去重、最新在前、上限 5）、主窗尺寸、清单列宽比例（FillWeight）。
    /// 全部读写容错——设置文件损坏或不可写绝不影响主流程。
    /// </summary>
    public sealed class AppSettings
    {
        public const int MaxRecentRepos = 5;

        private readonly string _path;

        public List<string> RecentRepos { get; } = new List<string>();
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }
        /// <summary>清单各列 FillWeight 比例（与列顺序一一对应），空数组表示未记录。</summary>
        public double[] ColumnFillWeights { get; set; } = new double[0];

        public AppSettings() : this(DefaultPath()) { }

        public AppSettings(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
            _path = path;
        }

        public static string DefaultPath()
        {
            string appdata = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appdata, "GitDiffInspect", "settings.ini");
        }

        /// <summary>从默认位置加载；文件不存在或损坏时返回默认设置。</summary>
        public static AppSettings Load()
        {
            return Load(DefaultPath());
        }

        /// <summary>从指定路径加载；文件不存在或损坏时返回默认设置（SelfTest 走此入口验证往返）。</summary>
        public static AppSettings Load(string path)
        {
            var s = new AppSettings(path);
            try { s.LoadFrom(path); } catch { }
            return s;
        }

        private void LoadFrom(string path)
        {
            if (!File.Exists(path)) return;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("[") || line.StartsWith("#")) continue;
                int sep = line.IndexOf('=');
                if (sep <= 0) continue;
                string key = line.Substring(0, sep).Trim();
                string value = line.Substring(sep + 1).Trim();
                if (key.Length == 0) continue;
                if (key == "windowWidth")
                {
                    int v; if (int.TryParse(value, out v)) WindowWidth = v;
                }
                else if (key == "windowHeight")
                {
                    int v; if (int.TryParse(value, out v)) WindowHeight = v;
                }
                else if (key == "colFill")
                {
                    AppendFillWeight(value);
                }
                else if (key == "recent")
                {
                    if (value.Length > 0 && RecentRepos.Count < MaxRecentRepos) RecentRepos.Add(value);
                }
            }
        }

        private void AppendFillWeight(string value)
        {
            double v;
            if (!double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v) || v <= 0) return;
            var updated = new double[ColumnFillWeights.Length + 1];
            for (int i = 0; i < ColumnFillWeights.Length; i++) updated[i] = ColumnFillWeights[i];
            updated[updated.Length - 1] = v;
            ColumnFillWeights = updated;
        }

        /// <summary>记入最近仓库：Trim + 归一化比较（忽略大小写）、去重、最新在前、上限 MaxRecentRepos。返回是否发生变化。</summary>
        public bool AddRecentRepo(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string normalized = path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalized.Length == 0) return false;
            int existing = RecentRepos.FindIndex(r => string.Equals(r, normalized, StringComparison.OrdinalIgnoreCase));
            if (existing == 0) return false;
            if (existing > 0) RecentRepos.RemoveAt(existing);
            RecentRepos.Insert(0, normalized);
            while (RecentRepos.Count > MaxRecentRepos) RecentRepos.RemoveAt(RecentRepos.Count - 1);
            return true;
        }

        /// <summary>保存到构造时给定的路径；目录不存在则创建；失败静默（返回 false）。</summary>
        public bool Save()
        {
            try
            {
                SaveTo(_path);
                return true;
            }
            catch { return false; }
        }

        public void SaveTo(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.AppendLine("# GitDiffInspect settings");
            for (int i = 0; i < RecentRepos.Count && i < MaxRecentRepos; i++)
                sb.Append("recent=").AppendLine(RecentRepos[i]);
            if (WindowWidth > 0) sb.Append("windowWidth=").AppendLine(WindowWidth.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (WindowHeight > 0) sb.Append("windowHeight=").AppendLine(WindowHeight.ToString(System.Globalization.CultureInfo.InvariantCulture));
            for (int i = 0; i < ColumnFillWeights.Length; i++)
                sb.Append("colFill=").AppendLine(ColumnFillWeights[i].ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
    }
}
