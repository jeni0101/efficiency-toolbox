using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
    /// 离线 2D 刀线平面排版及统一「设置 → AI → 生图 API」（默认 gpt-image-2.6）生图能力。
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
                Description = "向生图 API 请求的目标图像尺寸",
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
                Label = "AI 生图时自动附带刀线结构图",
                Group = "预览与参考",
                Description = "将当前同步的刀线蓝图一并作为多图参考发送给生图模型",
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
                    "4. 配置生图 API：点击「设置 → AI → 生图 API」（或在【生成】页点「前往设置配置」），默认即「OpenAI 兼容 / API 中转站」+「gpt-image-2.6」；粘贴中转域名、点击「拉取可用模型」或「+ 存为常用」自定义模型名，填入 API Key（Windows DPAPI 本地加密）并测试保存。",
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
                "将当前活动「包装刀线」标签同步到「包装设计」（或加载本地 .json），返回同步结果以及当前设计是否缺少明确创意/认证信息的澄清建议（needs_clarification / clarifying_questions）。若用户需求含糊（如仅说「帮我设计这个包装」），请先依据 clarifying_questions 简短追问用户。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"jsonPath\":{\"type\":\"string\",\"description\":\"可选，本地刀线 .json 参数文件路径；留空则同步当前打开的包装刀线标签\"},"
                    + "\"specJson\":{\"type\":\"string\",\"description\":\"可选，直接传入刀线参数 JSON 字符串\"},"
                    + "\"renderFlat\":{\"type\":\"boolean\",\"description\":\"同步后是否立即刷新离线 2D 刀线平面预览（默认 true）\"}"
                    + "}}",
                AiToolSafety.AutoRun,
                PluginKeyName,
                ExecuteSyncDielineTool));

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_configure",
                "配置「包装设计」的自由设计提示词（customPrompt，最高优先级）、产品品类、文案、可选排版灵感（layout_template，默认 prompt_driven）、可选视觉氛围（style，默认 prompt_driven）、认证图标列表（certifications，支持 16 枚标准码如 ce/fcc/rohs/ccc/ukca/weee/bluetooth/usbc/hires/recycle/keep_dry/fragile/this_side_up/pse/kc/fsc）及参考图，并返回 needs_clarification / clarifying_questions 供不确定时追问用户。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"customPrompt\":{\"type\":\"string\",\"description\":\"用户自由描述的包装视觉、构图、色调、材质提示词（核心最高优先级）\"},"
                    + "\"category\":{\"type\":\"string\",\"description\":\"产品品类，如 蓝牙耳机 / 鼠标 / 键盘 / 充电器 / 穿戴 / 美妆 / 食品 / 自定义\"},"
                    + "\"productName\":{\"type\":\"string\",\"description\":\"产品名称\"},"
                    + "\"modelCode\":{\"type\":\"string\",\"description\":\"型号 / SKU\"},"
                    + "\"brandName\":{\"type\":\"string\",\"description\":\"品牌名称\"},"
                    + "\"tagline\":{\"type\":\"string\",\"description\":\"主标语 / 副标题\"},"
                    + "\"sellingPoints\":{\"type\":\"string\",\"description\":\"核心卖点（换行或分号分隔）\"},"
                    + "\"specSummary\":{\"type\":\"string\",\"description\":\"底部规格参数文案\"},"
                    + "\"layout_template\":{\"type\":\"string\",\"description\":\"可选排版结构灵感：prompt_driven（默认跟随提示词） / swiss_minimal / modern_tech / gaming_cyber / matte_luxury / industrial_grid / eco_kraft\"},"
                    + "\"style\":{\"type\":\"string\",\"description\":\"可选视觉氛围灵感：prompt_driven（默认跟随提示词） / tech_white / gaming_dark / matte_luxury / vibrant_pop / kraft_eco / fresh_guochao\"},"
                    + "\"certifications\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"勾选的认证与包装标识代码列表（也可传逗号分隔字符串），如 [\\\"ce\\\",\\\"fcc\\\",\\\"rohs\\\",\\\"weee\\\",\\\"bluetooth\\\"]\"},"
                    + "\"certificationPreset\":{\"type\":\"string\",\"description\":\"可选认证预设快捷组：cn_digital / eu_us_export / jp_kr_export / logistics_basic / audio_flagship\"},"
                    + "\"primaryColorHex\":{\"type\":\"string\",\"description\":\"可选主背景色 Hex（留空则跟随提示词）\"},"
                    + "\"accentColorHex\":{\"type\":\"string\",\"description\":\"可选点缀色 Hex（留空则跟随提示词）\"},"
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
                "在当前同步的包装刀线结构内即时离线渲染高质感 2D 包装平面排版预览（含已勾选的矢量认证图标与条码，零 API 费用），可选导出 PNG 与含矢量认证图标的 1:1 毫米刀线 SVG。",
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
                "调用用户在「设置 → AI → 生图 API」中配置的生图接口（默认 OpenAI 兼容中转站 + gpt-image-2.6，支持自定义模型），以用户提示词为核心主导生成 2D 刀线平面包装设计稿（默认 flat）。若用户需求过于模糊（needs_clarification=true 且未传 force=true），将返回 clarifying_questions 提示先向用户确认，避免盲目扣费生图；若未配置密钥则引导至「设置 → AI → 生图 API」。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"prompt\":{\"type\":\"string\",\"description\":\"可选覆盖或补充的自由设计提示词（核心最高优先级）\"},"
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

            Dictionary<string, object> data = BuildSessionSummaryData(sess);
            string msg = "已同步包装刀线至「包装设计」：" + sess.FormatDielineBadgeText()
                + "（展开 " + PackagingDesignSession.FormatMm(sess.Dieline.FlatWidthMm)
                + "×" + PackagingDesignSession.FormatMm(sess.Dieline.FlatHeightMm) + " mm，"
                + (sess.Dieline.PanelZones != null ? sess.Dieline.PanelZones.Count : 0) + " 个面区）"
                + (renderFlat ? "，并已刷新 2D 刀线平面预览。" : "。");

            AppendClarificationAdvice(sess, data, ref msg);

            AiToolResult res = AiToolResult.Ok(msg, data);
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

            Dictionary<string, object> data = BuildSessionSummaryData(sess);
            ProductCategoryPreset cat = PackagingPresets.GetCategory(sess.Brief.CategoryKey);
            LayoutTemplatePreset tpl = PackagingPresets.GetLayoutTemplate(sess.Brief.LayoutTemplateKey);
            string certCodes = PackagingCertIcons.FormatShortCodes(sess.Brief.GetEffectiveCertificationIds());

            string msg = "已更新「包装设计」参数：" + cat.DisplayName
                + " · " + (string.IsNullOrWhiteSpace(sess.Brief.ProductName) ? "未命名产品" : sess.Brief.ProductName)
                + " · 排版「" + tpl.DisplayName + "」"
                + (string.IsNullOrEmpty(certCodes) ? "" : (" · 认证[" + certCodes + "]"))
                + (sess.HasDieline ? (" · 刀线 " + sess.FormatDielineBadgeText()) : " · 尚未同步刀线")
                + (renderFlat ? "，已刷新 2D 平面排版预览。" : "。");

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

            Dictionary<string, object> data = BuildSessionSummaryData(sess);
            data["pixelWidth"] = rendered.PixelWidth;
            data["pixelHeight"] = rendered.PixelHeight;
            data["canvasMmWidth"] = rendered.CanvasMmWidth;
            data["canvasMmHeight"] = rendered.CanvasMmHeight;

            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "已生成 2D 刀线平面包装预览（{0}×{1} px，画幅 {2}×{3} mm{4}）。",
                rendered.PixelWidth,
                rendered.PixelHeight,
                PackagingDesignSession.FormatMm(rendered.CanvasMmWidth),
                PackagingDesignSession.FormatMm(rendered.CanvasMmHeight),
                sess.HasDieline ? (" · " + sess.FormatDielineBadgeText()) : "");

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

                clarification = sess.EvaluateClarifications();
                sess.ReloadApiConfigFromDisk();
                sess.ActiveRightTab = "generate";
                if (!sess.HasEffectiveApiKey())
                {
                    return false;
                }
                return true;
            });

            if (!hasApiKey)
            {
                AiToolResult needKey = AiToolResult.Fail(
                    "尚未配置生图 API 密钥。请打开「设置 → AI → 生图 API」（默认已预置「OpenAI 兼容 / API 中转站」与「gpt-image-2.6」），填入您的中转 API Key 或勾选复用主 AI 密钥保存后再试；也可直接点击【生成】页的「前往设置配置」按钮。");
                needKey.TargetTaskId = sess.TaskId;
                needKey.NavigateKey = PluginKeyName;
                needKey.NavigateLabel = "前往设置 → AI → 生图 API";
                needKey.Data["needsApiKey"] = true;
                needKey.Data["settingsSection"] = SettingsWindow.SectionAiImage;
                ApplyClarificationFieldsToData(clarification, needKey.Data);
                return needKey;
            }

            // If user gave a vague request without creative prompt and didn't pass force=true, ask concise clarifying questions instead of blindly spending image credits
            if (!force && clarification != null && clarification.NeedsClarification && string.IsNullOrWhiteSpace(sess.Brief.CustomPrompt))
            {
                Dictionary<string, object> qData = BuildSessionSummaryData(sess);
                ApplyClarificationFieldsToData(clarification, qData);
                string qMsg = "在调用生图模型前，先向您确认以下几个关键设计方向（也可以直接告诉我偏好，我马上生成）：\n"
                    + string.Join("\n", clarification.Questions.ToArray());
                AiToolResult askRes = AiToolResult.Ok(qMsg, qData);
                askRes.TargetTaskId = sess.TaskId;
                askRes.NavigateKey = PluginKeyName;
                askRes.NavigateLabel = "打开包装设计";
                return askRes;
            }

            if (progress != null)
                progress("4 位 AI 设计师协同绘制中，正在调用生图 API…");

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

            Dictionary<string, object> data = BuildSessionSummaryData(sess);
            data["provider"] = resp.ProviderName ?? "";
            data["model"] = resp.ModelName ?? "";
            data["elapsedMs"] = resp.ElapsedMs;
            data["generatedCount"] = resp.Images != null ? resp.Images.Count : 0;
            data["promptUsed"] = resp.PromptUsed ?? "";
            ApplyClarificationFieldsToData(clarification, data);

            string modeLabel = sess.Brief.Mode == PackagingGenerationMode.FlatDielineArtwork ? "2D 刀线平面设计稿" : "包装预览图";
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "已使用 {0}（{1}）成功生成 {2} 张{3}（耗时 {4:0.1}s）。",
                resp.ProviderName ?? "中转站 API",
                resp.ModelName ?? "",
                resp.Images != null ? resp.Images.Count : 0,
                modeLabel,
                resp.ElapsedMs / 1000.0);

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
                return;
            }
            data["needs_clarification"] = clar.NeedsClarification;
            data["clarifying_questions"] = clar.Questions ?? new List<string>();
            data["missing_hints"] = clar.MissingHints ?? new List<string>();
            data["suggested_prompts"] = clar.SuggestedPrompts ?? new List<string>();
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
            Dictionary<string, object> data = new Dictionary<string, object>();
            RunOnUi(delegate
            {
                data["taskId"] = sess.TaskId;
                data["hasDieline"] = sess.HasDieline;
                data["dielineBadge"] = sess.FormatDielineBadgeText();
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
                data["certifications"] = sess.Brief.GetEffectiveCertificationIds();
                data["customPrompt"] = sess.Brief.CustomPrompt ?? "";
                data["mode"] = sess.Brief.Mode.ToString();
                data["referenceCount"] = sess.ReferenceImages.Count;
                data["galleryCount"] = sess.Gallery.Count;
                data["hasEffectiveApiKey"] = sess.HasEffectiveApiKey();
                data["apiModel"] = sess.ApiConfig.Model ?? PackagingApiConfigStore.DefaultImageModel;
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
