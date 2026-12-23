using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GitDiffInspect.Core;

namespace GitDiffInspect.Ui
{
    /// <summary>选择基准提交 X 的多列对话框：支持关键字搜索、仅看共同祖先、双击选中。</summary>
    public sealed class CommitPickerDialog : Form
    {
        private readonly List<CommitItem> _all;
        private readonly List<CommitItem> _visible = new List<CommitItem>();
        private readonly RoundedTextBox _searchBox = UiTheme.CreateTextBox();
        private readonly UiCheckBox _ancestorOnly = new UiCheckBox();
        private readonly DataGridView _grid = new DataGridView();
        private readonly Button _okBtn = UiTheme.CreateButton("确定", true, 80);
        private readonly Button _cancelBtn = UiTheme.CreateButton("取消", false, 80);
        private readonly Label _countLabel = UiTheme.CreateStatusLabel();

        public CommitItem SelectedCommit { get; private set; }

        public CommitPickerDialog(IEnumerable<CommitItem> commits)
        {
            _all = new List<CommitItem>(commits ?? new CommitItem[0]);
            Text = "选择基准提交 X";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(UiTheme.Scale(820), UiTheme.Scale(420));
            Size = new Size(UiTheme.Scale(1080), UiTheme.Scale(600));
            Font = UiTheme.FontBody;
            BackColor = UiTheme.PageBg;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;

            BuildUi();
            ApplyFilter();
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(UiTheme.CardPadding) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.FormGap + UiTheme.ControlHeight));
            Controls.Add(root);

            var filterRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _searchBox.Dock = DockStyle.Fill;
            _searchBox.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom;
            _searchBox.TextChanged += delegate { ApplyFilter(); };
            filterRow.Controls.Add(_searchBox, 0, 0);

            _ancestorOnly.Text = "仅看共同祖先";
            _ancestorOnly.ForeColor = UiTheme.Text;
            _ancestorOnly.Margin = new Padding(UiTheme.Space, 0, 0, 0);
            _ancestorOnly.CheckedChanged += delegate { ApplyFilter(); };
            filterRow.Controls.Add(_ancestorOnly, 1, 0);
            root.Controls.Add(filterRow, 0, 0);

            UiTheme.StyleGrid(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0, UiTheme.Space, 0, UiTheme.Space);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ShortHash", HeaderText = "短 hash", FillWeight = 15 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "日期", FillWeight = 18 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Author", HeaderText = "作者", FillWeight = 12 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Subject", HeaderText = "提交说明", FillWeight = 39 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Marker", HeaderText = "标记", FillWeight = 16 });
            _grid.CellDoubleClick += Grid_CellDoubleClick;
            root.Controls.Add(_grid, 0, 1);

            var actionRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, UiTheme.FormGap, 0, 0) };
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));

            _okBtn.Click += OkBtn_Click;
            _cancelBtn.Margin = new Padding(UiTheme.Space, 0, 0, 0);
            _cancelBtn.Click += delegate { DialogResult = DialogResult.Cancel; };

            _countLabel.Text = "双击某一行即可选中；共 0 条";
            actionRow.Controls.Add(_countLabel, 0, 0);
            actionRow.Controls.Add(_okBtn, 1, 0);
            actionRow.Controls.Add(_cancelBtn, 2, 0);
            AcceptButton = _okBtn;
            CancelButton = _cancelBtn;
            root.Controls.Add(actionRow, 0, 2);
        }

        private void ApplyFilter()
        {
            string q = (_searchBox.Text ?? string.Empty).Trim();
            bool onlyAncestor = _ancestorOnly.Checked;
            _visible.Clear();
            for (int i = 0; i < _all.Count; i++)
            {
                CommitItem c = _all[i];
                if (onlyAncestor && !c.IsCommonAncestor) continue;
                if (q.Length > 0 &&
                    c.ShortHash.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.FullHash.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.AuthorName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    c.Subject.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                _visible.Add(c);
            }

            _grid.Rows.Clear();
            for (int i = 0; i < _visible.Count; i++)
            {
                CommitItem c = _visible[i];
                int row = _grid.Rows.Add(c.ShortHash, c.Date, c.AuthorName, c.Subject, c.MarkerText);
                DataGridViewCell marker = _grid.Rows[row].Cells["Marker"];
                if (c.IsCommonAncestor)
                    marker.Style.BackColor = Color.FromArgb(232, 245, 233);
                else if (c.IsMerge)
                    marker.Style.BackColor = Color.FromArgb(227, 242, 253);
                else
                    marker.Style.BackColor = Color.FromArgb(255, 249, 196);
            }

            _countLabel.Text = "双击某一行即可选中；共 " + _visible.Count + " 条";
        }

        private void Grid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.RowIndex < _visible.Count)
                AcceptSelection(e.RowIndex);
        }

        private void OkBtn_Click(object sender, EventArgs e)
        {
            if (_grid.CurrentRow != null && _grid.CurrentRow.Index >= 0 && _grid.CurrentRow.Index < _visible.Count)
                AcceptSelection(_grid.CurrentRow.Index);
            else
                MessageBox.Show(this, "请先选择一个提交。", "选择基准提交 X", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void AcceptSelection(int index)
        {
            SelectedCommit = _visible[index];
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
