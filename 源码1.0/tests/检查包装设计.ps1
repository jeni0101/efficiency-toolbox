$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir

$outDir = $TestOutDir
$hostExe = Join-Path $TestRunDir '提效工具箱.exe'
$pluginDll = Join-Path $TestRunDir 'Plugins\PackagingDesignPlugin.dll'

if (-not (Test-Path -LiteralPath $hostExe)) {
    throw "缺少 $hostExe，请先运行 源码1.0\编译.ps1"
}
if (-not (Test-Path -LiteralPath $pluginDll)) {
    throw "缺少 $pluginDll，请先运行 源码1.0\Plugins\PackagingDesign\编译插件.ps1"
}

New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$outPluginsDir = Join-Path $outDir 'Plugins'
New-Item -ItemType Directory -Path $outPluginsDir -Force | Out-Null

Copy-ToolboxRuntimeAssets -DestDir $outDir
Copy-Item -LiteralPath $hostExe -Destination (Join-Path $outDir '提效工具箱.exe') -Force
Copy-Item -LiteralPath $pluginDll -Destination (Join-Path $outPluginsDir 'PackagingDesignPlugin.dll') -Force
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'app.config') -Destination (Join-Path $outDir 'PackagingDesignTest.exe.config') -Force

$testExe = Join-Path $outDir 'PackagingDesignTest.exe'
& $CscPath /nologo /platform:x64 /target:exe /main:PackagingDesignTest /codepage:65001 /optimize+ `
    "/reference:$WpfDir/PresentationFramework.dll" `
    "/reference:$WpfDir/PresentationCore.dll" `
    "/reference:$WpfDir/WindowsBase.dll" `
    /reference:System.Xaml.dll `
    /reference:System.Core.dll `
    /reference:System.Xml.dll `
    /reference:System.Drawing.dll `
    /reference:System.Net.Http.dll `
    /reference:System.Web.Extensions.dll `
    /reference:System.Security.dll `
    "/reference:$hostExe" `
    "/reference:$pluginDll" `
    "/out:$testExe" `
    (Join-Path $PSScriptRoot 'PackagingDesignTest.cs')
if ($LASTEXITCODE -ne 0) { throw "PackagingDesignTest.exe 编译失败 ($LASTEXITCODE)" }

& $testExe $outDir $outPluginsDir
if ($LASTEXITCODE -ne 0) { throw "包装设计插件与字体测试失败 ($LASTEXITCODE)" }
