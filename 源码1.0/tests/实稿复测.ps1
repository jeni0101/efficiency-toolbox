param([string]$Old,[string]$New,[string[]]$Modes=@("standard","fine"))
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir
Copy-ToolboxRuntimeAssets -DestDir $TestOutDir -IncludeOcr
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'app.config') -Destination (Join-Path $TestOutDir 'CompareFiles.exe.config') -Force

$outExe = Join-Path $TestOutDir 'CompareFiles.exe'
$cscArgs = Get-ToolboxCompileArgs -MainClass 'CompareFiles' -OutExe $outExe -ExtraSources @(
    (Join-Path $PSScriptRoot 'Check.cs'),
    (Join-Path $PSScriptRoot 'CompareFiles.cs')
)
& $CscPath @cscArgs
if($LASTEXITCODE){throw '测试编译失败'}

& $outExe $Old $New @Modes
if($LASTEXITCODE){throw '包装校验测试未通过'}
