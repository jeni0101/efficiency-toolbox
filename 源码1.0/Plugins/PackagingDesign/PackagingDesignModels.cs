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
        public string DefaultPrimaryColorHex { get; set; }
        public string DefaultAccentColorHex { get; set; }
        public bool DefaultIncludeComplianceIcons { get; set; }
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
            DefaultPrimaryColorHex = "#F4F6F9";
            DefaultAccentColorHex = "#2563EB";
            DefaultIncludeComplianceIcons = true;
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

        public static readonly VisualStylePreset[] VisualStyles = new VisualStylePreset[]
        {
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
                DefaultProductName = "AirPulse Pro 主动降噪蓝牙耳机",
                DefaultModelCode = "AP-520",
                DefaultTagline = "48dB 旗舰深度降噪 · 空间音频无损聆听",
                DefaultSellingPoints = "48dB 混合主动降噪，静享纯净音场\n12mm 镀钛动圈单元，Hi-Res 金标音质\n蓝牙 5.4 超低延迟，双设备无缝切换\n38 小时复合续航，支持快充 10 分钟听歌 3 小时",
                DefaultSpecSummary = "型号：AP-520 | 蓝牙版本：BT 5.4 | 充电接口：USB-C | 输入：5V⎓500mA | 净重：46g",
                DefaultStyleKey = "tech_white",
                DefaultPrimaryColorHex = "#F5F7FA",
                DefaultAccentColorHex = "#2563EB",
                DefaultIncludeComplianceIcons = true,
                LayoutHint = "正面居中悬浮呈现充电仓与双耳精修主图，左上角品牌标识，顶部简洁型号标签，下方主标题与卖点图标条；背面排列核心卖点、参数表、合规认证图标与条码。",
                PromptKeywordsZh = "蓝牙耳机 / TWS 无线降噪耳机消费电子精品彩盒，干净精密音频硬件视觉风格",
                PromptKeywordsEn = "True Wireless Stereo (TWS) ANC Bluetooth earbuds consumer electronics retail box, precision acoustic hardware branding"
            },
            new ProductCategoryPreset
            {
                Key = "mouse",
                DisplayName = "鼠标",
                ShortChipLabel = "鼠标",
                Aliases = new string[] { "电竞鼠标", "无线鼠标", "办公鼠标", "游戏鼠标", "gaming mouse" },
                DefaultBrandName = "VORTEXGEAR",
                DefaultProductName = "ShadowStrike X1 轻量化三模电竞鼠标",
                DefaultModelCode = "VS-X1 PRO",
                DefaultTagline = "49g 极致轻量化 · 原生 8K 无线回报率",
                DefaultSellingPoints = "49g 无孔轻量化对称机身，久握不累\n旗舰 PAW3950 光学传感器，30000 DPI 精准追踪\n原生 8KHz 无线低延迟，三模全平台连接\n光学微动 9000 万次清脆手感，90 小时持久续航",
                DefaultSpecSummary = "型号：VS-X1 PRO | 连接：2.4G / 蓝牙 / 有线 | 传感器：PAW3950 | 尺寸：119×62×38mm | 重量：49g",
                DefaultStyleKey = "gaming_dark",
                DefaultPrimaryColorHex = "#121622",
                DefaultAccentColorHex = "#00E5FF",
                DefaultIncludeComplianceIcons = true,
                LayoutHint = "正面居中斜角特写展示鼠标流线机身与底部流光氛围，醒目 DPI/8K/49g 核心参数角标，侧面突出三模连接与传感器型号，背面完整参数与合规条码区。",
                PromptKeywordsZh = "轻量化电竞/无线鼠标外设包装盒，锐利性能参数标识与高级工业质感",
                PromptKeywordsEn = "Ultralight wireless esports gaming mouse retail box, dynamic hardware silhouette, crisp performance spec badges"
            },
            new ProductCategoryPreset
            {
                Key = "keyboard",
                DisplayName = "键盘",
                ShortChipLabel = "键盘",
                Aliases = new string[] { "机械键盘", "无线键盘", "客制化键盘", "电竞键盘", "mechanical keyboard" },
                DefaultBrandName = "KEYCRAFT",
                DefaultProductName = "K75 Pro Gasket 客制化三模机械键盘",
                DefaultModelCode = "KC-K75P",
                DefaultTagline = "75% 配列 CNC 铝坨坨 · 全键热插拔 HiFi 麻将音",
                DefaultSellingPoints = "CNC 阳极氧化铝合金机身，五层消音 Gasket 结构\n全键轴座热插拔，出厂精润线性轴体\n有线 / 2.4G / 蓝牙 5.3 三模连接，Mac/Win 一键切换\n8000mAh 大容量电池，1680 万色南向 RGB 律动背光",
                DefaultSpecSummary = "型号：KC-K75P | 配列：82 键 75% | 轴体：精润线性轴 | 电池：8000mAh | 接口：Type-C",
                DefaultStyleKey = "gaming_dark",
                DefaultPrimaryColorHex = "#171B26",
                DefaultAccentColorHex = "#7C5CFF",
                DefaultIncludeComplianceIcons = true,
                LayoutHint = "横版宽幅正面完整展示键盘俯视/微斜视角与键帽配色层次，右侧或下方配 75% 配列图标与核心卖点胶囊，侧面标注轴体颜色与三模参数。",
                PromptKeywordsZh = "机械键盘 / 客制化无线键盘长条形精品包装盒，清晰键帽排布与发烧外设设计语言",
                PromptKeywordsEn = "Custom Gasket mechanical wireless keyboard wide retail box packaging, clean architectural keycap showcase and enthusiast peripheral graphics"
            },
            new ProductCategoryPreset
            {
                Key = "powerbank",
                DisplayName = "充电宝 / 充电器",
                ShortChipLabel = "充电器",
                Aliases = new string[] { "充电宝", "移动电源", "氮化镓", "快充头", "充电器", "GaN", "charger" },
                DefaultBrandName = "VOLTCORE",
                DefaultProductName = "GaN 100W 氮化镓多口疾速快充充电宝",
                DefaultModelCode = "VC-100G",
                DefaultTagline = "20000mAh 可上飞机 · 双向 100W 笔记本疾速快充",
                DefaultSellingPoints = "单口最高 100W PD3.1 快充，30 分钟充笔电 55%\n20000mAh 车规级电芯，符合民航携带标准\nTFT 智能彩屏实时数显功率与剩余电量\n九重温控安全防护，智能分配三口快充",
                DefaultSpecSummary = "型号：VC-100G | 额定容量：20000mAh (74Wh) | USB-C1：100W Max | 协议：PD3.1/PPS/QC4+",
                DefaultStyleKey = "tech_white",
                DefaultPrimaryColorHex = "#F3F6FA",
                DefaultAccentColorHex = "#0EA5E9",
                DefaultIncludeComplianceIcons = true,
                LayoutHint = "正面突出 100W / 20000mAh 醒目数字视觉徽章与产品金属质感主图，底部清晰标注快充接口图标，背面包含完整电芯参数、民航图标与 3C/CE 合规认证。",
                PromptKeywordsZh = "氮化镓快充充电器 / 移动电源包装盒，高辨识度功率数字排版与安全科技感",
                PromptKeywordsEn = "100W GaN fast charger / power bank consumer tech packaging box, bold wattage badge typography, clean safety-certified electronics layout"
            },
            new ProductCategoryPreset
            {
                Key = "wearable",
                DisplayName = "智能穿戴",
                ShortChipLabel = "穿戴",
                Aliases = new string[] { "智能手表", "手表", "手环", "运动手表", "smartwatch", "watch" },
                DefaultBrandName = "CHRONOFIT",
                DefaultProductName = "PulseWatch Ultra 钛金属智能运动手表",
                DefaultModelCode = "CW-U2",
                DefaultTagline = "AMOLED 蓝宝石高亮屏 · 双频五星 GPS · 14 天超长续航",
                DefaultSellingPoints = "1.43 英寸高刷 AMOLED 视网膜屏，户外强光清晰可见\n全天候心率 / 血氧 / 睡眠与压力科学监测\n双频 L1+L5 独立 GPS，150+ 专业运动模式\n5ATM 专业防水，最长 14 天典型续航",
                DefaultSpecSummary = "型号：CW-U2 | 屏幕：1.43\" AMOLED | 防水：5ATM | 连接：BT 5.3 + 双频 GPS | 充电：磁吸快充",
                DefaultStyleKey = "matte_luxury",
                DefaultPrimaryColorHex = "#1E1D22",
                DefaultAccentColorHex = "#C8A464",
                DefaultIncludeComplianceIcons = true,
                LayoutHint = "正面居中呈现手表表盘高亮特写与精致表带剪影，四周大幅留白与细线框修饰，顶部小巧烫金品牌标，背面排列健康监测图标与规格参数。",
                PromptKeywordsZh = "智能手表 / 运动手环高级极简礼盒包装，表盘光影特写与精工腕表级版面",
                PromptKeywordsEn = "Smartwatch / fitness wearable luxury minimal box packaging, precision timepiece dial hero shot, refined tactile matte finish"
            },
            new ProductCategoryPreset
            {
                Key = "beauty",
                DisplayName = "美妆个护 / 礼盒",
                ShortChipLabel = "美妆",
                Aliases = new string[] { "美妆", "护肤", "化妆品", "香水", "礼盒", "个护", "cosmetics", "skincare" },
                DefaultBrandName = "LUMINA BOTANICA",
                DefaultProductName = "鎏光植萃修护精华礼盒",
                DefaultModelCode = "LB-088",
                DefaultTagline = "三重天然植萃精粹 · 唤醒肌肤透亮光泽",
                DefaultSellingPoints = "高纯度多重植萃活性成分，温和深层修护屏障\n轻盈水感微囊质地，一抹沁润速吸收不黏腻\n无酒精无香精敏感肌友好配方，皮肤科测试通过\n环保可回收精装礼盒，附赠仪式感开箱衬纸",
                DefaultSpecSummary = "净含量：50mL / 1.69 fl.oz | 适用肤质：多种肤质 | 保质期：36 个月 | 产地：中国",
                DefaultStyleKey = "matte_luxury",
                DefaultPrimaryColorHex = "#F7F2EC",
                DefaultAccentColorHex = "#B88B58",
                DefaultIncludeComplianceIcons = false,
                LayoutHint = "正面采用高端化妆品编辑杂志式居中构图，纤细衬线体/雅致字体排布品牌与净含量，搭配微金线框与产品瓶身柔光渲染；背面排版成分说明、使用方法与环保标志。",
                PromptKeywordsZh = "高端美妆护肤品 / 精装礼盒包装设计，高级特种纸触感、优雅留白与精致烫金排版",
                PromptKeywordsEn = "Luxury cosmetics skincare gift box packaging design, tactile specialty paper, editorial fine serif and sans typography, delicate gold foil accents"
            },
            new ProductCategoryPreset
            {
                Key = "food",
                DisplayName = "食品茶饮",
                ShortChipLabel = "食品",
                Aliases = new string[] { "食品", "茶叶", "茶饮", "咖啡", "零食", "糕点", "tea", "coffee", "snack" },
                DefaultBrandName = "山岚茶事 · SHANLAN",
                DefaultProductName = "明前高山云雾龙井礼盒装",
                DefaultModelCode = "SL-T108",
                DefaultTagline = "海拔 800 米生态茶园 · 传统古法手工炒制",
                DefaultSellingPoints = "精选早春明前嫩芽，鲜爽甘醇兰花豆香持久\n独立充氮锁鲜小泡袋，随时冲泡如初春新茶\n原产地生态直采，农残零检出安心品鉴\n雅致东方美学礼盒，自饮馈赠皆宜",
                DefaultSpecSummary = "净含量：150g（5g×30泡） | 配料：新鲜绿茶芽叶 | 储藏：阴凉干燥避光 | 保质期：18 个月",
                DefaultStyleKey = "fresh_guochao",
                DefaultPrimaryColorHex = "#F2F5F0",
                DefaultAccentColorHex = "#2A7B64",
                DefaultIncludeComplianceIcons = false,
                LayoutHint = "正面以雅致东方构图展示产品主题插画或实拍罐身，竖/横混排品牌印章与品名，底部清晰标注净含量；背面排版营养成分/配料表、冲泡指南与食品条码。",
                PromptKeywordsZh = "精品茶饮 / 食品礼盒包装，清新自然新中式视觉与雅致工艺质感",
                PromptKeywordsEn = "Artisanal gourmet tea and food gift box packaging, fresh botanical neo-Chinese aesthetic, refined clean label typography and natural tactile paper"
            },
            new ProductCategoryPreset
            {
                Key = "custom",
                DisplayName = "通用数码 / 自定义",
                ShortChipLabel = "自定义",
                Aliases = new string[] { "通用", "数码", "自定义", "其他", "general", "custom" },
                DefaultBrandName = "STUDIO LAB",
                DefaultProductName = "智能桌面效率主机 Pro",
                DefaultModelCode = "SL-100",
                DefaultTagline = "极简工业美学 · 高效桌面生产力伴侣",
                DefaultSellingPoints = "航空级精密工艺机身，兼顾耐用与轻盈质感\n即插即用多平台兼容，稳定可靠低功耗运行\n人性化细节设计，提升日常工作与生活效率",
                DefaultSpecSummary = "型号：SL-100 | 材质：ABS + 铝合金 | 包装清单：主机 ×1、数据线 ×1、说明书 ×1",
                DefaultStyleKey = "tech_white",
                DefaultPrimaryColorHex = "#F5F7FA",
                DefaultAccentColorHex = "#2563EB",
                DefaultIncludeComplianceIcons = true,
                LayoutHint = "正面居中突出产品主视觉图与清晰品牌/产品名层级，两侧延续主色与型号规范，背面条理化排版卖点列表、包装清单与条码合规块。",
                PromptKeywordsZh = "现代精品零售商业包装盒，平衡的网格视觉排版与专业印刷级品质",
                PromptKeywordsEn = "Modern commercial retail packaging box design, balanced studio grid layout, print-ready graphic hierarchy and tactile finish"
            }
        };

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
        public string CategoryKey { get; set; }
        public string StyleKey { get; set; }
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

        public PackagingBrief()
        {
            CategoryKey = "earbuds";
            StyleKey = "tech_white";
            AngleKey = "angle_45";
            Mode = PackagingGenerationMode.Studio3DMockup;
            BrandName = "";
            ProductName = "";
            ModelCode = "";
            Tagline = "";
            SellingPoints = "";
            SpecSummary = "";
            PrimaryColorHex = "#F5F7FA";
            AccentColorHex = "#2563EB";
            IncludeComplianceIcons = true;
            AttachDielineBlueprintAsRef = true;
            ShowDielineOverlayInFlat = true;
            CustomPrompt = "";
            AspectRatio = "1:1";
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
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(StyleKey))
                StyleKey = preset.DefaultStyleKey ?? "tech_white";
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(PrimaryColorHex))
                PrimaryColorHex = preset.DefaultPrimaryColorHex ?? "#F5F7FA";
            if (overwriteNonEmpty || string.IsNullOrWhiteSpace(AccentColorHex))
                AccentColorHex = preset.DefaultAccentColorHex ?? "#2563EB";
            if (overwriteNonEmpty)
                IncludeComplianceIcons = preset.DefaultIncludeComplianceIcons;
        }

        public void ApplyVisualStylePreset(VisualStylePreset style)
        {
            if (style == null)
                return;
            StyleKey = style.Key;
            PrimaryColorHex = style.PrimaryColorHex;
            AccentColorHex = style.AccentColorHex;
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
            copy.StyleKey = StyleKey ?? "tech_white";
            copy.AngleKey = AngleKey ?? "angle_45";
            copy.Mode = Mode;
            copy.BrandName = BrandName ?? "";
            copy.ProductName = ProductName ?? "";
            copy.ModelCode = ModelCode ?? "";
            copy.Tagline = Tagline ?? "";
            copy.SellingPoints = SellingPoints ?? "";
            copy.SpecSummary = SpecSummary ?? "";
            copy.PrimaryColorHex = PrimaryColorHex ?? "#F5F7FA";
            copy.AccentColorHex = AccentColorHex ?? "#2563EB";
            copy.IncludeComplianceIcons = IncludeComplianceIcons;
            copy.AttachDielineBlueprintAsRef = AttachDielineBlueprintAsRef;
            copy.ShowDielineOverlayInFlat = ShowDielineOverlayInFlat;
            copy.CustomPrompt = CustomPrompt ?? "";
            copy.AspectRatio = AspectRatio ?? "1:1";
            copy.OutputSize = OutputSize ?? "1024x1024";
            copy.VariantCount = GetClampedVariantCount();
            return copy;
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
            Mode = PackagingGenerationMode.Studio3DMockup;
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
