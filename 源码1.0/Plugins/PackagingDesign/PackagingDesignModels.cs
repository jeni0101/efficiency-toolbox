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
            Key = "swiss_minimal";
            DisplayName = "极简瑞士网格";
            Tag = "Apple 感";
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
            DefaultLayoutTemplateKey = "swiss_minimal";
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
                Key = "swiss_minimal",
                DisplayName = "极简瑞士网格",
                Tag = "Apple 感",
                Description = "大面积纯净呼吸留白、0.5px 极细分割线与清晰主产品视觉重心，呈现旗舰级克制美学",
                RecommendedStyleKey = "tech_white",
                PromptDirectionZh = "极简瑞士网格旗舰版式（Apple / Dieter Rams 级克制美学）：至少 45% 纯净呼吸留白，左上角克制品牌字标，中央高光精修产品主视觉配柔和投影，左下非对称主标题与紧凑副标，背面工整双栏规格表与合规认证栏",
                PromptDirectionEn = "Apple / Swiss International Typographic Style grid: generous 45%+ negative space, crisp 0.5pt hairline rules, restrained top-left brand lockup, spotless centered product hero with soft studio contact shadow, clean asymmetric lower display title, structured 2-column back specification grid and aligned compliance footer"
            },
            new LayoutTemplatePreset
            {
                Key = "modern_tech",
                DisplayName = "现代科技机能",
                Tag = "Anker/罗技感",
                Description = "斜切几何色带搭配图标化参数胶囊与结构化参数矩阵，功能卖点一眼清晰可读",
                RecommendedStyleKey = "tech_white",
                PromptDirectionZh = "现代消费电子机能版式（Anker / Logitech 零售货架标杆）：清晰斜切几何色带与精准色块分区，正面排布 2–3 枚极简功能参数胶囊徽章，侧面清晰型号标贴，背面分栏参数矩阵表格与高辨识条码合规区",
                PromptDirectionEn = "Modern consumer-tech retail grid (Anker / Logitech flagship standard): crisp geometric accent band, modular spec pill badges highlighting core performance numbers, purposeful side-panel badge stack, structured spec matrix table and crisp compliance footer on back"
            },
            new LayoutTemplatePreset
            {
                Key = "gaming_cyber",
                DisplayName = "暗黑电竞机能",
                Tag = "雷蛇感",
                Description = "深曜石哑光黑底叠加精密瞄准角标、微弱光晕聚光灯与霓虹细线，硬核外设冲击力",
                RecommendedStyleKey = "gaming_dark",
                PromptDirectionZh = "暗黑电竞机能外设版式（Razer / ROG 旗舰外设美学）：哑光黑卡暗纹点阵背景、四角精密战术瞄准线标、产品主体后方克制霓虹轮廓聚光灯、高对比无衬线粗体型号与性能参数条",
                PromptDirectionEn = "Stealth esports peripheral layout (Razer / ROG flagship aesthetic): matte obsidian surface with subtle micro-dot technical texture, sharp corner targeting ticks, focused luminous rim halo behind product hero, high-contrast bold display typography and clean spec stat bars"
            },
            new LayoutTemplatePreset
            {
                Key = "matte_luxury",
                DisplayName = "轻奢杂志质感",
                Tag = "B&O 感",
                Description = "温润炭灰/香槟金双细线礼盒画框、宽字距居中编辑排版，如博物馆级精装礼盒",
                RecommendedStyleKey = "matte_luxury",
                PromptDirectionZh = "轻奢杂志级精装礼盒版式（Bang & Olufsen / Aesop 审美）：温润特种触感纸肌理、克制双细线烫金画框、宽字距优雅居中编辑排版与极大呼吸留白，杜绝廉价促销堆砌",
                PromptDirectionEn = "Editorial luxury rigid-box layout (Bang & Olufsen / boutique flagship feel): warm tactile charcoal or sandstone specialty paper, ultra-fine metallic foil double-hairline frame, wide-tracked centered editorial typography, gallery-like breathing room"
            },
            new LayoutTemplatePreset
            {
                Key = "industrial_grid",
                DisplayName = "工业点阵设计",
                Tag = "Nothing 感",
                Description = "精密工程坐标刻度、微点阵底纹、01/02/03 编号参数导引与等宽工程字标",
                RecommendedStyleKey = "tech_white",
                PromptDirectionZh = "现代工业工程点阵版式（Nothing / Teenage Engineering 工业美学）：精密毫米坐标刻度、极细点阵底纹、01 / 02 / 03 序号参数导引线、等宽机械字体标题与克制高对比色块",
                PromptDirectionEn = "Industrial dot-matrix engineering layout (Nothing / Teenage Engineering aesthetic): precision Swiss coordinate ticks, subtle micro dot-matrix pattern, numbered technical callouts (01 / 02 / 03), monospaced engineering header and stark high-contrast accent block"
            },
            new LayoutTemplatePreset
            {
                Key = "eco_kraft",
                DisplayName = "自然环保牛皮",
                Tag = "无印风",
                Description = "原浆牛皮纸温润纤维肌理与单/双色大豆油墨克制排版，突出环保纸材与可持续标识",
                RecommendedStyleKey = "kraft_eco",
                PromptDirectionZh = "自然环保可持续版式（MUJI / 环保工业风）：真实原浆牛皮卡纸肌理、克制单色或双色深炭大豆油墨排版、清晰线性产品示意图、醒目 FSC 与环保可回收符号区",
                PromptDirectionEn = "Natural sustainable kraft layout (MUJI / eco-industrial minimalism): tactile unbleached recycled kraft board tone, restrained 1-ink or 2-ink deep charcoal soy-ink typography, clean technical linework and prominent eco/recycling certification marks"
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
                DefaultLayoutTemplateKey = "swiss_minimal",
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
                DefaultLayoutTemplateKey = "gaming_cyber",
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
                DefaultLayoutTemplateKey = "industrial_grid",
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
                DefaultLayoutTemplateKey = "modern_tech",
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
                DefaultLayoutTemplateKey = "matte_luxury",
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
                DefaultLayoutTemplateKey = "matte_luxury",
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
                DefaultLayoutTemplateKey = "eco_kraft",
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
                DefaultLayoutTemplateKey = "swiss_minimal",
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
            AttachDielineBlueprintAsRef = true;
            ShowDielineOverlayInFlat = true;
            CustomPrompt = "";
            AspectRatio = "自动匹配刀线";
            OutputSize = "1024x1024";
            VariantCount = 1;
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
            copy.AttachDielineBlueprintAsRef = AttachDielineBlueprintAsRef;
            copy.ShowDielineOverlayInFlat = ShowDielineOverlayInFlat;
            copy.CustomPrompt = CustomPrompt ?? "";
            copy.AspectRatio = AspectRatio ?? "自动匹配刀线";
            copy.OutputSize = OutputSize ?? "1024x1024";
            copy.VariantCount = GetClampedVariantCount();
            return copy;
        }
    }

    public sealed class DesignClarificationResult
    {
        public bool NeedsClarification { get; set; }
        public List<string> Questions { get; set; }
        public List<string> MissingHints { get; set; }
        public string Summary { get; set; }
        public List<string> SuggestedPrompts { get; set; }

        public DesignClarificationResult()
        {
            NeedsClarification = false;
            Questions = new List<string>();
            MissingHints = new List<string>();
            Summary = "";
            SuggestedPrompts = new List<string>();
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
