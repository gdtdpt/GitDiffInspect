# GitDiffInspect 开发者 / Agent 指南

> **面向读者**：接手开发的工程师、协作的 AI agent / 大语言模型。
> 本文是**开发操作的唯一入口**：仓库结构、构建、自测、UI 冒烟、观测工具、编码约定、里程碑进度与协作约定。
> 功能/架构/命令契约等权威规范见 [../PROJECT.md](../PROJECT.md)；使用者操作见 [../README.md](../README.md)；环境准备见 [../SETUP.md](../SETUP.md)。

---

## 1. 当前状态

| 项 | 值 |
|---|---|
| 仓库 | 本仓库根目录（`<repo>`） |
| 远端 | `https://github.com/gdtdpt/GitDiffInspect.git` |
| 默认分支 | `main` |
| 阶段 | **M1 已完成，M2 待启动** |
| 目标环境 | 内网脱机 Win10 1709 x64 / .NET Framework 4.6.2 / WinForms / 零第三方依赖 |

---

## 2. 仓库结构

```
GitDiffInspect\
├── PROJECT.md                 权威规范（先读 §2 约束、§6 命令契约、§7 决策表）
├── README.md                  仅面向使用者
├── SETUP.md                   开发环境搭建
├── docs\dev-guide.md          本文
├── dist\                      构建产物（gitignore，不入库）：GitDiffInspect.exe 与发布包 GitDiffInspect.zip
├── src\
│   ├── GitDiffInspect.sln
│   └── GitDiffInspect\
│       ├── GitDiffInspect.csproj   传统格式 csproj（net462, x64, app.manifest）
│       ├── app.manifest            asInvoker + DPI 感知
│       ├── Program.cs              CLI 分发（--selftest / --smoke / 正常启动）
│       ├── SelfTest.cs             无界面自测
│       ├── Core\                   纯逻辑层，不引用 WinForms
│       │   ├── GitArgs.cs
│       │   ├── GitRunner.cs
│       │   ├── Models.cs
│       │   ├── DiffParser.cs
│       │   └── CompareService.cs
│       └── Ui\                      WinForms 表现层
│           ├── MainForm.cs
│           ├── CommitPickerDialog.cs
│           ├── UiTheme.cs                 统一视觉 token（8px 间距 / DPI 自适应控件高 / 6px 圆角 / Ant Design 配色）
│           ├── UiComboBox.cs              自绘圆角下拉框（清晰边框与箭头，避免原生 Flat 样式出现孤立的「点」）
│           ├── UiButton.cs                自绘圆角按钮（主色实心 / 白底描边，hover / pressed / disabled 全状态）
│           ├── UiCheckBox.cs              自绘复选框（16px 方框、4px 圆角、选中主色底白勾、8px 文字间距）
│           ├── RoundedTextBox.cs          圆角输入框（无边框 TextBox 内嵌自绘面板，聚焦主色描边）
│           ├── RoundedPanel.cs            圆角提示条（确认条用，背景 + 可选边框）
│           ├── DiffPanel.cs               自绘统一 diff 视图（行号/着色/折行/搜索高亮/hunk 跳转）
│           └── DiffViewForm.cs            差异视图窗口（信息条：路径、+N −M、搜索、上一处/下一处）
├── testdata\                   gitignore，不入库；由 tools\make-testdata-repo.ps1 生成
└── tools\
    ├── build.ps1
    ├── package.ps1
    ├── make-testdata-repo.ps1
    └── check-dev-env.ps1
```

**分层约束**：`Core` 不得出现 `System.Windows.Forms` 引用；`Ui` 不直接拼装 git 命令，统一经 `CompareService`。

---

## 3. 构建

用 PowerShell 执行（**不要给用户 bash 脚本**）：

```powershell
.\tools\build.ps1
```

`build.ps1` 职责：vswhere 定位 VS2022 MSBuild → 编译 `src\GitDiffInspect.sln`（Release x64）→ 拷贝单 exe 到 `dist\GitDiffInspect.exe`。

### 打包发布物

```powershell
.\tools\package.ps1                 # 产出 dist\GitDiffInspect.zip（内容仅单 exe）
.\tools\package.ps1 -Version 1.0.0  # 产出 dist\GitDiffInspect-1.0.0.zip
```

