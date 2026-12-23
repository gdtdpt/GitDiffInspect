# GitDiffInspect 项目说明（Project Specification）

> **面向读者**：接手本项目的工程师，或参与开发/评审的大语言模型。
> 本文是项目的权威规范：目标、功能边界、技术栈、硬性约束、架构、Git 命令契约、UI 设计、设计决策表与验收标准。
> 最终用户使用手册见 [README.md](README.md)；开发环境搭建见 [SETUP.md](SETUP.md)；
> **构建、自测、观测工具、仓库结构与里程碑进度见 [docs/dev-guide.md](docs/dev-guide.md)**（开发者/agent 入口，本文不再重复展开）。

---

## 1. 项目定位

**一句话**：面向本地 Git 仓库的只读差异核查工具——选定两个分支、一个提交基准点 X 和一位作者，列出该作者自 X 起在两分支上改动过的文件，双击查看两分支上该文件的行级差异。

| 维度 | 说明 |
|---|---|
| 目标机器 | Windows 10 1709 x64（内网脱机，不可安装运行时或第三方工具） |
| 核心目标 | 快速回答「某作者从 X 之后到底动了哪些文件、这些文件在 A/B 两个分支上是否一致、差在哪里」 |
| 交付形态 | 单文件 `dist\GitDiffInspect.exe`，拷贝即用，双击运行 |
| 使用前提 | 目标机已有 `git.exe`（见 C6）；被查仓库为本地完整仓库 |
| 非目标 | 不修改仓库；不做合并/变基/冲突解决；不做图形化提交历史图；不联网 fetch/pull（仅可对比本地已有的远端跟踪分支快照）；不做词级或语法级 diff；不同时对比多个仓库 |

**场景背景**：多人协作中 `pull --rebase` 与 `pull --merge` 混用、分支封版后跨分支合并，容易出现「合并结果里某分支的改动疑似丢失」。Git 的提交历史上能查到改动，但文件树里未必还在。本工具服务于这类事后核查——把「按作者筛提交、汇总文件、逐文件对比两分支」这一串手工命令图形化，且**全程只读，不对仓库产生任何副作用**。

---

## 2. 硬性约束（违反即事故）

| # | 约束 | 原因 |
|---|---|---|
| C1 | 目标框架 **.NET Framework 4.6.2**，禁止升级到 .NET Core / 5+ | 目标机 1709 出厂内置 4.7.1，net462 向下兼容到 LTSB 2016，是「拷贝即用」的前提 |
| C2 | **零第三方 NuGet / npm 依赖**（.NET 侧） | 离线编译、无供应链风险；所需能力（进程调用、diff 渲染）全部用 BCL / GDI 自实现 |
| C3 | UI 框架 **WinForms**，**传统格式 csproj**（非 SDK 风格） | 不依赖 .NET SDK，VS2022 自带 MSBuild 离线可编译 |
| C4 | **含中文的源码文件必须 UTF-8 with BOM**（`.cs` / `.ps1`） | csc 对无 BOM 文件按系统 ANSI(GBK) 解码，中文字符串会编译成乱码；PowerShell 5.1 同样按 ANSI 解码无 BOM 的 `.ps1` |
| C5 | 产物单文件、无外部 DLL；`app.manifest` 声明 `asInvoker` 免管理员 | 部署方式就是「拷一个文件」 |
| C6 | **运行时依赖本机 `git.exe`**（唯一外部前置，是 C2 的明确例外） | 不内置 git 实现、不调用 libgit2；启动时探测 PATH 中的 git，若缺失给出清晰提示与可配置路径入口 |
| C7 | 所有交付脚本用 **PowerShell `.ps1`**（UTF-8 with BOM，开头 `[Console]::OutputEncoding = [System.Text.Encoding]::UTF8`） | 用户本机无常开 POSIX 终端；带 `[CmdletBinding()]` 的脚本 `param` 默认值中**禁止使用 `$PSScriptRoot`**（`-File` 调用时参数绑定早于脚本作用域建立，会直接抛异常） |
| C8 | 必须支持 `--selftest` 无界面自测 + UI 启动冒烟自截图 | 三步验证（构建 / `--selftest` / UI 冒烟）是项目交付门禁 |
| C9 | **UI 所有页面不得出现横向滚动条** | diff 内容区默认折行；长行处理不得撑破窗体布局 |

---

## 3. 技术栈

