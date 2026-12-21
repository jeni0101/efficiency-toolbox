$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir
New-Item -ItemType Directory -Path $TestOutDir -Force | Out-Null

$zxing = Join-Path $TestSrcDir 'Serial\zxing.dll'
$verifyExe = Join-Path $TestOutDir 'Verify.exe'
& $CscPath /nologo /platform:x64 /target:exe /codepage:65001 /optimize+ /r:System.Drawing.dll "/r:$zxing" "/out:$verifyExe" `
    (Join-Path $TestSrcDir 'Serial\Job.cs') (Join-Path $TestSrcDir 'Serial\Export.cs') (Join-Path $PSScriptRoot 'Verify.cs')
if($LASTEXITCODE){throw 'test compile error'}

Copy-Item -LiteralPath $zxing -Destination (Join-Path $TestOutDir 'zxing.dll') -Force
& $verifyExe $TestOutDir
if($LASTEXITCODE){throw '逻辑测试失败'}

# 优先检查 Python+zxingcpp，否则使用内置零依赖 C# pdfium+ZXing.Net 回读校验器
$decoderDir = Join-Path $TestOutDir 'decoder'
$pyExe = $null
foreach ($cand in @('E:\Obsidian\tools\python\python.exe', 'python')) {
    if ($cand -eq 'python') {
        $cmd = Get-Command python -ErrorAction SilentlyContinue
        if ($cmd -and $cmd.Source -notmatch 'WindowsApps') { $pyExe = $cmd.Source; break }
    } elseif (Test-Path -LiteralPath $cand) {
        $pyExe = $cand; break
    }
}

$usePython = $false
if ($pyExe -and (Test-Path -LiteralPath $decoderDir)) {
    & $pyExe -c "import sys; sys.path.insert(0, r'$decoderDir'); import zxingcpp, PIL" 2>$null
    if ($LASTEXITCODE -eq 0) { $usePython = $true }
}

if ($usePython) {
    & $pyExe (Join-Path $PSScriptRoot 'decode.py')
    if($LASTEXITCODE){throw '输出文件回读失败(python)'}
} else {
    $refDir = Resolve-ToolboxRefDir
    Copy-Item -LiteralPath (Join-Path $refDir 'pdfium.dll') -Destination (Join-Path $TestOutDir 'pdfium.dll') -Force
    $decodeExe = Join-Path $TestOutDir 'DecodePdf.exe'
    & $CscPath /nologo /platform:x64 /target:exe /codepage:65001 /optimize+ `
        /r:System.Core.dll /r:System.Drawing.dll /r:System.Xml.dll /r:System.Xml.Linq.dll "/r:$zxing" `
        "/out:$decodeExe" (Join-Path $PSScriptRoot 'DecodePdf.cs')
    if($LASTEXITCODE){throw 'DecodePdf 编译失败'}
    & $decodeExe $TestOutDir
    if($LASTEXITCODE){throw '输出文件回读失败(C#)'}
}
