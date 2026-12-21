param([Parameter(Mandatory=$true)][string[]]$Samples)
if($Samples.Count -ne 6){throw '请按 verify.py 中的顺序提供六份样本'}
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir
New-Item -ItemType Directory -Path $TestOutDir -Force | Out-Null

$outExe = Join-Path $TestOutDir 'Check.exe'
$cscArgs = Get-ToolboxCompileArgs -MainClass 'Check' -OutExe $outExe -ExtraSources @((Join-Path $PSScriptRoot 'Check.cs'))
& $CscPath @cscArgs
if ($LASTEXITCODE -ne 0) {throw '编译失败'}

$refDir = Resolve-ToolboxRefDir
$env:Path="$refDir;$env:Path"
& $outExe $Samples[0,3,4,5]
if ($LASTEXITCODE -ne 0) {throw "编辑测试失败 $LASTEXITCODE"}