- **语言/运行时**：C# 7.3 / .NET Framework 4.6.2 / WinForms，x64
- **Git 交互**：`System.Diagnostics.Process` 调用 `git.exe`，读取 stdout/stderr；不写任何 git 对象
- **并发**：`BackgroundWorker` 或 `Task` + `CancellationToken`，所有 git 调用在后台线程执行
- **diff 渲染**：解析 `git diff` 的 unified diff 文本，GDI（`TextRenderer`）自绘统一视图，行号 + 标记 + 着色
- **构建/工具**：`tools\build.ps1`（vswhere 定位 MSBuild → 编译 → 拷贝 `dist`）；`tools\make-testdata-repo.ps1`（生成样本仓库）；`tools\check-dev-env.ps1`（环境自检）

---

## 4. 功能规格

### 4.1 输入项（用户可选）

| 输入 | 来源 | 说明 |
|---|---|---|
| 本地仓库路径 | 文本框 + 目录浏览按钮 | 校验 `git rev-parse --show-toplevel`；显示规范化后的仓库根与校验状态 |
| 分支 A / 分支 B | 下拉列表 | 本地分支 `refs/heads` + 远端跟踪分支 `refs/remotes`（过滤 `origin/HEAD` 等符号引用）；两个下拉可任意组合。**远端跟踪分支反映本地最近一次同步后的快照，工具不自动 `fetch`**，最新远端状态需用户自行同步后再查看 |
| 提交基准点 X（必选） | 紧凑摘要框 + 「选择…」按钮打开提交列表对话框；也可直接粘贴完整/短 hash | 对话框多列显示 `短 hash / 日期 / 作者 / 提交说明 / 标记`，支持关键字搜索与「仅看共同祖先」筛选；标记列区分「共同祖先 / 非祖先 / 合并提交」。选中后主窗显示独立确认条：完整 hash、日期时间、作者与邮箱、完整提交说明、是否为 A/B 共同祖先（非祖先黄色提示）。未选 X 时不允许生成清单 |
| 作者 | 下拉列表 | `%an <%ae>` 去重；按 X 与 A/B 缩小范围；支持「全部作者」 |

### 4.2 核心输出

**改动文件清单**（按方案 A 语义）：

1. 以 X 为共同基线，分别取作者 `u` 在 `X..A` 和 `X..B` 上的提交涉及的文件路径，求并集 `F = F_A ∪ F_B`。
2. 对 `F` 中每个文件，结合 `git diff --name-status -M A B` 的结果，展示：
   - 文件路径
   - A 侧状态 / B 侧状态（相对 X：`新增` / `修改` / `删除` / `重命名` / `与基准一致`；由 `diff --name-status -M X A` 与 `X B` 推导，一次取全，不逐文件调用 `cat-file -e`）
   - 两分支差异（一致 / 有差异 / 仅 A 有 / 仅 B 有）
   - 作者在该文件上的提交数（可选列，便于定位）

**关键语义**：文件清单由「作者的提交」决定，而「两分支当前是否一致」由「两分支最终文件树」决定。两者分离是刻意设计——这能直接暴露「提交历史里有、但树里被覆盖丢失」的情况（见 §7 决策 D1）。

**双击文件 → 差异视图**：
- 调用 `git diff --no-ext-diff --no-color -U3 A B -- <path>`，解析 unified diff 并以统一视图展示。
- 行号列（A 行号 / B 行号）+ 标记列（`+`/`-`/` `）+ 正文着色（`+` 浅绿底、`-` 浅红底、`@@` 蓝底）。
- 顶部信息条：文件路径、`+N -M` 统计、关键字搜索框、「上一处/下一处差异」按钮。
- 单侧不存在时，文件仍可正常打开（git diff 会输出完整的新增/删除差异），状态列标注「仅 A 有 / 仅 B 有」。
- 二进制文件显示 `Binary files differ` 占位提示，不展开十六进制。

### 4.3 交互与性能

- 所有 git 调用后台执行，界面显示进度与「取消」按钮；取消时终止本次启动的 git 子进程。
- 下拉项变化时不清空已选仓库；刷新操作可重复执行。
- 快捷键：`F5` 重新生成清单、`Ctrl+F` 在差异视图中搜索、`Esc` 关闭差异面板或取消后台任务。
- 大仓库保护：提交列表默认上限 500 条（可手动输入 hash 绕过）；文件清单超过一定数量时差异视图按需加载（仅双击时调用 git）。

