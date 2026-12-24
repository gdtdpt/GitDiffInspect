using System.Collections.Generic;

namespace GitDiffInspect.Core
{
    /// <summary>文件清单按差异类型筛选（M4）。与 CompareService.MapDiffState 的四态字符串对应。</summary>
    public static class FileListFilter
    {
        public const string All = "全部";

        /// <summary>按 DiffState 筛选；diffState 为 null/空或「全部」时原样返回全部。</summary>
        public static List<FileItem> Apply(List<FileItem> files, string diffState)
        {
            if (files == null) return new List<FileItem>();
            if (string.IsNullOrEmpty(diffState) || diffState == All) return new List<FileItem>(files);
            return files.FindAll(f => f != null && f.DiffState == diffState);
        }
    }
}
