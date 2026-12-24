[CmdletBinding()]
param(
    # 项目目录；默认为本脚本所在目录的上一级（tools\..\）
    [string]$ProjectDir,
    # 可选版本号，带则打包为 GitDiffInspect-<Version>.zip；默认 GitDiffInspect.zip
    [string]$Version
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

if (-not $ProjectDir) { $ProjectDir = Join-Path $PSScriptRoot '..' }
$ProjectDir = (Resolve-Path $ProjectDir).Path
$dist = Join-Path $ProjectDir 'dist'
$exe = Join-Path $dist 'GitDiffInspect.exe'

if (-not (Test-Path $exe)) {
    throw "未找到 $exe。请先运行 tools\build.ps1 构建后再打包。"
}

$exeItem = Get-Item $exe
$zipName = if ($Version) { "GitDiffInspect-$Version.zip" } else { "GitDiffInspect.zip" }
$zipPath = Join-Path $dist $zipName

if (Test-Path $zipPath) { Remove-Item $zipPath -Force -Confirm:$false }
Compress-Archive -Path $exe -DestinationPath $zipPath

$zipItem = Get-Item $zipPath
Write-Output ("打包完成：" + $zipItem.FullName)
Write-Output ("  exe 构建时间：" + $exeItem.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"))
Write-Output ("  zip 大小：" + [math]::Round($zipItem.Length / 1KB, 1) + " KB（内容：GitDiffInspect.exe）")
