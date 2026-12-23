using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using GitDiffInspect.Core;

namespace GitDiffInspect.Ui
{
    public sealed class MainForm : Form
    {
        private static readonly Font UiFont = new Font("Microsoft YaHei UI", 9F);

        private readonly TextBox repoBox = new TextBox();
        private readonly Button browseBtn = new Button();
        private readonly Label repoStatusLabel = new Label();
        private readonly ToolTip repoStatusTip = new ToolTip();

        private readonly ComboBox branchACombo = new ComboBox();
        private readonly ComboBox branchBCombo = new ComboBox();
        private readonly ComboBox baseXCombo = new ComboBox();
        private readonly ComboBox authorCombo = new ComboBox();

        private readonly Button refreshBtn = new Button();
        private readonly Button cancelBtn = new Button();

        private readonly DataGridView fileGrid = new DataGridView();
        private readonly ToolStripStatusLabel gitStatusLabel = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel taskStatusLabel = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statsLabel = new ToolStripStatusLabel();

        public MainForm(string initialRepo = null)
        {
            Text = "GitDiffInspect — Git 分支差异核查";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(800, 500);
            Size = new Size(1120, 680);
            Font = UiFont;
            BackColor = SystemColors.Control;

            BuildUi();
            DetectGit();

            if (!string.IsNullOrEmpty(initialRepo))
            {
                repoBox.Text = initialRepo;
                ValidateRepo();
            }
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(0)
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            root.Controls.Add(BuildTopPanel(), 0, 0);
            root.Controls.Add(BuildListPanel(), 0, 1);
            root.Controls.Add(BuildStatusStrip(), 0, 2);
        }

