using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// Ant Design 风格圆角提示条（如确认条）：圆角背景 + 可选边框。
    /// </summary>
    internal sealed class RoundedPanel : Panel
    {
        public Color BorderColor { get; set; } = Color.Transparent;

        public RoundedPanel()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Surface;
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
            using (GraphicsPath path = UiTheme.RoundRect(rect, UiTheme.CornerRadius))
            {
                using (var brush = new SolidBrush(BackColor))
                    g.FillPath(brush, path);
                if (BorderColor != Color.Transparent)
                    using (var pen = new Pen(BorderColor))
                        g.DrawPath(pen, path);
            }
        }
    }
}
