param(
    [string]$Root
)
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'

if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = [System.IO.Path]::GetFullPath($Root)
$repo = Join-Path $Root 'testdata\sample-repo'
if (Test-Path -LiteralPath $repo) { Remove-Item -LiteralPath $repo -Recurse -Force }
New-Item -ItemType Directory -Force -Path $repo | Out-Null

function Invoke-Git([string[]]$Arguments) {
    & git -c core.quotepath=false -c core.autocrlf=false -C $repo @Arguments
    if ($LASTEXITCODE -ne 0) { throw "git 命令失败($LASTEXITCODE)：git $($Arguments -join ' ')" }
}

function Write-Utf8([string]$Path, [string]$Text) {
    $full = Join-Path $repo $Path
    $dir = Split-Path -Parent $full
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    [System.IO.File]::WriteAllText($full, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function Commit([string]$Name, [string]$Email, [string]$Message) {
    Invoke-Git @('add', '-A')
    Invoke-Git @('-c', "user.name=$Name", '-c', "user.email=$Email", 'commit', '-q', '-m', $Message)
}

Invoke-Git @('init', '-q')
Invoke-Git @('symbolic-ref', 'HEAD', 'refs/heads/main')

# 共同起点 O
Write-Utf8 'common.txt'  "common line 1`ncommon line 2`n"
Write-Utf8 'file1.txt'   "f1 line 1`nf1 line 2`nf1 line 3`n"
Write-Utf8 'file2.txt'   "f2 line 1`nf2 line 2`nf2 line 3`n"
Write-Utf8 '中文 目录\含空格 文件.txt' "中文内容 第一行`n中文内容 第二行`n"
$bin = [byte[]]@(0x00, 0x01, 0x02, 0x7F, 0xFF, 0xFE, 0x41, 0x42)
[System.IO.File]::WriteAllBytes((Join-Path $repo 'binary.bin'), $bin)
Commit 'Alice' 'alice@example.com' 'O: 共同起点'

$origin = (& git -C $repo rev-parse HEAD).Trim()

# 分支 A
Invoke-Git @('checkout', '-q', '-b', 'branchA')
Write-Utf8 'file2.txt' "f2 line 1`nf2 line 2`nf2 line 3`nf2 added by A`n"
Commit 'Alice' 'alice@example.com' 'A1: 修改 file2'
Write-Utf8 'onlyA.txt' "only on branch A`n"
Commit 'Bob' 'bob@example.com' 'A2: 仅 A 新增 onlyA'

# 分支 B
Invoke-Git @('checkout', '-q', '-b', 'branchB', $origin)
Write-Utf8 'file1.txt' "f1 line 1`nf1 line 2`nf1 line 3`nf1 added by B`n"
Write-Utf8 'file3.txt' "file3 created on B`n"
Write-Utf8 'file4.txt' "file4 created on B`n"
Commit 'Alice' 'alice@example.com' 'B1: 修改 file1 并新增 file3/file4'
Write-Utf8 '中文 目录\含空格 文件.txt' "中文内容 第一行`n中文内容 第二行`nB 侧新增中文行`n"
$binB = [byte[]]@(0x00, 0x01, 0x02, 0x7F, 0xFF, 0xFE, 0x43, 0x44, 0x45)
[System.IO.File]::WriteAllBytes((Join-Path $repo 'binary.bin'), $binB)
Commit 'Bob' 'bob@example.com' 'B2: 修改中文文件与二进制文件'

# 合并提交（--no-ff，纳入 merge commit 变更）
Invoke-Git @('-c', 'user.name=Bob', '-c', 'user.email=bob@example.com', 'merge', '-q', '--no-ff', 'branchA', '-m', 'Merge branchA into branchB')

# 合并后两分支各自再改 file1，制造 A/B 差异
Invoke-Git @('checkout', '-q', 'branchA')
Write-Utf8 'file1.txt' "f1 line 1`nf1 line 2`nf1 line 3`nf1 final on A`n"
Commit 'Alice' 'alice@example.com' 'A3: file1 最终改动 A'

Invoke-Git @('checkout', '-q', 'branchB')
Write-Utf8 'file1.txt' "f1 line 1`nf1 line 2`nf1 line 3`nf1 added by B`nf1 final on B`n"
Commit 'Alice' 'alice@example.com' 'B3: file1 最终改动 B'

$status = (& git -C $repo status --porcelain | Out-String).Trim()
if ($status) { throw "样本仓库工作区不干净：$status" }

Write-Host "样本仓库已生成：$repo"
Write-Host "共同起点 O：$origin"
& git -C $repo log --graph --oneline --decorate --all
