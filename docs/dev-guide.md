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
| 阶段 | **M0 已完成，M1 待启动** |
| 目标环境 | 内网脱机 Win10 1709 x64 / .NET Framework 4.6.2 / WinForms / 零第三方依赖 |

---

## 2. 仓库结构

```
GitDiffInspect\
├── PROJECT.md                 权威规范（先读 §2 约束、§6 命令契约、§7 决策表）
├── README.md                  仅面向使用者
├── SETUP.md                   开发环境搭建
├── docs\dev-guide.md          本文
├── dist\GitDiffInspect.exe    交付产物，由 tools\build.ps1 生成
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
│           ├── FileListPanel.cs
│           └── DiffPanel.cs
├── testdata\                   gitignore，不入库；由 tools\make-testdata-repo.ps1 生成
└── tools\
    ├── build.ps1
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
- 仓库校验、分支列表、作者列表、基准提交列表、祖先判定
- `--author` 正则转义、`-m --first-parent` 合并提交纳入、`X..ref` 文件并集
- `--name-status` 解析（含 `A/M/D/R`、中文路径、含空格路径）
- unified diff 解析（hunk 行号、`+`/`-`/` `、增删统计、二进制标记、单侧不存在）
- `GitArgs.Quote` 引号与反斜杠转义边界

结果写 `selftest-result.txt`，全绿且退出码 0 才算通过。

### ③ UI 启动冒烟 + 单窗截图闭环

给程序提供直接打开主窗并加载样本仓库的开关（**不占单实例互斥体**）：

```powershell
.\dist\GitDiffInspect.exe --smoke ".\testdata\sample-repo"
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
4. **`--author` 是正则匹配**，作者名必须 `Regex.Escape` 后加 `^...$`；不要直接把作者名塞进正则。
5. **退出码语义**：`cat-file -e` 返回 1 是正常「不存在」；不要一律 `throw`。
6. **Win32 / UI 时序**：任何改状态的调用后立刻读状态会拿到中间态，需逐 100ms 采样等待尘埃落定。
7. **布局**：所有页面禁止横向滚动条；diff 内容默认折行，切换不折行时滚动条只允许出现在内容区内，不得撑破窗体。
8. **只读性**：任何情况下不得执行 `merge` / `rebase` / `checkout` / `reset` / `commit` / `push` / `fetch` / `pull` 等写操作或网络操作。

---

## 7. 里程碑进度

| 里程碑 | 内容 | 状态 |
|---|---|---|
| M0 | 主窗体骨架、`GitArgs` / `GitRunner`、仓库校验、git 探测、项目文件与构建脚本 | 已完成 |
| M1 | 分支/作者/基准提交加载、祖先提示、作者改动文件并集与状态标记 | 下一步 |
| M2 | `DiffParser`、自绘 `DiffPanel`、文件清单双击联动、搜索与差异跳转 | 待开始 |
| M3 | 异步取消、边界情况、中文/空格/二进制/单侧缺失回归、`--selftest` + UI 冒烟验收 | 待开始 |
| M4（可选） | 最近使用仓库、窗口尺寸/列宽持久化、按差异类型筛选 | 未排期 |

每个里程碑完成后立即更新本表状态，并走 §4 三步验证。

---

## 8. 协作与发布约定（全项目适用）

- **提交信息只写「变动内容总结」**：只列改了什么（模块、文件、行为、数据、版本号），不写「用户提出需求」「讨论有分歧」「我理解错了」等经过与理由；设计取舍写进 `PROJECT.md` §7 决策表。首行 `类型(范围): 动词开头的变动摘要`。若发现历史提交违反此约定且尚未推送，可用 `commit-tree` 保留原 tree 只换 message 重写。
- **`git push` 由用户手动执行**：本机 `credential.helper = helper-selector`，非交互环境会报 `could not read Username`。agent 照常提交，推送命令留给用户在自己终端跑。
- **发布 release 必须等用户明确说「可以发布」**：agent 只准备到「待发布」状态（提交 + 本地 tag + 产物 + 发布说明），打完 tag 停下等确认；不得自行 push tag、不得自行建 release。
- **版本号一经发布即永久占用、不可复用**：判据是远端有没有这个 tag（`git ls-remote --tags origin refs/tags/v<x.y.z>`），不是本地 tag。发版前必查远端；`git ls-remote` 报错时当「不知道」并停下，绝不能当「远端没有」。
- **一个故障只消耗一个正式版本号**：验证没通过不进位；中间装机复现包用预发布后缀（`1.0.0-dev1`），只用于自测，不打 tag、不写发布说明。已进位但从未发布的号可作废跳过，并入下一正式版；发布说明按「用户实际从哪一版升上来」写，不按 commit 序号写。
