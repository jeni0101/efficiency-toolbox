using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;

public static class UiTheme
{
    private static readonly object Sync = new object();
    private static readonly List<WeakReference> Tracked = new List<WeakReference>();
    private static readonly Dictionary<string, Color> LightPalette = CreateLightPalette();
    private static readonly Dictionary<string, Color> DarkPalette = CreateDarkPalette();
    private static readonly Dictionary<string, Color> CurrentColors = new Dictionary<string, Color>(DarkPalette);
    private static ResourceDictionary FallbackDict;
    private static bool InteractiveMotionRegistered;
    private static bool TypographyDefaultsApplied;
    private static FontFamily CachedUiFontFamily;
    private static FontFamily CachedMonoFontFamily;

    public static Func<bool> IsReducedMotionProvider;
    public static bool IsDark { get; private set; }
    public static event Action<bool> ThemeChanged;

    static UiTheme()
    {
        IsDark = true;
    }

    private static bool CheckReducedMotion()
    {
        Func<bool> provider = IsReducedMotionProvider;
        if (provider != null)
        {
            try { return provider(); } catch { }
        }
        try { return !SystemParameters.ClientAreaAnimation; } catch { return false; }
    }

    private static void RegisterInteractiveMotionHandlers()
    {
        lock (Sync)
        {
            if (InteractiveMotionRegistered) return;
            InteractiveMotionRegistered = true;
        }

        // Synchronous t=0 rendering is handled by ControlTemplate Trigger Setters;
        // interactive Click/Spacebar toggles play smooth 120ms transitions (respecting reduced motion).
        EventManager.RegisterClassHandler(
            typeof(ToggleButton),
            ButtonBase.ClickEvent,
            new RoutedEventHandler(OnToggleButtonClicked));
    }

    private static void OnToggleButtonClicked(object sender, RoutedEventArgs e)
    {
        ToggleButton tb = sender as ToggleButton;
        if (tb == null || tb.Template == null || !tb.IsLoaded || CheckReducedMotion()) return;

        bool isOn = tb.IsChecked == true;
        var dur = new Duration(TimeSpan.FromMilliseconds(120));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();

        // 1. ToggleSwitch / ToggleSwitchRight / ToggleSwitchButton (smooth 120ms thumb glide + track fade)
        FrameworkElement thumb = tb.Template.FindName("thumb", tb) as FrameworkElement;
        FrameworkElement trackOn = tb.Template.FindName("trackOn", tb) as FrameworkElement;
        if (thumb != null && trackOn != null)
        {
            TranslateTransform shift = thumb.RenderTransform as TranslateTransform;
            if (shift == null || shift.IsFrozen)
            {
                shift = new TranslateTransform();
                thumb.RenderTransform = shift;
            }
            var slideAnim = new DoubleAnimation(isOn ? -16.0 : 16.0, 0.0, dur);
            slideAnim.EasingFunction = ease;
            slideAnim.FillBehavior = FillBehavior.Stop;
            shift.BeginAnimation(TranslateTransform.XProperty, slideAnim, HandoffBehavior.SnapshotAndReplace);

            var fadeAnim = new DoubleAnimation(isOn ? 0.0 : 1.0, isOn ? 1.0 : 0.0, dur);
            fadeAnim.EasingFunction = ease;
            fadeAnim.FillBehavior = FillBehavior.Stop;
            trackOn.BeginAnimation(UIElement.OpacityProperty, fadeAnim, HandoffBehavior.SnapshotAndReplace);
            return;
        }

        // 2. CheckBox / CheckBoxRight (120ms crisp checkmark pop-in)
        FrameworkElement checkMark = tb.Template.FindName("checkMark", tb) as FrameworkElement;
        if (checkMark != null && isOn)
        {
            ScaleTransform sc = checkMark.RenderTransform as ScaleTransform;
            if (sc == null || sc.IsFrozen)
            {
                sc = new ScaleTransform(1.0, 1.0);
                checkMark.RenderTransform = sc;
            }
            var sAnim = new DoubleAnimation(0.65, 1.0, dur);
            sAnim.EasingFunction = ease;
            sAnim.FillBehavior = FillBehavior.Stop;
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, sAnim, HandoffBehavior.SnapshotAndReplace);
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, sAnim, HandoffBehavior.SnapshotAndReplace);

