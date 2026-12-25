using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    public sealed class AestheticDimensionScore
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public double Score { get; set; }
        public double MaxScore { get; set; }
        public string Summary { get; set; }

        public AestheticDimensionScore()
        {
            Id = "";
            Name = "";
            Summary = "";
        }
    }

    public sealed class AestheticAuditPenalty
    {
        public string Code { get; set; }
        public string Name { get; set; }
        public double Deduction { get; set; }
        public string Severity { get; set; }
        public string FixHint { get; set; }

        public AestheticAuditPenalty()
        {
            Code = "";
            Name = "";
            Severity = "medium";
            FixHint = "";
        }
    }

    public sealed class RenderedTextMetric
    {
        public string ZoneKey { get; set; }
        public string RoleTag { get; set; }
        public string Text { get; set; }
        public float FontSizePx { get; set; }
        public double PhysicalHeightMm { get; set; }
        public RectangleF BoundsPx { get; set; }
        public RectangleF PanelBoundsPx { get; set; }

        public RenderedTextMetric()
        {
            ZoneKey = "";
            RoleTag = "";
            Text = "";
        }
    }

    public sealed class RenderTelemetry
    {
        public double PxPerMm { get; set; }
        public bool HasProductPhoto { get; set; }
        public string PrimaryZoneKey { get; set; }
        public List<RenderedTextMetric> RenderedTexts { get; set; }
        public HashSet<string> UsedFeatureIcons { get; set; }
        public List<Color> SubBoxRepresentativeColors { get; set; }

        public RenderTelemetry()
        {
            PxPerMm = 1.0;
            PrimaryZoneKey = "front";
            RenderedTexts = new List<RenderedTextMetric>();
            UsedFeatureIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            SubBoxRepresentativeColors = new List<Color>();
        }
    }

    public sealed class CritiqueIssue
    {
        public string Code { get; set; }
        public string Severity { get; set; }
        public string ZoneKey { get; set; }
        public string Message { get; set; }
        public double Deduction { get; set; }
        public string SuggestedAction { get; set; }

        public CritiqueIssue()
        {
            Code = "";
            Severity = "medium";
            ZoneKey = "";
            Message = "";
            SuggestedAction = "";
        }
    }

    public sealed class PixelAuditMetrics
    {
        public double PrimaryInkCoveragePct { get; set; }
        public double LargestEmptyVoidRatio { get; set; }
        public double QuadrantBalanceScore { get; set; }
        public double EdgeBleedViolationRatio { get; set; }
        public double MinTitleHeightMm { get; set; }
        public double MinBodyHeightMm { get; set; }
        public double WorstSecondaryInkCoveragePct { get; set; }
        public string WorstSecondaryZoneKey { get; set; }
        public double SubBoxColorVariance { get; set; }
        public double LuminanceEntropyBits { get; set; }

        public PixelAuditMetrics()
        {
            WorstSecondaryZoneKey = "";
        }
    }

    public sealed class AestheticAuditReport
    {
        public double RawScore { get; set; }
        public double TotalPenalty { get; set; }
        public double FinalScore { get; set; }
        public string Grade { get; set; }
        public string GradeLabel { get; set; }
        public string IndustryId { get; set; }
        public string IndustryName { get; set; }
        public double EstimatedTacPercent { get; set; }
        public double MaxTacLimitPercent { get; set; }
        public double BodyWcagContrast { get; set; }
        public double BodyApcaLc { get; set; }
        public string BestMatsudaTemplate { get; set; }
        public bool HasVibratingColorRisk { get; set; }
        public List<AestheticDimensionScore> Dimensions { get; set; }
        public List<AestheticAuditPenalty> Penalties { get; set; }
        public List<string> QuickFixSuggestions { get; set; }
        public string BadgeSummaryText { get; set; }

        // V3 Pixel-Level Strict Aesthetic Audit Extensions
        public bool IsPixelAudited { get; set; }
        public PixelAuditMetrics PixelMetrics { get; set; }
        public List<CritiqueIssue> CritiqueIssues { get; set; }
        public int RefinementRoundsApplied { get; set; }
        public string TopologyUsed { get; set; }
        public string LogicSummaryLine { get; set; }

        public AestheticAuditReport()
        {
            Grade = "B";
            GradeLabel = "可用待精修";
            IndustryId = "";
            IndustryName = "";
            BestMatsudaTemplate = "Y";
            BadgeSummaryText = "";
            Dimensions = new List<AestheticDimensionScore>();
            Penalties = new List<AestheticAuditPenalty>();
            QuickFixSuggestions = new List<string>();
            IsPixelAudited = false;
            PixelMetrics = new PixelAuditMetrics();
            CritiqueIssues = new List<CritiqueIssue>();
            RefinementRoundsApplied = 0;
            TopologyUsed = "";
            LogicSummaryLine = "";
        }
    }

    /// <summary>
    /// 零依赖量化审美与印刷安全审查引擎。
    /// 实现 WCAG 2.1、APCA 0.0.98G-4g、UCR/GCR TAC 估算、Albers 振动边界拦截、
    /// Matsuda 7 大色相模板匹配，以及 D1–D8（满分 100）+ P01–P12 反土味扣分红线。
    /// </summary>
    public static class PackagingAestheticEngine
    {
        // APCA 0.0.98G-4g official constants (Myndex)
        private const double ApcaMainTrc = 2.4;
        private const double ApcaSRco = 0.2126729;
        private const double ApcaSGco = 0.7151522;
        private const double ApcaSBco = 0.0721750;
        private const double ApcaBlkThrs = 0.022;
        private const double ApcaBlkClmp = 1.414;
        private const double ApcaDeltaYMin = 0.0005;
        private const double ApcaNormBg = 0.56;
        private const double ApcaNormTxt = 0.57;
        private const double ApcaRevTxt = 0.62;
        private const double ApcaRevBg = 0.65;
        private const double ApcaScaleBoW = 1.14;
        private const double ApcaScaleWoB = 1.14;
        private const double ApcaLoBoWOffset = 0.027;
        private const double ApcaLoWoBOffset = 0.027;
        private const double ApcaLoClip = 0.1;

        /// <summary>
        /// 评估当前简报 + 设计系统 + 刀线结构 + 匹配行业的量化审美健康度（零依赖，耗时 &lt; 2ms）。
        /// 任何参数允许为 null（自动安全兜底）。
        /// </summary>
        public static AestheticAuditReport Evaluate(
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            DielineDesignSnapshot dieline,
            IndustryMatchResult industry)
        {
            AestheticAuditReport report = new AestheticAuditReport();
            IndustryMatchResult matched = industry ?? PackagingIndustryCatalog.MatchIndustry(brief, dieline);
            IndustryDnaProfile profile = (matched != null && matched.Profile != null)
                ? matched.Profile
                : PackagingIndustryCatalog.AllIndustries[0];

            report.IndustryId = profile.IndustryId;
            report.IndustryName = profile.DisplayName;
            report.MaxTacLimitPercent = profile.MaxTacPercent > 0.0 ? profile.MaxTacPercent : 300.0;

            Color ground = sys != null ? sys.Ground : ParseHexSafe(profile.GroundHex, Color.FromArgb(245, 245, 242)); // plugin-lint: allow-canvas-color
            Color secondary = sys != null ? sys.Secondary : ParseHexSafe(profile.SecondaryHex, Color.FromArgb(226, 226, 221)); // plugin-lint: allow-canvas-color
            Color accent = sys != null ? sys.Accent : ParseHexSafe(profile.AccentHex, Color.FromArgb(28, 28, 30)); // plugin-lint: allow-canvas-color
            Color inkPrimary = sys != null ? sys.InkPrimary : ParseHexSafe(profile.InkHex, Color.FromArgb(28, 28, 30)); // plugin-lint: allow-canvas-color
            Color inkSecondary = sys != null ? sys.InkSecondary : BlendColor(inkPrimary, ground, 0.25);
            Color sealColor = sys != null ? sys.SealColor : accent;

            bool enableColor = sys == null || sys.EnableColorCraft;
            bool enableLayout = sys == null || sys.EnableLayoutGrid;
            bool enableType = sys == null || sys.EnableTypography;
            bool enableGraphics = sys == null || sys.EnableGraphicsIcons;
            bool enableCompliance = sys == null || sys.EnableComplianceSpec;

            List<string> sellingLines = brief != null ? brief.GetSellingPointLines() : new List<string>();
            int certCount = brief != null ? brief.GetEffectiveCertificationIds().Count : 0;
            string customPrompt = brief != null ? (brief.CustomPrompt ?? "") : "";
            string lowPrompt = customPrompt.ToLowerInvariant();
            bool hasPrompt = !string.IsNullOrWhiteSpace(customPrompt);
            bool hasProduct = brief != null && !string.IsNullOrWhiteSpace(brief.ProductName);
            bool hasBrand = brief != null && !string.IsNullOrWhiteSpace(brief.BrandName);
            bool hasTagline = brief != null && !string.IsNullOrWhiteSpace(brief.Tagline);

            double primaryW = 100.0;
            double primaryH = 100.0;
            double aspectRatio = 1.0;
            bool hasDieline = dieline != null && dieline.HasDieline;
            if (hasDieline)
            {
                GetPrimaryFaceDimensions(dieline, out primaryW, out primaryH);
                aspectRatio = primaryH > 0.1 ? (primaryW / primaryH) : 1.0;
            }

            // Core metrics
            double bodyCr = ComputeWcagContrast(inkPrimary, ground);
            double bodyLc = ComputeApcaLc(inkPrimary, ground);
            double absLc = Math.Abs(bodyLc);
            double secCr = ComputeWcagContrast(inkSecondary, ground);
            report.BodyWcagContrast = Math.Round(bodyCr, 2);
            report.BodyApcaLc = Math.Round(bodyLc, 1);

            double tacGround = ComputeEstimatedTacPercent(ground);
            double tacSecondary = ComputeEstimatedTacPercent(secondary);
            double tacAccent = ComputeEstimatedTacPercent(accent);
            double tacInk = ComputeEstimatedTacPercent(inkPrimary);
            double worstTac = Math.Max(Math.Max(tacGround, tacSecondary), Math.Max(tacAccent, tacInk));
            report.EstimatedTacPercent = Math.Round(worstTac, 1);

            bool vibSecAccent = CheckVibratingBoundary(secondary, accent);
            bool vibGroundAccent = CheckVibratingBoundary(ground, accent);
            bool vibGroundSec = CheckVibratingBoundary(ground, secondary);
            report.HasVibratingColorRisk = vibSecAccent || vibGroundAccent || vibGroundSec;

            double matsudaError;
            string bestTemplate = EvaluateBestMatsudaTemplate(
                new Color[] { ground, secondary, accent, sealColor },
                out matsudaError);
            report.BestMatsudaTemplate = bestTemplate;

            // Count distinct chromatic hue clusters & high-sat colors
            List<Color> palette = new List<Color>();
            palette.Add(ground);
            palette.Add(secondary);
            palette.Add(accent);
            palette.Add(inkPrimary);
            if (sys != null)
            {
                palette.Add(sealColor);
                if (sys.ExtractedPromptHexColors != null)
                {
                    for (int i = 0; i < sys.ExtractedPromptHexColors.Count; i++)
                    {
                        Color parsed;
                        if (TryParseHex(sys.ExtractedPromptHexColors[i], out parsed))
                            palette.Add(parsed);
                    }
                }
            }

            int highSatClusters = CountHighSatHueClusters(palette, 0.68);
            int totalHueClusters = CountHighSatHueClusters(palette, 0.22);

            // ==================== D1: 构图与三分法/锚点 (14) ====================
            double sAnchor = enableLayout ? (aspectRatio >= 2.2 || aspectRatio <= 0.45 ? 0.84 : 0.94) : 0.72;
            double sMargin = profile.MarginTargetPct >= 6.0 && profile.MarginTargetPct <= 18.0 ? 0.94 : 0.76;
            if (hasDieline && Math.Min(primaryW, primaryH) < 35.0)
                sMargin *= 0.88;
            double sScale = profile.FocalAreaTargetPct >= 16.0 && profile.FocalAreaTargetPct <= 48.0 ? 0.93 : 0.75;
            double d1Score = 14.0 * (0.50 * sAnchor + 0.25 * sMargin + 0.25 * sScale);
            if (hasProduct) d1Score = Math.Min(14.0, d1Score + 0.35);
            report.Dimensions.Add(CreateDim("D1", "构图与三分法/锚点", d1Score, 14.0,
                string.Format("焦点约{0:0}% · 边距{1:0.#}% · 长宽比{2:0.00}",
                    profile.FocalAreaTargetPct, profile.MarginTargetPct, aspectRatio)));

            // ==================== D2: 视觉平衡与重心稳定 (12) ====================
            double bLR = enableLayout ? 0.92 : 0.70;
            double bTB = (aspectRatio >= 2.5 || aspectRatio <= 0.40) ? 0.82 : 0.90;
            double sCm = 0.90;
            if (sys != null && (sys.HeroMotif == HeroMotifKind.CelestialMoon || sys.HeroMotif == HeroMotifKind.EditorialType))
                sCm = 0.95;
            if (sellingLines.Count > 6)
                bTB *= 0.86;
            double d2Score = 12.0 * (0.45 * bLR + 0.25 * bTB + 0.30 * sCm);
            report.Dimensions.Add(CreateDim("D2", "视觉平衡与重心稳定", d2Score, 12.0,
                string.Format("左右均衡{0:0}% · 光学中心(0.50,0.46)", bLR * 100.0)));

            // ==================== D3: 负空间与覆盖率 (14) ====================
            double wsTargetMid = (profile.WhitespaceMinPct + profile.WhitespaceMaxPct) * 0.5;
            double estimatedWs = EstimateWhitespacePct(profile, sellingLines.Count, certCount, hasTagline);
            double sWs = TrapezoidScore(estimatedWs, profile.WhitespaceMinPct, profile.WhitespaceMaxPct, 14.0);
            double sEdge = sellingLines.Count <= 4 ? 0.92 : (sellingLines.Count <= 6 ? 0.76 : 0.58);
            double d3Score = 14.0 * (0.75 * sWs + 0.25 * sEdge);
            report.Dimensions.Add(CreateDim("D3", "负空间与覆盖率", d3Score, 14.0,
                string.Format("估算留白{0:0}%（行业目标{1:0}-{2:0}%，中值{3:0}%）",
                    estimatedWs, profile.WhitespaceMinPct, profile.WhitespaceMaxPct, wsTargetMid)));

            // ==================== D4: 色彩和谐与色域节制 (15) ====================
            double sMatsuda = Clamp01(1.0 - Math.Max(0.0, matsudaError - 8.0) / 36.0);
            double sK = totalHueClusters <= 2 ? 0.98 : (totalHueClusters == 3 ? 0.88 : (totalHueClusters == 4 ? 0.68 : 0.45));
            double sPccs = ComputeSaturationCohesion(ground, secondary, accent);
            double s603010 = enableColor ? (report.HasVibratingColorRisk ? 0.52 : 0.92) : 0.68;
            double d4Score = 15.0 * (0.45 * sMatsuda + 0.25 * sK + 0.15 * sPccs + 0.15 * s603010);
            report.Dimensions.Add(CreateDim("D4", "色彩和谐与色域节制", d4Score, 15.0,
                string.Format("Matsuda {0} 偏离{1:0.0}° · 色相簇{2}{3}",
                    bestTemplate, matsudaError, totalHueClusters, report.HasVibratingColorRisk ? " · 振动风险" : "")));

            // ==================== D5: 排版层级与双轨对比 (14) ====================
            double crFactor = bodyCr >= 7.0 ? 1.0 : (bodyCr >= 4.5 ? 0.86 + (bodyCr - 4.5) * 0.056 : Math.Max(0.15, bodyCr / 4.5 * 0.72));
            double lcFactor = absLc >= 90.0 ? 1.0 : (absLc >= 75.0 ? 0.88 + (absLc - 75.0) * 0.008 : (absLc >= 60.0 ? 0.74 + (absLc - 60.0) * 0.0093 : Math.Max(0.15, absLc / 60.0 * 0.65)));
            double sRead = 0.50 * crFactor + 0.50 * lcFactor;
            if (secCr < 3.5) sRead *= 0.90;
            double sTypeScale = (profile.TypeScaleRatio >= 1.25 && profile.TypeScaleRatio <= 2.15) ? 0.93 : 0.74;
            int fontFamilyCount = CountConfiguredFontFamilies(sys);
            double sDisc = enableType ? (fontFamilyCount <= 2 ? 0.96 : (fontFamilyCount == 3 ? 0.82 : 0.60)) : 0.68;
            double d5Score = 14.0 * (0.50 * sRead + 0.25 * sTypeScale + 0.25 * sDisc);
            report.Dimensions.Add(CreateDim("D5", "排版层级与双轨对比", d5Score, 14.0,
                string.Format("CR {0:0.00}:1 · Lc {1:0.0} · 字阶比{2:0.00}",
                    bodyCr, bodyLc, profile.TypeScaleRatio)));

            // ==================== D6: 网格对齐熵与防重叠 (12) ====================
            double sEnt = enableLayout ? 0.92 : 0.64;
            double sAli = enableLayout ? 0.94 : 0.66;
            double sOve = sellingLines.Count <= 5 ? 0.95 : (sellingLines.Count <= 7 ? 0.80 : 0.62);
            double sRot = ContainsAny(lowPrompt, new string[] { "歪斜", "杂乱旋转", "倾斜贴纸", "tilted badge" }) ? 0.60 : 1.0;
            double d6Score = 12.0 * (0.35 * sEnt + 0.25 * sAli + 0.30 * sOve + 0.10 * sRot);
            report.Dimensions.Add(CreateDim("D6", "网格对齐熵与防重叠", d6Score, 12.0,
                enableLayout ? "瑞士栅格锁格启用 · 零无意倾角" : "版式网格模块未启用"));

            // ==================== D7: 显著避让与 3 秒层级 (10) ====================
            double sOcc = sellingLines.Count <= 4 ? 0.94 : (sellingLines.Count <= 6 ? 0.78 : 0.56);
            double sHier = (hasBrand && hasProduct) ? 0.94 : (hasProduct ? 0.82 : 0.66);
            double sUti = enableGraphics ? 0.90 : 0.74;
            double d7Score = 10.0 * (0.45 * sOcc + 0.30 * sHier + 0.25 * sUti);
            report.Dimensions.Add(CreateDim("D7", "显著避让与3秒层级", d7Score, 10.0,
                string.Format("卖点{0}条 · 认证{1}枚 · L1/L2/L3清晰度{2:0}%",
                    sellingLines.Count, certCount, sHier * 100.0)));

            // ==================== D8: 印刷合规与色彩工程 (9) ====================
            double tacExcess = Math.Max(0.0, worstTac - report.MaxTacLimitPercent);
            double sTac = tacExcess <= 0.0 ? 0.98 : Clamp01(1.0 - tacExcess / 60.0);
            bool hasNeonFluorescent = HasFluorescentRgbRisk(ground) || HasFluorescentRgbRisk(secondary) || HasFluorescentRgbRisk(accent);
            double sGamut = hasNeonFluorescent ? 0.55 : 0.92;
            double sSpec = enableCompliance ? (hasDieline && dieline.PaperThicknessMm > 0.0 ? 0.96 : 0.86) : 0.62;
            double d8Score = 9.0 * (0.45 * sTac + 0.30 * sGamut + 0.25 * sSpec);
            report.Dimensions.Add(CreateDim("D8", "印刷合规与色彩工程", d8Score, 9.0,
                string.Format("峰值TAC {0:0}% / 上限{1:0}%（{2}）",
                    worstTac, report.MaxTacLimitPercent, profile.DefaultSubstrate)));

            double rawTotal = 0.0;
            for (int i = 0; i < report.Dimensions.Count; i++)
                rawTotal += report.Dimensions[i].Score;
            report.RawScore = Math.Round(Clamp(rawTotal, 0.0, 100.0), 1);

            // ==================== P01–P12 反土味 / 去 AI 垃圾感红线 ====================
            // P01: 彩虹霓虹渐变垃圾感 (-12)
            if (highSatClusters >= 4 || ContainsAny(lowPrompt, new string[] { "彩虹渐变", "霓虹渐变", "炫彩极光", "rainbow gradient", "neon rainbow" }))
            {
                AddPenalty(report, "P01", "彩虹霓虹渐变垃圾感", 12.0, "critical",
                    "收敛至 Matsuda i/V/Y 模板，背景饱和度压至 S < 0.20。");
            }

            // P02: 花底直压文字 (-10)
            if (ContainsAny(lowPrompt, new string[] { "满版照片压字", "复杂花底", "碎花满铺", "busy background behind text" })
                || (bodyCr < 3.2 && absLc < 45.0))
            {
                AddPenalty(report, "P02", "花底直压文字", 10.0, "critical",
                    "插入 55%–80% 不透明度衬底蒙层，或将文案移至低方差负空间。");
            }

            // P03: 正文低对比度 (-10)
            if (bodyCr < 4.5 || absLc < 60.0)
            {
                AddPenalty(report, "P03", "正文低对比度", 10.0, "critical",
                    string.Format("当前 CR={0:0.00}:1, |Lc|={1:0.0}，调用 EnsurePrintSafeContrast 自动拉升至安全线。", bodyCr, absLc));
            }

            // P04: 立体浮雕/重外发光 (-8)
            if (ContainsAny(lowPrompt, new string[] { "wordart", "外发光", "彩边发光", "厚重黑阴影", "斜角浮雕", "3d发光字", "heavy glow", "bevel emboss text" }))
            {
                AddPenalty(report, "P04", "立体浮雕/重外发光", 8.0, "high",
                    "移除夸张外发光与斜角浮雕，改用 1px 内描边或极淡环境接触影。");
            }

            // P05: 字体大杂烩 (-8)
            if (fontFamilyCount > 3 || ContainsAny(lowPrompt, new string[] { "混搭多种字体", "花哨艺术字", "multiple fancy fonts" }))
            {
                AddPenalty(report, "P05", "字体大杂烩", 8.0, "high",
                    "收敛为 1–2 套字体家族与 3–4 级模块化音程字阶。");
            }

            // P06: 爆墨死黑与超色域荧光 (-9)
            if (worstTac > report.MaxTacLimitPercent + 15.0 || (hasNeonFluorescent && HasFluorescentRgbRisk(ground)))
            {
                AddPenalty(report, "P06", "爆墨死黑与超色域荧光", 9.0, "high",
                    string.Format("峰值 TAC {0:0}% 超过承印物红线 {1:0}%+15%，请启用 GCR 黑版替代压降墨量。", worstTac, report.MaxTacLimitPercent));
            }

            // P07: 贴边窒息 (-7)
            if (profile.MarginTargetPct < 3.0 || (hasDieline && Math.Min(primaryW, primaryH) < 22.0))
            {
                AddPenalty(report, "P07", "贴边窒息", 7.0, "high",
                    "将核心文字与标识内缩至安全框 ≥ 5%（实物 ≥ 5mm）。");
            }

            // P08: 伪对齐微错位 (-6)
            if (!enableLayout && !hasPrompt)
            {
                AddPenalty(report, "P08", "伪对齐微错位风险", 6.0, "medium",
                    "启用版式构图模块，吸附 4/8px 与 12 列网格线并将无意倾角归零。");
            }

            // P09: 角标贴纸泛滥 (-6)
            if (certCount >= 7 || ContainsAny(lowPrompt, new string[] { "爆炸贴", "促销贴纸", "满屏徽章", "小红标贴满", "explosion sticker", "badge clutter" }))
            {
                AddPenalty(report, "P09", "角标贴纸泛滥", 6.0, "medium",
                    "正面仅保留 ≤ 2 枚主标识，其余合规图标统一收纳至背面/底栏单色矩阵。");
            }

            // P10: AI 塑料高光与伪噪点 (-7)
            bool harshPureBW = IsPureWhite(ground) && IsPureBlack(inkPrimary);
            if (ContainsAny(lowPrompt, new string[] { "塑料亮膜", "油腻高光", "紫青霓虹", "过曝hdr", "glossy plastic", "hdr neon" })
                || (harshPureBW && profile.IndustryId != "I01" && profile.IndustryId != "I08"))
            {
                AddPenalty(report, "P10", "AI 塑料高光/生硬纯黑白眩光", 7.0, "medium",
                    "改为温润纸感哑白（如 #F5F4F0）配深炭墨（#1C1C1E），压制过曝高光。");
            }

            // P11: 严重遮挡主视觉 (-9)
            if (sellingLines.Count >= 8 || (ContainsAny(lowPrompt, new string[] { "大字挡住产品", "文字铺满封面" })))
            {
                AddPenalty(report, "P11", "严重遮挡主视觉", 9.0, "critical",
                    "精简正面卖点至 ≤ 3 条，其余参数迁移至背面网格或低显著性负空间。");
            }

            // P12: 元素碰撞重叠 (-8)
            if (sellingLines.Count >= 7 && hasDieline && (primaryW * primaryH) < 4200.0)
            {
                AddPenalty(report, "P12", "元素碰撞重叠风险", 8.0, "high",
                    "小尺寸展示面须精简信息量并保留至少 1 个基准 Gutter 间距。");
            }

            // Vibrating color quick tip (non-duplicating)
            if (report.HasVibratingColorRisk)
            {
                report.QuickFixSuggestions.Add("检测到 Albers 振动边界风险：建议拉开明度差 |ΔL*| ≥ 24 或增加中性细线隔断。");
            }

            // Sum penalties & compute final score + grade
            double totalPenalty = 0.0;
            for (int i = 0; i < report.Penalties.Count; i++)
                totalPenalty += report.Penalties[i].Deduction;

            report.TotalPenalty = Math.Round(totalPenalty, 1);
            report.FinalScore = Math.Round(Clamp(report.RawScore - report.TotalPenalty, 0.0, 100.0), 1);

            if (report.FinalScore >= 90.0)
            {
                report.Grade = "S";
                report.GradeLabel = "大奖级";
            }
            else if (report.FinalScore >= 80.0)
            {
                report.Grade = "A";
                report.GradeLabel = "专业可交付";
            }
            else if (report.FinalScore >= 68.0)
            {
                report.Grade = "B";
                report.GradeLabel = "可用待精修";
            }
            else if (report.FinalScore >= 55.0)
            {
                report.Grade = "C";
                report.GradeLabel = "平庸有硬伤";
            }
            else
            {
                report.Grade = "D";
                report.GradeLabel = "土味警告";
            }

            report.BadgeSummaryText = string.Format("审美 {0:0} · {1}", report.FinalScore, report.Grade);

            // Populate quick fix suggestions (top actionable hints)
            if (report.QuickFixSuggestions.Count < 3)
            {
                for (int i = 0; i < report.Penalties.Count && report.QuickFixSuggestions.Count < 3; i++)
                {
                    if (!string.IsNullOrEmpty(report.Penalties[i].FixHint))
                        report.QuickFixSuggestions.Add(report.Penalties[i].FixHint);
                }
            }
            if (report.QuickFixSuggestions.Count == 0)
            {
                report.QuickFixSuggestions.Add(string.Format("当前配色与 {0} 行业 DNA 高度契合，建议保持纸感留白直接出稿。", profile.DisplayName));
            }

            return report;
        }

        /// <summary>
        /// 印刷级双轨对比度自愈：若前景色对底色未达标（WCAG CR 与 APCA |Lc|），
        /// 保持原色相倾向沿明度阶逐级收敛至安全值，同时保护深墨色不突破 TAC 上限。
        /// </summary>
        public static Color EnsurePrintSafeContrast(
            Color foreground,
            Color background,
            double minWcagRatio = 4.5,
            double minApcaLc = 60.0,
            double maxTacPercent = 300.0)
        {
            double curCr = ComputeWcagContrast(foreground, background);
            double curLc = Math.Abs(ComputeApcaLc(foreground, background));
            double limit = maxTacPercent > 0.0 ? maxTacPercent : 300.0;

            if (curCr >= minWcagRatio && curLc >= minApcaLc)
                return ClampColorToTac(foreground, limit);

            double bgLum = ComputeRelativeLuminance(background);
            bool darkenFg = bgLum > 0.40;
            Color target = darkenFg
                ? Color.FromArgb(foreground.A, 20, 20, 23)     // plugin-lint: allow-canvas-color
                : Color.FromArgb(foreground.A, 246, 244, 238); // plugin-lint: allow-canvas-color

            // Step gently along tint toward safe dark/warm-ivory pole
            for (int step = 1; step <= 18; step++)
            {
                double t = step / 18.0;
                Color candidate = BlendColor(foreground, target, t);
                if (darkenFg)
                    candidate = ClampColorToTac(candidate, limit);

                if (ComputeWcagContrast(candidate, background) >= minWcagRatio
                    && Math.Abs(ComputeApcaLc(candidate, background)) >= minApcaLc)
                {
                    return candidate;
                }
            }

            // Try opposite polarity for extreme mid-gray backgrounds
            Color altTarget = darkenFg
                ? Color.FromArgb(foreground.A, 245, 243, 238) // plugin-lint: allow-canvas-color
                : Color.FromArgb(foreground.A, 20, 22, 26);   // plugin-lint: allow-canvas-color

            double bestPrimaryCr = ComputeWcagContrast(target, background);
            double bestAltCr = ComputeWcagContrast(altTarget, background);
            Color winner = bestAltCr > bestPrimaryCr ? altTarget : target;
            if (ComputeRelativeLuminance(winner) < 0.25)
                winner = ClampColorToTac(winner, limit);
            return winner;
        }

        /// <summary>计算 WCAG 2.1 相对亮度对比度（1.0 .. 21.0）。</summary>
        public static double ComputeWcagContrast(Color a, Color b)
        {
            double l1 = ComputeRelativeLuminance(a);
            double l2 = ComputeRelativeLuminance(b);
            double lighter = Math.Max(l1, l2);
            double darker = Math.Min(l1, l2);
            return (lighter + 0.05) / (darker + 0.05);
        }

        /// <summary>计算 APCA 0.0.98G-4g 感知极性对比度 Lc（正值=浅底深字 BoW，负值=深底浅字 WoB）。</summary>
        public static double ComputeApcaLc(Color foreground, Color background)
        {
            double yTxt = ApcaLuminance(foreground);
            double yBg = ApcaLuminance(background);

            // Soft clamp dark values
            if (yTxt < ApcaBlkThrs)
                yTxt += Math.Pow(ApcaBlkThrs - yTxt, ApcaBlkClmp);
            if (yBg < ApcaBlkThrs)
                yBg += Math.Pow(ApcaBlkThrs - yBg, ApcaBlkClmp);

            if (Math.Abs(yBg - yTxt) < ApcaDeltaYMin)
                return 0.0;

            double sapc;
            double outputContrast;
            if (yBg > yTxt)
            {
                // Black on White (positive)
                sapc = (Math.Pow(yBg, ApcaNormBg) - Math.Pow(yTxt, ApcaNormTxt)) * ApcaScaleBoW;
                outputContrast = sapc < ApcaLoClip ? 0.0 : (sapc - ApcaLoBoWOffset) * 100.0;
            }
            else
            {
                // White on Black (negative)
                sapc = (Math.Pow(yBg, ApcaRevBg) - Math.Pow(yTxt, ApcaRevTxt)) * ApcaScaleWoB;
                outputContrast = sapc > -ApcaLoClip ? 0.0 : (sapc + ApcaLoWoBOffset) * 100.0;
            }
            return outputContrast;
        }

        /// <summary>使用 UCR/GCR（k=0.80）估算单色 sRGB 的近似 CMYK 总墨量 TAC%（0..400）。</summary>
        public static double ComputeEstimatedTacPercent(Color color)
        {
            double r = color.R / 255.0;
            double g = color.G / 255.0;
            double b = color.B / 255.0;
            double maxRgb = Math.Max(r, Math.Max(g, b));
            double k0 = 1.0 - maxRgb;
            double k = Clamp(0.80 * k0, 0.0, 1.0);
            double denom = Math.Max(1.0 - k, 1e-4);

            double c = Clamp((1.0 - r - k) / denom, 0.0, 1.0);
            double m = Clamp((1.0 - g - k) / denom, 0.0, 1.0);
            double y = Clamp((1.0 - b - k) / denom, 0.0, 1.0);

            return (c + m + y + k) * 100.0;
        }

        /// <summary>检测相邻两色是否触发 Albers 振动边界风险（高彩度、补色对立、低明度差）。</summary>
        public static bool CheckVibratingBoundary(Color a, Color b)
        {
            double h1, s1, l1;
            double h2, s2, l2;
            RgbToHsl(a, out h1, out s1, out l1);
            RgbToHsl(b, out h2, out s2, out l2);

            if (s1 <= 0.60 || s2 <= 0.60)
                return false;

            double dh = HueDistance(h1, h2);
            if (dh < 135.0 || dh > 225.0)
                return false;

            double cr = ComputeWcagContrast(a, b);
            return Math.Abs(l1 - l2) < 0.14 || cr < 1.5;
        }

        /// <summary>对指定设计系统执行一键无破坏对比度/TAC/振动色自愈（不覆盖用户显式高对比品牌色）。</summary>
        public static void AutoRepairSystemColors(ResolvedDesignSystem sys, double maxTacPercent)
        {
            if (sys == null)
                return;

            double limit = maxTacPercent > 0.0 ? maxTacPercent : 300.0;

            // Only touch Ground / Secondary / Accent when NOT explicitly locked by prompt hex colors
            if (!sys.HasExplicitPromptColors)
            {
                if (ComputeEstimatedTacPercent(sys.Ground) > limit + 10.0)
                    sys.Ground = ClampColorToTac(sys.Ground, limit);
                if (ComputeEstimatedTacPercent(sys.Secondary) > limit + 10.0)
                    sys.Secondary = ClampColorToTac(sys.Secondary, limit);
                if (ComputeEstimatedTacPercent(sys.Accent) > limit + 10.0)
                    sys.Accent = ClampColorToTac(sys.Accent, limit);

                if (CheckVibratingBoundary(sys.Secondary, sys.Accent))
                {
                    // Gently shift accent luminance without losing hue family
                    double secLum = ComputeRelativeLuminance(sys.Secondary);
                    Color pole = secLum > 0.40
                        ? Color.FromArgb(sys.Accent.A, 28, 28, 32)   // plugin-lint: allow-canvas-color
                        : Color.FromArgb(sys.Accent.A, 240, 236, 228); // plugin-lint: allow-canvas-color
                    sys.Accent = BlendColor(sys.Accent, pole, 0.28);
                }
            }

            // Always safeguard text & compliance readability (preserves explicit Ground/Secondary/Accent values)
            sys.InkPrimary = EnsurePrintSafeContrast(sys.InkPrimary, sys.Ground, 4.5, 60.0, limit);
            sys.InkSecondary = EnsurePrintSafeContrast(sys.InkSecondary, sys.Ground, 4.5, 60.0, limit);
            sys.InkMuted = EnsurePrintSafeContrast(sys.InkMuted, sys.Ground, 3.2, 45.0, limit);
            sys.OnSecondary = EnsurePrintSafeContrast(sys.OnSecondary, sys.Secondary, 4.5, 60.0, limit);
            sys.OnAccent = EnsurePrintSafeContrast(sys.OnAccent, sys.Accent, 4.5, 60.0, limit);
            sys.ComplianceInk = EnsurePrintSafeContrast(sys.ComplianceInk, sys.Ground, 4.5, 60.0, limit);
        }

        // ==================== V3 True Pixel-Level Strict Aesthetic Critic ====================

        private sealed class PixelSurface
        {
            public byte[] Bgra;
            public int Width;
            public int Height;
            public int Stride;
        }

        private sealed class PrimaryPixelStats
        {
            public double InkCoveragePct;
            public double LargestEmptyVoidRatio;
            public double QuadrantBalanceScore;
            public double TopHalfShare;
            public double BottomHalfShare;
            public double LeftHalfShare;
            public double RightHalfShare;
            public double CentroidX;
            public double CentroidY;
            public double LuminanceEntropyBits;
            public int ChromaticTierCount;
        }

        /// <summary>
        /// V3 真·像素级严苛审美评审官（LockBits + Marshal.Copy，纯 C# 5 零 /unsafe，耗时 &lt; 25ms）。
        /// 真实扫描渲染位图每个刀线面板像素与物理毫米排印遥测，杜绝虚假常数自嗨评分。
        /// 旧版空壳/荒漠稿落入 &lt; 55 分（D/C 级），高定多层次精修稿落在 80–93 分（A/S 级）。
        /// </summary>
        public static AestheticAuditReport EvaluateRenderedBitmap(
            Bitmap rendered,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            DielineDesignSnapshot dieline,
            IndustryMatchResult industry,
            DesignLogicPlan plan,
            RenderTelemetry telemetry)
        {
            if (rendered == null || rendered.Width < 8 || rendered.Height < 8)
            {
                AestheticAuditReport fallback = Evaluate(brief, sys, dieline, industry);
                fallback.IsPixelAudited = false;
                if (plan != null)
                {
                    fallback.TopologyUsed = plan.Topology.ToString();
                    fallback.LogicSummaryLine = PackagingDesignDirector.FormatLogicSummaryText(plan);
                }
                return fallback;
            }

            AestheticAuditReport report = new AestheticAuditReport();
            report.IsPixelAudited = true;

            IndustryMatchResult matched = industry ?? PackagingIndustryCatalog.MatchIndustry(brief, dieline);
            IndustryDnaProfile profile = (matched != null && matched.Profile != null)
                ? matched.Profile
                : PackagingIndustryCatalog.AllIndustries[0];

            report.IndustryId = (plan != null && !string.IsNullOrEmpty(plan.IndustryId)) ? plan.IndustryId : profile.IndustryId;
            report.IndustryName = (plan != null && !string.IsNullOrEmpty(plan.IndustryName)) ? plan.IndustryName : profile.DisplayName;
            report.MaxTacLimitPercent = profile.MaxTacPercent > 0.0 ? profile.MaxTacPercent : 300.0;
            report.TopologyUsed = plan != null ? plan.Topology.ToString() : "";
            report.LogicSummaryLine = plan != null ? PackagingDesignDirector.FormatLogicSummaryText(plan) : "";

            Color ground = sys != null ? sys.Ground : ParseHexSafe(profile.GroundHex, Color.FromArgb(245, 245, 242)); // plugin-lint: allow-canvas-color
            Color secondary = sys != null ? sys.Secondary : ParseHexSafe(profile.SecondaryHex, Color.FromArgb(226, 226, 221)); // plugin-lint: allow-canvas-color
            Color accent = sys != null ? sys.Accent : ParseHexSafe(profile.AccentHex, Color.FromArgb(28, 28, 30)); // plugin-lint: allow-canvas-color
            Color inkPrimary = sys != null ? sys.InkPrimary : ParseHexSafe(profile.InkHex, Color.FromArgb(28, 28, 30)); // plugin-lint: allow-canvas-color
            Color inkSecondary = sys != null ? sys.InkSecondary : BlendColor(inkPrimary, ground, 0.25);
            Color sealColor = sys != null ? sys.SealColor : accent;

            bool enableLayout = sys == null || sys.EnableLayoutGrid;
            bool enableCompliance = sys == null || sys.EnableComplianceSpec;
            bool hasProductPhoto = (telemetry != null && telemetry.HasProductPhoto) || (plan != null && plan.HasProductPhoto);

            // Color & print safety fundamentals
            double bodyCr = ComputeWcagContrast(inkPrimary, ground);
            double bodyLc = ComputeApcaLc(inkPrimary, ground);
            double absLc = Math.Abs(bodyLc);
            double secCr = ComputeWcagContrast(inkSecondary, ground);
            report.BodyWcagContrast = Math.Round(bodyCr, 2);
            report.BodyApcaLc = Math.Round(bodyLc, 1);

            double worstTac = Math.Max(
                Math.Max(ComputeEstimatedTacPercent(ground), ComputeEstimatedTacPercent(secondary)),
                Math.Max(ComputeEstimatedTacPercent(accent), ComputeEstimatedTacPercent(inkPrimary)));
            report.EstimatedTacPercent = Math.Round(worstTac, 1);

            report.HasVibratingColorRisk = CheckVibratingBoundary(secondary, accent)
                || CheckVibratingBoundary(ground, accent)
                || CheckVibratingBoundary(ground, secondary);

            double matsudaError;
            report.BestMatsudaTemplate = EvaluateBestMatsudaTemplate(
                new Color[] { ground, secondary, accent, sealColor },
                out matsudaError);

            List<Color> palette = new List<Color>();
            palette.Add(ground);
            palette.Add(secondary);
            palette.Add(accent);
            palette.Add(inkPrimary);
            palette.Add(sealColor);
            int totalHueClusters = CountHighSatHueClusters(palette, 0.22);

            // Lock bitmap once and copy BGRA bytes (zero /unsafe)
            PixelSurface surface = ExtractPixelSurface(rendered);

            // Robust mm -> px coordinate alignment (supports cleanBmp, previewBmp, and synthetic test bitmaps)
            double scaleX, scaleY, offX, offY, effectivePxPerMm;
            ComputeCanvasTransform(surface, dieline, telemetry, out scaleX, out scaleY, out offX, out offY, out effectivePxPerMm);

            DielinePanelZone primaryZone = SelectPrimaryZoneForAudit(dieline, telemetry);
            Rectangle primaryRect;
            double primaryAreaMm;
            double minPrimarySideMm;
            string primaryZoneKey;

            if (primaryZone != null)
            {
                primaryRect = MapZoneToPixelRect(primaryZone, scaleX, scaleY, offX, offY, surface.Width, surface.Height);
                primaryAreaMm = Math.Max(1.0, primaryZone.WidthMm * primaryZone.HeightMm);
                minPrimarySideMm = Math.Min(primaryZone.WidthMm, primaryZone.HeightMm);
                primaryZoneKey = !string.IsNullOrEmpty(primaryZone.Key) ? primaryZone.Key : (primaryZone.Role ?? "front");
            }
            else
            {
                primaryRect = new Rectangle(0, 0, surface.Width, surface.Height);
                primaryAreaMm = (surface.Width / Math.Max(0.1, effectivePxPerMm)) * (surface.Height / Math.Max(0.1, effectivePxPerMm));
                minPrimarySideMm = Math.Min(surface.Width, surface.Height) / Math.Max(0.1, effectivePxPerMm);
                primaryZoneKey = "front";
            }

            // 1-3, 8: Real pixel scan of primary face
            PrimaryPixelStats pStats = AnalyzePrimaryPanelPixels(surface, primaryRect);
            PixelAuditMetrics pm = report.PixelMetrics;
            pm.PrimaryInkCoveragePct = Math.Round(pStats.InkCoveragePct, 1);
            pm.LargestEmptyVoidRatio = Math.Round(pStats.LargestEmptyVoidRatio, 3);
            pm.QuadrantBalanceScore = Math.Round(pStats.QuadrantBalanceScore, 3);
            pm.LuminanceEntropyBits = Math.Round(pStats.LuminanceEntropyBits, 2);

            // 4-5: Physical mm typography & edge-bleed clipping from RenderTelemetry
            double minTitleMm = 0.0;
            double minBodyMm = 0.0;
            double edgeViolRatio = 0.0;
            int edgeViolCount = 0;
            int checkedTextBounds = 0;
            double worstEdgeGapMm = 99.0;
            string edgeViolZone = primaryZoneKey;

            EvaluateTextTelemetry(
                telemetry,
                effectivePxPerMm,
                out minTitleMm,
                out minBodyMm,
                out edgeViolRatio,
                out edgeViolCount,
                out checkedTextBounds,
                out worstEdgeGapMm,
                out edgeViolZone);

            pm.MinTitleHeightMm = Math.Round(minTitleMm, 2);
            pm.MinBodyHeightMm = Math.Round(minBodyMm, 2);
            pm.EdgeBleedViolationRatio = Math.Round(edgeViolRatio, 3);

            // Detect intentional clean pure-flat / frameless / minimalist / AI-cover-composite designs
            // so genuinely clean surfaces & serene whitespace flaps are NOT falsely punished as "monotonous" or "desert".
            string resolvedTex = plan != null ? PackagingDesignDirector.NormalizeTextureMode(plan.ResolvedTextureMode) : "auto";
            string resolvedDir = plan != null ? PackagingDesignDirector.NormalizeLayoutDirection(plan.ResolvedLayoutDirection) : "auto";
            bool isAiComposite = plan != null && plan.IsAiCoverComposite;
            bool isCleanPureFlat = plan != null && (
                isAiComposite
                || plan.PatternKind == SubstratePatternKind.None
                || resolvedTex == "pure_flat"
                || resolvedTex == "subtle_paper");
            bool isMinimalDirection = isAiComposite
                || resolvedDir == "minimal_frameless"
                || resolvedDir == "editorial_type"
                || resolvedDir == "oriental_open"
                || resolvedDir == "tech_poster";
            bool isCleanMinimalIntent = isCleanPureFlat || isMinimalDirection;

            // 6: Major secondary face anti-desert scan
            double worstSecInk = pm.PrimaryInkCoveragePct;
            string worstSecKey = "";
            string worstSecRole = "";
            double worstSecAreaRatio = 0.0;
            double worstInfoFaceInk = 100.0;
            string worstInfoFaceKey = "";
            double worstInfoFaceAreaRatio = 0.0;
            int majorSecondaryCount = 0;
            int majorInfoFaceCount = 0;
            double avgSecondaryInk = pm.PrimaryInkCoveragePct;
            List<DielinePanelZone> subBoxZones = new List<DielinePanelZone>();

            if (dieline != null && dieline.HasDieline && dieline.PanelZones != null && dieline.PanelZones.Count > 0)
            {
                double secSum = 0.0;
                worstSecInk = 100.0;

                // Locate back zone for reverse-tuck HX1 mirrored bottom alignment tolerance
                DielinePanelZone backZoneRef = null;
                for (int i = 0; i < dieline.PanelZones.Count; i++)
                {
                    DielinePanelZone bz = dieline.PanelZones[i];
                    if (bz != null && string.Equals((bz.Role ?? "").Trim(), "back", StringComparison.OrdinalIgnoreCase))
                    {
                        backZoneRef = bz;
                        break;
                    }
                }

                for (int i = 0; i < dieline.PanelZones.Count; i++)
                {
                    DielinePanelZone z = dieline.PanelZones[i];
                    if (z == null || z.WidthMm <= 2.0 || z.HeightMm <= 2.0)
                        continue;

                    string role = (z.Role ?? "").Trim().ToLowerInvariant();
                    if (role == "sub_box")
                        subBoxZones.Add(z);

                    if (ReferenceEquals(z, primaryZone))
                        continue;

                    if (!IsAuditedSecondaryRole(role))
                        continue;

                    double zArea = z.WidthMm * z.HeightMm;
                    double areaRatio = zArea / primaryAreaMm;
                    if (areaRatio < 0.25)
                        continue;

                    Rectangle zRect = MapZoneToPixelRect(z, scaleX, scaleY, offX, offY, surface.Width, surface.Height);
                    if (zRect.Width < 12 || zRect.Height < 12)
                        continue;

                    // Reverse-tuck HX1 tolerance: if 'bottom' lies in pure outer sheet white (>96% R,G,B>=248),
                    // mirror across to under 'back' (back.XMm, bottom.YMm) when the real box body is there.
                    if (role == "bottom" && backZoneRef != null
                        && Math.Abs(backZoneRef.WidthMm - z.WidthMm) <= Math.Max(10.0, z.WidthMm * 0.28)
                        && Math.Abs(backZoneRef.XMm - z.XMm) > 8.0)
                    {
                        double origWhiteFrac = ComputeOuterSheetWhiteFraction(surface, zRect);
                        if (origWhiteFrac > 0.96)
                        {
                            DielinePanelZone mirrored = new DielinePanelZone();
                            mirrored.XMm = backZoneRef.XMm;
                            mirrored.YMm = z.YMm;
                            mirrored.WidthMm = z.WidthMm;
                            mirrored.HeightMm = z.HeightMm;
                            Rectangle mRect = MapZoneToPixelRect(mirrored, scaleX, scaleY, offX, offY, surface.Width, surface.Height);
                            if (mRect.Width >= 12 && mRect.Height >= 12 && ComputeOuterSheetWhiteFraction(surface, mRect) < 0.95)
                                zRect = mRect;
                        }
                    }

                    double secInk = AnalyzeSecondaryPanelInkPct(surface, zRect);
                    majorSecondaryCount++;
                    secSum += secInk;

                    bool isInfoFace = role == "back" || role == "base" || role == "sub_box";
                    if (isInfoFace)
                    {
                        majorInfoFaceCount++;
                        if (secInk < worstInfoFaceInk)
                        {
                            worstInfoFaceInk = secInk;
                            worstInfoFaceKey = !string.IsNullOrEmpty(z.Key) ? z.Key : role;
                            worstInfoFaceAreaRatio = areaRatio;
                        }
                    }

                    if (secInk < worstSecInk)
                    {
                        worstSecInk = secInk;
                        worstSecKey = !string.IsNullOrEmpty(z.Key) ? z.Key : role;
                        worstSecRole = role;
                        worstSecAreaRatio = areaRatio;
                    }
                }

                if (majorSecondaryCount > 0)
                    avgSecondaryInk = secSum / majorSecondaryCount;
                else
                    worstSecInk = pm.PrimaryInkCoveragePct;
            }

            pm.WorstSecondaryInkCoveragePct = Math.Round(worstSecInk, 1);
            pm.WorstSecondaryZoneKey = worstSecKey;

            // 7: Multi sub-box color variance (N13 anti-monotony)
            bool hasMultiSubBoxes = subBoxZones.Count >= 4;
            if (hasMultiSubBoxes)
            {
                pm.SubBoxColorVariance = Math.Round(ComputeSubBoxPixelColorVariance(surface, subBoxZones, scaleX, scaleY, offX, offY), 2);
            }
            else if (telemetry != null && telemetry.SubBoxRepresentativeColors != null && telemetry.SubBoxRepresentativeColors.Count >= 4)
            {
                hasMultiSubBoxes = true;
                pm.SubBoxColorVariance = Math.Round(ComputeColorListRgbStdDev(telemetry.SubBoxRepresentativeColors), 2);
            }

            // Target primary coverage window by direction & topology (allows generous negative space on frameless/oriental/editorial/tech!)
            bool isTypographicMinimal = isCleanMinimalIntent && !hasProductPhoto && !isAiComposite;
            double covMin = isTypographicMinimal ? 3.5 : (isCleanMinimalIntent ? 8.0 : 16.0);
            double covMax = isCleanMinimalIntent ? 66.0 : 68.0;
            if (plan != null && !isMinimalDirection)
            {
                if (plan.Topology == LayoutTopologyKind.QuietLuxuryEmboss || plan.Topology == LayoutTopologyKind.MonogramPatternFrame)
                {
                    covMin = 12.0;
                    covMax = 58.0;
                }
                else if (plan.Topology == LayoutTopologyKind.SplitColorPoster
                    || plan.Topology == LayoutTopologyKind.CyberTechBlueprint
                    || plan.Topology == LayoutTopologyKind.ApothecaryLabelGrid
                    || plan.Topology == LayoutTopologyKind.BauhausModularPoster)
                {
                    covMin = isCleanPureFlat ? 14.0 : 22.0;
                    covMax = 74.0;
                }
            }

            // ==================== Real Pixel-Driven 8 Dimensions (MaxSum = 100.0) ====================
            // Calibrated so mediocre drafts sit 55-69 (C), 4A deliverables sit 80-89 (A), and only stellar works earn 90-94 (S).
            // D1: 构图张力与视觉锚点 (14)
            double emptyShellFloor = isTypographicMinimal ? 1.8 : (isCleanMinimalIntent ? 4.5 : 10.0);
            double sCov = TrapezoidScore(pStats.InkCoveragePct, covMin, covMax, isTypographicMinimal ? 8.0 : 18.0);
            if (pStats.InkCoveragePct >= covMin + (isTypographicMinimal ? 0.5 : 4.0) && pStats.InkCoveragePct <= covMax - 5.0)
                sCov = 0.95;
            else if (pStats.InkCoveragePct >= covMin && pStats.InkCoveragePct <= covMax)
                sCov = 0.90;
            if (pStats.InkCoveragePct < emptyShellFloor) sCov *= 0.45;

            double voidIdeal = isTypographicMinimal ? 0.46 : (isCleanMinimalIntent ? 0.34 : 0.16);
            double voidGrace = isTypographicMinimal ? 0.64 : (isCleanMinimalIntent ? 0.50 : 0.28);
            double sVoid = pStats.LargestEmptyVoidRatio <= voidIdeal
                ? 0.95
                : (pStats.LargestEmptyVoidRatio <= voidGrace
                    ? 0.87 + (voidGrace - pStats.LargestEmptyVoidRatio) / Math.Max(0.05, voidGrace - voidIdeal) * 0.07
                    : Clamp01(0.87 - ((pStats.LargestEmptyVoidRatio - voidGrace) / 0.34) * 0.76));
            bool hasPlannedHero = hasProductPhoto
                || isMinimalDirection
                || resolvedDir == "color_block_360"
                || (plan != null && (!string.IsNullOrEmpty(plan.PrimaryKpiValue) || plan.EnablePlaqueCardFrame || plan.EnableVerticalCjkPlaque));
            double sHeroStage = (!hasProductPhoto && plan != null && plan.HeroMechanism == HeroMechanismKind.PhotoStudio && !isAiComposite)
                ? 0.30
                : (hasPlannedHero ? 0.93 : 0.86);
            double d1 = 14.0 * (0.40 * sCov + 0.40 * sVoid + 0.20 * sHeroStage);
            report.Dimensions.Add(CreateDim("D1", "构图张力与视觉锚点", d1, 14.0,
                string.Format("主面墨迹{0:0.0}% · 最大空洞{1:0}%", pStats.InkCoveragePct, pStats.LargestEmptyVoidRatio * 100.0)));

            // D2: 视觉平衡与光学重心 (12)
            double balanceNorm = isCleanMinimalIntent
                ? Clamp01(0.18 + 0.82 * Math.Min(1.0, pStats.QuadrantBalanceScore / 0.84))
                : Clamp01(0.06 + 0.91 * pStats.QuadrantBalanceScore);
            double d2 = 12.0 * balanceNorm;
            report.Dimensions.Add(CreateDim("D2", "视觉平衡与光学重心", d2, 12.0,
                string.Format("四象限均衡{0:0}% · 质心({1:0.00},{2:0.00})",
                    pStats.QuadrantBalanceScore * 100.0, pStats.CentroidX, pStats.CentroidY)));

            // D3: 负空间节奏与反荒漠 (14) — respects serene minimalist top/bottom/side whitespace!
            double sBreath = TrapezoidScore(pStats.InkCoveragePct, covMin, covMax, isTypographicMinimal ? 8.0 : 20.0);
            if (pStats.InkCoveragePct >= covMin + (isTypographicMinimal ? 0.5 : 3.0) && pStats.InkCoveragePct <= covMax - 4.0)
                sBreath = 0.94;
            else if (pStats.InkCoveragePct >= covMin && pStats.InkCoveragePct <= covMax)
                sBreath = 0.89;

            double secHealthMetric = majorSecondaryCount == 0
                ? Math.Min(sBreath, 0.86)
                : (isCleanMinimalIntent
                    ? Clamp01(0.45 + 0.50 * Math.Min(1.0, ((majorInfoFaceCount > 0 ? 0.65 * worstInfoFaceInk : 0.45 * worstSecInk) + 0.35 * avgSecondaryInk) / 6.0))
                    : Clamp01(0.22 + 0.73 * Math.Min(1.0, (0.55 * worstSecInk + 0.45 * avgSecondaryInk) / 16.0)));
            bool secDesertSevere = isCleanMinimalIntent
                ? (majorInfoFaceCount > 0 && worstInfoFaceInk < 2.2)
                : (majorSecondaryCount > 0 && worstSecInk < 5.5);
            if (secDesertSevere) secHealthMetric *= 0.58;
            double d3 = 14.0 * (0.52 * sBreath + 0.48 * secHealthMetric);
            report.Dimensions.Add(CreateDim("D3", "负空间节奏与反荒漠", d3, 14.0,
                majorSecondaryCount > 0
                    ? string.Format("主面覆盖{0:0.0}% · 最弱副面({1}){2:0.0}%", pStats.InkCoveragePct, worstSecKey, worstSecInk)
                    : string.Format("主面覆盖{0:0.0}%（目标{1:0}-{2:0}%）", pStats.InkCoveragePct, covMin, covMax)));

            // D4: 色彩和谐与层次丰富度 (15) — fair to spotless pure-flat solid-ground prints (no entropy tax for clean paper!)
            double sMatsuda = Clamp01(0.95 - Math.Max(0.0, matsudaError - 8.0) / 38.0);
            double sClusters = totalHueClusters <= 3 ? 0.92 : (totalHueClusters == 4 ? 0.74 : 0.48);
            double sEntropy;
            if (isCleanPureFlat && pStats.InkCoveragePct >= emptyShellFloor)
            {
                // Spotless solid-ground prints legitimately have 90%+ of pixels in one exact Pantone bucket!
                sEntropy = pStats.LuminanceEntropyBits >= 0.85
                    ? 0.95
                    : (pStats.LuminanceEntropyBits >= 0.25
                        ? 0.86 + (pStats.LuminanceEntropyBits - 0.25) / 0.60 * 0.09
                        : Clamp01(0.42 + (pStats.LuminanceEntropyBits / 0.25) * 0.44));
            }
            else
            {
                sEntropy = pStats.LuminanceEntropyBits >= 2.15
                    ? 0.95
                    : (pStats.LuminanceEntropyBits >= 1.50
                        ? 0.84 + (pStats.LuminanceEntropyBits - 1.50) / 0.65 * 0.11
                        : Clamp01(0.18 + (pStats.LuminanceEntropyBits / 1.50) * 0.66));
            }
            double sTiers = pStats.ChromaticTierCount >= 4
                ? 0.94
                : (pStats.ChromaticTierCount >= 3
                    ? 0.89
                    : (pStats.ChromaticTierCount == 2 ? (isCleanPureFlat ? 0.87 : 0.72) : (isTypographicMinimal ? 0.76 : 0.40)));
            double sVib = report.HasVibratingColorRisk ? 0.48 : 0.92;
            double sSubVar = (!hasMultiSubBoxes || pm.SubBoxColorVariance >= 24.0)
                ? 0.94
                : (pm.SubBoxColorVariance >= 16.0
                    ? 0.86
                    : Clamp01(0.28 + (pm.SubBoxColorVariance / 16.0) * 0.58));
            double d4 = 15.0 * (0.24 * sMatsuda + 0.14 * sClusters + 0.30 * sEntropy + 0.14 * sTiers + 0.08 * sVib + 0.10 * sSubVar);
            report.Dimensions.Add(CreateDim("D4", "色彩和谐与层次丰富度", d4, 15.0,
                string.Format("亮度熵{0:0.00} bits · 层次{1}阶 · Matsuda {2}",
                    pStats.LuminanceEntropyBits, pStats.ChromaticTierCount, report.BestMatsudaTemplate)));

            // D5: 排印层级与物理可读性 (14)
            double crFactor = bodyCr >= 7.0 ? 0.94 : (bodyCr >= 4.5 ? 0.82 + (bodyCr - 4.5) * 0.048 : Math.Max(0.18, bodyCr / 4.5 * 0.68));
            double lcFactor = absLc >= 90.0 ? 0.94 : (absLc >= 75.0 ? 0.84 + (absLc - 75.0) * 0.0066 : (absLc >= 60.0 ? 0.72 + (absLc - 60.0) * 0.008 : Math.Max(0.18, absLc / 60.0 * 0.60)));
            double titleFloorMm = minPrimarySideMm >= 50.0 ? 4.2 : 3.0;
            double bodyFloorMm = minPrimarySideMm >= 50.0 ? 1.35 : 1.15;
            double sPhysType = 0.84;
            if (minTitleMm > 0.05 || minBodyMm > 0.05)
            {
                double tOk = minTitleMm <= 0.05
                    ? 0.86
                    : (minTitleMm >= titleFloorMm + 1.0 ? 0.95 : (minTitleMm >= titleFloorMm ? 0.89 : Clamp01(minTitleMm / titleFloorMm * 0.78)));
                double bOk = minBodyMm <= 0.05
                    ? 0.86
                    : (minBodyMm >= bodyFloorMm + 0.4 ? 0.94 : (minBodyMm >= bodyFloorMm ? 0.88 : Clamp01(minBodyMm / bodyFloorMm * 0.78)));
                sPhysType = 0.58 * tOk + 0.42 * bOk;
            }
            if (secCr < 3.2) crFactor *= 0.90;
            double d5 = 14.0 * (0.30 * crFactor + 0.30 * lcFactor + 0.40 * sPhysType);
            report.Dimensions.Add(CreateDim("D5", "排印层级与物理可读性", d5, 14.0,
                string.Format("CR {0:0.0}:1 · Lc {1:0.0} · 物理字高(标{2:0.0}mm/文{3:0.0}mm)",
                    bodyCr, bodyLc, minTitleMm, minBodyMm)));

            // D6: 网格安全与防裁切溢出 (12)
            double sGrid = enableLayout ? 0.90 : 0.55;
            double sBleed = checkedTextBounds == 0
                ? 0.84
                : (edgeViolCount == 0
                    ? 0.94
                    : Clamp01(0.72 - edgeViolRatio * 0.70 - (worstEdgeGapMm < 0.8 ? 0.25 : 0.0)));
            double d6 = 12.0 * (0.40 * sGrid + 0.60 * sBleed);
            report.Dimensions.Add(CreateDim("D6", "网格安全与防裁切溢出", d6, 12.0,
                edgeViolCount == 0
                    ? "全文字框满足 ≥2.0mm 刀线安全内缩"
                    : string.Format("{0}处文字侵入刀线危险区（最小边距{1:0.0}mm）", edgeViolCount, worstEdgeGapMm)));

            // D7: 商业辨识与行业契合度 (10)
            bool hasForbiddenIconViolation = DetectForbiddenIconMismatch(plan, telemetry, brief, profile);
            bool hasClinicalBotanicalMismatch = DetectClinicalBotanicalMismatch(plan, sys, profile);
            double sMotifFit = (hasForbiddenIconViolation || hasClinicalBotanicalMismatch) ? 0.28 : 0.92;
            bool hasBrandAndProd = brief != null && !string.IsNullOrWhiteSpace(brief.ProductName) && !string.IsNullOrWhiteSpace(brief.BrandName);
            bool hasKpiOrPlan = isMinimalDirection
                || resolvedDir == "color_block_360"
                || (plan != null && (!string.IsNullOrEmpty(plan.PrimaryKpiValue) || plan.EnablePlaqueCardFrame || plan.EnableVerticalCjkPlaque));
            double sBrandHier = (hasBrandAndProd ? 0.92 : 0.70) * (hasKpiOrPlan ? 0.98 : 0.86);
            double d7 = 10.0 * (0.60 * sMotifFit + 0.40 * Clamp01(sBrandHier));
            report.Dimensions.Add(CreateDim("D7", "商业辨识与行业契合度", d7, 10.0,
                (hasForbiddenIconViolation || hasClinicalBotanicalMismatch)
                    ? "检测到行业母题/微图标错配风险"
                    : string.Format("匹配 {0} · 流派 {1}", report.IndustryId, resolvedDir != "auto" ? resolvedDir : (plan != null ? plan.Topology.ToString() : "Default"))));

            // D8: 印刷合规与色彩工程 (9)
            double tacExcess = Math.Max(0.0, worstTac - report.MaxTacLimitPercent);
            double sTac = tacExcess <= 0.0 ? 0.93 : Clamp01(1.0 - tacExcess / 60.0);
            bool hasNeonRisk = HasFluorescentRgbRisk(ground) || HasFluorescentRgbRisk(secondary) || HasFluorescentRgbRisk(accent);
            double sGamut = hasNeonRisk ? 0.54 : 0.90;
            double sComp = enableCompliance ? 0.91 : 0.62;
            double d8 = 9.0 * (0.45 * sTac + 0.30 * sGamut + 0.25 * sComp);
            report.Dimensions.Add(CreateDim("D8", "印刷合规与色彩工程", d8, 9.0,
                string.Format("峰值TAC {0:0}% / 上限{1:0}%", worstTac, report.MaxTacLimitPercent)));

            double rawTotal = 0.0;
            for (int i = 0; i < report.Dimensions.Count; i++)
                rawTotal += report.Dimensions[i].Score;
            report.RawScore = Math.Round(Clamp(rawTotal, 0.0, 100.0), 1);

            // ==================== PX01–PX10 Strict Pixel Critique Redlines ====================
            // PX01: Empty Primary Shell (-18 .. -26)
            if (pStats.InkCoveragePct < emptyShellFloor)
            {
                double ded = Math.Round(Clamp(18.0 + (emptyShellFloor - pStats.InkCoveragePct) * 0.9, 18.0, 26.0), 1);
                AddPixelIssue(report, "PX01_EMPTY_PRIMARY_SHELL", "critical", primaryZoneKey, ded,
                    string.Format("主展面有效内容墨迹占比仅 {0:0.0}%（<{1:0.0}%），呈现严重空壳感。", pStats.InkCoveragePct, emptyShellFloor),
                    "BOOST_HERO_SUPER_TYPE");
            }

            // PX02: Large Contiguous Dead Void (-14 .. -20) — allows intentional calm whitespace on frameless/oriental/editorial!
            double deadVoidLimit = isTypographicMinimal ? 0.78 : (isCleanMinimalIntent ? 0.64 : 0.44);
            if (pStats.LargestEmptyVoidRatio > deadVoidLimit)
            {
                double ded = Math.Round(Clamp(14.0 + (pStats.LargestEmptyVoidRatio - deadVoidLimit) * 24.0, 14.0, 20.0), 1);
                AddPixelIssue(report, "PX02_LARGE_DEAD_VOID", "critical", primaryZoneKey, ded,
                    string.Format("主展面检测到连续死白/死黑空洞占面积 {0:0}%（>{1:0}% 红线）。", pStats.LargestEmptyVoidRatio * 100.0, deadVoidLimit * 100.0),
                    "FILL_VOID_PLAQUE_OR_SPLIT");
            }

            // PX03: Severe Visual Mass Imbalance (-8 .. -12) — asymmetric editorial/oriental layouts permit intentional offset
            double halfFloor = (resolvedDir == "editorial_type" || resolvedDir == "oriental_open" || resolvedDir == "minimal_frameless") ? 0.05 : 0.12;
            double balanceFloor = isCleanMinimalIntent ? 0.26 : 0.42;
            bool extremeHalfCollapse = pStats.TopHalfShare < halfFloor || pStats.BottomHalfShare < halfFloor
                || pStats.LeftHalfShare < halfFloor || pStats.RightHalfShare < halfFloor;
            if (extremeHalfCollapse || pStats.QuadrantBalanceScore < balanceFloor)
            {
                double ded = (extremeHalfCollapse && pStats.QuadrantBalanceScore < balanceFloor + 0.03) ? 12.0 : 9.0;
                AddPixelIssue(report, "PX03_IMBALANCED_MASS", "high", primaryZoneKey, ded,
                    string.Format("主展面重心严重塌陷失衡（均衡度 {0:0}%，质心 {1:0.00},{2:0.00}）。",
                        pStats.QuadrantBalanceScore * 100.0, pStats.CentroidX, pStats.CentroidY),
                    "REBALANCE_QUADRANT_MASS");
            }

            // PX04: Text Edge Clip / Safe Margin Intrusion (-6 .. -8)
            if (edgeViolCount > 0)
            {
                double ded = (worstEdgeGapMm < 0.8 || edgeViolCount >= 2) ? 8.0 : 6.0;
                AddPixelIssue(report, "PX04_TEXT_EDGE_CLIP", "high", edgeViolZone, ded,
                    string.Format("有 {0} 处文字外接框侵入 <2.0mm 刀线裁切安全区（最小边距 {1:0.0}mm）。", edgeViolCount, worstEdgeGapMm),
                    "TIGHTEN_TEXT_SAFE_MARGIN");
            }

            // PX05: Tiny Physical Typography (-8 .. -12)
            bool tinyTitle = minTitleMm > 0.05 && minTitleMm < titleFloorMm;
            bool tinyBody = minBodyMm > 0.05 && minBodyMm < bodyFloorMm;
            if (tinyTitle || tinyBody)
            {
                double ded = (tinyTitle && tinyBody) ? 12.0 : 9.0;
                AddPixelIssue(report, "PX05_TINY_PHYSICAL_TYPE", "high", primaryZoneKey, ded,
                    string.Format("物理印刷字高过小呈蚂蚁字（主标 {0:0.0}mm / 正文 {1:0.0}mm，底线 {2:0.0}/{3:0.0}mm）。",
                        minTitleMm, minBodyMm, titleFloorMm, bodyFloorMm),
                    "SCALE_UP_PHYSICAL_TYPE");
            }

            // PX06: Major Secondary Face Desert (-12 .. -16)
            // On all modern/restrained directions (pure-flat, frameless, editorial, oriental, tech, restrained luxury, AI-composite),
            // NEVER punish serene top/bottom flaps or quiet minimalist sides! Still catch truly blank back/base/sub_box panels!
            bool allowSereneSecondaryFaces = isCleanMinimalIntent || resolvedDir == "luxury_plaque";
            if (allowSereneSecondaryFaces)
            {
                if (majorInfoFaceCount > 0 && worstInfoFaceInk < 2.2)
                {
                    double ded = worstInfoFaceAreaRatio >= 0.75 ? 14.0 : 11.0;
                    AddPixelIssue(report, "PX06_SECONDARY_FACE_DESERT", "high", worstInfoFaceKey, ded,
                        string.Format("核心规格/副面「{0}」内容墨迹仅 {1:0.0}%（<2.2%），呈现空白荒漠。", worstInfoFaceKey, worstInfoFaceInk),
                        "BOOST_SECONDARY_DENSITY");
                }
            }
            else if (majorSecondaryCount > 0 && worstSecInk < 5.5)
            {
                double ded = worstSecAreaRatio >= 0.75 ? 16.0 : 12.0;
                string sev = worstSecAreaRatio >= 0.75 ? "critical" : "high";
                string act = "BOOST_SECONDARY_DENSITY";
                string lowSecKey = (worstSecKey ?? "").ToLowerInvariant();
                if (lowSecKey.IndexOf("top", StringComparison.Ordinal) >= 0) act = "PROMOTE_TOP_LID_COHERO";
                else if (lowSecKey.IndexOf("bottom", StringComparison.Ordinal) >= 0) act = "ENABLE_MAILER_BOTTOM_POSTER";

                AddPixelIssue(report, "PX06_SECONDARY_FACE_DESERT", sev, worstSecKey, ded,
                    string.Format("主要副面「{0}」内容墨迹仅 {1:0.0}%（<5.5%），出现大片副面荒漠。", worstSecKey, worstSecInk),
                    act);
            }

            // PX07: Multi Sub-Box Monotony (-10)
            if (hasMultiSubBoxes && pm.SubBoxColorVariance < 14.0)
            {
                AddPixelIssue(report, "PX07_SUBBOX_MONOTONY", "high", "sub_box", 10.0,
                    string.Format("多子盒之间色差方差仅 {0:0.0}（<14.0），子盒高度撞衫缺乏「一味一色」区分。", pm.SubBoxColorVariance),
                    "ENABLE_SUBBOX_FLAVOR_COLOR_CODING");
            }

            // PX08: No Product Photo + Empty PhotoStudio Stage (-16)
            if (!hasProductPhoto && !isAiComposite && plan != null && plan.HeroMechanism == HeroMechanismKind.PhotoStudio)
            {
                AddPixelIssue(report, "PX08_NO_PHOTO_EMPTY_STAGE", "critical", primaryZoneKey, 16.0,
                    "未上传产品实拍图却仍保留 PhotoStudio 展台，导致主视觉空置。",
                    "SWITCH_FROM_EMPTY_PHOTO_STAGE");
            }

            // PX09: Industry Motif / Icon Mismatch (-14)
            if (hasForbiddenIconViolation || hasClinicalBotanicalMismatch)
            {
                string msg = hasClinicalBotanicalMismatch
                    ? "院线/活性护肤品类错用植物叶子拱门简笔画，与临床专业定位严重违和。"
                    : "检测到行业禁区微图标错配（如 3C/电竞/珠宝误用植物绿叶图标）。";
                AddPixelIssue(report, "PX09_INDUSTRY_MOTIF_MISMATCH", "critical", primaryZoneKey, 14.0, msg, "REMOVE_FORBIDDEN_ICON_OR_MOTIF");
            }

            // PX10: Low Visual Layering / Flat Monotonous Paper
            // NEVER falsely penalize pure-flat / clean minimalist / AI-composite solid-ground designs that have real typography/artwork!
            bool lowLayeringCap = false;
            bool triggerPx10 = isCleanPureFlat
                ? (pStats.LuminanceEntropyBits < 0.16 && pStats.InkCoveragePct < emptyShellFloor + 0.8)
                : (pStats.LuminanceEntropyBits < 1.15);
            if (triggerPx10)
            {
                lowLayeringCap = true;
                AddPixelIssue(report, "PX10_LOW_VISUAL_LAYERING", "high", primaryZoneKey, 10.0,
                    string.Format("主展面 32 桶亮度香农熵仅 {0:0.00} bits，画面缺乏有效对比与排印层次。", pStats.LuminanceEntropyBits),
                    "ADD_SUBSTRATE_DEPTH_AND_PATTERN");
            }

            // Text readability redline inside pixel audit too
            if (bodyCr < 4.5 || absLc < 60.0)
            {
                AddPenalty(report, "P03", "正文低对比度", 10.0, "critical",
                    string.Format("当前 CR={0:0.00}:1, |Lc|={1:0.0}，需自动拉升文字对比度至印刷安全线。", bodyCr, absLc));
            }
            if (worstTac > report.MaxTacLimitPercent + 15.0)
            {
                AddPenalty(report, "P06", "爆墨死黑超红线", 9.0, "high",
                    string.Format("峰值 TAC {0:0}% 超过承印物红线 {1:0}%+15%。", worstTac, report.MaxTacLimitPercent));
            }

            // Sum penalties & enforce strict V3 calibration
            double totalPen = 0.0;
            for (int i = 0; i < report.Penalties.Count; i++)
                totalPen += report.Penalties[i].Deduction;

            report.TotalPenalty = Math.Round(totalPen, 1);
            double finalScore = Clamp(report.RawScore - report.TotalPenalty, 0.0, 95.0);
            if (lowLayeringCap && finalScore > 68.0)
                finalScore = 68.0;
            // S-grade (>=90) is strictly earned only with ZERO pixel critique issues
            if (report.CritiqueIssues.Count > 0 && finalScore >= 90.0)
                finalScore = 88.5;

            report.FinalScore = Math.Round(finalScore, 1);

            if (report.FinalScore >= 90.0)
            {
                report.Grade = "S";
                report.GradeLabel = "Pentawards级精品";
            }
            else if (report.FinalScore >= 80.0)
            {
                report.Grade = "A";
                report.GradeLabel = "4A商业可交付";
            }
            else if (report.FinalScore >= 70.0)
            {
                report.Grade = "B";
                report.GradeLabel = "可用待精修";
            }
            else if (report.FinalScore >= 55.0)
            {
                report.Grade = "C";
                report.GradeLabel = "平庸模板";
            }
            else
            {
                report.Grade = "D";
                report.GradeLabel = "退稿重做";
            }

            report.BadgeSummaryText = string.Format("像素实审 {0:0} · {1}", report.FinalScore, report.Grade);

            // Actionable suggestions from pixel critique issues
            for (int i = 0; i < report.CritiqueIssues.Count && report.QuickFixSuggestions.Count < 4; i++)
            {
                report.QuickFixSuggestions.Add(report.CritiqueIssues[i].Message);
            }
            if (report.QuickFixSuggestions.Count == 0)
            {
                report.QuickFixSuggestions.Add(string.Format("像素实审通过（墨迹{0:0.0}% / 熵{1:0.00} bits / 均衡{2:0}%），可直接用于商业出稿。",
                    pm.PrimaryInkCoveragePct, pm.LuminanceEntropyBits, pm.QuadrantBalanceScore * 100.0));
            }

            return report;
        }

        private static void AddPixelIssue(
            AestheticAuditReport report,
            string code,
            string severity,
            string zoneKey,
            double deduction,
            string message,
            string suggestedAction)
        {
            CritiqueIssue issue = new CritiqueIssue();
            issue.Code = code;
            issue.Severity = severity;
            issue.ZoneKey = zoneKey ?? "";
            issue.Deduction = deduction;
            issue.Message = message ?? "";
            issue.SuggestedAction = suggestedAction ?? "";
            report.CritiqueIssues.Add(issue);

            AddPenalty(report, code, message ?? code, deduction, severity, suggestedAction ?? "");
        }

        private static PixelSurface ExtractPixelSurface(Bitmap rendered)
        {
            PixelSurface surf = new PixelSurface();
            surf.Width = rendered.Width;
            surf.Height = rendered.Height;

            Bitmap tempCopy = null;
            Bitmap source = rendered;
            try
            {
                if (rendered.PixelFormat != PixelFormat.Format32bppArgb
                    && rendered.PixelFormat != PixelFormat.Format32bppPArgb
                    && rendered.PixelFormat != PixelFormat.Format24bppRgb)
                {
                    tempCopy = new Bitmap(rendered.Width, rendered.Height, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(tempCopy))
                    {
                        g.DrawImage(rendered, 0, 0, rendered.Width, rendered.Height);
                    }
                    source = tempCopy;
                }

                Rectangle lockRect = new Rectangle(0, 0, source.Width, source.Height);
                BitmapData data = source.LockBits(lockRect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int absStride = Math.Abs(data.Stride);
                    surf.Stride = absStride;
                    surf.Bgra = new byte[absStride * source.Height];
                    if (data.Stride > 0)
                    {
                        Marshal.Copy(data.Scan0, surf.Bgra, 0, surf.Bgra.Length);
                    }
                    else
                    {
                        for (int row = 0; row < source.Height; row++)
                        {
                            IntPtr rowPtr = new IntPtr(data.Scan0.ToInt64() + (long)row * data.Stride);
                            Marshal.Copy(rowPtr, surf.Bgra, row * absStride, absStride);
                        }
                    }
                }
                finally
                {
                    source.UnlockBits(data);
                }
            }
            finally
            {
                if (tempCopy != null)
                    tempCopy.Dispose();
            }

            return surf;
        }

        private static void ComputeCanvasTransform(
            PixelSurface surface,
            DielineDesignSnapshot dieline,
            RenderTelemetry telemetry,
            out double scaleX,
            out double scaleY,
            out double offX,
            out double offY,
            out double effectivePxPerMm)
        {
            double flatW = (dieline != null && dieline.FlatWidthMm > 1.0) ? dieline.FlatWidthMm : 100.0;
            double flatH = (dieline != null && dieline.FlatHeightMm > 1.0) ? dieline.FlatHeightMm : 100.0;

            scaleX = surface.Width / flatW;
            scaleY = surface.Height / flatH;
            offX = 0.0;
            offY = 0.0;

            if (dieline != null && dieline.HasDieline && flatW > 1.0 && flatH > 1.0)
            {
                bool matchesCleanTelemetry = false;
                if (telemetry != null && telemetry.PxPerMm > 0.01)
                {
                    double expW = flatW * telemetry.PxPerMm;
                    double expH = flatH * telemetry.PxPerMm;
                    if (Math.Abs(surface.Width - expW) <= Math.Max(8.0, expW * 0.035)
                        && Math.Abs(surface.Height - expH) <= Math.Max(8.0, expH * 0.035))
                    {
                        matchesCleanTelemetry = true;
                    }
                }

                if (!matchesCleanTelemetry)
                {
                    double marginMm = Math.Max(10.0, Math.Min(20.0, Math.Max(flatW, flatH) * 0.040));
                    double footerMm = Math.Max(11.0, Math.Min(17.0, flatH * 0.056));
                    double totW = flatW + marginMm * 2.0;
                    double totH = flatH + marginMm * 2.0 + footerMm;

                    double bmpAspect = surface.Width / (double)Math.Max(1, surface.Height);
                    double cleanAspect = flatW / flatH;
                    double prevAspect = totW / totH;

                    if (Math.Abs(bmpAspect - prevAspect) + 0.012 < Math.Abs(bmpAspect - cleanAspect))
                    {
                        double px = surface.Width / totW;
                        scaleX = px;
                        scaleY = px;
                        offX = marginMm * px;
                        offY = marginMm * px;
                    }
                }
            }

            effectivePxPerMm = (telemetry != null && telemetry.PxPerMm > 0.01)
                ? telemetry.PxPerMm
                : Math.Max(0.1, (scaleX + scaleY) * 0.5);
        }

        private static DielinePanelZone SelectPrimaryZoneForAudit(DielineDesignSnapshot dieline, RenderTelemetry telemetry)
        {
            if (dieline == null || !dieline.HasDieline || dieline.PanelZones == null || dieline.PanelZones.Count == 0)
                return null;

            string hintKey = (telemetry != null && !string.IsNullOrWhiteSpace(telemetry.PrimaryZoneKey))
                ? telemetry.PrimaryZoneKey.Trim()
                : "";

            if (!string.IsNullOrEmpty(hintKey))
            {
                for (int i = 0; i < dieline.PanelZones.Count; i++)
                {
                    DielinePanelZone z = dieline.PanelZones[i];
                    if (z == null || z.WidthMm < 8.0 || z.HeightMm < 8.0) continue;
                    if (string.Equals(z.Key, hintKey, StringComparison.OrdinalIgnoreCase))
                        return z;
                }
            }

            DielinePanelZone lidFallback = null;
            DielinePanelZone largestFallback = null;
            for (int i = 0; i < dieline.PanelZones.Count; i++)
            {
                DielinePanelZone z = dieline.PanelZones[i];
                if (z == null || z.WidthMm < 8.0 || z.HeightMm < 8.0) continue;
                string role = (z.Role ?? "").Trim().ToLowerInvariant();
                if (role == "front")
                    return z;
                if (role == "lid" && lidFallback == null)
                    lidFallback = z;
                if (largestFallback == null || (z.WidthMm * z.HeightMm) > (largestFallback.WidthMm * largestFallback.HeightMm))
                    largestFallback = z;
            }
            return lidFallback ?? largestFallback;
        }

        private static Rectangle MapZoneToPixelRect(
            DielinePanelZone zone,
            double scaleX,
            double scaleY,
            double offX,
            double offY,
            int bmpW,
            int bmpH)
        {
            int x = ClampInt((int)Math.Round(offX + zone.XMm * scaleX), 0, Math.Max(0, bmpW - 1));
            int y = ClampInt((int)Math.Round(offY + zone.YMm * scaleY), 0, Math.Max(0, bmpH - 1));
            int r = ClampInt((int)Math.Round(offX + (zone.XMm + zone.WidthMm) * scaleX), x + 1, bmpW);
            int b = ClampInt((int)Math.Round(offY + (zone.YMm + zone.HeightMm) * scaleY), y + 1, bmpH);
            return new Rectangle(x, y, Math.Max(1, r - x), Math.Max(1, b - y));
        }

        private static PrimaryPixelStats AnalyzePrimaryPanelPixels(PixelSurface surface, Rectangle rect)
        {
            PrimaryPixelStats st = new PrimaryPixelStats();
            st.CentroidX = 0.5;
            st.CentroidY = 0.5;
            if (rect.Width < 4 || rect.Height < 4)
                return st;

            int padX = Math.Max(3, (int)Math.Round(rect.Width * 0.03));
            int padY = Math.Max(3, (int)Math.Round(rect.Height * 0.03));
            int ix = Math.Min(rect.Right - 2, rect.X + padX);
            int iy = Math.Min(rect.Bottom - 2, rect.Y + padY);
            int iw = Math.Max(2, rect.Width - padX * 2);
            int ih = Math.Max(2, rect.Height - padY * 2);
            int rightEdge = Math.Min(surface.Width - 1, ix + iw);
            int bottomEdge = Math.Min(surface.Height - 1, iy + ih);

            int step = Math.Max(1, Math.Min(3, Math.Max(iw, ih) / 260));

            // Pass 1: 16x16x16 quantized RGB histogram mode over ENTIRE interior panel
            // Collapses studio vignettes & faint dark diagonal shadow bands into true substrate peak(s),
            // and detects deliberate dual-ground plaques / split-color posters cleanly!
            int sub1R, sub1G, sub1B, sub2R, sub2G, sub2B;
            bool hasDualSubstrate;
            double sub2Share;
            FindDominantSubstrates(
                surface, ix, iy, rightEdge, bottomEdge, step,
                out sub1R, out sub1G, out sub1B,
                out hasDualSubstrate, out sub2R, out sub2G, out sub2B, out sub2Share);

            // Pass 2: High-contrast foreground marks, 8x8 empty void grid, quadrant mass & 32-bucket entropy
            int totalSamples = 0;
            int highContrastSamples = 0;
            int[] lumHist = new int[32];
            int[] colorBins = new int[64];

            int[,] cellTotal = new int[8, 8];
            int[,] cellMark = new int[8, 8];

            double[] qMass = new double[4];
            double sumNx = 0.0;
            double sumNy = 0.0;
            double totalMass = 0.0;

            int midY = iy + ih / 2;
            int midX = ix + iw / 2;

            // Thresholds calibrated to separate real typography/frames/art from subtle vignettes & faint dark-on-dark shadow noise
            double sub1Lum = (0.2126 * sub1R + 0.7152 * sub1G + 0.0722 * sub1B) / 255.0;
            double subDistThresh = sub1Lum < 0.16 ? 46.0 : 36.0;
            double subDistThresholdSq = subDistThresh * subDistThresh;
            double strongGradThresholdSq = (sub1Lum < 0.16 ? 34.0 : 28.0) * (sub1Lum < 0.16 ? 34.0 : 28.0);

            for (int y = iy; y < bottomEdge; y += step)
            {
                int rowOff = y * surface.Stride;
                int nextY = Math.Min(bottomEdge - 1, y + step);
                int downRowOff = nextY * surface.Stride;
                int gridR = ClampInt(((y - iy) * 8) / Math.Max(1, ih), 0, 7);
                double normY = (double)(y - iy) / (double)Math.Max(1, ih);

                for (int x = ix; x < rightEdge; x += step)
                {
                    int idx = rowOff + x * 4;
                    int b = surface.Bgra[idx];
                    int g = surface.Bgra[idx + 1];
                    int r = surface.Bgra[idx + 2];

                    int rx = Math.Min(rightEdge - 1, x + step);
                    int rIdx = rowOff + rx * 4;
                    int dIdx = downRowOff + x * 4;

                    double gradSqH = ColorDistSq(r, g, b, surface.Bgra[rIdx + 2], surface.Bgra[rIdx + 1], surface.Bgra[rIdx]);
                    double gradSqV = ColorDistSq(r, g, b, surface.Bgra[dIdx + 2], surface.Bgra[dIdx + 1], surface.Bgra[dIdx]);
                    bool isStrongEdge = gradSqH > strongGradThresholdSq || gradSqV > strongGradThresholdSq;

                    double distSub = ColorDistSq(r, g, b, sub1R, sub1G, sub1B);
                    if (hasDualSubstrate)
                    {
                        double distSub2 = ColorDistSq(r, g, b, sub2R, sub2G, sub2B);
                        if (distSub2 < distSub)
                            distSub = distSub2;
                    }

                    bool isForegroundMark = distSub > subDistThresholdSq || isStrongEdge;
                    if (isForegroundMark)
                        highContrastSamples++;

                    int gridC = ClampInt(((x - ix) * 8) / Math.Max(1, iw), 0, 7);
                    cellTotal[gridR, gridC]++;
                    if (isForegroundMark)
                    {
                        cellMark[gridR, gridC]++;
                        double normX = (double)(x - ix) / (double)Math.Max(1, iw);
                        sumNx += normX;
                        sumNy += normY;
                        totalMass += 1.0;

                        int qIdx = (y < midY ? 0 : 2) + (x < midX ? 0 : 1);
                        qMass[qIdx] += 1.0;
                    }

                    double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
                    int lb = ClampInt((int)(lum * 32.0), 0, 31);
                    lumHist[lb]++;

                    int cBin = ((r >> 6) << 4) | ((g >> 6) << 2) | (b >> 6);
                    colorBins[cBin]++;

                    totalSamples++;
                }
            }

            if (totalSamples <= 0)
                return st;

            double markPct = (100.0 * highContrastSamples) / (double)totalSamples;
            if (hasDualSubstrate)
            {
                // Controlled structural credit for deliberate full-bleed + plaque / split-color architecture,
                // gated by actual foreground typography/artwork presence so empty blank blocks cannot spoof coverage.
                double structureCredit = Math.Min(18.0, sub2Share * 100.0 * 0.42) * Clamp01(markPct / 7.0);
                st.InkCoveragePct = Clamp(markPct + structureCredit, 0.0, 92.0);
            }
            else
            {
                st.InkCoveragePct = markPct;
            }

            // 8x8 occupancy & largest all-zero sub-rectangle (requires >=3.5% real high-contrast marks in cell)
            bool[,] occupied = new bool[8, 8];
            int emptyCells = 0;
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    int ct = cellTotal[r, c];
                    bool occ = ct > 0 && ((double)cellMark[r, c] / (double)ct) >= 0.035;
                    occupied[r, c] = occ;
                    if (!occ) emptyCells++;
                }
            }
            double largestZeroRect = ComputeLargestZeroRectRatio8x8(occupied);
            double totalEmptyRatio = emptyCells / 64.0;
            // Also catch shells where >62% of the entire grid is dead empty even if a single line of text bisects it
            st.LargestEmptyVoidRatio = totalEmptyRatio > 0.62
                ? Math.Max(largestZeroRect, totalEmptyRatio * 0.78)
                : largestZeroRect;

            // Quadrant balance & optical centroid
            if (totalMass >= 1.0)
            {
                st.CentroidX = sumNx / totalMass;
                st.CentroidY = sumNy / totalMass;
                st.TopHalfShare = (qMass[0] + qMass[1]) / totalMass;
                st.BottomHalfShare = (qMass[2] + qMass[3]) / totalMass;
                st.LeftHalfShare = (qMass[0] + qMass[2]) / totalMass;
                st.RightHalfShare = (qMass[1] + qMass[3]) / totalMass;

                double lrBal = 1.0 - Math.Abs(st.LeftHalfShare - st.RightHalfShare);
                double tbBal = 1.0 - Math.Abs(st.TopHalfShare - st.BottomHalfShare) * 0.85;
                double distOpt = Math.Sqrt((st.CentroidX - 0.50) * (st.CentroidX - 0.50) + (st.CentroidY - 0.48) * (st.CentroidY - 0.48));
                double optScore = Clamp01(1.0 - Math.Max(0.0, distOpt - 0.07) / 0.30);
                st.QuadrantBalanceScore = Clamp01(0.35 * lrBal + 0.35 * tbBal + 0.30 * optScore);
            }
            else
            {
                st.QuadrantBalanceScore = 0.0;
            }

            // 32-bucket Shannon entropy (bits)
            double entropy = 0.0;
            double invTotal = 1.0 / (double)totalSamples;
            for (int i = 0; i < 32; i++)
            {
                if (lumHist[i] <= 0) continue;
                double p = lumHist[i] * invTotal;
                entropy -= p * (Math.Log(p) / Math.Log(2.0));
            }
            st.LuminanceEntropyBits = entropy;

            // Chromatic / tonal tier count (bins covering >= 1.0% of panel)
            int tiers = 0;
            int tierMinSamples = Math.Max(1, (int)(totalSamples * 0.01));
            for (int i = 0; i < 64; i++)
            {
                if (colorBins[i] >= tierMinSamples)
                    tiers++;
            }
            st.ChromaticTierCount = tiers;

            return st;
        }

        private static void FindDominantSubstrates(
            PixelSurface surface,
            int ix,
            int iy,
            int rightEdge,
            int bottomEdge,
            int step,
            out int sub1R,
            out int sub1G,
            out int sub1B,
            out bool hasSub2,
            out int sub2R,
            out int sub2G,
            out int sub2B,
            out double sub2Share)
        {
            sub1R = 245; sub1G = 245; sub1B = 245;
            hasSub2 = false;
            sub2R = 245; sub2G = 245; sub2B = 245;
            sub2Share = 0.0;

            int[] hist = new int[4096]; // 16x16x16 RGB buckets
            int total = 0;
            int coarseStep = Math.Max(step, 2);

            for (int y = iy; y < bottomEdge; y += coarseStep)
            {
                int rowOff = y * surface.Stride;
                for (int x = ix; x < rightEdge; x += coarseStep)
                {
                    int idx = rowOff + x * 4;
                    int b = surface.Bgra[idx] >> 4;
                    int g = surface.Bgra[idx + 1] >> 4;
                    int r = surface.Bgra[idx + 2] >> 4;
                    hist[(r << 8) | (g << 4) | b]++;
                    total++;
                }
            }

            if (total <= 0)
                return;

            // Peak 1: highest bin, refined by weighted average of neighbors within RGB radius 26
            int bestBin1 = 0;
            int bestCnt1 = -1;
            for (int i = 0; i < 4096; i++)
            {
                if (hist[i] > bestCnt1)
                {
                    bestCnt1 = hist[i];
                    bestBin1 = i;
                }
            }
            ComputeClusterCentroid(hist, bestBin1, 26.0, out sub1R, out sub1G, out sub1B);

            // Peak 2: highest bin at RGB distance > 52 from sub1 (detects centered plaque / split-color half)
            int bestBin2 = -1;
            int bestCnt2 = 0;
            for (int i = 0; i < 4096; i++)
            {
                int c = hist[i];
                if (c <= bestCnt2) continue;
                int cr = ((i >> 8) & 15) * 16 + 8;
                int cg = ((i >> 4) & 15) * 16 + 8;
                int cb = (i & 15) * 16 + 8;
                if (ColorDistSq(cr, cg, cb, sub1R, sub1G, sub1B) > (52.0 * 52.0))
                {
                    bestCnt2 = c;
                    bestBin2 = i;
                }
            }

            if (bestBin2 >= 0)
            {
                int cluster2Count = ComputeClusterCentroid(hist, bestBin2, 28.0, out sub2R, out sub2G, out sub2B);
                double share2 = (double)cluster2Count / (double)total;
                if (share2 >= 0.14 && share2 <= 0.62 && ColorDistSq(sub1R, sub1G, sub1B, sub2R, sub2G, sub2B) > (52.0 * 52.0))
                {
                    hasSub2 = true;
                    sub2Share = share2;
                }
            }
        }

        private static int ComputeClusterCentroid(int[] hist, int seedBin, double radiusRgb, out int outR, out int outG, out int outB)
        {
            int sr = ((seedBin >> 8) & 15) * 16 + 8;
            int sg = ((seedBin >> 4) & 15) * 16 + 8;
            int sb = (seedBin & 15) * 16 + 8;
            double radSq = radiusRgb * radiusRgb;

            long wr = 0, wg = 0, wb = 0;
            int count = 0;
            for (int i = 0; i < 4096; i++)
            {
                int c = hist[i];
                if (c <= 0) continue;
                int cr = ((i >> 8) & 15) * 16 + 8;
                int cg = ((i >> 4) & 15) * 16 + 8;
                int cb = (i & 15) * 16 + 8;
                if (ColorDistSq(cr, cg, cb, sr, sg, sb) <= radSq)
                {
                    wr += (long)cr * c;
                    wg += (long)cg * c;
                    wb += (long)cb * c;
                    count += c;
                }
            }
            if (count > 0)
            {
                outR = (int)(wr / count);
                outG = (int)(wg / count);
                outB = (int)(wb / count);
            }
            else
            {
                outR = sr;
                outG = sg;
                outB = sb;
            }
            return count;
        }

        private static double ComputeOuterSheetWhiteFraction(PixelSurface surface, Rectangle rect)
        {
            if (rect.Width < 4 || rect.Height < 4)
                return 1.0;
            int padX = Math.Max(2, rect.Width / 12);
            int padY = Math.Max(2, rect.Height / 12);
            int ix = Math.Min(rect.Right - 1, rect.X + padX);
            int iy = Math.Min(rect.Bottom - 1, rect.Y + padY);
            int rightEdge = Math.Min(surface.Width - 1, rect.Right - padX);
            int bottomEdge = Math.Min(surface.Height - 1, rect.Bottom - padY);
            if (rightEdge <= ix || bottomEdge <= iy)
                return 1.0;

            int step = Math.Max(2, Math.Min(6, Math.Max(rightEdge - ix, bottomEdge - iy) / 40));
            int total = 0;
            int white = 0;
            for (int y = iy; y < bottomEdge; y += step)
            {
                int rowOff = y * surface.Stride;
                for (int x = ix; x < rightEdge; x += step)
                {
                    int idx = rowOff + x * 4;
                    if (surface.Bgra[idx] >= 248 && surface.Bgra[idx + 1] >= 248 && surface.Bgra[idx + 2] >= 248)
                        white++;
                    total++;
                }
            }
            return total > 0 ? ((double)white / (double)total) : 1.0;
        }

        private static double AnalyzeSecondaryPanelInkPct(PixelSurface surface, Rectangle rect)
        {
            if (rect.Width < 8 || rect.Height < 8)
                return 0.0;

            int padX = Math.Max(2, (int)Math.Round(rect.Width * 0.035));
            int padY = Math.Max(2, (int)Math.Round(rect.Height * 0.035));
            int ix = Math.Min(rect.Right - 2, rect.X + padX);
            int iy = Math.Min(rect.Bottom - 2, rect.Y + padY);
            int iw = Math.Max(2, rect.Width - padX * 2);
            int ih = Math.Max(2, rect.Height - padY * 2);
            int rightEdge = Math.Min(surface.Width - 1, ix + iw);
            int bottomEdge = Math.Min(surface.Height - 1, iy + ih);

            int step = Math.Max(1, Math.Min(3, Math.Max(iw, ih) / 180));
            int sub1R, sub1G, sub1B, sub2R, sub2G, sub2B;
            bool hasSub2;
            double sub2Share;
            FindDominantSubstrates(
                surface, ix, iy, rightEdge, bottomEdge, step,
                out sub1R, out sub1G, out sub1B,
                out hasSub2, out sub2R, out sub2G, out sub2B, out sub2Share);

            int total = 0;
            int ink = 0;
            const double SecDistSq = 26.0 * 26.0;
            const double SecGradSq = 24.0 * 24.0;

            for (int y = iy; y < bottomEdge; y += step)
            {
                int rowOff = y * surface.Stride;
                int downRowOff = Math.Min(bottomEdge - 1, y + step) * surface.Stride;
                for (int x = ix; x < rightEdge; x += step)
                {
                    int idx = rowOff + x * 4;
                    int b = surface.Bgra[idx];
                    int g = surface.Bgra[idx + 1];
                    int r = surface.Bgra[idx + 2];

                    int rx = Math.Min(rightEdge - 1, x + step);
                    int rIdx = rowOff + rx * 4;
                    int dIdx = downRowOff + x * 4;

                    double distSq = ColorDistSq(r, g, b, sub1R, sub1G, sub1B);
                    double gH = ColorDistSq(r, g, b, surface.Bgra[rIdx + 2], surface.Bgra[rIdx + 1], surface.Bgra[rIdx]);
                    double gV = ColorDistSq(r, g, b, surface.Bgra[dIdx + 2], surface.Bgra[dIdx + 1], surface.Bgra[dIdx]);
                    if (distSq > SecDistSq || gH > SecGradSq || gV > SecGradSq)
                        ink++;
                    total++;
                }
            }

            return total > 0 ? ((100.0 * ink) / (double)total) : 0.0;
        }

        private static double ComputeSubBoxPixelColorVariance(
            PixelSurface surface,
            List<DielinePanelZone> subBoxes,
            double scaleX,
            double scaleY,
            double offX,
            double offY)
        {
            if (subBoxes == null || subBoxes.Count < 2)
                return 0.0;

            // Focus on outer 24% frame/paper-ground rim + overall box tone so V2's identical-beige
            // boxes with A/B moon-medallion inversion CANNOT falsely pass as multi-flavor color coding!
            List<Color> rimMeans = new List<Color>();
            List<Color> overallMeans = new List<Color>();
            List<Color> rimChromaMeans = new List<Color>();

            for (int i = 0; i < subBoxes.Count; i++)
            {
                Rectangle r = MapZoneToPixelRect(subBoxes[i], scaleX, scaleY, offX, offY, surface.Width, surface.Height);
                if (r.Width < 10 || r.Height < 10)
                    continue;

                int padX = Math.Max(2, r.Width / 20);
                int padY = Math.Max(2, r.Height / 20);
                int ix = r.X + padX;
                int iy = r.Y + padY;
                int rightEdge = Math.Min(surface.Width - 1, r.Right - padX);
                int bottomEdge = Math.Min(surface.Height - 1, r.Bottom - padY);
                if (rightEdge <= ix || bottomEdge <= iy)
                    continue;

                int bw = rightEdge - ix;
                int bh = bottomEdge - iy;
                int innerL = ix + (int)(bw * 0.24);
                int innerR = rightEdge - (int)(bw * 0.24);
                int innerT = iy + (int)(bh * 0.24);
                int innerB = bottomEdge - (int)(bh * 0.24);

                int step = Math.Max(1, Math.Min(3, Math.Max(bw, bh) / 80));
                long sumR = 0, sumG = 0, sumB = 0, cnt = 0;
                long rimR = 0, rimG = 0, rimB = 0, rimCnt = 0;
                long chrR = 0, chrG = 0, chrB = 0, chrCnt = 0;

                for (int y = iy; y < bottomEdge; y += step)
                {
                    int rowOff = y * surface.Stride;
                    for (int x = ix; x < rightEdge; x += step)
                    {
                        int idx = rowOff + x * 4;
                        int pb = surface.Bgra[idx];
                        int pg = surface.Bgra[idx + 1];
                        int pr = surface.Bgra[idx + 2];

                        sumR += pr;
                        sumG += pg;
                        sumB += pb;
                        cnt++;

                        bool inRim = x < innerL || x > innerR || y < innerT || y > innerB;
                        if (inRim)
                        {
                            rimR += pr;
                            rimG += pg;
                            rimB += pb;
                            rimCnt++;

                            int maxC = Math.Max(pr, Math.Max(pg, pb));
                            int minC = Math.Min(pr, Math.Min(pg, pb));
                            if (maxC > 28 && (maxC - minC) * 100 >= maxC * 18)
                            {
                                chrR += pr;
                                chrG += pg;
                                chrB += pb;
                                chrCnt++;
                            }
                        }
                    }
                }

                if (cnt > 0 && rimCnt > 0)
                {
                    Color overall = Color.FromArgb(255, (int)(sumR / cnt), (int)(sumG / cnt), (int)(sumB / cnt)); // plugin-lint: allow-canvas-color
                    Color rim = Color.FromArgb(255, (int)(rimR / rimCnt), (int)(rimG / rimCnt), (int)(rimB / rimCnt)); // plugin-lint: allow-canvas-color
                    overallMeans.Add(overall);
                    rimMeans.Add(rim);
                    if (chrCnt >= 8)
                        rimChromaMeans.Add(Color.FromArgb(255, (int)(chrR / chrCnt), (int)(chrG / chrCnt), (int)(chrB / chrCnt))); // plugin-lint: allow-canvas-color
                    else
                        rimChromaMeans.Add(rim);
                }
            }

            if (rimMeans.Count < 2)
                return 0.0;

            double rimStd = ComputeColorListRgbStdDev(rimMeans);
            double overallStd = ComputeColorListRgbStdDev(overallMeans);
            double rimChromaStd = ComputeColorListRgbStdDev(rimChromaMeans);

            // Detect A/B alternating monotony vs genuine multi-flavor color palette across >=4 sub-boxes
            int distinctRimClusters = CountDistinctRgbClusters(rimMeans, 14.0);
            int distinctChromaClusters = CountDistinctRgbClusters(rimChromaMeans, 22.0);
            double diversityFactor = 1.0;
            if (rimMeans.Count >= 4 && distinctRimClusters <= 2 && distinctChromaClusters <= 2)
                diversityFactor = 0.30;

            return (0.45 * rimStd + 0.25 * overallStd + 0.30 * rimChromaStd) * diversityFactor;
        }

        private static int CountDistinctRgbClusters(List<Color> colors, double mergeDistRgb)
        {
            List<Color> centers = new List<Color>();
            double distSq = mergeDistRgb * mergeDistRgb;
            for (int i = 0; i < colors.Count; i++)
            {
                Color c = colors[i];
                bool matched = false;
                for (int j = 0; j < centers.Count; j++)
                {
                    if (ColorDistSq(c.R, c.G, c.B, centers[j].R, centers[j].G, centers[j].B) <= distSq)
                    {
                        matched = true;
                        break;
                    }
                }
                if (!matched)
                    centers.Add(c);
            }
            return centers.Count;
        }

        private static double ComputeColorListRgbStdDev(List<Color> colors)
        {
            if (colors == null || colors.Count < 2)
                return 0.0;
            double mr = 0.0, mg = 0.0, mb = 0.0;
            for (int i = 0; i < colors.Count; i++)
            {
                mr += colors[i].R;
                mg += colors[i].G;
                mb += colors[i].B;
            }
            mr /= colors.Count;
            mg /= colors.Count;
            mb /= colors.Count;

            double sumSq = 0.0;
            for (int i = 0; i < colors.Count; i++)
            {
                double dr = colors[i].R - mr;
                double dg = colors[i].G - mg;
                double db = colors[i].B - mb;
                sumSq += dr * dr + dg * dg + db * db;
            }
            return Math.Sqrt(sumSq / colors.Count);
        }

        private static double ComputeLargestZeroRectRatio8x8(bool[,] occupied)
        {
            int[] heights = new int[8];
            int maxArea = 0;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                    heights[c] = occupied[r, c] ? 0 : (heights[c] + 1);

                for (int left = 0; left < 8; left++)
                {
                    int minH = heights[left];
                    if (minH <= 0) continue;
                    for (int right = left; right < 8; right++)
                    {
                        if (heights[right] < minH) minH = heights[right];
                        if (minH <= 0) break;
                        int area = minH * (right - left + 1);
                        if (area > maxArea) maxArea = area;
                    }
                }
            }

            return maxArea / 64.0;
        }

        private static double ColorDistSq(int r1, int g1, int b1, int r2, int g2, int b2)
        {
            int dr = r1 - r2;
            int dg = g1 - g2;
            int db = b1 - b2;
            return (double)(dr * dr + dg * dg + db * db);
        }

        private static void EvaluateTextTelemetry(
            RenderTelemetry telemetry,
            double effectivePxPerMm,
            out double minTitleMm,
            out double minBodyMm,
            out double edgeViolRatio,
            out int edgeViolCount,
            out int checkedBounds,
            out double worstEdgeGapMm,
            out string worstEdgeZone)
        {
            minTitleMm = 0.0;
            minBodyMm = 0.0;
            edgeViolRatio = 0.0;
            edgeViolCount = 0;
            checkedBounds = 0;
            worstEdgeGapMm = 99.0;
            worstEdgeZone = "front";

            if (telemetry == null || telemetry.RenderedTexts == null || telemetry.RenderedTexts.Count == 0)
                return;

            double pxPerMm = effectivePxPerMm > 0.05 ? effectivePxPerMm : 1.0;
            double bestMinTitle = double.MaxValue;
            double bestMinBody = double.MaxValue;

            for (int i = 0; i < telemetry.RenderedTexts.Count; i++)
            {
                RenderedTextMetric m = telemetry.RenderedTexts[i];
                if (m == null || string.IsNullOrWhiteSpace(m.Text))
                    continue;

                string role = (m.RoleTag ?? "").Trim().ToLowerInvariant();
                bool isBleedOrDecor = role == "bleed_glyph" || role == "watermark" || role == "pattern";

                double hMm = m.PhysicalHeightMm > 0.05
                    ? m.PhysicalHeightMm
                    : (m.FontSizePx > 0.5f ? (m.FontSizePx / pxPerMm) : 0.0);

                if (!isBleedOrDecor && hMm > 0.05)
                {
                    if (role == "title" || role == "headline" || role == "kpi")
                    {
                        if (hMm < bestMinTitle) bestMinTitle = hMm;
                    }
                    else if (role == "spec" || role == "body" || role == "subtitle" || role == "caption")
                    {
                        if (hMm < bestMinBody) bestMinBody = hMm;
                    }
                }

                if (!isBleedOrDecor && m.BoundsPx.Width > 1f && m.BoundsPx.Height > 1f
                    && m.PanelBoundsPx.Width > 8f && m.PanelBoundsPx.Height > 8f)
                {
                    checkedBounds++;
                    double gL = (m.BoundsPx.Left - m.PanelBoundsPx.Left) / pxPerMm;
                    double gR = (m.PanelBoundsPx.Right - m.BoundsPx.Right) / pxPerMm;
                    double gT = (m.BoundsPx.Top - m.PanelBoundsPx.Top) / pxPerMm;
                    double gB = (m.PanelBoundsPx.Bottom - m.BoundsPx.Bottom) / pxPerMm;
                    double minG = Math.Min(Math.Min(gL, gR), Math.Min(gT, gB));
                    if (minG < worstEdgeGapMm)
                    {
                        worstEdgeGapMm = minG;
                        if (!string.IsNullOrEmpty(m.ZoneKey))
                            worstEdgeZone = m.ZoneKey;
                    }
                    if (minG < 2.0)
                        edgeViolCount++;
                }
            }

            minTitleMm = bestMinTitle < 1000.0 ? bestMinTitle : 0.0;
            minBodyMm = bestMinBody < 1000.0 ? bestMinBody : 0.0;
            edgeViolRatio = checkedBounds > 0 ? ((double)edgeViolCount / (double)checkedBounds) : 0.0;
        }

        private static bool IsAuditedSecondaryRole(string role)
        {
            return role == "top" || role == "bottom" || role == "back"
                || role == "base" || role == "left" || role == "right" || role == "sub_box";
        }

        private static bool DetectForbiddenIconMismatch(
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            PackagingBrief brief,
            IndustryDnaProfile profile)
        {
            if (telemetry == null || telemetry.UsedFeatureIcons == null || telemetry.UsedFeatureIcons.Count == 0)
                return false;

            if (plan != null && plan.ForbiddenFeatureIcons != null && plan.ForbiddenFeatureIcons.Count > 0)
            {
                foreach (string used in telemetry.UsedFeatureIcons)
                {
                    if (!string.IsNullOrEmpty(used) && plan.ForbiddenFeatureIcons.Contains(used))
                        return true;
                }
            }

            // Hard fallback guard even if plan is null: esports/audio/jewelry/clinical skincare using eco_leaf
            string indId = plan != null && !string.IsNullOrEmpty(plan.IndustryId)
                ? plan.IndustryId
                : (profile != null ? profile.IndustryId : "");
            if ((indId == "I01" || indId == "I03" || indId == "I05" || indId == "I20")
                && telemetry.UsedFeatureIcons.Contains("eco_leaf"))
            {
                string prompt = brief != null ? ((brief.CustomPrompt ?? "") + " " + (brief.SellingPoints ?? "")).ToLowerInvariant() : "";
                if (!ContainsAny(prompt, new string[] { "环保", "再生", "可降解", "无塑", "eco", "recycled" }))
                    return true;
            }

            return false;
        }

        private static bool DetectClinicalBotanicalMismatch(DesignLogicPlan plan, ResolvedDesignSystem sys, IndustryDnaProfile profile)
        {
            string indId = (plan != null && !string.IsNullOrEmpty(plan.IndustryId))
                ? plan.IndustryId
                : (profile != null ? profile.IndustryId : "");
            if (!string.Equals(indId, "I05", StringComparison.OrdinalIgnoreCase))
                return false;

            if (plan != null && plan.Topology == LayoutTopologyKind.ApothecaryLabelGrid)
                return false;

            return sys != null && sys.HeroMotif == HeroMotifKind.BotanicalArch;
        }

        // ==================== Internal Helpers ====================

        private static AestheticDimensionScore CreateDim(string id, string name, double score, double maxScore, string summary)
        {
            AestheticDimensionScore d = new AestheticDimensionScore();
            d.Id = id;
            d.Name = name;
            d.Score = Math.Round(Clamp(score, 0.0, maxScore), 2);
            d.MaxScore = maxScore;
            d.Summary = summary ?? "";
            return d;
        }

        private static void AddPenalty(AestheticAuditReport report, string code, string name, double deduction, string severity, string fixHint)
        {
            AestheticAuditPenalty p = new AestheticAuditPenalty();
            p.Code = code;
            p.Name = name;
            p.Deduction = deduction;
            p.Severity = severity;
            p.FixHint = fixHint;
            report.Penalties.Add(p);
        }

        private static double ApcaLuminance(Color c)
        {
            double r = Math.Pow(c.R / 255.0, ApcaMainTrc);
            double g = Math.Pow(c.G / 255.0, ApcaMainTrc);
            double b = Math.Pow(c.B / 255.0, ApcaMainTrc);
            return ApcaSRco * r + ApcaSGco * g + ApcaSBco * b;
        }

        private static double ComputeRelativeLuminance(Color c)
        {
            double r = SrgbToLinear(c.R / 255.0);
            double g = SrgbToLinear(c.G / 255.0);
            double b = SrgbToLinear(c.B / 255.0);
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        private static double SrgbToLinear(double channel)
        {
            if (channel <= 0.04045)
                return channel / 12.92;
            return Math.Pow((channel + 0.055) / 1.055, 2.4);
        }

        private static Color ClampColorToTac(Color color, double maxTacPercent)
        {
            if (ComputeEstimatedTacPercent(color) <= maxTacPercent)
                return color;

            // Gentle GCR shift toward neutral dark charcoal (#1C1D20)
            Color safeDark = Color.FromArgb(color.A, 28, 29, 32); // plugin-lint: allow-canvas-color
            for (int step = 1; step <= 16; step++)
            {
                Color blended = BlendColor(color, safeDark, step / 16.0);
                if (ComputeEstimatedTacPercent(blended) <= maxTacPercent)
                    return blended;
            }
            // Fallback lift slightly so TAC never explodes past limit
            Color liftGray = Color.FromArgb(color.A, 48, 50, 54); // plugin-lint: allow-canvas-color
            for (int step = 1; step <= 12; step++)
            {
                Color lifted = BlendColor(safeDark, liftGray, step / 12.0);
                if (ComputeEstimatedTacPercent(lifted) <= maxTacPercent)
                    return lifted;
            }
            return color;
        }

        private static Color BlendColor(Color from, Color to, double t)
        {
            double f = Clamp01(t);
            int r = (int)Math.Round(from.R + (to.R - from.R) * f);
            int g = (int)Math.Round(from.G + (to.G - from.G) * f);
            int b = (int)Math.Round(from.B + (to.B - from.B) * f);
            return Color.FromArgb(from.A, ClampInt(r, 0, 255), ClampInt(g, 0, 255), ClampInt(b, 0, 255)); // plugin-lint: allow-canvas-color
        }

        private static void RgbToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            l = (max + min) * 0.5;
            if (delta < 1e-6)
            {
                h = 0.0;
                s = 0.0;
                return;
            }

            s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

            if (max == r)
                h = ((g - b) / delta) + (g < b ? 6.0 : 0.0);
            else if (max == g)
                h = ((b - r) / delta) + 2.0;
            else
                h = ((r - g) / delta) + 4.0;
            h *= 60.0;
        }

        private static double HueDistance(double h1, double h2)
        {
            double d = Math.Abs(h1 - h2) % 360.0;
            return d > 180.0 ? 360.0 - d : d;
        }

        private static string EvaluateBestMatsudaTemplate(Color[] colors, out double bestError)
        {
            List<double> hues = new List<double>();
            List<double> weights = new List<double>();

            for (int i = 0; i < colors.Length; i++)
            {
                double h, s, l;
                RgbToHsl(colors[i], out h, out s, out l);
                if (s > 0.12)
                {
                    hues.Add(h);
                    weights.Add(s);
                }
            }

            if (hues.Count == 0)
            {
                bestError = 0.0;
                return "i";
            }

            string[] ids = new string[] { "i", "V", "L", "I", "T", "Y", "X" };
            double[][][] sectors = new double[][][]
            {
                new double[][] { new double[] { -9.0, 9.0 } },
                new double[][] { new double[] { -46.8, 46.8 } },
                new double[][] { new double[] { -39.6, 39.6 }, new double[] { 81.0, 99.0 } },
                new double[][] { new double[] { -9.0, 9.0 }, new double[] { 171.0, 189.0 } },
                new double[][] { new double[] { -90.0, 90.0 } },
                new double[][] { new double[] { -46.8, 46.8 }, new double[] { 171.0, 189.0 } },
                new double[][] { new double[] { -46.8, 46.8 }, new double[] { 133.2, 226.8 } }
            };

            string bestId = "Y";
            bestError = 999.0;

            for (int t = 0; t < ids.Length; t++)
            {
                double minErrForTemplate = 999.0;
                for (int rot = 0; rot < 360; rot += 5)
                {
                    double weightedSum = 0.0;
                    double totalWeight = 0.0;
                    for (int k = 0; k < hues.Count; k++)
                    {
                        double dist = DistanceToSectors(hues[k], rot, sectors[t]);
                        weightedSum += dist * weights[k];
                        totalWeight += weights[k];
                    }
                    double avgErr = totalWeight > 0.0 ? (weightedSum / totalWeight) : 0.0;
                    if (avgErr < minErrForTemplate)
                        minErrForTemplate = avgErr;
                }
                // Slight complexity tie-breaker favoring simpler templates (i/V/Y)
                double bias = t * 0.25;
                if (minErrForTemplate + bias < bestError)
                {
                    bestError = minErrForTemplate;
                    bestId = ids[t];
                }
            }

            return bestId;
        }

        private static double DistanceToSectors(double hue, double rotation, double[][] sectors)
        {
            double best = 180.0;
            for (int i = 0; i < sectors.Length; i++)
            {
                double lo = sectors[i][0] + rotation;
                double hi = sectors[i][1] + rotation;
                double mid = (lo + hi) * 0.5;
                double halfWidth = (hi - lo) * 0.5;
                double distFromMid = HueDistance(hue, ((mid % 360.0) + 360.0) % 360.0);
                double outside = Math.Max(0.0, distFromMid - halfWidth);
                if (outside < best)
                    best = outside;
            }
            return best;
        }

        private static int CountHighSatHueClusters(List<Color> colors, double satThreshold)
        {
            List<double> centers = new List<double>();
            for (int i = 0; i < colors.Count; i++)
            {
                double h, s, l;
                RgbToHsl(colors[i], out h, out s, out l);
                if (s < satThreshold || l < 0.08 || l > 0.94)
                    continue;
                bool merged = false;
                for (int j = 0; j < centers.Count; j++)
                {
                    if (HueDistance(h, centers[j]) < 28.0)
                    {
                        merged = true;
                        break;
                    }
                }
                if (!merged)
                    centers.Add(h);
            }
            return centers.Count;
        }

        private static double ComputeSaturationCohesion(Color ground, Color secondary, Color accent)
        {
            double h1, s1, l1, h2, s2, l2, h3, s3, l3;
            RgbToHsl(ground, out h1, out s1, out l1);
            RgbToHsl(secondary, out h2, out s2, out l2);
            RgbToHsl(accent, out h3, out s3, out l3);

            double avg = (s1 + s2 + s3) / 3.0;
            double var = ((s1 - avg) * (s1 - avg) + (s2 - avg) * (s2 - avg) + (s3 - avg) * (s3 - avg)) / 3.0;
            double stdev = Math.Sqrt(var);
            // Healthy packaging palettes allow low-sat ground + controlled accent pop (stdev ~0.08..0.32)
            return Clamp01(1.0 - Math.Max(0.0, stdev - 0.30) * 1.4);
        }

        private static bool HasFluorescentRgbRisk(Color c)
        {
            double h, s, l;
            RgbToHsl(c, out h, out s, out l);
            return s > 0.88 && l >= 0.42 && l <= 0.62;
        }

        private static bool IsPureWhite(Color c)
        {
            return c.R >= 253 && c.G >= 253 && c.B >= 253;
        }

        private static bool IsPureBlack(Color c)
        {
            return c.R <= 3 && c.G <= 3 && c.B <= 3;
        }

        private static int CountConfiguredFontFamilies(ResolvedDesignSystem sys)
        {
            if (sys == null)
                return 2;
            HashSet<string> fams = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(sys.DisplayFamily)) fams.Add(sys.DisplayFamily.Trim());
            if (!string.IsNullOrWhiteSpace(sys.UiFamily)) fams.Add(sys.UiFamily.Trim());
            // Count only active pairing (Display/Ui + optional Serif for editorial/neo_chinese)
            if (sys.SystemId == PackagingSystemId.NeoChineseLuxury || sys.SystemId == PackagingSystemId.EditorialBeauty)
            {
                if (!string.IsNullOrWhiteSpace(sys.SerifFamily)) fams.Add(sys.SerifFamily.Trim());
            }
            return Math.Max(1, fams.Count);
        }

        private static double EstimateWhitespacePct(IndustryDnaProfile profile, int sellingLineCount, int certCount, bool hasTagline)
        {
            double mid = (profile.WhitespaceMinPct + profile.WhitespaceMaxPct) * 0.5;
            double densityPenalty = Math.Max(0, sellingLineCount - 3) * 3.5;
            densityPenalty += Math.Max(0, certCount - 4) * 1.8;
            if (hasTagline) densityPenalty += 1.0;
            return Clamp(mid - densityPenalty, 15.0, 82.0);
        }

        private static double TrapezoidScore(double val, double lo, double hi, double falloff)
        {
            if (val >= lo && val <= hi)
                return 0.96;
            if (val < lo)
                return Clamp01(0.96 - ((lo - val) / Math.Max(1.0, falloff)) * 0.72);
            return Clamp01(0.96 - ((val - hi) / Math.Max(1.0, falloff)) * 0.72);
        }

        private static void GetPrimaryFaceDimensions(DielineDesignSnapshot dieline, out double w, out double h)
        {
            w = dieline.LengthMm > 1.0 ? dieline.LengthMm : 100.0;
            h = dieline.HeightMm > 1.0 ? dieline.HeightMm : 100.0;
            if (dieline.PanelZones == null || dieline.PanelZones.Count == 0)
                return;

            double bestArea = -1.0;
            for (int i = 0; i < dieline.PanelZones.Count; i++)
            {
                DielinePanelZone z = dieline.PanelZones[i];
                if (z == null || z.WidthMm <= 1.0 || z.HeightMm <= 1.0)
                    continue;
                string role = (z.Role ?? "").ToLowerInvariant();
                string key = (z.Key ?? "").ToLowerInvariant();
                if (role == "front" || key == "front" || key == "lid_main")
                {
                    w = z.WidthMm;
                    h = z.HeightMm;
                    return;
                }
                double area = z.WidthMm * z.HeightMm;
                if (area > bestArea)
                {
                    bestArea = area;
                    w = z.WidthMm;
                    h = z.HeightMm;
                }
            }
        }

        private static bool ContainsAny(string lowerText, string[] needles)
        {
            if (string.IsNullOrEmpty(lowerText) || needles == null)
                return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (!string.IsNullOrEmpty(needles[i]) && lowerText.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static Color ParseHexSafe(string hex, Color fallback)
        {
            Color parsed;
            return TryParseHex(hex, out parsed) ? parsed : fallback;
        }

        private static bool TryParseHex(string hex, out Color color)
        {
            color = Color.Empty;
            if (string.IsNullOrWhiteSpace(hex))
                return false;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6)
                return false;
            int val;
            if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out val))
                return false;
            color = Color.FromArgb(255, (val >> 16) & 0xFF, (val >> 8) & 0xFF, val & 0xFF); // plugin-lint: allow-canvas-color
            return true;
        }

        private static double Clamp(double v, double min, double max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static double Clamp01(double v)
        {
            if (v < 0.0) return 0.0;
            if (v > 1.0) return 1.0;
            return v;
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
