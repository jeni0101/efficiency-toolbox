using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    /// <summary>12 大商业级平面构图拓扑（与 100 行业 / 18,000 样本 JSONL Schema 1:1 对齐）。</summary>
    public enum LayoutTopologyKind
    {
        SwissPosterGrid = 0,        // "swiss_poster_grid"
        ApothecaryLabelGrid = 1,    // "apothecary_label_grid"
        SplitColorPoster = 2,       // "split_color_poster"
        OrientalScrollPlaque = 3,   // "oriental_scroll_plaque"
        MonogramPatternFrame = 4,   // "monogram_pattern_frame"
        CyberTechBlueprint = 5,     // "cyber_tech_blueprint"
        CraftStampWoodcut = 6,      // "craft_stamp_woodcut"
        EditorialBleedType = 7,     // "editorial_bleed_type"
        FlavorSeriesMatrix = 8,     // "flavor_series_matrix"
        QuietLuxuryEmboss = 9,      // "quiet_luxury_emboss"
        BauhausModularPoster = 10,  // "bauhaus_modular_poster"
        WindowCutoutTheater = 11    // "window_cutout_theater"
    }

    /// <summary>8 大字体排印美术指导锁排模式。</summary>
    public enum TypoLockupKind
    {
        OversizedDisplayBleed = 0,   // "oversized_display_bleed"
        VerticalCjkSeal = 1,         // "vertical_cjk_seal"
        CondensedAllCapsTracked = 2, // "condensed_allcaps_tracked"
        SerifContrastEditorial = 3,  // "serif_contrast_editorial"
        TabularMonoData = 4,         // "tabular_mono_data"
        CalligraphyBadge = 5,        // "calligraphy_badge"
        GiantNumeralAnchor = 6,      // "giant_numeral_anchor"
        StackedBilingualBlock = 7    // "stacked_bilingual_block"
    }

    /// <summary>8 大主视觉撑场机制（彻底根治无产品实拍图时的空壳黑洞/白洞）。</summary>
    public enum HeroMechanismKind
    {
        PhotoStudio = 0,             // "photo_studio"（仅当真实上传产品图时优先）
        BespokeIllustration = 1,     // "bespoke_illustration"
        GuillochePattern = 2,        // "guilloche_pattern"
        SuperTypography = 3,         // "super_typography"
        ColorBlockGeometry = 4,      // "color_block_geometry"
        DataInfographicSpec = 5,     // "data_infographic_spec"
        MonogramEmblem = 6,          // "monogram_emblem"
        MaterialTextureEmboss = 7    // "material_texture_emboss"
    }

    /// <summary>7 大 360° 跨面联动与副面叙事策略。</summary>
    public enum PanelContinuityKind
    {
        WrapBand360 = 0,             // "wrap_band_360"
        BleedEdgeType = 1,           // "bleed_edge_type"
        InnerLidStory = 2,           // "inner_lid_story"
        SubBoxFlavorColorCode = 3,   // "subbox_flavor_color_code"
        SpineIndexCode = 4,          // "spine_index_code"
        FramedBackSpec = 5,          // "framed_back_spec"
        DiecutSleeveReveal = 6       // "diecut_sleeve_reveal"
    }

    /// <summary>物理刀线几何形态分类（Step 2 结构诊断产出）。</summary>
    public enum BoxFormFactorKind
    {
        StandardPortrait = 0,        // 常规竖盒 (0.72 <= W/H <= 1.25)
        TallSlender = 1,             // 修长瓶盒 (W/H < 0.72, 如 HX1 56x148)
        WidePanoramic = 2,           // 超宽扁盒 (W/H > 1.50, 如键盘盒/扁耳机正面 104x48)
        FlatShallowTuck = 3,         // 顶盖面积 >= 1.35x 正面的扁平插舌盒 (如 HX1 104x104x48)
        RigidLidBase = 4,            // 天地盖精装盒 (如 HX39)
        NestedMultiSubBox = 5,       // 母子多格礼盒 (如 N13 6子盒)
        CorrugatedMailer = 6,        // 电商飞机盒 (如 N15)
        BookOrDrawer = 7             // 书型盒 / 抽屉盒
    }

    /// <summary>9 种纯 GDI+ 低对比精装程序化底纹。</summary>
    public enum SubstratePatternKind
    {
        None = 0,                    // "none"
        GuillocheFine = 1,           // "guilloche_fine"（奢品/珠宝/香氛扭索花纹）
        SongIceCrackle = 2,          // "song_ice_crackle"（宋瓷冰裂/中式回纹）
        CarbonTwill45 = 3,           // "carbon_twill_45"（45°碳纤斜纹微反光）
        SwissDotMatrix = 4,          // "swiss_dot_matrix"（瑞士精密坐标点阵）
        CopperEtchGrid = 5,          // "copper_etch_grid"（药房/精酿铜版微格）
        RicePaperCloudSilk = 6,      // "rice_paper_cloud_silk"（宣纸云丝/纤维）
        TopographicContour = 7,      // "topographic_contour"（咖啡产区海拔等高线/声波纹）
        MonogramDiamondLattice = 8   // "monogram_diamond_lattice"（高定菱格暗纹）
    }

    /// <summary>7 步设计逻辑链的单步推理记录（可直接在 UI 展示给用户审阅设计依据）。</summary>
    public sealed class DesignDecisionStep
    {
        public int StepIndex { get; set; }       // 1..7
        public string StageName { get; set; }    // e.g. "Step 3 · 商业构图拓扑决策"
        public string Decision { get; set; }     // e.g. "ApothecaryLabelGrid (院线药房网格)"
        public string Rationale { get; set; }    // 中文因果推理说明
        public string KeyMetrics { get; set; }   // 关键量化依据，如 "56×148mm (W/H=0.38)"

        public DesignDecisionStep()
        {
            StepIndex = 1;
            StageName = "";
            Decision = "";
            Rationale = "";
            KeyMetrics = "";
        }
    }

    /// <summary>N13 等多子盒「一味一色」独立配色与徽章处方。</summary>
    public sealed class SubBoxColorRecipe
    {
        public int SubIndex1Based { get; set; }
        public string FlavorTag { get; set; }
        public Color PanelGround { get; set; }
        public Color FrameAccent { get; set; }
        public Color MedallionFill { get; set; }
        public Color TitleInk { get; set; }
        public Color WallBandColor { get; set; }

        public SubBoxColorRecipe()
        {
            SubIndex1Based = 1;
            FlavorTag = "";
            PanelGround = Color.Empty;
            FrameAccent = Color.Empty;
            MedallionFill = Color.Empty;
            TitleInk = Color.Empty;
            WallBandColor = Color.Empty;
        }
    }

    /// <summary>V3 设计总监完整执行蓝图（连接 Director -> CompositionEngine -> Renderer -> PixelCritic -> AutoRefine）。</summary>
    public sealed class DesignLogicPlan
    {
        // Step 1: 商业定位与 100 行业路由
        public string IndustryId { get; set; }
        public string IndustryName { get; set; }
        public string PriceTier { get; set; }           // "mass"|"masstige"|"premium"|"luxury"|"collectible"
        public string Channel { get; set; }             // "retail_shelf"|"ecommerce"|"boutique_gift"|"dtc_unboxing"
        public bool HasProductPhoto { get; set; }
        public string PrimaryKpiValue { get; set; }     // 提取的超级数字锚点，如 "49 g", "8000 Hz", "B5 5%", "2050 m", "48 dB", "Pt950"
        public string PrimaryKpiLabel { get; set; }     // 如 "锻造碳纤", "泛醇修护", "单品海拔"
        public string SecondaryKpiValue { get; set; }
        public string SecondaryKpiLabel { get; set; }

        // Step 2: 物理结构与比例诊断
        public BoxFormFactorKind FormFactor { get; set; }
        public double PrimaryWidthMm { get; set; }
        public double PrimaryHeightMm { get; set; }
        public double PrimaryAspectRatio { get; set; }
        public bool HorizontalPanoramicSplit { get; set; } // 扁宽正面 (W/H >= 1.55) 启用左右全景双栏构图
        public bool PromoteTopLidAsCoHero { get; set; }    // 顶盖面积 >= 1.35x 正面时晋升顶盖为共主展面!
        public bool EnableMailerBottomPoster { get; set; } // N15 巨幅 bottom 面板晋升为品牌开箱/风物大海报!
        public double MinTitleHeightMm { get; set; }       // 默认 5.0 mm (小盒 >= 3.5 mm)
        public double MinBodyHeightMm { get; set; }        // 默认 1.8 mm (小盒 >= 1.4 mm)

        // Step 3-6: 核心设计决策
        public LayoutTopologyKind Topology { get; set; }
        public TypoLockupKind TypoLockup { get; set; }
        public HeroMechanismKind HeroMechanism { get; set; }
        public PanelContinuityKind Continuity { get; set; }
        public SubstratePatternKind PatternKind { get; set; }
        public float PatternOpacity { get; set; }          // 0.00 .. 0.09 (按需低对比暗纹，绝不糊字)
        public string ResolvedTextureMode { get; set; }    // "pure_flat" | "subtle_paper" | "craft_pattern"
        public string ResolvedLayoutDirection { get; set; }// "minimal_frameless" | "editorial_type" | "color_block_360" | "oriental_open" | "luxury_plaque" | "tech_poster"
        public bool EnableSubtlePaperGrain { get; set; }   // 仅 subtle_paper / 手造原浆纸感开启微弱自然纸纤维
        public bool IsAiCoverComposite { get; set; }       // AI 主封面 CAD 合版副面洁净模式

        // Step 4: 满底品牌色、压边铭牌与金属反光控制
        public bool UseFullBleedBrandGround { get; set; }
        public Color ResolvedGroundOverride { get; set; }  // 若非 Empty 且 !sys.HasExplicitPromptColors，由渲染器应用
        public Color ResolvedSecondaryOverride { get; set; }
        public Color ResolvedAccentOverride { get; set; }
        public bool EnablePlaqueCardFrame { get; set; }    // 居中精装压边双投影铭牌（珠宝/茶/香氛/酒礼）
        public bool EnableFoilGradientStroke { get; set; } // 5段高光渐变烫金描边
        public bool EnableDiagonalColorSplit { get; set; } // 斜切/大色块构图（咖啡/电竞/潮玩/饮料）
        public bool EnableRoastFlavorViz { get; set; }     // 精品咖啡烘焙度刻度 + 风味雷达/条形图
        public bool EnableApothecarySpecTable { get; set; }// 院线护肤/保健药房双栏成分表
        public bool EnableAcousticOrTelemetryHud { get; set; } // 音频声波谱 / 电竞坐标遥测 HUD
        public bool EnableVerticalCjkPlaque { get; set; }  // 东方传统右起竖排题签 + 朱砂印

        // Step 7: 全盒面反荒漠 & N13 一味一色 & 合规图标过滤
        public bool EnableSubBoxFlavorColorCoding { get; set; }
        public List<SubBoxColorRecipe> SubBoxRecipes { get; set; }
        public bool BoostSecondaryFaceDensity { get; set; }
        public bool CompactLuxuryCompliance { get; set; }  // 珠宝/顶奢盒底极简克制单色合规标，禁乱挂工业/绿叶标
        public HashSet<string> ForbiddenFeatureIcons { get; set; }
        public string MailerUnboxingHeadline { get; set; } // N15 内/前翻盖开箱大标语

        // 闭环控制与可观测性
        public int RefinementRound { get; set; }           // 0, 1, 2
        public float HeroScaleBoost { get; set; }          // 默认 1.0f，AutoRefine 可调至 1.18f / 1.32f
        public float TitleScaleMultiplier { get; set; }    // 默认 1.0f，AutoRefine 可调至 1.22f
        public float SpecScaleMultiplier { get; set; }     // 默认 1.0f，AutoRefine 可调至 1.16f
        public List<DesignDecisionStep> Steps { get; set; }
        public List<string> RefinementNotes { get; set; }

        public DesignLogicPlan()
        {
            IndustryId = "I01";
            IndustryName = "";
            PriceTier = "premium";
            Channel = "retail_shelf";
            PrimaryKpiValue = "";
            PrimaryKpiLabel = "";
            SecondaryKpiValue = "";
            SecondaryKpiLabel = "";
            FormFactor = BoxFormFactorKind.StandardPortrait;
            PrimaryWidthMm = 100.0;
            PrimaryHeightMm = 120.0;
            PrimaryAspectRatio = 0.83;
            MinTitleHeightMm = 5.0;
            MinBodyHeightMm = 1.8;
            Topology = LayoutTopologyKind.SwissPosterGrid;
            TypoLockup = TypoLockupKind.CondensedAllCapsTracked;
            HeroMechanism = HeroMechanismKind.SuperTypography;
            Continuity = PanelContinuityKind.WrapBand360;
            PatternKind = SubstratePatternKind.None;
            PatternOpacity = 0.0f;
            ResolvedTextureMode = "pure_flat";
            ResolvedLayoutDirection = "minimal_frameless";
            EnableSubtlePaperGrain = false;
            IsAiCoverComposite = false;
            ResolvedGroundOverride = Color.Empty;
            ResolvedSecondaryOverride = Color.Empty;
            ResolvedAccentOverride = Color.Empty;
            SubBoxRecipes = new List<SubBoxColorRecipe>();
            ForbiddenFeatureIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            MailerUnboxingHeadline = "";
            HeroScaleBoost = 1.0f;
            TitleScaleMultiplier = 1.0f;
            SpecScaleMultiplier = 1.0f;
            Steps = new List<DesignDecisionStep>();
            RefinementNotes = new List<string>();
        }
    }

    /// <summary>V3 首席包装设计总监：执行 7 步推理逻辑链与像素反馈自动精修。</summary>
    public static class PackagingDesignDirector
    {
        private static readonly Regex StripHexRegex = new Regex("#[0-9A-Fa-f]{6}\\b", RegexOptions.Compiled);
        private static readonly Regex StripDimsRegex = new Regex("\\d+(?:\\.\\d+)?\\s*[×xX*]\\s*\\d+(?:\\.\\d+)?(?:\\s*[×xX*]\\s*\\d+(?:\\.\\d+)?)?\\s*(?:mm|cm)?", RegexOptions.Compiled);

        private static readonly Regex ActiveIngredientPairRegex = new Regex(
            "(?:(?<code1>B5|B3|VC|VA|VE|AHA|BHA|PHA|EGF|PDRN|NMN|Q10)\\s*(?<pct1>\\d+(?:\\.\\d+)?\\s*%)|(?<pct2>\\d+(?:\\.\\d+)?\\s*%)\\s*(?:[\\u4e00-\\u9fa5A-Za-z0-9\\-]{0,6})\\s*(?<code2>B5|B3|VC|VA|VE|AHA|BHA|PHA|EGF|PDRN|NMN|Q10))",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SpfRegex = new Regex("\\bSPF\\s*\\d+\\+?", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PreciousMetalRegex = new Regex("\\b(Pt\\s?950|Pt\\s?900|Au\\s?750|18K|24K|S925)\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex CaratRegex = new Regex("(\\d+(?:\\.\\d+)?)\\s*ct\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PollingHzRegex = new Regex("(\\d{3,5})\\s*Hz\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex DpiRegex = new Regex("(\\d+(?:\\.\\d+)?\\s*K|\\d{4,5})\\s*DPI\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SensorCodeRegex = new Regex("\\b(PAW\\s?\\d{4}|HERO\\s?2|FOCUS\\s?PRO)\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex LightWeightGramRegex = new Regex("(?<![\\d.])(\\d{2}(?:\\.\\d+)?)\\s*g(?![A-Za-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex DecibelRegex = new Regex("-?(\\d{2}(?:\\.\\d+)?)\\s*dB\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AltitudeRegex = new Regex("(?:海拔\\s*)?(\\d{3,4})\\s*m(?:asl)?(?![A-Za-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PercentMetricRegex = new Regex("(\\d{1,3}(?:\\.\\d+)?)\\s*%", RegexOptions.Compiled);
        private static readonly Regex TempColdPressRegex = new Regex("(\\d{1,3}(?:\\.\\d+)?)\\s*°\\s*C", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex HoursBatteryRegex = new Regex("(\\d{1,3}(?:\\.\\d+)?)\\s*(?:h|hr|hrs|小时)(?![A-Za-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex WattPowerRegex = new Regex("(\\d{2,4})\\s*W\\b", RegexOptions.Compiled);
        private static readonly Regex VolumeRegex = new Regex("(\\d{1,4}(?:\\.\\d+)?)\\s*(mL|ml|L|g|枚|粒|袋|片)(?![A-Za-z])", RegexOptions.Compiled);
        private static readonly Regex MailerBoxCodeRegex = new Regex("^(?:N1[5-9]|N2[0-2]|HX24)\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AudioTokenRegex = new Regex("\\b(?:anc|tws|hi-res|earbuds?|headphones?|audio)\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AlcoholVolRegex = new Regex("(\\d{1,2}(?:\\.\\d+)?)\\s*%\\s*(?:vol|abv)\\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex VintageYearRegex = new Regex("\\b((?:19|20)\\d{2})\\b", RegexOptions.Compiled);

        private sealed class KpiCandidate
        {
            public string Value;
            public string Label;
            public int Priority;
        }

        private sealed class FlavorSwatchSeed
        {
            public string DefaultTag;
            public string GroundHex;
            public string AccentHex;
            public string MedallionHex;
            public string InkHex;
            public string WallHex;

            public FlavorSwatchSeed(string tag, string g, string a, string m, string ink, string w)
            {
                DefaultTag = tag;
                GroundHex = g;
                AccentHex = a;
                MedallionHex = m;
                InkHex = ink;
                WallHex = w;
            }
        }

        private static readonly FlavorSwatchSeed[] CuratedFlavorSwatches = new FlavorSwatchSeed[]
        {
            // 1. 流心奶黄 · 鎏金米纸
            new FlavorSwatchSeed("流心奶黄", "#F7EED4", "#C89B3C", "#B48324", "#2C2010", "#C89B3C"),
            // 2. 陈皮豆沙 · 朱褐霞纸
            new FlavorSwatchSeed("陈皮豆沙", "#F5E2DC", "#9A4335", "#863427", "#361712", "#9A4335"),
            // 3. 黑松露莲蓉 · 松烟靛纸
            new FlavorSwatchSeed("黑松露莲蓉", "#DCE4EF", "#27344A", "#1C2940", "#141E30", "#27344A"),
            // 4. 低糖白莲 · 青瓷玉露
            new FlavorSwatchSeed("低糖白莲", "#DCECE5", "#4F7268", "#3B5E54", "#182E28", "#4F7268"),
            // 5. 桂花乌龙 · 琥珀金桂
            new FlavorSwatchSeed("桂花乌龙", "#F6E7D1", "#B57A35", "#9F6522", "#331F0B", "#B57A35"),
            // 6. 抹茶红豆 · 松翠茶烟
            new FlavorSwatchSeed("抹茶红豆", "#DCEBD9", "#36624B", "#28523C", "#162C20", "#36624B"),
            // 7. 玫瑰荔枝 · 绛霞蔷薇
            new FlavorSwatchSeed("玫瑰荔枝", "#F5E3EB", "#9E4462", "#87324E", "#361420", "#9E4462"),
            // 8. 紫苏青梅 · 黛紫云笺
            new FlavorSwatchSeed("紫苏青梅", "#EAE3F4", "#5A467A", "#483566", "#211735", "#5A467A")
        };

        /// <summary>执行完整 7 步逻辑链，产出确定性、可解释的 DesignLogicPlan（耗时 &lt; 2ms）。</summary>
        public static DesignLogicPlan CreatePlan(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            ResolvedDesignSystem sys,
            IndustryMatchResult industry,
            bool hasProductPhoto)
        {
            DesignLogicPlan plan = new DesignLogicPlan();
            plan.HasProductPhoto = hasProductPhoto;

            IndustryMatchResult matched = industry ?? PackagingIndustryCatalog.MatchIndustry(brief, dieline);
            IndustryDnaProfile profile = (matched != null && matched.Profile != null)
                ? matched.Profile
                : PackagingIndustryCatalog.AllIndustries[0];

            string combinedText = BuildCombinedBriefText(brief);
            string lowText = combinedText.ToLowerInvariant();
            string promptText = brief != null ? (brief.CustomPrompt ?? "") : "";
            string lowPrompt = promptText.ToLowerInvariant();

            // ==================== Step 1: 商业语义拆解 & 100 行业 DNA 路由 ====================
            plan.IndustryId = !string.IsNullOrWhiteSpace(profile.IndustryId) ? profile.IndustryId : "I01";
            plan.IndustryName = !string.IsNullOrWhiteSpace(profile.DisplayName) ? profile.DisplayName : "通用消费包装";
            plan.PriceTier = ResolvePriceTier(lowText, profile);
            plan.Channel = ResolveChannel(lowText, dieline);

            ExtractSuperNumeralKpis(brief, profile, plan);

            plan.Steps.Add(CreateStep(
                1,
                "Step 1 · 商业定位与100行业DNA路由",
                string.Format("{0} {1}（{2} / {3}）", plan.IndustryId, plan.IndustryName, FormatPriceTierZh(plan.PriceTier), FormatChannelZh(plan.Channel)),
                string.Format("路由至 {0}，{1}；提炼核心视觉超级数字锚点「{2}」。",
                    plan.IndustryName,
                    hasProductPhoto ? "已挂载产品实拍图" : "无产品实拍图，启动纯平面视觉撑场策略",
                    string.IsNullOrEmpty(plan.PrimaryKpiValue) ? "品牌字标主导" : (plan.PrimaryKpiValue + (string.IsNullOrEmpty(plan.PrimaryKpiLabel) ? "" : (" " + plan.PrimaryKpiLabel)))),
                string.Format("KPI={0} | Conf={1:0}%",
                    string.IsNullOrEmpty(plan.PrimaryKpiValue) ? "N/A" : plan.PrimaryKpiValue,
                    matched != null ? (matched.Confidence * 100.0) : 0.0)));

            // ==================== Step 2: 物理刀线形态诊断 ====================
            int subBoxCount = 0;
            DiagnoseDielineGeometry(dieline, plan, out subBoxCount);

            string geomDecision = FormatFormFactorZh(plan.FormFactor);
            List<string> geomFlags = new List<string>();
            if (plan.PromoteTopLidAsCoHero) geomFlags.Add("顶盖晋升共主展面");
            if (plan.HorizontalPanoramicSplit) geomFlags.Add("横向全景双栏构图");
            if (plan.EnableMailerBottomPoster) geomFlags.Add("飞机盒巨幅底面晋升风物大海报");
            if (plan.EnableSubBoxFlavorColorCoding) geomFlags.Add(string.Format("{0}只子盒一味一色矩阵", subBoxCount));
            if (geomFlags.Count == 0) geomFlags.Add("常规主展面比例协调");

            plan.Steps.Add(CreateStep(
                2,
                "Step 2 · 物理刀线形态与面积诊断",
                geomDecision + " · " + string.Join(" + ", geomFlags.ToArray()),
                string.Format("主展面物理尺寸 {0:0.#}×{1:0.#} mm（宽高比 {2:0.00}），物理字高底线：主标 ≥ {3:0.#} mm、正文 ≥ {4:0.#} mm。",
                    plan.PrimaryWidthMm, plan.PrimaryHeightMm, plan.PrimaryAspectRatio, plan.MinTitleHeightMm, plan.MinBodyHeightMm),
                string.Format("{0:0.#}×{1:0.#}mm (W/H={2:0.00})", plan.PrimaryWidthMm, plan.PrimaryHeightMm, plan.PrimaryAspectRatio)));

            // ==================== Step 3: 12 大商业构图拓扑与 6 大去套版方向决策 ====================
            plan.Topology = ResolveTopology(brief, profile, plan, lowText, lowPrompt, subBoxCount);
            plan.ResolvedLayoutDirection = ResolveLayoutDirection(brief, profile, plan, lowText, lowPrompt, subBoxCount);
            ApplyLayoutDirectionToTopology(plan, brief, subBoxCount);
            ApplyTopologyFeatureFlags(plan, profile, lowText);

            plan.Steps.Add(CreateStep(
                3,
                "Step 3 · 构图拓扑与去套版方向决策",
                FormatLayoutDirectionZh(plan.ResolvedLayoutDirection) + " / " + FormatTopologyZh(plan.Topology),
                BuildTopologyRationale(plan, profile),
                "Dir=" + plan.ResolvedLayoutDirection + " | Topo=" + TopologyToKey(plan.Topology)));

            // ==================== Step 4: 需求驱动动态底纹与品牌专色策略 ====================
            bool isColorLocked = (sys != null && sys.HasExplicitPromptColors)
                || (brief != null && !string.IsNullOrWhiteSpace(brief.PrimaryColorHex));
            bool colorCraftEnabled = (sys == null || sys.EnableColorCraft);

            ConfigureSubstrateAndPaletteStrategy(plan, brief, profile, sys, lowText, lowPrompt, isColorLocked, colorCraftEnabled);

            plan.Steps.Add(CreateStep(
                4,
                "Step 4 · 需求驱动动态底纹与色彩策略",
                string.Format("{0} + {1}（{2}）",
                    isColorLocked ? "严格锁守显式指定色" : (plan.UseFullBleedBrandGround ? "品牌专色实底" : "纯净特种纸实底"),
                    FormatTextureModeZh(plan.ResolvedTextureMode),
                    FormatPatternZh(plan.PatternKind)),
                isColorLocked
                    ? string.Format("检测到显式指定色，严格锁色并按需启用「{0}」（底纹={1}）。", FormatTextureModeZh(plan.ResolvedTextureMode), FormatPatternZh(plan.PatternKind))
                    : string.Format("由需求动态决策底面质感为「{0}」，主色 {1}，{2}。",
                        FormatTextureModeZh(plan.ResolvedTextureMode),
                        plan.ResolvedGroundOverride.IsEmpty ? "行业协调专色" : ColorToHex(plan.ResolvedGroundOverride),
                        plan.PatternKind == SubstratePatternKind.None
                            ? (plan.EnableSubtlePaperGrain ? "仅留轻柔自然纸纤维、零繁杂底纹" : "0 底纹纯平高级留白")
                            : string.Format("克制低对比暗纹 {0:0.#}% 绝不干扰文字", plan.PatternOpacity * 100.0f)),
                string.Format("Tex={0} | Pattern={1} ({2:0.#}%)", plan.ResolvedTextureMode, PatternToKey(plan.PatternKind), plan.PatternOpacity * 100.0f)));

            // ==================== Step 5: 8 大字组排印美术指导 ====================
            plan.TypoLockup = ResolveTypoLockup(plan, profile, lowText);

            plan.Steps.Add(CreateStep(
                5,
                "Step 5 · 8大字体排印美术指导",
                FormatTypoLockupZh(plan.TypoLockup),
                BuildTypoRationale(plan),
                "Typo=" + TypoLockupToKey(plan.TypoLockup)));

            // ==================== Step 6: 8 大主视觉撑场机制（根治无图空壳） ====================
            plan.HeroMechanism = ResolveHeroMechanism(plan, profile, hasProductPhoto);

            plan.Steps.Add(CreateStep(
                6,
                "Step 6 · 主视觉撑场机制（零空壳保证）",
                FormatHeroMechanismZh(plan.HeroMechanism),
                hasProductPhoto
                    ? "已检测到产品实拍图，以抠底实拍为主角，结合构图拓扑与底纹构建高对比棚拍舞台。"
                    : "无产品实拍图时严禁空置 PhotoStudio 展台，自动切换商业平面强视觉撑场机制确保首眼张力。",
                "Hero=" + HeroMechanismToKey(plan.HeroMechanism)));

            // ==================== Step 7: 360°跨面联动、N13一味一色与行业图标隔离 ====================
            ConfigureContinuityAndAntiDesert(plan, brief, profile, sys, lowText, subBoxCount);

            plan.Steps.Add(CreateStep(
                7,
                "Step 7 · 360°跨面反荒漠与合规图标隔离",
                FormatContinuityZh(plan.Continuity, plan.FormFactor),
                BuildContinuityRationale(plan, subBoxCount),
                string.Format("ForbiddenIcons={0} | SubRecipes={1}",
                    plan.ForbiddenFeatureIcons.Count,
                    plan.SubBoxRecipes.Count)));

            return plan;
        }

        /// <summary>
        /// 把 Plan 的品牌满底色决策安全同步到 ResolvedDesignSystem（严格尊重 sys.HasExplicitPromptColors 锁色！）。
        /// </summary>
        public static void ApplyPlanPaletteToSystem(DesignLogicPlan plan, ResolvedDesignSystem sys, double maxTacPercent)
        {
            if (plan == null || sys == null)
                return;

            double tacLimit = maxTacPercent > 0.0 ? maxTacPercent : 300.0;

            // ABSOLUTE IRON RULE: never overwrite explicit prompt colors (protects N13 #F5EFE3/#1B2A41/#C9A227!)
            if (sys.HasExplicitPromptColors)
            {
                PackagingAestheticEngine.AutoRepairSystemColors(sys, tacLimit);
                return;
            }

            if (!sys.EnableColorCraft)
            {
                PackagingAestheticEngine.AutoRepairSystemColors(sys, tacLimit);
                return;
            }

            bool applied = false;
            if (plan.UseFullBleedBrandGround)
            {
                if (!plan.ResolvedGroundOverride.IsEmpty)
                {
                    sys.Ground = plan.ResolvedGroundOverride;
                    applied = true;
                }
                if (!plan.ResolvedSecondaryOverride.IsEmpty)
                {
                    sys.Secondary = plan.ResolvedSecondaryOverride;
                    applied = true;
                }
                if (!plan.ResolvedAccentOverride.IsEmpty)
                {
                    sys.Accent = plan.ResolvedAccentOverride;
                    applied = true;
                }
            }

            if (applied)
            {
                RecomputeDerivedSystemTokens(sys);
            }

            PackagingAestheticEngine.AutoRepairSystemColors(sys, tacLimit);
        }

        /// <summary>生成多子盒（如 N13 6只子盒）「一味一色」和谐风味色码表。</summary>
        public static List<SubBoxColorRecipe> BuildFlavorSeriesRecipes(
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            IndustryDnaProfile profile,
            int count)
        {
            List<SubBoxColorRecipe> recipes = new List<SubBoxColorRecipe>();
            int safeCount = count > 0 ? count : 6;
            double maxTac = (profile != null && profile.MaxTacPercent > 0.0) ? profile.MaxTacPercent : 300.0;

            for (int i = 0; i < safeCount; i++)
            {
                FlavorSwatchSeed seed = CuratedFlavorSwatches[i % CuratedFlavorSwatches.Length];

                string tag = seed.DefaultTag;
                if (sys != null && sys.SubBoxItems != null && i < sys.SubBoxItems.Count
                    && sys.SubBoxItems[i] != null && !string.IsNullOrWhiteSpace(sys.SubBoxItems[i].Title))
                {
                    tag = sys.SubBoxItems[i].Title.Trim();
                }
                else if (profile != null && profile.SubBoxTitlePool != null && profile.SubBoxTitlePool.Length > 0)
                {
                    tag = profile.SubBoxTitlePool[i % profile.SubBoxTitlePool.Length];
                }

                Color ground = ParseHexOrFallback(seed.GroundHex, Color.FromArgb(255, 247, 238, 212));      // plugin-lint: allow-canvas-color
                Color frameAccent = ParseHexOrFallback(seed.AccentHex, Color.FromArgb(255, 200, 155, 60)); // plugin-lint: allow-canvas-color
                Color medallion = ParseHexOrFallback(seed.MedallionHex, frameAccent);
                Color rawInk = ParseHexOrFallback(seed.InkHex, Color.FromArgb(255, 34, 28, 22));           // plugin-lint: allow-canvas-color
                Color safeInk = PackagingAestheticEngine.EnsurePrintSafeContrast(rawInk, ground, 6.0, 75.0, maxTac);
                Color wallBand = ParseHexOrFallback(seed.WallHex, frameAccent);

                SubBoxColorRecipe recipe = new SubBoxColorRecipe();
                recipe.SubIndex1Based = i + 1;
                recipe.FlavorTag = tag;
                recipe.PanelGround = ground;
                recipe.FrameAccent = frameAccent;
                recipe.MedallionFill = medallion;
                recipe.TitleInk = safeInk;
                recipe.WallBandColor = wallBand;
                recipes.Add(recipe);
            }

            return recipes;
        }

        /// <summary>
        /// Render -> Pixel Critique -> Auto-Refine 闭环精修器（最多执行 2 轮）。
        /// 根据 EvaluateRenderedBitmap 发现的真实像素缺陷靶向升级拓扑参数、满底色、底纹密度、主视觉占比或副面布局。
        /// 返回 true 表示产生了有效升级。
        /// </summary>
        public static bool RefinePlanFromCritique(
            DesignLogicPlan plan,
            AestheticAuditReport pixelReport,
            ResolvedDesignSystem sys)
        {
            if (plan == null || pixelReport == null || pixelReport.CritiqueIssues == null || pixelReport.CritiqueIssues.Count == 0)
                return false;

            bool changed = false;
            bool colorLocked = sys != null && sys.HasExplicitPromptColors;
            bool allowCraftPattern = string.Equals(plan.ResolvedTextureMode, "craft_pattern", StringComparison.OrdinalIgnoreCase);
            bool allowPlaqueFrame = string.Equals(plan.ResolvedLayoutDirection, "luxury_plaque", StringComparison.OrdinalIgnoreCase);

            for (int i = 0; i < pixelReport.CritiqueIssues.Count; i++)
            {
                CritiqueIssue issue = pixelReport.CritiqueIssues[i];
                if (issue == null || string.IsNullOrEmpty(issue.Code))
                    continue;

                string code = issue.Code.ToUpperInvariant();

                if (code == "PX01_EMPTY_PRIMARY_SHELL" || code == "PX08_NO_PHOTO_EMPTY_STAGE")
                {
                    if (!plan.HasProductPhoto && plan.HeroMechanism == HeroMechanismKind.PhotoStudio)
                    {
                        plan.HeroMechanism = SelectNonPhotoHeroForTopology(plan.Topology);
                        plan.RefinementNotes.Add("切换无图空壳至 " + FormatHeroMechanismZh(plan.HeroMechanism));
                        changed = true;
                    }
                    float nextHero = ClampF(Math.Max(plan.HeroScaleBoost + 0.16f, 1.18f), 1.0f, 1.36f);
                    if (nextHero > plan.HeroScaleBoost + 0.01f)
                    {
                        plan.HeroScaleBoost = nextHero;
                        plan.RefinementNotes.Add(string.Format("主视觉缩放增强至 {0:0.00}×", plan.HeroScaleBoost));
                        changed = true;
                    }
                    float nextTitle = ClampF(Math.Max(plan.TitleScaleMultiplier + 0.12f, 1.14f), 1.0f, 1.30f);
                    if (nextTitle > plan.TitleScaleMultiplier + 0.01f)
                    {
                        plan.TitleScaleMultiplier = nextTitle;
                        changed = true;
                    }
                    if (allowCraftPattern && plan.PatternKind == SubstratePatternKind.None)
                    {
                        plan.PatternKind = DefaultPatternForTopology(plan.Topology);
                        plan.PatternOpacity = ClampF(Math.Max(plan.PatternOpacity, 0.075f), 0.06f, 0.09f);
                        changed = true;
                    }
                    if (allowPlaqueFrame && !plan.EnablePlaqueCardFrame)
                    {
                        plan.EnablePlaqueCardFrame = true;
                        changed = true;
                    }
                }
                else if (code == "PX02_LARGE_DEAD_VOID" || code == "PX03_IMBALANCED_MASS")
                {
                    float nextHero = ClampF(plan.HeroScaleBoost + 0.14f, 1.0f, 1.36f);
                    if (nextHero > plan.HeroScaleBoost + 0.01f)
                    {
                        plan.HeroScaleBoost = nextHero;
                        changed = true;
                    }
                    float nextTitle = ClampF(plan.TitleScaleMultiplier + 0.12f, 1.0f, 1.28f);
                    if (nextTitle > plan.TitleScaleMultiplier + 0.01f)
                    {
                        plan.TitleScaleMultiplier = nextTitle;
                        changed = true;
                    }
                    if (allowPlaqueFrame && !plan.EnablePlaqueCardFrame)
                    {
                        plan.EnablePlaqueCardFrame = true;
                        changed = true;
                    }
                    else if (string.Equals(plan.ResolvedLayoutDirection, "color_block_360", StringComparison.OrdinalIgnoreCase) && !plan.EnableDiagonalColorSplit)
                    {
                        plan.EnableDiagonalColorSplit = true;
                        changed = true;
                    }
                    if (changed)
                        plan.RefinementNotes.Add("针对空洞/失衡增强字标比例与主视觉均衡度");
                }
                else if (code == "PX04_TEXT_EDGE_CLIP")
                {
                    if (plan.TitleScaleMultiplier > 1.02f)
                    {
                        plan.TitleScaleMultiplier = Math.Max(0.96f, plan.TitleScaleMultiplier - 0.08f);
                        changed = true;
                    }
                    if (plan.SpecScaleMultiplier > 1.02f)
                    {
                        plan.SpecScaleMultiplier = Math.Max(0.96f, plan.SpecScaleMultiplier - 0.06f);
                        changed = true;
                    }
                    if (changed)
                        plan.RefinementNotes.Add("收敛文字边缘安全内缩避免刀线裁切");
                }
                else if (code == "PX05_TINY_PHYSICAL_TYPE")
                {
                    float nextTitle = ClampF(plan.TitleScaleMultiplier + 0.14f, 1.0f, 1.32f);
                    float nextSpec = ClampF(plan.SpecScaleMultiplier + 0.12f, 1.0f, 1.24f);
                    if (nextTitle > plan.TitleScaleMultiplier + 0.01f)
                    {
                        plan.TitleScaleMultiplier = nextTitle;
                        changed = true;
                    }
                    if (nextSpec > plan.SpecScaleMultiplier + 0.01f)
                    {
                        plan.SpecScaleMultiplier = nextSpec;
                        changed = true;
                    }
                    if (changed)
                        plan.RefinementNotes.Add(string.Format("提升物理字高倍率至 标题{0:0.00}× / 规格{1:0.00}×", plan.TitleScaleMultiplier, plan.SpecScaleMultiplier));
                }
                else if (code == "PX06_SECONDARY_FACE_DESERT")
                {
                    if (!plan.BoostSecondaryFaceDensity)
                    {
                        plan.BoostSecondaryFaceDensity = true;
                        changed = true;
                    }
                    string zk = (issue.ZoneKey ?? "").ToLowerInvariant();
                    if ((zk.IndexOf("top", StringComparison.Ordinal) >= 0 || issue.SuggestedAction == "PROMOTE_TOP_LID_COHERO") && !plan.PromoteTopLidAsCoHero)
                    {
                        plan.PromoteTopLidAsCoHero = true;
                        changed = true;
                    }
                    if ((zk.IndexOf("bottom", StringComparison.Ordinal) >= 0 || issue.SuggestedAction == "ENABLE_MAILER_BOTTOM_POSTER") && !plan.EnableMailerBottomPoster)
                    {
                        plan.EnableMailerBottomPoster = true;
                        changed = true;
                    }
                    if (changed)
                        plan.RefinementNotes.Add("强化副面信息密度（区域：" + (string.IsNullOrEmpty(issue.ZoneKey) ? "副面" : issue.ZoneKey) + "）");
                }
                else if (code == "PX07_SUBBOX_MONOTONY")
                {
                    if (!plan.EnableSubBoxFlavorColorCoding)
                    {
                        plan.EnableSubBoxFlavorColorCoding = true;
                        changed = true;
                    }
                    plan.Continuity = PanelContinuityKind.SubBoxFlavorColorCode;
                    if (plan.SubBoxRecipes == null || plan.SubBoxRecipes.Count < 6)
                    {
                        plan.SubBoxRecipes = BuildFlavorSeriesRecipes(null, sys, PackagingIndustryCatalog.GetById(plan.IndustryId), 6);
                        changed = true;
                    }
                    if (changed)
                        plan.RefinementNotes.Add("开启多子盒「一味一色」独立风味色码矩阵");
                }
                else if (code == "PX09_INDUSTRY_MOTIF_MISMATCH")
                {
                    if (plan.ForbiddenFeatureIcons.Add("eco_leaf"))
                        changed = true;
                    if (string.Equals(plan.IndustryId, "I05", StringComparison.OrdinalIgnoreCase) && plan.Topology != LayoutTopologyKind.ApothecaryLabelGrid)
                    {
                        plan.Topology = LayoutTopologyKind.ApothecaryLabelGrid;
                        plan.EnableApothecarySpecTable = true;
                        plan.HeroMechanism = HeroMechanismKind.DataInfographicSpec;
                        changed = true;
                    }
                    if (changed)
                        plan.RefinementNotes.Add("隔离错配行业微图标/母题并校准行业拓扑");
                }
                else if (code == "PX10_LOW_VISUAL_LAYERING")
                {
                    if (!colorLocked && !plan.UseFullBleedBrandGround && allowPlaqueFrame)
                    {
                        plan.UseFullBleedBrandGround = true;
                        if (plan.ResolvedGroundOverride.IsEmpty)
                            AssignDefaultBrandFullBleedOverride(plan, PackagingIndustryCatalog.GetById(plan.IndustryId));
                        changed = true;
                    }
                    if (allowCraftPattern && plan.PatternKind == SubstratePatternKind.None)
                    {
                        plan.PatternKind = DefaultPatternForTopology(plan.Topology);
                        plan.PatternOpacity = ClampF(Math.Max(plan.PatternOpacity, 0.075f), 0.06f, 0.09f);
                        changed = true;
                    }
                    if (!plan.HasProductPhoto && plan.HeroMechanism == HeroMechanismKind.PhotoStudio)
                    {
                        plan.HeroMechanism = SelectNonPhotoHeroForTopology(plan.Topology);
                        changed = true;
                    }
                    if (changed)
                        plan.RefinementNotes.Add("针对视觉层次优化主视觉比例与色彩对比");
                }
            }

            return changed;
        }

        // ==================== Snake_Case Key Parsers ====================

        public static LayoutTopologyKind ParseTopologyKey(string key, LayoutTopologyKind fallback)
        {
            string k = NormalizeKey(key);
            if (k == "swiss_poster_grid") return LayoutTopologyKind.SwissPosterGrid;
            if (k == "apothecary_label_grid") return LayoutTopologyKind.ApothecaryLabelGrid;
            if (k == "split_color_poster") return LayoutTopologyKind.SplitColorPoster;
            if (k == "oriental_scroll_plaque") return LayoutTopologyKind.OrientalScrollPlaque;
            if (k == "monogram_pattern_frame") return LayoutTopologyKind.MonogramPatternFrame;
            if (k == "cyber_tech_blueprint") return LayoutTopologyKind.CyberTechBlueprint;
            if (k == "craft_stamp_woodcut") return LayoutTopologyKind.CraftStampWoodcut;
            if (k == "editorial_bleed_type") return LayoutTopologyKind.EditorialBleedType;
            if (k == "flavor_series_matrix") return LayoutTopologyKind.FlavorSeriesMatrix;
            if (k == "quiet_luxury_emboss") return LayoutTopologyKind.QuietLuxuryEmboss;
            if (k == "bauhaus_modular_poster") return LayoutTopologyKind.BauhausModularPoster;
            if (k == "window_cutout_theater") return LayoutTopologyKind.WindowCutoutTheater;
            return fallback;
        }

        public static TypoLockupKind ParseTypoLockupKey(string key, TypoLockupKind fallback)
        {
            string k = NormalizeKey(key);
            if (k == "oversized_display_bleed") return TypoLockupKind.OversizedDisplayBleed;
            if (k == "vertical_cjk_seal") return TypoLockupKind.VerticalCjkSeal;
            if (k == "condensed_allcaps_tracked") return TypoLockupKind.CondensedAllCapsTracked;
            if (k == "serif_contrast_editorial") return TypoLockupKind.SerifContrastEditorial;
            if (k == "tabular_mono_data") return TypoLockupKind.TabularMonoData;
            if (k == "calligraphy_badge") return TypoLockupKind.CalligraphyBadge;
            if (k == "giant_numeral_anchor") return TypoLockupKind.GiantNumeralAnchor;
            if (k == "stacked_bilingual_block") return TypoLockupKind.StackedBilingualBlock;
            return fallback;
        }

        public static HeroMechanismKind ParseHeroMechanismKey(string key, HeroMechanismKind fallback)
        {
            string k = NormalizeKey(key);
            if (k == "photo_studio") return HeroMechanismKind.PhotoStudio;
            if (k == "bespoke_illustration") return HeroMechanismKind.BespokeIllustration;
            if (k == "guilloche_pattern") return HeroMechanismKind.GuillochePattern;
            if (k == "super_typography") return HeroMechanismKind.SuperTypography;
            if (k == "color_block_geometry") return HeroMechanismKind.ColorBlockGeometry;
            if (k == "data_infographic_spec") return HeroMechanismKind.DataInfographicSpec;
            if (k == "monogram_emblem") return HeroMechanismKind.MonogramEmblem;
            if (k == "material_texture_emboss") return HeroMechanismKind.MaterialTextureEmboss;
            return fallback;
        }

        public static PanelContinuityKind ParseContinuityKey(string key, PanelContinuityKind fallback)
        {
            string k = NormalizeKey(key);
            if (k == "wrap_band_360") return PanelContinuityKind.WrapBand360;
            if (k == "bleed_edge_type") return PanelContinuityKind.BleedEdgeType;
            if (k == "inner_lid_story") return PanelContinuityKind.InnerLidStory;
            if (k == "subbox_flavor_color_code") return PanelContinuityKind.SubBoxFlavorColorCode;
            if (k == "spine_index_code") return PanelContinuityKind.SpineIndexCode;
            if (k == "framed_back_spec") return PanelContinuityKind.FramedBackSpec;
            if (k == "diecut_sleeve_reveal") return PanelContinuityKind.DiecutSleeveReveal;
            return fallback;
        }

        public static SubstratePatternKind ParsePatternKey(string key, SubstratePatternKind fallback)
        {
            string k = NormalizeKey(key);
            if (k == "none") return SubstratePatternKind.None;
            if (k == "guilloche_fine") return SubstratePatternKind.GuillocheFine;
            if (k == "song_ice_crackle") return SubstratePatternKind.SongIceCrackle;
            if (k == "carbon_twill_45") return SubstratePatternKind.CarbonTwill45;
            if (k == "swiss_dot_matrix") return SubstratePatternKind.SwissDotMatrix;
            if (k == "copper_etch_grid") return SubstratePatternKind.CopperEtchGrid;
            if (k == "rice_paper_cloud_silk") return SubstratePatternKind.RicePaperCloudSilk;
            if (k == "topographic_contour") return SubstratePatternKind.TopographicContour;
            if (k == "monogram_diamond_lattice") return SubstratePatternKind.MonogramDiamondLattice;
            return fallback;
        }

        /// <summary>生成适合 UI 展示的 7 步逻辑链摘要文本（供 ToolTip / 设计依据抽屉显示）。</summary>
        public static string FormatLogicSummaryText(DesignLogicPlan plan)
        {
            if (plan == null)
                return "";

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("V3 设计总监逻辑链 · {0} {1} | 拓扑：{2}",
                plan.IndustryId, plan.IndustryName, FormatTopologyZh(plan.Topology));
            if (plan.RefinementRound > 0)
                sb.AppendFormat(" | 自动精修 R{0}", plan.RefinementRound);
            sb.AppendLine();

            if (plan.Steps != null)
            {
                for (int i = 0; i < plan.Steps.Count; i++)
                {
                    DesignDecisionStep step = plan.Steps[i];
                    if (step == null) continue;
                    sb.AppendFormat("{0}. {1}：{2}", step.StepIndex, step.StageName, step.Decision);
                    if (!string.IsNullOrEmpty(step.KeyMetrics))
                        sb.AppendFormat(" [{0}]", step.KeyMetrics);
                    sb.AppendLine();
                }
            }

            if (plan.RefinementNotes != null && plan.RefinementNotes.Count > 0)
            {
                sb.Append("自动精修记录：");
                sb.Append(string.Join("；", plan.RefinementNotes.ToArray()));
            }

            return sb.ToString().TrimEnd();
        }

        // ==================== Step 1 Helpers: Positioning & Super-Numeral KPIs ====================

        private static string BuildCombinedBriefText(PackagingBrief brief)
        {
            if (brief == null)
                return "";
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(brief.ProductName)) sb.Append(brief.ProductName).Append(' ');
            if (!string.IsNullOrWhiteSpace(brief.Tagline)) sb.Append(brief.Tagline).Append(' ');
            if (!string.IsNullOrWhiteSpace(brief.SellingPoints)) sb.Append(brief.SellingPoints).Append(' ');
            if (!string.IsNullOrWhiteSpace(brief.SpecSummary)) sb.Append(brief.SpecSummary).Append(' ');
            if (!string.IsNullOrWhiteSpace(brief.CustomPrompt)) sb.Append(brief.CustomPrompt).Append(' ');
            if (!string.IsNullOrWhiteSpace(brief.BrandName)) sb.Append(brief.BrandName).Append(' ');
            if (!string.IsNullOrWhiteSpace(brief.ModelCode)) sb.Append(brief.ModelCode);
            return sb.ToString();
        }

        private static string ResolvePriceTier(string lowText, IndustryDnaProfile profile)
        {
            if (ContainsAny(lowText, "限量", "联名", "藏品", "典藏版", "编号限量", "collectible", "limited edition"))
                return "collectible";
            if (ContainsAny(lowText, "高定", "静奢", "钻戒", "铂金", "pt950", "珠宝", "腕表", "大师", "奢华", "atelier", "haute", "luxury", "bespoke"))
                return "luxury";
            if (ContainsAny(lowText, "院线", "旗舰", "单品", "碳纤", "专业", "古树", "明前", "特级", "头采", "精品", "pro", "flagship", "clinical", "single origin"))
                return "premium";
            if (ContainsAny(lowText, "平价", "实惠", "量贩", "家庭装", "value", "mass"))
                return "mass";

            if (profile != null && !string.IsNullOrWhiteSpace(profile.DefaultPriceTier))
                return profile.DefaultPriceTier.Trim().ToLowerInvariant();
            return "premium";
        }

        private static string ResolveChannel(string lowText, DielineDesignSnapshot dieline)
        {
            string boxCode = dieline != null ? (dieline.BoxCode ?? "").Trim().ToUpperInvariant() : "";
            if (MailerBoxCodeRegex.IsMatch(boxCode) || ContainsAny(lowText, "飞机盒", "电商", "开箱", "订阅", "dtc", "unboxing", "mailer"))
                return "dtc_unboxing";
            if (ContainsAny(lowText, "礼盒", "伴手礼", "茶礼", "月饼", "首饰", "钻戒", "喜糖", "节庆", "gift", "hamper")
                || boxCode == "HX39" || boxCode == "N13")
                return "boutique_gift";
            return "retail_shelf";
        }

        private static void ExtractSuperNumeralKpis(PackagingBrief brief, IndustryDnaProfile profile, DesignLogicPlan plan)
        {
            string raw = "";
            if (brief != null)
            {
                raw = (brief.ProductName ?? "") + " | "
                    + (brief.SellingPoints ?? "") + " | "
                    + (brief.Tagline ?? "") + " | "
                    + (brief.SpecSummary ?? "") + " | "
                    + (brief.CustomPrompt ?? "");
            }

            // Strip hex colors and mm box dimension triples so they never masquerade as KPIs
            string cleaned = StripHexRegex.Replace(raw, " ");
            cleaned = StripDimsRegex.Replace(cleaned, " ");
            string low = cleaned.ToLowerInvariant();

            List<KpiCandidate> candidates = new List<KpiCandidate>();

            // 1. Clinical active ingredient + percentage (e.g. "B5 5%", "5% 泛醇 B5")
            Match mActive = ActiveIngredientPairRegex.Match(cleaned);
            if (mActive.Success)
            {
                string code = !string.IsNullOrEmpty(mActive.Groups["code1"].Value)
                    ? mActive.Groups["code1"].Value.ToUpperInvariant()
                    : mActive.Groups["code2"].Value.ToUpperInvariant();
                string pct = !string.IsNullOrEmpty(mActive.Groups["pct1"].Value)
                    ? mActive.Groups["pct1"].Value.Replace(" ", "")
                    : mActive.Groups["pct2"].Value.Replace(" ", "");
                AddKpiCandidate(candidates, code + " " + pct, GuessClinicalLabel(code, low), 100);
            }
            else if (ContainsAny(low, "b5", "泛醇") && PercentMetricRegex.IsMatch(cleaned))
            {
                Match pm = PercentMetricRegex.Match(cleaned);
                AddKpiCandidate(candidates, "B5 " + pm.Groups[1].Value + "%", "泛醇修护", 98);
            }

            Match mSpf = SpfRegex.Match(cleaned);
            if (mSpf.Success)
                AddKpiCandidate(candidates, mSpf.Value.ToUpperInvariant().Replace(" ", ""), "高倍防晒", 94);

            // 2. Precious metal & carat (e.g. Pt950 / 0.80 ct)
            Match mMetal = PreciousMetalRegex.Match(cleaned);
            if (mMetal.Success)
                AddKpiCandidate(candidates, mMetal.Groups[1].Value.Replace(" ", ""), "贵金属印记", 97);

            Match mCt = CaratRegex.Match(cleaned);
            if (mCt.Success)
                AddKpiCandidate(candidates, mCt.Groups[1].Value + " ct", "天然钻切", 95);

            // 3. Esports / Peripheral telemetry (49 g / 8000 Hz / 30K DPI / PAW3950)
            bool isFoodOrBeauty = IsFoodOrCosmeticIndustry(plan.IndustryId);
            Match mHz = PollingHzRegex.Match(cleaned);
            if (mHz.Success)
                AddKpiCandidate(candidates, mHz.Groups[1].Value + " Hz", "原生回报率", 95);

            Match mDpi = DpiRegex.Match(cleaned);
            if (mDpi.Success)
                AddKpiCandidate(candidates, mDpi.Groups[1].Value.Replace(" ", "").ToUpperInvariant() + " DPI", "光学引擎", 91);

            Match mSensor = SensorCodeRegex.Match(cleaned);
            if (mSensor.Success)
                AddKpiCandidate(candidates, mSensor.Groups[1].Value.Replace(" ", "").ToUpperInvariant(), "旗舰传感器", 89);

            if (!isFoodOrBeauty)
            {
                Match mWt = LightWeightGramRegex.Match(cleaned);
                if (mWt.Success)
                {
                    double gv;
                    if (double.TryParse(mWt.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out gv) && gv >= 20.0 && gv <= 95.0)
                        AddKpiCandidate(candidates, mWt.Groups[1].Value + " g", ContainsAny(low, "碳纤", "carbon") ? "锻造碳纤" : "超轻机身", 96);
                }
            }

            // 4. Audio ANC & battery (48 dB / 38 h)
            Match mDb = DecibelRegex.Match(cleaned);
            if (mDb.Success)
                AddKpiCandidate(candidates, mDb.Groups[1].Value + " dB", (ContainsAny(low, "降噪") || AudioTokenRegex.IsMatch(low)) ? "主动降噪" : "声学动态", 96);

            // 4b. Wine / Champagne / Spirits Vintage Year & ABV (e.g. "2018 VINTAGE", "12.5% vol")
            bool isWineOrSpirits = plan.IndustryId == "I41" || plan.IndustryId == "I11" || plan.IndustryId == "I42"
                || ContainsAny(low, "香槟", "葡萄酒", "白中白", "勃艮第", "干红", "干白", "威士忌", "清酒", "champagne", "vintage", "blanc de blancs", "burgundy", "bordeaux");
            if (isWineOrSpirits)
            {
                Match mYear = VintageYearRegex.Match(cleaned);
                if (mYear.Success)
                {
                    int yr;
                    if (int.TryParse(mYear.Groups[1].Value, out yr) && yr >= 1950 && yr <= 2030)
                        AddKpiCandidate(candidates, yr.ToString(CultureInfo.InvariantCulture), "年份典藏", 97);
                }
                Match mAbv = AlcoholVolRegex.Match(cleaned);
                if (mAbv.Success)
                    AddKpiCandidate(candidates, mAbv.Groups[1].Value + "% vol", "酒精度", 94);
            }

            // 5. Coffee altitude (2050 m)
            Match mAlt = AltitudeRegex.Match(cleaned);
            if (mAlt.Success)
            {
                int meters;
                if (int.TryParse(mAlt.Groups[1].Value, out meters) && meters >= 600 && meters <= 4500)
                    AddKpiCandidate(candidates, meters.ToString(CultureInfo.InvariantCulture) + " m", "高海拔产区", 96);
            }

            // 6. Gourmet oil / purity percentage & cold-press temperature (83.2% / 60 °C)
            MatchCollection pctMatches = PercentMetricRegex.Matches(cleaned);
            for (int i = 0; i < pctMatches.Count; i++)
            {
                string val = pctMatches[i].Groups[1].Value + "%";
                string ctx = ExtractNeighborhood(cleaned, pctMatches[i].Index, 14).ToLowerInvariant();
                string lbl = "核心含量";
                int prio = 84;
                if (ContainsAny(ctx, "油酸", "oleic")) { lbl = "单不饱和油酸"; prio = 95; }
                else if (ContainsAny(ctx, "泛醇", "b5", "烟酰胺", "玻尿酸", "活性")) { lbl = "核心活性浓度"; prio = 92; }
                else if (ContainsAny(ctx, "可可", "cocoa")) { lbl = "纯可可脂"; prio = 90; }
                else if (ContainsAny(ctx, "vol", "abv", "酒精度")) { val = pctMatches[i].Groups[1].Value + "% vol"; lbl = "酒精度"; prio = 93; }
                else if (ContainsAny(ctx, "arabica", "阿拉比卡")) { lbl = "阿拉比卡豆"; prio = 88; }
                AddKpiCandidate(candidates, val, lbl, prio);
            }

            // Only extract °C when explicitly tied to cold-press / precision thermal engineering (NEVER wine serving temp!)
            MatchCollection tempMatches = TempColdPressRegex.Matches(cleaned);
            for (int i = 0; i < tempMatches.Count; i++)
            {
                string tCtx = ExtractNeighborhood(cleaned, tempMatches[i].Index, 18).ToLowerInvariant();
                if (ContainsAny(tCtx, "适饮", "饮用", "冰镇", "冷藏", "储存", "保存", "serving", "serve"))
                    continue;
                if (ContainsAny(tCtx, "冷压", "初榨", "低温", "恒温", "控温", "萃取", "cold press", "cold-press")
                    || ContainsAny(low, "冷压", "低温初榨", "恒温控温"))
                {
                    string tLbl = ContainsAny(tCtx, "冷压", "初榨", "低温") ? "物理冷压" : "精控温区";
                    AddKpiCandidate(candidates, tempMatches[i].Groups[1].Value + " °C", tLbl, 90);
                    break;
                }
            }

            // 7. Battery hours & Wattage
            Match mHr = HoursBatteryRegex.Match(cleaned);
            if (mHr.Success)
                AddKpiCandidate(candidates, mHr.Groups[1].Value + " h", "综合续航", 82);

            Match mW = WattPowerRegex.Match(cleaned);
            if (mW.Success)
                AddKpiCandidate(candidates, mW.Groups[1].Value + " W", "氮化镓快充", 88);

            // 8. Volume / count fallback
            Match mVol = VolumeRegex.Match(cleaned);
            if (mVol.Success)
            {
                string unit = mVol.Groups[2].Value;
                if (string.Equals(unit, "ml", StringComparison.OrdinalIgnoreCase)) unit = "mL";
                AddKpiCandidate(candidates, mVol.Groups[1].Value + " " + unit, "净含量", isWineOrSpirits ? 82 : 60);
            }

            candidates.Sort(CompareKpiCandidatesDesc);

            if (candidates.Count > 0)
            {
                plan.PrimaryKpiValue = candidates[0].Value;
                plan.PrimaryKpiLabel = candidates[0].Label;
            }
            if (candidates.Count > 1)
            {
                plan.SecondaryKpiValue = candidates[1].Value;
                plan.SecondaryKpiLabel = candidates[1].Label;
            }
            else if (candidates.Count == 0)
            {
                AssignFallbackKpiByIndustry(plan, brief);
            }
        }

        private static void AddKpiCandidate(List<KpiCandidate> list, string value, string label, int priority)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            string norm = value.Trim();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Value, norm, StringComparison.OrdinalIgnoreCase)
                    || list[i].Value.IndexOf(norm, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (priority > list[i].Priority)
                    {
                        list[i].Priority = priority;
                        list[i].Label = label;
                    }
                    return;
                }
            }
            KpiCandidate c = new KpiCandidate();
            c.Value = norm;
            c.Label = label ?? "";
            c.Priority = priority;
            list.Add(c);
        }

        private static int CompareKpiCandidatesDesc(KpiCandidate a, KpiCandidate b)
        {
            return b.Priority.CompareTo(a.Priority);
        }

        private static string GuessClinicalLabel(string code, string low)
        {
            if (code == "B5" || ContainsAny(low, "泛醇")) return "泛醇修护";
            if (code == "B3" || ContainsAny(low, "烟酰胺")) return "烟酰胺焕亮";
            if (code == "VC") return "精纯维C";
            if (code == "AHA" || code == "BHA") return "临床酸焕肤";
            return "院线活性";
        }

        private static void AssignFallbackKpiByIndustry(DesignLogicPlan plan, PackagingBrief brief)
        {
            string id = plan.IndustryId ?? "";
            if (id == "I09") { plan.PrimaryKpiValue = "明前头采"; plan.PrimaryKpiLabel = "核心产区"; }
            else if (id == "I13") { plan.PrimaryKpiValue = "6 枚典藏"; plan.PrimaryKpiLabel = "宋韵礼叙"; }
            else if (id == "I20") { plan.PrimaryKpiValue = "Pt950"; plan.PrimaryKpiLabel = "高定典藏"; }
            else if (id == "I10") { plan.PrimaryKpiValue = "SINGLE ORIGIN"; plan.PrimaryKpiLabel = "单一产区"; }
            else if (brief != null && !string.IsNullOrWhiteSpace(brief.ModelCode))
            {
                plan.PrimaryKpiValue = brief.ModelCode.Trim();
                plan.PrimaryKpiLabel = "EDITION";
            }
        }

        // ==================== Step 2 Helpers: Dieline Geometry Diagnosis ====================

        private static void DiagnoseDielineGeometry(DielineDesignSnapshot dieline, DesignLogicPlan plan, out int subBoxCount)
        {
            subBoxCount = 0;
            double primaryW = (dieline != null && dieline.LengthMm > 1.0) ? dieline.LengthMm : 100.0;
            double primaryH = (dieline != null && dieline.HeightMm > 1.0) ? dieline.HeightMm : 120.0;

            DielinePanelZone frontZone = null;
            DielinePanelZone lidZone = null;
            DielinePanelZone topZone = null;
            DielinePanelZone bottomZone = null;
            DielinePanelZone backZone = null;
            DielinePanelZone baseZone = null;
            DielinePanelZone spineZone = null;
            DielinePanelZone largestZone = null;

            if (dieline != null && dieline.PanelZones != null)
            {
                for (int i = 0; i < dieline.PanelZones.Count; i++)
                {
                    DielinePanelZone z = dieline.PanelZones[i];
                    if (z == null || z.WidthMm <= 1.0 || z.HeightMm <= 1.0)
                        continue;

                    string role = (z.Role ?? "").Trim().ToLowerInvariant();
                    string key = (z.Key ?? "").Trim().ToLowerInvariant();

                    if (role == "front" || key == "front")
                    {
                        if (frontZone == null || (z.WidthMm * z.HeightMm) > (frontZone.WidthMm * frontZone.HeightMm))
                            frontZone = z;
                    }
                    else if (role == "lid" || key == "lid_main")
                    {
                        if (lidZone == null || (z.WidthMm * z.HeightMm) > (lidZone.WidthMm * lidZone.HeightMm))
                            lidZone = z;
                    }
                    else if (role == "top" || key == "top")
                    {
                        if (topZone == null || (z.WidthMm * z.HeightMm) > (topZone.WidthMm * topZone.HeightMm))
                            topZone = z;
                    }
                    else if (role == "bottom" || key == "bottom")
                    {
                        if (bottomZone == null || (z.WidthMm * z.HeightMm) > (bottomZone.WidthMm * bottomZone.HeightMm))
                            bottomZone = z;
                    }
                    else if (role == "back" || key == "back")
                    {
                        if (backZone == null || (z.WidthMm * z.HeightMm) > (backZone.WidthMm * backZone.HeightMm))
                            backZone = z;
                    }
                    else if (role == "base" || key == "base_main")
                    {
                        if (baseZone == null || (z.WidthMm * z.HeightMm) > (baseZone.WidthMm * baseZone.HeightMm))
                            baseZone = z;
                    }
                    else if (role == "spine")
                    {
                        spineZone = z;
                    }
                    else if (role == "sub_box")
                    {
                        subBoxCount++;
                    }

                    if (largestZone == null || (z.WidthMm * z.HeightMm) > (largestZone.WidthMm * largestZone.HeightMm))
                        largestZone = z;
                }
            }

            DielinePanelZone primary = frontZone ?? lidZone ?? largestZone;
            if (primary != null)
            {
                primaryW = primary.WidthMm;
                primaryH = primary.HeightMm;
            }

            plan.PrimaryWidthMm = Math.Round(primaryW, 1);
            plan.PrimaryHeightMm = Math.Round(primaryH, 1);
            plan.PrimaryAspectRatio = primaryH > 0.1 ? Math.Round(primaryW / primaryH, 3) : 1.0;

            double minSide = Math.Min(primaryW, primaryH);
            plan.MinTitleHeightMm = minSide < 52.0 ? 3.5 : 5.0;
            plan.MinBodyHeightMm = minSide < 52.0 ? 1.4 : 1.8;

            double frontArea = frontZone != null ? (frontZone.WidthMm * frontZone.HeightMm) : (primaryW * primaryH);
            double topArea = topZone != null ? (topZone.WidthMm * topZone.HeightMm) : 0.0;
            double bottomArea = bottomZone != null ? (bottomZone.WidthMm * bottomZone.HeightMm) : 0.0;

            string boxCode = dieline != null ? (dieline.BoxCode ?? "").Trim().ToUpperInvariant() : "";
            string styleFamily = dieline != null ? (dieline.StyleFamily ?? "").Trim().ToLowerInvariant() : "";

            bool isMailer = MailerBoxCodeRegex.IsMatch(boxCode)
                || styleFamily.IndexOf("mailer", StringComparison.Ordinal) >= 0
                || styleFamily.IndexOf("飞机盒", StringComparison.Ordinal) >= 0
                || (frontZone != null && bottomZone != null && lidZone == null && topZone == null
                    && bottomArea >= 0.85 * frontArea
                    && backZone != null && backZone.HeightMm < frontZone.HeightMm * 0.65);

            bool isFlatShallowTuck = frontZone != null && topZone != null
                && frontArea > 1.0 && topArea >= 1.35 * frontArea;

            if (subBoxCount >= 2)
            {
                plan.FormFactor = BoxFormFactorKind.NestedMultiSubBox;
                plan.EnableSubBoxFlavorColorCoding = true;
                plan.BoostSecondaryFaceDensity = true;
            }
            else if (isMailer)
            {
                plan.FormFactor = BoxFormFactorKind.CorrugatedMailer;
                plan.EnableMailerBottomPoster = true;
                plan.BoostSecondaryFaceDensity = true;
            }
            else if (isFlatShallowTuck)
            {
                plan.FormFactor = BoxFormFactorKind.FlatShallowTuck;
                plan.PromoteTopLidAsCoHero = true;
                plan.HorizontalPanoramicSplit = true;
                plan.BoostSecondaryFaceDensity = true;
            }
            else if (lidZone != null && baseZone != null || boxCode == "HX39" || styleFamily.IndexOf("rigid", StringComparison.Ordinal) >= 0 || styleFamily.IndexOf("天地盖", StringComparison.Ordinal) >= 0)
            {
                plan.FormFactor = BoxFormFactorKind.RigidLidBase;
            }
            else if (spineZone != null || styleFamily.IndexOf("book", StringComparison.Ordinal) >= 0 || styleFamily.IndexOf("drawer", StringComparison.Ordinal) >= 0 || styleFamily.IndexOf("书型", StringComparison.Ordinal) >= 0 || styleFamily.IndexOf("抽屉", StringComparison.Ordinal) >= 0)
            {
                plan.FormFactor = BoxFormFactorKind.BookOrDrawer;
            }
            else if (plan.PrimaryAspectRatio >= 1.55)
            {
                plan.FormFactor = BoxFormFactorKind.WidePanoramic;
                plan.HorizontalPanoramicSplit = true;
            }
            else if (plan.PrimaryAspectRatio < 0.72)
            {
                plan.FormFactor = BoxFormFactorKind.TallSlender;
            }
            else
            {
                plan.FormFactor = BoxFormFactorKind.StandardPortrait;
            }

            if (plan.PrimaryAspectRatio >= 1.55)
                plan.HorizontalPanoramicSplit = true;
        }

        // ==================== Step 3 Helpers: 12-Topology Decision ====================

        private static LayoutTopologyKind ResolveTopology(
            PackagingBrief brief,
            IndustryDnaProfile profile,
            DesignLogicPlan plan,
            string lowText,
            string lowPrompt,
            int subBoxCount)
        {
            LayoutTopologyKind fallbackById = DefaultTopologyForIndustryId(plan.IndustryId);
            LayoutTopologyKind baseTopo = ParseTopologyKey(profile != null ? profile.PreferredTopologyKey : "", fallbackById);

            // Multi sub-box gift sets (e.g. N13 6-piece mooncake / chocolates) always use FlavorSeriesMatrix
            if (plan.FormFactor == BoxFormFactorKind.NestedMultiSubBox || subBoxCount >= 2)
                return LayoutTopologyKind.FlavorSeriesMatrix;

            // Respect explicit non-prompt-driven user template choice
            string rawLayout = brief != null ? (brief.LayoutTemplateKey ?? "").Trim().ToLowerInvariant() : "";
            if (!PackagingPresets.IsPromptDriven(rawLayout))
            {
                if (rawLayout == "cyber_esports" || rawLayout == "gaming_cyber")
                    return LayoutTopologyKind.CyberTechBlueprint;
                if (rawLayout == "neo_chinese_luxury" || rawLayout == "fresh_guochao")
                    return LayoutTopologyKind.OrientalScrollPlaque;
                if (rawLayout == "bauhaus_pop" || rawLayout == "vibrant_pop")
                    return LayoutTopologyKind.BauhausModularPoster;
                if (rawLayout == "craft_organic" || rawLayout == "eco_kraft")
                    return LayoutTopologyKind.CraftStampWoodcut;
                if (rawLayout == "editorial_beauty" || rawLayout == "matte_luxury")
                    return IsClinicalSkincareCue(plan.IndustryId, lowText) ? LayoutTopologyKind.ApothecaryLabelGrid : LayoutTopologyKind.MonogramPatternFrame;
                if (rawLayout == "swiss_flagship" || rawLayout == "swiss_minimal" || rawLayout == "industrial_grid" || rawLayout == "modern_tech")
                    return LayoutTopologyKind.SwissPosterGrid;
            }

            // Hard commercial-truth overrides preventing cross-industry motif collisions
            if (IsClinicalSkincareCue(plan.IndustryId, lowText))
                return LayoutTopologyKind.ApothecaryLabelGrid;

            if (plan.IndustryId == "I20" || plan.IndustryId == "I41"
                || ContainsAny(lowText, "钻戒", "铂金", "珠宝", "腕表", "首饰", "pt950", "jewelry", "diamond", "香槟", "白中白", "葡萄酒", "champagne", "blanc de blancs"))
            {
                if (plan.IndustryId != "I41" && ContainsAny(lowPrompt, "纯盲压", "无框静奢", "blind emboss only"))
                    return LayoutTopologyKind.QuietLuxuryEmboss;
                return LayoutTopologyKind.MonogramPatternFrame;
            }

            if (plan.IndustryId == "I03" || plan.IndustryId == "I22"
                || ContainsAny(lowText, "电竞", "游戏鼠标", "机械键盘", "paw3950", "8000hz", "8000 hz", "esports", "gaming mouse"))
                return LayoutTopologyKind.CyberTechBlueprint;

            if (plan.IndustryId == "I10" || plan.IndustryId == "I46"
                || ContainsAny(lowText, "咖啡", "挂耳", "耶加雪菲", "瑰夏", "手冲", "arabica", "coffee", "roasters"))
                return LayoutTopologyKind.SplitColorPoster;

            if (plan.IndustryId == "I09" || plan.IndustryId == "I11"
                || ContainsAny(lowText, "龙井", "茶礼", "普洱", "铁观音", "白茶", "乌龙", "明前", "白酒", "线香", "燕窝"))
                return LayoutTopologyKind.OrientalScrollPlaque;

            if (plan.IndustryId == "I16" || plan.IndustryId == "I49"
                || ContainsAny(lowText, "山茶油", "橄榄油", "冷压初榨", "古树油", "手工皂", "蜂蜜", "camellia oil", "olive oil"))
                return LayoutTopologyKind.CraftStampWoodcut;

            if (IsAudioIndustryOrCue(plan.IndustryId, lowText))
                return LayoutTopologyKind.SwissPosterGrid;

            return baseTopo;
        }

        public static string NormalizeTextureMode(string raw)
        {
            string k = NormalizeKey(raw);
            if (k == "pure_flat" || k == "flat" || k == "none" || k == "solid" || k == "纯色" || k == "无底纹" || k == "纯净无纹")
                return "pure_flat";
            if (k == "subtle_paper" || k == "paper" || k == "cotton" || k == "rice_paper" || k == "纸感" || k == "克制纸感")
                return "subtle_paper";
            if (k == "craft_pattern" || k == "pattern" || k == "deboss" || k == "暗纹" || k == "精致暗纹")
                return "craft_pattern";
            return "auto";
        }

        public static string NormalizeLayoutDirection(string raw)
        {
            string k = NormalizeKey(raw);
            if (k == "minimal_frameless" || k == "frameless" || k == "minimal" || k == "无框留白" || k == "极简无框")
                return "minimal_frameless";
            if (k == "editorial_type" || k == "editorial" || k == "左对齐编辑" || k == "编辑排版")
                return "editorial_type";
            if (k == "color_block_360" || k == "color_block" || k == "跨面撞色" || k == "色块撞色")
                return "color_block_360";
            if (k == "oriental_open" || k == "oriental" || k == "东方留白" || k == "素雅腰封")
                return "oriental_open";
            if (k == "luxury_plaque" || k == "plaque" || k == "典藏铭牌" || k == "高定铭牌")
                return "luxury_plaque";
            if (k == "tech_poster" || k == "industrial_poster" || k == "工业海报" || k == "科技海报")
                return "tech_poster";
            return "auto";
        }

        public static string FormatTextureModeZh(string mode)
        {
            string m = NormalizeTextureMode(mode);
            if (m == "pure_flat") return "纯净无底纹实底";
            if (m == "subtle_paper") return "轻柔特种纸触感";
            if (m == "craft_pattern") return "克制工艺暗纹";
            return "需求自适应";
        }

        public static string FormatLayoutDirectionZh(string dir)
        {
            string d = NormalizeLayoutDirection(dir);
            if (d == "minimal_frameless") return "无框静奢留白 (minimal_frameless)";
            if (d == "editorial_type") return "左对齐编辑排版 (editorial_type)";
            if (d == "color_block_360") return "360°跨面色块海报 (color_block_360)";
            if (d == "oriental_open") return "当代东方留白 (oriental_open)";
            if (d == "tech_poster") return "硬核纯字体工业海报 (tech_poster)";
            if (d == "luxury_plaque") return "高定典藏铭牌 (luxury_plaque)";
            return "需求自适应";
        }

        private static string ResolveLayoutDirection(
            PackagingBrief brief,
            IndustryDnaProfile profile,
            DesignLogicPlan plan,
            string lowText,
            string lowPrompt,
            int subBoxCount)
        {
            string explicitDir = NormalizeLayoutDirection(brief != null ? brief.LayoutDirection : "auto");
            if (explicitDir != "auto")
                return explicitDir;

            // Explicit prompt cues first
            if (ContainsAny(lowPrompt, "无框", "无边框", "苹果风", "极简白", "极简留白", "静奢无框", "干净留白", "frameless", "apple minimal"))
                return "minimal_frameless";
            if (ContainsAny(lowPrompt, "左对齐", "编辑排版", "纯文字排版", "aesop", "byredo", "院线药房", "editorial typography"))
                return "editorial_type";
            if (ContainsAny(lowPrompt, "360", "跨面色块", "大色块", "撞色海报", "包豪斯", "color block", "color_block"))
                return "color_block_360";
            if (ContainsAny(lowPrompt, "原研哉", "虎屋", "观夏", "素雅腰封", "东方留白", "无框东方", "kenya hara", "toraya"))
                return "oriental_open";
            if (ContainsAny(lowPrompt, "工业海报", "nothing", "teenage engineering", "纯字体海报", "tech poster"))
                return "tech_poster";
            if (ContainsAny(lowPrompt, "古典奢品", "高定铭牌", "勃艮第", "典藏铭牌", "压边铭牌", "luxury plaque", "vintage champagne"))
                return "luxury_plaque";

            // Route intelligently by topology & 100-industry profile to guarantee vivid visual diversity across categories!
            if (plan.FormFactor == BoxFormFactorKind.NestedMultiSubBox || subBoxCount >= 2)
                return "oriental_open";

            switch (plan.Topology)
            {
                case LayoutTopologyKind.ApothecaryLabelGrid:
                case LayoutTopologyKind.EditorialBleedType:
                    return "editorial_type";
                case LayoutTopologyKind.SplitColorPoster:
                case LayoutTopologyKind.BauhausModularPoster:
                    return "color_block_360";
                case LayoutTopologyKind.OrientalScrollPlaque:
                case LayoutTopologyKind.CraftStampWoodcut:
                    return "oriental_open";
                case LayoutTopologyKind.CyberTechBlueprint:
                    return "tech_poster";
                case LayoutTopologyKind.MonogramPatternFrame:
                    return (plan.IndustryId == "I20" || plan.IndustryId == "I41"
                        || ContainsAny(lowText, "香槟", "钻戒", "铂金", "珠宝", "champagne", "jewelry", "diamond"))
                        ? "luxury_plaque"
                        : "minimal_frameless";
                case LayoutTopologyKind.QuietLuxuryEmboss:
                    return "minimal_frameless";
                case LayoutTopologyKind.SwissPosterGrid:
                    if (plan.IndustryId == "I01" || plan.IndustryId == "I02" || plan.IndustryId == "I04")
                        return ContainsAny(lowText, "电竞", "游戏", "nothing", "工业", "键盘", "鼠标") ? "tech_poster" : "minimal_frameless";
                    return "minimal_frameless";
                default:
                    return "minimal_frameless";
            }
        }

        private static void ApplyLayoutDirectionToTopology(DesignLogicPlan plan, PackagingBrief brief, int subBoxCount)
        {
            if (plan == null)
                return;
            // Keep multi-sub-box (N13) FlavorSeriesMatrix intact
            if (plan.FormFactor == BoxFormFactorKind.NestedMultiSubBox || subBoxCount >= 2)
                return;

            string explicitDir = NormalizeLayoutDirection(brief != null ? brief.LayoutDirection : "auto");
            if (explicitDir == "auto")
                return;

            if (explicitDir == "minimal_frameless")
                plan.Topology = LayoutTopologyKind.QuietLuxuryEmboss;
            else if (explicitDir == "editorial_type")
                plan.Topology = LayoutTopologyKind.EditorialBleedType;
            else if (explicitDir == "color_block_360")
                plan.Topology = LayoutTopologyKind.SplitColorPoster;
            else if (explicitDir == "oriental_open")
                plan.Topology = LayoutTopologyKind.OrientalScrollPlaque;
            else if (explicitDir == "tech_poster")
                plan.Topology = LayoutTopologyKind.CyberTechBlueprint;
            else if (explicitDir == "luxury_plaque")
                plan.Topology = LayoutTopologyKind.MonogramPatternFrame;
        }

        private static void ApplyTopologyFeatureFlags(DesignLogicPlan plan, IndustryDnaProfile profile, string lowText)
        {
            string dir = plan.ResolvedLayoutDirection ?? "minimal_frameless";
            plan.EnablePlaqueCardFrame = false;
            plan.EnableFoilGradientStroke = false;
            plan.EnableDiagonalColorSplit = false;
            plan.EnableVerticalCjkPlaque = false;
            plan.EnableApothecarySpecTable = false;
            plan.EnableRoastFlavorViz = false;
            plan.EnableAcousticOrTelemetryHud = false;

            if (dir == "luxury_plaque")
            {
                plan.EnablePlaqueCardFrame = true;
                plan.EnableFoilGradientStroke = true;
            }
            else if (dir == "oriental_open")
            {
                plan.EnableVerticalCjkPlaque = true;
                if (plan.Topology == LayoutTopologyKind.FlavorSeriesMatrix)
                {
                    plan.EnableFoilGradientStroke = true;
                    plan.EnableSubBoxFlavorColorCoding = true;
                }
            }
            else if (dir == "color_block_360")
            {
                plan.EnableDiagonalColorSplit = true;
                plan.EnableRoastFlavorViz = plan.IndustryId == "I10" || plan.IndustryId == "I46"
                    || ContainsAny(lowText, "咖啡", "烘焙", "挂耳", "耶加雪菲", "coffee", "roast", "arabica");
            }
            else if (dir == "editorial_type")
            {
                plan.EnableApothecarySpecTable = IsClinicalSkincareCue(plan.IndustryId, lowText);
            }
            else if (dir == "tech_poster")
            {
                plan.EnableAcousticOrTelemetryHud = true;
            }
            else if (dir == "minimal_frameless")
            {
                // Pure frameless minimalism: zero plaque box, zero diagonal split, zero clutter!
                plan.EnableAcousticOrTelemetryHud = false;
            }
        }

        // ==================== Step 4 Helpers: Demand-Driven Texture & Palette ====================

        private static void ResolveDemandDrivenTexture(
            DesignLogicPlan plan,
            PackagingBrief brief,
            IndustryDnaProfile profile,
            string lowText,
            string lowPrompt,
            bool colorCraftEnabled)
        {
            if (!colorCraftEnabled)
            {
                plan.ResolvedTextureMode = "pure_flat";
                plan.PatternKind = SubstratePatternKind.None;
                plan.PatternOpacity = 0.0f;
                plan.EnableSubtlePaperGrain = false;
                return;
            }

            string reqTex = NormalizeTextureMode(brief != null ? brief.TextureMode : "auto");

            // Explicit prompt detection (checked for both explicit TextureMode and "auto")
            bool promptWantsPureFlat = ContainsAny(lowPrompt,
                "纯色", "无底纹", "零底纹", "不要底纹", "极简留白", "干净无纹", "苹果风", "极简白", "无纹", "纯平", "素面",
                "pure flat", "no pattern", "no texture", "solid color", "clean matte", "zero pattern");

            SubstratePatternKind namedPattern;
            bool promptNamesCraftPattern = TryDetectExplicitCraftPattern(lowPrompt, out namedPattern);

            bool promptWantsSubtlePaper = ContainsAny(lowPrompt,
                "宣纸", "棉纸", "原浆纸", "手造纸感", "棉纹", "牛皮纸", "特种触感纸", "手造纸",
                "rice paper", "cotton paper", "uncoated paper", "kraft paper", "subtle paper");

            // 1. Explicit TextureMode from brief wins directly
            if (reqTex == "pure_flat")
            {
                plan.ResolvedTextureMode = "pure_flat";
                plan.PatternKind = SubstratePatternKind.None;
                plan.PatternOpacity = 0.0f;
                plan.EnableSubtlePaperGrain = false;
                return;
            }
            if (reqTex == "subtle_paper")
            {
                plan.ResolvedTextureMode = "subtle_paper";
                plan.PatternKind = SubstratePatternKind.None;
                plan.PatternOpacity = 0.0f;
                plan.EnableSubtlePaperGrain = true;
                return;
            }
            if (reqTex == "craft_pattern")
            {
                plan.ResolvedTextureMode = "craft_pattern";
                plan.PatternKind = promptNamesCraftPattern ? namedPattern : DefaultPatternForTopology(plan.Topology);
                if (plan.PatternKind == SubstratePatternKind.None)
                    plan.PatternKind = SubstratePatternKind.GuillocheFine;
                plan.PatternOpacity = ClampF(RestrainedCraftOpacity(plan.PatternKind), 0.06f, 0.09f);
                plan.EnableSubtlePaperGrain = false;
                return;
            }

            // 2. TextureMode == "auto": intelligent demand-driven routing (NEVER blanket all 100 industries!)
            if (promptWantsPureFlat)
            {
                plan.ResolvedTextureMode = "pure_flat";
                plan.PatternKind = SubstratePatternKind.None;
                plan.PatternOpacity = 0.0f;
                plan.EnableSubtlePaperGrain = false;
                return;
            }
            if (promptNamesCraftPattern)
            {
                plan.ResolvedTextureMode = "craft_pattern";
                plan.PatternKind = namedPattern;
                plan.PatternOpacity = ClampF(RestrainedCraftOpacity(namedPattern), 0.06f, 0.09f);
                plan.EnableSubtlePaperGrain = false;
                return;
            }
            if (promptWantsSubtlePaper)
            {
                plan.ResolvedTextureMode = "subtle_paper";
                plan.PatternKind = SubstratePatternKind.None;
                plan.PatternOpacity = 0.0f;
                plan.EnableSubtlePaperGrain = true;
                return;
            }

            // Default auto by layout direction & industry category:
            // Modern minimal / electronics / audio / clinical skincare / coffee / trendy toys / snacks / beverages -> pure_flat (0 pattern!)
            string dir = plan.ResolvedLayoutDirection ?? "minimal_frameless";
            if (dir == "minimal_frameless" || dir == "editorial_type" || dir == "color_block_360" || dir == "tech_poster")
            {
                // Esports carbon weave ONLY if explicitly cued in text (not default messy mesh!)
                if (dir == "tech_poster" && ContainsAny(lowText, "碳纤", "carbon fiber", "forged carbon"))
                {
                    plan.ResolvedTextureMode = "craft_pattern";
                    plan.PatternKind = SubstratePatternKind.CarbonTwill45;
                    plan.PatternOpacity = 0.070f;
                    plan.EnableSubtlePaperGrain = false;
                    return;
                }
                plan.ResolvedTextureMode = "pure_flat";
                plan.PatternKind = SubstratePatternKind.None;
                plan.PatternOpacity = 0.0f;
                plan.EnableSubtlePaperGrain = false;
                return;
            }

            if (dir == "oriental_open")
            {
                // Contemporary East Asian open paper: gentle natural paper grain, ZERO crackle/mesh lines unless asked!
                plan.ResolvedTextureMode = "subtle_paper";
                plan.PatternKind = SubstratePatternKind.None;
                plan.PatternOpacity = 0.0f;
                plan.EnableSubtlePaperGrain = true;
                return;
            }

            if (dir == "luxury_plaque")
            {
                // Classical heritage luxury / embossed champagne / jewelry plaque: restrained low-contrast guilloche (0.07f)
                plan.ResolvedTextureMode = "craft_pattern";
                plan.PatternKind = SubstratePatternKind.GuillocheFine;
                plan.PatternOpacity = 0.072f;
                plan.EnableSubtlePaperGrain = false;
                return;
            }

            plan.ResolvedTextureMode = "pure_flat";
            plan.PatternKind = SubstratePatternKind.None;
            plan.PatternOpacity = 0.0f;
            plan.EnableSubtlePaperGrain = false;
        }

        private static bool TryDetectExplicitCraftPattern(string lowPrompt, out SubstratePatternKind pattern)
        {
            pattern = SubstratePatternKind.None;
            if (string.IsNullOrWhiteSpace(lowPrompt))
                return false;
            if (ContainsAny(lowPrompt, "碳纤纹", "碳纤维纹", "碳纤斜纹", "carbon weave", "carbon twill"))
            {
                pattern = SubstratePatternKind.CarbonTwill45;
                return true;
            }
            if (ContainsAny(lowPrompt, "扭索纹", "扭索花纹", "钞票纹", "guilloche"))
            {
                pattern = SubstratePatternKind.GuillocheFine;
                return true;
            }
            if (ContainsAny(lowPrompt, "冰裂纹", "哥窑纹", "回纹暗纹", "冰裂", "ice crackle"))
            {
                pattern = SubstratePatternKind.SongIceCrackle;
                return true;
            }
            if (ContainsAny(lowPrompt, "等高线", "海拔等高线", "地形纹", "topographic", "contour lines"))
            {
                pattern = SubstratePatternKind.TopographicContour;
                return true;
            }
            if (ContainsAny(lowPrompt, "菱格暗纹", "菱格纹", "菱形暗纹", "diamond lattice"))
            {
                pattern = SubstratePatternKind.MonogramDiamondLattice;
                return true;
            }
            if (ContainsAny(lowPrompt, "格栅暗纹", "点阵暗纹", "铜版微格", "方格暗纹", "dot matrix", "etch grid"))
            {
                pattern = ContainsAny(lowPrompt, "点阵", "dot matrix")
                    ? SubstratePatternKind.SwissDotMatrix
                    : SubstratePatternKind.CopperEtchGrid;
                return true;
            }
            if (ContainsAny(lowPrompt, "盲压暗纹", "压纹暗纹", "craft pattern", "embossed pattern"))
            {
                pattern = SubstratePatternKind.GuillocheFine;
                return true;
            }
            return false;
        }

        private static float RestrainedCraftOpacity(SubstratePatternKind kind)
        {
            switch (kind)
            {
                case SubstratePatternKind.CarbonTwill45: return 0.075f;
                case SubstratePatternKind.GuillocheFine: return 0.075f;
                case SubstratePatternKind.SongIceCrackle: return 0.068f;
                case SubstratePatternKind.TopographicContour: return 0.080f;
                case SubstratePatternKind.MonogramDiamondLattice: return 0.072f;
                case SubstratePatternKind.SwissDotMatrix: return 0.068f;
                case SubstratePatternKind.CopperEtchGrid: return 0.065f;
                case SubstratePatternKind.RicePaperCloudSilk: return 0.075f;
                default: return 0.0f;
            }
        }

        private static void ConfigureSubstrateAndPaletteStrategy(
            DesignLogicPlan plan,
            PackagingBrief brief,
            IndustryDnaProfile profile,
            ResolvedDesignSystem sys,
            string lowText,
            string lowPrompt,
            bool isColorLocked,
            bool colorCraftEnabled)
        {
            // Step 4a: Demand-driven dynamic texture decision (NEVER forced everywhere, NEVER hardcoded all-zero!)
            ResolveDemandDrivenTexture(plan, brief, profile, lowText, lowPrompt, colorCraftEnabled);

            if (isColorLocked || !colorCraftEnabled)
            {
                plan.UseFullBleedBrandGround = false;
                plan.ResolvedGroundOverride = Color.Empty;
                plan.ResolvedSecondaryOverride = Color.Empty;
                plan.ResolvedAccentOverride = Color.Empty;
                return;
            }

            string dir = plan.ResolvedLayoutDirection ?? "minimal_frameless";

            // Step 4b: Distinct palette engineering aligned with ResolvedLayoutDirection (clean, varied, non-repetitive!)
            if (dir == "luxury_plaque")
            {
                if (plan.IndustryId == "I41" || ContainsAny(lowText, "香槟", "葡萄酒", "白中白", "勃艮第", "干红", "champagne", "blanc de blancs", "burgundy"))
                {
                    plan.UseFullBleedBrandGround = true;
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 74, 21, 37);         // plugin-lint: allow-canvas-color (#4A1525)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 47, 11, 22);      // plugin-lint: allow-canvas-color (#2F0B16)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 212, 175, 106);      // plugin-lint: allow-canvas-color (#D4AF6A)
                    return;
                }
                if (plan.IndustryId == "I20" || ContainsAny(lowText, "珠宝", "钻戒", "铂金", "腕表", "jewelry", "diamond"))
                {
                    plan.UseFullBleedBrandGround = true;
                    if (ContainsAny(lowPrompt, "蒂芙尼", "孔雀青", "蓝绿", "青绿", "tiffany", "teal"))
                    {
                        plan.ResolvedGroundOverride = Color.FromArgb(255, 19, 78, 82);     // plugin-lint: allow-canvas-color (#134E52)
                        plan.ResolvedSecondaryOverride = Color.FromArgb(255, 12, 51, 54);  // plugin-lint: allow-canvas-color (#0C3336)
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 216, 195, 158);  // plugin-lint: allow-canvas-color (#D8C39E)
                    }
                    else if (ContainsAny(lowPrompt, "曜石", "黑金", "深黑", "obsidian", "black gold"))
                    {
                        plan.ResolvedGroundOverride = Color.FromArgb(255, 20, 21, 25);     // plugin-lint: allow-canvas-color (#141519)
                        plan.ResolvedSecondaryOverride = Color.FromArgb(255, 34, 36, 44);  // plugin-lint: allow-canvas-color (#22242C)
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 212, 175, 106);  // plugin-lint: allow-canvas-color (#D4AF6A)
                    }
                    else
                    {
                        plan.ResolvedGroundOverride = Color.FromArgb(255, 90, 20, 32);     // plugin-lint: allow-canvas-color (#5A1420)
                        plan.ResolvedSecondaryOverride = Color.FromArgb(255, 58, 11, 20);  // plugin-lint: allow-canvas-color (#3A0B14)
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 212, 175, 106);  // plugin-lint: allow-canvas-color (#D4AF6A)
                    }
                    return;
                }
            }

            if (dir == "oriental_open")
            {
                // Contemporary East Asian open paper (Kenya Hara / Toraya / To Summer):
                // Serene warm uncoated rice paper by default — NEVER force dark green + pasted white box!
                bool explicitDarkOriental = ContainsAny(lowPrompt, "墨绿底", "深绿底", "青黛底", "朱红底", "红釉底", "黑底", "dark green", "crimson ground");
                if (explicitDarkOriental)
                {
                    plan.UseFullBleedBrandGround = true;
                    if (ContainsAny(lowPrompt, "朱红", "红釉", "白酒", "crimson"))
                    {
                        plan.ResolvedGroundOverride = Color.FromArgb(255, 88, 22, 24);      // plugin-lint: allow-canvas-color (#581618)
                        plan.ResolvedSecondaryOverride = Color.FromArgb(255, 245, 240, 228);// plugin-lint: allow-canvas-color
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 210, 172, 92);    // plugin-lint: allow-canvas-color
                    }
                    else
                    {
                        plan.ResolvedGroundOverride = Color.FromArgb(255, 28, 61, 52);      // plugin-lint: allow-canvas-color (#1C3D34)
                        plan.ResolvedSecondaryOverride = Color.FromArgb(255, 245, 240, 228);// plugin-lint: allow-canvas-color
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 208, 172, 96);    // plugin-lint: allow-canvas-color
                    }
                }
                else
                {
                    plan.UseFullBleedBrandGround = true;
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 245, 240, 230);       // plugin-lint: allow-canvas-color (#F5F0E6 素雅宣纸白)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 34, 58, 48);       // plugin-lint: allow-canvas-color (#223A30 苍松腰封色)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 168, 56, 44);         // plugin-lint: allow-canvas-color (#A8382C 朱砂印色)
                }
                return;
            }

            if (dir == "editorial_type")
            {
                plan.UseFullBleedBrandGround = true;
                if (IsClinicalSkincareCue(plan.IndustryId, lowText))
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 246, 247, 249);       // plugin-lint: allow-canvas-color (#F6F7F9 院线冷白)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 24, 68, 122);      // plugin-lint: allow-canvas-color (#18447A 临床钴蓝)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 28, 76, 134);         // plugin-lint: allow-canvas-color
                }
                else
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 241, 236, 226);       // plugin-lint: allow-canvas-color (#F1ECE2 Aesop 砂岩棉白)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 36, 33, 30);       // plugin-lint: allow-canvas-color (#24211E 深炭黑)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 132, 92, 54);         // plugin-lint: allow-canvas-color (#845C36 琥珀棕)
                }
                return;
            }

            if (dir == "color_block_360")
            {
                plan.UseFullBleedBrandGround = true;
                if (ContainsAny(lowPrompt, "克莱因蓝", "蓝瓶", "深蓝", "klein", "cobalt"))
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 246, 242, 234);       // plugin-lint: allow-canvas-color (#F6F2EA)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 25, 68, 152);      // plugin-lint: allow-canvas-color (#194498 克莱因蓝大色块)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 224, 92, 46);         // plugin-lint: allow-canvas-color (#E05C2E 柿红点缀)
                }
                else if (plan.IndustryId == "I10" || plan.IndustryId == "I46" || ContainsAny(lowText, "咖啡", "挂耳", "coffee"))
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 247, 242, 232);       // plugin-lint: allow-canvas-color (#F7F2E8 奶油底)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 38, 28, 22);       // plugin-lint: allow-canvas-color (#261C16 深焙咖啡色块)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 206, 84, 44);         // plugin-lint: allow-canvas-color (#CE542C 赤陶橙)
                }
                else
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 249, 244, 234);       // plugin-lint: allow-canvas-color (#F9F4EA)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 216, 78, 46);      // plugin-lint: allow-canvas-color (#D84E2E 包豪斯柿红)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 28, 74, 168);         // plugin-lint: allow-canvas-color (#1C4AA8 钴蓝)
                }
                return;
            }

            if (dir == "tech_poster")
            {
                plan.UseFullBleedBrandGround = true;
                bool wantsLightTech = ContainsAny(lowPrompt, "白", "冷灰", "银灰", "浅灰", "nothing", "light", "silver", "white", "gray");
                if (wantsLightTech)
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 238, 240, 243);       // plugin-lint: allow-canvas-color (#EEF0F3 工业冷灰)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 20, 22, 26);       // plugin-lint: allow-canvas-color (#14161A)
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 217, 56, 41);         // plugin-lint: allow-canvas-color (#D93829 工业红)
                }
                else
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 16, 18, 22);          // plugin-lint: allow-canvas-color (#101216 纯净哑黑)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 28, 32, 40);       // plugin-lint: allow-canvas-color (#1C2028)
                    if (ContainsAny(lowPrompt, "绿", "雷蛇", "razer", "lime", "green"))
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 43, 217, 82);     // plugin-lint: allow-canvas-color (#2BD952)
                    else if (ContainsAny(lowPrompt, "橙", "orange", "橘"))
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 245, 92, 34);     // plugin-lint: allow-canvas-color (#F55C22)
                    else if (ContainsAny(lowPrompt, "红", "rog", "red"))
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 230, 57, 70);     // plugin-lint: allow-canvas-color (#E63946)
                    else
                        plan.ResolvedAccentOverride = Color.FromArgb(255, 0, 194, 255);     // plugin-lint: allow-canvas-color (#00C2FF)
                }
                return;
            }

            if (dir == "minimal_frameless")
            {
                plan.UseFullBleedBrandGround = true;
                if (ContainsAny(lowPrompt, "暗黑", "黑底", "哑黑", "石墨", "深灰", "dark", "obsidian", "black"))
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 20, 22, 26);          // plugin-lint: allow-canvas-color (#14161A 哑光石墨黑)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 34, 37, 44);       // plugin-lint: allow-canvas-color
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 198, 170, 116);       // plugin-lint: allow-canvas-color
                }
                else if (ContainsAny(lowPrompt, "钛灰", "暖灰", "北欧灰", "titanium", "warm gray", "sand"))
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 236, 234, 229);       // plugin-lint: allow-canvas-color (#ECEAE5 钛灰暖石)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 28, 28, 30);       // plugin-lint: allow-canvas-color
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 168, 126, 82);        // plugin-lint: allow-canvas-color
                }
                else
                {
                    plan.ResolvedGroundOverride = Color.FromArgb(255, 247, 248, 250);       // plugin-lint: allow-canvas-color (#F7F8FA 苹果陶瓷纯白)
                    plan.ResolvedSecondaryOverride = Color.FromArgb(255, 22, 24, 28);       // plugin-lint: allow-canvas-color
                    plan.ResolvedAccentOverride = Color.FromArgb(255, 37, 99, 235);         // plugin-lint: allow-canvas-color
                }
                return;
            }

            // General 100-industry catalog signature support
            if (profile != null && profile.PreferFullBleedBrandGround)
            {
                AssignDefaultBrandFullBleedOverride(plan, profile);
                if (!plan.ResolvedGroundOverride.IsEmpty)
                    plan.UseFullBleedBrandGround = true;
            }
        }

        private static void AssignDefaultBrandFullBleedOverride(DesignLogicPlan plan, IndustryDnaProfile profile)
        {
            if (profile != null && !string.IsNullOrWhiteSpace(profile.BrandSignatureGroundHex))
            {
                plan.ResolvedGroundOverride = ParseHexOrFallback(profile.BrandSignatureGroundHex, Color.Empty);
                plan.ResolvedAccentOverride = ParseHexOrFallback(
                    !string.IsNullOrWhiteSpace(profile.BrandSignatureAccentHex) ? profile.BrandSignatureAccentHex : profile.AccentHex,
                    Color.Empty);
                if (!string.IsNullOrWhiteSpace(profile.SecondaryHex))
                    plan.ResolvedSecondaryOverride = ParseHexOrFallback(profile.SecondaryHex, Color.Empty);
                return;
            }

            // Safe curated brand signature fallback when profile lacks explicit hex
            if (plan.Topology == LayoutTopologyKind.MonogramPatternFrame || plan.Topology == LayoutTopologyKind.QuietLuxuryEmboss)
            {
                plan.ResolvedGroundOverride = Color.FromArgb(255, 90, 20, 32);         // plugin-lint: allow-canvas-color
                plan.ResolvedSecondaryOverride = Color.FromArgb(255, 58, 11, 20);      // plugin-lint: allow-canvas-color
                plan.ResolvedAccentOverride = Color.FromArgb(255, 212, 175, 106);      // plugin-lint: allow-canvas-color
            }
            else if (plan.Topology == LayoutTopologyKind.OrientalScrollPlaque)
            {
                plan.ResolvedGroundOverride = Color.FromArgb(255, 28, 61, 52);         // plugin-lint: allow-canvas-color
                plan.ResolvedSecondaryOverride = Color.FromArgb(255, 245, 240, 228);   // plugin-lint: allow-canvas-color
                plan.ResolvedAccentOverride = Color.FromArgb(255, 208, 172, 96);       // plugin-lint: allow-canvas-color
            }
            else if (plan.Topology == LayoutTopologyKind.CraftStampWoodcut)
            {
                plan.ResolvedGroundOverride = Color.FromArgb(255, 35, 58, 41);         // plugin-lint: allow-canvas-color
                plan.ResolvedSecondaryOverride = Color.FromArgb(255, 244, 239, 228);   // plugin-lint: allow-canvas-color
                plan.ResolvedAccentOverride = Color.FromArgb(255, 200, 157, 84);       // plugin-lint: allow-canvas-color
            }
            else if (plan.Topology == LayoutTopologyKind.CyberTechBlueprint)
            {
                plan.ResolvedGroundOverride = Color.FromArgb(255, 13, 16, 22);         // plugin-lint: allow-canvas-color
                plan.ResolvedSecondaryOverride = Color.FromArgb(255, 23, 28, 38);      // plugin-lint: allow-canvas-color
                plan.ResolvedAccentOverride = Color.FromArgb(255, 0, 194, 255);        // plugin-lint: allow-canvas-color
            }
            else
            {
                plan.ResolvedGroundOverride = Color.FromArgb(255, 27, 42, 65);         // plugin-lint: allow-canvas-color
                plan.ResolvedSecondaryOverride = Color.FromArgb(255, 244, 239, 230);   // plugin-lint: allow-canvas-color
                plan.ResolvedAccentOverride = Color.FromArgb(255, 201, 162, 72);       // plugin-lint: allow-canvas-color
            }
        }

        // ==================== Step 5-7 Helpers ====================

        private static TypoLockupKind ResolveTypoLockup(DesignLogicPlan plan, IndustryDnaProfile profile, string lowText)
        {
            TypoLockupKind defaultTypo;
            switch (plan.Topology)
            {
                case LayoutTopologyKind.OrientalScrollPlaque:
                    defaultTypo = TypoLockupKind.VerticalCjkSeal;
                    break;
                case LayoutTopologyKind.ApothecaryLabelGrid:
                    defaultTypo = !string.IsNullOrEmpty(plan.PrimaryKpiValue)
                        ? TypoLockupKind.GiantNumeralAnchor
                        : TypoLockupKind.TabularMonoData;
                    break;
                case LayoutTopologyKind.CyberTechBlueprint:
                    defaultTypo = !string.IsNullOrEmpty(plan.PrimaryKpiValue)
                        ? TypoLockupKind.GiantNumeralAnchor
                        : TypoLockupKind.OversizedDisplayBleed;
                    break;
                case LayoutTopologyKind.SplitColorPoster:
                    defaultTypo = TypoLockupKind.StackedBilingualBlock;
                    break;
                case LayoutTopologyKind.MonogramPatternFrame:
                case LayoutTopologyKind.QuietLuxuryEmboss:
                case LayoutTopologyKind.FlavorSeriesMatrix:
                    defaultTypo = TypoLockupKind.SerifContrastEditorial;
                    break;
                case LayoutTopologyKind.EditorialBleedType:
                case LayoutTopologyKind.BauhausModularPoster:
                    defaultTypo = TypoLockupKind.OversizedDisplayBleed;
                    break;
                case LayoutTopologyKind.CraftStampWoodcut:
                    defaultTypo = TypoLockupKind.CalligraphyBadge;
                    break;
                default:
                    defaultTypo = TypoLockupKind.CondensedAllCapsTracked;
                    break;
            }

            if (profile != null && !string.IsNullOrWhiteSpace(profile.PreferredTypoLockupKey))
            {
                TypoLockupKind parsed = ParseTypoLockupKey(profile.PreferredTypoLockupKey, defaultTypo);
                // Keep OrientalScrollPlaque strictly vertical CJK and Apothecary strictly clinical
                if (plan.Topology == LayoutTopologyKind.OrientalScrollPlaque)
                    return TypoLockupKind.VerticalCjkSeal;
                if (plan.Topology == LayoutTopologyKind.ApothecaryLabelGrid
                    && parsed != TypoLockupKind.GiantNumeralAnchor && parsed != TypoLockupKind.TabularMonoData)
                    return defaultTypo;
                return parsed;
            }

            return defaultTypo;
        }

        private static HeroMechanismKind ResolveHeroMechanism(DesignLogicPlan plan, IndustryDnaProfile profile, bool hasProductPhoto)
        {
            if (hasProductPhoto)
                return HeroMechanismKind.PhotoStudio;

            // STRICT NO-EMPTY-SHELL RULE: when !hasProductPhoto, PhotoStudio is FORBIDDEN!
            HeroMechanismKind topoHero = SelectNonPhotoHeroForTopology(plan.Topology);
            if (profile != null && !string.IsNullOrWhiteSpace(profile.PreferredHeroMechanismKey))
            {
                HeroMechanismKind parsed = ParseHeroMechanismKey(profile.PreferredHeroMechanismKey, topoHero);
                if (parsed != HeroMechanismKind.PhotoStudio)
                {
                    // Guard clinical skincare against BespokeIllustration botanical collisions
                    if (plan.Topology == LayoutTopologyKind.ApothecaryLabelGrid && parsed == HeroMechanismKind.BespokeIllustration)
                        return HeroMechanismKind.DataInfographicSpec;
                    return parsed;
                }
            }
            return topoHero;
        }

        private static HeroMechanismKind SelectNonPhotoHeroForTopology(LayoutTopologyKind topo)
        {
            switch (topo)
            {
                case LayoutTopologyKind.CyberTechBlueprint:
                case LayoutTopologyKind.SwissPosterGrid:
                case LayoutTopologyKind.EditorialBleedType:
                    return HeroMechanismKind.SuperTypography;
                case LayoutTopologyKind.ApothecaryLabelGrid:
                    return HeroMechanismKind.DataInfographicSpec;
                case LayoutTopologyKind.SplitColorPoster:
                case LayoutTopologyKind.BauhausModularPoster:
                    return HeroMechanismKind.ColorBlockGeometry;
                case LayoutTopologyKind.MonogramPatternFrame:
                    return HeroMechanismKind.GuillochePattern;
                case LayoutTopologyKind.QuietLuxuryEmboss:
                    return HeroMechanismKind.MaterialTextureEmboss;
                case LayoutTopologyKind.FlavorSeriesMatrix:
                    return HeroMechanismKind.MonogramEmblem;
                case LayoutTopologyKind.OrientalScrollPlaque:
                case LayoutTopologyKind.CraftStampWoodcut:
                case LayoutTopologyKind.WindowCutoutTheater:
                default:
                    return HeroMechanismKind.BespokeIllustration;
            }
        }

        private static void ConfigureContinuityAndAntiDesert(
            DesignLogicPlan plan,
            PackagingBrief brief,
            IndustryDnaProfile profile,
            ResolvedDesignSystem sys,
            string lowText,
            int subBoxCount)
        {
            if (plan.FormFactor == BoxFormFactorKind.NestedMultiSubBox || subBoxCount >= 2)
            {
                plan.Continuity = PanelContinuityKind.SubBoxFlavorColorCode;
                plan.EnableSubBoxFlavorColorCoding = true;
                plan.SubBoxRecipes = BuildFlavorSeriesRecipes(brief, sys, profile, Math.Max(6, subBoxCount));
            }
            else if (plan.FormFactor == BoxFormFactorKind.CorrugatedMailer)
            {
                plan.Continuity = PanelContinuityKind.InnerLidStory;
                plan.EnableMailerBottomPoster = true;
                plan.BoostSecondaryFaceDensity = true;
                plan.MailerUnboxingHeadline = BuildMailerUnboxingHeadline(brief, plan);
            }
            else if (plan.FormFactor == BoxFormFactorKind.BookOrDrawer)
            {
                plan.Continuity = PanelContinuityKind.SpineIndexCode;
            }
            else
            {
                PanelContinuityKind fallbackCont = (plan.Topology == LayoutTopologyKind.ApothecaryLabelGrid || plan.Topology == LayoutTopologyKind.MonogramPatternFrame)
                    ? PanelContinuityKind.FramedBackSpec
                    : PanelContinuityKind.WrapBand360;
                plan.Continuity = ParseContinuityKey(profile != null ? profile.PreferredContinuityKey : "", fallbackCont);
            }

            if (plan.FormFactor == BoxFormFactorKind.FlatShallowTuck || plan.FormFactor == BoxFormFactorKind.RigidLidBase)
                plan.BoostSecondaryFaceDensity = true;

            // Compact luxury compliance on jewelry / fragrance / watches / top-tier gift boxes
            plan.CompactLuxuryCompliance =
                plan.PriceTier == "luxury"
                || plan.PriceTier == "collectible"
                || plan.IndustryId == "I20"
                || plan.IndustryId == "I07"
                || plan.IndustryId == "I06"
                || plan.IndustryId == "I81"
                || plan.IndustryId == "I84"
                || plan.IndustryId == "I85"
                || plan.IndustryId == "I92"
                || plan.Topology == LayoutTopologyKind.MonogramPatternFrame
                || plan.Topology == LayoutTopologyKind.QuietLuxuryEmboss;

            // Populate forbidden feature icons from profile + hard industry boundaries
            if (profile != null && !string.IsNullOrWhiteSpace(profile.ForbiddenIconKeysCsv))
            {
                string[] parts = profile.ForbiddenIconKeysCsv.Split(
                    new char[] { ',', '，', ';', '；', '|', ' ', '\t' },
                    StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string tok = parts[i].Trim();
                    if (tok.Length > 0)
                        plan.ForbiddenFeatureIcons.Add(tok);
                }
            }

            bool explicitEcoClaim = ContainsAny(lowText, "环保", "再生纸", "可降解", "无塑", "竹浆", "有机认证", "eco-friendly", "recycled", "biodegradable");
            if (!explicitEcoClaim && IsNonBotanicalTechOrLuxuryIndustry(plan.IndustryId))
            {
                plan.ForbiddenFeatureIcons.Add("eco_leaf");
            }

            if (plan.IndustryId == "I20" || plan.IndustryId == "I07" || plan.IndustryId == "I81" || plan.IndustryId == "I84")
            {
                plan.ForbiddenFeatureIcons.Add("usbc_port");
                plan.ForbiddenFeatureIcons.Add("battery");
                plan.ForbiddenFeatureIcons.Add("bolt_speed");
                plan.ForbiddenFeatureIcons.Add("sensor_target");
                plan.ForbiddenFeatureIcons.Add("wireless_bt");
            }

            if (IsFoodOrCosmeticIndustry(plan.IndustryId))
            {
                plan.ForbiddenFeatureIcons.Add("usbc_port");
                plan.ForbiddenFeatureIcons.Add("battery");
                plan.ForbiddenFeatureIcons.Add("wireless_bt");
                plan.ForbiddenFeatureIcons.Add("sensor_target");
                plan.ForbiddenFeatureIcons.Add("anc_wave");
            }
        }

        private static string BuildMailerUnboxingHeadline(PackagingBrief brief, DesignLogicPlan plan)
        {
            if (brief != null && !string.IsNullOrWhiteSpace(brief.Tagline))
            {
                string t = brief.Tagline.Trim();
                if (t.Length >= 4 && t.Length <= 26)
                    return t;
            }
            string prod = (brief != null && !string.IsNullOrWhiteSpace(brief.ProductName)) ? brief.ProductName.Trim() : plan.IndustryName;
            if (prod.Length > 12) prod = prod.Substring(0, 12);
            if (plan.Topology == LayoutTopologyKind.CraftStampWoodcut || plan.IndustryId == "I16" || plan.IndustryId == "I49")
                return "源自高山风土 · 开启" + prod + "初榨本味";
            return "匠心封缄 · 开启 " + prod + " 专属体验";
        }

        // ==================== Derived System Token Recalculation ====================

        private static void RecomputeDerivedSystemTokens(ResolvedDesignSystem sys)
        {
            double gLum = ComputeRelLuminance(sys.Ground);
            sys.IsDarkGround = gLum < 0.44;

            sys.GroundShade = sys.IsDarkGround
                ? AdjustBrightness(sys.Ground, 1.14f)
                : AdjustBrightness(sys.Ground, 0.965f);
            sys.SurfaceElevated = sys.IsDarkGround
                ? Color.FromArgb(255, ClampByte(sys.Ground.R + 12), ClampByte(sys.Ground.G + 12), ClampByte(sys.Ground.B + 14)) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color

            if (sys.IsDarkGround)
            {
                sys.BandSurface = Color.FromArgb(255, ClampByte(sys.Ground.R + 11), ClampByte(sys.Ground.G + 11), ClampByte(sys.Ground.B + 13)); // plugin-lint: allow-canvas-color
            }
            else
            {
                sys.BandSurface = ComputeRelLuminance(sys.Secondary) > 0.65
                    ? sys.Secondary
                    : BlendColor(sys.Ground, sys.Secondary, 0.10f);
            }

            sys.SecondaryLight = BlendColor(sys.Secondary, Color.FromArgb(255, 255, 255, 255), 0.18f); // plugin-lint: allow-canvas-color
            sys.AccentHighlight = BlendColor(sys.Accent, Color.FromArgb(255, 255, 250, 232), 0.44f);   // plugin-lint: allow-canvas-color
            sys.AccentSoft = Color.FromArgb(sys.IsDarkGround ? 36 : 24, sys.Accent.R, sys.Accent.G, sys.Accent.B); // plugin-lint: allow-canvas-color

            if (!sys.IsDarkGround)
            {
                bool secDark = ComputeRelLuminance(sys.Secondary) < 0.28;
                sys.InkPrimary = secDark ? sys.Secondary : Color.FromArgb(255, 20, 22, 26); // plugin-lint: allow-canvas-color
                sys.InkSecondary = BlendColor(sys.InkPrimary, sys.Ground, 0.22f);
                sys.InkMuted = BlendColor(sys.InkPrimary, sys.Ground, 0.42f);
                sys.Hairline = Color.FromArgb(46, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color
                sys.CardBorder = Color.FromArgb(48, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color
                sys.ComplianceInk = Color.FromArgb(236, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color
                sys.WatermarkColor = Color.FromArgb(14, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color
                sys.ShadowTint = Color.FromArgb(255, 24, 24, 30); // plugin-lint: allow-canvas-color
            }
            else
            {
                sys.InkPrimary = Color.FromArgb(255, 245, 242, 236); // plugin-lint: allow-canvas-color
                sys.InkSecondary = Color.FromArgb(255, 214, 210, 202); // plugin-lint: allow-canvas-color
                sys.InkMuted = Color.FromArgb(255, 166, 164, 158); // plugin-lint: allow-canvas-color
                sys.Hairline = Color.FromArgb(46, 255, 252, 244); // plugin-lint: allow-canvas-color
                sys.CardBorder = Color.FromArgb(52, 255, 252, 244); // plugin-lint: allow-canvas-color
                sys.ComplianceInk = Color.FromArgb(230, 236, 232, 224); // plugin-lint: allow-canvas-color
                sys.WatermarkColor = Color.FromArgb(18, 255, 252, 244); // plugin-lint: allow-canvas-color
                sys.ShadowTint = Color.FromArgb(255, 0, 0, 0); // plugin-lint: allow-canvas-color
            }

            sys.OnSecondary = ComputeRelLuminance(sys.Secondary) > 0.48
                ? Color.FromArgb(255, 20, 20, 22)     // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 245, 241, 232); // plugin-lint: allow-canvas-color
            sys.OnAccent = ComputeRelLuminance(sys.Accent) > 0.50
                ? Color.FromArgb(255, 18, 20, 26)     // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color
        }

        // ==================== 100-Industry Topology & Pattern Mapping ====================

        private static LayoutTopologyKind DefaultTopologyForIndustryId(string industryId)
        {
            string id = (industryId ?? "").Trim().ToUpperInvariant();
            if (id == "I01" || id == "I02" || id == "I04" || id == "I21" || id == "I23"
                || id == "I25" || id == "I26" || id == "I27" || id == "I98")
                return LayoutTopologyKind.SwissPosterGrid;

            if (id == "I05" || id == "I08" || id == "I17" || id == "I30" || id == "I32"
                || id == "I33" || id == "I61" || id == "I62" || id == "I65" || id == "I66"
                || id == "I93" || id == "I94")
                return LayoutTopologyKind.ApothecaryLabelGrid;

            if (id == "I10" || id == "I12" || id == "I15" || id == "I43" || id == "I46"
                || id == "I47" || id == "I50" || id == "I53" || id == "I54" || id == "I63" || id == "I96")
                return LayoutTopologyKind.SplitColorPoster;

            if (id == "I09" || id == "I11" || id == "I35" || id == "I42" || id == "I45"
                || id == "I58" || id == "I64" || id == "I72")
                return LayoutTopologyKind.OrientalScrollPlaque;

            if (id == "I06" || id == "I07" || id == "I20" || id == "I34" || id == "I41"
                || id == "I84" || id == "I86" || id == "I92")
                return LayoutTopologyKind.MonogramPatternFrame;

            if (id == "I03" || id == "I22" || id == "I76" || id == "I78" || id == "I79" || id == "I80")
                return LayoutTopologyKind.CyberTechBlueprint;

            if (id == "I16" || id == "I18" || id == "I29" || id == "I37" || id == "I38"
                || id == "I48" || id == "I49" || id == "I51" || id == "I56" || id == "I57"
                || id == "I73" || id == "I74" || id == "I75" || id == "I99")
                return LayoutTopologyKind.CraftStampWoodcut;

            if (id == "I24" || id == "I28" || id == "I31" || id == "I36" || id == "I39"
                || id == "I44" || id == "I71" || id == "I82" || id == "I89" || id == "I90"
                || id == "I91" || id == "I97")
                return LayoutTopologyKind.EditorialBleedType;

            if (id == "I13" || id == "I14" || id == "I55" || id == "I60" || id == "I87" || id == "I88")
                return LayoutTopologyKind.FlavorSeriesMatrix;

            if (id == "I40" || id == "I81" || id == "I83" || id == "I85" || id == "I95")
                return LayoutTopologyKind.QuietLuxuryEmboss;

            if (id == "I19" || id == "I67" || id == "I68" || id == "I69" || id == "I70"
                || id == "I77" || id == "I100")
                return LayoutTopologyKind.BauhausModularPoster;

            if (id == "I52" || id == "I59")
                return LayoutTopologyKind.WindowCutoutTheater;

            return LayoutTopologyKind.SwissPosterGrid;
        }

        private static SubstratePatternKind DefaultPatternForTopology(LayoutTopologyKind topo)
        {
            switch (topo)
            {
                case LayoutTopologyKind.MonogramPatternFrame:
                    return SubstratePatternKind.GuillocheFine;
                case LayoutTopologyKind.QuietLuxuryEmboss:
                    return SubstratePatternKind.MonogramDiamondLattice;
                case LayoutTopologyKind.OrientalScrollPlaque:
                case LayoutTopologyKind.FlavorSeriesMatrix:
                    return SubstratePatternKind.SongIceCrackle;
                case LayoutTopologyKind.CyberTechBlueprint:
                    return SubstratePatternKind.CarbonTwill45;
                case LayoutTopologyKind.SwissPosterGrid:
                case LayoutTopologyKind.EditorialBleedType:
                    return SubstratePatternKind.SwissDotMatrix;
                case LayoutTopologyKind.ApothecaryLabelGrid:
                    return SubstratePatternKind.CopperEtchGrid;
                case LayoutTopologyKind.SplitColorPoster:
                case LayoutTopologyKind.BauhausModularPoster:
                    return SubstratePatternKind.TopographicContour;
                case LayoutTopologyKind.CraftStampWoodcut:
                case LayoutTopologyKind.WindowCutoutTheater:
                default:
                    return SubstratePatternKind.RicePaperCloudSilk;
            }
        }

        private static float DefaultPatternOpacityForKind(SubstratePatternKind kind)
        {
            switch (kind)
            {
                case SubstratePatternKind.None: return 0.0f;
                case SubstratePatternKind.CarbonTwill45: return 0.13f;
                case SubstratePatternKind.GuillocheFine: return 0.12f;
                case SubstratePatternKind.TopographicContour: return 0.11f;
                case SubstratePatternKind.SongIceCrackle: return 0.10f;
                case SubstratePatternKind.MonogramDiamondLattice: return 0.10f;
                case SubstratePatternKind.RicePaperCloudSilk: return 0.10f;
                case SubstratePatternKind.SwissDotMatrix: return 0.09f;
                case SubstratePatternKind.CopperEtchGrid: return 0.08f;
                default: return 0.09f;
            }
        }

        private static bool IsAudioIndustryOrCue(string industryId, string lowText)
        {
            string id = (industryId ?? "").Trim().ToUpperInvariant();
            if (id == "I01" || id == "I24")
                return true;
            // Never hijack wine, spirits, tea, food, jewelry, fragrance, or beauty into audio!
            if (IsFoodOrCosmeticIndustry(id) || id == "I20" || id == "I34" || id == "I35" || id == "I70"
                || id == "I72" || id == "I81" || id == "I84" || id == "I86" || id == "I92")
                return false;
            return ContainsAny(lowText, "蓝牙耳机", "降噪耳机", "真无线", "主动降噪", "声学耳机", "无线耳机")
                || AudioTokenRegex.IsMatch(lowText ?? "");
        }

        private static bool IsClinicalSkincareCue(string industryId, string lowText)
        {
            if (industryId == "I05" || industryId == "I17" || industryId == "I30"
                || industryId == "I32" || industryId == "I61" || industryId == "I62"
                || industryId == "I65" || industryId == "I66")
                return true;
            return ContainsAny(lowText, "院线", "玻尿酸", "b5", "泛醇", "修护精华", "药房", "益生菌", "烟酰胺", "水杨酸", "视黄醇", "临床", "apothecary", "clinical", "serum");
        }

        private static bool IsNonBotanicalTechOrLuxuryIndustry(string industryId)
        {
            string id = (industryId ?? "").Trim().ToUpperInvariant();
            if (id == "I01" || id == "I02" || id == "I03" || id == "I04" || id == "I05"
                || id == "I20" || id == "I21" || id == "I22" || id == "I23" || id == "I24"
                || id == "I25" || id == "I26" || id == "I27" || id == "I28" || id == "I30"
                || id == "I32" || id == "I33" || id == "I65" || id == "I66" || id == "I76"
                || id == "I78" || id == "I79" || id == "I80" || id == "I81" || id == "I98")
                return true;
            return false;
        }

        private static bool IsFoodOrCosmeticIndustry(string industryId)
        {
            string id = (industryId ?? "").Trim().ToUpperInvariant();
            if (id == "I05" || id == "I06" || id == "I07" || id == "I08" || id == "I09"
                || id == "I10" || id == "I11" || id == "I12" || id == "I13" || id == "I14"
                || id == "I15" || id == "I16" || id == "I17" || id == "I29" || id == "I30")
                return true;
            if (id.Length == 3 && id[0] == 'I')
            {
                int num;
                if (int.TryParse(id.Substring(1), out num) && ((num >= 41 && num <= 64) || num == 67))
                    return true;
            }
            return false;
        }

        // ==================== Human-Readable Formatting & Utilities ====================

        private static DesignDecisionStep CreateStep(int idx, string stage, string decision, string rationale, string metrics)
        {
            DesignDecisionStep s = new DesignDecisionStep();
            s.StepIndex = idx;
            s.StageName = stage ?? "";
            s.Decision = decision ?? "";
            s.Rationale = rationale ?? "";
            s.KeyMetrics = metrics ?? "";
            return s;
        }

        private static string BuildTopologyRationale(DesignLogicPlan plan, IndustryDnaProfile profile)
        {
            switch (plan.Topology)
            {
                case LayoutTopologyKind.ApothecaryLabelGrid:
                    return "院线/活性配方品类严禁泛植物简笔画，启用 Aesop/修丽可式药房坐标网格 + 超级成分数字主锚点建立临床权威感。";
                case LayoutTopologyKind.OrientalScrollPlaque:
                    return "东方茶礼/国礼采用满底青黛回纹 + 居中宣纸压边铭牌 + 右起竖排题签与朱砂印，构建当代宋韵画卷气质。";
                case LayoutTopologyKind.FlavorSeriesMatrix:
                    return "母子多格礼盒采用高定母盖 + 6只子盒「一味一色」独立风味色码矩阵与24壁彩带，彻底消除同质化单调。";
                case LayoutTopologyKind.SplitColorPoster:
                    return "精品咖啡/风味饮品采用大胆满底撞色斜切海报 + 产区海拔超级数字 + 5格烘焙度与风味可视化条，3秒锁睛。";
                case LayoutTopologyKind.MonogramPatternFrame:
                case LayoutTopologyKind.QuietLuxuryEmboss:
                    return "高定珠宝/香氛采用满底丝绒专色 + 扭索暗纹 + 居中双投影压边5段烫金铭牌，杜绝酒店便签纸单薄感。";
                case LayoutTopologyKind.CyberTechBlueprint:
                    return "硬核电竞外设采用深碳纤45°斜纹 + 24°高能速度斜带 + 超级重量/回报率遥测蓝图，彻底终结无图黑洞空壳。";
                case LayoutTopologyKind.CraftStampWoodcut:
                    return "风土农产/冷压油礼采用深山茶墨绿满底 + 原浆宣纸木刻版画铭牌 + 飞机盒开箱故事大海报，兼具工艺温度与商业分量。";
                case LayoutTopologyKind.SwissPosterGrid:
                    return "消费电子旗舰采用瑞士12列精密点阵网格 + 声学频谱/超级数字分区，扁平盒同步晋升超大顶盖为共主展面。";
                default:
                    return string.Format("结合 {0} 行业 DNA 与物理盒型比例匹配最优商业视觉构图。", plan.IndustryName);
            }
        }

        private static string BuildTypoRationale(DesignLogicPlan plan)
        {
            switch (plan.TypoLockup)
            {
                case TypoLockupKind.VerticalCjkSeal:
                    return "传统右起竖排大号宋体题签配烫金细栏线与末列紧锁朱砂印，杜绝平庸横排与孤立飘印。";
                case TypoLockupKind.GiantNumeralAnchor:
                    return "以数字=单位 2.2× 悬殊比例突出核心 KPI 超级数字，配合等宽技术参数矩阵强化专业可信度。";
                case TypoLockupKind.SerifContrastEditorial:
                    return "宽字距拉丁全大写品牌标（+0.28em）配高对比衬线主标，呈现博物馆画册与高定精品店气场。";
                case TypoLockupKind.OversizedDisplayBleed:
                    return "裁切区内 55%–85% 面板高超大出血字标构成底景张力，无实拍图亦具国际大牌海报气势。";
                default:
                    return "精确控制字距 Tracking 与 3.5:1 视觉字阶，严格保障物理毫米印刷字高可读性。";
            }
        }

        private static string BuildContinuityRationale(DesignLogicPlan plan, int subBoxCount)
        {
            List<string> notes = new List<string>();
            if (plan.EnableSubBoxFlavorColorCoding)
                notes.Add(string.Format("为 {0} 只子盒与侧壁配置独立风味色码处方", Math.Max(6, subBoxCount)));
            if (plan.PromoteTopLidAsCoHero)
                notes.Add("扁平盒超大顶盖晋升共主展面");
            if (plan.EnableMailerBottomPoster)
                notes.Add("飞机盒巨幅底面升级为品牌风物叙事大海报+开箱翻盖标语");
            if (plan.CompactLuxuryCompliance)
                notes.Add("奢品盒底采用极简克制单色合规标");
            if (plan.ForbiddenFeatureIcons.Count > 0)
                notes.Add(string.Format("隔离 {0} 项行业禁区图标防错配", plan.ForbiddenFeatureIcons.Count));
            if (notes.Count == 0)
                notes.Add("360° 跨折痕底色、暗纹与腰封基准线贯通全盒副面");
            return string.Join("；", notes.ToArray()) + "。";
        }

        private static string TopologyToKey(LayoutTopologyKind k)
        {
            switch (k)
            {
                case LayoutTopologyKind.SwissPosterGrid: return "swiss_poster_grid";
                case LayoutTopologyKind.ApothecaryLabelGrid: return "apothecary_label_grid";
                case LayoutTopologyKind.SplitColorPoster: return "split_color_poster";
                case LayoutTopologyKind.OrientalScrollPlaque: return "oriental_scroll_plaque";
                case LayoutTopologyKind.MonogramPatternFrame: return "monogram_pattern_frame";
                case LayoutTopologyKind.CyberTechBlueprint: return "cyber_tech_blueprint";
                case LayoutTopologyKind.CraftStampWoodcut: return "craft_stamp_woodcut";
                case LayoutTopologyKind.EditorialBleedType: return "editorial_bleed_type";
                case LayoutTopologyKind.FlavorSeriesMatrix: return "flavor_series_matrix";
                case LayoutTopologyKind.QuietLuxuryEmboss: return "quiet_luxury_emboss";
                case LayoutTopologyKind.BauhausModularPoster: return "bauhaus_modular_poster";
                case LayoutTopologyKind.WindowCutoutTheater: return "window_cutout_theater";
                default: return "swiss_poster_grid";
            }
        }

        private static string TypoLockupToKey(TypoLockupKind k)
        {
            switch (k)
            {
                case TypoLockupKind.OversizedDisplayBleed: return "oversized_display_bleed";
                case TypoLockupKind.VerticalCjkSeal: return "vertical_cjk_seal";
                case TypoLockupKind.CondensedAllCapsTracked: return "condensed_allcaps_tracked";
                case TypoLockupKind.SerifContrastEditorial: return "serif_contrast_editorial";
                case TypoLockupKind.TabularMonoData: return "tabular_mono_data";
                case TypoLockupKind.CalligraphyBadge: return "calligraphy_badge";
                case TypoLockupKind.GiantNumeralAnchor: return "giant_numeral_anchor";
                case TypoLockupKind.StackedBilingualBlock: return "stacked_bilingual_block";
                default: return "condensed_allcaps_tracked";
            }
        }

        private static string HeroMechanismToKey(HeroMechanismKind k)
        {
            switch (k)
            {
                case HeroMechanismKind.PhotoStudio: return "photo_studio";
                case HeroMechanismKind.BespokeIllustration: return "bespoke_illustration";
                case HeroMechanismKind.GuillochePattern: return "guilloche_pattern";
                case HeroMechanismKind.SuperTypography: return "super_typography";
                case HeroMechanismKind.ColorBlockGeometry: return "color_block_geometry";
                case HeroMechanismKind.DataInfographicSpec: return "data_infographic_spec";
                case HeroMechanismKind.MonogramEmblem: return "monogram_emblem";
                case HeroMechanismKind.MaterialTextureEmboss: return "material_texture_emboss";
                default: return "super_typography";
            }
        }

        private static string PatternToKey(SubstratePatternKind k)
        {
            switch (k)
            {
                case SubstratePatternKind.None: return "none";
                case SubstratePatternKind.GuillocheFine: return "guilloche_fine";
                case SubstratePatternKind.SongIceCrackle: return "song_ice_crackle";
                case SubstratePatternKind.CarbonTwill45: return "carbon_twill_45";
                case SubstratePatternKind.SwissDotMatrix: return "swiss_dot_matrix";
                case SubstratePatternKind.CopperEtchGrid: return "copper_etch_grid";
                case SubstratePatternKind.RicePaperCloudSilk: return "rice_paper_cloud_silk";
                case SubstratePatternKind.TopographicContour: return "topographic_contour";
                case SubstratePatternKind.MonogramDiamondLattice: return "monogram_diamond_lattice";
                default: return "none";
            }
        }

        private static string FormatTopologyZh(LayoutTopologyKind k)
        {
            switch (k)
            {
                case LayoutTopologyKind.SwissPosterGrid: return "瑞士海报网格 (SwissPosterGrid)";
                case LayoutTopologyKind.ApothecaryLabelGrid: return "院线药房网格 (ApothecaryLabelGrid)";
                case LayoutTopologyKind.SplitColorPoster: return "斜切撞色海报 (SplitColorPoster)";
                case LayoutTopologyKind.OrientalScrollPlaque: return "东方题签画卷 (OrientalScrollPlaque)";
                case LayoutTopologyKind.MonogramPatternFrame: return "高定扭索铭牌 (MonogramPatternFrame)";
                case LayoutTopologyKind.CyberTechBlueprint: return "碳纤机能蓝图 (CyberTechBlueprint)";
                case LayoutTopologyKind.CraftStampWoodcut: return "风土木刻版画 (CraftStampWoodcut)";
                case LayoutTopologyKind.EditorialBleedType: return "出血大字画册 (EditorialBleedType)";
                case LayoutTopologyKind.FlavorSeriesMatrix: return "一味一色矩阵 (FlavorSeriesMatrix)";
                case LayoutTopologyKind.QuietLuxuryEmboss: return "静奢盲压浮雕 (QuietLuxuryEmboss)";
                case LayoutTopologyKind.BauhausModularPoster: return "包豪斯模块海报 (BauhausModularPoster)";
                case LayoutTopologyKind.WindowCutoutTheater: return "景深橱窗剧场 (WindowCutoutTheater)";
                default: return k.ToString();
            }
        }

        private static string FormatTypoLockupZh(TypoLockupKind k)
        {
            switch (k)
            {
                case TypoLockupKind.OversizedDisplayBleed: return "超大出血展示字标";
                case TypoLockupKind.VerticalCjkSeal: return "东方右起竖排题签+朱砂印";
                case TypoLockupKind.CondensedAllCapsTracked: return "精密宽字距全大写排印";
                case TypoLockupKind.SerifContrastEditorial: return "高对比衬线编辑排印";
                case TypoLockupKind.TabularMonoData: return "等宽实验数据档案表";
                case TypoLockupKind.CalligraphyBadge: return "工坊印章粗衬线锁排";
                case TypoLockupKind.GiantNumeralAnchor: return "超级数字2.2×视觉主锚点";
                case TypoLockupKind.StackedBilingualBlock: return "中英叠排高张力字块";
                default: return k.ToString();
            }
        }

        private static string FormatHeroMechanismZh(HeroMechanismKind k)
        {
            switch (k)
            {
                case HeroMechanismKind.PhotoStudio: return "产品实拍棚拍舞台";
                case HeroMechanismKind.BespokeIllustration: return "定制多层工笔/木刻版画";
                case HeroMechanismKind.GuillochePattern: return "满底扭索暗纹+压边烫金铭牌";
                case HeroMechanismKind.SuperTypography: return "超级出血排印+声学/遥测视效";
                case HeroMechanismKind.ColorBlockGeometry: return "全出血撞色几何+风味可视化";
                case HeroMechanismKind.DataInfographicSpec: return "超级成分数字+临床信息图表";
                case HeroMechanismKind.MonogramEmblem: return "高定星轨徽章+首字母纹章";
                case HeroMechanismKind.MaterialTextureEmboss: return "特种纸盲压浮雕肌理";
                default: return k.ToString();
            }
        }

        private static string FormatContinuityZh(PanelContinuityKind k, BoxFormFactorKind formFactor)
        {
            switch (k)
            {
                case PanelContinuityKind.WrapBand360: return "360°跨面腰封贯通";
                case PanelContinuityKind.BleedEdgeType: return "跨折痕出血大字联动";
                case PanelContinuityKind.InnerLidStory:
                    if (formFactor == BoxFormFactorKind.CorrugatedMailer)
                        return "飞机盒开箱叙事+巨幅风物大海报";
                    if (formFactor == BoxFormFactorKind.RigidLidBase)
                        return "天地盖内盖叙事与四壁暗纹贯通";
                    if (formFactor == BoxFormFactorKind.FlatShallowTuck)
                        return "扁平大顶盖共主叙事+360°跨面贯通";
                    return "内盖叙事与跨面视觉呼应";
                case PanelContinuityKind.SubBoxFlavorColorCode: return "多子盒一味一色色码+24壁彩带";
                case PanelContinuityKind.SpineIndexCode: return "书脊序号索引联动";
                case PanelContinuityKind.FramedBackSpec: return "框式背面规格档案";
                case PanelContinuityKind.DiecutSleeveReveal: return "封套镂空渐进叙事";
                default: return k.ToString();
            }
        }

        private static string FormatFormFactorZh(BoxFormFactorKind k)
        {
            switch (k)
            {
                case BoxFormFactorKind.StandardPortrait: return "常规竖盒";
                case BoxFormFactorKind.TallSlender: return "修长瓶盒";
                case BoxFormFactorKind.WidePanoramic: return "超宽全景盒";
                case BoxFormFactorKind.FlatShallowTuck: return "扁平大顶盖插舌盒";
                case BoxFormFactorKind.RigidLidBase: return "天地盖精装盒";
                case BoxFormFactorKind.NestedMultiSubBox: return "母子多格礼盒";
                case BoxFormFactorKind.CorrugatedMailer: return "电商飞机盒";
                case BoxFormFactorKind.BookOrDrawer: return "书型/抽屉盒";
                default: return k.ToString();
            }
        }

        private static string FormatPatternZh(SubstratePatternKind k)
        {
            switch (k)
            {
                case SubstratePatternKind.None: return "无暗纹";
                case SubstratePatternKind.GuillocheFine: return "精密扭索花纹";
                case SubstratePatternKind.SongIceCrackle: return "宋瓷冰裂回纹";
                case SubstratePatternKind.CarbonTwill45: return "45°碳纤斜纹";
                case SubstratePatternKind.SwissDotMatrix: return "瑞士毫米点阵";
                case SubstratePatternKind.CopperEtchGrid: return "药房铜版微格";
                case SubstratePatternKind.RicePaperCloudSilk: return "宣纸云丝纤维";
                case SubstratePatternKind.TopographicContour: return "产区海拔等高线";
                case SubstratePatternKind.MonogramDiamondLattice: return "高定菱格暗纹";
                default: return k.ToString();
            }
        }

        private static string FormatPriceTierZh(string tier)
        {
            if (tier == "collectible") return "限量藏品级";
            if (tier == "luxury") return "高定顶奢级";
            if (tier == "premium") return "精品旗舰级";
            if (tier == "masstige") return "轻奢品质级";
            return "大众畅销级";
        }

        private static string FormatChannelZh(string channel)
        {
            if (channel == "dtc_unboxing") return "DTC开箱体验";
            if (channel == "boutique_gift") return "精品礼赠";
            if (channel == "ecommerce") return "电商展示";
            return "零售货架3秒锁睛";
        }

        private static string NormalizeKey(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";
            return raw.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
        }

        private static bool ContainsAny(string text, params string[] needles)
        {
            if (string.IsNullOrEmpty(text) || needles == null)
                return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (!string.IsNullOrEmpty(needles[i]) && text.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string ExtractNeighborhood(string text, int index, int radius)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            int start = Math.Max(0, index - radius);
            int end = Math.Min(text.Length, index + radius);
            return text.Substring(start, Math.Max(0, end - start));
        }

        private static Color ParseHexOrFallback(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return fallback;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6)
                return fallback;
            int val;
            if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                return fallback;
            return Color.FromArgb(255, (val >> 16) & 0xFF, (val >> 8) & 0xFF, val & 0xFF); // plugin-lint: allow-canvas-color
        }

        private static string ColorToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        private static double ComputeRelLuminance(Color c)
        {
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
        }

        private static Color AdjustBrightness(Color c, float factor)
        {
            int r = ClampByte((int)Math.Round(c.R * factor));
            int g = ClampByte((int)Math.Round(c.G * factor));
            int b = ClampByte((int)Math.Round(c.B * factor));
            return Color.FromArgb(c.A, r, g, b); // plugin-lint: allow-canvas-color
        }

        private static Color BlendColor(Color from, Color to, float t)
        {
            float f = t < 0f ? 0f : (t > 1f ? 1f : t);
            int r = ClampByte((int)Math.Round(from.R + (to.R - from.R) * f));
            int g = ClampByte((int)Math.Round(from.G + (to.G - from.G) * f));
            int b = ClampByte((int)Math.Round(from.B + (to.B - from.B) * f));
            return Color.FromArgb(from.A, r, g, b); // plugin-lint: allow-canvas-color
        }

        private static byte ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        private static float ClampF(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        /// <summary>检测当前简报的品牌/产品名是否为空白或仍停留在默认示例占位文案。</summary>
        public static bool IsPlaceholderBrandOrProduct(PackagingBrief brief)
        {
            if (brief == null)
                return true;

            string brand = (brief.BrandName ?? "").Trim();
            string prod = (brief.ProductName ?? "").Trim();
            if (string.IsNullOrEmpty(brand) && string.IsNullOrEmpty(prod))
                return true;

            for (int i = 0; i < PackagingPresets.Categories.Length; i++)
            {
                ProductCategoryPreset c = PackagingPresets.Categories[i];
                if (c == null) continue;
                bool brandMatch = !string.IsNullOrEmpty(brand)
                    && string.Equals(brand, (c.DefaultBrandName ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
                bool prodMatch = !string.IsNullOrEmpty(prod)
                    && string.Equals(prod, (c.DefaultProductName ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
                if (brandMatch && prodMatch)
                    return true;
            }
            return false;
        }

        /// <summary>深度拆解当前包装设计需求缺失的关键要素，供 Stage 1 澄清追问使用。</summary>
        public static List<string> CollectMissingCriticalFields(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            bool hasProductPhoto,
            bool hasRetouchedProduct,
            bool hasClearPrompt)
        {
            List<string> missing = new List<string>();
            PackagingBrief b = brief ?? new PackagingBrief();

            if (string.IsNullOrWhiteSpace(b.BrandName) && string.IsNullOrWhiteSpace(b.ProductName))
                missing.Add("品牌名与产品名称");
            else if (IsPlaceholderBrandOrProduct(b))
                missing.Add("实际品牌/产品文案（当前为示例占位）");

            if (!hasClearPrompt
                && PackagingPresets.IsPromptDriven(b.StyleKey)
                && PackagingPresets.IsPromptDriven(b.LayoutTemplateKey)
                && NormalizeLayoutDirection(b.LayoutDirection) == "auto")
            {
                missing.Add("视觉风格、色调与构图方向");
            }

            if (string.IsNullOrWhiteSpace(b.SellingPoints) && string.IsNullOrWhiteSpace(b.Tagline))
                missing.Add("核心卖点或副标题");

            if (hasProductPhoto && !hasRetouchedProduct)
                missing.Add("产品图商业棚拍精修偏好");

            if (dieline == null || !dieline.HasDieline)
                missing.Add("包装刀线盒型与尺寸");

            if (string.IsNullOrWhiteSpace(b.TargetMarket)
                && (b.GetEffectiveCertificationIds().Count == 0))
            {
                missing.Add("目标市场与认证标识");
            }

            return missing;
        }

        /// <summary>生成 4 阶段 AI 位图转曲流水线的下一步执行摘要。</summary>
        public static string BuildRecommendedPipelineSummary(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            bool hasProductPhoto,
            bool hasRetouchedProduct,
            bool hasFlatBitmap,
            bool needsClarification)
        {
            if (needsClarification)
                return "阶段 1/4（需求澄清）：请先确认缺失的关键风格/文案/产品图偏好，确认后自动进入 AI 精修 → 平面位图生成 → 排版转曲。";
            if (hasProductPhoto && !hasRetouchedProduct)
                return "阶段 2/4（产品图精修）：已检测到客户上传的产品实拍图，建议先调用中转站生图模型精修去杂底与棚拍布光，再生成包装平面位图。";
            if (!hasFlatBitmap)
                return "阶段 3/4（平面位图生成）：需求已就绪，调用中转站生图模型生成商业级包装平面设计位图（预留文字留白区）。";
            return "阶段 4/4（位图优化排版与转曲）：基于生成的包装位图分析像素亮暗与留白区，优化排版并将全部文字、条码与认证图标转为矢量曲线导出。";
        }
    }
}
