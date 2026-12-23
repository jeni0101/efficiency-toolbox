using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Toolbox.Dieline;

namespace Toolbox.AI
{
    public sealed class OfflineIntentRouter
    {
        private static readonly HashSet<string> ReservedModelTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PDF", "AI", "SVG", "PNG", "JPG", "JPEG", "TXT", "CSV", "HTML", "OCR",
            "PP", "PP-OCR", "CODE", "CODE128", "CODE39", "CODE93",
            "CODE-128", "CODE-39", "CODE-93", "EAN", "EAN13", "EAN8",
            "EAN-13", "EAN-8", "UPC", "UPCA", "UPC-A", "ITF",
            "LOGO", "DPI", "MM", "CM", "PX", "RGB", "CMYK",
            "API", "URL", "KEY", "JSON", "XML", "EXE", "DLL", "OK"
        };

        public AiRoutePlan Route(string userText, IList<AiAttachment> attachments)
        {
            return Route(userText, attachments, null);
        }

        public AiRoutePlan Route(string userText, IList<AiAttachment> attachments, Dictionary<string, object> activeDielineContext)
        {
            AiRoutePlan plan = new AiRoutePlan();
            string text = (userText ?? "").Trim();
            string lower = text.ToLowerInvariant();
            List<string> filePaths = ExtractAllPaths(attachments);
            List<string> pdfPaths = ExtractPdfOrAiPaths(attachments);

            if (text.Length == 0 && filePaths.Count == 0)
            {
                plan.Matched = false;
                plan.ActionKind = AiRouteActionKind.Chat;
                plan.ReplyText = "请输入你想处理的任务，或直接把 PDF / AI 文件拖入下方输入框。";
                return plan;
            }

            // 0. Attachment-only submission: stay in narrow pane and let user pick tool or old/new pair.
            if (text.Length == 0 && filePaths.Count > 0)
            {
                plan.Matched = true;
                plan.Confidence = 0.85;
                plan.ActionKind = AiRouteActionKind.DisambiguateFiles;
                plan.CandidateFiles = new List<string>(filePaths);
                plan.AttachedFiles = new List<string>(filePaths);
                plan.ReplyText = filePaths.Count == 1
                    ? "已添加 1 个文件，请选择处理方式："
                    : ("已添加 " + filePaths.Count + " 个文件，请选择工具或明确旧版与新版：");
                return plan;
            }

            // 1. Workspace list plugins query.
            if (IsListPluginsIntent(lower))
            {
                plan.Matched = true;
                plan.Confidence = 0.95;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.ReplyText = "正在查询当前已安装的插件列表。";
                plan.Steps.Add(new AiRouteStep("workspace_list_plugins", new Dictionary<string, object>(), "查询已安装插件"));
                return plan;
            }

            // 1b. Workspace theme toggle ("切换浅色主题" / "切换深色主题")
            string themeAction = DetectThemeIntent(lower);
            if (!string.IsNullOrEmpty(themeAction))
            {
                plan.Matched = true;
                plan.Confidence = 0.95;
                plan.ActionKind = AiRouteActionKind.Default;
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["theme"] = themeAction;
                string label = themeAction == "light" ? "浅色主题" : (themeAction == "dark" ? "深色主题" : "界面主题");
                plan.ReplyText = "正在为你切换为" + label + "。";
                plan.Steps.Add(new AiRouteStep("workspace_set_theme", args, "切换界面主题"));
                return plan;
            }

            // 1c. Workspace live UI inspection ("看看我现在的界面" / "检查当前刀线" / "看看当前页面")
            if (IsInspectWorkspaceIntent(lower))
            {
                plan.Matched = true;
                plan.Confidence = 0.93;
                plan.ActionKind = AiRouteActionKind.Default;
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["captureImage"] = true;
                args["target"] = "active";
                plan.ReplyText = "正在查看当前工具界面状态并捕获实时画面。";
                plan.Steps.Add(new AiRouteStep("ui_inspect_workspace", args, "查看当前界面状态"));
                return plan;
            }

            // 1d. Workspace tab management ("新建一个包装刀线标签" / "列出所有打开的标签页" / "关闭当前标签")
            AiRoutePlan tabPlan = TryBuildManageTabsPlan(lower);
            if (tabPlan != null)
            {
                return tabPlan;
            }

            // 2. Open output folder intent.
            if (IsOpenOutputIntent(lower))
            {
                plan.Matched = true;
                plan.Confidence = 0.95;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.ReplyText = "正在打开默认输出目录。";
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["target"] = "output";
                plan.Steps.Add(new AiRouteStep("workspace_open_path", args, "打开输出目录"));
                return plan;
            }

            // 3. Explicit inspect files intent.
            if (IsInspectFilesIntent(lower) && filePaths.Count > 0)
            {
                plan.Matched = true;
                plan.Confidence = 0.92;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.ReplyText = "正在检查已附带的文件信息。";
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["paths"] = filePaths.ToArray();
                plan.Steps.Add(new AiRouteStep("workspace_inspect_files", args, "检查文件信息"));
                return plan;
            }

            // 3b. Built-in Help intent (always offline, never wastes an online LLM call).
            string helpTopic = DetectHelpTopicIntent(lower);
            if (!string.IsNullOrEmpty(helpTopic))
            {
                plan.Matched = true;
                plan.Confidence = 0.92;
                plan.ActionKind = AiRouteActionKind.Help;
                plan.HelpTopicId = helpTopic;
                plan.ReplyText = "正在为你打开内置帮助中心对应主题。";
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["pluginKey"] = "help";
                args["topicId"] = helpTopic;
                plan.Steps.Add(new AiRouteStep("workspace_navigate", args, "打开帮助中心"));
                return plan;
            }

            // 3c. Pure workspace navigation intent (runs BEFORE tool intents so "打开文版提取/流水码/包装校验/包装刀线" navigates).
            if (IsPureNavigationIntent(lower, pdfPaths))
            {
                string navTarget = DetectNavigationTarget(lower);
                if (!string.IsNullOrEmpty(navTarget))
                {
                    plan.Matched = true;
                    plan.Confidence = 0.94;
                    plan.ActionKind = AiRouteActionKind.Navigate;
                    string label = NavigationDisplayName(navTarget);
                    plan.ReplyText = "正在为你切换到「" + label + "」。";
                    Dictionary<string, object> args = new Dictionary<string, object>();
                    args["pluginKey"] = navTarget;
                    plan.Steps.Add(new AiRouteStep("workspace_navigate", args, "切换页面"));
                    return plan;
                }
            }

            // 4. Packaging Proof intent (check BEFORE dieline/serial so "包装校验/比对/找茬" always stays in proof).
            if (IsProofIntent(lower, pdfPaths))
            {
                return BuildProofPlan(text, lower, pdfPaths);
            }

            // 5. Serial Barcode intent (check BEFORE dieline so "流水码/条码/二维码/整版刀线" always stays in sn).
            if (IsSerialIntent(text, lower))
            {
                return BuildSerialPlan(text, lower);
            }

            // 6. Art Extraction intent (check BEFORE dieline so "文版/键帽/镭雕/提取Logo" always stays in art).
            if (IsArtIntent(lower))
            {
                return BuildArtPlan(text, lower, pdfPaths);
            }

            // 6b. Packaging Dieline intent (148-box structural generator, semantic recommendation, relative edits, craft diagnostics, DXF/SVG/PDF export).
            if (IsDielineIntent(text, lower, activeDielineContext))
            {
                return BuildDielinePlan(text, lower, activeDielineContext);
            }

            // 7. Workspace navigation fallback.
            string navKey = DetectNavigationTarget(lower);
            if (!string.IsNullOrEmpty(navKey))
            {
                plan.Matched = true;
                plan.Confidence = 0.9;
                plan.ActionKind = AiRouteActionKind.Navigate;
                string label = NavigationDisplayName(navKey);
                plan.ReplyText = "正在为你切换到「" + label + "」。";
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["pluginKey"] = navKey;
                plan.Steps.Add(new AiRouteStep("workspace_navigate", args, "切换页面"));
                return plan;
            }

            // 8. Attachment fallback (files attached without recognized tool intent -> disambiguate in narrow pane).
            if (filePaths.Count > 0)
            {
                plan.Matched = true;
                plan.Confidence = 0.65;
                plan.ActionKind = AiRouteActionKind.DisambiguateFiles;
                plan.CandidateFiles = new List<string>(filePaths);
                plan.AttachedFiles = new List<string>(filePaths);
                plan.ReplyText = "已收到 " + filePaths.Count + " 个文件，请选择要使用的工具或明确新旧两版：";
                return plan;
            }

            // No clear offline intent matched.
            plan.Matched = false;
            plan.Confidence = 0.0;
            plan.ActionKind = AiRouteActionKind.Chat;
            plan.ReplyText =
                "当前为离线引擎，暂未匹配该指令。你可以直接尝试：\n"
                + "• 帮我生成一个长300宽200高60的厂用双壁飞机盒\n"
                + "• 看看我现在的界面 / 切换浅色主题\n"
                + "• 生成 100 个流水码\n"
                + "• 帮我对比这两版包装（附带两份 PDF / AI）\n"
                + "如需全能自由问答、工艺咨询与智能识图操盘，可在右侧「设置」中配置在线模型或本地 Ollama。";
            return plan;
        }

        private static string DetectThemeIntent(string lower)
        {
            if (ContainsAny(lower, "黑底白字", "白底黑字", "透明黑字", "透明白字", "反色预览"))
                return "";
            if (!ContainsAny(lower, "主题", "深色", "浅色", "暗色", "亮色", "夜间模式", "日间模式", "暗黑模式", "明亮模式", "护眼模式"))
                return "";
            if (!ContainsAny(lower, "切换", "换", "改", "设为", "调成", "调为", "打开", "开启", "用", "转成", "变成"))
                return "";

            if (ContainsAny(lower, "浅色", "亮色", "日间", "明亮", "白色主题", "白天"))
                return "light";
            if (ContainsAny(lower, "深色", "暗色", "夜间", "暗黑", "黑色主题"))
                return "dark";
            if (ContainsAny(lower, "切换主题", "换个主题", "换主题", "切换界面主题"))
                return "toggle";
            return "";
        }

        private static bool IsInspectWorkspaceIntent(string lower)
        {
            if (ContainsAny(lower,
                "修改", "改成", "改为", "设为", "导出", "生成", "做一个", "新建", "显示所有", "搜索", "筛选",
                "修复", "修正", "优化", "自动修", "一键修", "帮我改", "调优",
                "内尺寸", "外尺寸", "内径", "外径", "适用参数", "详细参数", "具体参数", "工艺警告", "工艺诊断"))
                return false;
            if (ContainsAny(lower,
                "看看我现在的界面", "看看现在的界面", "看下现在的界面", "看看当前界面", "查看当前界面",
                "检查当前界面", "看看我在做什么", "你看到我的界面", "能看到界面", "截取当前界面", "截个图看看",
                "检查当前刀线", "看看当前刀线", "检查这个刀线", "检查当前盒子", "当前刀线有没有问题", "当前界面状态"))
            {
                return true;
            }
            if (ContainsAny(lower, "看看", "看下", "检查", "查看", "诊断", "排查")
                && ContainsAny(lower, "当前界面", "现在界面", "工具界面", "当前画面", "当前页面", "当前状态"))
            {
                return true;
            }
            return false;
        }

        private static AiRoutePlan TryBuildManageTabsPlan(string lower)
        {
            // "新建一个包装刀线标签" / "新开一个流水码标签页"
            if (ContainsAny(lower, "新建", "新开", "再开") && ContainsAny(lower, "标签", "窗口", "任务页", "任务"))
            {
                string target = "";
                if (ContainsAny(lower, "包装刀线", "刀线", "刀模", "盒型")) target = "dieline";
                else if (ContainsAny(lower, "流水码", "条码")) target = "sn";
                else if (ContainsAny(lower, "文版提取", "文版")) target = "art";
                else if (ContainsAny(lower, "包装校验", "校验")) target = "proof";

                if (!string.IsNullOrEmpty(target))
                {
                    AiRoutePlan p = new AiRoutePlan();
                    p.Matched = true;
                    p.Confidence = 0.94;
                    p.ActionKind = AiRouteActionKind.Default;
                    Dictionary<string, object> args = new Dictionary<string, object>();
                    args["action"] = "new";
                    args["pluginKey"] = target;
                    p.Steps.Add(new AiRouteStep("workspace_manage_tabs", args, "新建工具标签页"));
                    p.ReplyText = "正在为你新建一个「" + NavigationDisplayName(target) + "」独立标签页。";
                    return p;
                }
            }

            if (ContainsAny(lower, "列出所有标签", "有哪些标签", "打开了哪些标签", "查看所有标签", "标签页列表"))
            {
                AiRoutePlan p = new AiRoutePlan();
                p.Matched = true;
                p.Confidence = 0.92;
                p.ActionKind = AiRouteActionKind.Default;
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["action"] = "list";
                p.Steps.Add(new AiRouteStep("workspace_manage_tabs", args, "列出工作区标签页"));
                p.ReplyText = "正在查看当前打开的所有标签页。";
                return p;
            }

            if (ContainsAny(lower, "关闭当前标签", "关掉当前标签", "关闭这个标签"))
            {
                AiRoutePlan p = new AiRoutePlan();
                p.Matched = true;
                p.Confidence = 0.92;
                p.ActionKind = AiRouteActionKind.Default;
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["action"] = "close";
                p.Steps.Add(new AiRouteStep("workspace_manage_tabs", args, "关闭当前标签页"));
                p.ReplyText = "正在关闭当前标签页。";
                return p;
            }

            return null;
        }

        private static bool IsListPluginsIntent(string lower)
        {
            return ContainsAny(lower,
                "有哪些插件", "什么插件", "插件列表", "查看插件", "已安装插件",
                "有哪些工具", "什么工具", "工具列表", "支持哪些功能", "能做什么", "功能列表");
        }

        private static bool IsOpenOutputIntent(string lower)
        {
            if (ContainsAny(lower, "生成", "导出", "提取", "校验", "对比", "流水码", "条码", "刀线", "盒"))
                return false;
            return ContainsAny(lower, "打开输出目录", "打开输出文件夹", "打开导出目录", "查看输出目录", "输出目录在哪", "输出文件夹");
        }

        private static bool IsInspectFilesIntent(string lower)
        {
            if (ContainsAny(lower, "校验", "对比", "比对", "提取", "文版", "流水码", "条码", "ocr", "刀线", "飞机盒", "天地盒", "双插盒"))
                return false;
            return ContainsAny(lower, "查看文件", "检查文件", "文件信息", "看看这个", "看下这个", "几页", "页数", "尺寸", "多大", "兼容");
        }

        private static string DetectHelpTopicIntent(string lower)
        {
            bool explicitHelpDoc = ContainsAny(lower, "使用说明", "帮助中心", "打开帮助", "查看帮助", "教程", "快捷键有哪些", "快捷键列表", "f1帮助", "f1 帮助");
            bool howToPhrase = ContainsAny(lower, "怎么用", "如何使用", "如何操作");

            if (howToPhrase && !explicitHelpDoc)
            {
                // Do NOT hijack packaging structural / engineering Q&A (e.g. "锁底盒怎么用不塌底", "水口怎么用") into Help Center!
                bool asksSoftwareTool = ContainsAny(lower,
                    "包装刀线", "刀线工具", "刀模工具", "盒型库", "工具箱", "软件", "插件", "功能",
                    "流水码", "文版提取", "包装校验", "分屏", "标签", "快捷键", "设置", "续接", "每箱");
                bool asksPackagingEngineering = ContainsAny(lower,
                    "塌底", "承重", "防摔", "防撞", "防潮", "爆线", "顶死", "卡边", "费纸", "省纸",
                    "区别", "对比", "哪个", "推荐", "适合", "水口", "锁槽", "反压线", "纸厚", "瓦楞", "灰板", "白卡",
                    "锁底盒", "扣底盒", "飞机盒", "天地盒", "双插盒", "抽屉盒", "书型盒", "内尺寸", "外尺寸", "余量");
                if (asksPackagingEngineering && !asksSoftwareTool)
                    return "";
            }

            if (explicitHelpDoc || howToPhrase)
            {
                if (ContainsAny(lower, "续接", "下一批")) return "serial-next-batch";
                if (ContainsAny(lower, "每箱")) return "serial-per-box";
                if (ContainsAny(lower, "流水码", "条码", "二维码")) return "serial";
                if (ContainsAny(lower, "文版", "键位", "键帽", "镭雕", "套索", "框选")) return "art";
                if (ContainsAny(lower, "刀线", "刀模", "盒型", "飞机盒", "天地盒", "双插盒", "包装盒")) return "dieline";
                if (ContainsAny(lower, "包装", "校验", "比对", "对比")) return "proof";
                if (ContainsAny(lower, "分屏", "标签")) return "tabs-split";
                if (ContainsAny(lower, "设置", "插件")) return "settings-plugins";
                if (ContainsAny(lower, "快捷键")) return "shortcuts";
                return "quickstart";
            }
            if (lower == "帮助" || lower == "help" || lower == "快捷键")
            {
                return lower == "快捷键" ? "shortcuts" : "quickstart";
            }
            return "";
        }

        private static bool IsPureNavigationIntent(string lower, List<string> pdfPaths)
        {
            if (pdfPaths != null && pdfPaths.Count > 0)
                return false;
            if (!ContainsAny(lower, "打开", "切换", "进入", "跳转", "回到", "返回"))
                return false;

            string stripped = lower
                .Replace("文版提取", "")
                .Replace("包装校验", "")
                .Replace("包装对比", "")
                .Replace("包装刀线", "")
                .Replace("刀线工具", "")
                .Replace("流水码", "")
                .Replace("ai工作台", "")
                .Replace("ai 工作台", "")
                .Replace("ai助手", "")
                .Replace("ai 助手", "");
            if (ContainsAny(stripped,
                "示例", "样例", "sample", "运行", "执行", "开始", "对比", "比对", "校对", "找茬",
                "生成", "导出", "打印", "提取", "分离", "坐标", "倍率", "倍", "透明", "黑底", "白底",
                "每箱", "刀线", "整版", "单码", "ocr", "精细", "严格", "原始", "参数", "规格", "队列", "目录", "文件夹",
                "盒型库", "所有", "全部", "查找", "搜索", "飞机盒", "天地盒", "双插盒", "扣底盒", "修改", "改成", "改为", "调整",
                "dxf", "svg", "pdf", "开窗", "纸厚", "灰板", "标注"))
            {
                return false;
            }
            return lower.Length <= 18;
        }

        private static bool IsProofIntent(string lower, List<string> pdfPaths)
        {
            if (ContainsAny(lower,
                "包装校验", "包装对比", "包装比对", "对比包装", "校对包装", "两版包装", "找茬",
                "校验示例", "对比示例", "演示校验", "示例校验", "样例校验",
                "新旧稿", "稿件对比", "稿件校验", "精细校验", "精细对比", "原始像素",
                "pp-ocr", "ocr"))
            {
                return true;
            }

            if (ContainsAny(lower, "对比", "比对", "差异", "校对", "校验") && !ContainsAny(lower, "校验码", "流水码", "条码", "条形码", "二维码"))
            {
                if (pdfPaths.Count >= 1 || ContainsAny(lower, "pdf", "ai", "包装", "设计稿", "示例", "样例", "两份", "两版", "新版", "旧版"))
                    return true;
            }

            return false;
        }

        private static bool IsSerialIntent(string text, string lower)
        {
            if (ContainsAny(lower,
                "流水码", "条码", "条形码", "二维码", "序列号", "箱码", "标贴码",
                "code 128", "code128", "code 39", "code39", "code 93", "code93",
                "ean-13", "ean13", "ean-8", "ean8", "upc-a", "upca", "itf",
                "整版刀线", "单码刀线", "每箱"))
            {
                return true;
            }

            if (Regex.IsMatch(text, @"\bMU\d{2,}\b", RegexOptions.IgnoreCase)
                && ContainsAny(lower, "生成", "导出", "刀线", "个数", "个"))
            {
                return true;
            }

            return false;
        }

        private static bool IsArtIntent(string lower)
        {
            return ContainsAny(lower,
                "文版提取", "提取文版", "文版", "键位图", "键位", "键帽", "镭雕",
                "提取logo", "提取 logo", "分离 logo", "分离logo", "单独导出 logo", "单独导出logo",
                "logo 坐标", "logo坐标", "位置坐标",
                "透明黑字", "透明底黑字", "透明白字", "透明底白字",
                "黑底白字", "白底黑字", "平滑描边", "按文件建目录")
                || (lower.Contains("提取") && !ContainsAny(lower, "刀线", "盒型", "飞机盒", "天地盒", "双插盒", "包装盒"));
        }

