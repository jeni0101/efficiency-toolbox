using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace Toolbox.PackagingDesign
{
    public enum PackagingGenerationMode
    {
        FlatDielineArtwork = 0,
        Studio3DMockup = 1
    }

    public enum ReferenceImageRole
    {
        ProductPhoto = 0,
        BrandLogo = 1,
        StyleReference = 2,
        DielineBlueprint = 3
    }

    public enum ImageApiProtocol
    {
        GeminiNative = 0,
        OpenAiCompat = 1,
        DoubaoSeedream = 2,
        DashScopeWanx = 3,
        OpenAiChatImage = 4
    }

    public enum PackagingPipelineStage
    {
        NotStarted = 0,
        AnalyzingBrief = 1,
        RetouchingProduct = 2,
        GeneratingFlatBitmap = 3,
        OptimizingAndOutlining = 4,
        Completed = 5
    }

    public static class PackagingDesignAgentKeys
    {
        public const string ColorCraft = "color_craft";
        public const string LayoutGrid = "layout_grid";
        public const string Typography = "typography";
        public const string GraphicsIcons = "graphics_icons";
        public const string ComplianceSpec = "compliance_spec";

        public static readonly string[] AllKeys = new string[]
        {
            ColorCraft,
            LayoutGrid,
            Typography,
            GraphicsIcons,
            ComplianceSpec
        };

        public static string NormalizeKey(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";
            string s = raw.Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "");
            if (s == ColorCraft || s == "color" || s == "material" || s == "colorcraft" || s == "配色" || s == "配色材质" || s == "配色材质师")
                return ColorCraft;
            if (s == LayoutGrid || s == "layout" || s == "grid" || s == "layoutgrid" || s == "构图" || s == "版式" || s == "版式构图" || s == "版式构图师")
                return LayoutGrid;
            if (s == Typography || s == "type" || s == "font" || s == "typo" || s == "排版" || s == "字体" || s == "字体排版" || s == "字体排版师")
                return Typography;
            if (s == GraphicsIcons || s == "graphics" || s == "icons" || s == "visual" || s == "graphicsicons" || s == "视觉" || s == "图形" || s == "图标" || s == "图形图标" || s == "图形与图标师")
                return GraphicsIcons;
            if (s == ComplianceSpec || s == "compliance" || s == "spec" || s == "prepress" || s == "compliancespec" || s == "规范" || s == "工艺" || s == "印前" || s == "印前规范" || s == "合规规范师")
                return ComplianceSpec;
            return "";
        }
    }

    public sealed class PackagingDesignAgentInfo
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string CursorLabel { get; set; }
        public string Summary { get; set; }
        public string AccentColorHex { get; set; }

        public PackagingDesignAgentInfo()
        {
            Key = "";
            DisplayName = "";
            CursorLabel = "";
            Summary = "";
            AccentColorHex = "#2563EB";
        }
    }

    public sealed class LayoutTemplatePreset
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string Tag { get; set; }
        public string Description { get; set; }
        public string RecommendedStyleKey { get; set; }
        public string PromptDirectionZh { get; set; }
        public string PromptDirectionEn { get; set; }

        public LayoutTemplatePreset()
        {
            Key = "swiss_flagship";
            DisplayName = "极简瑞士旗舰";
            Tag = "Apple/B&O";
            Description = "";
            RecommendedStyleKey = "tech_white";
            PromptDirectionZh = "";
            PromptDirectionEn = "";
        }
    }

    public sealed class ProductCategoryPreset
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string ShortChipLabel { get; set; }
        public string[] Aliases { get; set; }
        public string DefaultBrandName { get; set; }
        public string DefaultProductName { get; set; }
        public string DefaultModelCode { get; set; }
        public string DefaultTagline { get; set; }
        public string DefaultSellingPoints { get; set; }
        public string DefaultSpecSummary { get; set; }
        public string DefaultStyleKey { get; set; }
        public string DefaultLayoutTemplateKey { get; set; }
        public string DefaultPrimaryColorHex { get; set; }
        public string DefaultAccentColorHex { get; set; }
        public bool DefaultIncludeComplianceIcons { get; set; }
        public string[] DefaultCertificationIds { get; set; }
        public string LayoutHint { get; set; }
        public string PromptKeywordsZh { get; set; }
        public string PromptKeywordsEn { get; set; }

        public ProductCategoryPreset()
        {
            Key = "custom";
            DisplayName = "通用数码 / 自定义";
            ShortChipLabel = "自定义";
            Aliases = new string[0];
            DefaultBrandName = "";
            DefaultProductName = "";
            DefaultModelCode = "";
            DefaultTagline = "";
            DefaultSellingPoints = "";
            DefaultSpecSummary = "";
            DefaultStyleKey = "tech_white";
            DefaultLayoutTemplateKey = "swiss_flagship";
            DefaultPrimaryColorHex = "#F5F7FA";
            DefaultAccentColorHex = "#2563EB";
            DefaultIncludeComplianceIcons = true;
            DefaultCertificationIds = new string[] { "ce", "fcc", "rohs", "recycle" };
            LayoutHint = "";
            PromptKeywordsZh = "";
            PromptKeywordsEn = "";
        }
    }

    public sealed class VisualStylePreset
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public string PrimaryColorHex { get; set; }
        public string SecondaryColorHex { get; set; }
        public string AccentColorHex { get; set; }
        public string TextPrimaryHex { get; set; }
        public string TextMutedHex { get; set; }
        public bool IsDarkCanvas { get; set; }
        public string FinishDescription { get; set; }
        public string PromptStyleZh { get; set; }
        public string PromptStyleEn { get; set; }

        public VisualStylePreset()
        {
            Key = "tech_white";
            DisplayName = "极简科技白";
            Description = "";
            PrimaryColorHex = "#F5F7FA";
            SecondaryColorHex = "#E5EAF1";
            AccentColorHex = "#2563EB";
            TextPrimaryHex = "#111827";
            TextMutedHex = "#5A6577";
            IsDarkCanvas = false;
            FinishDescription = "";
            PromptStyleZh = "";
            PromptStyleEn = "";
        }
    }

    public sealed class RenderAnglePreset
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string ShortLabel { get; set; }
        public string PromptAngleZh { get; set; }
        public string PromptAngleEn { get; set; }

        public RenderAnglePreset()
        {
            Key = "angle_45";
            DisplayName = "45° 经典立体棚拍";
            ShortLabel = "45° 立体棚拍";
            PromptAngleZh = "";
            PromptAngleEn = "";
        }
    }

    public static class PackagingPresets
    {
        public const string PromptDrivenKey = "prompt_driven";

        public static bool IsPromptDriven(string key)
        {
            return string.IsNullOrWhiteSpace(key)
                || string.Equals(key.Trim(), PromptDrivenKey, StringComparison.OrdinalIgnoreCase);
        }

        public static readonly PackagingDesignAgentInfo[] DesignAgents = new PackagingDesignAgentInfo[]
        {
            new PackagingDesignAgentInfo
            {
                Key = PackagingDesignAgentKeys.ColorCraft,
                DisplayName = "配色材质",
                CursorLabel = "配色",
                Summary = "60/30/10 印前克制配色、跨面色带、特种纸微颗粒与实拍光影融合",
                AccentColorHex = "#E11D48"
            },
            new PackagingDesignAgentInfo
            {
                Key = PackagingDesignAgentKeys.LayoutGrid,
                DisplayName = "版式构图",
                CursorLabel = "构图",
                Summary = "360° 跨折痕基准线、35%–48% 呼吸留白、实拍自动抠底与多子盒联动",
                AccentColorHex = "#2563EB"
            },
            new PackagingDesignAgentInfo
            {
                Key = PackagingDesignAgentKeys.Typography,
                DisplayName = "字体排版",
                CursorLabel = "排版",
                Summary = "主产品名第一视觉层级、规范 SI 单位、无语义断字与纯细线参数表",
                AccentColorHex = "#0D9488"
            },
            new PackagingDesignAgentInfo
            {
                Key = PackagingDesignAgentKeys.GraphicsIcons,
                DisplayName = "图形图标",
                CursorLabel = "视觉",
                Summary = "12 枚 1.5px 几何卖点微图标、建筑细线/暗纹水印与画册标贴（零假矢量产品）",
                AccentColorHex = "#7C3AED"
            },
            new PackagingDesignAgentInfo
            {
                Key = PackagingDesignAgentKeys.ComplianceSpec,
                DisplayName = "印前规范",
                CursorLabel = "规范",
                Summary = "6%–8% 折痕安全边距、零调试标签、底部矢量认证栏与 ISO 静区 EAN-13 条码",
                AccentColorHex = "#D97706"
            }
        };

        public static PackagingDesignAgentInfo GetDesignAgent(string key)
        {
            string norm = PackagingDesignAgentKeys.NormalizeKey(key);
            if (string.IsNullOrEmpty(norm))
                return null;
            for (int i = 0; i < DesignAgents.Length; i++)
            {
                if (string.Equals(DesignAgents[i].Key, norm, StringComparison.OrdinalIgnoreCase))
                    return DesignAgents[i];
            }
            return null;
        }

        public static readonly string[] AspectRatios = new string[]
        {
            "1:1",
            "4:3",
            "3:4",
            "16:9",
            "3:2",
            "自动匹配刀线"
        };

        public static readonly string[] OutputSizes = new string[]
        {
            "1024x1024",
            "1536x1024",
            "1024x1536",
            "2048x2048"
        };

        public static readonly LayoutTemplatePreset[] LayoutTemplates = new LayoutTemplatePreset[]
        {
            new LayoutTemplatePreset
            {
                Key = PromptDrivenKey,
                DisplayName = "跟随提示词（自由）",
                Tag = "推荐",
                Description = "不套用固定版式框架，完全由你的设计提示词自由决定构图、色彩与创意风格",
                RecommendedStyleKey = PromptDrivenKey,
                PromptDirectionZh = "完全跟随用户提示词自由构图，不做僵化版式限制",
                PromptDirectionEn = "Freely guided by the user's creative prompt without rigid preset layout constraints"
            },
            new LayoutTemplatePreset
            {
                Key = "neo_chinese_luxury",
                DisplayName = "新中式轻奢礼盒",
                Tag = "站酷/宋韵",
                Description = "宣纸特种纸留白配 50% 居中圆月/山水主视觉、香槟金双细线回纹角标与多格母子盒联动编号",
                RecommendedStyleKey = "fresh_guochao",
                PromptDirectionZh = "新中式轻奢节庆/茶礼获奖版式（Pentawards 金奖 / 站酷精选宋韵美学）：宣纸米白特种纸 60% 主底配 30% 黛青/靛蓝大占比圆月或远山主视觉（占面高 48%–56%）、10% 香槟哑金双细线框与回纹角标、朱砂微印章与宋韵衬线大标题；母子多格礼盒中每只子盒配递进月相/纹样徽章与 01–06 编号封签",
                PromptDirectionEn = "Award-winning Neo-Chinese luxury gift box system (Pentawards Gold / Song Dynasty editorial aesthetic): tactile rice-paper ground (60%) with commanding 48–56% centered celestial moon or layered ink-wash mountain centerpiece in deep indigo (30%), refined champagne-gold double-hairline frame with Song lattice corner brackets and tiny vermilion seal (10%), classical serif headline + wide-tracked English subtitle, sequential numbered sub-boxes"
            },
            new LayoutTemplatePreset
            {
                Key = "swiss_flagship",
                DisplayName = "极简瑞士旗舰",
                Tag = "Apple/B&O",
                Description = "大面积纯净呼吸留白、0.5pt 精密网格与 55%+ 居中产品主视觉，呈现旗舰级克制工业美学",
                RecommendedStyleKey = "tech_white",
                PromptDirectionZh = "极简瑞士旗舰工业版式（Apple / Bang & Olufsen / Nothing 国际标杆）：至少 40% 纯净陶瓷白/冷灰呼吸留白，0.5pt 精密工程细线与微点阵坐标，中央 54%–62% 高光精修产品主视觉配柔光接触阴影，3.5:1 清晰无衬线层级与 01/02/03 编号规格表",
                PromptDirectionEn = "Flagship Swiss International Typographic Style (Apple / B&O / Nothing benchmark): generous 40%+ negative space on matte ceramic white, crisp 0.5pt precision hairlines and subtle micro dot-matrix, commanding 54–62% centered product hero with soft studio contact shadow, sharp 3.5:1 grotesque hierarchy and clean modular back spec matrix"
            },
            new LayoutTemplatePreset
            {
                Key = "cyber_esports",
                DisplayName = "暗黑电竞机能",
                Tag = "Razer/电竞",
                Description = "深曜石哑黑碳纤肌理叠加 24° 锐利几何斜切、聚光轮廓光晕与精密战术 HUD 角标",
                RecommendedStyleKey = "gaming_dark",
                PromptDirectionZh = "暗黑电竞机能外设版式（Razer / Logitech G / Finalmouse 旗舰美学）：深曜石哑光黑卡配微碳纤点阵底纹、24° 激光斜切几何分区、产品主体后方 52%–60% 体积霓虹轮廓光晕、战术十字角标与等宽性能数据条（DPI/Hz/续航）",
                PromptDirectionEn = "Stealth esports peripheral architecture (Razer / Logitech G / Finalmouse standard): matte obsidian cardstock with micro-carbon dot pattern, sharp 24-degree laser-cut geometric slash, luminous 52–60% radial rim halo behind dark hardware silhouette, crisp tactical HUD corner ticks and condensed tabular performance spec strip"
            },
            new LayoutTemplatePreset
            {
                Key = "editorial_beauty",
                DisplayName = "轻奢杂志香氛",
                Tag = "Aesop/观夏",
                Description = "博物馆级居中海报标贴、温润砂岩棉纸肌理与极细建筑拱门植物线稿，高级克制留白",
                RecommendedStyleKey = "matte_luxury",
                PromptDirectionZh = "轻奢杂志香氛与美妆版式（Aesop / Byredo / 观夏 To Summer 审美）：温润砂岩棉白或哑墨特种纸、居中 68%×72% 极细双线海报标贴、0.8pt 建筑拱门与细腻植物/器物线稿（占面 48%–56%）、宽字距双语编目排版与批次编号",
                PromptDirectionEn = "Editorial boutique beauty & fragrance layout (Aesop / Byredo / To Summer inspiration): uncoated cotton sandstone paper, museum-grade centered poster label card (68% x 72%) with fine 0.8pt double hairline rule, delicate architectural arch & continuous botanical line-art (48–56% scale), wide-tracked bilingual catalog typography and batch stamp"
            },
            new LayoutTemplatePreset
            {
                Key = "bauhaus_pop",
                DisplayName = "潮玩几何撞色",
                Tag = "Pentawards",
                Description = "60/30/10 包豪斯大胆几何色块跨面延展、大字号堆叠标题与高辨识圆形风味印章",
                RecommendedStyleKey = "vibrant_pop",
                PromptDirectionZh = "包豪斯几何撞色潮流版式（Pentawards 食品/精品咖啡/潮玩标杆）：暖奶油主底配柿红与克莱因蓝 60/30/10 强张力几何色块（半圆拱门与色带自然延伸至侧面）、紧行距大字号展示标题、醒目圆形风味/限定徽章与产地风味标签",
                PromptDirectionEn = "Bold Bauhaus geometric color-blocking system (Pentawards Food & Specialty Coffee standard): warm cream base with interlocking vermilion and cobalt 60/30/10 geometric arches and stripes wrapping seamlessly onto side panels, massive stacked Swiss display type, oversized circular edition stamp and crisp tasting-note pills"
            },
            new LayoutTemplatePreset
            {
                Key = "craft_organic",
                DisplayName = "自然环保手造",
                Tag = "MUJI/环保",
                Description = "原浆再生牛皮纤维肌理、单/双色深炭大豆油墨工程线框与工坊朱印，强调可持续触感",
                RecommendedStyleKey = "kraft_eco",
                PromptDirectionZh = "自然环保手造可持续版式（MUJI / 环保再生纸浆标杆）：可见真实纤维的未漂白原浆牛皮卡纸、克制 1–2 色深炭大豆油墨双线工程标贴、50% 清晰单线产品/植物示意图、工坊朱红印章与醒目 FSC/环保可回收标识区",
                PromptDirectionEn = "Natural sustainable artisan kraft layout (MUJI / eco-pulp benchmark): raw unbleached recycled kraft board with authentic visible organic fibers, restrained 1-to-2 ink deep charcoal soy-ink engineering stamp grid, clean 50% minimalist technical line emblem, subtle artisan red seal and prominent FSC/recycling certification strip"
            }
        };

        public static readonly VisualStylePreset[] VisualStyles = new VisualStylePreset[]
        {
            new VisualStylePreset
            {
                Key = PromptDrivenKey,
                DisplayName = "跟随提示词（自由）",
                Description = "不锁死固定配色与视觉套路，由提示词自然决定色调、材质肌理与氛围",
                PrimaryColorHex = "#F5F7FA",
                SecondaryColorHex = "#E8EDF4",
                AccentColorHex = "#2563EB",
                TextPrimaryHex = "#111827",
                TextMutedHex = "#5A6577",
                IsDarkCanvas = false,
                FinishDescription = "跟随提示词自由发挥纸张材质与印刷工艺",
                PromptStyleZh = "",
                PromptStyleEn = ""
            },
            new VisualStylePreset
            {
                Key = "tech_white",
                DisplayName = "极简科技白",
                Description = "高洁净哑白底色、克制排版与局部精巧科技蓝强调色，适合消费电子旗舰款",
                PrimaryColorHex = "#F5F7FA",
                SecondaryColorHex = "#E7EDF5",
                AccentColorHex = "#2563EB",
                TextPrimaryHex = "#111827",
                TextMutedHex = "#5A6577",
                IsDarkCanvas = false,
                FinishDescription = "哑光触感覆膜 + 产品主图局部亮UV + 品牌标识微凸压印",
                PromptStyleZh = "极简消费电子旗舰白盒风格，大面积留白与克制几何网格，高精度无衬线排版，局部亮UV与微凸烫银工艺质感",
                PromptStyleEn = "Apple-inspired minimalist flagship tech white packaging, clean architectural grid, generous whitespace, crisp sans-serif typography, soft matte lamination with subtle spot UV and silver foil accents"
            },
            new VisualStylePreset
            {
                Key = "gaming_dark",
                DisplayName = "暗黑电竞光效",
                Description = "深曜石碳黑底搭配锐利机甲斜切线与霓虹赛博强调光效，适合电竞外设",
                PrimaryColorHex = "#121622",
                SecondaryColorHex = "#1D2436",
                AccentColorHex = "#00E5FF",
                TextPrimaryHex = "#F3F7FF",
                TextMutedHex = "#9AA8C2",
                IsDarkCanvas = true,
                FinishDescription = "黑卡哑膜 + 局部镭射UV + 荧光青/电光紫锐利流光装饰线",
                PromptStyleZh = "暗黑硬核电竞外设包装风格，哑光深黑碳纤质感底色，锐利斜切几何光带与霓虹青/电光氛围光效，强视觉冲击力",
                PromptStyleEn = "Dark obsidian esports gaming peripheral packaging, stealth matte carbon-black background, sharp geometric slash lines, luminous cyan/electric neon accent lighting, high-contrast metallic sheen"
            },
            new VisualStylePreset
            {
                Key = "matte_luxury",
                DisplayName = "质感哑光轻奢",
                Description = "深石墨灰/黛墨底配香槟金细线框与高级留白，凸显精装礼盒质感",
                PrimaryColorHex = "#1E1D22",
                SecondaryColorHex = "#2B2930",
                AccentColorHex = "#C8A464",
                TextPrimaryHex = "#F6F1E7",
                TextMutedHex = "#B3A897",
                IsDarkCanvas = true,
                FinishDescription = "特种触感纸 + 香槟金热烫印 + 精细盲压暗纹",
                PromptStyleZh = "轻奢精装礼盒质感，哑光石墨黑/炭褐特种纸肌理，香槟金细线几何框与烫金LOGO，克制优雅的高级感",
                PromptStyleEn = "Premium matte luxury gift box aesthetic, tactile charcoal specialty paper finish, fine champagne-gold foil hairline borders and embossed branding, refined editorial typography"
            },
            new VisualStylePreset
            {
                Key = "vibrant_pop",
                DisplayName = "活力潮玩撞色",
                Description = "高饱和度潮流撞色块与大胆图形标签，适合年轻化数码潮品与联名款",
                PrimaryColorHex = "#FFF6EC",
                SecondaryColorHex = "#FFE3CC",
                AccentColorHex = "#FF4D2D",
                TextPrimaryHex = "#1A191F",
                TextMutedHex = "#625C68",
                IsDarkCanvas = false,
                FinishDescription = "专色高饱和印刷 + 撞色几何色块 + 立体手感UV贴标",
                PromptStyleZh = "年轻活力潮流撞色包装风格，明快暖白与电光橙/钴蓝撞色色块，醒目粗体展示排版与潮玩图形徽章",
                PromptStyleEn = "Vibrant contemporary pop color-block packaging design, energetic warm-ivory base with bold vermilion-orange geometric color blocks, punchy modern display typography, trendy studio finish"
            },
            new VisualStylePreset
            {
                Key = "kraft_eco",
                DisplayName = "环保牛皮工业风",
                Description = "原色牛皮纸肌理配深炭墨印刷与规格工程标签，强调可持续与实用主义",
                PrimaryColorHex = "#D8B994",
                SecondaryColorHex = "#C9A57B",
                AccentColorHex = "#2B2622",
                TextPrimaryHex = "#231E1A",
                TextMutedHex = "#5A4E43",
                IsDarkCanvas = false,
                FinishDescription = "原浆环保牛皮卡纸 + 单/双色环保大豆油墨印刷 + 工业规格标签排版",
                PromptStyleZh = "环保原浆牛皮纸工业设计风格，真实牛皮纸纤维肌理，深炭黑与工程朱红印章式排版，清晰线性图标与规格表格",
                PromptStyleEn = "Eco-friendly natural kraft paperboard industrial packaging, visible organic recycled paper fibers, crisp dark charcoal soy-ink technical grid typography and minimalist engineering icons"
            },
            new VisualStylePreset
            {
                Key = "fresh_guochao",
                DisplayName = "清新自然国潮",
                Description = "温润青瓷/米宣底色结合雅致东方线条构图与现代极简字体",
                PrimaryColorHex = "#F2F5F0",
                SecondaryColorHex = "#E1EBE2",
                AccentColorHex = "#2A7B64",
                TextPrimaryHex = "#1B2E28",
                TextMutedHex = "#556E65",
                IsDarkCanvas = false,
                FinishDescription = "雅致棉纹特种纸 + 黛青/竹绿专色印刷 + 局部烫金印章",
                PromptStyleZh = "现代清新自然新中式国潮包装，温润宣白与青瓷竹绿配色，精致东方山水/云纹极简线稿，当代高雅留白排版",
                PromptStyleEn = "Modern refined neo-Chinese botanical packaging, soft celadon-sage and warm rice-paper tones, delicate contemporary oriental line motifs, balanced editorial layout with subtle gold seal accent"
            }
        };

        public static readonly RenderAnglePreset[] RenderAngles = new RenderAnglePreset[]
        {
            new RenderAnglePreset
            {
                Key = "angle_45",
                DisplayName = "45° 经典立体棚拍",
                ShortLabel = "45° 立体棚拍",
                PromptAngleZh = "45度经典商业棚拍三视图透视，同时清晰呈现包装盒正面主视觉、侧面卖点与顶面结构，柔和渐变摄影棚背景与真实底部投影",
                PromptAngleEn = "Classic 45-degree isometric 3/4 commercial studio product photography angle clearly showcasing front hero face, side panel and top lid simultaneously, clean seamless studio sweep background with realistic soft contact shadow"
            },
            new RenderAnglePreset
            {
                Key = "front_hero",
                DisplayName = "正面主视觉棚拍",
                ShortLabel = "正面棚拍",
                PromptAngleZh = "正面平视电商主图棚拍构图，正对包装盒主展示面，比例端正无畸变，微弱侧面立体厚度可见，干净柔光影棚布光",
                PromptAngleEn = "Front-facing straight-on hero studio product shot centered on the primary display face with subtle three-dimensional edge depth, crisp softbox rim lighting, commercial e-commerce key visual"
            },
            new RenderAnglePreset
            {
                Key = "open_box",
                DisplayName = "开盒/内托展示",
                ShortLabel = "开盒展示",
                PromptAngleZh = "精致开盒展示视角，盒盖半开或并排摆放，露出内部精准吸塑/EVA海绵内托与实物产品，呈现完整开箱仪式感",
                PromptAngleEn = "Premium unboxing reveal shot with the packaging lid neatly opened or placed beside the base, showcasing the precision-molded inner tray cradling the product inside, luxurious commercial unboxing photography"
            },
            new RenderAnglePreset
            {
                Key = "desk_scene",
                DisplayName = "桌面场景氛围图",
                ShortLabel = "场景氛围",
                PromptAngleZh = "真实高端生活方式桌面陈列氛围图，包装盒与产品主体自然置放于浅灰石材或胡桃木桌面上，电影感自然侧光与柔和景深虚化",
                PromptAngleEn = "Editorial lifestyle desk scene photography placing the packaging box naturally alongside the product on a refined minimalist stone or walnut desk surface, warm directional natural window light, subtle shallow depth of field"
            }
        };

        public static readonly ProductCategoryPreset[] Categories = new ProductCategoryPreset[]
        {
            new ProductCategoryPreset
            {
                Key = "earbuds",
                DisplayName = "蓝牙耳机",
                ShortChipLabel = "蓝牙耳机",
                Aliases = new string[] { "耳机", "TWS", "头戴耳机", "无线耳机", "降噪耳机", "earphone", "headphone" },
                DefaultBrandName = "AEROAUDIO",
                DefaultProductName = "AirPulse Pro",
                DefaultModelCode = "AP-520",
                DefaultTagline = "48dB 旗舰自适应降噪 · 空间音频真无线耳机",
                DefaultSellingPoints = "48dB 混合主动降噪\nHi-Res 金标无损音质\n蓝牙 5.4 双设备瞬连\n38 小时复合超长续航",
                DefaultSpecSummary = "型号：AP-520 | 蓝牙：BT 5.4 | 驱动：12mm 镀钛动圈 | 接口：USB-C | 续航：38h",
                DefaultStyleKey = "tech_white",
                DefaultLayoutTemplateKey = "swiss_flagship",
                DefaultPrimaryColorHex = "#F5F7FA",
                DefaultAccentColorHex = "#2563EB",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "ce", "fcc", "rohs", "weee", "bluetooth" },
                LayoutHint = "正面采用瑞士极简网格大留白：左上克制品牌标、居中悬浮精修充电仓与双耳、左下利落型号与标语；背面双栏参数表配标准合规认证与条码。",
                PromptKeywordsZh = "蓝牙耳机 / TWS 无线降噪耳机消费电子旗舰彩盒，精密声学工业设计语言",
                PromptKeywordsEn = "True Wireless Stereo (TWS) ANC Bluetooth earbuds flagship consumer electronics retail box, precision acoustic industrial branding"
            },
            new ProductCategoryPreset
            {
                Key = "mouse",
                DisplayName = "鼠标",
                ShortChipLabel = "鼠标",
                Aliases = new string[] { "电竞鼠标", "无线鼠标", "办公鼠标", "游戏鼠标", "gaming mouse" },
                DefaultBrandName = "VORTEXGEAR",
                DefaultProductName = "ShadowStrike X1",
                DefaultModelCode = "VS-X1 PRO",
                DefaultTagline = "49g 超轻量化 · 原生 8K 无线电竞鼠标",
                DefaultSellingPoints = "49g 无孔超轻机身\nPAW3950 旗舰传感器\n原生 8KHz 无线低延迟\n90 小时三模持久续航",
                DefaultSpecSummary = "型号：VS-X1 PRO | 传感器：PAW3950 (30000 DPI) | 连接：2.4G/BT/有线 | 重量：49g",
                DefaultStyleKey = "gaming_dark",
                DefaultLayoutTemplateKey = "cyber_esports",
                DefaultPrimaryColorHex = "#121622",
                DefaultAccentColorHex = "#00E5FF",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "ce", "fcc", "rohs", "weee", "bluetooth" },
                LayoutHint = "正面暗黑哑光底配克制光环聚光与流线鼠标主视觉，利落 49g / 8K 参数徽章；侧面垂直型号与卖点；背面网格参数矩阵与认证条码区。",
                PromptKeywordsZh = "超轻量化无线电竞鼠标旗舰包装盒，高辨识硬件轮廓与精密性能指标排版",
                PromptKeywordsEn = "Ultralight wireless esports gaming mouse flagship retail box, sculpted hardware silhouette, crisp performance spec badges"
            },
            new ProductCategoryPreset
            {
                Key = "keyboard",
                DisplayName = "键盘",
                ShortChipLabel = "键盘",
                Aliases = new string[] { "机械键盘", "无线键盘", "客制化键盘", "电竞键盘", "mechanical keyboard" },
                DefaultBrandName = "KEYCRAFT",
                DefaultProductName = "K75 Pro",
                DefaultModelCode = "KC-K75P",
                DefaultTagline = "75% CNC 铝坨坨 · Gasket 三模客制化机械键盘",
                DefaultSellingPoints = "CNC 阳极氧化铝合金机身\n五层消音 Gasket 软弹结构\n全键热插拔 · 三模无线\n8000mAh 超长续航 RGB",
                DefaultSpecSummary = "型号：KC-K75P | 配列：82键 75% | 连接：有线/2.4G/BT5.3 | 电池：8000mAh | 接口：USB-C",
                DefaultStyleKey = "gaming_dark",
                DefaultLayoutTemplateKey = "cyber_esports",
                DefaultPrimaryColorHex = "#171B26",
                DefaultAccentColorHex = "#7C5CFF",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "ce", "fcc", "rohs", "weee", "bluetooth" },
                LayoutHint = "横版宽幅正面完整呈现键盘极简俯视/微斜轮廓，搭配工业点阵编号标引与 75% 配列字标；侧面标注轴体规格；背面清晰参数表与认证条码。",
                PromptKeywordsZh = "客制化 Gasket 机械键盘长条形精品包装盒，精准工业点阵与键帽视觉语言",
                PromptKeywordsEn = "Custom CNC Gasket mechanical wireless keyboard wide retail box, refined industrial grid typography and keycap showcase"
            },
            new ProductCategoryPreset
            {
                Key = "powerbank",
                DisplayName = "充电宝 / 充电器",
                ShortChipLabel = "充电器",
                Aliases = new string[] { "充电宝", "移动电源", "氮化镓", "快充头", "充电器", "GaN", "charger" },
                DefaultBrandName = "VOLTCORE",
                DefaultProductName = "GaN Prime 100W",
                DefaultModelCode = "VC-100G",
                DefaultTagline = "20000mAh 双向 100W · 氮化镓笔电疾速快充",
                DefaultSellingPoints = "单口 100W PD3.1 闪充\n20000mAh 符合民航标准\nTFT 智显实时功率\n九重温控安全防护",
                DefaultSpecSummary = "型号：VC-100G | 额定能量：74Wh | USB-C1：100W Max | 协议：PD3.1/PPS/QC4+",
                DefaultStyleKey = "tech_white",
                DefaultLayoutTemplateKey = "swiss_flagship",
                DefaultPrimaryColorHex = "#F3F6FA",
                DefaultAccentColorHex = "#0EA5E9",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "ccc", "ce", "fcc", "rohs", "weee", "usbc" },
                LayoutHint = "现代机能版式：正面突出 100W 醒目数字主标与金属质感机身，底部紧凑快充胶囊；背面含完整电芯参数表、3C/CE 合规图标与条码。",
                PromptKeywordsZh = "100W 氮化镓快充头 / 移动电源消费电子包装盒，清晰功率数字排版与安全科技感",
                PromptKeywordsEn = "100W GaN fast charger / power bank consumer electronics packaging box, bold wattage badge typography, clean certified tech layout"
            },
            new ProductCategoryPreset
            {
                Key = "wearable",
                DisplayName = "智能穿戴",
                ShortChipLabel = "穿戴",
                Aliases = new string[] { "智能手表", "手表", "手环", "运动手表", "smartwatch", "watch" },
                DefaultBrandName = "CHRONOFIT",
                DefaultProductName = "PulseWatch Ultra",
                DefaultModelCode = "CW-U2",
                DefaultTagline = "钛金属表壳 · 双频五星 GPS · 14 天超长续航",
                DefaultSellingPoints = "1.43\" 蓝宝石高亮 AMOLED\n全天候心率血氧科学监测\n双频 L1+L5 独立 GPS\n5ATM 专业防水 14 天续航",
                DefaultSpecSummary = "型号：CW-U2 | 屏幕：1.43\" AMOLED | 防水：5ATM | 连接：BT 5.3 + 双频 GPS",
                DefaultStyleKey = "matte_luxury",
                DefaultLayoutTemplateKey = "editorial_beauty",
                DefaultPrimaryColorHex = "#1E1D22",
                DefaultAccentColorHex = "#C8A464",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "ce", "fcc", "rohs", "weee", "bluetooth" },
                LayoutHint = "轻奢精装表盒版式：正面深炭底双细金框、居中高亮表盘主视觉、宽字距品牌标；背面优雅参数清单与精密合规标识。",
                PromptKeywordsZh = "钛金属智能手表高端极简礼盒包装，腕表级光影特写与克制轻奢版面",
                PromptKeywordsEn = "Titanium smartwatch luxury minimal box packaging, precision timepiece dial hero shot, refined tactile matte editorial finish"
            },
            new ProductCategoryPreset
            {
                Key = "beauty",
                DisplayName = "美妆个护 / 礼盒",
                ShortChipLabel = "美妆",
                Aliases = new string[] { "美妆", "护肤", "化妆品", "香水", "礼盒", "个护", "cosmetics", "skincare" },
                DefaultBrandName = "LUMINA",
                DefaultProductName = "鎏光植萃修护精华",
                DefaultModelCode = "LB-088",
                DefaultTagline = "三重天然植萃精粹 · 轻盈沁润修护屏障",
                DefaultSellingPoints = "多重高纯天然植萃活性\n水感微囊质地一抹吸收\n无酒精无香精敏感肌友好\nFSC 环保精装触感礼盒",
                DefaultSpecSummary = "净含量：50mL / 1.69 fl.oz | 保质期：36 个月 | 肤质：多种肤质适用",
                DefaultStyleKey = "matte_luxury",
                DefaultLayoutTemplateKey = "editorial_beauty",
                DefaultPrimaryColorHex = "#F7F2EC",
                DefaultAccentColorHex = "#B88B58",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "recycle", "fsc", "keep_dry" },
                LayoutHint = "高端化妆品编辑式居中版面，细金线礼盒边框与大留白，优雅排布品牌与净含量；背面排版成分说明、环保 FSC 标志与条码。",
                PromptKeywordsZh = "高端美妆护肤品精装礼盒包装设计，特种触感纸、克制编辑留白与精致烫金排版",
                PromptKeywordsEn = "Luxury cosmetics skincare gift box packaging design, tactile specialty paper, editorial fine typography, delicate champagne gold foil accents"
            },
            new ProductCategoryPreset
            {
                Key = "food",
                DisplayName = "食品茶饮",
                ShortChipLabel = "食品",
                Aliases = new string[] { "食品", "茶叶", "茶饮", "咖啡", "零食", "糕点", "tea", "coffee", "snack" },
                DefaultBrandName = "山岚茶事",
                DefaultProductName = "明前高山云雾龙井",
                DefaultModelCode = "SL-T108",
                DefaultTagline = "800m 生态茶园 · 传统古法手工炒制",
                DefaultSellingPoints = "明前早春嫩芽鲜爽甘醇\n充氮独立锁鲜小泡袋\n原产地直采农残零检出\n东方雅致环保茶礼盒",
                DefaultSpecSummary = "净含量：150g（5g×30泡） | 配料：新鲜绿茶芽叶 | 储藏：阴凉干燥避光 | 保质期：18 个月",
                DefaultStyleKey = "fresh_guochao",
                DefaultLayoutTemplateKey = "neo_chinese_luxury",
                DefaultPrimaryColorHex = "#F2F5F0",
                DefaultAccentColorHex = "#2A7B64",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "recycle", "fsc", "keep_dry" },
                LayoutHint = "现代东方留白构图，正面克制品牌印章、产品主视觉与净含量；背面清晰配料表、防潮环保标志与标准条码。",
                PromptKeywordsZh = "精品茶饮 / 食品礼盒包装，清新自然当代东方美学与环保纸材触感",
                PromptKeywordsEn = "Artisanal gourmet tea and food gift box packaging, fresh contemporary botanical aesthetic, refined clean typography and tactile eco paper"
            },
            new ProductCategoryPreset
            {
                Key = "custom",
                DisplayName = "通用数码 / 自定义",
                ShortChipLabel = "自定义",
                Aliases = new string[] { "通用", "数码", "自定义", "其他", "general", "custom" },
                DefaultBrandName = "STUDIO LAB",
                DefaultProductName = "DeskCore Pro",
                DefaultModelCode = "SL-100",
                DefaultTagline = "极简工业美学 · 高效桌面生产力伴侣",
                DefaultSellingPoints = "航空级 CNC 精密工艺\n即插即用全平台兼容\n低功耗静音稳定运行",
                DefaultSpecSummary = "型号：SL-100 | 材质：铝合金 + ABS | 清单：主机 ×1、USB-C 线 ×1、说明书 ×1",
                DefaultStyleKey = "tech_white",
                DefaultLayoutTemplateKey = "swiss_flagship",
                DefaultPrimaryColorHex = "#F5F7FA",
                DefaultAccentColorHex = "#2563EB",
                DefaultIncludeComplianceIcons = true,
                DefaultCertificationIds = new string[] { "ce", "fcc", "rohs", "recycle" },
                LayoutHint = "瑞士极简商业网格：正面主视觉居中、品牌型号克制对齐；背面条理化卖点、包装清单与合规条码区。",
                PromptKeywordsZh = "现代旗舰商业消费品包装盒，瑞士网格视觉层次与印刷级精工质感",
                PromptKeywordsEn = "Modern flagship commercial retail packaging box, Swiss grid visual hierarchy, print-ready graphic precision and matte studio finish"
            }
        };

        public static LayoutTemplatePreset GetLayoutTemplate(string keyOrName)
        {
            if (string.IsNullOrWhiteSpace(keyOrName))
                return LayoutTemplates[0];
            string q = keyOrName.Trim();
            if (q.IndexOf("自由", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("跟随", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(q, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return LayoutTemplates[0];
            }

            // Backward-compatible aliases for legacy template keys & natural keywords
            string low = q.ToLowerInvariant();
            if (low == "swiss_minimal" || low == "modern_tech" || low == "industrial_grid")
                q = "swiss_flagship";
            else if (low == "gaming_cyber")
                q = "cyber_esports";
            else if (low == "matte_luxury")
                q = "editorial_beauty";
            else if (low == "eco_kraft")
                q = "craft_organic";
            else if (low == "vibrant_pop" || low == "bauhaus" || q.IndexOf("包豪斯", StringComparison.OrdinalIgnoreCase) >= 0)
                q = "bauhaus_pop";
            else if (low == "neo_chinese" || low == "guochao" || q.IndexOf("新中式", StringComparison.OrdinalIgnoreCase) >= 0 || q.IndexOf("月饼", StringComparison.OrdinalIgnoreCase) >= 0 || q.IndexOf("宋韵", StringComparison.OrdinalIgnoreCase) >= 0)
                q = "neo_chinese_luxury";

            for (int i = 0; i < LayoutTemplates.Length; i++)
            {
                LayoutTemplatePreset t = LayoutTemplates[i];
                if (string.Equals(t.Key, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t.DisplayName, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t.Tag, q, StringComparison.OrdinalIgnoreCase))
                {
                    return t;
                }
            }
            for (int i = 0; i < LayoutTemplates.Length; i++)
            {
                LayoutTemplatePreset t = LayoutTemplates[i];
                if (t.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                    || q.IndexOf(t.DisplayName, StringComparison.OrdinalIgnoreCase) >= 0
                    || t.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return t;
                }
            }
            return LayoutTemplates[0];
        }

        public static ProductCategoryPreset GetCategory(string keyOrName)
        {
            if (string.IsNullOrWhiteSpace(keyOrName))
                return Categories[0];
            string q = keyOrName.Trim();
            for (int i = 0; i < Categories.Length; i++)
            {
                ProductCategoryPreset c = Categories[i];
                if (string.Equals(c.Key, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(c.DisplayName, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(c.ShortChipLabel, q, StringComparison.OrdinalIgnoreCase))
                {
                    return c;
                }
            }
            for (int i = 0; i < Categories.Length; i++)
            {
                ProductCategoryPreset c = Categories[i];
                if (c.Aliases != null)
                {
                    for (int j = 0; j < c.Aliases.Length; j++)
                    {
                        if (q.IndexOf(c.Aliases[j], StringComparison.OrdinalIgnoreCase) >= 0
                            || c.Aliases[j].IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return c;
                        }
                    }
                }
            }
            return Categories[Categories.Length - 1];
        }

        public static VisualStylePreset GetVisualStyle(string keyOrName)
        {
            if (string.IsNullOrWhiteSpace(keyOrName))
                return VisualStyles[0];
            string q = keyOrName.Trim();
            if (q.IndexOf("自由", StringComparison.OrdinalIgnoreCase) >= 0
                || q.IndexOf("跟随", StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(q, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return VisualStyles[0];
            }
            for (int i = 0; i < VisualStyles.Length; i++)
            {
                VisualStylePreset s = VisualStyles[i];
                if (string.Equals(s.Key, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(s.DisplayName, q, StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }
            for (int i = 0; i < VisualStyles.Length; i++)
            {
                VisualStylePreset s = VisualStyles[i];
                if (s.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                    || q.IndexOf(s.DisplayName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return s;
                }
            }
            return VisualStyles[0];
        }

        public static RenderAnglePreset GetRenderAngle(string keyOrName)
        {
            if (string.IsNullOrWhiteSpace(keyOrName))
                return RenderAngles[0];
            string q = keyOrName.Trim();
            for (int i = 0; i < RenderAngles.Length; i++)
            {
                RenderAnglePreset a = RenderAngles[i];
                if (string.Equals(a.Key, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.DisplayName, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.ShortLabel, q, StringComparison.OrdinalIgnoreCase))
                {
                    return a;
                }
            }
            for (int i = 0; i < RenderAngles.Length; i++)
            {
                RenderAnglePreset a = RenderAngles[i];
                if (a.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    return a;
            }
            return RenderAngles[0];
        }

        public static string ResolveSizeForAspectRatio(string aspectRatio, string requestedSize, double flatWidthMm, double flatHeightMm)
        {
            string req = (requestedSize ?? "").Trim();
            string ar = (aspectRatio ?? "").Trim();

            if (string.Equals(ar, "自动匹配刀线", StringComparison.OrdinalIgnoreCase)
                && flatWidthMm > 1.0 && flatHeightMm > 1.0)
            {
                double ratio = flatWidthMm / flatHeightMm;
                if (ratio >= 1.22)
                    return "1536x1024";
                if (ratio <= 0.82)
                    return "1024x1536";
                return "1024x1024";
            }

            if (string.Equals(ar, "4:3", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ar, "16:9", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ar, "3:2", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(req, "1024x1024", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(req))
                    return "1536x1024";
            }
            else if (string.Equals(ar, "3:4", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(req, "1024x1024", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(req))
                    return "1024x1536";
            }

            if (req.IndexOf('x') > 0 || req.IndexOf('X') > 0)
                return req.ToLowerInvariant();
            return "1024x1024";
        }
    }

    public sealed class ReferenceImageItem
    {
        public string Id { get; set; }
        public ReferenceImageRole Role { get; set; }
        public string FilePath { get; set; }
        public string Label { get; set; }
        public string MimeType { get; set; }
        public int PixelWidth { get; set; }
        public int PixelHeight { get; set; }
        public long FileSizeBytes { get; set; }

        [ScriptIgnore]
        public byte[] InlineBytes { get; set; }

        [ScriptIgnore]
        public string RoleDisplayName
        {
            get { return GetRoleDisplayName(Role); }
        }

        public ReferenceImageItem()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 10);
            Role = ReferenceImageRole.ProductPhoto;
            FilePath = "";
            Label = "";
            MimeType = "image/png";
            PixelWidth = 0;
            PixelHeight = 0;
            FileSizeBytes = 0;
        }

        public static string GetRoleDisplayName(ReferenceImageRole role)
        {
            switch (role)
            {
                case ReferenceImageRole.ProductPhoto: return "产品实拍图";
                case ReferenceImageRole.BrandLogo: return "品牌 Logo";
                case ReferenceImageRole.StyleReference: return "风格参考图";
                case ReferenceImageRole.DielineBlueprint: return "刀线结构图";
                default: return "参考图";
            }
        }

        public static string GuessMimeType(string filePath)
        {
            string ext = string.IsNullOrEmpty(filePath) ? "" : Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg") return "image/jpeg";
            if (ext == ".webp") return "image/webp";
            if (ext == ".bmp") return "image/bmp";
            if (ext == ".gif") return "image/gif";
            return "image/png";
        }

        public static bool IsSupportedImageFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return false;
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp" || ext == ".bmp";
        }

        public static ReferenceImageItem FromFile(string filePath, ReferenceImageRole role, string label = null)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("找不到参考图片文件。", filePath);

            FileInfo fi = new FileInfo(filePath);
            ReferenceImageItem item = new ReferenceImageItem();
            item.Role = role;
            item.FilePath = filePath;
            item.Label = string.IsNullOrWhiteSpace(label) ? Path.GetFileName(filePath) : label.Trim();
            item.MimeType = GuessMimeType(filePath);
            item.FileSizeBytes = fi.Length;

            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image img = Image.FromStream(fs, false, false))
                {
                    item.PixelWidth = img.Width;
                    item.PixelHeight = img.Height;
                }
            }
            catch
            {
                item.PixelWidth = 0;
                item.PixelHeight = 0;
            }

            return item;
        }

        public static ReferenceImageItem FromBytes(byte[] bytes, string mimeType, ReferenceImageRole role, string label)
        {
            if (bytes == null || bytes.Length == 0)
                throw new ArgumentException("参考图片数据不能为空。", "bytes");

            ReferenceImageItem item = new ReferenceImageItem();
            item.Role = role;
            item.FilePath = "";
            item.Label = string.IsNullOrWhiteSpace(label) ? GetRoleDisplayName(role) : label.Trim();
            item.MimeType = string.IsNullOrWhiteSpace(mimeType) ? "image/png" : mimeType.Trim();
            item.FileSizeBytes = bytes.Length;
            item.InlineBytes = new byte[bytes.Length];
            Buffer.BlockCopy(bytes, 0, item.InlineBytes, 0, bytes.Length);

            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms, false, false))
                {
                    item.PixelWidth = img.Width;
                    item.PixelHeight = img.Height;
                }
            }
            catch
            {
            }

            return item;
        }

        public byte[] LoadBytes(int maxEdgePx, out string effectiveMimeType)
        {
            effectiveMimeType = string.IsNullOrWhiteSpace(MimeType) ? "image/png" : MimeType;
            byte[] raw = null;
            if (InlineBytes != null && InlineBytes.Length > 0)
            {
                raw = InlineBytes;
            }
            else if (!string.IsNullOrWhiteSpace(FilePath) && File.Exists(FilePath))
            {
                raw = File.ReadAllBytes(FilePath);
                if (string.IsNullOrWhiteSpace(MimeType))
                    effectiveMimeType = GuessMimeType(FilePath);
            }

            if (raw == null || raw.Length == 0)
                return null;

            if (maxEdgePx <= 0 || string.Equals(effectiveMimeType, "image/webp", StringComparison.OrdinalIgnoreCase))
                return raw;

            try
            {
                using (MemoryStream ms = new MemoryStream(raw))
                using (Image src = Image.FromStream(ms))
                {
                    int maxDim = Math.Max(src.Width, src.Height);
                    if (maxDim <= maxEdgePx && !string.Equals(effectiveMimeType, "image/bmp", StringComparison.OrdinalIgnoreCase))
                        return raw;

                    double scale = maxDim > maxEdgePx ? ((double)maxEdgePx / (double)maxDim) : 1.0;
                    int tw = Math.Max(1, (int)Math.Round(src.Width * scale));
                    int th = Math.Max(1, (int)Math.Round(src.Height * scale));

                    using (Bitmap bmp = new Bitmap(tw, th, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(src, 0, 0, tw, th);
                        }
                        using (MemoryStream outMs = new MemoryStream())
                        {
                            bool keepPng = Role == ReferenceImageRole.BrandLogo
                                || Role == ReferenceImageRole.DielineBlueprint
                                || string.Equals(effectiveMimeType, "image/png", StringComparison.OrdinalIgnoreCase);
                            if (keepPng)
                            {
                                bmp.Save(outMs, ImageFormat.Png);
                                effectiveMimeType = "image/png";
                            }
                            else
                            {
                                SaveJpegWithQuality(bmp, outMs, 90L);
                                effectiveMimeType = "image/jpeg";
                            }
                            return outMs.ToArray();
                        }
                    }
                }
            }
            catch
            {
                return raw;
            }
        }

        private static void SaveJpegWithQuality(Bitmap bmp, Stream target, long quality)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            ImageCodecInfo jpegCodec = null;
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid)
                {
                    jpegCodec = codecs[i];
                    break;
                }
            }
            if (jpegCodec == null)
            {
                bmp.Save(target, ImageFormat.Jpeg);
                return;
            }
            using (EncoderParameters ep = new EncoderParameters(1))
            {
                ep.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                bmp.Save(target, jpegCodec, ep);
            }
        }

        public ReferenceImageItem Clone()
        {
            ReferenceImageItem copy = new ReferenceImageItem();
            copy.Id = Id ?? "";
            copy.Role = Role;
            copy.FilePath = FilePath ?? "";
            copy.Label = Label ?? "";
            copy.MimeType = MimeType ?? "image/png";
            copy.PixelWidth = PixelWidth;
            copy.PixelHeight = PixelHeight;
            copy.FileSizeBytes = FileSizeBytes;
            if (InlineBytes != null)
            {
                copy.InlineBytes = new byte[InlineBytes.Length];
                Buffer.BlockCopy(InlineBytes, 0, copy.InlineBytes, 0, InlineBytes.Length);
            }
            return copy;
        }
    }

    public sealed class PackagingBrief
    {
        private List<string> _selectedCertificationIds;
        private List<string> _enabledAgentKeys;

        public string CategoryKey { get; set; }
        public string StyleKey { get; set; }
        public string LayoutTemplateKey { get; set; }
        public string AngleKey { get; set; }
        public PackagingGenerationMode Mode { get; set; }
        public string BrandName { get; set; }
        public string ProductName { get; set; }
        public string ModelCode { get; set; }
        public string Tagline { get; set; }
        public string SellingPoints { get; set; }
        public string SpecSummary { get; set; }
        public string PrimaryColorHex { get; set; }
        public string AccentColorHex { get; set; }
        public bool IncludeComplianceIcons { get; set; }
        public bool AttachDielineBlueprintAsRef { get; set; }
        public bool ShowDielineOverlayInFlat { get; set; }
        public string CustomPrompt { get; set; }
        public string AspectRatio { get; set; }
        public string OutputSize { get; set; }
        public int VariantCount { get; set; }
        public string TextureMode { get; set; }
        public string LayoutDirection { get; set; }
        public bool BriefConfirmedByUser { get; set; }
        public bool ReserveCleanZonesForVectorCurves { get; set; }
        public bool OverlayTypographyOnHeroBitmap { get; set; }
        public bool EnableVectorCurveExport { get; set; }
        public bool EmbedHighResBitmapInSvg { get; set; }
        public bool IncludeBarcode { get; set; }
        public bool EnableMotifVectorization { get; set; }
        public string ProductRetouchStyle { get; set; }
        public string TargetMarket { get; set; }

        public List<string> SelectedCertificationIds
        {
            get
            {
                if (_selectedCertificationIds == null)
                    _selectedCertificationIds = new List<string>();
                return _selectedCertificationIds;
            }
            set
            {
                _selectedCertificationIds = NormalizeCertificationList(value);
            }
        }

        public List<string> EnabledAgentKeys
        {
            get
            {
                if (_enabledAgentKeys == null)
                    _enabledAgentKeys = new List<string>(PackagingDesignAgentKeys.AllKeys);
                return _enabledAgentKeys;
            }
            set
            {
                if (value == null)
                    _enabledAgentKeys = new List<string>(PackagingDesignAgentKeys.AllKeys);
                else
                    _enabledAgentKeys = NormalizeAgentKeyList(value);
            }
        }

        public PackagingBrief()
        {
            CategoryKey = "earbuds";
            StyleKey = PackagingPresets.PromptDrivenKey;
            LayoutTemplateKey = PackagingPresets.PromptDrivenKey;
            AngleKey = "angle_45";
            Mode = PackagingGenerationMode.FlatDielineArtwork;
            BrandName = "";
            ProductName = "";
            ModelCode = "";
            Tagline = "";
            SellingPoints = "";
            SpecSummary = "";
            PrimaryColorHex = "";
            AccentColorHex = "";
            IncludeComplianceIcons = true;
            _selectedCertificationIds = new List<string> { "ce", "fcc", "rohs", "weee", "bluetooth" };
            _enabledAgentKeys = new List<string>(PackagingDesignAgentKeys.AllKeys);
            AttachDielineBlueprintAsRef = true;
            ShowDielineOverlayInFlat = true;
            CustomPrompt = "";
            AspectRatio = "自动匹配刀线";
            OutputSize = "1024x1024";
            VariantCount = 1;
            TextureMode = "auto";
            LayoutDirection = "auto";
            BriefConfirmedByUser = false;
            ReserveCleanZonesForVectorCurves = true;
            OverlayTypographyOnHeroBitmap = true;
            EnableVectorCurveExport = true;
            EmbedHighResBitmapInSvg = true;
            IncludeBarcode = true;
            EnableMotifVectorization = true;
            ProductRetouchStyle = "studio_clean";
            TargetMarket = "";
        }

        public static PackagingBrief CreateDefaultForCategory(string categoryKey)
        {
            PackagingBrief brief = new PackagingBrief();
            ProductCategoryPreset preset = PackagingPresets.GetCategory(categoryKey);
            brief.ApplyCategoryPreset(preset, true);
            return brief;
        }

        public void ApplyCategoryPreset(ProductCategoryPreset preset, bool overwriteNonEmpty)
        {
            if (preset == null)
                return;

            CategoryKey = preset.Key;
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(BrandName))
                BrandName = preset.DefaultBrandName ?? "";
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(ProductName))
                ProductName = preset.DefaultProductName ?? "";
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(ModelCode))
                ModelCode = preset.DefaultModelCode ?? "";
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(Tagline))
                Tagline = preset.DefaultTagline ?? "";
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(SellingPoints))
                SellingPoints = preset.DefaultSellingPoints ?? "";
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(SpecSummary))
                SpecSummary = preset.DefaultSpecSummary ?? "";
            if (string.IsNullOrWhiteSpace(StyleKey))
                StyleKey = PackagingPresets.PromptDrivenKey;
            if (string.IsNullOrWhiteSpace(LayoutTemplateKey))
                LayoutTemplateKey = PackagingPresets.PromptDrivenKey;
            if (overwriteNonEmpty)
            {
                IncludeComplianceIcons = preset.DefaultIncludeComplianceIcons;
                SetSelectedCertifications(preset.DefaultCertificationIds);
            }
            else if (_selectedCertificationIds == null || _selectedCertificationIds.Count == 0)
            {
                SetSelectedCertifications(preset.DefaultCertificationIds);
            }
        }

        public void ApplyVisualStylePreset(VisualStylePreset style)
        {
            if (style == null)
                return;
            StyleKey = style.Key;
            if (PackagingPresets.IsPromptDriven(style.Key))
            {
                PrimaryColorHex = "";
                AccentColorHex = "";
            }
            else
            {
                PrimaryColorHex = style.PrimaryColorHex;
                AccentColorHex = style.AccentColorHex;
            }
        }

        public void ApplyLayoutTemplatePreset(LayoutTemplatePreset template, bool applyRecommendedStyle = false)
        {
            if (template == null)
                return;
            LayoutTemplateKey = template.Key;
            if (applyRecommendedStyle && !string.IsNullOrWhiteSpace(template.RecommendedStyleKey))
                ApplyVisualStylePreset(PackagingPresets.GetVisualStyle(template.RecommendedStyleKey));
        }

        public void SetSelectedCertifications(IEnumerable<string> ids)
        {
            _selectedCertificationIds = NormalizeCertificationList(ids);
            IncludeComplianceIcons = _selectedCertificationIds.Count > 0;
        }

        public void SetSelectedCertificationsFromCsv(string csv)
        {
            if (string.IsNullOrWhiteSpace(csv))
            {
                _selectedCertificationIds = new List<string>();
                IncludeComplianceIcons = false;
                return;
            }
            string[] parts = csv.Split(new char[] { ',', '，', ';', '；', '|', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            SetSelectedCertifications(parts);
        }

        public bool HasCertification(string iconId)
        {
            string norm = NormalizeSingleCertificationId(iconId);
            if (string.IsNullOrEmpty(norm) || _selectedCertificationIds == null)
                return false;
            for (int i = 0; i < _selectedCertificationIds.Count; i++)
            {
                if (string.Equals(_selectedCertificationIds[i], norm, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool ToggleCertification(string iconId)
        {
            string norm = NormalizeSingleCertificationId(iconId);
            if (string.IsNullOrEmpty(norm))
                return false;
            if (_selectedCertificationIds == null)
                _selectedCertificationIds = new List<string>();

            for (int i = 0; i < _selectedCertificationIds.Count; i++)
            {
                if (string.Equals(_selectedCertificationIds[i], norm, StringComparison.OrdinalIgnoreCase))
                {
                    _selectedCertificationIds.RemoveAt(i);
                    IncludeComplianceIcons = _selectedCertificationIds.Count > 0;
                    return false;
                }
            }

            _selectedCertificationIds.Add(norm);
            IncludeComplianceIcons = true;
            return true;
        }

        public bool IsAgentEnabled(string key)
        {
            string norm = PackagingDesignAgentKeys.NormalizeKey(key);
            if (string.IsNullOrEmpty(norm))
                return false;
            List<string> active = EnabledAgentKeys;
            for (int i = 0; i < active.Count; i++)
            {
                if (string.Equals(active[i], norm, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public bool SetAgentEnabled(string key, bool on)
        {
            string norm = PackagingDesignAgentKeys.NormalizeKey(key);
            if (string.IsNullOrEmpty(norm))
                return false;

            List<string> active = EnabledAgentKeys;
            int idx = -1;
            for (int i = 0; i < active.Count; i++)
            {
                if (string.Equals(active[i], norm, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }

            if (on)
            {
                if (idx < 0)
                    active.Add(norm);
                return true;
            }
            if (idx >= 0)
                active.RemoveAt(idx);
            return false;
        }

        public void SetEnabledAgents(IEnumerable<string> keys)
        {
            if (keys == null)
                _enabledAgentKeys = new List<string>(PackagingDesignAgentKeys.AllKeys);
            else
                _enabledAgentKeys = NormalizeAgentKeyList(keys);
        }

        public void SetEnabledAgentsFromCsv(string csv)
        {
            if (csv == null)
                return;
            string trimmed = csv.Trim();
            if (trimmed.Length == 0 || string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase))
            {
                _enabledAgentKeys = new List<string>();
                return;
            }
            if (string.Equals(trimmed, "all", StringComparison.OrdinalIgnoreCase))
            {
                EnableAllAgents();
                return;
            }
            string[] parts = trimmed.Split(new char[] { ',', '，', ';', '；', '|', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            SetEnabledAgents(parts);
        }

        public void EnableAllAgents()
        {
            _enabledAgentKeys = new List<string>(PackagingDesignAgentKeys.AllKeys);
        }

        private static List<string> NormalizeAgentKeyList(IEnumerable<string> rawKeys)
        {
            List<string> list = new List<string>();
            if (rawKeys == null)
                return list;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in rawKeys)
            {
                string norm = PackagingDesignAgentKeys.NormalizeKey(raw);
                if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
                    list.Add(norm);
            }
            return list;
        }

        public List<string> GetEffectiveCertificationIds()
        {
            if (!IncludeComplianceIcons)
                return new List<string>();
            if (_selectedCertificationIds == null)
                return new List<string>();
            return new List<string>(_selectedCertificationIds);
        }

        public static string NormalizeSingleCertificationId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";
            string s = raw.Trim().ToLowerInvariant().Replace("-", "").Replace(" ", "").Replace("_", "");
            if (s == "ce") return "ce";
            if (s == "fcc") return "fcc";
            if (s == "rohs") return "rohs";
            if (s == "ccc" || s == "3c") return "ccc";
            if (s == "ukca") return "ukca";
            if (s == "weee" || s == "trash" || s == "nobin" || s == "环保禁弃") return "weee";
            if (s == "bluetooth" || s == "bt" || s == "蓝牙") return "bluetooth";
            if (s == "usbc" || s == "typec") return "usbc";
            if (s == "hires" || s == "hiresaudio") return "hires";
            if (s == "recycle" || s == "recyclable" || s == "可回收") return "recycle";
            if (s == "keepdry" || s == "dry" || s == "umbrella" || s == "怕雨" || s == "防潮") return "keep_dry";
            if (s == "fragile" || s == "易碎") return "fragile";
            if (s == "thissideup" || s == "thiswayup" || s == "up" || s == "此面向上") return "this_side_up";
            if (s == "pse") return "pse";
            if (s == "kc") return "kc";
            if (s == "fsc") return "fsc";
            return raw.Trim().ToLowerInvariant();
        }

        private static List<string> NormalizeCertificationList(IEnumerable<string> rawIds)
        {
            List<string> list = new List<string>();
            if (rawIds == null)
                return list;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in rawIds)
            {
                string norm = NormalizeSingleCertificationId(raw);
                if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
                    list.Add(norm);
            }
            return list;
        }

        public List<string> GetSellingPointLines()
        {
            List<string> lines = new List<string>();
            if (string.IsNullOrWhiteSpace(SellingPoints))
                return lines;

            string[] raw = SellingPoints.Split(new char[] { '\r', '\n', ';', '；', '|' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < raw.Length; i++)
            {
                string item = raw[i].Trim().TrimStart('•', '-', '*', '·', ' ');
                if (item.Length > 0)
                    lines.Add(item);
            }
            return lines;
        }

        public int GetClampedVariantCount()
        {
            if (VariantCount < 1) return 1;
            if (VariantCount > 4) return 4;
            return VariantCount;
        }

        public PackagingBrief Clone()
        {
            PackagingBrief copy = new PackagingBrief();
            copy.CategoryKey = CategoryKey ?? "earbuds";
            copy.StyleKey = string.IsNullOrWhiteSpace(StyleKey) ? PackagingPresets.PromptDrivenKey : StyleKey;
            copy.LayoutTemplateKey = string.IsNullOrWhiteSpace(LayoutTemplateKey) ? PackagingPresets.PromptDrivenKey : LayoutTemplateKey;
            copy.AngleKey = AngleKey ?? "angle_45";
            copy.Mode = Mode;
            copy.BrandName = BrandName ?? "";
            copy.ProductName = ProductName ?? "";
            copy.ModelCode = ModelCode ?? "";
            copy.Tagline = Tagline ?? "";
            copy.SellingPoints = SellingPoints ?? "";
            copy.SpecSummary = SpecSummary ?? "";
            copy.PrimaryColorHex = PrimaryColorHex ?? "";
            copy.AccentColorHex = AccentColorHex ?? "";
            copy.IncludeComplianceIcons = IncludeComplianceIcons;
            copy.SelectedCertificationIds = _selectedCertificationIds != null ? new List<string>(_selectedCertificationIds) : new List<string>();
            copy.EnabledAgentKeys = _enabledAgentKeys != null ? new List<string>(_enabledAgentKeys) : new List<string>(PackagingDesignAgentKeys.AllKeys);
            copy.AttachDielineBlueprintAsRef = AttachDielineBlueprintAsRef;
            copy.ShowDielineOverlayInFlat = ShowDielineOverlayInFlat;
            copy.CustomPrompt = CustomPrompt ?? "";
            copy.AspectRatio = AspectRatio ?? "自动匹配刀线";
            copy.OutputSize = OutputSize ?? "1024x1024";
            copy.VariantCount = GetClampedVariantCount();
            copy.TextureMode = string.IsNullOrWhiteSpace(TextureMode) ? "auto" : TextureMode.Trim();
            copy.LayoutDirection = string.IsNullOrWhiteSpace(LayoutDirection) ? "auto" : LayoutDirection.Trim();
            copy.BriefConfirmedByUser = BriefConfirmedByUser;
            copy.ReserveCleanZonesForVectorCurves = ReserveCleanZonesForVectorCurves;
            copy.OverlayTypographyOnHeroBitmap = OverlayTypographyOnHeroBitmap;
            copy.EnableVectorCurveExport = EnableVectorCurveExport;
            copy.EmbedHighResBitmapInSvg = EmbedHighResBitmapInSvg;
            copy.IncludeBarcode = IncludeBarcode;
            copy.EnableMotifVectorization = EnableMotifVectorization;
            copy.ProductRetouchStyle = string.IsNullOrWhiteSpace(ProductRetouchStyle) ? "studio_clean" : ProductRetouchStyle.Trim();
            copy.TargetMarket = TargetMarket ?? "";
            return copy;
        }
    }

    public sealed class DesignDirectionOption
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string PromptSnippet { get; set; }
        public string TextureMode { get; set; }
        public string LayoutDirection { get; set; }
        public string PrimaryHex { get; set; }
        public string AccentHex { get; set; }
        public bool PreferAiCover { get; set; }

        public DesignDirectionOption()
        {
            Id = "";
            Title = "";
            Subtitle = "";
            PromptSnippet = "";
            TextureMode = "auto";
            LayoutDirection = "auto";
            PrimaryHex = "";
            AccentHex = "";
            PreferAiCover = true;
        }
    }

    public sealed class DesignInquiryQuestion
    {
        public string Key { get; set; }
        public string Prompt { get; set; }
        public List<string> Choices { get; set; }
        public string SelectedChoice { get; set; }

        public DesignInquiryQuestion()
        {
            Key = "";
            Prompt = "";
            Choices = new List<string>();
            SelectedChoice = "";
        }
    }

    public sealed class DesignClarificationResult
    {
        public bool NeedsClarification { get; set; }
        public List<string> Questions { get; set; }
        public List<string> MissingHints { get; set; }
        public string Summary { get; set; }
        public List<string> SuggestedPrompts { get; set; }
        public string MatchedIndustryId { get; set; }
        public string MatchedIndustryName { get; set; }
        public int ReadinessScore { get; set; }
        public List<DesignInquiryQuestion> StructuredQuestions { get; set; }
        public List<DesignDirectionOption> DirectionOptions { get; set; }
        public bool HasUploadedProductPhoto { get; set; }
        public bool NeedsProductRetouch { get; set; }
        public bool BrandOrProductIsPlaceholder { get; set; }
        public List<string> MissingCriticalFields { get; set; }
        public string RecommendedPipelineSummary { get; set; }

        public DesignClarificationResult()
        {
            NeedsClarification = false;
            Questions = new List<string>();
            MissingHints = new List<string>();
            Summary = "";
            SuggestedPrompts = new List<string>();
            MatchedIndustryId = "";
            MatchedIndustryName = "";
            ReadinessScore = 0;
            StructuredQuestions = new List<DesignInquiryQuestion>();
            DirectionOptions = new List<DesignDirectionOption>();
            HasUploadedProductPhoto = false;
            NeedsProductRetouch = false;
            BrandOrProductIsPlaceholder = false;
            MissingCriticalFields = new List<string>();
            RecommendedPipelineSummary = "";
        }
    }

    public sealed class RetouchedProductAsset
    {
        public string Id { get; set; }
        public string SourceReferenceId { get; set; }
        public string SourceFilePath { get; set; }
        public string RetouchedFilePath { get; set; }
        public string StyleInstruction { get; set; }
        public string ProviderName { get; set; }
        public string ModelName { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public long ElapsedMs { get; set; }
        public string TimestampUtc { get; set; }

        [ScriptIgnore]
        public byte[] ImageBytes { get; set; }

        public RetouchedProductAsset()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            SourceReferenceId = "";
            SourceFilePath = "";
            RetouchedFilePath = "";
            StyleInstruction = "studio_clean";
            ProviderName = "";
            ModelName = "";
            Width = 0;
            Height = 0;
            ElapsedMs = 0;
            TimestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        }
    }

    public sealed class GeneratedFlatBitmapAsset
    {
        public string Id { get; set; }
        public string BitmapFilePath { get; set; }
        public string TargetPanelKey { get; set; }
        public string PromptUsed { get; set; }
        public string ProviderName { get; set; }
        public string ModelName { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public long ElapsedMs { get; set; }
        public string TimestampUtc { get; set; }
        public bool UsedRetouchedProduct { get; set; }

        [ScriptIgnore]
        public byte[] ImageBytes { get; set; }

        public GeneratedFlatBitmapAsset()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            BitmapFilePath = "";
            TargetPanelKey = "front";
            PromptUsed = "";
            ProviderName = "";
            ModelName = "";
            Width = 0;
            Height = 0;
            ElapsedMs = 0;
            TimestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            UsedRetouchedProduct = false;
        }
    }

    public sealed class BitmapZoneMetric
    {
        public string ZoneName { get; set; }
        public double MeanLuminance { get; set; }
        public double EdgeEnergy { get; set; }
        public string MeanColorHex { get; set; }
        public string RecommendedInkHex { get; set; }
        public bool IsQuietZone { get; set; }
        public bool NeedsSubtleScrim { get; set; }

        public BitmapZoneMetric()
        {
            ZoneName = "";
            MeanLuminance = 0.5;
            EdgeEnergy = 0.0;
            MeanColorHex = "#F5F5F7";
            RecommendedInkHex = "#141416";
            IsQuietZone = true;
            NeedsSubtleScrim = false;
        }
    }

    public sealed class BitmapLayoutOptimizationPlan
    {
        public string DominantGroundHex { get; set; }
        public string ExtractedAccentHex { get; set; }
        public string TitleInkHex { get; set; }
        public string SubtitleInkHex { get; set; }
        public bool IsDarkGround { get; set; }
        public string HeaderPlacement { get; set; }
        public bool UseSubtleHeaderScrim { get; set; }
        public bool UseSubtleFooterScrim { get; set; }
        public bool OverlayHeroTypography { get; set; }
        public bool EmbeddedRetouchedProduct { get; set; }
        public int OutlinedCurvePathCount { get; set; }
        public int OutlinedTextBlockCount { get; set; }
        public int VectorizedMotifPathCount { get; set; }
        public double HeroFocalXFrac { get; set; }
        public double HeroFocalYFrac { get; set; }
        public double HeroFocalWFrac { get; set; }
        public double HeroFocalHFrac { get; set; }
        public bool HasBakedTypography { get; set; }
        public bool UsedAiVisionAnalysis { get; set; }
        public string AlignmentPreference { get; set; }
        public BitmapZoneMetric TopZone { get; set; }
        public BitmapZoneMetric MiddleZone { get; set; }
        public BitmapZoneMetric BottomZone { get; set; }
        public string Summary { get; set; }

        public BitmapLayoutOptimizationPlan()
        {
            DominantGroundHex = "#F5F5F7";
            ExtractedAccentHex = "#2563EB";
            TitleInkHex = "#141416";
            SubtitleInkHex = "#4B5563";
            IsDarkGround = false;
            HeaderPlacement = "top";
            UseSubtleHeaderScrim = false;
            UseSubtleFooterScrim = false;
            OverlayHeroTypography = true;
            EmbeddedRetouchedProduct = false;
            OutlinedCurvePathCount = 0;
            OutlinedTextBlockCount = 0;
            VectorizedMotifPathCount = 0;
            HeroFocalXFrac = 0.22;
            HeroFocalYFrac = 0.26;
            HeroFocalWFrac = 0.56;
            HeroFocalHFrac = 0.48;
            HasBakedTypography = false;
            UsedAiVisionAnalysis = false;
            AlignmentPreference = "center";
            TopZone = new BitmapZoneMetric { ZoneName = "top" };
            MiddleZone = new BitmapZoneMetric { ZoneName = "middle" };
            BottomZone = new BitmapZoneMetric { ZoneName = "bottom" };
            Summary = "";
        }
    }

    public sealed class PackagingDesignResult
    {
        public string Id { get; set; }
        public string TimestampUtc { get; set; }
        public PackagingGenerationMode Mode { get; set; }
        public bool IsOfflineLayout { get; set; }
        public string FilePath { get; set; }
        public string CleanFilePath { get; set; }
        public string SvgFilePath { get; set; }
        public string PromptUsed { get; set; }
        public string ProviderName { get; set; }
        public string ModelName { get; set; }
        public string AssistantNote { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public long ElapsedMs { get; set; }

        [ScriptIgnore]
        public byte[] ImageBytes { get; set; }

        [ScriptIgnore]
        public DateTime Timestamp
        {
            get
            {
                DateTime parsed;
                if (!string.IsNullOrWhiteSpace(TimestampUtc)
                    && DateTime.TryParse(TimestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                {
                    return parsed.ToLocalTime();
                }
                return DateTime.Now;
            }
            set
            {
                TimestampUtc = value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
            }
        }

        [ScriptIgnore]
        public string ModeDisplayName
        {
            get
            {
                if (Mode == PackagingGenerationMode.FlatDielineArtwork)
                    return IsOfflineLayout ? "刀线平面稿（离线）" : "刀线平面稿（AI）";
                return "3D 效果图";
            }
        }

        public PackagingDesignResult()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            TimestampUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            Mode = PackagingGenerationMode.FlatDielineArtwork;
            IsOfflineLayout = false;
            FilePath = "";
            CleanFilePath = "";
            SvgFilePath = "";
            PromptUsed = "";
            ProviderName = "";
            ModelName = "";
            AssistantNote = "";
            Width = 0;
            Height = 0;
            ElapsedMs = 0;
        }
    }
}
