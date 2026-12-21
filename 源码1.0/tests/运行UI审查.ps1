param(
    [string]$OutDir = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir

if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = $TestUiOutDir
}

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
Copy-ToolboxRuntimeAssets -DestDir $TestOutDir -IncludeOcr -IncludeSamples
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'app.config') -Destination (Join-Path $TestOutDir 'UiAudit.exe.config') -Force

$outExe = Join-Path $TestOutDir 'UiAudit.exe'
$cscArgs = Get-ToolboxCompileArgs -MainClass 'UiAudit' -OutExe $outExe -ExtraSources @((Join-Path $PSScriptRoot 'UiAudit.cs'))
& $CscPath @cscArgs
if ($LASTEXITCODE -ne 0) { throw 'UiAudit.exe 编译失败' }

$icoPath = (Resolve-Path -LiteralPath (Join-Path $TestSrcDir 'studio.ico')).Path
& $outExe $OutDir $icoPath
if ($LASTEXITCODE -ne 0) { throw "UiAudit 运行失败 ($LASTEXITCODE)" }
