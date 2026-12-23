using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// Ant Design 风格自绘按钮：6px 圆角，主色实心 / 白底描边两种形态，
    /// 完整的 hover / pressed / disabled 状态。
    /// </summary>
    internal sealed class UiButton : Button
    {
        private bool _hover;
        private bool _pressed;

        public bool Primary { get; set; }

        public UiButton()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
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
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fore;
            using (GraphicsPath path = UiTheme.RoundRect(rect, UiTheme.CornerRadius))
            {
                Color fill, border;
                if (!Enabled)
                {
                    fill = UiTheme.HeaderBg;
                    border = UiTheme.BorderLight;
                    fore = UiTheme.TextMuted;
                }
                else if (Primary)
                {
                    fill = _pressed ? UiTheme.PrimaryPressed : (_hover ? UiTheme.PrimaryHover : UiTheme.Primary);
                    border = fill;
                    fore = UiTheme.Surface;
                }
                else
                {
                    fill = _pressed ? UiTheme.HeaderBg : UiTheme.Surface;
                    border = _hover ? UiTheme.Primary : UiTheme.Border;
                    fore = _hover ? UiTheme.Primary : UiTheme.Text;
                }

                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
                if (border != fill)
                    using (var pen = new Pen(border))
                        g.DrawPath(pen, path);
                if (Focused && Enabled && !Primary)
                    using (var pen = new Pen(UiTheme.Primary))
                        g.DrawPath(pen, path);
            }

            var textRect = new Rectangle(0, 0, Width, Height);
            TextRenderer.DrawText(g, Text, Font, textRect, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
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
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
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
    }
}
