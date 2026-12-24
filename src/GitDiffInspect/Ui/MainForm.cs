using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using GitDiffInspect.Core;

namespace GitDiffInspect.Ui
{
    public sealed class MainForm : Form
    {
        private readonly RoundedTextBox repoBox = UiTheme.CreateTextBox();
        private readonly Button browseBtn = UiTheme.CreateButton("浏览…", false, 76);
        private readonly Button recentBtn = UiTheme.CreateButton("最近", false, 64);
        private readonly ContextMenuStrip recentMenu = new ContextMenuStrip();
        private readonly Label repoStatusLabel = UiTheme.CreateStatusLabel();
        private readonly ToolTip repoStatusTip = new ToolTip();

        private readonly ComboBox branchACombo = UiTheme.CreateComboBox();
        private readonly ComboBox branchBCombo = UiTheme.CreateComboBox();
        private readonly RoundedTextBox xSummaryBox = UiTheme.CreateTextBox(true);
        private readonly Button pickXBtn = UiTheme.CreateButton("选择…", false, 76);
        private readonly ComboBox authorCombo = UiTheme.CreateComboBox();

        private readonly Button refreshBtn = UiTheme.CreateButton("刷新 / 开始对比", true, 136);
        private readonly Button cancelBtn = UiTheme.CreateButton("取消", false, 76);

        private readonly RoundedPanel xConfirmPanel = new RoundedPanel();
        private readonly Label xConfirmLabel = UiTheme.CreateStatusLabel();

        private readonly DataGridView fileGrid = new DataGridView();
        private readonly ComboBox diffFilterCombo = UiTheme.CreateComboBox();
        private readonly Label filterCountLabel = UiTheme.CreateStatusLabel();
        private List<FileItem> _allFiles = new List<FileItem>();
        private readonly StatusStrip statusStrip = new StatusStrip();
        private readonly ToolStripStatusLabel gitStatusLabel = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel taskStatusLabel = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel statsLabel = new ToolStripStatusLabel();

        private readonly System.Windows.Forms.Timer _repoDebounce = new System.Windows.Forms.Timer { Interval = 350 };
        private readonly string[] _smokeArgs;

        private CancellationTokenSource _cts;
        private List<BranchItem> _branches = new List<BranchItem>();
        private List<CommitItem> _commits = new List<CommitItem>();
        private List<AuthorItem> _authors = new List<AuthorItem>();
        private CommitItem _selectedX;
        private bool _updatingX;
        private bool _suppressBranchEvents;
        private string _repoRoot;
        private readonly bool _isSmoke;
        private List<string> _recentRepos = new List<string>();

        public MainForm(string initialRepo = null, string[] smokeArgs = null)
        {
            _smokeArgs = smokeArgs;
            _isSmoke = smokeArgs != null;
            Text = "GitDiffInspect — Git 分支差异核查";
            StartPosition = FormStartPosition.CenterScreen;
            // 窗体为 DPI-aware 且未启用自动缩放，Size 即物理像素；
            // 必须按 DPI 换算，否则 200% DPI 下窗口逻辑上只有一半大小，内容必然拥挤。
            MinimumSize = new Size(UiTheme.Scale(900), UiTheme.Scale(600));
            Size = new Size(UiTheme.Scale(1180), UiTheme.Scale(760));
            Font = UiTheme.FontBody;
            BackColor = UiTheme.PageBg;
            KeyPreview = true;

            BuildUi();
            DetectGit();
            if (!_isSmoke) RestoreWindowSettings();

            if (!string.IsNullOrEmpty(initialRepo))
            {
                _updatingX = true;
                repoBox.Text = initialRepo;
                _updatingX = false;
                OnRepoChanged();
            }
            if (initialRepo != null && _smokeArgs != null && _smokeArgs.Length >= 3)
                ApplySmokeSelection();
        }

