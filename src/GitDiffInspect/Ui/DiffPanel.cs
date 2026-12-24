using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GitDiffInspect.Core;

namespace GitDiffInspect.Ui
{
    /// <summary>差异视图显示模式。</summary>
    internal enum DiffViewMode
    {
        /// <summary>统一视图：git diff 样式，单栏折行。</summary>
        Unified,
        /// <summary>左右对比：A/B 双栏按行配对，不折行、共享横向滚动。</summary>
        Split
    }

    /// <summary>
    /// 自绘差异视图，两种显示模式：
    /// 统一视图 —— A/B 行号列、标记列、增删着色、自动折行（无横向滚动）；
    /// 左右对比 —— A/B 双栏按配对行渲染，行号列随栏固定、文本横向滚动、纵向两栏同步，
    /// 顶部绘制 A/B 列头（分支名）。搜索高亮与 hunk 跳转两种模式均可用。
    /// </summary>
    internal sealed class DiffPanel : ScrollableControl
    {
        private static readonly Font MonoFont = new Font("Consolas", 9.5F);

        private sealed class PhysicalRow
        {
            public int LineIndex;
            public int Segment;   // 第几个折行片段（0 = 逻辑行首行，画行号）
        }

        private sealed class SearchMatch
        {
            public int LineIndex;   // 统一模式：DiffDocument.Lines 索引
            public int PairIndex;   // 左右模式：配对行索引
            public int Side;        // 左右模式：1 = A 栏（含全宽行），2 = B 栏
            public int Start;
            public int Length;
        }

        private DiffDocument _doc;
        private List<DiffPair> _pairs;
        private DiffViewMode _mode = DiffViewMode.Unified;

        private readonly List<PhysicalRow> _rows = new List<PhysicalRow>();
        private readonly List<string> _segments = new List<string>(); // 与 _rows 平行：该物理行文本
        private readonly List<SearchMatch> _matches = new List<SearchMatch>();
        private int _currentMatch = -1;
        private string _searchText = string.Empty;

        /// <summary>顶部信息条占位（内容首行从其下方开始绘制，避免被信息条盖住）。</summary>
        public int HeaderOffset { get; set; }

        /// <summary>左右对比模式：A 栏列头文本（如「A：branchA」）。</summary>
        public string SideACaption { get; set; }

        /// <summary>左右对比模式：B 栏列头文本（如「B：branchB」）。</summary>
        public string SideBCaption { get; set; }

        private int _lineHeight;
        private int _oldNoWidth;
        private int _newNoWidth;
        private int _markerWidth;
        private int _gutterWidth;

        /// <summary>字符宽度缓存：同一字体下字符宽度固定，避免折行时逐字符重复调 GDI 测量。</summary>
        private readonly Dictionary<char, int> _charWidthCache = new Dictionary<char, int>();