            var oAnim = new DoubleAnimation(0.0, 1.0, dur);
            oAnim.EasingFunction = ease;
            oAnim.FillBehavior = FillBehavior.Stop;
            checkMark.BeginAnimation(UIElement.OpacityProperty, oAnim, HandoffBehavior.SnapshotAndReplace);
            return;
        }

        // 3. SegmentedItem / PillTabItem RadioButton (120ms active pill fade without blank blink)
        FrameworkElement activePill = tb.Template.FindName("activePill", tb) as FrameworkElement;
        if (activePill != null && isOn)
        {
            var pillAnim = new DoubleAnimation(0.55, 1.0, dur);
            pillAnim.EasingFunction = ease;
            pillAnim.FillBehavior = FillBehavior.Stop;
            activePill.BeginAnimation(UIElement.OpacityProperty, pillAnim, HandoffBehavior.SnapshotAndReplace);
        }
    }

    private static Color Hex(string hex)
    {
        return (Color)ColorConverter.ConvertFromString(hex);
    }

    /// <summary>
    /// Installs crisp Windows ClearType WPF typography defaults (Display + ClearType + zh-CN language metadata)
    /// so TitleBar, tool panels, and AI chat share identical pixel-sharp Chinese/English rendering.
    /// Safe to invoke multiple times; executes once per AppDomain.
    /// </summary>
    public static void EnsureGlobalTypographyDefaults()
    {
        lock (Sync)
        {
            if (TypographyDefaultsApplied) return;
            TypographyDefaultsApplied = true;
        }

        try
        {
            TextOptions.TextFormattingModeProperty.OverrideMetadata(
                typeof(Window),
                new FrameworkPropertyMetadata(TextFormattingMode.Display));
        }
        catch
        {
        }

        try
        {
            TextOptions.TextRenderingModeProperty.OverrideMetadata(
                typeof(Window),
                new FrameworkPropertyMetadata(TextRenderingMode.ClearType));
        }
        catch
        {
        }

        try
        {
            TextOptions.TextFormattingModeProperty.OverrideMetadata(
                typeof(TextBlock),
                new FrameworkPropertyMetadata(TextFormattingMode.Display));
        }
        catch
        {
        }

        try
        {
            TextOptions.TextRenderingModeProperty.OverrideMetadata(
                typeof(TextBlock),
                new FrameworkPropertyMetadata(TextRenderingMode.ClearType));
        }
        catch
        {
        }

        try
        {
            FrameworkElement.LanguageProperty.OverrideMetadata(
                typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("zh-CN")));
        }
        catch
        {
        }
    }

    public static void ApplyTypographyToElement(DependencyObject element)
    {
        if (element == null) return;
        try
        {
            TextOptions.SetTextFormattingMode(element, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(element, TextRenderingMode.ClearType);
            RenderOptions.SetClearTypeHint(element, ClearTypeHint.Enabled);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Resolves a crisp Windows-native ClearType-hinted UI FontFamily stack.
    /// Deliberately excludes broken/unhinted per-user PingFang SC on Windows so all weights and sizes
    /// render consistently across TitleBar, tool workspaces, AI chat, and external plugins.
    /// </summary>
    public static FontFamily ResolveUiFontFamily()
    {
        lock (Sync)
        {
            if (CachedUiFontFamily != null) return CachedUiFontFamily;
        }

        string selectedChain = "Segoe UI, Microsoft YaHei UI";
        try
        {
            HashSet<string> installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FontFamily ff in Fonts.SystemFontFamilies)
            {
                if (ff != null && !string.IsNullOrEmpty(ff.Source))
                {
                    installed.Add(ff.Source.Trim());
                }
            }

            List<string> chain = new List<string>();
            if (installed.Contains("Segoe UI Variable Text"))
                chain.Add("Segoe UI Variable Text");
            if (installed.Contains("Microsoft YaHei UI"))
                chain.Add("Microsoft YaHei UI");
            else if (installed.Contains("Microsoft YaHei"))
                chain.Add("Microsoft YaHei");
            if (installed.Contains("Segoe UI"))
                chain.Add("Segoe UI");

            if (chain.Count == 0)
            {
                chain.Add("Microsoft YaHei UI");
                chain.Add("Segoe UI");
            }

            selectedChain = string.Join(", ", chain.ToArray());
        }
        catch
        {
        }

        FontFamily resolved = new FontFamily(selectedChain);
        lock (Sync)
        {
            CachedUiFontFamily = resolved;
        }
        return resolved;
    }

    /// <summary>
    /// Resolves a crisp Windows-native monospace + CJK fallback stack (Cascadia Mono -> Consolas -> Microsoft YaHei UI).
    /// </summary>
    public static FontFamily ResolveMonoFontFamily()
    {
        lock (Sync)
        {
            if (CachedMonoFontFamily != null) return CachedMonoFontFamily;
        }

        string selectedChain = "Consolas, Microsoft YaHei UI, Segoe UI";
        try
        {
            HashSet<string> installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FontFamily ff in Fonts.SystemFontFamilies)
            {
                if (ff != null && !string.IsNullOrEmpty(ff.Source))
                {
                    installed.Add(ff.Source.Trim());
                }
            }

            List<string> chain = new List<string>();
            if (installed.Contains("Cascadia Mono"))
                chain.Add("Cascadia Mono");
            if (installed.Contains("Consolas"))
                chain.Add("Consolas");
            if (installed.Contains("Microsoft YaHei UI"))
                chain.Add("Microsoft YaHei UI");
            else if (installed.Contains("Microsoft YaHei"))
                chain.Add("Microsoft YaHei");
            if (installed.Contains("Segoe UI Variable Text"))
                chain.Add("Segoe UI Variable Text");
            else if (installed.Contains("Segoe UI"))
                chain.Add("Segoe UI");

            if (chain.Count > 0)
                selectedChain = string.Join(", ", chain.ToArray());
        }
        catch
        {
        }

        FontFamily resolved = new FontFamily(selectedChain);
        lock (Sync)
        {
            CachedMonoFontFamily = resolved;
        }
        return resolved;
    }

    private static Dictionary<string, Color> CreateLightPalette()
    {
        var d = new Dictionary<string, Color>();
        d["ShadowColor"] = Hex("#12141A");

        // Studio Daylight Light Surfaces (Crisp layered paper, zero flat cardboard feel)
        d["AppBg"] = Hex("#F5F6F8");
        d["TitleBarBg"] = Hex("#F5F6F8");
        d["SidebarBg"] = Hex("#F5F6F8");
        d["PanelBg"] = Hex("#F5F6F8");
        d["SurfaceBg"] = Hex("#F5F6F8");
        d["DrawerSurfaceBg"] = Hex("#FAFBFD");
        d["AiDockBg"] = Hex("#FFFFFF");
        d["PanelBorderBrush"] = Hex("#E3E6EC");
        d["DockSeparatorBrush"] = Hex("#E3E6EC");
        d["WindowRimBrush"] = Hex("#DDE0E7");
        d["SurfaceElevatedBg"] = Hex("#FFFFFF");
        d["MenuBg"] = Hex("#FFFFFF");
        d["TooltipBg"] = Hex("#FFFFFF");
        d["ToastBg"] = Hex("#FFFFFF");

        // Inputs, Capsule Composer, User Bubbles & Secondary Pills
        d["InputBg"] = Hex("#EBECEF");
        d["InputFocusBg"] = Hex("#F2F3F6");
        d["ComposerBg"] = Hex("#F2F3F6");
        d["ComposerHoverBg"] = Hex("#EAECEF");
        d["ComposerBorderBrush"] = Hex("#DFE2E9");
        d["UserMessageBg"] = Hex("#E8EAEE");
        d["SecondaryBtnBg"] = Hex("#EBECEF");
        d["SecondaryBtnHoverBg"] = Hex("#E0E2E7");
        d["SecondaryBtnPressedBg"] = Hex("#D5D8DF");

        // Interaction, Hover & Selection
        d["HoverBg"] = Hex("#EAEAEE");
        d["SelectedBg"] = Hex("#DCDFE5");
        d["ActiveBg"] = Hex("#DCDFE5");
        d["NavSelectedBg"] = Hex("#E2E4EA");
        d["SegmentTrackBg"] = Hex("#EAECEF");
        d["SegmentActiveBg"] = Hex("#FFFFFF");
        d["TabActiveBg"] = Hex("#FFFFFF");
        d["TabHoverBg"] = Hex("#E7E9EE");
        d["TabInactiveBg"] = Hex("#00000000");

        // Canvas & Artboard (Artwork RGB & white paper strictly untinted)
        d["CanvasBg"] = Hex("#F2F4F7");
        d["CanvasPaperBg"] = Hex("#FFFFFF");
        d["CanvasToolBg"] = Hex("#FFFFFF");
        d["CanvasToolHoverBg"] = Hex("#E9EBEF");
        d["CanvasTextBrush"] = Hex("#18191C");
        d["CanvasTextMutedBrush"] = Hex("#52555E");

        // Dividers, Hairlines & Keyboard Focus
        d["DividerBrush"] = Hex("#E3E6EC");
        d["BorderBrushSubtle"] = Hex("#E3E6EC");
        d["BorderBrushStrong"] = Hex("#CACDD6");
        d["MenuBorderBrush"] = Hex("#DFE2E8");
        d["SegmentActiveBorder"] = Hex("#DFE2E8");
        d["FocusRingBrush"] = Hex("#454852");
        d["SplitActiveBorderBrush"] = Hex("#A4A8B4");
        d["SplitInactiveBorderBrush"] = Hex("#00000000");

        // Primary CTA & Monochrome Accent (High-craft obsidian ink on daylight paper)
        d["PrimaryBtnBg"] = Hex("#1C1D20");
        d["PrimaryBtnHoverBg"] = Hex("#303238");
        d["PrimaryBtnPressedBg"] = Hex("#101113");
        d["PrimaryBtnFg"] = Hex("#FFFFFF");

        d["SendBtnBg"] = Hex("#18191C");
        d["SendBtnHoverBg"] = Hex("#2E3038");
        d["SendBtnPressedBg"] = Hex("#0E0F12");
        d["SendBtnFg"] = Hex("#FFFFFF");
        d["SendBtnDisabledBg"] = Hex("#D3D6DF");
        d["SendBtnDisabledFg"] = Hex("#262932");

        d["AccentBrush"] = Hex("#1C1D20");
        d["AccentHoverBrush"] = Hex("#303238");
        d["AccentPressedBrush"] = Hex("#101113");
        d["AccentSoftBrush"] = Hex("#E2E4EA");
        d["AccentSoftHoverBrush"] = Hex("#D6D9E0");
        d["AccentBorderBrush"] = Hex("#CACDD6");
        d["TextOnAccentBrush"] = Hex("#FFFFFF");

        // Typography & Monochrome Icons
        d["TextPrimaryBrush"] = Hex("#18191C");
        d["TextSecondaryBrush"] = Hex("#52555E");
        d["PlaceholderBrush"] = Hex("#5D616C");
        d["TextMutedBrush"] = Hex("#595D68");
        d["TextDisabledBrush"] = Hex("#A2A6B0");

        d["IconPrimaryBrush"] = Hex("#18191C");
        d["IconDefaultBrush"] = Hex("#52555E");
        d["IconMutedBrush"] = Hex("#828690");

        // Brand Tile
        d["BrandTileBg"] = Hex("#1C1D20");
        d["BrandTileFg"] = Hex("#FFFFFF");

        // Semantic States (Icon + Text; High Contrast Daylight)
        d["SuccessBrush"] = Hex("#15744B");
        d["SuccessSoftBrush"] = Hex("#E7F4EE");
        d["SuccessBorderBrush"] = Hex("#A8D5C0");

        d["WarningBrush"] = Hex("#8F5A00");
        d["WarningSoftBrush"] = Hex("#F8F1E2");
        d["WarningBorderBrush"] = Hex("#DFC592");

        d["DangerBrush"] = Hex("#B8322E");
        d["DangerHoverBrush"] = Hex("#9E2925");
        d["DangerPressedBrush"] = Hex("#85211E");
        d["DangerSoftBrush"] = Hex("#F9EBEA");
        d["DangerBorderBrush"] = Hex("#E3ACA9");
        d["TextOnDangerBrush"] = Hex("#FFFFFF");

        d["InfoBrush"] = Hex("#52555E");
        d["InfoSoftBrush"] = Hex("#ECEEF2");
        d["InfoBorderBrush"] = Hex("#D5D8DF");

        // AI Prefill
        d["AiPrefillBg"] = Hex("#EBECEF");
        d["AiPrefillBorder"] = Hex("#A4A8B4");
        d["AiPrefillText"] = Hex("#18191C");

        // AI Execution Timeline (Daylight Ultra-Subtle Spine & Monochrome Architectural Nodes)
        d["TimelineRailBrush"] = Hex("#1F000000");
        d["TimelineSeparatorBrush"] = Hex("#12000000");
        d["TimelineNodeBg"] = Hex("#FFFFFF");
        d["TimelineNodeStrokeSuccess"] = Hex("#6B7280");
        d["TimelineNodeFillSuccess"] = Hex("#F3F4F6");
        d["TimelineNodeStrokeNeutral"] = Hex("#8C929F");
        d["TimelineNodeStrokeRunning"] = Hex("#18191C");
        d["TimelineNodeStrokeWarning"] = Hex("#B57816");
        d["TimelineNodeStrokeDanger"] = Hex("#C94743");
        d["TimelineDetailSurfaceBg"] = Hex("#F6F7FA");
        d["TimelineRowHoverBg"] = Hex("#F1F3F7");
        d["TimelineMediaCardBg"] = Hex("#F7F8FB");
        d["TimelineMediaWellBg"] = Hex("#ECEEF3");
        d["TimelineMediaBorderBrush"] = Hex("#E2E5ED");
        d["UserMessageBorderBrush"] = Hex("#E0E3EB");

        // Toggle, Scrollbar & Backdrop
        d["ToggleTrackOffBg"] = Hex("#D3D6DD");
        d["ToggleTrackOnBg"] = Hex("#1C1D20");
        d["ToggleThumbBrush"] = Hex("#FFFFFF");
        d["ScrollbarThumbBrush"] = Hex("#CCCFD6");
        d["ScrollbarThumbHoverBrush"] = Hex("#A4A8B4");
        d["OverlayBackdropBrush"] = Hex("#44101218");

        // Legacy 5.0/6.0 Monochrome Module Keys (1:1 compatibility)
        d["AccentArt"] = Hex("#52555E");
        d["BadgeArtBg"] = Hex("#00000000");
        d["BadgeArtFg"] = Hex("#52555E");
        d["AccentSerial"] = Hex("#52555E");
        d["BadgeSerialBg"] = Hex("#00000000");
        d["BadgeSerialFg"] = Hex("#52555E");
        d["AccentProof"] = Hex("#52555E");
        d["BadgeProofBg"] = Hex("#00000000");
        d["BadgeProofFg"] = Hex("#52555E");
        d["AccentAi"] = Hex("#52555E");
        d["BadgeAiBg"] = Hex("#00000000");
        d["BadgeAiFg"] = Hex("#52555E");
        d["AccentBatch"] = Hex("#52555E");
        d["BadgeBatchBg"] = Hex("#00000000");
        d["BadgeBatchFg"] = Hex("#52555E");
        d["AccentExt"] = Hex("#52555E");
        d["BadgeExtBg"] = Hex("#00000000");
        d["BadgeExtFg"] = Hex("#52555E");
        return d;
    }

    private static Dictionary<string, Color> CreateDarkPalette()
    {
        var d = new Dictionary<string, Color>();
        d["ShadowColor"] = Hex("#000000");

        // Studio Graphite Dark Surfaces (Arc / Linear / Raycast neutral obsidian layers)
        d["AppBg"] = Hex("#202022");
        d["TitleBarBg"] = Hex("#202022");
        d["SidebarBg"] = Hex("#202022");
        d["PanelBg"] = Hex("#202022");
        d["SurfaceBg"] = Hex("#202022");
        d["DrawerSurfaceBg"] = Hex("#1A1A1D");
        d["AiDockBg"] = Hex("#26262A");
        d["PanelBorderBrush"] = Hex("#303036");
        d["DockSeparatorBrush"] = Hex("#303036");
        d["WindowRimBrush"] = Hex("#36363C");
        d["SurfaceElevatedBg"] = Hex("#2C2C31");
        d["MenuBg"] = Hex("#2B2B30");
        d["TooltipBg"] = Hex("#2E2E33");
        d["ToastBg"] = Hex("#2C2C31");

        // Inputs, Capsule Composer, User Bubbles & Secondary Pills
        d["InputBg"] = Hex("#323236");
        d["InputFocusBg"] = Hex("#38383D");
        d["ComposerBg"] = Hex("#313137");
        d["ComposerHoverBg"] = Hex("#37373E");
        d["ComposerBorderBrush"] = Hex("#3F3F47");
        d["UserMessageBg"] = Hex("#343439");
        d["SecondaryBtnBg"] = Hex("#323236");
        d["SecondaryBtnHoverBg"] = Hex("#3E3E44");
        d["SecondaryBtnPressedBg"] = Hex("#48484F");

        // Interaction, Hover & Selection
        d["HoverBg"] = Hex("#313136");
        d["SelectedBg"] = Hex("#404047");
        d["ActiveBg"] = Hex("#404047");
        d["NavSelectedBg"] = Hex("#3E3E45");
        d["SegmentTrackBg"] = Hex("#27272A");
        d["SegmentActiveBg"] = Hex("#3F3F46");
        d["TabActiveBg"] = Hex("#3C3C42");
        d["TabHoverBg"] = Hex("#2E2E33");
        d["TabInactiveBg"] = Hex("#00000000");

        // Canvas & Artboard (Artwork RGB & white paper strictly untinted)
        d["CanvasBg"] = Hex("#1A1A1D");
        d["CanvasPaperBg"] = Hex("#FFFFFF");
        d["CanvasToolBg"] = Hex("#2C2C31");
        d["CanvasToolHoverBg"] = Hex("#3B3B42");
        d["CanvasTextBrush"] = Hex("#F4F4F5");
        d["CanvasTextMutedBrush"] = Hex("#A8A8B2");

        // Dividers, Hairlines & Keyboard Focus
        d["DividerBrush"] = Hex("#303036");
        d["BorderBrushSubtle"] = Hex("#303036");
        d["BorderBrushStrong"] = Hex("#4B4B53");
        d["MenuBorderBrush"] = Hex("#3C3C42");
        d["SegmentActiveBorder"] = Hex("#00000000");
        d["FocusRingBrush"] = Hex("#D8D8DF");
        d["SplitActiveBorderBrush"] = Hex("#5A5A63");
        d["SplitInactiveBorderBrush"] = Hex("#00000000");

        // Primary CTA & Monochrome Accent (Crisp white CTA on obsidian)
        d["PrimaryBtnBg"] = Hex("#F4F4F5");
        d["PrimaryBtnHoverBg"] = Hex("#E4E4E7");
        d["PrimaryBtnPressedBg"] = Hex("#D4D4D8");
        d["PrimaryBtnFg"] = Hex("#1C1C1F");

        d["SendBtnBg"] = Hex("#F4F4F5");
        d["SendBtnHoverBg"] = Hex("#FFFFFF");
        d["SendBtnPressedBg"] = Hex("#D8D8DF");
        d["SendBtnFg"] = Hex("#141417");
        d["SendBtnDisabledBg"] = Hex("#4C4C56");
        d["SendBtnDisabledFg"] = Hex("#F0F0F5");

        d["AccentBrush"] = Hex("#F4F4F5");
        d["AccentHoverBrush"] = Hex("#E4E4E7");
        d["AccentPressedBrush"] = Hex("#D4D4D8");
        d["AccentSoftBrush"] = Hex("#3F3F46");
        d["AccentSoftHoverBrush"] = Hex("#4A4A52");
        d["AccentBorderBrush"] = Hex("#52525B");
        d["TextOnAccentBrush"] = Hex("#1C1C1F");

        // Typography & Monochrome Icons
        d["TextPrimaryBrush"] = Hex("#F4F4F5");
        d["TextSecondaryBrush"] = Hex("#B4B4BC");
        d["PlaceholderBrush"] = Hex("#A6A6B2");
        d["TextMutedBrush"] = Hex("#A8A8B4");
        d["TextDisabledBrush"] = Hex("#63636B");

        d["IconPrimaryBrush"] = Hex("#F4F4F5");
        d["IconDefaultBrush"] = Hex("#B2B2BA");
        d["IconMutedBrush"] = Hex("#82828B");

        // Brand Tile
        d["BrandTileBg"] = Hex("#F4F4F5");
        d["BrandTileFg"] = Hex("#1C1C1F");

        // Semantic States (Icon + Text; High Contrast Dark)
        d["SuccessBrush"] = Hex("#7CE0A8");
        d["SuccessSoftBrush"] = Hex("#23332B");
        d["SuccessBorderBrush"] = Hex("#406E56");

        d["WarningBrush"] = Hex("#F5C976");
        d["WarningSoftBrush"] = Hex("#362F22");
        d["WarningBorderBrush"] = Hex("#755F3A");

        d["DangerBrush"] = Hex("#FF8C84");
        d["DangerHoverBrush"] = Hex("#F27870");
        d["DangerPressedBrush"] = Hex("#E0665E");
        d["DangerSoftBrush"] = Hex("#3A2626");
        d["DangerBorderBrush"] = Hex("#7E4946");
        d["TextOnDangerBrush"] = Hex("#221414");

        d["InfoBrush"] = Hex("#B4B4BC");
        d["InfoSoftBrush"] = Hex("#2E2E33");
        d["InfoBorderBrush"] = Hex("#47474F");

        // AI Prefill
        d["AiPrefillBg"] = Hex("#323236");
        d["AiPrefillBorder"] = Hex("#5E5E67");
        d["AiPrefillText"] = Hex("#F4F4F5");

        // AI Execution Timeline (Obsidian Ultra-Subtle Spine & Monochrome Architectural Nodes)
        d["TimelineRailBrush"] = Hex("#26FFFFFF");
        d["TimelineSeparatorBrush"] = Hex("#14FFFFFF");
        d["TimelineNodeBg"] = Hex("#26262A");
        d["TimelineNodeStrokeSuccess"] = Hex("#9CA3AF");
        d["TimelineNodeFillSuccess"] = Hex("#2C2C32");
        d["TimelineNodeStrokeNeutral"] = Hex("#787886");
        d["TimelineNodeStrokeRunning"] = Hex("#F4F4F5");
        d["TimelineNodeStrokeWarning"] = Hex("#D8AE62");
        d["TimelineNodeStrokeDanger"] = Hex("#DF7872");
        d["TimelineDetailSurfaceBg"] = Hex("#212126");
        d["TimelineRowHoverBg"] = Hex("#2D2D34");
        d["TimelineMediaCardBg"] = Hex("#222227");
        d["TimelineMediaWellBg"] = Hex("#1A1A1F");
        d["TimelineMediaBorderBrush"] = Hex("#1CFFFFFF");
        d["UserMessageBorderBrush"] = Hex("#16FFFFFF");

        // Toggle, Scrollbar & Backdrop
        d["ToggleTrackOffBg"] = Hex("#3A3A40");
        d["ToggleTrackOnBg"] = Hex("#63636D");
        d["ToggleThumbBrush"] = Hex("#F4F4F5");
        d["ScrollbarThumbBrush"] = Hex("#44444B");
        d["ScrollbarThumbHoverBrush"] = Hex("#5E5E68");
        d["OverlayBackdropBrush"] = Hex("#8C08080A");

        // Legacy 5.0/6.0 Monochrome Module Keys (1:1 compatibility)
        d["AccentArt"] = Hex("#B2B2BA");
        d["BadgeArtBg"] = Hex("#00000000");
        d["BadgeArtFg"] = Hex("#B2B2BA");
        d["AccentSerial"] = Hex("#B2B2BA");
        d["BadgeSerialBg"] = Hex("#00000000");
        d["BadgeSerialFg"] = Hex("#B2B2BA");
        d["AccentProof"] = Hex("#B2B2BA");
        d["BadgeProofBg"] = Hex("#00000000");
        d["BadgeProofFg"] = Hex("#B2B2BA");
        d["AccentAi"] = Hex("#B2B2BA");
        d["BadgeAiBg"] = Hex("#00000000");
        d["BadgeAiFg"] = Hex("#B2B2BA");
        d["AccentBatch"] = Hex("#B2B2BA");
        d["BadgeBatchBg"] = Hex("#00000000");
        d["BadgeBatchFg"] = Hex("#B2B2BA");
        d["AccentExt"] = Hex("#B2B2BA");
        d["BadgeExtBg"] = Hex("#00000000");
        d["BadgeExtFg"] = Hex("#B2B2BA");
        return d;
    }

    public static bool DetectSystemDarkTheme()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                if (key != null)
                {
                    object val = key.GetValue("AppsUseLightTheme");
                    if (val is int)
                    {
                        return ((int)val) == 0;
                    }
                }
            }
        }
        catch
        {
        }
        return true;
    }

    public static ResourceDictionary LoadDictionary()
    {
        Assembly asm = typeof(UiTheme).Assembly;
        Stream stream = asm.GetManifestResourceStream("theme.xaml");
        if (stream == null)
        {
            throw new InvalidOperationException("Embedded resource 'theme.xaml' was not found.");
        }
        ResourceDictionary dict;
        using (stream)
        {
            dict = (ResourceDictionary)XamlReader.Load(stream);
        }
        if (dict.Contains("UiFontFamily"))
        {
            dict["UiFontFamily"] = ResolveUiFontFamily();
        }
        if (dict.Contains("UiMonoFontFamily"))
        {
            dict["UiMonoFontFamily"] = ResolveMonoFontFamily();
        }
        ApplyPaletteToDictionary(dict, IsDark ? DarkPalette : LightPalette, IsDark);
        TrackDictionary(dict);
        return dict;
    }

    public static void EnsureLoaded()
    {
        EnsureGlobalTypographyDefaults();
        RegisterInteractiveMotionHandlers();
        if (Application.Current != null)
        {
            var merged = Application.Current.Resources.MergedDictionaries;
            bool found = false;
            for (int i = 0; i < merged.Count; i++)
            {
                if (merged[i].Contains("AppBg") && merged[i].Contains("PrimaryBtnBg"))
                {
                    TrackDictionary(merged[i]);
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                ResourceDictionary dict = LoadDictionary();
                merged.Insert(0, dict);
            }
        }
        else
        {
            lock (Sync)
            {
                if (FallbackDict == null)
                {
                    FallbackDict = LoadDictionary();
                }
            }
        }
    }

    public static void AttachDictionary(ResourceDictionary target)
    {
        if (target == null) return;
        EnsureLoaded();
        if (target.Contains("UiFontFamily"))
        {
            target["UiFontFamily"] = ResolveUiFontFamily();
        }
        if (target.Contains("UiMonoFontFamily"))
        {
            target["UiMonoFontFamily"] = ResolveMonoFontFamily();
        }
        ApplyPaletteToDictionary(target, IsDark ? DarkPalette : LightPalette, IsDark);
        TrackDictionary(target);
    }

    private static void TrackDictionary(ResourceDictionary dict)
    {
        if (dict == null) return;
        lock (Sync)
        {
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                object t = Tracked[i].Target;
                if (t == null)
                {
                    Tracked.RemoveAt(i);
                }
                else if (ReferenceEquals(t, dict))
                {
                    return;
                }
            }
            Tracked.Add(new WeakReference(dict));
        }
    }

    public static void ApplyTheme(bool isDark)
    {
        IsDark = isDark;
        Dictionary<string, Color> palette = isDark ? DarkPalette : LightPalette;
        lock (Sync)
        {
            CurrentColors.Clear();
            foreach (KeyValuePair<string, Color> kv in palette)
            {
                CurrentColors[kv.Key] = kv.Value;
            }
        }

        if (Application.Current != null && Application.Current.Resources != null)
        {
            ApplyPaletteRecursive(Application.Current.Resources, palette, isDark);
        }

        List<ResourceDictionary> targets = new List<ResourceDictionary>();
        lock (Sync)
        {
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                ResourceDictionary d = Tracked[i].Target as ResourceDictionary;
                if (d == null) Tracked.RemoveAt(i);
                else targets.Add(d);
            }
        }
        for (int i = 0; i < targets.Count; i++)
        {
            ApplyPaletteToDictionary(targets[i], palette, isDark);
        }

        Action<bool> handler = ThemeChanged;
        if (handler != null)
        {
            handler(isDark);
        }
    }

    private static void ApplyPaletteRecursive(ResourceDictionary root, Dictionary<string, Color> palette, bool isDark)
    {
        if (root == null) return;
        ApplyPaletteToDictionary(root, palette, isDark);
        if (root.MergedDictionaries != null)
        {
            for (int i = 0; i < root.MergedDictionaries.Count; i++)
            {
                ApplyPaletteRecursive(root.MergedDictionaries[i], palette, isDark);
            }
        }
    }

    private static void ApplyPaletteToDictionary(ResourceDictionary dict, Dictionary<string, Color> palette, bool isDark)
    {
        if (dict == null) return;
        foreach (KeyValuePair<string, Color> kv in palette)
        {
            string key = kv.Key;
            Color color = kv.Value;
            if (!dict.Contains(key)) continue;

            object existing = dict[key];
            if (existing is Color)
            {
                dict[key] = color;
            }
            else
            {
                SolidColorBrush brush = existing as SolidColorBrush;
                if (brush != null)
                {
                    if (!brush.IsFrozen)
                    {
                        brush.Color = color;
                    }
                    else
                    {
                        var next = new SolidColorBrush(color);
                        next.Freeze();
                        dict[key] = next;
                    }
                }
                else
                {
                    var replacement = new SolidColorBrush(color);
                    dict[key] = replacement;
                }
            }
        }
    }

    private static object FindResourceValue(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (Application.Current != null && Application.Current.Resources != null)
        {
            object found = FindInDictionary(Application.Current.Resources, key);
            if (found != null) return found;
        }
        lock (Sync)
        {
            if (FallbackDict != null)
            {
                object fb = FindInDictionary(FallbackDict, key);
                if (fb != null) return fb;
            }
        }
        return null;
    }

    private static object FindInDictionary(ResourceDictionary dict, string key)
    {
        if (dict == null) return null;
        if (dict.Contains(key)) return dict[key];
        if (dict.MergedDictionaries != null)
        {
            for (int i = dict.MergedDictionaries.Count - 1; i >= 0; i--)
            {
                object found = FindInDictionary(dict.MergedDictionaries[i], key);
                if (found != null) return found;
            }
        }
        return null;
    }

    public static Color ColorOf(string key)
    {
        if (!string.IsNullOrEmpty(key))
        {
            lock (Sync)
            {
                Color c;
                if (CurrentColors.TryGetValue(key, out c)) return c;
            }
            object res = FindResourceValue(key);
            if (res is Color) return (Color)res;
            SolidColorBrush b = res as SolidColorBrush;
            if (b != null) return b.Color;
            if (key.Length > 0 && key[0] == '#')
            {
                try
                {
                    return Hex(key);
                }
                catch { }
            }
        }
        return IsDark ? Hex("#F4F4F5") : Hex("#18191C");
    }

    public static SolidColorBrush Brush(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return Brushes.Transparent;
        }
        SolidColorBrush b = FindResourceValue(key) as SolidColorBrush;
        if (b != null) return b;
        lock (Sync)
        {
            Color c;
            if (CurrentColors.TryGetValue(key, out c))
            {
                return new SolidColorBrush(c);
            }
        }
        if (key[0] == '#')
        {
            try
            {
                return new SolidColorBrush(Hex(key));
            }
            catch { }
        }
        return Brushes.Transparent;
    }

    public static System.Windows.Media.Brush ResourceBrush(string key)
    {
        if (string.IsNullOrEmpty(key)) return Brushes.Transparent;
        System.Windows.Media.Brush b = FindResourceValue(key) as System.Windows.Media.Brush;
        if (b != null) return b;
        return Brush(key);
    }

    public static Style StyleOf(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        EnsureLoaded();
        return FindResourceValue(key) as Style;
    }

    public static Geometry Geo(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        EnsureLoaded();
        return FindResourceValue(key) as Geometry;
    }

    /// <summary>
    /// Optical stroke scaling formula (Lucide / Linear / SF-Symbols precision):
    /// 24x24 grid, 20x20 live area, balanced smooth anti-aliased stroke.
    /// </summary>
    public static double OpticalStrokeWidth(double size)
    {
        if (size <= 0) return 1.5;
        double w = 1.52 * Math.Pow(size / 24.0, 0.25);
        if (w < 1.35) w = 1.35;
        if (w > 1.75) w = 1.75;
        return Math.Round(w, 2);
    }

    private static Geometry ResolveGeometry(string iconGeoKey, string fallbackKey)
    {
        Geometry baseGeo = Geo(iconGeoKey);
        if (baseGeo == null && !string.IsNullOrEmpty(iconGeoKey) && iconGeoKey.StartsWith("M"))
        {
            try
            {
                baseGeo = Geometry.Parse(iconGeoKey);
            }
            catch
            {
                baseGeo = null;
            }
        }
        if (baseGeo == null && !string.IsNullOrEmpty(fallbackKey))
        {
            baseGeo = Geo(fallbackKey);
        }
        return baseGeo;
    }

    public static FrameworkElement BuildStrokeIcon(string iconGeoKey, double size, string brushKey)
    {
        return BuildStrokeIcon(iconGeoKey, size, brushKey, -1.0);
    }

    public static FrameworkElement BuildStrokeIcon(string iconGeoKey, double size, string brushKey, double strokeWidth)
    {
        if (size <= 0) size = 16.0;
        EnsureLoaded();

        string targetBrushKey = string.IsNullOrEmpty(brushKey) ? "IconDefaultBrush" : brushKey;
        double renderedStroke = strokeWidth > 0 ? strokeWidth : OpticalStrokeWidth(size);

        Geometry baseGeo = ResolveGeometry(iconGeoKey, "IconGeoExt");
        double scale = size / 24.0;
        Geometry scaledGeo = null;
        if (baseGeo != null)
        {
            var group = new GeometryGroup();
            group.FillRule = FillRule.Nonzero;
            group.Children.Add(baseGeo);
            group.Transform = new ScaleTransform(scale, scale);
            group.Freeze();
            scaledGeo = group;
        }

        var path = new System.Windows.Shapes.Path();
        path.Data = scaledGeo;
        path.Fill = Brushes.Transparent;
        path.StrokeThickness = renderedStroke;
        path.StrokeStartLineCap = PenLineCap.Round;
        path.StrokeEndLineCap = PenLineCap.Round;
        path.StrokeLineJoin = PenLineJoin.Round;
        path.SnapsToDevicePixels = false;
        RenderOptions.SetEdgeMode(path, EdgeMode.Unspecified);

        if (targetBrushKey.Length > 0 && targetBrushKey[0] == '#')
        {
            path.Stroke = new SolidColorBrush(ColorOf(targetBrushKey));
        }
        else
        {
            path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, targetBrushKey);
        }

        var host = new Grid();
        host.Width = size;
        host.Height = size;
        host.Background = Brushes.Transparent;
        host.UseLayoutRounding = true;
        host.SnapsToDevicePixels = false;
        host.HorizontalAlignment = HorizontalAlignment.Center;
        host.VerticalAlignment = VerticalAlignment.Center;
        host.Children.Add(path);
        return host;
    }

    /// <summary>
    /// Builds a crisp filled monochrome vector Path scaled from the 24x24 icon grid.
    /// Used for the precision send arrow and stop square.
    /// </summary>
    public static FrameworkElement BuildSolidIcon(string iconGeoKey, double size, string brushKey)
    {
        if (size <= 0) size = 13.0;
        EnsureLoaded();

        string targetBrushKey = string.IsNullOrEmpty(brushKey) ? "SendBtnFg" : brushKey;
        Geometry baseGeo = ResolveGeometry(iconGeoKey, "IconGeoSendArrow");

        double scale = size / 24.0;
        Geometry scaledGeo = null;
        if (baseGeo != null)
        {
            var group = new GeometryGroup();
            group.FillRule = FillRule.EvenOdd;
            group.Children.Add(baseGeo);
            group.Transform = new ScaleTransform(scale, scale);
            group.Freeze();
            scaledGeo = group;
        }

        var path = new System.Windows.Shapes.Path();
        path.Data = scaledGeo;
        path.Stroke = null;
        path.StrokeThickness = 0;
        path.SnapsToDevicePixels = false;
        RenderOptions.SetEdgeMode(path, EdgeMode.Unspecified);

        if (targetBrushKey.Length > 0 && targetBrushKey[0] == '#')
        {
            path.Fill = new SolidColorBrush(ColorOf(targetBrushKey));
        }
        else
        {
            path.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, targetBrushKey);
        }

        var host = new Grid();
        host.Width = size;
        host.Height = size;
        host.Background = Brushes.Transparent;
        host.UseLayoutRounding = true;
        host.SnapsToDevicePixels = false;
        host.HorizontalAlignment = HorizontalAlignment.Center;
        host.VerticalAlignment = VerticalAlignment.Center;
        host.Children.Add(path);
        return host;
    }

    /// <summary>
    /// Builds the razor-sharp solid right-pointing paper-plane send arrow (optically centered).
    /// </summary>
    public static FrameworkElement BuildSendArrowIcon(double size, string brushKey)
    {
        FrameworkElement icon = BuildSolidIcon("IconGeoSendArrow", size > 0 ? size : 14.5, string.IsNullOrEmpty(brushKey) ? "SendBtnFg" : brushKey);
        icon.Margin = new Thickness(1.4, 0, 0, 0);
        return icon;
    }

    public static FrameworkElement BuildSendArrowIcon()
    {
        return BuildSendArrowIcon(14.5, "SendBtnFg");
    }

    /// <summary>
    /// Builds the compact solid rounded-square stop glyph shown in the send circle during active runs.
    /// </summary>
    public static FrameworkElement BuildStopIcon(double size, string brushKey)
    {
        return BuildSolidIcon("IconGeoStop", size > 0 ? size : 12.0, string.IsNullOrEmpty(brushKey) ? "SendBtnFg" : brushKey);
    }

    public static FrameworkElement BuildStopIcon()
    {
        return BuildStopIcon(12.0, "SendBtnFg");
    }

    public static void ConfigureIconButton(
        Button button,
        string iconGeoKey,
        double iconSize,
        string accessibleName,
        string shortcut,
        string brushKey)
    {
        if (button == null) return;
        button.Content = BuildStrokeIcon(iconGeoKey, iconSize > 0 ? iconSize : 16.0, string.IsNullOrEmpty(brushKey) ? "IconDefaultBrush" : brushKey);
        if (!string.IsNullOrEmpty(accessibleName))
        {
            string fullName = string.IsNullOrEmpty(shortcut) ? accessibleName : (accessibleName + " (" + shortcut + ")");
            AutomationProperties.SetName(button, fullName);
            button.ToolTip = BuildShortcutTooltip(accessibleName, shortcut, null);
        }
    }

    public static void ConfigureIconButton(Button button, string iconGeoKey, double iconSize, string accessibleName, string shortcut)
    {
        ConfigureIconButton(button, iconGeoKey, iconSize, accessibleName, shortcut, "IconDefaultBrush");
    }

    public static ToolTip BuildShortcutTooltip(string title, string shortcut, string description)
    {
        EnsureLoaded();
        var root = new StackPanel();
        root.Orientation = Orientation.Vertical;

        var topRow = new StackPanel();
        topRow.Orientation = Orientation.Horizontal;
        topRow.VerticalAlignment = VerticalAlignment.Center;

        var titleText = new TextBlock();
        titleText.Text = title ?? "";
        titleText.FontSize = 12;
        titleText.FontWeight = FontWeights.Normal;
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        topRow.Children.Add(titleText);

        if (!string.IsNullOrEmpty(shortcut))
        {
            var cap = new Border();
            cap.CornerRadius = new CornerRadius(5);
            cap.BorderThickness = new Thickness(0);
            cap.Padding = new Thickness(6, 1, 6, 1);
            cap.Margin = new Thickness(8, 0, 0, 0);
            cap.VerticalAlignment = VerticalAlignment.Center;
            cap.SetResourceReference(Border.BackgroundProperty, "HoverBg");

            var keyText = new TextBlock();
            keyText.Text = shortcut;
            keyText.FontSize = 11;
            keyText.SetResourceReference(TextBlock.FontFamilyProperty, "UiMonoFontFamily");
            keyText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            cap.Child = keyText;
            topRow.Children.Add(cap);
        }

        root.Children.Add(topRow);

        if (!string.IsNullOrEmpty(description))
        {
            var descText = new TextBlock();
            descText.Text = description;
            descText.FontSize = 11.5;
            descText.Margin = new Thickness(0, 4, 0, 0);
            descText.MaxWidth = 240;
            descText.TextWrapping = TextWrapping.Wrap;
            descText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            root.Children.Add(descText);
        }

        var tip = new ToolTip();
        ApplyTypographyToElement(tip);
        tip.Content = root;
        return tip;
    }

    public static Border BuildModuleBadge(string iconGeoKey, string accentKey, double size)
    {
        if (size <= 0) size = 20;
        EnsureLoaded();

        var border = new Border();
        border.Width = size;
        border.Height = size;
        border.Background = Brushes.Transparent;
        border.BorderThickness = new Thickness(0);
        border.SnapsToDevicePixels = true;
        border.UseLayoutRounding = true;

        double iconSize = size >= 24 ? Math.Round(size * 0.75, 1) : size;
        if (iconSize < 14) iconSize = 14;
        if (iconSize > 22 && size <= 32) iconSize = 18;

        border.Child = BuildStrokeIcon(iconGeoKey, iconSize, "IconDefaultBrush");
        return border;
    }

    public static FrameworkElement BuildProductBrandMark(double size)
    {
        if (size <= 0) size = 18;
        EnsureLoaded();

        double scale = size / 24.0;
        double radius = Math.Max(4.0, Math.Round(size * 0.26, 1));

        var tile = new Border();
        tile.Width = size;
        tile.Height = size;
        tile.CornerRadius = new CornerRadius(radius);
        tile.SetResourceReference(Border.BackgroundProperty, "BrandTileBg");
        tile.SnapsToDevicePixels = true;
        tile.UseLayoutRounding = true;

        var markGeo = new GeometryGroup();
        markGeo.Children.Add(Geometry.Parse("M6.2,6.2 L10.8,6.2 L10.8,10.8 L6.2,10.8 Z"));
        markGeo.Children.Add(Geometry.Parse("M13.2,6.2 L17.8,6.2 L17.8,10.8 L13.2,10.8 Z"));
        markGeo.Children.Add(Geometry.Parse("M6.2,13.2 L10.8,13.2 L10.8,17.8 L6.2,17.8 Z"));
        markGeo.Children.Add(Geometry.Parse("M13.2,13.2 L17.8,13.2 L17.8,17.8 L13.2,17.8 Z"));
        markGeo.Transform = new ScaleTransform(scale, scale);
        markGeo.Freeze();

        var mark = new System.Windows.Shapes.Path();
        mark.Data = markGeo;
        mark.Fill = Brushes.Transparent;
        mark.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "BrandTileFg");
        mark.StrokeThickness = OpticalStrokeWidth(size);
        mark.StrokeStartLineCap = PenLineCap.Round;
        mark.StrokeEndLineCap = PenLineCap.Round;
        mark.StrokeLineJoin = PenLineJoin.Round;
        mark.SnapsToDevicePixels = false;
        RenderOptions.SetEdgeMode(mark, EdgeMode.Unspecified);

        var inner = new Grid();
        inner.Width = size;
        inner.Height = size;
        inner.Children.Add(mark);

        tile.Child = inner;
        return tile;
    }

    public static FrameworkElement BuildBrandLogo(double size)
    {
        return BuildProductBrandMark(size);
    }
}