        private void BuildUi()
        {
            // Dock 停靠按 z 序倒序处理：先加 Fill，最后加的 Top 占最上方
            Controls.Add(BuildListPanel());
            Controls.Add(BuildStatusStrip());
            Controls.Add(BuildConfirmBar());
            Controls.Add(BuildTopCard());

            _repoDebounce.Tick += delegate { _repoDebounce.Stop(); OnRepoChanged(); };
            repoBox.TextChanged += delegate
            {
                if (_updatingX) return;
                _repoDebounce.Stop();
                _repoDebounce.Start();
            };
            browseBtn.Click += BrowseBtn_Click;
            recentBtn.Click += delegate
            {
                if (_recentRepos.Count == 0)
                {
                    taskStatusLabel.Text = "暂无最近打开的仓库";
                    return;
                }
                recentMenu.Show(recentBtn, new Point(0, recentBtn.Height));
            };
            branchACombo.SelectedIndexChanged += delegate { if (!_suppressBranchEvents) OnBranchesChanged(); };
            branchBCombo.SelectedIndexChanged += delegate { if (!_suppressBranchEvents) OnBranchesChanged(); };
            pickXBtn.Click += PickXBtn_Click;
            xSummaryBox.TextChanged += XSummaryBox_TextChanged;
            refreshBtn.Click += delegate { GenerateList(); };
            cancelBtn.Click += delegate { CancelCurrent(); taskStatusLabel.Text = "已取消"; };
        }