        private static bool IsDielineIntent(string text, string lower, Dictionary<string, object> activeDielineContext)
        {
            // Explicit negative guard: never steal serial, proof, or art prompts
            if (ContainsAny(lower, "流水码", "条码", "条形码", "二维码", "整版刀线", "单码刀线", "包装校验", "找茬", "两版包装", "文版", "键帽", "镭雕"))
                return false;

            // Explicit box code (HX1..HX138, N01..N22+)
            if (Regex.IsMatch(text, @"\b(?:HX\d{1,3}|N(?:0?[1-9]|[12]\d))\b", RegexOptions.IgnoreCase))
                return true;

            // Strong packaging structural keywords & box family terms
            if (ContainsAny(lower,
                "包装刀线", "刀线图", "刀模图", "刀模", "展开图", "盒型", "盒型库",
                "飞机盒", "双壁飞机盒", "厂用飞机盒", "重型飞机盒", "防撞飞机盒", "中空飞机盒", "手提飞机盒", "自锁飞机盒", "易撕飞机盒",
                "天地盒", "天地盖", "双插盒", "反插盒", "正插盒", "同向插盒",
                "扣底盒", "插底盒", "锁底盒", "自动底盒", "书型盒", "抽屉盒", "火柴盒",
                "手提盒", "手提袋", "挂耳盒", "展示盒", "陈列托", "电商盒", "易撕盒",
                "开窗盒", "开窗包装盒", "带开窗", "开窗的包装盒", "开放画板", "包装盒",
                "纸抽盒", "抽纸盒", "枕形盒", "枕头盒", "袖套盒", "井字隔板", "多格日历礼盒",
                "翻盖盒", "瓦楞盒", "礼盒", "彩盒", "折盒", "纸箱", "外箱", "腰封", "内托", "托盘",
                "快递盒", "口红盒", "香水盒", "茶叶盒", "键盘盒", "礼品盒", "化妆品盒", "精华液盒", "工具盒", "鞋盒", "盲盒"))
            {
                return true;
            }

            // Production dieline craft & structural edits (水口/锁槽/反压线/SLQMF 细部参数/锁底方向/锁底面朝向/部件名称)
            if (ContainsAny(lower,
                "水口", "避位槽", "避位缺口", "清角槽", "锁槽", "实体锁槽", "反压线",
                "锁底方向", "锁底换向", "换锁底", "换底面", "锁底面", "小面做底", "小面锁底", "窄面做底", "窄面锁底", "大面做底", "大面锁底",
                "立式锁底", "横式锁底", "扁盒锁底", "小面立式", "底部大片", "底大盖", "盖子位置", "盖子上三", "盖子上一",
                "底部双插", "双插锁底", "插脚宽", "插脚高", "盖耳", "折边", "背脊", "斜距", "凸a", "凸b",
                "部件名称", "部件标注", "内尺寸", "外尺寸", "内径", "外径", "压线中心"))
                return true;

            // Craft check / auto-fix / box recommendation / product-driven packaging scenarios
            if (ContainsAny(lower,
                "工艺警告", "工艺诊断", "修复警告", "修正警告", "修复工艺", "一键优化", "自动修复",
                "挂货架", "超市挂", "货架展示", "缓冲余量", "泡沫余量", "泡棉余量",
                "机械键盘", "精华液", "五金配件", "装重物", "玻璃瓶", "易碎品", "退货盒", "拆箱"))
            {
                return true;
            }

            // Product-to-box phrasing with dimensions or packaging cues ("装一瓶35x35x110...", "产品尺寸100x60x40...")
            if (ContainsAny(lower, "包装", "盒子", "纸盒", "装一", "装个", "产品尺寸", "实物尺寸", "承重", "防摔", "防撞", "站立包装", "快递发货")
                && (Regex.IsMatch(text, @"\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*\d+", RegexOptions.IgnoreCase)
                    || ContainsAny(lower, "推荐", "什么盒", "哪种盒", "盒", "包装", "防撞", "防摔", "承重", "余量", "双插", "扣底", "锁底", "飞机", "天地", "挂")))
            {
                return true;
            }

            // Active dieline export / modification / inspection
            if (ContainsAny(lower, "刀线", "当前盒子", "这个盒子", "当前盒", "把盒子", "把长度", "把宽度", "把高度", "盒长", "盒宽", "盒高")
                && ContainsAny(lower, "导出", "dxf", "svg", "pdf", "工单", "核尺寸", "修改", "改成", "改为", "设为", "调成", "调为", "调整", "变更", "更新", "换", "加大", "减小", "增加", "减少", "生成", "做", "开窗", "纸厚", "灰板", "内尺寸", "外尺寸", "压线", "水口", "锁槽", "反压线", "锁底", "盖耳", "侧耳", "斜距", "折边", "背脊", "插脚", "参数", "查看", "检查", "修复", "优化"))
            {
                return true;
            }

            // Explicit export to DXF (only dieline exports DXF in Toolbox 7.0)
            if (lower.Contains("dxf") && ContainsAny(lower, "导出", "保存", "生成", "输出"))
                return true;

            // Relative / qualitative packaging edits ("加高20", "长缩短30、宽加15", "整体放大10%", "纸板换厚点", "锁底改紧一点", "缩小一点")
            if (HasDielineRelativeEditCue(text, lower, activeDielineContext != null))
                return true;

            // Explicit continuous dimension/craft edit with measurement cues ("长度修改为250毫米", "长度改280", "纸厚改为1.5mm", "加一个60x40的开窗", "去掉开窗")
            if (ContainsAny(lower, "修改", "改成", "改为", "改到", "加到", "调到", "设为", "调成", "调为", "调整", "换成", "改用", "开启", "打开", "关闭", "关掉", "加上", "添加", "去掉", "取消", "不要", "别用", "保留", "隐藏", "显示", "长度改", "宽度改", "高度改", "长改", "宽改", "高改", "纸厚改")
                && ContainsAny(lower, "长度", "宽度", "高度", "长宽高", "纸厚", "厚度", "纸板", "灰板", "白卡", "厚卡", "瓦楞", "e瓦", "b瓦", "c瓦", "350对裱", "五层瓦", "插舌", "插口", "糊口", "糊耳", "侧耳", "盖耳", "耳朵", "圆角", "指扣", "盖深", "锁口", "锁槽", "开槽", "水口", "避位", "反压线", "开窗", "窗宽", "窗高", "内尺寸", "外尺寸", "压线中心", "尺寸标注", "刀线标注", "折边", "背脊", "斜距", "凸a", "凸b", "插脚", "锁底", "扣底", "双插", "底大盖", "底部大片", "盖子位置", "大面做底", "小面"))
            {
                return true;
            }

            return false;
        }

        private static bool HasDielineRelativeEditCue(string text, string lower, bool hasActiveDieline)
        {
            if (ContainsAny(lower,
                "纸板换厚", "纸板换薄", "换厚点", "换薄点", "加厚一档", "减薄一档", "纸换厚", "纸换薄", "瓦楞换厚", "瓦楞换薄",
                "水口加大", "水口调大", "水口加宽", "水口减小", "水口调小", "锁槽加宽", "锁槽加大", "锁槽减小",
                "锁底改紧", "锁底调紧", "扣底改紧", "锁紧一点", "锁底改松", "锁底调松", "扣底改松",
                "整体放大", "整体缩小", "等比放大", "等比缩小", "放大一点", "缩小一点", "大一号", "小一号"))
                return true;

            if (Regex.IsMatch(text, @"(?:加高|增高|调高|拉高|变矮|减高|降低|调低|加长|拉长|延长|缩短|减短|变短|加宽|拓宽|拉宽|缩窄|减宽|变窄|收窄)\s*\d+(?:\.\d+)?", RegexOptions.IgnoreCase))
                return true;

            if (Regex.IsMatch(text, @"(?:长(?:度)?|宽(?:度)?|高(?:度)?)\s*(?:增加|加大|加|延长|拓宽|增高|减少|减小|减|缩短|缩窄|缩|降低)\s*\d+(?:\.\d+)?", RegexOptions.IgnoreCase))
                return true;

            if (Regex.IsMatch(text, @"(?:整体|等比|尺寸)?\s*(?:放大|缩小|增大|减小)\s*\d+(?:\.\d+)?\s*(?:%|倍)", RegexOptions.IgnoreCase))
                return true;

            if (hasActiveDieline && ContainsAny(lower, "加高一点", "高一点", "矮一点", "低一点", "加长一点", "长一点", "短一点", "加宽一点", "宽一点", "窄一点", "厚一点", "薄一点"))
                return true;

            return false;
        }

        private static string DetectNavigationTarget(string lower)
        {
            bool hasNavVerb = ContainsAny(lower, "打开", "切换", "进入", "跳转", "去", "回到", "返回");
            if (!hasNavVerb)
                return "";

            if (ContainsAny(lower, "文版提取", "文版", "键位", "键帽"))
                return "art";
            if (ContainsAny(lower, "流水码", "条码", "条形码", "二维码"))
                return "sn";
            if (ContainsAny(lower, "包装校验", "包装对比", "校验", "对比"))
                return "proof";
            if (ContainsAny(lower, "包装刀线", "刀线工具", "刀线", "刀模", "盒型"))
                return "dieline";
            if (ContainsAny(lower, "首页", "工作台", "ai 工作台", "ai助手", "ai 助手", "主界面"))
                return "home";
            return "";
        }

        private static string NavigationDisplayName(string key)
        {
            if (key == "art") return "文版提取";
            if (key == "sn") return "流水码";
            if (key == "proof") return "包装校验";
            if (key == "dieline") return "包装刀线";
            if (key == "home") return "AI 助手";
            return key;
        }

        private static AiRoutePlan BuildProofPlan(string text, string lower, List<string> pdfPaths)
        {
            AiRoutePlan plan = new AiRoutePlan();
            plan.Matched = true;
            plan.Confidence = 0.92;

            bool useSample = ContainsAny(lower, "示例", "样例", "sample", "演示", "测试稿");

            string mode = "standard";
            if (ContainsAny(lower, "原始像素", "原始模式", "原始", "raw"))
                mode = "raw";
            else if (ContainsAny(lower, "精细", "严格", "高敏", "高灵敏", "fine", "strict"))
                mode = "fine";

            bool? autoAlign = null;
            if (ContainsAny(lower, "不对齐", "关闭对齐", "禁用对齐", "关闭自动对齐", "不自动对齐", "按原位", "原画板"))
                autoAlign = false;
            else if (ContainsAny(lower, "自动对齐", "对齐"))
                autoAlign = true;

            bool? useOcr = null;
            if (Regex.IsMatch(lower, @"(?:关闭|不用|不启用|禁用|取消|无)\s*(?:pp-?)?ocr|(?:关闭|不用|不启用|禁用)\s*文字识别"))
                useOcr = false;
            else if (ContainsAny(lower, "ocr", "文字识别", "识别文字", "pp-ocr"))
                useOcr = true;

            bool loadOnly = ContainsAny(lower, "只载入", "仅载入", "只导入", "仅导入", "只加载", "仅加载")
                && !ContainsAny(lower, "运行", "开始", "执行");

            plan.ProofMode = mode;
            plan.ProofAutoAlign = autoAlign;
            plan.ProofUseOcr = useOcr;
            plan.AttachedFiles = new List<string>(pdfPaths);
            plan.CandidateFiles = new List<string>(pdfPaths);

            // 1. Built-in sample path (keeps existing sample regression intact).
            if (useSample)
            {
                Dictionary<string, object> setArgs = new Dictionary<string, object>();
                setArgs["oldFile"] = "sample";
                setArgs["newFile"] = "sample";
                setArgs["mode"] = mode;
                if (autoAlign.HasValue) setArgs["autoAlign"] = autoAlign.Value;
                if (useOcr.HasValue) setArgs["useOcr"] = useOcr.Value;

                plan.Steps.Add(new AiRouteStep("proof_set_files", setArgs, "配置包装校验示例与参数"));
                if (!loadOnly)
                {
                    Dictionary<string, object> runArgs = new Dictionary<string, object>();
                    runArgs["oldFile"] = "sample";
                    runArgs["newFile"] = "sample";
                    runArgs["mode"] = mode;
                    if (autoAlign.HasValue) runArgs["autoAlign"] = autoAlign.Value;
                    if (useOcr.HasValue) runArgs["useOcr"] = useOcr.Value;
                    plan.Steps.Add(new AiRouteStep("proof_run_compare", runArgs, "运行包装校验示例对比"));
                }

                string modeLabel = mode == "fine" ? "精细" : (mode == "raw" ? "原始像素" : "标准");
                string ocrNote = useOcr.HasValue ? (useOcr.Value ? "，启用 OCR" : "，关闭 OCR") : "";
                plan.ReplyText = loadOnly
                    ? ("已准备将内置包装校验示例载入包装校验（" + modeLabel + "模式" + ocrNote + "）。")
                    : ("好的，正在使用" + modeLabel + "模式" + ocrNote + "校验内置包装校验示例。");

                plan.PrefillPluginKey = "proof";
                plan.PrefillArgs = new Dictionary<string, object>(setArgs, StringComparer.OrdinalIgnoreCase);
                foreach (string k in setArgs.Keys) plan.PrefilledFields.Add(k);
                if (loadOnly)
                {
                    plan.OpenTaskTabDirectly = true;
                    plan.ActionKind = AiRouteActionKind.PrefillTool;
                }
                else
                {
                    plan.ActionKind = AiRouteActionKind.Default;
                }
                return plan;
            }

            // 2. More than 2 files: NEVER silently pick the first two! Ask user to choose in narrow pane.
            if (pdfPaths.Count > 2)
            {
                plan.ActionKind = AiRouteActionKind.DisambiguateFiles;
                plan.ReplyText = "已收到 " + pdfPaths.Count + " 份文件，请明确要对比的旧版和新版，其余文件会为你保留：";
                return plan;
            }

            // 3. Exactly 2 real files: require explicit inline pairing confirmation in narrow pane before expanding/running!
            if (pdfPaths.Count == 2)
            {
                Dictionary<string, object> setArgs = new Dictionary<string, object>();
                setArgs["oldFile"] = pdfPaths[0];
                setArgs["newFile"] = pdfPaths[1];
                setArgs["mode"] = mode;
                if (autoAlign.HasValue) setArgs["autoAlign"] = autoAlign.Value;
                if (useOcr.HasValue) setArgs["useOcr"] = useOcr.Value;

                plan.ProofOldFile = pdfPaths[0];
                plan.ProofNewFile = pdfPaths[1];

                // Keep Steps populated for backward compatibility with unit tests (e.g. PluginAiTest),
                // while NeedsProofPairing=true guarantees AiOrchestrator & AiViews stage and confirm first!
                plan.Steps.Add(new AiRouteStep("proof_set_files", setArgs, "配置包装校验文件与参数"));
                if (!loadOnly)
                {
                    Dictionary<string, object> runArgs = new Dictionary<string, object>();
                    runArgs["oldFile"] = pdfPaths[0];
                    runArgs["newFile"] = pdfPaths[1];
                    runArgs["mode"] = mode;
                    if (autoAlign.HasValue) runArgs["autoAlign"] = autoAlign.Value;
                    if (useOcr.HasValue) runArgs["useOcr"] = useOcr.Value;
                    plan.Steps.Add(new AiRouteStep("proof_run_compare", runArgs, "核对并运行包装校验"));
                }

                plan.PrefillPluginKey = "proof";
                plan.PrefillArgs = new Dictionary<string, object>(setArgs, StringComparer.OrdinalIgnoreCase);
                foreach (string k in setArgs.Keys) plan.PrefilledFields.Add(k);

                if (loadOnly)
                {
                    plan.OpenTaskTabDirectly = true;
                    plan.ActionKind = AiRouteActionKind.PrefillTool;
                    plan.ReplyText = "已准备将两份设计稿载入包装校验。";
                }
                else
                {
                    plan.NeedsProofPairing = true;
                    plan.ActionKind = AiRouteActionKind.ProofPairingConfirm;
                    plan.ReplyText = "请核对新旧顺序";
                }
                return plan;
            }

            // 4. Only 1 file: stay in narrow pane, keep file 1, ask for the second file.
            if (pdfPaths.Count == 1)
            {
                plan.ActionKind = AiRouteActionKind.ProofNeedFiles;
                plan.MissingSecondProofFile = true;
                plan.ProofOldFile = pdfPaths[0];
                plan.ReplyText = "已保留「" + Path.GetFileName(pdfPaths[0]) + "」，请再添加另一版文件。";
                return plan;
            }

            // 5. 0 files: stay in narrow pane, ask user to add two files (never use sample silently).
            plan.ActionKind = AiRouteActionKind.ProofNeedFiles;
            plan.MissingSecondProofFile = true;
            plan.ReplyText = "请添加旧版和新版两份 PDF / AI 文件；如果想先体验效果，也可以说「载入校验示例运行」。";
            return plan;
        }

