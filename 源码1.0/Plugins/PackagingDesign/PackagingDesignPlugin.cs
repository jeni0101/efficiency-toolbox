using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    /// <summary>
    /// 提效工具箱外部热插拔插件：「包装设计」(Plugins\PackagingDesignPlugin.dll)。
    /// 同步「包装刀线」结构，以用户自由提示词为主导，集成 16 枚标准矢量认证图标图库、Figma 极简多光标协同绘制画板、
    /// 离线 2D 刀线平面排版及统一「设置 → AI → 图像引擎」（默认 gpt-image-2.6）生图能力。
    /// </summary>
    public sealed class PackagingDesignPlugin : ToolPluginBase
    {
        public const string PluginKeyName = "packdesign";
        public const string HelpTopicOverviewId = "packdesign-overview";

        private readonly PluginDescriptor _descriptor;
        private PackagingDesignSession _headlessSession;

        public PackagingDesignPlugin()
        {
            _descriptor = new PluginDescriptor
            {
                Key = PluginKeyName,
                Name = "包装设计",
                Category = PluginCategory.Packaging,
                Summary = "同步当前包装刀线，以自由提示词与 16 枚标准矢量认证图标打造 2D 刀线平面设计稿，支持多光标协同画板与中转站自定义生图模型（默认 gpt-image-2.6）",
                IconGeoKey = "IconGeoPackDesign",
                EmptyIconGeoKey = "IconGeoPackDesign",
                EmptyHintText = "点击「同步当前刀线」或拖入产品实拍图 / 刀线 .json 开始 2D 平面包装设计",
                HelpTopicId = HelpTopicOverviewId,
                Shortcut = "",
                Keywords = new string[]
                {
                    "包装设计", "平面设计", "刀线贴图", "盒面设计", "认证图标", "CE", "FCC", "RoHS",
                    "生图", "gpt-image-2.6", "packaging", "蓝牙耳机", "鼠标", "键盘"
                },
                SupportedExtensions = new string[] { ".png", ".jpg", ".jpeg", ".webp", ".json" },
                Order = 42,
                Version = "1.2.0",
                IsExternal = true,
                SupportsMultiInstance = true,
                HasSettingsPage = true
            };
        }

        public override PluginDescriptor Descriptor
        {
            get { return _descriptor; }
        }

        public override IToolTaskSession CreateTaskSession(ToolTaskContext context)
        {
            return new PackagingDesignSession(context, this);
        }

        internal IAiConversationBridge GetConversationBridge()
        {
            IAiConversationBridge viaV2 = HostV2 as IAiConversationBridge;
            if (viaV2 != null)
                return viaV2;
            return Host as IAiConversationBridge;
        }

        public override bool CanAcceptFiles(string[] paths)
        {
            if (paths == null || paths.Length == 0)
                return false;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (string.IsNullOrWhiteSpace(p) || !File.Exists(p))
                    continue;
                string ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext == ".json" || ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp")
                    return true;
            }
            return false;
        }

        public override IList<PluginSettingSchema> GetSettingSchemas()
        {
            List<PluginSettingSchema> list = new List<PluginSettingSchema>();

            List<PluginSettingOption> catOpts = new List<PluginSettingOption>();
            for (int i = 0; i < PackagingPresets.Categories.Length; i++)
                catOpts.Add(new PluginSettingOption(PackagingPresets.Categories[i].Key, PackagingPresets.Categories[i].DisplayName));

            list.Add(new PluginSettingSchema
            {
                Key = "defaultCategory",
                Label = "默认产品品类",
                Group = "包装内容默认",
                Description = "新建包装设计标签时的默认产品品类与参考文案",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "earbuds",
                RequiresManualSave = true,
                Options = catOpts
            });

            List<PluginSettingOption> layoutOpts = new List<PluginSettingOption>();
            for (int i = 0; i < PackagingPresets.LayoutTemplates.Length; i++)
                layoutOpts.Add(new PluginSettingOption(PackagingPresets.LayoutTemplates[i].Key, PackagingPresets.LayoutTemplates[i].DisplayName));

            list.Add(new PluginSettingSchema
            {
                Key = "defaultLayoutTemplate",
                Label = "默认排版结构灵感",
                Group = "包装内容默认",
                Description = "默认「跟随提示词（自由）」，避免生硬锁定模板",
                Kind = PluginSettingKind.Choice,
                DefaultValue = PackagingPresets.PromptDrivenKey,
                RequiresManualSave = true,
                Options = layoutOpts
            });

            List<PluginSettingOption> styleOpts = new List<PluginSettingOption>();
            for (int i = 0; i < PackagingPresets.VisualStyles.Length; i++)
                styleOpts.Add(new PluginSettingOption(PackagingPresets.VisualStyles[i].Key, PackagingPresets.VisualStyles[i].DisplayName));

            list.Add(new PluginSettingSchema
            {
                Key = "defaultStyle",
                Label = "默认视觉氛围灵感",
                Group = "包装内容默认",
                Description = "默认「跟随提示词（自由）」，由你的提示词自由发挥风格与配色",
                Kind = PluginSettingKind.Choice,
                DefaultValue = PackagingPresets.PromptDrivenKey,
                RequiresManualSave = true,
                Options = styleOpts
            });

            list.Add(new PluginSettingSchema
            {
                Key = "defaultCertifications",
                Label = "默认勾选认证标识",
                Group = "认证图标默认",
                Description = "英文逗号分隔（如 ce,fcc,rohs,weee,bluetooth 或 ccc,usbc,recycle）",
                Kind = PluginSettingKind.Text,
                DefaultValue = "ce,fcc,rohs,weee,bluetooth",
                RequiresManualSave = true
            });

            list.Add(new PluginSettingSchema
            {
                Key = "defaultMode",
                Label = "默认生成模式",
                Group = "AI 生成默认",
                Description = "默认专注 2D 刀线平面设计稿",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "flat",
                RequiresManualSave = true,
                Options = new List<PluginSettingOption>
                {
                    new PluginSettingOption("flat", "刀线平面设计稿（默认）"),
                    new PluginSettingOption("3d", "3D 预览（次要）")
                }
            });

            List<PluginSettingOption> arOpts = new List<PluginSettingOption>();
            for (int i = 0; i < PackagingPresets.AspectRatios.Length; i++)
                arOpts.Add(new PluginSettingOption(PackagingPresets.AspectRatios[i], PackagingPresets.AspectRatios[i]));

            list.Add(new PluginSettingSchema
            {
                Key = "defaultAspectRatio",
                Label = "默认画面比例",
                Group = "AI 生成默认",
                Description = "支持常见比例或自动匹配当前刀线展开宽高比",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "1:1",
                RequiresManualSave = true,
                Options = arOpts
            });

            List<PluginSettingOption> sizeOpts = new List<PluginSettingOption>();
            for (int i = 0; i < PackagingPresets.OutputSizes.Length; i++)
                sizeOpts.Add(new PluginSettingOption(PackagingPresets.OutputSizes[i], PackagingPresets.OutputSizes[i]));

            list.Add(new PluginSettingSchema
            {
                Key = "defaultOutputSize",
                Label = "默认输出分辨率",
                Group = "AI 生成默认",
                Description = "向图像引擎请求的目标图像尺寸",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "1024x1024",
                RequiresManualSave = true,
                Options = sizeOpts
            });

            list.Add(new PluginSettingSchema
            {
                Key = "defaultVariantCount",
                Label = "默认生成张数",
                Group = "AI 生成默认",
                Description = "单次点击 AI 生成的图片数量（1–4 张）",
                Kind = PluginSettingKind.Integer,
                DefaultValue = 1,
                MinValue = 1,
                MaxValue = 4,
                Unit = "张",
                Required = true,
                RequiresManualSave = true
            });

            list.Add(new PluginSettingSchema
            {
                Key = "autoAttachDielineRef",
                Label = "3D 预览时附带刀线结构图",
                Group = "预览与参考",
                Description = "在 3D 预览模式下将当前刀线结构图作为参考发给图像引擎（2D 平面稿默认生成纯主封面再由 CAD 精密贴合）",
                Kind = PluginSettingKind.Toggle,
                DefaultValue = true,
                RequiresManualSave = true
            });

            list.Add(new PluginSettingSchema
            {
                Key = "showDielineOverlay",
                Label = "平面稿默认叠加显示刀线",
                Group = "预览与参考",
                Description = "在 2D 平面预览中同时显示裁切线与压痕线以便核对出血与折位",
                Kind = PluginSettingKind.Toggle,
                DefaultValue = true,
                RequiresManualSave = true
            });

            return list;
        }

        public override SettingsValidationResult ValidateDefaults(Dictionary<string, object> candidate)
        {
            SettingsValidationResult res = base.ValidateDefaults(candidate);
            if (candidate == null)
                return res;

            object vcObj;
            if (candidate.TryGetValue("defaultVariantCount", out vcObj))
            {
                int vc;
                if (!OutputPathGuard.TryConvertInt(vcObj, out vc) || vc < 1 || vc > 4)
                    res.AddError("defaultVariantCount", "默认生成张数必须为 1 至 4 之间的整数。");
            }
            return res;
        }

        public override IList<PluginHelpTopicRegistration> GetHelpTopics()
        {
            List<PluginHelpTopicRegistration> list = new List<PluginHelpTopicRegistration>();
            list.Add(new PluginHelpTopicRegistration
            {
                TopicId = HelpTopicOverviewId,
                Category = "包装设计",
                Title = "包装设计：自由提示词、矢量认证图标库、多光标协同画板与中转站 API",
                Summary = "无缝衔接「包装刀线」结果，以自由提示词为核心主导 2D 刀线平面设计，内置 16 枚标准矢量认证图标与中转站默认 gpt-image-2.6 接入。",
                Steps = new List<string>
                {
                    "1. 同步刀线：先在「包装刀线」中画好盒型（如 HX1 / HX37 / N15），再在「包装设计」顶部点击「同步当前刀线」，或拖入 .json 刀线文件。",
                    "2. 自由输入设计提示词与文案：在右侧【内容】页顶部输入你想要的风格、构图与色调（排版与风格预设默认「跟随提示词」，不会生硬限制创意），按需修改产品名/卖点/规格。",
                    "3. 勾选矢量认证图标：在「认证与包装标识图库」中一键套用「国内数码 / 欧美出海 / 日韩出海 / 物流防护 / 旗舰音频」或自由点选 16 枚标准矢量图标（CE/FCC/RoHS/CCC/UKCA/WEEE/蓝牙/USB-C/Hi-Res 等），导出 1:1 毫米 SVG 时保持真矢量路径。",
                    "4. 配置图像引擎：点击「设置 → AI → 图像引擎」（或在【生成】页点「前往设置配置」），默认即「OpenAI 兼容 / API 中转站」+「gpt-image-2.6」；粘贴中转域名、点击「拉取可用模型」或「+ 存为常用」自定义模型名，填入 API Key（Windows DPAPI 本地加密）并测试保存。",
                    "5. 协同绘制与导出：点击「刷新平面预览」或「AI 生成刀线平面稿」时，画板实时播放 4 位 AI 设计师多光标协同绘制动效；完成后一键导出高清 PNG 与 1:1 毫米矢量刀线认证贴图 SVG。"
                },
                ExampleTitle = "与 AI 助手联动（不明确时会先向你确认）",
                ExampleContent = "「帮我给当前蓝牙耳机刀线设计一套高端雾面黑带细金线的平面包装，背面加上 CE、FCC、RoHS、WEEE 和蓝牙标识」",
                RelatedTopicIds = new List<string> { HelpTopicIds.Dieline, HelpTopicIds.SettingsPlugins, HelpTopicIds.TabsSplit }
            });
            return list;
        }

        public override IEnumerable<IAiTool> GetAiTools()
        {
            List<IAiTool> tools = new List<IAiTool>();

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_sync_dieline",
                "将当前活动「包装刀线」标签同步到「包装设计」（或加载本地 .json），返回盒型尺寸、多部件子盒数（sub_box_count）、素材状态（has_product_photo / has_brand_logo）、匹配的高热度标杆样本（matched_benchmarks）、100 行业匹配（matched_industry_id / matched_industry_name）、需求清晰度（readiness_score）、结构化追问（structured_questions）与 3 套差异化创意方案（design_options）、生图接口就绪状态（image_api_ready / image_model）、确定性下一步动作（recommended_next_action / next_step_hint）以及澄清建议（needs_clarification / clarifying_questions）。若用户需求含糊，请先依据 structured_questions 与 design_options 简短追问用户。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"jsonPath\":{\"type\":\"string\",\"description\":\"可选，本地刀线 .json 参数文件路径；留空则同步当前打开的包装刀线标签\"},"
                    + "\"specJson\":{\"type\":\"string\",\"description\":\"可选，直接传入刀线参数 JSON 字符串\"},"
                    + "\"renderFlat\":{\"type\":\"boolean\",\"description\":\"同步后是否立即刷新离线 2D 刀线平面预览（默认 true）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteSyncDielineTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_analyze_brief",
                "【阶段 1 · 深度需求分析与不确定项识别】深入剖析用户包装设计指令、品牌/产品名是否为示例占位、是否已上传需精修的产品实拍图、刀线盒型尺寸、视觉调性、目标市场与合规认证。返回 missing_critical_fields、needs_clarification、clarifying_questions、needs_product_retouch、has_retouched_product、has_flat_bitmap、pipeline_stage、design_options 与 recommended_next_action。当 critical 关键信息缺失或含糊时，请直接向用户简短提问并等待回复，禁止盲目生成占位稿！",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"userMessage\":{\"type\":\"string\",\"description\":\"用户原始包装需求或对追问的回答\"},"
                    + "\"category\":{\"type\":\"string\",\"description\":\"可选，产品品类\"},"
                    + "\"productName\":{\"type\":\"string\",\"description\":\"可选，产品名称\"},"
                    + "\"brandName\":{\"type\":\"string\",\"description\":\"可选，品牌名称\"},"
                    + "\"sellingPoints\":{\"type\":\"string\",\"description\":\"可选，核心卖点\"},"
                    + "\"targetMarket\":{\"type\":\"string\",\"description\":\"可选，目标市场/渠道（如 国内电商 / 欧美出海 / 精品礼赠）\"},"
                    + "\"customPrompt\":{\"type\":\"string\",\"description\":\"可选，视觉风格与创意指令\"},"
                    + "\"productPhotoPath\":{\"type\":\"string\",\"description\":\"可选，客户上传的产品实拍图路径\"},"
                    + "\"autoSyncDieline\":{\"type\":\"boolean\",\"description\":\"若尚未同步刀线是否自动同步活动刀线（默认 true）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteAnalyzeBriefTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_retouch_product",
                "【阶段 2 · 中转站生图模型精修客户产品图】调用「设置 → AI → 图像引擎」配置的中转站生图模型（支持 /v1/images/edits 与 /v1/chat/completions 自动回退），对客户上传的产品实拍图进行商业级棚拍精修（100% 保留原产品外观与细节，清除杂乱背景并提升商业布光质感），保存高清 PNG 并自动供后续阶段 3 包装平面位图生成引用。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"photoPath\":{\"type\":\"string\",\"description\":\"可选，本地产品实拍图路径；留空则自动选取当前会话已上传的产品图\"},"
                    + "\"retouchStyle\":{\"type\":\"string\",\"description\":\"精修风格：studio_clean（纯白棚拍去杂底，默认）/ dark_luxury（暗黑轮廓光棚拍）/ natural_soft（温润暖白自然棚拍）或自定义精修说明\"},"
                    + "\"outputSize\":{\"type\":\"string\",\"description\":\"输出分辨率（默认 1024x1024）\"},"
                    + "\"autoSyncDieline\":{\"type\":\"boolean\",\"description\":\"可选，是否顺带同步活动刀线（默认 true）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteRetouchProductTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_optimize_and_outline",
                "【阶段 4 · 位图驱动排版优化并转为矢量曲线】基于阶段 3 生成的包装平面设计位图（或阶段 2 精修产品图），自动分析主展示面像素亮暗/复杂度/提取配色，选择最干净的留白区排布品牌名、产品名、副标题、卖点、规格参数、认证图标与 EAN-13 条码，并将全部文字、边框、条码与认证图标 100% 转为真矢量曲线（<path d=\\\"M...C...Z\\\"/>，零 <text> 字体依赖），导出印刷级转曲 SVG 与高清预览 PNG。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"overlayTypographyOnHero\":{\"type\":\"boolean\",\"description\":\"是否在主展示面位图留白区叠加优化后的转曲标题（默认 true）\"},"
                    + "\"embedHighResBitmap\":{\"type\":\"boolean\",\"description\":\"是否在转曲 SVG 中嵌入高清包装位图（默认 true）\"},"
                    + "\"enableMotifVectorization\":{\"type\":\"boolean\",\"description\":\"是否对品牌 Logo 与位图主图形轮廓进行真矢量贝塞尔转曲（VectorizedMotifs 图层，默认 true）\"},"
                    + "\"includeBarcode\":{\"type\":\"boolean\",\"description\":\"是否包含矢量转曲 EAN-13 条码（默认 true）\"},"
                    + "\"showDielineOverlay\":{\"type\":\"boolean\",\"description\":\"预览 PNG 是否叠加刀线（默认 true）\"},"
                    + "\"exportFiles\":{\"type\":\"boolean\",\"description\":\"是否导出转曲 SVG 与高清 PNG 到输出目录（默认 true）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteOptimizeAndOutlineTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_inquire_brief",
                "理解用户包装设计需求、当前刀线与已上传参考图：匹配 100 行业审美 DNA（matched_industry_id / matched_industry_name），评估需求清晰度（readiness_score 0–100），输出结构化追问（structured_questions）与 3 套风格、底面质感（pure_flat/subtle_paper/craft_pattern）和版式骨架截然不同的差异化创意方案（design_options），供主 AI 向用户发起多轮确认并在聊天栏呈现可点选快捷方案按钮。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"userMessage\":{\"type\":\"string\",\"description\":\"可选，用户本轮原始需求描述、补充说明或对追问的回答\"},"
                    + "\"category\":{\"type\":\"string\",\"description\":\"可选，产品品类，如 蓝牙耳机 / 鼠标 / 键盘 / 美妆 / 茶叶 / 咖啡 / 食品 / 自定义\"},"
                    + "\"productName\":{\"type\":\"string\",\"description\":\"可选，产品名称\"},"
                    + "\"brandName\":{\"type\":\"string\",\"description\":\"可选，品牌名称\"},"
                    + "\"customPrompt\":{\"type\":\"string\",\"description\":\"可选，用户已提出的创意或风格描述\"},"
                    + "\"textureMode\":{\"type\":\"string\",\"description\":\"可选底面质感偏好：auto / pure_flat / subtle_paper / craft_pattern\"},"
                    + "\"layoutDirection\":{\"type\":\"string\",\"description\":\"可选版式方向偏好：auto / minimal_frameless / editorial_type / color_block_360 / oriental_open / luxury_plaque / tech_poster\"},"
                    + "\"autoSyncDieline\":{\"type\":\"boolean\",\"description\":\"若当前尚未同步刀线，是否自动同步活动刀线（默认 true）\"},"
                    + "\"useMainAi\":{\"type\":\"boolean\",\"description\":\"是否调用本机主 AI 进行实时深度追问（主 AI 自己调用工具时建议保持默认 false，避免重复套娃）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteInquireBriefTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_configure",
                "配置「包装设计」的自由设计提示词（customPrompt，最高优先级；请一次性写入完整视觉方向、#RRGGBB 配色角色、主视觉图形与多子盒联动设计）、底面质感决策（textureMode：auto/pure_flat/subtle_paper/craft_pattern）、版式骨架方向（layoutDirection：auto/minimal_frameless/editorial_type/color_block_360/oriental_open/luxury_plaque/tech_poster）、需求确认标记（briefConfirmed）、5 位可开关设计专项师（enabledAgents）、产品品类、文案、主/点缀色值、可选获奖版式灵感（layout_template，默认 prompt_driven）、可选视觉氛围（style，默认 prompt_driven）、认证图标列表（certifications）及参考图。返回 readiness_score / matched_industry_id / matched_industry_name / structured_questions / design_options / enabled_agents / has_product_photo / has_brand_logo / matched_benchmarks / image_api_ready / image_model / sub_box_count / recommended_next_action 与澄清字段。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"customPrompt\":{\"type\":\"string\",\"description\":\"用户自由描述的包装视觉、构图、#RRGGBB 色调角色、材质与子盒联动提示词（核心最高优先级，留空时自动保留已有提示词）\"},"
                    + "\"textureMode\":{\"type\":\"string\",\"description\":\"底面质感决策：auto（按需求自动判断）/ pure_flat（纯净无底纹）/ subtle_paper（克制特种纸感）/ craft_pattern（精致工艺暗纹）\"},"
                    + "\"layoutDirection\":{\"type\":\"string\",\"description\":\"版式骨架方向：auto（自动）/ minimal_frameless（无框纯色留白）/ editorial_type（左对齐编辑纯文字）/ color_block_360（360°跨面撞色海报）/ oriental_open（东方留白题签）/ luxury_plaque（静奢典藏铭牌）/ tech_poster（暗黑工业海报）\"},"
                    + "\"briefConfirmed\":{\"type\":\"boolean\",\"description\":\"用户是否已明确确认当前设计方向与方案（设为 true 后后续调用 packdesign_generate_image 将直接生图不再重复追问）\"},"
                    + "\"enabledAgents\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"可选启用的设计专项师列表（也可传逗号分隔字符串，默认全部开启）：color_craft（配色材质）/ layout_grid（版式构图）/ typography（字体排版）/ graphics_icons（图形图标）/ compliance_spec（印前规范）\"},"
                    + "\"category\":{\"type\":\"string\",\"description\":\"产品品类，如 蓝牙耳机 / 鼠标 / 键盘 / 充电器 / 穿戴 / 美妆 / 食品 / 自定义\"},"
                    + "\"productName\":{\"type\":\"string\",\"description\":\"产品名称\"},"
                    + "\"modelCode\":{\"type\":\"string\",\"description\":\"型号 / SKU\"},"
                    + "\"brandName\":{\"type\":\"string\",\"description\":\"品牌名称\"},"
                    + "\"tagline\":{\"type\":\"string\",\"description\":\"主标语 / 副标题\"},"
                    + "\"sellingPoints\":{\"type\":\"string\",\"description\":\"核心卖点（换行或分号分隔）\"},"
                    + "\"specSummary\":{\"type\":\"string\",\"description\":\"底部规格参数文案\"},"
                    + "\"layout_template\":{\"type\":\"string\",\"description\":\"可选获奖版式结构灵感：prompt_driven（默认跟随提示词） / neo_chinese_luxury（新中式轻奢礼盒） / swiss_flagship（极简瑞士旗舰） / cyber_esports（暗黑电竞机能） / editorial_beauty（轻奢杂志香氛） / bauhaus_pop（潮玩几何撞色） / craft_organic（自然环保手造）\"},"
                    + "\"style\":{\"type\":\"string\",\"description\":\"可选视觉氛围灵感：prompt_driven（默认跟随提示词） / tech_white / gaming_dark / matte_luxury / vibrant_pop / kraft_eco / fresh_guochao\"},"
                    + "\"certifications\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"勾选的认证与包装标识代码列表（也可传逗号分隔字符串），如 [\\\"ce\\\",\\\"fcc\\\",\\\"rohs\\\",\\\"weee\\\",\\\"bluetooth\\\"]\"},"
                    + "\"certificationPreset\":{\"type\":\"string\",\"description\":\"可选认证预设快捷组：cn_digital / eu_us_export / jp_kr_export / logistics_basic / audio_flagship\"},"
                    + "\"primaryColor\":{\"type\":\"string\",\"description\":\"可选主背景色 Hex（如 #F5EFE3，留空则跟随提示词）\"},"
                    + "\"primaryColorHex\":{\"type\":\"string\",\"description\":\"primaryColor 的别名，可选主背景色 Hex\"},"
                    + "\"accentColor\":{\"type\":\"string\",\"description\":\"可选点缀强调色 Hex（如 #C9A227，留空则跟随提示词）\"},"
                    + "\"accentColorHex\":{\"type\":\"string\",\"description\":\"accentColor 的别名，可选点缀强调色 Hex\"},"
                    + "\"mode\":{\"type\":\"string\",\"description\":\"生成模式：flat（2D 刀线平面设计稿，默认）或 3d（次要预览）\"},"
                    + "\"aspectRatio\":{\"type\":\"string\",\"description\":\"画面比例，如 1:1 / 4:3 / 3:4 / 16:9 / 自动匹配刀线\"},"
                    + "\"outputSize\":{\"type\":\"string\",\"description\":\"输出分辨率，如 1024x1024 / 1536x1024\"},"
                    + "\"variantCount\":{\"type\":\"integer\",\"description\":\"生成张数（1-4）\"},"
                    + "\"productPhotoPath\":{\"type\":\"string\",\"description\":\"可选产品实拍图文件路径\"},"
                    + "\"logoPath\":{\"type\":\"string\",\"description\":\"可选品牌 Logo 图片路径\"},"
                    + "\"styleRefPath\":{\"type\":\"string\",\"description\":\"可选风格参考图路径\"},"
                    + "\"autoSyncDieline\":{\"type\":\"boolean\",\"description\":\"若当前尚未同步刀线，是否自动同步活动刀线（默认 true）\"},"
                    + "\"renderFlat\":{\"type\":\"boolean\",\"description\":\"配置完成后是否立即刷新离线 2D 刀线平面预览（默认 true）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteConfigureTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_render_flat",
                "在当前同步的包装刀线结构内即时离线渲染 2D 包装平面排版预览（自动抠底优化真实产品实拍图或采用纯高级字体/母题排版、母子盒全部子盒视觉、已勾选矢量认证图标与条码，零 API 费用），并返回 has_product_photo / has_brand_logo / matched_benchmarks / image_api_ready / image_model / sub_box_count / recommended_next_action / next_step_hint。若 recommended_next_action 为 call_generate_image，请直接调用 packdesign_generate_image，不要反复循环调用本工具。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"showDielineOverlay\":{\"type\":\"boolean\",\"description\":\"预览图是否叠加显示裁切线与压痕线（默认 true）\"},"
                    + "\"autoSyncDieline\":{\"type\":\"boolean\",\"description\":\"若尚未同步刀线是否先尝试同步当前活动刀线（默认 true）\"},"
                    + "\"exportFiles\":{\"type\":\"boolean\",\"description\":\"是否同时导出 PNG/SVG 与设计简报 JSON 到输出目录（默认 false）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteRenderFlatTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_generate_image",
                "调用用户在「设置 → AI → 图像引擎」中配置的图像引擎（默认 OpenAI 兼容中转站 + gpt-image-2.6，支持自定义模型），以用户提示词为核心主导生成 2D 刀线主封面并由 CAD 引擎精密合成为完整平面设计稿（默认 flat）。若用户需求尚未定调或过于宽泛（needs_clarification=true 且未确认 briefConfirmed / 未传 force=true），将友好返回 structured_questions 与 3 套差异化 design_options 供用户点选确认，避免盲目扣费生图；若未配置密钥则引导至「设置 → AI → 图像引擎」。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"prompt\":{\"type\":\"string\",\"description\":\"可选覆盖或补充的自由设计提示词（核心最高优先级）\"},"
                    + "\"textureMode\":{\"type\":\"string\",\"description\":\"可选底面质感决策：auto / pure_flat / subtle_paper / craft_pattern\"},"
                    + "\"layoutDirection\":{\"type\":\"string\",\"description\":\"可选版式骨架方向：auto / minimal_frameless / editorial_type / color_block_360 / oriental_open / luxury_plaque / tech_poster\"},"
                    + "\"briefConfirmed\":{\"type\":\"boolean\",\"description\":\"用户是否已确认创意方案（设为 true 直接生图）\"},"
                    + "\"mode\":{\"type\":\"string\",\"description\":\"生成模式：flat（2D 刀线平面设计稿，默认）或 3d（次要预览）\"},"
                    + "\"aspectRatio\":{\"type\":\"string\",\"description\":\"可选画面比例，如 1:1 / 4:3 / 3:4 / 自动匹配刀线\"},"
                    + "\"outputSize\":{\"type\":\"string\",\"description\":\"可选输出分辨率，如 1024x1024\"},"
                    + "\"variantCount\":{\"type\":\"integer\",\"description\":\"可选生成张数 1-4\"},"
                    + "\"attachDielineRef\":{\"type\":\"boolean\",\"description\":\"是否附带当前刀线结构图作为参考（默认 true）\"},"
                    + "\"autoSyncDieline\":{\"type\":\"boolean\",\"description\":\"若尚未同步刀线是否自动同步活动刀线（默认 true）\"},"
                    + "\"force\":{\"type\":\"boolean\",\"description\":\"即使缺少部分偏好信息也直接开始生图（默认 false）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteGenerateImageTool));

            return tools;
        }

        // ==================== AI Tool Handlers ====================

        private AiToolResult ExecuteSyncDielineTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            string jsonPath = GetArgString(args, "jsonPath", "path", "filePath");
            string specJson = GetArgString(args, "specJson", "json");
            bool renderFlat = GetArgBool(args, true, "renderFlat");

            bool ok = RunOnUi(delegate
            {
                if (!string.IsNullOrWhiteSpace(jsonPath))
                    return sess.LoadDielineFromJsonFile(jsonPath, renderFlat, true);
                if (!string.IsNullOrWhiteSpace(specJson))
                    return sess.LoadDielineFromJsonString(specJson, "AI 传入刀线", renderFlat, true);
                return sess.TrySyncActiveDieline(renderFlat, true);
            });

            if (!ok || !sess.HasDieline)
            {
                AiToolResult fail = AiToolResult.Fail("未同步到有效包装刀线：请先在「包装刀线」中生成或打开一个盒型，或指定有效的刀线 .json 文件路径。");
                fail.NavigateKey = PluginKeyName;
                fail.TargetTaskId = sess.TaskId;
                return fail;
            }

            Dictionary<string, object> data = BuildSessionSummaryData(sess, renderFlat);
            int subBoxCount = sess.GetSubBoxCount();
            string msg = "已同步包装刀线至「包装设计」：" + sess.FormatDielineBadgeText()
                + "（展开 " + PackagingDesignSession.FormatMm(sess.Dieline.FlatWidthMm)
                + "×" + PackagingDesignSession.FormatMm(sess.Dieline.FlatHeightMm) + " mm，"
                + (sess.Dieline.PanelZones != null ? sess.Dieline.PanelZones.Count : 0) + " 个面区"
                + (subBoxCount > 0 ? ("，含 " + subBoxCount + " 个独立子盒") : "")
                + "）"
                + (renderFlat ? "，并已刷新 2D 刀线平面预览。" : "。");

            AppendImageApiGuidanceHint(data, ref msg);
            AppendClarificationAdvice(sess, data, ref msg);

            AiToolResult res = AiToolResult.Ok(msg, data);
            res.TargetTaskId = sess.TaskId;
            res.NavigateKey = PluginKeyName;
            res.NavigateLabel = "打开包装设计";
            return res;
        }

        private AiToolResult ExecuteAnalyzeBriefTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            bool autoSync = GetArgBool(args, true, "autoSyncDieline");
            string userMessage = GetArgString(args, "userMessage", "message", "note", "query");

            DesignClarificationResult clar = RunOnUi(delegate
            {
                if (autoSync && !sess.HasDieline)
                    sess.TrySyncActiveDieline(false, true);

                if (HasArg(args, "category", "categoryKey", "productCategory", "productName", "name",
                    "brandName", "brand", "modelCode", "tagline", "sellingPoints", "specSummary",
                    "targetMarket", "target_market", "customPrompt", "prompt", "designPrompt",
                    "productPhotoPath", "logoPath", "styleRefPath", "textureMode", "layoutDirection",
                    "briefConfirmed", "brief_confirmed"))
                {
                    sess.ApplyConfigureParameters(args);
                }

                if (!string.IsNullOrWhiteSpace(userMessage)
                    && sess.Brief != null
                    && string.IsNullOrWhiteSpace(sess.Brief.CustomPrompt))
                {
                    sess.Brief.CustomPrompt = userMessage.Trim();
                }

                return sess.AnalyzeBriefNow();
            });

            Dictionary<string, object> data = BuildSessionSummaryData(sess, false);
            ApplyClarificationFieldsToData(clar, data);

            StringBuilder sb = new StringBuilder();
            string indName = (clar != null && !string.IsNullOrWhiteSpace(clar.MatchedIndustryName))
                ? (clar.MatchedIndustryName + (string.IsNullOrWhiteSpace(clar.MatchedIndustryId) ? "" : ("（" + clar.MatchedIndustryId + "）")))
                : "通用商业包装";

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "【需求深度分析】行业：{0} · 清晰度：{1}/100 · 当前阶段：{2}",
                indName,
                clar != null ? clar.ReadinessScore : 0,
                sess.PipelineStageLabel);

            if (clar != null && clar.MissingCriticalFields != null && clar.MissingCriticalFields.Count > 0)
            {
                sb.AppendLine();
                sb.Append("缺失/待确认项：").Append(string.Join("、", clar.MissingCriticalFields.ToArray()));
            }
            if (clar != null && !string.IsNullOrWhiteSpace(clar.RecommendedPipelineSummary))
            {
                sb.AppendLine();
                sb.Append(clar.RecommendedPipelineSummary);
            }
            if (clar != null && clar.NeedsClarification && clar.Questions != null && clar.Questions.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("请向用户确认以下问题（确认前不要盲目生图）：");
                for (int i = 0; i < clar.Questions.Count; i++)
                    sb.AppendLine("- " + clar.Questions[i]);
            }

            AiToolResult res = AiToolResult.Ok(sb.ToString().TrimEnd(), data);
            res.TargetTaskId = sess.TaskId;
            res.NavigateKey = PluginKeyName;
            res.NavigateLabel = "打开包装设计";
            return res;
        }

        private AiToolResult ExecuteRetouchProductTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            string photoPath = GetArgString(args, "photoPath", "productPhotoPath", "path", "sourceRefId");
            string retouchStyle = GetArgString(args, "retouchStyle", "retouch_style", "style");
            bool autoSync = GetArgBool(args, true, "autoSyncDieline");

            bool hasApiKey = RunOnUi(delegate
            {
                if (autoSync && !sess.HasDieline)
                    sess.TrySyncActiveDieline(false, true);
                sess.ReloadApiConfigFromDisk();
                return sess.HasEffectiveApiKey();
            });

            if (!hasApiKey)
            {
                AiToolResult needKey = AiToolResult.Fail(
                    "未配置图像引擎密钥，无法调用中转站生图模型精修产品图。请先前往「设置 → AI → 图像引擎」配置中转站地址与 API Key。");
                needKey.TargetTaskId = sess.TaskId;
                needKey.NavigateKey = PluginKeyName;
                needKey.Data["needsApiKey"] = true;
                needKey.Data["settingsSection"] = SettingsWindow.SectionAiImage;
                return needKey;
            }

            if (progress != null)
                progress("正在调用中转站生图模型精修客户产品图…");

            RetouchedProductAsset retouched = AwaitOnHost(
                delegate { return sess.RetouchProductPhotoAsync(photoPath, retouchStyle, progress, ct); },
                ct);

            if (retouched == null)
            {
                string err = !string.IsNullOrWhiteSpace(sess.LastPipelineError)
                    ? sess.LastPipelineError
                    : "产品图精修失败，请确认已上传产品实拍图且图像引擎连接正常。";
                AiToolResult fail = AiToolResult.Fail(err);
                fail.TargetTaskId = sess.TaskId;
                fail.NavigateKey = PluginKeyName;
                return fail;
            }

            Dictionary<string, object> data = BuildSessionSummaryData(sess, false);
            data["retouched_path"] = retouched.RetouchedFilePath ?? "";
            data["retouch_style"] = retouched.StyleInstruction ?? "";
            data["width"] = retouched.Width;
            data["height"] = retouched.Height;
            data["model"] = retouched.ModelName ?? "";
            data["provider"] = retouched.ProviderName ?? "";
            data["elapsed_ms"] = retouched.ElapsedMs;
            data["recommended_next_action"] = "call_generate_image";

            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "已使用 {0}（{1}）完成产品图商业棚拍精修（{2}×{3} px，耗时 {4:0.1}s），已保存高清 PNG 并自动设为下一阶段包装平面位图生成的产品主图参考。",
                retouched.ProviderName ?? "中转站生图模型",
                retouched.ModelName ?? "",
                retouched.Width,
                retouched.Height,
                retouched.ElapsedMs / 1000.0);

            AiToolResult okRes = AiToolResult.Ok(msg, data);
            okRes.TargetTaskId = sess.TaskId;
            okRes.NavigateKey = PluginKeyName;
            okRes.NavigateLabel = "查看精修产品图";
            if (!string.IsNullOrWhiteSpace(retouched.RetouchedFilePath) && File.Exists(retouched.RetouchedFilePath))
            {
                okRes.PreviewPaths.Add(retouched.RetouchedFilePath);
                okRes.OutputFolder = Path.GetDirectoryName(retouched.RetouchedFilePath) ?? "";
            }
            return okRes;
        }

        private AiToolResult ExecuteOptimizeAndOutlineTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            bool exportFiles = GetArgBool(args, true, "exportFiles", "export");

            RunOnUi(delegate
            {
                if (!sess.HasDieline)
                    sess.TrySyncActiveDieline(false, true);
                if (HasArg(args, "overlayTypographyOnHero"))
                    sess.Brief.OverlayTypographyOnHeroBitmap = GetArgBool(args, true, "overlayTypographyOnHero");
                if (HasArg(args, "embedHighResBitmap"))
                    sess.Brief.EmbedHighResBitmapInSvg = GetArgBool(args, true, "embedHighResBitmap");
                if (HasArg(args, "enableMotifVectorization"))
                    sess.Brief.EnableMotifVectorization = GetArgBool(args, true, "enableMotifVectorization");
                if (HasArg(args, "includeBarcode"))
                    sess.Brief.IncludeBarcode = GetArgBool(args, true, "includeBarcode");
                if (HasArg(args, "showDielineOverlay"))
                    sess.ShowDielineOverlay = GetArgBool(args, true, "showDielineOverlay");
                sess.Brief.EnableVectorCurveExport = true;
            });

            if (progress != null)
                progress("正在分析位图亮暗区、优化元素排版并转为矢量曲线…");

            FlatArtworkRenderResult render = AwaitOnHost(
                delegate { return sess.OptimizeBitmapAndOutlineCurvesAsync(exportFiles, progress, ct); },
                ct);

            if (render == null)
            {
                string err = !string.IsNullOrWhiteSpace(sess.LastPipelineError)
                    ? sess.LastPipelineError
                    : "位图排版优化与矢量转曲失败。";
                return AiToolResult.Fail(err);
            }

            Dictionary<string, object> data = BuildSessionSummaryData(sess, true);
            bool zeroLiveText = string.IsNullOrEmpty(render.CurvedSvgContent)
                || render.CurvedSvgContent.IndexOf("<text", StringComparison.OrdinalIgnoreCase) < 0;
            data["outlined_curve_count"] = render.OutlinedCurvePathCount;
            data["vectorized_motif_count"] = render.VectorizedMotifPathCount;
            data["has_baked_typography"] = render.BitmapOptimization != null && render.BitmapOptimization.HasBakedTypography;
            data["used_ai_vision_analysis"] = render.BitmapOptimization != null && render.BitmapOptimization.UsedAiVisionAnalysis;
            data["used_embedded_flat_bitmap"] = render.UsedEmbeddedFlatBitmap;
            data["used_retouched_product"] = render.UsedRetouchedProductBitmap;
            data["curved_svg_path"] = sess.LastCurvedSvgPath ?? "";
            data["zero_live_text_tags"] = zeroLiveText;
            data["bitmap_optimization_summary"] = render.BitmapOptimization != null ? (render.BitmapOptimization.Summary ?? "") : "";
            data["recommended_next_action"] = "pipeline_completed";

            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "已完成位图驱动排版优化与 100% 矢量转曲（共生成 {0} 条矢量曲线路径，零 <text> 字体依赖；{1}）。",
                render.OutlinedCurvePathCount,
                render.BitmapOptimization != null && !string.IsNullOrWhiteSpace(render.BitmapOptimization.Summary)
                    ? render.BitmapOptimization.Summary
                    : "已同步输出转曲 SVG 与高清预览 PNG");

            if (!string.IsNullOrWhiteSpace(sess.LastCurvedSvgPath))
                msg += "\n转曲 SVG：" + sess.LastCurvedSvgPath;

            AiToolResult okRes = AiToolResult.Ok(msg, data);
            okRes.TargetTaskId = sess.TaskId;
            okRes.NavigateKey = PluginKeyName;
            okRes.NavigateLabel = "查看转曲包装稿";
            okRes.OutputFolder = sess.LastOutputDir ?? "";

            RunOnUi(delegate
            {
                if (sess.SelectedResult != null && !string.IsNullOrWhiteSpace(sess.SelectedResult.FilePath) && File.Exists(sess.SelectedResult.FilePath))
                    okRes.PreviewPaths.Add(sess.SelectedResult.FilePath);
            });

            return okRes;
        }

        private AiToolResult ExecuteInquireBriefTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            bool autoSync = GetArgBool(args, true, "autoSyncDieline");
            bool useMainAi = GetArgBool(args, false, "useMainAi");
            string userMessage = GetArgString(args, "userMessage", "message", "note", "query");

            RunOnUi(delegate
            {
                if (autoSync && !sess.HasDieline)
                    sess.TrySyncActiveDieline(false, true);

                if (HasArg(args, "category", "categoryKey", "productCategory", "productName", "name",
                    "brandName", "brand", "modelCode", "tagline", "sellingPoints", "specSummary",
                    "customPrompt", "prompt", "designPrompt", "textureMode", "texture_mode",
                    "layoutDirection", "layout_direction", "briefConfirmed", "brief_confirmed",
                    "primaryColor", "primaryColorHex", "accentColor", "accentColorHex",
                    "productPhotoPath", "logoPath", "styleRefPath"))
                {
                    sess.ApplyConfigureParameters(args);
                }
            });

            DesignClarificationResult clar;
            if (useMainAi)
            {
                if (progress != null)
                    progress("正在调用主 AI 深度分析包装需求并拟定差异化方案…");
                clar = AwaitOnHost(
                    delegate { return sess.RunAiBriefInquiryAsync(userMessage, ct); },
                    ct);
            }
            else
            {
                clar = RunOnUi(delegate
                {
                    if (!string.IsNullOrWhiteSpace(userMessage)
                        && sess.Brief != null
                        && string.IsNullOrWhiteSpace(sess.Brief.CustomPrompt))
                    {
                        PackagingBrief probe = sess.Brief.Clone();
                        probe.CustomPrompt = userMessage.Trim();
                        return PackagingImageClient.EvaluateDesignClarifications(probe, sess.Dieline, sess.ReferenceImages);
                    }
                    return sess.EvaluateClarifications();
                });
            }

            Dictionary<string, object> data = BuildSessionSummaryData(sess, false);
            ApplyClarificationFieldsToData(clar, data);

            StringBuilder sb = new StringBuilder();
            string industryLabel = (clar != null && !string.IsNullOrWhiteSpace(clar.MatchedIndustryName))
                ? (clar.MatchedIndustryName + (string.IsNullOrWhiteSpace(clar.MatchedIndustryId) ? "" : ("（" + clar.MatchedIndustryId + "）")))
                : "通用包装";
            int readiness = clar != null ? clar.ReadinessScore : 0;

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "包装需求诊断完成：匹配行业「{0}」，需求清晰度 {1}/100。",
                industryLabel,
                readiness);

            if (clar != null && !string.IsNullOrWhiteSpace(clar.Summary))
            {
                sb.AppendLine();
                sb.Append(clar.Summary.Trim());
            }

            if (clar != null && clar.Questions != null && clar.Questions.Count > 0 && clar.NeedsClarification)
            {
                sb.AppendLine();
                sb.AppendLine("建议向用户确认的关键问题：");
                for (int i = 0; i < clar.Questions.Count; i++)
                    sb.AppendLine("- " + clar.Questions[i]);
            }

            if (clar != null && clar.DirectionOptions != null && clar.DirectionOptions.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("已拟定 " + clar.DirectionOptions.Count + " 套差异化创意方案（可在对话中直接点选）：");
                for (int i = 0; i < clar.DirectionOptions.Count; i++)
                {
                    DesignDirectionOption opt = clar.DirectionOptions[i];
                    if (opt == null) continue;
                    sb.Append("• ").Append(opt.Title)
                      .Append(" [").Append(PackagingDesignSession.FormatLayoutDirectionDisplay(opt.LayoutDirection))
                      .Append(" / ").Append(PackagingDesignSession.FormatTextureModeDisplay(opt.TextureMode)).Append("]");
                    if (!string.IsNullOrWhiteSpace(opt.Subtitle))
                        sb.Append("：").Append(opt.Subtitle);
                    sb.AppendLine();
                }
            }

            AiToolResult res = AiToolResult.Ok(sb.ToString().TrimEnd(), data);
            res.TargetTaskId = sess.TaskId;
            res.NavigateKey = PluginKeyName;
            res.NavigateLabel = "打开包装设计";
            return res;
        }

        private AiToolResult ExecuteConfigureTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            bool autoSync = GetArgBool(args, true, "autoSyncDieline");
            bool renderFlat = GetArgBool(args, true, "renderFlat");

            RunOnUi(delegate
            {
                if (autoSync && !sess.HasDieline)
                    sess.TrySyncActiveDieline(false, true);

                sess.ApplyConfigureParameters(args);

                string[] extraRefs = GetArgStringArray(args, "referenceImagePaths", "referenceImages");
                for (int i = 0; i < extraRefs.Length; i++)
                {
                    if (File.Exists(extraRefs[i]))
                    {
                        try
                        {
                            ReferenceImageRole role = PackagingDesignSession.GuessRoleFromFileName(Path.GetFileNameWithoutExtension(extraRefs[i]));
                            sess.AddReferenceImage(extraRefs[i], role);
                        }
                        catch
                        {
                        }
                    }
                }

                if (renderFlat)
                    sess.RenderOfflineFlatPreview(true, true);
            });

            Dictionary<string, object> data = BuildSessionSummaryData(sess, renderFlat);
            ProductCategoryPreset cat = PackagingPresets.GetCategory(sess.Brief.CategoryKey);
            LayoutTemplatePreset tpl = PackagingPresets.GetLayoutTemplate(sess.Brief.LayoutTemplateKey);
            string certCodes = PackagingCertIcons.FormatShortCodes(sess.Brief.GetEffectiveCertificationIds());
            int subBoxCount = sess.GetSubBoxCount();

            string msg = "已更新「包装设计」参数：" + cat.DisplayName
                + " · " + (string.IsNullOrWhiteSpace(sess.Brief.ProductName) ? "未命名产品" : sess.Brief.ProductName)
                + " · 排版「" + tpl.DisplayName + "」"
                + (string.IsNullOrEmpty(certCodes) ? "" : (" · 认证[" + certCodes + "]"))
                + (sess.HasDieline ? (" · 刀线 " + sess.FormatDielineBadgeText() + (subBoxCount > 0 ? ("（含 " + subBoxCount + " 子盒）") : "")) : " · 尚未同步刀线")
                + (renderFlat ? "，已刷新 2D 平面排版预览。" : "。");

            AppendImageApiGuidanceHint(data, ref msg);
            AppendClarificationAdvice(sess, data, ref msg);

            AiToolResult res = AiToolResult.Ok(msg, data);
            res.TargetTaskId = sess.TaskId;
            res.NavigateKey = PluginKeyName;
            res.NavigateLabel = "查看包装设计";
            return res;
        }

        private AiToolResult ExecuteRenderFlatTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            bool autoSync = GetArgBool(args, true, "autoSyncDieline");
            bool exportFiles = GetArgBool(args, false, "exportFiles", "export");
            bool hasOverlayArg = HasArg(args, "showDielineOverlay");
            bool showOverlay = GetArgBool(args, true, "showDielineOverlay");

            PackagingExportResult exported = null;
            FlatArtworkRenderResult rendered = null;
            string errMsg = null;

            RunOnUi(delegate
            {
                try
                {
                    if (autoSync && !sess.HasDieline)
                        sess.TrySyncActiveDieline(false, true);
                    if (hasOverlayArg)
                        sess.ShowDielineOverlay = showOverlay;

                    rendered = sess.RenderOfflineFlatPreview(true, true);
                    if (rendered != null && exportFiles)
                        exported = sess.ExportFlatPackageNow();
                }
                catch (Exception ex)
                {
                    errMsg = ex.Message;
                }
            });

            if (!string.IsNullOrEmpty(errMsg) || rendered == null)
                return AiToolResult.Fail("2D 平面预览渲染失败：" + (errMsg ?? "未能生成预览图像。"));

            Dictionary<string, object> data = BuildSessionSummaryData(sess, true);
            data["pixelWidth"] = rendered.PixelWidth;
            data["pixelHeight"] = rendered.PixelHeight;
            data["canvasMmWidth"] = rendered.CanvasMmWidth;
            data["canvasMmHeight"] = rendered.CanvasMmHeight;

            int subBoxCount = sess.GetSubBoxCount();
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "已生成 2D 刀线平面包装预览（{0}×{1} px，画幅 {2}×{3} mm{4}{5}）。",
                rendered.PixelWidth,
                rendered.PixelHeight,
                PackagingDesignSession.FormatMm(rendered.CanvasMmWidth),
                PackagingDesignSession.FormatMm(rendered.CanvasMmHeight),
                sess.HasDieline ? (" · " + sess.FormatDielineBadgeText()) : "",
                subBoxCount > 0 ? (" · 含 " + subBoxCount + " 个独立子盒") : "");

            AppendImageApiGuidanceHint(data, ref msg);

            AiToolResult res = AiToolResult.Ok(msg, data);
            res.TargetTaskId = sess.TaskId;
            res.NavigateKey = PluginKeyName;
            res.NavigateLabel = "查看平面预览";

            if (exported != null)
            {
                res.OutputFolder = exported.OutputDirectory ?? "";
                if (!string.IsNullOrWhiteSpace(exported.PreviewPngPath))
                    res.PreviewPaths.Add(exported.PreviewPngPath);
                data["exportedFiles"] = exported.WrittenFiles;
                data["svgPath"] = exported.SvgPath ?? "";
                res.Message += " 已导出至：" + exported.OutputDirectory;
            }
            return res;
        }

        private AiToolResult ExecuteGenerateImageTool(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            PackagingDesignSession sess = ResolveSession(args, true);
            if (sess == null)
                return AiToolResult.Fail("无法创建或打开「包装设计」任务标签。");

            bool autoSync = GetArgBool(args, true, "autoSyncDieline");
            bool force = GetArgBool(args, false, "force");

            DesignClarificationResult clarification = null;
            bool hasApiKey = RunOnUi(delegate
            {
                if (autoSync && !sess.HasDieline)
                    sess.TrySyncActiveDieline(false, true);

                sess.ApplyConfigureParameters(args);
                if (HasArg(args, "attachDielineRef"))
                    sess.Brief.AttachDielineBlueprintAsRef = GetArgBool(args, true, "attachDielineRef");

                clarification = sess.AnalyzeBriefNow();
                sess.ReloadApiConfigFromDisk();
                sess.ActiveRightTab = "generate";
                if (!sess.HasEffectiveApiKey())
                {
                    return false;
                }
                return true;
            });

            // Strict "不懂就问" Clarification Gate BEFORE calling image model (even when key check/credits apply):
            // If brief has unresolved placeholders or missing core direction and user hasn't confirmed or passed force=true,
            // return structured needs_clarification=true + concise questions so AI asks the user in chat FIRST!
            if (!force && !sess.Brief.BriefConfirmedByUser && clarification != null && clarification.NeedsClarification)
            {
                Dictionary<string, object> qData = BuildSessionSummaryData(sess);
                ApplyClarificationFieldsToData(clarification, qData);
                qData["needs_clarification"] = true;
                qData["questions"] = clarification.Questions ?? new List<string>();
                qData["blocked_before_generation"] = true;
                qData["recommended_next_action"] = "ask_clarification";
                StringBuilder qSb = new StringBuilder();
                qSb.AppendLine("在调用生图模型前，发现还有关键需求尚未明确，请先向用户简短确认以下问题（用户确认后再传 briefConfirmed=true 生成）：");
                if (clarification.Questions != null && clarification.Questions.Count > 0)
                {
                    for (int i = 0; i < clarification.Questions.Count; i++)
                        qSb.AppendLine("- " + clarification.Questions[i]);
                }
                if (clarification.DirectionOptions != null && clarification.DirectionOptions.Count > 0)
                {
                    qSb.AppendLine();
                    qSb.AppendLine("参考差异化方案：");
                    for (int i = 0; i < clarification.DirectionOptions.Count; i++)
                    {
                        DesignDirectionOption opt = clarification.DirectionOptions[i];
                        if (opt == null) continue;
                        qSb.Append("• ").Append(opt.Title);
                        if (!string.IsNullOrWhiteSpace(opt.Subtitle))
                            qSb.Append(" — ").Append(opt.Subtitle);
                        qSb.AppendLine();
                    }
                }
                AiToolResult askRes = AiToolResult.Ok(qSb.ToString().TrimEnd(), qData);
                askRes.TargetTaskId = sess.TaskId;
                askRes.NavigateKey = PluginKeyName;
                askRes.NavigateLabel = "打开包装设计";
                return askRes;
            }

            if (!hasApiKey)
            {
                AiToolResult needKey = AiToolResult.Fail(
                    "未配置图像引擎密钥。请打开「设置 → AI → 图像引擎」（默认已预置「OpenAI 兼容 / API 中转站」与「gpt-image-2.6」），填入您的中转 API Key 或勾选复用主 AI 密钥保存后再试；也可直接点击【生成】页的「前往设置配置」按钮。");
                needKey.TargetTaskId = sess.TaskId;
                needKey.NavigateKey = PluginKeyName;
                needKey.NavigateLabel = "前往设置 → AI → 图像引擎";
                needKey.Data["needsApiKey"] = true;
                needKey.Data["settingsSection"] = SettingsWindow.SectionAiImage;
                ApplyClarificationFieldsToData(clarification, needKey.Data);
                return needKey;
            }

            if (progress != null)
                progress("AI 专项设计师协同绘制中，正在调用图像引擎…");

            ImageGenerationResponse resp = AwaitOnHost(
                delegate { return sess.GenerateAiAsync(progress, ct); },
                ct);

            if (resp == null || !resp.Success)
            {
                AiToolResult fail = AiToolResult.Fail("AI 生成包装设计图失败：" + (resp != null && !string.IsNullOrWhiteSpace(resp.ErrorMessage) ? resp.ErrorMessage : "未知错误"));
                fail.TargetTaskId = sess.TaskId;
                fail.NavigateKey = PluginKeyName;
                fail.NavigateLabel = "查看包装设计";
                return fail;
            }

            Dictionary<string, object> data = BuildSessionSummaryData(sess, true);
            data["provider"] = resp.ProviderName ?? "";
            data["model"] = resp.ModelName ?? "";
            data["elapsedMs"] = resp.ElapsedMs;
            data["generatedCount"] = resp.Images != null ? resp.Images.Count : 0;
            data["promptUsed"] = resp.PromptUsed ?? "";
            data["used_retouched_product"] = sess.LatestFlatBitmap != null && sess.LatestFlatBitmap.UsedRetouchedProduct;
            data["flat_bitmap_path"] = sess.LatestFlatBitmap != null ? (sess.LatestFlatBitmap.BitmapFilePath ?? "") : "";
            data["curved_svg_path"] = sess.LastCurvedSvgPath ?? "";
            data["outlined_curve_count"] = sess.LastOutlinedCurveCount;
            data["vectorized_motif_count"] = sess.LastVectorizedMotifCount;
            data["bitmap_optimization_summary"] = sess.LastBitmapOptimization != null ? (sess.LastBitmapOptimization.Summary ?? "") : "";
            ApplyClarificationFieldsToData(clarification, data);

            string modeLabel = sess.Brief.Mode == PackagingGenerationMode.FlatDielineArtwork ? "2D 包装平面位图与矢量转曲合版稿" : "包装预览图";
            string curveNote = (sess.Brief.Mode == PackagingGenerationMode.FlatDielineArtwork && sess.LastOutlinedCurveCount > 0)
                ? ("，已自动完成位图亮暗区排版优化并转为 " + sess.LastOutlinedCurveCount + " 条矢量曲线路径（零 <text> 字体依赖）")
                : "";
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "已使用 {0}（{1}）成功生成 {2} 张{3}（耗时 {4:0.1}s）{5}。",
                resp.ProviderName ?? "中转站 API",
                resp.ModelName ?? "",
                resp.Images != null ? resp.Images.Count : 0,
                modeLabel,
                resp.ElapsedMs / 1000.0,
                curveNote);

            AiToolResult okRes = AiToolResult.Ok(msg, data);
            okRes.TargetTaskId = sess.TaskId;
            okRes.NavigateKey = PluginKeyName;
            okRes.NavigateLabel = "查看包装设计";
            okRes.OutputFolder = sess.LastOutputDir ?? "";

            RunOnUi(delegate
            {
                int count = resp.Images != null ? resp.Images.Count : 0;
                for (int i = 0; i < sess.Gallery.Count && i < count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(sess.Gallery[i].FilePath) && File.Exists(sess.Gallery[i].FilePath))
                        okRes.PreviewPaths.Add(sess.Gallery[i].FilePath);
                }
            });

            return okRes;
        }

        private static void AppendImageApiGuidanceHint(Dictionary<string, object> data, ref string msg)
        {
            if (data == null)
                return;
            bool apiReady = data.ContainsKey("image_api_ready") && (data["image_api_ready"] is bool) && (bool)data["image_api_ready"];
            if (apiReady && data.ContainsKey("next_step_hint"))
            {
                string hint = Convert.ToString(data["next_step_hint"], CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(hint))
                    msg += "\n" + hint;
            }
        }

        private void AppendClarificationAdvice(PackagingDesignSession sess, Dictionary<string, object> data, ref string msg)
        {
            DesignClarificationResult clar = RunOnUi(delegate { return sess.EvaluateClarifications(); });
            ApplyClarificationFieldsToData(clar, data);
            if (clar != null && clar.NeedsClarification && clar.Questions != null && clar.Questions.Count > 0)
            {
                msg += "\n建议先向用户确认：\n- " + string.Join("\n- ", clar.Questions.ToArray());
            }
        }

        private static void ApplyClarificationFieldsToData(DesignClarificationResult clar, Dictionary<string, object> data)
        {
            if (data == null)
                return;
            if (clar == null)
            {
                data["needs_clarification"] = false;
                data["clarifying_questions"] = new List<string>();
                data["missing_hints"] = new List<string>();
                data["suggested_prompts"] = new List<string>();
                data["readiness_score"] = 0;
                data["matched_industry_id"] = "";
                data["matched_industry_name"] = "";
                data["structured_questions"] = new List<Dictionary<string, object>>();
                data["design_options"] = new List<Dictionary<string, object>>();
                return;
            }
            data["needs_clarification"] = clar.NeedsClarification;
            data["clarifying_questions"] = clar.Questions ?? new List<string>();
            data["missing_hints"] = clar.MissingHints ?? new List<string>();
            data["missing_critical_fields"] = clar.MissingCriticalFields ?? new List<string>();
            data["has_uploaded_product_photo"] = clar.HasUploadedProductPhoto;
            data["needs_product_retouch"] = clar.NeedsProductRetouch;
            data["brand_or_product_is_placeholder"] = clar.BrandOrProductIsPlaceholder;
            data["recommended_pipeline_summary"] = clar.RecommendedPipelineSummary ?? "";
            data["suggested_prompts"] = clar.SuggestedPrompts ?? new List<string>();
            data["readiness_score"] = clar.ReadinessScore;
            data["matched_industry_id"] = clar.MatchedIndustryId ?? "";
            data["matched_industry_name"] = clar.MatchedIndustryName ?? "";

            List<Dictionary<string, object>> sqList = new List<Dictionary<string, object>>();
            if (clar.StructuredQuestions != null)
            {
                for (int i = 0; i < clar.StructuredQuestions.Count; i++)
                {
                    DesignInquiryQuestion q = clar.StructuredQuestions[i];
                    if (q == null) continue;
                    Dictionary<string, object> qObj = new Dictionary<string, object>();
                    qObj["key"] = q.Key ?? "";
                    qObj["prompt"] = q.Prompt ?? "";
                    qObj["choices"] = q.Choices != null ? new List<string>(q.Choices) : new List<string>();
                    qObj["selectedChoice"] = q.SelectedChoice ?? "";
                    sqList.Add(qObj);
                }
            }
            data["structured_questions"] = sqList;

            List<Dictionary<string, object>> optList = new List<Dictionary<string, object>>();
            if (clar.DirectionOptions != null)
            {
                for (int i = 0; i < clar.DirectionOptions.Count; i++)
                {
                    DesignDirectionOption opt = clar.DirectionOptions[i];
                    if (opt == null) continue;
                    Dictionary<string, object> optObj = new Dictionary<string, object>();
                    optObj["id"] = opt.Id ?? "";
                    optObj["title"] = opt.Title ?? "";
                    optObj["subtitle"] = opt.Subtitle ?? "";
                    optObj["promptSnippet"] = opt.PromptSnippet ?? "";
                    optObj["textureMode"] = opt.TextureMode ?? "auto";
                    optObj["layoutDirection"] = opt.LayoutDirection ?? "auto";
                    optObj["primaryHex"] = opt.PrimaryHex ?? "";
                    optObj["accentHex"] = opt.AccentHex ?? "";
                    optObj["preferAiCover"] = opt.PreferAiCover;
                    optList.Add(optObj);
                }
            }
            data["design_options"] = optList;
        }

        private PackagingDesignSession ResolveSession(Dictionary<string, object> args, bool createIfMissing)
        {
            string boundTaskId = GetArgString(args, "_targetTaskId", "targetTaskId");
            if (!string.IsNullOrWhiteSpace(boundTaskId) && HostV2 != null)
            {
                PackagingDesignSession bound = HostV2.GetTaskSession(boundTaskId.Trim()) as PackagingDesignSession;
                if (bound != null)
                    return bound;
            }

            if (HostV2 != null)
            {
                if (!createIfMissing)
                {
                    PackagingDesignSession active = HostV2.ActiveSession as PackagingDesignSession;
                    if (active != null)
                        return active;
                    if (HostV2.PluginManager != null)
                        return HostV2.PluginManager.GetMostRecentSession(PluginKeyName) as PackagingDesignSession;
                    return null;
                }

                return RunOnUi(delegate
                {
                    return HostV2.OpenOrFocusTool(PluginKeyName) as PackagingDesignSession;
                });
            }

            if (_headlessSession == null && createIfMissing)
            {
                _headlessSession = RunOnUi(delegate
                {
                    SettingsStore st = Host != null ? (Host.GetSettings() as SettingsStore) : null;
                    string outRoot = Host != null ? Host.OutputRoot : "";
                    ToolTaskContext ctx = new ToolTaskContext(PluginKeyName, Host, st, outRoot, GetFactoryDefaults(), null);
                    return new PackagingDesignSession(ctx, this);
                });
            }
            return _headlessSession;
        }

        private Dictionary<string, object> BuildSessionSummaryData(PackagingDesignSession sess)
        {
            return BuildSessionSummaryData(sess, false);
        }

        private Dictionary<string, object> BuildSessionSummaryData(PackagingDesignSession sess, bool justRenderedFlat)
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            RunOnUi(delegate
            {
                sess.ReloadApiConfigFromDisk();
                bool imageApiReady = sess.HasEffectiveApiKey();
                string imageModel = string.IsNullOrWhiteSpace(sess.ApiConfig.Model)
                    ? PackagingApiConfigStore.DefaultImageModel
                    : sess.ApiConfig.Model.Trim();
                int subBoxCount = sess.GetSubBoxCount();
                bool hasProductPhoto = sess.HasReferenceRole(ReferenceImageRole.ProductPhoto);
                bool hasBrandLogo = sess.HasReferenceRole(ReferenceImageRole.BrandLogo);
                List<DistilledSampleBenchmark> benchmarks = sess.GetMatchedBenchmarks(2);
                DesignClarificationResult clar = sess.EvaluateClarifications();
                bool needsClarification = clar != null && clar.NeedsClarification;

                List<Dictionary<string, object>> bmList = new List<Dictionary<string, object>>();
                for (int i = 0; i < benchmarks.Count; i++)
                {
                    DistilledSampleBenchmark bm = benchmarks[i];
                    if (bm == null) continue;
                    Dictionary<string, object> bmObj = new Dictionary<string, object>();
                    bmObj["id"] = bm.Id ?? "";
                    bmObj["name"] = bm.Name ?? "";
                    bmObj["source"] = bm.ReferenceSource ?? "";
                    bmObj["palette"] = (bm.GroundHex ?? "") + " / " + (bm.SecondaryHex ?? "") + " / " + (bm.AccentHex ?? "") + " / " + (bm.InkHex ?? "");
                    bmObj["photoTreatment"] = bm.PhotoTreatment ?? "";
                    bmObj["finishCraft"] = bm.FinishCraft ?? "";
                    bmList.Add(bmObj);
                }

                string recommendedAction;
                if (!sess.Brief.BriefConfirmedByUser && needsClarification)
                    recommendedAction = "ask_clarification";
                else if (imageApiReady && hasProductPhoto && !sess.HasRetouchedProduct)
                    recommendedAction = "call_retouch_product";
                else if (imageApiReady && !sess.HasGeneratedFlatBitmap)
                    recommendedAction = "call_generate_image";
                else if (!sess.HasCurvedSvgOutput)
                    recommendedAction = "call_optimize_and_outline";
                else
                    recommendedAction = "pipeline_completed";

                data["taskId"] = sess.TaskId;
                data["pipeline_stage"] = sess.PipelineStage.ToString();
                data["pipeline_stage_label"] = sess.PipelineStageLabel;
                data["has_retouched_product"] = sess.HasRetouchedProduct;
                data["has_flat_bitmap"] = sess.HasGeneratedFlatBitmap;
                data["has_curved_output"] = sess.HasCurvedSvgOutput;
                data["outlined_curve_count"] = sess.LastOutlinedCurveCount;
                data["vectorized_motif_count"] = sess.LastVectorizedMotifCount;
                data["curved_svg_path"] = sess.LastCurvedSvgPath ?? "";
                data["hasDieline"] = sess.HasDieline;
                data["dielineBadge"] = sess.FormatDielineBadgeText();
                data["sub_box_count"] = subBoxCount;
                data["has_product_photo"] = hasProductPhoto;
                data["has_brand_logo"] = hasBrandLogo;
                if (sess.HasDieline)
                {
                    data["boxCode"] = sess.Dieline.BoxCode ?? "";
                    data["boxName"] = sess.Dieline.BoxName ?? "";
                    data["lengthMm"] = sess.Dieline.LengthMm;
                    data["widthMm"] = sess.Dieline.WidthMm;
                    data["heightMm"] = sess.Dieline.HeightMm;
                    data["flatWidthMm"] = sess.Dieline.FlatWidthMm;
                    data["flatHeightMm"] = sess.Dieline.FlatHeightMm;
                    data["panelZonesCount"] = sess.Dieline.PanelZones != null ? sess.Dieline.PanelZones.Count : 0;
                }
                data["category"] = sess.Brief.CategoryKey ?? "";
                data["productName"] = sess.Brief.ProductName ?? "";
                data["modelCode"] = sess.Brief.ModelCode ?? "";
                data["brandName"] = sess.Brief.BrandName ?? "";
                data["layout_template"] = sess.Brief.LayoutTemplateKey ?? PackagingPresets.PromptDrivenKey;
                data["style"] = sess.Brief.StyleKey ?? PackagingPresets.PromptDrivenKey;
                data["textureMode"] = sess.Brief.TextureMode ?? "auto";
                data["layoutDirection"] = sess.Brief.LayoutDirection ?? "auto";
                data["briefConfirmed"] = sess.Brief.BriefConfirmedByUser;
                data["certifications"] = sess.Brief.GetEffectiveCertificationIds();
                data["enabled_agents"] = new List<string>(sess.Brief.EnabledAgentKeys);
                data["enabledAgents"] = new List<string>(sess.Brief.EnabledAgentKeys);
                data["customPrompt"] = sess.Brief.CustomPrompt ?? "";
                data["mode"] = sess.Brief.Mode.ToString();
                data["referenceCount"] = sess.ReferenceImages.Count;
                data["galleryCount"] = sess.Gallery.Count;
                data["hasEffectiveApiKey"] = imageApiReady;
                data["apiModel"] = imageModel;
                data["image_api_ready"] = imageApiReady;
                data["image_model"] = imageModel;
                data["matched_benchmarks"] = bmList;
                data["recommended_next_action"] = recommendedAction;
                data["next_step_hint"] = imageApiReady
                    ? ("2D 结构预览已更新；当前图像引擎已就绪（" + imageModel + "），如需商业级高精度主封面艺术画面，建议调用 packdesign_generate_image 生成最终包装稿，避免反复微调离线排版。")
                    : "2D 离线平面排版已更新；若需调用外部图像引擎生成商业级艺术画面，可引导用户前往「设置 → AI → 图像引擎」配置密钥。";
                ApplyClarificationFieldsToData(clar, data);
            });
            return data;
        }

        private Dispatcher GetDispatcher()
        {
            if (Host != null && Host.OwnerWindow != null)
                return Host.OwnerWindow.Dispatcher;
            if (Application.Current != null)
                return Application.Current.Dispatcher;
            return null;
        }

        private T RunOnUi<T>(Func<T> func)
        {
            Dispatcher d = GetDispatcher();
            if (d == null || d.CheckAccess())
                return func();
            return d.Invoke(func);
        }

        private void RunOnUi(Action action)
        {
            Dispatcher d = GetDispatcher();
            if (d == null || d.CheckAccess())
            {
                action();
                return;
            }
            d.Invoke(action);
        }

        private T AwaitOnHost<T>(Func<Task<T>> startAsync, CancellationToken ct)
        {
            Dispatcher d = GetDispatcher();
            if (d == null || d.CheckAccess())
            {
                Task<T> task = startAsync();
                if (!task.IsCompleted && d != null)
                {
                    DispatcherFrame frame = new DispatcherFrame();
                    task.ContinueWith(delegate { frame.Continue = false; });
                    Dispatcher.PushFrame(frame);
                }
                return UnwrapTaskResult(task);
            }

            Task<T> remote = d.Invoke(startAsync);
            remote.Wait(ct);
            return UnwrapTaskResult(remote);
        }

        private static T UnwrapTaskResult<T>(Task<T> task)
        {
            try
            {
                return task.GetAwaiter().GetResult();
            }
            catch (AggregateException aex)
            {
                if (aex.InnerExceptions.Count > 0)
                    throw aex.InnerExceptions[0];
                throw;
            }
        }

        private static bool HasArg(Dictionary<string, object> args, params string[] keys)
        {
            if (args == null || keys == null)
                return false;
            for (int i = 0; i < keys.Length; i++)
            {
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (string.Equals(kv.Key, keys[i], StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        private static string GetArgString(Dictionary<string, object> args, params string[] keys)
        {
            if (args == null || keys == null)
                return null;
            for (int i = 0; i < keys.Length; i++)
            {
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (string.Equals(kv.Key, keys[i], StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                        return Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                }
            }
            return null;
        }

        private static bool GetArgBool(Dictionary<string, object> args, bool fallback, params string[] keys)
        {
            if (args == null || keys == null)
                return fallback;
            for (int i = 0; i < keys.Length; i++)
            {
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (string.Equals(kv.Key, keys[i], StringComparison.OrdinalIgnoreCase) && kv.Value != null)
                    {
                        bool parsed;
                        if (OutputPathGuard.TryConvertBool(kv.Value, out parsed))
                            return parsed;
                    }
                }
            }
            return fallback;
        }

        private static string[] GetArgStringArray(Dictionary<string, object> args, params string[] keys)
        {
            if (args == null || keys == null)
                return new string[0];
            for (int i = 0; i < keys.Length; i++)
            {
                foreach (KeyValuePair<string, object> kv in args)
                {
                    if (!string.Equals(kv.Key, keys[i], StringComparison.OrdinalIgnoreCase) || kv.Value == null)
                        continue;

                    string single = kv.Value as string;
                    if (single != null)
                        return string.IsNullOrWhiteSpace(single) ? new string[0] : new string[] { single.Trim() };

                    IEnumerable en = kv.Value as IEnumerable;
                    if (en != null)
                    {
                        List<string> list = new List<string>();
                        foreach (object item in en)
                        {
                            if (item == null) continue;
                            string s = Convert.ToString(item, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrWhiteSpace(s))
                                list.Add(s.Trim());
                        }
                        return list.ToArray();
                    }
                }
            }
            return new string[0];
        }

        private sealed class PackDesignDelegateAiTool : IAiTool
        {
            private readonly string _name;
            private readonly string _description;
            private readonly string _schema;
            private readonly AiToolSafety _safety;
            private readonly string _pluginKey;
            private readonly Func<Dictionary<string, object>, Action<string>, CancellationToken, AiToolResult> _execute;

            public PackDesignDelegateAiTool(
                string name,
                string description,
                string schema,
                AiToolSafety safety,
                string pluginKey,
                Func<Dictionary<string, object>, Action<string>, CancellationToken, AiToolResult> execute)
            {
                _name = name;
                _description = description;
                _schema = schema;
                _safety = safety;
                _pluginKey = pluginKey;
                _execute = execute;
            }

            public string Name { get { return _name; } }
            public string Description { get { return _description; } }
            public string ParametersJsonSchema { get { return _schema; } }
            public AiToolSafety Safety { get { return _safety; } }
            public string PluginKey { get { return _pluginKey; } }

            public AiConfirmationSpec BuildConfirmation(Dictionary<string, object> args)
            {
                return null;
            }

            public AiToolResult Execute(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
            {
                return _execute(args ?? new Dictionary<string, object>(), progress, ct);
            }
        }
    }
}
