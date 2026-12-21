$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir

Copy-ToolboxRuntimeAssets -DestDir $TestOutDir -IncludeOcr -IncludeSamples
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'app.config') -Destination (Join-Path $TestOutDir 'Verify60Flash.exe.config') -Force

$outExe = Join-Path $TestOutDir 'Verify60Flash.exe'
$cscArgs = Get-ToolboxCompileArgs -MainClass 'Verify60Flash' -OutExe $outExe -ExtraSources @((Join-Path $PSScriptRoot '验收60Flash.cs'))
& $CscPath @cscArgs
if ($LASTEXITCODE -ne 0) { throw 'Verify60Flash.exe 编译失败' }

& $outExe $TestOutDir
if ($LASTEXITCODE -ne 0) { throw "6.0-flash 全场景验收失败 ($LASTEXITCODE)" }
