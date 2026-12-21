# Shared environment and compiler helper for 1.0 release test scripts
$script:TestSrcDir = Split-Path -Parent $PSScriptRoot
$script:TestRootDir = Split-Path -Parent $script:TestSrcDir
$script:TestRunDir = Join-Path $script:TestRootDir '提效工具箱1.0'
$script:TestOutDir = Join-Path $script:TestRootDir '验收1.0'
$script:TestUiOutDir = Join-Path $script:TestOutDir 'UI'
$script:WpfDir = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/WPF"
$script:CscPath = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"

function Resolve-ToolboxRefDir {
    $onnx = Join-Path $script:TestRunDir 'Microsoft.ML.OnnxRuntime.dll'
    $mem = Join-Path $script:TestRunDir 'System.Memory.dll'
    if ((Test-Path -LiteralPath $onnx) -and (Test-Path -LiteralPath $mem)) {
        return $script:TestRunDir
    }
    $fallback = Join-Path (Split-Path -Parent $script:TestRootDir) '提效工具箱6.0-flash\提效工具箱6.0-flash'
    if ((Test-Path -LiteralPath (Join-Path $fallback 'Microsoft.ML.OnnxRuntime.dll')) -and
        (Test-Path -LiteralPath (Join-Path $fallback 'System.Memory.dll'))) {
        return $fallback
    }
    throw "缺少运行时依赖（Microsoft.ML.OnnxRuntime.dll / System.Memory.dll），请检查 $($script:TestRunDir) 或 ..\提效工具箱6.0-flash\提效工具箱6.0-flash"
}

function Copy-ToolboxRuntimeAssets {
    param(
        [Parameter(Mandatory = $true)][string]$DestDir,
        [switch]$IncludeOcr,
        [switch]$IncludeSamples
    )
    $refDir = Resolve-ToolboxRefDir
    New-Item -ItemType Directory -Path $DestDir -Force | Out-Null
    Copy-Item -Path (Join-Path $refDir '*.dll') -Destination $DestDir -Force
    if ($IncludeOcr) {
        $ocrSrc = Join-Path $refDir 'OCR'
        if (Test-Path -LiteralPath $ocrSrc) {
            Copy-Item -Path $ocrSrc -Destination $DestDir -Force -Recurse
        }
    }
    if ($IncludeSamples) {
        $sampleSrc = Join-Path $script:TestRunDir '包装校验示例'
        if (-not (Test-Path -LiteralPath $sampleSrc)) {
            $sampleSrc = Join-Path $refDir '包装校验示例'
        }
        if (Test-Path -LiteralPath $sampleSrc) {
            Copy-Item -Path $sampleSrc -Destination $DestDir -Force -Recurse
        }
    }
}

function Get-ToolboxCompileArgs {
    param(
        [Parameter(Mandatory = $true)][string]$MainClass,
        [Parameter(Mandatory = $true)][string]$OutExe,
        [string[]]$ExtraSources = @(),
        [string[]]$ExtraRefs = @()
    )
    $refDir = Resolve-ToolboxRefDir
    $onnx = Join-Path $refDir 'Microsoft.ML.OnnxRuntime.dll'
    $mem = Join-Path $refDir 'System.Memory.dll'
    $zxing = Join-Path $script:TestSrcDir 'Serial\zxing.dll'

    $sources = @()
    $rootCs = Get-ChildItem -LiteralPath $script:TestSrcDir -Filter '*.cs' -File | Sort-Object Name
    foreach ($f in $rootCs) { $sources += $f.FullName }

    foreach ($sub in @('Core', 'Plugins', 'AI', 'Extractor', 'Serial', 'Dieline')) {
        $subPath = Join-Path $script:TestSrcDir $sub
        if (Test-Path -LiteralPath $subPath) {
            foreach ($f in (Get-ChildItem -LiteralPath $subPath -Filter '*.cs' -File | Sort-Object Name)) {
                $sources += $f.FullName
            }
        }
    }
    foreach ($s in $ExtraSources) {
        if (-not [string]::IsNullOrWhiteSpace($s)) { $sources += $s }
    }

    $resources = @()
    $seenResNames = @{}
    foreach ($x in (Get-ChildItem -LiteralPath $script:TestSrcDir -Filter '*.xaml' -File | Sort-Object Name)) {
        $resKey = $x.Name.ToLowerInvariant()
        if ($seenResNames.ContainsKey($resKey)) {
            throw "XAML 嵌入资源名冲突：$($x.Name) 同时存在于 $($seenResNames[$resKey]) 与 $($x.FullName)"
        }
        $seenResNames[$resKey] = $x.FullName
        $resources += "/resource:$($x.FullName),$($x.Name)"
    }
    foreach ($sub in @('Core', 'Plugins', 'AI', 'Extractor', 'Serial', 'Dieline')) {
        $subPath = Join-Path $script:TestSrcDir $sub
        if (Test-Path -LiteralPath $subPath) {
            foreach ($x in (Get-ChildItem -LiteralPath $subPath -Filter '*.xaml' -File | Sort-Object Name)) {
                $resKey = $x.Name.ToLowerInvariant()
                if ($seenResNames.ContainsKey($resKey)) {
                    throw "XAML 嵌入资源名冲突：$($x.Name) 同时存在于 $($seenResNames[$resKey]) 与 $($x.FullName)"
                }
                $seenResNames[$resKey] = $x.FullName
                $resources += "/resource:$($x.FullName),$($x.Name)"
            }
        }
    }
    $resources += "/resource:$zxing,zxing.dll"

    $argsList = @(
        '/nologo',
        '/platform:x64',
        '/target:exe',
        "/main:$MainClass",
        '/unsafe',
        '/optimize+',
        '/codepage:65001',
        "/out:$OutExe",
        "/reference:$($script:WpfDir)/PresentationFramework.dll",
        "/reference:$($script:WpfDir)/PresentationCore.dll",
        "/reference:$($script:WpfDir)/WindowsBase.dll",
        '/reference:System.Xaml.dll',
        '/reference:System.Core.dll',
        '/reference:System.Net.Http.dll',
        '/reference:System.Web.Extensions.dll',
        '/reference:System.Security.dll',
        '/reference:System.Drawing.dll',
        '/reference:System.Windows.Forms.dll',
        "/reference:$onnx",
        "/reference:$mem",
        "/reference:$($script:WpfDir)/../netstandard.dll",
        "/reference:$zxing"
    ) + $ExtraRefs + $resources + $sources

    return ,$argsList
}
