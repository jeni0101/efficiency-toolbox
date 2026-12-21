using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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

            // 6b. Packaging Dieline intent (140-box structural generator, continuous update, catalog search, DXF/SVG/PDF export).
            if (IsDielineIntent(text, lower))
            {
                return BuildDielinePlan(text, lower);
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
            if (ContainsAny(lower, "修改", "改成", "改为", "设为", "导出", "生成", "做一个", "新建", "显示所有", "搜索", "筛选"))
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
            if (ContainsAny(lower, "使用说明", "帮助中心", "打开帮助", "查看帮助", "怎么用", "如何使用", "如何操作", "教程", "快捷键有哪些", "快捷键列表", "f1帮助", "f1 帮助"))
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

        private static bool IsDielineIntent(string text, string lower)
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
                "翻盖盒", "瓦楞盒", "礼盒", "彩盒", "折盒", "纸箱", "外箱", "腰封", "内托", "托盘"))
            {
                return true;
            }

            // Production dieline craft & structural edits (水口/锁槽/反压线/SLQMF 细部参数/锁底方向/锁底面朝向/部件名称)
            if (ContainsAny(lower,
                "水口", "避位槽", "避位缺口", "清角槽", "锁槽", "实体锁槽", "反压线",
                "锁底方向", "锁底换向", "换锁底", "换底面", "锁底面", "小面做底", "小面锁底", "窄面做底", "窄面锁底", "大面做底", "大面锁底",
                "立式锁底", "横式锁底", "扁盒锁底", "底部大片", "底大盖", "盖子位置", "盖子上三", "盖子上一",
                "底部双插", "双插锁底", "插脚宽", "插脚高", "盖耳", "折边", "背脊", "斜距", "凸a", "凸b",
                "部件名称", "部件标注"))
                return true;

            // Active dieline export / modification ("把当前刀线导出为DXF", "把当前盒子的长度修改为250毫米", "纸厚改成2毫米")
            if (ContainsAny(lower, "刀线", "当前盒子", "这个盒子", "当前盒", "把盒子", "把长度", "把宽度", "把高度", "盒长", "盒宽", "盒高")
                && ContainsAny(lower, "导出", "dxf", "svg", "pdf", "工单", "核尺寸", "修改", "改成", "改为", "设为", "调成", "调为", "调整", "变更", "更新", "换", "加大", "减小", "增加", "减少", "生成", "做", "开窗", "纸厚", "灰板", "内尺寸", "外尺寸", "压线", "水口", "锁槽", "反压线", "锁底", "盖耳", "侧耳", "斜距", "折边", "背脊", "插脚"))
            {
                return true;
            }

            // Explicit export to DXF (only dieline exports DXF in Toolbox 7.0)
            if (lower.Contains("dxf") && ContainsAny(lower, "导出", "保存", "生成", "输出"))
                return true;

            // Explicit continuous dimension/craft edit with measurement cues ("长度修改为250毫米", "纸厚改为1.5mm", "加一个60x40的开窗")
            if (ContainsAny(lower, "修改", "改成", "改为", "设为", "调成", "调为", "调整", "换成", "开启", "打开", "关闭", "加上", "添加", "隐藏", "显示")
                && ContainsAny(lower, "长度", "宽度", "高度", "长宽高", "纸厚", "厚度", "灰板", "白卡", "厚卡", "瓦楞", "e瓦", "b瓦", "c瓦", "350对裱", "五层瓦", "插舌", "插口", "糊口", "糊耳", "侧耳", "盖耳", "耳朵", "圆角", "指扣", "盖深", "锁口", "锁槽", "开槽", "水口", "避位", "反压线", "开窗", "窗宽", "窗高", "内尺寸", "外尺寸", "压线中心", "尺寸标注", "刀线标注", "折边", "背脊", "斜距", "凸a", "凸b", "插脚", "锁底", "底大盖", "底部大片", "盖子位置"))
            {
                return true;
            }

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

        private static AiRoutePlan BuildDielinePlan(string text, string lower)
        {
            AiRoutePlan plan = new AiRoutePlan();
            plan.Matched = true;
            plan.Confidence = 0.93;

            // 1. Export intent ("把当前刀线导出为DXF", "导出当前刀线为SVG/PDF/全部")
            if (IsDielineExportIntent(lower))
            {
                string fmt = DetectDielineExportFormat(lower);
                Dictionary<string, object> exportArgs = new Dictionary<string, object>();
                exportArgs["format"] = fmt;
                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("dieline_export", exportArgs, "导出包装刀线文件"));
                plan.ReplyText = "准备将当前包装刀线导出为 " + FormatDielineExportLabel(fmt) + "，请在确认卡片中核对参数。";
                return plan;
            }

            // 2. Catalog Search / Box Library browse intent ("显示所有飞机盒", "查看天地盒有哪些", "搜索扣底盒")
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

            // 3. Parse all dieline parameters (box code/name, L/W/H, thickness/material, basis, window, craft)
            Dictionary<string, object> args = new Dictionary<string, object>();
            List<string> summaryParts = new List<string>();

            DielineDesign matchedBox = ResolveDielineBox(text, lower);
            bool mentionsWindow = ContainsAny(lower, "开窗", "透明窗", "带窗", "视窗", "窗口");

            string orientationNote;
            bool hasDims = ParseDielineDimensions(text, lower, matchedBox, args, summaryParts, out orientationNote);
            ParseDielineMaterialAndThickness(text, lower, args, summaryParts);
            ParseDielineBasis(lower, args, summaryParts);
            ParseDielineWindowAndCraft(text, lower, mentionsWindow, args, summaryParts);

            // 4. Continuous active-session update intent ("把当前盒子的长度修改为250毫米", "纸厚改成2毫米")
            bool isUpdate = IsDielineUpdateIntent(lower, matchedBox != null);
            if (isUpdate)
            {
                if (matchedBox != null)
                {
                    args["box"] = matchedBox.Code;
                    args["boxId"] = matchedBox.Id;
                    summaryParts.Insert(0, matchedBox.Name + " (" + matchedBox.Code + ")");
                }

                plan.ActionKind = AiRouteActionKind.Default;
                plan.Steps.Add(new AiRouteStep("dieline_update", args, "更新当前包装刀线参数"));
                plan.ReplyText = summaryParts.Count > 0
                    ? ("正在更新当前包装刀线参数：" + string.Join("，", summaryParts.ToArray()) + "。")
                    : "正在更新当前包装刀线。";
                return plan;
            }

            // 5. Generate / Preview new box dieline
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

            plan.ActionKind = AiRouteActionKind.Default;
            plan.Steps.Add(new AiRouteStep("dieline_generate", args, "生成并预览包装刀线"));

            if (plan.MissingFields.Count > 0)
            {
                string boxLabel = matchedBox != null ? (matchedBox.Name + "（" + matchedBox.Code + "）") : "包装盒";
                string missingLabel = FormatMissingDielineFields(plan.MissingFields);
                plan.ReplyText = "已为你准备「" + boxLabel + "」"
                    + (mentionsWindow ? "并开启开窗" : "")
                    + "，当前未指定" + missingLabel + "，已先按推荐默认尺寸打开实时预览，你可以直接在右侧修改尺寸或继续说「把当前盒子的长度修改为250毫米」。";
            }
            else
            {
                plan.ReplyText = summaryParts.Count > 0
                    ? ("正在生成包装刀线实时预览：" + string.Join("，", summaryParts.ToArray()) + "。" + (string.IsNullOrEmpty(orientationNote) ? "" : (" " + orientationNote)))
                    : "正在打开包装刀线实时预览。";
            }

            return plan;
        }

        private static bool IsDielineExportIntent(string lower)
        {
            bool hasExportVerb = ContainsAny(lower, "导出", "输出为", "保存为", "另存为", "生成dxf", "生成svg", "导出dxf", "导出svg", "导出pdf");
            if (!hasExportVerb)
                return false;

            // If user specifies full box generation WITH dimensions + box name + export, still treat explicit "把当前刀线导出为..." as export
            if (ContainsAny(lower, "当前刀线", "当前盒", "这个刀线", "导出为", "导出成", "导成", "保存为", "另存为", "出图", "工单", "核尺寸"))
                return true;

            if (ContainsAny(lower, "dxf", "svg", "pdf", "全部格式", "全套")
                && !ContainsAny(lower, "长", "宽", "高")
                && !Regex.IsMatch(lower, @"\d+\s*[×xX\*]\s*\d+"))
            {
                return true;
            }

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
            if (ContainsAny(lower, "导出", "修改", "改成", "改为", "设为", "调成", "调为"))
                return false;

            if (Regex.IsMatch(text, @"\d+(?:\.\d+)?\s*[×xX\*]\s*\d+(?:\.\d+)?"))
                return false;

            if (ContainsAny(lower, "显示所有", "列出所有", "查看所有", "展示所有", "所有", "全部盒型", "有哪些", "有什么", "搜索", "查找", "筛选", "浏览", "盒型库", "看看有哪些"))
                return true;

            if ((lower.StartsWith("显示") || lower.StartsWith("列出") || lower.StartsWith("看看"))
                && ContainsAny(lower, "盒", "袋", "托", "箱", "刀线", "画板", "腰封", "隔板", "纸杯", "吊牌", "信封"))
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

        private static bool IsDielineUpdateIntent(string lower, bool hasExplicitBox)
        {
            bool hasCurrentCue = ContainsAny(lower, "当前", "现在", "这个盒", "这个刀线", "原有", "基础上", "接着", "再把", "把它", "把盒");
            bool hasModifyVerb = ContainsAny(lower, "修改", "改成", "改为", "设为", "调成", "调为", "调整", "变更", "更新", "换成", "改一下", "改下", "加大", "减小", "增加", "减少", "加上", "添加", "补上", "开启", "打开", "关闭", "取消", "去掉");
            bool hasCreateVerb = ContainsAny(lower, "新建", "重新生成", "帮我生成", "生成一个", "做一个", "给我做", "画一个", "创建");

            if (hasCreateVerb && !hasCurrentCue)
                return false;

            if (hasCurrentCue && (hasModifyVerb || ContainsAny(lower, "长", "宽", "高", "纸厚", "厚度", "灰板", "开窗", "插舌", "插口", "糊口", "圆角", "盖深", "内尺寸", "外尺寸", "水口", "锁槽", "开槽", "反压线", "盖耳", "侧耳", "斜距", "折边", "背脊", "凸a", "凸b", "插脚", "锁口", "锁底", "底大盖", "底部大片", "盖子位置", "底部双插")))
                return true;

            if (!hasExplicitBox && ContainsAny(lower,
                "水口", "避位槽", "避位缺口", "清角槽", "锁槽", "反压线",
                "锁底方向", "锁底换向", "换锁底", "换底面", "锁底面", "小面做底", "小面锁底", "窄面做底", "窄面锁底", "大面做底", "大面锁底",
                "立式锁底", "横式锁底", "扁盒锁底", "底大盖", "底部大片", "盖子位置", "盖子上三", "盖子上一",
                "底部双插", "双插锁底", "插脚宽", "插脚高", "盖耳", "斜距", "折边", "背脊", "凸a", "凸b",
                "部件名称", "部件标注"))
                return true;

            if (hasModifyVerb && !hasExplicitBox)
                return true;

            // e.g. "把当前盒子换成天地盒"
            if (hasCurrentCue && hasModifyVerb && hasExplicitBox)
                return true;

            return false;
        }

        private static DielineDesign ResolveDielineBox(string text, string lower)
        {
            // 1. Direct box code (HX24, HX1, N10, N15..N22, etc.)
            Match codeMatch = Regex.Match(text, @"\b(HX\d{1,3}|N(?:0?[1-9]|[12]\d))\b", RegexOptions.IgnoreCase);
            if (codeMatch.Success)
            {
                DielineDesign byCode = DielineCatalog.TryGetByCode(codeMatch.Groups[1].Value);
                if (byCode != null)
                    return byCode;
            }

            // 2. Explicit factory mailer & window-box phrases before generic "飞机盒" / "包装盒"
            if (ContainsAny(lower, "厂用双壁前扣飞机盒", "厂用双壁飞机盒", "厂用飞机盒", "双壁前扣飞机盒", "双壁飞机盒", "水口飞机盒"))
            {
                DielineDesign n15 = DielineCatalog.TryGet(215);
                if (n15 != null) return n15;
            }
            if (ContainsAny(lower, "三面双壁重型飞机盒", "三面双壁飞机盒", "重型飞机盒"))
            {
                DielineDesign n16 = DielineCatalog.TryGet(216);
                if (n16 != null) return n16;
            }
            if (ContainsAny(lower, "双插耳前锁飞机盒", "双插耳飞机盒"))
            {
                DielineDesign n17 = DielineCatalog.TryGet(217);
                if (n17 != null) return n17;
            }
            if (ContainsAny(lower, "无胶自锁电商飞机盒", "无胶自锁飞机盒", "自锁飞机盒"))
            {
                DielineDesign n18 = DielineCatalog.TryGet(218);
                if (n18 != null) return n18;
            }
            if (ContainsAny(lower, "中空护边防撞飞机盒", "中空防撞飞机盒", "防撞飞机盒", "中空飞机盒"))
            {
                DielineDesign n19 = DielineCatalog.TryGet(219);
                if (n19 != null) return n19;
            }
            if (ContainsAny(lower, "手提重型飞机盒", "手提飞机盒"))
            {
                DielineDesign n20 = DielineCatalog.TryGet(220);
                if (n20 != null) return n20;
            }
            if (ContainsAny(lower, "外插耳防盗锁飞机盒", "外插耳飞机盒", "防盗锁飞机盒"))
            {
                DielineDesign n21 = DielineCatalog.TryGet(221);
                if (n21 != null) return n21;
            }
            if (ContainsAny(lower, "易撕双胶条电商飞机盒", "双胶条飞机盒", "易撕飞机盒"))
            {
                DielineDesign n22 = DielineCatalog.TryGet(222);
                if (n22 != null) return n22;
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

            // 3. Check specific box names (longest match first) against the 140-box catalog
            string normText = lower.Replace(" ", "").Replace("·", "");
            DielineDesign bestNameMatch = null;
            int bestNameLen = 0;
            for (int i = 0; i < DielineCatalog.All.Count; i++)
            {
                DielineDesign d = DielineCatalog.All[i];
                string n = d.Name.ToLowerInvariant().Replace(" ", "").Replace("·", "");
                if (n.Length > bestNameLen && normText.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bestNameLen = n.Length;
                    bestNameMatch = d;
                }
            }
            if (bestNameMatch != null)
                return bestNameMatch;

            // 4. Industry canonical phrases (check specific ones before generic "包装盒")
            string[] orderedPhrases = new string[]
            {
                "带开窗的包装盒", "开窗包装盒", "开窗盒",
                "双封易撕电商盒", "双封电商盒", "易撕盒", "电商盒",
                "厚卡双插盒", "厚卡反插", "薄卡反插", "同向插盒", "反向插盒", "双插盒", "反插盒", "正插盒", "插口盒", "插舌盒",
                "自动扣底盒", "自动底盒", "下扣底盒", "扣底盒", "插底盒", "锁底盒",
                "瓦楞飞机盒", "飞机盒", "快递盒",
                "天地盖盒", "天地盖", "天地盒", "精品礼盒", "书型盒", "磁吸盒", "抽屉盒", "抽拉盒", "火柴盒",
                "手提袋", "礼品袋", "纸袋", "手提盒", "提手盒", "挂耳盒",
                "半开槽箱", "瓦楞箱", "平口箱", "对口箱", "纸箱", "外箱",
                "开放画板", "井字隔板", "分格内托", "日历礼盒", "盲盒", "插页盒",
                "展示盒", "陈列盒", "陈列托", "纸抽盒", "抽纸盒", "枕形盒", "枕头盒",
                "袖套盒", "腰封", "内托", "托盘", "翻盖盒", "心形卡", "纸杯", "吊牌", "信封",
                "折叠彩盒", "彩盒", "礼盒"
            };
            for (int i = 0; i < orderedPhrases.Length; i++)
            {
                if (normText.IndexOf(orderedPhrases[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    DielineDesign hit = DielineCatalog.ResolveBestMatch(orderedPhrases[i]);
                    if (hit != null)
                        return hit;
                }
            }

            // 5. Generic "带开窗...盒" -> N10 (开窗锁扣飞机盒) or "包装盒" -> HX1
            if (ContainsAny(lower, "开窗", "透明窗", "带窗") && ContainsAny(lower, "盒", "包装"))
                return DielineCatalog.ResolveBestMatch("开窗盒");

            if (ContainsAny(lower, "包装盒", "刀线图", "刀模"))
                return DielineCatalog.ResolveBestMatch("包装盒");

            return null;
        }

        private static bool ParseDielineDimensions(
            string text,
            string lower,
            DielineDesign matchedBox,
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

            // Remove window / water-gap / slot-width / SLQMF structural craft segments temporarily so "开窗 80×50" or "水口宽度3毫米" or "插脚宽35插脚高20" doesn't override box L/W/H
            string dimText = Regex.Replace(text, @"(?:开窗|窗口|视窗|透明窗)[^，,。；;\n]*", "");
            dimText = Regex.Replace(dimText, @"(?:水口|避位槽|避位缺口|清角槽|实体锁槽|锁槽|开槽|糊口|糊耳|粘口|插舌|插口|舌深|锁口|孔宽|挂孔|提手孔|包边|插脚宽(?:度)?|插脚高(?:度)?|盖耳|侧耳|防尘耳|耳朵|斜距|折边|前折边|背脊|凸\s*[aAbB])\s*(?:长度?|长|宽度?|宽|高度?|高|深度?|深|大小|间隙)?\s*(?:为|是|改成|改为|修改为|修改成|设为|调成|调为|调整为|=|:|：)?\s*\d+(?:\.\d+)?\s*(?:mm|毫米|cm|厘米)?", "", RegexOptions.IgnoreCase);

            // Detect explicit bottom-face specification, e.g. "用80×40做底", "135x40做锁底", "以80*40为底面", "锁底面80x40"
            // Guard against matching the tail pair of a 3D triple like "135x80x40的锁底盒" via negative lookbehind & explicit action verbs.
            Match bottomFaceMatch = Regex.Match(
                dimText,
                @"(?<![×xX\*\d.])(?:(?:用|以|按|将|把)\s*)?(?<![×xX\*\d.])(\d+(?:\.\d+)?)\s*(?:mm|毫米|cm|厘米)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?\s*(?:的)?\s*(?:面)?\s*(?:做底面?|为底面?|做锁底|做扣底|当底|锁底面|底面)|(?:锁底面|底面|开口面)\s*(?:为|是|设为|改为|改成|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(?:mm|毫米|cm|厘米)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?",
                RegexOptions.IgnoreCase);
            if (bottomFaceMatch.Success)
            {
                string g1 = bottomFaceMatch.Groups[1].Success ? bottomFaceMatch.Groups[1].Value : bottomFaceMatch.Groups[4].Value;
                string g2 = bottomFaceMatch.Groups[2].Success ? bottomFaceMatch.Groups[2].Value : bottomFaceMatch.Groups[5].Value;
                string gUnit = bottomFaceMatch.Groups[3].Success ? bottomFaceMatch.Groups[3].Value : bottomFaceMatch.Groups[6].Value;
                double ba, bb;
                if (TryParseDouble(g1, out ba) && TryParseDouble(g2, out bb))
                {
                    double mult = IsCmUnit(gUnit) ? 10.0 : 1.0;
                    bottomFaceA = Math.Max(ba, bb) * mult;
                    bottomFaceB = Math.Min(ba, bb) * mult;
                    hasExplicitBottomFace = true;
                    dimText = dimText.Remove(bottomFaceMatch.Index, bottomFaceMatch.Length);
                }
            }

            // Detect explicit tubular orientation keywords ("小面做底/立式", "窄面做底/横式", "大面做底/扁盒")
            int requestedOrient = -1;
            if (ContainsAny(lower, "小面做底", "小面锁底", "小底", "立式锁底", "立式", "竖装", "竖版", "端开", "常规锁底", "正常逻辑锁底", "按正常逻辑"))
                requestedOrient = 0;
            else if (ContainsAny(lower, "窄面做底", "窄面锁底", "窄底", "横式锁底", "横式", "横装", "横版"))
                requestedOrient = 1;
            else if (ContainsAny(lower, "大面做底", "大面锁底", "宽面做底", "扁底", "扁盒", "平装"))
                requestedOrient = 2;

            // Pattern A: 120×60×160 or 120x60x160 or 120*60*160 (with optional unit mm/cm/厘米/毫米)
            Match triple = Regex.Match(dimText, @"(\d+(?:\.\d+)?)\s*(?:mm|毫米|cm|厘米)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(?:mm|毫米|cm|厘米)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", RegexOptions.IgnoreCase);
            if (triple.Success)
            {
                double a, b, c;
                if (TryParseDouble(triple.Groups[1].Value, out a)
                    && TryParseDouble(triple.Groups[2].Value, out b)
                    && TryParseDouble(triple.Groups[3].Value, out c))
                {
                    double mult = IsCmUnit(triple.Groups[4].Value) ? 10.0 : 1.0;
                    lVal = a * mult;
                    wVal = b * mult;
                    hVal = c * mult;
                    hasL = hasW = hasH = true;
                }
            }
            else
            {
                // Pattern A2: 2D pair e.g. "200×140 开放画板" or "120×80 吊牌"
                Match pair = Regex.Match(dimText, @"(\d+(?:\.\d+)?)\s*(?:mm|毫米|cm|厘米)?\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", RegexOptions.IgnoreCase);
                if (pair.Success)
                {
                    double a, b;
                    if (TryParseDouble(pair.Groups[1].Value, out a) && TryParseDouble(pair.Groups[2].Value, out b))
                    {
                        double mult = IsCmUnit(pair.Groups[3].Value) ? 10.0 : 1.0;
                        lVal = a * mult;
                        wVal = b * mult;
                        hasL = hasW = true;
                    }
                }
            }

            // Pattern B: Named L / W / H (e.g. "长300宽200高60", "长度修改为250毫米", "L=160 W=100 H=40")
            double parsed;
            if (TryParseLabeledMm(dimText, @"(?:盒长|长度|(?<![周窗刀压])长|\bL)\s*(?:为|是|改成|改为|修改为|修改成|设为|调成|调为|调整为|到|至|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out parsed))
            {
                lVal = parsed;
                hasL = true;
            }
            if (TryParseLabeledMm(dimText, @"(?:盒宽|宽度|(?<![窗孔槽锁])宽|\bW)\s*(?:为|是|改成|改为|修改为|修改成|设为|调成|调为|调整为|到|至|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out parsed))
            {
                wVal = parsed;
                hasW = true;
            }
            if (TryParseLabeledMm(dimText, @"(?:盒高|高度|(?<![窗])高|\bH)\s*(?:为|是|改成|改为|修改为|修改成|设为|调成|调为|调整为|到|至|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out parsed))
            {
                hVal = parsed;
                hasH = true;
                explicitNamedH = true;
            }

            // Apply explicit bottom-face pair if specified (e.g. "135x80x40的锁底盒，用135x40做底")
            if (hasExplicitBottomFace)
            {
                if (hasL && hasW && hasH)
                {
                    // Pick the remaining 3rd dimension as H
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

            // Normal packaging orientation logic for tubular cartons (锁底盒 HX7 / 自动底盒 HX8 / 双插盒 / 手提盒等):
            // In tubular boxes, L×W is the bottom/opening face (with L >= W) and H is the vertical tube height.
            bool isTubular = matchedBox != null && matchedBox.IsTubularCarton && matchedBox.SupportsHeight;
            if (isTubular && hasL && hasW && hasH)
            {
                if (requestedOrient >= 0)
                {
                    DielineSpec.ComputeTubularOrientation(lVal, wVal, hVal, requestedOrient, out lVal, out wVal, out hVal);
                }
                else if (!hasExplicitBottomFace && !explicitNamedH)
                {
                    // Bare A×B×C input (e.g. "生成135x80x40的锁底盒"):
                    // 1) If L < W (e.g. 40×80×135), normalize L >= W.
                    // 2) If H < W (descending L×W×thickness like 135×80×40), apply normal tubular lock-bottom logic:
                    //    use smaller face (80×40) as lock-bottom/opening and longest edge (135) as standing height!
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
                // Orientation-only continuous edit ("切回小面做底" / "换成横式锁底" / "改用大面做底")
                args["bottomOrientation"] = requestedOrient == 0 ? "standing" : (requestedOrient == 1 ? "landscape" : "flat");
                summaryParts.Add(DielineSpec.GetTubularOrientationLabel(requestedOrient));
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
            // Match paper preset material dynamically across PaperPreset.All (longest alias first so "五层瓦3.5" beats "五层瓦")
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
                @"(?:灰板厚度|纸板厚度|纸厚|板厚|厚度)\s*(?:为|是|改成|改为|修改为|修改成|设为|调成|调为|调整为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?",
                out thicknessVal);

            if (!hasExplicitThickness && matchedPreset != null)
            {
                // Also support "灰板2毫米" / "2mm灰板" / "0.5mm白卡" / "五层瓦3.5毫米"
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
            if (ContainsAny(lower, "内尺寸", "内径", "内空"))
            {
                args["basis"] = 1;
                summaryParts.Add("内尺寸");
            }
            else if (ContainsAny(lower, "外尺寸", "外径", "外形尺寸"))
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

        private static void ParseDielineWindowAndCraft(string text, string lower, bool mentionsWindow, Dictionary<string, object> args, List<string> summaryParts)
        {
            if (ContainsAny(lower, "关闭开窗", "取消开窗", "不要开窗", "去掉开窗", "无开窗"))
            {
                args["window"] = false;
                args["winW"] = 0.0;
                args["winH"] = 0.0;
                summaryParts.Add("关闭开窗");
            }
            else if (mentionsWindow)
            {
                args["window"] = true;
                Match winPair = Regex.Match(text, @"(?:开窗|窗口|视窗|透明窗)[^0-9]{0,8}(\d+(?:\.\d+)?)\s*[×xX\*]\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", RegexOptions.IgnoreCase);
                if (winPair.Success)
                {
                    double ww, wh;
                    if (TryParseDouble(winPair.Groups[1].Value, out ww) && TryParseDouble(winPair.Groups[2].Value, out wh))
                    {
                        double mult = IsCmUnit(winPair.Groups[3].Value) ? 10.0 : 1.0;
                        args["winW"] = ww * mult;
                        args["winH"] = wh * mult;
                        summaryParts.Add("开窗 " + DielineNet.FormatMm(ww * mult) + "×" + DielineNet.FormatMm(wh * mult) + " mm");
                    }
                }
                else
                {
                    double ww, wh;
                    bool hasWw = TryParseLabeledMm(text, @"(?:窗宽|开窗宽(?:度)?)\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out ww);
                    bool hasWh = TryParseLabeledMm(text, @"(?:窗高|开窗高(?:度)?)\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out wh);
                    if (hasWw) args["winW"] = ww;
                    if (hasWh) args["winH"] = wh;
                    if (hasWw || hasWh)
                        summaryParts.Add("开窗");
                    else
                        summaryParts.Add("带开窗");
                }
            }

            double val;
            if (TryParseLabeledMm(text, @"(?:糊口|糊耳|粘口)\s*(?:宽度?)?\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["glue"] = val;
                summaryParts.Add("糊口 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:插舌|插口|舌深)\s*(?:深度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["tuck"] = val;
                summaryParts.Add("插口 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:侧耳)\s*(?:长度?|宽度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["sideEar"] = val;
                args["ear"] = val;
                summaryParts.Add("侧耳 " + DielineNet.FormatMm(val) + " mm");
            }
            else if (TryParseLabeledMm(text, @"(?:防尘耳|(?<![侧盖])耳朵)\s*(?:长度?|宽度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["ear"] = val;
                summaryParts.Add("耳朵 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:盖耳)\s*(?:长度?|宽度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["lidEar"] = val;
                summaryParts.Add("盖耳 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:斜距)\s*(?:长度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["bevel"] = val;
                summaryParts.Add("斜距 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:前?折边)\s*(?:长度?|宽度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["foldFlap"] = val;
                summaryParts.Add("折边 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"凸\s*[aA]\s*(?:高(?:度)?|宽(?:度)?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["tabH"] = val;
                summaryParts.Add("凸A " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"凸\s*[bB]\s*(?:宽(?:度)?|长(?:度)?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["tabW"] = val;
                summaryParts.Add("凸B " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:插脚宽(?:度)?)\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["footW"] = val;
                summaryParts.Add("插脚宽 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:插脚高(?:度)?)\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["footH"] = val;
                summaryParts.Add("插脚高 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:圆角|圆角半径)\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["radius"] = val;
                summaryParts.Add("圆角 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:指扣|扣手)\s*(?:直径)?\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["finger"] = val;
                summaryParts.Add("指扣 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:盖深|上盖高(?:度)?)\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["lid"] = val;
                summaryParts.Add("盖深 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:背脊|配合间隙|盖盒间隙|间隙)\s*(?:宽度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["gap"] = val;
                summaryParts.Add("背脊/间隙 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:槽宽|双折间距)\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["slot"] = val;
                summaryParts.Add("槽宽 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:包边)\s*(?:宽度?)?\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["wrap"] = val;
                summaryParts.Add("包边 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:孔宽|挂孔|提手孔)\s*(?:宽度?)?\s*(?:为|是|改成|改为|修改为|设为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["hole"] = val;
                summaryParts.Add("孔宽 " + DielineNet.FormatMm(val) + " mm");
            }
            if (TryParseLabeledMm(text, @"(?:锁口)\s*(?:宽度?)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["lock"] = val;
                args["lockSlit"] = val;
                summaryParts.Add("锁口 " + DielineNet.FormatMm(val) + " mm");
            }

            // Positional / Lock-direction options (SLQMF: topPanelPos, bottomMainPos, bottomDoubleLock)
            if (Regex.IsMatch(lower, @"(?:盖子|上盖)(?:位置)?(?:设为|改为|改成|调成|调为|放|在|用|是|=|:|：)?上三"))
            {
                args["topPanelPos"] = 1;
                summaryParts.Add("盖子位置=上三");
            }
            else if (Regex.IsMatch(lower, @"(?:盖子|上盖)(?:位置)?(?:设为|改为|改成|调成|调为|放|在|用|是|=|:|：)?上一"))
            {
                args["topPanelPos"] = 0;
                summaryParts.Add("盖子位置=上一");
            }

            if (Regex.IsMatch(lower, @"(?:底部大片|底大盖|底部|底板|锁底|大片)(?:位置)?(?:设为|改为|改成|调成|调为|放|在|用|是|=|:|：)?下三"))
            {
                args["bottomMainPos"] = 1;
                summaryParts.Add("底部大片=下三");
            }
            else if (Regex.IsMatch(lower, @"(?:底部大片|底大盖|底部|底板|锁底|大片)(?:位置)?(?:设为|改为|改成|调成|调为|放|在|用|是|=|:|：)?下一"))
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

            if (ContainsAny(lower, "关闭底部双插", "不做底部双插", "取消底部双插", "单插锁底", "底部单插"))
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
            if (ContainsAny(lower, "关闭水口", "取消水口", "不要水口", "去掉水口", "无水口", "关闭避位槽"))
            {
                args["enableRelief"] = false;
                summaryParts.Add("关闭水口");
            }
            else if (TryParseLabeledMm(text, @"(?:水口|避位槽|避位缺口|清角槽)\s*(?:宽度?|大小|间隙)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["enableRelief"] = true;
                args["reliefGap"] = val;
                summaryParts.Add("水口 " + DielineNet.FormatMm(val) + " mm");
            }
            else if (ContainsAny(lower, "加上水口", "加个水口", "添加水口", "补上水口", "开启水口", "打开水口", "带水口", "启用水口", "开启避位槽", "加上避位槽"))
            {
                args["enableRelief"] = true;
                summaryParts.Add("开启水口（自动避位）");
            }

            if (TryParseLabeledMm(text, @"(?:实体锁槽|锁槽|开槽)\s*(?:宽度?|宽)?\s*(?:为|是|改成|改为|修改为|设为|调成|调为|=|:|：)?\s*(\d+(?:\.\d+)?)\s*(mm|毫米|cm|厘米)?", out val))
            {
                args["slotWidth"] = val;
                summaryParts.Add("锁槽/开槽宽 " + DielineNet.FormatMm(val) + " mm");
            }

            if (ContainsAny(lower, "关闭反压线", "取消反压线", "不要反压线", "去掉反压线", "没有反压线", "无反压线"))
            {
                args["enableReverseCrease"] = false;
                summaryParts.Add("关闭反压线");
            }
            else if (ContainsAny(lower, "开启反压线", "打开反压线", "加上反压线", "添加反压线", "启用反压线", "带反压线", "要反压线"))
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
            valueMm = IsCmUnit(unit) ? (v * 10.0) : v;
            return true;
        }

        private static bool IsCmUnit(string unit)
        {
            if (string.IsNullOrWhiteSpace(unit)) return false;
            string u = unit.Trim().ToLowerInvariant();
            return u == "cm" || u == "厘米";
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
