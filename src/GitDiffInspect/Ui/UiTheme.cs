using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// 统一视觉 token：参照 Ant Design 的 8px 间距体系、32px 控件高度、6px 圆角。
    /// 所有窗体与控件样式集中在此，避免各处硬编码导致拥挤或不一致。
    /// 所有尺寸均按当前 DPI 换算（100% DPI → 32px 控件高，200% DPI → 38px）。
    /// </summary>
    internal static class UiTheme
    {
        /// <summary>antd 基准字号 14px（=10.5pt）、标题 16px（=12pt）。</summary>
        public static readonly Font FontBody = new Font("Microsoft YaHei UI", 10.5F);
        public static readonly Font FontHeading = new Font("Microsoft YaHei UI", 12F);

        public const int SpaceXs = 4;
        public const int Space = 8;
        public const int SpaceLg = 16;

        /// <summary>
        /// 组件高度对齐 antd：默认组件高 32px 逻辑像素，经 DPI 缩放为物理像素
        /// （100% DPI → 32px，200% DPI → 64px）。此前按文字高度推算（38 物理像素 @200%），
        /// 文字占控件高度 63%，上下仅剩约 3.5 逻辑像素留白，是「扁、挤」的根因。
        /// </summary>
        public static readonly int ControlHeight = Scale(32);

        /// <summary>表格行高对齐 antd Table 紧凑规格 39px 逻辑像素。</summary>
        public static readonly int GridRowHeight = Scale(39);

        /// <summary>标签文字的自然高度（不额外留白，标签与控件的间距由 LabelGap 负责）。</summary>
        public static readonly int LabelRowHeight = ComputeTextPixels();

        /// <summary>标签与控件之间的垂直间距（antd 垂直表单 label 下方 8px）。</summary>
        public static readonly int LabelGap = Scale(8);

        /// <summary>字段组之间的垂直间距（antd form item 间距，紧凑表单取 16px）。</summary>
        public static readonly int FormGap = Scale(16);

        /// <summary>输入框 / 下拉框内左右边距（antd v5 Input/Select padding 11px）。</summary>
        public static readonly int FieldPaddingX = Scale(11);

        /// <summary>按钮内左右边距（antd v5 Button padding 0 15px）。</summary>
        public static readonly int ButtonPaddingX = Scale(15);

        /// <summary>复选框方框尺寸（antd Checkbox 16px）。</summary>
        public static readonly int CheckBoxSize = Scale(16);

        /// <summary>复选框方框圆角（antd Checkbox borderRadius 4px）。</summary>
        public static readonly int CheckBoxRadius = Scale(4);

        /// <summary>顶栏卡片内边距（antd Card 紧凑 padding 20px）。</summary>
        public static readonly int CardPadding = Scale(20);

        /// <summary>antd 圆角 6px，按 DPI 换算为物理像素。</summary>
        public static readonly int CornerRadius = Scale(6);

        /// <summary>
        /// ComboBox 的 ItemHeight：原生 ComboBox 高度 = ItemHeight + 边框开销，
        /// 动态测量开销后回推，保证 ComboBox 实际高度与 ControlHeight 严格一致，
        /// 否则会溢出控件行、压住下一行标签。
        /// </summary>
        public static readonly int ComboBoxItemHeight = ComputeComboBoxItemHeight();

        public static int Scale(int px)
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                return Math.Max(px, (int)Math.Round(px * g.DpiX / 96F));
        }

        public static Size ScaleSize(int width, int height)
        {
            return new Size(Scale(width), Scale(height));
        }

        /// <summary>构造圆角矩形路径。</summary>
        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = Math.Max(2, radius * 2);
            if (r.Width < d || r.Height < d)
                radius = Math.Max(1, Math.Min(r.Width, r.Height) / 2 - 1);
            d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static int ComputeTextPixels()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                return (int)Math.Ceiling(FontBody.Size * g.DpiY / 72F);
        }

        private static int ComputeComboBoxItemHeight()
        {
            using (var probe = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                DrawMode = DrawMode.OwnerDrawFixed,
                IntegralHeight = false,
                ItemHeight = 100
            })
            {
                _ = probe.Handle; // 强制创建句柄以获得真实高度
                int chrome = probe.Height - 100;
                return Math.Max(8, ControlHeight - chrome);
            }
        }

        public static readonly Color PageBg = Color.FromArgb(245, 245, 245);
        public static readonly Color Surface = Color.White;
        public static readonly Color Border = Color.FromArgb(217, 217, 217);
        public static readonly Color BorderLight = Color.FromArgb(240, 240, 240);
        public static readonly Color Text = Color.FromArgb(38, 38, 38);
        public static readonly Color TextSecondary = Color.FromArgb(89, 89, 89);
        public static readonly Color TextMuted = Color.FromArgb(140, 140, 140);
        public static readonly Color HeaderBg = Color.FromArgb(250, 250, 250);

        public static readonly Color Primary = Color.FromArgb(22, 119, 255);
        public static readonly Color PrimaryHover = Color.FromArgb(47, 138, 255);
        public static readonly Color PrimaryPressed = Color.FromArgb(9, 88, 217);
        public static readonly Color PrimaryBg = Color.FromArgb(230, 242, 255);
        public static readonly Color Success = Color.FromArgb(82, 196, 26);
        public static readonly Color SuccessBg = Color.FromArgb(246, 255, 237);
        public static readonly Color SuccessBorder = Color.FromArgb(183, 235, 143);
        public static readonly Color Warning = Color.FromArgb(180, 110, 0);
        public static readonly Color WarningBg = Color.FromArgb(255, 251, 230);
        public static readonly Color WarningBorder = Color.FromArgb(250, 173, 20);
        public static readonly Color Danger = Color.FromArgb(255, 77, 79);
        public static readonly Color DangerBg = Color.FromArgb(255, 242, 240);

        public static Label CreateFieldLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = FontBody,
                ForeColor = TextSecondary,
                Margin = new Padding(0, 0, 0, SpaceXs),
                Padding = new Padding(0)
            };
        }

        public static Label CreateStatusLabel(string text = "")
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                AutoEllipsis = true,
                Font = FontBody,
                ForeColor = TextSecondary,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0)
            };
        }

        /// <summary>圆角输入框（无边框 TextBox 内嵌于自绘圆角面板，聚焦主色描边）。</summary>
        public static RoundedTextBox CreateTextBox(bool readOnly = false)
        {
            var box = new RoundedTextBox { ReadOnly = readOnly };
            return box;
        }

        public static ComboBox CreateComboBox()
        {
            return new UiComboBox();
        }

        /// <summary>
        /// antd 按钮：宽度由「文字宽 + 左右各 15px padding」决定，无固定 min-width；
        /// 两个汉字自动插入空格（「确 定」「取 消」）。minWidth 仅作可选下限，同样按 DPI 缩放。
        /// </summary>
        public static Button CreateButton(string text, bool primary = false, int minWidth = 0)
        {
            string display = InsertCjkSpace(text);
            int textWidth = TextRenderer.MeasureText(display, FontBody).Width;
            int width = Math.Max(Scale(minWidth), textWidth + ButtonPaddingX * 2);
            return new UiButton
            {
                Text = display,
                Primary = primary,
                Font = FontBody,
                AutoSize = false,
                Size = new Size(width, ControlHeight),
                MinimumSize = new Size(width, ControlHeight),
                Margin = new Padding(0),
                Cursor = Cursors.Hand
            };
        }

        /// <summary>antd 中文语境：恰好两个汉字的文案自动插入空格。</summary>
        private static string InsertCjkSpace(string text)
        {
            if (!string.IsNullOrEmpty(text) && text.Length == 2
                && IsCjk(text[0]) && IsCjk(text[1]))
                return text[0] + " " + text[1];
            return text;
        }

        private static bool IsCjk(char c)
        {
            return c >= 0x4E00 && c <= 0x9FFF;
        }

        public static void StyleGrid(DataGridView grid)
        {
            grid.BackgroundColor = Surface;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.GridColor = BorderLight;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.RowHeadersVisible = false;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.ScrollBars = ScrollBars.Vertical;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.ColumnHeadersDefaultCellStyle.BackColor = HeaderBg;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = HeaderBg;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(Scale(8), Scale(4), Scale(8), Scale(4));
            grid.ColumnHeadersDefaultCellStyle.Font = FontBody;
            grid.DefaultCellStyle.BackColor = Surface;
            grid.DefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.SelectionBackColor = PrimaryBg;
            grid.DefaultCellStyle.SelectionForeColor = Text;
            grid.DefaultCellStyle.Padding = new Padding(Scale(8), 0, Scale(8), 0);
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            grid.DefaultCellStyle.Font = FontBody;
            grid.RowTemplate.Height = GridRowHeight;
        }
    }
}
