#requires -Version 5.1
<#
.SYNOPSIS
    构建「倒计时」单文件 exe。

.DESCRIPTION
    使用 Windows 10/11 自带的 .NET Framework 编译器直接生成 exe，
    产物不依赖任何额外运行库或外部文件。

.PARAMETER Test
    构建自检版本（开启 COUNTDOWN_TEST），输出到 .tmp\selftest\CountdownTest.exe，
    用于渲染界面快照和核对行为，不影响正式发布的 exe。
#>
[CmdletBinding()]
param(
    [string]$OutputName = '倒计时.exe',
    [switch]$Test
)

$ErrorActionPreference = 'Stop'

$root    = Split-Path -Parent $MyInvocation.MyCommand.Definition
$srcDir  = Join-Path $root 'src'
$icon    = Join-Path $root 'assets\icon.ico'

if ($Test) {
    $testDir = Join-Path $root '.tmp\selftest'
    New-Item -ItemType Directory -Path $testDir -Force | Out-Null
    $outPath = Join-Path $testDir 'CountdownTest.exe'
    $tmpExe  = Join-Path $testDir 'CountdownTest.build.exe'
} else {
    $outPath = Join-Path $root $OutputName
    $tmpExe  = Join-Path $root 'Countdown.build.exe'
}

$frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $frameworkDir 'csc.exe'))) {
    $frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$csc = Join-Path $frameworkDir 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw '未找到 .NET Framework 编译器 csc.exe（Windows 10/11 自带）。'
}

# WPF 程序集不在 Framework 目录下，而是在 GAC 里，需要按完整路径引用
function Resolve-Assembly {
    param([string]$Name)

    $file = "$Name.dll"
    $candidates = @(
        (Join-Path $frameworkDir $file),
        (Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_MSIL\$Name"),
        (Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_64\$Name"),
        (Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_32\$Name")
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
        if (Test-Path -LiteralPath $candidate -PathType Container) {
            $found = Get-ChildItem -LiteralPath $candidate -Filter $file -Recurse -File -ErrorAction SilentlyContinue |
                Sort-Object FullName -Descending |
                Select-Object -First 1
            if ($found) { return $found.FullName }
        }
    }
    throw "未找到程序集 $file"
}

if (-not (Test-Path -LiteralPath $icon)) {
    & (Join-Path $root 'tools\make-icon.ps1') -OutFile $icon
}

foreach ($f in @($outPath, $tmpExe)) {
    if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force }
}

$refs = @(
    'System', 'System.Core', 'System.Drawing', 'System.Xaml',
    'WindowsBase', 'PresentationCore', 'PresentationFramework'
)

$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    "/out:$tmpExe", "/win32icon:$icon"
)
if ($Test) { $cscArgs += '/define:COUNTDOWN_TEST' }
foreach ($r in $refs) { $cscArgs += '/r:' + (Resolve-Assembly -Name $r) }
$cscArgs += (Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$cscArgs += "/resource:$(Join-Path $srcDir 'MainWindow.xaml'),MainWindow.xaml"

& $csc @cscArgs
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $tmpExe)) {
    throw '编译失败。'
}

Move-Item -LiteralPath $tmpExe -Destination $outPath -Force

$info = Get-Item -LiteralPath $outPath
'构建完成: {0}  ({1} KB)' -f $info.FullName, [Math]::Round($info.Length / 1KB, 1)
