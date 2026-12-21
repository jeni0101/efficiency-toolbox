$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir

Copy-ToolboxRuntimeAssets -DestDir $TestOutDir -IncludeOcr -IncludeSamples
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'Serial\zxing.dll') -Destination (Join-Path $TestOutDir 'zxing.dll') -Force
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'app.config') -Destination (Join-Path $TestOutDir 'Verify10.exe.config') -Force

$outExe = Join-Path $TestOutDir 'Verify10.exe'
$cscArgs = Get-ToolboxCompileArgs -MainClass 'Verify10' -OutExe $outExe -ExtraSources @((Join-Path $PSScriptRoot '验收10.cs'))
& $CscPath @cscArgs
if ($LASTEXITCODE -ne 0) { throw 'Verify10.exe 编译失败' }

& $outExe $TestOutDir $TestRunDir
if ($LASTEXITCODE -ne 0) { throw "1.0 正式版全场景验收失败 ($LASTEXITCODE)" }
