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
            if (clamped < PackagingApiConfigStore.MinTimeoutSeconds)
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

            StringBuilder sb = new StringBuilder();

            // 1. User's creative prompt ALWAYS leads as #1 authoritative art direction
            if (!string.IsNullOrEmpty(userCreativePrompt))
            {
                sb.AppendLine("【核心设计提示词（最高优先级艺术指导 / PRIMARY USER CREATIVE DIRECTION）】");
                sb.AppendLine(userCreativePrompt);
                sb.AppendLine("请严格以以上用户提示词作为核心审美、色调、构图、材质与画面元素的第一依据，自由发挥高级商业设计感。");
                sb.AppendLine();
            }

            // 2. Deliverable format framing (2D Flat Dieline Artwork by default)
            if (mode == PackagingGenerationMode.FlatDielineArtwork)
            {
                sb.AppendLine("【输出形式 · 2D 展开刀线包装平面设计稿 / 2D Orthographic Flat Packaging Artwork】");
                sb.AppendLine("请输出纯正视图 2D 展开印刷级平面设计稿：零透视畸变、无桌面场景或 3D 盒体投影，严格对应展开刀线各面板位置并保留安全出血边距。");
            }
            else
            {
                sb.AppendLine("【输出形式 · 3D 商业包装效果图 / 3D Retail Packaging Mockup】");
                sb.AppendLine("视角参考：" + angle.DisplayName + "（" + angle.PromptAngleEn + "）。");
            }

            // 3. Optional layout/style inspiration ONLY when user explicitly chose a preset or custom hex colors (never forced in prompt_driven mode)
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
            else if (string.IsNullOrEmpty(userCreativePrompt))
            {
                sb.AppendLine();
                sb.AppendLine("【默认商业审美基线】");
                sb.AppendLine("采用高端商业消费品包装设计水准：克制呼吸留白、清晰视觉重心、准确文字层级与印刷级细节，杜绝廉价促销堆砌。");
            }

            // 4. Synced dieline physical structure & panel zones (factual structural constraint)
            sb.AppendLine();
            sb.AppendLine("【刀线盒型与面板结构约束 / Dieline Structural Facts】");
            if (dieline != null && dieline.HasDieline)
            {
                string boxTitle = ((dieline.BoxCode ?? "").Trim() + " " + (dieline.BoxName ?? "").Trim()).Trim();
                if (string.IsNullOrEmpty(boxTitle))
                    boxTitle = "标准包装盒";
                sb.AppendLine("- 盒型结构：" + boxTitle + (string.IsNullOrWhiteSpace(dieline.Category) ? "" : ("（" + dieline.Category + "）")));
                sb.AppendLine("- 成品长宽高：" + FormatMm(dieline.LengthMm) + " × " + FormatMm(dieline.WidthMm) + " × " + FormatMm(dieline.HeightMm) + " mm"
                    + (string.IsNullOrWhiteSpace(dieline.SizeBasisName) ? "" : ("（" + dieline.SizeBasisName + "）")));
                sb.AppendLine("- 展开图尺寸：" + FormatMm(dieline.FlatWidthMm) + " × " + FormatMm(dieline.FlatHeightMm) + " mm");
                if (!string.IsNullOrWhiteSpace(dieline.PaperName) || dieline.PaperThicknessMm > 0)
                {
                    sb.AppendLine("- 纸材基底：" + (string.IsNullOrWhiteSpace(dieline.PaperName) ? "卡纸" : dieline.PaperName)
                        + "（" + FormatMm(dieline.PaperThicknessMm) + " mm）");
                }
                if (dieline.PanelZones != null && dieline.PanelZones.Count > 0)
                {
                    List<string> zoneSummaries = new List<string>();
                    for (int i = 0; i < dieline.PanelZones.Count && i < 8; i++)
                    {
                        DielinePanelZone z = dieline.PanelZones[i];
                        if (z == null || z.WidthMm <= 0 || z.HeightMm <= 0)
                            continue;
                        string lbl = !string.IsNullOrWhiteSpace(z.Label) ? z.Label : z.Role;
                        zoneSummaries.Add(lbl + "(" + FormatMm(z.WidthMm) + "×" + FormatMm(z.HeightMm) + "mm)");
                    }
                    if (zoneSummaries.Count > 0)
                        sb.AppendLine("- 面板分区：" + string.Join("，", zoneSummaries.ToArray()));
                }
            }
            else
            {
                sb.AppendLine("- 盒型结构：标准折叠彩盒展开结构（正面/背面/左右侧面/顶底盖分区清晰）。");
            }

            // 5. Factual product copy & specs (only non-empty items)
            bool hasCopy = !string.IsNullOrWhiteSpace(b.BrandName)
                || !string.IsNullOrWhiteSpace(b.ProductName)
                || !string.IsNullOrWhiteSpace(b.ModelCode)
                || !string.IsNullOrWhiteSpace(b.Tagline)
                || !string.IsNullOrWhiteSpace(b.SellingPoints)
                || !string.IsNullOrWhiteSpace(b.SpecSummary);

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

                List<string> points = b.GetSellingPointLines();
                if (points.Count > 0)
                    sb.AppendLine("- 核心卖点：" + string.Join("；", points.ToArray()));
                if (!string.IsNullOrWhiteSpace(b.SpecSummary))
                    sb.AppendLine("- 背面规格：" + b.SpecSummary.Trim());
            }

            // 6. Selected authentic certification marks
            List<string> certIds = b.GetEffectiveCertificationIds();
            if (certIds.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【合规认证与包装标识（整齐排布于背面底部）】");
                sb.AppendLine("- 请清晰规范地印制以下标识：" + FormatCertificationPromptTerms(certIds) + "，并在右侧保留规整的黑白 EAN-13 条形码。");
            }

            // 7. Numbered reference image instructions
            if (refImages != null && refImages.Count > 0)
            {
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
                        sb.AppendLine("- 参考图 #" + idx + "（品牌 Logo " + r.Label + "）：原样保留标志比例与字形，清晰印制在正面及顶盖合适位置，严禁变形拼错。");
                    }
                    else if (r.Role == ReferenceImageRole.StyleReference)
                    {
                        sb.AppendLine("- 参考图 #" + idx + "（风格参考图 " + r.Label + "）：参考其色调、氛围、纸感与版面节奏，不要照搬无关品牌或产品主体。");
                    }
                    else if (r.Role == ReferenceImageRole.DielineBlueprint)
                    {
                        if (mode == PackagingGenerationMode.FlatDielineArtwork)
                            sb.AppendLine("- 参考图 #" + idx + "（刀线结构图 " + r.Label + "）：严格按此展开刀线的各面板比例与折痕边界排布图文，以便直接套印。");
                        else
                            sb.AppendLine("- 参考图 #" + idx + "（刀线结构图 " + r.Label + "）：按此刀线成型后的盒型与长宽高比例呈现立体纸盒，勿将红蓝刀线印在成品上。");
                    }
                }
            }

            sb.AppendLine();
            sb.Append("Print Typography Guardrails: Render only clean, legible Chinese/English copy matching the brief; zero garbled pseudo-characters, zero distorted logos, zero watermarks.");
            return sb.ToString();
        }

        /// <summary>
        /// Evaluates whether the current packaging brief has genuinely ambiguous/missing inputs
        /// and returns concise Chinese clarifying questions + ready-to-use prompt suggestions.
        /// Never blocks generation; lets sidebar AI and inline UI ask smart follow-ups instead of blindly guessing.
        /// </summary>
        public static DesignClarificationResult EvaluateDesignClarifications(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            IList<ReferenceImageItem> refImages)
        {
            DesignClarificationResult res = new DesignClarificationResult();
            PackagingBrief b = brief ?? new PackagingBrief();
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);

            string prompt = (b.CustomPrompt ?? "").Trim();
            bool hasClearPrompt = IsConcreteDesignPrompt(prompt);
            bool hasExplicitPreset = !PackagingPresets.IsPromptDriven(b.StyleKey) || !PackagingPresets.IsPromptDriven(b.LayoutTemplateKey);

            bool brandBlank = string.IsNullOrWhiteSpace(b.BrandName);
            bool prodBlank = string.IsNullOrWhiteSpace(b.ProductName);
            bool isStillDefaultPlaceholder = string.Equals((b.BrandName ?? "").Trim(), (cat.DefaultBrandName ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals((b.ProductName ?? "").Trim(), (cat.DefaultProductName ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

            bool hasVisualRef = false;
            if (refImages != null)
            {
                for (int i = 0; i < refImages.Count; i++)
                {
                    if (refImages[i] != null && refImages[i].Role != ReferenceImageRole.DielineBlueprint)
                    {
                        hasVisualRef = true;
                        break;
                    }
                }
            }

            bool hasDieline = dieline != null && dieline.HasDieline;
            List<string> certs = b.GetEffectiveCertificationIds();

            if (!hasClearPrompt)
            {
                res.Questions.Add("你希望包装整体呈现什么风格、色调或画面氛围？（例如：极简白底留白、深黑哑光细金线、潮玩撞色、原浆牛皮环保风等，直接按你的想法描述即可）");
                res.MissingHints.Add("未填写具体设计提示词");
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
                res.Questions.Add("产品面向国内还是欧美/日韩出海？背面需要哪些认证或物流图标（如 3C、CE、FCC、RoHS、WEEE、蓝牙、环保回收、怕雨/易碎）？");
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
                    res.Questions.Add("手头有产品实拍图、品牌 Logo 或参考样盒吗？可直接拖入参考图区一起生成。");
            }

            // Trigger NeedsClarification when intent is genuinely underspecified (never nag if user gave a clear prompt + product + dieline)
            res.NeedsClarification = (!hasClearPrompt && !hasExplicitPreset)
                || (brandBlank && prodBlank)
                || (!hasClearPrompt && isStillDefaultPlaceholder);

            if (res.NeedsClarification)
            {
                res.Summary = "为了做出贴合你预期的商业包装设计，建议先确认以下 " + res.Questions.Count + " 个细节（也可直接点击生成）：";
            }
            else if (res.MissingHints.Count > 0)
            {
                res.Summary = "设计方向已明确，可直接生成；可选补充：" + string.Join("；", res.MissingHints.ToArray()) + "。";
            }
            else
            {
                res.Summary = "设计简报完整，可直接按当前刀线与提示词生成平面包装稿。";
            }

            res.SuggestedPrompts = BuildSuggestedPromptsForCategory(b.CategoryKey);
            return res;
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
                "好看一点",
                "高端一点"
            };
            for (int i = 0; i < vaguePhrases.Length; i++)
            {
                if (string.Equals(s, vaguePhrases[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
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
                    "高端轻奢触感礼盒设计，温润米白特种纸配极细香槟金双线边框，居中宽字距编辑排版与大幅呼吸留白",
                    "现代清新东方植物美学包装，青瓷绿与宣白低饱和配色，雅致细线植物插画与印章式品牌标",
                    "无印良品风环保原浆牛皮纸包装，单色深炭大豆油墨克制排版，突出天然质感与 FSC 可回收标志"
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
                res.Message = "请先前往「设置 → AI → 生图 API」配置 API 密钥（或勾选复用主 AI 密钥）后再拉取模型列表。";
                return res;
            }
            if (!ValidateApiKeyChars(apiKey))
            {
                res.Message = "API 密钥包含空格、换行或非法字符，请重新粘贴。";
                return res;
            }

            string baseUrl = NormalizeBaseUrl(rawUrl, config.Protocol);

            try
            {
                using (HttpClient client = CreateHttpClient(Math.Min(config.TimeoutSeconds, 30)))
                {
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

                        using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            string body = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                            res.HttpStatusCode = (int)resp.StatusCode;
                            res.ElapsedMs = sw.ElapsedMilliseconds;

                            if (!resp.IsSuccessStatusCode)
                            {
                                res.Success = false;
                                res.Message = FormatFriendlyHttpError("拉取模型列表", resp.StatusCode, body, apiKey);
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

            try
            {
                using (HttpClient client = CreateHttpClient(Math.Min(config.TimeoutSeconds, 30)))
                {
                    if (config.Protocol == ImageApiProtocol.GeminiNative)
                    {
                        string modelUrl = BuildGeminiModelInfoUrl(baseUrl, model);
                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, modelUrl))
                        {
                            req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                            using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                            {
                                string body = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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
                                        using (HttpResponseMessage listResp = await client.SendAsync(listReq, ct).ConfigureAwait(false))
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
                            using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                            {
                                string body = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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
                                    using (HttpResponseMessage pingResp = await client.SendAsync(pingReq, ct).ConfigureAwait(false))
                                    {
                                        string pingBody = await ReadBodySafeAsync(pingResp).ConfigureAwait(false);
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
                        using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            string body = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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
                return ImageGenerationResponse.Fail("缺少生图 API 配置。", "", "", "", 0);
            if (request == null)
                return ImageGenerationResponse.Fail("生图请求参数不能为空。", "", config.ProviderPreset, config.Model, 0);

            SettingsValidationResult validation = config.Validate(hostSettings, true);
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

            double flatW = (request.Dieline != null && request.Dieline.HasDieline) ? request.Dieline.FlatWidthMm : 0;
            double flatH = (request.Dieline != null && request.Dieline.HasDieline) ? request.Dieline.FlatHeightMm : 0;
            string size = PackagingPresets.ResolveSizeForAspectRatio(
                !string.IsNullOrWhiteSpace(request.AspectRatio) ? request.AspectRatio : brief.AspectRatio,
                !string.IsNullOrWhiteSpace(request.OutputSize) ? request.OutputSize : brief.OutputSize,
                flatW,
                flatH);

            int variantCount = request.VariantCount > 0 ? request.VariantCount : brief.GetClampedVariantCount();
            if (variantCount < 1) variantCount = 1;
            if (variantCount > 4) variantCount = 4;

            ReportProgress(progress, "正在连接 " + providerDisplay + "（" + model + "）…");

            try
            {
                using (HttpClient client = CreateHttpClient(config.TimeoutSeconds))
                {
                    ImageGenerationResponse response;
                    switch (config.Protocol)
                    {
                        case ImageApiProtocol.GeminiNative:
                            response = await ExecuteGeminiNativeAsync(client, baseUrl, model, apiKey, promptUsed, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        case ImageApiProtocol.DoubaoSeedream:
                            response = await ExecuteDoubaoSeedreamAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        case ImageApiProtocol.DashScopeWanx:
                            response = await ExecuteDashScopeWanxAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        case ImageApiProtocol.OpenAiChatImage:
                            response = await ExecuteOpenAiChatImageAsync(client, baseUrl, model, apiKey, promptUsed, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        default:
                            response = await ExecuteOpenAiCompatAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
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
                string msg = ct.IsCancellationRequested ? "已取消本次包装效果图生成。" : "生图请求超时，可适当调大超时或稍后重试。";
                return ImageGenerationResponse.Fail(msg, promptUsed, providerDisplay, model, sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                string msg = "生图请求失败：" + RedactSecrets(FlattenExceptionMessage(ex), apiKey);
                return ImageGenerationResponse.Fail(msg, promptUsed, providerDisplay, model, sw.ElapsedMilliseconds);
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

                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    using (MultipartFormDataContent form = BuildOpenAiEditForm(model, prompt, size, variantCount, refs, includeResponseFormat))
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, editUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        req.Content = form;

                        using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            lastStatus = resp.StatusCode;
                            lastBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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

                            if (attempt == 0 && includeResponseFormat && IsResponseFormatRejection(resp.StatusCode, lastBody))
                            {
                                includeResponseFormat = false;
                                ReportProgress(progress, "中转站模型不接受 response_format 参数，自动兼容重试 /images/edits…");
                                continue;
                            }
                            break;
                        }
                    }
                }

                if (ShouldFallbackToChatImage(lastStatus, lastBody, true))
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

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["model"] = model;
                    payload["prompt"] = prompt;
                    if (!string.IsNullOrWhiteSpace(size))
                        payload["size"] = size;
                    payload["n"] = variantCount;
                    if (includeResponseFormat)
                        payload["response_format"] = "b64_json";

                    string jsonBody = serializer.Serialize(payload);
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, genUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                        using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            lastStatus = resp.StatusCode;
                            lastBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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

                            if (attempt == 0 && includeResponseFormat && IsResponseFormatRejection(resp.StatusCode, lastBody))
                            {
                                includeResponseFormat = false;
                                ReportProgress(progress, "模型 " + model + " 不支持 response_format，自动移除该参数重试…");
                                continue;
                            }
                            break;
                        }
                    }
                }

                if (ShouldFallbackToChatImage(lastStatus, lastBody, false))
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

                        using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            lastStatus = resp.StatusCode;
                            lastBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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

                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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

                using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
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
            Stopwatch pollSw = Stopwatch.StartNew();
            int maxPollMs = 240000;

            while (pollSw.ElapsedMilliseconds < maxPollMs)
            {
                ct.ThrowIfCancellationRequested();
                int delayMs = pollAttempt == 0 ? 300 : (pollAttempt < 4 ? 600 : 1500);
                pollAttempt++;
                await Task.Delay(delayMs, ct).ConfigureAwait(false);

                using (HttpRequestMessage pollReq = new HttpRequestMessage(HttpMethod.Get, taskUrl))
                {
                    pollReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    using (HttpResponseMessage pollResp = await client.SendAsync(pollReq, ct).ConfigureAwait(false))
                    {
                        string pollBody = await ReadBodySafeAsync(pollResp).ConfigureAwait(false);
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

            bool wantBlueprint = request.Brief == null || request.Brief.AttachDielineBlueprintAsRef;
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
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
            using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode)
                    return null;
                byte[] bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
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

        private static async Task<string> ReadBodySafeAsync(HttpResponseMessage resp)
        {
            if (resp == null || resp.Content == null)
                return "";
            try
            {
                return await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            catch
            {
                return "";
            }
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
                    Dictionary<string, object> errObj = GetDict(root, "error");
                    if (errObj != null)
                    {
                        string m = GetString(errObj, "message");
                        if (!string.IsNullOrWhiteSpace(m)) return m;
                    }
                    string topMsg = GetString(root, "message");
                    if (!string.IsNullOrWhiteSpace(topMsg)) return topMsg;
                    string detail = GetString(root, "detail");
                    if (!string.IsNullOrWhiteSpace(detail)) return detail;
                }
            }
            catch
            {
            }
            return Truncate(body.Trim(), 240);
        }

        private static string FormatFriendlyHttpError(string providerLabel, HttpStatusCode status, string body, string apiKey)
        {
            int code = (int)status;
            string detail = RedactSecrets(ExtractProviderErrorMessage(body), apiKey);
            string suffix = string.IsNullOrWhiteSpace(detail) ? "" : (" — " + Truncate(detail, 220));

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
