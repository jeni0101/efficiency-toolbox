using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    /// <summary>
    /// 单个商业行业的完整蒸馏审美基因（覆盖 I01–I20 × 50 样本 = 1,000 样本）。
    /// 所有属性均为 C# 5 传统 get/set 属性，在构造函数中初始化默认空数组/空串，避免 null。
    /// </summary>
    public sealed class IndustryDnaProfile
    {
        public string IndustryId { get; set; }
        public string CategoryKey { get; set; }
        public string DisplayName { get; set; }
        public string DisplayNameEn { get; set; }
        public string LegacyCategoryBucket { get; set; }
        public string MappedSystemKey { get; set; }
        public HeroMotifKind PreferredMotif { get; set; }

        public double WhitespaceMinPct { get; set; }
        public double WhitespaceMaxPct { get; set; }
        public double FocalAreaTargetPct { get; set; }
        public double MarginTargetPct { get; set; }
        public double TypeScaleRatio { get; set; }

        public string PaletteAName { get; set; }
        public string GroundHex { get; set; }
        public string SecondaryHex { get; set; }
        public string AccentHex { get; set; }
        public string InkHex { get; set; }
        public string UsageRatio { get; set; }

        public string PaletteBName { get; set; }
        public string AltGroundHex { get; set; }
        public string AltSecondaryHex { get; set; }
        public string AltAccentHex { get; set; }
        public string AltInkHex { get; set; }

        public string DefaultSubstrate { get; set; }
        public double MaxTacPercent { get; set; }
        public string MatsudaTemplateId { get; set; }
        public string KobayashiMoodKey { get; set; }

        public string RecommendedGrid { get; set; }
        public string TypographyCjk { get; set; }
        public string TypographyLatin { get; set; }
        public string TrackingRule { get; set; }
        public string[] DominantStyles { get; set; }
        public string[] BoxStructures { get; set; }
        public string[] CraftFinishes { get; set; }
        public string[] ComplianceIcons { get; set; }
        public string[] AntiPatterns { get; set; }
        public string[] PromptKeywordsZh { get; set; }
        public string[] PromptKeywordsEn { get; set; }
        public string[] MatchKeywords { get; set; }
        public string[] SubBoxTitlePool { get; set; }
        public string[] SubBoxSubtitlePool { get; set; }
        public string[] ClarificationQuestions { get; set; }
        public string[] SuggestedPrompts { get; set; }

        // V3 构图基因与高定品牌满底字段（与 100 行业 / 18,000 样本 JSONL Schema 1:1 对齐）
        public string PreferredTopologyKey { get; set; }
        public string SecondaryTopologyKey { get; set; }
        public string PreferredTypoLockupKey { get; set; }
        public string PreferredHeroMechanismKey { get; set; }
        public string PreferredContinuityKey { get; set; }
        public string PreferredPatternKey { get; set; }
        public bool PreferFullBleedBrandGround { get; set; }
        public string BrandSignatureGroundHex { get; set; }
        public string BrandSignatureAccentHex { get; set; }
        public string DefaultPriceTier { get; set; }
        public string ForbiddenIconKeysCsv { get; set; }

        public IndustryDnaProfile()
        {
            IndustryId = "";
            CategoryKey = "";
            DisplayName = "";
            DisplayNameEn = "";
            LegacyCategoryBucket = "custom";
            MappedSystemKey = "swiss_flagship";
            PreferredMotif = HeroMotifKind.ProductStage;
            WhitespaceMinPct = 40.0;
            WhitespaceMaxPct = 65.0;
            FocalAreaTargetPct = 32.0;
            MarginTargetPct = 10.0;
            TypeScaleRatio = 1.618;
            PaletteAName = "";
            GroundHex = "#F5F5F2";
            SecondaryHex = "#E2E2DD";
            AccentHex = "#111111";
            InkHex = "#1C1C1E";
            UsageRatio = "60:25:10:5";
            PaletteBName = "";
            AltGroundHex = "#161618";
            AltSecondaryHex = "#2C2C30";
            AltAccentHex = "#C8A464";
            AltInkHex = "#F5F3EE";
            DefaultSubstrate = "coated_fbb";
            MaxTacPercent = 300.0;
            MatsudaTemplateId = "Y";
            KobayashiMoodKey = "modern";
            RecommendedGrid = "";
            TypographyCjk = "";
            TypographyLatin = "";
            TrackingRule = "";
            DominantStyles = new string[0];
            BoxStructures = new string[0];
            CraftFinishes = new string[0];
            ComplianceIcons = new string[0];
            AntiPatterns = new string[0];
            PromptKeywordsZh = new string[0];
            PromptKeywordsEn = new string[0];
            MatchKeywords = new string[0];
            SubBoxTitlePool = new string[0];
            SubBoxSubtitlePool = new string[0];
            ClarificationQuestions = new string[0];
            SuggestedPrompts = new string[0];
            PreferredTopologyKey = "swiss_poster_grid";
            SecondaryTopologyKey = "quiet_luxury_emboss";
            PreferredTypoLockupKey = "condensed_allcaps_tracked";
            PreferredHeroMechanismKey = "super_typography";
            PreferredContinuityKey = "wrap_band_360";
            PreferredPatternKey = "swiss_dot_matrix";
            PreferFullBleedBrandGround = false;
            BrandSignatureGroundHex = "#F5F5F2";
            BrandSignatureAccentHex = "#111111";
            DefaultPriceTier = "premium";
            ForbiddenIconKeysCsv = "";
        }
    }

    public sealed class IndustryMatchResult
    {
        public IndustryDnaProfile Profile { get; set; }
        public double Confidence { get; set; }
        public int RawScore { get; set; }
        public string MatchReason { get; set; }
        public bool IsFallback { get; set; }

        public IndustryMatchResult()
        {
            Confidence = 0.0;
            RawScore = 0;
            MatchReason = "";
            IsFallback = true;
        }
    }

    /// <summary>
    /// 20 大商业行业包装设计蒸馏知识库（I01–I20，共 1,000 个真实标杆样本）。
    /// 提供零外部依赖的多字段加权路由、行业 DNA 查询、子盒叙事策划与 Prompt 注入块生成。
    /// </summary>
    public static class PackagingIndustryCatalog
    {
        private static readonly string[] ChineseNumerals = new string[]
        {
            "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖", "拾", "拾壹", "拾贰"
        };

        /// <summary>严格包含 20 个行业（I01..I20）的只读目录。</summary>
        public static readonly IndustryDnaProfile[] AllIndustries = BuildAllIndustries();

        /// <summary>V3 全量 100 行业只读目录（I01..I20 核心 20 行业 + I21..I100 扩展 80 行业，严格长度 100）。</summary>
        public static readonly IndustryDnaProfile[] All100Industries = BuildAll100Industries();

        private static IndustryDnaProfile[] BuildAll100Industries()
        {
            IndustryDnaProfile[] ext = PackagingIndustryCatalogExtended.Extended80Industries;
            IndustryDnaProfile[] combined = new IndustryDnaProfile[AllIndustries.Length + ext.Length];
            for (int i = 0; i < AllIndustries.Length; i++)
                combined[i] = AllIndustries[i];
            for (int i = 0; i < ext.Length; i++)
                combined[AllIndustries.Length + i] = ext[i];
            return combined;
        }

        private static IndustryDnaProfile[] BuildAllIndustries()
        {
            return new IndustryDnaProfile[]
            {
            new IndustryDnaProfile
            {
                IndustryId = "I01",
                CategoryKey = "earbuds",
                DisplayName = "音频与真无线耳机",
                DisplayNameEn = "Audio & True Wireless Earbuds",
                LegacyCategoryBucket = "earbuds",
                MappedSystemKey = "swiss_flagship",
                PreferredMotif = HeroMotifKind.ProductStage,
                WhitespaceMinPct = 45.0,
                WhitespaceMaxPct = 72.0,
                FocalAreaTargetPct = 34.0,
                MarginTargetPct = 9.0,
                TypeScaleRatio = 2.013,
                PaletteAName = "纯净实验室白",
                GroundHex = "#F5F5F2",
                SecondaryHex = "#E2E2DD",
                AccentHex = "#111111",
                InkHex = "#1C1C1E",
                UsageRatio = "70:18:7:5",
                PaletteBName = "声学暗夜石墨",
                AltGroundHex = "#141416",
                AltSecondaryHex = "#26272B",
                AltAccentHex = "#C8A96E",
                AltInkHex = "#F2F1EC",
                DefaultSubstrate = "coated_fbb",
                MaxTacPercent = 300.0,
                MatsudaTemplateId = "i",
                KobayashiMoodKey = "modern",
                PreferredTopologyKey = "swiss_poster_grid",
                SecondaryTopologyKey = "editorial_bleed_type",
                PreferredTypoLockupKey = "condensed_allcaps_tracked",
                PreferredHeroMechanismKey = "super_typography",
                PreferredContinuityKey = "inner_lid_story",
                PreferredPatternKey = "swiss_dot_matrix",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#ECEEF2",
                BrandSignatureAccentHex = "#151821",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "eco_leaf",
                RecommendedGrid = "3x3 居中锚点网格 / 瑞士 12 列不对称模块网格",
                TypographyCjk = "思源黑体 Bold / 苹方-简 中黑 / 汉仪旗黑（几何克制、避免毛笔花体）",
                TypographyLatin = "Neue Haas Grotesk / Inter / Helvetica Neue / Ndot 点阵体（工程感）",
                TrackingRule = "拉丁全大写副标 +0.06em 至 +0.14em；主型号 -0.02em；中文标题 0em 至 +0.04em",
                DominantStyles = new string[]
                    {
                        "精密极简科技风",
                        "北欧家居声学风",
                        "无塑环保纸塑原色风",
                        "透明工程与点阵美学",
                        "复古模拟声学与黑胶美学",
                        "潮流运动声学风",
                        "Hi-Fi 专业监听工具风"
                    },
                BoxStructures = new string[]
                    {
                        "精密阻尼天地盖硬盒（AirPods 基准）",
                        "无塑一体模压竹蔗纸浆盒（Sony OBM 基准）",
                        "撕拉纸条免覆膜抽拉封套盒",
                        "侧翻磁吸精装书型盒（Hi-Fi / 监听旗舰）",
                        "圆筒礼帽式/声学柱体纸筒（Topawards / LG Sound360）",
                        "模切镂空复古网罩窗口盒（Roberts Beacon）",
                        "一体折叠自锁瓦楞盒（无胶水无塑结构）",
                        "透明亚克力悬浮展示外仓（联名/潮牌限定）"
                    },
                CraftFinishes = new string[]
                    {
                        "无膜触感特种纸 + 局部光油 UV（凸显产品高光曲线）",
                        "干压/湿压竹蔗与再生纸浆模塑内托",
                        "精细盲压击凸/压凹（模拟声波纹或产品轮廓）",
                        "哑金/哑银/低卤电化铝冷烫",
                        "大豆油墨/水性单色油墨直印",
                        "FSC 认证未漂白原生牛皮/棉纤维纸",
                        "精密模切音孔/盲文触觉导引",
                        "可降解纸质防篡改撕拉封口条"
                    },
                ComplianceIcons = new string[]
                    {
                        "Bluetooth 蓝牙认证标识",
                        "Hi-Res Audio / Hi-Res Wireless 金标（如适用）",
                        "CE / FCC / RoHS / WEEE 回收图标",
                        "FSC 环保纸张认证标识",
                        "IPX4–IPX8 防尘防水等级标",
                        "Qi / MagSafe / USB-C 充电标识",
                        "SRRC / 3C / 电池回收分类标",
                        "LDAC / aptX Adaptive / Dolby Atmos 音频解码标"
                    },
                AntiPatterns = new string[]
                    {
                        "正面堆砌超过 4 个以上参数徽章与促销炸裂贴",
                        "使用廉价亮面覆膜 + PVC 吸塑透明托盘产生反光塑料感",
                        "高饱和荧光彩虹渐变底色与廉价霓虹发光特效",
                        "产品主图占比超过 70% 导致画面窒息无呼吸留白",
                        "未对齐的斜切贴纸、混乱混用 3 种以上字体家族",
                        "忽略阻尼开箱节奏，内托过紧需抠挖或附件散乱无分层",
                        "使用虚假 3D 金属假浮雕阴影替代真实光影与工艺压纹"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "极简消费电子耳机包装",
                        "无塑环保竹蔗纸浆盒",
                        "哑光特种纸触感",
                        "精密阻尼天地盖",
                        "居中产品主视觉",
                        "大面积克制留白",
                        "局部光油UV突出产品高光",
                        "瑞士网格严谨排版",
                        "声学盲压波纹肌理",
                        "柔和影棚顶侧光",
                        "工业级精确公差",
                        "无胶水免塑撕拉封条"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "minimalist TWS earbuds packaging",
                        "plastic-free molded bamboo pulp box",
                        "matte uncoated FSC paperboard",
                        "precision friction-fit rigid lid-and-base box",
                        "centered hero product photography",
                        "generous negative space",
                        "spot UV glossy product silhouette",
                        "Swiss grid technical typography",
                        "subtle debossed acoustic wave texture",
                        "soft diffused studio lighting",
                        "tight industrial tolerances",
                        "tear-strip paper seal eco unboxing"
                    },
                MatchKeywords = new string[]
                    {
                        "蓝牙耳机",
                        "无线耳机",
                        "真无线",
                        "降噪耳机",
                        "入耳式",
                        "头戴耳机",
                        "骨传导",
                        "音箱",
                        "耳塞",
                        "音频",
                        "声学",
                        "earbuds",
                        "tws",
                        "headphone",
                        "headphones",
                        "earphone",
                        "audio",
                        "speaker",
                        "anc",
                        "hifi",
                        "hi-res",
                        "ldac",
                        "airpods",
                        "soundbar"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "声学开章",
                        "静谧之域",
                        "律动初啼",
                        "无损真境",
                        "空间回响",
                        "续航随行",
                        "纤毫毕现",
                        "零感贴合"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "ACOUSTIC OVERTURE",
                        "ACTIVE SILENCE",
                        "DRIVER PRECISION",
                        "HI-RES LOSSLESS",
                        "SPATIAL FIELD",
                        "ENDURING POWER",
                        "MICRO DETAIL",
                        "FEATHER FIT"
                    },
                ClarificationQuestions = new string[]
                    {
                        "这款音频产品更偏向纯净实验室白（Apple/B&O 风）还是声学暗夜石墨（监听/旗舰暗黑风）？",
                        "包装结构计划采用阻尼天地盖硬盒，还是强调可持续环保的无塑竹蔗纸浆盒？",
                        "正面需要突出 Hi-Res 金标 / 主动降噪 dB 等级，还是保持极致克制只放品牌与产品图？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "极简消费电子真无线蓝牙耳机旗舰白盒，纯净实验室白特种纸(#F5F5F2)配#111111精密字标，58%大留白居中悬浮充电仓，局部亮UV与声学盲压波纹，瑞士3×3网格，柔和影棚顶侧光，Pentawards风格",
                        "暗黑石墨声学监听耳机精装磁吸盒，#141416哑光黑卡配#C8A96E哑金细线，48%留白居中耳机轮廓与极细声波暗纹，Neue Haas宽字距英文副标，克制高端工业质感",
                        "无塑环保竹蔗纸浆模压耳机盒，#DDD4C4原生未漂白纤维纸配#2E3A2F大豆墨单色直印，撕拉纸封条与FSC环保标，极简北欧生活声学美学，自然柔和侧光"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I02",
                CategoryKey = "wearable",
                DisplayName = "智能手机与可穿戴数码",
                DisplayNameEn = "Smartphones & Wearable Electronics",
                LegacyCategoryBucket = "wearable",
                MappedSystemKey = "swiss_flagship",
                PreferredMotif = HeroMotifKind.ProductStage,
                WhitespaceMinPct = 50.0,
                WhitespaceMaxPct = 74.0,
                FocalAreaTargetPct = 30.0,
                MarginTargetPct = 10.0,
                TypeScaleRatio = 2.056,
                PaletteAName = "钛金属极简冷白",
                GroundHex = "#F6F6F4",
                SecondaryHex = "#DFE1E4",
                AccentHex = "#4D4F54",
                InkHex = "#1C1C1E",
                UsageRatio = "76:14:5:5",
                PaletteBName = "曜石暗黑机能色",
                AltGroundHex = "#121315",
                AltSecondaryHex = "#26282E",
                AltAccentHex = "#D4AF37",
                AltInkHex = "#F2F2EE",
                DefaultSubstrate = "coated_fbb",
                MaxTacPercent = 300.0,
                MatsudaTemplateId = "i",
                KobayashiMoodKey = "quiet_luxury",
                PreferredTopologyKey = "swiss_poster_grid",
                SecondaryTopologyKey = "quiet_luxury_emboss",
                PreferredTypoLockupKey = "condensed_allcaps_tracked",
                PreferredHeroMechanismKey = "super_typography",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "swiss_dot_matrix",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F4F5F7",
                BrandSignatureAccentHex = "#4D4F54",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "eco_leaf",
                RecommendedGrid = "竖向黄金分割单轴网格 / 时尚杂志非对称网格",
                TypographyCjk = "苹方-简 / HarmonyOS Sans / MiSans / OPPO Sans（清晰稳重、中性科技感）",
                TypographyLatin = "SF Pro / Google Sans / Neue Haas Grotesk / Ndot 点阵体",
                TrackingRule = "主标题 -0.02em 至 +0.02em；腕表/AR奢品大写副标 +0.08em 至 +0.16em",
                DominantStyles = new string[]
                    {
                        "极致薄型无塑精密风",
                        "时尚奢品跨界联名风",
                        "光学折纸结构机关风",
                        "建筑感几何色块极简风",
                        "健康静奢穿戴美学",
                        "硬核运动户外工具风",
                        "国风礼赠文创限定风"
                    },
                BoxStructures = new string[]
                    {
                        "超薄阻尼天地盖（去充电头标准结构）",
                        "重型V型折纸重力自展开礼盒（Even Realities AR眼镜）",
                        "时装档案样品盒（Samsung x Maison Margiela）",
                        "长条形腕表抽屉礼盒（Apple Watch / Garmin）",
                        "圆柱/甜甜圈堆叠结构表盒（Moto 360 / NEOLOG）",
                        "六棱柱NFC互动灯光礼盒（ROG Phone 8 Pro）",
                        "双用环保包装盒（VR纸盒 / 收纳盒再利用）",
                        "传统博古架/中式多格锦盒（联名限量版）"
                    },
                CraftFinishes = new string[]
                    {
                        "100%无塑FSC再生纸板与纸质易撕封口",
                        "局部光油UV还原钛金属/玻璃镜片高光",
                        "特种压纹纸模拟织物/荔枝皮/缝线肌理",
                        "精密模压甘蔗渣与竹浆内托",
                        "低卤电化铝冷烫/哑金微烫",
                        "盲压击凸1:1产品真实轮廓",
                        "植物基/大豆油墨低耗墨直印",
                        "V槽精密模切90度硬挺直角"
                    },
                ComplianceIcons = new string[]
                    {
                        "IMEI / SN 条形码与容量标识区（集中背面底部）",
                        "5G / Wi-Fi 7 / eSIM / NFC 图标",
                        "CE / FCC / CCC / SRRC 无线核准",
                        "RoHS / WEEE / 锂电池环保回收标",
                        "FSC 可持续森林认证标识",
                        "IP68 / 5ATM / 10ATM 防水标（手表/穿戴）",
                        "Energy Star / 欧盟能效与可维修度评级",
                        "USB-C 充电与快充功率图标"
                    },
                AntiPatterns = new string[]
                    {
                        "正面印刷大面积跑分数字或处理器参数表格",
                        "外包厚重PVC热收缩塑料膜产生反光廉价感",
                        "过度堆砌厚泡沫与无用塑胶小隔板导致体积虚胖",
                        "忽视联名IP材质表达，仅生硬套印Logo贴纸",
                        "将IMEI贴纸与监管条码贴在正面破坏极简构图",
                        "高饱和渐变底图与刺眼荧光字体喧宾夺主",
                        "内盒过紧导致新机或镜片取出时易滑落摔损"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "超薄智能手机包装盒",
                        "精密阻尼天地盖",
                        "无塑FSC哑光纸板",
                        "1:1盲压产品轮廓",
                        "时尚穿戴设备礼盒",
                        "V槽硬挺直角工艺",
                        "大面积呼吸留白",
                        "局部光油突出钛金属",
                        "克制奢华科技美学",
                        "温和柔和自然影棚光",
                        "极简撕拉纸质封条",
                        "高级腕表级开箱仪式"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "ultra-slim smartphone packaging box",
                        "precision friction-fit rigid box",
                        "plastic-free FSC matte paperboard",
                        "1:1 debossed device silhouette",
                        "luxury wearable tech gift box",
                        "V-grooved sharp 90-degree edges",
                        "generous minimalist whitespace",
                        "spot UV titanium metallic sheen",
                        "quiet luxury tech aesthetic",
                        "soft diffused studio lighting",
                        "paper tear-strip security seal",
                        "watchmaker-grade unboxing ritual"
                    },
                MatchKeywords = new string[]
                    {
                        "智能手机",
                        "手机",
                        "智能手表",
                        "手表",
                        "手环",
                        "智能眼镜",
                        "AR眼镜",
                        "VR",
                        "穿戴",
                        "表带",
                        "智能戒指",
                        "钛金属",
                        "smartphone",
                        "smartwatch",
                        "watch",
                        "wearable",
                        "band",
                        "eyewear",
                        "smartglasses",
                        "ring",
                        "phone",
                        "titanium",
                        "amoled",
                        "5atm",
                        "gps"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "钛境启幕",
                        "精准授时",
                        "全天候守护",
                        "星轨导航",
                        "轻盈腕间",
                        "无界视野",
                        "静奢工艺",
                        "长效续航"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "TITANIUM EDITION",
                        "CHRONO PRECISION",
                        "VITAL SENSING",
                        "DUAL-BAND GPS",
                        "FEATHERWEIGHT",
                        "OPTICAL HORIZON",
                        "QUIET CRAFT",
                        "EXTENDED POWER"
                    },
                ClarificationQuestions = new string[]
                    {
                        "包装定位偏向极简科技冷白（Apple/Google 风）还是暗黑奢品表匣（高端腕表/AR 联名）？",
                        "是否需要为背面预留 IMEI/SN 条形码区、SRRC/CCC 及防水等级（IP68/5ATM）标准图标位？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "旗舰钛金属智能手表超薄阻尼天地盖，#F6F6F4极简冷白无塑FSC纸板配#4D4F54精密银灰字标，62%呼吸留白，居中1:1盲压表盘轮廓与局部UV高光，竖向黄金分割单轴网格",
                        "高端智能眼镜V型折纸自展开礼盒，#E8E2D7温润棉浆米特种纸配#2E4035深墨绿烫印，时装档案室静奢极简排版，宽字距大写英文副标，真实纸纤维肌理",
                        "曜石暗黑旗舰智能手机礼盒，#121315深哑黑触感卡纸配#D4AF37香槟金微烫边框，55%克制留白与极细参数线框，柔和轮廓光影，iF Design Award获奖美学"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I03",
                CategoryKey = "gaming",
                DisplayName = "电竞外设与电脑硬件",
                DisplayNameEn = "Gaming Peripherals & PC Hardware",
                LegacyCategoryBucket = "mouse",
                MappedSystemKey = "cyber_esports",
                PreferredMotif = HeroMotifKind.ProductStage,
                WhitespaceMinPct = 42.0,
                WhitespaceMaxPct = 66.0,
                FocalAreaTargetPct = 38.0,
                MarginTargetPct = 8.0,
                TypeScaleRatio = 2.065,
                PaletteAName = "暗夜竞技炭黑",
                GroundHex = "#121316",
                SecondaryHex = "#24272D",
                AccentHex = "#00B8FC",
                InkHex = "#F2F4F7",
                UsageRatio = "68:20:6:6",
                PaletteBName = "雷蛇黑绿标志盘",
                AltGroundHex = "#0F1011",
                AltSecondaryHex = "#222427",
                AltAccentHex = "#44D62C",
                AltInkHex = "#F4F5F2",
                DefaultSubstrate = "luxury_coated",
                MaxTacPercent = 320.0,
                MatsudaTemplateId = "I",
                KobayashiMoodKey = "dynamic",
                PreferredTopologyKey = "cyber_tech_blueprint",
                SecondaryTopologyKey = "swiss_poster_grid",
                PreferredTypoLockupKey = "giant_numeral_anchor",
                PreferredHeroMechanismKey = "super_typography",
                PreferredContinuityKey = "diecut_sleeve_reveal",
                PreferredPatternKey = "carbon_twill_45",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#0D1016",
                BrandSignatureAccentHex = "#00C2FF",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "eco_leaf",
                RecommendedGrid = "斜向动势切分网格 / 精密工具箱BOM模块网格",
                TypographyCjk = "汉仪旗黑 / 思源黑体 Heavy / 阿里妈妈方圆体（结构硬朗、几何利落）",
                TypographyLatin = "DIN Pro / Rajdhani / Eurostile / Space Grotesk / 等宽编码体",
                TrackingRule = "机甲/竞技大写副标 +0.08em 至 +0.16em；主型号 -0.01em 至 +0.02em",
                DominantStyles = new string[]
                    {
                        "暗夜克制电竞建筑风",
                        "无塑环保极简办公硬件风",
                        "重工机甲与铝厂极客风",
                        "复古桌面生活美学风",
                        "艺术家联名插画潮玩风",
                        "硬核模块化工程工具箱风",
                        "生物基环保再生硬件风"
                    },
                BoxStructures = new string[]
                    {
                        "厚重硬壳防撞飞行箱/铝箱礼盒（Angry Miao 基准）",
                        "双层磁吸翻盖书型盒 + 精密发泡/纸塑内胆",
                        "外箱变形功能复用盒（包装变鼠标垫/笔记本支架/理线盒）",
                        "蛋糕盒分层揭盖宝箱结构（Xbox Series X）",
                        "稻壳/竹纤维模压一体环保笔记本包装（Gigabyte / Lenovo）",
                        "FSC原色牛皮纸防震瓦楞自锁盒（Razer / Dell）",
                        "艺术插画套封 + 内层极简哑光黑硬盒（NuPhy / Finalmouse）",
                        "工程师模块化独立零件分舱箱（Wooting / Keychron）"
                    },
                CraftFinishes = new string[]
                    {
                        "哑黑防刮特种纸 + 局部光油UV凸显RGB光效或键帽高光",
                        "生物基稻壳/竹浆/100%非复合纸浆模塑缓冲",
                        "精密激光切口模压高密海绵/EPE替换为可回收纤维",
                        "低卤金属冷烫/镭射微线点缀（拒绝廉价满版彩虹膜）",
                        "高对比专色丝印（仅5-8%品牌强调色）",
                        "盲压击凸键盘配列线稿/品牌图腾",
                        "纸质提手与无胶水插舌锁扣结构",
                        "可拆卸防尘罩与磁吸配件分层盒"
                    },
                ComplianceIcons = new string[]
                    {
                        "8K Hz / 无线低延迟 / 蓝牙多模图标",
                        "Mac / Windows / Linux / PS5 / Xbox 兼容标",
                        "CE / FCC / RoHS / WEEE / 3C 认证",
                        "FSC 环保纸张 / 生物降解材质标",
                        "电池容量 / USB-C / 快充合规标",
                        "人体工学 / 轻量化克重（如 49g / 58g）清晰徽记",
                        "轴体类型色点标（红/茶/青/磁轴/光轴）",
                        "回收垃圾分类指引标识"
                    },
                AntiPatterns = new string[]
                    {
                        "过度廉价的红黑爆炸火焰与彩虹RGB假光污染背景",
                        "满屏堆砌15+个性能徽章贴纸与粗俗促销大字报",
                        "高光覆膜塑料壳 + 难拆热封硬质吸塑罩",
                        "大件笔记本/主机依然大量使用难降解EPS白泡沫",
                        "忽略不同SKU配列/轴体区分导致仓库与用户拿错",
                        "键帽与配件散装于普通薄透明塑料袋中毫无仪式感",
                        "字体混用尖锐哥特体、毛笔字与未来科技体超过三种"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "暗夜极简电竞外设包装",
                        "克制黑底荧光微光点缀",
                        "客制化机械键盘精装礼盒",
                        "硬壳铝合金工具箱开箱",
                        "局部UV键帽与金属反光",
                        "竹纤维稻壳环保笔记本包装",
                        "模块化工整配件分舱",
                        "等宽工程编号排版",
                        "复古奶油系桌面外设礼盒",
                        "高级哑光防刮特种纸",
                        "精密影棚轮廓光",
                        "留白克制的现代硬件美学"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "minimalist dark esports peripheral packaging",
                        "matte black box with subtle neon accent",
                        "custom mechanical keyboard luxury rigid box",
                        "industrial aluminum flight-case unboxing",
                        "spot UV glossy keycaps and metallic edge",
                        "biodegradable bamboo and rice-husk laptop packaging",
                        "modular organized accessory compartments",
                        "monospaced technical spec typography",
                        "retro cream desk-setup peripheral gift box",
                        "anti-scratch matte specialty paperboard",
                        "dramatic rim studio lighting",
                        "clean architectural hardware aesthetic"
                    },
                MatchKeywords = new string[]
                    {
                        "电竞",
                        "游戏外设",
                        "鼠标",
                        "键盘",
                        "显卡",
                        "主板",
                        "内存条",
                        "手柄",
                        "轴体",
                        "散热器",
                        "PC电源",
                        "机箱电源",
                        "外设",
                        "mouse",
                        "keyboard",
                        "gaming",
                        "esports",
                        "gpu",
                        "cpu",
                        "motherboard",
                        "controller",
                        "switch",
                        "8k",
                        "dpi",
                        "paw3950",
                        "gasket",
                        "cnc",
                        "razer"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "疾速响应",
                        "微米级追踪",
                        "轻量化骨架",
                        "战术阵列",
                        "核心超频",
                        "清脆反馈",
                        "暗夜续航",
                        "赛场校准"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "ULTRA RESPONSE",
                        "MICRON TRACKING",
                        "FEATHER CHASSIS",
                        "TACTICAL ARRAY",
                        "CORE OVERCLOCK",
                        "TACTILE SWITCH",
                        "STEALTH BATTERY",
                        "ARENA TUNED"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向克制暗夜炭黑+单一霓虹强调色（#00B8FC/#44D62C），还是复古工匠风客制化键帽美学？",
                        "盒型采用常规长条/方正天地盖，还是带有战术开箱仪式感的磁吸书型盒/硬壳箱？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "超轻量化无线电竞鼠标暗黑旗舰包装，#121316哑黑防刮触感卡配#00B8FC单一电光青细线与24度斜切分区，50%暗夜留白，无RGB火焰光污染，DIN Pro紧凑性能数据条，Red Dot获奖质感",
                        "75% CNC铝坨坨客制化机械键盘长条礼盒，深炭黑#171B26底色配精密工程点阵与等宽轴体参数表，克制局部镭射UV，高冷工业硬件工具美学",
                        "雷蛇黑绿美学风格无线手柄硬壳书型盒，#0F1011纯哑黑底配#44D62C极细边缘点缀与战术十字角标，稻壳环保缓冲内托视觉，强轮廓体积柔光"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I04",
                CategoryKey = "appliance",
                DisplayName = "智能小家电与桌面3C配件",
                DisplayNameEn = "Smart Small Appliances & Desktop 3C Accessories",
                LegacyCategoryBucket = "powerbank",
                MappedSystemKey = "swiss_flagship",
                PreferredMotif = HeroMotifKind.ProductStage,
                WhitespaceMinPct = 48.0,
                WhitespaceMaxPct = 72.0,
                FocalAreaTargetPct = 32.0,
                MarginTargetPct = 9.0,
                TypeScaleRatio = 2.105,
                PaletteAName = "博朗极简暖白",
                GroundHex = "#F5F4F0",
                SecondaryHex = "#DAD7D0",
                AccentHex = "#E85D04",
                InkHex = "#1C1B19",
                UsageRatio = "74:16:4:6",
                PaletteBName = "安克海蓝极简白",
                AltGroundHex = "#F8F9FA",
                AltSecondaryHex = "#E2E6EA",
                AltAccentHex = "#00A7E1",
                AltInkHex = "#181C20",
                DefaultSubstrate = "uncoated_offset",
                MaxTacPercent = 280.0,
                MatsudaTemplateId = "Y",
                KobayashiMoodKey = "modern",
                PreferredTopologyKey = "swiss_poster_grid",
                SecondaryTopologyKey = "quiet_luxury_emboss",
                PreferredTypoLockupKey = "condensed_allcaps_tracked",
                PreferredHeroMechanismKey = "super_typography",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "swiss_dot_matrix",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F5F4F0",
                BrandSignatureAccentHex = "#E85D04",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "eco_leaf",
                RecommendedGrid = "瑞士 12 列功能网格 / 日式器物留白中轴网格",
                TypographyCjk = "思源黑体 / 汉仪旗黑 / 苹方-简（克制清晰、居家温和感）",
                TypographyLatin = "Futura / Akzidenz-Grotesk / Neue Haas Grotesk / Inter / DIN",
                TrackingRule = "拉丁小家电副标 +0.06em 至 +0.12em；功率数字紧致 -0.02em 显干练",
                DominantStyles = new string[]
                    {
                        "博朗德系功能极简风",
                        "日式静奢生活器物风",
                        "无塑环保牛皮原浆风",
                        "透明赛博极客充能风",
                        "北欧温润家居美学风",
                        "交互叙事礼盒风",
                        "轻奢个护美学风"
                    },
                BoxStructures = new string[]
                    {
                        "100%无复合纯纸浆模塑外buffer一体化箱（BenQ 投影仪金奖基准）",
                        "功能复用环保纸盒（纸盒变柔光灯罩 oraimo / 变家具 Samsung）",
                        "易提拉防弯腰托盘箱（LG CordZero / 大件小家电）",
                        "永久复用奢华收纳硬盒（Dyson Supersonic / Airwrap）",
                        "极简FSC挂卡盒 + 大豆油墨直印（Anker / Belkin / UGREEN）",
                        "植纤环保花盆复用礼盒（Laifen 徕芬 Wave）",
                        "抽拉交互叙事纸盒（Anker PowerLine+ III 拉车隐喻）",
                        "模块化组合磁吸电池盒（QLON / Sharge）"
                    },
                CraftFinishes = new string[]
                    {
                        "100%非复合防水纸浆模塑（免胶无额外填充）",
                        "未漂白再生牛皮纸单色水性油墨直印",
                        "局部光油UV凸显金属拉丝/陶瓷釉面/透明外壳",
                        "精细盲压击凸/压凹产品几何轮廓",
                        "大豆油墨/植物基低VOC油墨",
                        "二维码数字说明书替代厚纸手册",
                        "植绒/棉感特种礼盒面纸（高端个护吹风机）",
                        "FSC认证可降解纸质挂孔取代塑料吊钩"
                    },
                ComplianceIcons = new string[]
                    {
                        "功率与快充标识（如 65W / 100W / 140W GaN / PD 3.1）",
                        "CE / FCC / UL / PSE / CCC 安全认证",
                        "Qi2 / MagSafe / Thunderbolt 4 / USB4 兼容标",
                        "能效等级 / IPX防水 / 航空可携带Wh标识（充电宝）",
                        "FSC 环保纸张与可回收分类标识",
                        "RoHS / WEEE 电子废弃物图标",
                        "电压电流参数表（集中背面底部清晰排布）",
                        "低噪音 dB / 负离子 / 吸力 Pa 核心单一指标（克制）"
                    },
                AntiPatterns = new string[]
                    {
                        "传统牛皮家电箱印满粗糙红蓝促销大字与杂乱线稿",
                        "重型小家电依赖易碎飞屑的EPS白色发泡聚苯乙烯",
                        "充电器与数据线正面堆满10个以上快充协议小黄标",
                        "高光覆膜塑料挂卡与极难剪开的超声波热封吸塑壳",
                        "忽略内部多刷头/多线材收纳，打开杂乱无序",
                        "小家电盒子毫无留白，渲染图硬生生顶满四边",
                        "过度装饰虚浮金色欧式花纹违背现代家居极简精神"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "极简智能小家电包装",
                        "博朗德系功能网格",
                        "日式静奢原木米白礼盒",
                        "100%一体纸浆模塑防震箱",
                        "无塑FSC牛皮纸单色印刷",
                        "桌面氮化镓快充极简白盒",
                        "优雅留白家居器物摄影",
                        "透明赛博充电宝暗灰礼盒",
                        "二维码极简信息层级",
                        "大豆油墨自然纤维肌理",
                        "柔和漫射日光影棚光",
                        "高精度工业产品渲染"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "minimalist smart home appliance packaging",
                        "Braun Dieter Rams functional grid",
                        "Japanese quiet luxury home object box",
                        "100% mono-material molded pulp protective box",
                        "plastic-free FSC kraft box single-color print",
                        "clean desktop GaN charger white retail box",
                        "generous whitespace editorial product photography",
                        "cyberpunk translucent power bank dark box",
                        "QR code minimal info hierarchy",
                        "soy ink natural paper fiber texture",
                        "soft diffused daylight studio lighting",
                        "crisp industrial hardware rendering"
                    },
                MatchKeywords = new string[]
                    {
                        "充电宝",
                        "移动电源",
                        "充电器",
                        "氮化镓",
                        "快充",
                        "数据线",
                        "扩展坞",
                        "小家电",
                        "加湿器",
                        "台灯",
                        "吹风机",
                        "电动牙刷座",
                        "路由器",
                        "桌面配件",
                        "电源",
                        "插线板",
                        "桌面收纳",
                        "powerbank",
                        "charger",
                        "gan",
                        "adapter",
                        "cable",
                        "hub",
                        "dock",
                        "appliance",
                        "lamp",
                        "router",
                        "desk",
                        "100w",
                        "140w",
                        "pd3",
                        "qi2"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "能量核心",
                        "疾速补能",
                        "温控护航",
                        "桌面秩序",
                        "多口协同",
                        "出行轻装",
                        "静音运行",
                        "持久信赖"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "POWER CORE",
                        "RAPID CHARGE",
                        "THERMAL GUARD",
                        "DESK ORDER",
                        "MULTI-PORT HUB",
                        "TRAVEL READY",
                        "SILENT DRIVE",
                        "BUILT TO LAST"
                    },
                ClarificationQuestions = new string[]
                    {
                        "视觉调性更偏向博朗德系暖白+信号橙（#E85D04），还是安克现代海蓝洁净白（#00A7E1）？",
                        "是否需要在正面突出核心功率数字（如 100W / 140W GaN），并预留航空 Wh/CCC/UL 合规带？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "博朗德系功能极简100W氮化镓充电器包装，#F5F4F0暖白特种纸配#DAD7D0冷灰结构线与克制#E85D04信号橙小圆点，62%留白，Futura清晰功率大数字排版，日式器物中轴网格",
                        "桌面智能小家电一体纸浆模塑环保包装盒，未漂白原浆质感配深炭大豆油墨精密轮廓线稿，克制工业说明书式参数栏，无多余塑料吸塑，iF Design Award美学",
                        "安克海蓝风格双向快充移动电源旗舰彩盒，#F8F9FA纯净白底配#00A7E1几何微弧色带，居中金属质感机身主视觉，正面仅留100W核心标与产品名，背面规范安全认证矩阵"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I05",
                CategoryKey = "skincare",
                DisplayName = "护肤与院线功能美妆",
                DisplayNameEn = "Skincare & Clinical Cosmeceuticals",
                LegacyCategoryBucket = "beauty",
                MappedSystemKey = "editorial_beauty",
                PreferredMotif = HeroMotifKind.EditorialType,
                WhitespaceMinPct = 38.0,
                WhitespaceMaxPct = 62.0,
                FocalAreaTargetPct = 32.0,
                MarginTargetPct = 10.5,
                TypeScaleRatio = 1.618,
                PaletteAName = "无菌临床白与钛银",
                GroundHex = "#F6F7F5",
                SecondaryHex = "#E2E5E1",
                AccentHex = "#3C5E8C",
                InkHex = "#1C2126",
                UsageRatio = "68:18:8:6",
                PaletteBName = "药房琥珀棕与原纸米",
                AltGroundHex = "#EFE8DC",
                AltSecondaryHex = "#7A4824",
                AltAccentHex = "#3B4A3F",
                AltInkHex = "#1E1B18",
                DefaultSubstrate = "uncoated_offset",
                MaxTacPercent = 280.0,
                MatsudaTemplateId = "i",
                KobayashiMoodKey = "elegant",
                PreferredTopologyKey = "apothecary_label_grid",
                SecondaryTopologyKey = "quiet_luxury_emboss",
                PreferredTypoLockupKey = "giant_numeral_anchor",
                PreferredHeroMechanismKey = "data_infographic_spec",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "copper_etch_grid",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F4F6F9",
                BrandSignatureAccentHex = "#1D4E89",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "eco_leaf",
                RecommendedGrid = "12列瑞士科学网格 / 中轴药剂师标签网格（含底部横线数据栏）",
                TypographyCjk = "纤细高重心现代黑体 / 定制瘦长宋体（如思源黑体 Light-Medium、方正悠宋、观夏系定制宋），字距微扩营造学术感与清冷感",
                TypographyLatin = "新格罗特无衬线体或人文几何衬线（如 Neue Haas Grotesk、Helvetica Now、Suisse Int'l、Didot/Baskerville 药房变体）",
                TrackingRule = "拉丁全大写副标字距 +0.08em 至 +0.18em；成分百分比与规格数字采用等宽对齐（tabular-nums）；中文主标字距 +0.04em 至 +0.12em",
                DominantStyles = new string[]
                    {
                        "临床实验室极简主义（Lab-Chic Clinical Minimalism）",
                        "药剂师琥珀瓶人文风（Apothecary Archival）",
                        "静音奢华生物科技风（Quiet Luxury Biotech）",
                        "无塑再生环保纸浆叙事（Circular Eco-Sculpture）",
                        "东方植萃温润留白美学（Modern Eastern Botanical Zen）",
                        "色块化屏障功能科普风（Color-Coded Barrier Pop）"
                    },
                BoxStructures = new string[]
                    {
                        "单管竖向管盒（带内折卡槽固定滴管瓶）",
                        "无胶水插舌再生纸盒（Glueless Origami Carton）",
                        "可替换内芯双层重壁膏霜罐（Refillable Heavy-Wall Jar）",
                        "真空按压双腔精华外盒（Dual-Chamber Airless Box）",
                        "干湿植物纤维湿压模塑纸托翻盖盒（Ecoform Molded Pulp Clamshell）",
                        "防紫外琥珀玻璃滴管瓶直装筒盒",
                        "斜开磁吸临床疗程礼盒（含安瓶分格纸衬）",
                        "极薄无外箱瓦楞直邮自保护盒（Ship-Ready Layered Corrugate）"
                    },
                CraftFinishes = new string[]
                    {
                        "FSC 未涂布棉感特种纸 + 大豆植物油墨印刷",
                        "盲压击凸分子结构/活性百分比（Blind Deboss / Emboss）",
                        "极细哑光冷烫银/香槟金（Matte Foil Stamping）",
                        "触感哑光橡胶漆 / 磨砂釉面玻璃喷涂（Soft-Touch / Frosted Spray）",
                        "PCR 再生塑料与 LiquiForm 吹灌一体减塑工艺",
                        "原木边角料余材加工瓶盖（Upcycled Wood Cap）",
                        "单一材质 HDPE/PP/铝制可回收结构",
                        "局部逆向 UV 与细微点阵压纹增强抓握阻尼"
                    },
                ComplianceIcons = new string[]
                    {
                        "INCI 全成分表与活性成分浓度标识",
                        "PAO 开封后使用期限图标（6M / 12M）",
                        "FSC 森林认证与可回收标志（Möbius Loop / 铝/玻璃回收号）",
                        "Vegan / Cruelty-Free 纯素无动物实验标",
                        "敏感肌/皮肤科医生测试认证（Dermatologist Tested）",
                        "中国 NMPA 备案号 / 净含量（e 30 mL / 1.0 fl. oz.）",
                        "盲文压印标识（无障碍设计趋势）"
                    },
                AntiPatterns = new string[]
                    {
                        "避免大面积高饱和荧光粉/霓虹色稀释院线功效信任感",
                        "避免过度金属电镀镜像镜面与多层无意义塑料内托造成过度包装反感",
                        "避免将功效名称、英文装饰、印章徽章同时堆砌至无呼吸感（留白低于 25%）",
                        "避免使用廉价闪粉、夸张水滴 3D 渲染替代克制的成分可视化与微距材质表现",
                        "避免忽视滴管/真空泵防光氧化功能与标签在浴室潮湿环境的耐水抗油表现"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "临床实验室极简",
                        "成分可视化排版",
                        "药剂师琥珀玻璃",
                        "静音奢华哑光",
                        "棉感特种纸盲压",
                        "可替换内芯结构",
                        "留白 45%-55%",
                        "瑞士科学网格",
                        "东方植萃温润",
                        "生物科技冷调光影",
                        "低饱和灰白与鼠尾草绿",
                        "植物油墨环保"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "clinical lab-chic skincare packaging",
                        "apothecary amber glass dropper",
                        "quiet luxury biotech cosmetic box",
                        "swiss typographic grid label",
                        "blind deboss uncoated cotton paper",
                        "refillable heavy-wall cream jar",
                        "high whitespace minimalist layout",
                        "active ingredient percentage hierarchy",
                        "molded bamboo pulp clamshell",
                        "frosted matte glass soft diffused lighting",
                        "FSC soy ink sustainable carton",
                        "tactile ceramic glaze finish"
                    },
                MatchKeywords = new string[]
                    {
                        "护肤",
                        "精华",
                        "面霜",
                        "乳液",
                        "爽肤水",
                        "洁面",
                        "防晒",
                        "眼霜",
                        "面膜",
                        "院线",
                        "医美",
                        "玻尿酸",
                        "早C晚A",
                        "烟酰胺",
                        "修护",
                        "抗老",
                        "美妆",
                        "化妆品",
                        "skincare",
                        "serum",
                        "cream",
                        "toner",
                        "cleanser",
                        "sunscreen",
                        "mask",
                        "cosmeceutical",
                        "derma",
                        "clinical",
                        "niacinamide",
                        "retinol",
                        "hyaluronic",
                        "inci",
                        "pao"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "净澈唤醒",
                        "核心活性",
                        "深层沁润",
                        "屏障修护",
                        "夜间焕新",
                        "院线精粹",
                        "植萃平衡",
                        "温润封存"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "CLARIFYING START",
                        "ACTIVE COMPLEX",
                        "DEEP HYDRATION",
                        "BARRIER REPAIR",
                        "NIGHT RENEWAL",
                        "CLINICAL ESSENCE",
                        "BOTANICAL CALM",
                        "SEALED CARE"
                    },
                ClarificationQuestions = new string[]
                    {
                        "品牌调性偏临床无菌药房极简白（如 The Ordinary / SkinCeuticals），还是琥珀棕棉纸植萃院线（如 Aesop）？",
                        "正面是否需要放大核心成分浓度数字，并在背面严格预留 INCI 全成分、PAO 开盖期与 NMPA 合规区？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "无菌临床院线修护精华单管竖盒，#F6F7F5临床哑白FSC棉纸配#3C5E8C理性药房蓝与极细钛银分割线，IBM Plex Mono浓度编号，54%高级留白，盲压分子结构线条，瑞士科学12列网格",
                        "药房琥珀棕美学植萃面霜无胶折纸盒，#EFE8DC未涂布原纸米配#7A4824焦糖棕与#3B4A3F鼠尾草墨绿，中轴药剂师标签排版，大豆油墨印制，克制干净无闪粉",
                        "极简透明感高纯度保湿精华精装礼盒，细线条植物拱门蚀刻插画，55%呼吸空间，柔光磨砂玻璃瓶质感主视觉，零荧光粉，优雅高级医学美妆编辑风"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I06",
                CategoryKey = "cosmetics",
                DisplayName = "彩妆与高定国潮美妆",
                DisplayNameEn = "Color Cosmetics, Couture & Neo-Chinese Beauty",
                LegacyCategoryBucket = "beauty",
                MappedSystemKey = "neo_chinese_luxury",
                PreferredMotif = HeroMotifKind.CelestialMoon,
                WhitespaceMinPct = 30.0,
                WhitespaceMaxPct = 56.0,
                FocalAreaTargetPct = 38.0,
                MarginTargetPct = 9.5,
                TypeScaleRatio = 1.650,
                PaletteAName = "黛玉青绿与微金浮雕",
                GroundHex = "#1E3B37",
                SecondaryHex = "#345952",
                AccentHex = "#CFA863",
                InkHex = "#F5EFE3",
                UsageRatio = "56:22:14:8",
                PaletteBName = "高定黑曜与香槟拉丝金",
                AltGroundHex = "#161618",
                AltSecondaryHex = "#2E2E32",
                AltAccentHex = "#C9A66B",
                AltInkHex = "#F7F4EE",
                DefaultSubstrate = "luxury_coated",
                MaxTacPercent = 320.0,
                MatsudaTemplateId = "X",
                KobayashiMoodKey = "gorgeous",
                PreferredTopologyKey = "monogram_pattern_frame",
                SecondaryTopologyKey = "editorial_bleed_type",
                PreferredTypoLockupKey = "serif_contrast_editorial",
                PreferredHeroMechanismKey = "monogram_emblem",
                PreferredContinuityKey = "inner_lid_story",
                PreferredPatternKey = "monogram_diamond_lattice",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#1A171A",
                BrandSignatureAccentHex = "#D4AF6A",
                DefaultPriceTier = "masstige",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "对称高定珠宝展柜网格 / 非对称时装画报拼贴网格 / 东方窗格多宝格网格",
                TypographyCjk = "定制瘦金/宋体/篆刻融合标（如花西子、毛戈平、彩棠系典雅衬线），兼顾东方碑刻仪态与现代几何辨识",
                TypographyLatin = "高对比度时装衬线（Didot、Bodoni、Ogg）或先锋加粗几何无衬线（Futura、Avant Garde、定制锐角标）",
                TrackingRule = "高定英文品牌字距 +0.12em 至 +0.24em 制造时装屋张力；色号编码清晰紧凑 +0.04em；国潮竖排中文保持字行呼吸比 1:1.6",
                DominantStyles = new string[]
                    {
                        "高定雕塑可替换珠宝风（Heirloom Couture Refillable）",
                        "新中式非遗微雕国潮风（Neo-Chinese Heritage Craft）",
                        "清雅宋风现代留白彩妆（Modern Song Minimalism）",
                        "人体工学包容性触感派（Inclusive Ergonomic Design）",
                        "少女巴洛克浮雕收藏系（Rococo Collectible Fantasy）",
                        "先锋赛博金属与解构时装风（Avant-Garde Metallic Runway）"
                    },
                BoxStructures = new string[]
                    {
                        "重工漆面磁吸翻盖唇膏硬盒（Lacquer Magnetic Box）",
                        "仿古书匣/宋韵多宝格分层礼盒（Scroll/Booklet Collector Box）",
                        "金属外壳可替换口红芯结构（Heirloom Refillable Metal Case）",
                        "高透亚克力立体浮雕眼影盘（Sculpted Relief Compact）",
                        "人体工学防滑球盖液体腮红盒（Ergonomic Easy-Grip Box）",
                        "滑盖金属香烟盒式铝制彩妆匣（Cigarette-Case Compact）",
                        "三角形/棱镜异形折纸卡盒（Geometric Prism Carton）",
                        "透明泡泡袋/拉链塑封彩妆体验包（Padded Bubble Pouch）"
                    },
                CraftFinishes = new string[]
                    {
                        "多层深度 3D 立体微雕模具 + 双色注塑浮雕（Micro-Carved Relief）",
                        "高定烤漆与 Saffiano 十字压纹皮革覆面（Lacquer / Leatherette）",
                        "宋锦/植绒/丝绸织物包覆盒面工艺（Brocade / Flocking）",
                        "电镀古金/液态铬/阳极氧化铝件（Vacuum Metallization / Anodized）",
                        "激光全息镭射烫金与局部光油对比（Holographic Foil / Spot UV）",
                        "软触感硅胶涂层防滑握持工艺（Tactile Silicone Grip）",
                        "精细开窗展现色号真实膏体/亮片质感",
                        "哑光压凹与防伪钢印徽标"
                    },
                ComplianceIcons = new string[]
                    {
                        "色号名与色块直观贴标（Shade Swatch & Code）",
                        "PAO 开封使用期限图标（6M / 12M / 24M）",
                        "无障碍易开认证（Arthritis Foundation Ease of Use 等）",
                        "净含量（Net Wt. 3.5 g / 0.12 oz.）与批号喷码",
                        "纯素/无动物实验标（Cruelty-Free / Vegan）",
                        "可替换内芯指引箭头（Refill Instruction Icon）"
                    },
                AntiPatterns = new string[]
                    {
                        "避免国潮设计生搬硬套大红大黄龙凤剪纸而缺乏当代工艺克制与色彩高级感",
                        "避免重工电镀塑料外壳手感轻飘空心、卡扣松动或指纹油污灾难",
                        "避免色号标识字号过小藏在盒底，导致零售货架和电商盲选困难",
                        "避免忽视手部障碍、美甲用户及低视力人群的开启阻尼与字标对比度",
                        "避免过度不可拆解复合亮片卡纸盒无法回收造成环保差评"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "高定金属可替换唇膏",
                        "新中式微雕浮雕",
                        "宋韵清雅留白",
                        "黑金漆面磁吸盒",
                        "立体几何建筑感外壳",
                        "巴洛克浮雕少女收集",
                        "人体工学包容性设计",
                        "丝绒织物与哑光烫金",
                        "时装屋大片光影",
                        "高对比衬线字标",
                        "色号色卡可视化",
                        "珠宝级开合仪式感"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "couture refillable metal lipstick case",
                        "sculpted micro-relief compact",
                        "neo-chinese heritage beauty packaging",
                        "modern song dynasty minimalism",
                        "ergonomic inclusive makeup packaging",
                        "luxury lacquered magnetic gift box",
                        "saffiano leatherette embossed cosmetic",
                        "chrome avant-garde runway beauty",
                        "heirloom aluminum vanity object",
                        "high-contrast fashion serif typography",
                        "tactile silicone grip matte finish",
                        "collectible art-object palette"
                    },
                MatchKeywords = new string[]
                    {
                        "彩妆",
                        "口红",
                        "唇膏",
                        "唇釉",
                        "粉底",
                        "气垫",
                        "眼影",
                        "腮红",
                        "眉笔",
                        "散粉",
                        "高光",
                        "国潮美妆",
                        "花西子",
                        "定妆",
                        "化妆盒",
                        "cosmetics",
                        "makeup",
                        "lipstick",
                        "foundation",
                        "cushion",
                        "eyeshadow",
                        "blush",
                        "highlighter",
                        "powder",
                        "couture",
                        "palette"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "点绛朱唇",
                        "浮雕织锦",
                        "青绿山河",
                        "香槟微光",
                        "丝绒雾面",
                        "流光定格",
                        "东方粉黛",
                        "高定典藏"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "VERMILION ROUGE",
                        "RELIEF BROCADE",
                        "CELADON HILLS",
                        "CHAMPAGNE GLOW",
                        "VELVET MATTE",
                        "LUMINOUS FINISH",
                        "ORIENTAL BLOOM",
                        "COUTURE ARCHIVE"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向东方青绿微金国潮（黛玉青绿#1E3B37+哑金浮雕），还是巴黎时装屋黑曜香槟金（#161618）？",
                        "外盒是否需要直观露出色号贴标与易开启无障碍结构设计提示？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "高定国潮彩妆眼影盘多宝格磁吸礼盒，#1E3B37黛玉青绿特种纸配#CFA863哑香槟金3D微雕云纹浮雕，Didot配定制纤细宋体，45%优雅留白，避开大红大黄龙凤土味，高级东方珠宝展柜美学",
                        "高定黑曜拉丝金唇膏礼盒，#161618哑光炭黑烤漆触感盒配#C9A66B极细双框烫金，居中克制色号色块徽章，巴黎时尚画报排版，柔和高级影棚光影",
                        "丝绒质感气垫粉底精致正方形硬盒，Saffiano压纹特种纸配极细盲压浮雕花窗图案，高级克制金属质感，零廉价电镀反光"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I07",
                CategoryKey = "fragrance",
                DisplayName = "香水香薰与家居嗅觉",
                DisplayNameEn = "Fine Fragrance, Niche Perfume & Home Scent",
                LegacyCategoryBucket = "beauty",
                MappedSystemKey = "editorial_beauty",
                PreferredMotif = HeroMotifKind.EditorialType,
                WhitespaceMinPct = 42.0,
                WhitespaceMaxPct = 68.0,
                FocalAreaTargetPct = 30.0,
                MarginTargetPct = 11.5,
                TypeScaleRatio = 1.600,
                PaletteAName = "奶油纸箱与丝带曜黑",
                GroundHex = "#F2EBDD",
                SecondaryHex = "#E2D6C1",
                AccentHex = "#8F7E66",
                InkHex = "#181715",
                UsageRatio = "68:16:6:10",
                PaletteBName = "禅酷玄黑与生铁银灰",
                AltGroundHex = "#161618",
                AltSecondaryHex = "#3A3C40",
                AltAccentHex = "#B7A68F",
                AltInkHex = "#F2F0EC",
                DefaultSubstrate = "uncoated_offset",
                MaxTacPercent = 280.0,
                MatsudaTemplateId = "V",
                KobayashiMoodKey = "quiet_luxury",
                PreferredTopologyKey = "monogram_pattern_frame",
                SecondaryTopologyKey = "quiet_luxury_emboss",
                PreferredTypoLockupKey = "serif_contrast_editorial",
                PreferredHeroMechanismKey = "guilloche_pattern",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "guilloche_fine",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#1D2824",
                BrandSignatureAccentHex = "#C8A464",
                DefaultPriceTier = "luxury",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "中心椭圆形徽章框网格 / 工业档案打印单网格 / 书籍封面比例对称网格",
                TypographyCjk = "修长高雅人文宋体 / 书法飞白与篆印字标（如观夏定制宋、闻献甲骨结绳标），以留白气韵替代直白堆砌",
                TypographyLatin = "复古药房/打字机等宽体（Courier / American Typewriter）、高对比文学衬线（Garamond / Caslon / Didot）或极简无衬线（Futura / Helvetica）",
                TrackingRule = "拉丁古典大写品牌字距 +0.10em 至 +0.22em；打字机标签正文保持自然松弛行距 1.5；中文香调诗句竖排保持充裕行宽",
                DominantStyles = new string[]
                    {
                        "北欧极简药瓶磁吸美学（Scandinavian Apothecary Monolith）",
                        "东方禅酷建筑解构风（BOLD-ZEN Architectural Brutalism）",
                        "巴黎古典椭圆形插画档案风（Parisian Archival Oval & Apothecary）",
                        "东方诗意陶瓷留白疗愈风（Modern Eastern Poetic Ceramic）",
                        "打字机工业实验标签风（Industrial Lab Specimen Label）",
                        "反叛失序先锋雕塑风（Deconstructed Avant-Garde Object）"
                    },
                BoxStructures = new string[]
                    {
                        "厚壁高透水晶玻璃扁瓶 + 磁吸电木黑盖（Weighted Magnetic Cap）",
                        "天地盖丝带抽屉精装礼盒配湿压纸浆托（Ribbon Rigid Box）",
                        "手工吹制釉面/粗陶烛杯配可复用黄铜熄火盖（Ceramic Vessel & Brass Lid）",
                        "湿压模塑纸浆海报展开式环保邮寄盒（Unfolding Molded Pulp Mailer）",
                        "可挂包饰便携香氛替换外壳（Wearable Charm Refillable）",
                        "原木滑动抽屉珍藏盒（Wooden Collector Box）",
                        "瓦楞纸筒/可降解纸管香氛蜡烛筒（Recycled Paper Cylinder）",
                        "复古铜版画折页试香书匣（Discovery Set Book Box）"
                    },
                CraftFinishes = new string[]
                    {
                        "棉质/麻质未涂布特种纸贴标 + 手工撕边/毛边（Cotton Rag Label）",
                        "活字凸版印刷与深盲压压凹（Letterpress / Deep Blind Deboss）",
                        "高透玻璃厚底浮雕徽章与冷蚀磨砂（Glass Embossing / Acid Etch）",
                        "天然蜡封与麻绳/棉织带手系收口（Wax Seal & Cotton Ribbon）",
                        "天然原石/熔岩/水泥/陶瓷窑变肌理容器（Raw Stone / Ceramic Glaze）",
                        "手打可变信息打字机标签现场贴标仪式（On-Demand Personalized Label）",
                        "零塑料热缩膜与单一材质模塑纸内衬"
                    },
                ComplianceIcons = new string[]
                    {
                        "香型浓度标识（Eau de Parfum / Extrait / Eau de Toilette / Diffuser）",
                        "净含量公英制（50 mL / 1.7 fl. oz. 或 190 g / 6.5 oz.）",
                        "易燃品警示符号与蜡烛安全燃烧图标（Flame / Trim Wick）",
                        "酒精含量（e.g. 80% Vol.）及批次溯源码",
                        "可回收玻璃/金属盖分类图标",
                        "调香师署名与产地标注（Made in Grasse / France / China）"
                    },
                AntiPatterns = new string[]
                    {
                        "避免使用廉价刺眼的荧光色塑料喷头与过度厚重的泡沫塑料内托",
                        "避免复制“金色蝴蝶结+渐变紫花瓣”的过时商场香水套路",
                        "避免香氛标签在精油渗漏后起泡脱胶、油墨晕染",
                        "避免为了追求奇异造型而导致瓶身重心不稳易倾倒碎裂",
                        "避免用冗长形容词海报遮蔽玻璃折射与嗅觉想象留白空间"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "北欧极简厚底香水瓶",
                        "东方禅酷粗野雕塑",
                        "打字机定制实验室标签",
                        "巴黎复古椭圆铜版画",
                        "手工粗陶蜡烛器皿",
                        "宣白青瓷东方留白",
                        "黑磁吸圆球瓶盖",
                        "湿压纸浆展开礼盒",
                        "玻璃琥珀折射光影",
                        "高雅文学出版物排版",
                        "蜡封棉纸触感",
                        "家居空间雕塑摆件"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "niche perfume minimalist heavy glass",
                        "scandinavian apothecary magnetic cap",
                        "typewriter specimen personalized label",
                        "parisian archival oval crest label",
                        "zen brutalist architectural fragrance",
                        "handmade ceramic scented candle vessel",
                        "molded pulp unfolding eco mailer",
                        "editorial book-cover fragrance box",
                        "warm sunlit glass refraction shadows",
                        "cotton rag letterpress debossed label",
                        "collectible sculptural home scent",
                        "high whitespace quiet luxury perfume"
                    },
                MatchKeywords = new string[]
                    {
                        "香水",
                        "香薰",
                        "香氛",
                        "香薰蜡烛",
                        "扩香",
                        "无火香薰",
                        "精油",
                        "线香",
                        "藤条",
                        "调香",
                        "古龙水",
                        "淡香精",
                        "沙龙香",
                        "香膏",
                        "fragrance",
                        "perfume",
                        "scent",
                        "candle",
                        "diffuser",
                        "edp",
                        "edt",
                        "extrait",
                        "cologne",
                        "aromatherapy",
                        "incense",
                        "olfactory"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "前调初遇",
                        "木质中章",
                        "琥珀尾韵",
                        "雨后松林",
                        "白茶微风",
                        "晚香夜曲",
                        "琥珀暮色",
                        "典藏手记"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "TOP NOTES",
                        "WOODY HEART",
                        "AMBER BASE",
                        "PINE AFTER RAIN",
                        "WHITE TEA BREEZE",
                        "TUBEROSE NOCTURNE",
                        "DUSK AMBER",
                        "ARCHIVE JOURNAL"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向欧洲沙龙奶油纸箱+打字机贴签（Byredo/Le Labo 风），还是东方禅意玄黑棉纸（观夏/禅香风）？",
                        "瓶盒规格是否需注明 EDP/Extrait 浓度、50mL/1.7fl.oz 以及易燃/剪烛芯安全微图标？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "欧洲沙龙香水极简奶油棉纸天地盖，#F2EBDD温润未涂布特种纸配#181715曜黑打字机等宽贴签，60%高克制留白，棉麻毛边质感与深盲压印章，宽字距双语编目排版，Pentawards金奖气质",
                        "东方禅酷香薰蜡烛粗陶杯精装硬盒，#161618玄黑铁灰棉纸配#B7A68F哑铜细线与诗意中文竖排，极简建筑光影，无多余碎花渐变",
                        "木质调无火香薰礼盒包装设计，深盲压植物枝脉肌理，双细线画廊级居中海报标贴，手工棉织带细节，Topawards Asia静奢极简美学"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I08",
                CategoryKey = "personal_care",
                DisplayName = "个人洗护与口腔护理",
                DisplayNameEn = "Personal Care, Haircare, Bodycare & Oral Care",
                LegacyCategoryBucket = "beauty",
                MappedSystemKey = "editorial_beauty",
                PreferredMotif = HeroMotifKind.EditorialType,
                WhitespaceMinPct = 34.0,
                WhitespaceMaxPct = 60.0,
                FocalAreaTargetPct = 36.0,
                MarginTargetPct = 9.5,
                TypeScaleRatio = 1.650,
                PaletteAName = "复古薄荷银与墨绿药房",
                GroundHex = "#F2F0EA",
                SecondaryHex = "#1D4D3E",
                AccentHex = "#C83E32",
                InkHex = "#181B1A",
                UsageRatio = "56:24:12:8",
                PaletteBName = "现代像素白与多巴胺功能色",
                AltGroundHex = "#FFFFFF",
                AltSecondaryHex = "#E8ECEF",
                AltAccentHex = "#E85D2A",
                AltInkHex = "#1A1A1A",
                DefaultSubstrate = "uncoated_offset",
                MaxTacPercent = 280.0,
                MatsudaTemplateId = "L",
                KobayashiMoodKey = "chic",
                PreferredTopologyKey = "apothecary_label_grid",
                SecondaryTopologyKey = "swiss_poster_grid",
                PreferredTypoLockupKey = "tabular_mono_data",
                PreferredHeroMechanismKey = "data_infographic_spec",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "copper_etch_grid",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F4F7FA",
                BrandSignatureAccentHex = "#245C7A",
                DefaultPriceTier = "masstige",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "货架像素色块矩阵网格 / 浴室竖向功能直读网格 / 药房居中复古标签网格",
                TypographyCjk = "清晰现代功能黑体 / 优雅和风竖排衬线（如思源黑体 Bold/Medium、一发一卡系日式铭文），兼顾浴室水汽中远距辨识",
                TypographyLatin = "高识别加粗几何无衬线（Inter/Neue Haas/Circular）或复古口腔药房衬线（Clarendon/Bodoni/Baskerville），形成洗护货架像素矩阵",
                TrackingRule = "拉丁功能分类全大写字距 +0.08em 至 +0.16em；中文功效标题紧凑有力 +0.02em；成分与容量清晰对齐",
                DominantStyles = new string[]
                    {
                        "高阶浴室雕塑替换装美学（Heirloom Refillable Bathroom Object）",
                        "色彩像素网格现代药房风（Color-Field Apothecary Grid）",
                        "复古意式铝管口腔奢护风（Vintage Italian Oral Care Tube）",
                        "无塑零废可降解创新材料派（Zero-Waste Biomaterial / Waterless）",
                        "面护级极简身体护理风（Skincare-Grade Body Minimalism）",
                        "多巴胺快消悦己潮玩口腔风（Playful Dopamine FMCG Care）"
                    },
                BoxStructures = new string[]
                    {
                        "可循环铝外壳 + 微生物降解内芯（Aluminum Case & Vivomer Pod）",
                        "防滚平背镶嵌式淋浴泵瓶（Flat-Back Tessellated Shower Bottle）",
                        "可卷压复古金属铝管牙膏与护手霜（Collapsible Aluminum Tube）",
                        "可替换漱口水/牙片玻璃瓶（Refillable Glass Oral Care Jar）",
                        "防水可溶解木浆膜片旅行沐浴袋（Waterless Dissolvable Pouch）",
                        "盲文/防滑触觉凹槽无障碍洗发水瓶（Tactile Ridge Universal Bottle）",
                        "便携小彩弹/次抛条装漱口水盒（Single-Dose Capsule Box）",
                        "无外箱极简信箱扁平补充装（Letterbox-Friendly Refill Pack）"
                    },
                CraftFinishes = new string[]
                    {
                        "单一材质可回收 HDPE 牙膏软管（突破传统铝塑复合不可回收难题）",
                        "100% PCR 海洋/消费后再生哑光软触瓶体",
                        "可回收阳极氧化铝永久外壳 + 粉末静电喷涂",
                        "耐水防潮防水合成标签与防滑凹凸条纹模具",
                        "盲文与触觉刻度标识（花王式洗发/护发盲触凹槽）",
                        "天然甘蔗渣/竹纤维可家庭堆肥替换仓",
                        "高光烤漆重质金属盖与立体浮雕印记"
                    },
                ComplianceIcons = new string[]
                    {
                        "洗发/护发无障碍盲触凹槽规范（Tactile Notches）",
                        "氟化物含量/无氟标识（Fluoride / Nano-Hydroxyapatite）",
                        "硫酸盐/硅油无添加标识（Sulfate-Free / Silicone-Free）",
                        "100% 可回收/家庭可堆肥认证（Home Compostable / PCR %）",
                        "PAO 期限与净含量（300 mL / 10.1 fl. oz. 或 85 mL / 4.5 oz.）",
                        "B-Corp / Leaping Bunny 伦理认证图标"
                    },
                AntiPatterns = new string[]
                    {
                        "避免把洗面奶、洗发水、护发素做成完全一样且无盲触区别，导致闭眼淋浴时误拿",
                        "避免传统铝塑复合牙膏管和难以剥离的热收缩塑膜造成不可回收垃圾",
                        "避免淋浴潮湿环境中使用易脱胶起皱、油墨晕染的普通不防水铜版纸标签",
                        "避免传统口腔洗护滥用红蓝闪烁“医学闪电/假牙爆炸”廉价促销排版",
                        "避免过度臃肿的异形泵头导致单手按压打滑或快递漏液"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "复古彩色铝管牙膏",
                        "高阶浴室极简泵瓶",
                        "平背防滚镶嵌结构",
                        "可替换阳极氧化铝壳",
                        "色彩像素网格陈列",
                        "无塑固体洗发皂",
                        "面护级身体洗护美学",
                        "触觉盲槽无障碍洗护",
                        "防水哑光软触瓶",
                        "多巴胺小彩弹漱口水",
                        "家居美学洗手台摆件",
                        "100% PCR 环保循环"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "luxury aluminum toothpaste tube",
                        "minimalist refillable shower pump bottle",
                        "color-field apothecary grid packaging",
                        "plastic-free compostable deodorant pod",
                        "flat-back tessellated haircare vessel",
                        "skincare-grade matte body wash",
                        "universal tactile ridge shampoo bottle",
                        "zero-waste waterless wash pouch",
                        "vanity-worthy modern oral care",
                        "high PCR recycled matte bottle",
                        "ergonomic pebble-shaped refill case",
                        "clean typographic shelf impact"
                    },
                MatchKeywords = new string[]
                    {
                        "洗发水",
                        "护发素",
                        "沐浴露",
                        "牙膏",
                        "牙刷",
                        "漱口水",
                        "口腔护理",
                        "洗手液",
                        "护手霜",
                        "身体乳",
                        "香皂",
                        "洗护",
                        "除臭",
                        "刮胡",
                        "磨砂膏",
                        "shampoo",
                        "conditioner",
                        "bodywash",
                        "toothpaste",
                        "toothbrush",
                        "mouthwash",
                        "oral",
                        "handcream",
                        "lotion",
                        "soap",
                        "personal care",
                        "refill"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "温和净润",
                        "薄荷沁爽",
                        "草本养护",
                        "循环铝管",
                        "晨间唤醒",
                        "舒缓洁肤",
                        "深层修护",
                        "浴室器物"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "GENTLE CLEANSE",
                        "MINT REFRESH",
                        "HERBAL CARE",
                        "ALUMINIUM REFILL",
                        "MORNING RITUAL",
                        "CALMING WASH",
                        "SMOOTH REPAIR",
                        "BATH OBJECT"
                    },
                ClarificationQuestions = new string[]
                    {
                        "风格倾向复古药房薄荷墨绿（Marvis/Aesop 复古感），还是现代像素多巴胺色彩功能风（BOP/现代浴室感）？",
                        "洗护系列是否需要区分盲触凹槽（洗/护识别）与可持续可替换/PCR% 环保标识？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "复古药房薄荷铝管牙膏与纸盒套装，#F2F0EA棉白底配#1D4D3E墨绿框线与#C83E32克制朱红点缀，Clarendon复古衬线标题，防水哑光特种纸触感，无廉价闪电促销贴",
                        "现代浴室极简可替换洗护瓶与外盒，#FFFFFF净白哑光底配#E85D2A功能色编码块，清晰区分洗发与护发盲触符号，Helvetica理性网格，100% PCR环保克制美学",
                        "植物芳疗洗手液极简泵瓶外盒，低饱和鼠尾草灰绿与未涂布棉纸，清晰成分比例与无硫酸盐极简徽章，干净通透自然光棚拍"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I09",
                CategoryKey = "tea",
                DisplayName = "中国茶礼与新中式茶饮",
                DisplayNameEn = "Chinese Tea Gifts & Neo-Chinese Tea",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "neo_chinese_luxury",
                PreferredMotif = HeroMotifKind.InkMountain,
                WhitespaceMinPct = 38.0,
                WhitespaceMaxPct = 62.0,
                FocalAreaTargetPct = 28.0,
                MarginTargetPct = 12.0,
                TypeScaleRatio = 1.618,
                PaletteAName = "宋瓷宣纸素雅",
                GroundHex = "#F5F1E8",
                SecondaryHex = "#D8D0C0",
                AccentHex = "#2E5E4E",
                InkHex = "#1F1D1A",
                UsageRatio = "65:20:10:5",
                PaletteBName = "春山竹翠绿茶",
                AltGroundHex = "#EDF2EA",
                AltSecondaryHex = "#4E7A56",
                AltAccentHex = "#B99A5B",
                AltInkHex = "#1B281E",
                DefaultSubstrate = "uncoated_offset",
                MaxTacPercent = 280.0,
                MatsudaTemplateId = "V",
                KobayashiMoodKey = "quiet_luxury",
                PreferredTopologyKey = "oriental_scroll_plaque",
                SecondaryTopologyKey = "craft_stamp_woodcut",
                PreferredTypoLockupKey = "vertical_cjk_seal",
                PreferredHeroMechanismKey = "bespoke_illustration",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "song_ice_crackle",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#1C3D34",
                BrandSignatureAccentHex = "#D4AF6A",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "中轴对称礼盒网格 / 三分法竖排题签网格（黄金分割 1:1.618）",
                TypographyCjk = "瘦金体/现代宋体/克制行楷（强调笔锋骨力与字间距呼吸）",
                TypographyLatin = "Didone / Classical Old-Style Serif（如 Garamond / Baskerville / Caslon）",
                TrackingRule = "中文标题字距 +120~+220 em，英文副标全大写 +180~+260 em，正文字距 +20~+40 em；竖排题签与横排产区信息双轴呼应",
                DominantStyles = new string[]
                    {
                        "新中式宋韵极简（宣纸白/天青/留白）",
                        "东方器物现代解构（小罐/竹节/榫卯/拼图礼盒）",
                        "日式和纸侘寂与静谧茶席",
                        "古画/书法/节气人文叙事",
                        "可持续零塑环保纸浆茶礼",
                        "高奢金属马口铁珠宝化茶罐（TWG/Mariage系）"
                    },
                BoxStructures = new string[]
                    {
                        "天地盖精品硬盒（配植绒或纸浆模塑内托）",
                        "书型翻盖磁吸茶礼盒",
                        "独立充氮铝膜小罐矩阵礼盒",
                        "多层抽屉式/榫卯拼接茶柜盒",
                        "圆柱形双层气密马口铁茶罐",
                        "天然竹笋壳/纸塑一体环保茶饼盒",
                        "单张无胶折纸卡盒（Origami Folding Carton）",
                        "异形瘦长防漏PET/纸杯即饮与现制茶包装"
                    },
                CraftFinishes = new string[]
                    {
                        "特种棉纸/宣纸/越前和纸裱糊",
                        "盲压凹凸击凸（Blind Emboss / Deboss）",
                        "哑金/古铜/青灰热烫电化铝",
                        "激光镂空/竹节模切",
                        "局部触感逆向磨砂/哑油",
                        "手工火漆印/棉绳提手/竹木扣件",
                        "甘蔗渣/茶渣压模可降解环保纸塑"
                    },
                ComplianceIcons = new string[]
                    {
                        "SC食品生产许可",
                        "原产地地理标志（如西湖龙井/武夷岩茶/福鼎白茶）",
                        "中国有机/欧盟有机认证",
                        "净含量与冲泡水温时间图标",
                        "生产年份/批次/等级标识",
                        "可回收/以竹代塑环保标识"
                    },
                AntiPatterns = new string[]
                    {
                        "大红大黄饱和渐变堆砌龙凤祥云俗气礼盒",
                        "过度包装导致空隙率超标（违反GB 23350限制商品过度包装要求）",
                        "无留白的满版山水贴图叠加粗描边艺术字",
                        "廉价亮光塑膜覆膜与荧光金墨",
                        "中英混排字体粗细打架、层级超过4级导致视线散乱"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "东方禅意留白",
                        "特种宣纸棉纸肌理",
                        "宋代天青与宣纸白",
                        "克制烫哑金竖排题签",
                        "纸浆模塑环保内托",
                        "摄影棚柔和自然侧光",
                        "高奢茶礼开箱仪式感"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "neo-Chinese tea gift box packaging",
                        "tactile washi xuan paper texture",
                        "generous negative space zen minimalism",
                        "subtle blind deboss and matte gold foil stamping",
                        "molded tea-fiber sustainable insert",
                        "vertical calligraphic seal label",
                        "soft diffused editorial studio lighting"
                    },
                MatchKeywords = new string[]
                    {
                        "茶",
                        "茶叶",
                        "茶礼",
                        "龙井",
                        "普洱",
                        "岩茶",
                        "大红袍",
                        "铁观音",
                        "白茶",
                        "绿茶",
                        "红茶",
                        "乌龙茶",
                        "花茶",
                        "抹茶",
                        "冷萃茶",
                        "茶饼",
                        "茶包",
                        "茶罐",
                        "茗茶",
                        "新中式茶",
                        "tea",
                        "matcha",
                        "oolong",
                        "puer",
                        "longjing",
                        "green tea",
                        "black tea",
                        "white tea",
                        "teapot",
                        "teaware"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "明前初摘",
                        "云雾山岚",
                        "古树陈韵",
                        "炭火焙香",
                        "清泉甘露",
                        "冷萃凝香",
                        "白露银针",
                        "岁寒茶礼"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "FIRST FLUSH",
                        "MISTY PEAK",
                        "ANCIENT ARBOR",
                        "CHARCOAL ROAST",
                        "SPRING DEW",
                        "COLD BREW",
                        "SILVER NEEDLE",
                        "WINTER RESERVE"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向宋瓷宣纸素雅留白（#F5F1E8+#2E5E4E），还是春山竹翠清新绿茶风（#EDF2EA+#4E7A56）？",
                        "礼盒是否需要配 6–8 枚独立小罐矩阵与 SC/地理标志/冲泡水温时间微标（注意符合 GB 23350 低空隙率）？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "宋韵宣纸中国茶礼天地盖硬盒，#F5F1E8越前和纸宣白底配#2E5E4E黛青远山晕染水墨山峦与极细#D8D0C0框架，56%雅致留白，纤细瘦金宋体配小朱砂印章，克制哑金压凹，严禁大红大黄龙凤土味，Pentawards金奖美学",
                        "高山绿茶充氮小罐矩阵礼盒，#EDF2EA春山竹白底配#4E7A56竹翠与#B99A5B哑金细线，激光镂空竹节封套，6只独立编号茶罐整齐排布，清新当代东方茶器美学",
                        "冷萃原叶新中式茶饮简约药瓶式彩盒，未涂布棉纸压纹，清晰海拔产区编号与95度冲泡图标，低饱和青瓷色调，Topawards Asia极简高级感"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I10",
                CategoryKey = "coffee",
                DisplayName = "精品咖啡与冲调饮品",
                DisplayNameEn = "Specialty Coffee & Instant Beverages",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "craft_organic",
                PreferredMotif = HeroMotifKind.EditorialType,
                WhitespaceMinPct = 34.0,
                WhitespaceMaxPct = 64.0,
                FocalAreaTargetPct = 30.0,
                MarginTargetPct = 10.0,
                TypeScaleRatio = 1.618,
                PaletteAName = "蓝瓶工业净白",
                GroundHex = "#F7F6F2",
                SecondaryHex = "#E2DED4",
                AccentHex = "#00A1DE",
                InkHex = "#1D1D1B",
                UsageRatio = "68:16:8:8",
                PaletteBName = "深焙黑金精品",
                AltGroundHex = "#1A1918",
                AltSecondaryHex = "#383430",
                AltAccentHex = "#C99A52",
                AltInkHex = "#F4EFE6",
                DefaultSubstrate = "uncoated_kraft",
                MaxTacPercent = 240.0,
                MatsudaTemplateId = "Y",
                KobayashiMoodKey = "chic",
                PreferredTopologyKey = "split_color_poster",
                SecondaryTopologyKey = "bauhaus_modular_poster",
                PreferredTypoLockupKey = "giant_numeral_anchor",
                PreferredHeroMechanismKey = "color_block_geometry",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "topographic_contour",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#231A16",
                BrandSignatureAccentHex = "#C8552E",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "瑞士网格信息卡片（产地/处理法/风味分栏） / 中心巨型数字或符号网格",
                TypographyCjk = "现代几何黑体 / 理性等宽感黑体（突出数字烘焙度与干净风味标签）",
                TypographyLatin = "Grotesque Sans / High-Contrast Modern Serif / Monospace（如 Helvetica Neue / GT America / IBM Plex Mono）",
                TrackingRule = "拉丁产地参数全大写 +80~+160 em，数值与单位使用表格等宽对齐（tabular-nums），大标题紧凑 -20~0 em",
                DominantStyles = new string[]
                    {
                        "北欧临床极简主义（纯白/陶土/等宽参数卡片）",
                        "数字编码超级符号（三顿半1-6号冷萃小罐系）",
                        "电影感奢华精品盒（Onyx/BIGFACE高端收藏系）",
                        "艺术波普与超现实插画（DAK/Friedhats/瑞幸联名系）",
                        "药房档案复古风（Koffee Mameya/Stumptown系）",
                        "水泥工业风与城市机能极简（MStand/April系）"
                    },
                BoxStructures = new string[]
                    {
                        "平底八边封带单向排气阀复合咖啡豆袋",
                        "抽拉/翻盖单盒装精品豆礼盒（内置内袋）",
                        "数字编码迷你冷萃冻干咖啡小罐矩阵",
                        "飞碟型/子弹型浓缩咖啡液独立小杯",
                        "挂耳咖啡方形铝箔滤袋与八角/抽屉外盒",
                        "环保全纸质模切悬空展示器具盒",
                        "可循环金属圆柱咖啡罐（illy/Lavazza系）",
                        "极简纸杯与无菌利乐盒装植物奶/咖啡液"
                    },
                CraftFinishes = new string[]
                    {
                        "哑光触感Soft-Touch复合膜",
                        "可降解牛皮纸/无铝单一材料环保袋",
                        "击凸压纹大Logo与产地坐标",
                        "烫哑金/全息镭射/专色丝印风味贴标",
                        "局部UV高亮叠加哑面纸底",
                        "撕拉易开虚线与可重复自封条"
                    },
                ComplianceIcons = new string[]
                    {
                        "单向排气阀位置与烘焙日期标签",
                        "SC食品生产许可 / FDA / 有机认证",
                        "公平贸易 Fair Trade / 雨林联盟 Rainforest Alliance",
                        "烘焙度刻度条（浅/中/深）与萃取建议",
                        "咖啡因含量与可回收分类标识",
                        "净含量与最佳赏味期"
                    },
                AntiPatterns = new string[]
                    {
                        "满版深棕油腻咖啡豆摄影背景叠加白描边阴影字",
                        "风味标签信息杂乱无层级、缺乏产地与处理法溯源秩序",
                        "低饱和发脏土褐配色导致货架毫无辨识度",
                        "廉价亮面塑胶袋缺乏排气阀与哑光高级触感",
                        "模仿星巴克/蓝瓶过度山寨缺乏独立视觉锤"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "精品咖啡包装设计",
                        "瑞士网格信息标签卡片",
                        "八边封哑光咖啡豆袋",
                        "数字编码迷你冷萃小罐",
                        "北欧低饱和陶土粉彩",
                        "击凸盲压单色极简",
                        "自然晨光桌面静物摄影"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "specialty coffee packaging design",
                        "Swiss grid tasting notes label card",
                        "matte flat-bottom coffee bag with valve",
                        "Scandinavian minimalist pastel terracotta palette",
                        "numbered mini cold brew freeze-dried cup",
                        "blind embossed monogram carton",
                        "clean editorial morning light photography"
                    },
                MatchKeywords = new string[]
                    {
                        "咖啡",
                        "挂耳咖啡",
                        "咖啡豆",
                        "冷萃",
                        "冻干咖啡",
                        "手冲",
                        "意式浓缩",
                        "拿铁",
                        "耶加雪菲",
                        "瑰夏",
                        "烘焙",
                        "冲调",
                        "可可粉",
                        "豆浆粉",
                        "燕麦奶",
                        "coffee",
                        "espresso",
                        "drip",
                        "cold brew",
                        "roast",
                        "roastery",
                        "latte",
                        "arabica",
                        "gesha",
                        "yirgacheffe",
                        "pour over",
                        "bean"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "埃塞日晒",
                        "水洗耶加",
                        "巴拿马瑰夏",
                        "蜜处理甜感",
                        "浅中焙果酸",
                        "深焙黑巧",
                        "晨间唤醒",
                        "夜航低因"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "ETHIOPIA NATURAL",
                        "WASHED YIRGA",
                        "PANAMA GESHA",
                        "HONEY PROCESS",
                        "LIGHT ROAST",
                        "DARK COCOA",
                        "MORNING POUR",
                        "NIGHT DECAF"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向蓝瓶极简工业净白（#F7F6F2+#00A1DE），还是深焙黑金精品咖啡馆风（#1A1918+#C99A52）？",
                        "是否需要在正面突出产区海拔、处理法、风味轮坐标与烘焙度刻度？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "蓝瓶风格精品挂耳咖啡抽拉极简礼盒，#F7F6F2净白未涂布环保棉卡配#00A1DE单一标志色微点与理性等宽字体，55%呼吸留白，清晰产地海拔/处理法/风味笔记卡片，无油腻咖啡豆铺满底图",
                        "深焙意式咖啡豆八边封带单向气阀环保豆袋，#1A1918深炭哑光Soft-Touch纸感配#C99A52哑金击凸坐标编号，清晰烘焙度5格刻度条与雨林联盟认证，高级独立烘焙坊美学",
                        "数字编码冷萃精品咖啡小罐抽屉盒，再生无铝牛皮纸原色配单色深炭大豆油墨几何标贴，清晰01-06风味色标，极简北欧咖啡实验室风格"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I11",
                CategoryKey = "spirits",
                DisplayName = "白酒洋酒与精酿啤酒",
                DisplayNameEn = "Baijiu, Spirits & Craft Beer",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "neo_chinese_luxury",
                PreferredMotif = HeroMotifKind.InkMountain,
                WhitespaceMinPct = 28.0,
                WhitespaceMaxPct = 62.0,
                FocalAreaTargetPct = 36.0,
                MarginTargetPct = 11.0,
                TypeScaleRatio = 1.720,
                PaletteAName = "玄墨琥珀烈酒",
                GroundHex = "#1A1614",
                SecondaryHex = "#7A4824",
                AccentHex = "#CFA152",
                InkHex = "#F6EFE2",
                UsageRatio = "56:20:14:10",
                PaletteBName = "宋瓷天青白酒",
                AltGroundHex = "#E8ECE7",
                AltSecondaryHex = "#6E8E8A",
                AltAccentHex = "#A63A2E",
                AltInkHex = "#1D2423",
                DefaultSubstrate = "luxury_coated",
                MaxTacPercent = 320.0,
                MatsudaTemplateId = "Y",
                KobayashiMoodKey = "classic",
                PreferredTopologyKey = "oriental_scroll_plaque",
                SecondaryTopologyKey = "monogram_pattern_frame",
                PreferredTypoLockupKey = "calligraphy_badge",
                PreferredHeroMechanismKey = "monogram_emblem",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "song_ice_crackle",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#1D2430",
                BrandSignatureAccentHex = "#D4AF6A",
                DefaultPriceTier = "luxury",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "经典盾形纹章双轴对称网格（烈酒/白酒） / 环绕满版画廊插画网格（精酿）",
                TypographyCjk = "厚重碑刻楷书/行楷/现代精炼宋体（兼顾酒礼厚重感与当代锋利度）",
                TypographyLatin = "Engraved Serif / Blackletter-modern / Display Grotesque（如 Trajan / Bodoni / Custom Woodcut）",
                TrackingRule = "烈酒产地与年份全大写 +140~+260 em；酒标中心主名稳健居中；精酿罐体可突破网格使用高冲击压缩展示体",
                DominantStyles = new string[]
                    {
                        "东方礼制收藏美学（天青釉/瓷瓶/生肖微雕/书法题签）",
                        "苏格兰/英伦古董药剂与雕刻酒标（Heavy Glass + Botanical Engraving）",
                        "日式匠心二十四面体与和纸极简（Hibiki/清酒系）",
                        "超轻量可持续奢华酒瓶（Johnnie Walker Ultra/再生玻璃）",
                        "新消费光瓶极简与情绪文案（江小白/观云/梅见系）",
                        "精酿啤酒画廊级超现实波普罐（Omnipollo/Mikkeller/Beavertown系）"
                    },
                BoxStructures = new string[]
                    {
                        "定制开模重底/超轻量化异形玻璃酒瓶（方瓶/24面体/药剂瓶）",
                        "高温烧制陶瓷酒瓶与汝窑天青釉器型",
                        "硬质书型/天地盖/亚克力展示酒盒与礼箱",
                        "高克重越前和纸/纯棉防潮酒标",
                        "天然软木塞+雕刻木帽/火漆封口/金属铝帽",
                        "330ml/440ml/500ml 哑光触感精酿易拉罐"
                    },
                CraftFinishes = new string[]
                    {
                        "玻璃本体浮雕与模具微雕纹理",
                        "多层击凸凹凸烫亮金/古铜/哑银",
                        "手绘/铜版雕版细节丝印与局部UV",
                        "越前和纸/再生棉纸湿强耐冰桶标签",
                        "手工系绳/火漆腊封/金属锁扣",
                        "陶瓷釉下彩与开片冰裂纹工艺"
                    },
                ComplianceIcons = new string[]
                    {
                        "酒精度（%vol / ABV）与净含量（ml / cl）",
                        "孕妇/未成年人/酒后禁驾警示图标",
                        "SC生产许可 / 执行标准号（如GB/T 10781）",
                        "产区地理标志（苏格兰/干邑/贵州茅台镇等）",
                        "过桶年份/酿造批次/瓶号手写编号",
                        "可回收玻璃/铝罐标识"
                    },
                AntiPatterns = new string[]
                    {
                        "低质塑料镀金塑壳假奢华白酒盒",
                        "刺眼大红大黄龙凤堆砌与过度空心亚克力礼箱",
                        "酒精度与品类名称隐藏在杂乱背景中3秒难以辨识",
                        "模仿大牌瓶型与字体的山寨擦边球包装",
                        "冰桶浸泡后起泡脱落的劣质铜版不干胶酒标"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "高奢烈酒瓶身与酒盒",
                        "定制浮雕重底玻璃瓶",
                        "手工棉纸铜版雕版酒标",
                        "哑金击凸烫印纹章",
                        "宋瓷天青东方酒器",
                        "戏剧性暗调棚拍边缘光",
                        "液体通透琥珀折射质感"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "luxury spirits bottle and packaging design",
                        "bespoke embossed crystal glass bottle",
                        "cotton rag engraved apothecary wine label",
                        "multi-level blind deboss and matte gold foil crest",
                        "dramatic chiaroscuro studio lighting amber liquid refraction",
                        "sustainable lightweight glass decanter",
                        "museum-grade craft beer can art"
                    },
                MatchKeywords = new string[]
                    {
                        "白酒",
                        "酱香",
                        "浓香",
                        "清香",
                        "黄酒",
                        "米酒",
                        "梅酒",
                        "果酒",
                        "威士忌",
                        "干邑",
                        "红酒",
                        "金酒",
                        "伏特加",
                        "精酿",
                        "啤酒",
                        "IPA",
                        "烈酒",
                        "酒标",
                        "酒盒",
                        "酒饮",
                        "spirits",
                        "whisky",
                        "whiskey",
                        "baijiu",
                        "craft beer",
                        "beer",
                        "ipa",
                        "gin",
                        "rum",
                        "vodka",
                        "sake",
                        "abv"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "陈酿封藏",
                        "古法坤沙",
                        "单一麦芽",
                        "过桶琥珀",
                        "冷链鲜酿",
                        "天青釉韵",
                        "典藏年份",
                        "限量编号"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "AGED RESERVE",
                        "HERITAGE BREW",
                        "SINGLE MALT",
                        "CASK AMBER",
                        "FRESH CRAFT",
                        "CELADON GLAZE",
                        "VINTAGE EDITION",
                        "NUMBERED LOT"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向玄墨琥珀典藏烈酒（#1A1614+#CFA152），还是宋瓷天青东方雅韵白酒（#E8ECE7+#6E8E8A）？",
                        "是否需要显式标注酒精度 ABV %vol、净含量、地理标志以及孕妇/未成年/禁驾警示微标？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "玄墨琥珀单一麦芽威士忌重磅书型礼盒，#1A1614深哑黑特种纸配#7A4824琥珀压纹与#CFA152多层击凸哑金线框，碑刻衬线酒标配独立瓶号，避开廉价镀金塑壳假奢华，Pentawards大奖质感",
                        "宋瓷天青东方高端白酒天地盖酒盒，#E8ECE7月白青瓷特种棉纸配#6E8E8A天青色晕染与克制#A63A2E朱砂小印，52%雅致留白，铜版雕版丝印细节，现代清雅文人酒美学",
                        "现代独立精酿IPA啤酒易拉罐与4罐提盒，湿强哑光触感纸直印配克制几何山脉色块插画，清晰ABV/IBU等宽参数表，锐利有辨识度"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I12",
                CategoryKey = "beverage",
                DisplayName = "新式饮料与功能饮品",
                DisplayNameEn = "New-Age & Functional Beverages",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "bauhaus_pop",
                PreferredMotif = HeroMotifKind.BauhausBlocks,
                WhitespaceMinPct = 28.0,
                WhitespaceMaxPct = 66.0,
                FocalAreaTargetPct = 38.0,
                MarginTargetPct = 9.0,
                TypeScaleRatio = 1.680,
                PaletteAName = "复古汽水多巴胺",
                GroundHex = "#F8F3E8",
                SecondaryHex = "#E85D4A",
                AccentHex = "#2E8A7D",
                InkHex = "#1C1A18",
                UsageRatio = "48:26:16:10",
                PaletteBName = "纯白零糖清爽気",
                AltGroundHex = "#FAF9F5",
                AltSecondaryHex = "#D94F5E",
                AltAccentHex = "#3B7E52",
                AltInkHex = "#1A1A1A",
                DefaultSubstrate = "coated_fbb",
                MaxTacPercent = 300.0,
                MatsudaTemplateId = "L",
                KobayashiMoodKey = "dynamic",
                PreferredTopologyKey = "split_color_poster",
                SecondaryTopologyKey = "flavor_series_matrix",
                PreferredTypoLockupKey = "oversized_display_bleed",
                PreferredHeroMechanismKey = "color_block_geometry",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "swiss_dot_matrix",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#1D3B2A",
                BrandSignatureAccentHex = "#E86A33",
                DefaultPriceTier = "masstige",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "冷柜远距强锚点中心网格 / 满版复古色块条带网格",
                TypographyCjk = "清爽几何粗黑体 / 轻快人文圆黑 / 东方书法点睛（强化0糖0卡与冰饮清爽通感）",
                TypographyLatin = "Bold Retro Bubble Serif / Brutalist Condensed Sans / Conversational Hand-Drawn（如 Cooper Black / Druk / Bespoke Sans）",
                TrackingRule = "功能与风味卖点标签字距宽敞 +60~+120 em；主品牌标题紧致有力 -25~0 em；配料/功效数字醒目突出",
                DominantStyles = new string[]
                    {
                        "复古波普功能汽水（Olipop/Poppi/United Sodas色块体系）",
                        "反品类重金属/反企业幽默颠覆（Liquid Death/Oatly系）",
                        "无酒精烈酒雕塑药房美学（Seedlip/Ghia/Kin系）",
                        "日系纯净留白0糖健康感（元气森林/UMAMI COLA/KUSAWAKE系）",
                        "新中式草本治愈植物插画（好望水/农夫山泉生肖瓶/凉白开十二时辰系）",
                        "高识别超级符号冷柜霸权（菲诺厚椰乳/可口可乐无标签环保瓶系）"
                    },
                BoxStructures = new string[]
                    {
                        "330ml / 355ml / 500ml 轻量化易拉罐与Tallboy长罐",
                        "定制雕塑棱柱/弧形/药剂玻璃瓶",
                        "轻量化无标签/哑光收缩标PET即饮瓶",
                        "1L/250ml FSC无菌利乐砖盒（植物奶/厚椰乳/果汁）",
                        "环保再生铝瓶与便携纸基复合饮品盒"
                    },
                CraftFinishes = new string[]
                    {
                        "哑光触感铝罐直印/柔肤清漆",
                        "瓶身浮雕压纹/冰裂凝露微雕",
                        "去标签化（Label-less）环保模内压字",
                        "局部高光UV水珠与金属留白反光",
                        "天然植物棉纸耐冰水标签"
                    },
                ComplianceIcons = new string[]
                    {
                        "0糖/0卡/低GI/益生元/电解质核心功效角标",
                        "SC食品生产许可与营养成分表（NRV%）",
                        "净含量与冷藏/摇匀饮用图标",
                        "Non-UPF / 有机 / 纯素 / 无酒精 0.0% ABV 标识",
                        "可回收铝罐/PET环保循环标志"
                    },
                AntiPatterns = new string[]
                    {
                        "廉价满屏爆炸贴“爆款/特价/清爽无比”挤压留白",
                        "假果汁水花飞溅3D合成图显得廉价工业感",
                        "功能饮料盲目堆砌荧光霓虹色和闪电刺客纹导致低质廉价",
                        "健康功效声明文字过密过小丧失主次视觉锤",
                        "无差异透明塑料瓶配普通光膜贴纸淹没于便利店冷柜"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "新式气泡水与功能饮料包装",
                        "冷柜高识别度哑光易拉罐",
                        "复古波普撞色水果插画",
                        "晶莹水珠冷藏凝露质感",
                        "零糖极简日系排版",
                        "定制棱柱雕塑无酒精玻璃瓶",
                        "明快商业棚拍清爽高光"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "modern functional beverage aluminum can packaging",
                        "retro pop-art prebiotic soda design",
                        "crisp condensation droplets cold case commercial shot",
                        "sculptural non-alcoholic aperitif glass bottle",
                        "minimalist Japanese zero-sugar drink label",
                        "bold high-contrast shelf impact typography",
                        "bright vibrant studio editorial lighting"
                    },
                MatchKeywords = new string[]
                    {
                        "饮料",
                        "气泡水",
                        "汽水",
                        "苏打水",
                        "果汁",
                        "椰子水",
                        "电解质",
                        "功能饮料",
                        "能量饮料",
                        "运动饮料",
                        "无糖",
                        "0糖",
                        "康普茶",
                        "植物蛋白",
                        "饮品",
                        "易拉罐",
                        "beverage",
                        "drink",
                        "soda",
                        "sparkling",
                        "juice",
                        "coconut water",
                        "electrolyte",
                        "kombucha",
                        "energy drink",
                        "zero sugar",
                        "rtd"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "柑橘爆裂",
                        "白桃气泡",
                        "海盐电解",
                        "青提冰爽",
                        "接骨木花",
                        "热带芒香",
                        "零糖原萃",
                        "活力限定"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "CITRUS POP",
                        "WHITE PEACH",
                        "SEA SALT ION",
                        "GREEN GRAPE",
                        "ELDERFLOWER",
                        "TROPIC MANGO",
                        "ZERO SUGAR",
                        "ACTIVE EDITION"
                    },
                ClarificationQuestions = new string[]
                    {
                        "视觉风格偏复古汽水波普撞色（#F8F3E8+#E85D4A+#2E8A7D），还是纯白零糖清爽功能感（#FAF9F5+#D94F5E）？",
                        "罐/瓶身核心记忆点是0糖0卡大数字、电解质功能标，还是大胆几何水果色块？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "复古波普气泡水330ml哑光触感铝罐包装，#F8F3E8暖奶油底配#E85D4A柿红与#2E8A7D松石绿包豪斯几何大色块，Cooper Black复古胖黑大字，克制凝露微雕，零廉价3D果汁水花",
                        "零糖清爽植物气泡饮长罐包装，#FAF9F5纯净白底配#D94F5E西柚粉与#3B7E52薄荷绿锐利色条，醒目0g Sugar角标与清晰NRV%信息栏，干净通透现代货架美学",
                        "新锐电解质功能饮品6罐连包环保纸套，几何撞色跨面延展，低噪音信息锚点，清晰冷藏摇匀微图标与回收标志，Dieline年轻快消风"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I13",
                CategoryKey = "gift_food",
                DisplayName = "中式糕点与节令礼盒",
                DisplayNameEn = "Chinese Pastry & Festive Gift Boxes",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "neo_chinese_luxury",
                PreferredMotif = HeroMotifKind.CelestialMoon,
                WhitespaceMinPct = 35.0,
                WhitespaceMaxPct = 62.0,
                FocalAreaTargetPct = 36.5,
                MarginTargetPct = 14.0,
                TypeScaleRatio = 1.661,
                PaletteAName = "宫廷朱绯金（故宫/广式礼盒）",
                GroundHex = "#7D2020",
                SecondaryHex = "#C9A25B",
                AccentHex = "#E8D7B4",
                InkHex = "#1E1412",
                UsageRatio = "60:22:12:6",
                PaletteBName = "半岛松烟墨绿金（港式高奢）",
                AltGroundHex = "#153A31",
                AltSecondaryHex = "#C8A45D",
                AltAccentHex = "#F3EDE0",
                AltInkHex = "#0E1C18",
                DefaultSubstrate = "luxury_coated",
                MaxTacPercent = 320.0,
                MatsudaTemplateId = "Y",
                KobayashiMoodKey = "classic",
                PreferredTopologyKey = "flavor_series_matrix",
                SecondaryTopologyKey = "oriental_scroll_plaque",
                PreferredTypoLockupKey = "calligraphy_badge",
                PreferredHeroMechanismKey = "bespoke_illustration",
                PreferredContinuityKey = "subbox_flavor_color_code",
                PreferredPatternKey = "song_ice_crackle",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F5EFE3",
                BrandSignatureAccentHex = "#C9A227",
                DefaultPriceTier = "luxury",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "中轴对称礼仪网格 / 黄金分割偏心印章网格 / 九宫多宝格结构",
                TypographyCjk = "瘦金宋体 / 刻本明体 / 题跋行楷（品牌竖排字标与节令主标）",
                TypographyLatin = "Didone / Classical Garalde Serif（英文副标与年份数字）",
                TrackingRule = "竖排中文行距1.55x-1.8x，字距+0.12em至+0.25em；英文全大写字距+0.18em",
                DominantStyles = new string[]
                    {
                        "新宋韵文人雅致风（Neo-Song Minimalism）",
                        "宫廷博物织锦国潮（Imperial Heritage & Guochao）",
                        "港式老钱奢华铁盒/皮箱（HK Luxury Tin & Trunk）",
                        "日式侘寂和纸留白（Wabi-Sabi Washi Restraint）",
                        "环保再生手作礼袋风（Eco-Craft & Furoshiki）",
                        "交互式二创灯笼/屏风结构（Second-Life Structural）"
                    },
                BoxStructures = new string[]
                    {
                        "双开门多宝格精装书型盒（Double-Door Treasure Box）",
                        "抽屉式食盒/提篮多层木盒（Multi-Tier Drawer / Bamboo Hamper）",
                        "可变形台灯/屏风二创结构盒（Transformable Lamp/Screen Box）",
                        "马口铁凹凸浮雕经典铁盒（Embossed Keepsake Tin）",
                        "复古手提行李箱/皮箱造型盒（Vintage Suitcase Gift Box）",
                        "天然棉麻帆布托特包/風呂敷包袱布（Furoshiki / Cotton Tote Outer）",
                        "纸雕多层景深灯笼开窗盒（Layered Paper-Cut Lantern Window）",
                        "无胶水一体折纸托盘结构（Glue-Free Origami Tray Box）"
                    },
                CraftFinishes = new string[]
                    {
                        "特种棉浆和纸/大地纸/竹浆压纹",
                        "多重电化铝烫哑金/香槟金/赤金",
                        "深层击凸/无墨盲压暗纹（Blind Deboss）",
                        "激光镂空纸雕与透光窗棂",
                        "织锦布面裱糊/触感膜/局部UV",
                        "手工水引绳结/棉绳提手/蜡封封口贴"
                    },
                ComplianceIcons = new string[]
                    {
                        "SC食品生产许可编号",
                        "GB/T 19855 月饼/GB/T 20977 糕点执行标准",
                        "限制商品过度包装GB 23350空隙率合规标识",
                        "中华老字号/非物质文化遗产标识（适用品牌）",
                        "过敏原提示（含小麦/蛋/乳/坚果/芝麻）",
                        "净含量/营养成分表/赏味期与阴凉保存图标"
                    },
                AntiPatterns = new string[]
                    {
                        "过度堆砌红黄大粗体、龙凤祥云剪贴画造成的廉价年货土味",
                        "高空隙率与塑料吸塑过度包装，触犯GB 23350环保合规红线",
                        "无节制大面积亮金UV反光导致廉价感与文字不可读",
                        "为了猎奇盲目堆叠复杂机关结构导致开箱困难或饼体碎裂",
                        "中西字标比例失衡、滥用未授权书法字帖或伪繁体错别字"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "新中式糕点礼盒",
                        "宋韵极简留白",
                        "特种棉浆和纸",
                        "无墨盲压暗纹",
                        "哑光烫香槟金",
                        "多宝格双开门结构",
                        "纸雕镂空窗棂",
                        "中轴竖排题跋",
                        "侘寂东方美学",
                        "可二次利用灯笼盒"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "neo-chinese pastry gift box",
                        "mid-autumn mooncake luxury packaging",
                        "handmade cotton washi paper texture",
                        "blind debossed lattice pattern",
                        "matte champagne gold foil stamping",
                        "vertical cjk serif typography",
                        "double-door treasure box structure",
                        "layered paper-cut lantern window",
                        "wabi-sabi wagashi minimalism",
                        "sustainable second-life gift box"
                    },
                MatchKeywords = new string[]
                    {
                        "月饼",
                        "月叙",
                        "中秋",
                        "中式糕点",
                        "糕点",
                        "点心",
                        "蛋黄酥",
                        "绿豆糕",
                        "桃酥",
                        "凤梨酥",
                        "端午",
                        "粽子",
                        "年货",
                        "节令礼盒",
                        "伴手礼",
                        "宫廷",
                        "中式点心",
                        "中秋礼盒",
                        "糕点礼盒",
                        "mooncake",
                        "mid-autumn",
                        "pastry",
                        "festival",
                        "dimsum",
                        "lunar",
                        "dragon boat"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "新月寄情",
                        "云起桂香",
                        "半轮清辉",
                        "玉露流心",
                        "满月团圆",
                        "星河守岁",
                        "流霞莲蓉",
                        "故宫御点"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "CRESCENT MOON",
                        "OSMANTHUS MIST",
                        "HALF GLOW",
                        "LAVA CUSTARD",
                        "FULL REUNION",
                        "STARLIGHT EVE",
                        "LOTUS PASTE",
                        "IMPERIAL PASTRY"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向宫廷朱绯金经典庆典（#7D2020+#C9A25B），还是港式松烟墨绿金高奢（#153A31+#C8A45D）？",
                        "礼盒计划配置几枚子盒（如 4 / 6 / 8 枚），是否需要每只子盒配递进月相/节气编号与 GB 23350 合规紧凑内托？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "故宫文创与半岛质感结合的新中式月饼礼盒，#153A31松烟墨绿特种棉纸配#C8A45D哑香槟金双细线与激光纸雕窗格，居中圆月/玉兔盲压暗纹，瘦金宋大标题配朱砂微印，6只递进月相编号子盒，严禁俗气红黄大粗体剪贴画",
                        "宫廷朱绯金中秋节令双开门书型礼盒，#7D2020低饱和沉稳宫廷朱配#C9A25B赤金热烫与#E8D7B4宣白腰封，48%优雅留白，典藏礼赠高级感，Pentawards节令金奖美学",
                        "当代东方禅意蛋黄酥抽屉食盒，大地原浆竹浆纸配无墨深盲压暗纹与单色题跋行楷，简洁可复用礼盒结构，温润手造触感"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I14",
                CategoryKey = "confectionery",
                DisplayName = "巧克力糖果与西式烘焙",
                DisplayNameEn = "Chocolate, Confectionery & Western Bakery",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "editorial_beauty",
                PreferredMotif = HeroMotifKind.EditorialType,
                WhitespaceMinPct = 28.0,
                WhitespaceMaxPct = 60.0,
                FocalAreaTargetPct = 41.0,
                MarginTargetPct = 12.0,
                TypeScaleRatio = 1.669,
                PaletteAName = "可可深棕烫金（奢华精品巧）",
                GroundHex = "#2B1B17",
                SecondaryHex = "#C9A15D",
                AccentHex = "#8F3B32",
                InkHex = "#F6F0E6",
                UsageRatio = "60:22:10:8",
                PaletteBName = "拉杜丽薄荷粉彩（法式西点）",
                AltGroundHex = "#CFE0D5",
                AltSecondaryHex = "#F2D5D8",
                AltAccentHex = "#C9A66B",
                AltInkHex = "#2B2E2B",
                DefaultSubstrate = "uncoated_offset",
                MaxTacPercent = 280.0,
                MatsudaTemplateId = "V",
                KobayashiMoodKey = "romantic",
                PreferredTopologyKey = "flavor_series_matrix",
                SecondaryTopologyKey = "monogram_pattern_frame",
                PreferredTypoLockupKey = "serif_contrast_editorial",
                PreferredHeroMechanismKey = "monogram_emblem",
                PreferredContinuityKey = "subbox_flavor_color_code",
                PreferredPatternKey = "monogram_diamond_lattice",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#2E1C18",
                BrandSignatureAccentHex = "#D4AF6A",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "信封折页居中对称 / 丝网纹样满版网格 / 工业参数分栏栅格",
                TypographyCjk = "锐利几何黑体 / 精致细宋体（新锐巧克力与日式伴手礼）",
                TypographyLatin = "High-Contrast Didone Serif / Playful Chunky Display / Industrial Grotesque",
                TrackingRule = "法式衬线全大写字距+0.15em；波普粗体紧凑字距-0.02em；数值%大字突出",
                DominantStyles = new string[]
                    {
                        "法式马卡龙粉彩高定（Parisian Pastel Atelier）",
                        "Bean-to-Bar产区棉纸手工风（Single-Origin Craft Paper）",
                        "北欧/日式工业极简烘焙盒（Industrial Minimal Bakery）",
                        "意式复古甜品波普美学（Italian Heritage Pop）",
                        "伦理冲击力波普撞色（Mission-Driven Bold Pop）",
                        "北海道经典铁盒伴手礼（Hokkaido Keepsake Tin）"
                    },
                BoxStructures = new string[]
                    {
                        "信封式折纸巧克力片护套（Origami Letterpress Bar Sleeve）",
                        "压纹深冲收藏级马口铁曲奇盒（Embossed Collectible Cookie Tin）",
                        "分层缎带马卡龙礼盒（Ribbon-Tied Macaron Rigid Box）",
                        "可循环街边回收纸塑复活节蛋壳盒（Kerbside-Recyclable Moulded Pulp）",
                        "几何硬核工业感卡扣饼干匣（Architectural Snap-Fit Biscuit Box）",
                        "冷链保温袖套生巧方盒（Thermal-Ready Sleeve Nama Box）",
                        "抽屉式单颗独立铝膜糖果匣（Single-Piece Drawer Bonbon Box）",
                        "无接头一体成型雕塑糕点盒（Joint-Free Sculptural Pastry Box）"
                    },
                CraftFinishes = new string[]
                    {
                        "再生棉纤维/甘蔗渣手工凸版纸",
                        "金缮/巴洛克微雕烫金（Foil Stamping）",
                        "高深度浮雕与无墨盲压（Blind Deboss）",
                        "哑光触感覆膜与丝网专色叠印",
                        "植物纤维可降解内包装膜",
                        "金属色锡箔内衬与手写蜡封"
                    },
                ComplianceIcons = new string[]
                    {
                        "可可含量百分比标识（70%/85%/98%等）",
                        "公平贸易/雨林联盟/B-Corp认证（Fairtrade / Rainforest Alliance）",
                        "FSC认证纸张及可回收标识",
                        "过敏原提示（含坚果/大豆卵磷脂/牛奶/麸质）",
                        "融化警示温度存储图标（16-20°C）",
                        "零蔗糖/素食/无麸质声明图标"
                    },
                AntiPatterns = new string[]
                    {
                        "廉价反光金色塑料托盘配刺眼红色亮面印刷",
                        "忽视隔热与防潮保护导致生巧/夹心饼干运输融化或受潮",
                        "伪装成“健康草本药片”失去甜食应有的愉悦感与食欲诱惑",
                        "盲目堆砌巴洛克金边却忽略字体可读性与克重层次",
                        "巧克力排块外纸过于厚重难以撕开或无法重新折回密封"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "精品黑巧信封纸套",
                        "手工凸版棉纸",
                        "拉杜丽粉彩烫金",
                        "北海道经典蓝铁盒",
                        "工业极简黄油曲奇盒",
                        "波普公平贸易巧克力",
                        "金缮裂纹烫金工艺",
                        "高对比Didone衬线",
                        "可降解环保内膜",
                        "法式马卡龙礼盒"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "bean-to-bar chocolate letterpress wrapper",
                        "handmade cotton paper texture",
                        "parisian pastel macaron rigid box",
                        "embossed collectible cookie tin",
                        "industrial minimalist bakery box",
                        "kintsugi gold foil confectionery packaging",
                        "high-contrast didone serif typography",
                        "bold pop color block chocolate bar",
                        "compostable inner wrapper sustainable",
                        "single-origin cocoa percentage hierarchy"
                    },
                MatchKeywords = new string[]
                    {
                        "巧克力",
                        "黑巧",
                        "糖果",
                        "软糖",
                        "薄荷糖",
                        "马卡龙",
                        "曲奇",
                        "饼干",
                        "西点",
                        "法式烘焙",
                        "蛋糕",
                        "甜点",
                        "可可",
                        "牛轧糖",
                        "太妃糖",
                        "吐司",
                        "chocolate",
                        "cocoa",
                        "cacao",
                        "candy",
                        "gummy",
                        "macaron",
                        "cookie",
                        "biscuit",
                        "bakery",
                        "dessert",
                        "confectionery",
                        "pastry",
                        "truffle"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "70%黑巧",
                        "海盐焦糖",
                        "覆盆子夹心",
                        "开心果脆",
                        "大马士革玫瑰",
                        "伯爵红茶",
                        "榛果蓉心",
                        "单一产区"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "70% DARK CACAO",
                        "SEA SALT CARAMEL",
                        "RASPBERRY CORE",
                        "PISTACHIO CRISP",
                        "DAMASK ROSE",
                        "EARL GREY TEA",
                        "HAZELNUT PRALINE",
                        "SINGLE ORIGIN"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向可可深棕烫金精品黑巧风（#2B1B17+#C9A15D），还是法式薄荷粉彩甜点礼盒（#CFE0D5+#F2D5D8）？",
                        "包装是否需突出可可豆百分比（如 72%）、公平贸易/雨林联盟标识以及 16–20°C 融化储藏提示？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "单一产区手工黑巧克力信封折纸护套，#2B1B17可可深棕再生棉纸配#C9A15D金缮微雕细线与#8F3B32暗绛红产区封签，Didone衬线大数字72%，深盲压压痕质感，无反光金色塑料托",
                        "拉杜丽风法式马卡龙缎带精装硬盒，#CFE0D5低饱和薄荷粉绿配#F2D5D8柔雾玫瑰与#C9A66B哑金细边，居中古典花体徽章，温柔浪漫治愈高定甜点美学",
                        "精品西式黄油曲奇深冲浮雕铁盒，奶油白底配极细钢笔植物插画与专色丝网叠印，盖面干净克制，Topawards Asia精致伴手礼风"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I15",
                CategoryKey = "snacks",
                DisplayName = "休闲零食与健康代餐",
                DisplayNameEn = "Snacks & Healthy Meal Replacements",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "bauhaus_pop",
                PreferredMotif = HeroMotifKind.BauhausBlocks,
                WhitespaceMinPct = 22.0,
                WhitespaceMaxPct = 54.0,
                FocalAreaTargetPct = 46.0,
                MarginTargetPct = 10.0,
                TypeScaleRatio = 1.709,
                PaletteAName = "高饱和波普活力（健康膨化/谷物）",
                GroundHex = "#6B46C1",
                SecondaryHex = "#F6AD55",
                AccentHex = "#4FD1C5",
                InkHex = "#FFFFFF",
                UsageRatio = "50:26:16:8",
                PaletteBName = "RXBAR极简原料标（蛋白棒）",
                AltGroundHex = "#F2EDE4",
                AltSecondaryHex = "#2B4C7E",
                AltAccentHex = "#D94E3B",
                AltInkHex = "#18181A",
                DefaultSubstrate = "coated_fbb",
                MaxTacPercent = 300.0,
                MatsudaTemplateId = "X",
                KobayashiMoodKey = "dynamic",
                PreferredTopologyKey = "split_color_poster",
                SecondaryTopologyKey = "flavor_series_matrix",
                PreferredTypoLockupKey = "oversized_display_bleed",
                PreferredHeroMechanismKey = "color_block_geometry",
                PreferredContinuityKey = "subbox_flavor_color_code",
                PreferredPatternKey = "swiss_dot_matrix",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#B83A28",
                BrandSignatureAccentHex = "#F4C542",
                DefaultPriceTier = "masstige",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "中心强视觉锤+顶部营养徽章 / 原料清单竖排栈 / 便签手账拼贴",
                TypographyCjk = "圆润胖黑体 / 趣味手账手写体 / 醒目品类大字",
                TypographyLatin = "Chunky Retro Display / Condensed Bold Sans（高蛋白/低卡数字）",
                TrackingRule = "波普标题紧凑-0.02em；营养指标突出等高衬齐数字（lining figures）",
                DominantStyles = new string[]
                    {
                        "反说教波普健康零食风（Playful Anti-Diet Pop）",
                        "极简原料透明标签派（Radical Ingredient Transparency）",
                        "可爱IP与情绪价值互动风（IP-Led Mascot & Storytelling）",
                        "英式复古手作脆片风（Artisanal Heritage Crunch）",
                        "可食用/零废全纸质革新风（Edible & Paper-Wrapper Zero-Waste）",
                        "新中式营养轻食手账风（Wellness Journal Aesthetic）"
                    },
                BoxStructures = new string[]
                    {
                        "自立自封拉链磨砂袋（Stand-Up Resealable Matte Pouch）",
                        "可食用米纸薄膜零废包装（Edible Rice-Paper Film Wrapper）",
                        "全纸质可扩展蛋白棒卷膜（Scalable Paper Bar Wrapper）",
                        "经典圆筒螺旋防碎纸罐（Rigid Cylindrical Chip Canister）",
                        "每日坚果干湿分离双仓锁鲜小袋（Dual-Chamber Daily Nut Sachet）",
                        "透明天窗可直观选果代餐盒（Die-Cut Window Granola Pouch）",
                        "办公室桌搭抽盒/分享大桶（Desk Dispenser Box / Club Tub）",
                        "扫码互动防潮挂袋（Connected Smart-QR Snack Bag）"
                    },
                CraftFinishes = new string[]
                    {
                        "高阻隔哑光触感膜（Soft-Touch Matte Film）",
                        "局部高光UV凸显诱人果干/薯片",
                        "单一可回收PE/全纸质阻隔涂层",
                        "精密撕口激光易撕线（Laser-Scored Easy Tear）",
                        "牛皮原纸复合防油铝层",
                        "氮气锁鲜充气枕式密封"
                    },
                ComplianceIcons = new string[]
                    {
                        "营养成分表（能量/蛋白质/脂肪/碳水/钠/NRV%）",
                        "0蔗糖/高蛋白/高膳食纤维/非油炸声明角标",
                        "过敏原提示（花生/坚果/大豆/麸质/蛋奶）",
                        "SC生产许可与保质期/开封即食图标",
                        "可降解/可回收/非转基因/有机认证",
                        "儿童零食执行标准（如适用）"
                    },
                AntiPatterns = new string[]
                    {
                        "把健康代餐做得像医院营养剂或灰暗“吃草惩罚感”",
                        "廉价反光塑料亮膜配过多爆炸贴促销标语导致视觉廉价",
                        "营养卖点隐藏过深，货架2秒扫视看不出“高蛋白/低糖”核心差异",
                        "封口难撕或无自封拉链导致燕麦/薯片开封即受潮变软",
                        "夸大配料实物图比例导致“图文严重不符”引发退货差评"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "高饱和波普健康零食",
                        "哑光触感自立拉链袋",
                        "极简配料清单排版",
                        "手账便签风烘焙燕麦",
                        "高蛋白低卡醒目数字",
                        "可食用米纸零废包裹",
                        "可爱的松鼠IP视觉锤",
                        "复古英伦手绘薯片",
                        "坚果锁鲜圆筒罐",
                        "透明开窗真实果粒"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "bold playful better-for-you snack pouch",
                        "soft-touch matte stand-up zipper bag",
                        "radical ingredient transparency typography",
                        "high-protein low-sugar macro hierarchy",
                        "edible rice paper zero-waste wrapper",
                        "scalable recyclable paper snack bar pack",
                        "whimsical retro chip bag illustration",
                        "vibrant color blocking healthy granola box",
                        "minimalist mascot nut butter jar",
                        "die-cut window real ingredient showcase"
                    },
                MatchKeywords = new string[]
                    {
                        "零食",
                        "休闲零食",
                        "膨化",
                        "薯片",
                        "坚果",
                        "果干",
                        "肉脯",
                        "牛肉干",
                        "海苔",
                        "蛋白棒",
                        "代餐",
                        "谷物",
                        "燕麦",
                        "麦片",
                        "低卡",
                        "能量棒",
                        "魔芋",
                        "snack",
                        "snacks",
                        "chips",
                        "nuts",
                        "granola",
                        "oatmeal",
                        "protein bar",
                        "energy bar",
                        "jerky",
                        "cracker",
                        "popcorn",
                        "meal replacement"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "海盐黑椒",
                        "高蛋白原味",
                        "酸奶油洋葱",
                        "炙烤烟熏",
                        "莓果奇亚籽",
                        "海苔脆片",
                        "芝士三重奏",
                        "轻量代餐"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "SALT & PEPPER",
                        "HIGH PROTEIN",
                        "SOUR CREAM",
                        "SMOKED GRILL",
                        "BERRY CHIA",
                        "SEAWEED CRISP",
                        "TRIPLE CHEESE",
                        "LIGHT MEAL"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向高饱和波普活力膨化/麦片风（#6B46C1+#F6AD55），还是 RXBAR 极简透明原料大字标（#F2EDE4+#2B4C7E）？",
                        "正面 2 秒抓取点是否优先放大“高蛋白 / 0糖 / 低卡”数字指标，并配自封拉链磨砂袋结构说明？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "RXBAR美学极简蛋白棒/健康零食包装，#F2EDE4暖白磨砂纸感膜配#2B4C7E深海蓝与#D94E3B信号红大字清单排版，正面极简列出3个真实核心原料，无医院苦情说教感，清晰易读现代货架风",
                        "高饱和波普活力健康膨化零食自立磨砂袋，#6B46C1高级紫底配#F6AD55明橙与#4FD1C5青绿几何撞色，Chunky Retro胖圆展示字，局部高光UV点缀，无廉价爆炸贴",
                        "精品每日坚果螺旋防碎纸罐包装，低噪音营养指标角标，单一可回收环保阻隔材质，柔和哑光质感与清晰透明观察窗设计"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I16",
                CategoryKey = "gourmet_pantry",
                DisplayName = "农产干货与高端调味食材",
                DisplayNameEn = "Agricultural Dried Goods & Gourmet Pantry",
                LegacyCategoryBucket = "food",
                MappedSystemKey = "craft_organic",
                PreferredMotif = HeroMotifKind.BotanicalArch,
                WhitespaceMinPct = 30.0,
                WhitespaceMaxPct = 68.0,
                FocalAreaTargetPct = 41.0,
                MarginTargetPct = 12.0,
                TypeScaleRatio = 1.659,
                PaletteAName = "Graza橄榄绿奶白（挤压式鲜橄榄油）",
                GroundHex = "#6B8E23",
                SecondaryHex = "#F4EFE4",
                AccentHex = "#2E3B16",
                InkHex = "#1C2410",
                UsageRatio = "60:22:10:8",
                PaletteBName = "Fly By Jing川辣朱红明黄（新锐中式辣酱）",
                AltGroundHex = "#C82824",
                AltSecondaryHex = "#F4C238",
                AltAccentHex = "#1B1B1D",
                AltInkHex = "#FFFFFF",
                DefaultSubstrate = "uncoated_kraft",
                MaxTacPercent = 240.0,
                MatsudaTemplateId = "T",
                KobayashiMoodKey = "natural",
                PreferredTopologyKey = "craft_stamp_woodcut",
                SecondaryTopologyKey = "oriental_scroll_plaque",
                PreferredTypoLockupKey = "serif_contrast_editorial",
                PreferredHeroMechanismKey = "bespoke_illustration",
                PreferredContinuityKey = "wrap_band_360",
                PreferredPatternKey = "rice_paper_cloud_silk",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#233A29",
                BrandSignatureAccentHex = "#C89F58",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "瓶身黄金腰封标签 / 典藏档案田野卡片 / 罐头满版叙事插画",
                TypographyCjk = "庄重刻本宋体 / 圆相书法题签 / 醒目洁净黑体（零添加/原酿）",
                TypographyLatin = "Expressive Retro Serif / Apothecary Mono / Bold Grotesque",
                TrackingRule = "拉丁古典衬线宽距+0.12em；溯源参数采用等宽表格数字（tabular figures）",
                DominantStyles = new string[]
                    {
                        "台面装饰级高颜值DTC厨品（Countertop-Worthy DTC）",
                        "百年庄园档案铜版插画（Heritage Estate Pantry）",
                        "日式和纸极简高汤美学（Japanese Dashi Minimalism）",
                        "红土陶瓶/仿生器物雕塑风（Amphora & Tactile Vessel）",
                        "单源产区色彩田野指南（Single-Origin Field Guide）",
                        "新中式轻奢滋补与洁净零添加（Clean-Label Tonic & Zero-Add）"
                    },
                BoxStructures = new string[]
                    {
                        "避光陶瓷/烤漆UV阻隔玻璃油瓶（Opaque UV-Protective Oil Bottle）",
                        "可挤压控量厨师用PET/铝制软管（Chef-Style Squeeze Bottle）",
                        "水滴型经典防滴漏酱油玻璃壶（Drip-Free Teardrop Dispenser）",
                        "手绘波普复古金属扁平鱼罐头（Illustrated Tinned Fish Box）",
                        "六边形蜂巢木质/原浆纸蜂蜜礼盒（Honeycomb Rigid Gift Vessel）",
                        "和纸束袋/抽屉式高汤粉礼匣（Washi Sachet Pantry Gift Box）",
                        "可堆叠铝罐单源香料罐（Stackable Airtight Spice Tin）",
                        "高透无添加玻璃瓶+防潮真空滋补匣（Clear Zero-Add Bottle / Tonic Box）"
                    },
                CraftFinishes = new string[]
                    {
                        "防油耐水合成酒标纸（Wet-Strength Wine Label Stock）",
                        "手工窑变釉面陶瓷与天然红土混烧",
                        "无墨盲压稻穗/蜂巢/松露几何纹理",
                        "哑光黑软触瓶盖与雕塑感瓶塞",
                        "古法蜡封/天然软木塞/纸封瓶口",
                        "FSC认证再生瓦楞运输彩盒"
                    },
                ComplianceIcons = new string[]
                    {
                        "国家地理标志保护产品（GI / PDO / PGI）",
                        "有机/零添加/非转基因/特级初榨（EVOO）认证",
                        "采收年份与单源批次编号（Harvest Date / Lot #）",
                        "辣度/咸度/鲜度风味等级图标",
                        "避光冷藏/开封后保存期限/防潮提示",
                        "SC生产许可与QS/溯源二维码"
                    },
                AntiPatterns = new string[]
                    {
                        "工业化红黄大塑料桶配假欧洲皇室徽章造成的廉价厨房杂乱感",
                        "透明玻璃油瓶忽视光照氧化导致特级初榨橄榄油风味劣化",
                        "瓶嘴无导流控量设计造成倒酱油/辣油挂壁弄脏台面",
                        "传统干货/滋补品满盒红绒布大空箱造成严重运输成本浪费",
                        "无明确“采收年份/零添加”视觉层级导致高端食材溢价无法感知"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "台面装饰级橄榄油瓶",
                        "手绘复古鱼罐头",
                        "日式和纸极简高汤",
                        "避光哑光釉面陶瓶",
                        "红土肌理罗马双耳瓶",
                        "蜂巢模切蜂蜜礼盒",
                        "单源产区田野标签",
                        "高透玻璃零添加酱油",
                        "曜黑金箔松露辣酱",
                        "川辣朱红明黄新锐瓶标"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "countertop-worthy olive oil bottle",
                        "squeeze bottle chef-style packaging",
                        "opaque uv-protective ceramic oil vessel",
                        "neo-psychedelic retro tinned fish box",
                        "japanese minimalist washi dashi pouch",
                        "handcrafted terracotta amphora olive oil",
                        "single-origin field guide spice tin",
                        "heritage botanical preserved food label",
                        "luxury matte black truffle hot sauce",
                        "zero-additive clean label glass bottle"
                    },
                MatchKeywords = new string[]
                    {
                        "食用油",
                        "酱油",
                        "醋",
                        "辣酱",
                        "调味",
                        "调料",
                        "香料",
                        "海盐",
                        "胡椒",
                        "蜂蜜",
                        "果酱",
                        "干货",
                        "菌菇",
                        "香菇",
                        "大米",
                        "五谷",
                        "面条",
                        "高汤",
                        "罐头",
                        "农产",
                        "食材",
                        "olive oil",
                        "evoo",
                        "sauce",
                        "chili",
                        "spice",
                        "honey",
                        "jam",
                        "pantry",
                        "gourmet",
                        "rice",
                        "noodle",
                        "mushroom",
                        "salt",
                        "vinegar",
                        "tinned"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "初榨鲜采",
                        "川辣慢熬",
                        "头道古法",
                        "山珍干货",
                        "海岛日晒",
                        "百花蜜酿",
                        "石磨原香",
                        "时令丰收"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "FIRST HARVEST",
                        "CHILI CRAFT",
                        "FIRST PRESS",
                        "WILD FOREST",
                        "ISLAND SUN",
                        "WILDFLOWER HONEY",
                        "STONE MILLED",
                        "SEASONAL YIELD"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向 Graza 橄榄绿奶白现代厨房美学（#6B8E23+#F4EFE4），还是 Fly By Jing 川辣朱红明黄新锐潮牌风（#C82824+#F4C238）？",
                        "瓶罐包装是否需要考虑避光防油防滑标签，以及 GI/PDO 地标、有机/采收年份与辣鲜度刻度？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "Graza风格特级初榨橄榄油避光陶瓷/挤压瓶标签设计，#6B8E23自然橄榄绿配#F4EFE4暖奶白与#2E3B16深橄榄墨字，防油耐水特种酒标纸，俏皮复古几何衬线与采收年份徽章，清爽现代厨房审美",
                        "Fly By Jing风格新锐中式川辣调味酱瓶盒，#C82824克制朱红配#F4C238暖明黄与#1B1B1D纯黑强对比，简洁图形化辣度刻度，零工业红黄大桶假皇室土味",
                        "日式高汤农产菌菇干货牛皮原浆礼盒，58%雅致留白配单色盲压稻穗/松茸线稿，刻本宋产地故事卡与防潮密封细节，自然质朴手造感"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I17",
                CategoryKey = "health",
                DisplayName = "营养保健与OTC大健康",
                DisplayNameEn = "Vitamins, Supplements & OTC Healthcare",
                LegacyCategoryBucket = "custom",
                MappedSystemKey = "swiss_flagship",
                PreferredMotif = HeroMotifKind.EditorialType,
                WhitespaceMinPct = 38.0,
                WhitespaceMaxPct = 64.0,
                FocalAreaTargetPct = 30.0,
                MarginTargetPct = 12.0,
                TypeScaleRatio = 1.570,
                PaletteAName = "纯净临床暖白",
                GroundHex = "#F6F5F0",
                SecondaryHex = "#E5E2D9",
                AccentHex = "#2E5A4C",
                InkHex = "#1C1E1C",
                UsageRatio = "65/20/10/5",
                PaletteBName = "植物森林深绿",
                AltGroundHex = "#143528",
                AltSecondaryHex = "#264F3D",
                AltAccentHex = "#C8E08B",
                AltInkHex = "#F4F5EE",
                DefaultSubstrate = "uncoated_offset",
                MaxTacPercent = 280.0,
                MatsudaTemplateId = "i",
                KobayashiMoodKey = "formal",
                PreferredTopologyKey = "apothecary_label_grid",
                SecondaryTopologyKey = "swiss_poster_grid",
                PreferredTypoLockupKey = "tabular_mono_data",
                PreferredHeroMechanismKey = "data_infographic_spec",
                PreferredContinuityKey = "framed_back_spec",
                PreferredPatternKey = "copper_etch_grid",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F4F7FB",
                BrandSignatureAccentHex = "#1E5AA8",
                DefaultPriceTier = "masstige",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "12列瑞士药典信息栅格或3×3功效分区模块化网格",
                TypographyCjk = "现代黑体/新宋体几何重构（思源黑体 Medium、方正兰亭黑、克制现代楷体/宋体用于老字号焕新）",
                TypographyLatin = "新格罗特无衬线或药房衬线（Neue Haas Grotesk、Söhne、Editorial New、GT America）",
                TrackingRule = "药理成分/剂量/批次采用 +0.04em 等宽排布，标题紧凑 -0.02em，中文滋补品名 +0.08em 至 +0.15em 营造呼吸感",
                DominantStyles = new string[]
                    {
                        "去医疗恐惧的新式临床极简（Clinical Warmth）",
                        "可续充环保实验室风（Refillable Apothecary）",
                        "新中式轻奢滋补美学（Modern Eastern Tonic）",
                        "情绪功能色块胶囊派（Benefit-Coded Color Block）",
                        "周期表与模块信息栅格（Scientific Grid System）",
                        "触觉无障碍包容式护理（Inclusive Tactile Care）"
                    },
                BoxStructures = new string[]
                    {
                        "可续充绿色/琥珀色厚壁玻璃瓶 + 菌丝体/模压纸浆托盘",
                        "按日分装抽取式日历盒（Daily Sachet Dispenser）",
                        "大口碗型高精白料钻石切割玻璃瓶（鲜炖滋补）",
                        "FSC认证无胶折叠卡纸外盒 + 防误食铝箔泡罩",
                        "双腔分离锁鲜液态瓶盖/冻干独立小罐",
                        "便携药贴式/口香糖式扁平滑盖铝盒"
                    },
                CraftFinishes = new string[]
                    {
                        "触觉盲文压凸与高对比丝网印刷",
                        "亚光触感膜与大豆植物油墨平印",
                        "克制亚金/电化铝冷烫与深压凹",
                        "双层回收瓦楞纸板原浆模塑内衬",
                        "紫外线阻隔琥珀色玻璃与可降解Bio-resin瓶盖"
                    },
                ComplianceIcons = new string[]
                    {
                        "蓝帽保健食品标志/OTC红绿标位预留区",
                        "GMP/NSF/USP/Non-GMO/Vegan极简线框徽标",
                        "营养成分表（Supplement Facts）标准等宽网格",
                        "过敏原提示与每日推荐摄入量图标",
                        "盲文与老年大字剂量警示标识"
                    },
                AntiPatterns = new string[]
                    {
                        "过度医疗恐惧感与警示性荧光大红大蓝堆砌",
                        "传统保健品土豪金祥云配劣质人体发光3D渲染图",
                        "药盒正面挤满超小号功效宣传词缺乏视觉锚点",
                        "不可回收的多层复合塑料瓶身搭配过度发泡棉托盘",
                        "忽略老年及低视力用户的微小字号与难开压旋瓶盖"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "临床温暖极简",
                        "科学透明感",
                        "功效色块编码",
                        "可续充玻璃瓶",
                        "新中式轻奢滋补",
                        "无障碍触感压凸",
                        "瑞士药典信息栅格",
                        "FSC环保纸浆模塑",
                        "等宽成分数据排版",
                        "去污名化日化美学"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "clinical warmth minimalism",
                        "apothecary refillable glass",
                        "benefit-coded color blocking",
                        "Swiss pharma grid",
                        "accessible tactile embossing",
                        "monospace supplement facts",
                        "modern eastern tonic luxury",
                        "de-stigmatized wellness packaging",
                        "mycelium molded pulp tray",
                        "FSC uncoated matte board"
                    },
                MatchKeywords = new string[]
                    {
                        "保健",
                        "保健品",
                        "营养",
                        "维生素",
                        "维C",
                        "钙片",
                        "鱼油",
                        "胶原蛋白",
                        "燕窝",
                        "滋补",
                        "西洋参",
                        "OTC",
                        "非处方",
                        "大健康",
                        "叶黄素",
                        "褪黑素",
                        "补剂",
                        "胶囊",
                        "营养包",
                        "vitamin",
                        "supplement",
                        "probiotic",
                        "omega",
                        "collagen",
                        "health",
                        "healthcare",
                        "otc",
                        "capsule",
                        "wellness",
                        "gmp",
                        "nsf",
                        "usp",
                        "nutrition"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "每日基础",
                        "免疫支持",
                        "肠道平衡",
                        "深度好眠",
                        "眼脑呵护",
                        "骨骼活力",
                        "胶原焕采",
                        "临床溯源"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "DAILY ESSENCE",
                        "IMMUNE SUPPORT",
                        "GUT BALANCE",
                        "RESTFUL SLEEP",
                        "VISION & MIND",
                        "BONE VITALITY",
                        "COLLAGEN GLOW",
                        "CLINICAL TRACE"
                    },
                ClarificationQuestions = new string[]
                    {
                        "定位更偏向纯净临床暖白药典风（#F6F5F0+#2E5A4C），还是植物森林深绿天然滋补风（#143528+#C8E08B）？",
                        "是否需要预留蓝帽/OTC 监管标位、等宽 Supplement Facts 营养表、老年友好大字号或盲文压凸？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "瑞士药典级每日益生菌按日抽取日历盒，#F6F5F0纯净临床暖白特种卡配#E5E2D9浅灰网格与#2E5A4C沉稳医学绿，12列理性栅格与IBM Plex Mono等宽含量数字，无恐怖红蓝医疗感与发光人体3D，大豆油墨哑光触感",
                        "森林植萃营养补剂厚壁玻璃瓶外盒，#143528植物深绿底配#C8E08B柔和嫩叶点缀与亚金极细压凹线框，GMP/Vegan清晰底部认证带，安静可信赖高端健康美学",
                        "无糖胶原蛋白燕窝高端极简滋补礼盒，温润米白棉浆纸配几何切割圆瓶轮廓盲压，零土豪金祥云堆砌，现代清雅轻奢感"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I18",
                CategoryKey = "pet",
                DisplayName = "宠物食品与宠物用品",
                DisplayNameEn = "Pet Food, Treats & Pet Care Supplies",
                LegacyCategoryBucket = "custom",
                MappedSystemKey = "craft_organic",
                PreferredMotif = HeroMotifKind.BotanicalArch,
                WhitespaceMinPct = 36.0,
                WhitespaceMaxPct = 62.0,
                FocalAreaTargetPct = 35.0,
                MarginTargetPct = 11.0,
                TypeScaleRatio = 1.587,
                PaletteAName = "冷静猫系雾灰暖白",
                GroundHex = "#F2F0EC",
                SecondaryHex = "#C9C5BD",
                AccentHex = "#2E3236",
                InkHex = "#181A1C",
                UsageRatio = "64/20/10/6",
                PaletteBName = "人食级鲜粮暖米陶土",
                AltGroundHex = "#F6EFE4",
                AltSecondaryHex = "#D97C54",
                AltAccentHex = "#2F5B48",
                AltInkHex = "#211D19",
                DefaultSubstrate = "uncoated_kraft",
                MaxTacPercent = 240.0,
                MatsudaTemplateId = "V",
                KobayashiMoodKey = "chic",
                PreferredTopologyKey = "craft_stamp_woodcut",
                SecondaryTopologyKey = "split_color_poster",
                PreferredTypoLockupKey = "condensed_allcaps_tracked",
                PreferredHeroMechanismKey = "bespoke_illustration",
                PreferredContinuityKey = "framed_back_spec",
                PreferredPatternKey = "rice_paper_cloud_silk",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F5EFE4",
                BrandSignatureAccentHex = "#2F6B4F",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "双分区情感插画+底部数据栏，或现代杂志居中克制栅格",
                TypographyCjk = "厚重几何黑体与亲和手绘标题结合（思源黑体 Bold、定制拟人圆体、突出含肉率数字）",
                TypographyLatin = "俏皮个性衬线或粗壮几何无衬线（Cooper/Fraunces类复古暖体、ITC Avant Garde、定制趣味字标）",
                TrackingRule = "配方百分比（如92%鲜肉/0谷物）紧密加粗放大，英文品牌字标可适当微宽 +0.03em 呈现家居品格",
                DominantStyles = new string[]
                    {
                        "拟人化精品生活美食（Human-Grade Gourmet）",
                        "双边情感幽默插画（Narrative Illustration）",
                        "冷静克制猫系极简（Calm Feline Minimalism）",
                        "犬类视觉科学配色（Canine-Spectrum Color）",
                        "鲜肉烘焙透明成分党（Transparent Ingredient）",
                        "可玩复用二次纸箱（Playable Upcycled Box）"
                    },
                BoxStructures = new string[]
                    {
                        "八边封平底哑光拉链主粮袋（Flat-Bottom Pouch）",
                        "可变形为猫抓板/猫屋的二次利用瓦楞快递箱",
                        "人食级冷链生鲜定量砖袋与环保保温箱",
                        "麦片盒式风干粮倾倒纸盒（Cereal-Style Carton）",
                        "铝制拉环湿粮主食罐与拼色波浪展示托盘",
                        "提手式可回收单材质猫砂袋/桶"
                    },
                CraftFinishes = new string[]
                    {
                        "哑光触感拉链袋配透明爪印/颗粒观察窗",
                        "单材质可回收PE/Mono-material环保膜",
                        "防油牛皮纸本色印刷配大豆油墨",
                        "高对比专色丝网与微压凹罐体标签",
                        "易撕锁鲜拉链与透气单向排气阀"
                    },
                ComplianceIcons = new string[]
                    {
                        "AAFCO/FEDIAF全价营养达标标识",
                        "无谷/鲜肉含量/低温烘焙极简图标",
                        "每日喂食克重按体重阶梯图表",
                        "犬猫适用阶段与颗粒尺寸1:1示意图",
                        "粗蛋白/粗脂肪/牛磺酸保证值标准框"
                    },
                AntiPatterns = new string[]
                    {
                        "廉价图库宠物啃大骨头摆拍与刺眼荧光绿紫渐变",
                        "动物原料血腥或过度粗犷的生肉写实喷溅图",
                        "忽略多SKU风味色差导致猫狗主粮/幼成粮难以区分",
                        "袋口缺乏密封拉链与防潮锁鲜结构影响复购",
                        "宠物家居快递箱印满廉价广告难以融入现代客厅"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "人食级宠物美食",
                        "冷静猫系极简",
                        "宠物与人情感插画",
                        "鲜肉成分党大字",
                        "犬类视觉蓝黄配色",
                        "二次利用猫抓板箱",
                        "八边封哑光锁鲜袋",
                        "麦片盒风干粮",
                        "手绘暖心叙事",
                        "无谷天然牛皮纸"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "human-grade pet gourmet",
                        "calm feline minimalism",
                        "humorous pet-owner illustration",
                        "canine-spectrum blue yellow",
                        "upcycled cat house shipping box",
                        "flat-bottom matte pouch",
                        "ingredient transparency bold type",
                        "cereal-box air-dried food",
                        "mono-material recyclable bag",
                        "artisanal butcher typography"
                    },
                MatchKeywords = new string[]
                    {
                        "宠物",
                        "猫粮",
                        "狗粮",
                        "冻干",
                        "猫砂",
                        "宠物零食",
                        "罐头猫",
                        "主食罐",
                        "牵引绳",
                        "猫抓板",
                        "宠物洗护",
                        "化毛膏",
                        "营养膏",
                        "鲜粮",
                        "pet",
                        "cat",
                        "dog",
                        "kibble",
                        "pet food",
                        "litter",
                        "treat",
                        "leash",
                        "aafco",
                        "fediaf",
                        "freeze dried",
                        "grain free"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "全价鸡肉",
                        "三文鱼配方",
                        "无谷鲜肉",
                        "幼猫呵护",
                        "肠胃舒敏",
                        "美毛护肤",
                        "冻干生骨肉",
                        "每日能量"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "CHICKEN FORMULA",
                        "SALMON RECIPE",
                        "GRAIN-FREE MEAT",
                        "KITTEN CARE",
                        "DIGESTIVE CALM",
                        "COAT & SKIN",
                        "RAW FREEZE-DRIED",
                        "DAILY VITAL"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向冷静猫系雾灰高级极简（#F2F0EC+#2E3236），还是人食级鲜粮暖米陶土风（#F6EFE4+#D97C54）？",
                        "是否需要区分 SKU 色带（如幼/成/老年、猫/犬），并预留颗粒 1:1 比例图、每日喂食表与 AAFCO 保证值框？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "冷静猫系极简高端无谷猫粮八边封拉链袋，#F2F0EC高级雾灰暖白哑光膜配#C9C5BD柔灰插画线稿与#2E3236深炭粗体品名，杂志居中克制排版，爪印透明观察窗，拒绝廉价荧光绿紫和血腥生肉图",
                        "人食级新鲜宠粮陶土色暖米纸砖礼盒，#F6EFE4暖米底配#D97C54陶土橙与#2F5B48森林绿双色区分SKU，Cooper圆润亲和标题配清晰AAFCO营养保证值表格，像精品有机超市食品般洁净",
                        "可变形猫屋环保瓦楞宠物用品快递盒，原浆再生牛皮纸单色深炭大豆油墨线条插画，简洁实用有趣可持续包装设计"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I19",
                CategoryKey = "toy_culture",
                DisplayName = "母婴童趣与潮玩文创",
                DisplayNameEn = "Baby, Kids, Designer Toys & Cultural Stationery",
                LegacyCategoryBucket = "custom",
                MappedSystemKey = "bauhaus_pop",
                PreferredMotif = HeroMotifKind.BauhausBlocks,
                WhitespaceMinPct = 35.0,
                WhitespaceMaxPct = 68.0,
                FocalAreaTargetPct = 38.0,
                MarginTargetPct = 11.0,
                TypeScaleRatio = 1.577,
                PaletteAName = "蒙氏原木奶油暖调",
                GroundHex = "#F7F3EC",
                SecondaryHex = "#E0C9A6",
                AccentHex = "#4E7A66",
                InkHex = "#25221E",
                UsageRatio = "60/22/10/8",
                PaletteBName = "潮玩高对比幻彩糖果",
                AltGroundHex = "#1E1F29",
                AltSecondaryHex = "#FF6B8B",
                AltAccentHex = "#4CE0B3",
                AltInkHex = "#F8F9FA",
                DefaultSubstrate = "coated_fbb",
                MaxTacPercent = 300.0,
                MatsudaTemplateId = "X",
                KobayashiMoodKey = "pretty",
                PreferredTopologyKey = "bauhaus_modular_poster",
                SecondaryTopologyKey = "quiet_luxury_emboss",
                PreferredTypoLockupKey = "condensed_allcaps_tracked",
                PreferredHeroMechanismKey = "color_block_geometry",
                PreferredContinuityKey = "inner_lid_story",
                PreferredPatternKey = "swiss_dot_matrix",
                PreferFullBleedBrandGround = false,
                BrandSignatureGroundHex = "#F7F3EC",
                BrandSignatureAccentHex = "#4E7A66",
                DefaultPriceTier = "premium",
                ForbiddenIconKeysCsv = "",
                RecommendedGrid = "盲盒采用角色舞台居中+隐藏款侧栏；母婴采用适龄阶段严格网格；文具采用黄金留白腰封结构",
                TypographyCjk = "童趣圆润定制字或文博雅宋/篆书重构（潮玩强调定制膨胀图形字，文创强调人文宋体与现代楷书）",
                TypographyLatin = "积木几何体/ playful人文体/极简日系无衬线（Futura/Avenir/定制IP英文标/Helvetica Neue）",
                TrackingRule = "盲盒IP主标紧凑张扬 -0.02em，文具与母婴参数留白宽松 +0.04em，博物馆典藏标题可拉宽 +0.12em",
                DominantStyles = new string[]
                    {
                        "盲盒拆箱剧场感（Blind-Box Unboxing Theater）",
                        "北欧柔和蒙氏教育风（Soft Montessori Minimal）",
                        "日系纸艺极简文具美学（Japanese Craft Stationery）",
                        "博物馆文博国潮转译（Museum Heritage Modern）",
                        "二次游戏化循环再生盒（Circular Playable Pack）",
                        "高识别系统化母婴矩阵（Systemic Baby Care Grid）"
                    },
                BoxStructures = new string[]
                    {
                        "易撕防窥盲盒纸盒 + 铝箔密闭内袋 + 角色收藏身份卡",
                        "可变形为桌面陈列底座/涂色玩具/收纳屋的模压纸浆盒",
                        "磁吸书本式博物馆文创多层开箱礼盒",
                        "按月龄分段颜色编码订阅式玩具盒（Play Kit）",
                        "减塑裸装纸腰封/牛皮纸护角文具展示盒",
                        "积木大尺寸彩印防震展示瓦楞箱"
                    },
                CraftFinishes = new string[]
                    {
                        "植绒/磨砂/镭射银卡/局部光油触感对比（潮玩标配）",
                        "100%再生模压纸浆无塑环保内衬（儿童玩具趋势）",
                        "压凹盲打、烫哑金与特种棉麻纹理纸（文创书品）",
                        "圆角安全模切与食品级无毒水性油墨（母婴必选）",
                        "隐形撕拉条防二次封装防伪工艺（盲盒刚需）"
                    },
                ComplianceIcons = new string[]
                    {
                        "适龄标识（0-3岁/3+/14+收藏级）与窒息警告图标",
                        "CE/ASTM/3C儿童玩具安全认证与无毒环保标",
                        "母婴A类婴幼儿纺织/PPSU食品接触级图标",
                        "盲盒系列概率公示框与防伪刮码查询区",
                        "FSC森林认证与无塑可回收标志"
                    },
                AntiPatterns = new string[]
                    {
                        "母婴玩具堆砌刺眼荧光原色塑料感与杂乱卡通拼贴",
                        "尖锐纸盒边缘与难以拆除的塑胶扎带威胁儿童安全",
                        "盲盒缺乏防拆易撕拉链引发“二次挑盒”信任危机",
                        "博物馆文创生硬贴上文物大图缺乏当代设计转译",
                        "文具包装过度多层透明塑封违背环保极简趋势"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "潮玩盲盒开箱剧场",
                        "北欧蒙氏柔和木色",
                        "日系纸感极简文具",
                        "文博国潮现代转译",
                        "再生纸浆可玩底座",
                        "适龄分段色块编码",
                        "植绒镭射触感对比",
                        "无塑安全圆角纸盒",
                        "收藏级身份卡结构",
                        "温柔低饱和母婴美学"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "blind box unboxing theater",
                        "soft Montessori wood palette",
                        "Japanese craft stationery minimalism",
                        "museum heritage modern rebrand",
                        "molded pulp playable base",
                        "age-stage color-coded kit",
                        "flock and holo tactile contrast",
                        "plastic-free rounded safety carton",
                        "collectible ID card insert",
                        "muted pastel baby care system"
                    },
                MatchKeywords = new string[]
                    {
                        "母婴",
                        "婴儿",
                        "宝宝",
                        "童趣",
                        "儿童",
                        "奶瓶",
                        "纸尿裤",
                        "辅食",
                        "早教",
                        "绘本",
                        "积木",
                        "文创",
                        "文具",
                        "笔记本",
                        "钢笔",
                        "胶带",
                        "博物馆",
                        "IP联名",
                        "baby",
                        "kids",
                        "toy",
                        "collectible",
                        "stationery",
                        "notebook",
                        "cultural",
                        "montessori",
                        "figurine",
                        "plush"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "云朵初生",
                        "蒙氏木感",
                        "星空隐藏",
                        "森境奇遇",
                        "糖果派对",
                        "匠心文博",
                        "书写时光",
                        "限定收藏"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "CLOUD NEWBORN",
                        "MONTESSORI WOOD",
                        "STARLIGHT SECRET",
                        "FOREST WONDER",
                        "CANDY PARADE",
                        "MUSEUM ARCHIVE",
                        "WRITING HOUR",
                        "LIMITED SERIES"
                    },
                ClarificationQuestions = new string[]
                    {
                        "本次项目属于蒙氏原木母婴温润风（#F7F3EC+#4E7A66），还是潮玩盲盒幻彩糖果风（#1E1F29+#FF6B8B+#4CE0B3）？",
                        "是否需要预留 0-3/3+/14+ 适龄警示、CE/ASTM/3C 标识或盲盒隐藏款概率公示栏？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "蒙氏原木母婴早教积木温润礼盒，#F7F3EC柔和奶油白纸浆无塑盒配#E0C9A6暖木色与#4E7A66莫兰迪鼠尾草绿，圆润亲和Futura几何排版，食品级水性油墨哑光触感，无刺眼荧光塑料感",
                        "潮流盲盒手办幻彩暗夜舞台盒，#1E1F29深邃午夜底配#FF6B8B柔和桃粉与#4CE0B3薄荷青撞色，居中角色舞台局部光油UV，易撕防拆封口与侧栏清晰隐藏款概率公示",
                        "文博艺术文创笔记本磁吸礼盒，雅致棉麻特种纸配哑金盲压压凹，黄金留白腰封结构，克制现代东方馆藏美学"
                    }
            },
            new IndustryDnaProfile
            {
                IndustryId = "I20",
                CategoryKey = "jewelry_fashion",
                DisplayName = "珠宝腕表与时尚配饰",
                DisplayNameEn = "Fine Jewelry, Watches, Eyewear & Fashion Accessories",
                LegacyCategoryBucket = "wearable",
                MappedSystemKey = "editorial_beauty",
                PreferredMotif = HeroMotifKind.EditorialType,
                WhitespaceMinPct = 46.0,
                WhitespaceMaxPct = 78.0,
                FocalAreaTargetPct = 18.0,
                MarginTargetPct = 16.0,
                TypeScaleRatio = 1.536,
                PaletteAName = "永恒知更鸟蓝/蒂芙尼蓝",
                GroundHex = "#81D8D0",
                SecondaryHex = "#FFFFFF",
                AccentHex = "#1B1B1B",
                InkHex = "#141414",
                UsageRatio = "68/20/6/6",
                PaletteBName = "传世酒红金边典藏",
                AltGroundHex = "#6A1B21",
                AltSecondaryHex = "#F5EFE6",
                AltAccentHex = "#C9A154",
                AltInkHex = "#F8F4EC",
                DefaultSubstrate = "luxury_coated",
                MaxTacPercent = 320.0,
                MatsudaTemplateId = "i",
                KobayashiMoodKey = "quiet_luxury",
                PreferredTopologyKey = "monogram_pattern_frame",
                SecondaryTopologyKey = "quiet_luxury_emboss",
                PreferredTypoLockupKey = "serif_contrast_editorial",
                PreferredHeroMechanismKey = "guilloche_pattern",
                PreferredContinuityKey = "inner_lid_story",
                PreferredPatternKey = "guilloche_fine",
                PreferFullBleedBrandGround = true,
                BrandSignatureGroundHex = "#5A1420",
                BrandSignatureAccentHex = "#D4AF6A",
                DefaultPriceTier = "luxury",
                ForbiddenIconKeysCsv = "eco_leaf",
                RecommendedGrid = "黄金中轴绝对对称居中，或建筑偏心单标留白（留白常超65%）",
                TypographyCjk = "典雅金石篆意/现代人文宋体/克制宽字距黑体（强调稀缺感与手工传承）",
                TypographyLatin = "雕版古典衬线或极致克制宽字距无衬线（Didot/Bodoni/Garamond/Optima/定制Monogram）",
                TrackingRule = "高奢品牌字标广泛拉宽 +0.15em 至 +0.28em，呈现从容不迫的殿堂呼吸感；证书编号使用等宽对齐",
                DominantStyles = new string[]
                    {
                        "超级品牌色图腾静奢（Iconic Color Heritage）",
                        "东方古法宫廷典藏（Heritage Eastern Gold）",
                        "建筑雕塑感慢开箱（Architectural Slow Unboxing）",
                        "可持续单材质奢简（Mono-Material Luxury）",
                        "先锋实验解构美学（Avant-Garde Sculptural）",
                        "折纸工程防震表盒（Origami-Engineered Precision）"
                    },
                BoxStructures = new string[]
                    {
                        "经典阻尼天地盖硬质皮革纹/丝绒首饰盒（Slow-Drop Lid）",
                        "隐藏黄铜按扣/磁吸翻转慢开箱结构",
                        "木质烤漆钢琴漆腕表陈列匣 + 皮质表枕",
                        "三浦折叠（Miura-ori）纸基防震环保腕表盒",
                        "便携旅行麂皮卷包/折叠三角皮革眼镜盒",
                        "东方食盒/宫廷窗棂多层抽屉金器典藏匣"
                    },
                CraftFinishes = new string[]
                    {
                        "细腻微压凹烫哑金/香槟金/无墨盲压凹（Blind Deboss）",
                        "意大利仿皮纹特种充皮纸与环保纯素麂皮内衬",
                        "精准声学阻尼“咔嗒”磁吸闭合手感",
                        "手工真丝缎带蝴蝶结与火漆蜡封",
                        "100%单材质模压纸浆云纹内托（替代塑胶植绒托）"
                    },
                ComplianceIcons = new string[]
                    {
                        "GIA/IGI/国检权威珠宝鉴定证书夹槽",
                        "瑞士制造（SWISS MADE）/足金999/Ag925材质微标",
                        "RJC责任珠宝理事会/FSC可持续森林认证",
                        "独立限量编号钢印与保修卡收纳夹层",
                        "防潮抗氧化密封保护袋说明"
                    },
                AntiPatterns = new string[]
                    {
                        "在盒面堆砌硕大Logo、满版闪钻碎亮片与反光土豪金渐变",
                        "打开瞬间缺乏阻尼感导致盖子生硬弹开或极难抠开",
                        "内衬化学刺鼻胶水味或劣质泡沫碎屑沾染珠宝镜面",
                        "过度堆砌厚重塑胶与不可回收多层复合材料背离可持续奢华",
                        "眼镜盒庞大笨重难以随身放入口袋或时尚手包"
                    },
                PromptKeywordsZh = new string[]
                    {
                        "超级品牌色静奢",
                        "黄金中轴大留白",
                        "阻尼慢开箱仪式感",
                        "仿皮充皮纸烫哑金",
                        "东方古法食盒典藏",
                        "三浦折叠环保纸盒",
                        "模压云纹纸浆内托",
                        "先锋实验雕塑容器",
                        "纯素麂皮旅行收纳",
                        "拉宽字距殿堂衬线"
                    },
                PromptKeywordsEn = new string[]
                    {
                        "iconic color heritage luxury",
                        "extreme architectural whitespace",
                        "slow-drop damped lid unboxing",
                        "leather-grain board gold tooling",
                        "eastern palace heirloom casket",
                        "Miura-ori origami watch box",
                        "molded pulp cloud jewelry tray",
                        "avant-garde sculptural eyewear case",
                        "vegan suede travel pouch",
                        "wide-tracked engraved serif"
                    },
                MatchKeywords = new string[]
                    {
                        "珠宝",
                        "钻戒",
                        "钻石",
                        "戒指",
                        "铂金",
                        "项链",
                        "耳环",
                        "手链",
                        "翡翠",
                        "黄金",
                        "足金",
                        "银饰",
                        "珍珠",
                        "奢华腕表",
                        "机械表",
                        "丝巾",
                        "皮具",
                        "卡包",
                        "时尚配饰",
                        "首饰盒",
                        "jewelry",
                        "jewellery",
                        "diamond",
                        "ring",
                        "necklace",
                        "earring",
                        "bracelet",
                        "pearl",
                        "gold",
                        "silver",
                        "watch",
                        "fashion",
                        "accessory"
                    },
                SubBoxTitlePool = new string[]
                    {
                        "永恒印记",
                        "星辰密镶",
                        "传世典藏",
                        "静奢几何",
                        "微光珍珠",
                        "金石之约",
                        "限量钢印",
                        "高定匣盒"
                    },
                SubBoxSubtitlePool = new string[]
                    {
                        "TIMELESS MARK",
                        "STARLIGHT PAVE",
                        "HERITAGE PIECE",
                        "QUIET GEOMETRY",
                        "LUSTRE PEARL",
                        "VOW IN GOLD",
                        "NUMBERED STAMP",
                        "COUTURE CASE"
                    },
                ClarificationQuestions = new string[]
                    {
                        "更偏向知更鸟蓝静奢极简礼盒（#81D8D0+#FFFFFF），还是传世酒红金边典藏匣（#6A1B21+#C9A154）？",
                        "内衬与证书槽是否需标注纯素麂皮绒、GIA/国检证书夹层、限量钢印或真丝缎带火漆？"
                    },
                SuggestedPrompts = new string[]
                    {
                        "永恒知更鸟蓝静奢珠宝首饰硬质阻尼礼盒，#81D8D0纯净知更鸟蓝特种充皮纸配#FFFFFF纯白真丝缎带与#1B1B1B极小微压凹黑字，70%超高克制留白，黄金中轴绝对对称，拒绝满版闪钻碎亮片土豪金",
                        "传世酒红金边机械腕表典藏匣盒，#6A1B21沉稳酒红充皮纸配#F5EFE6象牙内衬与#C9A154极细哑金双线边框，隐藏黄铜按扣与声学阻尼开合感，高级博物馆级静奢光影",
                        "极简时尚设计师墨镜三浦折纸硬盒，建筑偏心单标留白，未涂布厚重棉麻灰白纸感，极细Didot宽距大写字标，静谧高级配饰美学"
                    }
            }
            };
        }

        /// <summary>按权重路由器匹配最佳行业（结合 CustomPrompt/ProductName/BrandName/Tagline/CategoryKey/Dieline BoxName）。</summary>
        public static IndustryMatchResult MatchIndustry(PackagingBrief brief, DielineDesignSnapshot dieline)
        {
            IndustryMatchResult fallback = new IndustryMatchResult();
            fallback.Profile = AllIndustries[0];
            fallback.Confidence = 0.25;
            fallback.RawScore = 0;
            fallback.IsFallback = true;
            fallback.MatchReason = "默认兜底：音频与真无线耳机";

            if (brief == null && dieline == null)
                return fallback;

            string customPrompt = brief != null ? (brief.CustomPrompt ?? "") : "";
            string productName = brief != null ? (brief.ProductName ?? "") : "";
            string tagline = brief != null ? (brief.Tagline ?? "") : "";
            string brandName = brief != null ? (brief.BrandName ?? "") : "";
            string sellingPoints = brief != null ? (brief.SellingPoints ?? "") : "";
            string specSummary = brief != null ? (brief.SpecSummary ?? "") : "";
            string categoryKey = brief != null ? (brief.CategoryKey ?? "").Trim().ToLowerInvariant() : "";
            string dielineText = "";
            if (dieline != null)
            {
                dielineText = (dieline.BoxName ?? "") + " " + (dieline.Category ?? "") + " " + (dieline.StyleFamily ?? "");
            }

            string lowCustom = customPrompt.ToLowerInvariant();
            string lowProduct = productName.ToLowerInvariant();
            string lowTagline = tagline.ToLowerInvariant();
            string lowBrand = brandName.ToLowerInvariant();
            string lowSelling = sellingPoints.ToLowerInvariant();
            string lowSpec = specSummary.ToLowerInvariant();
            string lowDieline = dielineText.ToLowerInvariant();

            IndustryDnaProfile bestProfile = null;
            int bestScore = -1;
            int secondScore = 0;
            List<string> bestHits = null;
            string bestCategoryReason = "";

            IndustryDnaProfile[] pool = All100Industries;
            for (int i = 0; i < pool.Length; i++)
            {
                IndustryDnaProfile p = pool[i];
                bool isCore20 = i < AllIndustries.Length;
                int score = 0;
                List<string> hits = new List<string>();
                HashSet<string> hitSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string catReason = "";

                if (p.MatchKeywords != null)
                {
                    for (int k = 0; k < p.MatchKeywords.Length; k++)
                    {
                        string kw = p.MatchKeywords[k];
                        if (string.IsNullOrEmpty(kw))
                            continue;
                        string lowKw = kw.ToLowerInvariant();
                        int kwScore = 0;
                        int bonus = kw.Length >= 4 ? 6 : (kw.Length == 3 ? 4 : (kw.Length == 1 ? -2 : 0));

                        if (ContainsKeyword(lowCustom, lowKw)) kwScore += 10 + bonus;
                        if (ContainsKeyword(lowProduct, lowKw)) kwScore += 8 + bonus;
                        if (ContainsKeyword(lowTagline, lowKw)) kwScore += 5;
                        if (ContainsKeyword(lowBrand, lowKw)) kwScore += 4;
                        if (ContainsKeyword(lowDieline, lowKw)) kwScore += 4;
                        if (ContainsKeyword(lowSelling, lowKw)) kwScore += 3;
                        if (ContainsKeyword(lowSpec, lowKw)) kwScore += 2;

                        if (kwScore > 0)
                        {
                            score += kwScore;
                            if (hitSet.Add(kw) && hits.Count < 4)
                                hits.Add(kw);
                        }
                    }
                }

                // CategoryKey exact match & legacy bucket fallback (I21..I100 never hijack generic legacy buckets without explicit keyword hit)
                if (!string.IsNullOrEmpty(categoryKey))
                {
                    if (string.Equals(p.CategoryKey, categoryKey, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 12;
                        catReason = "品类直配：" + p.CategoryKey;
                    }
                    else if (isCore20 && string.Equals(p.LegacyCategoryBucket, categoryKey, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 5;
                        if (IsPrimaryBucketRepresentative(p.IndustryId, categoryKey))
                            score += 2;
                        if (string.IsNullOrEmpty(catReason))
                            catReason = "旧类目映射：" + categoryKey;
                    }
                }

                // V3 Section 2.2 disambiguation guardrail: I01..I20 get +2 baseline tie-breaker when matched;
                // I21..I100 win only when specific niche keywords score strictly higher than Core-20.
                if (isCore20 && score > 0)
                    score += 2;

                if (score > bestScore)
                {
                    secondScore = bestScore < 0 ? 0 : bestScore;
                    bestScore = score;
                    bestProfile = p;
                    bestHits = hits;
                    bestCategoryReason = catReason;
                }
                else if (score > secondScore)
                {
                    secondScore = score;
                }
            }

            if (bestProfile == null || bestScore <= 0)
                return fallback;

            double rawConf = (double)bestScore / ((double)bestScore + 18.0);
            double marginBonus = bestScore > secondScore
                ? Math.Min(0.18, ((double)(bestScore - secondScore) / (double)Math.Max(1, bestScore)) * 0.22)
                : 0.0;
            double conf = Math.Min(0.99, Math.Max(0.25, rawConf + marginBonus));

            string reason;
            if (bestHits != null && bestHits.Count > 0)
                reason = "关键词命中：" + string.Join("/", bestHits.ToArray());
            else if (!string.IsNullOrEmpty(bestCategoryReason))
                reason = bestCategoryReason;
            else
                reason = "智能路由：" + bestProfile.DisplayName;

            IndustryMatchResult result = new IndustryMatchResult();
            result.Profile = bestProfile;
            result.Confidence = Math.Round(conf, 3);
            result.RawScore = bestScore;
            result.MatchReason = reason;
            result.IsFallback = (bestHits == null || bestHits.Count == 0) && string.IsNullOrEmpty(bestCategoryReason);
            return result;
        }

        private static bool IsPrimaryBucketRepresentative(string industryId, string legacyBucket)
        {
            if (legacyBucket == "earbuds") return industryId == "I01";
            if (legacyBucket == "wearable") return industryId == "I02";
            if (legacyBucket == "mouse" || legacyBucket == "keyboard") return industryId == "I03";
            if (legacyBucket == "powerbank") return industryId == "I04";
            if (legacyBucket == "beauty") return industryId == "I05";
            if (legacyBucket == "food") return industryId == "I13";
            if (legacyBucket == "custom") return industryId == "I17";
            return false;
        }

        private static bool ContainsKeyword(string lowerText, string lowerKw)
        {
            if (string.IsNullOrEmpty(lowerText) || string.IsNullOrEmpty(lowerKw))
                return false;

            bool isAscii = true;
            for (int i = 0; i < lowerKw.Length; i++)
            {
                if (lowerKw[i] > 127)
                {
                    isAscii = false;
                    break;
                }
            }

            if (!isAscii)
                return lowerText.IndexOf(lowerKw, StringComparison.Ordinal) >= 0;

            int start = 0;
            while (start <= lowerText.Length - lowerKw.Length)
            {
                int idx = lowerText.IndexOf(lowerKw, start, StringComparison.Ordinal);
                if (idx < 0)
                    return false;

                bool leftOk = (idx == 0) || !IsAsciiWordChar(lowerText[idx - 1]);
                int endIdx = idx + lowerKw.Length;
                bool rightOk = (endIdx >= lowerText.Length) || !IsAsciiWordChar(lowerText[endIdx]);

                if (leftOk && rightOk)
                    return true;

                start = idx + 1;
            }
            return false;
        }

        private static bool IsAsciiWordChar(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        }

        /// <summary>按 "I01".."I100" 精确查询（大小写不敏感）；未命中返回 null。</summary>
        public static IndustryDnaProfile GetById(string industryId)
        {
            if (string.IsNullOrWhiteSpace(industryId))
                return null;
            string q = industryId.Trim();
            for (int i = 0; i < All100Industries.Length; i++)
            {
                if (string.Equals(All100Industries[i].IndustryId, q, StringComparison.OrdinalIgnoreCase))
                    return All100Industries[i];
            }
            return null;
        }

        /// <summary>按 categoryKey（如 "tea"、"skincare"、"olive_camellia_oil" 等，覆盖全 100 行业）查询；未命中返回 null。</summary>
        public static IndustryDnaProfile GetByCategoryKey(string categoryKey)
        {
            if (string.IsNullOrWhiteSpace(categoryKey))
                return null;
            string q = categoryKey.Trim();
            for (int i = 0; i < All100Industries.Length; i++)
            {
                if (string.Equals(All100Industries[i].CategoryKey, q, StringComparison.OrdinalIgnoreCase))
                    return All100Industries[i];
            }
            return null;
        }

        /// <summary>返回兼容旧 8 类桶的代表行业列表（检索全 100 行业）。</summary>
        public static List<IndustryDnaProfile> GetByLegacyBucket(string legacyBucket)
        {
            List<IndustryDnaProfile> list = new List<IndustryDnaProfile>();
            if (string.IsNullOrWhiteSpace(legacyBucket))
                return list;
            string q = legacyBucket.Trim().ToLowerInvariant();
            if (q == "keyboard")
                q = "mouse";
            for (int i = 0; i < All100Industries.Length; i++)
            {
                if (string.Equals(All100Industries[i].LegacyCategoryBucket, q, StringComparison.OrdinalIgnoreCase))
                    list.Add(All100Industries[i]);
            }
            return list;
        }

        /// <summary>为多子盒礼盒（如 N13 = 6 盒）生成行业专属叙事标题/副标列表。</summary>
        public static List<SubBoxStoryItem> BuildSubBoxTitlesForIndustry(
            IndustryDnaProfile profile,
            int count,
            string productName)
        {
            List<SubBoxStoryItem> list = new List<SubBoxStoryItem>();
            if (count <= 0)
                return list;

            IndustryDnaProfile p = profile ?? AllIndustries[0];
            string[] titles = (p.SubBoxTitlePool != null && p.SubBoxTitlePool.Length > 0)
                ? p.SubBoxTitlePool
                : new string[] { "典藏序章", "核心风味", "匠心精研", "臻享时刻", "限量版本", "圆满礼赞" };
            string[] subs = (p.SubBoxSubtitlePool != null && p.SubBoxSubtitlePool.Length > 0)
                ? p.SubBoxSubtitlePool
                : new string[] { "CHAPTER ONE", "SIGNATURE NOTE", "CRAFTED DETAIL", "MOMENT OF CARE", "LIMITED EDITION", "COMPLETE SET" };

            string motifPrefix = "editorial_";
            if (p.PreferredMotif == HeroMotifKind.CelestialMoon) motifPrefix = "lunar_";
            else if (p.PreferredMotif == HeroMotifKind.InkMountain) motifPrefix = "mountain_";
            else if (p.PreferredMotif == HeroMotifKind.BotanicalArch) motifPrefix = "arch_";
            else if (p.PreferredMotif == HeroMotifKind.BauhausBlocks) motifPrefix = "bauhaus_";
            else if (p.PreferredMotif == HeroMotifKind.ProductStage) motifPrefix = "stage_";

            for (int i = 0; i < count; i++)
            {
                SubBoxStoryItem item = new SubBoxStoryItem();
                item.Index = i + 1;
                item.NumberCode = (i + 1).ToString("D2");
                item.ChineseNumeral = i < ChineseNumerals.Length ? ChineseNumerals[i] : (i + 1).ToString();
                item.Title = titles[i % titles.Length];
                item.Subtitle = subs[i % subs.Length];
                item.MotifVariant = motifPrefix + ((i % 6) + 1).ToString();
                item.InvertMedallion = (i % 2 == 1);
                list.Add(item);
            }
            return list;
        }

        /// <summary>生成可直接注入 BuildPackagingPrompt 的行业 DNA 约束文本块（含网格/排印/工艺/反模式词典）。</summary>
        public static string FormatIndustryPromptBlock(
            IndustryMatchResult match,
            bool isFlatCover,
            double aspectRatio)
        {
            IndustryDnaProfile p = (match != null && match.Profile != null) ? match.Profile : AllIndustries[0];
            double confPct = match != null ? Math.Round(match.Confidence * 100.0, 0) : 0.0;

            StringBuilder sb = new StringBuilder();
            sb.Append("【行业审美 DNA 规范 · ");
            sb.Append(p.IndustryId);
            sb.Append(" ");
            sb.Append(p.DisplayName);
            sb.Append(" / ");
            sb.Append(p.DisplayNameEn);
            if (match != null)
            {
                sb.Append("（匹配度 ");
                sb.Append(confPct.ToString("0"));
                sb.Append("%");
                if (!string.IsNullOrEmpty(match.MatchReason))
                {
                    sb.Append("，");
                    sb.Append(match.MatchReason);
                }
                sb.Append("）");
            }
            sb.AppendLine("】");

            sb.Append("- V3 商业构图与字组指令：主拓扑 ");
            sb.Append(string.IsNullOrEmpty(p.PreferredTopologyKey) ? "swiss_poster_grid" : p.PreferredTopologyKey);
            if (!string.IsNullOrEmpty(p.SecondaryTopologyKey))
            {
                sb.Append("（备选 ");
                sb.Append(p.SecondaryTopologyKey);
                sb.Append("）");
            }
            sb.Append(" | 字组锁排 ");
            sb.Append(string.IsNullOrEmpty(p.PreferredTypoLockupKey) ? "condensed_allcaps_tracked" : p.PreferredTypoLockupKey);
            sb.Append(" | 主视觉撑场 ");
            sb.Append(string.IsNullOrEmpty(p.PreferredHeroMechanismKey) ? "super_typography" : p.PreferredHeroMechanismKey);
            sb.Append(" | 360°跨面 ");
            sb.Append(string.IsNullOrEmpty(p.PreferredContinuityKey) ? "wrap_band_360" : p.PreferredContinuityKey);
            sb.Append(" | 底纹肌理 ");
            sb.AppendLine(string.IsNullOrEmpty(p.PreferredPatternKey) ? "swiss_dot_matrix" : p.PreferredPatternKey);

            if (!string.IsNullOrEmpty(p.BrandSignatureGroundHex))
            {
                sb.Append(p.PreferFullBleedBrandGround
                    ? "- 品牌满底专色战略（优先满底专色，打破淡米白撞衫）：招牌满底 "
                    : "- 品牌招牌专色基调：主底 ");
                sb.Append(p.BrandSignatureGroundHex);
                if (!string.IsNullOrEmpty(p.BrandSignatureAccentHex))
                {
                    sb.Append(" + 烫印/强调专色 ");
                    sb.Append(p.BrandSignatureAccentHex);
                }
                sb.Append(" | 默认价格带 ");
                sb.AppendLine(string.IsNullOrEmpty(p.DefaultPriceTier) ? "premium" : p.DefaultPriceTier);
            }

            if (!string.IsNullOrEmpty(p.ForbiddenIconKeysCsv))
            {
                sb.Append("- 行业禁用误配微图标（严禁跨界错用）：");
                sb.AppendLine(p.ForbiddenIconKeysCsv);
            }

            sb.Append("- 量化版式预算：目标留白 ");
            sb.Append(p.WhitespaceMinPct.ToString("0.#"));
            sb.Append("%-");
            sb.Append(p.WhitespaceMaxPct.ToString("0.#"));
            sb.Append("%；主体焦点占比约 ");
            sb.Append(p.FocalAreaTargetPct.ToString("0.#"));
            sb.Append("%；安全边距 ≥");
            sb.Append(p.MarginTargetPct.ToString("0.#"));
            sb.Append("%；字号阶梯比约 ");
            sb.Append(p.TypeScaleRatio.ToString("0.##"));
            sb.AppendLine("；光学中心 (0.50, 0.46)。");

            sb.Append("- 推荐网格与排印：");
            sb.Append(p.RecommendedGrid);
            sb.Append(" | 中文字体参考：");
            sb.Append(p.TypographyCjk);
            sb.Append(" | 西文字体参考：");
            sb.Append(p.TypographyLatin);
            if (!string.IsNullOrEmpty(p.TrackingRule))
            {
                sb.Append(" | 字距：");
                sb.Append(p.TrackingRule);
            }
            sb.AppendLine();

            sb.Append("- 标志 60/30/10 配色（");
            sb.Append(p.PaletteAName);
            sb.Append("，比例 ");
            sb.Append(p.UsageRatio);
            sb.Append("）：底色 ");
            sb.Append(p.GroundHex);
            sb.Append(" / 辅色 ");
            sb.Append(p.SecondaryHex);
            sb.Append(" / 强调 ");
            sb.Append(p.AccentHex);
            sb.Append(" / 墨色 ");
            sb.Append(p.InkHex);
            sb.Append(" | Matsuda 模板：");
            sb.Append(p.MatsudaTemplateId);
            sb.Append(" | 小林重顺意象：");
            sb.Append(p.KobayashiMoodKey);
            sb.Append(" | 承印物上限 TAC ≤ ");
            sb.Append(p.MaxTacPercent.ToString("0"));
            sb.AppendLine("%。");

            if (p.CraftFinishes != null && p.CraftFinishes.Length > 0)
            {
                sb.Append("- 材质与印刷工艺：");
                sb.AppendLine(JoinTop(p.CraftFinishes, 4, "；"));
            }

            if (p.PromptKeywordsEn != null && p.PromptKeywordsEn.Length > 0)
            {
                sb.Append("- Visual DNA keywords: ");
                sb.AppendLine(JoinTop(p.PromptKeywordsEn, 6, ", "));
            }

            if (p.AntiPatterns != null && p.AntiPatterns.Length > 0)
            {
                sb.Append("- 严禁反模式（Anti-Trash）：");
                sb.AppendLine(JoinTop(p.AntiPatterns, 4, "；"));
            }

            if (isFlatCover)
                sb.AppendLine("- 平面印刷视角约束：严格平铺正视主封面，保持零透视畸变、零阴影外框与高清晰可印刷边缘。");
            else
                sb.AppendLine("- 棚拍视角约束：棚拍柔和主光与真实接触影，纸张纤维/压纹触感自然真实，避免过曝塑料高光。");

            sb.Append("- ");
            sb.Append(BuildAspectSafeCompositionHint(aspectRatio));
            return sb.ToString();
        }

        /// <summary>返回针对极端宽高比（>=2.2 超宽扁 或 <=0.45 超细长）的安全构图裁切提示。</summary>
        public static string BuildAspectSafeCompositionHint(double aspectRatio)
        {
            if (double.IsNaN(aspectRatio) || double.IsInfinity(aspectRatio) || aspectRatio <= 0.0)
                return "常规比例安全构图：主视觉与全部核心文案维持在 8%–16% 行业标准安全边距内，光学中心略偏上 (0.50, 0.46)。";

            if (aspectRatio >= 2.2)
            {
                return "超宽扁盒安全构图（Aspect=" + aspectRatio.ToString("0.00")
                    + "）：Wide panoramic composition; keep hero product, brand wordmark, and all text strictly inside the central 72% horizontal safe zone and middle 70% vertical zone to survive AspectFill crop.";
            }
            if (aspectRatio <= 0.45)
            {
                return "超细长竖盒安全构图（Aspect=" + aspectRatio.ToString("0.00")
                    + "）：Tall slender vertical composition; centered vertical axis with generous top/bottom negative space, keep all typography inside the central 74% width safe band.";
            }
            return "常规比例安全构图（Aspect=" + aspectRatio.ToString("0.00")
                + "）：维持 8%–16% 行业标准安全边距，主焦点位于光学中心 (0.50, 0.46)，核心文字与标识距裁切边 ≥ 5%。";
        }

        private static string JoinTop(string[] items, int maxCount, string sep)
        {
            if (items == null || items.Length == 0 || maxCount <= 0)
                return "";
            int n = Math.Min(items.Length, maxCount);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(sep);
                sb.Append(items[i]);
            }
            return sb.ToString();
        }
    }
}
