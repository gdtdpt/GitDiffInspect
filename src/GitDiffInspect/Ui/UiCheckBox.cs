using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// Ant Design 风格复选框：16px 方框、4px 圆角、选中主色实底 + 白色对勾，
    /// 方框与文字间距 8px，hover 主色描边。替代原生 WinForms CheckBox 外观。
    /// </summary>
    internal sealed class UiCheckBox : Control
    {
        private bool _checked;
        private bool _hover;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                var handler = CheckedChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public UiCheckBox()
        {
            ForeColor = UiTheme.Text;
            Cursor = Cursors.Hand;
            Height = UiTheme.ControlHeight;
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
        }

        private int BoxLeft
        {
            get { return 0; }
        }

        private Rectangle BoxRect
        {
            get
            {
                int box = UiTheme.CheckBoxSize;
                return new Rectangle(BoxLeft, (Height - box) / 2, box, box);
            }
        }

        public override string Text
        {
            get { return base.Text; }
            set
            {
                base.Text = value;
                int textWidth = string.IsNullOrEmpty(value)
                    ? 0
                    : TextRenderer.MeasureText(value, UiTheme.FontBody).Width;
                int gap = UiTheme.Space;
                Width = UiTheme.CheckBoxSize + gap + textWidth + UiTheme.Scale(2);
                Invalidate();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 由 OnPaint 统一绘制父背景，避免方框圆角外露出直角底色
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var parentBg = new SolidBrush(Parent != null ? Parent.BackColor : UiTheme.Surface))
                g.FillRectangle(parentBg, ClientRectangle);

            Rectangle box = BoxRect;
            Color border = _checked ? UiTheme.Primary : (_hover && Enabled ? UiTheme.Primary : UiTheme.Border);
            using (GraphicsPath path = UiTheme.RoundRect(box, UiTheme.CheckBoxRadius))
            {
                using (var brush = new SolidBrush(_checked && Enabled ? UiTheme.Primary : UiTheme.Surface))
                    g.FillPath(brush, path);
                using (var pen = new Pen(_checked && !Enabled ? UiTheme.Border : border))
                    g.DrawPath(pen, path);
            }

            if (_checked)
            {
                // 白色对勾，绘制在圆角框内
                int cx = box.Left + box.Width / 2;
                int cy = box.Top + box.Height / 2;
                int half = Math.Max(3, UiTheme.Scale(4));
                using (var pen = new Pen(Color.White, UiTheme.Scale(2)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx - half, cy, cx - half / 2, cy + half / 2);
                    g.DrawLine(pen, cx - half / 2, cy + half / 2, cx + half, cy - half / 2);
                }
            }

            if (!string.IsNullOrEmpty(Text))
            {
                var textRect = new Rectangle(box.Right + UiTheme.Space, 0,
                    Width - box.Right - UiTheme.Space, Height);
                TextRenderer.DrawText(g, Text, UiTheme.FontBody, textRect,
                    Enabled ? ForeColor : UiTheme.TextMuted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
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
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Enabled) Checked = !Checked;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }
    }
}
