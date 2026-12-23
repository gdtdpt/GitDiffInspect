# GitDiffInspect 开发环境搭建

> 本文只讲**开发环境准备**。构建、自测、UI 冒烟与编码约定见 [docs/dev-guide.md](docs/dev-guide.md)；
> 项目规范见 [PROJECT.md](PROJECT.md)；使用者安装与操作见 [README.md](README.md)。

---

## 1. 必备组件

| 组件 | 要求 | 说明 |
|---|---|---|
| Visual Studio 2022 | 含「.NET 桌面开发」工作负载 | 提供 MSBuild 与 C# 编译器；**不需要 .NET SDK / dotnet CLI** |
| .NET Framework 4.6.2 目标包 | VS2022 通常自带 | 用于编译 net462 目标 |
| Git for Windows | 提供 `git.exe` | 既是构建期生成样本仓库所需，也是本程序运行时的唯一外部前置 |
| PowerShell 5.1 | Windows 自带 | 执行 `tools\*.ps1` |

目标运行环境为内网脱机 Win10 1709 x64，因此**不引入任何 NuGet 包、不使用 SDK 风格 csproj、不依赖 .NET Core 运行时**。

---

## 2. 环境自检

在仓库根目录用 PowerShell 执行：

```powershell
.\tools\check-dev-env.ps1
```

或手工逐项确认：

```powershell
# 1. 定位 VS2022 / MSBuild（vswhere 随 VS Installer 提供）
$vh = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
& $vh -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe

# 2. 确认 git 可用及版本
git --version

# 3. 确认 PowerShell 版本
$PSVersionTable.PSVersion
```

---

## 3. 目录准备

```powershell
# 进入项目目录（按实际路径）
Set-Location "<项目目录>"   # 按实际克隆路径

# 样本目录由脚本生成，不入库
New-Item -ItemType Directory -Force .\testdata | Out-Null

# 生成测试样本仓库（M1 起提供）
.\tools\make-testdata-repo.ps1
```

`testdata\` 已加入 `.gitignore`，包含本地造的分支/作者/中文路径样本，不提交到远端。

---

## 4. 首次构建与验证

```powershell
.\tools\build.ps1
.\dist\GitDiffInspect.exe --selftest
.\dist\GitDiffInspect.exe --smoke ".\testdata\sample-repo"
```

详细的验证标准、自测项与 UI 截图闭环见 [docs/dev-guide.md](docs/dev-guide.md)。

---

## 5. 文件编码注意

- 所有含中文的 `.cs` / `.ps1` 必须保存为 **UTF-8 with BOM**（Visual Studio「高级保存选项」或 PowerShell 写文件时指定 `UTF8` 编码，PowerShell 5.1 的 `Set-Content -Encoding UTF8` 默认带 BOM）。
- `.md` 文档用 UTF-8 即可。
- 忘记 BOM 会导致 csc 按系统 ANSI(GBK) 解码，中文字符串编译后变成乱码；PowerShell 5.1 读取无 BOM 的中文脚本同样会乱码。
