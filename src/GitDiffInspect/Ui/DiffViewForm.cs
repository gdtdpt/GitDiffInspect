using System;
using System.Drawing;
using System.Windows.Forms;
using GitDiffInspect.Core;

namespace GitDiffInspect.Ui
{
    /// <summary>
    /// 差异视图窗口：顶部信息条（文件路径、+N −M 统计、搜索框、上一处/下一处差异）+ DiffPanel。
    /// 快捷键：Ctrl+F 聚焦搜索、Esc 关闭。非模态 Show，便于与主窗并存。
    /// </summary>
    internal sealed class DiffViewForm : Form
    {
        private readonly DiffPanel _panel = new DiffPanel();
        private readonly SegmentedControl _seg = new SegmentedControl("统一视图", "左右对比");
        /// <summary>文件路径用只读无边框 TextBox：可鼠标划选、Ctrl+C 复制（Label 不支持选中）。</summary>
        private readonly TextBox _pathBox = new TextBox();
        private readonly Label _statLabel = new Label();
        private readonly RoundedTextBox _searchBox = UiTheme.CreateTextBox();
        private readonly Label _matchLabel = UiTheme.CreateStatusLabel();
        private readonly Button _prevHunkBtn;
        private readonly Button _nextHunkBtn;
        private readonly Button _prevBtn;
        private readonly Button _nextBtn;
        private readonly DiffDocument _doc;

