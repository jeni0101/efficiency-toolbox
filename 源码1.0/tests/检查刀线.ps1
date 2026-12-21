$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir

$outDir = $TestOutDir
New-Item -ItemType Directory -Path $outDir -Force | Out-Null

$dielineDir = Join-Path $TestSrcDir 'Dieline'
$engineSources = @(
    (Join-Path $dielineDir 'DielineCatalog.cs'),
    (Join-Path $dielineDir 'DielineGeometry.cs'),
    (Join-Path $dielineDir 'DielineShapes.cs'),
    (Join-Path $dielineDir 'DielineCheck.cs'),
    (Join-Path $dielineDir 'DielineExport.cs'),
    (Join-Path $dielineDir 'DielineUserLibrary.cs'),
    (Join-Path $PSScriptRoot 'DielineTest.cs')
)

foreach ($f in $engineSources) {
    if (-not (Test-Path -LiteralPath $f)) {
        throw "缺少刀线引擎源文件：$f"
    }
}

$testExe = Join-Path $outDir 'DielineTest.exe'
$cscArgs = @(
    '/nologo',
    '/platform:x64',
    '/target:exe',
    '/main:DielineTest',
    '/optimize+',
    '/codepage:65001',
    "/out:$testExe",
    "/reference:$WpfDir/WindowsBase.dll",
    '/reference:System.Core.dll',
    '/reference:System.Xml.dll',
    '/reference:System.Web.Extensions.dll'
) + $engineSources

& $CscPath @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "DielineTest.exe 编译失败 ($LASTEXITCODE)"
}

$tempRunDir = Join-Path $outDir 'dieline_test_tmp'
& $testExe $tempRunDir
if ($LASTEXITCODE -ne 0) {
    throw "包装刀线引擎测试失败 ($LASTEXITCODE)"
}
