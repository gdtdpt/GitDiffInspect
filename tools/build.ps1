param(
    [string]$Root,
    [string]$Configuration = 'Release'
)
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'

if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Root = [System.IO.Path]::GetFullPath($Root)
$sln = Join-Path $Root 'src\GitDiffInspect.sln'
$outDir = Join-Path $Root 'dist'

if (-not (Test-Path $sln)) { throw "找不到解决方案文件：$sln" }

function Find-MSBuild {
    $vh = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vh) {
        $found = & $vh -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' 2>$null
        if ($found) {
            $first = @($found)[0]
            if (Test-Path $first) { return $first }
        }
    }
    $candidates = @()
    foreach ($base in @(${env:ProgramFiles}, ${env:ProgramFiles(x86)})) {
        if (-not $base) { continue }
        foreach ($edition in @('Community', 'Professional', 'Enterprise')) {
            $candidates += Join-Path $base "Microsoft Visual Studio\2022\$edition\MSBuild\Current\Bin\MSBuild.exe"
        }
    }
    foreach ($c in $candidates) { if (Test-Path $c) { return $c } }
    return $null
}

$msbuild = Find-MSBuild
if (-not $msbuild) { throw '未找到 VS2022 MSBuild，请先安装 Visual Studio 2022 的「.NET 桌面开发」工作负载。' }

Write-Host "使用 MSBuild: $msbuild"
& $msbuild $sln "/p:Configuration=$Configuration" /p:Platform=x64 /v:minimal /nologo
if ($LASTEXITCODE -ne 0) { throw "编译失败，MSBuild 退出码：$LASTEXITCODE" }

$built = Join-Path $Root "src\GitDiffInspect\bin\x64\$Configuration\GitDiffInspect.exe"
if (-not (Test-Path $built)) { throw "未找到编译产物：$built" }

if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Force $outDir | Out-Null }
$target = Join-Path $outDir 'GitDiffInspect.exe'
Copy-Item -Path $built -Destination $target -Force
Write-Host "已生成：$target"
