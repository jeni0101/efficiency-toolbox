param(
    [switch]$SkipUiAudit,
    [string]$UiOutDir = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir

if ([string]::IsNullOrWhiteSpace($UiOutDir)) {
    $UiOutDir = $TestUiOutDir
}

function Require-Script {
    param([string]$FileName)
    $full = Join-Path $PSScriptRoot $FileName
    if (-not (Test-Path -LiteralPath $full)) {
        throw "缺少必需的回归测试脚本: $full"
    }
    return $full
}

function Invoke-Step {
    param([string]$Title, [scriptblock]$Action)
    Write-Host ""
    Write-Host "========================================" -ForegroundColor Cyan
    Write-Host "[STEP] $Title" -ForegroundColor Cyan
    Write-Host "========================================" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "步骤失败 ($LASTEXITCODE): $Title"
    }
    Write-Host "[PASS] $Title" -ForegroundColor Green
}

$compileScript   = Join-Path $TestSrcDir '编译.ps1'
if (-not (Test-Path -LiteralPath $compileScript)) { throw "缺少编译脚本: $compileScript" }
$lintScript      = Require-Script '检查插件规范.ps1'
$serialScript    = Require-Script '检查条码.ps1'
$dielineScript   = Require-Script '检查刀线.ps1'
$proofScript     = Require-Script '检查包装.ps1'
$realProofScript = Require-Script '实稿复测.ps1'
$pluginAiScript  = Require-Script '检查插件AI.ps1'
$packDesignScript = Require-Script '检查包装设计.ps1'
$verify60Script  = Require-Script '运行60Flash验收.ps1'
$verify10Script  = Require-Script '运行10验收.ps1'
$uiAuditScript   = Require-Script '运行UI审查.ps1'

$verFile = Join-Path $TestRootDir 'VERSION'
$verLabel = if (Test-Path -LiteralPath $verFile) { (Get-Content -LiteralPath $verFile -Raw -Encoding UTF8).Trim() } else { '1.x' }

Invoke-Step '1. 主程序与独立插件编译 (编译.ps1)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $compileScript
}

Invoke-Step '2. 插件规范静态扫描 (检查插件规范.ps1 -SelfTest)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $lintScript -SelfTest
}

Invoke-Step '3. 流水码逻辑与全量 PDF 回读 (检查条码.ps1)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $serialScript
}

Invoke-Step '4. 包装刀线 148 盒型几何、导出与用户库回归 (检查刀线.ps1)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $dielineScript
}

Invoke-Step '5. 包装校验引擎、OCR 与面板回归 (检查包装.ps1)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $proofScript
}

Invoke-Step '6. 包装校验实稿复测 (实稿复测.ps1)' {
    $oldPdf = Join-Path $TestRunDir '包装校验示例\旧版.pdf'
    $newPdf = Join-Path $TestRunDir '包装校验示例\新版.pdf'
    if (-not ((Test-Path -LiteralPath $oldPdf) -and (Test-Path -LiteralPath $newPdf))) {
        throw "缺少包装校验示例 PDF: $oldPdf / $newPdf"
    }
    powershell -NoProfile -ExecutionPolicy Bypass -File $realProofScript -Old $oldPdf -New $newPdf -Modes @('standard','fine')
}

Invoke-Step '7. 插件热插拔、DPAPI 与 AI 路由回归 (检查插件AI.ps1)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $pluginAiScript
}

Invoke-Step '8. 包装设计独立插件与 ClearType 字体回归 (检查包装设计.ps1)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $packDesignScript
}

Invoke-Step '9. 6.0-flash 业务核心回归验收 (运行60Flash验收.ps1)' {
    powershell -NoProfile -ExecutionPolicy Bypass -File $verify60Script
}

Invoke-Step "10. v$verLabel 正式版全场景自动化验收 A01-A08 / B01-B06 / C01-C06 (运行10验收.ps1)" {
    powershell -NoProfile -ExecutionPolicy Bypass -File $verify10Script
}

if (-not $SkipUiAudit) {
    Invoke-Step "11. v$verLabel 正式版原生窗口与深浅双主题 UI 截图审查 (运行UI审查.ps1)" {
        powershell -NoProfile -ExecutionPolicy Bypass -File $uiAuditScript -OutDir $UiOutDir
    }
}

Write-Host ""
Write-Host "ALL v$verLabel RELEASE REGRESSION SUITES PASSED!" -ForegroundColor Green
