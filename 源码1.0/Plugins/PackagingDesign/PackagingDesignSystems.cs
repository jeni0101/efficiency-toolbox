using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    public enum PackagingSystemId
    {
        NeoChineseLuxury = 0,
        SwissFlagship = 1,
        CyberEsports = 2,
        EditorialBeauty = 3,
        BauhausPop = 4,
        CraftOrganic = 5
    }

    public enum HeroMotifKind
    {
        CelestialMoon = 0,
        InkMountain = 1,
        BotanicalArch = 2,
        BauhausBlocks = 3,
        ProductStage = 4,
        EditorialType = 5
    }

    public sealed class SubBoxStoryItem
    {
        public int Index { get; set; }
        public string NumberCode { get; set; }
        public string ChineseNumeral { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string MotifVariant { get; set; }
        public bool InvertMedallion { get; set; }

        public SubBoxStoryItem()
        {
            Index = 1;
            NumberCode = "01";
            ChineseNumeral = "壹";
            Title = "";
            Subtitle = "";
            MotifVariant = "lunar_1";
            InvertMedallion = false;
        }
    }

    public sealed class ResolvedDesignSystem
    {
        public PackagingSystemId SystemId { get; set; }
        public string SystemKey { get; set; }
        public string DisplayName { get; set; }
        public string SubVariant { get; set; } // e.g. "industrial_grid", "modern_tech", ""
        public HeroMotifKind HeroMotif { get; set; }
        public bool IsDarkGround { get; set; }
        public bool IsLowInkPaper { get; set; }
        public bool HasExplicitPromptColors { get; set; }
        public List<string> ExtractedPromptHexColors { get; set; }

        // 60 / 30 / 10 Print-Safe Palette
        public Color Ground { get; set; }
        public Color GroundShade { get; set; }
        public Color SurfaceElevated { get; set; }
        public Color Secondary { get; set; }
        public Color SecondaryLight { get; set; }
        public Color Accent { get; set; }
        public Color AccentHighlight { get; set; }
        public Color AccentSoft { get; set; }
        public Color SealColor { get; set; }
        public Color InkPrimary { get; set; }
        public Color InkSecondary { get; set; }
        public Color InkMuted { get; set; }
        public Color OnSecondary { get; set; }
        public Color OnAccent { get; set; }
        public Color Hairline { get; set; }
        public Color CardSurface { get; set; }
        public Color CardBorder { get; set; }
        public Color ComplianceInk { get; set; }

        // Active 5-Agent Flags (driven by PackagingBrief.IsAgentEnabled)
        public bool EnableColorCraft { get; set; }
        public bool EnableLayoutGrid { get; set; }
        public bool EnableTypography { get; set; }
        public bool EnableGraphicsIcons { get; set; }
        public bool EnableComplianceSpec { get; set; }

        // Resolved Typography Families (Windows-native CJK + Latin optical pairing)
        public string DisplayFamily { get; set; }
        public string LatinDisplayFamily { get; set; }
        public string SerifFamily { get; set; }
        public string LatinSerifFamily { get; set; }
        public string UiFamily { get; set; }
        public string MonoFamily { get; set; }

        // Watermark / Substrate Band Tokens
        public Color BandSurface { get; set; }
        public Color WatermarkColor { get; set; }
        public Color ShadowTint { get; set; }

        // Editorial Storytelling Metadata
        public string HeroSealText { get; set; }
        public string SubBoxUnitSpec { get; set; }
        public List<SubBoxStoryItem> SubBoxItems { get; set; }

        public ResolvedDesignSystem()
        {
            SystemId = PackagingSystemId.SwissFlagship;
            SystemKey = "swiss_flagship";
            DisplayName = "极简瑞士旗舰";
            SubVariant = "";
            HeroMotif = HeroMotifKind.ProductStage;
            ExtractedPromptHexColors = new List<string>();
            SubBoxItems = new List<SubBoxStoryItem>();
            EnableColorCraft = true;
            EnableLayoutGrid = true;
            EnableTypography = true;
            EnableGraphicsIcons = true;
            EnableComplianceSpec = true;
            DisplayFamily = "Microsoft YaHei UI";
            LatinDisplayFamily = "Segoe UI";
            SerifFamily = "NSimSun";
            LatinSerifFamily = "Georgia";
            UiFamily = "Microsoft YaHei UI";
            MonoFamily = "Consolas";
            HeroSealText = "";
            SubBoxUnitSpec = "";
        }

        public string GetTitleFontFamily(string sampleText = null, float sizePx = 18f)
        {
            if (!EnableTypography)
                return UiFamily;
            bool isLatinOnly = IsMostlyLatinText(sampleText);
            if (SystemId == PackagingSystemId.NeoChineseLuxury || SystemId == PackagingSystemId.EditorialBeauty)
            {
                if (isLatinOnly && !string.IsNullOrEmpty(LatinSerifFamily))
                    return LatinSerifFamily;
                // Avoid jagged legacy bitmap SimSun below 14px
                if (sizePx >= 14f && !string.IsNullOrEmpty(SerifFamily))
                    return SerifFamily;
                return DisplayFamily;
            }
            if (isLatinOnly && !string.IsNullOrEmpty(LatinDisplayFamily))
                return LatinDisplayFamily;
            return DisplayFamily;
        }

        private static bool IsMostlyLatinText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] > 127) return false;
            }
            return true;
        }
    }

    public sealed class DistilledSampleBenchmark
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ReferenceSource { get; set; }
        public string[] Categories { get; set; }
        public string[] StyleTags { get; set; }
        public string GroundHex { get; set; }
        public string SecondaryHex { get; set; }
        public string AccentHex { get; set; }
        public string InkHex { get; set; }
        public string TypographyNote { get; set; }
        public string GridRule { get; set; }
        public string PhotoTreatment { get; set; }
        public string FinishCraft { get; set; }
        public string AntiTrashRules { get; set; }
        public string SubBoxStrategy { get; set; }

        public DistilledSampleBenchmark()
        {
            Id = "";
            Name = "";
            ReferenceSource = "";
            Categories = new string[0];
            StyleTags = new string[0];
            GroundHex = "#F5F6F8";
            SecondaryHex = "#18181B";
            AccentHex = "#2563EB";
            InkHex = "#0F172A";
            TypographyNote = "";
            GridRule = "";
            PhotoTreatment = "";
            FinishCraft = "";
            AntiTrashRules = "";
            SubBoxStrategy = "";
        }
    }

    /// <summary>
    /// 蒸馏自 Pentawards / Behance / The Dieline / ZCOOL 站酷精选包装的 18 套真实标杆样本与 6 大商业包装设计系统引擎。
    /// 负责提示词智能解析（含显式 #RRGGBB 角色识别）、18 套标杆样本匹配、60/30/10 印刷配色推演、子盒序列叙事策划与高精 GDI+ 艺术母题绘制。
    /// </summary>
    public static class PackagingDesignSystems
    {
        public static readonly DistilledSampleBenchmark[] AllBenchmarks = BuildDistilledBenchmarks();

        private static DistilledSampleBenchmark[] BuildDistilledBenchmarks()
        {
            return new DistilledSampleBenchmark[]
            {
                // ==================== Earbuds / Audio (3) ====================
                new DistilledSampleBenchmark
                {
                    Id = "apple_airpods_relief",
                    Name = "Apple AirPods 旗舰极简浮雕白盒",
                    ReferenceSource = "Apple Industrial Packaging / The Dieline Hall of Fame",
                    Categories = new string[] { "earbuds", "wearable", "custom" },
                    StyleTags = new string[] { "swiss_flagship", "minimal", "极简", "白盒", "留白", "苹果", "apple", "耳机", "音频", "蓝牙耳机" },
                    GroundHex = "#F7F8FA",
                    SecondaryHex = "#E5E8EE",
                    AccentHex = "#111827",
                    InkHex = "#111827",
                    TypographyNote = "超克制无衬线几何字标，正面仅保留 1 组主标与极简型号，字号层级 3.8:1，45%+ 呼吸留白",
                    GridRule = "严格居中轴线 + 四周 8% 安全出血边距 + 0.5pt 极细底栏分割线",
                    PhotoTreatment = "真实产品实拍图自动去白底，58% 占比居中悬浮，配极淡柔和底部接触影，严禁卡通矢量轮廓",
                    FinishCraft = "高白哑光触感纸 + 产品主体微凸压印（Blind Emboss）+ 局部亮 UV 强调",
                    AntiTrashRules = "禁杂乱促销角标、禁满屏参数轰炸、禁廉价发光特效与假矢量耳机线稿",
                    SubBoxStrategy = "极简纯白编号托盒（01–N），仅以微压印编号与细灰分割线维持统一秩序"
                },
                new DistilledSampleBenchmark
                {
                    Id = "bo_beoplay_editorial",
                    Name = "Bang & Olufsen Beoplay 北欧编辑质感盒",
                    ReferenceSource = "Bang & Olufsen / Pentawards Consumer Electronics",
                    Categories = new string[] { "earbuds", "wearable", "custom" },
                    StyleTags = new string[] { "swiss_flagship", "editorial_beauty", "轻奢", "北欧", "音频", "b&o", "质感", "灰白", "香槟金" },
                    GroundHex = "#EFECE7",
                    SecondaryHex = "#242321",
                    AccentHex = "#B89A67",
                    InkHex = "#1E1D1B",
                    TypographyNote = "宽字距大写品牌字标（tracking 0.22em）配温润哑金分割线，杂志感双栏规格排版",
                    GridRule = "黄金分割 0.382/0.618 构图 + 7% 安全边距 + 居中平衡版式",
                    PhotoTreatment = "产品实拍图柔和棚拍暖调修饰，去除杂乱背景并融合砂岩棉纸底色，配柔焦环境影",
                    FinishCraft = "北欧暖灰特种棉纹纸 + 哑光香槟金烫印 + 柔和触感覆膜",
                    AntiTrashRules = "禁高饱和荧光撞色、禁生硬卡片边框堆叠、禁假矢量商品插图",
                    SubBoxStrategy = "暖灰与炭墨交替微框子盒，居中烫金序号与品名，保持展陈级克制"
                },
                new DistilledSampleBenchmark
                {
                    Id = "nothing_ear_techgrid",
                    Name = "Nothing Ear 工业点阵精密工程盒",
                    ReferenceSource = "Nothing Technology / Behance Industrial Packaging Featured",
                    Categories = new string[] { "earbuds", "keyboard", "powerbank", "custom" },
                    StyleTags = new string[] { "swiss_flagship", "industrial_grid", "点阵", "工业", "蓝图", "工程", "nothing", "透明", "极客" },
                    GroundHex = "#F2F3F5",
                    SecondaryHex = "#18181B",
                    AccentHex = "#DC2626",
                    InkHex = "#111318",
                    TypographyNote = "等宽工程编号（01 / 02 / 03）配粗体无衬线型号，左上型号坐标与右上红块索引",
                    GridRule = "瑞士 12 栏精密框线网格 + 3% 透明点阵底纹 + 十字准星对齐刻度",
                    PhotoTreatment = "实拍产品图高清透明抠底置于居中点阵圆环内，无照片时走纯瑞士工程排版矩阵",
                    FinishCraft = "哑白微纹理卡纸 + 红色专色压块 + 精细黑墨丝印工程刻度",
                    AntiTrashRules = "禁圆角渐变炫光、禁无关装饰贴纸、禁粗劣矢量硬件简笔画",
                    SubBoxStrategy = "等宽编号工程格（MODULE 01..N），框线精准对齐并标注独立序号标签"
                },

                // ==================== Mouse / Keyboard (3) ====================
                new DistilledSampleBenchmark
                {
                    Id = "logitech_superlight_swiss",
                    Name = "Logitech PRO X Superlight 极简瑞士外设盒",
                    ReferenceSource = "Logitech G PRO Series / The Dieline Tech Packaging",
                    Categories = new string[] { "mouse", "keyboard", "powerbank" },
                    StyleTags = new string[] { "swiss_flagship", "modern_tech", "鼠标", "罗技", "极简", "轻量化", "科技", "logitech" },
                    GroundHex = "#F4F6F9",
                    SecondaryHex = "#161B26",
                    AccentHex = "#0EA5E9",
                    InkHex = "#0F172A",
                    TypographyNote = "超大粗体无衬线核心数字指标（如 49g / 8K）配紧凑中文卖点，3.5:1 明确层级",
                    GridRule = "非对称左下重排版 + 右上精炼型号胶囊 + 侧面三段式垂直 KPI 矩阵",
                    PhotoTreatment = "真实鼠标/外设实拍图俯视或 3/4 视角去底后放大至 56%+，配干净定向棚拍阴影",
                    FinishCraft = "细磨砂白卡 + 冰蓝专色局部亮 UV + 压纹型号文字",
                    AntiTrashRules = "禁杂乱网格背景盖住文字、禁廉价电竞火焰素材、禁假矢量鼠标简笔画",
                    SubBoxStrategy = "纯色冷灰分格配亮蓝数字序号，统一科技感模块化陈列"
                },
                new DistilledSampleBenchmark
                {
                    Id = "razer_viper_obsidian",
                    Name = "Razer Viper 曜石暗黑电竞机能盒",
                    ReferenceSource = "Razer / ROG Esports Packaging / Packaging of the World",
                    Categories = new string[] { "mouse", "keyboard", "earbuds" },
                    StyleTags = new string[] { "cyber_esports", "电竞", "暗黑", "赛博", "机甲", "雷蛇", "游戏", "razer", "rog", "neon", "黑卡" },
                    GroundHex = "#0E1117",
                    SecondaryHex = "#1B2232",
                    AccentHex = "#00E5FF",
                    InkHex = "#F8FAFC",
                    TypographyNote = "宽字距斜切粗体型号 + 等宽数字遥测参数条（8000Hz · 49g · 90H），锐利高对比",
                    GridRule = "24° 激光斜切哑光/亮光分区 + 四角 HUD 战术准星 + 底部 3 栏性能条",
                    PhotoTreatment = "真实外设实拍图自动去除浅/纯色背景并消除白边晕染，置于深黑体积光环前形成棚拍轮廓光",
                    FinishCraft = "深黑特种卡纸 + 荧光青/雷蛇绿局部亮 UV 斜切带 + 烫银型号字标",
                    AntiTrashRules = "禁粗糙白底方框直接贴在黑盒上、禁廉价彩虹渐变、禁卡通矢量外设简笔画",
                    SubBoxStrategy = "哑黑碳纹子盒配霓虹细线角标与高对比序号徽章，严禁留白"
                },
                new DistilledSampleBenchmark
                {
                    Id = "keychron_lofree_tactile",
                    Name = "Keychron / Lofree 客制化触感机械键盘盒",
                    ReferenceSource = "Keychron / Lofree / Behance Hardware Packaging",
                    Categories = new string[] { "keyboard", "mouse", "custom" },
                    StyleTags = new string[] { "swiss_flagship", "cyber_esports", "键盘", "机械键盘", "客制化", "keychron", "铝合金", "极简" },
                    GroundHex = "#181A20",
                    SecondaryHex = "#262A34",
                    AccentHex = "#F97316",
                    InkHex = "#F4F6FA",
                    TypographyNote = "宽幅横向建筑感标题 + 配列规格角标（75% / CNC / GASKET），侧面完整轴体参数栏",
                    GridRule = "宽幅水平三段分割：顶部品牌标、中部 55% 主展示区、底部工程规格栏",
                    PhotoTreatment = "实拍键盘俯视图自动去底并横向铺满 78% 宽度，未上传照片时以大型配列文字海报排版",
                    FinishCraft = "哑光炭黑精装灰板 + 橙色专色点缀 + 局部亮 UV 键帽纹理",
                    AntiTrashRules = "禁竖向压缩键盘比例、禁低分辨率模糊贴图、禁假矢量键帽简笔画",
                    SubBoxStrategy = "工业编号模块盒，炭黑底配醒目橙色编号标签"
                },

                // ==================== Charger / Wearable (2) ====================
                new DistilledSampleBenchmark
                {
                    Id = "anker_prime_gunmetal",
                    Name = "Anker Prime 钛灰旗舰快充零售盒",
                    ReferenceSource = "Anker Prime / Red Dot & Pentawards Retail Tech",
                    Categories = new string[] { "powerbank", "custom" },
                    StyleTags = new string[] { "swiss_flagship", "modern_tech", "充电宝", "充电器", "氮化镓", "快充", "anker", "100w", "钛灰" },
                    GroundHex = "#F2F5F9",
                    SecondaryHex = "#1E293B",
                    AccentHex = "#0284C7",
                    InkHex = "#0F172A",
                    TypographyNote = "醒目核心功率数字主标（100W / PD3.1）配 3 枚极简功能指标卡，货架 3 米可读",
                    GridRule = "右上几何科技斜带 + 居中实拍主视觉 + 底部三列 KPI 指标栏 + 背面双栏规格表",
                    PhotoTreatment = "真实充电器/电源实拍图自动抠底居中展示，配清冷金属反光基座阴影",
                    FinishCraft = "银灰哑膜卡纸 + 科技蓝专色条 + 局部 UV 功率数字凸起",
                    AntiTrashRules = "禁夸张闪电特效、禁文字拥挤贴边、禁假矢量充电宝图标",
                    SubBoxStrategy = "统一银灰线框子盒配功率/配件图标标签（如 01 主机 / 02 线材）"
                },
                new DistilledSampleBenchmark
                {
                    Id = "teenage_eng_industrial",
                    Name = "Teenage Engineering 精密工业手册风",
                    ReferenceSource = "Teenage Engineering / The Dieline Industrial Minimalism",
                    Categories = new string[] { "wearable", "earbuds", "keyboard", "custom" },
                    StyleTags = new string[] { "swiss_flagship", "industrial_grid", "craft_organic", "工业", "精密", "极简", "工程", "手表", "穿戴" },
                    GroundHex = "#ECECE8",
                    SecondaryHex = "#1C1C1A",
                    AccentHex = "#E5481F",
                    InkHex = "#181816",
                    TypographyNote = "全等宽工业编目体（FIELD SERIES / SPEC.01）配超大纯排版主标题，强烈设计辨识度",
                    GridRule = "外框 1px 工程边界线 + 顶部索引色块 + 精确毫米标尺刻度与编目表格",
                    PhotoTreatment = "实拍产品图高清无底嵌入网格主格；无照片时采用瑞士纯字体巨型型号与坐标编目排版",
                    FinishCraft = "原色哑光灰白特种卡纸 + 黑/朱红双专色精印 + 精准盲压折线",
                    AntiTrashRules = "禁无意义渐变光球、禁廉价阴影弹窗感、禁假矢量产品插画",
                    SubBoxStrategy = "高度统一的工程编号卡片格（01..N），左上朱红序号块配清晰品名"
                },

                // ==================== Neo-Chinese / Gift / Tea / Mooncake (3) ====================
                new DistilledSampleBenchmark
                {
                    Id = "kinhdo_celestial_moon",
                    Name = "Kinh Do / 宋韵圆月新中式月饼礼盒",
                    ReferenceSource = "Pentawards Gold Winner Kinh Do Mooncakes & ZCOOL Featured",
                    Categories = new string[] { "food" },
                    StyleTags = new string[] { "neo_chinese_luxury", "月饼", "中秋", "圆月", "新中式", "月叙", "六味", "团圆", "礼盒", "宣纸", "靛蓝", "烫金" },
                    GroundHex = "#F5EFE3",
                    SecondaryHex = "#1B2A41",
                    AccentHex = "#C9A227",
                    InkHex = "#1B2A41",
                    TypographyNote = "典雅宋体大主标（3.6:1）+ 宽字距英文副标 + 竖排/方印朱砂篆章，单面绝不超过 3 层级",
                    GridRule = "双细线烫金回纹画框（5% & 7.2% 缩进）+ 居中 52% 大圆月主视觉 + 黄金分割轴线",
                    PhotoTreatment = "优先保留新中式圆月/山水艺术母题；若用户上传礼盒/糕点实拍图则柔和抠底融入金环圆窗",
                    FinishCraft = "宣纸/棉纹米白特种纸（控制油墨覆盖率）+ 香槟哑金热烫印 + 局部 UV 圆月 + 朱砂印",
                    AntiTrashRules = "禁大面积死板满版深色糊纸、禁 10% 迷你剪贴画图标、严禁 6 只子盒留白！",
                    SubBoxStrategy = "6 只子盒以棋盘格靛蓝/米白金环月相徽章递进（初弦→上弦→盈凸→望月→亏凸→同圆）配 01–06 序号与风味名"
                },
                new DistilledSampleBenchmark
                {
                    Id = "tosummer_song_ivory",
                    Name = "观夏 / 东方宋韵宣白香氛茶礼盒",
                    ReferenceSource = "观夏 To Summer / Moonlight White Tea Pentawards Gold",
                    Categories = new string[] { "food", "beauty" },
                    StyleTags = new string[] { "neo_chinese_luxury", "editorial_beauty", "茶", "龙井", "普洱", "白茶", "观夏", "宋韵", "山水", "东方", "礼盒", "茶礼" },
                    GroundHex = "#F3EFE7",
                    SecondaryHex = "#24352E",
                    AccentHex = "#C5A059",
                    InkHex = "#1D2A25",
                    TypographyNote = "宋韵竖/横混排美学，克制大留白（40%+），纤细衬线中文标题配古铜金菱形分隔线",
                    GridRule = "圆窗借景构图（50% 占比）+ 双细线边框 + 四边对称 7% 呼吸留白",
                    PhotoTreatment = "以水墨远山圆窗或雅致植物线稿为艺术母题；若有产品实拍图则以精细画框居中呈现",
                    FinishCraft = "肌理棉纸/宣白艺术纸 + 哑金烫印 + 精细盲压山峦纹理",
                    AntiTrashRules = "禁大红大紫俗艳国潮拼贴、禁凌乱书法满屏堆砌、禁空白内盒",
                    SubBoxStrategy = "按茶品/香型递进编号（01 晨雾..06 归泉），配统一圆窗徽章与金线侧边条"
                },
                new DistilledSampleBenchmark
                {
                    Id = "zcool_six_flavors_grid",
                    Name = "站酷精选 · 多格母子礼盒协同矩阵",
                    ReferenceSource = "ZCOOL 站酷推荐 · 节日多格伴手礼/日历礼盒系统",
                    Categories = new string[] { "food", "beauty", "custom" },
                    StyleTags = new string[] { "neo_chinese_luxury", "bauhaus_pop", "多格", "母子盒", "子盒", "日历礼盒", "伴手礼", "六味", "n13", "礼盒" },
                    GroundHex = "#F5EFE3",
                    SecondaryHex = "#1B2A41",
                    AccentHex = "#C9A227",
                    InkHex = "#1B2A41",
                    TypographyNote = "母盒大主题居中统领全局，子盒统一「序号 + 递进徽章 + 4字品名 + 净重」四段节奏",
                    GridRule = "母盒盖面主视觉 ≥50%、底盒承载品鉴清单+认证+条码、子盒 100% 独立成画",
                    PhotoTreatment = "母盒/子盒色彩 60/30/10 严格统一；每只子盒四侧折翼均带细金/主色饰条与编号",
                    FinishCraft = "特种触感底纸 + 统一色系烫金线框 + 局部 UV 编号",
                    AntiTrashRules = "绝对禁止任何子盒或外底托留白！禁止子盒风格割裂或文字溢出折痕",
                    SubBoxStrategy = "2×3 或多格棋盘格明暗徽章节奏，保证每只子盒独立拆开亦是完整收藏级小盒"
                },

                // ==================== Beauty / Fragrance (3) ====================
                new DistilledSampleBenchmark
                {
                    Id = "aesop_apothecary_typo",
                    Name = "Aesop 药剂师档案纯排版标签盒",
                    ReferenceSource = "Aesop / Behance Editorial Beauty Packaging Benchmark",
                    Categories = new string[] { "beauty", "food" },
                    StyleTags = new string[] { "editorial_beauty", "craft_organic", "aesop", "美妆", "护肤", "个护", "精华", "极简", "排版", "复古" },
                    GroundHex = "#EFEAE0",
                    SecondaryHex = "#2A2622",
                    AccentHex = "#9A6B3F",
                    InkHex = "#1E1B18",
                    TypographyNote = "经典杂志级纯文字海报卡：粗体品名 + 精致成分/产地说明 + 底部批次号与净含量",
                    GridRule = "居中 68%×74% 档案标签框 + 0.8pt 极细水平分割线 + 零多余图形干扰",
                    PhotoTreatment = "有实拍瓶体图时去底居中悬浮配柔影；无实拍图时以纯排版编辑卡片取胜，绝不画假瓶子",
                    FinishCraft = "未涂布棉质艺术纸 + 深炭墨凸版印刷 + 细微压痕框线",
                    AntiTrashRules = "禁廉价卡通瓶子矢量图、禁浮夸粉嫩渐变光斑、禁多余花哨角标",
                    SubBoxStrategy = "档案编号标签卡（NO.01..N），统一砂岩底配炭黑水平编目线"
                },
                new DistilledSampleBenchmark
                {
                    Id = "byredo_swiss_bone",
                    Name = "Byredo 瑞士骨白极简香氛盒",
                    ReferenceSource = "Byredo / The Dieline Luxury Fragrance Standard",
                    Categories = new string[] { "beauty", "wearable" },
                    StyleTags = new string[] { "editorial_beauty", "swiss_flagship", "byredo", "香水", "香氛", "轻奢", "极简", "黑白", "高级" },
                    GroundHex = "#F4F2EE",
                    SecondaryHex = "#141414",
                    AccentHex = "#A68A5B",
                    InkHex = "#141414",
                    TypographyNote = "大面积纯净骨白留白（55%+）+ 居中大写无衬线品名 + 极简容量标注（50ML / 1.7 FL.OZ）",
                    GridRule = "严格中心对称 + 宽阔外边距（10%）+ 极细单色外框",
                    PhotoTreatment = "实拍香氛瓶体精确去底呈现通透玻璃质感；无照片时以极简建筑感居中排版制胜",
                    FinishCraft = "厚重骨白棉卡 + 哑光黑墨深压印 + 盒缘微烫金线",
                    AntiTrashRules = "禁塞满无关图形、禁多于 2 种字体、禁粗大描边图标",
                    SubBoxStrategy = "极简香型编号盒，大留白居中香型名与极细金线边框"
                },
                new DistilledSampleBenchmark
                {
                    Id = "diptyque_oval_arch",
                    Name = "Diptyque 雕塑拱门植萃艺术礼盒",
                    ReferenceSource = "Diptyque / Pentawards Luxury Fragrance & Botanical",
                    Categories = new string[] { "beauty", "food" },
                    StyleTags = new string[] { "editorial_beauty", "diptyque", "植萃", "植物", "花草", "香氛", "拱门", "法式", "轻奢", "礼盒" },
                    GroundHex = "#EFECE6",
                    SecondaryHex = "#2C2A27",
                    AccentHex = "#B8965A",
                    InkHex = "#1F1D1B",
                    TypographyNote = "雕塑感建筑拱门线框包裹精致植物线稿，下方优雅衬线体品名与宽字距批次标",
                    GridRule = "建筑拱门占主面高度 52% + 双细线框 + 精致居中对称排版",
                    PhotoTreatment = "无实拍图时以建筑拱门与手绘感植物枝叶线稿作为艺术主角；有实拍图时融入拱门画框",
                    FinishCraft = "亚麻肌理特种纸 + 盲压拱门轮廓 + 古铜金局部细线烫印",
                    AntiTrashRules = "禁俗气塑料感矢量瓶、禁色彩杂乱超过 3 色、禁贴边拥挤排版",
                    SubBoxStrategy = "6 只香型小盒分别呈现不同枝叶数量的微缩拱门徽章与香调英文副标"
                },

                // ==================== Food / Coffee / Lifestyle (4) ====================
                new DistilledSampleBenchmark
                {
                    Id = "bluebottle_single_mark",
                    Name = "Blue Bottle 单一印记极简咖啡食礼",
                    ReferenceSource = "Blue Bottle Coffee / The Dieline Food & Beverage",
                    Categories = new string[] { "food", "custom" },
                    StyleTags = new string[] { "swiss_flagship", "craft_organic", "咖啡", "挂耳", "极简", "干净", "食品", "蓝瓶" },
                    GroundHex = "#F6F5F0",
                    SecondaryHex = "#1D2430",
                    AccentHex = "#0284C7",
                    InkHex = "#181C24",
                    TypographyNote = "极度克制的单一视觉焦点配清晰产地/烘焙度/风味卡，高雅清新无冗余装饰",
                    GridRule = "大留白上半区 + 下半区工整风味标签表 + 6.5% 印刷安全边距",
                    PhotoTreatment = "实拍咖啡包/杯/食品图自动抠底居中；无实拍图则以极简色标与产区卡片构图",
                    FinishCraft = "环保雾面棉纸 + 清爽单一专色印记 + 清晰黑色风味编目印刷",
                    AntiTrashRules = "禁杂乱咖啡豆背景铺满、禁廉价促销爆炸贴、禁低质矢量图标",
                    SubBoxStrategy = "按产区/风味区分单色色条与编号，整洁排列"
                },
                new DistilledSampleBenchmark
                {
                    Id = "onyx_bauhaus_colorblock",
                    Name = "Onyx / Pentawards 包豪斯几何撞色盒",
                    ReferenceSource = "Pentawards Gold Food & Specialty Coffee Color-Block Series",
                    Categories = new string[] { "food", "custom" },
                    StyleTags = new string[] { "bauhaus_pop", "咖啡", "潮玩", "盲盒", "巧克力", "零食", "撞色", "包豪斯", "几何", "活力", "潮流" },
                    GroundHex = "#FAF4E8",
                    SecondaryHex = "#D94E2A",
                    AccentHex = "#1D4ED8",
                    InkHex = "#18181B",
                    TypographyNote = "大胆包豪斯粗体堆叠标题 + 高对比圆章认证标，强货架冲击力与国际潮感",
                    GridRule = "60% 暖奶油底 + 30% 柿红/赤陶大几何拱门 + 10% 克莱因蓝圆点与横条，跨侧面延续",
                    PhotoTreatment = "有实拍产品图时去底叠置于撞色几何色块前；无实拍图时以包豪斯几何大色块与圆章构图",
                    FinishCraft = "重磅哑光卡纸 + Pantone 专色满版色块 + 局部高光 UV 徽章",
                    AntiTrashRules = "禁灰暗脏色叠加、禁小气零碎图形、禁缺少统一网格对齐",
                    SubBoxStrategy = "6 只子盒呈现 6 组不同包豪斯几何拼图（拱门/半圆/斜三角/色条），拼合更具潮玩感"
                },
                new DistilledSampleBenchmark
                {
                    Id = "bbstudio_editorial_type",
                    Name = "Swiss Poster 纯字体海报商业彩盒",
                    ReferenceSource = "Behance Packaging Design Featured · Typographic-First Series",
                    Categories = new string[] { "custom", "earbuds", "powerbank", "beauty", "food" },
                    StyleTags = new string[] { "swiss_flagship", "bauhaus_pop", "editorial_beauty", "字体", "海报", "纯文字", "极简", "现代", "通用" },
                    GroundHex = "#F5F5F2",
                    SecondaryHex = "#171717",
                    AccentHex = "#EA580C",
                    InkHex = "#141414",
                    TypographyNote = "超大建筑感标题作为绝对视觉主角（字号占比 14–18% 盒高），辅以精准细线指标网格",
                    GridRule = "瑞士国际主义不对称网格 + 0.75pt 贯穿分割线 + 超大号主标题海报构图",
                    PhotoTreatment = "专为无产品照片场景打造：绝不捏造矢量假图，以博物馆级字体比例与留白赢得高级感",
                    FinishCraft = "重磅特种白卡 + 深黑专色厚墨印刷 + 单一高亮专色细条",
                    AntiTrashRules = "严禁放假矢量剪贴画凑数！严禁字号平庸无对比！",
                    SubBoxStrategy = "超大序号数字（01–06）作为主图形，下方配简洁双语品名"
                },
                new DistilledSampleBenchmark
                {
                    Id = "muji_raw_kraft",
                    Name = "MUJI 无印原浆牛皮可持续包装",
                    ReferenceSource = "MUJI / Sony Original Blended Material / Eco Packaging Award",
                    Categories = new string[] { "custom", "food", "beauty", "earbuds", "keyboard" },
                    StyleTags = new string[] { "craft_organic", "牛皮", "环保", "原浆", "无印", "可持续", "瓦楞", "有机", "再生纸", "muji", "kraft", "eco" },
                    GroundHex = "#D7C2A3",
                    SecondaryHex = "#26211C",
                    AccentHex = "#A63D2F",
                    InkHex = "#231E19",
                    TypographyNote = "克制单色/双色大豆炭墨排版，印章式矩形品牌框配清晰环保纸材与回收标识",
                    GridRule = "工整单线工程边框 + 醒目环保认证底栏 + 朴素真诚的层级留白",
                    PhotoTreatment = "有实拍图时柔和融入牛皮纸质感并配极细线框；无实拍图时以工坊印章排版与环保标注构图",
                    FinishCraft = "100% 再生未漂白原浆牛皮卡纸 + 单/双色大豆环保油墨 + 纸浆压印",
                    AntiTrashRules = "禁过度塑料亮膜反光、禁花哨多色堆砌、禁违和的霓虹光效",
                    SubBoxStrategy = "牛皮纸原色子盒配深炭墨编号框与工坊朱红小印章"
                }
            };
        }

        public static List<DistilledSampleBenchmark> MatchBenchmarks(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            bool hasProductPhoto,
            int maxCount = 2)
        {
            int limit = Math.Max(1, Math.Min(6, maxCount));
            PackagingBrief b = brief ?? new PackagingBrief();
            ResolvedDesignSystem sys = Resolve(b, dieline);
            string catKey = (b.CategoryKey ?? "custom").Trim().ToLowerInvariant();
            string combined = ((b.CustomPrompt ?? "") + " " + (b.BrandName ?? "") + " " + (b.ProductName ?? "") + " " + (b.Tagline ?? "") + " " + (b.LayoutTemplateKey ?? "") + " " + (b.StyleKey ?? "")).ToLowerInvariant();
            bool hasSubBoxes = CountSubBoxes(dieline) >= 2;

            List<KeyValuePair<int, DistilledSampleBenchmark>> scored = new List<KeyValuePair<int, DistilledSampleBenchmark>>(AllBenchmarks.Length);
            for (int i = 0; i < AllBenchmarks.Length; i++)
            {
                DistilledSampleBenchmark bm = AllBenchmarks[i];
                int score = 0;

                // Category match
                if (bm.Categories != null)
                {
                    for (int c = 0; c < bm.Categories.Length; c++)
                    {
                        if (string.Equals(bm.Categories[c], catKey, StringComparison.OrdinalIgnoreCase))
                        {
                            score += 18;
                            break;
                        }
                    }
                }

                // System & keyword tag match
                if (bm.StyleTags != null)
                {
                    for (int t = 0; t < bm.StyleTags.Length; t++)
                    {
                        string tag = bm.StyleTags[t];
                        if (string.Equals(tag, sys.SystemKey, StringComparison.OrdinalIgnoreCase))
                            score += 24;
                        else if (!string.IsNullOrEmpty(sys.SubVariant) && string.Equals(tag, sys.SubVariant, StringComparison.OrdinalIgnoreCase))
                            score += 22;
                        else if (tag.Length >= 2 && combined.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0)
                            score += 14;
                    }
                }

                // Multi-sub-box structural synergy (N13 / calendar gift boxes)
                if (hasSubBoxes && (bm.Id == "zcool_six_flavors_grid" || bm.Id == "kinhdo_celestial_moon"))
                    score += 18;

                // Photo vs Typographic-First synergy
                if (!hasProductPhoto && bm.Id == "bbstudio_editorial_type" && sys.HeroMotif == HeroMotifKind.ProductStage)
                    score += 16;
                if (hasProductPhoto && (bm.Id == "apple_airpods_relief" || bm.Id == "logitech_superlight_swiss" || bm.Id == "razer_viper_obsidian"))
                    score += 8;

                // Motif exact synergy
                if (sys.HeroMotif == HeroMotifKind.CelestialMoon && bm.Id == "kinhdo_celestial_moon")
                    score += 30;
                else if (sys.HeroMotif == HeroMotifKind.InkMountain && bm.Id == "tosummer_song_ivory")
                    score += 30;
                else if (sys.HeroMotif == HeroMotifKind.BotanicalArch && bm.Id == "diptyque_oval_arch")
                    score += 22;
                else if (sys.HeroMotif == HeroMotifKind.BauhausBlocks && bm.Id == "onyx_bauhaus_colorblock")
                    score += 28;

                scored.Add(new KeyValuePair<int, DistilledSampleBenchmark>(score, bm));
            }

            scored.Sort(delegate(KeyValuePair<int, DistilledSampleBenchmark> a, KeyValuePair<int, DistilledSampleBenchmark> b2)
            {
                return b2.Key.CompareTo(a.Key);
            });

            List<DistilledSampleBenchmark> picked = new List<DistilledSampleBenchmark>(limit);
            for (int i = 0; i < scored.Count && picked.Count < limit; i++)
                picked.Add(scored[i].Value);
            return picked;
        }

        public static string FormatBenchmarkPromptBlock(IList<DistilledSampleBenchmark> benchmarks, bool hasProductPhoto)
        {
            if (benchmarks == null || benchmarks.Count == 0)
                return "";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("【蒸馏高热度标杆包装样本参考 / Distilled Award-Winning Packaging Benchmarks】");
            for (int i = 0; i < benchmarks.Count; i++)
            {
                DistilledSampleBenchmark bm = benchmarks[i];
                if (bm == null) continue;
                sb.AppendLine("- 标杆 #" + (i + 1) + "：" + bm.Name + "（" + bm.ReferenceSource + "）");
                sb.AppendLine("  * 配色参考：底色 " + bm.GroundHex + " / 主辅 " + bm.SecondaryHex + " / 点缀 " + bm.AccentHex + " / 字色 " + bm.InkHex);
                sb.AppendLine("  * 版式与字体：" + bm.GridRule + "；" + bm.TypographyNote);
                sb.AppendLine("  * 材质与工艺：" + bm.FinishCraft);
                sb.AppendLine("  * 画面处理：" + bm.PhotoTreatment);
                sb.AppendLine("  * 反垃圾禁区：" + bm.AntiTrashRules);
            }
            if (hasProductPhoto)
            {
                sb.AppendLine("- 【实拍产品图融合法则】用户已上传真实产品图：请原样忠实保留实拍产品的工业外形、材质光泽与细节，自动去除原图杂底、以 52%–65% 主视觉占比自然融入包装盒面并配柔和棚拍底部投影，严禁将实拍产品替换成简陋矢量卡通画！");
            }
            else
            {
                sb.AppendLine("- 【无产品实拍图美学法则】当前未上传产品实拍图：请采用纯高级编辑排版（瑞士国际主义海报字体/建筑级留白网格）或用户指定的艺术母题（圆月/山水/植物线稿/包豪斯色块），严禁凭空绘制廉价卡通感矢量硬件简笔画！");
            }
            return sb.ToString().TrimEnd();
        }
        private static readonly Regex HexColorRegex = new Regex("#([0-9A-Fa-f]{6})\\b", RegexOptions.Compiled);
        private static readonly Regex WeightSpecRegex = new Regex("(\\d+(?:\\.\\d+)?\\s*(?:g|G|ml|mL|ML|克|毫升))", RegexOptions.Compiled);

        private static readonly string[] ChineseNumerals = new string[]
        {
            "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖", "拾", "拾壹", "拾贰"
        };

        private static readonly string[] DefaultLunarTitles = new string[]
        {
            "初弦 · 奶黄",
            "上弦 · 莲蓉",
            "盈凸 · 乌龙",
            "望月 · 蛋黄",
            "亏凸 · 陈皮",
            "同圆 · 松露",
            "桂华 · 豆沙",
            "玉兔 · 抹茶",
            "秋韵 · 五仁",
            "流光 · 芝麻",
            "星河 · 蔓越莓",
            "清辉 · 椰蓉"
        };

        private static readonly string[] DefaultLunarSubtitles = new string[]
        {
            "WAXING CRESCENT",
            "FIRST QUARTER",
            "WAXING GIBBOUS",
            "FULL REUNION",
            "WANING GIBBOUS",
            "CELESTIAL RING",
            "OSMANTHUS CREST",
            "JADE HARVEST",
            "AUTUMN HARMONY",
            "MIDNIGHT SILK",
            "STARLIGHT GLOW",
            "SILVER HALO"
        };

        private static readonly string[] DefaultTeaTitles = new string[]
        {
            "晨雾 · 龙井",
            "清风 · 白毫",
            "云岚 · 铁观音",
            "幽谷 · 岩茶",
            "听松 · 普洱",
            "归泉 · 滇红"
        };

        private static readonly string[] DefaultBeautyTitles = new string[]
        {
            "白茶 · WHITE TEA",
            "桂花 · OSMANTHUS",
            "雪松 · CEDARWOOD",
            "佛手柑 · BERGAMOT",
            "鸢尾 · IRIS SILK",
            "琥珀 · WARM AMBER"
        };

        private static readonly string[] DefaultPopTitles = new string[]
        {
            "耶加雪菲 · 01",
            "瑰夏庄园 · 02",
            "哥伦比亚 · 03",
            "曼特宁 · 04",
            "肯尼亚 · 05",
            "危地马拉 · 06"
        };

        private sealed class PromptHexMatch
        {
            public string Hex;
            public Color ColorValue;
            public string AssignedRole; // "ground" | "secondary" | "accent" | ""
            public double Luminance;
            public double Saturation;
        }

        // ==================== Public Prompt Intelligence & System Resolution ====================

        public static List<string> ExtractPromptHexColors(string prompt)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrWhiteSpace(prompt))
                return results;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            MatchCollection matches = HexColorRegex.Matches(prompt);
            for (int i = 0; i < matches.Count; i++)
            {
                string norm = "#" + matches[i].Groups[1].Value.ToUpperInvariant();
                if (seen.Add(norm))
                    results.Add(norm);
            }
            return results;
        }

        public static string ResolveSystemKey(PackagingBrief brief, DielineDesignSnapshot dieline)
        {
            ResolvedDesignSystem sys = Resolve(brief, dieline);
            return sys != null ? sys.SystemKey : "swiss_flagship";
        }

        public static ResolvedDesignSystem Resolve(PackagingBrief brief, DielineDesignSnapshot dieline)
        {
            PackagingBrief b = brief ?? new PackagingBrief();
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);
            string prompt = (b.CustomPrompt ?? "").Trim();
            string combinedText = (prompt + " " + (b.BrandName ?? "") + " " + (b.ProductName ?? "") + " " + (b.Tagline ?? "") + " " + (b.SellingPoints ?? "")).Trim();

            string subVariant;
            PackagingSystemId sysId = DetectSystemId(b, cat, combinedText, out subVariant);
            IndustryMatchResult industryMatch = SafeMatchIndustry(b, dieline);
            HeroMotifKind motif = DetectHeroMotif(sysId, b, cat, combinedText, industryMatch);

            ResolvedDesignSystem sys = new ResolvedDesignSystem();
            sys.SystemId = sysId;
            sys.SystemKey = SystemIdToKey(sysId);
            sys.DisplayName = ResolveSystemDisplayName(sysId, motif, industryMatch, combinedText);
            sys.SubVariant = subVariant;
            sys.HeroMotif = motif;
            sys.EnableColorCraft = b.IsAgentEnabled(PackagingDesignAgentKeys.ColorCraft);
            sys.EnableLayoutGrid = b.IsAgentEnabled(PackagingDesignAgentKeys.LayoutGrid);
            sys.EnableTypography = b.IsAgentEnabled(PackagingDesignAgentKeys.Typography);
            sys.EnableGraphicsIcons = b.IsAgentEnabled(PackagingDesignAgentKeys.GraphicsIcons);
            sys.EnableComplianceSpec = b.IsAgentEnabled(PackagingDesignAgentKeys.ComplianceSpec);
            sys.IsLowInkPaper = ContainsAny(combinedText, "控制墨量", "不铺大面积深色", "米白特种纸", "宣纸", "特种纸", "低墨量", "rice paper", "low ink");

            ResolveFontsInto(sys);
            double maxTac = (industryMatch != null && industryMatch.Profile != null && industryMatch.Profile.MaxTacPercent > 100.0)
                ? industryMatch.Profile.MaxTacPercent
                : 300.0;

            ApplyBaseSystemPalette(sys, b);
            ApplyIndustryCatalogDefaults(sys, b, industryMatch);
            ApplyPromptAndBriefColorOverrides(sys, b, prompt, combinedText);
            if (!sys.EnableColorCraft)
                ApplyRawNeutralPaletteOverride(sys);
            FinalizeDerivedColors(sys);

            if (sys.EnableColorCraft)
            {
                Color savedGround = sys.Ground;
                Color savedSecondary = sys.Secondary;
                Color savedAccent = sys.Accent;
                try
                {
                    PackagingAestheticEngine.AutoRepairSystemColors(sys, maxTac);
                }
                catch
                {
                }
                if (sys.HasExplicitPromptColors)
                {
                    // Lock explicit prompt #RRGGBB brand colors (e.g. N13 #F5EFE3 / #1B2A41 / #C9A227)
                    sys.Ground = savedGround;
                    sys.Secondary = savedSecondary;
                    sys.Accent = savedAccent;
                }
            }

            sys.HeroSealText = ResolveHeroSealText(b, cat, combinedText, motif);
            sys.SubBoxUnitSpec = ExtractSubBoxUnitSpec(prompt, b.SpecSummary, motif, sys.EnableTypography);

            int subCount = CountSubBoxes(dieline);
            if (subCount <= 0) subCount = 6;
            sys.SubBoxItems = BuildSubBoxStories(b, sys, subCount);
            TryApplyIndustrySubBoxStories(sys, b, industryMatch, subCount);

            return sys;
        }

        public static List<SubBoxStoryItem> BuildSubBoxStories(PackagingBrief brief, ResolvedDesignSystem sys, int count)
        {
            int n = Math.Max(1, Math.Min(36, count));
            List<SubBoxStoryItem> list = new List<SubBoxStoryItem>(n);
            PackagingBrief b = brief ?? new PackagingBrief();
            HeroMotifKind motif = sys != null ? sys.HeroMotif : HeroMotifKind.CelestialMoon;
            PackagingSystemId sysId = sys != null ? sys.SystemId : PackagingSystemId.NeoChineseLuxury;
            string unitSpec = (sys != null && !string.IsNullOrWhiteSpace(sys.SubBoxUnitSpec)) ? sys.SubBoxUnitSpec : "";

            List<string> customNames = ExtractCustomSubBoxNames(b, n);

            for (int i = 0; i < n; i++)
            {
                int idx = i + 1;
                SubBoxStoryItem item = new SubBoxStoryItem();
                item.Index = idx;
                item.NumberCode = idx < 10 ? ("0" + idx.ToString(CultureInfo.InvariantCulture)) : idx.ToString(CultureInfo.InvariantCulture);
                item.ChineseNumeral = i < ChineseNumerals.Length ? ChineseNumerals[i] : item.NumberCode;

                // Checkerboard rhythm for 2x3 (or 3-column) nested boxes: row = i / 3, col = i % 3
                int gridCols = n == 4 ? 2 : (n >= 6 ? 3 : 2);
                int row = i / gridCols;
                int col = i % gridCols;
                item.InvertMedallion = ((row + col) % 2) == 0;

                if (motif == HeroMotifKind.CelestialMoon)
                {
                    item.MotifVariant = "lunar_" + ((i % 6) + 1).ToString(CultureInfo.InvariantCulture);
                    string defTitle = DefaultLunarTitles[i % DefaultLunarTitles.Length];
                    string defSub = DefaultLunarSubtitles[i % DefaultLunarSubtitles.Length];
                    if (i < customNames.Count && !string.IsNullOrWhiteSpace(customNames[i]))
                        item.Title = customNames[i];
                    else
                        item.Title = defTitle;
                    item.Subtitle = string.IsNullOrEmpty(unitSpec) ? defSub : (unitSpec + " · NO." + item.NumberCode);
                }
                else if (motif == HeroMotifKind.InkMountain)
                {
                    item.MotifVariant = "mountain_" + ((i % 6) + 1).ToString(CultureInfo.InvariantCulture);
                    item.Title = (i < customNames.Count && !string.IsNullOrWhiteSpace(customNames[i]))
                        ? customNames[i]
                        : DefaultTeaTitles[i % DefaultTeaTitles.Length];
                    item.Subtitle = string.IsNullOrEmpty(unitSpec) ? ("EDITION NO." + item.NumberCode) : (unitSpec + " · NO." + item.NumberCode);
                }
                else if (motif == HeroMotifKind.BotanicalArch || sysId == PackagingSystemId.EditorialBeauty)
                {
                    item.MotifVariant = "botanical_" + ((i % 6) + 1).ToString(CultureInfo.InvariantCulture);
                    string raw = (i < customNames.Count && !string.IsNullOrWhiteSpace(customNames[i]))
                        ? customNames[i]
                        : DefaultBeautyTitles[i % DefaultBeautyTitles.Length];
                    string tZh;
                    string tEn;
                    SplitBilingualTitle(raw, out tZh, out tEn);
                    item.Title = tZh;
                    item.Subtitle = string.IsNullOrEmpty(tEn) ? ("NO." + item.NumberCode) : tEn;
                }
                else if (motif == HeroMotifKind.BauhausBlocks || sysId == PackagingSystemId.BauhausPop)
                {
                    item.MotifVariant = "bauhaus_" + ((i % 6) + 1).ToString(CultureInfo.InvariantCulture);
                    item.Title = (i < customNames.Count && !string.IsNullOrWhiteSpace(customNames[i]))
                        ? customNames[i]
                        : DefaultPopTitles[i % DefaultPopTitles.Length];
                    item.Subtitle = string.IsNullOrEmpty(unitSpec) ? ("SERIES " + item.NumberCode) : (unitSpec + " · #" + item.NumberCode);
                }
                else
                {
                    item.MotifVariant = "tech_" + ((i % 6) + 1).ToString(CultureInfo.InvariantCulture);
                    item.Title = (i < customNames.Count && !string.IsNullOrWhiteSpace(customNames[i]))
                        ? customNames[i]
                        : ("EDITION " + item.NumberCode);
                    item.Subtitle = string.IsNullOrEmpty(unitSpec) ? ("MODULE · " + item.NumberCode) : (unitSpec + " · " + item.NumberCode);
                }

                list.Add(item);
            }

            return list;
        }

        // ==================== Detection & Palette Engineering ====================

        private static PackagingSystemId DetectSystemId(
            PackagingBrief brief,
            ProductCategoryPreset cat,
            string combinedText,
            out string subVariant)
        {
            subVariant = "";
            string rawLayout = brief != null ? (brief.LayoutTemplateKey ?? "").Trim().ToLowerInvariant() : "";
            string rawStyle = brief != null ? (brief.StyleKey ?? "").Trim().ToLowerInvariant() : "";

            // 1. Explicit non-prompt-driven LayoutTemplateKey
            if (!PackagingPresets.IsPromptDriven(rawLayout))
            {
                if (rawLayout == "neo_chinese_luxury" || rawLayout == "fresh_guochao")
                    return PackagingSystemId.NeoChineseLuxury;
                if (rawLayout == "cyber_esports" || rawLayout == "gaming_cyber")
                    return PackagingSystemId.CyberEsports;
                if (rawLayout == "editorial_beauty" || rawLayout == "matte_luxury")
                    return PackagingSystemId.EditorialBeauty;
                if (rawLayout == "bauhaus_pop" || rawLayout == "vibrant_pop")
                    return PackagingSystemId.BauhausPop;
                if (rawLayout == "craft_organic" || rawLayout == "eco_kraft")
                    return PackagingSystemId.CraftOrganic;
                if (rawLayout == "industrial_grid")
                {
                    subVariant = "industrial_grid";
                    return PackagingSystemId.SwissFlagship;
                }
                if (rawLayout == "modern_tech")
                {
                    subVariant = "modern_tech";
                    return PackagingSystemId.SwissFlagship;
                }
                if (rawLayout == "swiss_flagship" || rawLayout == "swiss_minimal")
                    return PackagingSystemId.SwissFlagship;
            }

            // 2. Prompt-Driven Intelligence (highest priority when LayoutTemplateKey == prompt_driven)
            if (!string.IsNullOrWhiteSpace(combinedText))
            {
                bool explicitMooncake = ContainsAny(combinedText, "月饼", "中秋", "圆月", "月叙", "mooncake", "mid-autumn");
                bool explicitBeauty = ContainsAny(combinedText,
                    "香氛", "香水", "美妆", "护肤", "精华", "面霜", "轻奢杂志", "杂志感", "法式",
                    "aesop", "byredo", "diptyque", "fragrance", "perfume", "skincare", "beauty", "editorial", "serum");
                if (explicitBeauty && !explicitMooncake)
                {
                    return PackagingSystemId.EditorialBeauty;
                }
                if (explicitMooncake || ContainsAny(combinedText,
                    "新中式", "宋韵", "国潮", "六味", "团圆", "茶礼", "龙井", "普洱",
                    "乌龙", "白茶", "糕点", "伴手礼", "中式", "宣纸", "青瓷", "水墨", "东方", "烫金圆月",
                    "neo-chinese", "oriental", "guochao"))
                {
                    return PackagingSystemId.NeoChineseLuxury;
                }
                if (ContainsAny(combinedText,
                    "电竞", "赛博", "机甲", "霓虹", "雷蛇", "炫光", "游戏鼠标", "esport", "gaming",
                    "razer", "rog", "cyber", "neon", "hud", "finalmouse"))
                {
                    return PackagingSystemId.CyberEsports;
                }
                if (ContainsAny(combinedText, "观夏", "botanical"))
                {
                    return PackagingSystemId.EditorialBeauty;
                }
                if (ContainsAny(combinedText,
                    "咖啡", "巧克力", "潮玩", "盲盒", "撞色", "包豪斯", "零食", "精酿", "甜品",
                    "coffee", "arabica", "chocolate", "bauhaus", "color block", "vibrant", "pop"))
                {
                    return PackagingSystemId.BauhausPop;
                }
                if (ContainsAny(combinedText,
                    "牛皮", "原浆", "无印", "环保纸", "再生纸", "可持续", "瓦楞", "手造", "有机",
                    "kraft", "muji", "organic", "recycled", "eco"))
                {
                    return PackagingSystemId.CraftOrganic;
                }
                if (ContainsAny(combinedText, "点阵", "蓝图", "工程", "坐标", "nothing", "teenage", "industrial", "blueprint"))
                {
                    subVariant = "industrial_grid";
                    return PackagingSystemId.SwissFlagship;
                }
                if (ContainsAny(combinedText, "机能", "anker", "罗技", "logitech", "modern tech"))
                {
                    subVariant = "modern_tech";
                    return PackagingSystemId.SwissFlagship;
                }
                if (ContainsAny(combinedText, "极简", "苹果", "瑞士", "耳机", "音箱", "手表", "穿戴", "快充", "氮化镓", "数码", "apple", "swiss", "minimal", "b&o", "sony"))
                {
                    return PackagingSystemId.SwissFlagship;
                }
            }

            // 3. Explicit VisualStyleKey fallback
            if (!PackagingPresets.IsPromptDriven(rawStyle))
            {
                if (rawStyle == "fresh_guochao") return PackagingSystemId.NeoChineseLuxury;
                if (rawStyle == "gaming_dark") return PackagingSystemId.CyberEsports;
                if (rawStyle == "matte_luxury") return PackagingSystemId.EditorialBeauty;
                if (rawStyle == "vibrant_pop") return PackagingSystemId.BauhausPop;
                if (rawStyle == "kraft_eco") return PackagingSystemId.CraftOrganic;
                if (rawStyle == "tech_white") return PackagingSystemId.SwissFlagship;
            }

            // 4. Category fallback
            string ck = cat != null ? (cat.Key ?? "").ToLowerInvariant() : "";
            if (ck == "food") return PackagingSystemId.NeoChineseLuxury;
            if (ck == "beauty") return PackagingSystemId.EditorialBeauty;
            if (ck == "mouse") return PackagingSystemId.CyberEsports;
            if (ck == "keyboard")
            {
                subVariant = "industrial_grid";
                return PackagingSystemId.SwissFlagship;
            }
            if (ck == "powerbank")
            {
                subVariant = "modern_tech";
                return PackagingSystemId.SwissFlagship;
            }
            if (ck == "wearable") return PackagingSystemId.EditorialBeauty;
            return PackagingSystemId.SwissFlagship;
        }

        private static string ResolveSystemDisplayName(
            PackagingSystemId sysId,
            HeroMotifKind motif,
            IndustryMatchResult match,
            string combinedText)
        {
            if (sysId == PackagingSystemId.EditorialBeauty)
            {
                bool isJewelryOrWatch = (match != null && match.Profile != null && !match.IsFallback
                    && string.Equals(match.Profile.IndustryId, "I20", StringComparison.OrdinalIgnoreCase))
                    || ContainsAny(combinedText, "珠宝", "腕表", "钻戒", "戒指", "项链", "首饰", "jewelry", "jewellery", "watch", "diamond", "horology");
                if (isJewelryOrWatch)
                    return "高定静奢编辑";
                if (motif == HeroMotifKind.EditorialType
                    && !ContainsAny(combinedText, "香氛", "香水", "精油", "perfume", "fragrance"))
                {
                    return "高定编辑排版";
                }
            }
            return SystemIdToDisplayName(sysId);
        }

        private static HeroMotifKind DetectHeroMotif(
            PackagingSystemId sysId,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            string combinedText,
            IndustryMatchResult industryMatch)
        {
            // Prompt cues ALWAYS win over default category (fixes earbuds/food default icon appearing on Mid-Autumn mooncake lid!)
            if (ContainsAny(combinedText, "圆月", "满月", "月相", "中秋", "月饼", "月叙", "月亮", "望月", "同圆", "moon", "lunar"))
                return HeroMotifKind.CelestialMoon;
            if (ContainsAny(combinedText, "纹章框", "纹章", "高定衬线", "纯字体", "字体海报", "纯文字", "纯排版", "editorialtype", "editorial type", "typographic", "poster type"))
                return HeroMotifKind.EditorialType;
            if (ContainsAny(combinedText, "珠宝", "腕表", "钻戒", "戒指", "项链", "手镯", "首饰", "jewelry", "jewellery", "watch", "diamond", "horology", "atelier"))
                return HeroMotifKind.EditorialType;
            if (ContainsAny(combinedText, "包豪斯", "几何撞色", "撞色", "咖啡", "潮玩", "巧克力", "bauhaus", "geometric", "coffee", "arabica", "color block"))
                return HeroMotifKind.BauhausBlocks;
            if (ContainsAny(combinedText, "山水", "远山", "云纹", "龙井", "茶园", "茶叶", "普洱", "铁观音", "松竹", "mountain", "landscape", "tea"))
                return HeroMotifKind.InkMountain;
            if (ContainsAny(combinedText, "香氛", "香水", "植萃", "植物", "花瓣", "玫瑰", "桂花", "拱门", "护肤", "精华", "botanical", "floral", "perfume", "fragrance", "arch"))
                return HeroMotifKind.BotanicalArch;

            // Respect high-confidence 20-industry DNA preferred motif (e.g. I20 -> EditorialType, I09 -> InkMountain)
            if (industryMatch != null && industryMatch.Profile != null && !industryMatch.IsFallback && industryMatch.Confidence >= 0.40)
                return industryMatch.Profile.PreferredMotif;

            string ck = cat != null ? (cat.Key ?? "").ToLowerInvariant() : "";
            if (sysId == PackagingSystemId.NeoChineseLuxury)
                return HeroMotifKind.CelestialMoon;
            if (sysId == PackagingSystemId.BauhausPop)
                return HeroMotifKind.BauhausBlocks;
            if (sysId == PackagingSystemId.EditorialBeauty)
            {
                bool isTechCategory = ck == "earbuds" || ck == "mouse" || ck == "keyboard" || ck == "powerbank" || ck == "wearable";
                return isTechCategory ? HeroMotifKind.EditorialType : HeroMotifKind.BotanicalArch;
            }
            if (sysId == PackagingSystemId.CraftOrganic)
                return (ck == "food" || ck == "beauty") ? HeroMotifKind.BotanicalArch : HeroMotifKind.ProductStage;
            return HeroMotifKind.ProductStage;
        }

        private static void ApplyBaseSystemPalette(ResolvedDesignSystem sys, PackagingBrief brief)
        {
            // Distilled 6 Commercial Worlds CMYK Print-Safe 60/30/10 Palettes (#114)
            switch (sys.SystemId)
            {
                case PackagingSystemId.NeoChineseLuxury:
                    sys.Ground = Color.FromArgb(255, 244, 239, 230);        // plugin-lint: allow-canvas-color (#F4EFE6 宣纸米白)
                    sys.Secondary = Color.FromArgb(255, 25, 38, 59);        // plugin-lint: allow-canvas-color (#19263B 深青墨/远山靛蓝)
                    sys.Accent = Color.FromArgb(255, 191, 160, 84);         // plugin-lint: allow-canvas-color (#BFA054 哑光香槟金)
                    sys.SealColor = Color.FromArgb(255, 158, 42, 43);       // plugin-lint: allow-canvas-color (#9E2A2B 朱砂篆印)
                    break;

                case PackagingSystemId.CyberEsports:
                    sys.Ground = Color.FromArgb(255, 14, 16, 20);           // plugin-lint: allow-canvas-color (#0E1014 深曜石黑)
                    sys.Secondary = Color.FromArgb(255, 23, 26, 33);        // plugin-lint: allow-canvas-color (#171A21 炭灰微阶 ΔL+5%)
                    sys.Accent = Color.FromArgb(255, 0, 168, 232);          // plugin-lint: allow-canvas-color (#00A8E8 克制罗技蓝青 ≤85% 饱和)
                    sys.SealColor = Color.FromArgb(255, 230, 57, 70);       // plugin-lint: allow-canvas-color (#E63946)
                    break;

                case PackagingSystemId.EditorialBeauty:
                    sys.Ground = Color.FromArgb(255, 243, 239, 230);        // plugin-lint: allow-canvas-color (#F3EFE6 未漂白棉纸)
                    sys.Secondary = Color.FromArgb(255, 229, 222, 201);     // plugin-lint: allow-canvas-color (#E5DEC9 羊皮纸温润带)
                    sys.Accent = Color.FromArgb(255, 122, 82, 48);          // plugin-lint: allow-canvas-color (#7A5230 琥珀药剂棕)
                    sys.SealColor = Color.FromArgb(255, 74, 85, 70);        // plugin-lint: allow-canvas-color (#4A5546 橄榄墨绿)
                    break;

                case PackagingSystemId.BauhausPop:
                    sys.Ground = Color.FromArgb(255, 246, 245, 241);        // plugin-lint: allow-canvas-color (#F6F5F1 画廊暖白)
                    sys.Secondary = Color.FromArgb(255, 216, 207, 194);     // plugin-lint: allow-canvas-color (#D8CFC2 暖陶土色带)
                    sys.Accent = Color.FromArgb(255, 200, 90, 50);          // plugin-lint: allow-canvas-color (#C85A32 焦糖赤陶)
                    sys.SealColor = Color.FromArgb(255, 0, 119, 182);       // plugin-lint: allow-canvas-color (#0077B6 蓝瓶克制青)
                    break;

                case PackagingSystemId.CraftOrganic:
                    sys.Ground = Color.FromArgb(255, 201, 178, 147);        // plugin-lint: allow-canvas-color (#C9B293 原浆牛皮)
                    sys.Secondary = Color.FromArgb(255, 181, 155, 121);     // plugin-lint: allow-canvas-color (#B59B79 压纹牛皮色带)
                    sys.Accent = Color.FromArgb(255, 58, 90, 64);           // plugin-lint: allow-canvas-color (#3A5A40 森林苔藓绿)
                    sys.SealColor = Color.FromArgb(255, 140, 59, 43);       // plugin-lint: allow-canvas-color (#8C3B2B 工坊砖红)
                    break;

                default: // SwissFlagship
                    sys.Ground = Color.FromArgb(255, 245, 244, 240);        // plugin-lint: allow-canvas-color (#F5F4F0 画廊暖白)
                    sys.Secondary = Color.FromArgb(255, 233, 231, 225);     // plugin-lint: allow-canvas-color (#E9E7E1 冷石色带)
                    sys.Accent = sys.SubVariant == "industrial_grid"
                        ? Color.FromArgb(255, 217, 56, 41)                  // plugin-lint: allow-canvas-color (#D93829 Nothing/Braun 红点)
                        : Color.FromArgb(255, 47, 91, 234);                 // plugin-lint: allow-canvas-color (#2F5BEA Sony 克制蓝)
                    sys.SealColor = sys.Accent;
                    break;
            }

            // Honor explicit non-prompt VisualStylePreset if selected
            if (brief != null && !PackagingPresets.IsPromptDriven(brief.StyleKey))
            {
                VisualStylePreset st = PackagingPresets.GetVisualStyle(brief.StyleKey);
                if (st != null)
                {
                    sys.Ground = ParseHexColor(st.PrimaryColorHex, sys.Ground);
                    sys.Accent = ParseHexColor(st.AccentColorHex, sys.Accent);
                    if (st.IsDarkCanvas)
                        sys.Secondary = AdjustBrightness(sys.Ground, 1.32f);
                }
            }
        }

        private static void ApplyRawNeutralPaletteOverride(ResolvedDesignSystem sys)
        {
            // When color_craft = OFF: clean neutral unstyled baseline (clearly distinct from crafted 60/30/10 palettes)
            bool dark = ComputeLuminance(sys.Ground) < 0.44;
            if (dark)
            {
                sys.Ground = Color.FromArgb(255, 26, 26, 26);       // plugin-lint: allow-canvas-color
                sys.Secondary = Color.FromArgb(255, 38, 38, 38);    // plugin-lint: allow-canvas-color
                sys.Accent = Color.FromArgb(255, 168, 168, 168);    // plugin-lint: allow-canvas-color
            }
            else
            {
                sys.Ground = Color.FromArgb(255, 255, 255, 255);    // plugin-lint: allow-canvas-color
                sys.Secondary = Color.FromArgb(255, 242, 242, 242); // plugin-lint: allow-canvas-color
                sys.Accent = Color.FromArgb(255, 48, 48, 48);       // plugin-lint: allow-canvas-color
            }
        }

        private static void ApplyPromptAndBriefColorOverrides(
            ResolvedDesignSystem sys,
            PackagingBrief brief,
            string prompt,
            string combinedText)
        {
            // Step 1: Parse explicit #RRGGBB colors from CustomPrompt with context-role intelligence
            List<PromptHexMatch> hexMatches = ParsePromptHexMatches(prompt);
            if (hexMatches.Count > 0)
            {
                sys.HasExplicitPromptColors = true;
                for (int i = 0; i < hexMatches.Count; i++)
                    sys.ExtractedPromptHexColors.Add(hexMatches[i].Hex);

                Color? groundHex = null;
                Color? secondaryHex = null;
                Color? accentHex = null;

                for (int i = 0; i < hexMatches.Count; i++)
                {
                    PromptHexMatch m = hexMatches[i];
                    if (m.AssignedRole == "ground" && !groundHex.HasValue)
                        groundHex = m.ColorValue;
                    else if (m.AssignedRole == "secondary" && !secondaryHex.HasValue)
                        secondaryHex = m.ColorValue;
                    else if (m.AssignedRole == "accent" && !accentHex.HasValue)
                        accentHex = m.ColorValue;
                }

                // Assign remaining untagged hex colors intelligently by luminance & saturation
                List<PromptHexMatch> unassigned = new List<PromptHexMatch>();
                for (int i = 0; i < hexMatches.Count; i++)
                {
                    PromptHexMatch m = hexMatches[i];
                    if ((groundHex.HasValue && m.ColorValue == groundHex.Value && m.AssignedRole == "ground")
                        || (secondaryHex.HasValue && m.ColorValue == secondaryHex.Value && m.AssignedRole == "secondary")
                        || (accentHex.HasValue && m.ColorValue == accentHex.Value && m.AssignedRole == "accent"))
                    {
                        continue;
                    }
                    unassigned.Add(m);
                }

                if (unassigned.Count > 0)
                {
                    bool preferLightGround = sys.IsLowInkPaper || ContainsAny(prompt, "米白", "白底", "浅底", "留白", "ivory", "cream", "white", "paper");
                    bool preferDarkGround = !preferLightGround && ContainsAny(prompt, "暗黑", "黑底", "深色底", "曜石", "黑卡", "dark", "black", "obsidian");

                    if (!groundHex.HasValue)
                    {
                        PromptHexMatch pick = unassigned[0];
                        if (preferLightGround)
                        {
                            for (int i = 1; i < unassigned.Count; i++)
                                if (unassigned[i].Luminance > pick.Luminance) pick = unassigned[i];
                        }
                        else if (preferDarkGround)
                        {
                            for (int i = 1; i < unassigned.Count; i++)
                                if (unassigned[i].Luminance < pick.Luminance) pick = unassigned[i];
                        }
                        groundHex = pick.ColorValue;
                        unassigned.Remove(pick);
                    }

                    if (!accentHex.HasValue && unassigned.Count > 0)
                    {
                        PromptHexMatch pick = unassigned[0];
                        for (int i = 1; i < unassigned.Count; i++)
                            if (unassigned[i].Saturation > pick.Saturation) pick = unassigned[i];
                        accentHex = pick.ColorValue;
                        unassigned.Remove(pick);
                    }

                    if (!secondaryHex.HasValue && unassigned.Count > 0)
                    {
                        secondaryHex = unassigned[0].ColorValue;
                        unassigned.RemoveAt(0);
                    }
                }

                if (groundHex.HasValue) sys.Ground = groundHex.Value;
                if (secondaryHex.HasValue) sys.Secondary = secondaryHex.Value;
                if (accentHex.HasValue) sys.Accent = accentHex.Value;

                // If brief also has explicit non-empty Primary/Accent when prompt didn't cover that role, honor them
                if (!groundHex.HasValue && brief != null && !string.IsNullOrWhiteSpace(brief.PrimaryColorHex))
                    sys.Ground = ParseHexColor(brief.PrimaryColorHex, sys.Ground);
                if (!accentHex.HasValue && brief != null && !string.IsNullOrWhiteSpace(brief.AccentColorHex))
                    sys.Accent = ParseHexColor(brief.AccentColorHex, sys.Accent);
                return;
            }

            // Step 2: Keyword-driven color mood when no explicit #RRGGBB in CustomPrompt
            bool hasBriefPrimary = brief != null && !string.IsNullOrWhiteSpace(brief.PrimaryColorHex);
            bool hasBriefAccent = brief != null && !string.IsNullOrWhiteSpace(brief.AccentColorHex);

            if (!string.IsNullOrWhiteSpace(prompt))
            {
                bool wantsDark = !sys.IsLowInkPaper && ContainsAny(prompt, "黑底", "暗黑", "曜石", "碳黑", "雾面黑", "深灰", "石墨", "暗夜", "黑卡", "dark", "obsidian", "charcoal", "stealth");
                bool wantsLight = sys.IsLowInkPaper || ContainsAny(prompt, "米白", "宣纸", "暖白", "奶白", "象牙", "白底", "哑白", "留白", "ivory", "cream", "white");

                if (!hasBriefPrimary)
                {
                    if (ContainsAny(prompt, "米白", "宣纸", "特种纸", "暖白", "奶油", "ivory", "cream", "rice paper"))
                        sys.Ground = Color.FromArgb(255, 245, 239, 227); // plugin-lint: allow-canvas-color
                    else if (ContainsAny(prompt, "青瓷", "竹绿", "薄荷", "抹茶", "celadon", "sage"))
                        sys.Ground = Color.FromArgb(255, 238, 243, 236); // plugin-lint: allow-canvas-color
                    else if (ContainsAny(prompt, "樱花", "玫瑰", "粉", "blush", "rose"))
                        sys.Ground = Color.FromArgb(255, 248, 239, 241); // plugin-lint: allow-canvas-color
                    else if (ContainsAny(prompt, "牛皮", "原浆", "瓦楞", "kraft"))
                        sys.Ground = Color.FromArgb(255, 215, 194, 163); // plugin-lint: allow-canvas-color
                    else if (wantsDark)
                    {
                        if (ContainsAny(prompt, "深蓝", "午夜蓝", "藏青", "靛蓝", "navy", "midnight", "indigo"))
                            sys.Ground = Color.FromArgb(255, 22, 34, 53); // plugin-lint: allow-canvas-color
                        else if (ContainsAny(prompt, "墨绿", "深绿", "森林绿", "emerald", "forest"))
                            sys.Ground = Color.FromArgb(255, 21, 42, 35); // plugin-lint: allow-canvas-color
                        else if (ContainsAny(prompt, "金", "轻奢", "礼盒", "香槟", "luxury", "gold"))
                            sys.Ground = Color.FromArgb(255, 24, 23, 28); // plugin-lint: allow-canvas-color
                        else
                            sys.Ground = Color.FromArgb(255, 14, 17, 23); // plugin-lint: allow-canvas-color
                    }
                    else if (wantsLight)
                    {
                        sys.Ground = Color.FromArgb(255, 245, 246, 248); // plugin-lint: allow-canvas-color
                    }
                }

                // Secondary focal hue from prompt keywords
                if (ContainsAny(prompt, "靛蓝", "黛青", "藏青", "深蓝", "indigo", "navy"))
                    sys.Secondary = Color.FromArgb(255, 27, 42, 65); // plugin-lint: allow-canvas-color
                else if (ContainsAny(prompt, "朱红", "中国红", "绯红", "柿红", "crimson", "vermilion"))
                    sys.Secondary = Color.FromArgb(255, 178, 54, 42); // plugin-lint: allow-canvas-color
                else if (ContainsAny(prompt, "墨绿", "松绿", "青黛", "emerald", "pine"))
                    sys.Secondary = Color.FromArgb(255, 27, 66, 56); // plugin-lint: allow-canvas-color

                if (!hasBriefAccent)
                {
                    if (ContainsAny(prompt, "香槟金", "烫金", "鎏金", "金线", "细金", "圆月", "gold", "champagne", "foil"))
                        sys.Accent = Color.FromArgb(255, 201, 162, 39); // plugin-lint: allow-canvas-color
                    else if (ContainsAny(prompt, "电光绿", "荧光绿", "雷蛇绿", "霓虹绿", "razer", "lime", "neon green"))
                        sys.Accent = Color.FromArgb(255, 58, 178, 72); // plugin-lint: allow-canvas-color (CMYK print-safe Razer emerald)
                    else if (ContainsAny(prompt, "电光青", "荧光青", "霓虹青", "冰蓝", "cyan", "neon"))
                        sys.Accent = Color.FromArgb(255, 0, 168, 232); // plugin-lint: allow-canvas-color (#00A8E8 restrained Logi G cyan)
                    else if (ContainsAny(prompt, "电光紫", "赛博紫", "紫", "violet", "purple"))
                        sys.Accent = Color.FromArgb(255, 124, 92, 214); // plugin-lint: allow-canvas-color
                    else if (ContainsAny(prompt, "细铜", "古铜", "铜线", "copper", "bronze"))
                        sys.Accent = Color.FromArgb(255, 166, 118, 72); // plugin-lint: allow-canvas-color
                    else if (ContainsAny(prompt, "活力橙", "橙", "珊瑚", "赤陶", "orange", "coral", "terracotta"))
                        sys.Accent = Color.FromArgb(255, 200, 90, 50); // plugin-lint: allow-canvas-color (#C85A32)
                    else if (ContainsAny(prompt, "科技蓝", "克莱因蓝", "钴蓝", "蓝瓶", "blue", "cobalt"))
                        sys.Accent = Color.FromArgb(255, 47, 91, 234); // plugin-lint: allow-canvas-color (#2F5BEA)
                }
            }

            if (hasBriefPrimary)
                sys.Ground = ParseHexColor(brief.PrimaryColorHex, sys.Ground);
            if (hasBriefAccent)
                sys.Accent = ParseHexColor(brief.AccentColorHex, sys.Accent);
        }

        private static List<PromptHexMatch> ParsePromptHexMatches(string prompt)
        {
            List<PromptHexMatch> list = new List<PromptHexMatch>();
            if (string.IsNullOrWhiteSpace(prompt))
                return list;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            MatchCollection matches = HexColorRegex.Matches(prompt);
            for (int i = 0; i < matches.Count; i++)
            {
                Match m = matches[i];
                string hex = "#" + m.Groups[1].Value.ToUpperInvariant();
                if (!seen.Add(hex))
                    continue;

                Color c = ParseHexColor(hex, Color.FromArgb(255, 245, 245, 245)); // plugin-lint: allow-canvas-color
                int winStart = Math.Max(0, m.Index - 22);
                int winEnd = Math.Min(prompt.Length, m.Index + m.Length + 24);
                string ctx = prompt.Substring(winStart, winEnd - winStart);
                // Prefer tight clause between nearest punctuation marks
                string clause = ExtractLocalClause(prompt, m.Index, m.Length);

                PromptHexMatch item = new PromptHexMatch();
                item.Hex = hex;
                item.ColorValue = c;
                item.Luminance = ComputeLuminance(c);
                item.Saturation = ComputeSaturation(c);
                item.AssignedRole = ClassifyHexRole(clause, ctx);
                list.Add(item);
            }
            return list;
        }

        private static string ExtractLocalClause(string text, int idx, int len)
        {
            char[] stops = new char[] { '，', ',', '；', ';', '。', '\n', '\r', '【', '】' };
            int start = idx;
            while (start > 0 && Array.IndexOf(stops, text[start - 1]) < 0 && (idx - start) < 36)
                start--;
            int end = idx + len;
            while (end < text.Length && Array.IndexOf(stops, text[end]) < 0 && (end - (idx + len)) < 36)
                end++;
            return text.Substring(start, Math.Max(0, end - start));
        }

        private static string ClassifyHexRole(string clause, string wideCtx)
        {
            string s = (clause ?? "").ToLowerInvariant();
            if (ContainsAny(s, "底色", "主底", "满版底", "满版", "底纸", "纸底", "背景", "打底", "特种纸", "宣纸", "background", "ground", "base paper", "substrate"))
                return "ground";
            if (ContainsAny(s, "烫金", "金线", "线条", "编号", "点缀", "强调", "香槟金", "鎏金", "霓虹", "荧光", "foil", "accent", "gold", "highlight", "trim", "neon"))
                return "accent";
            if (ContainsAny(s, "圆形", "色块", "文字", "圆月", "主视觉", "辅色", "局部", "标题", "靛蓝", "藏青", "黛青", "secondary", "focal", "disc", "ink", "text"))
                return "secondary";

            string w = (wideCtx ?? "").ToLowerInvariant();
            if (ContainsAny(w, "底色", "满版", "背景", "ground", "background"))
                return "ground";
            if (ContainsAny(w, "烫金", "线条", "编号", "点缀", "foil", "accent"))
                return "accent";
            if (ContainsAny(w, "圆形", "色块", "文字", "focal", "secondary"))
                return "secondary";
            return "";
        }

        public static void RefreshDerivedTokens(ResolvedDesignSystem sys)
        {
            if (sys == null)
                return;
            FinalizeDerivedColors(sys);
        }

        private static void FinalizeDerivedColors(ResolvedDesignSystem sys)
        {
            double gLum = ComputeLuminance(sys.Ground);
            sys.IsDarkGround = gLum < 0.44;
            sys.GroundShade = sys.IsDarkGround
                ? AdjustBrightness(sys.Ground, 1.12f)
                : AdjustBrightness(sys.Ground, 0.968f);
            sys.SurfaceElevated = sys.IsDarkGround
                ? Color.FromArgb(255, Math.Min(255, sys.Ground.R + 9), Math.Min(255, sys.Ground.G + 10), Math.Min(255, sys.Ground.B + 13)) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color

            // Architectural cross-fold band surface (subtle ΔL tonal shift, never ugly harsh boxes)
            if (sys.IsDarkGround)
            {
                int br = Math.Min(255, sys.Ground.R + 10);
                int bg = Math.Min(255, sys.Ground.G + 12);
                int bb = Math.Min(255, sys.Ground.B + 15);
                sys.BandSurface = Color.FromArgb(255, br, bg, bb); // plugin-lint: allow-canvas-color
            }
            else if (sys.SystemId == PackagingSystemId.NeoChineseLuxury)
            {
                sys.BandSurface = BlendColors(sys.Ground, sys.Secondary, 0.08f);
            }
            else
            {
                sys.BandSurface = ComputeLuminance(sys.Secondary) > 0.65
                    ? sys.Secondary
                    : BlendColors(sys.Ground, sys.Secondary, 0.08f);
            }

            // Guarantee high contrast between Secondary focal disc and Ground for Neo-Chinese medallions
            double sLum = ComputeLuminance(sys.Secondary);
            if (sys.SystemId == PackagingSystemId.NeoChineseLuxury && Math.Abs(gLum - sLum) < 0.16)
            {
                sys.Secondary = sys.IsDarkGround
                    ? Color.FromArgb(255, 244, 239, 230) // plugin-lint: allow-canvas-color
                    : Color.FromArgb(255, 25, 38, 59);   // plugin-lint: allow-canvas-color
            }

            sys.SecondaryLight = BlendColors(sys.Secondary, Color.FromArgb(255, 255, 255, 255), 0.18f); // plugin-lint: allow-canvas-color
            sys.AccentHighlight = BlendColors(sys.Accent, Color.FromArgb(255, 255, 250, 232), 0.44f); // plugin-lint: allow-canvas-color
            sys.AccentSoft = Color.FromArgb(sys.IsDarkGround ? 32 : 22, sys.Accent.R, sys.Accent.G, sys.Accent.B); // plugin-lint: allow-canvas-color

            // High-contrast print-safe inks (>=7:1 on light, >=9:1 on dark)
            if (!sys.IsDarkGround)
            {
                bool secIsDarkInk = ComputeLuminance(sys.Secondary) < 0.28;
                if (sys.SystemId == PackagingSystemId.CraftOrganic)
                    sys.InkPrimary = Color.FromArgb(255, 38, 31, 24); // plugin-lint: allow-canvas-color (#261F18 espresso)
                else if (sys.SystemId == PackagingSystemId.EditorialBeauty)
                    sys.InkPrimary = Color.FromArgb(255, 28, 27, 25); // plugin-lint: allow-canvas-color (#1C1B19 clinical soot)
                else if (secIsDarkInk)
                    sys.InkPrimary = sys.Secondary;
                else
                    sys.InkPrimary = Color.FromArgb(255, 20, 20, 22); // plugin-lint: allow-canvas-color (#141416 deep carbon)

                sys.InkSecondary = BlendColors(sys.InkPrimary, sys.Ground, 0.22f);
                sys.InkMuted = BlendColors(sys.InkPrimary, sys.Ground, 0.42f);
                sys.Hairline = Color.FromArgb(44, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color (17% alpha)
                sys.CardSurface = Color.FromArgb(0, 255, 255, 255); // plugin-lint: allow-canvas-color (ZERO grey SaaS cards!)
                sys.CardBorder = Color.FromArgb(46, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color
                sys.ComplianceInk = Color.FromArgb(236, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color
                sys.WatermarkColor = Color.FromArgb(13, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color (5% tonal deboss)
                sys.ShadowTint = (sys.SystemId == PackagingSystemId.EditorialBeauty || sys.SystemId == PackagingSystemId.CraftOrganic || sys.SystemId == PackagingSystemId.NeoChineseLuxury)
                    ? Color.FromArgb(255, 42, 36, 30) // plugin-lint: allow-canvas-color (#2A241E warm umber shadow)
                    : Color.FromArgb(255, 20, 24, 32); // plugin-lint: allow-canvas-color (#141820 cool slate shadow)
            }
            else
            {
                sys.InkPrimary = Color.FromArgb(255, 242, 244, 247); // plugin-lint: allow-canvas-color (#F2F4F7 crisp lunar white)
                sys.InkSecondary = Color.FromArgb(255, 206, 212, 224); // plugin-lint: allow-canvas-color
                sys.InkMuted = Color.FromArgb(255, 139, 147, 163); // plugin-lint: allow-canvas-color (#8B93A3)
                sys.Hairline = Color.FromArgb(38, 255, 255, 255); // plugin-lint: allow-canvas-color (15% white)
                sys.CardSurface = Color.FromArgb(0, 255, 255, 255); // plugin-lint: allow-canvas-color (ZERO grey SaaS cards!)
                sys.CardBorder = Color.FromArgb(42, 255, 255, 255); // plugin-lint: allow-canvas-color
                sys.ComplianceInk = Color.FromArgb(228, 226, 232, 242); // plugin-lint: allow-canvas-color
                sys.WatermarkColor = Color.FromArgb(16, 255, 255, 255); // plugin-lint: allow-canvas-color (6% Spot-UV ghost)
                sys.ShadowTint = Color.FromArgb(255, 0, 0, 0); // plugin-lint: allow-canvas-color
            }

            sys.OnSecondary = ComputeLuminance(sys.Secondary) > 0.52
                ? Color.FromArgb(255, 20, 20, 22)     // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 244, 239, 230); // plugin-lint: allow-canvas-color
            sys.OnAccent = ComputeLuminance(sys.Accent) > 0.54
                ? Color.FromArgb(255, 18, 20, 26)     // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color
        }

        private static IndustryMatchResult SafeMatchIndustry(PackagingBrief brief, DielineDesignSnapshot dieline)
        {
            try
            {
                return PackagingIndustryCatalog.MatchIndustry(brief, dieline);
            }
            catch
            {
                return null;
            }
        }

        private static void ApplyIndustryCatalogDefaults(ResolvedDesignSystem sys, PackagingBrief brief, IndustryMatchResult match)
        {
            if (sys == null || !sys.EnableColorCraft || match == null || match.Profile == null || match.IsFallback)
                return;
            if (brief == null || !PackagingPresets.IsPromptDriven(brief.LayoutTemplateKey) || !PackagingPresets.IsPromptDriven(brief.StyleKey))
                return;
            if (sys.IsLowInkPaper)
                return;
            if (!string.IsNullOrWhiteSpace(brief.PrimaryColorHex) || !string.IsNullOrWhiteSpace(brief.AccentColorHex))
                return;

            IndustryDnaProfile p = match.Profile;
            // Only adopt industry palette when the catalog confidence is strong and matches the resolved system world
            if (match.Confidence < 0.40)
                return;
            if (!string.IsNullOrWhiteSpace(p.MappedSystemKey)
                && !string.Equals(p.MappedSystemKey, sys.SystemKey, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(p.GroundHex))
                sys.Ground = ParseHexColor(p.GroundHex, sys.Ground);
            if (!string.IsNullOrWhiteSpace(p.SecondaryHex))
                sys.Secondary = ParseHexColor(p.SecondaryHex, sys.Secondary);
            if (!string.IsNullOrWhiteSpace(p.AccentHex))
                sys.Accent = ParseHexColor(p.AccentHex, sys.Accent);
        }

        private static void TryApplyIndustrySubBoxStories(
            ResolvedDesignSystem sys,
            PackagingBrief brief,
            IndustryMatchResult match,
            int subCount)
        {
            if (sys == null || match == null || match.Profile == null || match.IsFallback)
                return;
            if (sys.HeroMotif == HeroMotifKind.CelestialMoon)
                return;
            if (match.Confidence < 0.45)
                return;
            if (ExtractCustomSubBoxNames(brief, subCount).Count >= 3)
                return;

            try
            {
                List<SubBoxStoryItem> indItems = PackagingIndustryCatalog.BuildSubBoxTitlesForIndustry(
                    match.Profile,
                    subCount,
                    brief != null ? brief.ProductName : "");
                if (indItems != null && indItems.Count == subCount && sys.SubBoxItems != null && sys.SubBoxItems.Count == subCount)
                {
                    for (int i = 0; i < subCount; i++)
                    {
                        if (indItems[i] == null) continue;
                        if (!string.IsNullOrWhiteSpace(indItems[i].Title))
                            sys.SubBoxItems[i].Title = indItems[i].Title;
                        if (!string.IsNullOrWhiteSpace(indItems[i].Subtitle) && string.IsNullOrWhiteSpace(sys.SubBoxUnitSpec))
                            sys.SubBoxItems[i].Subtitle = indItems[i].Subtitle;
                    }
                }
            }
            catch
            {
            }
        }

        private static void ResolveFontsInto(ResolvedDesignSystem sys)
        {
            sys.DisplayFamily = PackagingMotifArt.ResolvePreferredCjkFontFamily(false, true);
            sys.UiFamily = PackagingMotifArt.ResolvePreferredCjkFontFamily(false, false);
            sys.SerifFamily = PackagingMotifArt.ResolvePreferredCjkFontFamily(true, false);
            sys.LatinDisplayFamily = "Segoe UI";
            sys.LatinSerifFamily = "Georgia";
            sys.MonoFamily = "Consolas";
            try
            {
                using (InstalledFontCollection ifc = new InstalledFontCollection())
                {
                    bool hasSegoe = false;
                    bool hasBahnschrift = false;
                    bool hasConsolas = false;
                    bool hasGeorgia = false;

                    for (int i = 0; i < ifc.Families.Length; i++)
                    {
                        string name = ifc.Families[i].Name;
                        if (string.Equals(name, "Segoe UI", StringComparison.OrdinalIgnoreCase)) hasSegoe = true;
                        else if (string.Equals(name, "Bahnschrift", StringComparison.OrdinalIgnoreCase)) hasBahnschrift = true;
                        else if (string.Equals(name, "Consolas", StringComparison.OrdinalIgnoreCase)) hasConsolas = true;
                        else if (string.Equals(name, "Georgia", StringComparison.OrdinalIgnoreCase)) hasGeorgia = true;
                    }

                    sys.LatinDisplayFamily = (sys.SystemId == PackagingSystemId.CyberEsports && hasBahnschrift)
                        ? "Bahnschrift"
                        : (hasSegoe ? "Segoe UI" : sys.UiFamily);
                    sys.MonoFamily = hasConsolas ? "Consolas" : sys.UiFamily;
                    sys.LatinSerifFamily = hasGeorgia ? "Georgia" : sys.LatinDisplayFamily;
                }
            }
            catch
            {
            }
        }

        // ==================== Tactile Paper Substrate & Architectural Framing ====================

        public static void PaintPaperSubstrate(
            Graphics g,
            int w,
            int h,
            ResolvedDesignSystem sys,
            double pxPerMm)
        {
            if (g == null || w <= 0 || h <= 0 || sys == null)
                return;

            RectangleF full = new RectangleF(0, 0, Math.Max(1, w), Math.Max(1, h));
            if (!sys.EnableColorCraft)
            {
                using (SolidBrush flat = new SolidBrush(sys.Ground))
                    g.FillRectangle(flat, full);
                return;
            }

            bool isKraftOrCotton = sys.SystemId == PackagingSystemId.NeoChineseLuxury
                || sys.SystemId == PackagingSystemId.CraftOrganic
                || sys.SystemId == PackagingSystemId.EditorialBeauty;
            int texSeed = ((int)sys.SystemId + 1) * 313 + (sys.Ground.R * 17) + (sys.Ground.G * 7);
            PackagingMotifArt.PaintOrganicPaperTexture(g, full, sys.Ground, sys.IsDarkGround, isKraftOrCotton, texSeed);

            if (sys.SystemId == PackagingSystemId.SwissFlagship && sys.SubVariant == "industrial_grid")
            {
                float gridStep = ClampF((float)(pxPerMm * 6.0), 12f, 24f);
                Color dotCol = sys.IsDarkGround
                    ? Color.FromArgb(20, 255, 255, 255) // plugin-lint: allow-canvas-color
                    : Color.FromArgb(20, 20, 20, 22);   // plugin-lint: allow-canvas-color
                using (SolidBrush dotBrush = new SolidBrush(dotCol))
                {
                    for (float y = gridStep * 0.5f; y < h; y += gridStep)
                    {
                        for (float x = gridStep * 0.5f; x < w; x += gridStep)
                            g.FillRectangle(dotBrush, x, y, 1.2f, 1.2f);
                    }
                }
            }
        }

        public static void DrawArchitecturalFrame(
            Graphics g,
            RectangleF panel,
            ResolvedDesignSystem sys,
            bool isSubBox)
        {
            if (g == null || sys == null || !sys.EnableGraphicsIcons)
                return;
            float unit = Math.Min(panel.Width, panel.Height);
            if (unit < 20f)
                return;

            if (sys.SystemId == PackagingSystemId.NeoChineseLuxury)
            {
                float outInset = Math.Max(4.5f, unit * (isSubBox ? 0.058f : 0.044f));
                float inInset = outInset + Math.Max(2.5f, unit * (isSubBox ? 0.026f : 0.020f));
                RectangleF outer = new RectangleF(panel.X + outInset, panel.Y + outInset, panel.Width - outInset * 2f, panel.Height - outInset * 2f);
                RectangleF inner = new RectangleF(panel.X + inInset, panel.Y + inInset, panel.Width - inInset * 2f, panel.Height - inInset * 2f);
                if (inner.Width < 8f || inner.Height < 8f)
                    return;

                float outerW = Math.Max(0.9f, unit * 0.0042f);
                float innerW = Math.Max(0.65f, unit * 0.0024f);
                using (Pen pOut = new Pen(Color.FromArgb(200, sys.Accent.R, sys.Accent.G, sys.Accent.B), outerW)) // plugin-lint: allow-canvas-color
                using (Pen pIn = new Pen(Color.FromArgb(95, sys.Accent.R, sys.Accent.G, sys.Accent.B), innerW)) // plugin-lint: allow-canvas-color
                {
                    g.DrawRectangle(pOut, outer.X, outer.Y, outer.Width, outer.Height);
                    g.DrawRectangle(pIn, inner.X, inner.Y, inner.Width, inner.Height);
                }

                // Song-dynasty architectural L-corner brackets (回纹角标)
                float cLen = ClampF(unit * (isSubBox ? 0.095f : 0.075f), 6f, 22f);
                float cStep = Math.Max(2.5f, cLen * 0.34f);
                using (Pen cornerPen = new Pen(sys.Accent, Math.Max(1.1f, outerW * 1.25f)))
                {
                    DrawSongCorner(g, cornerPen, outer.Left, outer.Top, 1f, 1f, cLen, cStep);
                    DrawSongCorner(g, cornerPen, outer.Right, outer.Top, -1f, 1f, cLen, cStep);
                    DrawSongCorner(g, cornerPen, outer.Left, outer.Bottom, 1f, -1f, cLen, cStep);
                    DrawSongCorner(g, cornerPen, outer.Right, outer.Bottom, -1f, -1f, cLen, cStep);
                }
            }
            else if (sys.SystemId == PackagingSystemId.EditorialBeauty)
            {
                float outInset = Math.Max(5f, unit * (isSubBox ? 0.065f : 0.048f));
                float inInset = outInset + Math.Max(2.5f, unit * 0.018f);
                using (Pen pOut = new Pen(Color.FromArgb(140, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, unit * 0.0036f))) // plugin-lint: allow-canvas-color
                using (Pen pIn = new Pen(Color.FromArgb(70, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.6f, unit * 0.0022f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawRectangle(pOut, panel.X + outInset, panel.Y + outInset, panel.Width - outInset * 2f, panel.Height - outInset * 2f);
                    g.DrawRectangle(pIn, panel.X + inInset, panel.Y + inInset, panel.Width - inInset * 2f, panel.Height - inInset * 2f);
                }
            }
            else if (sys.SystemId == PackagingSystemId.CyberEsports)
            {
                float inset = Math.Max(5f, unit * 0.042f);
                float bLen = ClampF(unit * (isSubBox ? 0.12f : 0.088f), 8f, 24f);
                RectangleF hud = new RectangleF(panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
                using (Pen bp = new Pen(Color.FromArgb(205, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(1.3f, unit * 0.006f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawLine(bp, hud.X, hud.Y + bLen, hud.X, hud.Y);
                    g.DrawLine(bp, hud.X, hud.Y, hud.X + bLen, hud.Y);
                    g.DrawLine(bp, hud.Right - bLen, hud.Y, hud.Right, hud.Y);
                    g.DrawLine(bp, hud.Right, hud.Y, hud.Right, hud.Y + bLen);
                    g.DrawLine(bp, hud.X, hud.Bottom - bLen, hud.X, hud.Bottom);
                    g.DrawLine(bp, hud.X, hud.Bottom, hud.X + bLen, hud.Bottom);
                    g.DrawLine(bp, hud.Right - bLen, hud.Bottom, hud.Right, hud.Bottom);
                    g.DrawLine(bp, hud.Right, hud.Bottom, hud.Right, hud.Bottom - bLen);
                }
            }
            else if (sys.SystemId == PackagingSystemId.CraftOrganic)
            {
                float inset = Math.Max(5f, unit * 0.048f);
                using (Pen inkPen = new Pen(Color.FromArgb(200, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(1.0f, unit * 0.0045f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawRectangle(inkPen, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
                }
            }
            else if (isSubBox)
            {
                float inset = Math.Max(4.5f, unit * 0.058f);
                using (Pen p = new Pen(Color.FromArgb(120, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, unit * 0.004f))) // plugin-lint: allow-canvas-color
                    g.DrawRectangle(p, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
            }
        }

        private static void DrawSongCorner(Graphics g, Pen pen, float ox, float oy, float dx, float dy, float len, float step)
        {
            // Outer L bracket + miniature inward lattice hook
            g.DrawLine(pen, ox, oy, ox + dx * len, oy);
            g.DrawLine(pen, ox, oy, ox, oy + dy * len);
            g.DrawLine(pen, ox + dx * step, oy + dy * step, ox + dx * (len * 0.72f), oy + dy * step);
            g.DrawLine(pen, ox + dx * step, oy + dy * step, ox + dx * step, oy + dy * (len * 0.72f));
        }

        public static void DrawFoilDivider(Graphics g, float x1, float x2, float y, Color accentColor)
        {
            float cx = (x1 + x2) * 0.5f;
            float half = Math.Max(6f, (x2 - x1) * 0.5f);
            float d = Math.Min(3.4f, Math.Max(2.0f, half * 0.06f));
            using (Pen p = new Pen(Color.FromArgb(165, accentColor.R, accentColor.G, accentColor.B), 0.9f)) // plugin-lint: allow-canvas-color
            using (SolidBrush br = new SolidBrush(accentColor))
            {
                g.DrawLine(p, cx - half, y, cx - d * 1.9f, y);
                g.DrawLine(p, cx + d * 1.9f, y, cx + half, y);
                PointF[] diamond = new PointF[]
                {
                    new PointF(cx, y - d),
                    new PointF(cx + d, y),
                    new PointF(cx, y + d),
                    new PointF(cx - d, y)
                };
                g.FillPolygon(br, diamond);
            }
        }

        public static void DrawSealStamp(Graphics g, RectangleF box, string sealText, Color sealColor, string serifFamily)
        {
            if (box.Width < 10f || box.Height < 10f)
                return;

            string text = string.IsNullOrWhiteSpace(sealText) ? "雅" : sealText.Trim();
            if (text.Length > 2)
                text = text.Substring(0, 2);

            float rad = Math.Max(1.6f, box.Width * 0.12f);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(228, sealColor.R, sealColor.G, sealColor.B))) // plugin-lint: allow-canvas-color
            using (Pen innerRim = new Pen(Color.FromArgb(140, 252, 245, 232), Math.Max(0.65f, box.Width * 0.045f))) // plugin-lint: allow-canvas-color
            using (SolidBrush fg = new SolidBrush(Color.FromArgb(248, 252, 246, 236))) // plugin-lint: allow-canvas-color
            {
                FillRoundedRect(g, fill, box, rad);
                RectangleF inset = new RectangleF(box.X + box.Width * 0.10f, box.Y + box.Height * 0.10f, box.Width * 0.80f, box.Height * 0.80f);
                DrawRoundedRect(g, innerRim, inset, Math.Max(0.8f, rad * 0.6f));

                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    if (text.Length == 2)
                    {
                        float fPx = Math.Max(6.5f, Math.Min(box.Width * 0.50f, box.Height * 0.36f));
                        using (Font f = new Font(serifFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            g.DrawString(text.Substring(0, 1), f, fg, new RectangleF(box.X, box.Y + box.Height * 0.06f, box.Width, box.Height * 0.45f), csf);
                            g.DrawString(text.Substring(1, 1), f, fg, new RectangleF(box.X, box.Y + box.Height * 0.47f, box.Width, box.Height * 0.45f), csf);
                        }
                    }
                    else
                    {
                        float fPx = Math.Max(7.0f, Math.Min(box.Width, box.Height) * 0.54f);
                        using (Font f = new Font(serifFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            g.DrawString(text, f, fg, box, csf);
                    }
                }
            }
        }

        // ==================== Masterpiece Procedural Hero Vector Motifs ====================

        public static void DrawHeroMotif(
            Graphics g,
            RectangleF stage,
            ResolvedDesignSystem sys,
            string badgeText)
        {
            if (g == null || stage.Width < 16f || stage.Height < 16f || sys == null || !sys.EnableGraphicsIcons)
                return;

            bool isWideCover = stage.Width > stage.Height * 1.25f;
            if (PackagingMotifArt.TryDrawUpgradedHeroMotif(g, sys.HeroMotif, stage, sys, isWideCover))
            {
                if (sys.HeroMotif == HeroMotifKind.BauhausBlocks)
                {
                    float col1 = stage.Width * (isWideCover ? 0.56f : 0.62f);
                    float row1 = stage.Height * 0.26f;
                    string stamp = string.IsNullOrWhiteSpace(badgeText) ? "LOT 01" : badgeText.Trim().ToUpperInvariant();
                    if (stamp.Length > 10) stamp = stamp.Substring(0, 10);
                    float fPx = ClampF(stage.Height * 0.082f, 8.0f, 13.5f);
                    Color stampColor = Color.FromArgb(255, 252, 248, 240); // plugin-lint: allow-canvas-color
                    try
                    {
                        Color candidate = ComputeLuminance(sys.Accent) > 0.55
                            ? Color.FromArgb(255, 20, 20, 24)      // plugin-lint: allow-canvas-color
                            : Color.FromArgb(255, 252, 248, 240);  // plugin-lint: allow-canvas-color
                        stampColor = PackagingAestheticEngine.EnsurePrintSafeContrast(candidate, sys.Accent, 4.5, 60.0, 300.0);
                    }
                    catch
                    {
                    }
                    using (Font f = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush fg = new SolidBrush(stampColor))
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                    {
                        g.DrawString(stamp, f, fg, new RectangleF(stage.X + col1 + 4f, stage.Y + 2f, Math.Max(8f, stage.Width - col1 - 8f), Math.Max(10f, row1 - 4f)), csf);
                    }
                }
                return;
            }

            switch (sys.HeroMotif)
            {
                case HeroMotifKind.CelestialMoon:
                    DrawCelestialMoonHero(g, stage, sys);
                    break;
                case HeroMotifKind.InkMountain:
                    DrawInkMountainHero(g, stage, sys);
                    break;
                case HeroMotifKind.BotanicalArch:
                    DrawBotanicalArchHero(g, stage, sys);
                    break;
                case HeroMotifKind.BauhausBlocks:
                    DrawBauhausPopHero(g, stage, sys, badgeText);
                    break;
                default:
                    DrawEditorialCrestHero(g, stage, sys);
                    break;
            }
        }

        /// <summary>
        /// Pentawards / ZCOOL Neo-Chinese Celestial Moon Hero:
        /// Commanding Indigo Disc (48–56% panel height) + Double Champagne-Gold Foil Rim + Luminous Golden Full Moon
        /// + Layered Song Mountain Silhouettes + Flowing Cloud Ribbons + Orbital Arcs + Vermilion Chinese Seal.
        /// </summary>
        private static void DrawCelestialMoonHero(Graphics g, RectangleF stage, ResolvedDesignSystem sys)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.50f;
            float discD = Math.Min(stage.Width * 0.86f, stage.Height * 0.94f);
            float r = discD * 0.5f;
            if (r < 12f)
                return;

            // 1. Subtle horizontal astronomical horizon wings on landscape lids (e.g. N13 198x134mm)
            if (stage.Width > discD * 1.24f)
            {
                float wingY = cy + r * 0.04f;
                float wingOuterL = stage.X + stage.Width * 0.04f;
                float wingOuterR = stage.Right - stage.Width * 0.04f;
                using (Pen wingPen = new Pen(Color.FromArgb(115, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, r * 0.012f))) // plugin-lint: allow-canvas-color
                using (SolidBrush dotBr = new SolidBrush(Color.FromArgb(165, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                {
                    g.DrawLine(wingPen, wingOuterL, wingY, cx - r * 1.18f, wingY);
                    g.DrawLine(wingPen, cx + r * 1.18f, wingY, wingOuterR, wingY);

                    float ds = Math.Max(2.2f, r * 0.038f);
                    g.FillEllipse(dotBr, wingOuterL - ds * 0.5f, wingY - ds * 0.5f, ds, ds);
                    g.FillEllipse(dotBr, wingOuterR - ds * 0.5f, wingY - ds * 0.5f, ds, ds);

                    // Delicate floating orbital crescent accents flanking the moon on wide lids
                    float sideR = r * 0.11f;
                    g.DrawArc(wingPen, cx - r * 1.48f - sideR, wingY - sideR, sideR * 2f, sideR * 2f, -65f, 130f);
                    g.DrawArc(wingPen, cx + r * 1.48f - sideR, wingY - sideR, sideR * 2f, sideR * 2f, 115f, 130f);
                }
            }

            // 2. Concentric offset astronomical orbital rings + delicate ecliptic dashes
            float orbR1 = r * 1.13f;
            float orbR2 = r * 1.06f;
            using (Pen orbThin = new Pen(Color.FromArgb(110, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, r * 0.011f))) // plugin-lint: allow-canvas-color
            using (Pen orbDash = new Pen(Color.FromArgb(80, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.7f, r * 0.009f))) // plugin-lint: allow-canvas-color
            {
                orbDash.DashPattern = new float[] { 3.5f, 3.5f };
                g.DrawEllipse(orbThin, cx - orbR1, cy - orbR1, orbR1 * 2f, orbR1 * 2f);
                g.DrawArc(orbDash, cx - orbR2, cy - orbR2, orbR2 * 2f, orbR2 * 2f, -150f, 300f);

                // Cardinal micro-ticks on outer orbit
                float tk = Math.Max(3.0f, r * 0.055f);
                g.DrawLine(orbThin, cx, cy - orbR1 - tk, cx, cy - orbR1 + tk * 0.4f);
                g.DrawLine(orbThin, cx, cy + orbR1 - tk * 0.4f, cx, cy + orbR1 + tk);
                g.DrawLine(orbThin, cx - orbR1 - tk, cy, cx - orbR1 + tk * 0.4f, cy);
                g.DrawLine(orbThin, cx + orbR1 - tk * 0.4f, cy, cx + orbR1 + tk, cy);
            }

            // 3. Pure flat Spot-Color Deep Indigo Focal Disc (#1B2A41)
            RectangleF discRect = new RectangleF(cx - r, cy - r, discD, discD);
            using (GraphicsPath discClip = new GraphicsPath())
            {
                discClip.AddEllipse(discRect);
                using (SolidBrush discFlat = new SolidBrush(sys.Secondary))
                    g.FillPath(discFlat, discClip);

                // Clip interior moon, starlight, mountains & clouds cleanly inside focal disc
                GraphicsState st = g.Save();
                g.SetClip(discClip, CombineMode.Intersect);

                // 3a. Flat matte Champagne-Gold Full Moon elevated inside upper center of indigo disc
                float moonR = r * 0.43f;
                float moonCx = cx;
                float moonCy = cy - r * 0.16f;

                // Concentric delicate golden orbital ripples (crisp print linework, zero blurry halo)
                using (Pen ripple1 = new Pen(Color.FromArgb(95, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.75f, r * 0.010f))) // plugin-lint: allow-canvas-color
                using (Pen ripple2 = new Pen(Color.FromArgb(46, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.65f, r * 0.008f))) // plugin-lint: allow-canvas-color
                {
                    float rr1 = moonR * 1.24f;
                    float rr2 = moonR * 1.48f;
                    g.DrawEllipse(ripple1, moonCx - rr1, moonCy - rr1, rr1 * 2f, rr1 * 2f);
                    g.DrawEllipse(ripple2, moonCx - rr2, moonCy - rr2, rr2 * 2f, rr2 * 2f);
                }

                // Pure flat spot champagne-gold full moon disc
                RectangleF moonRect = new RectangleF(moonCx - moonR, moonCy - moonR, moonR * 2f, moonR * 2f);
                Color flatMoon = BlendColors(sys.Accent, sys.AccentHighlight, 0.42f);
                using (SolidBrush moonFlatBr = new SolidBrush(flatMoon))
                    g.FillEllipse(moonFlatBr, moonRect);
                using (Pen moonRim = new Pen(sys.Accent, Math.Max(0.85f, r * 0.011f)))
                    g.DrawEllipse(moonRim, moonRect.X + 0.6f, moonRect.Y + 0.6f, moonRect.Width - 1.2f, moonRect.Height - 1.2f);

                // Subtle starry constellations in upper indigo sky
                DrawFourPointStar(g, cx - r * 0.56f, cy - r * 0.36f, Math.Max(2.2f, r * 0.048f), sys.AccentHighlight);
                DrawFourPointStar(g, cx + r * 0.58f, cy - r * 0.28f, Math.Max(1.8f, r * 0.036f), sys.AccentHighlight);
                using (SolidBrush starDot = new SolidBrush(Color.FromArgb(180, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B))) // plugin-lint: allow-canvas-color
                {
                    float sd = Math.Max(1.4f, r * 0.022f);
                    g.FillEllipse(starDot, cx - r * 0.42f, cy - r * 0.62f, sd, sd);
                    g.FillEllipse(starDot, cx + r * 0.44f, cy - r * 0.56f, sd * 1.15f, sd * 1.15f);
                    g.FillEllipse(starDot, cx - r * 0.66f, cy - r * 0.06f, sd * 0.9f, sd * 0.9f);
                }

                // 4b. Three Layered Song-Dynasty Ink-Wash Mountain Ridges across lower third
                Color ridgeFar = BlendColors(sys.Secondary, sys.AccentHighlight, 0.20f);
                Color ridgeMid = AdjustBrightness(sys.Secondary, 0.84f);
                Color ridgeNear = AdjustBrightness(sys.Secondary, 0.58f);

                // Distant mist ridge
                using (GraphicsPath mFar = new GraphicsPath())
                {
                    mFar.AddBezier(
                        cx - r * 1.05f, cy + r * 0.42f,
                        cx - r * 0.58f, cy + r * 0.04f,
                        cx - r * 0.18f, cy + r * 0.28f,
                        cx + r * 0.22f, cy + r * 0.14f);
                    mFar.AddBezier(
                        cx + r * 0.22f, cy + r * 0.14f,
                        cx + r * 0.54f, cy + r * 0.02f,
                        cx + r * 0.80f, cy + r * 0.24f,
                        cx + r * 1.08f, cy + r * 0.36f);
                    mFar.AddLine(cx + r * 1.08f, cy + r * 1.08f, cx - r * 1.05f, cy + r * 1.08f);
                    mFar.CloseFigure();
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(165, ridgeFar.R, ridgeFar.G, ridgeFar.B))) // plugin-lint: allow-canvas-color
                        g.FillPath(br, mFar);
                    using (Pen goldLine = new Pen(Color.FromArgb(135, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, r * 0.012f))) // plugin-lint: allow-canvas-color
                        g.DrawPath(goldLine, mFar);
                }

                // Middle dramatic peak
                using (GraphicsPath mMid = new GraphicsPath())
                {
                    mMid.AddBezier(
                        cx - r * 1.05f, cy + r * 0.56f,
                        cx - r * 0.52f, cy + r * 0.20f,
                        cx - r * 0.06f, cy + r * 0.48f,
                        cx + r * 0.42f, cy + r * 0.24f);
                    mMid.AddBezier(
                        cx + r * 0.42f, cy + r * 0.24f,
                        cx + r * 0.72f, cy + r * 0.12f,
                        cx + r * 0.90f, cy + r * 0.42f,
                        cx + r * 1.08f, cy + r * 0.54f);
                    mMid.AddLine(cx + r * 1.08f, cy + r * 1.08f, cx - r * 1.05f, cy + r * 1.08f);
                    mMid.CloseFigure();
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(228, ridgeMid.R, ridgeMid.G, ridgeMid.B))) // plugin-lint: allow-canvas-color
                        g.FillPath(br, mMid);
                    using (Pen goldRidge = new Pen(Color.FromArgb(190, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B), Math.Max(1.0f, r * 0.015f))) // plugin-lint: allow-canvas-color
                        g.DrawPath(goldRidge, mMid);
                }

                // Foreground silhouette + rhythmic golden water/cloud waves
                using (GraphicsPath mNear = new GraphicsPath())
                {
                    mNear.AddBezier(
                        cx - r * 1.05f, cy + r * 0.68f,
                        cx - r * 0.45f, cy + r * 0.44f,
                        cx + r * 0.10f, cy + r * 0.66f,
                        cx + r * 1.05f, cy + r * 0.58f);
                    mNear.AddLine(cx + r * 1.05f, cy + r * 1.08f, cx - r * 1.05f, cy + r * 1.08f);
                    mNear.CloseFigure();
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(242, ridgeNear.R, ridgeNear.G, ridgeNear.B))) // plugin-lint: allow-canvas-color
                        g.FillPath(br, mNear);
                }

                // Delicate golden cloud ribbon arcs along lower mist line
                using (Pen cloudPen = new Pen(Color.FromArgb(165, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B), Math.Max(0.95f, r * 0.014f))) // plugin-lint: allow-canvas-color
                {
                    cloudPen.StartCap = LineCap.Round;
                    cloudPen.EndCap = LineCap.Round;
                    g.DrawBezier(cloudPen,
                        cx - r * 0.72f, cy + r * 0.66f,
                        cx - r * 0.36f, cy + r * 0.54f,
                        cx - r * 0.08f, cy + r * 0.72f,
                        cx + r * 0.28f, cy + r * 0.62f);
                    g.DrawBezier(cloudPen,
                        cx - r * 0.22f, cy + r * 0.78f,
                        cx + r * 0.14f, cy + r * 0.68f,
                        cx + r * 0.44f, cy + r * 0.80f,
                        cx + r * 0.76f, cy + r * 0.70f);
                }

                g.Restore(st);
            }

            // 4. Crisp Double Spot-Gold Foil Outer Rim (pure uniform flat Pantone metallic ink)
            float rimW = Math.Max(1.6f, r * 0.028f);
            using (Pen outerFoil = new Pen(sys.Accent, rimW))
            using (Pen innerFoil = new Pen(Color.FromArgb(145, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.75f, rimW * 0.42f))) // plugin-lint: allow-canvas-color
            {
                g.DrawEllipse(outerFoil, discRect);
                float ins = Math.Max(3.2f, r * 0.055f);
                g.DrawEllipse(innerFoil, discRect.X + ins, discRect.Y + ins, discRect.Width - ins * 2f, discRect.Height - ins * 2f);
            }

            // 6. Graceful outer golden cloud ribbon crossing lower-left rim (breaks symmetry with gallery elegance!)
            using (Pen extCloud = new Pen(sys.Accent, Math.Max(1.1f, r * 0.018f)))
            {
                extCloud.StartCap = LineCap.Round;
                extCloud.EndCap = LineCap.Round;
                g.DrawBezier(extCloud,
                    cx - r * 1.16f, cy + r * 0.36f,
                    cx - r * 0.96f, cy + r * 0.24f,
                    cx - r * 0.76f, cy + r * 0.42f,
                    cx - r * 0.52f, cy + r * 0.34f);
            }

            // 7. Traditional Vermilion Chinese Square Seal Stamp tucked cleanly outside the orbital ring
            float sealSide = ClampF(r * 0.30f, 13f, 32f);
            float sealX = Math.Min(stage.Right - sealSide - 4f, cx + r * 1.19f);
            float sealY = Math.Max(stage.Y + 2f, cy - r * 0.72f);
            if (!string.IsNullOrWhiteSpace(sys.HeroSealText))
                DrawSealStamp(g, new RectangleF(sealX, sealY, sealSide, sealSide), sys.HeroSealText, sys.SealColor, sys.SerifFamily);
        }

        private static void DrawInkMountainHero(Graphics g, RectangleF stage, ResolvedDesignSystem sys)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.50f;
            float discD = Math.Min(stage.Width * 0.86f, stage.Height * 0.92f);
            float r = discD * 0.5f;
            if (r < 12f)
                return;

            RectangleF discRect = new RectangleF(cx - r, cy - r, discD, discD);
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(discRect);
                using (SolidBrush sky = new SolidBrush(sys.Ground))
                    g.FillPath(sky, clip);

                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);

                // Minimalist pale gold sun/moon disc upper-left
                float sunR = r * 0.22f;
                using (SolidBrush sunBr = new SolidBrush(Color.FromArgb(215, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                    g.FillEllipse(sunBr, cx - r * 0.42f - sunR, cy - r * 0.34f - sunR, sunR * 2f, sunR * 2f);

                // 3 atmospheric ink-wash peaks
                Color p1 = BlendColors(sys.Secondary, sys.Ground, 0.62f);
                Color p2 = BlendColors(sys.Secondary, sys.Ground, 0.32f);
                Color p3 = sys.Secondary;

                DrawMountainLayer(g, cx, cy, r, 0.08f, -0.30f, 0.24f, p1, Color.Empty);
                DrawMountainLayer(g, cx, cy, r, 0.26f, 0.28f, -0.10f, p2, sys.Accent);
                DrawMountainLayer(g, cx, cy, r, 0.48f, -0.18f, 0.44f, p3, Color.Empty);

                // Flowing mist water lines
                using (Pen wp = new Pen(Color.FromArgb(140, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B), Math.Max(0.8f, r * 0.014f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawBezier(wp, cx - r * 0.7f, cy + r * 0.72f, cx - r * 0.2f, cy + r * 0.64f, cx + r * 0.2f, cy + r * 0.78f, cx + r * 0.7f, cy + r * 0.70f);
                }

                g.Restore(st);
            }

            // Double circular moon-window border
            using (Pen pOut = new Pen(sys.Accent, Math.Max(1.4f, r * 0.024f)))
            using (Pen pIn = new Pen(Color.FromArgb(120, sys.Secondary.R, sys.Secondary.G, sys.Secondary.B), Math.Max(0.75f, r * 0.010f))) // plugin-lint: allow-canvas-color
            {
                g.DrawEllipse(pOut, discRect);
                float o2 = r * 1.09f;
                g.DrawEllipse(pIn, cx - o2, cy - o2, o2 * 2f, o2 * 2f);
            }

            float sealSide = ClampF(r * 0.28f, 12f, 30f);
            float sealX = Math.Min(stage.Right - sealSide - 4f, cx + r * 1.14f);
            float sealY = Math.Max(stage.Y + 2f, cy - r * 0.72f);
            if (!string.IsNullOrWhiteSpace(sys.HeroSealText))
                DrawSealStamp(g, new RectangleF(sealX, sealY, sealSide, sealSide), sys.HeroSealText, sys.SealColor, sys.SerifFamily);
        }

        private static void DrawMountainLayer(Graphics g, float cx, float cy, float r, float baseOffset, float peak1X, float peak2X, Color fillCol, Color rimCol)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddBezier(
                    cx - r * 1.1f, cy + r * (baseOffset + 0.32f),
                    cx + r * (peak1X - 0.16f), cy + r * (baseOffset - 0.26f),
                    cx + r * (peak1X + 0.22f), cy + r * (baseOffset + 0.18f),
                    cx + r * peak2X, cy + r * (baseOffset - 0.12f));
                gp.AddBezier(
                    cx + r * peak2X, cy + r * (baseOffset - 0.12f),
                    cx + r * (peak2X + 0.28f), cy + r * (baseOffset - 0.24f),
                    cx + r * 0.75f, cy + r * (baseOffset + 0.16f),
                    cx + r * 1.1f, cy + r * (baseOffset + 0.28f));
                gp.AddLine(cx + r * 1.1f, cy + r * 1.1f, cx - r * 1.1f, cy + r * 1.1f);
                gp.CloseFigure();

                using (SolidBrush br = new SolidBrush(fillCol))
                    g.FillPath(br, gp);
                if (!rimCol.IsEmpty)
                {
                    using (Pen rp = new Pen(Color.FromArgb(145, rimCol.R, rimCol.G, rimCol.B), Math.Max(0.85f, r * 0.013f))) // plugin-lint: allow-canvas-color
                        g.DrawPath(rp, gp);
                }
            }
        }

        /// <summary>
        /// Editorial Luxury / Beauty / Fragrance Hero (Aesop / Byredo / Diptyque):
        /// Museum-grade architectural arch frame + clean minimalist apothecary monograph / single fine line crest.
        /// ZERO childish stick-figure leaves!
        /// </summary>
        private static void DrawBotanicalArchHero(Graphics g, RectangleF stage, ResolvedDesignSystem sys)
        {
            float archH = stage.Height * 0.88f;
            float archW = Math.Min(stage.Width * 0.84f, archH * 0.86f);
            if (archW < 18f || archH < 24f)
                return;

            float ax = stage.X + (stage.Width - archW) * 0.5f;
            float ay = stage.Y + (stage.Height - archH) * 0.5f;
            RectangleF archRect = new RectangleF(ax, ay, archW, archH);

            // Subtle blind-deboss tonal parchment field inside museum arch + razor 0.5pt outer hairline
            using (GraphicsPath outerArch = CreateArchPath(archRect))
            using (GraphicsPath innerArch = CreateArchPath(new RectangleF(ax + archW * 0.05f, ay + archW * 0.05f, archW * 0.90f, archH - archW * 0.10f)))
            {
                Color tint = sys.IsDarkGround
                    ? Color.FromArgb(18, 255, 255, 255) // plugin-lint: allow-canvas-color
                    : BlendColors(sys.Ground, sys.BandSurface, 0.55f);
                using (SolidBrush fill = new SolidBrush(tint))
                    g.FillPath(fill, outerArch);

                using (Pen pOut = new Pen(Color.FromArgb(140, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.8f, archW * 0.0055f))) // plugin-lint: allow-canvas-color
                using (Pen pIn = new Pen(Color.FromArgb(75, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.65f, archW * 0.0035f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawPath(pOut, outerArch);
                    g.DrawPath(pIn, innerArch);
                }

                // Refined concentric oval botanical medallion + minimalist symmetrical geometric almond crest (Diptyque / 观夏 elegance)
                float cx = archRect.X + archRect.Width * 0.5f;
                float cy = archRect.Y + archRect.Height * 0.52f;
                float rx = archW * 0.28f;
                float ry = archH * 0.24f;
                using (Pen ovalPen = new Pen(Color.FromArgb(150, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, archW * 0.006f))) // plugin-lint: allow-canvas-color
                using (Pen fineInk = new Pen(Color.FromArgb(175, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.95f, archW * 0.007f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawEllipse(ovalPen, cx - rx, cy - ry, rx * 2f, ry * 2f);
                    g.DrawEllipse(ovalPen, cx - rx * 1.14f, cy - ry * 1.12f, rx * 2.28f, ry * 2.24f);

                    // Clean symmetrical botanical droplet-leaf emblem (2 pure cubic arcs + single crisp vertical axis)
                    float lx = rx * 0.42f;
                    float ly = ry * 0.58f;
                    using (GraphicsPath leaf = new GraphicsPath())
                    {
                        leaf.AddBezier(cx, cy + ly, cx - lx * 1.25f, cy + ly * 0.18f, cx - lx * 0.95f, cy - ly * 0.55f, cx, cy - ly);
                        leaf.AddBezier(cx, cy - ly, cx + lx * 0.95f, cy - ly * 0.55f, cx + lx * 1.25f, cy + ly * 0.18f, cx, cy + ly);
                        leaf.CloseFigure();
                        using (SolidBrush lf = new SolidBrush(Color.FromArgb(30, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                            g.FillPath(lf, leaf);
                        g.DrawPath(fineInk, leaf);
                    }
                    g.DrawLine(fineInk, cx, cy + ly * 1.08f, cx, cy - ly * 0.65f);
                }
            }
        }

        /// <summary>
        /// Pentagram / Onyx Specialty Coffee / Swiss Poster Architectural Color-Block Hero:
        /// Clean full-bleed asymmetric tonal split + razor hairlines + oversized typographic crop (ZERO childish MS-Paint red tombstones or floating blue circles!).
        /// </summary>
        private static void DrawBauhausPopHero(Graphics g, RectangleF stage, ResolvedDesignSystem sys, string badgeText)
        {
            if (stage.Width < 20f || stage.Height < 20f)
                return;

            GraphicsState st = g.Save();
            g.SetClip(stage, CombineMode.Intersect);

            // Clean architectural 62/38 vertical split in refined clay/terracotta tone + subtle cropped geometric arc
            float splitX = stage.X + stage.Width * 0.62f;
            using (SolidBrush bandBr = new SolidBrush(sys.BandSurface))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (Pen hairPen = new Pen(sys.Hairline, 0.9f))
            {
                g.FillRectangle(bandBr, stage.X, stage.Y, splitX - stage.X, stage.Height);
                g.FillRectangle(accBr, splitX, stage.Y, stage.Right - splitX, stage.Height * 0.18f);

                // Architectural cropped quarter-arc watermark bleeding softly off bottom-left
                float arcD = Math.Min(stage.Width, stage.Height) * 1.25f;
                using (Pen arcPen = new Pen(Color.FromArgb(36, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(1.0f, stage.Width * 0.005f))) // plugin-lint: allow-canvas-color
                    g.DrawEllipse(arcPen, stage.X - arcD * 0.35f, stage.Bottom - arcD * 0.62f, arcD, arcD);

                g.DrawLine(hairPen, splitX, stage.Y, splitX, stage.Bottom);
                g.DrawLine(hairPen, stage.X, stage.Y, stage.Right, stage.Y);
                g.DrawLine(hairPen, stage.X, stage.Bottom - 0.5f, stage.Right, stage.Bottom - 0.5f);

                // Clean origin/lot code tucked inside upper-right accent block
                string stamp = string.IsNullOrWhiteSpace(badgeText) ? "LOT 01" : badgeText.Trim().ToUpperInvariant();
                if (stamp.Length > 10) stamp = stamp.Substring(0, 10);
                float fPx = ClampF(stage.Height * 0.075f, 8.0f, 14.0f);
                using (Font f = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(sys.OnAccent))
                {
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(stamp, f, fg, new RectangleF(splitX + 4f, stage.Y + 2f, Math.Max(8f, stage.Right - splitX - 8f), stage.Height * 0.18f - 4f), csf);
                }
            }

            g.Restore(st);
        }

        // ==================== 12 Unified 1.5px Geometric Feature Micro-Icons (#115) ====================

        public static readonly string[] AllFeatureIconKeys = new string[]
        {
            "anc_wave", "weight_feather", "bolt_speed", "battery", "wireless_bt", "sensor_target",
            "waterproof", "usbc_port", "eco_leaf", "origin_pin", "shield_safe", "gift_box"
        };

        /// <summary>
        /// Matches selling point / spec text to one of 12 standardized 1.5px geometric retail micro-icons,
        /// returning "" when unmatched so the caller uses a refined minimalist hairline dash (never forcing a wrong icon).
        /// </summary>
        public static string MatchFeatureIconKey(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "";
            string s = text.Trim();

            if (ContainsAny(s, "降噪", "anc", "音质", "hi-res", "声学", "空间音频", "ldac", "杜比", "低音", "声场", "频响", "db", "audio", "acoustic", "动圈"))
                return "anc_wave";
            if (ContainsAny(s, "轻量", "超轻", "羽量", "克", "重量", "无感", "人体工学", "light", "feather", "weight") || Regex.IsMatch(s, "\\b\\d+(?:\\.\\d+)?\\s*g\\b", RegexOptions.IgnoreCase))
                return "weight_feather";
            if (ContainsAny(s, "快充", "闪充", "8k", "4k", "1000hz", "khz", "低延迟", "极速", "ms", "gan", "氮化镓", "pd3", "功率", "speed", "fast", "charge", "latency") || Regex.IsMatch(s, "\\b\\d+\\s*w\\b", RegexOptions.IgnoreCase))
                return "bolt_speed";
            if (ContainsAny(s, "续航", "小时", "mah", "电池", "待机", "battery", "hours") || Regex.IsMatch(s, "\\b\\d+\\s*h\\b", RegexOptions.IgnoreCase))
                return "battery";
            if (ContainsAny(s, "蓝牙", "三模", "2.4g", "无线", "双模", "多设备", "wi-fi", "nfc", "bluetooth", "wireless", "tri-mode", "bt "))
                return "wireless_bt";
            if (ContainsAny(s, "传感器", "dpi", "paw", "3950", "3395", "光学", "微动", "芯片", "定位", "精度", "追踪", "sensor", "optical", "ips", "gps"))
                return "sensor_target";
            if (ContainsAny(s, "防水", "ipx", "ip6", "ip5", "atm", "防尘", "防汗", "防泼溅", "waterproof", "water"))
                return "waterproof";
            if (ContainsAny(s, "usb-c", "type-c", "接口", "雷电", "thunderbolt", "多口", "双口", "编织线", "hdmi", "usb", "cable"))
                return "usbc_port";
            if (ContainsAny(s, "天然", "植萃", "植物", "环保", "有机", "fsc", "可降解", "可回收", "可持续", "棉质", "再生", "纯素", "草本", "生态", "eco", "organic", "botanical", "recycled", "natural"))
                return "eco_leaf";
            if (ContainsAny(s, "产地", "手冲", "烘焙", "庄园", "海拔", "冷萃", "单品", "风味", "埃塞", "原生种", "明前", "高山", "origin", "roast", "altitude", "brew"))
                return "origin_pin";
            if (ContainsAny(s, "质保", "保修", "敏感肌", "零添加", "认证", "安全", "温控", "过充保护", "无香精", "无酒精", "医研", "低敏", "warranty", "safe", "certified", "防护"))
                return "shield_safe";
            if (ContainsAny(s, "礼盒", "六味", "限量", "收藏", "套装", "伴手礼", "甄选", "联名", "礼赠", "典藏", "gift", "edition", "limited"))
                return "gift_box";

            return "";
        }

        /// <summary>
        /// Renders a standardized 1.5px-stroke geometric retail feature micro-icon on a 16x16 normalized grid.
        /// Bare monochrome vector (zero colored circles behind icons).
        /// </summary>
        public static void DrawFeatureMicroIcon(Graphics g, string iconKey, RectangleF bounds, Color strokeColor)
        {
            if (g == null || bounds.Width < 4f || bounds.Height < 4f)
                return;

            float side = Math.Min(bounds.Width, bounds.Height);
            float scale = side / 16.0f;
            float ox = bounds.X + (bounds.Width - side) * 0.5f;
            float oy = bounds.Y + (bounds.Height - side) * 0.5f;
            float penW = Math.Max(1.25f, 1.50f); // exact 1.5px stroke at 16px viewbox

            GraphicsState st = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(ox, oy);
                g.ScaleTransform(scale, scale);

                using (Pen p = new Pen(strokeColor, penW))
                using (SolidBrush dotBr = new SolidBrush(strokeColor))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;

                    switch (iconKey)
                    {
                        case "anc_wave":
                            g.DrawLine(p, 2.0f, 6.0f, 2.0f, 10.0f);
                            g.DrawLine(p, 5.0f, 3.5f, 5.0f, 12.5f);
                            g.DrawLine(p, 8.0f, 1.5f, 8.0f, 14.5f);
                            g.DrawLine(p, 11.0f, 4.0f, 11.0f, 12.0f);
                            g.DrawLine(p, 14.0f, 6.5f, 14.0f, 9.5f);
                            break;

                        case "weight_feather":
                            // Precision industrial equal-arm balance scale & ultralight geometric fulcrum (ZERO leaf resemblance!)
                            g.DrawLine(p, 2.2f, 5.2f, 13.8f, 5.2f);
                            g.DrawLine(p, 8.0f, 2.2f, 8.0f, 13.6f);
                            g.DrawLine(p, 4.4f, 13.6f, 11.6f, 13.6f);
                            g.DrawLine(p, 3.0f, 5.2f, 1.6f, 9.6f);
                            g.DrawLine(p, 3.0f, 5.2f, 4.4f, 9.6f);
                            g.DrawLine(p, 1.4f, 9.6f, 4.6f, 9.6f);
                            g.DrawLine(p, 13.0f, 5.2f, 11.6f, 9.6f);
                            g.DrawLine(p, 13.0f, 5.2f, 14.4f, 9.6f);
                            g.DrawLine(p, 11.4f, 9.6f, 14.6f, 9.6f);
                            g.FillEllipse(dotBr, 7.0f, 4.2f, 2.0f, 2.0f);
                            break;

                        case "bolt_speed":
                            g.DrawPolygon(p, new PointF[]
                            {
                                new PointF(9.5f, 1.5f), new PointF(3.5f, 9.0f), new PointF(8.0f, 9.0f),
                                new PointF(6.5f, 14.5f), new PointF(12.5f, 7.0f), new PointF(8.0f, 7.0f)
                            });
                            break;

                        case "battery":
                            DrawRoundedRect(g, p, new RectangleF(1.5f, 4.5f, 11.0f, 7.0f), 1.5f);
                            g.DrawLine(p, 14.2f, 6.6f, 14.2f, 9.4f);
                            g.DrawLine(p, 4.8f, 6.6f, 4.8f, 9.4f);
                            g.DrawLine(p, 7.8f, 6.6f, 7.8f, 9.4f);
                            break;

                        case "wireless_bt":
                            g.FillEllipse(dotBr, 7.0f, 11.6f, 2.0f, 2.0f);
                            g.DrawArc(p, 4.5f, 9.0f, 7.0f, 7.0f, 225f, 90f);
                            g.DrawArc(p, 2.0f, 6.5f, 12.0f, 12.0f, 225f, 90f);
                            g.DrawArc(p, -0.5f, 4.0f, 17.0f, 17.0f, 232f, 76f);
                            break;

                        case "sensor_target":
                            g.DrawEllipse(p, 2.8f, 2.8f, 10.4f, 10.4f);
                            g.FillEllipse(dotBr, 6.8f, 6.8f, 2.4f, 2.4f);
                            g.DrawLine(p, 8.0f, 0.8f, 8.0f, 2.8f);
                            g.DrawLine(p, 8.0f, 13.2f, 8.0f, 15.2f);
                            g.DrawLine(p, 0.8f, 8.0f, 2.8f, 8.0f);
                            g.DrawLine(p, 13.2f, 8.0f, 15.2f, 8.0f);
                            break;

                        case "waterproof":
                            using (GraphicsPath drop = new GraphicsPath())
                            {
                                drop.AddBezier(8.0f, 1.5f, 4.0f, 6.4f, 3.6f, 9.2f, 3.8f, 10.4f);
                                drop.AddArc(3.7f, 6.0f, 8.6f, 8.6f, 180f, -180f);
                                drop.AddBezier(12.2f, 10.4f, 12.4f, 9.2f, 12.0f, 6.4f, 8.0f, 1.5f);
                                g.DrawPath(p, drop);
                            }
                            break;

                        case "usbc_port":
                            DrawRoundedRect(g, p, new RectangleF(1.5f, 5.0f, 13.0f, 6.0f), 3.0f);
                            g.DrawLine(p, 4.6f, 8.0f, 11.4f, 8.0f);
                            break;

                        case "eco_leaf":
                            using (GraphicsPath leaf = new GraphicsPath())
                            {
                                leaf.AddBezier(3.0f, 13.0f, 3.2f, 6.2f, 6.8f, 3.2f, 13.0f, 3.0f);
                                leaf.AddBezier(13.0f, 3.0f, 12.8f, 9.2f, 9.4f, 12.8f, 3.0f, 13.0f);
                                g.DrawPath(p, leaf);
                            }
                            g.DrawLine(p, 3.0f, 13.0f, 10.2f, 5.8f);
                            break;

                        case "origin_pin":
                            using (GraphicsPath pin = new GraphicsPath())
                            {
                                pin.AddArc(3.6f, 1.8f, 8.8f, 8.8f, 160f, 220f);
                                pin.AddLine(12.0f, 8.0f, 8.0f, 14.5f);
                                pin.AddLine(8.0f, 14.5f, 4.0f, 8.0f);
                                g.DrawPath(p, pin);
                            }
                            g.DrawEllipse(p, 6.4f, 4.6f, 3.2f, 3.2f);
                            break;

                        case "shield_safe":
                            using (GraphicsPath sh = new GraphicsPath())
                            {
                                sh.AddLine(3.0f, 3.6f, 8.0f, 2.0f);
                                sh.AddLine(8.0f, 2.0f, 13.0f, 3.6f);
                                sh.AddLine(13.0f, 3.6f, 13.0f, 8.2f);
                                sh.AddBezier(13.0f, 8.2f, 12.6f, 11.4f, 10.2f, 13.2f, 8.0f, 14.4f);
                                sh.AddBezier(8.0f, 14.4f, 5.8f, 13.2f, 3.4f, 11.4f, 3.0f, 8.2f);
                                sh.CloseFigure();
                                g.DrawPath(p, sh);
                            }
                            g.DrawLine(p, 5.6f, 8.2f, 7.4f, 10.0f);
                            g.DrawLine(p, 7.4f, 10.0f, 10.6f, 6.4f);
                            break;

                        case "gift_box":
                            g.DrawRectangle(p, 2.6f, 6.6f, 10.8f, 7.4f);
                            g.DrawRectangle(p, 1.8f, 4.2f, 12.4f, 2.4f);
                            g.DrawLine(p, 8.0f, 4.2f, 8.0f, 14.0f);
                            g.DrawArc(p, 4.5f, 1.6f, 3.5f, 2.8f, 180f, 220f);
                            g.DrawArc(p, 8.0f, 1.6f, 3.5f, 2.8f, 140f, 220f);
                            break;

                        default:
                            // Unmatched fallback: clean horizontal hairline dash
                            g.DrawLine(p, 4.0f, 8.0f, 12.0f, 8.0f);
                            break;
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        // ==================== SI Unit & Packaging Copy Sanitizer (#116) ====================

        private static readonly Regex SiDbRegex = new Regex("(?<![A-Za-z0-9])(\\d+(?:\\.\\d+)?)\\s*db(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiKhzRegex = new Regex("(?<![A-Za-z0-9])(\\d+(?:\\.\\d+)?)\\s*khz(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiHzRegex = new Regex("(?<![A-Za-z0-9])(\\d+(?:\\.\\d+)?)\\s*hz(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiGramRegex = new Regex("(?<![A-Za-z0-9])(\\d+(?:\\.\\d+)?)\\s*g(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiMlRegex = new Regex("(?<![A-Za-z0-9])(\\d+(?:\\.\\d+)?)\\s*ml(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiMeterRegex = new Regex("(?<![A-Za-z0-9])(\\d{3,5})\\s*m(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiHourRegex = new Regex("(?<![A-Za-z0-9])(\\d+(?:\\.\\d+)?)\\s*(?:h|hr|hrs)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiWattRegex = new Regex("(?<![A-Za-z0-9])(\\d+(?:\\.\\d+)?)\\s*w(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiMahRegex = new Regex("(?<![A-Za-z0-9])(\\d+)\\s*mah(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex SiPackCountRegex = new Regex("(\\d+(?:\\.\\d+)?)\\s*[gG]\\s*[*xX×]\\s*(\\d+)", RegexOptions.Compiled);
        private static readonly Regex ProgrammerSlashRegex = new Regex("\\s*(?://|::|>>)\\s*", RegexOptions.Compiled);
        private static readonly Regex CjkLatinGap1 = new Regex("([\\u4E00-\\u9FFF])([A-Za-z0-9])", RegexOptions.Compiled);
        private static readonly Regex CjkLatinGap2 = new Regex("([A-Za-z0-9%])([\\u4E00-\\u9FFF])", RegexOptions.Compiled);

        /// <summary>
        /// Enforces editorial SI unit casing (48 dB, 49 g, 8 kHz, 60 g × 6, 50 mL, 38 h, 100 W, 8000 mAh, 2100 m),
        /// strips programmer slashes (//, ::, >>), and inserts optical CJK-Latin breathing space.
        /// </summary>
        public static string SanitizePackagingCopy(string raw, bool applyTypographyRules)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "";
            string s = raw.Trim();
            if (!applyTypographyRules)
                return s;

            s = ProgrammerSlashRegex.Replace(s, "  ");
            s = SiPackCountRegex.Replace(s, "$1\u00A0g × $2");
            s = SiDbRegex.Replace(s, "$1\u00A0dB");
            s = SiKhzRegex.Replace(s, "$1\u00A0kHz");
            s = SiHzRegex.Replace(s, "$1\u00A0Hz");
            s = SiMahRegex.Replace(s, "$1\u00A0mAh");
            s = SiMlRegex.Replace(s, "$1\u00A0mL");
            s = SiWattRegex.Replace(s, "$1\u00A0W");
            s = SiHourRegex.Replace(s, "$1\u00A0h");
            s = SiGramRegex.Replace(s, "$1\u00A0g");
            s = SiMeterRegex.Replace(s, "$1\u00A0m");
            s = Regex.Replace(s, "(?<![A-Za-z])hi-?res(?![A-Za-z])", "Hi-Res", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, "(?<![A-Za-z])usb-?c(?![A-Za-z])", "USB-C", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, "(?<![A-Za-z])bluetooth(?![A-Za-z])", "Bluetooth", RegexOptions.IgnoreCase);
            s = CjkLatinGap1.Replace(s, "$1 $2");
            s = CjkLatinGap2.Replace(s, "$1 $2");
            s = Regex.Replace(s, " {2,}", " ");
            return s.Trim();
        }

        private static void DrawEditorialCrestHero(Graphics g, RectangleF stage, ResolvedDesignSystem sys)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.5f;
            float r = Math.Min(stage.Width, stage.Height) * 0.42f;
            if (r < 12f) return;

            using (Pen pOut = new Pen(sys.Accent, Math.Max(1.2f, r * 0.024f)))
            using (Pen pIn = new Pen(Color.FromArgb(100, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.8f, r * 0.012f))) // plugin-lint: allow-canvas-color
            {
                g.DrawEllipse(pOut, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(pIn, cx - r * 0.82f, cy - r * 0.82f, r * 1.64f, r * 1.64f);
                g.DrawLine(pIn, cx - r * 1.2f, cy, cx - r * 0.82f, cy);
                g.DrawLine(pIn, cx + r * 0.82f, cy, cx + r * 1.2f, cy);
            }
        }

        // ==================== Coordinated Sub-Box Emblems (6 Lunar Phases / Tea / Beauty / Bauhaus / Tech) ====================

        public static void DrawSubBoxEmblem(
            Graphics g,
            RectangleF stage,
            ResolvedDesignSystem sys,
            SubBoxStoryItem story)
        {
            if (g == null || stage.Width < 12f || stage.Height < 12f || sys == null || story == null || !sys.EnableGraphicsIcons)
                return;

            string variant = story.MotifVariant ?? "lunar_1";
            if (variant.StartsWith("lunar_", StringComparison.OrdinalIgnoreCase))
            {
                DrawSubBoxLunarMedallion(g, stage, sys, story.Index, story.InvertMedallion);
            }
            else if (variant.StartsWith("mountain_", StringComparison.OrdinalIgnoreCase))
            {
                DrawSubBoxMountainMedallion(g, stage, sys, story.Index, story.InvertMedallion);
            }
            else if (variant.StartsWith("botanical_", StringComparison.OrdinalIgnoreCase))
            {
                DrawSubBoxBotanicalEmblem(g, stage, sys, story.Index, story.InvertMedallion);
            }
            else if (variant.StartsWith("bauhaus_", StringComparison.OrdinalIgnoreCase))
            {
                DrawSubBoxBauhausTile(g, stage, sys, story.Index);
            }
            else
            {
                DrawSubBoxTechBadge(g, stage, sys, story);
            }
        }

        /// <summary>
        /// Draws one of 6 mathematically crisp, progressive Mid-Autumn lunar phases inside a gold-rimmed collector medallion.
        /// Alternates deep indigo (#1B2A41) and luminous warm paper medallions in checkerboard cadence across 2x3 sub-boxes.
        /// </summary>
        private static void DrawSubBoxLunarMedallion(
            Graphics g,
            RectangleF stage,
            ResolvedDesignSystem sys,
            int index1Based,
            bool darkMedallion)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.5f;
            float r = Math.Min(stage.Width, stage.Height) * 0.445f;
            if (r < 8f)
                return;

            int phase = ((index1Based - 1) % 6) + 1;

            // Outer delicate gold orbital ring + 4 micro-compass ticks
            float orbR = r * 1.13f;
            using (Pen orbPen = new Pen(Color.FromArgb(140, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.75f, r * 0.022f))) // plugin-lint: allow-canvas-color
            {
                g.DrawEllipse(orbPen, cx - orbR, cy - orbR, orbR * 2f, orbR * 2f);
                float tk = Math.Max(2.0f, r * 0.085f);
                g.DrawLine(orbPen, cx, cy - orbR - tk, cx, cy - orbR);
                g.DrawLine(orbPen, cx, cy + orbR, cx, cy + orbR + tk);
                g.DrawLine(orbPen, cx - orbR - tk, cy, cx - orbR, cy);
                g.DrawLine(orbPen, cx + orbR, cy, cx + orbR + tk, cy);
            }

            RectangleF medRect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
            Color medBgFlat = darkMedallion
                ? sys.Secondary
                : sys.Ground;

            Color moonLightFlat = darkMedallion
                ? BlendColors(sys.Accent, sys.AccentHighlight, 0.45f)
                : sys.Secondary;
            Color moonShadow = darkMedallion
                ? AdjustBrightness(sys.Secondary, 0.72f)
                : BlendColors(sys.Ground, sys.Accent, 0.08f);

            using (GraphicsPath medClip = new GraphicsPath())
            {
                medClip.AddEllipse(medRect);
                using (SolidBrush medFill = new SolidBrush(medBgFlat))
                    g.FillPath(medFill, medClip);

                GraphicsState st = g.Save();
                g.SetClip(medClip, CombineMode.Intersect);

                // Inner celestial moon circle (generous 66% radius inside medallion)
                float mr = r * 0.66f;
                RectangleF mRect = new RectangleF(cx - mr, cy - mr, mr * 2f, mr * 2f);

                using (GraphicsPath mClip = new GraphicsPath())
                {
                    mClip.AddEllipse(mRect);
                    using (SolidBrush mLight = new SolidBrush(moonLightFlat))
                    using (SolidBrush mDark = new SolidBrush(moonShadow))
                    using (Pen mOutline = new Pen(darkMedallion ? sys.AccentHighlight : sys.Accent, Math.Max(0.85f, r * 0.028f)))
                    {
                        if (phase == 1)
                        {
                            // 01 Waxing Crescent (初弦)
                            g.FillPath(mLight, mClip);
                            g.FillEllipse(mDark, cx - mr * 1.42f, cy - mr * 1.05f, mr * 2.10f, mr * 2.10f);
                            g.DrawEllipse(mOutline, mRect);
                            DrawFourPointStar(g, cx - mr * 0.42f, cy - mr * 0.22f, Math.Max(1.6f, r * 0.09f), darkMedallion ? sys.AccentHighlight : sys.Accent);
                        }
                        else if (phase == 2)
                        {
                            // 02 First Quarter (上弦 - crisp right half)
                            g.FillPath(mDark, mClip);
                            GraphicsState halfSt = g.Save();
                            g.SetClip(mClip, CombineMode.Intersect);
                            g.FillRectangle(mLight, cx, cy - mr - 1f, mr + 2f, mr * 2f + 2f);
                            g.Restore(halfSt);
                            g.DrawLine(mOutline, cx, cy - mr, cx, cy + mr);
                            g.DrawEllipse(mOutline, mRect);
                        }
                        else if (phase == 3)
                        {
                            // 03 Waxing Gibbous (盈凸 - 75% right illuminated)
                            g.FillPath(mDark, mClip);
                            GraphicsState gibSt = g.Save();
                            g.SetClip(mClip, CombineMode.Intersect);
                            g.FillRectangle(mLight, cx, cy - mr - 1f, mr + 2f, mr * 2f + 2f);
                            g.FillEllipse(mLight, cx - mr * 0.52f, cy - mr, mr * 1.04f, mr * 2f);
                            g.Restore(gibSt);
                            g.DrawEllipse(mOutline, mRect);
                        }
                        else if (phase == 4)
                        {
                            // 04 Full Reunion Moon (望月 - radiant full disc + concentric halo + star sparkles!)
                            g.FillPath(mLight, mClip);
                            using (Pen halo = new Pen(Color.FromArgb(145, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, r * 0.025f))) // plugin-lint: allow-canvas-color
                            {
                                float hr = mr * 1.24f;
                                g.DrawEllipse(halo, cx - hr, cy - hr, hr * 2f, hr * 2f);
                            }
                            g.DrawEllipse(mOutline, mRect);
                            // Subtle tiny twin wave line across bottom of full moon
                            using (Pen wave = new Pen(darkMedallion ? sys.Secondary : sys.AccentHighlight, Math.Max(0.85f, r * 0.028f)))
                                g.DrawBezier(wave, cx - mr * 0.65f, cy + mr * 0.42f, cx - mr * 0.2f, cy + mr * 0.28f, cx + mr * 0.2f, cy + mr * 0.52f, cx + mr * 0.65f, cy + mr * 0.36f);
                        }
                        else if (phase == 5)
                        {
                            // 05 Waning Gibbous (亏凸 - 75% left illuminated)
                            g.FillPath(mDark, mClip);
                            GraphicsState wanSt = g.Save();
                            g.SetClip(mClip, CombineMode.Intersect);
                            g.FillRectangle(mLight, cx - mr - 1f, cy - mr - 1f, mr + 1f, mr * 2f + 2f);
                            g.FillEllipse(mLight, cx - mr * 0.52f, cy - mr, mr * 1.04f, mr * 2f);
                            g.Restore(wanSt);
                            g.DrawEllipse(mOutline, mRect);
                        }
                        else
                        {
                            // 06 Celestial Reunion Ring (同圆 - luminous annular harmony ring + cloud scroll)
                            g.FillPath(mLight, mClip);
                            float ir = mr * 0.64f;
                            g.FillEllipse(mDark, cx - ir, cy - ir, ir * 2f, ir * 2f);
                            g.DrawEllipse(mOutline, mRect);
                            g.DrawEllipse(mOutline, cx - ir, cy - ir, ir * 2f, ir * 2f);
                            DrawFourPointStar(g, cx, cy, Math.Max(2.0f, r * 0.13f), darkMedallion ? sys.AccentHighlight : sys.Accent);
                        }
                    }
                }

                g.Restore(st);
            }

            // Crisp metallic outer medallion rim
            using (Pen medRim = new Pen(sys.Accent, Math.Max(1.2f, r * 0.042f)))
            using (Pen medInner = new Pen(Color.FromArgb(darkMedallion ? 90 : 120, darkMedallion ? sys.AccentHighlight.R : sys.Secondary.R, darkMedallion ? sys.AccentHighlight.G : sys.Secondary.G, darkMedallion ? sys.AccentHighlight.B : sys.Secondary.B), Math.Max(0.65f, r * 0.018f))) // plugin-lint: allow-canvas-color
            {
                g.DrawEllipse(medRim, medRect);
                float ins = Math.Max(2.2f, r * 0.085f);
                g.DrawEllipse(medInner, medRect.X + ins, medRect.Y + ins, medRect.Width - ins * 2f, medRect.Height - ins * 2f);
            }
        }

        private static void DrawSubBoxMountainMedallion(
            Graphics g,
            RectangleF stage,
            ResolvedDesignSystem sys,
            int index1Based,
            bool darkMedallion)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.5f;
            float r = Math.Min(stage.Width, stage.Height) * 0.42f;
            if (r < 8f) return;

            RectangleF medRect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(medRect);
                using (SolidBrush bg = new SolidBrush(darkMedallion ? sys.Secondary : BlendColors(sys.Ground, sys.Accent, 0.10f)))
                    g.FillPath(bg, clip);

                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);

                // Subtle sun shifted progressively left-to-right across 1..6
                float sunOffX = ((index1Based - 1) % 6 - 2.5f) * (r * 0.16f);
                float sr = r * 0.24f;
                using (SolidBrush sun = new SolidBrush(sys.Accent))
                    g.FillEllipse(sun, cx + sunOffX - sr, cy - r * 0.30f - sr, sr * 2f, sr * 2f);

                Color peakCol = darkMedallion ? AdjustBrightness(sys.Secondary, 0.65f) : sys.Secondary;
                DrawMountainLayer(g, cx, cy, r, 0.18f, -0.25f + (index1Based % 3) * 0.12f, 0.30f, peakCol, sys.Accent);

                g.Restore(st);
            }

            using (Pen rim = new Pen(sys.Accent, Math.Max(1.1f, r * 0.04f)))
                g.DrawEllipse(rim, medRect);
        }

        private static void DrawSubBoxBotanicalEmblem(
            Graphics g,
            RectangleF stage,
            ResolvedDesignSystem sys,
            int index1Based,
            bool darkMedallion)
        {
            float h = stage.Height * 0.86f;
            float w = Math.Min(stage.Width * 0.72f, h * 0.80f);
            if (w < 12f || h < 14f) return;
            RectangleF arch = new RectangleF(stage.X + (stage.Width - w) * 0.5f, stage.Y + (stage.Height - h) * 0.5f, w, h);

            using (GraphicsPath gp = CreateArchPath(arch))
            using (SolidBrush fill = new SolidBrush(darkMedallion ? sys.Secondary : BlendColors(sys.Ground, sys.Accent, 0.08f)))
            using (Pen rim = new Pen(sys.Accent, Math.Max(0.95f, w * 0.022f)))
            {
                g.FillPath(fill, gp);
                g.DrawPath(rim, gp);

                float icoSide = Math.Min(w, h) * 0.44f;
                RectangleF icoRect = new RectangleF(
                    arch.X + (arch.Width - icoSide) * 0.5f,
                    arch.Y + (arch.Height - icoSide) * 0.54f,
                    icoSide, icoSide);
                Color ink = darkMedallion ? sys.OnSecondary : sys.InkPrimary;
                if (sys.HeroMotif == HeroMotifKind.EditorialType)
                {
                    float cx = icoRect.X + icoRect.Width * 0.5f;
                    float cy = icoRect.Y + icoRect.Height * 0.5f;
                    float r = icoSide * 0.42f;
                    using (Pen crPen = new Pen(ink, Math.Max(1.0f, icoSide * 0.045f)))
                    using (SolidBrush accDot = new SolidBrush(sys.Accent))
                    {
                        g.DrawEllipse(crPen, cx - r, cy - r, r * 2f, r * 2f);
                        PointF[] dm = new PointF[]
                        {
                            new PointF(cx, cy - r * 0.62f),
                            new PointF(cx + r * 0.62f, cy),
                            new PointF(cx, cy + r * 0.62f),
                            new PointF(cx - r * 0.62f, cy)
                        };
                        g.FillPolygon(accDot, dm);
                    }
                }
                else
                {
                    DrawFeatureMicroIcon(g, "eco_leaf", icoRect, ink);
                }
            }
        }

        private static void DrawSubBoxBauhausTile(Graphics g, RectangleF stage, ResolvedDesignSystem sys, int index1Based)
        {
            float side = Math.Min(stage.Width, stage.Height) * 0.82f;
            if (side < 12f) return;
            RectangleF box = new RectangleF(stage.X + (stage.Width - side) * 0.5f, stage.Y + (stage.Height - side) * 0.5f, side, side);
            int mode = (index1Based - 1) % 6;

            using (SolidBrush secBr = new SolidBrush(sys.Secondary))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (Pen rim = new Pen(sys.InkPrimary, Math.Max(1.0f, side * 0.026f)))
            {
                if (mode == 0)
                {
                    g.FillPie(secBr, box.X, box.Y, side, side, 180f, 180f);
                    g.FillEllipse(accBr, box.X + side * 0.25f, box.Y + side * 0.50f, side * 0.50f, side * 0.50f);
                }
                else if (mode == 1)
                {
                    g.FillRectangle(accBr, box.X, box.Y, side * 0.48f, side);
                    g.FillEllipse(secBr, box.X + side * 0.30f, box.Y + side * 0.16f, side * 0.68f, side * 0.68f);
                }
                else if (mode == 2)
                {
                    g.FillEllipse(inkBr, box);
                    g.FillEllipse(secBr, box.X + side * 0.22f, box.Y + side * 0.22f, side * 0.56f, side * 0.56f);
                }
                else if (mode == 3)
                {
                    PointF[] tri = new PointF[] { new PointF(box.X, box.Bottom), new PointF(box.X + side * 0.5f, box.Y), new PointF(box.Right, box.Bottom) };
                    g.FillPolygon(secBr, tri);
                    g.FillEllipse(accBr, box.X + side * 0.56f, box.Y + side * 0.08f, side * 0.36f, side * 0.36f);
                }
                else if (mode == 4)
                {
                    for (int s = 0; s < 3; s++)
                        g.FillRectangle(s == 1 ? secBr : accBr, box.X, box.Y + s * (side * 0.35f), side, side * 0.24f);
                }
                else
                {
                    using (GraphicsPath arch = CreateArchPath(box))
                        g.FillPath(accBr, arch);
                    g.FillEllipse(secBr, box.X + side * 0.28f, box.Y + side * 0.46f, side * 0.44f, side * 0.44f);
                }
                g.DrawRectangle(rim, box.X, box.Y, box.Width, box.Height);
            }
        }

        private static void DrawSubBoxTechBadge(Graphics g, RectangleF stage, ResolvedDesignSystem sys, SubBoxStoryItem story)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.5f;
            float r = Math.Min(stage.Width, stage.Height) * 0.40f;
            if (r < 8f) return;

            using (Pen ring = new Pen(sys.Accent, Math.Max(1.2f, r * 0.045f)))
            using (Pen dash = new Pen(Color.FromArgb(120, sys.InkMuted.R, sys.InkMuted.G, sys.InkMuted.B), Math.Max(0.8f, r * 0.025f))) // plugin-lint: allow-canvas-color
            using (SolidBrush fill = new SolidBrush(story.InvertMedallion ? sys.Secondary : sys.CardSurface))
            using (SolidBrush fg = new SolidBrush(story.InvertMedallion ? sys.OnSecondary : sys.InkPrimary))
            {
                dash.DashPattern = new float[] { 2.5f, 2.5f };
                g.DrawEllipse(dash, cx - r * 1.14f, cy - r * 1.14f, r * 2.28f, r * 2.28f);
                g.FillEllipse(fill, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(ring, cx - r, cy - r, r * 2f, r * 2f);

                float fPx = ClampF(r * 0.72f, 9f, 22f);
                using (Font f = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                    g.DrawString(story.NumberCode, f, fg, new RectangleF(cx - r, cy - r, r * 2f, r * 2f), csf);
                }
            }
        }

        // ==================== Geometry & Extraction Helpers ====================

        private static void DrawFourPointStar(Graphics g, float cx, float cy, float arm, Color col)
        {
            if (arm < 1.0f) return;
            float waist = arm * 0.26f;
            PointF[] pts = new PointF[]
            {
                new PointF(cx, cy - arm),
                new PointF(cx + waist, cy - waist),
                new PointF(cx + arm, cy),
                new PointF(cx + waist, cy + waist),
                new PointF(cx, cy + arm),
                new PointF(cx - waist, cy + waist),
                new PointF(cx - arm, cy),
                new PointF(cx - waist, cy - waist)
            };
            using (SolidBrush br = new SolidBrush(Color.FromArgb(225, col.R, col.G, col.B))) // plugin-lint: allow-canvas-color
                g.FillPolygon(br, pts);
        }

        private static GraphicsPath CreateArchPath(RectangleF r)
        {
            GraphicsPath gp = new GraphicsPath();
            float w = Math.Max(4f, r.Width);
            float h = Math.Max(4f, r.Height);
            float arcH = Math.Min(w, h * 0.85f);
            gp.AddArc(r.X, r.Y, w, arcH, 180f, 180f);
            gp.AddLine(r.Right, r.Y + arcH * 0.5f, r.Right, r.Bottom);
            gp.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            gp.CloseFigure();
            return gp;
        }

        private static void FillRoundedRect(Graphics g, Brush brush, RectangleF rect, float radius)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath gp = CreateRoundedRectPath(rect, radius))
                g.FillPath(brush, gp);
        }

        private static void DrawRoundedRect(Graphics g, Pen pen, RectangleF rect, float radius)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath gp = CreateRoundedRectPath(rect, radius))
                g.DrawPath(pen, gp);
        }

        private static GraphicsPath CreateRoundedRectPath(RectangleF r, float radius)
        {
            GraphicsPath gp = new GraphicsPath();
            float rad = Math.Max(0f, Math.Min(radius, Math.Min(r.Width, r.Height) * 0.5f));
            if (rad <= 0.2f)
            {
                gp.AddRectangle(r);
                return gp;
            }
            float d = rad * 2f;
            gp.AddArc(r.X, r.Y, d, d, 180f, 90f);
            gp.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            gp.CloseFigure();
            return gp;
        }

        private static List<string> ExtractCustomSubBoxNames(PackagingBrief brief, int maxCount)
        {
            List<string> names = new List<string>();
            if (brief == null)
                return names;

            // 1. Priority 1: Scan SpecSummary / CustomPrompt / SellingPoints for explicit flavor/variant lists
            //    (e.g. "口味：流心奶黄/陈皮豆沙/黑松露莲蓉/低糖白莲/桂花乌龙/抹茶红豆")
            string[] sources = new string[]
            {
                brief.SpecSummary ?? "",
                brief.CustomPrompt ?? "",
                brief.SellingPoints ?? ""
            };
            for (int sIdx = 0; sIdx < sources.Length; sIdx++)
            {
                string src = sources[sIdx];
                if (string.IsNullOrWhiteSpace(src))
                    continue;

                MatchCollection clauseMatches = Regex.Matches(
                    src,
                    "(?:口味|风味|六味|八味|四味|香型|茶品|内含|包含|品项|款式|子盒)[^：:\\r\\n]{0,12}[：:]\\s*([^\\r\\n|｜；;。]{4,180})");
                for (int m = 0; m < clauseMatches.Count; m++)
                {
                    string rawList = clauseMatches[m].Groups[1].Value;
                    List<string> parsed = SplitCleanSubBoxItems(rawList, maxCount);
                    if (parsed.Count >= 3)
                        return parsed;
                }

                // Slash/dunhao flavor sequence without explicit colon label (e.g. "流心奶黄/陈皮豆沙/黑松露莲蓉/低糖白莲")
                MatchCollection seqMatches = Regex.Matches(
                    src,
                    "([\\u4E00-\\u9FFFA-Za-z]{2,8}(?:\\s*[/／、]\\s*[\\u4E00-\\u9FFFA-Za-z]{2,8}){3,})");
                for (int m = 0; m < seqMatches.Count; m++)
                {
                    List<string> parsed = SplitCleanSubBoxItems(seqMatches[m].Groups[1].Value, maxCount);
                    if (parsed.Count >= 3)
                        return parsed;
                }
            }

            // 2. Priority 2: Scan CustomPrompt & SpecSummary for numbered sub-box labels like "01 流心奶黄" or "1. 莲蓉"
            string combinedPrompt = ((brief.CustomPrompt ?? "") + "\n" + (brief.SpecSummary ?? "")).Trim();
            if (!string.IsNullOrWhiteSpace(combinedPrompt))
            {
                MatchCollection mc = Regex.Matches(combinedPrompt, "(?:^|[，,；;、\\s])0?([1-9]|1[0-2])[\\.、:\\s-]+([^，,；;。\\r\\n]{2,10})");
                if (mc.Count >= 3)
                {
                    names.Clear();
                    for (int i = 0; i < mc.Count && names.Count < maxCount; i++)
                    {
                        string val;
                        if (TryCleanSubBoxItem(mc[i].Groups[2].Value, out val))
                            names.Add(val);
                    }
                    if (names.Count >= 3)
                        return names;
                    names.Clear();
                }
            }

            // 3. Priority 3: Short SellingPoints lines ONLY when they look like distinct flavor/SKU names
            //    (strictly reject whole-box marketing/spec lines like "单枚独立 60g 手作烘焙" or "六子盒一味一色月相典藏")
            List<string> lines = brief.GetSellingPointLines();
            if (lines.Count >= 3)
            {
                List<string> cleanLines = new List<string>();
                for (int i = 0; i < lines.Count && cleanLines.Count < maxCount; i++)
                {
                    string val;
                    if (TryCleanSubBoxItem(lines[i], out val))
                        cleanLines.Add(val);
                }
                if (cleanLines.Count >= 3)
                    return cleanLines;
            }

            return names;
        }

        private static List<string> SplitCleanSubBoxItems(string rawList, int maxCount)
        {
            List<string> items = new List<string>();
            if (string.IsNullOrWhiteSpace(rawList))
                return items;

            string[] parts = rawList.Split(new char[] { '/', '／', '、', '，', ',', '·', '+', '＋' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length && items.Count < maxCount; i++)
            {
                string cleaned;
                if (TryCleanSubBoxItem(parts[i], out cleaned))
                {
                    bool dup = false;
                    for (int k = 0; k < items.Count; k++)
                    {
                        if (string.Equals(items[k], cleaned, StringComparison.OrdinalIgnoreCase))
                        {
                            dup = true;
                            break;
                        }
                    }
                    if (!dup)
                        items.Add(cleaned);
                }
            }
            return items;
        }

        private static bool TryCleanSubBoxItem(string raw, out string cleaned)
        {
            cleaned = "";
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            string s = Regex.Replace(raw.Trim(), "^(?:0?[1-9]|1[0-2])[\\.、:\\s-]+", "").Trim();
            s = s.Trim('"', '\'', '“', '”', '「', '」', '《', '》', '（', '(', '）', ')');
            // Strip parenthetical quantity notes like "(60g)"
            s = Regex.Replace(s, "[（(][^）)]{1,16}[）)]", "").Trim();
            if (s.Length < 2 || s.Length > 10)
                return false;

            // Reject strings containing spec measurements like "60g", "30mL", "100%"
            if (Regex.IsMatch(s, "\\d+\\s*(?:g|kg|mg|ml|l|克|毫升|枚|颗|袋|包|%|℃)", RegexOptions.IgnoreCase))
                return false;

            // Reject whole-box boilerplate marketing/process phrases
            string[] boilerplate = new string[]
            {
                "单枚", "独立", "手作", "礼盒", "子盒", "一味一色", "古法", "慢火", "典藏",
                "保质期", "净含量", "执行标准", "产地", "工艺", "烘焙", "包装", "熬馅",
                "送礼", "定制", "礼赠", "月相", "纯手工", "零添加", "冷压", "降噪", "续航"
            };
            for (int i = 0; i < boilerplate.Length; i++)
            {
                if (s.IndexOf(boilerplate[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
            }

            cleaned = s;
            return true;
        }

        private static string ResolveHeroSealText(PackagingBrief brief, ProductCategoryPreset cat, string combinedText, HeroMotifKind motif)
        {
            if (motif != HeroMotifKind.CelestialMoon && motif != HeroMotifKind.InkMountain)
                return "";

            string brand = brief != null ? (brief.BrandName ?? "").Trim() : "";
            string cjkBrand = ExtractFirstCjkChars(brand, 2);
            if (cjkBrand.Length >= 2)
                return cjkBrand;

            if (ContainsAny(combinedText, "月叙")) return "月叙";
            if (ContainsAny(combinedText, "中秋", "月饼")) return "中秋";
            if (ContainsAny(combinedText, "茶", "龙井", "普洱")) return "茗茶";
            if (cjkBrand.Length == 1) return cjkBrand;
            return "雅礼";
        }

        private static string ExtractFirstCjkChars(string raw, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < raw.Length && sb.Length < maxLen; i++)
            {
                char ch = raw[i];
                if (ch >= 0x4E00 && ch <= 0x9FFF)
                    sb.Append(ch);
            }
            return sb.ToString();
        }

        private static readonly Regex PerPieceWeightRegex = new Regex("(\\d+(?:\\.\\d+)?\\s*(?:g|G|mg|ml|mL|ML|克|毫升))\\s*[×xX*]\\s*\\d+", RegexOptions.Compiled);
        private static readonly Regex SingleUnitKeywordWeightRegex = new Regex("(?:单枚|每枚|单盒|每盒|单罐|每罐|单袋|每袋|单包|每包|单支|每支|单颗|每颗)[：:\\s]*(\\d+(?:\\.\\d+)?\\s*(?:g|G|mg|ml|mL|ML|克|毫升))", RegexOptions.Compiled);

        private static string ExtractSubBoxUnitSpec(string prompt, string specSummary, HeroMotifKind motif, bool applyTypography)
        {
            string combined = (specSummary ?? "") + " " + (prompt ?? "");

            // 1. Prefer explicit per-piece multiplier syntax (e.g. "360 g（60 g × 6 枚）" -> "60 g", NEVER total "360 g"!)
            Match mp = PerPieceWeightRegex.Match(combined);
            if (mp.Success)
            {
                string unitRaw = mp.Groups[1].Value.Trim();
                return applyTypography ? SanitizePackagingCopy(unitRaw, true) : unitRaw.Replace(" ", "");
            }

            // 2. Prefer explicit single-item phrasing (e.g. "单枚 60g" / "每罐 50g")
            Match ms = SingleUnitKeywordWeightRegex.Match(combined);
            if (ms.Success)
            {
                string unitRaw = ms.Groups[1].Value.Trim();
                return applyTypography ? SanitizePackagingCopy(unitRaw, true) : unitRaw.Replace(" ", "");
            }

            // 3. CelestialMoon gift boxes default to classic 60 g/piece rather than accidentally grabbing total box weight
            if (motif == HeroMotifKind.CelestialMoon)
                return applyTypography ? "60\u00A0g" : "60g";

            // 4. Fallback for single-spec products
            Match m = WeightSpecRegex.Match(combined);
            if (m.Success)
            {
                string raw = m.Groups[1].Value.Trim();
                return applyTypography ? SanitizePackagingCopy(raw, true) : raw.Replace(" ", "");
            }
            return "";
        }

        private static void SplitBilingualTitle(string raw, out string primary, out string secondary)
        {
            primary = raw ?? "";
            secondary = "";
            if (string.IsNullOrWhiteSpace(raw)) return;
            int idx = raw.IndexOf('·');
            if (idx > 0 && idx < raw.Length - 1)
            {
                primary = raw.Substring(0, idx).Trim();
                secondary = raw.Substring(idx + 1).Trim();
            }
        }

        private static int CountSubBoxes(DielineDesignSnapshot snap)
        {
            if (snap == null || snap.PanelZones == null) return 0;
            int c = 0;
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z != null && string.Equals((z.Role ?? "").Trim(), "sub_box", StringComparison.OrdinalIgnoreCase))
                    c++;
            }
            return c;
        }

        public static string SystemIdToKey(PackagingSystemId id)
        {
            switch (id)
            {
                case PackagingSystemId.NeoChineseLuxury: return "neo_chinese_luxury";
                case PackagingSystemId.CyberEsports: return "cyber_esports";
                case PackagingSystemId.EditorialBeauty: return "editorial_beauty";
                case PackagingSystemId.BauhausPop: return "bauhaus_pop";
                case PackagingSystemId.CraftOrganic: return "craft_organic";
                default: return "swiss_flagship";
            }
        }

        public static string SystemIdToDisplayName(PackagingSystemId id)
        {
            switch (id)
            {
                case PackagingSystemId.NeoChineseLuxury: return "新中式轻奢礼盒";
                case PackagingSystemId.CyberEsports: return "暗黑电竞机能";
                case PackagingSystemId.EditorialBeauty: return "轻奢杂志香氛";
                case PackagingSystemId.BauhausPop: return "潮玩几何撞色";
                case PackagingSystemId.CraftOrganic: return "自然环保手造";
                default: return "极简瑞士旗舰";
            }
        }

        public static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return fallback;
            string s = hex.Trim().TrimStart('#');
            try
            {
                if (s.Length == 6)
                {
                    int r = int.Parse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int g = int.Parse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int b = int.Parse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Color.FromArgb(255, r, g, b); // plugin-lint: allow-canvas-color
                }
                if (s.Length == 8)
                {
                    int a = int.Parse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int r = int.Parse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int g = int.Parse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int b = int.Parse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Color.FromArgb(a, r, g, b); // plugin-lint: allow-canvas-color
                }
            }
            catch
            {
            }
            return fallback;
        }

        public static double ComputeLuminance(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        }

        private static double ComputeSaturation(Color c)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            if (max <= 0.0001) return 0.0;
            return (max - min) / max;
        }

        public static Color AdjustBrightness(Color c, float factor)
        {
            int r = Math.Max(0, Math.Min(255, (int)Math.Round(c.R * factor)));
            int g = Math.Max(0, Math.Min(255, (int)Math.Round(c.G * factor)));
            int b = Math.Max(0, Math.Min(255, (int)Math.Round(c.B * factor)));
            return Color.FromArgb(c.A, r, g, b); // plugin-lint: allow-canvas-color
        }

        public static Color BlendColors(Color a, Color b, float t)
        {
            float k = ClampF(t, 0f, 1f);
            int r = Math.Max(0, Math.Min(255, (int)Math.Round(a.R + (b.R - a.R) * k)));
            int g = Math.Max(0, Math.Min(255, (int)Math.Round(a.G + (b.G - a.G) * k)));
            int bl = Math.Max(0, Math.Min(255, (int)Math.Round(a.B + (b.B - a.B) * k)));
            return Color.FromArgb(255, r, g, bl); // plugin-lint: allow-canvas-color
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack) || needles == null)
                return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (!string.IsNullOrEmpty(needles[i]) && haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static float ClampF(float v, float lo, float hi)
        {
            if (hi < lo) return lo;
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
