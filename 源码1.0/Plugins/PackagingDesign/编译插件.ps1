param(
    [string]$HostExePath = '',
    [string]$OutDllPath = ''
)

$ErrorActionPreference = 'Stop'
$pluginDir = $PSScriptRoot
$pluginsRoot = Split-Path -Parent $pluginDir
$srcRoot = Split-Path -Parent $pluginsRoot
$workRoot = Split-Path -Parent $srcRoot

if ([string]::IsNullOrWhiteSpace($HostExePath)) {
    $HostExePath = Join-Path $workRoot '提效工具箱1.0\提效工具箱.exe'
}
if ([string]::IsNullOrWhiteSpace($OutDllPath)) {
    $OutDllPath = Join-Path $workRoot '提效工具箱1.0\Plugins\PackagingDesignPlugin.dll'
}

if (-not (Test-Path -LiteralPath $HostExePath)) {
    throw "未找到宿主主程序：$HostExePath。请先编译主程序（源码1.0\编译.ps1）。"
}

$outParent = Split-Path -Parent $OutDllPath
if (-not [string]::IsNullOrWhiteSpace($outParent) -and -not (Test-Path -LiteralPath $outParent)) {
    New-Item -ItemType Directory -Path $outParent -Force | Out-Null
}

$wpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "未找到 .NET Framework C# 编译器：$csc"
}

$csFiles = @(Get-ChildItem -LiteralPath $pluginDir -Filter '*.cs' -File | Sort-Object Name)
if ($csFiles.Count -eq 0) {
    throw "未在插件目录找到 .cs 源文件：$pluginDir"
}

$xamlFile = Join-Path $pluginDir 'PackagingDesignView.xaml'
if (-not (Test-Path -LiteralPath $xamlFile)) {
    throw "缺少嵌入 XAML 资源文件：$xamlFile"
}

$cscArgs = @(
    '/nologo',
    '/platform:x64',
    '/target:library',
    '/optimize+',
    '/codepage:65001',
    "/out:$OutDllPath",
    "/reference:$HostExePath",
    "/reference:$wpf\PresentationFramework.dll",
    "/reference:$wpf\PresentationCore.dll",
    "/reference:$wpf\WindowsBase.dll",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Xaml.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Net.Http.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.Security.dll',
    "/resource:$xamlFile,PackagingDesignView.xaml"
) + ($csFiles | ForEach-Object { $_.FullName })

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "PackagingDesignPlugin.dll 编译失败（退出码 $LASTEXITCODE）"
}

Write-Host ("[插件编译成功] {0} (源码 {1} 个, 嵌入资源 PackagingDesignView.xaml)" -f $OutDllPath, $csFiles.Count) -ForegroundColor Green
