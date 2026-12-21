param(
    [string[]]$TargetPath = @(),
    [switch]$SelfTest,
    [switch]$WarningsAsErrors,
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
$scriptDir = $PSScriptRoot
$sourceRoot = Split-Path -Parent $scriptDir

# ==============================================================================
# 提效工具箱 1.0 正式版 · 插件规范自动静态扫描检查脚本
# 检测规则：
#   1. NO_LOCAL_THEME_OVERRIDE    禁止局部重写主题画刷 / 强行加载私有主题字典
#   2. NO_PRIVATE_CONTROL_TEMPLATE 禁止重写通用控件私有模板
#   3. CORNER_RADIUS_70           禁止硬编码非 7.0 规范圆角（仅允许 0 / 7.0 令牌圆角或 DynamicResource）
#   4. NO_HARDCODED_COLOR         禁止硬编码色值（必须使用 DynamicResource 语义令牌）
#   5. NO_DUPLICATE_SHORTCUT      禁止抢占宿主保留快捷键或与其他插件快捷键冲突
#   6. NO_UNDECLARED_WINDOW       禁止未经声明的独立 Window / MessageBox 弹窗入口
#   7. TASK_STATE_ISOLATION       禁止在插件中以静态可变 UI 控件共享状态破坏多开隔离
# ==============================================================================

$ReservedShortcuts = @(
    'F1',
    'CTRL+K',
    'CTRL+B',
    'CTRL+1',
    'CTRL+2',
    'CTRL+3',
    'CTRL+4',
    'CTRL+T',
    'CTRL+W',
    'CTRL+\',
    'CTRL+,',
    'CTRL+Z',
    'CTRL+Y',
    'ESC',
    'ESCAPE'
)

$ThemeTokenNames = @(
    'AppBg', 'TitleBarBg', 'SidebarBg', 'PanelBg', 'SurfaceBg', 'SurfaceElevatedBg',
    'WindowRimBrush', 'DrawerSurfaceBg', 'AiDockBg', 'DockSeparatorBrush',
    'CanvasBg', 'CanvasPaperBg', 'CanvasToolBg', 'CanvasToolHoverBg', 'CanvasTextBrush', 'CanvasTextMutedBrush',
    'InputBg', 'InputFocusBg', 'ComposerBg', 'UserMessageBg',
    'SecondaryBtnBg', 'SecondaryBtnHoverBg', 'SecondaryBtnPressedBg',
    'HoverBg', 'SelectedBg', 'ActiveBg', 'NavSelectedBg', 'MenuBg', 'TooltipBg', 'ToastBg',
    'SegmentTrackBg', 'SegmentActiveBg', 'TabActiveBg', 'TabInactiveBg', 'TabHoverBg',
    'BorderBrushSubtle', 'BorderBrushStrong', 'DividerBrush', 'MenuBorderBrush',
    'SegmentActiveBorder', 'FocusRingBrush', 'SplitActiveBorderBrush', 'SplitInactiveBorderBrush',
    'PrimaryBtnBg', 'PrimaryBtnHoverBg', 'PrimaryBtnPressedBg', 'PrimaryBtnFg',
    'SendBtnBg', 'SendBtnHoverBg', 'SendBtnFg', 'SendBtnDisabledFg',
    'AccentBrush', 'AccentHoverBrush', 'AccentPressedBrush', 'AccentSoftBrush',
    'AccentSoftHoverBrush', 'AccentBorderBrush', 'TextOnAccentBrush', 'TextOnDangerBrush',
    'TextPrimaryBrush', 'TextSecondaryBrush', 'PlaceholderBrush', 'TextMutedBrush', 'TextDisabledBrush',
    'IconPrimaryBrush', 'IconDefaultBrush', 'IconMutedBrush',
    'SuccessBrush', 'SuccessSoftBrush', 'SuccessBorderBrush',
    'WarningBrush', 'WarningSoftBrush', 'WarningBorderBrush',
    'DangerBrush', 'DangerSoftBrush', 'DangerBorderBrush',
    'InfoBrush', 'InfoSoftBrush', 'InfoBorderBrush',
    'AiPrefillBg', 'AiPrefillBorder', 'AiPrefillText',
    'ToggleTrackOffBg', 'ToggleTrackOnBg', 'ToggleThumbBrush',
    'ScrollbarThumbBrush', 'ScrollbarThumbHoverBrush', 'OverlayBackdropBrush'
)

$StandardControlTypes = @(
    'Button', 'ToggleButton', 'RepeatButton', 'TextBox', 'PasswordBox',
    'ComboBox', 'ComboBoxItem', 'CheckBox', 'RadioButton',
    'ScrollBar', 'ListBox', 'ListBoxItem', 'ToolTip', 'ContextMenu', 'MenuItem'
)

function Normalize-Shortcut {
    param([string]$Raw)
    if ([string]::IsNullOrWhiteSpace($Raw)) { return '' }
    $s = $Raw.Trim().ToUpperInvariant()
    $s = $s -replace '\s+', ''
    $s = $s -replace 'CONTROL\+', 'CTRL+'
    $s = $s -replace 'OEM5', '\'
    $s = $s -replace 'OEMCOMMA', ','
    return $s
}

function Add-Finding {
    param(
        [System.Collections.ArrayList]$List,
        [string]$Severity,
        [string]$RuleId,
        [string]$File,
        [int]$Line,
        [string]$Message,
        [string]$Snippet
    )
    $obj = New-Object PSObject -Property @{
        Severity = $Severity
        RuleId   = $RuleId
        File     = $File
        Line     = $Line
        Message  = $Message
        Snippet  = ($Snippet.Trim())
    }
    [void]$List.Add($obj)
}

function Has-SuppressComment {
    param([string]$LineText, [string]$Token)
    if ([string]::IsNullOrEmpty($LineText)) { return $false }
    return ($LineText -match "plugin-lint:\s*allow-$Token") -or ($LineText -match 'plugin-lint:\s*ignore-line')
}

function Is-CornerRadiusAllowed {
    param([string]$RawValue)
    $v = $RawValue.Trim()
    if ($v -match '^\{(?:StaticResource|DynamicResource)\s+') { return $true }
    $parts = $v -split '[,\s]+' | Where-Object { $_ -ne '' }
    if ($parts.Count -eq 0) { return $true }
    foreach ($p in $parts) {
        $num = 0.0
        if (-not [double]::TryParse($p, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$num)) {
            return $false
        }
        # Allow 0 (flush/artwork) or 7.0 soft pill radii (10, 14, 15, 16, 18, 19); prefer DynamicResource tokens
        $allowedRadii = @(0.0, 10.0, 14.0, 15.0, 16.0, 18.0, 19.0)
        $isAllowed = $false
        foreach ($ar in $allowedRadii) {
            if ([Math]::Abs($num - $ar) -le 0.001) { $isAllowed = $true; break }
        }
        if (-not $isAllowed) {
            return $false
        }
    }
    return $true
}

function Scan-SingleFile {
    param(
        [string]$FilePath,
        [System.Collections.ArrayList]$Findings,
        [hashtable]$ShortcutRegistry
    )

    $ext = [System.IO.Path]::GetExtension($FilePath).ToLowerInvariant()
    $lines = [System.IO.File]::ReadAllLines($FilePath, [System.Text.Encoding]::UTF8)
    $inBlockComment = $false
    $themeTokenPattern = ($ThemeTokenNames -join '|')
    $stdCtrlPattern = ($StandardControlTypes -join '|')

    for ($idx = 0; $idx -lt $lines.Length; $idx++) {
        $lineNo = $idx + 1
        $rawLine = $lines[$idx]
        $line = $rawLine

        if ($ext -eq '.cs') {
            # Strip simple block comments and single-line comments while preserving suppress tags
            if ($inBlockComment) {
                $endIdx = $line.IndexOf('*/')
                if ($endIdx -ge 0) {
                    $line = $line.Substring($endIdx + 2)
                    $inBlockComment = $false
                } else {
                    continue
                }
            }
            while ($line -match '/\*') {
                $startIdx = $line.IndexOf('/*')
                $endIdx = $line.IndexOf('*/', $startIdx + 2)
                if ($endIdx -ge 0) {
                    $line = $line.Substring(0, $startIdx) + $line.Substring($endIdx + 2)
                } else {
                    $line = $line.Substring(0, $startIdx)
                    $inBlockComment = $true
                    break
                }
            }
            $codeLine = ($line -replace '//.*$', '')
        } else {
            # XAML comment stripping
            if ($inBlockComment) {
                $endIdx = $line.IndexOf('-->')
                if ($endIdx -ge 0) {
                    $line = $line.Substring($endIdx + 3)
                    $inBlockComment = $false
                } else {
                    continue
                }
            }
            while ($line -match '<!--') {
                $startIdx = $line.IndexOf('<!--')
                $endIdx = $line.IndexOf('-->', $startIdx + 4)
                if ($endIdx -ge 0) {
                    $line = $line.Substring(0, $startIdx) + $line.Substring($endIdx + 3)
                } else {
                    $line = $line.Substring(0, $startIdx)
                    $inBlockComment = $true
                    break
                }
            }
            $codeLine = $line
        }

        if ([string]::IsNullOrWhiteSpace($codeLine)) { continue }

        # -------------------- Rule 1: NO_LOCAL_THEME_OVERRIDE --------------------
        if (-not (Has-SuppressComment $rawLine 'theme')) {
            if ($ext -eq '.xaml') {
                if ($codeLine -match "x:Key\s*=\s*""($themeTokenPattern)""") {
                    Add-Finding $Findings 'ERROR' 'NO_LOCAL_THEME_OVERRIDE' $FilePath $lineNo `
                        "禁止在插件 XAML 中局部重写宿主主题令牌 '$($Matches[1])'，请直接引用 {DynamicResource $($Matches[1])}。" $rawLine
                }
                if ($codeLine -match 'ResourceDictionary\.MergedDictionaries' -and $codeLine -match 'theme\.xaml') {
                    Add-Finding $Findings 'ERROR' 'NO_LOCAL_THEME_OVERRIDE' $FilePath $lineNo `
                        '禁止在插件内重复合并 theme.xaml，宿主已全局注入深浅主题字典。' $rawLine
                }
            } elseif ($ext -eq '.cs') {
                if ($codeLine -match '\bUiTheme\.ApplyTheme\s*\(') {
                    Add-Finding $Findings 'ERROR' 'NO_LOCAL_THEME_OVERRIDE' $FilePath $lineNo `
                        '禁止在插件内调用 UiTheme.ApplyTheme 强行切换或覆盖全局主题。' $rawLine
                }
                if ($codeLine -match 'Application\.Current\.Resources\s*\[\s*"[^"]+"\s*\]\s*=') {
                    Add-Finding $Findings 'ERROR' 'NO_LOCAL_THEME_OVERRIDE' $FilePath $lineNo `
                        '禁止在插件内直接修改 Application.Current.Resources 主题键值。' $rawLine
                }
                if ($codeLine -match 'Resources\s*\[\s*"(' + $themeTokenPattern + ')"\s*\]\s*=') {
                    Add-Finding $Findings 'ERROR' 'NO_LOCAL_THEME_OVERRIDE' $FilePath $lineNo `
                        "禁止在插件内局部重写主题资源键 '$($Matches[1])'。" $rawLine
                }
            }
        }

        # -------------------- Rule 2: NO_PRIVATE_CONTROL_TEMPLATE --------------------
        if (-not (Has-SuppressComment $rawLine 'template')) {
            if ($ext -eq '.xaml') {
                if ($codeLine -match "<ControlTemplate\b[^>]*TargetType\s*=\s*""(?:\{x:Type\s+)?($stdCtrlPattern)\}?""") {
                    Add-Finding $Findings 'ERROR' 'NO_PRIVATE_CONTROL_TEMPLATE' $FilePath $lineNo `
                        "禁止在插件中定义通用控件 '$($Matches[1])' 的私有 ControlTemplate，请复用宿主统一控件样式。" $rawLine
                } elseif ($codeLine -match '<ControlTemplate\b') {
                    Add-Finding $Findings 'ERROR' 'NO_PRIVATE_CONTROL_TEMPLATE' $FilePath $lineNo `
                        '禁止在插件中定义私有 ControlTemplate，请直接使用宿主控件库样式。' $rawLine
                }
                if ($codeLine -match '<Style\b[^>]*TargetType\s*=\s*"(?:\{x:Type\s+)?(' + $stdCtrlPattern + ')\}?"' -and $codeLine -notmatch 'BasedOn\s*=') {
                    Add-Finding $Findings 'WARN' 'NO_PRIVATE_CONTROL_TEMPLATE' $FilePath $lineNo `
                        "覆盖标准控件 '$($Matches[1])' 样式时请使用 BasedOn 继承宿主样式，避免破坏统一外观。" $rawLine
                }
            } elseif ($ext -eq '.cs') {
                if ($codeLine -match 'new\s+ControlTemplate\s*\(') {
                    Add-Finding $Findings 'ERROR' 'NO_PRIVATE_CONTROL_TEMPLATE' $FilePath $lineNo `
                        '禁止在插件代码中构造私有 ControlTemplate，请复用宿主控件样式。' $rawLine
                }
                if ($codeLine -match '\.Template\s*=\s*') {
                    Add-Finding $Findings 'ERROR' 'NO_PRIVATE_CONTROL_TEMPLATE' $FilePath $lineNo `
                        '禁止在插件中覆写控件 Template 属性。' $rawLine
                }
            }
        }

        # -------------------- Rule 3: CORNER_RADIUS_70 --------------------
        if (-not (Has-SuppressComment $rawLine 'radius')) {
            if ($ext -eq '.xaml') {
                $radiusMatches = [regex]::Matches($codeLine, 'CornerRadius\s*=\s*"([^"]+)"')
                foreach ($m in $radiusMatches) {
                    $val = $m.Groups[1].Value
                    if (-not (Is-CornerRadiusAllowed $val)) {
                        Add-Finding $Findings 'ERROR' 'CORNER_RADIUS_70' $FilePath $lineNo `
                            "检测到非 7.0 规范圆角 CornerRadius=""$val""；请使用宿主圆角资源（RadiusInput/RadiusMenu/RadiusControl/RadiusInner）或 0。" $rawLine
                    }
                }
            } elseif ($ext -eq '.cs') {
                $csRadiusMatches = [regex]::Matches($codeLine, 'new\s+CornerRadius\s*\(([^)]+)\)')
                foreach ($m in $csRadiusMatches) {
                    $val = $m.Groups[1].Value
                    if (-not (Is-CornerRadiusAllowed $val)) {
                        Add-Finding $Findings 'ERROR' 'CORNER_RADIUS_70' $FilePath $lineNo `
                            "检测到非 7.0 规范圆角 new CornerRadius($val)；请使用 SetResourceReference(Border.CornerRadiusProperty, ""RadiusMenu"") 等 7.0 令牌。" $rawLine
                    }
                }
            }
        }

        # -------------------- Rule 4: NO_HARDCODED_COLOR --------------------
        if (-not (Has-SuppressComment $rawLine 'canvas-color') -and -not (Has-SuppressComment $rawLine 'color')) {
            if ($ext -eq '.xaml') {
                $hexMatches = [regex]::Matches($codeLine, '(Background|Foreground|BorderBrush|Fill|Stroke|Color)\s*=\s*"(#[0-9A-Fa-f]{3,8})"')
                foreach ($m in $hexMatches) {
                    Add-Finding $Findings 'ERROR' 'NO_HARDCODED_COLOR' $FilePath $lineNo `
                        "禁止硬编码色值 $($m.Groups[1].Value)=""$($m.Groups[2].Value)""，请改用 {DynamicResource ...} 语义画刷。" $rawLine
                }
                $namedColorMatches = [regex]::Matches($codeLine, '(Background|Foreground|BorderBrush|Fill|Stroke)\s*=\s*"(White|Black|Red|Blue|Green|Gray|DarkGray|LightGray|Silver|Yellow|Orange|Purple|Pink)"')
                foreach ($m in $namedColorMatches) {
                    Add-Finding $Findings 'ERROR' 'NO_HARDCODED_COLOR' $FilePath $lineNo `
                        "禁止硬编码命名颜色 $($m.Groups[1].Value)=""$($m.Groups[2].Value)""，请使用主题语义资源以兼容深浅双主题。" $rawLine
                }
            } elseif ($ext -eq '.cs') {
                if ($codeLine -match 'ColorConverter\.ConvertFromString\s*\(\s*"#' -or $codeLine -match 'BrushConverter\s*\(\s*\)\.ConvertFromString\s*\(\s*"#') {
                    Add-Finding $Findings 'ERROR' 'NO_HARDCODED_COLOR' $FilePath $lineNo `
                        '禁止在插件代码中硬编码十六进制色值，请使用 SetResourceReference 或 UiTheme.Brush(...) 语义令牌。' $rawLine
                }
                if ($codeLine -match 'Color\.From(?:A)?Rgb\s*\(') {
                    Add-Finding $Findings 'ERROR' 'NO_HARDCODED_COLOR' $FilePath $lineNo `
                        '禁止在插件 UI 中使用 Color.FromRgb/FromArgb 硬编码颜色（业务自定义绘图请标注 // plugin-lint: allow-canvas-color）。' $rawLine
                }
                if ($codeLine -match '\bBrushes\.(White|Black|Red|Blue|Green|Gray|DarkGray|LightGray|Silver|Yellow|Orange|Purple|Pink|WhiteSmoke|Gainsboro)\b') {
                    Add-Finding $Findings 'ERROR' 'NO_HARDCODED_COLOR' $FilePath $lineNo `
                        "禁止在插件 UI 中硬编码 Brushes.$($Matches[1])，请使用主题动态资源（Transparent 除外）。" $rawLine
                }
                if ($codeLine -match 'UiTheme\.Brush\s*\(\s*"#') {
                    Add-Finding $Findings 'ERROR' 'NO_HARDCODED_COLOR' $FilePath $lineNo `
                        '禁止向 UiTheme.Brush 传入硬编码十六进制色值，请传入语义资源键。' $rawLine
                }
            }
        }

        # -------------------- Rule 5: NO_DUPLICATE_SHORTCUT --------------------
        if (-not (Has-SuppressComment $rawLine 'shortcut')) {
            $foundShortcuts = New-Object System.Collections.ArrayList
            if ($ext -eq '.cs') {
                $scMatches = [regex]::Matches($codeLine, '\bShortcut\s*=\s*"([^"]+)"')
                foreach ($m in $scMatches) { [void]$foundShortcuts.Add($m.Groups[1].Value) }

                $kgMatches = [regex]::Matches($codeLine, 'new\s+KeyGesture\s*\(\s*Key\.([A-Za-z0-9_]+)\s*,\s*ModifierKeys\.([A-Za-z0-9_|\s]+)\)')
                foreach ($m in $kgMatches) {
                    $mods = ($m.Groups[2].Value -replace 'ModifierKeys\.', '' -replace '\|', '+' -replace '\s+', '')
                    [void]$foundShortcuts.Add("$mods+$($m.Groups[1].Value)")
                }
            } elseif ($ext -eq '.xaml') {
                $igMatches = [regex]::Matches($codeLine, 'InputGestureText\s*=\s*"([^"]+)"')
                foreach ($m in $igMatches) { [void]$foundShortcuts.Add($m.Groups[1].Value) }
                $kbMatches = [regex]::Matches($codeLine, '<KeyBinding\b[^>]*Gesture\s*=\s*"([^"]+)"')
                foreach ($m in $kbMatches) { [void]$foundShortcuts.Add($m.Groups[1].Value) }
            }

            foreach ($rawSc in $foundShortcuts) {
                $norm = Normalize-Shortcut $rawSc
                if ([string]::IsNullOrEmpty($norm)) { continue }

                if ($ReservedShortcuts -contains $norm) {
                    Add-Finding $Findings 'ERROR' 'NO_DUPLICATE_SHORTCUT' $FilePath $lineNo `
                        "快捷键 '$rawSc' 与宿主保留快捷键 ($norm) 冲突，请更换为未被占用的组合键。" $rawLine
                } elseif ($ShortcutRegistry.ContainsKey($norm)) {
                    $prev = $ShortcutRegistry[$norm]
                    Add-Finding $Findings 'ERROR' 'NO_DUPLICATE_SHORTCUT' $FilePath $lineNo `
                        "快捷键 '$rawSc' ($norm) 重复声明，已先在 $prev 中注册。" $rawLine
                } else {
                    $ShortcutRegistry[$norm] = "${FilePath}:${lineNo}"
                }
            }
        }

        # -------------------- Rule 6: NO_UNDECLARED_WINDOW --------------------
        if (-not (Has-SuppressComment $rawLine 'window')) {
            if ($ext -eq '.xaml') {
                if ($codeLine -match '^\s*<Window\b') {
                    Add-Finding $Findings 'ERROR' 'NO_UNDECLARED_WINDOW' $FilePath $lineNo `
                        '插件视图禁止使用 <Window> 作为根元素，请使用 <UserControl> 嵌入宿主标签工作区。' $rawLine
                }
            } elseif ($ext -eq '.cs') {
                if ($codeLine -match '\bnew\s+(?:System\.Windows\.)?Window\s*\(' -or $codeLine -match ':\s*(?:System\.Windows\.)?Window\b') {
                    Add-Finding $Findings 'ERROR' 'NO_UNDECLARED_WINDOW' $FilePath $lineNo `
                        '禁止插件私自创建或继承独立 Window 入口，请通过宿主任务标签或 UiFeedback 统一弹窗交互。' $rawLine
                }
                if ($codeLine -match '\bMessageBox\.Show\s*\(') {
                    Add-Finding $Findings 'ERROR' 'NO_UNDECLARED_WINDOW' $FilePath $lineNo `
                        '禁止插件调用系统原生 MessageBox.Show，请改用宿主统一提示/确认弹窗（IPluginHostV2.ShowToast / UiFeedback）。' $rawLine
                }
                if ($codeLine -match '\.OpenAnotherWindow\s*\(') {
                    Add-Finding $Findings 'ERROR' 'NO_UNDECLARED_WINDOW' $FilePath $lineNo `
                        '7.0 已移除新建独立窗口入口，禁止调用 OpenAnotherWindow，请改用 IPluginHostV2.CreateNewTask。' $rawLine
                }
            }
        }

        # -------------------- Rule 7: TASK_STATE_ISOLATION --------------------
        if ($ext -eq '.cs' -and -not (Has-SuppressComment $rawLine 'static-ui')) {
            if ($codeLine -match '\bstatic\s+(?:readonly\s+)?(?:System\.Windows\.(?:Controls\.)?)?(FrameworkElement|UIElement|UserControl|Grid|StackPanel|Border|TextBox|ListBox|ComboBox|Image|Canvas)\s+[A-Za-z_][A-Za-z0-9_]*\s*(?:=|;|\{)') {
                Add-Finding $Findings 'ERROR' 'TASK_STATE_ISOLATION' $FilePath $lineNo `
                    "禁止在插件中使用 static UI 控件字段 ($($Matches[1]))，多开标签时必须按 ToolTaskContext 隔离实例。" $rawLine
            }
        }
    }
}

function Invoke-PluginLint {
    param([string[]]$Paths)

    $files = New-Object System.Collections.ArrayList
    foreach ($p in $Paths) {
        if (-not (Test-Path -LiteralPath $p)) {
            throw "扫描路径不存在: $p"
        }
        $item = Get-Item -LiteralPath $p
        if ($item.PSIsContainer) {
            $found = Get-ChildItem -LiteralPath $item.FullName -Recurse -File | Where-Object {
                ($_.Extension -eq '.cs' -or $_.Extension -eq '.xaml') -and ($_.Name -ne 'BuiltInAdapters.cs')
            }
            foreach ($f in $found) { [void]$files.Add($f.FullName) }
        } else {
            [void]$files.Add($item.FullName)
        }
    }

    $findings = New-Object System.Collections.ArrayList
    $shortcutRegistry = @{}

    foreach ($file in $files) {
        Scan-SingleFile -FilePath $file -Findings $findings -ShortcutRegistry $shortcutRegistry
    }

    return New-Object PSObject -Property @{
        FileCount = $files.Count
        Findings  = $findings
    }
}

function Run-BuiltInSelfTest {
    $tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("toolbox_plugin_lint_selftest_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
    try {
        $badXaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <Window.Resources>
        <SolidColorBrush x:Key="AccentBrush" Color="#FF0000"/>
        <ControlTemplate TargetType="Button">
            <Border CornerRadius="7" Background="#FFFFFF"/>
        </ControlTemplate>
    </Window.Resources>
</Window>
'@
        $badCs = @'
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Toolbox.Core;

namespace BadSample
{
    public class BadPlugin
    {
        private static TextBox _sharedBox;
        public void BadMethod(IPluginHost host)
        {
            UiTheme.ApplyTheme(true);
            var b = new Border { CornerRadius = new CornerRadius(7), Background = Brushes.White };
            var desc1 = new PluginDescriptor { Shortcut = "Ctrl+K" };
            var desc2 = new PluginDescriptor { Shortcut = "Ctrl+Alt+9" };
            var desc3 = new PluginDescriptor { Shortcut = "Ctrl+Alt+9" };
            var w = new Window();
            MessageBox.Show("oops");
            host.OpenAnotherWindow("bad");
        }
    }
}
'@
        [System.IO.File]::WriteAllText((Join-Path $tempDir 'BadView.xaml'), $badXaml, [System.Text.Encoding]::UTF8)
        [System.IO.File]::WriteAllText((Join-Path $tempDir 'BadPlugin.cs'), $badCs, [System.Text.Encoding]::UTF8)

        $res = Invoke-PluginLint -Paths @($tempDir)
        $rulesHit = @($res.Findings | ForEach-Object { $_.RuleId } | Select-Object -Unique)
        $expectedRules = @(
            'NO_LOCAL_THEME_OVERRIDE',
            'NO_PRIVATE_CONTROL_TEMPLATE',
            'CORNER_RADIUS_70',
            'NO_HARDCODED_COLOR',
            'NO_DUPLICATE_SHORTCUT',
            'NO_UNDECLARED_WINDOW',
            'TASK_STATE_ISOLATION'
        )
        $missing = @($expectedRules | Where-Object { $rulesHit -notcontains $_ })
        if ($missing.Count -gt 0) {
            throw ("自检失败：以下规则未命中 -> " + ($missing -join ', '))
        }
        Write-Host ("[SelfTest] PASS: 7/7 违规规则全部检出（共检出 {0} 条示例违规）。" -f $res.Findings.Count) -ForegroundColor Green
    } finally {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# ==================== Main Entry ====================
if ($SelfTest) {
    Run-BuiltInSelfTest
}

$scanTargets = @()
if ($TargetPath -and $TargetPath.Count -gt 0) {
    $scanTargets = $TargetPath
} else {
    $sampleDir = Join-Path $sourceRoot 'Plugins\SamplePlugin'
    if (Test-Path -LiteralPath $sampleDir) {
        $scanTargets += $sampleDir
    }
    $pluginsDir = Join-Path $sourceRoot 'Plugins'
    if (Test-Path -LiteralPath $pluginsDir) {
        $extraDirs = Get-ChildItem -LiteralPath $pluginsDir -Directory | Where-Object { $_.Name -ne 'SamplePlugin' }
        foreach ($d in $extraDirs) {
            $scanTargets += $d.FullName
        }
    }
}

if ($scanTargets.Count -eq 0) {
    Write-Host '[PluginLint] 未发现待扫描插件源码目录。' -ForegroundColor Yellow
    exit 0
}

$result = Invoke-PluginLint -Paths $scanTargets
$errors = @($result.Findings | Where-Object { $_.Severity -eq 'ERROR' })
$warnings = @($result.Findings | Where-Object { $_.Severity -eq 'WARN' })

if (-not $Quiet) {
    Write-Host ("=== 提效工具箱 1.0 正式版插件规范静态检查 ===") -ForegroundColor Cyan
    Write-Host ("扫描路径: {0}" -f ($scanTargets -join '; '))
    Write-Host ("扫描文件: {0} 个" -f $result.FileCount)
}

foreach ($f in $result.Findings) {
    $rel = $f.File
    if ($rel.StartsWith($sourceRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        $rel = $rel.Substring($sourceRoot.Length).TrimStart('\')
    }
    $color = if ($f.Severity -eq 'ERROR') { 'Red' } else { 'Yellow' }
    Write-Host ("[{0}] {1}:{2} ({3}) {4}" -f $f.Severity, $rel, $f.Line, $f.RuleId, $f.Message) -ForegroundColor $color
    if (-not $Quiet -and -not [string]::IsNullOrWhiteSpace($f.Snippet)) {
        Write-Host ("        > {0}" -f $f.Snippet) -ForegroundColor DarkGray
    }
}

$failCount = $errors.Count + $(if ($WarningsAsErrors) { $warnings.Count } else { 0 })
if ($failCount -gt 0) {
    Write-Host ("[PluginLint] FAIL: 发现 {0} 项错误，{1} 项警告。" -f $errors.Count, $warnings.Count) -ForegroundColor Red
    exit 1
}

Write-Host ("[PluginLint] PASS: 已检查 {0} 个文件，0 项违规（{1} 项警告）。" -f $result.FileCount, $warnings.Count) -ForegroundColor Green
exit 0
