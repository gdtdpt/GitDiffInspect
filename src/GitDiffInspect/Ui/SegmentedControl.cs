using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// Ant Design Segmented 风格分段选择器：灰底圆角容器 + 白色描边选中胶囊。
    /// SelectedChanged 仅在鼠标点击切换时触发；编程赋值 SelectedIndex 不触发事件。
    /// </summary>
    internal sealed class SegmentedControl : Control
    {
        private readonly string[] _items;
        private readonly int[] _itemWidths;
        private int _selectedIndex;
        private int _hoverIndex = -1;

        public event EventHandler SelectedChanged;

        public SegmentedControl(params string[] items)
        {
            if (items == null || items.Length == 0) throw new ArgumentException("items");
            _items = items;
            _itemWidths = new int[items.Length];
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.FontBody;
            Height = UiTheme.ControlHeight;
            RecalcWidth();
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int v = Math.Max(0, Math.Min(_items.Length - 1, value));
                if (_selectedIndex != v)
                {
                    _selectedIndex = v;
                    Invalidate();
                }
            }
        }

        private void RecalcWidth()
        {
            int total = 2; // 容器左右描边
            for (int i = 0; i < _items.Length; i++)
            {
                _itemWidths[i] = TextRenderer.MeasureText(_items[i], Font, Size.Empty,
                    TextFormatFlags.NoPadding).Width + UiTheme.Scale(28);
                total += _itemWidths[i];
            }
            Width = total;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            RecalcWidth();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 由 OnPaint 统一绘制父背景与圆角主体，避免原生背景露出直角
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var parentBg = new SolidBrush(Parent != null ? Parent.BackColor : UiTheme.Surface))
                g.FillRectangle(parentBg, ClientRectangle);

            // 容器：白底 + 1px 描边圆角
            var container = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var brush = new SolidBrush(UiTheme.Surface))
                using (GraphicsPath path = UiTheme.RoundRect(container, UiTheme.CornerRadius))
                    g.FillPath(brush, path);

            int radius = Math.Max(2, UiTheme.CornerRadius - 1);

            // 项间细分隔线（先画，选中块会盖住相邻处）
            int sx = 0;
            for (int i = 0; i < _items.Length; i++)
            {
                if (i > 0 && i != _selectedIndex && i - 1 != _selectedIndex)
                    using (var pen = new Pen(UiTheme.BorderLight))
                        g.DrawLine(pen, sx, UiTheme.Scale(6), sx, Height - UiTheme.Scale(6));
                sx += _itemWidths[i];
            }

            // 选中项：实心主色块，贴容器描边内缘（antd Radio.Group button 形态：
            // 只有贴容器外缘的角随容器圆角，内侧角为直角）
            int x = 0;
            int last = _items.Length - 1;
            for (int i = 0; i < _items.Length; i++)
            {
                int outer = i == 0 ? radius : 0;
                int outerR = i == last ? radius : 0;
                if (i == _selectedIndex)
                {
                    var block = new Rectangle(x, 1, _itemWidths[i] - 1, Height - 3);
                    using (var brush = new SolidBrush(UiTheme.Primary))
                        using (GraphicsPath blockPath = RoundRectCorners(block, outer, outerR, outerR, outer))
                            g.FillPath(brush, blockPath);
                }
                else if (_hoverIndex == i)
                {
                    var hoverBlock = new Rectangle(x + 1, 2, _itemWidths[i] - 2, Height - 5);
                    using (var brush = new SolidBrush(UiTheme.HeaderBg))
                        using (GraphicsPath hoverPath = RoundRectCorners(hoverBlock, outer, outerR, outerR, outer))
                            g.FillPath(brush, hoverPath);
                }
                x += _itemWidths[i];
            }

            // 容器描边最后画，压住选中块与容器边缘的重叠
            using (var pen = new Pen(UiTheme.Border))
                using (GraphicsPath borderPath = UiTheme.RoundRect(container, UiTheme.CornerRadius))
                    g.DrawPath(pen, borderPath);

            // 文字
            x = 0;
            for (int i = 0; i < _items.Length; i++)
            {
                Color fore = i == _selectedIndex ? UiTheme.Surface
                    : (_hoverIndex == i ? UiTheme.Text : UiTheme.TextSecondary);
                var textRect = new Rectangle(x, 0, _itemWidths[i], Height);
                TextRenderer.DrawText(g, _items[i], Font, textRect, fore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                x += _itemWidths[i];
            }
        }

        /// <summary>四角半径各自可控的圆角矩形（顺时针：右上、右下、左下、左上）。</summary>
        private static GraphicsPath RoundRectCorners(Rectangle r, int tl, int tr, int br, int bl)
        {
            var path = new GraphicsPath();
            int x0 = r.X, y0 = r.Y, x1 = r.Right, y1 = r.Bottom;
            path.StartFigure();
            path.AddLine(x0 + tl, y0, x1 - tr, y0);
            if (tr > 0) path.AddArc(x1 - tr * 2, y0, tr * 2, tr * 2, 270, 90);
            path.AddLine(x1, y0 + tr, x1, y1 - br);
            if (br > 0) path.AddArc(x1 - br * 2, y1 - br * 2, br * 2, br * 2, 0, 90);
            path.AddLine(x1 - br, y1, x0 + bl, y1);
            if (bl > 0) path.AddArc(x0, y1 - bl * 2, bl * 2, bl * 2, 90, 90);
            path.AddLine(x0, y1 - bl, x0, y0 + tl);
            if (tl > 0) path.AddArc(x0, y0, tl * 2, tl * 2, 180, 90);
            path.CloseFigure();
            return path;
        }

        private int HitTest(Point p)
        {
            int x = 0;
            for (int i = 0; i < _items.Length; i++)
            {
                if (p.X >= x && p.X < x + _itemWidths[i]) return i;
                x += _itemWidths[i];
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitTest(e.Location);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                Invalidate();
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            int idx = HitTest(PointToClient(Cursor.Position));
            if (idx >= 0 && idx != _selectedIndex)
            {
                _selectedIndex = idx;
                Invalidate();
                EventHandler handler = SelectedChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }
    }
}
