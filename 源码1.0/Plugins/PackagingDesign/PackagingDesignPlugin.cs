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
    /// 提效工具箱 1.0 外部热插拔插件：「包装设计」(Plugins\PackagingDesignPlugin.dll)。
    /// 同步「包装刀线」结构，提供离线 2D 刀线平面排版、多参考图管理、独立 DPAPI 生图 API 配置及 AI 3D/平面效果图生成。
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
                Summary = "同步当前包装刀线，零费用生成 2D 刀线平面稿，并支持多参考图与自定义生图 API 生成 AI 3D 立体效果图",
                IconGeoKey = "IconGeoPackDesign",
                EmptyIconGeoKey = "IconGeoPackDesign",
                EmptyHintText = "点击「同步当前刀线」或拖入产品实拍图 / 刀线 .json 开始包装设计",
                HelpTopicId = HelpTopicOverviewId,
                Shortcut = "",
                Keywords = new string[]
                {
                    "包装设计", "包装效果图", "3D包装", "立体效果图", "平面设计", "刀线贴图",
                    "盒面设计", "生图", "mockup", "packaging", "蓝牙耳机", "鼠标", "键盘"
                },
                SupportedExtensions = new string[] { ".png", ".jpg", ".jpeg", ".webp", ".json" },
                Order = 42,
                Version = "1.1.0",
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
                Description = "新建包装设计标签时的默认产品品类与示例文案",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "earbuds",
                RequiresManualSave = true,
                Options = catOpts
            });

            List<PluginSettingOption> styleOpts = new List<PluginSettingOption>();
            for (int i = 0; i < PackagingPresets.VisualStyles.Length; i++)
                styleOpts.Add(new PluginSettingOption(PackagingPresets.VisualStyles[i].Key, PackagingPresets.VisualStyles[i].DisplayName));

            list.Add(new PluginSettingSchema
            {
                Key = "defaultStyle",
                Label = "默认视觉风格",
                Group = "包装内容默认",
                Description = "新建任务时默认选中的包装配色与工艺风格",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "tech_white",
                RequiresManualSave = true,
                Options = styleOpts
            });

            List<PluginSettingOption> angleOpts = new List<PluginSettingOption>();
            for (int i = 0; i < PackagingPresets.RenderAngles.Length; i++)
                angleOpts.Add(new PluginSettingOption(PackagingPresets.RenderAngles[i].Key, PackagingPresets.RenderAngles[i].DisplayName));

            list.Add(new PluginSettingSchema
            {
                Key = "defaultAngle",
                Label = "默认 3D 棚拍视角",
                Group = "AI 生成默认",
                Description = "AI 生成 3D 立体效果图时的默认构图角度",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "angle_45",
                RequiresManualSave = true,
                Options = angleOpts
            });

            list.Add(new PluginSettingSchema
            {
                Key = "defaultMode",
                Label = "默认生成模式",
                Group = "AI 生成默认",
                Description = "新建任务时默认选中的 AI 生成模式",
                Kind = PluginSettingKind.Choice,
                DefaultValue = "3d",
                RequiresManualSave = true,
                Options = new List<PluginSettingOption>
                {
                    new PluginSettingOption("3d", "3D 立体效果图"),
                    new PluginSettingOption("flat", "刀线平面美术稿")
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

            list.Add(new PluginSettingSchema
            {
                Key = "includeComplianceIcons",
                Label = "默认附带背面合规标识与条码占位",
                Group = "预览与参考",
                Description = "离线 2D 平面稿排版时在背面自动生成 CE / RoHS 与条码占位块",
                Kind = PluginSettingKind.CheckBox,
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
                Title = "包装设计：刀线同步、参考图、自定义 API 与 2D/3D 效果图导出",
                Summary = "直接衔接「包装刀线」结果，零 API 费用离线生成 2D 刀线平面排版，或接入自定义生图 API 生成商业级 3D 包装效果图。",
                Steps = new List<string>
                {
                    "1. 同步刀线：先在「包装刀线」中画好盒型（如 HX1 / HX37 / N15），再在「包装设计」顶部点击「同步当前刀线」，或直接拖入导出的刀线 .json 文件。",
                    "2. 编辑内容与离线预览：在右侧【内容】页选择产品品类（蓝牙耳机、鼠标、键盘、充电器、穿戴、美妆、食品等），编辑产品名/卖点/风格/配色后点击「刷新平面预览」，无需 API 即可即时预览刀线内 2D 平面排版。",
                    "3. 添加参考图：在【参考图】页上传或拖入多张产品实拍图、品牌 Logo 与风格参考图，并保持「自动附带当前刀线结构图作为参考」开启。",
                    "4. 配置自定义生图 API：切换至【API】页，选择预设（Google Gemini / Nano Banana、OpenAI 兼容/中转站、火山方舟豆包 Seedream、阿里百炼通义万相或自定义），填写 Base URL、模型与 API Key（Windows DPAPI 本地加密保存，或勾选复用主 AI 密钥），点击「测试连接」并保存。",
                    "5. 生成与导出：在【生成】页选择「3D 立体效果图」或「刀线平面美术稿」与棚拍视角，点击底部「AI 生成包装效果图」；完成后在画布下方一键导出 2D 平面稿 PNG + 1:1 mm 矢量刀线贴图 SVG，或导出当前 3D 效果图。"
                },
                ExampleTitle = "与 AI 助手联动指令示例",
                ExampleContent = "「帮我把当前蓝牙耳机刀线同步到包装设计，设计一套暗黑电竞风格文案并出 2D 平面预览」\n「给当前包装盒生成一张 45° 立体棚拍 3D 包装效果图」",
                RelatedTopicIds = new List<string> { HelpTopicIds.Dieline, HelpTopicIds.SettingsPlugins, HelpTopicIds.TabsSplit }
            });
            return list;
        }

        public override IEnumerable<IAiTool> GetAiTools()
        {
            List<IAiTool> tools = new List<IAiTool>();

            tools.Add(new PackDesignDelegateAiTool(
                "packdesign_sync_dieline",
                "将当前活动「包装刀线」标签中的盒型、尺寸、展开路径与结构蓝图同步到「包装设计」标签（也支持传入本地刀线 .json 路径或 specJson），并自动刷新 2D 刀线平面预览。",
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
                "配置「包装设计」的产品品类（蓝牙耳机/鼠标/键盘/充电器/穿戴/美妆/食品/自定义）、产品名称、型号、品牌、标语、卖点、规格、视觉风格、配色 Hex、生成模式与参考图路径，并可选立即刷新 2D 平面预览。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"category\":{\"type\":\"string\",\"description\":\"产品品类，如 蓝牙耳机 / 鼠标 / 键盘 / 充电器 / 穿戴 / 美妆 / 食品 / 自定义 或英文 key (earbuds/mouse/keyboard/powerbank/wearable/beauty/food/custom)\"},"
                    + "\"productName\":{\"type\":\"string\",\"description\":\"产品名称\"},"
                    + "\"modelCode\":{\"type\":\"string\",\"description\":\"型号 / SKU\"},"
                    + "\"brandName\":{\"type\":\"string\",\"description\":\"品牌名称\"},"
                    + "\"tagline\":{\"type\":\"string\",\"description\":\"主标语 / 副标题\"},"
                    + "\"sellingPoints\":{\"type\":\"string\",\"description\":\"核心卖点（换行或分号分隔）\"},"
                    + "\"specSummary\":{\"type\":\"string\",\"description\":\"底部规格参数文案\"},"
                    + "\"style\":{\"type\":\"string\",\"description\":\"视觉风格：极简科技白 / 暗黑电竞光效 / 质感哑光轻奢 / 活力潮玩撞色 / 环保牛皮工业风 / 清新自然国潮\"},"
                    + "\"primaryColorHex\":{\"type\":\"string\",\"description\":\"主背景色 Hex，例如 #121622\"},"
                    + "\"accentColorHex\":{\"type\":\"string\",\"description\":\"点缀色 Hex，例如 #00E5FF\"},"
                    + "\"mode\":{\"type\":\"string\",\"description\":\"生成模式：3d（3D 立体效果图）或 flat（刀线平面美术稿）\"},"
                    + "\"angle\":{\"type\":\"string\",\"description\":\"3D 棚拍角度：angle_45 / front_hero / open_box / desk_scene\"},"
                    + "\"aspectRatio\":{\"type\":\"string\",\"description\":\"画面比例，如 1:1 / 4:3 / 3:4 / 16:9 / 自动匹配刀线\"},"
                    + "\"outputSize\":{\"type\":\"string\",\"description\":\"输出分辨率，如 1024x1024 / 1536x1024\"},"
                    + "\"variantCount\":{\"type\":\"integer\",\"description\":\"生成张数（1-4）\"},"
                    + "\"customPrompt\":{\"type\":\"string\",\"description\":\"可选自定义提示词\"},"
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
                "在当前同步的包装刀线结构内即时离线生成 2D 包装平面排版预览（无需生图 API 密钥），可选导出高清 PNG 与 1:1 毫米刀线矢量贴图 SVG。",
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
                "调用用户已配置的生图 API（Gemini / OpenAI 兼容 / 火山豆包 Seedream / 阿里通义万相 / 自定义），结合当前刀线结构图与参考图生成 AI 3D 包装效果图或刀线平面美术稿；若尚未配置密钥则明确引导至【API】页。",
                "{\"type\":\"object\",\"properties\":{"
                    + "\"mode\":{\"type\":\"string\",\"description\":\"生成模式：3d（3D 立体效果图，默认）或 flat（刀线平面美术稿）\"},"
                    + "\"angle\":{\"type\":\"string\",\"description\":\"3D 棚拍视角：angle_45 / front_hero / open_box / desk_scene\"},"
                    + "\"prompt\":{\"type\":\"string\",\"description\":\"可选覆盖或补充的提示词\"},"
                    + "\"aspectRatio\":{\"type\":\"string\",\"description\":\"可选画面比例，如 1:1 / 4:3 / 3:4 / 自动匹配刀线\"},"
                    + "\"outputSize\":{\"type\":\"string\",\"description\":\"可选输出分辨率，如 1024x1024\"},"
                    + "\"variantCount\":{\"type\":\"integer\",\"description\":\"可选生成张数 1-4\"},"
                    + "\"attachDielineRef\":{\"type\":\"boolean\",\"description\":\"是否附带当前刀线结构图作为参考（默认 true）\"},"
                    + "\"autoSyncDieline\":{\"type\":\"boolean\",\"description\":\"若尚未同步刀线是否自动同步活动刀线（默认 true）\"}"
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

                // Also accept array of reference image paths if passed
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
            VisualStylePreset st = PackagingPresets.GetVisualStyle(sess.Brief.StyleKey);
            string msg = "已更新「包装设计」参数：" + cat.DisplayName
                + " · " + (string.IsNullOrWhiteSpace(sess.Brief.ProductName) ? "未命名产品" : sess.Brief.ProductName)
                + " · 风格「" + st.DisplayName + "」"
                + (sess.HasDieline ? (" · 已关联刀线 " + sess.FormatDielineBadgeText()) : " · 尚未同步刀线")
                + (renderFlat ? "，已刷新 2D 平面排版预览。" : "。");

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

            bool hasApiKey = RunOnUi(delegate
            {
                if (autoSync && !sess.HasDieline)
                    sess.TrySyncActiveDieline(false, true);

                sess.ApplyConfigureParameters(args);
                if (HasArg(args, "attachDielineRef"))
                    sess.Brief.AttachDielineBlueprintAsRef = GetArgBool(args, true, "attachDielineRef");

                sess.ReloadApiConfigFromDisk();
                if (!sess.HasEffectiveApiKey())
                {
                    sess.ActiveRightTab = "api";
                    return false;
                }
                sess.ActiveRightTab = "generate";
                return true;
            });

            if (!hasApiKey)
            {
                AiToolResult needKey = AiToolResult.Fail(
                    "尚未配置生图 API 密钥，无法调用 AI 生图。已为您定位到「包装设计 → 【API】」面板：请填写您的自定义生图 API Key（支持 Google Gemini / Nano Banana、OpenAI 兼容/中转站、火山方舟豆包 Seedream、阿里百炼通义万相或自定义接口），或勾选「无独立密钥时复用主 AI 密钥」后重试。在此之前，也可先使用离线 2D 刀线平面预览功能。");
                needKey.TargetTaskId = sess.TaskId;
                needKey.NavigateKey = PluginKeyName;
                needKey.NavigateLabel = "前往配置生图 API";
                needKey.Data["needsApiKey"] = true;
                return needKey;
            }

            if (progress != null)
                progress("正在调用生图 API 生成包装效果图…");

            ImageGenerationResponse resp = AwaitOnHost(
                delegate { return sess.GenerateAiAsync(progress, ct); },
                ct);

            if (resp == null || !resp.Success)
            {
                AiToolResult fail = AiToolResult.Fail("AI 生成包装效果图失败：" + (resp != null && !string.IsNullOrWhiteSpace(resp.ErrorMessage) ? resp.ErrorMessage : "未知错误"));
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

            string modeLabel = sess.Brief.Mode == PackagingGenerationMode.Studio3DMockup ? "3D 立体效果图" : "刀线平面美术稿";
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "已使用 {0}（{1}）成功生成 {2} 张包装{3}（耗时 {4:0.1}s）。",
                resp.ProviderName ?? "自定义 API",
                resp.ModelName ?? "",
                resp.Images != null ? resp.Images.Count : 0,
                modeLabel,
                resp.ElapsedMs / 1000.0);

            AiToolResult okRes = AiToolResult.Ok(msg, data);
            okRes.TargetTaskId = sess.TaskId;
            okRes.NavigateKey = PluginKeyName;
            okRes.NavigateLabel = "查看包装效果图";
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
                data["style"] = sess.Brief.StyleKey ?? "";
                data["mode"] = sess.Brief.Mode.ToString();
                data["referenceCount"] = sess.ReferenceImages.Count;
                data["galleryCount"] = sess.Gallery.Count;
                data["hasEffectiveApiKey"] = sess.HasEffectiveApiKey();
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
