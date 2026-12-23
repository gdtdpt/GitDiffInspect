param(
    [string]$Root
)
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'

if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$ok = $true

function Report([string]$name, [bool]$pass, [string]$detail) {
    $script:ok = $script:ok -and $pass
    $mark = if ($pass) { '[OK]  ' } else { '[FAIL]' }
    Write-Host "$mark $name : $detail"
}

$vh = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = $null
if (Test-Path $vh) {
    $found = & $vh -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' 2>$null
    if ($found) { $msbuild = @($found)[0] }
}
if (-not $msbuild) {
    foreach ($edition in @('Community', 'Professional', 'Enterprise')) {
        $p = Join-Path ${env:ProgramFiles} "Microsoft Visual Studio\2022\$edition\MSBuild\Current\Bin\MSBuild.exe"
        if (Test-Path $p) { $msbuild = $p; break }
    }
}
Report 'VS2022 MSBuild' ([bool]$msbuild) "$(if ($msbuild) { $msbuild } else { '未找到' })"

$ref = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.6.2'
Report '.NET Framework 4.6.2 目标包' (Test-Path $ref) $ref

$git = Get-Command git.exe -ErrorAction SilentlyContinue
if ($git) {
    $ver = & git.exe --version
    Report 'git.exe' $true $ver
} else {
    Report 'git.exe' $false '不在 PATH 中'
}

Report 'PowerShell 5.1' ($PSVersionTable.PSVersion.Major -eq 5) $PSVersionTable.PSVersion.ToString()

if ($ok) { Write-Host '开发环境检查通过。' } else { Write-Host '开发环境检查未通过，请补齐上述缺失项。'; exit 1 }