---

## 5. 架构与模块职责

```
GitDiffInspect\
├── PROJECT.md                     本文档（权威规范）
├── README.md                      用户手册（仅面向使用者）
├── SETUP.md                       开发环境搭建
├── docs\dev-guide.md              开发者/agent/大模型入口
├── dist\GitDiffInspect.exe        交付产物（build.ps1 自动更新）
├── src\
│   ├── GitDiffInspect.sln         解决方案（Debug/Release x64）
│   └── GitDiffInspect\
│       ├── GitDiffInspect.csproj  传统格式 csproj（net462, x64, app.manifest）
│       ├── app.manifest           UAC asInvoker + DPI 感知
│       ├── Program.cs             入口：CLI 分发（--selftest / --smoke / 正常启动）
│       ├── SelfTest.cs            无界面自测：在临时目录建样本仓库，校验各命令与解析器
│       ├── Core\
│       │   ├── GitArgs.cs         参数拼接与引号转义（.NET 4.6.2 无 ArgumentList）
│       │   ├── GitRunner.cs       进程调用、UTF-8 编码、超时、取消、退出码判定
│       │   ├── Models.cs          仓库/分支/作者/提交/文件项/差异行 数据模型
│       │   ├── DiffParser.cs      unified diff 解析（hunk / 行号 / 增删统计 / 二进制）
│       │   └── CompareService.cs  编排：加载元数据、生成文件清单、取单文件 diff
│       └── Ui\
│           ├── MainForm.cs        主窗体、顶栏控件、X 确认条、状态栏、后台任务编排
│           ├── CommitPickerDialog.cs  提交基准点选择对话框（多列、搜索、共同祖先筛选）
│           ├── FileListPanel.cs   文件清单表格、状态标记、双击事件
│           └── DiffPanel.cs       自绘统一 diff 视图、搜索、折叠/折行
├── testdata\                      **本地样本目录（gitignore，不入库）**
└── tools\
    ├── build.ps1                  构建（MSBuild → dist）
    ├── make-testdata-repo.ps1     生成多分支/多作者/含中文路径的样本仓库
    └── check-dev-env.ps1          开发环境自检
```

**分层原则**：`Core` 不引用任何 WinForms 类型，可在 `--selftest` 中无界面直接调用；`Ui` 只通过 `CompareService` 拿数据，不直接拼 git 命令。

---

## 6. Git 命令契约（实现必须遵循）

### 6.1 统一调用规范

- 所有命令加 `-c core.quotepath=false`，使中文文件名原样输出（否则被转义成 `\xxx\xxx`）。
- 使用 `git -C <repo> ...` 指定仓库，不改进程当前目录。
- `ProcessStartInfo`：`UseShellExecute = false`、`CreateNoWindow = true`、`StandardOutputEncoding = UTF8`、`StandardErrorEncoding = UTF8`。
- **.NET 4.6.2 没有 `ProcessStartInfo.ArgumentList`**，必须自行实现 `GitArgs.Quote(string)`：空串转 `""`；含空格/引号/控制字符时用双引号包裹，内部 `"` 转义为 `\"`，结尾反斜杠加倍。
- **不要把非零退出码一律当错误**：`cat-file -e` 返回 1 表示对象不存在，属正常结果；`git diff` 有差异时通常仍返回 0。判定错误以 stderr 内容为主，并记录退出码供诊断。
- 路径参数一律放在 `--` 之后，避免文件名与 revision 名冲突。
- 单条命令默认超时 60 秒，可配置；后台任务取消时 kill 本进程启动的 git 子进程。
- 命令行总长度受 Windows 8191 字符上限约束：**禁止把大量文件路径拼进一条命令**；批量差异状态一次 `git diff --name-status` 拿全，文件内容仅在双击时按需读取。

### 6.2 命令清单

