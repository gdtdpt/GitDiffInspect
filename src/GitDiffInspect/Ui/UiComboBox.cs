using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// Ant Design 风格的只读下拉框：6px 圆角、1px 边框、右侧明确的下拉箭头、聚焦主色描边。
    /// 原生 FlatStyle.Flat 的 ComboBox 边框过淡、箭头按钮过小，视觉上容易被误认为孤立的点。
    /// </summary>
    internal sealed class UiComboBox : ComboBox
    {
        private static readonly int ItemPadding = UiTheme.FieldPaddingX;
        private static readonly int ArrowWidth = UiTheme.Scale(26);

        private bool _hover;
        private bool _pushed;

        public UiComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            IntegralHeight = false;
            ItemHeight = UiTheme.ComboBoxItemHeight;
            DropDownHeight = UiTheme.ControlHeight * 8;
            MinimumSize = new Size(0, UiTheme.ControlHeight);
            Margin = new Padding(0);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                base.OnDrawItem(e);
                return;
            }

            Rectangle bounds = e.Bounds;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color bg = selected ? UiTheme.PrimaryBg : UiTheme.Surface;

            using (var brush = new SolidBrush(bg))
                e.Graphics.FillRectangle(brush, bounds);

            string text = GetItemText(Items[e.Index]) ?? string.Empty;
            var textRect = new Rectangle(bounds.Left + ItemPadding, bounds.Top,
                Math.Max(0, bounds.Width - ItemPadding * 2), bounds.Height);
            TextRenderer.DrawText(e.Graphics, text, UiTheme.FontBody, textRect,
                UiTheme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color border = Focused || _hover ? UiTheme.Primary : UiTheme.Border;
            Color parent = Parent != null ? Parent.BackColor : UiTheme.Surface;

            using (var bg = new SolidBrush(parent))
                g.FillRectangle(bg, ClientRectangle);

            using (GraphicsPath path = UiTheme.RoundRect(rect, UiTheme.CornerRadius))
            {
                using (var brush = new SolidBrush(Enabled ? UiTheme.Surface : UiTheme.HeaderBg))
                    g.FillPath(brush, path);

                // 箭头区与分隔线裁剪在圆角路径内
                var arrowRect = new Rectangle(Width - ArrowWidth, 0, ArrowWidth, Height);
                Region oldClip = g.Clip;
                g.SetClip(path);
                using (var arrowBg = new SolidBrush(Enabled
                    ? (_pushed ? UiTheme.PrimaryBg : UiTheme.HeaderBg)
                    : Color.FromArgb(245, 245, 245)))
                    g.FillRectangle(arrowBg, arrowRect);
                using (var pen = new Pen(UiTheme.BorderLight))
                    g.DrawLine(pen, arrowRect.Left, 1, arrowRect.Left, Height - 2);
                g.Clip = oldClip;
                oldClip.Dispose();

                using (var pen = new Pen(border))
                    g.DrawPath(pen, path);
            }

            int cx = Width - ArrowWidth / 2;
            int cy = Height / 2;
            int w = UiTheme.Scale(5);
            int h = UiTheme.Scale(2);
            Point[] triangle =
            {
                new Point(cx - w, cy - h),
                new Point(cx + w, cy - h),
                new Point(cx, cy + h + UiTheme.SpaceXs / 2)
            };
            using (var brush = new SolidBrush(Enabled ? UiTheme.TextSecondary : UiTheme.TextMuted))
                g.FillPolygon(brush, triangle);

            string text = SelectedIndex >= 0 ? GetItemText(SelectedItem) : (Text ?? string.Empty);
            var textRect = new Rectangle(ItemPadding, 0,
                Math.Max(0, Width - ArrowWidth - ItemPadding * 2), Height);
            TextRenderer.DrawText(g, text, UiTheme.FontBody, textRect,
                Enabled ? UiTheme.Text : UiTheme.TextMuted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pushed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _pushed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pushed = false;
            Invalidate();
        }
    }
}
