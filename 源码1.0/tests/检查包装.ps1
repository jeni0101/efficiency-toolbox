$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir
Copy-ToolboxRuntimeAssets -DestDir $TestOutDir -IncludeOcr
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'app.config') -Destination (Join-Path $TestOutDir 'ProofTest.exe.config') -Force

$outExe = Join-Path $TestOutDir 'ProofTest.exe'
$cscArgs = Get-ToolboxCompileArgs -MainClass 'ProofTest' -OutExe $outExe -ExtraSources @(
    (Join-Path $PSScriptRoot 'Check.cs'),
    (Join-Path $PSScriptRoot 'ProofTest.cs')
)
& $CscPath @cscArgs
if($LASTEXITCODE){throw '测试编译失败'}

& $outExe
if($LASTEXITCODE){throw '包装校验测试未通过'}