        private int CharWidth(char c)
        {
            int w;
            if (!_charWidthCache.TryGetValue(c, out w))
            {
                w = TextRenderer.MeasureText(c.ToString(), MonoFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                _charWidthCache[c] = w;
            }
            return w;
        }

        // 左右对比模式专有度量
        private readonly int _captionHeight = UiTheme.ControlHeight;
        private readonly int _dividerWidth = 1;
        private readonly int _splitGutter;  // 单栏内：边距 + 行号 + 边距 + 标记 + 边距
        private int _splitExtent;           // 单栏内容横向滚动范围（_splitGutter + 最长文本 + 余量）

        public DiffPanel()
        {
            DoubleBuffered = true;
            AutoScroll = true;
            BackColor = UiTheme.Surface;
            _lineHeight = TextRenderer.MeasureText("Ag", MonoFont, Size.Empty,
                TextFormatFlags.NoPadding).Height + UiTheme.SpaceXs;
            Size empty = TextRenderer.MeasureText("888888", MonoFont, Size.Empty, TextFormatFlags.NoPadding);
            _oldNoWidth = empty.Width;
            _newNoWidth = empty.Width;
            _markerWidth = TextRenderer.MeasureText("+", MonoFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            _gutterWidth = UiTheme.Scale(8) + _oldNoWidth + UiTheme.Scale(8)
                + _newNoWidth + UiTheme.Scale(8) + _markerWidth + UiTheme.Scale(8);
            _splitGutter = UiTheme.Scale(8) + _oldNoWidth + UiTheme.Scale(8)
                + _markerWidth + UiTheme.Scale(8);
        }

        public void SetHeaderOffset(int value)
        {
            HeaderOffset = Math.Max(0, value);
            UpdateScrollSize();
            Invalidate();
        }

        public void SetDocument(DiffDocument doc)
        {
            _doc = doc;
            _pairs = DiffParser.BuildPairs(doc);
            _matches.Clear();
            _currentMatch = -1;
            RebuildLayout();
            if (_doc != null && _doc.HunkIndexes.Count > 0)
                ScrollToLine(_doc.HunkIndexes[0]);
            Invalidate();
        }

        public DiffViewMode Mode
        {
            get { return _mode; }
        }

        /// <summary>切换显示模式；保持当前内容位置，重建布局与搜索匹配。</summary>
        public void SetMode(DiffViewMode mode)
        {
            if (_mode == mode) return;
            int line = CurrentSourceLine();
            _mode = mode;
            RebuildLayout();
            FindMatches();
            _currentMatch = -1;
            if (line > 0) ScrollToLine(line);
            Invalidate();
        }

        public string SearchText
        {
            set
            {
                _searchText = value ?? string.Empty;
                FindMatches();
                Invalidate();
            }
        }

        public int MatchCount
        {
            get { return _matches.Count; }
        }

        public int CurrentMatchIndex
        {
            get { return _currentMatch; }
        }

        public bool MoveToNextMatch()
        {
            if (_matches.Count == 0) return false;
            _currentMatch = (_currentMatch + 1) % _matches.Count;
            ScrollToMatch(_matches[_currentMatch]);
            Invalidate();
            return true;
        }

        public bool MoveToPrevMatch()
        {
            if (_matches.Count == 0) return false;
            _currentMatch = (_currentMatch - 1 + _matches.Count) % _matches.Count;
            ScrollToMatch(_matches[_currentMatch]);
            Invalidate();
            return true;
        }

        public void MoveToNextHunk()
        {
            if (_doc == null || _doc.HunkIndexes.Count == 0) return;
            int currentLine = CurrentSourceLine();
            if (_mode == DiffViewMode.Unified)
            {
                foreach (int idx in _doc.HunkIndexes)
                {
                    if (idx > currentLine)
                    {
                        ScrollToLine(idx);
                        Invalidate();
                        return;
                    }
                }
                ScrollToLine(_doc.HunkIndexes[0]); // 循环回第一个差异
            }
            else
            {
                for (int i = 0; i < _pairs.Count; i++)
                {
                    if (_pairs[i].Kind == DiffPairKind.Hunk && _pairs[i].SourceLineIndex > currentLine)
                    {
                        ScrollToPair(i);
                        Invalidate();
                        return;
                    }
                }
                ScrollToPair(FirstHunkPairIndex()); // 循环回第一个差异
            }
            Invalidate();
        }

        public void MoveToPrevHunk()
        {
            if (_doc == null || _doc.HunkIndexes.Count == 0) return;
            int currentLine = CurrentSourceLine();
            if (_mode == DiffViewMode.Unified)
            {
                for (int i = _doc.HunkIndexes.Count - 1; i >= 0; i--)
                {
                    if (_doc.HunkIndexes[i] < currentLine)
                    {
                        ScrollToLine(_doc.HunkIndexes[i]);
                        Invalidate();
                        return;
                    }
                }
                ScrollToLine(_doc.HunkIndexes[_doc.HunkIndexes.Count - 1]);
            }
            else
            {
                for (int i = _pairs.Count - 1; i >= 0; i--)
                {
                    if (_pairs[i].Kind == DiffPairKind.Hunk && _pairs[i].SourceLineIndex < currentLine)
                    {
                        ScrollToPair(i);
                        Invalidate();
                        return;
                    }
                }
                ScrollToPair(LastHunkPairIndex());
            }
            Invalidate();
        }

        /// <summary>当前视口顶部对应的 DiffDocument.Lines 行索引（两种模式通用）。</summary>
        private int CurrentSourceLine()
        {
            int scrollY = -AutoScrollPosition.Y;
            int top = HeaderOffset + (_mode == DiffViewMode.Split ? _captionHeight : 0);
            int row = Math.Max(0, (scrollY - top) / Math.Max(1, _lineHeight));
            if (_mode == DiffViewMode.Unified)
                return row < _rows.Count ? _rows[row].LineIndex : 0;
            return _pairs != null && row < _pairs.Count ? _pairs[row].SourceLineIndex : 0;
        }

        private int FirstHunkPairIndex()
        {
            for (int i = 0; i < _pairs.Count; i++)
                if (_pairs[i].Kind == DiffPairKind.Hunk) return i;
            return 0;
        }

        private int LastHunkPairIndex()
        {
            for (int i = _pairs.Count - 1; i >= 0; i--)
                if (_pairs[i].Kind == DiffPairKind.Hunk) return i;
            return 0;
        }

        private void FindMatches()
        {
            _matches.Clear();
            _currentMatch = -1;
            if (_doc == null || _searchText.Length == 0) return;
            StringComparison cmp = StringComparison.OrdinalIgnoreCase;
            if (_mode == DiffViewMode.Unified)
            {
                for (int i = 0; i < _doc.Lines.Count; i++)
                {
                    string text = _doc.Lines[i].Text ?? string.Empty;
                    int pos = 0;
                    while (true)
                    {
                        int at = text.IndexOf(_searchText, pos, cmp);
                        if (at < 0) break;
                        _matches.Add(new SearchMatch { LineIndex = i, Start = at, Length = _searchText.Length });
                        pos = at + _searchText.Length;
                    }
                }
            }
            else
            {
                if (_pairs == null) return;
                for (int i = 0; i < _pairs.Count; i++)
                {
                    // A 栏：含全宽行（其文本存于 OldText）
                    AddPairMatches(i, 1, _pairs[i].OldText, cmp);
                    // B 栏：上下文 / 修改 / 仅 B
                    DiffPairKind k = _pairs[i].Kind;
                    if (k == DiffPairKind.Context || k == DiffPairKind.Modified || k == DiffPairKind.OnlyB)
                        AddPairMatches(i, 2, _pairs[i].NewText, cmp);
                }
            }
        }

        private void AddPairMatches(int pairIndex, int side, string text, StringComparison cmp)
        {
            if (string.IsNullOrEmpty(text)) return;
            int pos = 0;
            while (true)
            {
                int at = text.IndexOf(_searchText, pos, cmp);
                if (at < 0) break;
                _matches.Add(new SearchMatch
                {
                    PairIndex = pairIndex,
                    Side = side,
                    Start = at,
                    Length = _searchText.Length
                });
                pos = at + _searchText.Length;
            }
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            RebuildLayout();
            Invalidate();
        }

        private void UpdateScrollSize()
        {
            if (_mode == DiffViewMode.Unified)
                AutoScrollMinSize = new Size(0, HeaderOffset + _rows.Count * _lineHeight);
            else
                AutoScrollMinSize = new Size(_splitExtent * 2 + _dividerWidth,
                    HeaderOffset + _captionHeight + (_pairs != null ? _pairs.Count : 0) * _lineHeight);
        }

        /// <summary>按当前模式重建布局：统一模式切折行片段，左右模式测量最长行定横向滚动范围。</summary>
        private void RebuildLayout()
        {
            if (_mode == DiffViewMode.Split)
            {
                RebuildLayoutSplit();
                return;
            }

            _rows.Clear();
            _segments.Clear();
            if (_doc == null)
            {
                AutoScrollMinSize = new Size(0, 0);
                return;
            }

            int contentWidth = Math.Max(32, ClientSize.Width - _gutterWidth - UiTheme.Scale(16));
            for (int i = 0; i < _doc.Lines.Count; i++)
            {
                string text = _doc.Lines[i].Text ?? string.Empty;
                int pos = 0;
                int segment = 0;
                while (true)
                {
                    int take = CountFitting(text, pos, contentWidth);
                    if (take <= 0 && pos < text.Length) take = 1; // 单字符过宽也要推进，防死循环
                    string seg = text.Substring(pos, Math.Min(take, text.Length - pos));
                    _rows.Add(new PhysicalRow { LineIndex = i, Segment = segment });
                    _segments.Add(seg);
                    pos += seg.Length;
                    segment++;
                    if (pos >= text.Length) break;
                }
            }
            AutoScrollMinSize = new Size(0, HeaderOffset + _rows.Count * _lineHeight);
        }

        private void RebuildLayoutSplit()
        {
            int maxA = 0, maxB = 0;
            if (_pairs != null)
            {
                for (int i = 0; i < _pairs.Count; i++)
                {
                    DiffPair p = _pairs[i];
                    maxA = Math.Max(maxA, MeasureSplitText(p.OldText));
                    if (p.Kind == DiffPairKind.Context || p.Kind == DiffPairKind.Modified || p.Kind == DiffPairKind.OnlyB)
                        maxB = Math.Max(maxB, MeasureSplitText(p.NewText));
                }
            }
            // 两个内容区取同一滚动范围，两栏文本横向位移一致，视线不用来回换算
            _splitExtent = _splitGutter + Math.Max(maxA, maxB) + UiTheme.Scale(16);
            UpdateScrollSize();
        }

        /// <summary>整行测宽（左右模式不折行）。超长行截断测量防止卡顿。</summary>
        private static int MeasureSplitText(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            const int cap = 4096;
            if (text.Length > cap) text = text.Substring(0, cap);
            return TextRenderer.MeasureText(text, MonoFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        }

        /// <summary>从 pos 起，量出还能塞进 width 的最大字符数（贪心，用缓存宽度累加）。</summary>
        private int CountFitting(string text, int pos, int width)
        {
            int w = 0;
            int i = pos;
            while (i < text.Length)
            {
                int cw = CharWidth(text[i]);
                if (w + cw > width && i > pos) break;
                w += cw;
                i++;
                if (i - pos > 4096) break; // 防御超长行
            }
            return i - pos;
        }

        private void ScrollToMatch(SearchMatch m)
        {
            if (_mode == DiffViewMode.Unified) ScrollToLine(m.LineIndex);
            else ScrollToPair(m.PairIndex);
        }

        private void ScrollToLine(int lineIndex)
        {
            if (_mode == DiffViewMode.Split)
            {
                if (_pairs == null) return;
                for (int i = 0; i < _pairs.Count; i++)
                {
                    if (_pairs[i].SourceLineIndex == lineIndex)
                    {
                        ScrollToPair(i);
                        return;
                    }
                }
                return;
            }
            for (int r = 0; r < _rows.Count; r++)
            {
                if (_rows[r].LineIndex == lineIndex && _rows[r].Segment == 0)
                {
                    AutoScrollPosition = new Point(-AutoScrollPosition.X, Math.Max(0, HeaderOffset + r * _lineHeight));
                    return;
                }
            }
        }

        private void ScrollToPair(int pairIndex)
        {
            if (_pairs == null || pairIndex < 0 || pairIndex >= _pairs.Count) return;
            int y = HeaderOffset + _captionHeight + pairIndex * _lineHeight;
            AutoScrollPosition = new Point(-AutoScrollPosition.X, Math.Max(0, y));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var brush = new SolidBrush(UiTheme.Surface))
                e.Graphics.FillRectangle(brush, e.ClipRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_mode == DiffViewMode.Split)
            {
                PaintSplit(e);
                return;
            }
            PaintUnified(e);
        }

        private void PaintUnified(PaintEventArgs e)
        {
            if (_doc == null || _rows.Count == 0) return;
            Graphics g = e.Graphics;
            g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);

            int firstRow = Math.Max(0, (-AutoScrollPosition.Y) / _lineHeight - 1);
            int visible = ClientSize.Height / _lineHeight + 3;
            int lastRow = Math.Min(_rows.Count - 1, firstRow + visible);

            int textX = _gutterWidth;
            int topOffset = HeaderOffset;
            for (int r = firstRow; r <= lastRow; r++)
            {
                DiffLine line = _doc.Lines[_rows[r].LineIndex];
                string seg = _segments[r];
                int y = topOffset + r * _lineHeight;

                Color back, fore;
                GetUnifiedColors(line.Kind, out back, out fore);

                if (back != UiTheme.Surface)
                    using (var brush = new SolidBrush(back))
                        g.FillRectangle(brush, 0, y, ClientSize.Width, _lineHeight);

                if (_rows[r].Segment == 0)
                {
                    var flags = TextFormatFlags.NoPadding | TextFormatFlags.Right;
                    if (line.OldNo > 0)
                        TextRenderer.DrawText(g, line.OldNo.ToString(), MonoFont,
                            new Rectangle(UiTheme.Scale(8), y, _oldNoWidth, _lineHeight),
                            UiTheme.TextMuted, flags);
                    if (line.NewNo > 0)
                        TextRenderer.DrawText(g, line.NewNo.ToString(), MonoFont,
                            new Rectangle(UiTheme.Scale(8) + _oldNoWidth + UiTheme.Scale(8), y, _newNoWidth, _lineHeight),
                            UiTheme.TextMuted, flags);
                    string marker = line.Kind == DiffLineKind.Add ? "+" :
                                    line.Kind == DiffLineKind.Del ? "-" :
                                    line.Kind == DiffLineKind.Hunk ? "@" : " ";
                    TextRenderer.DrawText(g, marker, MonoFont,
                        new Rectangle(UiTheme.Scale(8) + _oldNoWidth + _newNoWidth + UiTheme.Scale(16), y,
                            _markerWidth + UiTheme.Scale(4), _lineHeight),
                        fore, TextFormatFlags.NoPadding);
                }

                var textRect = new Rectangle(textX, y, Math.Max(0, ClientSize.Width - textX), _lineHeight);
                TextRenderer.DrawText(g, seg, MonoFont, textRect, fore,
                    TextFormatFlags.NoPadding | TextFormatFlags.Left);

                DrawSearchHighlightsUnified(g, _rows[r].LineIndex, seg, textX, y, fore);
            }
        }

        private static void GetUnifiedColors(DiffLineKind kind, out Color back, out Color fore)
        {
            switch (kind)
            {
                case DiffLineKind.Add:
                    back = UiTheme.SuccessBg;
                    fore = Color.FromArgb(38, 98, 12);
                    break;
                case DiffLineKind.Del:
                    back = UiTheme.DangerBg;
                    fore = Color.FromArgb(130, 22, 20);
                    break;
                case DiffLineKind.Hunk:
                    back = UiTheme.PrimaryBg;
                    fore = UiTheme.TextSecondary;
                    break;
                case DiffLineKind.Meta:
                case DiffLineKind.NoNewline:
                    back = UiTheme.HeaderBg;
                    fore = UiTheme.TextMuted;
                    break;
                default:
                    back = UiTheme.Surface;
                    fore = UiTheme.Text;
                    break;
            }
        }

        private static readonly Color AddFore = Color.FromArgb(38, 98, 12);
        private static readonly Color DelFore = Color.FromArgb(130, 22, 20);

        /// <summary>左右对比模式绘制：A/B 两栏 + 中缝分隔线 + 列头。</summary>
        private void PaintSplit(PaintEventArgs e)
        {
            if (_pairs == null || _pairs.Count == 0) return;
            Graphics g = e.Graphics;
            int scrollY = -AutoScrollPosition.Y;
            int scrollX = -AutoScrollPosition.X;
            int clientW = ClientSize.Width;
            int paneW = Math.Max(1, (clientW - _dividerWidth) / 2);
            int rightX = paneW + _dividerWidth;
            int contentTop = HeaderOffset + _captionHeight;

            int firstRow = Math.Max(0, (scrollY - contentTop) / _lineHeight - 1);
            int visible = ClientSize.Height / _lineHeight + 3;
            int lastRow = Math.Min(_pairs.Count - 1, firstRow + visible);

            for (int r = firstRow; r <= lastRow; r++)
            {
                DiffPair p = _pairs[r];
                int y = contentTop + r * _lineHeight - scrollY;
                if (y + _lineHeight <= HeaderOffset || y > ClientSize.Height) continue;

                if (p.Kind == DiffPairKind.Meta || p.Kind == DiffPairKind.Hunk || p.Kind == DiffPairKind.NoNewline)
                {
                    Color back, fore;
                    if (p.Kind == DiffPairKind.Hunk) { back = UiTheme.PrimaryBg; fore = UiTheme.TextSecondary; }
                    else { back = UiTheme.HeaderBg; fore = UiTheme.TextMuted; }
                    using (var brush = new SolidBrush(back))
                        g.FillRectangle(brush, 0, y, clientW, _lineHeight);
                    var textRect = new Rectangle(UiTheme.Scale(8) - scrollX, y,
                        Math.Max(0, clientW + _splitExtent), _lineHeight);
                    TextRenderer.DrawText(g, p.OldText, MonoFont, textRect, fore,
                        TextFormatFlags.NoPadding | TextFormatFlags.Left |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoClipping);
                    DrawSearchHighlightsSplit(g, r, 1, UiTheme.Scale(8) - scrollX, y, fore,
                        new Rectangle(0, y, clientW, _lineHeight));
                    continue;
                }

                DrawPaneCell(g, p, r, true, new Rectangle(0, y, paneW, _lineHeight), scrollX);
                DrawPaneCell(g, p, r, false, new Rectangle(rightX, y, paneW, _lineHeight), scrollX);
            }

            // 列头（内容坐标随纵向滚动，后画以盖住滚过的内容）
            int capY = HeaderOffset - scrollY;
            if (capY + _captionHeight > HeaderOffset && capY < ClientSize.Height)
            {
                DrawCaption(g, SideACaption, new Rectangle(0, capY, paneW, _captionHeight));
                DrawCaption(g, SideBCaption, new Rectangle(rightX, capY, paneW, _captionHeight));
            }

            // 中缝分隔线（视图坐标固定）
            using (var brush = new SolidBrush(UiTheme.BorderLight))
                g.FillRectangle(brush, paneW, HeaderOffset, _dividerWidth, ClientSize.Height - HeaderOffset);
        }

        private void DrawCaption(Graphics g, string text, Rectangle rect)
        {
            using (var brush = new SolidBrush(UiTheme.HeaderBg))
                g.FillRectangle(brush, rect);
            using (var pen = new Pen(UiTheme.Border))
                g.DrawLine(pen, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
            var textRect = new Rectangle(rect.X + UiTheme.Scale(8), rect.Y,
                Math.Max(0, rect.Width - UiTheme.Scale(16)), rect.Height);
            TextRenderer.DrawText(g, text, Font, textRect, UiTheme.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        /// <summary>左右模式的一个单元格（A 栏或 B 栏）：行号 + 标记固定，文本随横向滚动并裁剪。</summary>
        private void DrawPaneCell(Graphics g, DiffPair p, int row, bool sideA, Rectangle cell, int scrollX)
        {
            bool hasText = sideA
                ? (p.Kind == DiffPairKind.Context || p.Kind == DiffPairKind.Modified || p.Kind == DiffPairKind.OnlyA)
                : (p.Kind == DiffPairKind.Context || p.Kind == DiffPairKind.Modified || p.Kind == DiffPairKind.OnlyB);

            Color back, fore;
            if (!hasText)
            {
                back = UiTheme.HeaderBg;   // 该侧不存在的行：灰底留空
                fore = UiTheme.TextMuted;
            }
            else if (p.Kind == DiffPairKind.Context)
            {
                back = UiTheme.Surface;
                fore = UiTheme.Text;
            }
            else if (sideA)
            {
                back = UiTheme.DangerBg;
                fore = DelFore;
            }
            else
            {
                back = UiTheme.SuccessBg;
                fore = AddFore;
            }

            using (var brush = new SolidBrush(back))
                g.FillRectangle(brush, cell);

            // 行号 + 标记：随栏固定，不随横向滚动
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.Right;
            int no = sideA ? p.OldNo : p.NewNo;
            if (no > 0)
                TextRenderer.DrawText(g, no.ToString(), MonoFont,
                    new Rectangle(cell.X + UiTheme.Scale(8), cell.Y, _oldNoWidth, cell.Height),
                    UiTheme.TextMuted, flags);
            string marker = p.Kind == DiffPairKind.Context ? " " :
                (sideA ? (p.Kind == DiffPairKind.OnlyA || p.Kind == DiffPairKind.Modified ? "-" : " ")
                       : (p.Kind == DiffPairKind.OnlyB || p.Kind == DiffPairKind.Modified ? "+" : " "));
            TextRenderer.DrawText(g, marker, MonoFont,
                new Rectangle(cell.X + UiTheme.Scale(8) + _oldNoWidth + UiTheme.Scale(8), cell.Y,
                    _markerWidth + UiTheme.Scale(4), cell.Height),
                fore, TextFormatFlags.NoPadding);

            // 文本：横向滚动共享偏移，裁剪交给 SetClip（矩形放宽 + SingleLine 防止 DrawText 自动折行）
            string text = sideA ? p.OldText : p.NewText;
            int textX = cell.X + _splitGutter - scrollX;
            var textRect = new Rectangle(textX, cell.Y,
                Math.Max(0, cell.Width + scrollX + _splitExtent), cell.Height);
            g.SetClip(cell);
            if (hasText && text.Length > 0)
                TextRenderer.DrawText(g, text, MonoFont, textRect, fore,
                    TextFormatFlags.NoPadding | TextFormatFlags.Left |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoClipping);
            DrawSearchHighlightsSplit(g, row, sideA ? 1 : 2, textX, cell.Y, fore, cell);
            g.ResetClip();
        }

        private void DrawSearchHighlightsUnified(Graphics g, int lineIndex, string seg, int x, int y, Color fore)
        {
            if (_searchText.Length == 0) return;
            foreach (SearchMatch m in _matches)
            {
                if (m.LineIndex != lineIndex) continue;
                int start = m.Start, length = m.Length;
                // 匹配可能跨折行片段，裁剪到本片段内
                int segStart = start;                      // 匹配在逻辑行内的起点
                if (segStart >= seg.Length) continue;      // 本片段之前（简化：跨片段匹配只高亮起始片段）
                int len = Math.Min(length, seg.Length - segStart);
                string prefix = seg.Substring(0, segStart);
                string hit = seg.Substring(segStart, len);
                int px = x + TextRenderer.MeasureText(prefix, MonoFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                int pw = TextRenderer.MeasureText(hit, MonoFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                bool current = _currentMatch >= 0 && _matches[_currentMatch] == m;
                using (var brush = new SolidBrush(current ? Color.FromArgb(255, 197, 61) : Color.FromArgb(255, 229, 143)))
                    g.FillRectangle(brush, px, y, pw, _lineHeight);
                TextRenderer.DrawText(g, hit, MonoFont, new Rectangle(px, y, pw + 2, _lineHeight),
                    UiTheme.Text, TextFormatFlags.NoPadding);
            }
        }

        private void DrawSearchHighlightsSplit(Graphics g, int pairIndex, int side, int x, int y, Color fore, Rectangle clip)
        {
            if (_searchText.Length == 0) return;
            foreach (SearchMatch m in _matches)
            {
                if (m.PairIndex != pairIndex || m.Side != side) continue;
                string text = side == 2 ? _pairs[pairIndex].NewText : _pairs[pairIndex].OldText;
                int start = m.Start, length = m.Length;
                if (start >= text.Length) continue;
                int len = Math.Min(length, text.Length - start);
                string prefix = text.Substring(0, start);
                string hit = text.Substring(start, len);
                int px = x + TextRenderer.MeasureText(prefix, MonoFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                int pw = TextRenderer.MeasureText(hit, MonoFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                bool current = _currentMatch >= 0 && _matches[_currentMatch] == m;
                using (var brush = new SolidBrush(current ? Color.FromArgb(255, 197, 61) : Color.FromArgb(255, 229, 143)))
                    g.FillRectangle(brush, px, y, pw, _lineHeight);
                TextRenderer.DrawText(g, hit, MonoFont, new Rectangle(px, y, pw + 2, _lineHeight),
                    UiTheme.Text, TextFormatFlags.NoPadding);
            }
        }
    }
}
