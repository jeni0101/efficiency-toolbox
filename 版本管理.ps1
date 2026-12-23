param(
    [Parameter(Position = 0)]
    [ValidateSet('status', 'sync', 'sync-version', 'build', 'test', 'clean', 'release', 'help')]
    [string]$Action = 'status',

    [string]$Version = '',
    [string]$Note = '',
    [switch]$Quick,
    [switch]$SkipUiAudit,
    [switch]$SkipPlugins,
    [switch]$SkipTests,
    [switch]$Push
)

$ErrorActionPreference = 'Stop'
$RepoRoot = $PSScriptRoot
$VersionFile = Join-Path $RepoRoot 'VERSION'
$SrcDir = Join-Path $RepoRoot '源码1.0'
$RunDir = Join-Path $RepoRoot '提效工具箱1.0'
$AcceptDir = Join-Path $RepoRoot '验收1.0'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Invoke-Git {
    param([string[]]$GitArgs, [switch]$IgnoreError)
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & git -C $RepoRoot @GitArgs 2>&1
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prev
    }
    if (-not $IgnoreError -and $code -ne 0) {
        $msg = ($out | Out-String).Trim()
        throw "git $($GitArgs -join ' ') 失败 (退出码 $code): $msg"
    }
    return $out
}

function Read-CurrentVersion {
    if (-not (Test-Path -LiteralPath $VersionFile)) {
        throw "缺少根目录版本文件: $VersionFile"
    }
    $v = (Get-Content -LiteralPath $VersionFile -Raw -Encoding UTF8).Trim()
    Assert-SemVer $v
    return $v
}

function Assert-SemVer {
    param([string]$Ver)
    if ($Ver -notmatch '^(\d+)\.(\d+)\.(\d+)$') {
        throw "版本号格式无效: '$Ver'（须为 MAJOR.MINOR.PATCH，例如 1.1.0）"
    }
}