| 用途 | 命令 |
|---|---|
| 仓库校验 | `git -C <repo> rev-parse --show-toplevel` |
| 分支列表 | `git -C <repo> for-each-ref --format=%(refname:short)%09%(objectname:short) refs/heads refs/remotes`（过滤 `*/HEAD`） |
| 作者列表 | `git -C <repo> log --format=%an%x09%ae <A> <B> --not <X>`（X 必选），去重排序 |
| 基准提交列表 | `git -C <repo> log --date=short --format=%H%x1f%h%x1f%ad%x1f%an%x1f%ae%x1f%s%x1f%P -n 500 <A> <B>`；用 `%x1f` 分隔避免摘要含 Tab 错位，`%P` 父数 ≥2 判定 merge commit |
| 共同祖先集合 | `git -C <repo> merge-base --all <A> <B>`；用于提交列表标记「共同祖先」 |
| 祖先关系判定 | `git -C <repo> merge-base --is-ancestor <X> <A>` / `<B>`；退出码 0 = 是祖先 |
| **作者改动文件并集** | `git -c core.quotepath=false -C <repo> log --format= --name-status -m --first-parent --author=^<Regex.Escape(%an)> <<Regex.Escape(%ae)>>$ <X>..<ref>`，对 A、B 各执行一次；「全部作者」时不加 `--author` |
| A/B 侧相对状态 | `git -c core.quotepath=false -C <repo> diff --name-status -M <X> <A>` 与 `<X> <B>`；一次取全，用于推导 A/B 侧状态 |
| 两分支差异状态 | `git -c core.quotepath=false -C <repo> diff --name-status -M <A> <B>` |
| 单侧存在性 | `git -C <repo> cat-file -e <ref>:<path>`（按需补充） |
| **单文件差异** | `git -c core.quotepath=false -C <repo> diff --no-ext-diff --no-color -U3 <A> <B> -- <path>` |

### 6.3 解析规则与边界

- 基准提交列表字段以 `%x1f`（0x1F）分隔，避免提交说明含 Tab 导致错位；`%P` 以空格分隔父 hash，父数 ≥2 判定为合并提交。
- `--name-status` 输出：空行分隔提交，每行 `<status>\t<path>`；`Rxxx`/`Cxxx` 含两个路径（旧、新），取新路径并同时记录旧路径供追溯。
- `--author` 是**正则匹配且默认区分大小写**，匹配对象是完整的 `Name <email>` 作者行（`%an <%ae>`），**不是单独的 `%an`**。精确匹配写法为 `^<Regex.Escape(%an)> <<Regex.Escape(%ae)>>$`（含空格，整体由 `GitArgs.Quote` 加引号）；若需按姓名匹配并合并同名不同邮箱，可用前缀 `^<escaped-an> <`。
- `log --name-status` 默认不输出 merge commit 的变更；加 `-m --first-parent` 使其包含相对第一父的差异——本项目目标场景正是 merge/rebase 混用，冲突解决结果落在 merge commit 中，不能遗漏。代价是同一改动可能被计入多次，清单按路径去重不受影响。
- `X..<ref>` 的语义是「`<ref>` 上不可从 X 到达的提交」。若 X 不是 `<ref>` 的祖先，结果会包含分叉前的提交：UI 必须以黄色提示标注「X 不是 A/B 的共同祖先」，由用户决定是否更换基准点。
- unified diff 解析需处理：`diff --git`、`---`/`+++`、`@@ -a[,b] +c[,d] @@`、行首 `+` / `-` / ` ` / `\ No newline at end of file`；二进制标记 `Binary files ... differ`。
- `--no-ext-diff --no-color` 必须有，防止用户全局 gitconfig 中的 difftool、着色或 `diff.external` 劫持输出。
- `git diff A B` 是从 A 到 B 的方向：状态 `A` 表示 B 相对 A 新增、`D` 表示 B 相对 A 删除；UI 文案需按此方向表述，避免歧义。

---

## 7. 设计决策表