        public DiffViewForm(string repo, string a, string b, string path, DiffDocument doc)
        {
            _doc = doc;
            Text = path + " — A/B 差异";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Font = UiTheme.FontBody;
            KeyPreview = true;
            MinimumSize = UiTheme.ScaleSize(760, 480);
            Size = UiTheme.ScaleSize(1000, 640);
            BackColor = UiTheme.Surface;

            _prevHunkBtn = UiTheme.CreateButton("上一处差异");
            _nextHunkBtn = UiTheme.CreateButton("下一处差异");
            _prevBtn = UiTheme.CreateButton("上一处");
            _nextBtn = UiTheme.CreateButton("下一处");
            _prevHunkBtn.Click += delegate { _panel.MoveToPrevHunk(); UpdateMatchLabel(); };
            _nextHunkBtn.Click += delegate { _panel.MoveToNextHunk(); UpdateMatchLabel(); };
            _prevBtn.Click += delegate { if (_panel.MoveToPrevMatch()) UpdateMatchLabel(); };
            _nextBtn.Click += delegate { if (_panel.MoveToNextMatch()) UpdateMatchLabel(); };
            _seg.SelectedChanged += delegate
            {
                _panel.SetMode(_seg.SelectedIndex == 1 ? DiffViewMode.Split : DiffViewMode.Unified);
                UpdateMatchLabel();
            };

            _panel.SideACaption = "A：" + a;
            _panel.SideBCaption = "B：" + b;

            var top = new Panel
            {
                Dock = DockStyle.Top,
                // 两行信息条：第一行 文件路径 + 增删统计；第二行 差异跳转 + 模式切换 + 搜索 + 匹配导航
                Height = UiTheme.ControlHeight * 2 + UiTheme.Scale(8) * 3,
                BackColor = UiTheme.HeaderBg,
                Padding = new Padding(UiTheme.Scale(15), UiTheme.Scale(8), UiTheme.Scale(15), UiTheme.Scale(8))
            };
            top.Resize += delegate
            {
                _panel.SetHeaderOffset(top.Height);
                int w = top.ClientSize.Width - top.Padding.Horizontal;
                int row1Y = UiTheme.Scale(8);
                int row2Y = UiTheme.Scale(8) + UiTheme.ControlHeight + UiTheme.Scale(8);
                int searchW = UiTheme.Scale(220);
                int matchW = UiTheme.Scale(90);
                int statW = UiTheme.Scale(110);
                int pathW = Math.Max(60, w - statW - UiTheme.Space);
                _pathBox.SetBounds(0, row1Y, pathW, UiTheme.ControlHeight);
                _statLabel.SetBounds(pathW + UiTheme.Space, row1Y, statW, UiTheme.ControlHeight);
                int x = 0;
                _prevHunkBtn.Location = new Point(x, row2Y);
                x += _prevHunkBtn.Width + UiTheme.SpaceXs;
                _nextHunkBtn.Location = new Point(x, row2Y);
                x += _nextHunkBtn.Width + UiTheme.Space;
                _seg.Location = new Point(x, row2Y);
                x += _seg.Width + UiTheme.Space;
                _searchBox.SetBounds(x, row2Y, searchW, UiTheme.ControlHeight);
                x += searchW + UiTheme.SpaceXs;
                _prevBtn.Location = new Point(x, row2Y);
                x += _prevBtn.Width + UiTheme.SpaceXs;
                _nextBtn.Location = new Point(x, row2Y);
                x += _nextBtn.Width + UiTheme.SpaceXs;
                _matchLabel.SetBounds(x, row2Y, matchW, UiTheme.ControlHeight);
            };
            _pathBox.ReadOnly = true;
            _pathBox.BorderStyle = BorderStyle.None;
            _pathBox.BackColor = UiTheme.HeaderBg;
            _pathBox.ForeColor = UiTheme.Text;
            _pathBox.Font = UiTheme.FontBody;
            _pathBox.ShortcutsEnabled = true;
            _pathBox.Margin = new Padding(0);
            _pathBox.TextAlign = HorizontalAlignment.Left;
            _pathBox.Text = path;
            _statLabel.Text = "+" + doc.Added + " −" + doc.Deleted;
            _statLabel.AutoSize = false;
            _statLabel.ForeColor = UiTheme.TextSecondary;
            _statLabel.TextAlign = ContentAlignment.MiddleLeft;
            _matchLabel.Text = string.Empty;
            _matchLabel.AutoSize = false;
            _searchBox.Placeholder = "搜索（Ctrl+F）";
            _searchBox.TextChanged += delegate
            {
                _panel.SearchText = _searchBox.Text;
                UpdateMatchLabel();
            };

            _panel.Dock = DockStyle.Fill;
            _panel.SetDocument(doc);

            // 子控件必须实际加入信息条，否则不会被显示
            top.Controls.Add(_pathBox);
            top.Controls.Add(_statLabel);
            top.Controls.Add(_prevHunkBtn);
            top.Controls.Add(_nextHunkBtn);
            top.Controls.Add(_seg);
            top.Controls.Add(_searchBox);
            top.Controls.Add(_prevBtn);
            top.Controls.Add(_nextBtn);
            top.Controls.Add(_matchLabel);

            Controls.Add(_panel);
            Controls.Add(top);
            top.BringToFront();
            OnResize(EventArgs.Empty); // 触发首次信息条布局
        }

        /// <summary>编程式切换显示模式（--smoke 截图用），不触发分段控件事件。</summary>
        public void SetViewMode(DiffViewMode mode)
        {
            _seg.SelectedIndex = mode == DiffViewMode.Split ? 1 : 0;
            _panel.SetMode(mode);
            UpdateMatchLabel();
        }

        /// <summary>编程式注入搜索词（--smoke 截图用），与手动输入同一管线触发高亮。</summary>
        public void SetSearchText(string text)
        {
            _searchBox.Text = text ?? string.Empty;
        }

        private void UpdateMatchLabel()
        {
            if (_panel.MatchCount == 0)
            {
                _matchLabel.Text = _searchBox.Text.Length > 0 ? "无匹配" : string.Empty;
                _matchLabel.ForeColor = UiTheme.TextMuted;
            }
            else
            {
                _matchLabel.Text = (_panel.CurrentMatchIndex + 1) + " / " + _panel.MatchCount;
                _matchLabel.ForeColor = UiTheme.TextSecondary;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F))
            {
                _searchBox.Focus();
                return true;
            }
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            if (keyData == Keys.Enter && _searchBox.Focused)
            {
                if (_panel.MoveToNextMatch()) UpdateMatchLabel();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