        private Control BuildTopCard()
        {
            // antd 垂直表单间距体系（全部按 DPI 缩放）：
            // 卡片 padding 20；标签与控件间 8；字段组之间 16；按钮行上方 16。
            // 行高显式计算，避免 AutoSize 忽略子行 Margin 导致按钮行被确认条压住。
            int groupRowHeight = UiTheme.LabelRowHeight + UiTheme.LabelGap + UiTheme.ControlHeight;
            int buttonRowHeight = UiTheme.FormGap + UiTheme.ControlHeight;
            var card = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                RowCount = 4,
                Height = UiTheme.CardPadding * 2 + UiTheme.ControlHeight
                    + (UiTheme.FormGap + groupRowHeight) * 2 + buttonRowHeight,
                BackColor = UiTheme.Surface,
                Margin = new Padding(0),
                Padding = new Padding(UiTheme.CardPadding)
            };
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.FormGap + groupRowHeight));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.FormGap + groupRowHeight));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, buttonRowHeight));

            // 行 1：仓库路径
            var repoRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0) };
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            repoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            repoRow.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            // 水平表单的行内标签：与同行输入框/按钮文字垂直居中（antd 水平表单规范）
            Label repoLabel = UiTheme.CreateFieldLabel("仓库路径");
            repoLabel.Anchor = AnchorStyles.Left;
            repoLabel.Margin = new Padding(0);
            repoRow.Controls.Add(repoLabel, 0, 0);
            repoBox.Dock = DockStyle.Fill;
            repoBox.Margin = new Padding(UiTheme.Space, 0, UiTheme.Space, 0);
            repoRow.Controls.Add(repoBox, 1, 0);
            recentBtn.Margin = new Padding(0, 0, UiTheme.Space, 0);
            repoRow.Controls.Add(recentBtn, 2, 0);
            repoRow.Controls.Add(browseBtn, 3, 0);
            card.Controls.Add(repoRow, 0, 0);

            // 行 2：分支 A / 分支 B（标签在上，控件在下）
            var branchRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, UiTheme.FormGap, 0, 0) };
            branchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            branchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            branchRow.Controls.Add(BuildFieldGroup("分支 A", branchACombo), 0, 0);
            branchRow.Controls.Add(BuildFieldGroup("分支 B", branchBCombo), 1, 0);
            card.Controls.Add(branchRow, 0, 1);

            // 行 3：基准点 X / 作者
            var xAuthorRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, UiTheme.FormGap, 0, 0) };
            xAuthorRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            xAuthorRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            var xControlRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            xControlRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            xControlRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            xSummaryBox.Dock = DockStyle.Fill;
            xSummaryBox.Margin = new Padding(0, 0, UiTheme.Space, 0);
            xControlRow.Controls.Add(xSummaryBox, 0, 0);
            xControlRow.Controls.Add(pickXBtn, 1, 0);
            xAuthorRow.Controls.Add(BuildFieldGroup("基准点 X（必选）", xControlRow), 0, 0);
            xAuthorRow.Controls.Add(BuildFieldGroup("作者", authorCombo), 1, 0);
            card.Controls.Add(xAuthorRow, 0, 2);

            // 行 4：操作按钮
            var actionRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, UiTheme.FormGap, 0, 0) };
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actionRow.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            refreshBtn.Enabled = false;
            cancelBtn.Enabled = false;
            actionRow.Controls.Add(refreshBtn, 0, 0);
            cancelBtn.Margin = new Padding(UiTheme.Space, 0, 0, 0);
            actionRow.Controls.Add(cancelBtn, 1, 0);
            card.Controls.Add(actionRow, 0, 3);

            return card;
        }

        private static Control BuildFieldGroup(string label, Control field)
        {
            var group = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0, 0, UiTheme.Scale(16), 0),
                Padding = new Padding(0)
            };
            group.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.LabelRowHeight + UiTheme.LabelGap));
            group.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            Label caption = UiTheme.CreateFieldLabel(label);
            caption.Dock = DockStyle.Top;
            caption.Margin = new Padding(0);
            group.Controls.Add(caption, 0, 0);
            field.Dock = DockStyle.Fill;
            field.Margin = new Padding(0);
            group.Controls.Add(field, 0, 1);
            return group;
        }

        private Control BuildConfirmBar()
        {
            xConfirmPanel.Dock = DockStyle.Top;
            xConfirmPanel.BackColor = UiTheme.HeaderBg;
            // antd Alert 规范 padding：8px 15px；高度按最多两行文字预留
            xConfirmPanel.MinimumSize = new Size(0, UiTheme.Scale(8) * 2 + UiTheme.LabelRowHeight * 2);
            xConfirmPanel.Margin = new Padding(0, UiTheme.FormGap, 0, 0);
            xConfirmPanel.Padding = new Padding(UiTheme.Scale(15), UiTheme.Scale(8), UiTheme.Scale(15), UiTheme.Scale(8));
            xConfirmPanel.Resize += delegate { UpdateConfirmHeight(); };
            xConfirmLabel.Dock = DockStyle.Fill;
            xConfirmLabel.AutoSize = false;
            xConfirmLabel.AutoEllipsis = false;
            xConfirmLabel.TextAlign = ContentAlignment.MiddleLeft;
            xConfirmLabel.Text = "请选择基准提交 X（点击「选择…」或粘贴 hash）";
            xConfirmLabel.ForeColor = UiTheme.TextSecondary;
            xConfirmPanel.Controls.Add(xConfirmLabel);
            return xConfirmPanel;
        }

        private Control BuildListPanel()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = UiTheme.Surface,
                Margin = new Padding(0),
                Padding = new Padding(UiTheme.Scale(16), UiTheme.Scale(8), UiTheme.Scale(16), UiTheme.Scale(12))
            };
            UiTheme.StyleGrid(fileGrid);
            fileGrid.Dock = DockStyle.Fill;
            fileGrid.CellDoubleClick += FileGrid_CellDoubleClick;
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Path", HeaderText = "文件路径", FillWeight = 36 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "AState", HeaderText = "A 侧", FillWeight = 16 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "BState", HeaderText = "B 侧", FillWeight = 16 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DiffState", HeaderText = "两分支差异", FillWeight = 18 });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "CommitCount", HeaderText = "提交数", FillWeight = 14 });

            // 筛选条：差异类型下拉 + 计数标签（M4）
            var filterRow = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 3,
                RowCount = 1,
                Height = UiTheme.ControlHeight,
                Margin = new Padding(0),
                Padding = new Padding(0),
                BackColor = UiTheme.Surface
            };
            filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            filterRow.RowStyles.Add(new RowStyle(SizeType.Absolute, UiTheme.ControlHeight));
            Label filterCaption = UiTheme.CreateFieldLabel("差异类型");
            filterCaption.Anchor = AnchorStyles.Left;
            filterCaption.Margin = new Padding(0, 0, UiTheme.Space, 0);
            filterRow.Controls.Add(filterCaption, 0, 0);
            diffFilterCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            diffFilterCombo.Width = UiTheme.Scale(140);
            diffFilterCombo.Margin = new Padding(0);
            diffFilterCombo.Items.Add(FileListFilter.All);
            diffFilterCombo.Items.Add("一致");
            diffFilterCombo.Items.Add("有差异");
            diffFilterCombo.Items.Add("仅 A 有");
            diffFilterCombo.Items.Add("仅 B 有");
            diffFilterCombo.SelectedIndex = 0;
            filterRow.Controls.Add(diffFilterCombo, 1, 0);
            filterCountLabel.Anchor = AnchorStyles.Left;
            filterCountLabel.Margin = new Padding(UiTheme.Space, 0, 0, 0);
            filterCountLabel.ForeColor = UiTheme.TextMuted;
            filterRow.Controls.Add(filterCountLabel, 2, 0);
            // 先设置初始选中项，再挂事件，避免构造期触发
            diffFilterCombo.SelectedIndexChanged += delegate { ApplyFileFilter(); };

            panel.Controls.Add(fileGrid);
            panel.Controls.Add(filterRow);
            return panel;
        }

        private Control BuildStatusStrip()
        {
            statusStrip.Dock = DockStyle.Bottom;
            statusStrip.Font = UiTheme.FontBody;
            statusStrip.Margin = new Padding(0);
            statusStrip.Padding = new Padding(UiTheme.SpaceLg, 3, UiTheme.SpaceLg, 3);
            statusStrip.BackColor = UiTheme.Surface;
            gitStatusLabel.ForeColor = UiTheme.TextMuted;
            gitStatusLabel.Text = "正在探测 git…";
            taskStatusLabel.Spring = true;
            taskStatusLabel.ForeColor = UiTheme.TextSecondary;
            taskStatusLabel.Text = "就绪";
            statsLabel.ForeColor = UiTheme.TextMuted;
            statusStrip.Items.Add(gitStatusLabel);
            statusStrip.Items.Add(taskStatusLabel);
            statusStrip.Items.Add(statsLabel);
            return statusStrip;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5 && refreshBtn.Enabled)
            {
                GenerateList();
                return true;
            }
            if (keyData == Keys.Escape && _cts != null)
            {
                CancelCurrent();
                taskStatusLabel.Text = "已取消";
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void DetectGit()
        {
            string git = GitRunner.FindGitExecutable();
            if (string.IsNullOrEmpty(git))
            {
                gitStatusLabel.Text = "未检测到 git.exe（请安装 Git for Windows 或指定路径）";
                gitStatusLabel.ForeColor = UiTheme.Danger;
                taskStatusLabel.Text = "缺少 git.exe";
                return;
            }
            GitResult version = GitRunner.RunDirect("--version");
            string ver = (version.StandardOutput ?? string.Empty).Trim();
            gitStatusLabel.Text = string.IsNullOrEmpty(ver) ? "git: " + git : ver;
            gitStatusLabel.ForeColor = UiTheme.Success;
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

        private void CancelCurrent()
        {
            if (_cts != null)
            {
                _cts.Cancel();
                _cts = null;
            }
        }

        private void RunBackground(Action<CancellationToken> work, Action onDone, Action<Exception> onError = null)
        {
            CancelCurrent();
            var cts = new CancellationTokenSource();
            _cts = cts;
            cancelBtn.Enabled = true;
            taskStatusLabel.Text = "后台执行中…";

            Task task = Task.Factory.StartNew(() => work(cts.Token), cts.Token);
            task.ContinueWith(t =>
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed || !object.ReferenceEquals(_cts, cts)) return;
                        _cts = null;
                        cancelBtn.Enabled = false;
                        if (t.IsCanceled)
                        {
                            taskStatusLabel.Text = "已取消";
                        }
                        else if (t.IsFaulted)
                        {
                            Exception ex = t.Exception == null ? null : t.Exception.InnerException;
                            taskStatusLabel.Text = "出错：" + (ex == null ? "未知错误" : ex.Message);
                            if (onError != null) onError(ex);
                        }
                        else
                        {
                            taskStatusLabel.Text = "就绪";
                            if (onDone != null) onDone();
                        }
                    }));
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            });
        }

        private void ClearSelections()
        {
            branchACombo.Items.Clear();
            branchBCombo.Items.Clear();
            authorCombo.Items.Clear();
            _updatingX = true;
            xSummaryBox.Text = string.Empty;
            _updatingX = false;
            _branches.Clear();
            _commits.Clear();
            _authors.Clear();
            _selectedX = null;
            _repoRoot = null;
            fileGrid.Rows.Clear();
            refreshBtn.Enabled = false;
            statsLabel.Text = string.Empty;
            SetConfirm("请选择基准提交 X（点击「选择…」或粘贴 hash）", UiTheme.HeaderBg, UiTheme.TextSecondary);
        }

        private void SetConfirm(string text, Color back, Color fore)
        {
            xConfirmPanel.BackColor = back;
            xConfirmPanel.BorderColor =
                back == UiTheme.WarningBg ? UiTheme.WarningBorder
                : back == UiTheme.SuccessBg ? UiTheme.SuccessBorder
                : back == UiTheme.HeaderBg ? UiTheme.BorderLight
                : UiTheme.Border;
            xConfirmLabel.Text = text;
            xConfirmLabel.ForeColor = fore;
            UpdateConfirmHeight();
        }

        /// <summary>确认条高度按文本实测自适应：长说明换多行时面板随之加高，文字不再被裁一半。</summary>
        private void UpdateConfirmHeight()
        {
            int availW = xConfirmPanel.ClientSize.Width - xConfirmPanel.Padding.Horizontal;
            if (availW <= 0) return;
            Size ts = TextRenderer.MeasureText(xConfirmLabel.Text, xConfirmLabel.Font,
                new Size(availW, int.MaxValue), TextFormatFlags.WordBreak);
            int need = ts.Height + xConfirmPanel.Padding.Vertical + UiTheme.Scale(2);
            xConfirmPanel.Height = Math.Max(UiTheme.Scale(8) * 2 + UiTheme.LabelRowHeight, need);
        }

        private void OnRepoChanged()
        {
            CancelCurrent();
            ClearSelections();
            RepoInfo info = GitRunner.ValidateRepository(repoBox.Text);
            if (!info.IsValid)
            {
                repoStatusLabel.Text = string.IsNullOrEmpty(repoBox.Text) ? "请选择仓库" : "未识别：" + info.ErrorMessage;
                repoStatusLabel.ForeColor = UiTheme.Danger;
                repoStatusTip.SetToolTip(repoStatusLabel, info.ErrorMessage);
                taskStatusLabel.Text = "等待选择有效仓库";
                return;
            }

            _repoRoot = info.RootPath;
            repoStatusLabel.Text = "仓库有效：" + Path.GetFileName(info.RootPath.TrimEnd(Path.DirectorySeparatorChar));
            repoStatusLabel.ForeColor = UiTheme.Success;
            repoStatusTip.SetToolTip(repoStatusLabel, "仓库根：" + info.RootPath);

            string root = _repoRoot;
            RunBackground(ct =>
            {
                _branches = CompareService.LoadBranches(root, ct);
            }, () =>
            {
                FillBranchCombos();
                taskStatusLabel.Text = "已加载 " + _branches.Count + " 个分支";
                if (!_isSmoke) RememberRecentRepo(root);
                OnBranchesChanged();
            });
        }

        /// <summary>仓库校验通过后记入最近仓库并刷新「最近」菜单。</summary>
        private void RememberRecentRepo(string root)
        {
            try
            {
                string normalized = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
                var s = new AppSettings();
                foreach (string r in _recentRepos) s.AddRecentRepo(r);
                if (s.AddRecentRepo(normalized))
                {
                    _recentRepos = s.RecentRepos;
                    RebuildRecentMenu();
                }
            }
            catch { }
        }

        private void RebuildRecentMenu()
        {
            recentMenu.Items.Clear();
            for (int i = 0; i < _recentRepos.Count; i++)
            {
                string path = _recentRepos[i];
                var item = new ToolStripMenuItem(Path.GetFileName(path) + "　" + path)
                {
                    // 完整路径放 Tooltip 与 Tag，菜单项文字以仓库名开头便于辨认
                    ToolTipText = path
                };
                item.Click += delegate
                {
                    _updatingX = true;
                    repoBox.Text = path;
                    _updatingX = false;
                    OnRepoChanged();
                };
                recentMenu.Items.Add(item);
            }
        }

        /// <summary>启动时恢复窗口尺寸、清单列宽比例与最近仓库菜单（M4）。失败静默用默认。</summary>
        private void RestoreWindowSettings()
        {
            try
            {
                AppSettings s = AppSettings.Load();
                _recentRepos = s.RecentRepos;
                RebuildRecentMenu();
                if (s.WindowWidth >= MinimumSize.Width && s.WindowHeight >= MinimumSize.Height)
                {
                    Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                    Size = new Size(
                        Math.Min(s.WindowWidth, wa.Width),
                        Math.Min(s.WindowHeight, wa.Height));
                }
                if (s.ColumnFillWeights != null && s.ColumnFillWeights.Length == fileGrid.Columns.Count)
                {
                    for (int i = 0; i < s.ColumnFillWeights.Length; i++)
                        if (s.ColumnFillWeights[i] > 0)
                            fileGrid.Columns[i].FillWeight = (float)s.ColumnFillWeights[i];
                }
            }
            catch { }
        }

        /// <summary>关闭时保存窗口尺寸、列宽比例与最近仓库（M4）。smoke 模式不保存。</summary>
        private void SaveWindowSettings()
        {
            try
            {
                var s = new AppSettings();
                foreach (string r in _recentRepos) s.AddRecentRepo(r);
                s.WindowWidth = Size.Width;
                s.WindowHeight = Size.Height;
                var weights = new double[fileGrid.Columns.Count];
                for (int i = 0; i < weights.Length; i++) weights[i] = fileGrid.Columns[i].FillWeight;
                s.ColumnFillWeights = weights;
                s.Save();
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!_isSmoke) SaveWindowSettings();
        }

        private void FillBranchCombos()
        {
            _suppressBranchEvents = true;
            branchACombo.Items.Clear();
            branchBCombo.Items.Clear();
            for (int i = 0; i < _branches.Count; i++)
            {
                branchACombo.Items.Add(_branches[i]);
                branchBCombo.Items.Add(_branches[i]);
            }
            if (_branches.Count > 0) branchACombo.SelectedIndex = 0;
            if (_branches.Count > 1) branchBCombo.SelectedIndex = 1;
            _suppressBranchEvents = false;
        }

        private string SelectedBranch(ComboBox combo)
        {
            BranchItem item = combo.SelectedItem as BranchItem;
            return item == null ? null : item.Name;
        }

        private void OnBranchesChanged()
        {
            if (_branches.Count == 0) return;
            CancelCurrent();
            authorCombo.Items.Clear();
            _authors.Clear();
            _updatingX = true;
            xSummaryBox.Text = string.Empty;
            _updatingX = false;
            _selectedX = null;
            fileGrid.Rows.Clear();
            refreshBtn.Enabled = false;
            SetConfirm("请选择基准提交 X（点击「选择…」或粘贴 hash）", UiTheme.HeaderBg, UiTheme.TextSecondary);

            string a = SelectedBranch(branchACombo);
            string b = SelectedBranch(branchBCombo);
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return;
            if (string.Equals(a, b, StringComparison.Ordinal))
            {
                taskStatusLabel.Text = "分支 A 与分支 B 相同，请选择不同分支";
                return;
            }

            string root = _repoRoot;
            RunBackground(ct =>
            {
                _commits = CompareService.LoadCommits(root, a, b, ct);
            }, () =>
            {
                taskStatusLabel.Text = "已加载 " + _commits.Count + " 条提交，请选择基准点 X";
            });
        }

        private void PickXBtn_Click(object sender, EventArgs e)
        {
            if (_commits.Count == 0)
            {
                MessageBox.Show(this, "请先选择两个不同的分支。", "选择基准提交 X", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var dialog = new CommitPickerDialog(_commits))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK && dialog.SelectedCommit != null)
                    SetSelectedX(dialog.SelectedCommit);
            }
        }

        private void XSummaryBox_TextChanged(object sender, EventArgs e)
        {
            if (_updatingX) return;
            string text = xSummaryBox.Text.Trim();
            _selectedX = null;
            refreshBtn.Enabled = false;
            if (text.Length == 0)
            {
                SetConfirm("请选择基准提交 X（点击「选择…」或粘贴 hash）", UiTheme.HeaderBg, UiTheme.TextSecondary);
                return;
            }
            if (_selectedX != null && text == _selectedX.Summary) return;

            string root = _repoRoot;
            string rev = text;
            RunBackground(ct =>
            {
                CommitItem parsed = CompareService.ResolveCommit(root, rev, ct);
                if (parsed != null)
                {
                    bool ancA = CompareService.IsAncestor(root, parsed.FullHash, SelectedBranch(branchACombo), ct);
                    bool ancB = CompareService.IsAncestor(root, parsed.FullHash, SelectedBranch(branchBCombo), ct);
                    parsed.IsCommonAncestor = ancA && ancB;
                    _authors = CompareService.LoadAuthors(root, SelectedBranch(branchACombo), SelectedBranch(branchBCombo), parsed.FullHash, ct);
                }
                _selectedX = parsed;
            }, () =>
            {
                if (_selectedX == null)
                {
                    SetConfirm("无法解析提交：" + rev + "（请检查 hash 或使用「选择…」）", UiTheme.WarningBg, UiTheme.Warning);
                    return;
                }
                ApplySelectedX();
            });
        }

        private void SetSelectedX(CommitItem commit)
        {
            if (commit == null) return;
            _updatingX = true;
            xSummaryBox.Text = commit.Summary;
            _updatingX = false;
            string root = _repoRoot;
            string a = SelectedBranch(branchACombo);
            string b = SelectedBranch(branchBCombo);
            RunBackground(ct =>
            {
                bool ancA = CompareService.IsAncestor(root, commit.FullHash, a, ct);
                bool ancB = CompareService.IsAncestor(root, commit.FullHash, b, ct);
                commit.IsCommonAncestor = ancA && ancB;
                _authors = CompareService.LoadAuthors(root, a, b, commit.FullHash, ct);
                _selectedX = commit;
            }, ApplySelectedX);
        }

        private void ApplySelectedX()
        {
            if (_selectedX == null) return;
            authorCombo.Items.Clear();
            authorCombo.Items.Add(new AuthorItem { IsAll = true });
            for (int i = 0; i < _authors.Count; i++)
                authorCombo.Items.Add(_authors[i]);
            if (authorCombo.Items.Count > 0) authorCombo.SelectedIndex = 0;

            string text = "已选基准点 X：" + _selectedX.FullHash + "  ·  " + _selectedX.Date
                + "  ·  " + _selectedX.AuthorName + " <" + _selectedX.AuthorEmail + ">"
                + "  ·  " + _selectedX.Subject;
            if (_selectedX.IsCommonAncestor)
                SetConfirm(text + "   [A/B 共同祖先]", UiTheme.SuccessBg, UiTheme.Text);
            else
                SetConfirm(text + "   [警告：X 不是 A/B 共同祖先，结果可能包含分叉前历史]",
                    UiTheme.WarningBg, UiTheme.Warning);
            refreshBtn.Enabled = true;
        }

        private void GenerateList()
        {
            string a = SelectedBranch(branchACombo);
            string b = SelectedBranch(branchBCombo);
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || _selectedX == null)
            {
                taskStatusLabel.Text = "请先选择分支 A、分支 B 和基准点 X";
                return;
            }
            AuthorItem author = authorCombo.SelectedItem as AuthorItem;
            if (author != null && author.IsAll) author = null;
            string root = _repoRoot;
            string x = _selectedX.FullHash;
            DateTime started = DateTime.Now;
            CompareResult result = null;

            RunBackground(ct =>
            {
                result = CompareService.GenerateFileList(root, a, b, x, author, ct, delegate (string msg)
                {
                    try { BeginInvoke((Action)(() => { if (!IsDisposed) taskStatusLabel.Text = msg; })); }
                    catch (ObjectDisposedException) { }
                });
            }, () =>
            {
                FillFileGrid(result);
                long ms = (long)(DateTime.Now - started).TotalMilliseconds;
                statsLabel.Text = result.Files.Count + " 个文件 · " + ms + " ms";
                if (!string.IsNullOrEmpty(result.Warning))
                    SetConfirm("警告：" + result.Warning, UiTheme.WarningBg, UiTheme.Warning);
            });
        }

        private void FillFileGrid(CompareResult result)
        {
            _allFiles = result == null ? new List<FileItem>() : new List<FileItem>(result.Files);
            ApplyFileFilter();
        }

        /// <summary>按「差异类型」筛选重建清单行（M4），并显示计数。</summary>
        private void ApplyFileFilter()
        {
            string filter = diffFilterCombo.SelectedItem as string ?? FileListFilter.All;
            List<FileItem> shown = FileListFilter.Apply(_allFiles, filter);
            fileGrid.Rows.Clear();
            for (int i = 0; i < shown.Count; i++)
            {
                FileItem f = shown[i];
                int row = fileGrid.Rows.Add(f.Path, f.AState, f.BState, f.DiffState, f.CommitCount.ToString());
                DataGridViewCell diffCell = fileGrid.Rows[row].Cells["DiffState"];
                if (f.DiffState == "一致")
                    diffCell.Style.BackColor = UiTheme.SuccessBg;
                else if (f.DiffState == "有差异")
                    diffCell.Style.BackColor = UiTheme.WarningBg;
            }
            filterCountLabel.Text = shown.Count == _allFiles.Count
                ? shown.Count + " 个文件"
                : shown.Count + " / " + _allFiles.Count + " 个文件";
        }

        /// <summary>双击清单行 → 打开该文件 A/B 两分支互比的差异视图（按需加载，仅双击时调 git）。</summary>
        private void OpenDiff(string path, bool splitMode = false, string searchTerm = null)
        {
            if (string.IsNullOrEmpty(_repoRoot) || string.IsNullOrEmpty(path)) return;
            string a = SelectedBranch(branchACombo);
            string b = SelectedBranch(branchBCombo);
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) || _selectedX == null)
            {
                taskStatusLabel.Text = "请先选择分支 A、分支 B 和基准点 X";
                return;
            }
            taskStatusLabel.Text = "正在读取差异：" + path + "…";
            DiffDocument doc = null;
            Exception error = null;
            RunBackground(ct =>
            {
                try { doc = CompareService.LoadFileDiff(_repoRoot, a, b, path, ct); }
                catch (Exception ex) { error = ex; }
            }, () =>
            {
                if (IsDisposed) return;
                if (error != null)
                {
                    taskStatusLabel.Text = "打开差异失败：" + error.Message;
                    return;
                }
                taskStatusLabel.Text = "就绪";
                var view = new DiffViewForm(_repoRoot, a, b, path, doc);
                if (splitMode) view.SetViewMode(DiffViewMode.Split);
                if (!string.IsNullOrEmpty(searchTerm)) view.SetSearchText(searchTerm);
                view.Show(this);
            });
        }

        private void FileGrid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            object value = fileGrid.Rows[e.RowIndex].Cells["Path"].Value;
            if (value != null) OpenDiff(value.ToString());
        }

        /// <summary>--smoke 模式同步完成选仓库/分支/X/作者/清单，保证截图稳定确定。</summary>
        private void ApplySmokeSelection()
        {
            _suppressBranchEvents = true;
            try
            {
                CancelCurrent();
                _branches = CompareService.LoadBranches(_repoRoot, CancellationToken.None);
                FillBranchCombos();
                string a = _smokeArgs[0];
                string b = _smokeArgs[1];
                SelectComboByText(branchACombo, a);
                SelectComboByText(branchBCombo, b);
                _commits = CompareService.LoadCommits(_repoRoot, a, b, CancellationToken.None);
                CommitItem x = CompareService.ResolveCommit(_repoRoot, _smokeArgs[2], CancellationToken.None);
                if (x != null)
                {
                    x.IsCommonAncestor = CompareService.IsAncestor(_repoRoot, x.FullHash, a, CancellationToken.None)
                        && CompareService.IsAncestor(_repoRoot, x.FullHash, b, CancellationToken.None);
                    _authors = CompareService.LoadAuthors(_repoRoot, a, b, x.FullHash, CancellationToken.None);
                    _updatingX = true;
                    xSummaryBox.Text = x.Summary;
                    _updatingX = false;
                    _selectedX = x;
                    ApplySelectedX();
                }
                if (_smokeArgs.Length >= 4) SelectAuthorByName(_smokeArgs[3]);
                AuthorItem selected = authorCombo.SelectedItem as AuthorItem;
                if (selected != null && selected.IsAll) selected = null;
                CompareResult result = CompareService.GenerateFileList(_repoRoot, a, b,
                    _selectedX.FullHash, selected, CancellationToken.None, null);
                FillFileGrid(result);
                statsLabel.Text = result.Files.Count + " 个文件 · 样本模式";
                taskStatusLabel.Text = "就绪";
                // 第 8 参：预设差异类型筛选（截图确定化）
                if (_smokeArgs.Length >= 8)
                {
                    for (int i = 0; i < diffFilterCombo.Items.Count; i++)
                        if (string.Equals((string)diffFilterCombo.Items[i], _smokeArgs[7], StringComparison.Ordinal))
                            diffFilterCombo.SelectedIndex = i;
                }
                if (_smokeArgs.Length >= 5)
                {
                    // 第 5 参：直接打开该文件的差异视图；第 6 参 "split"：左右对比模式；
                    // 第 7 参：预设搜索词（搜索框注入并触发高亮，截图确定化）
                    bool split = _smokeArgs.Length >= 6 && _smokeArgs[5] == "split";
                    string term = _smokeArgs.Length >= 7 ? _smokeArgs[6] : null;
                    OpenDiff(_smokeArgs[4], split, term);
                }
            }
            catch (Exception ex)
            {
                taskStatusLabel.Text = "样本加载失败：" + ex.Message;
            }
            finally
            {
                _suppressBranchEvents = false;
            }
        }

        private static void SelectComboByText(ComboBox combo, string text)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                BranchItem item = combo.Items[i] as BranchItem;
                if (item != null && string.Equals(item.Name, text, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
        }

        private void SelectAuthorByName(string name)
        {
            for (int i = 0; i < authorCombo.Items.Count; i++)
            {
                AuthorItem item = authorCombo.Items[i] as AuthorItem;
                if (item != null && !item.IsAll && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    authorCombo.SelectedIndex = i;
                    return;
                }
            }
        }
    }
}