| # | 决策 | 备选 | 理由 |
|---|---|---|---|
| D1 | 文件清单按「作者提交」定，状态按「两分支最终树」定 | 只用 `git diff A B` 全量 | 直接回答「某人改过哪些文件、两边是否一致」，并能暴露「历史有、树里被覆盖」的典型丢失 |
| D2 | 自绘统一 diff 视图，diff 算法交给 `git diff` | 自实现 LCS / 调用外部 difftool | 零第三方依赖、结果与命令行权威一致、脱机体验统一；避免自写 diff 算法的正确性与性能风险 |
| D3 | 基准点采用 `X..<ref>` + 非祖先黄色提示 | 强制 `--ancestry-path` / 强制 X 必须是共同祖先 | 语义简单直观；不阻断特殊排查场景，但显式提示误读风险 |
| D4 | 作者提交遍历加 `-m --first-parent`，纳入 merge commit 变更 | `--no-merges` | 目标场景为 merge 与 rebase 混用，冲突解决会导致改动在 merge commit 中被抵消，必须可见 |
| D5 | 全程只读，不提供任何 git 写操作 | 增加一键合并/检出 | 核查工具必须无副作用，避免对已封版仓库造成二次破坏 |
| D6 | 不做磁盘缓存 | 缓存历史与 diff 结果 | 避免敏感代码落盘；性能靠后台异步与按需加载已足够 |
| D7 | diff 视图默认折行 | 默认横向滚动 | 满足 C9「页面不得出现横向滚动条」；长行场景可切换不折行（仅在内容区内水平滚动，不撑破窗体） |
| D8 | X 必选，采用「摘要框 + 提交选择对话框 + 主窗确认条」 | 自动取 merge-base / 单选下拉框 | 分支间一旦发生合并，`merge-base` 会被推向其中一侧并吞掉合并前历史，偏离核查目标；下拉框单行塞不下多字段、无法检索、选后看不清完整节点信息 |
| D9 | A/B 侧状态由 `diff --name-status -M X A/B` 一次推导 | 逐文件 `cat-file -e` | 一次取全避免 N 次进程调用，同时给出相对 X 的新增/修改/删除/重命名语义；`cat-file -e` 仅留作按需补充 |
| D10 | UI 行高与按钮宽度按当前 DPI 动态计算，下拉框自绘 | 写死 32px 行高 / 固定按钮宽度 / 原生 `FlatStyle.Flat` ComboBox | WinForms 的 TextBox/ComboBox 原生最小高度随 DPI 增长，写死行高会导致控件溢出、遮挡按钮与标签；高 DPI 下写死按钮宽度会裁切文字；原生 Flat 下拉箭头边框过淡，视觉上退化为意义不明的「点」 |

---

## 8. 验收标准

### 8.1 功能验收（基于 `tools\make-testdata-repo.ps1` 生成的样本仓库）

样本仓库需包含：共同起点 O；分支 A、B；两位以上作者；文件1 在两分支均被修改（制造冲突/覆盖）、文件2 仅 A 修改、文件3 与文件4 仅 B 新增；一个包含中文名和空格的文件；一个 merge commit；一个二进制文件。

| 编号 | 验收项 | 期望结果 |
|---|---|---|
| V1 | 选仓库、A/B、X、作者后生成清单 | 清单恰好等于该作者自 X 起在 A/B 上改动文件的并集 |
| V2 | 文件1（两分支均改） | 状态列正确显示「有差异」，双击后可见 A、B 两侧改动 |
| V3 | 文件3/4（仅 B 新增） | 状态列显示「仅 B 有」，双击可见完整新增 diff |
| V4 | 中文名 / 含空格文件 | 路径显示不乱码、不转义，双击正常打开 diff |
| V5 | 二进制文件 | 显示 `Binary files differ` 占位，不崩溃 |
| V6 | X 非 A/B 共同祖先 | 出现黄色提示，`X..ref` 结果仍可按语义生成 |
| V7 | 切换作者 / 切换 X / 切换分支 | 清单与差异随之刷新，无残留旧数据 |
| V8 | 大仓库或长耗时任务中点击取消 | 后台 git 进程被终止，UI 不冻结、不报错 |
| V9 | 只读性 | 操作前后 `git status --porcelain` 与所有 ref 均无变化 |
| V10 | 布局 | 所有页面无横向滚动条；缩放窗体后控件布局正常 |

### 8.2 交付门禁（三步验证）

见 [docs/dev-guide.md](docs/dev-guide.md) 的「验证流程」：① `tools\build.ps1` 构建；② `GitDiffInspect.exe --selftest` 无界面自测；③ UI 启动冒烟 + 单窗截图闭环。三步全绿才算完成一个里程碑。

### 8.3 协作与发布约定

- 提交信息**只写变动内容总结**，不写过程、分歧或理由；首行 `类型(范围): 动词开头的变动摘要`。
- `git push` 由用户手动执行，agent 不代推。
- 发布 release 必须等用户明确说「可以发布」；版本号一经发布即永久占用（以远端 tag 为准），一个故障只消耗一个正式版本号；中间包用预发布后缀，不打 tag、不写发布说明。
- 以上约定的操作细节与脚本示例见 [docs/dev-guide.md](docs/dev-guide.md)。