function Update-TextFileRegex {
    param(
        [string]$Path,
        [hashtable[]]$Rules
    )
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "版本同步目标文件不存在: $Path"
    }
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    $updated = $text
    foreach ($r in $Rules) {
        $pattern = $r.Pattern
        $replacement = $r.Replacement
        if (-not [System.Text.RegularExpressions.Regex]::IsMatch($updated, $pattern)) {
            throw "在 $Path 中未找到预期的版本模式: $pattern"
        }
        $updated = [System.Text.RegularExpressions.Regex]::Replace($updated, $pattern, $replacement)
    }
    if ($updated -ne $text) {
        [System.IO.File]::WriteAllText($Path, $updated, $Utf8NoBom)
        Write-Host ("  [SYNC] {0}" -f $Path.Substring($RepoRoot.Length).TrimStart('\')) -ForegroundColor DarkGray
    }
}

function Sync-VersionMetadata {
    param([string]$TargetVersion)
    Assert-SemVer $TargetVersion
    $parts = $TargetVersion.Split('.')
    $major = $parts[0]
    $minor = $parts[1]
    $patch = $parts[2]
    $edition = "$major.$minor"
    $ver3 = "$major.$minor.$patch"
    $ver4 = "$major.$minor.$patch.0"

    [System.IO.File]::WriteAllText($VersionFile, "$ver3`n", $Utf8NoBom)
    Write-Host "[版本同步] VERSION = $ver3 (展示版 $edition / 程序集 $ver4)" -ForegroundColor Cyan

    # 1. Main AssemblyInfo.cs
    Update-TextFileRegex (Join-Path $SrcDir 'AssemblyInfo.cs') @(
        @{ Pattern = 'AssemblyTitle\("提效工具箱 [^"]+"\)'; Replacement = "AssemblyTitle(`"提效工具箱 $edition`")" },
        @{ Pattern = 'AssemblyDescription\("提效工具箱 [0-9]+\.[0-9]+([^"]*)"\)'; Replacement = "AssemblyDescription(`"提效工具箱 $edition`$1`")" },
        @{ Pattern = 'AssemblyProduct\("提效工具箱 [^"]+"\)'; Replacement = "AssemblyProduct(`"提效工具箱 $edition`")" },
        @{ Pattern = 'AssemblyVersion\("[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+"\)'; Replacement = "AssemblyVersion(`"$ver4`")" },
        @{ Pattern = 'AssemblyFileVersion\("[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+"\)'; Replacement = "AssemblyFileVersion(`"$ver4`")" }
    )

    # 2. Core\TaskSession.cs (keep Toolbox10 config dir & mutex stable across 1.x)
    Update-TextFileRegex (Join-Path $SrcDir 'Core\TaskSession.cs') @(
        @{ Pattern = 'public const string EditionLabel = "[^"]+";'; Replacement = "public const string EditionLabel = `"$edition`";" },
        @{ Pattern = 'public const string DisplayTitle = "提效工具箱 [^"]+";'; Replacement = "public const string DisplayTitle = `"提效工具箱 $edition`";" },
        @{ Pattern = 'public const string VersionString = "[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+";'; Replacement = "public const string VersionString = `"$ver4`";" }
    )

    # 3. view.xaml
    Update-TextFileRegex (Join-Path $SrcDir 'view.xaml') @(
        @{ Pattern = 'Title="提效工具箱 [^"]+"'; Replacement = "Title=`"提效工具箱 $edition`"" }
    )

    # 4. AI\OpenAiClient.cs
    Update-TextFileRegex (Join-Path $SrcDir 'AI\OpenAiClient.cs') @(
        @{ Pattern = '你是「提效工具箱 [0-9]+\.[0-9]+」'; Replacement = "你是「提效工具箱 $edition」" },
        @{ Pattern = 'Toolbox-AI/[0-9]+\.[0-9]+'; Replacement = "Toolbox-AI/$edition" }
    )

    # 5. Core\SettingsWindow.cs search keywords
    Update-TextFileRegex (Join-Path $SrcDir 'Core\SettingsWindow.cs') @(
        @{ Pattern = 'Keywords = "关于 版本 version about [^"]+"'; Replacement = "Keywords = `"关于 版本 version about $edition $ver3`"" }
    )

    # 6. BuiltInAdapters.cs
    Update-TextFileRegex (Join-Path $SrcDir 'Plugins\BuiltInAdapters.cs') @(
        @{ Pattern = 'Version = "[0-9]+\.[0-9]+\.[0-9]+",'; Replacement = "Version = `"$ver3`"," }
    )

    # 7. SampleToolPlugin.cs
    $samplePlugin = Join-Path $SrcDir 'Plugins\SamplePlugin\SampleToolPlugin.cs'
    if (Test-Path -LiteralPath $samplePlugin) {
        Update-TextFileRegex $samplePlugin @(
            @{ Pattern = 'Version = "[0-9]+\.[0-9]+\.[0-9]+",'; Replacement = "Version = `"$ver3`"," }
        )
    }

    # 8. PackagingDesign external plugin + AssemblyInfo
    $packPlugin = Join-Path $SrcDir 'Plugins\PackagingDesign\PackagingDesignPlugin.cs'
    if (Test-Path -LiteralPath $packPlugin) {
        Update-TextFileRegex $packPlugin @(
            @{ Pattern = 'Version = "[0-9]+\.[0-9]+\.[0-9]+",'; Replacement = "Version = `"$ver3`"," }
        )
    }
    $packAsm = Join-Path $SrcDir 'Plugins\PackagingDesign\AssemblyInfo.cs'
    if (Test-Path -LiteralPath $packAsm) {
        Update-TextFileRegex $packAsm @(
            @{ Pattern = 'AssemblyDescription\("提效工具箱 [0-9]+\.[0-9]+([^"]*)"\)'; Replacement = "AssemblyDescription(`"提效工具箱 $edition`$1`")" },
            @{ Pattern = 'AssemblyProduct\("提效工具箱 [^"]+"\)'; Replacement = "AssemblyProduct(`"提效工具箱 $edition`")" },
            @{ Pattern = 'AssemblyVersion\("[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+"\)'; Replacement = "AssemblyVersion(`"$ver4`")" },
            @{ Pattern = 'AssemblyFileVersion\("[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+"\)'; Replacement = "AssemblyFileVersion(`"$ver4`")" }
        )
    }
}

function Sync-DocCopies {
    $rootManual = Join-Path $RepoRoot '使用说明.txt'
    $rootChangelog = Join-Path $RepoRoot '更新日志.md'
    if (Test-Path -LiteralPath $rootManual) {
        Copy-Item -LiteralPath $rootManual -Destination (Join-Path $RunDir '使用说明.txt') -Force
        Copy-Item -LiteralPath $rootManual -Destination (Join-Path $SrcDir '说明.txt') -Force
    }
    if (Test-Path -LiteralPath $rootChangelog) {
        Copy-Item -LiteralPath $rootChangelog -Destination (Join-Path $SrcDir '更新日志.md') -Force
    }
}

function Invoke-BuildAll {
    param([switch]$NoPlugins)
    $ver = Read-CurrentVersion
    Sync-VersionMetadata $ver

    $compileArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $SrcDir '编译.ps1'))
    if ($NoPlugins) { $compileArgs += '-SkipPlugins' }
    & powershell.exe @compileArgs
    if ($LASTEXITCODE -ne 0) { throw "主程序/插件编译失败 ($LASTEXITCODE)" }

    Write-Host '--- 编译产物版本核验 ---' -ForegroundColor Cyan
    $bins = @(
        (Join-Path $RunDir '提效工具箱.exe'),
        (Join-Path $RunDir 'Plugins\PackagingDesignPlugin.dll')
    )
    foreach ($b in $bins) {
        if (Test-Path -LiteralPath $b) {
            $vi = (Get-Item -LiteralPath $b).VersionInfo
            $kb = [Math]::Round((Get-Item -LiteralPath $b).Length / 1KB, 1)
            Write-Host ("  {0,-28}  Ver={1,-10}  Product={2,-14}  Size={3} KB" -f (Split-Path -Leaf $b), $vi.FileVersion, $vi.ProductName, $kb) -ForegroundColor Green
        }
    }
}

function Invoke-CleanTemp {
    Write-Host '[清理] 正在清除 验收1.0 中被 .gitignore 忽略的临时测试产物...' -ForegroundColor Cyan
    $out = Invoke-Git @('clean', '-fdX', '--', '验收1.0')
    $count = @($out | Where-Object { $_ -match '^Removing ' }).Count
    Write-Host "[清理完成] 共移除 $count 项临时目录/文件（所有 Git 追踪的截图与报告均完好保留）。" -ForegroundColor Green
}

function Invoke-RegressionTests {
    param([switch]$QuickMode, [switch]$NoUiAudit)
    $testsDir = Join-Path $SrcDir 'tests'
    if ($QuickMode) {
        $steps = @(
            @{ Name = '插件规范静态扫描'; Script = '检查插件规范.ps1'; Args = @('-SelfTest') },
            @{ Name = '包装刀线 148 盒型回归'; Script = '检查刀线.ps1'; Args = @() },
            @{ Name = '插件热插拔与 AI 回归'; Script = '检查插件AI.ps1'; Args = @() },
            @{ Name = '包装设计插件与字体回归'; Script = '检查包装设计.ps1'; Args = @() },
            @{ Name = '正式版全场景验收'; Script = '运行10验收.ps1'; Args = @() }
        )
        foreach ($st in $steps) {
            Write-Host ""
            Write-Host ("=== [TEST] {0} ===" -f $st.Name) -ForegroundColor Cyan
            $pArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $testsDir $st.Script)) + $st.Args
            & powershell.exe @pArgs
            if ($LASTEXITCODE -ne 0) { throw "测试失败 ($LASTEXITCODE): $($st.Name)" }
        }
        Write-Host "`n[PASS] 核心回归套件全部通过！" -ForegroundColor Green
    }
    else {
        $pArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $testsDir '运行全部回归.ps1'))
        if ($NoUiAudit) { $pArgs += '-SkipUiAudit' }
        & powershell.exe @pArgs
        if ($LASTEXITCODE -ne 0) { throw "全量回归测试失败 ($LASTEXITCODE)" }
    }
}

function Show-Status {
    $ver = Read-CurrentVersion
    $branch = (Invoke-Git @('status', '--short', '--branch'))
    $tags = @(Invoke-Git @('tag', '-l', '--sort=-creatordate') | Select-Object -First 5)
    $commits = @(Invoke-Git @('log', '-n', '5', '--oneline', '--decorate'))
    $ignored = @(Invoke-Git @('clean', '-ndX', '--', '验收1.0') -IgnoreError)

    Write-Host "================ 提效工具箱 版本管理状态 ================" -ForegroundColor Cyan
    Write-Host ("当前 VERSION : {0}" -f $ver) -ForegroundColor Green
    Write-Host ("仓库路径     : {0}" -f $RepoRoot)
    Write-Host ("最近标签     : {0}" -f $(if ($tags.Count -gt 0) { $tags -join ', ' } else { '(无)' }))
    Write-Host ""
    Write-Host "--- Git 工作区状态 ---" -ForegroundColor Cyan
    $branch | ForEach-Object { Write-Host "  $_" }
    Write-Host ""
    Write-Host "--- 最近提交 ---" -ForegroundColor Cyan
    $commits | ForEach-Object { Write-Host "  $_" }
    Write-Host ""
    Write-Host "--- 当前运行包版本 ---" -ForegroundColor Cyan
    foreach ($b in @((Join-Path $RunDir '提效工具箱.exe'), (Join-Path $RunDir 'Plugins\PackagingDesignPlugin.dll'))) {
        if (Test-Path -LiteralPath $b) {
            $item = Get-Item -LiteralPath $b
            Write-Host ("  {0,-28}  Ver={1,-10}  Updated={2}" -f $item.Name, $item.VersionInfo.FileVersion, $item.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))
        }
    }
    Write-Host ""
    Write-Host ("待清理临时测试项 (验收1.0): {0} 项（可运行 .\版本管理.ps1 clean 清理）" -f $ignored.Count) -ForegroundColor Yellow
}

function Show-Help {
    Write-Host @"
用法: powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 <命令> [参数]

命令列表:
  status                              查看当前版本、Git 同步状态、标签、产物版本与临时垃圾数
  sync                                安全拉取 GitHub 最新提交与标签 (fetch + pull --ff-only)
  sync-version -Version X.Y.Z         更新 VERSION 并同步所有源码与插件版本号
  build [-SkipPlugins]                同步版本号并联动编译主程序与独立插件
  test [-Quick] [-SkipUiAudit]        运行自动化回归测试
  clean                               安全清理 验收1.0 下被忽略的临时测试产物
  release -Version X.Y.Z [-Note "..."] [-Push] [-SkipTests]
                                      标准一键发版：校验更新日志 -> 同步版本 -> 编译 -> 回归 -> 清理 -> 提交打标(-> 推送)
"@
}

switch ($Action) {
    'help' {
        Show-Help
    }
    'status' {
        Show-Status
    }
    'sync' {
        $dirty = @(Invoke-Git @('status', '--porcelain'))
        if ($dirty.Count -gt 0) {
            throw "工作区存在未提交改动，已中止 sync 以防覆盖。请先提交或 git stash 后再执行。"
        }
        Write-Host '[同步] 正在从 GitHub 拉取最新提交与标签...' -ForegroundColor Cyan
        Invoke-Git @('fetch', '--all', '--tags', '--prune') | ForEach-Object { Write-Host "  $_" }
        Invoke-Git @('pull', '--ff-only') | ForEach-Object { Write-Host "  $_" }
        Write-Host '[同步完成] 当前最新状态：' -ForegroundColor Green
        Invoke-Git @('log', '-n', '3', '--oneline', '--decorate') | ForEach-Object { Write-Host "  $_" }
    }
    'sync-version' {
        $target = if ([string]::IsNullOrWhiteSpace($Version)) { Read-CurrentVersion } else { $Version.Trim() }
        Sync-VersionMetadata $target
        Sync-DocCopies
        Write-Host "[完成] 全部版本元数据已同步至 $target" -ForegroundColor Green
    }
    'build' {
        if (-not [string]::IsNullOrWhiteSpace($Version)) {
            Sync-VersionMetadata $Version.Trim()
        }
        Invoke-BuildAll -NoPlugins:$SkipPlugins
    }
    'test' {
        Invoke-RegressionTests -QuickMode:$Quick -NoUiAudit:$SkipUiAudit
    }
    'clean' {
        Invoke-CleanTemp
    }
    'release' {
        if ([string]::IsNullOrWhiteSpace($Version)) {
            throw 'release 命令必须指定 -Version X.Y.Z，例如: .\版本管理.ps1 release -Version 1.2.0 -Note "功能升级" -Push'
        }
        $ver = $Version.Trim()
        Assert-SemVer $ver
        $tagName = "v$ver"
        $existingTag = @(Invoke-Git @('tag', '-l', $tagName))
        if ($existingTag.Count -gt 0) {
            throw "标签 $tagName 已存在，请递增版本号后重试。"
        }
        $changelogPath = Join-Path $RepoRoot '更新日志.md'
        if (-not (Test-Path -LiteralPath $changelogPath)) {
            throw "缺少 $changelogPath"
        }
        $clText = [System.IO.File]::ReadAllText($changelogPath, [System.Text.Encoding]::UTF8)
        if ($clText -notmatch [System.Text.RegularExpressions.Regex]::Escape($ver)) {
            throw "更新日志.md 尚未包含版本 $ver 的变更说明，请先补充后再发版。"
        }

        Sync-VersionMetadata $ver
        Sync-DocCopies
        Invoke-BuildAll -NoPlugins:$SkipPlugins

        if (-not $SkipTests) {
            Invoke-RegressionTests -QuickMode:$true
        }
        Invoke-CleanTemp

        $title = if ([string]::IsNullOrWhiteSpace($Note)) { "release: $tagName 正式版发布" } else { "release: $tagName $Note" }
        Invoke-Git @('add', '-A') | Out-Null
        $staged = @(Invoke-Git @('diff', '--cached', '--name-only'))
        if ($staged.Count -gt 0) {
            Invoke-Git @('commit', '-m', $title) | ForEach-Object { Write-Host "  $_" }
        }
        Invoke-Git @('tag', '-a', $tagName, '-m', $title) | Out-Null
        Write-Host "[发版成功] 已创建本地提交与标签 $tagName" -ForegroundColor Green

        if ($Push) {
            Write-Host "[推送] 正在推送 main 与标签 $tagName 到 origin..." -ForegroundColor Cyan
            Invoke-Git @('push', 'origin', 'main', $tagName) | ForEach-Object { Write-Host "  $_" }
            Write-Host "[推送完成] $tagName 已同步至 GitHub！" -ForegroundColor Green
        }
        else {
            Write-Host "提示：尚未推送至远端，确认无误后可运行 git push origin main $tagName" -ForegroundColor Yellow
        }
    }
}