        private Control BuildTopPanel()
        {
            var top = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(10, 8, 10, 6),
                Margin = new Padding(0)
            };
            top.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            top.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            top.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));

            // 第一行：仓库路径 + 浏览 + 校验状态
            var repoRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0) };
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            repoRow.Controls.Add(new Label { Text = "仓库：", AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 6, 0) }, 0, 0);

            repoBox.Dock = DockStyle.Fill;
            repoBox.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom;
            repoBox.MinimumSize = new Size(180, 23);
            repoBox.TextChanged += delegate { ValidateRepo(); };
            repoRow.Controls.Add(repoBox, 1, 0);

            browseBtn.Text = "浏览…";
            browseBtn.AutoSize = true;
            browseBtn.MinimumSize = new Size(72, 26);
            browseBtn.Margin = new Padding(6, 0, 8, 0);
            browseBtn.Click += BrowseBtn_Click;
            repoRow.Controls.Add(browseBtn, 2, 0);

            repoStatusLabel.AutoSize = true;
            repoStatusLabel.AutoEllipsis = true;
            repoStatusLabel.MaximumSize = new Size(260, 24);
            repoStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            repoStatusLabel.ForeColor = Color.DimGray;
            repoStatusTip.SetToolTip(repoStatusLabel, "仓库根目录校验状态");
            repoRow.Controls.Add(repoStatusLabel, 3, 0);

            top.Controls.Add(repoRow, 0, 0);

            // 第二行：分支 A/B、基准 X、作者
            var inputRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 8, RowCount = 1, Margin = new Padding(0) };
            for (int i = 0; i < 8; i++)
            {
                inputRow.ColumnStyles.Add(new ColumnStyle(i % 2 == 0 ? SizeType.AutoSize : SizeType.Percent, i % 2 == 0 ? 0F : 100F));
            }

            AddLabeledCombo(inputRow, 0, "分支 A：", branchACombo);
            AddLabeledCombo(inputRow, 2, "分支 B：", branchBCombo);
            AddLabeledCombo(inputRow, 4, "基准 X：", baseXCombo);
            AddLabeledCombo(inputRow, 6, "作者：", authorCombo);
            baseXCombo.DropDownStyle = ComboBoxStyle.DropDown;
            authorCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            branchACombo.DropDownStyle = ComboBoxStyle.DropDownList;
            branchBCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            top.Controls.Add(inputRow, 0, 1);

            // 第三行：操作按钮
            var actionRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            refreshBtn.Text = "刷新 / 开始对比";
            refreshBtn.AutoSize = true;
            refreshBtn.MinimumSize = new Size(124, 28);
            refreshBtn.Enabled = false;
            actionRow.Controls.Add(refreshBtn, 0, 0);

            cancelBtn.Text = "取消";
            cancelBtn.AutoSize = true;
            cancelBtn.MinimumSize = new Size(64, 28);
            cancelBtn.Enabled = false;
            cancelBtn.Margin = new Padding(8, 0, 0, 0);
            actionRow.Controls.Add(cancelBtn, 1, 0);

            top.Controls.Add(actionRow, 0, 2);
            return top;
        }

        private static void AddLabeledCombo(TableLayoutPanel row, int index, string label, ComboBox combo)
        {
            row.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 4, 0)
            }, index, 0);

            combo.Dock = DockStyle.Fill;
            combo.MinimumSize = new Size(110, 23);
            combo.Margin = new Padding(0, 0, 8, 0);
            row.Controls.Add(combo, index + 1, 0);
        }

        private Control BuildListPanel()
        {
            var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 2, 10, 6), Margin = new Padding(0) };

            fileGrid.Dock = DockStyle.Fill;
            fileGrid.ReadOnly = true;
            fileGrid.AllowUserToAddRows = false;
            fileGrid.AllowUserToDeleteRows = false;
            fileGrid.AllowUserToResizeRows = false;
            fileGrid.RowHeadersVisible = false;
            fileGrid.BorderStyle = BorderStyle.FixedSingle;
            fileGrid.BackgroundColor = Color.White;
            fileGrid.GridColor = Color.LightGray;
            fileGrid.ScrollBars = ScrollBars.Vertical;
            fileGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            fileGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            fileGrid.MultiSelect = false;
            fileGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            fileGrid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            fileGrid.RowTemplate.Height = 24;

            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Path", HeaderText = "文件路径", FillWeight = 42 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "AState", HeaderText = "A 侧", FillWeight = 14 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "BState", HeaderText = "B 侧", FillWeight = 14 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DiffState", HeaderText = "两分支差异", FillWeight = 18 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "CommitCount", HeaderText = "提交数", FillWeight = 12 });

            panel.Controls.Add(fileGrid);
            return panel;
        }

        private Control BuildStatusStrip()
        {
            var strip = new StatusStrip { Dock = DockStyle.Bottom, Margin = new Padding(0), Padding = new Padding(8, 3, 10, 3) };
            gitStatusLabel.Text = "正在探测 git…";
            gitStatusLabel.ForeColor = Color.DimGray;
            taskStatusLabel.Spring = true;
            taskStatusLabel.Text = "就绪";
            statsLabel.Text = "";
            strip.Items.Add(gitStatusLabel);
            strip.Items.Add(taskStatusLabel);
            strip.Items.Add(statsLabel);
            return strip;
        }

        private void DetectGit()
        {
            string git = GitRunner.FindGitExecutable();
            if (string.IsNullOrEmpty(git))
            {
                gitStatusLabel.Text = "未检测到 git.exe（请安装 Git for Windows 或指定路径）";
                gitStatusLabel.ForeColor = Color.Firebrick;
                taskStatusLabel.Text = "缺少 git.exe";
                return;
            }

            GitResult version = GitRunner.RunDirect("--version");
            string ver = (version.StandardOutput ?? string.Empty).Trim();
            gitStatusLabel.Text = string.IsNullOrEmpty(ver) ? "git: " + git : ver;
            gitStatusLabel.ForeColor = Color.DarkGreen;
        }

        private void ValidateRepo()
        {
            RepoInfo info = GitRunner.ValidateRepository(repoBox.Text);
            if (info.IsValid)
            {
                repoStatusLabel.Text = "已识别：" + Path.GetFileName(info.RootPath.TrimEnd(Path.DirectorySeparatorChar));
                repoStatusTip.SetToolTip(repoStatusLabel, "仓库根：" + info.RootPath);
                repoStatusLabel.ForeColor = Color.DarkGreen;
                taskStatusLabel.Text = "仓库校验通过";
            }
            else
            {
                repoStatusLabel.Text = string.IsNullOrEmpty(repoBox.Text) ? "请选择仓库" : "未识别：" + info.ErrorMessage;
                repoStatusTip.SetToolTip(repoStatusLabel, info.ErrorMessage);
                repoStatusLabel.ForeColor = Color.Firebrick;
                taskStatusLabel.Text = "等待选择有效仓库";
            }
        }

        private void BrowseBtn_Click(object sender, EventArgs e)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择本地 Git 仓库目录";
                dialog.ShowNewFolderButton = false;
                string current = repoBox.Text;
                if (!string.IsNullOrEmpty(current) && Directory.Exists(current))
                    dialog.SelectedPath = current;

                if (dialog.ShowDialog(this) == DialogResult.OK)
                    repoBox.Text = dialog.SelectedPath;
            }
        }
    }
}
