using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    public sealed class ImageGenerationRequest
    {
        public PackagingBrief Brief { get; set; }
        public DielineDesignSnapshot Dieline { get; set; }
        public List<ReferenceImageItem> ReferenceImages { get; set; }
        public PackagingGenerationMode Mode { get; set; }
        public string PromptOverride { get; set; }
        public string OutputSize { get; set; }
        public string AspectRatio { get; set; }
        public int VariantCount { get; set; }

        public ImageGenerationRequest()
        {
            Brief = new PackagingBrief();
            ReferenceImages = new List<ReferenceImageItem>();
            Mode = PackagingGenerationMode.FlatDielineArtwork;
            PromptOverride = "";
            OutputSize = "1024x1024";
            AspectRatio = "自动匹配刀线";
            VariantCount = 1;
        }
    }

    public sealed class ProductRetouchRequest
    {
        public PackagingBrief Brief { get; set; }
        public ReferenceImageItem SourcePhoto { get; set; }
        public string RetouchStyle { get; set; }
        public string PromptOverride { get; set; }
        public string OutputSize { get; set; }

        public ProductRetouchRequest()
        {
            Brief = new PackagingBrief();
            SourcePhoto = null;
            RetouchStyle = "studio_clean";
            PromptOverride = "";
            OutputSize = "1024x1024";
        }
    }

    public sealed class GeneratedImagePayload
    {
        public byte[] Bytes { get; set; }
        public string MimeType { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string RevisedPrompt { get; set; }

        public GeneratedImagePayload()
        {
            Bytes = new byte[0];
            MimeType = "image/png";
            Width = 0;
            Height = 0;
            RevisedPrompt = "";
        }
    }

    public sealed class ImageGenerationResponse
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string PromptUsed { get; set; }
        public string AssistantNote { get; set; }
        public string ProviderName { get; set; }
        public string ModelName { get; set; }
        public long ElapsedMs { get; set; }
        public List<GeneratedImagePayload> Images { get; set; }

        public ImageGenerationResponse()
        {
            Success = false;
            ErrorMessage = "";
            PromptUsed = "";
            AssistantNote = "";
            ProviderName = "";
            ModelName = "";
            ElapsedMs = 0;
            Images = new List<GeneratedImagePayload>();
        }

        public static ImageGenerationResponse Fail(string error, string promptUsed, string providerName, string modelName, long elapsedMs)
        {
            ImageGenerationResponse r = new ImageGenerationResponse();
            r.Success = false;
            r.ErrorMessage = error ?? "生图请求失败。";
            r.PromptUsed = promptUsed ?? "";
            r.ProviderName = providerName ?? "";
            r.ModelName = modelName ?? "";
            r.ElapsedMs = elapsedMs;
            return r;
        }
    }

    public sealed class ConnectionTestResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string Detail { get; set; }
        public int HttpStatusCode { get; set; }
        public long ElapsedMs { get; set; }

        public ConnectionTestResult()
        {
            Success = false;
            Message = "";
            Detail = "";
            HttpStatusCode = 0;
            ElapsedMs = 0;
        }
    }

    public sealed class ModelListResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public List<string> Models { get; set; }
        public List<string> ImageModels { get; set; }
        public int HttpStatusCode { get; set; }
        public long ElapsedMs { get; set; }

        public ModelListResult()
        {
            Success = false;
            Message = "";
            Models = new List<string>();
            ImageModels = new List<string>();
            HttpStatusCode = 0;
            ElapsedMs = 0;
        }
    }

    public sealed class PackagingImageClient
    {
        private static int _tlsInitialized;
        private readonly HttpMessageHandler _customHandler;

        private static readonly string[] ImageModelKeywords = new string[]
        {
            "gpt-image",
            "dall-e",
            "image",
            "banana",
            "flux",
            "seedream",
            "wanx",
            "wan2",
            "imagen",
            "ideogram",
            "recraft",
            "midjourney",
            "mj-",
            "sd3",
            "sdxl",
            "stable-diffusion",
            "kolors",
            "cogview",
            "playground",
            "grok-2-image"
        };

        private sealed class LoadedRefImage
        {
            public ReferenceImageItem Item;
            public byte[] Bytes;
            public string MimeType;
            public string FileName;
        }

        static PackagingImageClient()
        {
            EnsureTlsConfigured();
        }

        public PackagingImageClient()
            : this(null)
        {
        }

        public PackagingImageClient(HttpMessageHandler customHandler)
        {
            _customHandler = customHandler;
        }

        public static void EnsureTlsConfigured()
        {
            if (Interlocked.Exchange(ref _tlsInitialized, 1) == 0)
            {
                try
                {
                    AppContext.SetSwitch("Switch.System.Net.DontEnableSystemDefaultTlsVersions", false);
                    AppContext.SetSwitch("Switch.System.Net.DontEnableSchUseStrongCrypto", false);
                }
                catch
                {
                }
            }

            try
            {
                ServicePointManager.Expect100Continue = false;
            }
            catch
            {
            }

            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }

            try
            {
                const SecurityProtocolType tls13 = (SecurityProtocolType)12288;
                ServicePointManager.SecurityProtocol |= tls13;
            }
            catch
            {
            }
        }

        private HttpClient CreateHttpClient(int timeoutSeconds)
        {
            EnsureTlsConfigured();
            int clamped = timeoutSeconds;
            if (clamped <= 0)
                clamped = PackagingApiConfigStore.DefaultTimeoutSeconds;
            if (clamped > PackagingApiConfigStore.MaxTimeoutSeconds)
                clamped = PackagingApiConfigStore.MaxTimeoutSeconds;

            HttpClient client;
            if (_customHandler != null)
            {
                client = new HttpClient(_customHandler, false);
            }
            else
            {
                HttpClientHandler handler = new HttpClientHandler();
                try
                {
                    handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                }
                catch
                {
                }
                client = new HttpClient(handler, true);
            }

            client.Timeout = TimeSpan.FromSeconds(clamped);
            return client;
        }

        public static void ResolvePrimaryFaceDimensionsMm(
            DielineDesignSnapshot dieline,
            out double heroWidthMm,
            out double heroHeightMm,
            out string faceLabel)
        {
            heroWidthMm = 0.0;
            heroHeightMm = 0.0;
            faceLabel = "主封面 (Front Cover)";
            if (dieline == null || !dieline.HasDieline)
                return;

            DielinePanelZone hero = PackagingArtworkRenderer.FindPrimaryDisplayZone(dieline);
            if (hero != null && hero.WidthMm > 1.0 && hero.HeightMm > 1.0)
            {
                heroWidthMm = hero.WidthMm;
                heroHeightMm = hero.HeightMm;
                bool isLid = string.Equals((hero.Role ?? "").Trim(), "lid", StringComparison.OrdinalIgnoreCase);
                faceLabel = isLid ? "顶盖主视觉面 (Top Lid)" : "正面主展示面 (Front Cover)";
                return;
            }

            string code = (dieline.BoxCode ?? "").Trim().ToUpperInvariant();
            bool looksRigidLid = code == "HX39" || code == "N13"
                || (!string.IsNullOrWhiteSpace(dieline.BoxName) && dieline.BoxName.IndexOf("天地", StringComparison.Ordinal) >= 0);

            if (looksRigidLid && dieline.LengthMm > 1.0 && dieline.WidthMm > 1.0)
            {
                heroWidthMm = dieline.LengthMm;
                heroHeightMm = dieline.WidthMm;
                faceLabel = "顶盖主视觉面 (Top Lid)";
            }
            else if (dieline.LengthMm > 1.0 && dieline.HeightMm > 1.0)
            {
                heroWidthMm = dieline.LengthMm;
                heroHeightMm = dieline.HeightMm;
                faceLabel = "正面主展示面 (Front Cover)";
            }
            else if (dieline.LengthMm > 1.0 && dieline.WidthMm > 1.0)
            {
                heroWidthMm = dieline.LengthMm;
                heroHeightMm = dieline.WidthMm;
                faceLabel = "主展示面 (Primary Display Face)";
            }
            else if (dieline.FlatWidthMm > 1.0 && dieline.FlatHeightMm > 1.0)
            {
                heroWidthMm = dieline.FlatWidthMm;
                heroHeightMm = dieline.FlatHeightMm;
            }
        }

        private static string FormatPrimaryFaceAspectHint(double widthMm, double heightMm)
        {
            if (widthMm <= 1.0 || heightMm <= 1.0)
                return "1:1";
            double ratio = widthMm / heightMm;
            if (ratio >= 1.55) return "16:9 / 3:2 横版";
            if (ratio >= 1.22) return "4:3 / 3:2 横版";
            if (ratio <= 0.65) return "9:16 / 2:3 竖版";
            if (ratio <= 0.82) return "3:4 竖版";
            return "1:1 近方形";
        }

        public static string BuildPackagingPrompt(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            PackagingGenerationMode mode,
            IList<ReferenceImageItem> refImages)
        {
            PackagingBrief b = brief ?? new PackagingBrief();
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);
            bool promptDrivenStyle = PackagingPresets.IsPromptDriven(b.StyleKey);
            bool promptDrivenLayout = PackagingPresets.IsPromptDriven(b.LayoutTemplateKey);
            VisualStylePreset style = promptDrivenStyle ? null : PackagingPresets.GetVisualStyle(b.StyleKey);
            LayoutTemplatePreset layout = promptDrivenLayout ? null : PackagingPresets.GetLayoutTemplate(b.LayoutTemplateKey);
            RenderAnglePreset angle = PackagingPresets.GetRenderAngle(b.AngleKey);
            string userCreativePrompt = (b.CustomPrompt ?? "").Trim();

            bool hasProductPhoto = false;
            if (refImages != null)
            {
                for (int i = 0; i < refImages.Count; i++)
                {
                    if (refImages[i] != null && refImages[i].Role == ReferenceImageRole.ProductPhoto)
                    {
                        hasProductPhoto = true;
                        break;
                    }
                }
            }

            bool agentColorCraft = b.IsAgentEnabled(PackagingDesignAgentKeys.ColorCraft);
            bool agentLayoutGrid = b.IsAgentEnabled(PackagingDesignAgentKeys.LayoutGrid);
            bool agentTypography = b.IsAgentEnabled(PackagingDesignAgentKeys.Typography);
            bool agentGraphicsIcons = b.IsAgentEnabled(PackagingDesignAgentKeys.GraphicsIcons);
            bool agentComplianceSpec = b.IsAgentEnabled(PackagingDesignAgentKeys.ComplianceSpec);

            List<DistilledSampleBenchmark> matchedBenchmarks = (agentColorCraft || agentLayoutGrid || agentTypography || agentGraphicsIcons)
                ? PackagingDesignSystems.MatchBenchmarks(b, dieline, hasProductPhoto, 2)
                : new List<DistilledSampleBenchmark>();

            bool isFlatMode = mode == PackagingGenerationMode.FlatDielineArtwork;
            double primaryHeroW;
            double primaryHeroH;
            string primaryFaceLabel;
            ResolvePrimaryFaceDimensionsMm(dieline, out primaryHeroW, out primaryHeroH, out primaryFaceLabel);
            double primaryAspectRatio = (primaryHeroW > 1.0 && primaryHeroH > 1.0)
                ? (primaryHeroW / primaryHeroH)
                : 1.0;

            IndustryMatchResult industryMatch = PackagingIndustryCatalog.MatchIndustry(b, dieline);
            IndustryDnaProfile matchedProfile = industryMatch != null ? industryMatch.Profile : null;
            string industryPromptBlock = PackagingIndustryCatalog.FormatIndustryPromptBlock(
                industryMatch,
                isFlatMode,
                primaryAspectRatio);
            string resolvedTextureMode = ResolvePromptTextureDirection(b, userCreativePrompt);
            string resolvedLayoutDir = PackagingDesignDirector.NormalizeLayoutDirection(b.LayoutDirection);
            string surfaceAndLayoutBlock = BuildTextureAndLayoutArtDirectionBlock(resolvedTextureMode, resolvedLayoutDir);
            string v3CoverArtHint = BuildV3CoverDirectionHint(matchedProfile, hasProductPhoto, agentColorCraft, agentLayoutGrid, agentTypography, resolvedTextureMode, resolvedLayoutDir);

            StringBuilder sb = new StringBuilder();

            // 1. User's creative prompt ALWAYS leads as #1 authoritative art direction
            if (!string.IsNullOrEmpty(userCreativePrompt))
            {
                sb.AppendLine("【核心设计提示词（最高优先级艺术指导 / PRIMARY USER CREATIVE DIRECTION）】");
                sb.AppendLine(userCreativePrompt);
                sb.AppendLine("请严格以以上用户提示词作为核心审美、色调、构图、材质与画面元素的第一依据，自由发挥博物馆级商业包装封面设计感。");
                sb.AppendLine();
            }

            // ==================== MODE A: FlatDielineArtwork -> PURE SINGLE PRIMARY-FACE COVER ART DIRECTION ====================
            if (mode == PackagingGenerationMode.FlatDielineArtwork)
            {
                sb.AppendLine("【画面范围 · 仅生成单一主封面高清平面主视觉】请仅绘制包装盒正面/顶盖单张矩形主视觉封面（铺满画幅、无白边、无透视变形），后续将由专业 CAD 引擎精确贴合到刀线主面并自动排版侧面、背面规格与认证条码。严禁在画面中画出红色/蓝色刀线、展开结构图、多面拼贴、电商详情页信息图、零部件爆炸解剖图、配件清单图示、卖点图标网格或条形码！");
                sb.AppendLine("SCOPE: Generate ONLY a single clean, full-bleed, orthographic rectangular FRONT COVER / TOP LID packaging artwork (flat 2D front-facing graphic design, zero 3D perspective, zero white borders). Our CAD engine will precision-mount this cover onto the primary panel and typeset side walls, back specs, certifications, and barcode separately. STRICTLY FORBIDDEN: red/blue dieline cut/crease lines, unfolded box templates, multi-panel flat spreads, Amazon A+ infographic charts, exploded internal hardware diagrams, accessory checklists, bullet lists, feature icon walls, or barcodes. Focus 100% on museum-grade commercial packaging cover craft: commanding studio product photography or refined minimalist motif, 35–45% breathing negative space, crisp brand lockup & display title only (max 2–3 concise text lines).");

                if (matchedBenchmarks.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("【国际包装封面标杆参考（Pentawards / Apple / B&O / Sony / 观夏）】");
                    for (int i = 0; i < matchedBenchmarks.Count; i++)
                    {
                        DistilledSampleBenchmark bm = matchedBenchmarks[i];
                        if (bm == null) continue;
                        sb.AppendLine("- 封面标杆 #" + (i + 1) + "：" + bm.Name + "（" + bm.ReferenceSource + "）— 配色参考 "
                            + bm.GroundHex + " / " + bm.AccentHex + "；质感：" + bm.FinishCraft);
                    }
                }

                sb.AppendLine();
                sb.AppendLine("【启用的专业包装封面分工规范（Pentawards / Behance / Dieline 主封面标准）】");

                if (agentColorCraft)
                {
                    if (resolvedTextureMode == "pure_flat")
                        sb.AppendLine("- [配色材质师 · ON] 60/30/10 印前克制高级纯色实底，四周边缘保持绝对纯净统一底色（零背景底纹/零网线干扰，便于 CAD 侧围边无缝衔接），仅靠克制专色对比与主视觉质感取胜；严禁刺眼荧光线、廉价电商渐变卡片或杂乱背景花纹。");
                    else if (resolvedTextureMode == "craft_pattern")
                        sb.AppendLine("- [配色材质师 · ON] 60/30/10 印前克制高级配色，四周边缘保持纯净统一底色，可局部融入极克制击凸/压纹暗纹或微哑金烫印（≤10%，绝不干扰文字可读性）；严禁刺眼荧光线、廉价电商渐变卡片或铺满画面的杂乱网格。");
                    else
                        sb.AppendLine("- [配色材质师 · ON] 60/30/10 印前克制高级配色，四周边缘保持纯净统一底色（方便 CAD 侧围边无缝衔接），默认采用纯净哑光实底或极细腻特种纸触感，绝不无故铺满复杂底纹；严禁刺眼荧光线、廉价电商渐变卡片或塑料反光。");
                }
                else
                    sb.AppendLine("- [配色材质师 · OFF] 保持干净纯平单底色与基础文字色，不额外添加复杂纸纹或烫金特效。");

                if (agentLayoutGrid)
                {
                    sb.AppendLine("- [版式构图师 · ON] 单一主封面博物馆级构图：产品主体或核心艺术母题占画幅 48%–62%，保留 35%–45% 刻意呼吸留白，四周保留 ≥8% 安全折边留白，绝不拥挤贴边；严禁多格拼贴或信息图分栏。");
                    if (hasProductPhoto)
                        sb.AppendLine("  Real Product Photo Rule: Faithfully preserve the uploaded product photo's exact industrial form, materials, and details with refined studio lighting and soft contact shadow as a commanding centerpiece; NEVER replace it with cartoon vector art or exploded hardware diagrams.");
                    else
                        sb.AppendLine("  No-Photo Studio Rule: Craft photorealistic flagship studio product imagery OR refined editorial typography / minimalist motif matching the user prompt — ZERO Amazon A+ infographic charts, ZERO exploded speaker/circuit diagrams, ZERO accessory icons.");
                }
                else
                {
                    sb.AppendLine("- [版式构图师 · OFF] 简洁居中单焦点构图，保证主体完整位于画幅中央安全区内。");
                }

                if (agentTypography)
                    sb.AppendLine("- [字体排版师 · ON] 封面仅保留极简品牌字标 + 主产品名称（必要时加 1 行短副标题，全画面文字最多 2–3 行），产品主名占据绝对视觉主导；严禁在封面上堆砌卖点列表、技术参数表、长段落说明或程序员斜杠 `//`。");
                else
                    sb.AppendLine("- [字体排版师 · OFF] 仅使用干净无衬线字体呈现品牌与主产品名（最多 2 行）。");

                if (agentGraphicsIcons)
                    sb.AppendLine("- [图形与图标师 · ON] 仅保留纯粹高级主视觉与克制细节饰线；严禁电商功能图标墙、零部件解剖图、数据线/说明书配件清单插图、促销角标或贴纸堆叠。");
                else
                    sb.AppendLine("- [图形与图标师 · OFF] 纯净无装饰模式：去除一切装饰线条、角标与额外图形，仅保留主体与主标题。");

                if (agentComplianceSpec)
                    sb.AppendLine("- [印前规范师 · ON] 主封面所有文字与产品边缘距画幅边界 ≥8% 以确保精准折边不裁切；严禁在封面上印制红蓝刀线、「正面/顶盖」调试字样、认证图标或条形码（认证标识与 ISO EAN-13 条码由 CAD 引擎单独排印于背面/底托）。");
                else
                    sb.AppendLine("- [印前规范师 · OFF] 纯净艺术展陈封面：不绘制任何刀线、调试字样、认证标识或条码。");

                if (layout != null || style != null || !string.IsNullOrWhiteSpace(b.PrimaryColorHex) || !string.IsNullOrWhiteSpace(b.AccentColorHex))
                {
                    sb.AppendLine();
                    sb.AppendLine("【可选风格参考（若与上方用户提示词冲突，以用户提示词为准）】");
                    if (layout != null)
                        sb.AppendLine("- 封面版式参考：" + layout.DisplayName + "（" + layout.Tag + "）— " + layout.PromptDirectionZh);
                    if (style != null)
                        sb.AppendLine("- 视觉氛围参考：" + style.DisplayName + " — " + style.PromptStyleZh);
                    string primaryHex = (b.PrimaryColorHex ?? "").Trim();
                    string accentHex = (b.AccentColorHex ?? "").Trim();
                    if (!string.IsNullOrEmpty(primaryHex) || !string.IsNullOrEmpty(accentHex))
                    {
                        sb.AppendLine("- 指定参考色值："
                            + (string.IsNullOrEmpty(primaryHex) ? "主色由提示词决定" : ("主底色 " + primaryHex))
                            + "；"
                            + (string.IsNullOrEmpty(accentHex) ? "强调色由提示词决定" : ("点缀色 " + accentHex))
                            + "。");
                    }
                }

                // Primary Display Panel Physical Dimensions ONLY (NEVER ask AI to draw full unfolded multi-box spread!)
                sb.AppendLine();
                sb.AppendLine("【包装结构 · 目标主封面物理尺寸 / Primary Cover Canvas Geometry】");
                int subBoxCount = 0;
                if (dieline != null && dieline.HasDieline)
                {
                    string boxTitle = ((dieline.BoxCode ?? "").Trim() + " " + (dieline.BoxName ?? "").Trim()).Trim();
                    if (string.IsNullOrEmpty(boxTitle)) boxTitle = "标准包装盒";
                    double heroW = primaryHeroW;
                    double heroH = primaryHeroH;
                    string faceLabel = primaryFaceLabel;

                    sb.AppendLine("- 盒型：" + boxTitle + (string.IsNullOrWhiteSpace(dieline.Category) ? "" : ("（" + dieline.Category + "）")));
                    if (heroW > 1.0 && heroH > 1.0)
                    {
                        double ratio = heroW / heroH;
                        sb.AppendLine("- 本次生成目标面板：" + faceLabel + "，物理尺寸 " + FormatMm(heroW) + " × " + FormatMm(heroH) + " mm（宽高比约 "
                            + ratio.ToString("0.00", CultureInfo.InvariantCulture) + ":1，适配 " + FormatPrimaryFaceAspectHint(heroW, heroH) + " 构图，整张画面对应此单一矩形主面）。");
                    }
                    if (!string.IsNullOrWhiteSpace(dieline.PaperName))
                        sb.AppendLine("- 纸材触感参考：" + dieline.PaperName + "。");

                    if (dieline.PanelZones != null)
                    {
                        for (int i = 0; i < dieline.PanelZones.Count; i++)
                        {
                            DielinePanelZone z = dieline.PanelZones[i];
                            if (z != null && string.Equals((z.Role ?? "").Trim(), "sub_box", StringComparison.OrdinalIgnoreCase))
                                subBoxCount++;
                        }
                    }
                    if (subBoxCount > 0)
                    {
                        sb.AppendLine("- 多部件母子礼盒协同说明：当前盒型含 " + subBoxCount + " 个独立子盒，本张画作只需专注绘制母盒顶盖单张完整主视觉封面（母盒底托及全部 "
                            + subBoxCount + " 个独立子盒将由 CAD 引擎自动提取本封面主色调精密排版，确保 ZERO BLANK SUB-BOXES，请勿在本画幅中绘制多个小盒子或展开图）。");
                    }
                }
                else
                {
                    sb.AppendLine("- 本次生成目标面板：单一矩形包装正面主封面（铺满画幅、正视图无透视）。");
                }

                if (!string.IsNullOrWhiteSpace(surfaceAndLayoutBlock))
                {
                    sb.AppendLine();
                    sb.AppendLine(surfaceAndLayoutBlock);
                }
                if (!string.IsNullOrWhiteSpace(industryPromptBlock))
                {
                    sb.AppendLine();
                    sb.AppendLine(industryPromptBlock.Trim());
                }
                if (!string.IsNullOrWhiteSpace(v3CoverArtHint))
                {
                    sb.AppendLine();
                    sb.AppendLine(v3CoverArtHint);
                }

                // Cover Copy ONLY (Brand + Product Name + concise short tagline — NEVER dump bullet lists or spec tables onto cover!)
                bool hasCoverCopy = !string.IsNullOrWhiteSpace(b.BrandName)
                    || !string.IsNullOrWhiteSpace(b.ProductName)
                    || !string.IsNullOrWhiteSpace(b.ModelCode)
                    || !string.IsNullOrWhiteSpace(b.Tagline);
                if (hasCoverCopy)
                {
                    sb.AppendLine();
                    sb.AppendLine("【主封面精简文字（仅印制以下核心标题，最多 2–3 行；卖点与规格参数将由 CAD 引擎排布于背面/底托，严禁在封面上罗列卖点列表或参数表）】");
                    if (!string.IsNullOrWhiteSpace(b.CategoryKey) && !string.Equals(b.CategoryKey, "custom", StringComparison.OrdinalIgnoreCase))
                        sb.AppendLine("- 产品品类：" + cat.DisplayName);
                    if (!string.IsNullOrWhiteSpace(b.BrandName))
                        sb.AppendLine("- 品牌名（克制字标）：" + b.BrandName.Trim());
                    if (!string.IsNullOrWhiteSpace(b.ProductName))
                        sb.AppendLine("- 主产品名（第一视觉主标题）：" + b.ProductName.Trim());
                    if (!string.IsNullOrWhiteSpace(b.ModelCode))
                        sb.AppendLine("- 型号标识（可选微标）：" + b.ModelCode.Trim());
                    if (!string.IsNullOrWhiteSpace(b.Tagline))
                        sb.AppendLine("- 一句话短副标（可选单行，勿展开为列表）：" + b.Tagline.Trim());
                }

                // Compliance handoff note (records selected certs for traceability while keeping them OFF the front cover!)
                List<string> flatCertIds = b.GetEffectiveCertificationIds();
                if (agentComplianceSpec && flatCertIds.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("【背面合规标识交接说明（勿绘于主封面）】");
                    sb.AppendLine("- 以下合规标识与 EAN-13 条码将由 CAD 引擎自动矢量排印于背面/底托，主封面画幅中请保持纯净不要绘制：" + FormatCertificationPromptTerms(flatCertIds) + "。");
                }

                // Reference images (ProductPhoto / BrandLogo / StyleReference ONLY)
                AppendReferenceImageInstructions(sb, refImages, mode);

                if (b.ReserveCleanZonesForVectorCurves)
                {
                    sb.AppendLine();
                    sb.AppendLine("【位图主视觉留白与矢量转曲协同规范（Bitmap-to-Curves Handoff）】");
                    sb.AppendLine("- 本次生图产出将直接嵌入包装刀线主展示面，并由 CAD 矢量引擎自动分析位图亮暗区与留白区、叠加 100% 转曲矢量文字、认证图标与条码。");
                    sb.AppendLine("- 请在画幅顶部（上 20%）或底部（下 20%）刻意保留纯净、低干扰的呼吸留白区，并将主体产品/核心视觉居中偏稳放置，严禁在位图中生成模糊小字、乱码文案、条形码或杂乱信息图！");
                    sb.AppendLine("- VECTOR-CURVES SAFE ZONES: Keep a clean, calm, low-clutter breathing zone in the top 20% or bottom 20% for precision vector-outlined typography overlay; center the commercial hero visual cleanly; ZERO tiny text, ZERO garbled letters, ZERO barcodes baked into the bitmap.");
                }

                sb.AppendLine();
                sb.Append("Cover Typography Guardrails: Keep front cover museum-grade and uncluttered (max 2-3 crisp text lines matching the brief, or clean reserved typography zones for vector curve overlay); ZERO garbled text, ZERO dieline outlines, ZERO Amazon A+ infographics, ZERO exploded diagrams, ZERO accessory icon checklists, ZERO barcodes on cover.");
                return sb.ToString();
            }

            // ==================== MODE B: Studio3DMockup ====================
            string benchmarkBlock = PackagingDesignSystems.FormatBenchmarkPromptBlock(matchedBenchmarks, hasProductPhoto);
            if (!string.IsNullOrWhiteSpace(benchmarkBlock))
            {
                sb.AppendLine(benchmarkBlock);
                sb.AppendLine();
            }

            sb.AppendLine("【输出形式 · 3D 商业包装效果图 / 3D Retail Packaging Mockup】");
            sb.AppendLine("视角参考：" + angle.DisplayName + "（" + angle.PromptAngleEn + "）。");

            sb.AppendLine();
            sb.AppendLine("【启用的专业包装设计分工规范（Pentawards / Behance / Dieline 蒸馏标准）】");

            if (agentColorCraft)
                sb.AppendLine("- [配色材质师 · ON] 严格遵循 60/30/10 印前 CMYK 克制配色，触感特种哑光纸微颗粒肌理，克制哑光香槟金/局部透明 UV 点缀（面积 ≤ 10%），棚拍柔光与真实接地投影。");
            else
                sb.AppendLine("- [配色材质师 · OFF] 保持中性纯平底色与基础单一文字色，不额外添加特种纸纹、烫金或复杂材质光影。");

            if (agentLayoutGrid)
                sb.AppendLine("- [版式构图师 · ON] 保持 35%–48% 刻意留白与清晰主次层次，真实商业零售盒构图，避免廉价电商信息图堆叠。");
            else
                sb.AppendLine("- [版式构图师 · OFF] 采用简洁单栏居中排布。");

            if (agentTypography)
                sb.AppendLine("- [字体排版师 · ON] 明确 3.5:1 字体层级，产品主名称为绝对第一视觉字号，严禁乱码与伪文字。");
            else
                sb.AppendLine("- [字体排版师 · OFF] 使用基础统一无衬线字体直排。");

            if (agentGraphicsIcons)
                sb.AppendLine("- [图形与图标师 · ON] 印刷级极简图形与材质光影，严禁廉价剪贴画或爆炸解剖图。");
            else
                sb.AppendLine("- [图形与图标师 · OFF] 纯净无装饰模式，仅保留纯粹文字与实拍画面。");

            if (agentComplianceSpec)
                sb.AppendLine("- [印前规范师 · ON] 严禁在成品 3D 盒体上印制红蓝刀线或「正面/背面」调试字样。");
            else
                sb.AppendLine("- [印前规范师 · OFF] 概念展陈版本，省略条码与法定合规小字，严禁印制调试字样。");

            if (layout != null || style != null || !string.IsNullOrWhiteSpace(b.PrimaryColorHex) || !string.IsNullOrWhiteSpace(b.AccentColorHex))
            {
                sb.AppendLine();
                sb.AppendLine("【可选设计风格参考（若与上方用户提示词冲突，以用户提示词为准）】");
                if (layout != null)
                {
                    sb.AppendLine("- 版式参考：" + layout.DisplayName + "（" + layout.Tag + "）— " + layout.PromptDirectionZh);
                    sb.AppendLine("- Layout Inspiration: " + layout.PromptDirectionEn + ".");
                }
                if (style != null)
                {
                    sb.AppendLine("- 风格参考：" + style.DisplayName + " — " + style.PromptStyleZh);
                    sb.AppendLine("- Style Inspiration: " + style.PromptStyleEn + ".");
                    if (!string.IsNullOrWhiteSpace(style.FinishDescription))
                        sb.AppendLine("- 推荐工艺质感：" + style.FinishDescription);
                }
                string primaryHex = (b.PrimaryColorHex ?? "").Trim();
                string accentHex = (b.AccentColorHex ?? "").Trim();
                if (!string.IsNullOrEmpty(primaryHex) || !string.IsNullOrEmpty(accentHex))
                {
                    sb.AppendLine("- 指定参考色值："
                        + (string.IsNullOrEmpty(primaryHex) ? "主色由提示词决定" : ("主色 " + primaryHex))
                        + "；"
                        + (string.IsNullOrEmpty(accentHex) ? "强调色由提示词决定" : ("点缀色 " + accentHex))
                        + "。");
                }
            }

            sb.AppendLine();
            sb.AppendLine("【包装结构 · 刀线盒型与成品比例 / Dieline Structural Facts】");
            if (dieline != null && dieline.HasDieline)
            {
                string boxTitle = ((dieline.BoxCode ?? "").Trim() + " " + (dieline.BoxName ?? "").Trim()).Trim();
                if (string.IsNullOrEmpty(boxTitle)) boxTitle = "标准包装盒";
                sb.AppendLine("- 盒型结构：" + boxTitle + (string.IsNullOrWhiteSpace(dieline.Category) ? "" : ("（" + dieline.Category + "）")));
                sb.AppendLine("- 成品长宽高：" + FormatMm(dieline.LengthMm) + " × " + FormatMm(dieline.WidthMm) + " × " + FormatMm(dieline.HeightMm) + " mm");
                if (!string.IsNullOrWhiteSpace(dieline.PaperName) || dieline.PaperThicknessMm > 0)
                    sb.AppendLine("- 纸材基底：" + (string.IsNullOrWhiteSpace(dieline.PaperName) ? "卡纸" : dieline.PaperName) + "（" + FormatMm(dieline.PaperThicknessMm) + " mm）");
            }
            else
            {
                sb.AppendLine("- 盒型结构：标准商业零售纸盒。");
            }

            if (!string.IsNullOrWhiteSpace(surfaceAndLayoutBlock))
            {
                sb.AppendLine();
                sb.AppendLine(surfaceAndLayoutBlock);
            }

            if (!string.IsNullOrWhiteSpace(industryPromptBlock))
            {
                sb.AppendLine();
                sb.AppendLine(industryPromptBlock.Trim());
            }

            bool hasCopy = !string.IsNullOrWhiteSpace(b.BrandName)
                || !string.IsNullOrWhiteSpace(b.ProductName)
                || !string.IsNullOrWhiteSpace(b.ModelCode)
                || !string.IsNullOrWhiteSpace(b.Tagline);
            if (hasCopy)
            {
                sb.AppendLine();
                sb.AppendLine("【盒面文字与产品信息（按提供内容准确排印）】");
                if (!string.IsNullOrWhiteSpace(b.CategoryKey) && !string.Equals(b.CategoryKey, "custom", StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine("- 产品品类：" + cat.DisplayName);
                if (!string.IsNullOrWhiteSpace(b.BrandName))
                    sb.AppendLine("- 品牌名：" + b.BrandName.Trim());
                if (!string.IsNullOrWhiteSpace(b.ProductName))
                    sb.AppendLine("- 产品名：" + b.ProductName.Trim());
                if (!string.IsNullOrWhiteSpace(b.ModelCode))
                    sb.AppendLine("- 型号：" + b.ModelCode.Trim());
                if (!string.IsNullOrWhiteSpace(b.Tagline))
                    sb.AppendLine("- 标语/副标题：" + b.Tagline.Trim());
            }

            List<string> certIds = b.GetEffectiveCertificationIds();
            if (agentComplianceSpec && certIds.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【合规认证与包装标识】");
                sb.AppendLine("- 背面合规标识参考：" + FormatCertificationPromptTerms(certIds) + "。");
            }

            AppendReferenceImageInstructions(sb, refImages, mode);

            sb.AppendLine();
            sb.Append("Print Typography Guardrails: Render only clean, legible Chinese/English copy matching the brief; zero garbled pseudo-characters, zero distorted logos, zero watermarks.");
            return sb.ToString();
        }

        private static void AppendReferenceImageInstructions(
            StringBuilder sb,
            IList<ReferenceImageItem> refImages,
            PackagingGenerationMode mode)
        {
            if (refImages == null || refImages.Count == 0)
                return;

            sb.AppendLine();
            sb.AppendLine("【参考图角色说明（严格按附件顺序遵循）】");
            for (int i = 0; i < refImages.Count; i++)
            {
                ReferenceImageItem r = refImages[i];
                if (r == null)
                    continue;
                int idx = i + 1;
                if (r.Role == ReferenceImageRole.ProductPhoto)
                {
                    sb.AppendLine("- 参考图 #" + idx + "（产品实拍图 " + r.Label + "）：忠实还原该产品外观与细节，自然融入包装主展示面。");
                }
                else if (r.Role == ReferenceImageRole.BrandLogo)
                {
                    sb.AppendLine("- 参考图 #" + idx + "（品牌 Logo " + r.Label + "）：原样保留标志比例与字形，清晰印制在封面合适位置，严禁变形拼错。");
                }
                else if (r.Role == ReferenceImageRole.StyleReference)
                {
                    sb.AppendLine("- 参考图 #" + idx + "（风格参考图 " + r.Label + "）：参考其色调、氛围、纸感与版面节奏，不要照搬无关品牌或产品主体。");
                }
                else if (r.Role == ReferenceImageRole.DielineBlueprint)
                {
                    if (mode == PackagingGenerationMode.FlatDielineArtwork)
                        sb.AppendLine("- 参考图 #" + idx + "（结构比例参考 " + r.Label + "）：仅作比例参考，请勿将红蓝刀线或展开图印入封面。");
                    else
                        sb.AppendLine("- 参考图 #" + idx + "（刀线结构图 " + r.Label + "）：按此刀线成型后的盒型与长宽高比例呈现立体纸盒，勿将红蓝刀线印在成品上。");
                }
            }
        }

        private static string ResolvePromptTextureDirection(PackagingBrief brief, string userPrompt)
        {
            string explicitMode = PackagingDesignDirector.NormalizeTextureMode(brief != null ? brief.TextureMode : "auto");
            if (explicitMode != "auto")
                return explicitMode;

            string p = (userPrompt ?? "").Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(p))
            {
                if (ContainsAnyToken(p, new string[] { "纯色", "无底纹", "极简留白", "干净无纹", "苹果风", "极简白", "零底纹", "不要底纹", "不要纹理", "pure flat", "solid color", "no pattern" }))
                    return "pure_flat";
                if (ContainsAnyToken(p, new string[] { "宣纸", "棉纸", "原浆纸", "手造纸感", "艺术纸感", "牛皮纸感", "cotton paper", "rice paper", "uncoated paper" }))
                    return "subtle_paper";
                if (ContainsAnyToken(p, new string[] { "碳纤纹", "扭索纹", "冰裂纹", "回纹", "等高线", "格栅暗纹", "暗纹", "击凸", "压纹", "guilloche", "deboss", "emboss pattern" }))
                    return "craft_pattern";
            }
            return "auto";
        }

        private static string BuildTextureAndLayoutArtDirectionBlock(string textureMode, string layoutDirection)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【底面质感与商业构图流派精准指引 / Surface Craft & Editorial Art Direction】");

            if (textureMode == "pure_flat")
                sb.AppendLine("- 底面质感（Pure Flat / 零底纹）：ultra-clean matte solid color surface, zero busy background pattern, zero procedural grid or texture noise, generous breathing negative space（绝对纯净哑光实底，严禁铺设网格、噪点、暗纹或杂乱背景花纹）。");
            else if (textureMode == "subtle_paper")
                sb.AppendLine("- 底面质感（Subtle Specialty Paper / 克制纸感）：subtle tactile uncoated cotton/rice specialty paper grain, pure serene surface without geometric meshes or heavy patterns（温润宣纸/棉纸原浆微触感，表面纯净克制，不铺几何网纹）。");
            else if (textureMode == "craft_pattern")
                sb.AppendLine("- 底面质感（Restrained Craft Pattern / 局部工艺暗纹）：subtle blind deboss / low-contrast tactile specialty craft finish strictly subordinate to the main hero & typography（克制低对比局部压纹/击凸工艺，绝不喧宾夺主或模糊文字）。");
            else
                sb.AppendLine("- 底面质感（Demand-Driven Auto）：clean matte solid color surface by default; introduce subtle uncoated paper grain or blind deboss ONLY when organically demanded by the brief, never cluttering the background.");

            if (layoutDirection == "minimal_frameless")
                sb.AppendLine("- 构图流派（Minimal Frameless / 无框静奢极简）：frameless Swiss/Apple flagship composition without decorative borders, zero centered white box plaque, zero double gold rails, relying on sculptural product focus, disciplined typographic proportion, and generous negative space.");
            else if (layoutDirection == "editorial_type")
                sb.AppendLine("- 构图流派（Editorial Typography / 左对齐编辑排版）：Aesop / clinical apothecary left-aligned pure editorial typography hierarchy, calm flat matte surface, zero decorative borders or cheesy icons.");
            else if (layoutDirection == "color_block_360")
                sb.AppendLine("- 构图流派（360° Color-Block Poster / 跨面大色块海报）：bold contemporary color-block graphic packaging poster, frameless clean bleed edges, striking controlled chromatic contrast and bold display typography.");
            else if (layoutDirection == "oriental_open")
                sb.AppendLine("- 构图流派（Contemporary Oriental Open Space / 当代东方无框留白）：Kenya Hara / Toraya / To Summer contemporary East Asian open-space paper aesthetic, warm calm uncoated paper with graceful vertical serif calligraphy and a single tiny vermilion seal, ZERO pasted white box in the middle and ZERO ornate corner frames.");
            else if (layoutDirection == "tech_poster")
                sb.AppendLine("- 构图流派（Industrial Tech Poster / 硬核纯字工业海报）：Nothing / Teenage Engineering matte obsidian or cool titanium industrial poster aesthetic, oversized sharp technical typography and one restrained accent micro-bar, ZERO carbon-fiber mesh and ZERO cluttered blueprint wireframes.");
            else if (layoutDirection == "luxury_plaque")
                sb.AppendLine("- 构图流派（Haute Collectible Plaque / 典藏高定铭牌）：bespoke collectible luxury packaging cover with crisp flat tactile plaque proportion and restrained matte metallic foil accents, museum-grade finish with zero cheap 3D drop shadows.");
            else
                sb.AppendLine("- 构图流派（Auto Bespoke）：tailor an authentic Pentawards-winning commercial composition directly to the product category and creative prompt — never default to a generic centered box + gold border template.");

            return sb.ToString().TrimEnd();
        }

        private static string BuildV3CoverDirectionHint(
            IndustryDnaProfile profile,
            bool hasProductPhoto,
            bool agentColorCraft,
            bool agentLayoutGrid,
            bool agentTypography,
            string textureMode,
            string layoutDirection)
        {
            if (profile == null)
                return "";
            if (!agentColorCraft && !agentLayoutGrid && !agentTypography)
                return "";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【V3 高定平面构图、字组锁排与满底专色执行指引】");
            if (agentLayoutGrid && !string.IsNullOrWhiteSpace(profile.PreferredTopologyKey))
            {
                string heroGuide = hasProductPhoto
                    ? "photo_studio（高精实拍主物棚拍居中）"
                    : (string.IsNullOrWhiteSpace(profile.PreferredHeroMechanismKey)
                        ? "super_typography（无实拍图采用超级排印/留白/色块撑场，严禁死白或死黑空洞）"
                        : (profile.PreferredHeroMechanismKey + "（无实拍图采用高定商业视觉/超级排印/棚拍主视觉撑场，严禁空壳）"));
                string dirLabel = (!string.IsNullOrWhiteSpace(layoutDirection) && layoutDirection != "auto")
                    ? layoutDirection
                    : profile.PreferredTopologyKey;
                sb.AppendLine("- 版式拓扑与撑场：" + dirLabel + " / " + heroGuide + "。");
            }
            if (agentTypography && !string.IsNullOrWhiteSpace(profile.PreferredTypoLockupKey))
            {
                sb.AppendLine("- 字组美术指导：" + profile.PreferredTypoLockupKey
                    + (string.IsNullOrWhiteSpace(profile.TrackingRule) ? "" : ("（" + profile.TrackingRule + "）")) + "。");
            }
            if (agentColorCraft && !string.IsNullOrWhiteSpace(profile.BrandSignatureGroundHex))
            {
                string groundMode = profile.PreferFullBleedBrandGround
                    ? ("采用满底品牌专色 " + profile.BrandSignatureGroundHex)
                    : ("采用高纯度行业基准主底 " + profile.BrandSignatureGroundHex);
                string accentPart = string.IsNullOrWhiteSpace(profile.BrandSignatureAccentHex)
                    ? ""
                    : (" + 烫印/专色点缀 " + profile.BrandSignatureAccentHex);
                string patternPart = "";
                if (textureMode == "pure_flat")
                    patternPart = "（纯净无底纹实底，ZERO busy background pattern）";
                else if (textureMode == "subtle_paper")
                    patternPart = "（温润特种纸微触感，无几何网纹）";
                else if (textureMode == "craft_pattern" && !string.IsNullOrWhiteSpace(profile.PreferredPatternKey))
                    patternPart = " + 极克制局部压纹 " + profile.PreferredPatternKey;
                sb.AppendLine("- 满底专色与材质：" + groundMode + accentPart + patternPart + "。");
            }
            if (!string.IsNullOrWhiteSpace(profile.ForbiddenIconKeysCsv))
            {
                sb.AppendLine("- 行业图标禁区：严禁在画面中绘制 " + profile.ForbiddenIconKeysCsv + " 等跨界违和图标。");
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// Evaluates whether the current packaging brief has genuinely ambiguous/missing inputs
        /// and returns readiness score, matched industry, structured clarifying questions,
        /// and 3 differentiated creative direction options.
        /// </summary>
        public static DesignClarificationResult EvaluateDesignClarifications(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            IList<ReferenceImageItem> refImages)
        {
            return EvaluateDesignClarifications(brief, dieline, refImages, false, false);
        }

        public static DesignClarificationResult EvaluateDesignClarifications(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            IList<ReferenceImageItem> refImages,
            bool hasRetouchedProduct,
            bool hasFlatBitmap)
        {
            DesignClarificationResult res = new DesignClarificationResult();
            PackagingBrief b = brief ?? new PackagingBrief();
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);

            string prompt = (b.CustomPrompt ?? "").Trim();
            string normTex = PackagingDesignDirector.NormalizeTextureMode(b.TextureMode);
            string normDir = PackagingDesignDirector.NormalizeLayoutDirection(b.LayoutDirection);
            bool hasClearPrompt = IsConcreteDesignPrompt(prompt);
            bool hasExplicitPreset = !PackagingPresets.IsPromptDriven(b.StyleKey)
                || !PackagingPresets.IsPromptDriven(b.LayoutTemplateKey)
                || normDir != "auto";

            bool brandBlank = string.IsNullOrWhiteSpace(b.BrandName);
            bool prodBlank = string.IsNullOrWhiteSpace(b.ProductName);
            bool isStillDefaultPlaceholder = PackagingDesignDirector.IsPlaceholderBrandOrProduct(b);

            bool hasVisualRef = false;
            bool hasUploadedProductPhoto = false;
            if (refImages != null)
            {
                for (int i = 0; i < refImages.Count; i++)
                {
                    if (refImages[i] != null && refImages[i].Role != ReferenceImageRole.DielineBlueprint)
                    {
                        hasVisualRef = true;
                        if (refImages[i].Role == ReferenceImageRole.ProductPhoto)
                            hasUploadedProductPhoto = true;
                    }
                }
            }

            res.HasUploadedProductPhoto = hasUploadedProductPhoto;
            res.NeedsProductRetouch = hasUploadedProductPhoto && !hasRetouchedProduct;
            res.BrandOrProductIsPlaceholder = isStillDefaultPlaceholder;
            res.MissingCriticalFields = PackagingDesignDirector.CollectMissingCriticalFields(
                b, dieline, hasUploadedProductPhoto, hasRetouchedProduct, hasClearPrompt);

            bool hasDieline = dieline != null && dieline.HasDieline;
            List<string> certs = b.GetEffectiveCertificationIds();

            IndustryMatchResult industryMatch = null;
            IndustryDnaProfile industryProfile = null;
            try
            {
                industryMatch = PackagingIndustryCatalog.MatchIndustry(b, dieline);
                if (industryMatch != null)
                    industryProfile = industryMatch.Profile;
            }
            catch
            {
                industryMatch = null;
                industryProfile = null;
            }

            if (industryProfile != null)
            {
                res.MatchedIndustryId = industryProfile.IndustryId ?? "";
                res.MatchedIndustryName = industryProfile.DisplayName ?? "";
            }

            bool hasSpecificIndustry = industryMatch != null
                && industryProfile != null
                && !industryMatch.IsFallback
                && !string.IsNullOrWhiteSpace(industryProfile.DisplayName);

            // Compute objective ReadinessScore (0..100)
            int readiness = 0;
            if (!prodBlank) readiness += isStillDefaultPlaceholder ? 8 : 18;
            if (!brandBlank) readiness += isStillDefaultPlaceholder ? 6 : 12;
            if (hasClearPrompt)
            {
                readiness += 32;
                if (HasColorOrPaletteCue(prompt) || !string.IsNullOrWhiteSpace(b.PrimaryColorHex) || !string.IsNullOrWhiteSpace(b.AccentColorHex))
                    readiness += 8;
                if (HasTextureOrCompositionCue(prompt) || normTex != "auto" || normDir != "auto")
                    readiness += 8;
            }
            else if (!string.IsNullOrEmpty(prompt))
            {
                readiness += 10;
                if (normTex != "auto") readiness += 5;
                if (normDir != "auto") readiness += 6;
            }
            else
            {
                if (hasExplicitPreset) readiness += 12;
                if (normTex != "auto") readiness += 5;
            }
            if (hasVisualRef) readiness += 8;
            if (!string.IsNullOrWhiteSpace(b.Tagline) || !string.IsNullOrWhiteSpace(b.SellingPoints) || !string.IsNullOrWhiteSpace(b.SpecSummary))
                readiness += 7;
            if (hasDieline) readiness += 7;
            if (b.BriefConfirmedByUser) readiness += 10;
            if (readiness < 0) readiness = 0;
            if (readiness > 100) readiness = 100;
            res.ReadinessScore = readiness;

            if (!hasClearPrompt)
            {
                int addedIndustryQuestions = 0;
                if (industryProfile != null && industryProfile.ClarificationQuestions != null)
                {
                    for (int i = 0; i < industryProfile.ClarificationQuestions.Length && addedIndustryQuestions < 2; i++)
                    {
                        string iq = (industryProfile.ClarificationQuestions[i] ?? "").Trim();
                        if (!string.IsNullOrEmpty(iq) && !res.Questions.Contains(iq))
                        {
                            res.Questions.Add(iq);
                            addedIndustryQuestions++;
                        }
                    }
                }
                if (addedIndustryQuestions == 0)
                {
                    res.Questions.Add("你更偏向哪一种包装气质与底面质感？（如：纯净无底纹留白、左对齐编辑排版、跨面潮流撞色，或带局部工艺暗纹）");
                }
                res.MissingHints.Add("未明确视觉风格、配色与底面质感方向");
            }

            if (brandBlank && prodBlank)
            {
                res.Questions.Add("包装盒上的品牌名称、产品名称和核心卖点是什么？（如暂不需要印刷文字也可说明）");
                res.MissingHints.Add("未填写品牌与产品名称");
            }
            else if (isStillDefaultPlaceholder && !hasClearPrompt)
            {
                res.Questions.Add("当前还是示例占位文案（" + b.BrandName + " · " + b.ProductName + "），要替换成你实际的品牌名、产品名和卖点吗？");
                res.MissingHints.Add("当前仍为示例占位文案");
            }

            if (certs.Count == 0 && !MentionsCertificationInPrompt(prompt))
            {
                if (industryProfile != null && industryProfile.ComplianceIcons != null && industryProfile.ComplianceIcons.Length > 0)
                {
                    int take = Math.Min(5, industryProfile.ComplianceIcons.Length);
                    string[] sampleIcons = new string[take];
                    for (int i = 0; i < take; i++)
                        sampleIcons[i] = industryProfile.ComplianceIcons[i];
                    res.Questions.Add("产品面向国内还是出海市场？背面是否需要预留合规或行业标识（如 " + string.Join("、", sampleIcons) + "）？");
                }
                else
                {
                    res.Questions.Add("产品面向国内还是欧美/日韩出海？背面需要哪些认证或物流图标（如 3C、CE、FCC、RoHS、WEEE、蓝牙、环保回收、怕雨/易碎）？");
                }
                res.MissingHints.Add("未选择合规/物流认证图标");
            }

            if (!hasDieline)
            {
                res.Questions.Add("尚未同步刀线结构——要同步当前「包装刀线」画布里的盒型尺寸，还是按默认盒型直接出平面稿？");
                res.MissingHints.Add("尚未同步刀线");
            }

            if (!hasVisualRef)
            {
                res.MissingHints.Add("可上传产品实拍图、品牌 Logo 或风格参考图以提升还原度");
                if (!hasClearPrompt)
                    res.Questions.Add("手头有产品实拍图、品牌 Logo 或参考样盒吗？可直接拖入参考图区，我会先用生图模型精修后再做包装设计。");
            }
            else if (hasUploadedProductPhoto && !hasRetouchedProduct)
            {
                res.MissingHints.Add("已上传产品实拍图，建议先用生图模型做商业棚拍精修（去杂底+布光）");
                if (!hasClearPrompt || !b.BriefConfirmedByUser)
                    res.Questions.Add("检测到已上传产品实拍图——需要我先用 AI 生图模型做商业棚拍精修（去除杂乱背景并统一光影）再融入包装平面设计吗？");
            }

            // Build structured interactive questions (3–4 high-signal choices)
            res.StructuredQuestions = BuildStructuredInquiryQuestions(b, industryProfile, hasVisualRef, certs);

            // Build 3 genuinely differentiated creative direction options tailored to the matched industry
            res.DirectionOptions = BuildThreeDirectionOptions(b, cat, industryProfile, hasVisualRef);

            // Trigger NeedsClarification when intent is genuinely underspecified
            // (keeps blank/vague briefs prompting while concrete briefs & user-confirmed briefs pass straight through!)
            res.NeedsClarification = !b.BriefConfirmedByUser && (
                (!hasClearPrompt && !hasExplicitPreset)
                || (brandBlank && prodBlank)
                || (!hasClearPrompt && isStillDefaultPlaceholder));

            res.RecommendedPipelineSummary = PackagingDesignDirector.BuildRecommendedPipelineSummary(
                b, dieline, hasUploadedProductPhoto, hasRetouchedProduct, hasFlatBitmap, res.NeedsClarification);

            if (res.NeedsClarification)
            {
                if (hasSpecificIndustry)
                {
                    string reasonText = string.IsNullOrWhiteSpace(industryMatch.MatchReason)
                        ? ""
                        : ("（" + industryMatch.MatchReason + "）");
                    res.Summary = "已识别品类「" + industryProfile.IndustryId + " · " + industryProfile.DisplayName + "」" + reasonText
                        + "，当前需求清晰度 " + res.ReadinessScore + "%。已为你准备 3 套截然不同的无套版方案（纯色无纹 / 行业特色破套版 / 高定典藏），选定或补充以下 " + res.Questions.Count + " 个细节即可直出商业级成品：";
                }
                else
                {
                    res.Summary = "当前需求清晰度 " + res.ReadinessScore + "%。已为你拟定 3 套风格与底面质感迥异的方案，建议先选定方向或确认以下 " + res.Questions.Count + " 个细节（也可直接点击生成）：";
                }
            }
            else if (res.MissingHints.Count > 0)
            {
                string prefix = hasSpecificIndustry
                    ? ("已匹配「" + industryProfile.IndustryId + " · " + industryProfile.DisplayName + "」（清晰度 " + res.ReadinessScore + "%），设计方向已明确，可直接生成；可选补充：")
                    : ("设计方向已明确（清晰度 " + res.ReadinessScore + "%），可直接生成；可选补充：");
                res.Summary = prefix + string.Join("；", res.MissingHints.ToArray()) + "。";
            }
            else
            {
                res.Summary = hasSpecificIndustry
                    ? ("已匹配「" + industryProfile.IndustryId + " · " + industryProfile.DisplayName + "」（清晰度 " + res.ReadinessScore + "%），设计简报完整，可直接按当前刀线与创意方向生成商业级包装稿。")
                    : ("设计简报完整（清晰度 " + res.ReadinessScore + "%），可直接按当前刀线与创意方向生成商业级包装稿。");
            }

            res.SuggestedPrompts = BuildSuggestedPromptsForIndustry(industryProfile, b.CategoryKey);
            if (res.SuggestedPrompts.Count < 3 && res.DirectionOptions != null)
            {
                for (int i = 0; i < res.DirectionOptions.Count && res.SuggestedPrompts.Count < 3; i++)
                {
                    string sn = (res.DirectionOptions[i].PromptSnippet ?? "").Trim();
                    if (!string.IsNullOrEmpty(sn) && !res.SuggestedPrompts.Contains(sn))
                        res.SuggestedPrompts.Add(sn);
                }
            }
            return res;
        }

        /// <summary>
        /// Real-time main-AI brief understanding & multi-turn inquiry client (pure C# 5 HttpClient + JavaScriptSerializer).
        /// Calls the user's configured main AI LLM to deeply understand packaging intent, ask up to 3 razor-sharp questions,
        /// and propose 3 distinct creative direction options. Smoothly falls back to EvaluateDesignClarifications on any error/missing key/timeout.
        /// </summary>
        public static async Task<DesignClarificationResult> RequestAiBriefInquiryAsync(
            SettingsStore mainAiSettings,
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            IList<ReferenceImageItem> refs,
            string userMessage,
            IList<KeyValuePair<string, string>> inquiryHistory,
            CancellationToken ct)
        {
            PackagingBrief effBrief = brief != null ? brief.Clone() : new PackagingBrief();
            string trimmedMsg = (userMessage ?? "").Trim();
            if (!string.IsNullOrEmpty(trimmedMsg) && string.IsNullOrWhiteSpace(effBrief.CustomPrompt))
                effBrief.CustomPrompt = trimmedMsg;

            DesignClarificationResult baseline = EvaluateDesignClarifications(effBrief, dieline, refs);
            if (mainAiSettings == null)
                return baseline;

            string rawBaseUrl = (mainAiSettings.BaseUrl ?? "").Trim();
            string model = (mainAiSettings.Model ?? "").Trim();
            string apiKey = "";
            try
            {
                apiKey = (mainAiSettings.GetApiKey() ?? "").Trim();
            }
            catch
            {
                apiKey = "";
            }

            bool isLocalEndpoint = rawBaseUrl.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) >= 0
                || rawBaseUrl.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0;

            if (string.IsNullOrEmpty(rawBaseUrl) || string.IsNullOrEmpty(model))
                return baseline;
            if (string.IsNullOrEmpty(apiKey) && !isLocalEndpoint)
                return baseline;
            if (!string.IsNullOrEmpty(apiKey) && !ValidateApiKeyChars(apiKey))
                return baseline;

            string endpoint = BuildMainAiChatCompletionsUrl(rawBaseUrl);
            if (string.IsNullOrEmpty(endpoint))
                return baseline;

            try
            {
                EnsureTlsConfigured();
                string systemPrompt = BuildBriefInquirySystemPrompt();
                string userPayloadPrompt = BuildBriefInquiryUserPrompt(effBrief, dieline, refs, trimmedMsg, inquiryHistory, baseline);

                List<object> messages = new List<object>();
                messages.Add(new Dictionary<string, object>
                {
                    { "role", "system" },
                    { "content", systemPrompt }
                });
                messages.Add(new Dictionary<string, object>
                {
                    { "role", "user" },
                    { "content", userPayloadPrompt }
                });

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;

                using (CancellationTokenSource timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(45)))
                using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token))
                using (HttpClientHandler handler = new HttpClientHandler())
                {
                    try { handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; }
                    catch { }

                    using (HttpClient client = new HttpClient(handler, false))
                    using (CancellationTokenRegistration cancelReg = linkedCts.Token.Register(delegate
                    {
                        try { client.CancelPendingRequests(); } catch { }
                    }))
                    {
                        client.Timeout = TimeSpan.FromSeconds(48);
                        bool includeTemperature = true;
                        bool includeMaxTokens = true;

                        for (int attempt = 0; attempt < 3; attempt++)
                        {
                            linkedCts.Token.ThrowIfCancellationRequested();
                            Dictionary<string, object> attemptBody = new Dictionary<string, object>();
                            attemptBody["model"] = model;
                            attemptBody["messages"] = messages;
                            if (includeTemperature)
                                attemptBody["temperature"] = 0.4;
                            if (includeMaxTokens)
                                attemptBody["max_tokens"] = 4096;

                            string reqJson = serializer.Serialize(attemptBody);
                            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                            {
                                if (!string.IsNullOrEmpty(apiKey))
                                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                                req.Content = new StringContent(reqJson, Encoding.UTF8, "application/json");

                                using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token).ConfigureAwait(false))
                                {
                                    string respBody = await ReadBodySafeAsync(resp, linkedCts.Token).ConfigureAwait(false);
                                    if (!resp.IsSuccessStatusCode)
                                    {
                                        int code = (int)resp.StatusCode;
                                        string lowErr = (respBody ?? "").ToLowerInvariant();
                                        if ((code == 400 || code == 422) && includeTemperature && lowErr.Contains("temperature"))
                                        {
                                            includeTemperature = false;
                                            continue;
                                        }
                                        if ((code == 400 || code == 422) && includeMaxTokens && lowErr.Contains("max_tokens"))
                                        {
                                            includeMaxTokens = false;
                                            continue;
                                        }
                                        return baseline;
                                    }

                                    if (string.IsNullOrWhiteSpace(respBody))
                                        return baseline;

                                    string contentText;
                                    string reasoningText;
                                    ExtractChatCompletionContentAndReasoning(serializer, respBody, out contentText, out reasoningText);

                                    DesignClarificationResult parsed = TryParseBriefInquiryFromModelOutputs(
                                        serializer,
                                        contentText,
                                        reasoningText,
                                        baseline);
                                    return parsed ?? baseline;
                                }
                            }
                        }

                        return baseline;
                    }
                }
            }
            catch
            {
                return baseline;
            }
        }

        private static string BuildMainAiChatCompletionsUrl(string rawBaseUrl)
        {
            string s = (rawBaseUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(s))
                return "";
            if (s.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                return s;
            if (s.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith("/v2", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith("/v3", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith("/v4", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith("/openai", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith("/compatible-mode/v1", StringComparison.OrdinalIgnoreCase))
            {
                return s + "/chat/completions";
            }
            string norm = PackagingApiConfigStore.NormalizeRelayBaseUrl(s);
            if (string.IsNullOrEmpty(norm))
                return "";
            if (norm.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                return norm;
            return norm.TrimEnd('/') + "/chat/completions";
        }

        private static string BuildBriefInquirySystemPrompt()
        {
            return "你是拥有 Pentawards / 红点奖经验的资深商业包装设计总监。请深度理解用户的包装设计需求，绝不强行套用单一固定模板（如居中白框/满铺底纹/双金条）。\n"
                + "请保持极简思考，直接输出单个严格合法的 JSON 对象（不要输出多余解释文字），Schema 如下：\n"
                + "{\n"
                + "  \"summary\": \"1-2句中文，精准复述你对用户产品与目标人群的理解，以及接下来最关键的设计取舍\",\n"
                + "  \"readiness_score\": 0到100之间的整数,\n"
                + "  \"needs_clarification\": true或false,\n"
                + "  \"questions\": [\"最多3个最关键的中文追问（聚焦风格调性、底面是否纯净无底纹、核心视觉与渠道合规）\"],\n"
                + "  \"direction_options\": [\n"
                + "    {\n"
                + "      \"id\": \"opt_a\",\n"
                + "      \"title\": \"方案A · 简短标题（≤14字）\",\n"
                + "      \"subtitle\": \"1句说清构图、质感与是否无底纹\",\n"
                + "      \"promptSnippet\": \"可直接写入设计提示词的高质量中文创意指令（35-85字，明确主色/质感/构图/留白）\",\n"
                + "      \"textureMode\": \"pure_flat|subtle_paper|craft_pattern|auto\",\n"
                + "      \"layoutDirection\": \"minimal_frameless|editorial_type|color_block_360|oriental_open|luxury_plaque|tech_poster\",\n"
                + "      \"primaryHex\": \"#RRGGBB\",\n"
                + "      \"accentHex\": \"#RRGGBB\",\n"
                + "      \"preferAiCover\": true\n"
                + "    }\n"
                + "  ]\n"
                + "}\n"
                + "要求：direction_options 必须给出 3 套（opt_a、opt_b、opt_c）构图流派与底面质感截然不同的方案，至少 1 套采用 pure_flat（0 底纹纯色留白），严禁 3 套雷同。";
        }

        private static string BuildBriefInquiryUserPrompt(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            IList<ReferenceImageItem> refs,
            string userMessage,
            IList<KeyValuePair<string, string>> history,
            DesignClarificationResult baseline)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【当前包装项目简报】");
            if (!string.IsNullOrWhiteSpace(baseline.MatchedIndustryId) || !string.IsNullOrWhiteSpace(baseline.MatchedIndustryName))
                sb.AppendLine("- 行业匹配：" + baseline.MatchedIndustryId + " · " + baseline.MatchedIndustryName);
            if (!string.IsNullOrWhiteSpace(brief.BrandName))
                sb.AppendLine("- 品牌名：" + brief.BrandName.Trim());
            if (!string.IsNullOrWhiteSpace(brief.ProductName))
                sb.AppendLine("- 产品名：" + brief.ProductName.Trim());
            if (!string.IsNullOrWhiteSpace(brief.ModelCode))
                sb.AppendLine("- 型号：" + brief.ModelCode.Trim());
            if (!string.IsNullOrWhiteSpace(brief.Tagline))
                sb.AppendLine("- 副标题：" + brief.Tagline.Trim());
            if (!string.IsNullOrWhiteSpace(brief.SellingPoints))
                sb.AppendLine("- 核心卖点：" + brief.SellingPoints.Replace("\r", " ").Replace("\n", " / ").Trim());
            if (!string.IsNullOrWhiteSpace(brief.CustomPrompt))
                sb.AppendLine("- 当前提示词：" + brief.CustomPrompt.Trim());
            sb.AppendLine("- 当前偏好：底面质感=" + PackagingDesignDirector.NormalizeTextureMode(brief.TextureMode)
                + "，版式流派=" + PackagingDesignDirector.NormalizeLayoutDirection(brief.LayoutDirection));

            if (dieline != null && dieline.HasDieline)
            {
                sb.AppendLine("- 刀线结构：" + ((dieline.BoxCode ?? "") + " " + (dieline.BoxName ?? "")).Trim()
                    + "，" + FormatMm(dieline.LengthMm) + "×" + FormatMm(dieline.WidthMm) + "×" + FormatMm(dieline.HeightMm) + " mm");
            }
            if (refs != null && refs.Count > 0)
            {
                List<string> rNames = new List<string>();
                for (int i = 0; i < refs.Count; i++)
                {
                    if (refs[i] != null)
                        rNames.Add(ReferenceImageItem.GetRoleDisplayName(refs[i].Role) + ":" + (refs[i].Label ?? "image"));
                }
                if (rNames.Count > 0)
                    sb.AppendLine("- 已上传参考图：" + string.Join("、", rNames.ToArray()));
            }
            if (history != null && history.Count > 0)
            {
                sb.AppendLine("【历史沟通轮次】");
                int start = Math.Max(0, history.Count - 6);
                for (int i = start; i < history.Count; i++)
                {
                    string roleLabel = string.Equals(history[i].Key, "assistant", StringComparison.OrdinalIgnoreCase) ? "总监" : "用户";
                    sb.AppendLine("- " + roleLabel + "：" + Truncate((history[i].Value ?? "").Replace("\r", " ").Replace("\n", " "), 180));
                }
            }
            if (!string.IsNullOrWhiteSpace(userMessage))
                sb.AppendLine("【用户本轮补充】" + userMessage.Trim());

            sb.AppendLine("请输出严格 JSON。");
            return sb.ToString();
        }

        private static void ExtractChatCompletionContentAndReasoning(
            JavaScriptSerializer serializer,
            string respBody,
            out string contentText,
            out string reasoningText)
        {
            contentText = "";
            reasoningText = "";
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null) return;
            ArrayList choices = GetArray(root, "choices");
            if (choices == null || choices.Count == 0) return;
            Dictionary<string, object> ch0 = choices[0] as Dictionary<string, object>;
            if (ch0 == null) return;
            Dictionary<string, object> msg = GetDict(ch0, "message");
            if (msg == null) return;

            contentText = ExtractMessageTextValue(msg, "content");
            reasoningText = ExtractMessageTextValue(msg, "reasoning_content");
            if (string.IsNullOrWhiteSpace(reasoningText))
                reasoningText = ExtractMessageTextValue(msg, "reasoning");
        }

        private static string ExtractMessageTextValue(Dictionary<string, object> msg, string key)
        {
            if (msg == null || string.IsNullOrEmpty(key))
                return "";
            object valObj;
            if (!msg.TryGetValue(key, out valObj) || valObj == null)
                return "";
            if (valObj is string)
                return ((string)valObj).Trim();
            IList parts = valObj as IList;
            if (parts != null)
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < parts.Count; i++)
                {
                    Dictionary<string, object> p = parts[i] as Dictionary<string, object>;
                    if (p != null)
                    {
                        string t = GetString(p, "text");
                        if (!string.IsNullOrEmpty(t)) sb.Append(t);
                    }
                    else if (parts[i] is string)
                    {
                        sb.Append((string)parts[i]);
                    }
                }
                return sb.ToString().Trim();
            }
            return Convert.ToString(valObj, CultureInfo.InvariantCulture) ?? "";
        }

        private static string StripThinkBlocks(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";
            string cleaned = Regex.Replace(raw, "<think>[\\s\\S]*?</think>", "", RegexOptions.IgnoreCase);
            int openIdx = cleaned.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
            if (openIdx >= 0)
                cleaned = cleaned.Substring(0, openIdx);
            return cleaned.Trim();
        }

        internal static DesignClarificationResult TryParseBriefInquiryFromModelOutputs(
            JavaScriptSerializer serializer,
            string contentText,
            string reasoningText,
            DesignClarificationResult baseline)
        {
            JavaScriptSerializer ser = serializer ?? new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            DesignClarificationResult baseRes = baseline ?? new DesignClarificationResult();

            if (!string.IsNullOrWhiteSpace(contentText))
            {
                string withoutThink = StripThinkBlocks(contentText);
                if (!string.IsNullOrWhiteSpace(withoutThink))
                {
                    DesignClarificationResult r = ParseAiBriefInquiryJson(ser, withoutThink, baseRes);
                    if (r != null) return r;
                }
                if (!string.Equals(withoutThink, contentText.Trim(), StringComparison.Ordinal))
                {
                    DesignClarificationResult rRaw = ParseAiBriefInquiryJson(ser, contentText, baseRes);
                    if (rRaw != null) return rRaw;
                }
            }

            if (!string.IsNullOrWhiteSpace(reasoningText))
            {
                DesignClarificationResult rReason = ParseAiBriefInquiryJson(ser, reasoningText, baseRes);
                if (rReason != null) return rReason;
            }

            return null;
        }

        private static List<string> ExtractJsonObjectCandidates(string raw)
        {
            List<string> candidates = new List<string>();
            if (string.IsNullOrWhiteSpace(raw))
                return candidates;

            // 1. Extract fenced code blocks (```json ... ``` or ``` ... ```), last-first
            MatchCollection fences = Regex.Matches(raw, "```(?:json)?\\s*([\\s\\S]*?)```", RegexOptions.IgnoreCase);
            for (int i = fences.Count - 1; i >= 0; i--)
            {
                string inner = (fences[i].Groups[1].Value ?? "").Trim();
                if (!string.IsNullOrEmpty(inner))
                    candidates.Add(inner);
            }

            // 2. Scan all balanced top-level { ... } objects (string-escape aware), last-first
            List<string> balanced = new List<string>();
            int depth = 0;
            int objStart = -1;
            bool inStr = false;
            bool escape = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (inStr)
                {
                    if (escape)
                    {
                        escape = false;
                    }
                    else if (ch == '\\')
                    {
                        escape = true;
                    }
                    else if (ch == '"')
                    {
                        inStr = false;
                    }
                    continue;
                }
                if (ch == '"')
                {
                    inStr = true;
                    continue;
                }
                if (ch == '{')
                {
                    if (depth == 0)
                        objStart = i;
                    depth++;
                }
                else if (ch == '}')
                {
                    if (depth > 0)
                    {
                        depth--;
                        if (depth == 0 && objStart >= 0)
                        {
                            balanced.Add(raw.Substring(objStart, i - objStart + 1));
                            objStart = -1;
                        }
                    }
                }
            }

            // Prioritize balanced objects containing brief-inquiry keys (last first)
            for (int i = balanced.Count - 1; i >= 0; i--)
            {
                string b = balanced[i];
                if (b.IndexOf("\"direction_options\"", StringComparison.OrdinalIgnoreCase) >= 0
                    || b.IndexOf("\"summary\"", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    candidates.Add(b);
                }
            }
            for (int i = balanced.Count - 1; i >= 0; i--)
            {
                string b = balanced[i];
                if (!candidates.Contains(b))
                    candidates.Add(b);
            }

            // 3. Truncated tail JSON salvage (e.g., reasoning model hit token limit mid-JSON)
            int salvageStart = FindLastInquiryJsonStart(raw);
            if (salvageStart >= 0)
            {
                string tail = raw.Substring(salvageStart).Trim();
                int fenceTail = tail.LastIndexOf("```", StringComparison.Ordinal);
                if (fenceTail > 0)
                    tail = tail.Substring(0, fenceTail).Trim();
                string repaired = TryCloseTruncatedJsonObject(tail);
                if (!string.IsNullOrEmpty(repaired) && !candidates.Contains(repaired))
                    candidates.Add(repaired);
            }

            return candidates;
        }

        private static int FindLastInquiryJsonStart(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return -1;
            int marker = raw.LastIndexOf("\"summary\"", StringComparison.OrdinalIgnoreCase);
            if (marker < 0)
                marker = raw.LastIndexOf("\"direction_options\"", StringComparison.OrdinalIgnoreCase);
            if (marker < 0)
                return -1;
            int brace = raw.LastIndexOf('{', marker);
            return brace;
        }

        private static string TryCloseTruncatedJsonObject(string rawTail)
        {
            if (string.IsNullOrWhiteSpace(rawTail))
                return "";
            int firstBrace = rawTail.IndexOf('{');
            if (firstBrace < 0)
                return "";
            string s = rawTail.Substring(firstBrace).Trim();

            // Strip any unfinished trailing token after last structural delimiter if unbalanced
            for (int trimPass = 0; trimPass < 6; trimPass++)
            {
                string closed = CloseUnbalancedJson(s);
                if (!string.IsNullOrEmpty(closed))
                {
                    string noTrailingComma = Regex.Replace(closed, ",\\s*([}\\]])", "$1");
                    try
                    {
                        JavaScriptSerializer probe = new JavaScriptSerializer();
                        probe.MaxJsonLength = int.MaxValue;
                        Dictionary<string, object> d = probe.Deserialize<Dictionary<string, object>>(noTrailingComma);
                        if (d != null && LooksLikeBriefInquiryDict(d))
                            return noTrailingComma;
                    }
                    catch
                    {
                    }
                }

                // Backtrack to previous comma or closing brace/bracket to drop incomplete field
                int cut = s.LastIndexOf(',');
                int cutBrace = s.LastIndexOf('}');
                int cutBracket = s.LastIndexOf(']');
                int bestCut = Math.Max(cut, Math.Max(cutBrace, cutBracket));
                if (bestCut <= 1 || bestCut >= s.Length - 1)
                {
                    if (bestCut == s.Length - 1)
                        s = s.Substring(0, s.Length - 1).TrimEnd();
                    else
                        break;
                }
                else
                {
                    s = (bestCut == cut) ? s.Substring(0, cut).TrimEnd() : s.Substring(0, bestCut + 1).TrimEnd();
                }
            }
            return "";
        }

        private static string CloseUnbalancedJson(string s)
        {
            if (string.IsNullOrWhiteSpace(s))
                return "";

            Stack<char> stack = new Stack<char>();
            bool inStr = false;
            bool escape = false;

            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (inStr)
                {
                    if (escape) { escape = false; }
                    else if (ch == '\\') { escape = true; }
                    else if (ch == '"') { inStr = false; }
                    continue;
                }
                if (ch == '"')
                {
                    inStr = true;
                }
                else if (ch == '{')
                {
                    stack.Push('}');
                }
                else if (ch == '[')
                {
                    stack.Push(']');
                }
                else if (ch == '}' || ch == ']')
                {
                    if (stack.Count > 0 && stack.Peek() == ch)
                        stack.Pop();
                }
            }

            StringBuilder sb = new StringBuilder(s.TrimEnd());
            if (inStr)
            {
                if (escape && sb.Length > 0)
                    sb.Length -= 1;
                sb.Append('"');
            }
            while (sb.Length > 0 && (sb[sb.Length - 1] == ',' || sb[sb.Length - 1] == ':'))
                sb.Length -= 1;

            while (stack.Count > 0)
                sb.Append(stack.Pop());

            return sb.ToString();
        }

        private static bool LooksLikeBriefInquiryDict(Dictionary<string, object> obj)
        {
            if (obj == null || obj.Count == 0)
                return false;
            return obj.ContainsKey("summary")
                || obj.ContainsKey("direction_options")
                || obj.ContainsKey("directionOptions")
                || obj.ContainsKey("questions")
                || obj.ContainsKey("readiness_score")
                || obj.ContainsKey("readinessScore");
        }

        private static IList GetListFlexible(Dictionary<string, object> map, params string[] keys)
        {
            if (map == null || keys == null)
                return null;
            for (int i = 0; i < keys.Length; i++)
            {
                object val;
                if (map.TryGetValue(keys[i], out val) && val != null)
                {
                    IList list = val as IList;
                    if (list != null)
                        return list;
                }
            }
            return null;
        }

        private static DesignClarificationResult ParseAiBriefInquiryJson(
            JavaScriptSerializer serializer,
            string contentText,
            DesignClarificationResult baseline)
        {
            List<string> candidates = ExtractJsonObjectCandidates(contentText);
            Dictionary<string, object> obj = null;

            for (int i = 0; i < candidates.Count; i++)
            {
                string cand = candidates[i];
                Dictionary<string, object> parsedObj = DeserializeDict(serializer, cand);
                if (parsedObj == null)
                {
                    string cleaned = Regex.Replace(cand, ",\\s*([}\\]])", "$1");
                    parsedObj = DeserializeDict(serializer, cleaned);
                }
                if (parsedObj != null && LooksLikeBriefInquiryDict(parsedObj))
                {
                    obj = parsedObj;
                    break;
                }
            }

            if (obj == null)
                return null;

            DesignClarificationResult res = new DesignClarificationResult();
            res.MatchedIndustryId = baseline.MatchedIndustryId ?? "";
            res.MatchedIndustryName = baseline.MatchedIndustryName ?? "";
            res.MissingHints = new List<string>(baseline.MissingHints);
            res.StructuredQuestions = new List<DesignInquiryQuestion>(baseline.StructuredQuestions);

            string summary = GetString(obj, "summary").Trim();
            res.Summary = !string.IsNullOrEmpty(summary) ? summary : baseline.Summary;

            int score = baseline.ReadinessScore;
            object scoreObj;
            if ((obj.TryGetValue("readiness_score", out scoreObj) || obj.TryGetValue("readinessScore", out scoreObj)) && scoreObj != null)
            {
                int parsedScore;
                if (int.TryParse(Convert.ToString(scoreObj, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out parsedScore))
                    score = Math.Max(0, Math.Min(100, parsedScore));
            }
            res.ReadinessScore = score;

            bool needsClar = baseline.NeedsClarification;
            object needsObj;
            if ((obj.TryGetValue("needs_clarification", out needsObj) || obj.TryGetValue("needsClarification", out needsObj)) && needsObj != null)
            {
                bool parsedBool;
                if (OutputPathGuard.TryConvertBool(needsObj, out parsedBool))
                    needsClar = parsedBool;
            }
            res.NeedsClarification = needsClar;

            IList qArr = GetListFlexible(obj, "questions");
            if (qArr != null)
            {
                for (int i = 0; i < qArr.Count && res.Questions.Count < 3; i++)
                {
                    string q = qArr[i] != null ? Convert.ToString(qArr[i], CultureInfo.InvariantCulture).Trim() : "";
                    if (!string.IsNullOrEmpty(q) && !res.Questions.Contains(q))
                        res.Questions.Add(q);
                }
            }
            if (res.Questions.Count == 0 && baseline.Questions != null)
            {
                for (int i = 0; i < baseline.Questions.Count && res.Questions.Count < 3; i++)
                    res.Questions.Add(baseline.Questions[i]);
            }

            IList optArr = GetListFlexible(obj, "direction_options", "directionOptions");
            string[] defaultIds = new string[] { "opt_a", "opt_b", "opt_c" };
            if (optArr != null)
            {
                for (int i = 0; i < optArr.Count && res.DirectionOptions.Count < 3; i++)
                {
                    Dictionary<string, object> item = optArr[i] as Dictionary<string, object>;
                    if (item == null) continue;

                    string title = GetString(item, "title").Trim();
                    string snippet = GetString(item, "promptSnippet").Trim();
                    if (string.IsNullOrEmpty(snippet))
                        snippet = GetString(item, "prompt_snippet").Trim();
                    if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(snippet))
                        continue;

                    DesignDirectionOption opt = new DesignDirectionOption();
                    string id = GetString(item, "id").Trim();
                    opt.Id = !string.IsNullOrEmpty(id) ? id : defaultIds[res.DirectionOptions.Count];
                    opt.Title = title;
                    opt.Subtitle = GetString(item, "subtitle").Trim();
                    opt.PromptSnippet = snippet;
                    string texRaw = GetString(item, "textureMode");
                    if (string.IsNullOrEmpty(texRaw)) texRaw = GetString(item, "texture_mode");
                    opt.TextureMode = PackagingDesignDirector.NormalizeTextureMode(texRaw);
                    string dirRaw = GetString(item, "layoutDirection");
                    if (string.IsNullOrEmpty(dirRaw)) dirRaw = GetString(item, "layout_direction");
                    opt.LayoutDirection = PackagingDesignDirector.NormalizeLayoutDirection(dirRaw);
                    string pHex = GetString(item, "primaryHex").Trim();
                    if (string.IsNullOrEmpty(pHex)) pHex = GetString(item, "primary_hex").Trim();
                    string aHex = GetString(item, "accentHex").Trim();
                    if (string.IsNullOrEmpty(aHex)) aHex = GetString(item, "accent_hex").Trim();
                    opt.PrimaryHex = SanitizeOptionHex(pHex);
                    opt.AccentHex = SanitizeOptionHex(aHex);

                    bool preferAi = true;
                    object aiObj;
                    if ((item.TryGetValue("preferAiCover", out aiObj) || item.TryGetValue("prefer_ai_cover", out aiObj)) && aiObj != null)
                    {
                        bool pb;
                        if (OutputPathGuard.TryConvertBool(aiObj, out pb))
                            preferAi = pb;
                    }
                    opt.PreferAiCover = preferAi;
                    res.DirectionOptions.Add(opt);
                }
            }

            // Ensure always 3 valid options by topping up from baseline
            if (baseline.DirectionOptions != null)
            {
                for (int i = 0; i < baseline.DirectionOptions.Count && res.DirectionOptions.Count < 3; i++)
                    res.DirectionOptions.Add(baseline.DirectionOptions[i]);
            }

            // Populate SuggestedPrompts from parsed options first
            for (int i = 0; i < res.DirectionOptions.Count && res.SuggestedPrompts.Count < 3; i++)
            {
                string sn = (res.DirectionOptions[i].PromptSnippet ?? "").Trim();
                if (!string.IsNullOrEmpty(sn) && !res.SuggestedPrompts.Contains(sn))
                    res.SuggestedPrompts.Add(sn);
            }
            if (res.SuggestedPrompts.Count < 3 && baseline.SuggestedPrompts != null)
            {
                for (int i = 0; i < baseline.SuggestedPrompts.Count && res.SuggestedPrompts.Count < 3; i++)
                {
                    string sp = (baseline.SuggestedPrompts[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(sp) && !res.SuggestedPrompts.Contains(sp))
                        res.SuggestedPrompts.Add(sp);
                }
            }

            return res;
        }

        private static string SanitizeOptionHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return "";
            string s = hex.Trim();
            if (!s.StartsWith("#", StringComparison.Ordinal))
                s = "#" + s;
            if (s.Length != 7)
                return "";
            for (int i = 1; i < 7; i++)
            {
                char c = s[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return "";
            }
            return s.ToUpperInvariant();
        }

        private static List<DesignInquiryQuestion> BuildStructuredInquiryQuestions(
            PackagingBrief b,
            IndustryDnaProfile profile,
            bool hasVisualRef,
            List<string> certs)
        {
            List<DesignInquiryQuestion> list = new List<DesignInquiryQuestion>();
            string normDir = PackagingDesignDirector.NormalizeLayoutDirection(b.LayoutDirection);
            string normTex = PackagingDesignDirector.NormalizeTextureMode(b.TextureMode);

            DesignInquiryQuestion qDir = new DesignInquiryQuestion();
            qDir.Key = "direction";
            qDir.Prompt = "你更偏好哪一种盒面构图与版式流派？";
            qDir.Choices = new List<string>
            {
                "无框纯色留白（苹果/静奢极简）",
                "左对齐编辑排版（Aesop/院线专业）",
                "跨面 360° 大色块海报（潮流吸睛）",
                "当代东方宣纸留白 / 典藏铭牌"
            };
            if (normDir == "minimal_frameless") qDir.SelectedChoice = qDir.Choices[0];
            else if (normDir == "editorial_type") qDir.SelectedChoice = qDir.Choices[1];
            else if (normDir == "color_block_360") qDir.SelectedChoice = qDir.Choices[2];
            else if (normDir == "oriental_open" || normDir == "luxury_plaque") qDir.SelectedChoice = qDir.Choices[3];
            list.Add(qDir);

            DesignInquiryQuestion qTex = new DesignInquiryQuestion();
            qTex.Key = "texture";
            qTex.Prompt = "盒身底面质感需要完全纯色无底纹，还是保留纸感/暗纹？";
            qTex.Choices = new List<string>
            {
                "纯净实底 · 0 底纹（推荐现代极简）",
                "克制纸感 · 宣纸/棉纸原浆触感",
                "精致工艺暗纹 · 局部压纹/烫印",
                "交给 AI 按行业自动判断"
            };
            if (normTex == "pure_flat") qTex.SelectedChoice = qTex.Choices[0];
            else if (normTex == "subtle_paper") qTex.SelectedChoice = qTex.Choices[1];
            else if (normTex == "craft_pattern") qTex.SelectedChoice = qTex.Choices[2];
            list.Add(qTex);

            DesignInquiryQuestion qHero = new DesignInquiryQuestion();
            qHero.Key = "hero_mode";
            qHero.Prompt = "主封面视觉呈现方式偏好哪一种？";
            qHero.Choices = new List<string>
            {
                "AI 生成商业棚拍主封面 + CAD 精准合版（推荐）",
                "纯字体比例与高级留白构成（无图也高级）",
                "使用我上传的产品实拍/品牌 Logo 精准合成"
            };
            if (hasVisualRef) qHero.SelectedChoice = qHero.Choices[2];
            list.Add(qHero);

            DesignInquiryQuestion qAud = new DesignInquiryQuestion();
            qAud.Key = "audience";
            qAud.Prompt = "目标销售渠道与背面合规/认证标识需求？";
            qAud.Choices = new List<string>
            {
                "国内零售/电商（预留 3C / 环保 / EAN-13 条码）",
                "欧美/日韩出海（CE / FCC / RoHS / WEEE）",
                "礼赠/概念展陈（极简背面，少图标）"
            };
            if (certs != null && certs.Count > 0)
            {
                bool hasExport = certs.Contains("ce") || certs.Contains("fcc") || certs.Contains("ukca");
                qAud.SelectedChoice = hasExport ? qAud.Choices[1] : qAud.Choices[0];
            }
            list.Add(qAud);

            return list;
        }

        private static List<DesignDirectionOption> BuildThreeDirectionOptions(
            PackagingBrief b,
            ProductCategoryPreset cat,
            IndustryDnaProfile profile,
            bool hasVisualRef)
        {
            List<DesignDirectionOption> opts = new List<DesignDirectionOption>();
            string subject = !string.IsNullOrWhiteSpace(b.ProductName)
                ? b.ProductName.Trim()
                : (profile != null && !string.IsNullOrWhiteSpace(profile.DisplayName) ? profile.DisplayName : (cat != null ? cat.DisplayName : "旗舰产品"));

            string cleanLightGround = "#F5F5F2";
            string cleanAccent = "#18181B";
            if (profile != null)
            {
                if (!string.IsNullOrWhiteSpace(profile.GroundHex) && IsLightHexColor(profile.GroundHex))
                    cleanLightGround = profile.GroundHex.ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(profile.AccentHex))
                    cleanAccent = profile.AccentHex.ToUpperInvariant();
            }

            // Option A: Always Ultra-Clean Pure-Flat Frameless Minimalism (0 pattern!)
            DesignDirectionOption optA = new DesignDirectionOption();
            optA.Id = "opt_a";
            optA.Title = "方案A · 极致纯色留白";
            optA.Subtitle = "纯净无底纹哑光实底 + 零外框大留白，靠字标比例与商业级主视觉取胜";
            optA.TextureMode = "pure_flat";
            optA.LayoutDirection = "minimal_frameless";
            optA.PrimaryHex = cleanLightGround;
            optA.AccentHex = cleanAccent;
            optA.PreferAiCover = true;
            optA.PromptSnippet = "Apple/静奢风极致纯色无底纹" + subject + "包装主封面，温润哑光实底 " + cleanLightGround
                + " 零背景花纹零装饰框线，大面积呼吸留白，" + (hasVisualRef ? "以实拍主图精准居中配柔和接地投影" : "以高定商业棚拍主视觉与极简字标居中构图")
                + "，高级克制零售交付感";
            opts.Add(optA);

            // Option B: Industry-Native Anti-Template Direction (4 distinct archetypes across 100 industries!)
            string indArchetype = ClassifyIndustryDirectionArchetype(b, profile);
            DesignDirectionOption optB = new DesignDirectionOption();
            optB.Id = "opt_b";
            optB.PreferAiCover = true;

            if (indArchetype == "oriental")
            {
                string gHex = (profile != null && !string.IsNullOrWhiteSpace(profile.GroundHex) && IsLightHexColor(profile.GroundHex))
                    ? profile.GroundHex.ToUpperInvariant() : "#F5EFE3";
                string aHex = (profile != null && !string.IsNullOrWhiteSpace(profile.AccentHex))
                    ? profile.AccentHex.ToUpperInvariant() : "#C9A227";
                optB.Title = "方案B · 当代东方宣纸留白";
                optB.Subtitle = "温润宣纸微纸感、零居中白框、偏右竖排宋体配一枚克制朱砂印";
                optB.TextureMode = "subtle_paper";
                optB.LayoutDirection = "oriental_open";
                optB.PrimaryHex = gHex;
                optB.AccentHex = aHex;
                optB.PromptSnippet = "当代东方无框留白（原研哉/观夏风）" + subject + "包装主封面，温润宣纸棉纸底色 " + gHex
                    + " 不铺复杂暗纹、不画居中白方框，大面积素雅留白配偏右竖排宋体主标题与一枚小巧朱砂印章，克制雅致东方礼赠美学";
            }
            else if (indArchetype == "editorial")
            {
                string gHex = (profile != null && !string.IsNullOrWhiteSpace(profile.GroundHex))
                    ? profile.GroundHex.ToUpperInvariant() : "#F2EEE6";
                string aHex = (profile != null && !string.IsNullOrWhiteSpace(profile.AccentHex))
                    ? profile.AccentHex.ToUpperInvariant() : "#222428";
                optB.Title = "方案B · 左对齐编辑排版";
                optB.Subtitle = "Aesop/院线纯色编辑风：零图标零花框，靠严格左对齐字阶与留白立高级感";
                optB.TextureMode = "pure_flat";
                optB.LayoutDirection = "editorial_type";
                optB.PrimaryHex = gHex;
                optB.AccentHex = aHex;
                optB.PromptSnippet = "Aesop/院线杂志编辑排版" + subject + "包装主封面，纯净无底纹哑光实底 " + gHex
                    + "，严格左对齐层次字阶与成分/序列编号，零装饰边框与多余图标，克制理性高端护肤与生活方式调性";
            }
            else if (indArchetype == "tech")
            {
                string gHex = (profile != null && !string.IsNullOrWhiteSpace(profile.AltGroundHex))
                    ? profile.AltGroundHex.ToUpperInvariant() : "#16171B";
                string aHex = (profile != null && !string.IsNullOrWhiteSpace(profile.AltAccentHex))
                    ? profile.AltAccentHex.ToUpperInvariant() : "#E85D2A";
                optB.Title = "方案B · 硬核纯字工业海报";
                optB.Subtitle = "Nothing/TE 纯哑黑工业海报：零碳纤乱网，超大锐利型号字标+微色标";
                optB.TextureMode = "pure_flat";
                optB.LayoutDirection = "tech_poster";
                optB.PrimaryHex = gHex;
                optB.AccentHex = aHex;
                optB.PromptSnippet = "Nothing/Teenage Engineering 硬核工业海报风" + subject + "包装主封面，纯哑光深石墨实底 " + gHex
                    + " 零碳纤杂网零蓝图乱线，超大锐利无衬线型号字标配一抹克制强调色 " + aHex + " 微条与棚拍硬核产品光影";
            }
            else
            {
                string gHex = (profile != null && !string.IsNullOrWhiteSpace(profile.BrandSignatureGroundHex))
                    ? profile.BrandSignatureGroundHex.ToUpperInvariant() : "#F3EADF";
                string aHex = (profile != null && !string.IsNullOrWhiteSpace(profile.BrandSignatureAccentHex))
                    ? profile.BrandSignatureAccentHex.ToUpperInvariant() : "#D94E2A";
                optB.Title = "方案B · 跨面360°撞色海报";
                optB.Subtitle = "无外框高饱和大色块横穿盒身，纯色撞击+超大现代显示字标极度吸睛";
                optB.TextureMode = "pure_flat";
                optB.LayoutDirection = "color_block_360";
                optB.PrimaryHex = gHex;
                optB.AccentHex = aHex;
                optB.PromptSnippet = "现代潮流跨面360°大色块海报风" + subject + "包装主封面，纯净无底纹鲜明色块 " + gHex
                    + " 与高对比点缀色 " + aHex + " 无边框撞色构图，超大现代显示字体配通透棚拍主视觉，货架第一眼强辨识";
            }
            opts.Add(optB);

            // Option C: Collectible Tactile Craft / Luxury AI Art Cover
            DesignDirectionOption optC = new DesignDirectionOption();
            optC.Id = "opt_c";
            string altGround = (profile != null && !string.IsNullOrWhiteSpace(profile.AltGroundHex))
                ? profile.AltGroundHex.ToUpperInvariant()
                : "#18212D";
            string altAccent = (profile != null && !string.IsNullOrWhiteSpace(profile.AltAccentHex))
                ? profile.AltAccentHex.ToUpperInvariant()
                : "#C8A464";
            optC.Title = "方案C · 高定材质暗纹典藏";
            optC.Subtitle = "深邃品牌专色 + 极克制局部压纹暗纹与平贴铭牌，打造高定礼赠仪式感";
            optC.TextureMode = "craft_pattern";
            optC.LayoutDirection = "luxury_plaque";
            optC.PrimaryHex = altGround;
            optC.AccentHex = altAccent;
            optC.PreferAiCover = true;
            optC.PromptSnippet = "Pentawards高定典藏礼盒" + subject + "包装主封面，深邃哑光专色 " + altGround
                + " 辅以极克制局部盲压暗纹与哑香槟金 " + altAccent + " 平贴铭牌细节（零假阴影、不喧宾夺主），主打高定商业艺术主视觉";
            opts.Add(optC);

            return opts;
        }

        private static string ClassifyIndustryDirectionArchetype(PackagingBrief b, IndustryDnaProfile profile)
        {
            string combined = ((b != null ? (b.CategoryKey + " " + b.ProductName + " " + b.CustomPrompt) : "")
                + " " + (profile != null ? (profile.IndustryId + " " + profile.CategoryKey + " " + profile.DisplayName + " " + profile.MappedSystemKey + " " + profile.PreferredTopologyKey) : "")).ToLowerInvariant();

            if (ContainsAnyToken(combined, new string[] { "tea", "茶", "月饼", "mooncake", "白酒", "黄酒", "国潮", "新中式", "中式", "糕点", "枸杞", "燕窝", "滋补", "香薰", "线香", "neo_chinese", "oriental", "scroll" }))
                return "oriental";
            if (ContainsAnyToken(combined, new string[] { "skincare", "beauty", "cosmetic", "护肤", "美妆", "精华", "面霜", "药妆", "院线", "香氛", "香水", "洗护", "保健", "营养", "apothecary", "editorial", "clinical" }))
                return "editorial";
            if (ContainsAnyToken(combined, new string[] { "earbud", "audio", "耳机", "音箱", "mouse", "keyboard", "鼠标", "键盘", "电竞", "外设", "数码", "电子", "充电", "手表", "相机", "drone", "cyber", "tech", "gaming" }))
                return "tech";
            return "color_block";
        }

        private static bool IsLightHexColor(string hex)
        {
            string clean = SanitizeOptionHex(hex);
            if (clean.Length != 7) return false;
            try
            {
                int r = Convert.ToInt32(clean.Substring(1, 2), 16);
                int g = Convert.ToInt32(clean.Substring(3, 2), 16);
                int b = Convert.ToInt32(clean.Substring(5, 2), 16);
                double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                return lum >= 0.72;
            }
            catch
            {
                return false;
            }
        }

        private static bool HasColorOrPaletteCue(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt)) return false;
            string p = prompt.ToLowerInvariant();
            return ContainsAnyToken(p, new string[]
            {
                "#", "白", "黑", "灰", "金", "蓝", "绿", "红", "橙", "粉", "紫", "棕", "米", "钛", "铜", "银", "靛", "朱砂", "莫兰迪", "撞色", "配色", "纯色",
                "white", "black", "grey", "gray", "gold", "blue", "green", "red", "orange", "cream", "beige", "navy", "titanium", "matte"
            });
        }

        private static bool HasTextureOrCompositionCue(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt)) return false;
            string p = prompt.ToLowerInvariant();
            return ContainsAnyToken(p, new string[]
            {
                "无底纹", "纯色", "留白", "极简", "无框", "左对齐", "编辑", "色块", "海报", "大图", "竖排", "铭牌", "宣纸", "棉纸", "牛皮纸", "哑光", "雾面", "磨砂",
                "暗纹", "烫金", "压纹", "击凸", "线框", "碳纤", "极细", "苹果", "无印", "国风", "新中式", "赛博", "电竞", "潮玩", "院线", "静奢", "奢华", "复古",
                "minimal", "frameless", "editorial", "poster", "flat", "paper", "deboss", "emboss", "luxury", "oriental", "cyber", "kraft"
            });
        }

        private static bool ContainsAnyToken(string text, string[] tokens)
        {
            if (string.IsNullOrEmpty(text) || tokens == null) return false;
            for (int i = 0; i < tokens.Length; i++)
            {
                if (!string.IsNullOrEmpty(tokens[i]) && text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static bool IsConcreteDesignPrompt(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                return false;
            string s = prompt.Trim();
            if (s.Length < 8)
                return false;

            string[] vaguePhrases = new string[]
            {
                "帮我设计包装",
                "帮我设计一下包装",
                "帮我设计一下这个包装",
                "设计一个包装",
                "设计一下",
                "做个包装",
                "做个盒子",
                "设计个包装盒",
                "优化包装",
                "优化一下包装",
                "好看一点",
                "高端一点"
            };
            for (int i = 0; i < vaguePhrases.Length; i++)
            {
                if (string.Equals(s, vaguePhrases[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // Catch short generic requests like "帮我设计一款耳机包装" lacking visual style, color, texture, or composition cues
            bool isGenericRequest = s.Length <= 30 && ContainsAnyToken(s, new string[]
            {
                "帮我设计", "设计一款", "设计一个", "做一款", "做一个", "做个", "给我设计", "想要一个", "想做一个", "设计个"
            });
            if (isGenericRequest && !HasColorOrPaletteCue(s) && !HasTextureOrCompositionCue(s))
                return false;

            return true;
        }

        /// <summary>
        /// Builds a commercial studio product photo retouching prompt (Stage 2) for the relay image model.
        /// Strictly preserves original product silhouette/details while upgrading lighting and removing background clutter.
        /// </summary>
        public static string BuildProductRetouchPrompt(
            PackagingBrief brief,
            ReferenceImageItem sourcePhoto,
            string retouchStyle)
        {
            PackagingBrief b = brief ?? new PackagingBrief();
            string style = (retouchStyle ?? b.ProductRetouchStyle ?? "studio_clean").Trim();
            string lowStyle = style.ToLowerInvariant();
            string prodTitle = !string.IsNullOrWhiteSpace(b.ProductName) ? b.ProductName.Trim() : "";
            string brandTitle = !string.IsNullOrWhiteSpace(b.BrandName) ? b.BrandName.Trim() : "";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【商业产品图棚拍精修任务 / Commercial Product Studio Retouching】");
            sb.AppendLine("请基于附带的产品实拍参考图进行旗舰商业级棚拍精修，为后续印刷包装封面合成准备高清产品主体位图：");
            sb.AppendLine("1. 严格忠实保留原产品的外观轮廓、几何比例、结构细节、按键/接口、材质纹理与原有机身标识，严禁篡改产品形态或重画成其他产品！");
            sb.AppendLine("2. 彻底清除杂乱拍摄背景、桌面杂物、灰尘划痕、杂乱反光与阴影瑕疵。");

            if (lowStyle == "dark_luxury" || lowStyle.IndexOf("暗黑", StringComparison.Ordinal) >= 0 || lowStyle.IndexOf("黑底", StringComparison.Ordinal) >= 0)
            {
                sb.AppendLine("3. 背景与布光：置于纯净高级深曜石哑黑无接缝棚拍背景（#14161D）正中，精准双侧轮廓光（rim light）勾勒金属/磨砂边缘质感，底部保留极克制柔和接地投影。");
            }
            else if (lowStyle == "natural_soft" || lowStyle.IndexOf("暖白", StringComparison.Ordinal) >= 0 || lowStyle.IndexOf("自然", StringComparison.Ordinal) >= 0)
            {
                sb.AppendLine("3. 背景与布光：置于温润柔和浅米白无接缝棚拍背景（#F6F3EE）正中，自然漫反射柔光箱主光突出细腻材质肌理，底部保留轻柔自然接触投影。");
            }
            else if (lowStyle == "studio_clean" || string.IsNullOrEmpty(lowStyle))
            {
                sb.AppendLine("3. 背景与布光：将完整产品主体置于 100% 均匀纯白无阴影杂色的隔离背景（#FFFFFF）正中（无灰暗地面渐变、无切边，四周留出 ≥14% 纯白边距，便于程序自动抠图为透明 Alpha 通道无缝融入任意深色或浅色包装），旗舰商业柔光箱布光+锐利高光边缘，材质细节清晰饱满。");
            }
            else
            {
                sb.AppendLine("3. 精修风格定制：" + style + "（主体居中完整，四周留出 ≥14% 均匀纯净背景安全边距，便于自动抠图透明化合成到包装盒面）。");
            }

            if (!string.IsNullOrEmpty(brandTitle) || !string.IsNullOrEmpty(prodTitle))
                sb.AppendLine("4. 产品参考：" + (brandTitle + " " + prodTitle).Trim() + "（仅作理解材质参考，严禁在背景中额外添加任何文字、标语、角标、促销贴纸、边框或水印）。");
            else
                sb.AppendLine("4. 严禁在画面中额外添加任何文字、Logo、装饰图形、边框、价格标签或水印。");

            sb.Append("STRICT FIDELITY: Commercial e-commerce & packaging studio retouch of the exact uploaded product photo. Preserve 100% exact industrial design, geometry, proportions, and materials. Remove all background clutter, dust, glare defects, and heavy cast floor shadows; isolate the full product centered with >=14% uniform solid background margin ready for clean alpha matting onto dark or light packaging; upgrade to flagship softbox studio lighting with crisp rim definition; ZERO text, ZERO watermarks, ZERO extra props.");
            return sb.ToString();
        }

        /// <summary>
        /// Stage 2: Calls the configured relay image model (OpenAI /v1/images/edits, chat fallback, Gemini, Seedream, or Wanx)
        /// to retouch a user-uploaded product photograph into a commercial studio-ready bitmap.
        /// </summary>
        public async Task<ImageGenerationResponse> RetouchProductPhotoAsync(
            PackagingApiConfigStore config,
            SettingsStore hostSettings,
            ProductRetouchRequest request,
            Action<string> progress,
            CancellationToken ct)
        {
            if (request == null || request.SourcePhoto == null)
                return ImageGenerationResponse.Fail("请先上传至少一张客户产品实拍图再执行 AI 精修。", "", config != null ? config.ProviderPreset : "", config != null ? config.Model : "", 0);

            string prompt = !string.IsNullOrWhiteSpace(request.PromptOverride)
                ? request.PromptOverride.Trim()
                : BuildProductRetouchPrompt(request.Brief, request.SourcePhoto, request.RetouchStyle);

            ImageGenerationRequest genReq = new ImageGenerationRequest();
            genReq.Brief = request.Brief != null ? request.Brief.Clone() : new PackagingBrief();
            genReq.Brief.AttachDielineBlueprintAsRef = false;
            genReq.Dieline = null;
            genReq.Mode = PackagingGenerationMode.FlatDielineArtwork;
            genReq.PromptOverride = prompt;
            genReq.OutputSize = !string.IsNullOrWhiteSpace(request.OutputSize) ? request.OutputSize.Trim() : "1024x1024";
            genReq.AspectRatio = "1:1";
            genReq.VariantCount = 1;
            genReq.ReferenceImages = new List<ReferenceImageItem> { request.SourcePhoto.Clone() };

            ReportProgress(progress, "正在调用中转站生图模型精修客户产品图…");
            return await GenerateAsync(config, hostSettings, genReq, progress, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Stage 4 Vision Assist: Uses the configured main AI multimodal endpoint to inspect the generated
        /// packaging flat bitmap (focal subject rect, baked-in text detection, optimal placement & ink tokens).
        /// Falls back seamlessly to the deterministic 2D 8x12 saliency baseline when offline, unconfigured, or non-vision.
        /// </summary>
        public static async Task<BitmapLayoutOptimizationPlan> AnalyzeBitmapWithVisionAsync(
            SettingsStore mainAiSettings,
            byte[] bitmapBytes,
            PackagingBrief brief,
            BitmapLayoutOptimizationPlan saliencyBaseline,
            CancellationToken ct)
        {
            BitmapLayoutOptimizationPlan baseline = saliencyBaseline ?? new BitmapLayoutOptimizationPlan();
            if (mainAiSettings == null || bitmapBytes == null || bitmapBytes.Length == 0)
                return baseline;

            string rawBaseUrl = (mainAiSettings.BaseUrl ?? "").Trim();
            string model = (mainAiSettings.Model ?? "").Trim();
            string apiKey = "";
            try { apiKey = (mainAiSettings.GetApiKey() ?? "").Trim(); } catch { apiKey = ""; }

            bool isLocal = rawBaseUrl.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) >= 0
                || rawBaseUrl.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0;
            if (string.IsNullOrEmpty(rawBaseUrl) || string.IsNullOrEmpty(model))
                return baseline;
            if (string.IsNullOrEmpty(apiKey) && !isLocal)
                return baseline;
            if (!string.IsNullOrEmpty(apiKey) && !ValidateApiKeyChars(apiKey))
                return baseline;

            string endpoint = BuildMainAiChatCompletionsUrl(rawBaseUrl);
            if (string.IsNullOrEmpty(endpoint))
                return baseline;

            byte[] compactImgBytes = DownsampleImageBytesForVision(bitmapBytes, 512);
            if (compactImgBytes == null || compactImgBytes.Length == 0)
                return baseline;

            string dataUri = "data:image/png;base64," + Convert.ToBase64String(compactImgBytes);

            try
            {
                EnsureTlsConfigured();
                string sysPrompt = "你是包装印前视觉版式分析引擎。请分析这张包装主封面位图，只返回一个严格合法的 JSON 对象：\n"
                    + "{\"focal_box\":[x,y,w,h],\"has_baked_typography\":false,\"header_placement\":\"top|bottom\",\"alignment\":\"center|left|right\",\"title_ink_hex\":\"#F8FAFC\",\"accent_hex\":\"#C9A227\",\"summary\":\"1句简短中文视觉构图结论\"}\n"
                    + "规则：focal_box 为主产品/主图形的归一化包围盒（0..1）；若位图内本身已印有清晰主标题文字则 has_baked_typography=true，否则 false；header_placement 选最干净且不遮挡主体的区域。";

                string userPrompt = "产品：" + (brief != null ? ((brief.BrandName ?? "") + " " + (brief.ProductName ?? "")).Trim() : "")
                    + "。请分析主体位置、是否已内嵌标题文字以及最佳矢量转曲排版区域与高对比文字色，严格输出 JSON。";

                List<object> userParts = new List<object>
                {
                    new Dictionary<string, object> { { "type", "text" }, { "text", userPrompt } },
                    new Dictionary<string, object>
                    {
                        { "type", "image_url" },
                        { "image_url", new Dictionary<string, object> { { "url", dataUri } } }
                    }
                };

                List<object> messages = new List<object>
                {
                    new Dictionary<string, object> { { "role", "system" }, { "content", sysPrompt } },
                    new Dictionary<string, object> { { "role", "user" }, { "content", userParts } }
                };

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;

                using (CancellationTokenSource timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(18)))
                using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token))
                using (HttpClientHandler handler = new HttpClientHandler())
                {
                    try { handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; } catch { }
                    using (HttpClient client = new HttpClient(handler, false))
                    using (CancellationTokenRegistration reg = linkedCts.Token.Register(delegate
                    {
                        try { client.CancelPendingRequests(); } catch { }
                    }))
                    {
                        client.Timeout = TimeSpan.FromSeconds(20);
                        Dictionary<string, object> payload = new Dictionary<string, object>();
                        payload["model"] = model;
                        payload["messages"] = messages;
                        payload["max_tokens"] = 512;
                        payload["temperature"] = 0.1;

                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                        {
                            if (!string.IsNullOrEmpty(apiKey))
                                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                            req.Content = new StringContent(serializer.Serialize(payload), Encoding.UTF8, "application/json");

                            using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token).ConfigureAwait(false))
                            {
                                if (!resp.IsSuccessStatusCode)
                                    return baseline;
                                string respBody = await ReadBodySafeAsync(resp, linkedCts.Token).ConfigureAwait(false);
                                if (string.IsNullOrWhiteSpace(respBody))
                                    return baseline;

                                string contentText;
                                string reasoningText;
                                ExtractChatCompletionContentAndReasoning(serializer, respBody, out contentText, out reasoningText);
                                ApplyVisionAnalysisJsonToPlan(serializer, contentText, reasoningText, baseline);
                                return baseline;
                            }
                        }
                    }
                }
            }
            catch
            {
                return baseline;
            }
        }

        private static byte[] DownsampleImageBytesForVision(byte[] rawBytes, int maxEdge)
        {
            if (rawBytes == null || rawBytes.Length == 0)
                return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(rawBytes))
                using (Image src = Image.FromStream(ms))
                {
                    int maxDim = Math.Max(src.Width, src.Height);
                    if (maxDim <= maxEdge)
                        return rawBytes;
                    double scale = (double)maxEdge / maxDim;
                    int tw = Math.Max(32, (int)Math.Round(src.Width * scale));
                    int th = Math.Max(32, (int)Math.Round(src.Height * scale));
                    using (Bitmap dst = new Bitmap(tw, th, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(dst))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(src, 0, 0, tw, th);
                        }
                        using (MemoryStream outMs = new MemoryStream())
                        {
                            dst.Save(outMs, System.Drawing.Imaging.ImageFormat.Png);
                            return outMs.ToArray();
                        }
                    }
                }
            }
            catch
            {
                return rawBytes;
            }
        }

        internal static bool ApplyVisionAnalysisJsonToPlan(
            JavaScriptSerializer serializer,
            string contentText,
            string reasoningText,
            BitmapLayoutOptimizationPlan plan)
        {
            if (plan == null)
                return false;
            JavaScriptSerializer ser = serializer ?? new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            string combined = !string.IsNullOrWhiteSpace(contentText) ? StripThinkBlocks(contentText) : (reasoningText ?? "");
            List<string> candidates = ExtractJsonObjectCandidates(combined);
            for (int i = 0; i < candidates.Count; i++)
            {
                Dictionary<string, object> obj = DeserializeDict(ser, candidates[i]);
                if (obj == null) continue;
                if (!obj.ContainsKey("focal_box") && !obj.ContainsKey("header_placement") && !obj.ContainsKey("has_baked_typography"))
                    continue;

                IList fb = GetListFlexible(obj, "focal_box", "focalBox");
                if (fb != null && fb.Count >= 4)
                {
                    double fx, fy, fw, fh;
                    if (double.TryParse(Convert.ToString(fb[0], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out fx)
                        && double.TryParse(Convert.ToString(fb[1], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out fy)
                        && double.TryParse(Convert.ToString(fb[2], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out fw)
                        && double.TryParse(Convert.ToString(fb[3], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out fh)
                        && fw > 0.05 && fh > 0.05 && fx >= 0.0 && fy >= 0.0 && fx < 0.95 && fy < 0.95)
                    {
                        plan.HeroFocalXFrac = Math.Max(0.0, Math.Min(0.9, fx));
                        plan.HeroFocalYFrac = Math.Max(0.0, Math.Min(0.9, fy));
                        plan.HeroFocalWFrac = Math.Max(0.08, Math.Min(1.0 - plan.HeroFocalXFrac, fw));
                        plan.HeroFocalHFrac = Math.Max(0.08, Math.Min(1.0 - plan.HeroFocalYFrac, fh));
                    }
                }

                object bakedObj;
                if ((obj.TryGetValue("has_baked_typography", out bakedObj) || obj.TryGetValue("hasBakedTypography", out bakedObj)) && bakedObj != null)
                {
                    bool bv;
                    if (OutputPathGuard.TryConvertBool(bakedObj, out bv))
                        plan.HasBakedTypography = bv;
                }

                string place = GetString(obj, "header_placement").Trim().ToLowerInvariant();
                if (place == "top" || place == "bottom")
                    plan.HeaderPlacement = place;

                string align = GetString(obj, "alignment").Trim().ToLowerInvariant();
                if (align == "center" || align == "left" || align == "right")
                    plan.AlignmentPreference = align;

                string tHex = SanitizeOptionHex(GetString(obj, "title_ink_hex"));
                if (!string.IsNullOrEmpty(tHex))
                    plan.TitleInkHex = tHex;

                string aHex = SanitizeOptionHex(GetString(obj, "accent_hex"));
                if (!string.IsNullOrEmpty(aHex))
                    plan.ExtractedAccentHex = aHex;

                string summary = GetString(obj, "summary").Trim();
                if (!string.IsNullOrEmpty(summary))
                    plan.Summary = "AI 视觉分析：" + summary;

                plan.UsedAiVisionAnalysis = true;
                return true;
            }
            return false;
        }

        private static bool MentionsCertificationInPrompt(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                return false;
            string low = prompt.ToLowerInvariant();
            return low.Contains("ce") || low.Contains("fcc") || low.Contains("3c")
                || low.Contains("ccc") || low.Contains("rohs") || low.Contains("认证")
                || low.Contains("无需图标") || low.Contains("不要图标");
        }

        private static List<string> BuildSuggestedPromptsForIndustry(IndustryDnaProfile profile, string categoryKey)
        {
            List<string> results = new List<string>();
            if (profile != null && profile.SuggestedPrompts != null)
            {
                for (int i = 0; i < profile.SuggestedPrompts.Length && results.Count < 3; i++)
                {
                    string item = (profile.SuggestedPrompts[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(item) && !results.Contains(item))
                        results.Add(item);
                }
            }
            if (results.Count < 3)
            {
                List<string> fallback = BuildSuggestedPromptsForCategory(categoryKey);
                for (int i = 0; i < fallback.Count && results.Count < 3; i++)
                {
                    string item = (fallback[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(item) && !results.Contains(item))
                        results.Add(item);
                }
            }
            return results;
        }

        private static List<string> BuildSuggestedPromptsForCategory(string categoryKey)
        {
            string k = (categoryKey ?? "").Trim().ToLowerInvariant();
            if (k == "mouse" || k == "keyboard")
            {
                return new List<string>
                {
                    "哑光深黑碳纤质感电竞外设包装，正面居中锐利产品主图配克制青色光环，极简粗体型号与侧面性能标贴，背面双栏参数表与合规认证栏",
                    "白灰极简工业风外设包装，大面积留白配合微点阵网格与 01/02/03 编号参数导引，一抹高饱和橙色点缀",
                    "复古机能撞色潮流包装，暖米白纸基配深炭黑与电光蓝几何色块，干净现代印刷排版"
                };
            }
            if (k == "beauty" || k == "food")
            {
                return new List<string>
                {
                    "新中式轻奢节庆母子礼盒，米白宣纸特种纸 #F5EFE3 主底，居中 52% 靛蓝 #1B2A41 圆月远山主视觉配香槟金 #C9A227 双细线与回纹角标，6 只独立子盒按 01–06 月相递进统一排印",
                    "高端轻奢杂志香氛礼盒（Aesop / 观夏风），温润砂岩棉白特种纸配居中极细双线海报标贴、植物拱门线稿与宽字距双语编目排版",
                    "无印良品风环保原浆牛皮纸包装，单色深炭大豆油墨克制工程网格排版，配工坊朱红印章与醒目 FSC 可回收标志"
                };
            }
            return new List<string>
            {
                "Apple 极简科技白消费电子包装，大面积纯净留白，正面居中高精度产品主图配柔和投影，左下克制无衬线品名，背面工整参数表与合规认证栏",
                "深石墨哑光轻奢数码礼盒，香槟金极细几何线框与微凸烫金标识，高级克制的杂志级留白版面",
                "现代高辨识零售货架包装，浅灰白底搭配清爽科技蓝斜切几何色带与模块化核心卖点胶囊，信息层级一目了然"
            };
        }

        private static string FormatCertificationPromptTerms(IList<string> certIds)
        {
            List<string> labels = new List<string>();
            for (int i = 0; i < certIds.Count; i++)
            {
                string id = PackagingBrief.NormalizeSingleCertificationId(certIds[i]);
                if (string.IsNullOrEmpty(id)) continue;
                switch (id)
                {
                    case "ce": labels.Add("CE (EU Conformity)"); break;
                    case "fcc": labels.Add("FCC"); break;
                    case "rohs": labels.Add("RoHS"); break;
                    case "ccc": labels.Add("CCC (3C China Compulsory Certification)"); break;
                    case "ukca": labels.Add("UKCA"); break;
                    case "weee": labels.Add("WEEE (crossed-out wheeled bin)"); break;
                    case "bluetooth": labels.Add("Bluetooth symbol"); break;
                    case "usbc": labels.Add("USB-C"); break;
                    case "hires": labels.Add("Hi-Res Audio"); break;
                    case "recycle": labels.Add("Recyclable Mobius loop"); break;
                    case "keep_dry": labels.Add("ISO Keep Dry umbrella"); break;
                    case "fragile": labels.Add("ISO Fragile glass"); break;
                    case "this_side_up": labels.Add("ISO This Side Up arrows"); break;
                    case "pse": labels.Add("PSE (Japan)"); break;
                    case "kc": labels.Add("KC (Korea)"); break;
                    case "fsc": labels.Add("FSC Eco Paper"); break;
                    default: labels.Add(id.ToUpperInvariant()); break;
                }
            }
            return string.Join(", ", labels.ToArray());
        }

        public async Task<ModelListResult> FetchModelsAsync(
            PackagingApiConfigStore config,
            SettingsStore hostSettings,
            CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            ModelListResult res = new ModelListResult();

            if (config == null)
            {
                res.Message = "API 配置为空。";
                return res;
            }

            string rawUrl = (config.BaseUrl ?? "").Trim();
            if (string.IsNullOrEmpty(rawUrl))
            {
                res.Message = "请先填写 API Base URL 后再拉取模型列表。";
                return res;
            }

            string keySource;
            string apiKey = config.ResolveEffectiveApiKey(hostSettings, out keySource);
            if (string.IsNullOrEmpty(apiKey))
            {
                res.Message = "请先前往「设置 → AI → 图像引擎」配置 API 密钥（或勾选复用主 AI 密钥）后再拉取模型列表。";
                return res;
            }
            if (!ValidateApiKeyChars(apiKey))
            {
                res.Message = "API 密钥包含空格、换行或非法字符，请重新粘贴。";
                return res;
            }

            string baseUrl = NormalizeBaseUrl(rawUrl, config.Protocol);

            int fetchTimeoutSec = Math.Max(3, Math.Min(config.TimeoutSeconds > 0 ? config.TimeoutSeconds : 30, 30));
            try
            {
                using (CancellationTokenSource timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(fetchTimeoutSec)))
                using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token))
                using (HttpClient client = CreateHttpClient(fetchTimeoutSec + 3))
                using (CancellationTokenRegistration cancelReg = linkedCts.Token.Register(delegate
                {
                    try { client.CancelPendingRequests(); } catch { }
                }))
                {
                    CancellationToken effCt = linkedCts.Token;
                    string endpoint;
                    if (config.Protocol == ImageApiProtocol.GeminiNative)
                        endpoint = BuildGeminiModelsListUrl(baseUrl);
                    else if (config.Protocol == ImageApiProtocol.DashScopeWanx)
                        endpoint = BuildDashScopeTestUrl(baseUrl);
                    else
                        endpoint = baseUrl + "/models";

                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, endpoint))
                    {
                        if (config.Protocol == ImageApiProtocol.GeminiNative)
                            req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                        else
                            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

                        using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, effCt).ConfigureAwait(false))
                        {
                            string body = await ReadBodySafeAsync(resp, effCt).ConfigureAwait(false);
                            res.HttpStatusCode = (int)resp.StatusCode;
                            res.ElapsedMs = sw.ElapsedMilliseconds;

                            if (!resp.IsSuccessStatusCode)
                            {
                                res.Success = false;
                                res.Message = FormatFriendlyHttpError("拉取模型列表", resp.StatusCode, body, apiKey);
                                if (config.Protocol == ImageApiProtocol.GeminiNative
                                    && LooksLikeOpenAiRelayUnderGemini(rawUrl, apiKey, resp.StatusCode))
                                {
                                    res.Message += " 提示：该地址与 sk- 密钥看起来是 OpenAI 兼容中转站，请在「设置 → AI → 图像引擎」将协议切为「OpenAI 兼容 / 中转站自动」。";
                                }
                                return res;
                            }

                            List<string> allModels = ParseModelIdsFromJson(body);
                            List<string> imageModels = new List<string>();
                            List<string> otherModels = new List<string>();

                            for (int i = 0; i < allModels.Count; i++)
                            {
                                string m = allModels[i];
                                if (IsLikelyImageModel(m))
                                    imageModels.Add(m);
                                else
                                    otherModels.Add(m);
                            }

                            imageModels.Sort(StringComparer.OrdinalIgnoreCase);
                            otherModels.Sort(StringComparer.OrdinalIgnoreCase);

                            res.ImageModels = imageModels;
                            res.Models = new List<string>(imageModels.Count + otherModels.Count);
                            res.Models.AddRange(imageModels);
                            res.Models.AddRange(otherModels);

                            res.Success = true;
                            if (res.Models.Count == 0)
                            {
                                res.Message = "接口连接正常，但返回模型列表为空，仍可手动输入自定义模型名称。";
                            }
                            else if (res.ImageModels.Count > 0)
                            {
                                res.Message = "已拉取 " + res.Models.Count + " 个模型（识别到 " + res.ImageModels.Count + " 个生图模型，已置顶展示，耗时 " + res.ElapsedMs + " ms）";
                            }
                            else
                            {
                                res.Message = "已拉取 " + res.Models.Count + " 个模型（耗时 " + res.ElapsedMs + " ms，可直接点选或手动输入自定义生图模型）";
                            }
                            return res;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.Message = ct.IsCancellationRequested ? "已取消拉取模型列表。" : "拉取模型列表超时，请检查中转站网络连通性。";
                return res;
            }
            catch (Exception ex)
            {
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.Message = "拉取模型失败：" + RedactSecrets(FlattenExceptionMessage(ex), apiKey);
                return res;
            }
        }

        private static List<string> ParseModelIdsFromJson(string json)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrWhiteSpace(json))
                return list;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(json);
                if (root == null)
                    return list;

                // OpenAI / Relay standard: { data: [ { id: "..." } ] }
                ArrayList dataArr = GetArray(root, "data");
                if (dataArr != null)
                {
                    for (int i = 0; i < dataArr.Count; i++)
                    {
                        Dictionary<string, object> item = dataArr[i] as Dictionary<string, object>;
                        if (item != null)
                        {
                            string id = GetString(item, "id");
                            if (string.IsNullOrWhiteSpace(id))
                                id = GetString(item, "name");
                            id = StripModelsPrefix(id);
                            if (!string.IsNullOrEmpty(id) && seen.Add(id))
                                list.Add(id);
                        }
                        else if (dataArr[i] is string)
                        {
                            string id = StripModelsPrefix((string)dataArr[i]);
                            if (!string.IsNullOrEmpty(id) && seen.Add(id))
                                list.Add(id);
                        }
                    }
                }

                // Gemini / Custom relay format: { models: [ { name: "models/..." } ] }
                ArrayList modelsArr = GetArray(root, "models");
                if (modelsArr != null)
                {
                    for (int i = 0; i < modelsArr.Count; i++)
                    {
                        Dictionary<string, object> item = modelsArr[i] as Dictionary<string, object>;
                        if (item != null)
                        {
                            string id = GetString(item, "id");
                            if (string.IsNullOrWhiteSpace(id))
                                id = GetString(item, "name");
                            id = StripModelsPrefix(id);
                            if (!string.IsNullOrEmpty(id) && seen.Add(id))
                                list.Add(id);
                        }
                        else if (modelsArr[i] is string)
                        {
                            string id = StripModelsPrefix((string)modelsArr[i]);
                            if (!string.IsNullOrEmpty(id) && seen.Add(id))
                                list.Add(id);
                        }
                    }
                }
            }
            catch
            {
            }

            return list;
        }

        private static string StripModelsPrefix(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                s = s.Substring("models/".Length).Trim();
            return s;
        }

        private static bool LooksLikeOpenAiRelayUnderGemini(string rawUrl, string apiKey, HttpStatusCode statusCode)
        {
            if (statusCode != HttpStatusCode.NotFound
                && statusCode != HttpStatusCode.Unauthorized
                && statusCode != HttpStatusCode.BadRequest)
            {
                return false;
            }
            string u = (rawUrl ?? "").Trim();
            if (u.IndexOf("googleapis.com", StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            string cleanUrl = u.TrimEnd('/');
            bool endsWithV1 = cleanUrl.EndsWith("/v1", StringComparison.OrdinalIgnoreCase);
            bool skKey = !string.IsNullOrEmpty(apiKey) && apiKey.StartsWith("sk-", StringComparison.OrdinalIgnoreCase);
            return endsWithV1 || skKey;
        }

        private static bool IsLikelyImageModel(string modelId)
        {
            if (string.IsNullOrWhiteSpace(modelId))
                return false;
            string low = modelId.ToLowerInvariant();
            for (int i = 0; i < ImageModelKeywords.Length; i++)
            {
                if (low.Contains(ImageModelKeywords[i]))
                    return true;
            }
            return false;
        }

        public async Task<ConnectionTestResult> TestConnectionAsync(
            PackagingApiConfigStore config,
            SettingsStore hostSettings,
            CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            ConnectionTestResult res = new ConnectionTestResult();

            if (config == null)
            {
                res.Message = "API 配置为空。";
                return res;
            }

            SettingsValidationResult validation = config.Validate(hostSettings, true);
            if (!validation.IsValid)
            {
                res.Message = validation.FirstError;
                res.ElapsedMs = sw.ElapsedMilliseconds;
                return res;
            }

            string keySource;
            string apiKey = config.ResolveEffectiveApiKey(hostSettings, out keySource);
            if (!ValidateApiKeyChars(apiKey))
            {
                res.Message = "API 密钥包含空格、换行或非法字符，请重新粘贴。";
                res.ElapsedMs = sw.ElapsedMilliseconds;
                return res;
            }

            string baseUrl = NormalizeBaseUrl(config.BaseUrl, config.Protocol);
            string model = (config.Model ?? "").Trim();

            int testTimeoutSec = Math.Max(3, Math.Min(config.TimeoutSeconds > 0 ? config.TimeoutSeconds : 30, 30));
            try
            {
                using (CancellationTokenSource timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(testTimeoutSec)))
                using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token))
                using (HttpClient client = CreateHttpClient(testTimeoutSec + 3))
                using (CancellationTokenRegistration cancelReg = linkedCts.Token.Register(delegate
                {
                    try { client.CancelPendingRequests(); } catch { }
                }))
                {
                    CancellationToken effCt = linkedCts.Token;
                    if (config.Protocol == ImageApiProtocol.GeminiNative)
                    {
                        string modelUrl = BuildGeminiModelInfoUrl(baseUrl, model);
                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, modelUrl))
                        {
                            req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                            using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, effCt).ConfigureAwait(false))
                            {
                                string body = await ReadBodySafeAsync(resp, effCt).ConfigureAwait(false);
                                res.HttpStatusCode = (int)resp.StatusCode;
                                res.ElapsedMs = sw.ElapsedMilliseconds;

                                if (resp.IsSuccessStatusCode)
                                {
                                    res.Success = true;
                                    res.Message = "连接成功 · Gemini 模型 " + model + " 可用（" + keySource + "，耗时 " + res.ElapsedMs + " ms）";
                                    res.Detail = ExtractConciseDetail(body, apiKey);
                                    return res;
                                }

                                if (resp.StatusCode == HttpStatusCode.NotFound)
                                {
                                    string listUrl = BuildGeminiModelsListUrl(baseUrl);
                                    using (HttpRequestMessage listReq = new HttpRequestMessage(HttpMethod.Get, listUrl))
                                    {
                                        listReq.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                                        using (HttpResponseMessage listResp = await client.SendAsync(listReq, HttpCompletionOption.ResponseHeadersRead, effCt).ConfigureAwait(false))
                                        {
                                            res.ElapsedMs = sw.ElapsedMilliseconds;
                                            if (listResp.IsSuccessStatusCode)
                                            {
                                                res.Success = false;
                                                res.HttpStatusCode = 404;
                                                res.Message = "密钥认证通过，但未找到模型 \"" + model + "\"，请检查模型名称拼写。";
                                                return res;
                                            }
                                        }
                                    }
                                }

                                res.Success = false;
                                res.Message = FormatFriendlyHttpError("Gemini", resp.StatusCode, body, apiKey);
                                if (LooksLikeOpenAiRelayUnderGemini(config.BaseUrl, apiKey, resp.StatusCode))
                                {
                                    res.Message += " 提示：该地址与 sk- 密钥看起来是 OpenAI 兼容中转站，请在「设置 → AI → 图像引擎」将协议切为「OpenAI 兼容 / 中转站自动」。";
                                }
                                res.Detail = ExtractConciseDetail(body, apiKey);
                                return res;
                            }
                        }
                    }

                    if (config.Protocol == ImageApiProtocol.DashScopeWanx)
                    {
                        string modelsUrl = BuildDashScopeTestUrl(baseUrl);
                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, modelsUrl))
                        {
                            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                            using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, effCt).ConfigureAwait(false))
                            {
                                string body = await ReadBodySafeAsync(resp, effCt).ConfigureAwait(false);
                                res.HttpStatusCode = (int)resp.StatusCode;
                                res.ElapsedMs = sw.ElapsedMilliseconds;

                                if (resp.IsSuccessStatusCode)
                                {
                                    res.Success = true;
                                    res.Message = "连接成功 · 通义万相服务认证通过（" + keySource + "，耗时 " + res.ElapsedMs + " ms）";
                                    res.Detail = ExtractConciseDetail(body, apiKey);
                                    return res;
                                }
                                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                                {
                                    res.Success = false;
                                    res.Message = FormatFriendlyHttpError("阿里百炼 / 通义万相", resp.StatusCode, body, apiKey);
                                    res.Detail = ExtractConciseDetail(body, apiKey);
                                    return res;
                                }

                                string pingUrl = BuildDashScopeBaseRoot(baseUrl) + "/api/v1/tasks/connectivity-check";
                                using (HttpRequestMessage pingReq = new HttpRequestMessage(HttpMethod.Get, pingUrl))
                                {
                                    pingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                                    using (HttpResponseMessage pingResp = await client.SendAsync(pingReq, HttpCompletionOption.ResponseHeadersRead, effCt).ConfigureAwait(false))
                                    {
                                        string pingBody = await ReadBodySafeAsync(pingResp, effCt).ConfigureAwait(false);
                                        res.HttpStatusCode = (int)pingResp.StatusCode;
                                        res.ElapsedMs = sw.ElapsedMilliseconds;
                                        if (pingResp.StatusCode == HttpStatusCode.Unauthorized || pingResp.StatusCode == HttpStatusCode.Forbidden)
                                        {
                                            res.Success = false;
                                            res.Message = FormatFriendlyHttpError("阿里百炼 / 通义万相", pingResp.StatusCode, pingBody, apiKey);
                                            res.Detail = ExtractConciseDetail(pingBody, apiKey);
                                            return res;
                                        }
                                        if (pingResp.IsSuccessStatusCode || pingResp.StatusCode == HttpStatusCode.BadRequest || pingResp.StatusCode == HttpStatusCode.NotFound)
                                        {
                                            res.Success = true;
                                            res.Message = "连接成功 · 通义万相接口可达且鉴权已通过（" + keySource + "，耗时 " + res.ElapsedMs + " ms）";
                                            res.Detail = ExtractConciseDetail(pingBody, apiKey);
                                            return res;
                                        }
                                        res.Success = false;
                                        res.Message = FormatFriendlyHttpError("阿里百炼 / 通义万相", pingResp.StatusCode, pingBody, apiKey);
                                        return res;
                                    }
                                }
                            }
                        }
                    }

                    // OpenAiCompat, OpenAiChatImage, DoubaoSeedream -> GET {v1}/models
                    string listModelsUrl = baseUrl + "/models";
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, listModelsUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, effCt).ConfigureAwait(false))
                        {
                            string body = await ReadBodySafeAsync(resp, effCt).ConfigureAwait(false);
                            res.HttpStatusCode = (int)resp.StatusCode;
                            res.ElapsedMs = sw.ElapsedMilliseconds;

                            if (resp.IsSuccessStatusCode)
                            {
                                bool modelMatched = ContainsModelId(body, model);
                                res.Success = true;
                                res.Message = modelMatched
                                    ? ("连接成功 · 已确认模型 " + model + " 可用（" + keySource + "，耗时 " + res.ElapsedMs + " ms）")
                                    : ("连接成功 · 中转站鉴权通过（" + keySource + "，列表未显式包含 " + model + "，仍可直接测试生图，耗时 " + res.ElapsedMs + " ms）");
                                res.Detail = ExtractConciseDetail(body, apiKey);
                                return res;
                            }

                            string providerLabel = config.Protocol == ImageApiProtocol.DoubaoSeedream ? "火山方舟 · 豆包" : "OpenAI 兼容 / 中转站";
                            if (resp.StatusCode == HttpStatusCode.NotFound || resp.StatusCode == HttpStatusCode.MethodNotAllowed)
                            {
                                res.Success = false;
                                res.Message = providerLabel + " 服务可达，但未开放 /models 查询端点（HTTP " + (int)resp.StatusCode + "）。请确认 Base URL 正确（已自动规范为 " + baseUrl + "）。";
                                res.Detail = ExtractConciseDetail(body, apiKey);
                                return res;
                            }

                            res.Success = false;
                            res.Message = FormatFriendlyHttpError(providerLabel, resp.StatusCode, body, apiKey);
                            res.Detail = ExtractConciseDetail(body, apiKey);
                            return res;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.Message = ct.IsCancellationRequested ? "已取消连接测试。" : "连接超时，请检查网络、代理或 Base URL。";
                return res;
            }
            catch (Exception ex)
            {
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.Message = "连接失败：" + RedactSecrets(FlattenExceptionMessage(ex), apiKey);
                return res;
            }
        }

        public async Task<ImageGenerationResponse> GenerateAsync(
            PackagingApiConfigStore config,
            SettingsStore hostSettings,
            ImageGenerationRequest request,
            Action<string> progress,
            CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            if (config == null)
                return ImageGenerationResponse.Fail("缺少图像引擎配置。", "", "", "", 0);
            if (request == null)
                return ImageGenerationResponse.Fail("生图请求参数不能为空。", "", config.ProviderPreset, config.Model, 0);

            // Honor exact fast-test timeout (<15s) when >= 1s; otherwise clamp to hard [15s, 180s] overall deadline!
            bool isFastTestBudget = config.TimeoutSeconds >= 1 && config.TimeoutSeconds < PackagingApiConfigStore.MinTimeoutSeconds;
            PackagingApiConfigStore validationTarget = config;
            if (isFastTestBudget)
            {
                validationTarget = config.Clone();
                validationTarget.TimeoutSeconds = PackagingApiConfigStore.DefaultTimeoutSeconds;
            }

            SettingsValidationResult validation = validationTarget.Validate(hostSettings, true);
            if (!validation.IsValid)
                return ImageGenerationResponse.Fail(validation.FirstError, "", config.ProviderPreset, config.Model, sw.ElapsedMilliseconds);

            string keySource;
            string apiKey = config.ResolveEffectiveApiKey(hostSettings, out keySource);
            if (!ValidateApiKeyChars(apiKey))
                return ImageGenerationResponse.Fail("API 密钥包含空格、换行或非法字符，请重新检查。", "", config.ProviderPreset, config.Model, sw.ElapsedMilliseconds);

            PackagingBrief brief = request.Brief ?? new PackagingBrief();
            string providerDisplay = PackagingApiConfigStore.GetPreset(config.ProviderPreset).DisplayName;
            string model = (config.Model ?? "").Trim();
            string baseUrl = NormalizeBaseUrl(config.BaseUrl, config.Protocol);

            List<ReferenceImageItem> effectiveRefItems = CollectEffectiveRefItems(request);
            List<LoadedRefImage> loadedRefs = LoadRefImagesForTransport(effectiveRefItems, 1536);

            string promptUsed = !string.IsNullOrWhiteSpace(request.PromptOverride)
                ? request.PromptOverride.Trim()
                : BuildPackagingPrompt(brief, request.Dieline, request.Mode, effectiveRefItems);

            // For 2D FlatDielineArtwork, match aspect ratio to the PRIMARY DISPLAY PANEL (heroW x heroH mm),
            // NEVER the ultra-wide unfolded multi-part sheet (e.g. 831.6x431 mm)!
            double targetW = 0.0;
            double targetH = 0.0;
            if (request.Mode == PackagingGenerationMode.FlatDielineArtwork)
            {
                string ignoredFaceLabel;
                ResolvePrimaryFaceDimensionsMm(request.Dieline, out targetW, out targetH, out ignoredFaceLabel);
            }
            else if (request.Dieline != null && request.Dieline.HasDieline)
            {
                targetW = request.Dieline.FlatWidthMm;
                targetH = request.Dieline.FlatHeightMm;
            }

            string size = PackagingPresets.ResolveSizeForAspectRatio(
                !string.IsNullOrWhiteSpace(request.AspectRatio) ? request.AspectRatio : brief.AspectRatio,
                !string.IsNullOrWhiteSpace(request.OutputSize) ? request.OutputSize : brief.OutputSize,
                targetW,
                targetH);

            int variantCount = request.VariantCount > 0 ? request.VariantCount : brief.GetClampedVariantCount();
            if (variantCount < 1) variantCount = 1;
            if (variantCount > 4) variantCount = 4;

            int overallBudgetSec = isFastTestBudget
                ? config.TimeoutSeconds
                : Math.Max(15, Math.Min(config.TimeoutSeconds, 180));
            TimeSpan overallBudget = TimeSpan.FromSeconds(overallBudgetSec);
            Stopwatch budgetSw = Stopwatch.StartNew();

            ReportProgress(progress, "正在连接 " + providerDisplay + "（" + model + "）…");

            using (CancellationTokenSource budgetCts = new CancellationTokenSource(overallBudget))
            using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, budgetCts.Token))
            {
                CancellationToken effectiveCt = linkedCts.Token;
                Func<TimeSpan> getRemainingBudget = delegate
                {
                    TimeSpan rem = overallBudget - budgetSw.Elapsed;
                    return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
                };

                try
                {
                    using (HttpClient client = CreateHttpClient(Math.Min(PackagingApiConfigStore.MaxTimeoutSeconds, overallBudgetSec + 5)))
                    using (CancellationTokenRegistration cancelPendingReg = effectiveCt.Register(delegate
                    {
                        try { client.CancelPendingRequests(); } catch { }
                    }))
                    {
                        ImageGenerationResponse response;
                        switch (config.Protocol)
                        {
                            case ImageApiProtocol.GeminiNative:
                                response = await ExecuteGeminiNativeAsync(client, baseUrl, model, apiKey, promptUsed, loadedRefs, variantCount, progress, effectiveCt).ConfigureAwait(false);
                                break;
                            case ImageApiProtocol.DoubaoSeedream:
                                response = await ExecuteDoubaoSeedreamAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, effectiveCt).ConfigureAwait(false);
                                break;
                            case ImageApiProtocol.DashScopeWanx:
                                response = await ExecuteDashScopeWanxAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, getRemainingBudget, effectiveCt).ConfigureAwait(false);
                                break;
                            case ImageApiProtocol.OpenAiChatImage:
                                response = await ExecuteOpenAiChatImageAsync(client, baseUrl, model, apiKey, promptUsed, loadedRefs, variantCount, progress, effectiveCt).ConfigureAwait(false);
                                break;
                            default:
                                response = await ExecuteOpenAiCompatAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, getRemainingBudget, overallBudgetSec, effectiveCt).ConfigureAwait(false);
                                break;
                        }

                        response.PromptUsed = promptUsed;
                        response.ProviderName = providerDisplay;
                        response.ModelName = model;
                        response.ElapsedMs = sw.ElapsedMilliseconds;
                        if (response.Images != null)
                        {
                            for (int i = 0; i < response.Images.Count; i++)
                                PopulateImageDimensions(response.Images[i]);
                        }
                        return response;
                    }
                }
                catch (OperationCanceledException)
                {
                    string msg = ct.IsCancellationRequested
                        ? "已取消本次包装效果图生成。"
                        : ("图像引擎请求超时（已达 " + overallBudgetSec + "s 总体上限并安全中止），请检查网络、中转站状态或切换模型后重试。");
                    return ImageGenerationResponse.Fail(msg, promptUsed, providerDisplay, model, sw.ElapsedMilliseconds);
                }
                catch (Exception ex)
                {
                    if (budgetCts.IsCancellationRequested && !ct.IsCancellationRequested)
                    {
                        return ImageGenerationResponse.Fail(
                            "图像引擎请求超时（已达 " + overallBudgetSec + "s 总体上限并安全中止），请检查网络、中转站状态或切换模型后重试。",
                            promptUsed, providerDisplay, model, sw.ElapsedMilliseconds);
                    }
                    string msg = "生图请求失败：" + RedactSecrets(FlattenExceptionMessage(ex), apiKey);
                    return ImageGenerationResponse.Fail(msg, promptUsed, providerDisplay, model, sw.ElapsedMilliseconds);
                }
            }
        }

        // ==================== Protocol 1: GeminiNative ====================

        private async Task<ImageGenerationResponse> ExecuteGeminiNativeAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            string endpoint = BuildGeminiGenerateUrl(baseUrl, model);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            List<string> notes = new List<string>();

            for (int v = 0; v < variantCount; v++)
            {
                ct.ThrowIfCancellationRequested();
                ReportProgress(progress, variantCount > 1
                    ? ("Gemini 正在生成第 " + (v + 1) + "/" + variantCount + " 张包装图…")
                    : "Gemini 正在结合参考图生成包装效果图…");

                List<object> parts = new List<object>();
                parts.Add(new Dictionary<string, object> { { "text", prompt } });
                for (int i = 0; i < refs.Count; i++)
                {
                    LoadedRefImage rf = refs[i];
                    Dictionary<string, object> inlineData = new Dictionary<string, object>();
                    inlineData["mimeType"] = rf.MimeType;
                    inlineData["data"] = Convert.ToBase64String(rf.Bytes);
                    parts.Add(new Dictionary<string, object> { { "inlineData", inlineData } });
                }

                Dictionary<string, object> contentObj = new Dictionary<string, object>();
                contentObj["role"] = "user";
                contentObj["parts"] = parts;

                Dictionary<string, object> genCfg = new Dictionary<string, object>();
                genCfg["responseModalities"] = new string[] { "TEXT", "IMAGE" };

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["contents"] = new object[] { contentObj };
                payload["generationConfig"] = genCfg;

                string jsonBody = serializer.Serialize(payload);

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                    using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp, ct).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("Gemini", resp.StatusCode, respBody, apiKey);
                            return result;
                        }

                        int beforeCount = result.Images.Count;
                        ParseGeminiResponse(serializer, respBody, result.Images, notes);
                        if (result.Images.Count == beforeCount)
                        {
                            string blockReason = ExtractGeminiBlockReason(serializer, respBody);
                            string noteText = notes.Count > 0 ? ("（模型回复：" + Truncate(notes[notes.Count - 1], 180) + "）") : "";
                            result.Success = false;
                            result.ErrorMessage = string.IsNullOrEmpty(blockReason)
                                ? ("Gemini 返回成功但未包含图片数据，请确认当前模型支持生图（如 gemini-2.5-flash-image）" + noteText)
                                : ("Gemini 未返回图片（拦截原因：" + blockReason + "）");
                            return result;
                        }
                    }
                }
            }

            result.Success = result.Images.Count > 0;
            result.AssistantNote = string.Join("\n", notes.ToArray());
            return result;
        }

        private static void ParseGeminiResponse(
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            List<string> outNotes)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null)
                return;

            ArrayList candidates = GetArray(root, "candidates");
            if (candidates == null)
                return;

            for (int c = 0; c < candidates.Count; c++)
            {
                Dictionary<string, object> cand = candidates[c] as Dictionary<string, object>;
                if (cand == null) continue;
                Dictionary<string, object> content = GetDict(cand, "content");
                if (content == null) continue;
                ArrayList parts = GetArray(content, "parts");
                if (parts == null) continue;

                for (int p = 0; p < parts.Count; p++)
                {
                    Dictionary<string, object> part = parts[p] as Dictionary<string, object>;
                    if (part == null) continue;

                    string text = GetString(part, "text");
                    if (!string.IsNullOrWhiteSpace(text))
                        outNotes.Add(text.Trim());

                    Dictionary<string, object> inline = GetDict(part, "inlineData") ?? GetDict(part, "inline_data");
                    if (inline != null)
                    {
                        string dataB64 = GetString(inline, "data");
                        string mime = GetString(inline, "mimeType");
                        if (string.IsNullOrWhiteSpace(mime))
                            mime = GetString(inline, "mime_type");
                        byte[] imgBytes = TryDecodeBase64(dataB64);
                        if (imgBytes != null && imgBytes.Length > 0)
                        {
                            AddUniqueImage(outImages, new GeneratedImagePayload
                            {
                                Bytes = imgBytes,
                                MimeType = string.IsNullOrWhiteSpace(mime) ? "image/png" : mime.Trim()
                            });
                        }
                    }
                }
            }
        }

        private static string ExtractGeminiBlockReason(JavaScriptSerializer serializer, string respBody)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null) return "";
            Dictionary<string, object> pf = GetDict(root, "promptFeedback");
            if (pf != null)
            {
                string r = GetString(pf, "blockReason");
                if (!string.IsNullOrWhiteSpace(r))
                    return r;
            }
            ArrayList candidates = GetArray(root, "candidates");
            if (candidates != null && candidates.Count > 0)
            {
                Dictionary<string, object> c0 = candidates[0] as Dictionary<string, object>;
                if (c0 != null)
                {
                    string fr = GetString(c0, "finishReason");
                    if (!string.IsNullOrWhiteSpace(fr) && !string.Equals(fr, "STOP", StringComparison.OrdinalIgnoreCase))
                        return fr;
                }
            }
            return "";
        }

        // ==================== Protocol 2: OpenAiCompat & OpenAiChatImage (Relay-Hardened) ====================

        private static bool HasSufficientFallbackBudget(TimeSpan remaining, int overallBudgetSec)
        {
            if (overallBudgetSec < PackagingApiConfigStore.MinTimeoutSeconds)
                return remaining.TotalSeconds >= Math.Min(1.0, overallBudgetSec * 0.4);
            return remaining.TotalSeconds >= 10.0;
        }

        private async Task<ImageGenerationResponse> ExecuteOpenAiCompatAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            string size,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            Func<TimeSpan> getRemainingBudget,
            int overallBudgetSec,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            if (refs != null && refs.Count > 0)
            {
                string editUrl = baseUrl + "/images/edits";
                ReportProgress(progress, "正在上传 " + refs.Count + " 张参考图至 /images/edits 生成包装图…");

                HttpStatusCode lastStatus = HttpStatusCode.OK;
                string lastBody = "";
                bool includeResponseFormat = true;
                string effectiveSize = (size ?? "").Trim();
                bool retriedSquareSize = false;
                bool retriedOmitSize = false;

                for (int attempt = 0; attempt < 4; attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    using (MultipartFormDataContent form = BuildOpenAiEditForm(model, prompt, effectiveSize, variantCount, refs, includeResponseFormat))
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, editUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        req.Content = form;

                        using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            lastStatus = resp.StatusCode;
                            lastBody = await ReadBodySafeAsync(resp, ct).ConfigureAwait(false);
                            if (resp.IsSuccessStatusCode)
                            {
                                await ParseOpenAiImageDataArrayAsync(client, serializer, lastBody, result.Images, ct).ConfigureAwait(false);
                                if (result.Images.Count > 0)
                                {
                                    result.Success = true;
                                    return result;
                                }
                                break;
                            }

                            if (!ct.IsCancellationRequested && HasSufficientFallbackBudget(getRemainingBudget(), overallBudgetSec))
                            {
                                if (includeResponseFormat && IsResponseFormatRejection(resp.StatusCode, lastBody))
                                {
                                    includeResponseFormat = false;
                                    ReportProgress(progress, "中转站模型不接受 response_format 参数，自动兼容重试 /images/edits…");
                                    continue;
                                }
                                if (IsUnsupportedSizeRejection(resp.StatusCode, lastBody))
                                {
                                    if (!retriedSquareSize && !string.IsNullOrWhiteSpace(effectiveSize)
                                        && !string.Equals(effectiveSize, "1024x1024", StringComparison.OrdinalIgnoreCase))
                                    {
                                        retriedSquareSize = true;
                                        string rejectedSz = effectiveSize;
                                        effectiveSize = "1024x1024";
                                        ReportProgress(progress, "上游不支持尺寸 " + rejectedSz + "，自动降级为 1024x1024 重试 /images/edits…");
                                        continue;
                                    }
                                    if (!retriedOmitSize && !string.IsNullOrWhiteSpace(effectiveSize))
                                    {
                                        retriedOmitSize = true;
                                        effectiveSize = "";
                                        ReportProgress(progress, "上游拒绝显式 size 参数，自动移除尺寸字段重试 /images/edits…");
                                        continue;
                                    }
                                }
                            }
                            break;
                        }
                    }
                }

                // NEVER fall back on timeout/cancel; ONLY on explicit fast HTTP protocol error with sufficient remaining budget!
                if (!ct.IsCancellationRequested
                    && ShouldFallbackToChatImage(lastStatus, lastBody, true)
                    && HasSufficientFallbackBudget(getRemainingBudget(), overallBudgetSec))
                {
                    ReportProgress(progress, "当前中转端点不支持 /images/edits，自动切换 /chat/completions 生图通道…");
                    return await ExecuteOpenAiChatImageAsync(client, baseUrl, model, apiKey, prompt, refs, variantCount, progress, ct).ConfigureAwait(false);
                }

                result.Success = false;
                result.ErrorMessage = FormatFriendlyHttpError("OpenAI 兼容 / 中转站 (/images/edits)", lastStatus, lastBody, apiKey);
                return result;
            }
            else
            {
                string genUrl = baseUrl + "/images/generations";
                ReportProgress(progress, "正在调用 /images/generations（" + model + "）生成包装图…");

                HttpStatusCode lastStatus = HttpStatusCode.OK;
                string lastBody = "";
                bool includeResponseFormat = true;
                string effectiveSize = (size ?? "").Trim();
                bool retriedSquareSize = false;
                bool retriedOmitSize = false;

                for (int attempt = 0; attempt < 4; attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["model"] = model;
                    payload["prompt"] = prompt;
                    if (!string.IsNullOrWhiteSpace(effectiveSize))
                        payload["size"] = effectiveSize;
                    payload["n"] = variantCount;
                    if (includeResponseFormat)
                        payload["response_format"] = "b64_json";

                    string jsonBody = serializer.Serialize(payload);
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, genUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                        using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            lastStatus = resp.StatusCode;
                            lastBody = await ReadBodySafeAsync(resp, ct).ConfigureAwait(false);
                            if (resp.IsSuccessStatusCode)
                            {
                                await ParseOpenAiImageDataArrayAsync(client, serializer, lastBody, result.Images, ct).ConfigureAwait(false);
                                if (result.Images.Count > 0)
                                {
                                    result.Success = true;
                                    return result;
                                }
                                result.Success = false;
                                result.ErrorMessage = "接口返回成功但未解析到图片（既无 b64_json 也无有效 url）。";
                                return result;
                            }

                            if (!ct.IsCancellationRequested && HasSufficientFallbackBudget(getRemainingBudget(), overallBudgetSec))
                            {
                                if (includeResponseFormat && IsResponseFormatRejection(resp.StatusCode, lastBody))
                                {
                                    includeResponseFormat = false;
                                    ReportProgress(progress, "模型 " + model + " 不支持 response_format，自动移除该参数重试…");
                                    continue;
                                }
                                if (IsUnsupportedSizeRejection(resp.StatusCode, lastBody))
                                {
                                    if (!retriedSquareSize && !string.IsNullOrWhiteSpace(effectiveSize)
                                        && !string.Equals(effectiveSize, "1024x1024", StringComparison.OrdinalIgnoreCase))
                                    {
                                        retriedSquareSize = true;
                                        string rejectedSz = effectiveSize;
                                        effectiveSize = "1024x1024";
                                        ReportProgress(progress, "上游不支持尺寸 " + rejectedSz + "，自动降级为 1024x1024 重试 /images/generations…");
                                        continue;
                                    }
                                    if (!retriedOmitSize && !string.IsNullOrWhiteSpace(effectiveSize))
                                    {
                                        retriedOmitSize = true;
                                        effectiveSize = "";
                                        ReportProgress(progress, "上游拒绝显式 size 参数，自动移除尺寸字段重试 /images/generations…");
                                        continue;
                                    }
                                }
                            }
                            break;
                        }
                    }
                }

                // NEVER fall back on timeout/cancel; ONLY on explicit fast HTTP protocol error with sufficient remaining budget!
                if (!ct.IsCancellationRequested
                    && ShouldFallbackToChatImage(lastStatus, lastBody, false)
                    && HasSufficientFallbackBudget(getRemainingBudget(), overallBudgetSec))
                {
                    ReportProgress(progress, "当前中转端点不支持 /images/generations，自动切换 /chat/completions 生图通道…");
                    return await ExecuteOpenAiChatImageAsync(client, baseUrl, model, apiKey, prompt, refs, variantCount, progress, ct).ConfigureAwait(false);
                }

                result.Success = false;
                result.ErrorMessage = FormatFriendlyHttpError("OpenAI 兼容 / 中转站 (/images/generations)", lastStatus, lastBody, apiKey);
                return result;
            }
        }

        private static MultipartFormDataContent BuildOpenAiEditForm(
            string model,
            string prompt,
            string size,
            int variantCount,
            List<LoadedRefImage> refs,
            bool includeResponseFormat)
        {
            MultipartFormDataContent form = new MultipartFormDataContent();
            form.Add(new StringContent(model, Encoding.UTF8), "model");
            form.Add(new StringContent(prompt, Encoding.UTF8), "prompt");
            if (!string.IsNullOrWhiteSpace(size))
                form.Add(new StringContent(size, Encoding.UTF8), "size");
            form.Add(new StringContent(variantCount.ToString(CultureInfo.InvariantCulture), Encoding.UTF8), "n");
            if (includeResponseFormat)
                form.Add(new StringContent("b64_json", Encoding.UTF8), "response_format");

            string fieldName = refs.Count > 1 ? "image[]" : "image";
            for (int i = 0; i < refs.Count; i++)
            {
                LoadedRefImage rf = refs[i];
                ByteArrayContent imgContent = new ByteArrayContent(rf.Bytes);
                imgContent.Headers.ContentType = new MediaTypeHeaderValue(rf.MimeType);
                form.Add(imgContent, fieldName, rf.FileName);
            }
            return form;
        }

        private async Task<ImageGenerationResponse> ExecuteOpenAiChatImageAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            string chatUrl = baseUrl + "/chat/completions";
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            List<string> notes = new List<string>();
            bool includeModalities = true;

            for (int v = 0; v < variantCount; v++)
            {
                ct.ThrowIfCancellationRequested();
                ReportProgress(progress, variantCount > 1
                    ? ("正在通过 Chat 生图通道生成第 " + (v + 1) + "/" + variantCount + " 张…")
                    : "正在通过 Chat 生图通道（" + model + "）生成包装效果图…");

                List<object> contentParts = new List<object>();
                contentParts.Add(new Dictionary<string, object>
                {
                    { "type", "text" },
                    { "text", prompt }
                });

                if (refs != null)
                {
                    for (int i = 0; i < refs.Count; i++)
                    {
                        LoadedRefImage rf = refs[i];
                        string dataUri = "data:" + rf.MimeType + ";base64," + Convert.ToBase64String(rf.Bytes);
                        contentParts.Add(new Dictionary<string, object>
                        {
                            { "type", "image_url" },
                            { "image_url", new Dictionary<string, object> { { "url", dataUri } } }
                        });
                    }
                }

                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["role"] = "user";
                msg["content"] = contentParts;

                HttpStatusCode lastStatus = HttpStatusCode.OK;
                string lastBody = "";
                bool callOk = false;

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["model"] = model;
                    payload["messages"] = new object[] { msg };
                    if (includeModalities)
                        payload["modalities"] = new string[] { "image", "text" };

                    string jsonBody = serializer.Serialize(payload);
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, chatUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                        using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                        {
                            lastStatus = resp.StatusCode;
                            lastBody = await ReadBodySafeAsync(resp, ct).ConfigureAwait(false);
                            if (resp.IsSuccessStatusCode)
                            {
                                callOk = true;
                                break;
                            }
                            if (attempt == 0 && includeModalities && IsModalitiesRejection(resp.StatusCode, lastBody))
                            {
                                includeModalities = false;
                                continue;
                            }
                            break;
                        }
                    }
                }

                if (!callOk)
                {
                    result.Success = false;
                    result.ErrorMessage = FormatFriendlyHttpError("OpenAI Chat 生图通道", lastStatus, lastBody, apiKey);
                    return result;
                }

                int before = result.Images.Count;
                await ParseOpenAiChatImageResponseAsync(client, serializer, lastBody, result.Images, notes, ct).ConfigureAwait(false);
                if (result.Images.Count == before)
                {
                    result.Success = false;
                    result.ErrorMessage = "Chat 生图接口返回成功，但未在回复中提取到图片（请确认中转站该模型支持出图）。";
                    result.AssistantNote = string.Join("\n", notes.ToArray());
                    return result;
                }
            }

            result.Success = result.Images.Count > 0;
            result.AssistantNote = string.Join("\n", notes.ToArray());
            return result;
        }

        private static bool IsResponseFormatRejection(HttpStatusCode status, string body)
        {
            int code = (int)status;
            if (code != 400 && code != 422)
                return false;
            if (string.IsNullOrEmpty(body))
                return false;
            string low = body.ToLowerInvariant();
            return low.Contains("response_format");
        }

        private static bool IsUnsupportedSizeRejection(HttpStatusCode status, string body)
        {
            int code = (int)status;
            if (code != 400 && code != 422)
                return false;
            if (string.IsNullOrEmpty(body))
                return false;
            string low = body.ToLowerInvariant();
            return low.Contains("尺寸")
                || low.Contains("分辨率")
                || low.Contains("size")
                || low.Contains("resolution")
                || low.Contains("aspect");
        }

        private static bool IsModalitiesRejection(HttpStatusCode status, string body)
        {
            int code = (int)status;
            if (code != 400 && code != 422)
                return false;
            if (string.IsNullOrEmpty(body))
                return false;
            string low = body.ToLowerInvariant();
            return low.Contains("modalities");
        }

        private static bool ShouldFallbackToChatImage(HttpStatusCode status, string body, bool fromEditsEndpoint)
        {
            int code = (int)status;
            if (code == 404 || code == 405 || code == 501)
                return true;
            if (fromEditsEndpoint && (code == 400 || code == 422))
                return true;
            if ((code == 400 || code == 422) && !string.IsNullOrEmpty(body))
            {
                string low = body.ToLowerInvariant();
                if (low.Contains("chat/completions")
                    || low.Contains("unrecognized request url")
                    || low.Contains("does not support image")
                    || low.Contains("not supported")
                    || low.Contains("unsupported"))
                {
                    return true;
                }
            }
            return false;
        }

        private async Task ParseOpenAiImageDataArrayAsync(
            HttpClient client,
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            CancellationToken ct)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null)
                return;

            ArrayList dataArr = GetArray(root, "data");
            if (dataArr == null)
            {
                // Some relays return chat-like payload even from /images/* endpoints
                List<string> ignoredNotes = new List<string>();
                await ParseOpenAiChatImageResponseAsync(client, serializer, respBody, outImages, ignoredNotes, ct).ConfigureAwait(false);
                return;
            }

            for (int i = 0; i < dataArr.Count; i++)
            {
                Dictionary<string, object> item = dataArr[i] as Dictionary<string, object>;
                if (item == null) continue;

                string revised = GetString(item, "revised_prompt");
                string b64 = GetString(item, "b64_json");
                if (string.IsNullOrWhiteSpace(b64))
                    b64 = GetString(item, "base64");
                if (!string.IsNullOrWhiteSpace(b64))
                {
                    string mime = "image/png";
                    byte[] bytes = DecodeBase64OrDataUri(b64, ref mime);
                    if (bytes != null && bytes.Length > 0)
                    {
                        AddUniqueImage(outImages, new GeneratedImagePayload
                        {
                            Bytes = bytes,
                            MimeType = mime,
                            RevisedPrompt = revised
                        });
                        continue;
                    }
                }

                string url = GetString(item, "url");
                if (!string.IsNullOrWhiteSpace(url))
                {
                    GeneratedImagePayload downloaded = await DownloadImageUrlAsync(client, url, ct).ConfigureAwait(false);
                    if (downloaded != null)
                    {
                        downloaded.RevisedPrompt = revised;
                        AddUniqueImage(outImages, downloaded);
                    }
                }
            }
        }

        private async Task ParseOpenAiChatImageResponseAsync(
            HttpClient client,
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            List<string> outNotes,
            CancellationToken ct)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null) return;
            ArrayList choices = GetArray(root, "choices");
            if (choices == null) return;

            for (int i = 0; i < choices.Count; i++)
            {
                Dictionary<string, object> choice = choices[i] as Dictionary<string, object>;
                if (choice == null) continue;
                Dictionary<string, object> msg = GetDict(choice, "message");
                if (msg == null) continue;

                // Pattern A: message.images[] (OpenRouter / New-API / Gemini-via-OpenAI)
                ArrayList msgImages = GetArray(msg, "images");
                if (msgImages != null)
                {
                    for (int j = 0; j < msgImages.Count; j++)
                    {
                        Dictionary<string, object> imgObj = msgImages[j] as Dictionary<string, object>;
                        if (imgObj == null) continue;
                        string urlVal = "";
                        Dictionary<string, object> iu = GetDict(imgObj, "image_url");
                        if (iu != null) urlVal = GetString(iu, "url");
                        if (string.IsNullOrWhiteSpace(urlVal)) urlVal = GetString(imgObj, "url");
                        if (string.IsNullOrWhiteSpace(urlVal)) urlVal = GetString(imgObj, "b64_json");
                        if (string.IsNullOrWhiteSpace(urlVal)) urlVal = GetString(imgObj, "data");
                        await TryAddImageFromStringAsync(client, urlVal, outImages, ct).ConfigureAwait(false);
                    }
                }

                // Pattern B: message.content as array of blocks OR string (markdown data URI / markdown URL / bare URL / raw base64)
                object contentObj;
                if (msg.TryGetValue("content", out contentObj) && contentObj != null)
                {
                    ArrayList blocks = contentObj as ArrayList;
                    if (blocks != null)
                    {
                        for (int b = 0; b < blocks.Count; b++)
                        {
                            Dictionary<string, object> blk = blocks[b] as Dictionary<string, object>;
                            if (blk == null) continue;
                            string text = GetString(blk, "text");
                            if (!string.IsNullOrWhiteSpace(text))
                            {
                                await ExtractImagesFromTextContentAsync(client, text, outImages, outNotes, ct).ConfigureAwait(false);
                            }

                            Dictionary<string, object> iu = GetDict(blk, "image_url");
                            if (iu != null)
                                await TryAddImageFromStringAsync(client, GetString(iu, "url"), outImages, ct).ConfigureAwait(false);

                            string b64 = GetString(blk, "b64_json");
                            if (string.IsNullOrWhiteSpace(b64))
                                b64 = GetString(blk, "data");
                            if (!string.IsNullOrWhiteSpace(b64))
                                await TryAddImageFromStringAsync(client, b64, outImages, ct).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        string textContent = Convert.ToString(contentObj, CultureInfo.InvariantCulture) ?? "";
                        if (!string.IsNullOrWhiteSpace(textContent))
                        {
                            await ExtractImagesFromTextContentAsync(client, textContent, outImages, outNotes, ct).ConfigureAwait(false);
                        }
                    }
                }
            }
        }

        private async Task ExtractImagesFromTextContentAsync(
            HttpClient client,
            string textContent,
            List<GeneratedImagePayload> outImages,
            List<string> outNotes,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(textContent))
                return;

            int beforeCount = outImages.Count;

            // 1. Embedded data URIs (works inside markdown ![...](data:...) or standalone)
            MatchCollection dataMatches = Regex.Matches(textContent, @"data:image/([a-zA-Z0-9+.-]+);base64,([A-Za-z0-9+/=\r\n]+)");
            for (int m = 0; m < dataMatches.Count; m++)
            {
                string mime = "image/" + dataMatches[m].Groups[1].Value;
                string rawB64 = dataMatches[m].Groups[2].Value.Replace("\r", "").Replace("\n", "");
                byte[] bytes = TryDecodeBase64(rawB64);
                if (bytes != null && bytes.Length > 0)
                    AddUniqueImage(outImages, new GeneratedImagePayload { Bytes = bytes, MimeType = mime });
            }

            // 2. Markdown image URLs ![alt](https://...)
            MatchCollection mdMatches = Regex.Matches(textContent, @"!\[[^\]]*\]\((https?://[^)\s""']+)\)");
            for (int m = 0; m < mdMatches.Count; m++)
            {
                string imgUrl = mdMatches[m].Groups[1].Value;
                GeneratedImagePayload dl = await DownloadImageUrlAsync(client, imgUrl, ct).ConfigureAwait(false);
                if (dl != null)
                    AddUniqueImage(outImages, dl);
            }

            // 3. Fallback: bare HTTP(S) image URLs or raw base64 image payload if nothing matched yet
            if (outImages.Count == beforeCount)
            {
                string trimmed = textContent.Trim();
                if (LooksLikeRawImageBase64(trimmed))
                {
                    string mime = "image/png";
                    byte[] rawBytes = DecodeBase64OrDataUri(trimmed, ref mime);
                    if (rawBytes != null && rawBytes.Length > 0)
                        AddUniqueImage(outImages, new GeneratedImagePayload { Bytes = rawBytes, MimeType = mime });
                }
                else
                {
                    MatchCollection urlMatches = Regex.Matches(textContent, @"https?://[^\s""'<>)]+");
                    for (int m = 0; m < urlMatches.Count && m < 4; m++)
                    {
                        string candidateUrl = urlMatches[m].Value.TrimEnd('.', ',', ';');
                        GeneratedImagePayload dl = await DownloadImageUrlAsync(client, candidateUrl, ct).ConfigureAwait(false);
                        if (dl != null && IsValidImageBytes(dl.Bytes))
                            AddUniqueImage(outImages, dl);
                    }
                }
            }

            string cleanNote = Regex.Replace(textContent, @"data:image/[a-zA-Z0-9+.-]+;base64,[A-Za-z0-9+/=\r\n]+", "[已返回图片]");
            if (!string.IsNullOrWhiteSpace(cleanNote) && !LooksLikeRawImageBase64(cleanNote.Trim()))
                outNotes.Add(Truncate(cleanNote.Trim(), 300));
        }

        private static bool LooksLikeRawImageBase64(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 64)
                return false;
            return s.StartsWith("iVBOR", StringComparison.Ordinal)
                || s.StartsWith("/9j/", StringComparison.Ordinal)
                || s.StartsWith("UklGR", StringComparison.Ordinal);
        }

        private static bool IsValidImageBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 12)
                return false;
            // PNG, JPEG, WEBP, GIF, BMP magic bytes
            if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return true;
            if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return true;
            if (bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46) return true;
            if (bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46) return true;
            if (bytes[0] == 0x42 && bytes[1] == 0x4D) return true;
            return false;
        }

        private static void AddUniqueImage(List<GeneratedImagePayload> list, GeneratedImagePayload candidate)
        {
            if (list == null || candidate == null || candidate.Bytes == null || candidate.Bytes.Length == 0)
                return;

            for (int i = 0; i < list.Count; i++)
            {
                byte[] existing = list[i].Bytes;
                if (existing != null && existing.Length == candidate.Bytes.Length)
                {
                    bool same = true;
                    int checkLen = Math.Min(existing.Length, 128);
                    for (int k = 0; k < checkLen; k++)
                    {
                        if (existing[k] != candidate.Bytes[k])
                        {
                            same = false;
                            break;
                        }
                    }
                    if (same && existing[existing.Length - 1] == candidate.Bytes[candidate.Bytes.Length - 1])
                        return;
                }
            }

            list.Add(candidate);
        }

        // ==================== Protocol 3: DoubaoSeedream (Volcengine Ark) ====================

        private async Task<ImageGenerationResponse> ExecuteDoubaoSeedreamAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            string size,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            string endpoint = baseUrl + "/images/generations";
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            List<string> refDataUris = new List<string>();
            if (refs != null)
            {
                for (int i = 0; i < refs.Count; i++)
                {
                    refDataUris.Add("data:" + refs[i].MimeType + ";base64," + Convert.ToBase64String(refs[i].Bytes));
                }
            }

            string seedreamSize = MapSeedreamSize(size);

            for (int v = 0; v < variantCount; v++)
            {
                ct.ThrowIfCancellationRequested();
                ReportProgress(progress, variantCount > 1
                    ? ("豆包 Seedream 正在生成第 " + (v + 1) + "/" + variantCount + " 张包装图…")
                    : "豆包 Seedream 正在生成包装效果图…");

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = model;
                payload["prompt"] = prompt;
                payload["size"] = seedreamSize;
                payload["response_format"] = "b64_json";
                payload["watermark"] = false;

                if (refDataUris.Count == 1)
                    payload["image"] = refDataUris[0];
                else if (refDataUris.Count > 1)
                    payload["image"] = refDataUris.ToArray();

                string jsonBody = serializer.Serialize(payload);
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                    using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp, ct).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("火山方舟 · 豆包 Seedream", resp.StatusCode, respBody, apiKey);
                            return result;
                        }

                        int before = result.Images.Count;
                        await ParseOpenAiImageDataArrayAsync(client, serializer, respBody, result.Images, ct).ConfigureAwait(false);
                        if (result.Images.Count == before)
                        {
                            result.Success = false;
                            result.ErrorMessage = "豆包 Seedream 返回成功，但响应中未包含图片数据。";
                            return result;
                        }
                        if (result.Images.Count >= variantCount)
                            break;
                    }
                }
            }

            result.Success = result.Images.Count > 0;
            return result;
        }

        private static string MapSeedreamSize(string size)
        {
            string s = (size ?? "").Trim().ToLowerInvariant();
            if (s.IndexOf('x') > 0)
                return s;
            return "2048x2048";
        }

        // ==================== Protocol 4: DashScopeWanx (Alibaba Cloud) ====================

        private async Task<ImageGenerationResponse> ExecuteDashScopeWanxAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            string size,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            Func<TimeSpan> getRemainingBudget,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            string root = BuildDashScopeBaseRoot(baseUrl);
            string wanxSize = (size ?? "1024x1024").Replace('x', '*').Replace('X', '*');
            bool useMultimodal = (refs != null && refs.Count > 0)
                || model.StartsWith("wan2.6", StringComparison.OrdinalIgnoreCase)
                || model.IndexOf("multimodal", StringComparison.OrdinalIgnoreCase) >= 0
                || model.IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0;

            string submitUrl = useMultimodal
                ? (root + "/api/v1/services/aigc/multimodal-generation/generation")
                : (root + "/api/v1/services/aigc/text2image/image-synthesis");

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = model;

            if (useMultimodal)
            {
                List<object> content = new List<object>();
                content.Add(new Dictionary<string, object> { { "text", prompt } });
                if (refs != null)
                {
                    for (int i = 0; i < refs.Count; i++)
                    {
                        string uri = "data:" + refs[i].MimeType + ";base64," + Convert.ToBase64String(refs[i].Bytes);
                        content.Add(new Dictionary<string, object> { { "image", uri } });
                    }
                }
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["role"] = "user";
                msg["content"] = content;

                payload["input"] = new Dictionary<string, object>
                {
                    { "messages", new object[] { msg } }
                };
                payload["parameters"] = new Dictionary<string, object>
                {
                    { "size", wanxSize },
                    { "n", variantCount },
                    { "watermark", false }
                };
            }
            else
            {
                payload["input"] = new Dictionary<string, object>
                {
                    { "prompt", prompt }
                };
                payload["parameters"] = new Dictionary<string, object>
                {
                    { "size", wanxSize },
                    { "n", variantCount },
                    { "watermark", false }
                };
            }

            ReportProgress(progress, "正在向阿里百炼 · 通义万相提交生图任务…");

            string jsonBody = serializer.Serialize(payload);
            string taskId = "";

            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, submitUrl))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                req.Headers.TryAddWithoutValidation("X-DashScope-Async", "enable");
                req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    string respBody = await ReadBodySafeAsync(resp, ct).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        result.Success = false;
                        result.ErrorMessage = FormatFriendlyHttpError("阿里百炼 · 通义万相", resp.StatusCode, respBody, apiKey);
                        return result;
                    }

                    await ParseDashScopeOutputImagesAsync(client, serializer, respBody, result.Images, ct).ConfigureAwait(false);
                    if (result.Images.Count > 0)
                    {
                        result.Success = true;
                        return result;
                    }

                    Dictionary<string, object> rootObj = DeserializeDict(serializer, respBody);
                    Dictionary<string, object> outputObj = rootObj != null ? GetDict(rootObj, "output") : null;
                    taskId = outputObj != null ? GetString(outputObj, "task_id") : "";
                    if (string.IsNullOrWhiteSpace(taskId))
                    {
                        string errMsg = ExtractProviderErrorMessage(respBody);
                        result.Success = false;
                        result.ErrorMessage = string.IsNullOrEmpty(errMsg)
                            ? "通义万相未返回任务 ID 或图片结果。"
                            : ("通义万相返回错误：" + RedactSecrets(errMsg, apiKey));
                        return result;
                    }
                }
            }

            string taskUrl = root + "/api/v1/tasks/" + Uri.EscapeDataString(taskId);
            int pollAttempt = 0;

            while (!ct.IsCancellationRequested && getRemainingBudget() > TimeSpan.Zero)
            {
                ct.ThrowIfCancellationRequested();
                int delayMs = pollAttempt == 0 ? 300 : (pollAttempt < 4 ? 600 : 1500);
                TimeSpan rem = getRemainingBudget();
                if (rem.TotalMilliseconds < delayMs)
                    delayMs = Math.Max(50, (int)rem.TotalMilliseconds);
                pollAttempt++;
                await Task.Delay(delayMs, ct).ConfigureAwait(false);

                using (HttpRequestMessage pollReq = new HttpRequestMessage(HttpMethod.Get, taskUrl))
                {
                    pollReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    using (HttpResponseMessage pollResp = await client.SendAsync(pollReq, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                    {
                        string pollBody = await ReadBodySafeAsync(pollResp, ct).ConfigureAwait(false);
                        if (!pollResp.IsSuccessStatusCode)
                        {
                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("通义万相任务轮询", pollResp.StatusCode, pollBody, apiKey);
                            return result;
                        }

                        Dictionary<string, object> rootObj = DeserializeDict(serializer, pollBody);
                        Dictionary<string, object> outputObj = rootObj != null ? GetDict(rootObj, "output") : null;
                        string status = outputObj != null ? GetString(outputObj, "task_status") : "";

                        if (string.Equals(status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
                        {
                            ReportProgress(progress, "通义万相生成完成，正在下载成图…");
                            await ParseDashScopeOutputImagesAsync(client, serializer, pollBody, result.Images, ct).ConfigureAwait(false);
                            if (result.Images.Count > 0)
                            {
                                result.Success = true;
                                return result;
                            }
                            result.Success = false;
                            result.ErrorMessage = "通义万相任务已完成，但未能提取到有效图片地址或数据。";
                            return result;
                        }

                        if (string.Equals(status, "FAILED", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(status, "CANCELED", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(status, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
                        {
                            string failMsg = outputObj != null ? GetString(outputObj, "message") : "";
                            if (string.IsNullOrWhiteSpace(failMsg))
                                failMsg = ExtractProviderErrorMessage(pollBody);
                            result.Success = false;
                            result.ErrorMessage = "通义万相任务失败（" + status + "）：" + (string.IsNullOrWhiteSpace(failMsg) ? "请检查模型权限或提示词合规性。" : RedactSecrets(failMsg, apiKey));
                            return result;
                        }

                        ReportProgress(progress, "通义万相生图任务处理中（" + (string.IsNullOrWhiteSpace(status) ? "RUNNING" : status) + "）…");
                    }
                }
            }

            result.Success = false;
            result.ErrorMessage = "通义万相异步生图轮询超时，请稍后重试。";
            return result;
        }

        private async Task ParseDashScopeOutputImagesAsync(
            HttpClient client,
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            CancellationToken ct)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null) return;
            Dictionary<string, object> output = GetDict(root, "output");
            if (output == null) return;

            ArrayList results = GetArray(output, "results");
            if (results != null)
            {
                for (int i = 0; i < results.Count; i++)
                {
                    Dictionary<string, object> item = results[i] as Dictionary<string, object>;
                    if (item == null) continue;
                    string b64 = GetString(item, "b64_json");
                    if (!string.IsNullOrWhiteSpace(b64))
                    {
                        await TryAddImageFromStringAsync(client, b64, outImages, ct).ConfigureAwait(false);
                        continue;
                    }
                    string url = GetString(item, "url");
                    if (!string.IsNullOrWhiteSpace(url))
                        await TryAddImageFromStringAsync(client, url, outImages, ct).ConfigureAwait(false);
                }
            }

            ArrayList choices = GetArray(output, "choices");
            if (choices != null)
            {
                for (int c = 0; c < choices.Count; c++)
                {
                    Dictionary<string, object> ch = choices[c] as Dictionary<string, object>;
                    if (ch == null) continue;
                    Dictionary<string, object> msg = GetDict(ch, "message");
                    if (msg == null) continue;
                    ArrayList content = GetArray(msg, "content");
                    if (content == null) continue;
                    for (int p = 0; p < content.Count; p++)
                    {
                        Dictionary<string, object> part = content[p] as Dictionary<string, object>;
                        if (part == null) continue;
                        string imgVal = GetString(part, "image");
                        if (!string.IsNullOrWhiteSpace(imgVal))
                            await TryAddImageFromStringAsync(client, imgVal, outImages, ct).ConfigureAwait(false);
                    }
                }
            }
        }

        // ==================== Shared Transport & Parsing Helpers ====================

        private static List<ReferenceImageItem> CollectEffectiveRefItems(ImageGenerationRequest request)
        {
            List<ReferenceImageItem> list = new List<ReferenceImageItem>();
            bool hasBlueprint = false;

            if (request.ReferenceImages != null)
            {
                for (int i = 0; i < request.ReferenceImages.Count; i++)
                {
                    ReferenceImageItem item = request.ReferenceImages[i];
                    if (item == null) continue;
                    if (item.Role == ReferenceImageRole.DielineBlueprint)
                        hasBlueprint = true;
                    list.Add(item);
                }
            }

            // For 2D FlatDielineArtwork, NEVER auto-attach unfolded CAD blueprint PNG (it confuses image models into drawing multi-panel spreads!).
            // Keep AttachDielineBlueprintAsRef strictly for 3D Studio Mockups.
            bool allowAutoBlueprint = request.Mode == PackagingGenerationMode.Studio3DMockup;
            bool wantBlueprint = allowAutoBlueprint && (request.Brief == null || request.Brief.AttachDielineBlueprintAsRef);
            if (wantBlueprint
                && !hasBlueprint
                && request.Dieline != null
                && request.Dieline.HasDieline
                && request.Dieline.BlueprintPngBytes != null
                && request.Dieline.BlueprintPngBytes.Length > 0)
            {
                string label = string.IsNullOrWhiteSpace(request.Dieline.BoxCode)
                    ? "dieline_blueprint.png"
                    : (request.Dieline.BoxCode.Trim() + "_blueprint.png");
                list.Add(ReferenceImageItem.FromBytes(
                    request.Dieline.BlueprintPngBytes,
                    "image/png",
                    ReferenceImageRole.DielineBlueprint,
                    label));
            }

            return list;
        }

        private static List<LoadedRefImage> LoadRefImagesForTransport(IList<ReferenceImageItem> items, int maxEdgePx)
        {
            List<LoadedRefImage> loaded = new List<LoadedRefImage>();
            if (items == null) return loaded;

            for (int i = 0; i < items.Count; i++)
            {
                ReferenceImageItem item = items[i];
                if (item == null) continue;
                try
                {
                    string mime;
                    byte[] bytes = item.LoadBytes(maxEdgePx, out mime);
                    if (bytes == null || bytes.Length == 0)
                        continue;

                    string ext = ".png";
                    if (string.Equals(mime, "image/jpeg", StringComparison.OrdinalIgnoreCase)) ext = ".jpg";
                    else if (string.Equals(mime, "image/webp", StringComparison.OrdinalIgnoreCase)) ext = ".webp";

                    loaded.Add(new LoadedRefImage
                    {
                        Item = item,
                        Bytes = bytes,
                        MimeType = string.IsNullOrWhiteSpace(mime) ? "image/png" : mime,
                        FileName = "ref_" + (i + 1) + "_" + item.Role.ToString().ToLowerInvariant() + ext
                    });
                }
                catch
                {
                }
            }
            return loaded;
        }

        private async Task TryAddImageFromStringAsync(
            HttpClient client,
            string rawValue,
            List<GeneratedImagePayload> outImages,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                return;
            string s = rawValue.Trim();
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                GeneratedImagePayload dl = await DownloadImageUrlAsync(client, s, ct).ConfigureAwait(false);
                if (dl != null)
                    AddUniqueImage(outImages, dl);
                return;
            }

            string mime = "image/png";
            byte[] bytes = DecodeBase64OrDataUri(s, ref mime);
            if (bytes != null && bytes.Length > 0)
            {
                AddUniqueImage(outImages, new GeneratedImagePayload
                {
                    Bytes = bytes,
                    MimeType = mime
                });
            }
        }

        private async Task<GeneratedImagePayload> DownloadImageUrlAsync(HttpClient client, string url, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;
            ct.ThrowIfCancellationRequested();
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
            using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode)
                    return null;
                byte[] bytes = await ReadBytesWithCancellationAsync(resp, ct).ConfigureAwait(false);
                if (bytes == null || bytes.Length == 0)
                    return null;
                string mime = (resp.Content.Headers != null && resp.Content.Headers.ContentType != null)
                    ? resp.Content.Headers.ContentType.MediaType
                    : "image/png";
                if (string.IsNullOrWhiteSpace(mime) || !mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    mime = "image/png";
                return new GeneratedImagePayload
                {
                    Bytes = bytes,
                    MimeType = mime
                };
            }
        }

        private static void PopulateImageDimensions(GeneratedImagePayload payload)
        {
            if (payload == null || payload.Bytes == null || payload.Bytes.Length == 0)
                return;
            try
            {
                using (MemoryStream ms = new MemoryStream(payload.Bytes))
                using (Image img = Image.FromStream(ms, false, false))
                {
                    payload.Width = img.Width;
                    payload.Height = img.Height;
                }
            }
            catch
            {
            }
        }

        private static string NormalizeBaseUrl(string rawBaseUrl, ImageApiProtocol protocol)
        {
            if (protocol == ImageApiProtocol.OpenAiCompat || protocol == ImageApiProtocol.OpenAiChatImage)
                return PackagingApiConfigStore.NormalizeRelayBaseUrl(rawBaseUrl);

            string s = (rawBaseUrl ?? "").Trim().TrimEnd('/');
            if (protocol == ImageApiProtocol.DoubaoSeedream)
            {
                string[] suffixes = new string[] { "/images/generations", "/images/edits", "/chat/completions", "/models" };
                for (int i = 0; i < suffixes.Length; i++)
                {
                    if (s.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                        s = s.Substring(0, s.Length - suffixes[i].Length).TrimEnd('/');
                }
            }
            return s;
        }

        private static string BuildGeminiRoot(string baseUrl)
        {
            string s = (baseUrl ?? "").Trim().TrimEnd('/');
            if (s.EndsWith("/v1beta/openai", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - "/v1beta/openai".Length);
            else if (s.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - "/v1beta".Length);
            return s.TrimEnd('/');
        }

        private static string BuildGeminiGenerateUrl(string baseUrl, string model)
        {
            string cleanModel = StripModelsPrefix(model);
            return BuildGeminiRoot(baseUrl) + "/v1beta/models/" + Uri.EscapeDataString(cleanModel) + ":generateContent";
        }

        private static string BuildGeminiModelInfoUrl(string baseUrl, string model)
        {
            string cleanModel = StripModelsPrefix(model);
            return BuildGeminiRoot(baseUrl) + "/v1beta/models/" + Uri.EscapeDataString(cleanModel);
        }

        private static string BuildGeminiModelsListUrl(string baseUrl)
        {
            return BuildGeminiRoot(baseUrl) + "/v1beta/models";
        }

        private static string BuildDashScopeBaseRoot(string baseUrl)
        {
            string s = (baseUrl ?? "").Trim().TrimEnd('/');
            int apiIdx = s.IndexOf("/api/v1", StringComparison.OrdinalIgnoreCase);
            if (apiIdx > 0)
                s = s.Substring(0, apiIdx);
            int compatIdx = s.IndexOf("/compatible-mode", StringComparison.OrdinalIgnoreCase);
            if (compatIdx > 0)
                s = s.Substring(0, compatIdx);
            return s.TrimEnd('/');
        }

        private static string BuildDashScopeTestUrl(string baseUrl)
        {
            return BuildDashScopeBaseRoot(baseUrl) + "/compatible-mode/v1/models";
        }

        private static bool ValidateApiKeyChars(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;
            for (int i = 0; i < key.Length; i++)
            {
                char ch = key[i];
                if (ch < 0x21 || ch > 0x7E)
                    return false;
            }
            return true;
        }

        private static byte[] DecodeBase64OrDataUri(string input, ref string mimeType)
        {
            if (string.IsNullOrWhiteSpace(input))
                return null;
            string s = input.Trim();
            if (s.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = s.IndexOf(',');
                if (comma > 0)
                {
                    string header = s.Substring(5, comma - 5);
                    int semi = header.IndexOf(';');
                    if (semi > 0)
                        mimeType = header.Substring(0, semi).Trim();
                    s = s.Substring(comma + 1);
                }
            }
            return TryDecodeBase64(s);
        }

        private static byte[] TryDecodeBase64(string b64)
        {
            if (string.IsNullOrWhiteSpace(b64))
                return null;
            try
            {
                return Convert.FromBase64String(b64.Trim());
            }
            catch
            {
                return null;
            }
        }

        private static async Task<byte[]> ReadBytesWithCancellationAsync(HttpResponseMessage resp, CancellationToken ct)
        {
            if (resp == null || resp.Content == null)
                return new byte[0];
            ct.ThrowIfCancellationRequested();
            using (Stream stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (CancellationTokenRegistration reg = ct.Register(delegate
            {
                try { stream.Close(); } catch { }
                try { resp.Dispose(); } catch { }
            }))
            {
                try
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buffer = new byte[16384];
                        while (true)
                        {
                            ct.ThrowIfCancellationRequested();
                            int read = await stream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false);
                            if (read <= 0)
                                break;
                            ms.Write(buffer, 0, read);
                        }
                        return ms.ToArray();
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                    if (ct.IsCancellationRequested)
                        throw new OperationCanceledException(ct);
                    return new byte[0];
                }
            }
        }

        private static Encoding ResolveContentEncoding(HttpContent content)
        {
            try
            {
                string charset = (content != null && content.Headers != null && content.Headers.ContentType != null)
                    ? content.Headers.ContentType.CharSet
                    : null;
                if (!string.IsNullOrWhiteSpace(charset))
                    return Encoding.GetEncoding(charset.Trim().Trim('"'));
            }
            catch
            {
            }
            return Encoding.UTF8;
        }

        private static async Task<string> ReadBodySafeAsync(HttpResponseMessage resp, CancellationToken ct)
        {
            if (resp == null || resp.Content == null)
                return "";
            byte[] bytes = await ReadBytesWithCancellationAsync(resp, ct).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0)
                return "";
            Encoding enc = ResolveContentEncoding(resp.Content);
            return enc.GetString(bytes);
        }

        private static Dictionary<string, object> DeserializeDict(JavaScriptSerializer serializer, string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                return serializer.Deserialize<Dictionary<string, object>>(json);
            }
            catch
            {
                return null;
            }
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key))
                return null;
            object val;
            if (map.TryGetValue(key, out val))
                return val as Dictionary<string, object>;
            return null;
        }

        private static ArrayList GetArray(Dictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key))
                return null;
            object val;
            if (map.TryGetValue(key, out val))
                return val as ArrayList;
            return null;
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key))
                return "";
            object val;
            if (map.TryGetValue(key, out val) && val != null)
                return Convert.ToString(val, CultureInfo.InvariantCulture) ?? "";
            return "";
        }

        private static bool ContainsModelId(string jsonBody, string model)
        {
            if (string.IsNullOrWhiteSpace(jsonBody) || string.IsNullOrWhiteSpace(model))
                return false;
            return jsonBody.IndexOf("\"" + model.Trim() + "\"", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ExtractProviderErrorMessage(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return "";
            try
            {
                JavaScriptSerializer s = new JavaScriptSerializer();
                Dictionary<string, object> root = s.Deserialize<Dictionary<string, object>>(body);
                if (root != null)
                {
                    object rawErr;
                    if (root.TryGetValue("error", out rawErr) && rawErr != null)
                    {
                        Dictionary<string, object> errObj = rawErr as Dictionary<string, object>;
                        if (errObj != null)
                        {
                            string m = GetString(errObj, "message");
                            if (!string.IsNullOrWhiteSpace(m)) return NormalizeInlineError(m);
                            string em = GetString(errObj, "msg");
                            if (!string.IsNullOrWhiteSpace(em)) return NormalizeInlineError(em);
                        }
                        else if (rawErr is string)
                        {
                            string es = ((string)rawErr).Trim();
                            if (!string.IsNullOrWhiteSpace(es)) return NormalizeInlineError(es);
                        }
                    }
                    string topMsg = GetString(root, "message");
                    if (!string.IsNullOrWhiteSpace(topMsg)) return NormalizeInlineError(topMsg);
                    string topShort = GetString(root, "msg");
                    if (!string.IsNullOrWhiteSpace(topShort)) return NormalizeInlineError(topShort);
                    string detail = GetString(root, "detail");
                    if (!string.IsNullOrWhiteSpace(detail)) return NormalizeInlineError(detail);
                    string errMsg = GetString(root, "error_msg");
                    if (!string.IsNullOrWhiteSpace(errMsg)) return NormalizeInlineError(errMsg);
                }
            }
            catch
            {
            }
            return Truncate(NormalizeInlineError(body), 240);
        }

        private static string NormalizeInlineError(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "";
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static string FormatFriendlyHttpError(string providerLabel, HttpStatusCode status, string body, string apiKey)
        {
            int code = (int)status;
            string detail = RedactSecrets(ExtractProviderErrorMessage(body), apiKey);
            string suffix = string.IsNullOrWhiteSpace(detail) ? "" : (" — " + Truncate(detail, 220));

            if (code == 400 || code == 422)
                return providerLabel + " 参数或格式被拒绝（HTTP " + code + "）" + suffix;
            if (code == 401 || code == 403)
                return providerLabel + " 鉴权失败（HTTP " + code + "）：请核对 API 密钥是否正确、余额充足且已开通生图权限" + suffix;
            if (code == 404)
                return providerLabel + " 端点或模型不存在（HTTP 404）：请检查 Base URL 与模型名拼写" + suffix;
            if (code == 429)
                return providerLabel + " 触发限流或配额不足（HTTP 429）：请稍后重试或检查账户额度" + suffix;
            if (code >= 500)
                return providerLabel + " 服务端暂时异常（HTTP " + code + "）：请稍后重试" + suffix;
            return providerLabel + " 请求被拒绝（HTTP " + code + "）" + suffix;
        }

        private static string ExtractConciseDetail(string body, string apiKey)
        {
            if (string.IsNullOrWhiteSpace(body))
                return "";
            return RedactSecrets(Truncate(body.Replace("\r", " ").Replace("\n", " ").Trim(), 240), apiKey);
        }

        private static string RedactSecrets(string text, string apiKey)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            string clean = text;
            if (!string.IsNullOrEmpty(apiKey) && apiKey.Length >= 6)
                clean = clean.Replace(apiKey, "***");
            return clean;
        }

        private static string FlattenExceptionMessage(Exception ex)
        {
            if (ex == null) return "未知错误";
            Exception cur = ex;
            while (cur.InnerException != null)
                cur = cur.InnerException;
            return string.IsNullOrWhiteSpace(cur.Message) ? ex.Message : cur.Message;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen)
                return s ?? "";
            return s.Substring(0, maxLen) + "…";
        }

        private static string FormatMm(double v)
        {
            double r = Math.Round(v, 2);
            if (Math.Abs(r) < 0.005) r = 0;
            return r.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static void ReportProgress(Action<string> progress, string message)
        {
            if (progress == null) return;
            try { progress(message); }
            catch { }
        }
    }
}