        private static AiRoutePlan BuildSerialPlan(string text, string lower)
        {
            AiRoutePlan plan = new AiRoutePlan();
            plan.Matched = true;
            plan.Confidence = 0.9;

            Dictionary<string, object> cfg = new Dictionary<string, object>();
            List<string> summaryParts = new List<string>();

            int format = DetectBarcodeFormat(lower);
            if (format >= 0)
            {
                cfg["format"] = format;
                string[] names = new string[] { "Code 128", "Code 39", "Code 93", "ITF", "EAN-13", "EAN-8", "UPC-A" };
                summaryParts.Add("格式 " + names[format]);
            }

            Match rangeMatch = Regex.Match(text, @"(?:从\s*)?(\d{1,12})\s*(?:到|至|~|～)\s*(\d{1,12})");
            if (rangeMatch.Success)
            {
                long sVal;
                long eVal;
                if (long.TryParse(rangeMatch.Groups[1].Value, out sVal)
                    && long.TryParse(rangeMatch.Groups[2].Value, out eVal)
                    && eVal >= sVal)
                {
                    cfg["start"] = sVal;
                    cfg["end"] = eVal;
                    long cnt = eVal - sVal + 1;
                    if (cnt > 0 && cnt <= 100000)
                    {
                        cfg["count"] = (int)cnt;
                        summaryParts.Add("范围 " + sVal + "–" + eVal + "（" + cnt + " 个）");
                    }
                }
            }
            else
            {
                Match startMatch = Regex.Match(text, @"(?:起始|开始|从)\s*(?:号|编号)?\s*(\d{1,12})");
                if (startMatch.Success)
                {
                    long startVal;
                    if (long.TryParse(startMatch.Groups[1].Value, out startVal))
                    {
                        cfg["start"] = startVal;
                        summaryParts.Add("起始 " + startVal);
                    }
                }

                int count = ParseSerialCount(text);
                if (count > 0)
                {
                    cfg["count"] = count;
                    summaryParts.Add("数量 " + count);
                }
            }

            string model = ParseSerialModel(text);
            if (!string.IsNullOrEmpty(model))
            {
                cfg["model"] = model;
                summaryParts.Add("型号 " + model);
            }

            Match monthMatch = Regex.Match(text, @"(?:年月|日期|批次)?\s*(20\d{2}(?:0[1-9]|1[0-2]))\b");
            if (monthMatch.Success)
            {
                cfg["month"] = monthMatch.Groups[1].Value;
                summaryParts.Add("年月 " + monthMatch.Groups[1].Value);
            }

            Match colorMatch = Regex.Match(text, @"(?:颜色代码|颜色|色号)\s*[:：]?\s*([A-Za-z0-9]{1,6})");
            if (colorMatch.Success)
            {
                cfg["color"] = colorMatch.Groups[1].Value;
                summaryParts.Add("颜色 " + colorMatch.Groups[1].Value);
            }

            Match digitsMatch = Regex.Match(text, @"(?:流水位数|位数)\s*[:：]?\s*(\d{1,2})|(\d{1,2})\s*位(?:流水)?");
            if (digitsMatch.Success)
            {
                string dStr = !string.IsNullOrEmpty(digitsMatch.Groups[1].Value) ? digitsMatch.Groups[1].Value : digitsMatch.Groups[2].Value;
                int digits;
                if (int.TryParse(dStr, out digits) && digits >= 1 && digits <= 14)
                {
                    cfg["digits"] = digits;
                    summaryParts.Add(digits + " 位");
                }
            }

            Match perBoxMatch = Regex.Match(text, @"(?:每箱|每盒|每包)\s*(\d{1,4})|(\d{1,4})\s*(?:个|张|枚)?\s*/\s*(?:箱|盒|包)");
            if (perBoxMatch.Success)
            {
                string pbStr = !string.IsNullOrEmpty(perBoxMatch.Groups[1].Value) ? perBoxMatch.Groups[1].Value : perBoxMatch.Groups[2].Value;
                int perBox;
                if (int.TryParse(pbStr, out perBox) && perBox >= 1 && perBox <= 500)
                {
                    cfg["perBox"] = perBox;
                    summaryParts.Add("每箱 " + perBox);
                }
            }

            Match colsMatch = Regex.Match(text, @"(?:每行\s*)?(\d{1,2})\s*列|列数\s*[:：]?\s*(\d{1,2})");
            if (colsMatch.Success)
            {
                string cStr = !string.IsNullOrEmpty(colsMatch.Groups[1].Value) ? colsMatch.Groups[1].Value : colsMatch.Groups[2].Value;
                int cols;
                if (int.TryParse(cStr, out cols) && cols >= 1 && cols <= 32)
                {
                    cfg["columns"] = cols;
                    summaryParts.Add(cols + " 列");
                }
            }

            Match sheetMatch = Regex.Match(text, @"(?:整版刀线|外框刀线|整版尺寸|整版)\s*[:：]?\s*(\d+(?:\.\d+)?)\s*[×xX\*]\s*(\d+(?:\.\d+)?)");
            if (sheetMatch.Success)
            {
                double tw;
                double th;
                if (TryParseDouble(sheetMatch.Groups[1].Value, out tw) && TryParseDouble(sheetMatch.Groups[2].Value, out th))
                {
                    cfg["fixedSheet"] = true;
                    cfg["totalW"] = tw;
                    cfg["totalH"] = th;
                    cfg["cut"] = 2;
                    summaryParts.Add("整版刀线 " + tw.ToString(CultureInfo.InvariantCulture) + "×" + th.ToString(CultureInfo.InvariantCulture) + " mm");
                }
            }

            Match singleMatch = Regex.Match(text, @"(?:单码刀线|单码尺寸|单码|条码尺寸|单个尺寸|标签尺寸)\s*[:：]?\s*(\d+(?:\.\d+)?)\s*[×xX\*]\s*(\d+(?:\.\d+)?)");
            if (singleMatch.Success)
            {
                double sw;
                double sh;
                if (TryParseDouble(singleMatch.Groups[1].Value, out sw) && TryParseDouble(singleMatch.Groups[2].Value, out sh))
                {
                    cfg["width"] = sw;
                    cfg["height"] = sh;
                    summaryParts.Add("单码 " + sw.ToString(CultureInfo.InvariantCulture) + "×" + sh.ToString(CultureInfo.InvariantCulture) + " mm");
                    if (lower.Contains("单码刀线"))
                    {
                        cfg["cut"] = 1;
                    }
                }
            }

            if (!cfg.ContainsKey("cut"))
            {
                if (ContainsAny(lower, "无刀线", "不要刀线", "不带刀线", "仅印刷", "关闭刀线"))
                {
                    cfg["cut"] = 0;
                    summaryParts.Add("无刀线");
                }
                else if (ContainsAny(lower, "单码刀线", "单个刀线", "独立刀线", "逐个刀线"))
                {
                    cfg["cut"] = 1;
                    summaryParts.Add("单码刀线");
                }
                else if (ContainsAny(lower, "整版刀线", "外框刀线", "整体刀线"))
                {
                    cfg["cut"] = 2;
                    summaryParts.Add("整版刀线");
                }
            }

            bool hasExportVerb = ContainsAny(lower, "生成", "导出", "运行", "开始", "制作", "打印")
                || (lower.StartsWith("做") && ContainsAny(lower, "流水码", "条码", "条形码", "一批"));
            bool inspectOnly = !hasExportVerb && (
                ContainsAny(lower, "只配置", "仅配置")
                || (ContainsAny(lower, "检查", "查看", "看看", "预览", "校验", "核对")
                    && ContainsAny(lower, "规格", "参数")));

            bool missingCount = !inspectOnly && !cfg.ContainsKey("count");

            plan.PrefillPluginKey = "sn";
            plan.PrefillArgs = new Dictionary<string, object>(cfg, StringComparer.OrdinalIgnoreCase);
            foreach (string k in cfg.Keys)
                plan.PrefilledFields.Add(k);

            if (missingCount)
            {
                plan.OpenTaskTabDirectly = true;
                plan.ActionKind = AiRouteActionKind.PrefillTool;
                plan.MissingFields.Add("count");
                plan.FieldHints["count"] = "请输入生成数量";

                Dictionary<string, object> cfgStep = new Dictionary<string, object>(cfg, StringComparer.OrdinalIgnoreCase);
                cfgStep["missingFields"] = new string[] { "count" };
                plan.Steps.Add(new AiRouteStep("serial_configure", cfgStep, "预填流水码参数并标记缺项"));
                plan.ReplyText = "已新建流水码任务，请先「请输入生成数量」后再导出。";
                return plan;
            }

            if (cfg.Count > 0)
            {
                plan.Steps.Add(new AiRouteStep("serial_configure", cfg, "配置流水码参数"));
            }

            if (inspectOnly)
            {
                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("serial_inspect_spec", new Dictionary<string, object>(), "检查流水码规格"));
                plan.ReplyText = summaryParts.Count > 0
                    ? ("已更新流水码参数（" + string.Join("，", summaryParts.ToArray()) + "），正在检查规格校验结果。")
                    : "正在检查当前流水码规格。";
            }
            else
            {
                plan.OpenTaskTabDirectly = true;
                plan.ActionKind = AiRouteActionKind.PrefillTool;
                plan.Steps.Add(new AiRouteStep("serial_run_export", new Dictionary<string, object>(), "导出流水码文件"));
                plan.ReplyText = summaryParts.Count > 0
                    ? ("已解析流水码任务：" + string.Join("，", summaryParts.ToArray()) + "。已为你打开预览，核对后可手动导出。")
                    : "准备按当前规格导出流水码，请在确认卡片中核对参数。";
            }