发布物统一为 `dist\GitDiffInspect.zip`（内含单 exe）；`dist\` 整体 gitignore 不入库。release 仍须等用户明确说「可以发布」才进行。

脚本硬性写法（用户级约定）：
- 存为 **UTF-8 with BOM**，首行 `[Console]::OutputEncoding = [System.Text.Encoding]::UTF8`。
- 带 `[CmdletBinding()]` 时，`param` 默认值**不得使用 `$PSScriptRoot`**；在函数体内判空后再拼接：
  ```powershell
  param([string]$OutDir)
  # 函数体内：
  if (-not $OutDir) { $OutDir = Join-Path $PSScriptRoot '..\dist' }
  ```
  原因：`powershell -File x.ps1` 调用时参数绑定早于脚本作用域建立，`$PSScriptRoot` 为空串，`Join-Path` 会直接抛异常。

---

## 4. 验证流程（三步门禁，缺一不可）

### ① 构建
```powershell
.\tools\build.ps1
```

### ② 无界面自测
```powershell
.\dist\GitDiffInspect.exe --selftest
```
`SelfTest.cs` 在临时目录调用 `tools\make-testdata-repo.ps1` 思路等价的 git 命令建样本仓库，校验：
- 仓库校验、分支列表、作者列表、基准提交列表（`%x1f` 字段与 `%P` 合并标记）、共同祖先集合、祖先判定
- `--author` 正则转义、`-m --first-parent` 合并提交纳入、`X..ref` 文件并集
- `--name-status` 解析（含 `A/M/D/R`、中文路径、含空格路径）
- unified diff 解析（hunk 行号、`+`/`-`/` `、增删统计、二进制标记、单侧不存在）
- `GitArgs.Quote` 引号与反斜杠转义边界

结果写 `selftest-result.txt`，全绿且退出码 0 才算通过。

### ③ UI 启动冒烟 + 单窗截图闭环

给程序提供直接打开主窗并加载样本仓库的开关（**不占单实例互斥体**）：

```powershell
.\dist\GitDiffInspect.exe --smoke ".\testdata\sample-repo"
# 可选：附带 分支A 分支B 基准X [作者] 同步加载清单，用于原型截图
.\dist\GitDiffInspect.exe --smoke ".\testdata\sample-repo" branchA branchB d3e60be Alice
# 可选第 5 参：加载清单后直接打开该文件的差异视图（M2 原型截图用）
.\dist\GitDiffInspect.exe --smoke ".\testdata\sample-repo" branchA branchB d3e60be Alice "file1.txt"
# 可选第 6 参 "split"：差异视图以左右对比模式打开；第 7 参：预设搜索词并触发高亮
.\dist\GitDiffInspect.exe --smoke ".\testdata\sample-repo" branchA branchB d3e60be Alice "file1.txt" split "f1"
# 第 8 参：预设清单「差异类型」筛选（需用占位值补齐第 5-7 参），M4 截图用
.\dist\GitDiffInspect.exe --smoke ".\testdata\sample-repo" branchA branchB d3e60be Alice none none "仅 B 有"
```

用 `PrintWindow` 只截主窗那一张图，人工/自动检查布局：无横向滚动条、控件不重叠、中文不乱码、文件清单与差异视图正常渲染。WinForms 构造期异常会绕过 `ThreadException` 静默退出（退出码 `0xE0434352`），自测照不到，**这一步不能省**。

> 若本机已有 `win-ui-selfscreenshot` 用户级 skill，直接复用其 `scripts\shot_window.py`（纯 stdlib）。

---

## 5. 观测工具与调试

| 工具 | 用途 |
|---|---|
| `git -C <repo> log --graph --oneline --decorate --all` | 核对样本仓库分支拓扑 |
| `git -C <repo> diff --name-status -M A B` | 与程序清单交叉比对 |
| `git -C <repo> diff --no-ext-diff --no-color -U3 A B -- <path>` | 与程序差异视图交叉比对 |
| `--selftest` + `selftest-result.txt` | 逐项断言结果与耗时 |
| 状态栏 | 实时显示后台任务、文件数、耗时与错误 |

---

## 6. 编码约定与已知坑

1. **含中文的 `.cs` / `.ps1` 必须 UTF-8 with BOM**（见 PROJECT.md C4）。新建/重写后检查 BOM，否则中文在 csc / PowerShell 5.1 下乱码。
2. **.NET 4.6.2 无 `ProcessStartInfo.ArgumentList`**，只能拼 `Arguments`；统一走 `GitArgs.Quote`，禁止裸拼用户输入的路径、分支名、作者名。
3. **git 输出编码**：`StandardOutputEncoding = UTF8` + `-c core.quotepath=false`，缺一不可。
4. **`--author` 是正则匹配且匹配完整 `Name <email>` 行**，姓名与邮箱必须 `Regex.Escape` 后写成 `^<name> <<email>>$`；`^<name>$` 匹配不到任何提交。
5. **退出码语义**：`cat-file -e` 返回 1 是正常「不存在」；不要一律 `throw`。
6. **Win32 / UI 时序**：任何改状态的调用后立刻读状态会拿到中间态，需逐 100ms 采样等待尘埃落定。
7. **布局**：所有页面禁止横向滚动条；diff 内容默认折行，切换不折行时滚动条只允许出现在内容区内，不得撑破窗体。
8. **只读性**：任何情况下不得执行 `merge` / `rebase` / `checkout` / `reset` / `commit` / `push` / `fetch` / `pull` 等写操作或网络操作。
9. **UI 风格统一走 `Ui/UiTheme.cs`**：参照 Ant Design / Bootstrap 的 8px 间距体系、Microsoft YaHei UI 9pt、浅色卡片 + 柔和边框。
   - `UiTheme.ControlHeight = Scale(32)`：组件高度对齐 antd 的 **32px 逻辑像素**，经 DPI 缩放为物理像素（100% → 32px，200% → 64px）；表格行高 `GridRowHeight = Scale(39)`（antd Table 紧凑规格）；字号 `FontBody = 10.5pt`（antd 14px）。**禁止按「文字高 + 少量留白」反推控件高度**——那样在 200% DPI 下文字会占控件高度 63%、上下只剩约 3.5 逻辑像素，视觉上「扁、挤」（本轮返工根因）。顶栏行高与卡片总高按 token 显式推导，禁止写死像素行高或依赖 `AutoSize` 推算。
   - **窗体 `Size`/`MinimumSize` 必须经 `UiTheme.Scale()` 换算**：DPI-aware 且未启用自动缩放时 Size 即物理像素，写死 1180×760 在 200% DPI 下逻辑上只有 590×380，整个界面必然拥挤（这是本轮「拥挤」反馈的主要根因）。
   - 间距一律走 `UiTheme` token 并随 DPI 缩放，取值对齐 antd v5 token：标签与控件间 `LabelGap`（8）、字段组间 `FormGap`（16）、输入框/下拉框左右内边距 `FieldPaddingX`（11，antd Input/Select）、卡片内边距 `CardPadding`（20）、确认条 padding `8px 15px`（antd Alert）。
   - 按钮：宽度 = `TextRenderer.MeasureText` 实测文字宽 + 左右各 `ButtonPaddingX`（15，antd Button `padding: 0 15px`）；**禁止写死 76/136 等 96 DPI 时代的宽度**，否则高 DPI 下按钮文字贴边或被裁。恰好两个汉字的文案由 `CreateButton` 自动插空格（「确 定」「取 消」，antd 中文规范）。
   - 复选框统一用 `UiCheckBox`（自绘：16px 方框、4px 圆角、选中主色底白勾、方框与文字 8px 间距）；原生 CheckBox 样式与整体风格不一致。
   - **水平表单的行内标签必须与同行控件文字垂直居中**（`Anchor = AnchorStyles.Left` + `Margin = 0`，antd 水平表单规范）；只有「标签在上」的垂直字段组才顶对齐。字段标签默认样式带底部 4px margin，直接放进水平行会明显偏上。
   - 下拉框统一用 `UiComboBox`、按钮统一用 `UiButton`、输入框统一用 `RoundedTextBox`（全部自绘：6px 圆角、聚焦主色描边）；原生 `FlatStyle.Flat` 边框过淡，箭头会退化成意义不明的「点」，原生控件无圆角且背景管理不可控。
   - 自绘控件必须 `OnPaintBackground` 置空并在 `OnPaint` 开头先填 `Parent.BackColor`，否则圆角外四角会露出原生背景直角/残影。**不要给自绘控件赋 `BackColor = Color.Transparent`**：该属性要求在 SetStyle 里声明 `SupportsTransparentBackColor` 且声明顺序先于赋值，否则运行时抛「控件不支持透明的背景色」。
   - 原生 ComboBox 高度 = `ItemHeight` + 边框开销（200% DPI 下开销 6px），`UiTheme.ComboBoxItemHeight` 通过临时实例动态测量开销后回推，保证实际高度与 `ControlHeight` 严格一致；写大会溢出行高压住下一行标签。
   - 每个窗口/对话框改完布局后必须走 `--smoke` + 单窗截图闭环，检查标签、按钮文字、表格列是否被裁切或相互遮挡；`DataGridView` 列宽必须在当前 DPI + 单元格 Padding 下实测留量。
   - **DiffPanel 双模式**：统一模式折行（无横向滚动），左右对比模式**不折行**——`TextRenderer.DrawText` 传窄矩形会自动折行叠到下一行，长文本必须 `SingleLine | NoClipping` + 放宽矩形，裁剪交给 `Graphics.SetClip(单元格)`；行号/标记列随栏固定，仅文本随共享横向偏移滚动；列头与中缝后画以盖住滚过的内容。两种模式共享 `DiffParser.BuildPairs` 配对模型，模式切换经 `SetMode` 重建布局并保持行位置。

---

## 7. 里程碑进度

| 里程碑 | 内容 | 状态 |
|---|---|---|
| M0 | 主窗体骨架、`GitArgs` / `GitRunner`、仓库校验、git 探测、项目文件与构建脚本 | 已完成 |
| M1 | 分支/作者/基准提交加载、X 选择对话框与确认条、作者改动文件并集与状态标记 | 已完成 |
| M2 | `DiffParser`、自绘 `DiffPanel`、文件清单双击联动、搜索与差异跳转、统一/左右对比双模式（`SegmentedControl` 切换、配对模型 `BuildPairs`、A/B 列头、共享横向滚动） | 已完成 |
| M3 | 边界回归（A 侧删除文件配对、仅 mode change 空内容安全）、只读性断言（V9：status/refs/stash 快照比对）、大 diff 解析性能门禁（2 万行 < 2s）、`DiffPanel` 字符宽度缓存（折行测宽免重复 GDI 调用）、单侧缺失与二进制文件左右模式冒烟截图 | 已完成 |
| M4 | 最近使用仓库（「最近」按钮 + `%APPDATA%` 设置文件）、窗口尺寸/清单列宽比例持久化（`FillWeight`，含屏幕 clamp）、清单按差异类型筛选（`Core/FileListFilter`）、`AppSettings` 读写往返与容错断言 | 已完成 |

每个里程碑完成后立即更新本表状态，并走 §4 三步验证。

---

## 8. 协作与发布约定（全项目适用）

- **提交信息只写「变动内容总结」**：只列改了什么（模块、文件、行为、数据、版本号），不写「用户提出需求」「讨论有分歧」「我理解错了」等经过与理由；设计取舍写进 `PROJECT.md` §7 决策表。首行 `类型(范围): 动词开头的变动摘要`。若发现历史提交违反此约定且尚未推送，可用 `commit-tree` 保留原 tree 只换 message 重写。
- **`git push` 由用户手动执行**：本机 `credential.helper = helper-selector`，非交互环境会报 `could not read Username`。agent 照常提交，推送命令留给用户在自己终端跑。
- **发布 release 必须等用户明确说「可以发布」**：agent 只准备到「待发布」状态（提交 + 本地 tag + 产物 + 发布说明），打完 tag 停下等确认；不得自行 push tag、不得自行建 release。
- **版本号一经发布即永久占用、不可复用**：判据是远端有没有这个 tag（`git ls-remote --tags origin refs/tags/v<x.y.z>`），不是本地 tag。发版前必查远端；`git ls-remote` 报错时当「不知道」并停下，绝不能当「远端没有」。
- **一个故障只消耗一个正式版本号**：验证没通过不进位；中间装机复现包用预发布后缀（`1.0.0-dev1`），只用于自测，不打 tag、不写发布说明。已进位但从未发布的号可作废跳过，并入下一正式版；发布说明按「用户实际从哪一版升上来」写，不按 commit 序号写。
