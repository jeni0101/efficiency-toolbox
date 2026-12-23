param(
    [switch]$SkipPlugins
)
$ErrorActionPreference = 'Stop'
$srcRoot = $PSScriptRoot
$workRoot = Split-Path -Parent $srcRoot
Set-Location -LiteralPath $workRoot

$outDir = Join-Path $workRoot '提效工具箱1.0'
$pluginsDir = Join-Path $outDir 'Plugins'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
New-Item -ItemType Directory -Path $pluginsDir -Force | Out-Null

# Locate runtime dependencies (prefer .\提效工具箱1.0, fall back to sibling older versions)
$candidateDirs = @(
    $outDir,
    (Join-Path $workRoot '..\提效工具箱7.0\提效工具箱7.0'),
    (Join-Path $workRoot '..\提效工具箱6.0-flash\提效工具箱6.0-flash')
)

$refDir = $null
$onnx = $null
$mem = $null
foreach ($dir in $candidateDirs) {
    $tryOnnx = Join-Path $dir 'Microsoft.ML.OnnxRuntime.dll'
    $tryMem = Join-Path $dir 'System.Memory.dll'
    if ((Test-Path -LiteralPath $tryOnnx) -and (Test-Path -LiteralPath $tryMem)) {
        $refDir = $dir
        $onnx = $tryOnnx
        $mem = $tryMem
        break
    }
}

if (-not $refDir) {
    throw "缺少运行时依赖（Microsoft.ML.OnnxRuntime.dll / System.Memory.dll）。请确认 .\提效工具箱1.0 目录内包含完整运行时 DLL 与 OCR 资产。"
}

$wpf = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/WPF"
$csc = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "未找到 C# 编译器：$csc"
}

# Auto-scan direct .cs and .xaml files in root and approved module subdirectories.
# Subfolders like Plugins\SamplePlugin and tests\ are intentionally excluded from the main exe.
$scanDirs = @(
    $srcRoot,
    (Join-Path $srcRoot 'Core'),
    (Join-Path $srcRoot 'Plugins'),
    (Join-Path $srcRoot 'AI'),
    (Join-Path $srcRoot 'Extractor'),
    (Join-Path $srcRoot 'Serial'),
    (Join-Path $srcRoot 'Dieline')
)

$sources = New-Object System.Collections.Generic.List[string]
$resources = New-Object System.Collections.Generic.List[string]
$seenResNames = @{}

foreach ($dir in $scanDirs) {
    if (-not (Test-Path -LiteralPath $dir)) {
        continue
    }

    $csFiles = @(Get-ChildItem -LiteralPath $dir -Filter '*.cs' -File | Sort-Object Name)
    foreach ($f in $csFiles) {
        $sources.Add($f.FullName)
    }

    $xamlFiles = @(Get-ChildItem -LiteralPath $dir -Filter '*.xaml' -File | Sort-Object Name)
    foreach ($x in $xamlFiles) {
        $resKey = $x.Name.ToLowerInvariant()
        if ($seenResNames.ContainsKey($resKey)) {
            throw "XAML 嵌入资源名冲突：$($x.Name) 同时存在于 $($seenResNames[$resKey]) 与 $($x.FullName)"
        }
        $seenResNames[$resKey] = $x.FullName
        $resources.Add("/resource:$($x.FullName),$($x.Name)")
    }
}

$zxingDll = Join-Path $srcRoot 'Serial\zxing.dll'
if (-not (Test-Path -LiteralPath $zxingDll)) {
    throw "缺少条码编解码依赖：$zxingDll"
}
$resources.Add("/resource:$zxingDll,zxing.dll")

$iconPath = Join-Path $srcRoot 'studio.ico'
$exePath = Join-Path $outDir '提效工具箱.exe'

$cscArgs = @(
    '/nologo',
    '/platform:x64',
    '/target:winexe',
    '/main:Batch',
    '/unsafe',
    '/optimize+',
    '/codepage:65001',
    "/win32icon:$iconPath",
    "/out:$exePath",
    "/reference:$wpf/PresentationFramework.dll",
    "/reference:$wpf/PresentationCore.dll",
    "/reference:$wpf/WindowsBase.dll",
    '/reference:System.Xaml.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Core.dll',
    '/reference:System.Net.Http.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.Security.dll',
    "/reference:$onnx",
    "/reference:$mem",
    "/reference:$wpf/../netstandard.dll",
    "/reference:$zxingDll"
) + $resources.ToArray() + $sources.ToArray()

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "编译失败（退出码 $LASTEXITCODE）"
}

$appConfig = Join-Path $srcRoot 'app.config'
if (Test-Path -LiteralPath $appConfig) {
    Copy-Item -LiteralPath $appConfig -Destination (Join-Path $outDir '提效工具箱.exe.config') -Force
}

Write-Host "[编译成功] $exePath (源码 $($sources.Count) 个, 嵌入资源 $($resources.Count) 个)" -ForegroundColor Green

if (-not $SkipPlugins) {
    $packBuild = Join-Path $srcRoot 'Plugins\PackagingDesign\编译插件.ps1'
    if (Test-Path -LiteralPath $packBuild) {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $packBuild -HostExePath $exePath
        if ($LASTEXITCODE -ne 0) {
            throw "包装设计插件编译失败（退出码 $LASTEXITCODE）"
        }
    }
}