            return plan;
        }

        private static AiRoutePlan BuildArtPlan(string text, string lower, List<string> pdfPaths)
        {
            AiRoutePlan plan = new AiRoutePlan();
            plan.Matched = true;
            plan.Confidence = 0.9;

            List<string> summaryParts = new List<string>();
            if (pdfPaths.Count > 0)
            {
                Dictionary<string, object> loadArgs = new Dictionary<string, object>();
                loadArgs["paths"] = pdfPaths.ToArray();
                plan.Steps.Add(new AiRouteStep("art_load_files", loadArgs, "载入待提取文版文件"));
                summaryParts.Add(pdfPaths.Count + " 个文件");
            }

            Dictionary<string, object> cfg = new Dictionary<string, object>();

            Match scaleMatch = Regex.Match(text, @"(\d{1,2})\s*(?:倍|[×xX])|倍率\s*[:：]?\s*(\d{1,2})");
            if (scaleMatch.Success)
            {
                string scStr = !string.IsNullOrEmpty(scaleMatch.Groups[1].Value) ? scaleMatch.Groups[1].Value : scaleMatch.Groups[2].Value;
                int sc;
                if (int.TryParse(scStr, out sc))
                {
                    if (sc < 1) sc = 1;
                    if (sc > 20) sc = 20;
                    cfg["scale"] = sc;
                    summaryParts.Add(sc + " 倍");
                }
            }

            if (ContainsAny(lower, "透明黑字", "透明底黑字", "透明黑"))
            {
                cfg["style"] = 2;
                summaryParts.Add("透明底黑字");
            }
            else if (ContainsAny(lower, "透明白字", "透明底白字", "透明白"))
            {
                cfg["style"] = 3;
                summaryParts.Add("透明底白字");
            }
            else if (ContainsAny(lower, "黑底白字", "黑底"))
            {
                cfg["style"] = 1;
                summaryParts.Add("黑底白字");
            }
            else if (ContainsAny(lower, "白底黑字", "白底"))
            {
                cfg["style"] = 4;
                summaryParts.Add("白底黑字");
            }
            else if (ContainsAny(lower, "自动匹配", "自动配色"))
            {
                cfg["style"] = 0;
                summaryParts.Add("自动匹配文版");
            }

            Match pageMatch = Regex.Match(text, @"第\s*([123一二三])\s*页");
            if (pageMatch.Success)
            {
                string pToken = pageMatch.Groups[1].Value;
                int pageIdx = pToken == "1" || pToken == "一" ? 1 : (pToken == "2" || pToken == "二" ? 2 : 3);
                cfg["page"] = pageIdx;
                summaryParts.Add("仅第 " + pageIdx + " 页");
            }
            else if (ContainsAny(lower, "自动识别页", "自动识别键盘页", "自动选页"))
            {
                cfg["page"] = 0;
                summaryParts.Add("自动识别键盘页");
            }

            if (ContainsAny(lower, "不分离logo", "不分离 logo", "不单独导出logo", "不单独导出 logo", "合并logo", "合并 logo"))
            {
                cfg["splitLogo"] = false;
                summaryParts.Add("不分离 Logo");
            }
            else if (ContainsAny(lower, "分离logo", "分离 logo", "单独导出logo", "单独导出 logo", "拆分logo", "拆分 logo", "独立logo", "独立 logo", "导出logo", "导出 logo"))
            {
                cfg["splitLogo"] = true;
                summaryParts.Add("分离 Logo");
            }

            if (ContainsAny(lower, "不输出坐标", "不要坐标", "不导出坐标", "无坐标"))
            {
                cfg["positions"] = false;
                summaryParts.Add("不输出坐标");
            }
            else if (ContainsAny(lower, "位置坐标", "logo坐标", "logo 坐标", "输出坐标", "导出坐标", "输出位置", "坐标"))
            {
                cfg["positions"] = true;
                summaryParts.Add("输出 Logo 坐标");
            }

            if (ContainsAny(lower, "关闭平滑", "不平滑", "取消平滑"))
            {
                cfg["smooth"] = false;
                summaryParts.Add("关闭平滑描边");
            }
            else if (ContainsAny(lower, "平滑描边", "平滑"))
            {
                cfg["smooth"] = true;
                summaryParts.Add("平滑描边");
            }

            if (ContainsAny(lower, "不按文件建目录", "合并目录", "放一起"))
            {
                cfg["folders"] = false;
                summaryParts.Add("合并输出目录");
            }
            else if (ContainsAny(lower, "按文件建目录", "分目录", "单独目录"))
            {
                cfg["folders"] = true;
                summaryParts.Add("按文件建目录");
            }

            if (cfg.Count > 0)
            {
                plan.Steps.Add(new AiRouteStep("art_configure", cfg, "配置文版提取参数"));
            }

            bool inspectQueue = ContainsAny(lower, "查看队列", "检查队列", "队列有哪些")
                && !ContainsAny(lower, "导出", "提取", "开始", "运行");
            bool loadOnly = ContainsAny(lower, "只载入", "仅载入", "只导入", "仅导入", "只加载", "仅加载", "只配置", "仅配置")
                && !ContainsAny(lower, "导出", "运行", "开始");
            bool explicitExport = ContainsAny(lower, "导出", "开始导出", "运行导出", "直接导出");

            if (inspectQueue)
            {
                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("art_inspect_queue", new Dictionary<string, object>(), "检查文版提取队列"));
                plan.ReplyText = "正在查看文版提取文件队列。";
            }
            else if (loadOnly)
            {
                plan.ActionKind = AiRouteActionKind.PrefillTool;
                plan.ReplyText = summaryParts.Count > 0
                    ? ("已载入并配置文版提取参数：" + string.Join("，", summaryParts.ToArray()) + "。")
                    : "已切换到文版提取配置。";
            }
            else
            {
                plan.Steps.Add(new AiRouteStep("art_run_export", new Dictionary<string, object>(), "执行文版批量提取导出"));
                plan.ReplyText = summaryParts.Count > 0
                    ? ("已解析文版提取任务：" + string.Join("，", summaryParts.ToArray()) + "。")
                    : "准备执行文版提取导出，请在确认卡片中核对参数。";
            }

            plan.PrefillPluginKey = "art";
            plan.PrefillArgs = new Dictionary<string, object>(cfg, StringComparer.OrdinalIgnoreCase);
            foreach (string k in cfg.Keys) plan.PrefilledFields.Add(k);
            plan.AttachedFiles = new List<string>(pdfPaths);

            if (!inspectQueue && pdfPaths.Count == 0)
            {
                plan.MissingFields.Add("files");
                plan.FieldHints["files"] = "请选择 PDF 文版文件";
            }

            // "文版提取并指定 20 倍" (with or without PDFs, unless explicit export requested with files) opens prefilled art tab directly!
            if (loadOnly || (!inspectQueue && (pdfPaths.Count == 0 || (!explicitExport && cfg.Count > 0))))
            {
                plan.OpenTaskTabDirectly = true;
                plan.ActionKind = AiRouteActionKind.PrefillTool;
            }

            return plan;
        }

        private sealed class DielineNegationInfo
        {
            public string PositiveText;
            public string PositiveLower;
            public List<string> ExcludedKeywords;
            public bool NegatesWindow;
            public bool NegatesFlatOrientation;
            public bool NegatesStandingOrientation;
            public bool NegatesLandscapeOrientation;

            public DielineNegationInfo()
            {
                PositiveText = "";
                PositiveLower = "";
                ExcludedKeywords = new List<string>();
            }
        }

        private sealed class DielineScenarioSignals
        {
            public bool HasStrongScenario;
            public bool IsProductSizing;
            public string ProductName;
            public string Scenario;
            public int LoadLevel;
            public bool RequireWindow;
            public bool RequireHandle;
            public bool RequireHanger;
            public bool RequireGlueFree;
            public bool RequireDoubleWall;
            public bool RequireTearStrip;
            public bool PreferRigidGift;
            public bool PreferDisplay;
            public bool PreferStanding;
            public bool PreferFragileProtection;
            public bool HasExplicitClearance;
            public double ClearanceMm;

            public DielineScenarioSignals()
            {
                ProductName = "";
                Scenario = "";
            }
        }

        private static AiRoutePlan BuildDielinePlan(string text, string lower, Dictionary<string, object> activeDielineContext)
        {
            AiRoutePlan plan = new AiRoutePlan();
            plan.Matched = true;
            plan.Confidence = 0.93;

            // 0. Extract negations ("不要双插盒，换成扣底盒", "别用大面做底，改回小面立式", "不要开窗")
            DielineNegationInfo neg = ExtractDielineNegations(text, lower);
            DielineScenarioSignals sig = ExtractDielineScenarioSignals(text, lower, neg);

            // 1. Consultation / Advisory / Comparison guard (prevent misfiring dieline_generate on Q&A!)
            AiRoutePlan advisory = TryBuildDielineAdvisoryPlan(text, lower, sig);
            if (advisory != null)
                return advisory;

            // 2. Craft auto-fix intent ("帮我修复工艺警告", "一键优化当前刀线")
            if (IsDielineAutoFixIntent(lower))
            {
                Dictionary<string, object> fixArgs = new Dictionary<string, object>();
                bool allowMat = !ContainsAny(lower, "不改纸厚", "别改纸厚", "不换纸", "保持纸厚");
                bool allowOrient = ContainsAny(lower, "朝向", "方向", "立式", "小面做底", "全部修复", "全部优化");
                fixArgs["includeMaterial"] = allowMat;
                fixArgs["includeOrientation"] = allowOrient;
                plan.Confidence = 0.92;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("dieline_autofix", fixArgs, "自动修复包装刀线工艺警告"));
                plan.ReplyText = "正在检查并自动修复当前包装刀线的工艺警告（水口、锁槽、折边间距、开窗边距等）。";
                return plan;
            }

            // 3. Read-only detailed dieline state inspection ("查看当前刀线参数", "当前盒子内尺寸和外尺寸是多少")
            if (IsDielineInspectIntent(text, lower))
            {
                plan.Confidence = 0.92;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("dieline_inspect", new Dictionary<string, object>(), "读取当前包装刀线工程参数与工艺诊断"));
                plan.ReplyText = "正在读取当前包装刀线的详细参数、有效内外尺寸及工艺诊断。";
                return plan;
            }

            // 4. Explicit box recommendation intent ("推荐几款适合装重物的盒子", "什么盒型适合挂货架")
            if (IsDielineRecommendIntent(text, lower, sig))
            {
                Dictionary<string, object> recArgs = BuildRecommendToolArgs(text, sig, neg, null, null, null);
                plan.Confidence = 0.88;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("dieline_recommend", recArgs, "按使用场景智能推荐包装盒型"));
                plan.ReplyText = "正在根据你的包装需求与约束从 148 款盒型中筛选推荐方案。";
                return plan;
            }

            // 5. Catalog Search / Box Library browse intent ("显示所有飞机盒", "查看天地盒有哪些", "搜索扣底盒")
            if (IsDielineSearchIntent(text, lower))
            {
                string query = ExtractDielineSearchQuery(text);
                Dictionary<string, object> searchArgs = new Dictionary<string, object>();
                searchArgs["query"] = query;
                searchArgs["openLibrary"] = true;
                string matchedCat = TryMatchDielineCategory(query);
                if (!string.IsNullOrEmpty(matchedCat))
                    searchArgs["category"] = matchedCat;

                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("dieline_search_boxes", searchArgs, "搜索并筛选包装盒型库"));
                plan.ReplyText = string.IsNullOrEmpty(query)
                    ? ("正在打开包装刀线盒型库并展示全部 " + DielineCatalog.Count + " 款盒型。")
                    : ("正在盒型库中筛选「" + query + "」相关盒型。");
                return plan;
            }

            // 6. Detect export intent WITHOUT short-circuiting compound prompts ("把长度改250并导出DXF")
            bool wantsExport = IsDielineExportIntent(lower);
            string exportFmt = wantsExport ? DetectDielineExportFormat(lower) : "";

            // 7. Parse all parameters: relative edits, box resolution/recommendation, dimensions/units/clearance, material, basis, window/craft
            Dictionary<string, object> args = new Dictionary<string, object>();
            List<string> summaryParts = new List<string>();
            List<string> reasoningNotes = new List<string>();

            string textWithoutRelatives;
            bool hasRelativeEdits = ParseDielineRelativeEdits(text, lower, activeDielineContext, args, summaryParts, out textWithoutRelatives);

            bool isGenericBoxFallback;
            DielineDesign matchedBox = ResolveExplicitDielineBox(neg.PositiveText, neg.PositiveLower, neg.ExcludedKeywords, out isGenericBoxFallback);
            bool mentionsWindow = !neg.NegatesWindow && (sig.RequireWindow || ContainsAny(neg.PositiveLower, "开窗", "透明窗", "带窗", "视窗", "窗口"));

            // Parse material & thickness early so we know if user explicitly specified material
            ParseDielineMaterialAndThickness(textWithoutRelatives, textWithoutRelatives.ToLowerInvariant(), args, summaryParts);
            bool userSpecifiedMaterialOrBoard = args.ContainsKey("material") || args.ContainsKey("thickness") || args.ContainsKey("boardStep") || args.ContainsKey("deltaThickness");

            ParseDielineBasis(lower, args, summaryParts);
            ParseDielineWindowAndCraft(textWithoutRelatives, lower, neg, mentionsWindow, args, summaryParts);

            // If no explicit specific box was named (or only generic "包装盒/快递盒/电商盒" while user gave strong scenario/product/load/exclusion traits),
            // use semantic catalog recommendation!
            DielineRecommendation semanticRec = null;
            bool shouldUseSemanticRec = (matchedBox == null || isGenericBoxFallback)
                && (sig.HasStrongScenario || neg.ExcludedKeywords.Count > 0)
                && !hasRelativeEdits
                && !IsPureCraftOrCurrentUpdate(lower, matchedBox != null && !isGenericBoxFallback);

            // Preserve existing contract: "给我做一个带开窗的包装盒" (no hanger/heavy/keyboard/etc. extra scenario) -> N10
            if (shouldUseSemanticRec && isGenericBoxFallback && mentionsWindow
                && !sig.RequireHanger && !sig.RequireHandle && !sig.RequireDoubleWall
                && !sig.RequireTearStrip && !sig.RequireGlueFree && !sig.PreferRigidGift
                && !sig.PreferDisplay && !sig.PreferFragileProtection
                && sig.LoadLevel == 0 && string.IsNullOrEmpty(sig.ProductName)
                && neg.ExcludedKeywords.Count == 0)
            {
                shouldUseSemanticRec = false;
            }

            if (shouldUseSemanticRec)
            {
                semanticRec = ResolveSemanticRecommendedBox(text, sig, neg, null, null, null);
                if (semanticRec != null && semanticRec.Design != null)
                {
                    matchedBox = semanticRec.Design;
                    isGenericBoxFallback = false;
                    if (sig.RequireWindow && !args.ContainsKey("window") && !neg.NegatesWindow)
                    {
                        args["window"] = true;
                        summaryParts.Add("带开窗");
                    }
                    if (!userSpecifiedMaterialOrBoard && semanticRec.RecommendedBoardMm > 0)
                    {
                        if (!string.IsNullOrEmpty(semanticRec.RecommendedMaterial))
                            args["material"] = semanticRec.RecommendedMaterial;
                        args["thickness"] = semanticRec.RecommendedBoardMm;
                        summaryParts.Add((string.IsNullOrEmpty(semanticRec.RecommendedMaterial) ? "推荐纸厚" : semanticRec.RecommendedMaterial)
                            + " " + DielineNet.FormatMm(semanticRec.RecommendedBoardMm) + " mm");
                    }
                    string why = BuildRecommendationReasonSummary(semanticRec);
                    if (!string.IsNullOrEmpty(why))
                        reasoningNotes.Add(why);
                }
            }

            // Resolve active box from context when updating without an explicit box name (for orientation/dimension awareness)
            DielineDesign activeContextBox = ResolveActiveBoxFromContext(activeDielineContext);
            DielineDesign effectiveDimBox = matchedBox ?? activeContextBox;

            string orientationNote;
            bool hasDims = ParseDielineDimensions(
                textWithoutRelatives,
                neg.PositiveLower,
                effectiveDimBox,
                sig,
                neg,
                args,
                summaryParts,
                out orientationNote);

            // Re-score recommendation with parsed dimensions if semantic recommendation was used and dimensions exist
            if (shouldUseSemanticRec && hasDims && args.ContainsKey("length") && args.ContainsKey("width"))
            {
                double dl = Convert.ToDouble(args["length"], CultureInfo.InvariantCulture);
                double dw = Convert.ToDouble(args["width"], CultureInfo.InvariantCulture);
                double? dh = args.ContainsKey("height") ? (double?)Convert.ToDouble(args["height"], CultureInfo.InvariantCulture) : null;
                DielineRecommendation refined = ResolveSemanticRecommendedBox(text, sig, neg, dl, dw, dh);
                if (refined != null && refined.Design != null && (semanticRec == null || refined.Design.Id != semanticRec.Design.Id))
                {
                    semanticRec = refined;
                    matchedBox = refined.Design;
                }
            }

            if (!string.IsNullOrEmpty(orientationNote))
                reasoningNotes.Add(orientationNote);

            // Pure export (no box, no dims, no material/craft/relative edits) -> single dieline_export step
            bool hasAnyEditOrSpec = matchedBox != null || hasDims || hasRelativeEdits || args.Count > 0;
            if (wantsExport && !hasAnyEditOrSpec)
            {
                Dictionary<string, object> exportArgs = new Dictionary<string, object>();
                exportArgs["format"] = exportFmt;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("dieline_export", exportArgs, "导出包装刀线文件"));
                plan.ReplyText = "准备将当前包装刀线导出为 " + FormatDielineExportLabel(exportFmt) + "，请在确认卡片中核对参数。";
                return plan;
            }

            // 8. Continuous active-session update intent ("把当前盒子的长度修改为250毫米", "加高20", "不要双插盒，换成扣底盒")
            bool isBoxSwitchUpdate = matchedBox != null && !isGenericBoxFallback && IsBoxSwitchPhrase(neg.PositiveLower) && !hasDims && !HasExplicitCreateVerb(lower);
            bool isUpdate = hasRelativeEdits || isBoxSwitchUpdate || IsDielineUpdateIntent(lower, matchedBox != null && !isGenericBoxFallback, hasDims);

            if (isUpdate)
            {
                if (matchedBox != null && (!isGenericBoxFallback || isBoxSwitchUpdate))
                {
                    args["box"] = matchedBox.Code;
                    args["boxId"] = matchedBox.Id;
                    if (isBoxSwitchUpdate && !args.ContainsKey("keepDimensions"))
                        args["keepDimensions"] = true;
                    summaryParts.Insert(0, matchedBox.Name + " (" + matchedBox.Code + ")");
                }

                plan.ActionKind = AiRouteActionKind.Default;
                plan.Confidence = hasRelativeEdits || args.Count > 0 ? 0.92 : 0.72;
                plan.Steps.Add(new AiRouteStep("dieline_update", args, "更新当前包装刀线参数"));

                if (wantsExport)
                {
                    Dictionary<string, object> exportArgs = new Dictionary<string, object>();
                    exportArgs["format"] = exportFmt;
                    plan.Steps.Add(new AiRouteStep("dieline_export", exportArgs, "导出包装刀线文件"));
                }

                string noteSuffix = reasoningNotes.Count > 0 ? (" " + string.Join(" ", reasoningNotes.ToArray())) : "";
                if (wantsExport)
                {
                    plan.ReplyText = (summaryParts.Count > 0
                        ? ("正在更新当前包装刀线参数（" + string.Join("，", summaryParts.ToArray()) + "），完成后准备导出为 " + FormatDielineExportLabel(exportFmt) + "。")
                        : ("正在更新当前包装刀线，并准备导出为 " + FormatDielineExportLabel(exportFmt) + "。"))
                        + noteSuffix;
                }
                else
                {
                    plan.ReplyText = (summaryParts.Count > 0
                        ? ("正在更新当前包装刀线参数：" + string.Join("，", summaryParts.ToArray()) + "。")
                        : "正在更新当前包装刀线。")
                        + noteSuffix;
                }
                plan.ReasoningNote = string.Join("；", reasoningNotes.ToArray());
                return plan;
            }

            // 9. Generate / Preview new box dieline
            if (matchedBox == null && mentionsWindow)
            {
                matchedBox = DielineCatalog.ResolveBestMatch("开窗盒");
            }
            if (matchedBox != null)
            {
                args["box"] = matchedBox.Code;
                args["boxId"] = matchedBox.Id;
                summaryParts.Insert(0, matchedBox.Name + " (" + matchedBox.Code + ")");
            }

            bool hasL = args.ContainsKey("length");
            bool hasW = args.ContainsKey("width");
            bool hasH = args.ContainsKey("height");
            bool needsHeight = matchedBox == null || matchedBox.SupportsHeight;

            if (!hasL)
            {
                plan.MissingFields.Add("length");
                plan.FieldHints["length"] = "请补充盒长 L（mm），已暂用默认示例尺寸预览";
            }
            if (!hasW)
            {
                plan.MissingFields.Add("width");
                plan.FieldHints["width"] = "请补充盒宽 W（mm），已暂用默认示例尺寸预览";
            }
            if (needsHeight && !hasH)
            {
                plan.MissingFields.Add("height");
                plan.FieldHints["height"] = "请补充盒高 H（mm），已暂用默认示例尺寸预览";
            }

            if (plan.MissingFields.Count > 0)
            {
                args["missingFields"] = plan.MissingFields.ToArray();
            }

            plan.PrefillPluginKey = "dieline";
            plan.PrefillArgs = new Dictionary<string, object>(args, StringComparer.OrdinalIgnoreCase);
            foreach (string k in args.Keys)
            {
                if (!string.Equals(k, "missingFields", StringComparison.OrdinalIgnoreCase))
                    plan.PrefilledFields.Add(k);
            }

            plan.Confidence = ComputeGenerateConfidence(matchedBox, isGenericBoxFallback, semanticRec != null, plan.MissingFields.Count);
            plan.ReasoningNote = string.Join("；", reasoningNotes.ToArray());
            plan.ActionKind = AiRouteActionKind.Default;
            plan.Steps.Add(new AiRouteStep("dieline_generate", args, "生成并预览包装刀线"));

            if (wantsExport)
            {
                Dictionary<string, object> exportArgs = new Dictionary<string, object>();
                exportArgs["format"] = exportFmt;
                plan.Steps.Add(new AiRouteStep("dieline_export", exportArgs, "导出包装刀线文件"));
            }

            string extraReason = reasoningNotes.Count > 0 ? (" " + string.Join(" ", reasoningNotes.ToArray())) : "";
            if (plan.MissingFields.Count > 0)
            {
                string boxLabel = matchedBox != null ? (matchedBox.Name + "（" + matchedBox.Code + "）") : "包装盒";
                string missingLabel = FormatMissingDielineFields(plan.MissingFields);
                plan.ReplyText = "已为你准备「" + boxLabel + "」"
                    + (mentionsWindow ? "并开启开窗" : "")
                    + "，当前未指定" + missingLabel + "，已先按推荐默认尺寸打开实时预览，你可以直接在右侧修改尺寸或继续说「把当前盒子的长度修改为250毫米」。"
                    + extraReason;
            }
            else
            {
                string exportNote = wantsExport ? ("，随后准备导出为 " + FormatDielineExportLabel(exportFmt)) : "";
                plan.ReplyText = summaryParts.Count > 0
                    ? ("正在生成包装刀线实时预览：" + string.Join("，", summaryParts.ToArray()) + exportNote + "。" + extraReason)
                    : ("正在打开包装刀线实时预览" + exportNote + "。");
            }

            return plan;
        }

        private static double ComputeGenerateConfidence(DielineDesign matchedBox, bool isGenericFallback, bool fromSemanticRec, int missingDimCount)
        {
            if (matchedBox != null && !isGenericFallback && !fromSemanticRec && missingDimCount == 0)
                return 0.95;
            if (matchedBox != null && fromSemanticRec && missingDimCount == 0)
                return 0.88;
            if (matchedBox != null && !isGenericFallback)
                return 0.86;
            if (matchedBox != null && fromSemanticRec)
                return 0.80;
            return missingDimCount == 0 ? 0.78 : 0.68;
        }

        private static DielineNegationInfo ExtractDielineNegations(string text, string lower)
        {
            DielineNegationInfo info = new DielineNegationInfo();
            info.PositiveText = text ?? "";
            info.PositiveLower = lower ?? "";
            info.NegatesWindow = ContainsAny(lower, "关闭开窗", "取消开窗", "不要开窗", "去掉开窗", "无开窗", "不开窗", "别开窗", "不带开窗", "不用开窗");

            string[] boxNegTokens = new string[]
            {
                "双插盒", "反插盒", "正插盒", "同向插盒", "薄卡反插", "双插", "反插", "正插",
                "飞机盒", "双壁飞机盒", "快递盒",
                "天地盒", "天地盖", "书型盒", "抽屉盒", "扣底盒", "锁底盒", "自动底盒", "扣底", "锁底",
                "手提盒", "手提袋", "挂耳盒", "展示盒", "纸箱", "外箱", "开窗盒", "开窗"
            };
            string[] orientNegTokens = new string[]
            {
                "大面做底", "大面锁底", "宽面做底", "扁底", "扁盒", "平装",
                "窄面做底", "窄面锁底", "窄底", "横式锁底", "横式",
                "小面做底", "小面锁底", "小底", "立式锁底", "立式"
            };

            MatchCollection negMatches = Regex.Matches(
                info.PositiveText,
                @"(?:不要用|不要做|不要|别用|不用|别做|别选|换掉|排除|而非|不是|去掉|取消)\s*([^，,。；;！？!?\n]{1,14})",
                RegexOptions.IgnoreCase);

            List<string> toStripFromPositive = new List<string>();
            for (int i = 0; i < negMatches.Count; i++)
            {
                string fullSeg = negMatches[i].Value;
                string body = negMatches[i].Groups[1].Value;
                string bodyLower = body.ToLowerInvariant();

                // Do not mask craft negation clauses that ParseDielineWindowAndCraft reads directly (like 不要反压线 / 不要底部双插 / 不要水口)
                if (ContainsAny(bodyLower, "反压线", "水口", "避位", "底部双插", "双插锁底", "指扣", "圆角", "标注", "部件"))
                    continue;

                bool matchedBoxOrOrient = false;
                for (int j = 0; j < boxNegTokens.Length; j++)
                {
                    if (bodyLower.Contains(boxNegTokens[j]))
                    {
                        matchedBoxOrOrient = true;
                        if (!info.ExcludedKeywords.Contains(boxNegTokens[j]))
                            info.ExcludedKeywords.Add(boxNegTokens[j]);
                        if (boxNegTokens[j] == "双插盒" && !info.ExcludedKeywords.Contains("双插"))
                            info.ExcludedKeywords.Add("双插");
                        if (boxNegTokens[j] == "开窗" || boxNegTokens[j] == "开窗盒")
                            info.NegatesWindow = true;
                    }
                }
                for (int j = 0; j < orientNegTokens.Length; j++)
                {
                    if (bodyLower.Contains(orientNegTokens[j]))
                    {
                        matchedBoxOrOrient = true;
                        if (ContainsAny(orientNegTokens[j], "大面", "宽面", "扁", "平装"))
                            info.NegatesFlatOrientation = true;
                        else if (ContainsAny(orientNegTokens[j], "窄", "横"))
                            info.NegatesLandscapeOrientation = true;
                        else
                            info.NegatesStandingOrientation = true;
                    }
                }
                if (matchedBoxOrOrient)
                    toStripFromPositive.Add(fullSeg);
            }

            for (int i = 0; i < toStripFromPositive.Count; i++)
            {
                info.PositiveText = info.PositiveText.Replace(toStripFromPositive[i], " ");
            }
            info.PositiveLower = info.PositiveText.ToLowerInvariant();
            return info;
        }

        private static DielineScenarioSignals ExtractDielineScenarioSignals(string text, string lower, DielineNegationInfo neg)
        {
            DielineScenarioSignals sig = new DielineScenarioSignals();
            string pos = neg.PositiveLower;

            // Detect explicit product-clearance request ("每边留2mm缓冲余量", "每边留2毫米海绵余量", "单边预留3mm EVA间隙")
            Match clrMatch = Regex.Match(
                text,
                @"(?:每边|单边|四周|各边|左右上下|单侧)?\s*(?:留|预留|加|加上)\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:[\u4e00-\u9fa5A-Za-z]{0,6})?\s*(?:余量|间隙|空间|缝隙|空隙)",
                RegexOptions.IgnoreCase);
            if (clrMatch.Success)
            {
                double cv;
                if (TryParseDouble(clrMatch.Groups[1].Value, out cv) && cv >= 0 && cv <= 100)
                {
                    sig.HasExplicitClearance = true;
                    sig.ClearanceMm = IsCmUnit(clrMatch.Groups[2].Value) ? (cv * 10.0) : cv;
                    sig.IsProductSizing = true;
                }
            }

            if (ContainsAny(lower, "装一瓶", "装一把", "装一个", "装一台", "装一套", "装一盒", "装一只", "装一件", "装一支",
                "里面装", "装的东西", "内装", "装得下", "放得下", "放得进",
                "产品尺寸", "实物尺寸", "物品尺寸", "物体尺寸", "机器尺寸", "瓶子尺寸", "键盘尺寸", "设备尺寸", "内物"))
            {
                sig.IsProductSizing = true;
            }

            // Detect weight cues (e.g. "2kg", "3公斤", "5斤")
            Match kgMatch = Regex.Match(text, @"(\d+(?:\.\d+)?)\s*(kg|公斤|千克|斤)", RegexOptions.IgnoreCase);
            if (kgMatch.Success)
            {
                double wt;
                if (TryParseDouble(kgMatch.Groups[1].Value, out wt))
                {
                    string wu = kgMatch.Groups[2].Value.ToLowerInvariant();
                    double kg = wu == "斤" ? wt * 0.5 : wt;
                    if (kg >= 3.0) sig.LoadLevel = 4;
                    else if (kg >= 1.5) sig.LoadLevel = 3;
                    else if (kg >= 0.5) sig.LoadLevel = 2;
                    else sig.LoadLevel = 1;
                    sig.HasStrongScenario = true;
                }
            }

            if (ContainsAny(pos, "重型", "重货", "重物", "五金", "工具", "承重", "结实", "高抗压", "抗压", "大件"))
            {
                sig.LoadLevel = Math.Max(sig.LoadLevel, 4);
                sig.RequireDoubleWall = ContainsAny(pos, "快递", "邮寄", "电商", "发货", "飞机", "重型", "抗压");
                sig.HasStrongScenario = true;
                if (ContainsAny(pos, "五金")) sig.ProductName = "五金配件";
                else if (ContainsAny(pos, "工具")) sig.ProductName = "工具";
            }

            if (ContainsAny(pos, "机械键盘", "键盘", "3c", "电子产品", "数码", "平板", "路由器", "主板", "防撞", "护边", "缓冲", "防摔", "易碎", "陶瓷"))
            {
                sig.PreferFragileProtection = true;
                sig.HasStrongScenario = true;
                if (ContainsAny(pos, "机械键盘", "键盘"))
                {
                    sig.ProductName = "机械键盘";
                    sig.RequireDoubleWall = true;
                }
                else if (ContainsAny(pos, "陶瓷")) sig.ProductName = "陶瓷易碎品";
            }

            if (ContainsAny(pos, "精华液", "精华", "玻璃瓶", "瓶装", "精油", "乳液", "爽肤水", "卸妆水", "护肤瓶", "化妆品瓶", "香水瓶"))
            {
                sig.ProductName = ContainsAny(pos, "精华") ? "精华液" : (ContainsAny(pos, "香水") ? "香水" : "玻璃瓶");
                sig.PreferStanding = true;
                sig.PreferFragileProtection = true;
                sig.LoadLevel = Math.Max(sig.LoadLevel, 2);
                sig.HasStrongScenario = true;
            }
            else if (ContainsAny(pos, "口红", "唇釉", "眉笔", "睫毛膏", "眼线笔"))
            {
                sig.ProductName = "口红";
                sig.LoadLevel = 1;
                sig.PreferStanding = true;
                sig.HasStrongScenario = true;
            }

            if (ContainsAny(pos, "站立包装", "竖放", "竖装", "立式"))
                sig.PreferStanding = true;

            if (!neg.NegatesWindow && ContainsAny(pos, "开窗", "透明窗", "带窗", "视窗", "看到里面", "看见里面", "可见内容", "露出来", "透视"))
            {
                sig.RequireWindow = true;
                if (ContainsAny(pos, "看到里面", "看见里面", "可见内容", "透视"))
                    sig.HasStrongScenario = true;
            }

            if (ContainsAny(pos, "挂货架", "超市挂", "挂钩", "挂孔", "挂耳", "吊耳", "商超挂"))
            {
                sig.RequireHanger = true;
                sig.HasStrongScenario = true;
                sig.Scenario = "超市挂货架";
            }

            if (ContainsAny(pos, "手提", "提手", "手拎", "拎手", "外带", "手带"))
            {
                sig.RequireHandle = true;
                sig.HasStrongScenario = true;
            }

            if (ContainsAny(pos, "退货", "易撕", "拉链", "双胶条", "方便拆箱", "好拆箱", "方便顾客拆箱", "二次封箱"))
            {
                sig.RequireTearStrip = true;
                sig.HasStrongScenario = true;
                sig.Scenario = "电商易撕退货";
            }

            if (ContainsAny(pos, "免胶带", "无胶", "不用胶带", "自锁"))
            {
                sig.RequireGlueFree = true;
                sig.HasStrongScenario = true;
            }

            if (ContainsAny(pos, "防盗", "防弹开", "安全锁"))
            {
                sig.HasStrongScenario = true;
                sig.Scenario = "防盗运输";
            }

            if (ContainsAny(pos, "送礼", "高端礼盒", "精品礼盒", "高级感", "磁吸", "首饰", "手表", "伴手礼", "茶叶礼盒"))
            {
                sig.PreferRigidGift = true;
                sig.HasStrongScenario = true;
                sig.Scenario = "高端送礼";
            }

            if (ContainsAny(pos, "台面展示", "摆货架", "陈列", "展示托", "pdq"))
            {
                sig.PreferDisplay = true;
                sig.HasStrongScenario = true;
                sig.Scenario = "货架陈列展示";
            }

            if (string.IsNullOrEmpty(sig.Scenario))
            {
                if (ContainsAny(pos, "顺丰", "快递", "邮寄", "发货", "电商", "物流"))
                    sig.Scenario = "电商快递发货";
                else if (sig.PreferStanding && !string.IsNullOrEmpty(sig.ProductName))
                    sig.Scenario = "日化彩盒站立包装";
            }

            return sig;
        }

        private static AiRoutePlan TryBuildDielineAdvisoryPlan(string text, string lower, DielineScenarioSignals sig)
        {
            // Never treat as pure Q&A if the user gave concrete dimensions, edit/create/export/autofix commands, or explicit catalog search/recommend
            if (Regex.IsMatch(text, @"\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*\d+", RegexOptions.IgnoreCase))
                return null;
            if (ContainsAny(lower, "帮我生成", "生成一个", "做一个", "做个", "画一个", "新建", "导出", "修改", "改成", "改为", "改到", "加到", "设为", "调成", "调为", "换成", "改用", "显示所有", "列出所有", "搜索", "筛选", "一键修复", "自动修复", "修复警告", "加上水口", "关闭水口", "开启反压线", "关闭反压线", "隐藏部件", "显示部件", "推荐几款", "推荐几个", "推荐个盒", "推荐一个盒"))
                return null;
            if (HasDielineRelativeEditCue(text, lower, false))
                return null;

            bool isQuestion = ContainsAny(lower,
                "哪个", "哪款", "哪种", "有什么区别", "区别", "为什么", "为啥", "怎么选", "如何选",
                "怎么用", "怎么办", "怎么防", "如何防", "怎么避免", "不塌底", "容易塌", "是什么", "啥意思",
                "有什么用", "作用", "好不好", "行不行", "能不能", "适合吗", "够不够", "还是", "？", "?");

            if (!isQuestion)
                return null;

            // If user explicitly asks "什么盒子适合装..." without comparing two box types, let dieline_recommend handle it
            if (ContainsAny(lower, "什么盒", "哪种盒", "用什么盒") && ContainsAny(lower, "适合装", "装") && !ContainsAny(lower, "区别", "哪个", "还是"))
                return null;

            AiRoutePlan plan = new AiRoutePlan();
            plan.Matched = true;
            plan.ActionKind = AiRouteActionKind.Chat;
            plan.IsAdvisoryQuery = true;
            plan.NeedsOnlineReasoning = true;
            plan.Confidence = 0.55;
            plan.ReasoningNote = "识别为包装结构/工艺咨询问题，避免误触发刀线生成；离线返回工程要点，在线模型将接管深度分析。";

            if (ContainsAny(lower, "飞机盒") && ContainsAny(lower, "扣底", "锁底", "双插", "天地"))
            {
                plan.ReplyText =
                    "**常见盒型承重与场景对比：**\n"
                    + "• **飞机盒（HX24 / N15 双壁 / N16 重型）**：一体瓦楞折成、侧壁双层抗压，平放承重与快递抗摔最强，适合电商发货、3C、五金重货。\n"
                    + "• **扣底/锁底盒（HX7 / 自动底 HX8）**：底部 1-2-3 互锁或预粘自动锁底，立式承重明显优于双插盒，适合 0.5–2kg 瓶装、日化、小家电。\n"
                    + "• **双插盒（HX1）**：成本最低、无底锁结构，仅建议 < 500g 轻质品（口红、小配件、彩盒）。\n"
                    + "• **天地盒（HX39）**：2mm 灰板硬盒、展示高级感强，适合礼盒但堆码快递需另配外箱。\n"
                    + "如需直接出图，可告诉我产品尺寸与场景（如「装2kg五金的快递盒 300×200×70」）。";
            }
            else if (ContainsAny(lower, "锁底", "扣底") && ContainsAny(lower, "塌底", "怎么用", "方向", "双插", "费纸", "承重"))
            {
                plan.ReplyText =
                    "**锁底/扣底盒（HX7/HX8）防塌底与省纸要点：**\n"
                    + "1. **用小面做底（立式常规）**：让最小面 `L×W` 做锁底面、最长边做盒高 `H`（避免宽 > 高的扁底结构，可省纸 30–50% 且底片咬合更牢）。\n"
                    + "2. **长宽比大时开启「底部双插」**：当 `L/W > 2.2`（尤其是 > 3.5）时设为双插锁底，防止长插舌偏折松脱。\n"
                    + "3. **纸材与承重匹配**：> 0.5kg 建议用厚卡（0.5mm）或 350 对裱（1.2mm）/ 三层 E 瓦（1.5mm）；重物优先选自动扣底（HX8）或重型飞机盒（N16）。\n"
                    + "你可以直接说「切回小面做底」或「开启底部双插」立即应用到当前刀线。";
            }
            else if (ContainsAny(lower, "水口", "避位槽", "锁槽", "反压线"))
            {
                plan.ReplyText =
                    "**模切刀线核心工艺参数说明：**\n"
                    + "• **水口（避位清角槽 `reliefGap`）**：折耳/侧翼与主壁交汇处的工艺缺口，防止厚纸/瓦楞折合时顶死或起皱；常规建议 **≥ 1.5 倍纸厚**（白卡 0.8–1.2mm，E 瓦 2.0–2.5mm，留 0 可按纸厚自动计算）。\n"
                    + "• **实体锁槽（`slotWidth`）**：替代零宽单切缝，建议 **≥ 1.15–1.5 倍纸厚**，避免插耳卡死撕裂。\n"
                    + "• **反压线（`enableReverseCrease`）**：双壁飞机盒回折内壁使用的反向压痕层，利于瓦楞向内 180° 平整翻折防爆线。\n"
                    + "可直接说「水口加大1mm」「开启反压线」或「自动修复工艺警告」来调整当前刀线。";
            }
            else if (ContainsAny(lower, "纸厚", "瓦楞", "e瓦", "b瓦", "c瓦", "灰板", "白卡", "对裱", "防潮"))
            {
                plan.ReplyText =
                    "**常用包装纸材选型参考：**\n"
                    + "• **白卡 0.35mm / 厚卡 0.5mm**：口红、化妆品彩盒、轻质双插/扣底盒。\n"
                    + "• **350 对裱 1.2mm / 微瓦 1.0mm**：中高端彩盒、需要挺度但希望边缘精致的锁底盒。\n"
                    + "• **三层 E 瓦 1.5mm**：标准电商飞机盒（N15/HX24），兼顾印刷面平整与抗压。\n"
                    + "• **三层 B 瓦 2.0mm / 五层瓦 2.5–4.0mm**：重货、五金、3C 抗压箱（N16/HX31）。\n"
                    + "• **灰板 2.0mm**：天地盒（HX39）、书型盒（HX37）、精品硬礼盒；防潮可配合覆哑膜/光膜或内衬 PE 袋。";
            }
            else if (ContainsAny(lower, "内尺寸", "外尺寸", "内径", "外径", "压线中心"))
            {
                plan.ReplyText =
                    "**包装尺寸基准说明（内尺寸 / 压线中心 / 外尺寸）：**\n"
                    + "• **内尺寸（`basis=1`，最常用）**：按内装物 + 缓冲余量填写，系统自动向外补偿纸厚，确保产品装得下。\n"
                    + "• **外尺寸（`basis=2`）**：受外箱装箱数、货架或物流体积限制时使用，系统自动向内扣减纸厚。\n"
                    + "• **压线中心（`basis=0`）**：模切刀版厂画图默认基准，薄卡影响小，瓦楞厚纸建议按内尺寸设计。";
            }
            else
            {
                plan.ReplyText =
                    "这是一个包装结构/工艺咨询问题。你可以直接描述**产品名称、三维尺寸（如 200×120×60）、重量与使用场景（快递/送礼/挂货架/开窗）**，我可以立即为你推荐盒型并生成刀线；如需深度开放工艺问答，也可在右侧「设置」中接入在线大模型。";
            }

            return plan;
        }

        private static bool IsDielineAutoFixIntent(string lower)
        {
            if (ContainsAny(lower, "怎么修", "如何修", "为什么警告"))
                return false;
            return ContainsAny(lower,
                "修复警告", "修正警告", "修复工艺", "修正工艺", "自动修复", "一键修复",
                "一键优化", "自动优化刀线", "消除警告", "解决警告", "自动修正", "帮我修好", "帮我修复", "有问题帮我改");
        }

        private static bool IsDielineInspectIntent(string text, string lower)
        {
            if (ContainsAny(lower, "修改", "改成", "改为", "改到", "设为", "调成", "调为", "导出", "生成", "做一个", "新建", "修复", "优化", "加上", "关闭", "开启", "去掉"))
                return false;
            if (Regex.IsMatch(text, @"\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*\d+", RegexOptions.IgnoreCase))
                return false;
            return ContainsAny(lower,
                "查看当前刀线参数", "查看刀线参数", "当前刀线参数", "检查当前刀线工艺", "当前工艺警告", "有哪些工艺警告",
                "工艺诊断", "详细参数", "适用参数", "支持哪些参数", "当前内尺寸", "当前外尺寸",
                "内尺寸和外尺寸", "外尺寸是多少", "内尺寸是多少", "展开尺寸是多少", "当前盒子尺寸是多少", "当前盒子的参数");
        }

        private static bool IsDielineRecommendIntent(string text, string lower, DielineScenarioSignals sig)
        {
            if (ContainsAny(lower, "导出", "修改", "改成", "改为", "设为", "调成", "调为", "修复", "显示所有", "列出所有", "打开盒型库"))
                return false;
            bool asksRecommend = ContainsAny(lower, "推荐几款", "推荐几个", "推荐个盒", "推荐一个盒", "推荐盒型", "帮我选盒", "帮我选个盒", "选什么盒", "什么盒型适合", "什么盒子适合", "哪种盒型适合", "哪种盒子适合", "用什么盒型", "推荐包装盒");
            if (!asksRecommend)
                return false;
            // If user also gave concrete dimensions + create verb ("帮我推荐并生成一个300x200x60..."), generate directly!
            bool hasDims = Regex.IsMatch(text, @"\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*\d+", RegexOptions.IgnoreCase);
            if (hasDims && HasExplicitCreateVerb(lower))
                return false;
            return true;
        }

        private static Dictionary<string, object> BuildRecommendToolArgs(
            string text,
            DielineScenarioSignals sig,
            DielineNegationInfo neg,
            double? l,
            double? w,
            double? h)
        {
            Dictionary<string, object> args = new Dictionary<string, object>();
            args["query"] = text ?? "";
            if (!string.IsNullOrEmpty(sig.ProductName)) args["productName"] = sig.ProductName;
            if (!string.IsNullOrEmpty(sig.Scenario)) args["scenario"] = sig.Scenario;
            if (sig.LoadLevel > 0) args["loadLevel"] = MapLoadLevelToString(sig.LoadLevel);
            if (l.HasValue && l.Value > 0) args["length"] = l.Value;
            if (w.HasValue && w.Value > 0) args["width"] = w.Value;
            if (h.HasValue && h.Value > 0) args["height"] = h.Value;
            if (sig.RequireWindow) args["requireWindow"] = true;
            if (sig.RequireHandle) args["requireHandle"] = true;
            if (sig.RequireHanger) args["requireHanger"] = true;
            if (sig.RequireGlueFree) args["requireGlueFree"] = true;
            if (sig.RequireDoubleWall) args["requireDoubleWall"] = true;
            if (sig.RequireTearStrip) args["requireTearStrip"] = true;
            if (sig.PreferRigidGift) args["preferRigidGift"] = true;
            if (neg != null && neg.ExcludedKeywords.Count > 0)
                args["excludedKeywords"] = neg.ExcludedKeywords.ToArray();
            args["limit"] = 5;
            return args;
        }

        private static string MapLoadLevelToString(int loadLevel)
        {
            if (loadLevel >= 4) return "extra_heavy";
            if (loadLevel == 3) return "heavy";
            if (loadLevel == 2) return "medium";
            if (loadLevel == 1) return "light";
            return "";
        }

        private static DielineRecommendation ResolveSemanticRecommendedBox(
            string text,
            DielineScenarioSignals sig,
            DielineNegationInfo neg,
            double? l,
            double? w,
            double? h)
        {
            try
            {
                DielineRecommendationQuery q = new DielineRecommendationQuery();
                q.Query = neg != null ? neg.PositiveText : text;
                q.ProductName = sig.ProductName;
                q.Scenario = sig.Scenario;
                q.LoadLevel = MapLoadLevelToString(sig.LoadLevel);
                q.LengthMm = l;
                q.WidthMm = w;
                q.HeightMm = h;
                if (sig.RequireWindow) q.RequireWindow = true;
                if (sig.RequireHandle) q.RequireHandle = true;
                if (sig.RequireHanger) q.RequireHanger = true;
                if (sig.RequireGlueFree) q.RequireGlueFree = true;
                if (sig.RequireDoubleWall) q.RequireDoubleWall = true;
                if (sig.RequireTearStrip) q.RequireTearStrip = true;
                if (sig.PreferRigidGift) q.PreferRigidGift = true;
                if (neg != null && neg.ExcludedKeywords.Count > 0)
                {
                    if (q.ExcludedKeywords == null)
                        q.ExcludedKeywords = new List<string>();
                    for (int i = 0; i < neg.ExcludedKeywords.Count; i++)
                        q.ExcludedKeywords.Add(neg.ExcludedKeywords[i]);
                }
                q.Limit = 5;

                List<DielineRecommendation> recs = DielineCatalog.Recommend(q);
                if (recs != null && recs.Count > 0)
                    return recs[0];
            }
            catch
            {
                // Fall back to deterministic rule table if catalog query encounters any edge case
            }
            return null;
        }

        private static string BuildRecommendationReasonSummary(DielineRecommendation rec)
        {
            if (rec == null || rec.Design == null)
                return "";
            List<string> reasons = new List<string>();
            if (rec.MatchedReasons != null)
            {
                foreach (string r in rec.MatchedReasons)
                {
                    if (!string.IsNullOrWhiteSpace(r))
                        reasons.Add(r.Trim());
                    if (reasons.Count >= 3)
                        break;
                }
            }
            if (reasons.Count == 0)
                return "";
            return "选型依据：" + string.Join("、", reasons.ToArray()) + "。";
        }

        private static DielineDesign ResolveActiveBoxFromContext(Dictionary<string, object> ctx)
        {
            if (ctx == null || ctx.Count == 0)
                return null;
            object v;
            if (ctx.TryGetValue("boxId", out v) && v != null)
            {
                int id;
                if (int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out id))
                {
                    DielineDesign d = DielineCatalog.TryGet(id);
                    if (d != null) return d;
                }
            }
            if (ctx.TryGetValue("boxCode", out v) && v != null)
            {
                DielineDesign d = DielineCatalog.TryGetByCode(Convert.ToString(v, CultureInfo.InvariantCulture));
                if (d != null) return d;
            }
            return null;
        }

        private static bool IsDielineExportIntent(string lower)
        {
            bool hasExportVerb = ContainsAny(lower, "导出", "输出为", "保存为", "另存为", "生成dxf", "生成svg", "导出dxf", "导出svg", "导出pdf");
            if (!hasExportVerb)
                return false;

            if (ContainsAny(lower, "当前刀线", "当前盒", "这个刀线", "导出为", "导出成", "导成", "保存为", "另存为", "出图", "工单", "核尺寸", "并导出", "顺便导出", "导出dxf", "导出svg", "导出pdf", "全部导出"))
                return true;

            if (ContainsAny(lower, "dxf", "svg", "pdf", "全部格式", "全套"))
                return true;

            return false;
        }

        private static string DetectDielineExportFormat(string lower)
        {
            bool dxf = lower.Contains("dxf");
            bool svg = lower.Contains("svg") && !lower.Contains("核尺寸");
            bool pdf = lower.Contains("pdf");
            bool workOrder = ContainsAny(lower, "工单", "txt");
            bool checkSvg = ContainsAny(lower, "核尺寸", "标注图", "尺寸图");

            if (ContainsAny(lower, "全部", "全套", "所有格式", "all"))
                return "all";

            int count = (dxf ? 1 : 0) + (svg ? 1 : 0) + (pdf ? 1 : 0) + (workOrder ? 1 : 0) + (checkSvg ? 1 : 0);
            if (count > 1)
                return "all";
            if (dxf) return "dxf";
            if (svg) return "svg";
            if (pdf) return "pdf";
            if (workOrder) return "workorder";
            if (checkSvg) return "checksvg";
            return "all";
        }

        private static string FormatDielineExportLabel(string fmt)
        {
            if (fmt == "dxf") return "DXF（CAD 矢量）";
            if (fmt == "svg") return "SVG（矢量分层）";
            if (fmt == "pdf") return "PDF（印刷专色刀线）";
            if (fmt == "workorder") return "工艺工单（TXT）";
            if (fmt == "checksvg") return "核尺寸标注图（SVG）";
            return "全套文件（SVG / DXF / PDF / 核尺寸 / 工单）";
        }

        private static bool IsDielineSearchIntent(string text, string lower)
        {
            if (ContainsAny(lower, "导出", "修改", "改成", "改为", "改到", "设为", "调成", "调为", "换成", "改用", "修复", "优化", "恢复默认"))
                return false;

            if (Regex.IsMatch(text, @"\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*\d+(?:\.\d+)?", RegexOptions.IgnoreCase))
                return false;

            if (ContainsAny(lower, "显示所有", "列出所有", "查看所有", "展示所有", "所有盒型", "全部盒型", "有哪些盒", "有什么盒", "有哪些飞机盒", "有哪些天地盒", "搜索", "查找", "筛选", "浏览", "盒型库", "看看有哪些"))
                return true;

            if ((lower.StartsWith("显示") || lower.StartsWith("列出") || lower.StartsWith("看看"))
                && ContainsAny(lower, "盒", "袋", "托", "箱", "刀线", "画板", "腰封", "隔板", "纸杯", "吊牌", "信封")
                && !ContainsAny(lower, "部件名称", "部件标注", "尺寸标注", "显示标注", "参数"))
                return true;

            return false;
        }

        private static string ExtractDielineSearchQuery(string text)
        {
            string q = (text ?? "").Trim();
            string[] prefixes = new string[]
            {
                "帮我", "请", "给我", "显示所有", "列出所有", "查看所有", "展示所有", "打开盒型库并筛选", "打开盒型库筛选",
                "在盒型库中搜索", "在盒型库搜索", "在盒型库中查找", "盒型库搜索", "打开盒型库", "盒型库",
                "搜索所有", "查找所有", "筛选所有", "显示全部", "列出全部", "查看全部", "展示全部",
                "显示", "列出", "查看", "展示", "搜索", "查找", "筛选", "浏览", "看看", "所有", "全部"
            };
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < prefixes.Length; i++)
                {
                    if (q.StartsWith(prefixes[i], StringComparison.OrdinalIgnoreCase))
                    {
                        q = q.Substring(prefixes[i].Length).Trim();
                        changed = true;
                    }
                }
            }

            string[] suffixes = new string[] { "有哪些", "有什么", "的盒型", "盒型", "变体", "款式", "列表", "模板", "？", "?", "。" };
            changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < suffixes.Length; i++)
                {
                    if (q.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                    {
                        q = q.Substring(0, q.Length - suffixes[i].Length).Trim();
                        changed = true;
                    }
                }
            }

            if (q == "的" || q == "包装" || q == "包装盒" || q == "刀线" || q == "包装刀线")
                return "";

            return q.Trim('"', '\'', '“', '”', '「', '」', ' ', '，', ',');
        }

        private static string TryMatchDielineCategory(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return "";
            for (int i = 0; i < DielineCatalog.Categories.Length; i++)
            {
                if (string.Equals(DielineCatalog.Categories[i], query.Trim(), StringComparison.OrdinalIgnoreCase))
                    return DielineCatalog.Categories[i];
            }
            return "";
        }

        private static bool HasExplicitCreateVerb(string lower)
        {
            return ContainsAny(lower, "新建", "重新生成", "帮我生成", "生成一个", "做一个", "做个", "给我做", "画一个", "创建");
        }

        private static bool IsBoxSwitchPhrase(string positiveLower)
        {
            if (ContainsAny(positiveLower, "锁底方向", "锁底换向", "换锁底方向", "改锁底方向", "换底面", "锁底面", "小面做底", "窄面做底", "大面做底", "底部双插", "锁底改紧", "锁底改松"))
                return false;
            return ContainsAny(positiveLower, "换成", "改用", "换个", "切到", "切换成", "改为", "改成", "换为", "换扣底", "换锁底", "换自动底", "换双插", "换飞机", "换天地")
                && ContainsAny(positiveLower, "盒", "袋", "托", "箱", "套", "腰封", "隔板", "画板", "扣底", "锁底", "自动底", "双插", "反插", "正插", "天地盖", "飞机");
        }

        private static bool IsPureCraftOrCurrentUpdate(string lower, bool hasSpecificBox)
        {
            if (ContainsAny(lower, "当前", "现在", "这个盒", "这个刀线", "原有", "基础上", "接着", "再把", "把它", "把盒"))
                return true;
            if (!hasSpecificBox && ContainsAny(lower,
                "水口", "避位槽", "避位缺口", "清角槽", "锁槽", "反压线",
                "锁底方向", "锁底换向", "换锁底", "换底面", "锁底面", "小面做底", "小面锁底", "小面立式", "窄面做底", "窄面锁底", "大面做底", "大面锁底",
                "立式锁底", "横式锁底", "扁盒锁底", "底大盖", "底部大片", "盖子位置", "盖子上三", "盖子上一",
                "底部双插", "双插锁底", "插脚宽", "插脚高", "盖耳", "斜距", "折边", "背脊", "凸a", "凸b",
                "部件名称", "部件标注", "去掉开窗", "关闭开窗", "取消开窗", "保留水口"))
                return true;
            return false;
        }

        private static bool IsDielineUpdateIntent(string lower, bool hasExplicitBox, bool hasDims)
        {
            bool hasCurrentCue = ContainsAny(lower, "当前", "现在", "这个盒", "这个刀线", "原有", "基础上", "接着", "再把", "把它", "把盒");
            bool hasModifyVerb = ContainsAny(lower, "修改", "改成", "改为", "改到", "加到", "调到", "设为", "调成", "调为", "调整", "变更", "更新", "换成", "改用", "改一下", "改下", "加大", "减小", "增加", "减少", "加上", "添加", "补上", "开启", "打开", "关闭", "关掉", "取消", "去掉", "保留", "隐藏", "显示", "长度改", "宽度改", "高度改", "长改", "宽改", "高改", "纸厚改");
            bool hasCreateVerb = HasExplicitCreateVerb(lower);

            if (hasCreateVerb && !hasCurrentCue)
                return false;

            if (hasCurrentCue && (hasModifyVerb || hasDims || ContainsAny(lower, "长", "宽", "高", "纸厚", "厚度", "灰板", "开窗", "插舌", "插口", "糊口", "圆角", "盖深", "内尺寸", "外尺寸", "水口", "锁槽", "开槽", "反压线", "盖耳", "侧耳", "斜距", "折边", "背脊", "凸a", "凸b", "插脚", "锁口", "锁底", "底大盖", "底部大片", "盖子位置", "底部双插")))
                return true;

            if (!hasExplicitBox && ContainsAny(lower,
                "水口", "避位槽", "避位缺口", "清角槽", "锁槽", "反压线",
                "锁底方向", "锁底换向", "换锁底", "换底面", "锁底面", "小面做底", "小面锁底", "小面立式", "窄面做底", "窄面锁底", "大面做底", "大面锁底",
                "立式锁底", "横式锁底", "扁盒锁底", "底大盖", "底部大片", "盖子位置", "盖子上三", "盖子上一",
                "底部双插", "双插锁底", "插脚宽", "插脚高", "盖耳", "斜距", "折边", "背脊", "凸a", "凸b",
                "部件名称", "部件标注"))
                return true;

            if (hasModifyVerb && !hasExplicitBox)
                return true;

            if (hasCurrentCue && hasModifyVerb && hasExplicitBox)
                return true;

            return false;
        }

        private static bool ParseDielineRelativeEdits(
            string text,
            string lower,
            Dictionary<string, object> activeDielineContext,
            Dictionary<string, object> args,
            List<string> summaryParts,
            out string cleanedText)
        {
            cleanedText = text ?? "";
            bool found = false;
            double v;

            // 1. Numeric relative dimension deltas (NEVER match "高度加到200" which has 到/至/为/成!)
            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:(?:盒长|长度|(?<![周窗刀压插折拉])长)\s*(?:增加|加大|加长|延长|加)|(?:加长|拉长|延长))\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaLength"] = v;
                summaryParts.Add("长度 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:(?:盒长|长度|(?<![周窗刀压插折拉])长)\s*(?:减少|减小|缩短|减短|缩|减)|(?:缩短|减短|变短))\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaLength"] = v;
                summaryParts.Add("长度 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }

            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:(?:盒宽|宽度|(?<![窗孔槽锁边包])宽)\s*(?:增加|加大|加宽|拓宽|加)|(?:加宽|拓宽|拉宽))\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaWidth"] = v;
                summaryParts.Add("宽度 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:(?:盒宽|宽度|(?<![窗孔槽锁边包])宽)\s*(?:减少|减小|缩窄|减宽|收窄|缩|减)|(?:缩窄|减宽|变窄|收窄))\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaWidth"] = v;
                summaryParts.Add("宽度 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }

            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:(?:盒高|高度|(?<![窗盖脚])高)\s*(?:增加|加大|加高|增高|提高|升高|加)|(?:加高|增高|调高|拉高|升高))\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaHeight"] = v;
                summaryParts.Add("高度 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:(?:盒高|高度|(?<![窗盖脚])高)\s*(?:减少|减小|降低|调低|减高|减|缩)|(?:减高|降低|调低|变矮))\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaHeight"] = v;
                summaryParts.Add("高度 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }

            // 2. Proportional scaling ("整体放大10%", "缩小15%", "放大1.2倍")
            Match pctUp = Regex.Match(cleanedText, @"(?:整体|等比|全部|尺寸)?\s*(?:放大|增大|扩大|调大)\s*(\d+(?:\.\d+)?)\s*%", RegexOptions.IgnoreCase);
            if (pctUp.Success && TryParseDouble(pctUp.Groups[1].Value, out v) && v > 0 && v <= 500)
            {
                double factor = Math.Round(1.0 + v / 100.0, 4);
                args["scaleFactor"] = factor;
                summaryParts.Add("整体放大 " + DielineNet.FormatMm(v) + "%");
                cleanedText = cleanedText.Remove(pctUp.Index, pctUp.Length);
                found = true;
            }
            else
            {
                Match pctDown = Regex.Match(cleanedText, @"(?:整体|等比|全部|尺寸)?\s*(?:缩小|减小|调小|缩)\s*(\d+(?:\.\d+)?)\s*%", RegexOptions.IgnoreCase);
                if (pctDown.Success && TryParseDouble(pctDown.Groups[1].Value, out v) && v > 0 && v < 90)
                {
                    double factor = Math.Round(1.0 - v / 100.0, 4);
                    args["scaleFactor"] = factor;
                    summaryParts.Add("整体缩小 " + DielineNet.FormatMm(v) + "%");
                    cleanedText = cleanedText.Remove(pctDown.Index, pctDown.Length);
                    found = true;
                }
                else
                {
                    Match ratioM = Regex.Match(cleanedText, @"(?:整体|等比|尺寸)?\s*(?:放大|缩小|缩放)\s*(?:到|至|为)?\s*(\d+(?:\.\d+)?)\s*倍", RegexOptions.IgnoreCase);
                    if (ratioM.Success && TryParseDouble(ratioM.Groups[1].Value, out v) && v >= 0.2 && v <= 5.0)
                    {
                        args["scaleFactor"] = Math.Round(v, 4);
                        summaryParts.Add("整体缩放 " + DielineNet.FormatMm(v) + " 倍");
                        cleanedText = cleanedText.Remove(ratioM.Index, ratioM.Length);
                        found = true;
                    }
                }
            }

            // 3. Relative material / thickness ("纸板换厚点", "纸厚加0.5mm", "纸板换薄点")
            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:纸厚|板厚|纸板厚度|灰板厚度|纸板)\s*(?:增加|加厚|加大|加)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaThickness"] = v;
                summaryParts.Add("纸厚 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:纸厚|板厚|纸板厚度|灰板厚度|纸板)\s*(?:减少|减薄|减小|减)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaThickness"] = v;
                summaryParts.Add("纸厚 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (ContainsAny(lower, "纸板换厚", "换厚点", "换厚一点", "纸厚加大", "加厚一档", "纸换厚", "瓦楞换厚", "板换厚", "纸板厚一点", "纸厚点"))
            {
                args["boardStep"] = 1;
                summaryParts.Add("纸材加厚一档");
                found = true;
            }
            else if (ContainsAny(lower, "纸板换薄", "换薄点", "换薄一点", "纸厚减小", "减薄一档", "纸换薄", "瓦楞换薄", "板换薄", "纸板薄一点", "纸薄点"))
            {
                args["boardStep"] = -1;
                summaryParts.Add("纸材减薄一档");
                found = true;
            }

            // 4. Relative craft deltas (水口/锁槽/盖深/插舌/糊口/开窗)
            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:水口|避位槽|避位缺口|清角槽)\s*(?:加大|加宽|增加|调大|加)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["enableRelief"] = true;
                args["deltaReliefGap"] = v;
                summaryParts.Add("水口 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:水口|避位槽|避位缺口|清角槽)\s*(?:减小|缩窄|减少|调小|减)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["enableRelief"] = true;
                args["deltaReliefGap"] = v;
                summaryParts.Add("水口 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (ContainsAny(lower, "水口加大", "水口调大", "水口加宽", "水口大一点", "水口宽一点"))
            {
                args["enableRelief"] = true;
                args["deltaReliefGap"] = 0.5;
                summaryParts.Add("水口加大 0.5 mm");
                found = true;
            }
            else if (ContainsAny(lower, "水口减小", "水口调小", "水口缩窄", "水口小一点", "水口窄一点"))
            {
                args["enableRelief"] = true;
                args["deltaReliefGap"] = -0.5;
                summaryParts.Add("水口减小 0.5 mm");
                found = true;
            }

            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:实体锁槽|锁槽|开槽)\s*(?:加大|加宽|增加|调大|加)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaSlotWidth"] = v;
                summaryParts.Add("锁槽 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:实体锁槽|锁槽|开槽)\s*(?:减小|缩窄|减少|调小|减)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaSlotWidth"] = v;
                summaryParts.Add("锁槽 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (ContainsAny(lower, "锁槽加宽", "锁槽加大", "锁槽调宽", "锁槽宽一点"))
            {
                args["deltaSlotWidth"] = 0.5;
                summaryParts.Add("锁槽加宽 0.5 mm");
                found = true;
            }
            else if (ContainsAny(lower, "锁槽减小", "锁槽缩窄", "锁槽调窄", "锁槽窄一点"))
            {
                args["deltaSlotWidth"] = -0.5;
                summaryParts.Add("锁槽缩窄 0.5 mm");
                found = true;
            }

            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:盖深|上盖高(?:度)?|盒盖)\s*(?:加高|增加|加大|加)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaLid"] = v;
                summaryParts.Add("盖深 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:盖深|上盖高(?:度)?|盒盖)\s*(?:减低|降低|减少|减小|减)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaLid"] = v;
                summaryParts.Add("盖深 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }

            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:插舌|插口|舌深)\s*(?:加长|加大|增加|加)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaTuck"] = v;
                summaryParts.Add("插口 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:插舌|插口|舌深)\s*(?:缩短|减小|减少|减)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaTuck"] = v;
                summaryParts.Add("插口 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }

            if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:糊口|糊耳|粘口)\s*(?:加宽|加大|增加|加)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                1.0, out v))
            {
                args["deltaGlue"] = v;
                summaryParts.Add("糊口 +" + DielineNet.FormatMm(v) + " mm");
                found = true;
            }
            else if (TryExtractRelativeDelta(ref cleanedText,
                @"(?:糊口|糊耳|粘口)\s*(?:缩窄|减小|减少|减)\s*(?![到至为成=])\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                -1.0, out v))
            {
                args["deltaGlue"] = v;
                summaryParts.Add("糊口 " + DielineNet.FormatMm(v) + " mm");
                found = true;
            }

            // 5. Qualitative lock tightness ("锁底改紧一点", "锁底改松一点")
            if (ContainsAny(lower, "锁底改紧", "锁底调紧", "扣底改紧", "锁紧一点", "插扣紧一点", "锁得紧", "别底改紧"))
            {
                args["lockTightness"] = "tighter";
                summaryParts.Add("锁底调紧");
                found = true;
            }
            else if (ContainsAny(lower, "锁底改松", "锁底调松", "扣底改松", "锁松一点", "插扣松一点", "别底改松"))
            {
                args["lockTightness"] = "looser";
                summaryParts.Add("锁底调松");
                found = true;
            }

            // 6. Qualitative gentle nudges (when no numeric delta was matched on that axis)
            if (!args.ContainsKey("scaleFactor"))
            {
                if (ContainsAny(lower, "整体放大一点", "放大一点", "稍微放大", "大一号"))
                {
                    args["scaleFactor"] = 1.1;
                    summaryParts.Add("整体放大 10%");
                    found = true;
                }
                else if (ContainsAny(lower, "整体缩小一点", "缩小一点", "稍微缩小", "小一号"))
                {
                    args["scaleFactor"] = 0.9;
                    summaryParts.Add("整体缩小 10%");
                    found = true;
                }
            }
            if (!args.ContainsKey("deltaHeight"))
            {
                if (ContainsAny(lower, "加高一点", "高一点", "稍微加高"))
                {
                    args["deltaHeight"] = 15.0;
                    summaryParts.Add("高度 +15 mm");
                    found = true;
                }
                else if (ContainsAny(lower, "矮一点", "低一点", "稍微降低"))
                {
                    args["deltaHeight"] = -15.0;
                    summaryParts.Add("高度 -15 mm");
                    found = true;
                }
            }
            if (!args.ContainsKey("deltaLength"))
            {
                if (ContainsAny(lower, "加长一点", "长一点", "稍微加长"))
                {
                    args["deltaLength"] = 15.0;
                    summaryParts.Add("长度 +15 mm");
                    found = true;
                }
                else if (ContainsAny(lower, "短一点", "稍微缩短"))
                {
                    args["deltaLength"] = -15.0;
                    summaryParts.Add("长度 -15 mm");
                    found = true;
                }
            }
            if (!args.ContainsKey("deltaWidth"))
            {
                if (ContainsAny(lower, "加宽一点", "宽一点", "稍微加宽"))
                {
                    args["deltaWidth"] = 15.0;
                    summaryParts.Add("宽度 +15 mm");
                    found = true;
                }
                else if (ContainsAny(lower, "窄一点", "稍微缩窄"))
                {
                    args["deltaWidth"] = -15.0;
                    summaryParts.Add("宽度 -15 mm");
                    found = true;
                }
            }

            return found;
        }

        private static bool TryExtractRelativeDelta(ref string text, string pattern, double sign, out double deltaMm)
        {
            deltaMm = 0;
            Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            if (!m.Success)
                return false;
            double v;
            if (!TryParseDouble(m.Groups[1].Value, out v) || v <= 0)
                return false;
            string unit = m.Groups.Count > 2 ? m.Groups[2].Value : "";
            deltaMm = Math.Round((IsCmUnit(unit) ? (v * 10.0) : v) * sign, 2);
            text = text.Remove(m.Index, m.Length);
            return true;
        }

        private static bool IsExcludedBoxMatch(DielineDesign d, List<string> excludedKeywords)
        {
            if (d == null || excludedKeywords == null || excludedKeywords.Count == 0)
                return false;
            string nameNorm = (d.Name ?? "").ToLowerInvariant().Replace(" ", "").Replace("·", "");
            for (int i = 0; i < excludedKeywords.Count; i++)
            {
                string ex = (excludedKeywords[i] ?? "").ToLowerInvariant();
                if (string.IsNullOrEmpty(ex)) continue;
                if (nameNorm.Contains(ex)) return true;
                if ((ex == "双插" || ex == "双插盒") && (d.Family == DielineStyleId.Reverse || d.Family == DielineStyleId.Straight))
                    return true;
                if (ex == "飞机盒" && (d.Family == DielineStyleId.Mailer || d.Family == DielineStyleId.MailerLock || d.Family == DielineStyleId.Return))
                    return true;
                if ((ex == "扣底" || ex == "扣底盒" || ex == "锁底" || ex == "锁底盒") && d.IsLockBottomBox)
                    return true;
                if ((ex == "天地盒" || ex == "天地盖") && d.Family == DielineStyleId.LidBase)
                    return true;
                if (d.Aliases != null)
                {
                    for (int j = 0; j < d.Aliases.Length; j++)
                    {
                        if ((d.Aliases[j] ?? "").ToLowerInvariant().Contains(ex))
                            return true;
                    }
                }
            }
            return false;
        }

        private static DielineDesign ResolveExplicitDielineBox(string text, string lower, List<string> excludedKeywords, out bool isGenericFallback)
        {
            isGenericFallback = false;

            // 1. Direct box code (HX24, HX1, N10, N15..N22, etc.)
            Match codeMatch = Regex.Match(text, @"\b(HX\d{1,3}|N(?:0?[1-9]|[12]\d))\b", RegexOptions.IgnoreCase);
            if (codeMatch.Success)
            {
                DielineDesign byCode = DielineCatalog.TryGetByCode(codeMatch.Groups[1].Value);
                if (byCode != null && !IsExcludedBoxMatch(byCode, excludedKeywords))
                    return byCode;
            }

            // 2. Explicit factory mailer & window-box phrases before generic "飞机盒" / "包装盒"
            if (ContainsAny(lower, "厂用双壁前扣飞机盒", "厂用双壁飞机盒", "厂用飞机盒", "双壁前扣飞机盒", "双壁飞机盒", "水口飞机盒"))
            {
                DielineDesign n15 = DielineCatalog.TryGet(215);
                if (n15 != null && !IsExcludedBoxMatch(n15, excludedKeywords)) return n15;
            }
            if (ContainsAny(lower, "三面双壁重型飞机盒", "三面双壁飞机盒", "重型飞机盒"))
            {
                DielineDesign n16 = DielineCatalog.TryGet(216);
                if (n16 != null && !IsExcludedBoxMatch(n16, excludedKeywords)) return n16;
            }
            if (ContainsAny(lower, "双插耳前锁飞机盒", "双插耳飞机盒"))
            {
                DielineDesign n17 = DielineCatalog.TryGet(217);
                if (n17 != null && !IsExcludedBoxMatch(n17, excludedKeywords)) return n17;
            }
            if (ContainsAny(lower, "无胶自锁电商飞机盒", "无胶自锁飞机盒", "自锁飞机盒"))
            {
                DielineDesign n18 = DielineCatalog.TryGet(218);
                if (n18 != null && !IsExcludedBoxMatch(n18, excludedKeywords)) return n18;
            }
            if (ContainsAny(lower, "中空护边防撞飞机盒", "中空防撞飞机盒", "防撞飞机盒", "中空飞机盒"))
            {
                DielineDesign n19 = DielineCatalog.TryGet(219);
                if (n19 != null && !IsExcludedBoxMatch(n19, excludedKeywords)) return n19;
            }
            if (ContainsAny(lower, "手提重型飞机盒", "手提飞机盒"))
            {
                DielineDesign n20 = DielineCatalog.TryGet(220);
                if (n20 != null && !IsExcludedBoxMatch(n20, excludedKeywords)) return n20;
            }
            if (ContainsAny(lower, "外插耳防盗锁飞机盒", "外插耳飞机盒", "防盗锁飞机盒"))
            {
                DielineDesign n21 = DielineCatalog.TryGet(221);
                if (n21 != null && !IsExcludedBoxMatch(n21, excludedKeywords)) return n21;
            }
            if (ContainsAny(lower, "易撕双胶条电商飞机盒", "双胶条飞机盒", "易撕飞机盒"))
            {
                DielineDesign n22 = DielineCatalog.TryGet(222);
                if (n22 != null && !IsExcludedBoxMatch(n22, excludedKeywords)) return n22;
            }
            if (ContainsAny(lower, "开窗锁扣飞机盒", "开窗飞机盒"))
                return DielineCatalog.TryGet(210);
            if (ContainsAny(lower, "双窗同向插盒", "双窗盒"))
                return DielineCatalog.TryGet(211);
            if (ContainsAny(lower, "开窗纸套"))
                return DielineCatalog.TryGet(204);
            if (ContainsAny(lower, "三角开窗套"))
                return DielineCatalog.TryGet(214);
            if (ContainsAny(lower, "弧窗折盒"))
                return DielineCatalog.TryGet(129);

            // 3. Check specific box names (longest match first) against the 148-box catalog
            string normText = lower.Replace(" ", "").Replace("·", "");
            DielineDesign bestNameMatch = null;
            int bestNameLen = 0;
            for (int i = 0; i < DielineCatalog.All.Count; i++)
            {
                DielineDesign d = DielineCatalog.All[i];
                if (IsExcludedBoxMatch(d, excludedKeywords))
                    continue;
                string n = d.Name.ToLowerInvariant().Replace(" ", "").Replace("·", "");
                if (n.Length > bestNameLen && normText.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bestNameLen = n.Length;
                    bestNameMatch = d;
                }
            }
            if (bestNameMatch != null)
                return bestNameMatch;

            // 4. Industry canonical phrases (check specific ones before generic fallbacks)
            string[] specificPhrases = new string[]
            {
                "双封易撕电商盒", "双封电商盒", "易撕盒",
                "厚卡双插盒", "厚卡反插", "薄卡反插", "同向插盒", "反向插盒", "双插盒", "反插盒", "正插盒", "插口盒", "插舌盒",
                "自动扣底盒", "自动底盒", "下扣底盒", "扣底盒", "插底盒", "锁底盒",
                "瓦楞飞机盒", "飞机盒",
                "天地盖盒", "天地盖", "天地盒", "书型盒", "磁吸盒", "抽屉盒", "抽拉盒", "火柴盒",
                "手提袋", "礼品袋", "纸袋", "手提盒", "提手盒", "挂耳盒",
                "半开槽箱", "瓦楞箱", "平口箱", "对口箱", "纸箱", "外箱",
                "开放画板", "井字隔板", "分格内托", "日历礼盒", "盲盒", "插页盒",
                "展示盒", "陈列盒", "陈列托", "纸抽盒", "抽纸盒", "枕形盒", "枕头盒",
                "袖套盒", "腰封", "内托", "托盘", "翻盖盒", "心形卡", "纸杯", "吊牌", "信封",
                "折叠彩盒"
            };
            for (int i = 0; i < specificPhrases.Length; i++)
            {
                if (normText.IndexOf(specificPhrases[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    DielineDesign hit = DielineCatalog.ResolveBestMatch(specificPhrases[i]);
                    if (hit != null && !IsExcludedBoxMatch(hit, excludedKeywords))
                        return hit;
                }
            }

            // 4b. Short colloquial box-family names when switching/creating ("换扣底", "改自动底", "换锁底")
            if (!ContainsAny(lower, "锁底方向", "锁底换向", "锁底面", "小面锁底", "窄面锁底", "大面锁底", "底部双插", "双插锁底", "锁底改紧", "锁底改松", "锁底调紧", "锁底调松"))
            {
                string[] shortBoxPhrases = new string[] { "自动底", "扣底", "锁底", "天地盖", "双插", "反插", "正插" };
                for (int i = 0; i < shortBoxPhrases.Length; i++)
                {
                    if (normText.IndexOf(shortBoxPhrases[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string lookup = shortBoxPhrases[i] == "天地盖" ? "天地盖" : (shortBoxPhrases[i] + "盒");
                        DielineDesign hit = DielineCatalog.ResolveBestMatch(lookup);
                        if (hit != null && !IsExcludedBoxMatch(hit, excludedKeywords))
                            return hit;
                    }
                }
            }

            // 5. Generic phrases that may be refined by strong product/scenario recommendation
            string[] genericPhrases = new string[]
            {
                "带开窗的包装盒", "开窗包装盒", "开窗盒",
                "快递盒", "电商盒", "精品礼盒", "礼盒", "彩盒"
            };
            for (int i = 0; i < genericPhrases.Length; i++)
            {
                if (normText.IndexOf(genericPhrases[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    DielineDesign hit = DielineCatalog.ResolveBestMatch(genericPhrases[i]);
                    if (hit != null && !IsExcludedBoxMatch(hit, excludedKeywords))
                    {
                        isGenericFallback = true;
                        return hit;
                    }
                }
            }

            if (ContainsAny(lower, "开窗", "透明窗", "带窗") && ContainsAny(lower, "盒", "包装"))
            {
                isGenericFallback = true;
                return DielineCatalog.ResolveBestMatch("开窗盒");
            }

            if (ContainsAny(lower, "包装盒", "刀线图", "刀模"))
            {
                DielineDesign fallback = DielineCatalog.ResolveBestMatch("包装盒");
                if (fallback != null && !IsExcludedBoxMatch(fallback, excludedKeywords))
                {
                    isGenericFallback = true;
                    return fallback;
                }
            }

            return null;
        }

        private static bool ParseDielineDimensions(
            string text,
            string positiveLower,
            DielineDesign matchedBox,
            DielineScenarioSignals sig,
            DielineNegationInfo neg,
            Dictionary<string, object> args,
            List<string> summaryParts,
            out string orientationNote)
        {
            orientationNote = "";
            double lVal = 0;
            double wVal = 0;
            double hVal = 0;
            bool hasL = false;
            bool hasW = false;
            bool hasH = false;
            bool explicitNamedH = false;
            bool hasExplicitBottomFace = false;
            double bottomFaceA = 0, bottomFaceB = 0;

            // Safely strip ONLY numeric window / craft / weight / clearance phrases so "带开窗的200x120x80飞机盒" keeps 200x120x80
            // and "上盖高度35" / "2kg" / "30ml" / "每边留2mm余量" NEVER overwrite box L/W/H!
            string dimText = text ?? "";
            dimText = Regex.Replace(dimText, @"(?:开窗|窗口|视窗|透明窗)\s*(?:尺寸|大小)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*\d+(?:\.\d+)?(?![\d.])\s*(?:mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*\d+(?:\.\d+)?(?![\d.])\s*(?:mm|毫米|cm|厘米|公分)?(?!\s*[×xX\*]\s*\d)", " ", RegexOptions.IgnoreCase);
            dimText = Regex.Replace(dimText, @"(?<![×xX\*\d.])\d+(?:\.\d+)?(?![\d.])\s*(?:mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*\d+(?:\.\d+)?(?![\d.])\s*(?:mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:开窗|窗口|视窗|透明窗)", " ", RegexOptions.IgnoreCase);
            dimText = Regex.Replace(dimText, @"(?:窗宽|开窗宽(?:度)?|窗高|开窗高(?:度)?|水平偏移|垂直偏移)\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*-?\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?", " ", RegexOptions.IgnoreCase);
            dimText = Regex.Replace(dimText, @"(?:每边|单边|四周|各边|左右上下|单侧)?\s*(?:留|预留|加|加上)\s*\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:[\u4e00-\u9fa5A-Za-z]{0,6})?\s*(?:余量|间隙|空间|缝隙|空隙)", " ", RegexOptions.IgnoreCase);
            dimText = Regex.Replace(dimText, @"(?:水口|避位槽|避位缺口|清角槽|实体锁槽|锁槽|开槽|糊口|糊耳|粘口|插舌|插口|舌深|锁口|孔宽|挂孔|提手孔|包边|插脚宽(?:度)?|插脚高(?:度)?|盖耳|侧耳|防尘耳|耳朵|斜距|折边|前折边|背脊|凸\s*[aAbB]|盖深|上盖高(?:度)?|盒盖高(?:度)?|圆角(?:半径)?|指扣(?:直径)?|扣手(?:直径)?|配合间隙|盖盒间隙|间隙|槽宽|双折间距|灰板厚度?|纸板厚度?|纸厚|板厚|厚度)\s*(?:长度?|长|宽度?|宽|高度?|高|深度?|深|大小|间隙)?\s*(?:为|是|改成|改为|改到|修改为|修改成|设为|调成|调为|调整为|=|:|：)?\s*\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米|公分)?", " ", RegexOptions.IgnoreCase);
            dimText = Regex.Replace(dimText, @"\b\d+(?:\.\d+)?\s*(?:mm|毫米)\s*(?:的)?\s*(?:灰板|白卡|厚卡|微瓦|三层E瓦|三层B瓦|五层瓦|E\s*瓦|B\s*瓦|C\s*瓦|厚瓦|瓦楞纸?)", " ", RegexOptions.IgnoreCase);
            dimText = Regex.Replace(dimText, @"(?:灰板|白卡|厚卡|微瓦|350对裱|三层E瓦|三层B瓦|五层瓦|E\s*瓦|B\s*瓦|C\s*瓦|厚瓦|瓦楞纸?)\s*\d+(?:\.\d+)?\s*(?:mm|毫米)?", " ", RegexOptions.IgnoreCase);
            dimText = Regex.Replace(dimText, @"\d+(?:\.\d+)?\s*(?:kg|公斤|千克|斤|ml|毫升|克|g|对裱)(?![A-Za-z0-9])", " ", RegexOptions.IgnoreCase);

            // Detect explicit bottom-face specification, e.g. "用80×40做底", "135x40做锁底", "以80*40为底面", "锁底面80x40"
            Match bottomFaceMatch = Regex.Match(
                dimText,
                @"(?<![×xX\*\d.])(?:(?:用|以|按|将|把)\s*)?(?<![×xX\*\d.])(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:面)?\s*(?:做底面?|为底面?|做锁底|做扣底|当底|锁底面|底面)|(?:锁底面|底面|开口面)\s*(?:为|是|设为|改为|改成|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                RegexOptions.IgnoreCase);
            if (bottomFaceMatch.Success)
            {
                string g1 = bottomFaceMatch.Groups[1].Success ? bottomFaceMatch.Groups[1].Value : bottomFaceMatch.Groups[5].Value;
                string u1 = bottomFaceMatch.Groups[1].Success ? bottomFaceMatch.Groups[2].Value : bottomFaceMatch.Groups[6].Value;
                string g2 = bottomFaceMatch.Groups[1].Success ? bottomFaceMatch.Groups[3].Value : bottomFaceMatch.Groups[7].Value;
                string u2 = bottomFaceMatch.Groups[1].Success ? bottomFaceMatch.Groups[4].Value : bottomFaceMatch.Groups[8].Value;
                double ba, bb;
                if (TryParseDouble(g1, out ba) && TryParseDouble(g2, out bb))
                {
                    double m1, m2;
                    ResolvePairUnits(u1, u2, out m1, out m2);
                    double mmA = ba * m1;
                    double mmB = bb * m2;
                    bottomFaceA = Math.Max(mmA, mmB);
                    bottomFaceB = Math.Min(mmA, mmB);
                    hasExplicitBottomFace = true;
                    dimText = dimText.Remove(bottomFaceMatch.Index, bottomFaceMatch.Length);
                }
            }

            // Detect explicit tubular orientation keywords on positiveLower (respecting negations like "别用大面做底，改回小面立式"!)
            int requestedOrient = -1;
            if (!neg.NegatesStandingOrientation && ContainsAny(positiveLower, "小面做底", "小面锁底", "小面立式", "小底", "立式锁底", "立式", "竖装", "竖版", "端开", "常规锁底", "正常逻辑锁底", "按正常逻辑"))
                requestedOrient = 0;
            else if (!neg.NegatesLandscapeOrientation && ContainsAny(positiveLower, "窄面做底", "窄面锁底", "窄底", "横式锁底", "横式", "横装", "横版"))
                requestedOrient = 1;
            else if (!neg.NegatesFlatOrientation && ContainsAny(positiveLower, "大面做底", "大面锁底", "宽面做底", "扁底", "扁盒", "平装"))
                requestedOrient = 2;

            // Pattern A: 3D triple with per-token unit support ("20cm×15cm×8", "20公分×15公分×8公分", "20cm x 15cm x 80mm")
            Match triple = Regex.Match(
                dimText,
                @"(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                RegexOptions.IgnoreCase);
            if (triple.Success)
            {
                double a, b, c;
                if (TryParseDouble(triple.Groups[1].Value, out a)
                    && TryParseDouble(triple.Groups[3].Value, out b)
                    && TryParseDouble(triple.Groups[5].Value, out c))
                {
                    double m1, m2, m3;
                    ResolveTripleUnits(triple.Groups[2].Value, triple.Groups[4].Value, triple.Groups[6].Value, out m1, out m2, out m3);
                    lVal = Math.Round(a * m1, 2);
                    wVal = Math.Round(b * m2, 2);
                    hVal = Math.Round(c * m3, 2);
                    hasL = hasW = hasH = true;
                }
            }
            else
            {
                // Pattern A2: 2D pair e.g. "200×140 开放画板" or "20×14公分 吊牌"
                Match pair = Regex.Match(
                    dimText,
                    @"(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                    RegexOptions.IgnoreCase);
                if (pair.Success)
                {
                    double a, b;
                    if (TryParseDouble(pair.Groups[1].Value, out a) && TryParseDouble(pair.Groups[3].Value, out b))
                    {
                        double m1, m2;
                        ResolvePairUnits(pair.Groups[2].Value, pair.Groups[4].Value, out m1, out m2);
                        lVal = Math.Round(a * m1, 2);
                        wVal = Math.Round(b * m2, 2);
                        hasL = hasW = true;
                    }
                }
                else
                {
                    // Pattern A3: Space / comma / Chinese-comma separated triple ("300 200 60 双壁飞机盒", "长宽高 200 150 60")
                    Match spaceTriple = Regex.Match(
                        dimText,
                        @"(?<![A-Za-z0-9.])(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?(?:\s+|[,，、]\s*)(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?(?:\s+|[,，、]\s*)(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?(?![A-Za-z0-9.])",
                        RegexOptions.IgnoreCase);
                    if (spaceTriple.Success)
                    {
                        double a, b, c;
                        if (TryParseDouble(spaceTriple.Groups[1].Value, out a)
                            && TryParseDouble(spaceTriple.Groups[3].Value, out b)
                            && TryParseDouble(spaceTriple.Groups[5].Value, out c)
                            && a >= 1 && a <= 3000 && b >= 1 && b <= 3000 && c >= 1 && c <= 3000)
                        {
                            double m1, m2, m3;
                            ResolveTripleUnits(spaceTriple.Groups[2].Value, spaceTriple.Groups[4].Value, spaceTriple.Groups[6].Value, out m1, out m2, out m3);
                            lVal = Math.Round(a * m1, 2);
                            wVal = Math.Round(b * m2, 2);
                            hVal = Math.Round(c * m3, 2);
                            hasL = hasW = hasH = true;
                        }
                    }
                }
            }

            // Pattern B: Named L / W / H — prefix ("长300宽200高60", "长度改280", "长220宽140厚50") and suffix ("20公分长、15公分宽、8公分高")
            double parsed;
            if (TryParseLabeledMm(dimText, @"(?:内长|外长|盒长|长度|(?<![周窗刀压插折拉])长|\bL)\s*(?:为|是|改到|加到|调到|改成|改为|修改为|修改成|修改|设为|调成|调为|调整为|变成|变为|改|到|至|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out parsed))
            {
                lVal = parsed;
                hasL = true;
            }
            else if (!hasL && TryParseLabeledMm(dimText, @"(?<![\d.])(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:盒长|内长|外长|长)(?!\s*(?:为|是|改|设|调|到|至|=|:|：|\d))", out parsed))
            {
                lVal = parsed;
                hasL = true;
            }

            if (TryParseLabeledMm(dimText, @"(?:内宽|外宽|盒宽|宽度|(?<![窗孔槽锁边包])宽|\bW)\s*(?:为|是|改到|加到|调到|改成|改为|修改为|修改成|修改|设为|调成|调为|调整为|变成|变为|改|到|至|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out parsed))
            {
                wVal = parsed;
                hasW = true;
            }
            else if (!hasW && TryParseLabeledMm(dimText, @"(?<![\d.])(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:盒宽|内宽|外宽|宽)(?!\s*(?:为|是|改|设|调|到|至|=|:|：|\d))", out parsed))
            {
                wVal = parsed;
                hasW = true;
            }

            if (TryParseLabeledMm(dimText, @"(?:内高|外高|盒高|高度|(?<![窗盖脚])高|\bH)\s*(?:为|是|改到|加到|调到|改成|改为|修改为|修改成|修改|设为|调成|调为|调整为|变成|变为|改|到|至|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out parsed))
            {
                hVal = parsed;
                hasH = true;
                explicitNamedH = true;
            }
            else if (!hasH && TryParseLabeledMm(dimText, @"(?<![\d.])(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:盒高|内高|外高|高)(?!\s*(?:为|是|改|设|调|到|至|=|:|：|\d))", out parsed))
            {
                hVal = parsed;
                hasH = true;
                explicitNamedH = true;
            }
            else if ((hasL || hasW) && TryParseLabeledMm(dimText, @"(?:(?<![纸板灰材加减变])厚|(?<![盖插舌])深)\s*(?:为|是|改到|加到|调到|改成|改为|修改|设为|调成|调为|改|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out parsed))
            {
                // Colloquial "长220宽140厚50" or "长200宽120深45": box height/depth, NOT paper thickness!
                if (parsed >= 10.0)
                {
                    hVal = parsed;
                    hasH = true;
                    explicitNamedH = true;
                }
            }

            // Apply explicit bottom-face pair if specified ("135x80x40的锁底盒，用135x40做底")
            if (hasExplicitBottomFace)
            {
                if (hasL && hasW && hasH)
                {
                    List<double> pool = new List<double> { lVal, wVal, hVal };
                    RemoveClosest(pool, bottomFaceA);
                    RemoveClosest(pool, bottomFaceB);
                    if (pool.Count == 1)
                        hVal = pool[0];
                }
                lVal = bottomFaceA;
                wVal = bottomFaceB;
                hasL = true;
                hasW = true;
            }

            // Normal packaging orientation logic for tubular cartons (锁底盒 HX7 / 自动底盒 HX8 / 双插盒 / 手提盒等)
            bool isTubular = matchedBox != null && matchedBox.IsTubularCarton && matchedBox.SupportsHeight;
            if (isTubular && hasL && hasW && hasH)
            {
                if (requestedOrient >= 0)
                {
                    DielineSpec.ComputeTubularOrientation(lVal, wVal, hVal, requestedOrient, out lVal, out wVal, out hVal);
                }
                else if (!hasExplicitBottomFace && !explicitNamedH)
                {
                    if (hVal < wVal - 0.01)
                    {
                        double origL = lVal, origW = wVal, origH = hVal;
                        DielineSpec.ComputeTubularOrientation(origL, origW, origH, 0, out lVal, out wVal, out hVal);
                        orientationNote = "已按常规" + (matchedBox.IsLockBottomBox ? "锁底盒" : "管式彩盒")
                            + "逻辑以较小面 " + DielineNet.FormatMm(lVal) + "×" + DielineNet.FormatMm(wVal)
                            + " mm 为" + (matchedBox.IsLockBottomBox ? "锁底/开口面" : "开口面")
                            + "、最长边 " + DielineNet.FormatMm(hVal) + " mm 为盒高（如需改用横式窄底或扁盒大底，可在右侧「锁底面朝向」一键切换）。";
                    }
                    else if (lVal < wVal)
                    {
                        double tmp = lVal;
                        lVal = wVal;
                        wVal = tmp;
                    }
                }
                else if (matchedBox.RequiresLengthGeWidth && lVal < wVal)
                {
                    double tmp = lVal;
                    lVal = wVal;
                    wVal = tmp;
                }
            }
            else if (requestedOrient >= 0 && !(hasL && hasW && hasH))
            {
                args["bottomOrientation"] = requestedOrient == 0 ? "standing" : (requestedOrient == 1 ? "landscape" : "flat");
                summaryParts.Add(DielineSpec.GetTubularOrientationLabel(requestedOrient));
            }

            // Product-driven inner sizing + clearance ("产品尺寸100×60×40，每边留2mm缓冲余量", "装一把360×140×45的机械键盘")
            if (sig != null && sig.IsProductSizing && hasL && hasW && hasH)
            {
                double clearance = sig.HasExplicitClearance
                    ? sig.ClearanceMm
                    : (sig.PreferFragileProtection && Math.Min(lVal, Math.Min(wVal, hVal)) >= 40 ? 3.0 : 2.0);

                if (!args.ContainsKey("basis"))
                {
                    args["basis"] = 1;
                    summaryParts.Add("内尺寸");
                }
                args["productLength"] = lVal;
                args["productWidth"] = wVal;
                args["productHeight"] = hVal;
                args["clearanceMm"] = clearance;

                double innerL, innerW, innerH;
                DielineSpec.ComputeProductBoxDimensions(lVal, wVal, hVal, clearance, out innerL, out innerW, out innerH);
                lVal = innerL;
                wVal = innerW;
                hVal = innerH;

                string clrNote = "已按产品实物尺寸每边预留 " + DielineNet.FormatMm(clearance) + " mm 余量，采用内尺寸 "
                    + DielineNet.FormatMm(lVal) + "×" + DielineNet.FormatMm(wVal) + "×" + DielineNet.FormatMm(hVal) + " mm。";
                orientationNote = string.IsNullOrEmpty(orientationNote) ? clrNote : (orientationNote + " " + clrNote);
            }

            if (hasL) args["length"] = lVal;
            if (hasW) args["width"] = wVal;
            if (hasH) args["height"] = hVal;

            if (hasL && hasW && hasH)
            {
                summaryParts.Add(DielineNet.FormatMm(lVal) + "×" + DielineNet.FormatMm(wVal) + "×" + DielineNet.FormatMm(hVal) + " mm");
            }
            else
            {
                if (hasL) summaryParts.Add("长 " + DielineNet.FormatMm(lVal) + " mm");
                if (hasW) summaryParts.Add("宽 " + DielineNet.FormatMm(wVal) + " mm");
                if (hasH) summaryParts.Add("高 " + DielineNet.FormatMm(hVal) + " mm");
            }

            return hasL || hasW || hasH || requestedOrient >= 0;
        }

        private static void ResolvePairUnits(string u1, string u2, out double m1, out double m2)
        {
            bool h1 = !string.IsNullOrWhiteSpace(u1);
            bool h2 = !string.IsNullOrWhiteSpace(u2);
            double d1 = IsCmUnit(u1) ? 10.0 : 1.0;
            double d2 = IsCmUnit(u2) ? 10.0 : 1.0;
            if (h1 && h2) { m1 = d1; m2 = d2; return; }
            if (h1) { m1 = d1; m2 = d1; return; }
            if (h2) { m1 = d2; m2 = d2; return; }
            m1 = 1.0; m2 = 1.0;
        }

        private static void ResolveTripleUnits(string u1, string u2, string u3, out double m1, out double m2, out double m3)
        {
            bool h1 = !string.IsNullOrWhiteSpace(u1);
            bool h2 = !string.IsNullOrWhiteSpace(u2);
            bool h3 = !string.IsNullOrWhiteSpace(u3);
            double d1 = IsCmUnit(u1) ? 10.0 : 1.0;
            double d2 = IsCmUnit(u2) ? 10.0 : 1.0;
            double d3 = IsCmUnit(u3) ? 10.0 : 1.0;

            // If all present explicit units agree (e.g. "20×15×8cm" or "20cm×15cm×8"), inherit that unit for unmarked tokens
            bool anyCm = (h1 && d1 > 1.0) || (h2 && d2 > 1.0) || (h3 && d3 > 1.0);
            bool anyMm = (h1 && d1 == 1.0) || (h2 && d2 == 1.0) || (h3 && d3 == 1.0);
            if (anyCm && !anyMm)
            {
                m1 = 10.0; m2 = 10.0; m3 = 10.0;
                return;
            }
            if (anyMm && !anyCm)
            {
                m1 = 1.0; m2 = 1.0; m3 = 1.0;
                return;
            }

            // Mixed explicit units (e.g. "20cm×15cm×80mm" or "20cm×15×80mm"): each explicit keeps its own, blank inherits left neighbor
            m1 = h1 ? d1 : (h2 ? d2 : (h3 ? d3 : 1.0));
            m2 = h2 ? d2 : m1;
            m3 = h3 ? d3 : m2;
        }

        private static void RemoveClosest(List<double> list, double target)
        {
            if (list == null || list.Count == 0) return;
            int bestIdx = 0;
            double bestDiff = Math.Abs(list[0] - target);
            for (int i = 1; i < list.Count; i++)
            {
                double diff = Math.Abs(list[i] - target);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    bestIdx = i;
                }
            }
            list.RemoveAt(bestIdx);
        }

        private static void ParseDielineMaterialAndThickness(string text, string lower, Dictionary<string, object> args, List<string> summaryParts)
        {
            string normLower = lower.Replace(" ", "").Replace("-", "").Replace("·", "");
            PaperPreset matchedPreset = null;
            int bestMatchLen = 0;
            bool explicitlySaidGreyboard = normLower.Contains("灰板") && !normLower.Contains("三层b瓦") && !normLower.Contains("b瓦");

            for (int i = 1; i < PaperPreset.All.Length; i++)
            {
                PaperPreset p = PaperPreset.All[i];
                if (p == null) continue;
                string pName = (p.Name ?? "").ToLowerInvariant().Replace(" ", "").Replace("-", "");
                if (pName.Length > bestMatchLen && normLower.Contains(pName))
                {
                    bestMatchLen = pName.Length;
                    matchedPreset = p;
                }
                if (p.Aliases != null)
                {
                    for (int j = 0; j < p.Aliases.Length; j++)
                    {
                        string alias = (p.Aliases[j] ?? "").ToLowerInvariant().Replace(" ", "").Replace("-", "");
                        if (alias.Length >= 2 && alias.Length > bestMatchLen && normLower.Contains(alias))
                        {
                            bestMatchLen = alias.Length;
                            matchedPreset = p;
                        }
                    }
                }
            }

            double thicknessVal;
            bool hasExplicitThickness = TryParseLabeledMm(
                text,
                @"(?:灰板厚度|纸板厚度|纸厚|板厚|厚度)\s*(?:为|是|改到|改成|改为|修改为|修改成|设为|调成|调为|调整为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?",
                out thicknessVal);

            if (!hasExplicitThickness && matchedPreset != null)
            {
                Match mAfter = Regex.Match(text, @"(?:灰板|白卡|厚卡|微瓦|350对裱|三层E瓦|三层B瓦|五层瓦|E\s*瓦|B\s*瓦|C\s*瓦|厚瓦|瓦楞纸?)\s*(\d+(?:\.\d+)?)\s*(mm|毫米)", RegexOptions.IgnoreCase);
                if (mAfter.Success && TryParseDouble(mAfter.Groups[1].Value, out thicknessVal))
                    hasExplicitThickness = true;
                else
                {
                    Match mBefore = Regex.Match(text, @"(\d+(?:\.\d+)?)\s*(mm|毫米)\s*(?:的)?\s*(?:灰板|白卡|厚卡|微瓦|350对裱|三层E瓦|三层B瓦|五层瓦|E\s*瓦|B\s*瓦|C\s*瓦|厚瓦|瓦楞纸?|纸厚)", RegexOptions.IgnoreCase);
                    if (mBefore.Success && TryParseDouble(mBefore.Groups[1].Value, out thicknessVal))
                        hasExplicitThickness = true;
                }
            }

            string materialLabel = "";
            if (matchedPreset != null)
            {
                materialLabel = explicitlySaidGreyboard ? "灰板" : matchedPreset.Name;
                args["material"] = materialLabel;
                if (!hasExplicitThickness)
                {
                    thicknessVal = matchedPreset.ThicknessMm;
                    hasExplicitThickness = true;
                }
            }

            if (hasExplicitThickness && thicknessVal >= 0 && thicknessVal <= 10.0)
            {
                args["thickness"] = thicknessVal;
                if (!string.IsNullOrEmpty(materialLabel))
                    summaryParts.Add(materialLabel + " " + DielineNet.FormatMm(thicknessVal) + " mm");
                else
                    summaryParts.Add("纸厚 " + DielineNet.FormatMm(thicknessVal) + " mm");
            }
            else if (!string.IsNullOrEmpty(materialLabel))
            {
                summaryParts.Add(materialLabel);
            }
        }

        private static void ParseDielineBasis(string lower, Dictionary<string, object> args, List<string> summaryParts)
        {
            if (ContainsAny(lower, "内尺寸", "内径", "内空", "内长", "内宽", "内高", "内部尺寸", "净尺寸", "净空"))
            {
                args["basis"] = 1;
                summaryParts.Add("内尺寸");
            }
            else if (ContainsAny(lower, "外尺寸", "外径", "外形尺寸", "外长", "外宽", "外高", "外部尺寸", "成品尺寸", "成品外径", "外盒尺寸"))
            {
                args["basis"] = 2;
                summaryParts.Add("外尺寸");
            }
            else if (ContainsAny(lower, "压线中心", "中心线", "中线尺寸"))
            {
                args["basis"] = 0;
                summaryParts.Add("压线中心");
            }
        }

        private static void ParseDielineWindowAndCraft(string text, string lower, DielineNegationInfo neg, bool mentionsWindow, Dictionary<string, object> args, List<string> summaryParts)
        {
            if (neg.NegatesWindow)
            {
                args["window"] = false;
                args["winW"] = 0.0;
                args["winH"] = 0.0;
                summaryParts.Add("关闭开窗");
            }
            else if (mentionsWindow)
            {
                args["window"] = true;
                Match winPair = Regex.Match(text, @"(?:开窗|窗口|视窗|透明窗)[^0-9]{0,8}(\d+(?:\.\d+)?)(?![\d.])\s*(mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)(?![\d.])\s*(mm|毫米|cm|厘米|公分)?(?!\s*[×xX\*]\s*\d)", RegexOptions.IgnoreCase);
                if (!winPair.Success)
                {
                    winPair = Regex.Match(text, @"(?<![×xX\*\d.])(\d+(?:\.\d+)?)(?![\d.])\s*(mm|毫米|cm|厘米|公分)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)(?![\d.])\s*(mm|毫米|cm|厘米|公分)?\s*(?:的)?\s*(?:开窗|窗口|视窗|透明窗)", RegexOptions.IgnoreCase);
                }
                if (winPair.Success)
                {
                    double ww, wh;
                    if (TryParseDouble(winPair.Groups[1].Value, out ww) && TryParseDouble(winPair.Groups[3].Value, out wh))
                    {
                        double m1, m2;
                        ResolvePairUnits(winPair.Groups[2].Value, winPair.Groups[4].Value, out m1, out m2);
                        args["winW"] = Math.Round(ww * m1, 2);
                        args["winH"] = Math.Round(wh * m2, 2);
                        summaryParts.Add("开窗 " + DielineNet.FormatMm(ww * m1) + "×" + DielineNet.FormatMm(wh * m2) + " mm");
                    }
                }
                else
                {
                    double ww, wh;
                    bool hasWw = TryParseLabeledMm(text, @"(?:窗宽|开窗宽(?:度)?)\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out ww);
                    bool hasWh = TryParseLabeledMm(text, @"(?:窗高|开窗高(?:度)?)\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out wh);
                    if (hasWw) args["winW"] = ww;
                    if (hasWh) args["winH"] = wh;
                    if (hasWw || hasWh)
                        summaryParts.Add("开窗");
                    else
                        summaryParts.Add("带开窗");
                }
            }

            double val;
            if (TryParseLabeledMm(text, @"(?:糊口|糊耳|粘口)\s*(?:宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["glue"] = val;
                summaryParts.Add("糊口 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:插舌|插口|舌深)\s*(?:深度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["tuck"] = val;
                summaryParts.Add("插口 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:侧耳)\s*(?:长度?|宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["sideEar"] = val;
                args["ear"] = val;
                summaryParts.Add("侧耳 " + DielineNet.FormatMm(val) + " mm");
            }
            else if (TryParseLabeledMm(text, @"(?:防尘耳|(?<![侧盖])耳朵)\s*(?:长度?|宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["ear"] = val;
                summaryParts.Add("耳朵 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:盖耳)\s*(?:长度?|宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["lidEar"] = val;
                summaryParts.Add("盖耳 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:斜距)\s*(?:长度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["bevel"] = val;
                summaryParts.Add("斜距 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:前?折边)\s*(?:长度?|宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["foldFlap"] = val;
                summaryParts.Add("折边 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"凸\s*[aA]\s*(?:高(?:度)?|宽(?:度)?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["tabH"] = val;
                summaryParts.Add("凸A " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"凸\s*[bB]\s*(?:宽(?:度)?|长(?:度)?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["tabW"] = val;
                summaryParts.Add("凸B " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:插脚宽(?:度)?)\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["footW"] = val;
                summaryParts.Add("插脚宽 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:插脚高(?:度)?)\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["footH"] = val;
                summaryParts.Add("插脚高 " + DielineNet.FormatMm(val) + " mm");
            }
            if (ContainsAny(lower, "不要圆角", "去掉圆角", "取消圆角", "关闭圆角", "无圆角"))
            {
                args["radius"] = 0.0;
                summaryParts.Add("关闭圆角");
            }
            else if (TryParseLabeledMm(text, @"(?:圆角|圆角半径)\s*(?:为|是|改到|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["radius"] = val;
                summaryParts.Add("圆角 " + DielineNet.FormatMm(val) + " mm");
            }
            if (ContainsAny(lower, "不要指扣", "去掉指扣", "取消指扣", "关闭指扣", "无指扣", "不要扣手", "去掉扣手"))
            {
                args["finger"] = 0.0;
                summaryParts.Add("关闭指扣");
            }
            else if (TryParseLabeledMm(text, @"(?:指扣|扣手)\s*(?:直径)?\s*(?:为|是|改到|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["finger"] = val;
                summaryParts.Add("指扣 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:盖深|上盖高(?:度)?|盒盖高(?:度)?)\s*(?:为|是|改到|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["lid"] = val;
                summaryParts.Add("盖深 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:背脊|配合间隙|盖盒间隙|间隙)\s*(?:宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["gap"] = val;
                summaryParts.Add("背脊/间隙 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:槽宽|双折间距)\s*(?:为|是|改到|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["slot"] = val;
                summaryParts.Add("槽宽 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:包边)\s*(?:宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["wrap"] = val;
                summaryParts.Add("包边 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:孔宽|挂孔|提手孔)\s*(?:宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["hole"] = val;
                summaryParts.Add("孔宽 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:锁口)\s*(?:宽度?)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["lock"] = val;
                args["lockSlit"] = val;
                summaryParts.Add("锁口 " + DielineNet.FormatMm(val) + " mm");
            }

            // Positional / Lock-direction options (SLQMF: topPanelPos, bottomMainPos, bottomDoubleLock)
            if (Regex.IsMatch(lower, @"(?:盖子|上盖)(?:位置)?(?:设为|改为|改到|改成|调成|调为|放|在|用|是|=|:|：)?上三"))
            {
                args["topPanelPos"] = 1;
                summaryParts.Add("盖子位置=上三");
            }
            else if (Regex.IsMatch(lower, @"(?:盖子|上盖)(?:位置)?(?:设为|改为|改到|改成|调成|调为|放|在|用|是|=|:|：)?上一"))
            {
                args["topPanelPos"] = 0;
                summaryParts.Add("盖子位置=上一");
            }

            if (Regex.IsMatch(lower, @"(?:底部大片|底大盖|底部|底板|锁底|大片)(?:位置)?(?:设为|改为|改到|改成|调成|调为|放|在|用|是|=|:|：)?下三"))
            {
                args["bottomMainPos"] = 1;
                summaryParts.Add("底部大片=下三");
            }
            else if (Regex.IsMatch(lower, @"(?:底部大片|底大盖|底部|底板|锁底|大片)(?:位置)?(?:设为|改为|改到|改成|调成|调为|放|在|用|是|=|:|：)?下一"))
            {
                args["bottomMainPos"] = 0;
                summaryParts.Add("底部大片=下一");
            }
            else if (ContainsAny(lower, "锁底方向不对", "锁底换向", "换锁底方向", "切换锁底方向", "调整锁底方向", "翻转锁底", "锁底方向改一下", "改锁底方向"))
            {
                args["bottomMainPos"] = 1;
                args["flipBottomLock"] = true;
                summaryParts.Add("调整锁底方向");
            }

            if (ContainsAny(lower, "关闭底部双插", "不做底部双插", "不要底部双插", "别做底部双插", "别用底部双插", "取消底部双插", "去掉底部双插", "单插锁底", "底部单插"))
            {
                args["bottomDoubleLock"] = 2;
                summaryParts.Add("底部双插=否");
            }
            else if (ContainsAny(lower, "底部双插自动", "自动判断底部双插", "双插自动判断"))
            {
                args["bottomDoubleLock"] = 0;
                summaryParts.Add("底部双插=自动判断");
            }
            else if (ContainsAny(lower, "开启底部双插", "底部双插", "底部做双插", "双插锁底", "启用底部双插"))
            {
                args["bottomDoubleLock"] = 1;
                summaryParts.Add("底部双插=是");
            }

            // Production craft parameters: 水口/避位槽 (enableRelief / reliefGap), 实体锁槽宽度 (slotWidth), 反压线 (enableReverseCrease)
            if (ContainsAny(lower, "关闭水口", "关掉水口", "取消水口", "不要水口", "不用水口", "别加水口", "去掉水口", "无水口", "关闭避位槽", "不要避位槽"))
            {
                args["enableRelief"] = false;
                summaryParts.Add("关闭水口");
            }
            else if (ContainsAny(lower, "水口自动", "自动水口", "水口改自动", "水口恢复自动", "水口改回自动"))
            {
                args["enableRelief"] = true;
                args["reliefGap"] = 0.0;
                summaryParts.Add("水口=自动避位");
            }
            else if (TryParseLabeledMm(text, @"(?:水口|避位槽|避位缺口|清角槽)\s*(?:宽度?|大小|间隙)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["enableRelief"] = true;
                args["reliefGap"] = val;
                summaryParts.Add("水口 " + DielineNet.FormatMm(val) + " mm");
            }
            else if (!args.ContainsKey("enableRelief") && ContainsAny(lower, "加上水口", "加个水口", "添加水口", "补上水口", "开启水口", "打开水口", "带水口", "保留水口", "启用水口", "开启避位槽", "加上避位槽"))
            {
                args["enableRelief"] = true;
                summaryParts.Add("开启水口（自动避位）");
            }

            if (ContainsAny(lower, "锁槽自动", "自动锁槽", "锁槽改自动", "锁槽恢复自动", "开槽自动"))
            {
                args["slotWidth"] = 0.0;
                summaryParts.Add("锁槽=自动宽度");
            }
            else if (TryParseLabeledMm(text, @"(?:实体锁槽|锁槽|开槽)\s*(?:宽度?|宽)?\s*(?:为|是|改到|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米|公分)?", out val))
            {
                args["slotWidth"] = val;
                summaryParts.Add("锁槽/开槽宽 " + DielineNet.FormatMm(val) + " mm");
            }

            if (ContainsAny(lower, "关闭反压线", "关掉反压线", "取消反压线", "不要反压线", "别开反压线", "别加反压线", "不用反压线", "去掉反压线", "没有反压线", "无反压线"))
            {
                args["enableReverseCrease"] = false;
                summaryParts.Add("关闭反压线");
            }
            else if (ContainsAny(lower, "开启反压线", "打开反压线", "加上反压线", "添加反压线", "启用反压线", "带反压线", "要反压线", "保留反压线"))
            {
                args["enableReverseCrease"] = true;
                summaryParts.Add("开启反压线");
            }

            if (ContainsAny(lower, "隐藏部件名称", "隐藏部件标注", "关闭部件名称", "关闭部件标注", "不显示部件名称"))
            {
                args["showPartLabels"] = false;
                summaryParts.Add("隐藏部件名称");
            }
            else if (ContainsAny(lower, "显示部件名称", "显示部件标注", "打开部件名称", "开启部件名称", "开启部件标注"))
            {
                args["showPartLabels"] = true;
                summaryParts.Add("显示部件名称");
            }

            if (ContainsAny(lower, "隐藏标注", "关闭标注", "不显示标注"))
            {
                args["showDimensions"] = false;
                summaryParts.Add("隐藏标注");
            }
            else if (ContainsAny(lower, "显示标注", "打开标注", "开启标注"))
            {
                args["showDimensions"] = true;
                summaryParts.Add("显示标注");
            }
        }

        private static bool TryParseLabeledMm(string text, string pattern, out double valueMm)
        {
            valueMm = 0;
            Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            if (!m.Success)
                return false;
            double v;
            if (!TryParseDouble(m.Groups[1].Value, out v))
                return false;
            string unit = m.Groups.Count > 2 ? m.Groups[2].Value : "";
            valueMm = Math.Round(IsCmUnit(unit) ? (v * 10.0) : v, 2);
            return true;
        }

        private static bool IsCmUnit(string unit)
        {
            if (string.IsNullOrWhiteSpace(unit)) return false;
            string u = unit.Trim().ToLowerInvariant();
            return u == "cm" || u == "厘米" || u == "公分";
        }

        private static string FormatMissingDielineFields(List<string> missing)
        {
            List<string> labels = new List<string>();
            for (int i = 0; i < missing.Count; i++)
            {
                string f = missing[i];
                if (string.Equals(f, "length", StringComparison.OrdinalIgnoreCase)) labels.Add("长");
                else if (string.Equals(f, "width", StringComparison.OrdinalIgnoreCase)) labels.Add("宽");
                else if (string.Equals(f, "height", StringComparison.OrdinalIgnoreCase)) labels.Add("高");
                else labels.Add(f);
            }
            return string.Join("、", labels.ToArray());
        }

        private static int DetectBarcodeFormat(string lower)
        {
            if (lower.Contains("code 128") || lower.Contains("code128")) return 0;
            if (lower.Contains("code 39") || lower.Contains("code39")) return 1;
            if (lower.Contains("code 93") || lower.Contains("code93")) return 2;
            if (Regex.IsMatch(lower, @"\bitf\b")) return 3;
            if (lower.Contains("ean-13") || lower.Contains("ean13")) return 4;
            if (lower.Contains("ean-8") || lower.Contains("ean8")) return 5;
            if (lower.Contains("upc-a") || lower.Contains("upca")) return 6;
            return -1;
        }

        private static int ParseSerialCount(string text)
        {
            Match m = Regex.Match(text, @"(?:生成|数量|共|做|导出|打印)\s*[:：]?\s*(\d{1,6})\s*(?:个|张|条|枚|份|码)?");
            if (m.Success)
            {
                int v;
                if (int.TryParse(m.Groups[1].Value, out v) && v >= 1 && v <= 100000)
                    return v;
            }

            Match m2 = Regex.Match(text, @"(\d{1,6})\s*(?:个|张|条|枚|份)\s*(?:[A-Za-z0-9\-]*\s*)?(?:流水码|条码|条形码|序列号)");
            if (m2.Success)
            {
                int v2;
                if (int.TryParse(m2.Groups[1].Value, out v2) && v2 >= 1 && v2 <= 100000)
                    return v2;
            }

            return 0;
        }

        private static string ParseSerialModel(string text)
        {
            Match explicitMatch = Regex.Match(text, @"(?:型号|机型|产品码|前缀)\s*[:：]?\s*([A-Za-z][A-Za-z0-9\-]{1,15})");
            if (explicitMatch.Success)
            {
                string tok = explicitMatch.Groups[1].Value.Trim();
                if (!ReservedModelTokens.Contains(tok))
                    return tok.ToUpperInvariant();
            }

            MatchCollection matches = Regex.Matches(text, @"\b([A-Za-z]{1,6}[-]?\d{2,6}[A-Za-z]?)\b");
            for (int i = 0; i < matches.Count; i++)
            {
                string candidate = matches[i].Groups[1].Value.Trim();
                if (ReservedModelTokens.Contains(candidate))
                    continue;
                if (Regex.IsMatch(candidate, @"^\d+[xX]$"))
                    continue;
                return candidate.ToUpperInvariant();
            }

            return "";
        }

        private static List<string> ExtractAllPaths(IList<AiAttachment> attachments)
        {
            List<string> list = new List<string>();
            if (attachments == null)
                return list;
            for (int i = 0; i < attachments.Count; i++)
            {
                AiAttachment a = attachments[i];
                if (a != null && !string.IsNullOrWhiteSpace(a.Path))
                    list.Add(a.Path);
            }
            return list;
        }

        private static List<string> ExtractPdfOrAiPaths(IList<AiAttachment> attachments)
        {
            List<string> list = new List<string>();
            if (attachments == null)
                return list;
            for (int i = 0; i < attachments.Count; i++)
            {
                AiAttachment a = attachments[i];
                if (a == null || string.IsNullOrWhiteSpace(a.Path) || a.IsDirectory)
                    continue;
                string ext = a.Extension;
                if (string.IsNullOrEmpty(ext))
                {
                    try { ext = (Path.GetExtension(a.Path) ?? "").ToLowerInvariant(); }
                    catch { ext = ""; }
                }
                if (ext == ".pdf" || ext == ".ai")
                    list.Add(a.Path);
            }
            return list;
        }

        private static bool TryParseDouble(string raw, out double value)
        {
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack) || needles == null)
                return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (!string.IsNullOrEmpty(needles[i]) && haystack.Contains(needles[i]))
                    return true;
            }
            return false;
        }
    }
}
