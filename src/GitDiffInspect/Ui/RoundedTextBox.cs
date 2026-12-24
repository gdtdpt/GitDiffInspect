using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// Ant Design 风格圆角输入框：无边框 TextBox 内嵌于自绘圆角面板，
    /// 聚焦时主色描边 + 浅色外圈，只读态灰底。
    /// </summary>
    internal sealed class RoundedTextBox : Panel
    {
        private readonly TextBox _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Font = UiTheme.FontBody
        };
        private bool _focused;

        public RoundedTextBox()
        {
            BackColor = UiTheme.Surface;
            ForeColor = UiTheme.Text;
            // 左右为 antd Input 的 12px 内边距；上下各留 1px 露出边框线（内嵌 TextBox 不能 Dock=Fill，
            // 否则其原生背景会盖住面板的顶部边框），改为手动垂直居中。
            Padding = new Padding(UiTheme.FieldPaddingX, 1, UiTheme.FieldPaddingX, 1);
            _inner.ForeColor = UiTheme.Text;
            _inner.BackColor = UiTheme.Surface;
            Controls.Add(_inner);
            PositionInner();
            _inner.TextChanged += delegate { OnTextChanged(EventArgs.Empty); };
            _inner.GotFocus += delegate { _focused = true; Invalidate(); };
            _inner.LostFocus += delegate { _focused = false; Invalidate(); };
            MinimumSize = new Size(0, UiTheme.ControlHeight);
            Height = UiTheme.ControlHeight;
            Margin = new Padding(0);
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw, true);
        }

        private void PositionInner()
        {
            _inner.SetBounds(Padding.Left,
                Math.Max(1, (Height - _inner.Height) / 2),
                Math.Max(0, Width - Padding.Horizontal),
                _inner.Height);
            _inner.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            PositionInner();
        }

        public override string Text
        {
            get { return _inner.Text; }
            set { _inner.Text = value; }
        }

        public bool ReadOnly
        {
            get { return _inner.ReadOnly; }
            set
            {
                _inner.ReadOnly = value;
                BackColor = value ? UiTheme.HeaderBg : UiTheme.Surface;
                _inner.BackColor = BackColor;
                _inner.ForeColor = value ? UiTheme.TextSecondary : UiTheme.Text;
                Invalidate();
            }
        }

        private string _placeholder = string.Empty;

        /// <summary>占位提示（.NET 4.6.2 无 PlaceholderText，走 EM_SETCUEBANNER）。</summary>
        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? string.Empty;
                if (IsHandleCreated)
                    SetCueBanner(_placeholder);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool SendMessage(IntPtr hWnd, int msg, bool wParam, string lParam);

        private void SetCueBanner(string text)
        {
            SendMessage(_inner.Handle, 0x1501, true, text); // EM_SETCUEBANNER
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_placeholder.Length > 0)
                SetCueBanner(_placeholder);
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
            if (_focused)
            {
                var glowRect = new Rectangle(-2, -2, Width + 3, Height + 3);
                using (GraphicsPath glow = UiTheme.RoundRect(glowRect, UiTheme.CornerRadius + 2))
                using (var pen = new Pen(Color.FromArgb(64, UiTheme.Primary)))
                    g.DrawPath(pen, glow);
            }

            using (GraphicsPath path = UiTheme.RoundRect(rect, UiTheme.CornerRadius))
            {
                using (var brush = new SolidBrush(BackColor))
                    g.FillPath(brush, path);
                using (var pen = new Pen(_focused ? UiTheme.Primary : UiTheme.Border))
                    g.DrawPath(pen, path);
            }
        }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            _inner.BackColor = BackColor;
        }
    }
}
