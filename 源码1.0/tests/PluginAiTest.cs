using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Toolbox.AI;
using Toolbox.Core;
using Toolbox.Dieline;
using Toolbox.Plugins;

class PluginAiTest
{
    private static int _passed = 0;

    private static void Check(bool condition, string label)
    {
        if (!condition)
            throw new Exception("FAILED: " + label);
        _passed++;
        Console.WriteLine("OK " + label);
    }

    private static void CheckEqual(object expected, object actual, string label)
    {
        if (!object.Equals(expected, actual))
            throw new Exception("FAILED: " + label + " (expected=" + (expected == null ? "null" : expected.ToString()) + ", actual=" + (actual == null ? "null" : actual.ToString()) + ")");
        _passed++;
        Console.WriteLine("OK " + label);
    }

    private sealed class DummyHost : IPluginHost
    {
        public string LastNavigated = "";
        public string LastStatus = "";
        public string LastOpened = "";
        public object SettingsObj = null;
        public string OutDir;

        public Window OwnerWindow { get { return null; } }
        public string OutputRoot { get { return OutDir ?? ""; } }
        public void Navigate(string pluginKey) { LastNavigated = pluginKey; }
        public void OpenAnotherWindow(string pluginKey) { }
        public void OpenPath(string path) { LastOpened = path; }
        public void NotifyStatus(string message) { LastStatus = message; }
        public object GetSettings() { return SettingsObj; }
    }

    private sealed class FakeTool : IAiTool
    {
        private readonly string _name;
        private readonly string _description;
        private readonly AiToolSafety _safety;
        private readonly string _pluginKey;
        private readonly Func<Dictionary<string, object>, AiToolResult> _handler;
        public int ExecutionCount;
        public Dictionary<string, object> LastArgs;

        public FakeTool(
            string name,
            string description,
            AiToolSafety safety,
            string pluginKey,
            Func<Dictionary<string, object>, AiToolResult> handler)
        {
            _name = name;
            _description = description;
            _safety = safety;
            _pluginKey = pluginKey;
            _handler = handler;
        }

        public string Name { get { return _name; } }
        public string Description { get { return _description; } }
        public string ParametersJsonSchema { get { return "{\"type\":\"object\",\"properties\":{\"value\":{\"type\":\"string\"}}}"; } }
        public AiToolSafety Safety { get { return _safety; } }
        public string PluginKey { get { return _pluginKey; } }

        public AiConfirmationSpec BuildConfirmation(Dictionary<string, object> args)
        {
            AiConfirmationSpec spec = new AiConfirmationSpec();
            spec.Title = "确认 " + _name;
            spec.Summary = "即将执行写入操作 " + _name;
            spec.ConfirmLabel = "执行";
            spec.CancelLabel = "取消";
            spec.Details = new Dictionary<string, string>();
            if (args != null)
            {
                foreach (KeyValuePair<string, object> kv in args)
                {
                    spec.Details[kv.Key] = kv.Value == null ? "" : kv.Value.ToString();
                }
            }
            return spec;
        }

        public AiToolResult Execute(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            ExecutionCount++;
            LastArgs = args;
            if (progress != null)
                progress("running " + _name);
            return _handler(args);
        }
    }

    private sealed class ScriptedHttpHandler : HttpMessageHandler
    {
        private readonly Func<string, int, HttpResponseMessage> _responder;
        public readonly List<string> CapturedRequests = new List<string>();
        public readonly List<string> CapturedUrls = new List<string>();

        public ScriptedHttpHandler(Func<string, int, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content != null
                ? await request.Content.ReadAsStringAsync().ConfigureAwait(false)
                : "";
            int idx = CapturedRequests.Count;
            CapturedUrls.Add(request.RequestUri != null ? request.RequestUri.ToString() : "");
            CapturedRequests.Add(body);
            return _responder(body, idx);
        }
    }

    private static HttpResponseMessage JsonResp(HttpStatusCode code, string json)
    {
        HttpResponseMessage msg = new HttpResponseMessage(code);
        msg.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return msg;
    }

    private static void TestOfflineIntentRouter()
    {
        OfflineIntentRouter router = new OfflineIntentRouter();

        // Proof: sample
        AiRoutePlan p1 = router.Route("载入校验示例运行", null);
        Check(p1.Matched && p1.Steps.Count == 2, "router proof sample matched 2 steps");
        CheckEqual("proof_set_files", p1.Steps[0].ToolName, "router proof sample step0");
        CheckEqual("sample", p1.Steps[0].Args["oldFile"], "router proof sample oldFile");
        CheckEqual("sample", p1.Steps[0].Args["newFile"], "router proof sample newFile");
        CheckEqual("proof_run_compare", p1.Steps[1].ToolName, "router proof sample step1");

        // Proof: fine mode with 2 PDF attachments
        List<AiAttachment> twoPdfs = new List<AiAttachment>
        {
            new AiAttachment { Path = "C:\\demo\\old.pdf", DisplayName = "old.pdf", Extension = ".pdf" },
            new AiAttachment { Path = "C:\\demo\\new.pdf", DisplayName = "new.pdf", Extension = ".pdf" }
        };
        AiRoutePlan p2 = router.Route("把这两份 PDF 做精细包装校验", twoPdfs);
        Check(p2.Matched && p2.Steps.Count == 2, "router proof fine matched 2 steps");
        CheckEqual("fine", p2.Steps[0].Args["mode"], "router proof fine mode");
        CheckEqual("C:\\demo\\old.pdf", p2.Steps[0].Args["oldFile"], "router proof oldFile from attachment");
        CheckEqual("C:\\demo\\new.pdf", p2.Steps[0].Args["newFile"], "router proof newFile from attachment");
        CheckEqual("fine", p2.Steps[1].Args["mode"], "router proof run mode fine");

        // Proof: OCR off
        AiRoutePlan p3 = router.Route("把这两份 PDF 做包装校验，关闭 OCR", twoPdfs);
        Check(p3.Steps[0].Args.ContainsKey("useOcr") && !(bool)p3.Steps[0].Args["useOcr"], "router proof OCR off");

        // Proof: OCR on
        AiRoutePlan p4 = router.Route("启用 OCR 做包装校验示例", null);
        Check(p4.Steps[0].Args.ContainsKey("useOcr") && (bool)p4.Steps[0].Args["useOcr"], "router proof OCR on");

        // Serial: full MU627 spec
        AiRoutePlan s1 = router.Route("生成 1000 个 MU627 流水码，每箱 50 个，整版刀线 210×100", null);
        Check(s1.Matched && s1.Steps.Count == 2, "router serial matched 2 steps");
        CheckEqual("serial_configure", s1.Steps[0].ToolName, "router serial step0");
        CheckEqual(1000, s1.Steps[0].Args["count"], "router serial count");
        CheckEqual("MU627", s1.Steps[0].Args["model"], "router serial model");
        CheckEqual(50, s1.Steps[0].Args["perBox"], "router serial perBox");
        CheckEqual(true, s1.Steps[0].Args["fixedSheet"], "router serial fixedSheet");
        CheckEqual(210.0, s1.Steps[0].Args["totalW"], "router serial totalW");
        CheckEqual(100.0, s1.Steps[0].Args["totalH"], "router serial totalH");
        CheckEqual(2, s1.Steps[0].Args["cut"], "router serial cut=2");
        CheckEqual("serial_run_export", s1.Steps[1].ToolName, "router serial step1");

        // Serial: EAN-13 & inspect only
        AiRoutePlan s2 = router.Route("检查 EAN-13 流水码规格，单码 50x14", null);
        Check(s2.Matched && s2.Steps.Count == 2, "router serial inspect matched");
        CheckEqual(4, s2.Steps[0].Args["format"], "router serial EAN-13 format=4");
        CheckEqual(50.0, s2.Steps[0].Args["width"], "router serial width");
        CheckEqual(14.0, s2.Steps[0].Args["height"], "router serial height");
        CheckEqual("serial_inspect_spec", s2.Steps[1].ToolName, "router serial inspect step");

        // Art: scale, style, logo, positions
        List<AiAttachment> onePdf = new List<AiAttachment>
        {
            new AiAttachment { Path = "C:\\demo\\kbd.pdf", DisplayName = "kbd.pdf", Extension = ".pdf" }
        };
        AiRoutePlan a1 = router.Route("按 10 倍透明黑字提取这几个 PDF 文版，分离 Logo 并输出位置坐标", onePdf);
        Check(a1.Matched && a1.Steps.Count == 3, "router art matched 3 steps");
        CheckEqual("art_load_files", a1.Steps[0].ToolName, "router art step0 load");
        CheckEqual("art_configure", a1.Steps[1].ToolName, "router art step1 configure");
        CheckEqual(10, a1.Steps[1].Args["scale"], "router art scale=10");
        CheckEqual(2, a1.Steps[1].Args["style"], "router art style=2 (transparent black)");
        CheckEqual(true, a1.Steps[1].Args["splitLogo"], "router art splitLogo=true");
        CheckEqual(true, a1.Steps[1].Args["positions"], "router art positions=true");
        CheckEqual("art_run_export", a1.Steps[2].ToolName, "router art step2 run_export");

        // Workspace queries
        AiRoutePlan w1 = router.Route("有哪些插件", null);
        Check(w1.Matched && w1.Steps[0].ToolName == "workspace_list_plugins", "router workspace list plugins");

        AiRoutePlan w2 = router.Route("打开文版提取", null);
        Check(w2.Matched && w2.Steps[0].ToolName == "workspace_navigate" && (string)w2.Steps[0].Args["pluginKey"] == "art", "router navigate art");

        AiRoutePlan w3 = router.Route("打开流水码", null);
        Check(w3.Matched && w3.Steps[0].ToolName == "workspace_navigate" && (string)w3.Steps[0].Args["pluginKey"] == "sn", "router navigate sn");

        AiRoutePlan w4 = router.Route("打开包装校验", null);
        Check(w4.Matched && w4.Steps[0].ToolName == "workspace_navigate" && (string)w4.Steps[0].Args["pluginKey"] == "proof", "router navigate proof");

        AiRoutePlan w5 = router.Route("查看文件信息", onePdf);
        Check(w5.Matched && w5.Steps[0].ToolName == "workspace_inspect_files", "router inspect files");

        AiRoutePlan w6 = router.Route("打开输出目录", null);
        Check(w6.Matched && w6.Steps[0].ToolName == "workspace_open_path", "router open output folder");

        // --- Dieline (包装刀线) Natural Language Intent Routing ---
        // 1. 飞机盒 with L/W/H
        AiRoutePlan d1 = router.Route("帮我生成一个长300宽200高60的飞机盒", null);
        Check(d1.Matched && d1.Steps.Count == 1, "router dieline mailer matched");
        CheckEqual("dieline_generate", d1.Steps[0].ToolName, "router dieline mailer tool");
        CheckEqual("HX24", d1.Steps[0].Args["box"], "router dieline mailer box=HX24");
        CheckEqual(24, d1.Steps[0].Args["boxId"], "router dieline mailer boxId=24");
        CheckEqual(300.0, d1.Steps[0].Args["length"], "router dieline mailer L=300");
        CheckEqual(200.0, d1.Steps[0].Args["width"], "router dieline mailer W=200");
        CheckEqual(60.0, d1.Steps[0].Args["height"], "router dieline mailer H=60");
        CheckEqual(0, d1.MissingFields.Count, "router dieline mailer no missing fields");

        // 2. 双插盒 with L×W×H + paper thickness
        AiRoutePlan d2 = router.Route("做一个120×60×160的双插盒，纸厚0.5毫米", null);
        Check(d2.Matched && d2.Steps.Count == 1, "router dieline tuck box matched");
        CheckEqual("dieline_generate", d2.Steps[0].ToolName, "router dieline tuck tool");
        CheckEqual("HX1", d2.Steps[0].Args["box"], "router dieline tuck box=HX1");
        CheckEqual(120.0, d2.Steps[0].Args["length"], "router dieline tuck L=120");
        CheckEqual(60.0, d2.Steps[0].Args["width"], "router dieline tuck W=60");
        CheckEqual(160.0, d2.Steps[0].Args["height"], "router dieline tuck H=160");
        CheckEqual(0.5, d2.Steps[0].Args["thickness"], "router dieline tuck thickness=0.5");

        // 3. 天地盒 with L/W/H + greyboard thickness & material
        AiRoutePlan d3 = router.Route("生成一个天地盒，长160宽100高40，灰板厚度2毫米", null);
        Check(d3.Matched && d3.Steps.Count == 1, "router dieline lidbase matched");
        CheckEqual("dieline_generate", d3.Steps[0].ToolName, "router dieline lidbase tool");
        CheckEqual("HX39", d3.Steps[0].Args["box"], "router dieline lidbase box=HX39");
        CheckEqual(160.0, d3.Steps[0].Args["length"], "router dieline lidbase L=160");
        CheckEqual(100.0, d3.Steps[0].Args["width"], "router dieline lidbase W=100");
        CheckEqual(40.0, d3.Steps[0].Args["height"], "router dieline lidbase H=40");
        CheckEqual(2.0, d3.Steps[0].Args["thickness"], "router dieline lidbase thickness=2");
        CheckEqual("灰板", d3.Steps[0].Args["material"], "router dieline lidbase material=灰板");

        // 4. 带开窗的包装盒 -> recognizes window box, enables window, flags missing L/W/H
        AiRoutePlan d4 = router.Route("给我做一个带开窗的包装盒", null);
        Check(d4.Matched && d4.Steps.Count == 1, "router dieline window box matched");
        CheckEqual("dieline_generate", d4.Steps[0].ToolName, "router dieline window tool");
        CheckEqual("N10", d4.Steps[0].Args["box"], "router dieline window box=N10");
        CheckEqual(true, d4.Steps[0].Args["window"], "router dieline window=true");
        Check(d4.MissingFields.Contains("length") && d4.MissingFields.Contains("width") && d4.MissingFields.Contains("height"), "router dieline window flags missing L/W/H");
        Check(d4.Steps[0].Args.ContainsKey("missingFields"), "router dieline window passes missingFields arg");

        // 5. Continuous active-session update ("把当前盒子的长度修改为250毫米")
        AiRoutePlan d5 = router.Route("把当前盒子的长度修改为250毫米", null);
        Check(d5.Matched && d5.Steps.Count == 1, "router dieline update matched");
        CheckEqual("dieline_update", d5.Steps[0].ToolName, "router dieline update tool");
        CheckEqual(250.0, d5.Steps[0].Args["length"], "router dieline update L=250");
        Check(!d5.Steps[0].Args.ContainsKey("width") && !d5.Steps[0].Args.ContainsKey("height"), "router dieline update preserves unspecified W/H");

        // 6. Catalog search ("显示所有飞机盒")
        AiRoutePlan d6 = router.Route("显示所有飞机盒", null);
        Check(d6.Matched && d6.Steps.Count == 1, "router dieline search matched");
        CheckEqual("dieline_search_boxes", d6.Steps[0].ToolName, "router dieline search tool");
        CheckEqual("飞机盒", d6.Steps[0].Args["query"], "router dieline search query=飞机盒");
        CheckEqual(true, d6.Steps[0].Args["openLibrary"], "router dieline search openLibrary=true");

        // 7. Export confirmation routes (DXF / SVG / PDF / 全部)
        AiRoutePlan d7dxf = router.Route("把当前刀线导出为DXF", null);
        Check(d7dxf.Matched && d7dxf.Steps.Count == 1, "router dieline export DXF matched");
        CheckEqual("dieline_export", d7dxf.Steps[0].ToolName, "router dieline export DXF tool");
        CheckEqual("dxf", d7dxf.Steps[0].Args["format"], "router dieline export format=dxf");

        AiRoutePlan d7svg = router.Route("把当前刀线导出为SVG", null);
        Check(d7svg.Matched && d7svg.Steps[0].ToolName == "dieline_export" && (string)d7svg.Steps[0].Args["format"] == "svg", "router dieline export format=svg");

        AiRoutePlan d7pdf = router.Route("把当前刀线导出为PDF", null);
        Check(d7pdf.Matched && d7pdf.Steps[0].ToolName == "dieline_export" && (string)d7pdf.Steps[0].Args["format"] == "pdf", "router dieline export format=pdf");

        AiRoutePlan d7all = router.Route("把当前刀线全部导出", null);
        Check(d7all.Matched && d7all.Steps[0].ToolName == "dieline_export" && (string)d7all.Steps[0].Args["format"] == "all", "router dieline export format=all");

        // 8. Pure navigation & help for dieline
        AiRoutePlan dNav = router.Route("打开包装刀线", null);
        Check(dNav.Matched && dNav.Steps[0].ToolName == "workspace_navigate" && (string)dNav.Steps[0].Args["pluginKey"] == "dieline", "router navigate dieline");

        AiRoutePlan dHelp = router.Route("包装刀线怎么用", null);
        Check(dHelp.Matched && dHelp.ActionKind == AiRouteActionKind.Help && dHelp.HelpTopicId == "dieline", "router help dieline");

        // 9. Critical Disambiguation (zero intent conflict!)
        AiRoutePlan disSn1 = router.Route("把流水码放到整版刀线PDF里", null);
        Check(disSn1.Matched && disSn1.PrefillPluginKey == "sn" && disSn1.Steps[0].ToolName == "serial_configure", "disambiguate serial+整版刀线 -> sn");

        AiRoutePlan disSn2 = router.Route("生成100个流水码", null);
        Check(disSn2.Matched && disSn2.PrefillPluginKey == "sn" && disSn2.Steps[0].ToolName == "serial_configure", "disambiguate 生成100个流水码 -> sn");

        AiRoutePlan disSn3 = router.Route("帮我生成50个二维码标签", null);
        Check(disSn3.Matched && disSn3.PrefillPluginKey == "sn" && disSn3.Steps[0].ToolName == "serial_configure", "disambiguate 二维码 -> sn");

        AiRoutePlan disProof1 = router.Route("帮我做两版包装找茬比对", twoPdfs);
        Check(disProof1.Matched && disProof1.PrefillPluginKey == "proof" && disProof1.Steps[0].ToolName == "proof_set_files", "disambiguate 两版包装找茬 -> proof");

        AiRoutePlan disProof2 = router.Route("包装校验这两份设计稿", twoPdfs);
        Check(disProof2.Matched && disProof2.PrefillPluginKey == "proof", "disambiguate 包装校验 -> proof");

        AiRoutePlan disArt1 = router.Route("提取这个键帽镭雕PDF里的Logo", onePdf);
        Check(disArt1.Matched && disArt1.PrefillPluginKey == "art" && disArt1.Steps[0].ToolName == "art_load_files", "disambiguate 键帽镭雕提取Logo -> art");

        AiRoutePlan disArt2 = router.Route("把文版里的Logo单独导出", onePdf);
        Check(disArt2.Matched && disArt2.PrefillPluginKey == "art", "disambiguate 文版导出Logo -> art");

        // 10. Production craft edits (水口/避位槽, 实体锁槽, 反压线)
        AiRoutePlan c1 = router.Route("加上水口", null);
        Check(c1.Matched && c1.Steps.Count == 1 && c1.Steps[0].ToolName == "dieline_update", "router craft add water-gap -> dieline_update");
        CheckEqual(true, c1.Steps[0].Args["enableRelief"], "router craft enableRelief=true");

        AiRoutePlan c2 = router.Route("把水口设为3毫米", null);
        Check(c2.Matched && c2.Steps[0].ToolName == "dieline_update", "router craft set water-gap 3mm");
        CheckEqual(true, c2.Steps[0].Args["enableRelief"], "router craft 3mm enableRelief=true");
        CheckEqual(3.0, c2.Steps[0].Args["reliefGap"], "router craft reliefGap=3.0");
        Check(!c2.Steps[0].Args.ContainsKey("width"), "router craft 3mm did not overwrite box width");

        AiRoutePlan c3 = router.Route("关闭水口", null);
        Check(c3.Matched && c3.Steps[0].ToolName == "dieline_update" && !(bool)c3.Steps[0].Args["enableRelief"], "router craft disable water-gap");

        AiRoutePlan c4 = router.Route("把锁槽宽设为4毫米，开启反压线", null);
        Check(c4.Matched && c4.Steps[0].ToolName == "dieline_update", "router craft slotWidth + reverseCrease");
        CheckEqual(4.0, c4.Steps[0].Args["slotWidth"], "router craft slotWidth=4.0");
        CheckEqual(true, c4.Steps[0].Args["enableReverseCrease"], "router craft enableReverseCrease=true");

        // 11. Factory mailers N15..N22 routing (148-box catalog)
        CheckEqual(148, Toolbox.Dieline.DielineCatalog.Count, "catalog has 148 boxes including N15..N22");
        AiRoutePlan fm1 = router.Route("帮我生成一个长300宽200高60的厂用双壁飞机盒", null);
        Check(fm1.Matched && fm1.Steps[0].ToolName == "dieline_generate", "router factory mailer N15 matched");
        CheckEqual("N15", fm1.Steps[0].Args["box"], "router factory mailer box=N15");
        CheckEqual(215, fm1.Steps[0].Args["boxId"], "router factory mailer boxId=215");
        CheckEqual(300.0, fm1.Steps[0].Args["length"], "router factory mailer L=300");
        CheckEqual(200.0, fm1.Steps[0].Args["width"], "router factory mailer W=200");
        CheckEqual(60.0, fm1.Steps[0].Args["height"], "router factory mailer H=60");

        AiRoutePlan fm2 = router.Route("生成一个中空护边防撞飞机盒，长280宽180高70", null);
        CheckEqual("N19", fm2.Steps[0].Args["box"], "router factory mailer box=N19");
        AiRoutePlan fm3 = router.Route("生成一个手提飞机盒，长320宽220高100", null);
        CheckEqual("N20", fm3.Steps[0].Args["box"], "router factory mailer box=N20");
        AiRoutePlan fm4 = router.Route("做一个三面双壁重型飞机盒", null);
        CheckEqual("N16", fm4.Steps[0].Args["box"], "router factory mailer box=N16");
        AiRoutePlan fm5 = router.Route("做一个自锁飞机盒", null);
        CheckEqual("N18", fm5.Steps[0].Args["box"], "router factory mailer box=N18");
        AiRoutePlan fm6 = router.Route("做一个易撕飞机盒", null);
        CheckEqual("N22", fm6.Steps[0].Args["box"], "router factory mailer box=N22");

        // 12. Software control intents (ui_inspect_workspace, workspace_set_theme, workspace_manage_tabs)
        AiRoutePlan vis1 = router.Route("看看我现在的界面", null);
        Check(vis1.Matched && vis1.Steps[0].ToolName == "ui_inspect_workspace", "router ui_inspect_workspace (看看我现在的界面)");
        CheckEqual(true, vis1.Steps[0].Args["captureImage"], "router ui_inspect_workspace captureImage=true");

        AiRoutePlan vis2 = router.Route("检查当前刀线有没有问题", null);
        Check(vis2.Matched && vis2.Steps[0].ToolName == "ui_inspect_workspace", "router ui_inspect_workspace (检查当前刀线)");

        AiRoutePlan thLight = router.Route("切换浅色主题", null);
        Check(thLight.Matched && thLight.Steps[0].ToolName == "workspace_set_theme" && (string)thLight.Steps[0].Args["theme"] == "light", "router workspace_set_theme light");

        AiRoutePlan thDark = router.Route("切换深色主题", null);
        Check(thDark.Matched && thDark.Steps[0].ToolName == "workspace_set_theme" && (string)thDark.Steps[0].Args["theme"] == "dark", "router workspace_set_theme dark");

        AiRoutePlan tabNew = router.Route("新建一个包装刀线标签", null);
        Check(tabNew.Matched && tabNew.Steps[0].ToolName == "workspace_manage_tabs"
            && (string)tabNew.Steps[0].Args["action"] == "new"
            && (string)tabNew.Steps[0].Args["pluginKey"] == "dieline", "router workspace_manage_tabs new dieline");

        // 13. SLQMF Structural Variables & Snap-Lock Direction NL Routing (zero collision with box L/W/H!)
        AiRoutePlan sl1 = router.Route("锁底方向不对，帮我改一下", null);
        Check(sl1.Matched && sl1.Steps.Count == 1 && sl1.Steps[0].ToolName == "dieline_update", "router snap-lock flip -> dieline_update");
        CheckEqual(1, sl1.Steps[0].Args["bottomMainPos"], "router snap-lock flip bottomMainPos=1");
        CheckEqual(true, sl1.Steps[0].Args["flipBottomLock"], "router snap-lock flip flag");

        AiRoutePlan sl2 = router.Route("把底部大片改为下三，插脚宽35，插脚高20，锁口8毫米", null);
        Check(sl2.Matched && sl2.Steps[0].ToolName == "dieline_update", "router snap-lock feet + bottomMainPos");
        CheckEqual(1, sl2.Steps[0].Args["bottomMainPos"], "router bottomMainPos=1");
        CheckEqual(35.0, sl2.Steps[0].Args["footW"], "router footW=35");
        CheckEqual(20.0, sl2.Steps[0].Args["footH"], "router footH=20");
        CheckEqual(8.0, sl2.Steps[0].Args["lockSlit"], "router lockSlit=8");
        Check(!sl2.Steps[0].Args.ContainsKey("width") && !sl2.Steps[0].Args.ContainsKey("height"), "router footW/footH did NOT clobber box W/H");

        AiRoutePlan sl3 = router.Route("把盖耳改成30，侧耳45，斜距25，折边34，背脊5，凸A3，凸B60", null);
        Check(sl3.Matched && sl3.Steps[0].ToolName == "dieline_update", "router SLQMF mailer structural params");
        CheckEqual(30.0, sl3.Steps[0].Args["lidEar"], "router lidEar=30");
        CheckEqual(45.0, sl3.Steps[0].Args["sideEar"], "router sideEar=45");
        CheckEqual(25.0, sl3.Steps[0].Args["bevel"], "router bevel=25");
        CheckEqual(34.0, sl3.Steps[0].Args["foldFlap"], "router foldFlap=34");
        CheckEqual(5.0, sl3.Steps[0].Args["gap"], "router gap(背脊)=5");
        CheckEqual(3.0, sl3.Steps[0].Args["tabH"], "router tabH(凸A)=3");
        CheckEqual(60.0, sl3.Steps[0].Args["tabW"], "router tabW(凸B)=60");
        Check(!sl3.Steps[0].Args.ContainsKey("length") && !sl3.Steps[0].Args.ContainsKey("width") && !sl3.Steps[0].Args.ContainsKey("height"), "router mailer params did NOT clobber box L/W/H");

        AiRoutePlan sl4 = router.Route("把盖子位置改成上三，开启底部双插", null);
        Check(sl4.Matched && sl4.Steps[0].ToolName == "dieline_update", "router topPanelPos + bottomDoubleLock");
        CheckEqual(1, sl4.Steps[0].Args["topPanelPos"], "router topPanelPos=1");
        CheckEqual(1, sl4.Steps[0].Args["bottomDoubleLock"], "router bottomDoubleLock=1");

        AiRoutePlan sl5 = router.Route("做一个300×200×60的厂用双壁飞机盒，用350对裱", null);
        Check(sl5.Matched && sl5.Steps[0].ToolName == "dieline_generate", "router 350对裱 preset");
        CheckEqual("N15", sl5.Steps[0].Args["box"], "router 350对裱 box=N15");
        CheckEqual("350对裱", sl5.Steps[0].Args["material"], "router material=350对裱");
        CheckEqual(1.2, sl5.Steps[0].Args["thickness"], "router thickness=1.2");

        AiRoutePlan sl6 = router.Route("隐藏部件名称", null);
        Check(sl6.Matched && sl6.Steps[0].ToolName == "dieline_update" && !(bool)sl6.Steps[0].Args["showPartLabels"], "router hide part labels");

        AiRoutePlan sl7 = router.Route("显示部件名称", null);
        Check(sl7.Matched && sl7.Steps[0].ToolName == "dieline_update" && (bool)sl7.Steps[0].Args["showPartLabels"], "router show part labels");

        // 14. Tubular Lock-Bottom Normal Orientation Logic (135x80x40 -> 80x40 bottom, H=135!)
        AiRoutePlan lo1 = router.Route("帮我生成一个135x80x40的锁底盒", null);
        Check(lo1.Matched && lo1.Steps.Count == 1 && lo1.Steps[0].ToolName == "dieline_generate", "router 135x80x40 lock box matched");
        CheckEqual("HX7", lo1.Steps[0].Args["box"], "router 135x80x40 lock box=HX7");
        CheckEqual(80.0, lo1.Steps[0].Args["length"], "router 135x80x40 lock box normal standing L=80");
        CheckEqual(40.0, lo1.Steps[0].Args["width"], "router 135x80x40 lock box normal standing W=40");
        CheckEqual(135.0, lo1.Steps[0].Args["height"], "router 135x80x40 lock box normal standing H=135");

        AiRoutePlan lo2 = router.Route("做一个135×80×40的横式锁底盒", null);
        Check(lo2.Matched && lo2.Steps[0].ToolName == "dieline_generate", "router 135x80x40 landscape lock box");
        CheckEqual(135.0, lo2.Steps[0].Args["length"], "router landscape L=135");
        CheckEqual(40.0, lo2.Steps[0].Args["width"], "router landscape W=40");
        CheckEqual(80.0, lo2.Steps[0].Args["height"], "router landscape H=80");

        AiRoutePlan lo3 = router.Route("生成一个135x80x40的锁底盒，用135x40做底", null);
        Check(lo3.Matched && lo3.Steps[0].ToolName == "dieline_generate", "router explicit bottom face 135x40");
        CheckEqual(135.0, lo3.Steps[0].Args["length"], "router explicit bottom face L=135");
        CheckEqual(40.0, lo3.Steps[0].Args["width"], "router explicit bottom face W=40");
        CheckEqual(80.0, lo3.Steps[0].Args["height"], "router explicit bottom face H=80");

        AiRoutePlan lo4 = router.Route("生成一个长135宽80高40的锁底盒", null);
        Check(lo4.Matched && lo4.Steps[0].ToolName == "dieline_generate", "router explicit named H=40 honored");
        CheckEqual(135.0, lo4.Steps[0].Args["length"], "router explicit named L=135");
        CheckEqual(80.0, lo4.Steps[0].Args["width"], "router explicit named W=80");
        CheckEqual(40.0, lo4.Steps[0].Args["height"], "router explicit named H=40");

        AiRoutePlan lo5 = router.Route("切回小面做底", null);
        Check(lo5.Matched && lo5.Steps[0].ToolName == "dieline_update", "router orientation update -> dieline_update");
        CheckEqual("standing", lo5.Steps[0].Args["bottomOrientation"], "router orientation update standing");

        AiRoutePlan lo6 = router.Route("换成窄面做底", null);
        Check(lo6.Matched && lo6.Steps[0].ToolName == "dieline_update", "router landscape update -> dieline_update");
        CheckEqual("landscape", lo6.Steps[0].Args["bottomOrientation"], "router orientation update landscape");

        // 15. End-to-end DielineSession orientation & flipBottomLock toggle verification
        Toolbox.Dieline.DielineSession ds = new Toolbox.Dieline.DielineSession(null, null, null, null);
        AiToolResult gRes = ds.ExecuteAiCommand("dieline_generate", new Dictionary<string, object>
        {
            { "box", "HX7" },
            { "length", 135.0 },
            { "width", 80.0 },
            { "height", 40.0 }
        }, null, CancellationToken.None);
        Check(gRes != null && gRes.Success, "session generate HX7 135x80x40 flat succeeded");
        Check(ds.CheckReport != null && ds.CheckReport.Issues.Any(i => i.Code == "FLAT_LOCK_BOTTOM_ORIENTATION"), "session flat 135x80x40 emits FLAT_LOCK_BOTTOM_ORIENTATION warning");

        // Switch via bottomOrientation="standing" -> 80x40 bottom, H=135, zero flat warning!
        AiToolResult uOrient = ds.ExecuteAiCommand("dieline_update", new Dictionary<string, object>
        {
            { "bottomOrientation", "standing" }
        }, null, CancellationToken.None);
        Check(uOrient != null && uOrient.Success, "session update standing orientation succeeded");
        CheckEqual(80.0, ds.Spec.L, "session standing L=80");
        CheckEqual(40.0, ds.Spec.W, "session standing W=40");
        CheckEqual(135.0, ds.Spec.H, "session standing H=135");
        Check(ds.CheckReport != null && !ds.CheckReport.Issues.Any(i => i.Code == "FLAT_LOCK_BOTTOM_ORIENTATION"), "session standing 80x40x135 clears flat warning");

        // Continuous flipBottomLock toggles 0 -> 1 -> 0 cleanly (never stuck at 1!)
        CheckEqual(0, ds.Spec.BottomMainPos, "session initial BottomMainPos=0");
        ds.ExecuteAiCommand("dieline_update", new Dictionary<string, object> { { "bottomMainPos", 1 }, { "flipBottomLock", true } }, null, CancellationToken.None);
        CheckEqual(1, ds.Spec.BottomMainPos, "session flipBottomLock #1 -> 1");
        ds.ExecuteAiCommand("dieline_update", new Dictionary<string, object> { { "bottomMainPos", 1 }, { "flipBottomLock", true } }, null, CancellationToken.None);
        CheckEqual(0, ds.Spec.BottomMainPos, "session flipBottomLock #2 -> 0");

        // Auto-swap L < W on lock bottom instead of failing
        AiToolResult uSwap = ds.ExecuteAiCommand("dieline_generate", new Dictionary<string, object>
        {
            { "box", "HX7" },
            { "length", 40.0 },
            { "width", 80.0 },
            { "height", 135.0 }
        }, null, CancellationToken.None);
        Check(uSwap != null && uSwap.Success && ds.Spec.L == 80.0 && ds.Spec.W == 40.0, "session auto-normalizes L < W to 80x40 on HX7");
    }

    private static void TestMarkdownAndThinkingParser()
    {
        // 1. <think> + reasoning_content extraction
        string clean1, think1;
        AiMarkdownParser.ExtractThinking("<think>先分析盒型 HX1 的纸厚 0.5mm 与水口需求。</think>\n\n## 优化建议\n建议开启 **水口**（`reliefGap=1.2`）。", "", out clean1, out think1);
        Check(think1.Contains("HX1") && think1.Contains("水口需求"), "extract <think> content cleanly");
        Check(!clean1.Contains("<think>") && clean1.StartsWith("## 优化建议"), "strip <think> from clean answer");

        string clean2, think2;
        AiMarkdownParser.ExtractThinking("直接结论：**已开启水口**。", "来自 DeepSeek reasoning_content 的思考过程", out clean2, out think2);
        Check(think2.Contains("reasoning_content"), "capture reasoning_content into thinking");
        Check(clean2.Contains("已开启水口"), "keep clean answer intact");

        // 2. Full Markdown block parsing (Heading, Paragraph, BulletList, OrderedList, Blockquote, CodeBlock, Table, HR)
        string md = "# 一级标题\n\n这是**加粗**、*斜体*、~~删除线~~和`inline_code`的段落。\n\n- 要点一：**水口**避位\n- 要点二：`slotWidth`\n\n1. 第一步\n2. 第二步\n\n> 提示：请先实物折样核对。\n\n```json\n{\"box\":\"N15\",\"reliefGap\":2.5}\n```\n\n| 参数 | 推荐值 |\n| --- | --- |\n| 水口 | 2.5 mm |\n| 锁槽 | 3.0 mm |\n\n---";
        List<AiMarkdownBlock> blocks = AiMarkdownParser.ParseBlocks(md);
        CheckEqual(8, blocks.Count, "markdown parsed all 8 block types");
        CheckEqual(AiMarkdownBlockKind.Heading, blocks[0].Kind, "md block 0 heading");
        CheckEqual(1, blocks[0].HeadingLevel, "md heading level=1");
        CheckEqual(AiMarkdownBlockKind.Paragraph, blocks[1].Kind, "md block 1 paragraph");
        CheckEqual(AiMarkdownBlockKind.BulletList, blocks[2].Kind, "md block 2 bullet list");
        CheckEqual(2, blocks[2].Items.Count, "md bullet count=2");
        CheckEqual(AiMarkdownBlockKind.OrderedList, blocks[3].Kind, "md block 3 ordered list");
        CheckEqual(2, blocks[3].Items.Count, "md ordered count=2");
        CheckEqual(AiMarkdownBlockKind.Blockquote, blocks[4].Kind, "md block 4 blockquote");
        CheckEqual(AiMarkdownBlockKind.CodeBlock, blocks[5].Kind, "md block 5 code block");
        CheckEqual("json", blocks[5].Language, "md code language=json");
        Check(blocks[5].Text.Contains("\"box\":\"N15\""), "md code text preserved");
        CheckEqual(AiMarkdownBlockKind.Table, blocks[6].Kind, "md block 6 table");
        CheckEqual(3, blocks[6].TableRows.Count, "md table has header + 2 rows");
        CheckEqual("水口", blocks[6].TableRows[1][0], "md table cell value");
        CheckEqual(AiMarkdownBlockKind.HorizontalRule, blocks[7].Kind, "md block 7 horizontal rule");

        // 3. Inline parsing strips raw ** and ` markers completely
        List<AiMarkdownInline> inlines = AiMarkdownParser.ParseInlines(blocks[1].Text);
        Check(inlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.Bold && x.Text == "加粗"; }), "md inline bold");
        Check(inlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.Italic && x.Text == "斜体"; }), "md inline italic");
        Check(inlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.Strikethrough && x.Text == "删除线"; }), "md inline strikethrough");
        Check(inlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.Code && x.Text == "inline_code"; }), "md inline code");
        Check(!inlines.Any(delegate(AiMarkdownInline x) { return x.Text.Contains("**") || x.Text.Contains("`"); }), "md inline has ZERO raw ** or ` markers");

        // 4. Phase 2 GFM Table parser regressions (single-dash, alignments, 1-col, full-width pipe, backtick/escaped pipes, <br>, dup separator)
        string mdSingleDash = "| 参数 | 数值 | 说明 |\n|:-|:-:|:-:|\n| `bottomOrientation` | `standing|landscape|flat` | 朝向\\|选型 |\n|---|---|---|\n| 尺寸 | 135*80*40 | 第一行<br>第二行<br/>第三行 |";
        List<AiMarkdownBlock> tBlocks = AiMarkdownParser.ParseBlocks(mdSingleDash);
        CheckEqual(1, tBlocks.Count, "md table single-dash parsed as single Table block");
        AiMarkdownBlock tbl = tBlocks[0];
        CheckEqual(AiMarkdownBlockKind.Table, tbl.Kind, "md table block kind");
        Check(tbl.TableHasHeader, "md table TableHasHeader=true");
        CheckEqual(3, tbl.TableAlignments.Count, "md table parsed 3 column alignments");
        CheckEqual(AiTableAlignment.Left, tbl.TableAlignments[0], "md table align col0 Left");
        CheckEqual(AiTableAlignment.Center, tbl.TableAlignments[1], "md table align col1 Center");
        CheckEqual(AiTableAlignment.Center, tbl.TableAlignments[2], "md table align col2 Center");
        // Header + 2 data rows (duplicate |---|---| MUST be skipped!)
        CheckEqual(3, tbl.TableRows.Count, "md table skipped duplicate separator row (header + 2 body rows)");
        CheckEqual(3, tbl.TableRows[0].Length, "md table header has exact 3 columns (not inflated by inline pipe!)");
        CheckEqual(3, tbl.TableRows[1].Length, "md table body row 1 has exact 3 columns");
        Check(tbl.TableRows[1][1].Contains("standing|landscape|flat"), "md table preserved pipe inside backticks without splitting column");
        Check(tbl.TableRows[1][2].Contains("朝向|选型") && !tbl.TableRows[1][2].Contains("\\|"), "md table unescaped \\| to literal | without splitting column");
        Check(tbl.TableRows[2][2].Contains("\n") && !tbl.TableRows[2][2].Contains("<br"), "md table converted <br>/<br/> to newline");

        // Right alignment + 1-col table + full-width pipe ｜
        string mdRight1Col = "| 金额 |\n|---:|\n| 120 |\n\n｜名称｜推荐｜\n｜---｜---:｜\n｜N19｜防撞｜";
        List<AiMarkdownBlock> tBlocks2 = AiMarkdownParser.ParseBlocks(mdRight1Col);
        CheckEqual(2, tBlocks2.Count, "md parsed 1-col table + full-width pipe table");
        CheckEqual(AiMarkdownBlockKind.Table, tBlocks2[0].Kind, "md 1-col table recognized");
        CheckEqual(AiTableAlignment.Right, tBlocks2[0].TableAlignments[0], "md 1-col right alignment");
        CheckEqual(AiMarkdownBlockKind.Table, tBlocks2[1].Kind, "md full-width ｜ table recognized");
        CheckEqual(AiTableAlignment.Right, tBlocks2[1].TableAlignments[1], "md full-width ｜ right alignment");

        // Streaming partial table & partial inline safety (no raw broken separator leak!)
        string partialTbl = "方案参数如下：\n| 参数 | 数值 |\n| --";
        List<AiMarkdownBlock> stBlocks = AiMarkdownParser.ParseBlocks(partialTbl, true);
        Check(stBlocks.Any(delegate(AiMarkdownBlock b) { return b.Kind == AiMarkdownBlockKind.Table; }), "md streaming partial separator recognized as clean Table");
        Check(!stBlocks.Any(delegate(AiMarkdownBlock b) { return b.Kind == AiMarkdownBlockKind.Paragraph && b.Text.Contains("| --"); }), "md streaming partial separator does NOT leak into Paragraph");

        List<AiMarkdownInline> stInlines = AiMarkdownParser.ParseInlines("正在分析 **立式锁底", true);
        Check(!stInlines.Any(delegate(AiMarkdownInline x) { return x.Text.Contains("**"); }), "md streaming unclosed ** stripped cleanly");
        List<AiMarkdownInline> stInlinesCode = AiMarkdownParser.ParseInlines("参数 `reliefGap", true);
        Check(!stInlinesCode.Any(delegate(AiMarkdownInline x) { return x.Text.Contains("`"); }), "md streaming unclosed ` stripped cleanly");

        // 5. Inline edge cases: 135*80*40, __init__, **`code`**, [label](url), H1-H4, ###中文标题, nested ItemIndentLevels
        List<AiMarkdownInline> dimInlines = AiMarkdownParser.ParseInlines("推荐尺寸 135*80*40 与 __init__ 方法");
        Check(!dimInlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.Italic; }), "md 135*80*40 NOT mangled into italic");
        Check(!dimInlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.Bold; }), "md __init__ NOT mangled into bold");

        List<AiMarkdownInline> bcInlines = AiMarkdownParser.ParseInlines("请调用 **`dieline_autofix`** 查看 [帮助文档](https://example.com/docs)");
        Check(bcInlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.BoldCode && x.Text == "dieline_autofix"; }), "md **`code`** produces BoldCode without raw backticks");
        Check(bcInlines.Any(delegate(AiMarkdownInline x) { return x.Kind == AiMarkdownInlineKind.Link && x.Text == "帮助文档" && x.Url == "https://example.com/docs"; }), "md [label](url) produces Link with Url");

        string mdHier = "###中文标题\n#### 四级标题\n- 一级项\n  - 二级子项\n    - 三级子项\n\n1. 步骤一\n  1. 子步骤";
        List<AiMarkdownBlock> hierBlocks = AiMarkdownParser.ParseBlocks(mdHier);
        Check(hierBlocks.Count >= 4 && hierBlocks[0].Kind == AiMarkdownBlockKind.Heading && hierBlocks[0].HeadingLevel == 3 && hierBlocks[0].Text == "中文标题", "md ###中文标题 parsed as H3");
        Check(hierBlocks[1].Kind == AiMarkdownBlockKind.Heading && hierBlocks[1].HeadingLevel == 4, "md #### parsed as H4");
        Check(hierBlocks[2].Kind == AiMarkdownBlockKind.BulletList && hierBlocks[2].ItemIndentLevels.Count == 3
            && hierBlocks[2].ItemIndentLevels[0] == 0 && hierBlocks[2].ItemIndentLevels[1] == 1 && hierBlocks[2].ItemIndentLevels[2] == 2,
            "md nested bullet ItemIndentLevels = [0, 1, 2]");
        Check(hierBlocks[3].Kind == AiMarkdownBlockKind.OrderedList && hierBlocks[3].ItemIndentLevels.Count == 2
            && hierBlocks[3].ItemIndentLevels[0] == 0 && hierBlocks[3].ItemIndentLevels[1] == 1,
            "md nested ordered ItemIndentLevels = [0, 1]");
    }

    private static IEnumerable<DependencyObject> WalkVisualChildren(DependencyObject root)
    {
        if (root == null) yield break;
        Queue<DependencyObject> q = new Queue<DependencyObject>();
        q.Enqueue(root);
        while (q.Count > 0)
        {
            DependencyObject cur = q.Dequeue();
            yield return cur;
            int cnt = (cur is Visual || cur is System.Windows.Media.Media3D.Visual3D)
                ? VisualTreeHelper.GetChildrenCount(cur)
                : 0;
            if (cnt > 0)
            {
                for (int i = 0; i < cnt; i++)
                    q.Enqueue(VisualTreeHelper.GetChild(cur, i));
            }
            else
            {
                foreach (object child in LogicalTreeHelper.GetChildren(cur))
                {
                    DependencyObject dep = child as DependencyObject;
                    if (dep != null) q.Enqueue(dep);
                }
            }
        }
    }

    private static void TestWpfMarkdownTableAndCodeBlockLayout()
    {
        // Real STA WPF verification using Studio's themed BuildMarkdownContent / BuildMarkdownTable / BuildMarkdownCodeBlock
        string isoCfg = Path.Combine(Path.GetTempPath(), "Toolbox10_MdWpfTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isoCfg);
        string prevCfg = Environment.GetEnvironmentVariable("TOOLBOX_CONFIG_DIR");
        Environment.SetEnvironmentVariable("TOOLBOX_CONFIG_DIR", isoCfg);
        try
        {
            if (Application.Current == null)
                new Application();

            Type studioType = typeof(AiOrchestrator).Assembly.GetType("Studio", true);
            object studio = Activator.CreateInstance(studioType, true);
            System.Reflection.FieldInfo winField = studioType.GetField("win", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Window studioWin = winField != null ? (winField.GetValue(studio) as Window) : null;
            Check(studioWin != null, "WPF Studio window initialized");

            System.Reflection.MethodInfo buildMdMethod = studioType.GetMethod(
                "BuildMarkdownContent",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
                null,
                new Type[] { typeof(string), typeof(bool) },
                null);
            Check(buildMdMethod != null, "WPF Studio.BuildMarkdownContent(string, bool) found");

            string sampleMd =
                "## 参数对比\n\n"
                + "| 参数 | 推荐值 |\n| --- | ---: |\n| 盒型 | `HX7` |\n| 纸厚 | 0.5 mm |\n\n"
                + "| 盒型编号 | 结构名称 | 适用场景 | 推荐纸材 | 朝向与参数 |\n"
                + "| --- | --- | --- | :---: | --- |\n"
                + "| `N19` | 中空护边防撞飞机盒 | 机械键盘 / 3C防摔 | 三层E瓦 1.5mm | `flat` 扁平平放 |\n"
                + "| `HX7` | 下扣底盒（1-2-3互锁） | 精华液瓶 / 五金承重 | 厚卡 / 350对裱 | `standing|landscape` |\n\n"
                + "```json\n{\n  \"box\": \"N19\",\n  \"length\": 366,\n  \"width\": 146,\n  \"height\": 51,\n  \"board\": 1.5\n}\n```";

            FrameworkElement mdRoot = buildMdMethod.Invoke(studio, new object[] { sampleMd, false }) as FrameworkElement;
            Check(mdRoot != null, "WPF BuildMarkdownContent returned non-null FrameworkElement");

            // Host inside a realistic narrow 300 DIP container (matching 340 DIP AI dock minus padding)
            Grid hostBox = new Grid { Width = 300.0 };
            hostBox.Resources = studioWin.Resources;
            hostBox.Children.Add(mdRoot);
            hostBox.Measure(new Size(300.0, 4000.0));
            hostBox.Arrange(new Rect(0, 0, 300.0, hostBox.DesiredSize.Height));
            hostBox.UpdateLayout();

            List<ScrollViewer> tableScrollers = new List<ScrollViewer>();
            TextBox codeTb = null;
            foreach (DependencyObject node in WalkVisualChildren(mdRoot))
            {
                ScrollViewer sv = node as ScrollViewer;
                if (sv != null && sv.Content is Grid)
                    tableScrollers.Add(sv);
                TextBox tb = node as TextBox;
                if (tb != null && tb.IsReadOnly && tb.Text.Contains("\"box\": \"N19\""))
                    codeTb = tb;
            }

            CheckEqual(2, tableScrollers.Count, "WPF rendered both compact 2-col and wide 5-col table ScrollViewers");
            // Compact 2-col table: Fit mode (HorizontalScrollBarVisibility == Disabled)
            CheckEqual(ScrollBarVisibility.Disabled, tableScrollers[0].HorizontalScrollBarVisibility, "WPF compact 2-col table stays in Fit mode without horizontal scrollbar");
            // Wide 5-col table in 300 DIP narrow pane: Scroll mode (HorizontalScrollBarVisibility == Auto) with crisp MinWidth > 300
            Grid wideGrid = tableScrollers[1].Content as Grid;
            CheckEqual(ScrollBarVisibility.Auto, tableScrollers[1].HorizontalScrollBarVisibility, "WPF wide 5-col table in 300 DIP pane enables HorizontalScrollBar Auto");
            Check(wideGrid != null && wideGrid.Width > 300.0 && wideGrid.ColumnDefinitions.Count == 5, "WPF wide 5-col table expands to crisp readable pixel widths > 300 DIP");
            Check(wideGrid.ColumnDefinitions.All(delegate(ColumnDefinition cd) { return cd.Width.Value >= 48.0; }), "WPF every wide-table column has comfortable width >= 48 DIP (no 1-char collapse)");

            // Multi-line 7-line code block MUST render taller than old implicit 32px TextBox Height bug!
            Check(codeTb != null, "WPF rendered read-only multi-line code block TextBox");
            Check(double.IsNaN(codeTb.Height) && codeTb.DesiredSize.Height > 70.0,
                "WPF 7-line code block TextBox is NOT truncated to 32px (actual DesiredSize.Height=" + codeTb.DesiredSize.Height.ToString("0.0") + ")");

            studioWin.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable("TOOLBOX_CONFIG_DIR", prevCfg);
            try { if (Directory.Exists(isoCfg)) Directory.Delete(isoCfg, true); } catch { }
        }
    }

    private static async Task TestOpenAiClientAsync()
    {
        // URL normalization
        CheckEqual("https://api.deepseek.com/v1/chat/completions", OpenAiClient.ResolveChatCompletionsUrl("https://api.deepseek.com"), "url norm deepseek bare");
        CheckEqual("https://api.deepseek.com/v1/chat/completions", OpenAiClient.ResolveChatCompletionsUrl("https://api.deepseek.com/v1/"), "url norm deepseek /v1/");
        CheckEqual("https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", OpenAiClient.ResolveChatCompletionsUrl("https://generativelanguage.googleapis.com/v1beta/openai"), "url norm gemini");
        CheckEqual("http://127.0.0.1:11434/v1/chat/completions", OpenAiClient.ResolveChatCompletionsUrl("http://127.0.0.1:11434/v1"), "url norm ollama");
        CheckEqual("https://api.openai.com/v1/chat/completions", OpenAiClient.ResolveChatCompletionsUrl("https://api.openai.com/v1/chat/completions"), "url norm full endpoint");

        // TestConnectionAsync success & missing key guard & local empty key
        ScriptedHttpHandler connHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"OK\"}}]}");
        });
        OpenAiClient connClient = new OpenAiClient(connHandler, 10, 4);
        AiConnectionTestResult noKey = await connClient.TestConnectionAsync("https://api.openai.com/v1", "", "gpt-4o-mini", CancellationToken.None);
        Check(!noKey.Ok, "remote test connection rejects empty key");

        AiConnectionTestResult localOk = await connClient.TestConnectionAsync("http://127.0.0.1:11434/v1", "", "qwen2.5", CancellationToken.None);
        Check(localOk.Ok && localOk.Message.Contains("连接成功"), "local test connection allows empty key");

        // Multi-turn Function Calling loop
        JavaScriptSerializer js = new JavaScriptSerializer();
        FakeTool queryTool = new FakeTool("fake_query", "Query a value", AiToolSafety.ReadOnly, "test", delegate(Dictionary<string, object> args)
        {
            object v;
            string s = args != null && args.TryGetValue("value", out v) && v != null ? v.ToString() : "";
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["echo"] = s + "_RESULT";
            return AiToolResult.Ok("queried:" + s, data);
        });

        ScriptedHttpHandler loopHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return JsonResp(HttpStatusCode.OK,
                    "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"call_abc\",\"type\":\"function\",\"function\":{\"name\":\"fake_query\",\"arguments\":\"{\\\"value\\\":\\\"MU627\\\"}\"}}]}}]}");
            }
            return JsonResp(HttpStatusCode.OK,
                "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"查询完成，结果是 MU627_RESULT。\"}}]}");
        });

        OpenAiClient loopClient = new OpenAiClient(loopHandler, 10, 6);
        List<Dictionary<string, object>> history = new List<Dictionary<string, object>>();
        Dictionary<string, object> userMsg = new Dictionary<string, object>();
        userMsg["role"] = "user";
        userMsg["content"] = "帮我查 MU627";
        history.Add(userMsg);

        OpenAiLoopResult loopRes = await loopClient.RunToolLoopAsync(
            "https://api.example.com/v1",
            "sk-fake",
            "fake-model",
            history,
            new List<IAiTool> { queryTool },
            delegate(AiToolCall call, CancellationToken ct)
            {
                AiToolResult r = queryTool.Execute(call.Arguments, null, ct);
                AiToolDispatchOutcome d = new AiToolDispatchOutcome();
                d.Executed = true;
                d.Result = r;
                return Task.FromResult(d);
            },
            null,
            CancellationToken.None);

        Check(loopRes.Success, "openai multi-turn loop succeeded");
        CheckEqual(1, loopRes.ToolRoundsExecuted, "openai multi-turn rounds=1");
        CheckEqual(1, queryTool.ExecutionCount, "openai multi-turn tool executed once");
        Check(loopRes.ReplyText.Contains("MU627_RESULT"), "openai multi-turn final reply text");
        CheckEqual(2, loopHandler.CapturedRequests.Count, "openai multi-turn sent 2 HTTP requests");
        Check(loopHandler.CapturedRequests[0].Contains("\"tools\""), "openai round1 included tools");
        Check(loopHandler.CapturedRequests[1].Contains("\"role\":\"tool\"") && loopHandler.CapturedRequests[1].Contains("MU627_RESULT"), "openai round2 sent tool result");

        // Automatic downgrade retry when `tools` rejected
        ScriptedHttpHandler downgradeHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return JsonResp(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"This model does not support tools parameter.\"}}");
            }
            return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"已用纯对话模式回复。\"}}]}");
        });
        OpenAiClient downClient = new OpenAiClient(downgradeHandler, 10, 6);
        List<Dictionary<string, object>> downHistory = new List<Dictionary<string, object>>();
        downHistory.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "你好" } });

        OpenAiLoopResult downRes = await downClient.RunToolLoopAsync(
            "http://127.0.0.1:11434/v1",
            "",
            "legacy-local-model",
            downHistory,
            new List<IAiTool> { queryTool },
            delegate(AiToolCall call, CancellationToken ct) { return Task.FromResult(new AiToolDispatchOutcome()); },
            null,
            CancellationToken.None);

        Check(downRes.Success, "openai downgrade retry succeeded");
        Check(downRes.DowngradedWithoutTools, "openai downgrade flag set");
        CheckEqual(2, downgradeHandler.CapturedRequests.Count, "openai downgrade sent 2 requests");
        Check(downgradeHandler.CapturedRequests[0].Contains("\"tools\""), "openai downgrade req1 had tools");
        Check(!downgradeHandler.CapturedRequests[1].Contains("\"tools\""), "openai downgrade req2 omitted tools");
        Check(downRes.ReplyText.Contains("纯对话模式"), "openai downgrade returned text");

        // Reasoning capture (reasoning_content + <think>) & unrestricted system prompt with live workspace context
        string sysPrompt = OpenAiClient.BuildSystemPrompt(null, null, null, "当前打开：包装刀线 HX1 (120x60x160mm)");
        Check(sysPrompt.Contains("水口") && sysPrompt.Contains("避位"), "system prompt includes accurate factory 水口 domain knowledge");
        Check(sysPrompt.Contains("HX1 (120x60x160mm)"), "system prompt injects live workspace context");

        ScriptedHttpHandler reasonHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            return JsonResp(HttpStatusCode.OK,
                "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"reasoning_content\":\"先检查当前盒子的水口与锁槽参数。\",\"content\":\"<think>补充纸厚评估</think>建议将**水口**设为 `2.5 mm`。\"}}]}");
        });
        OpenAiClient reasonClient = new OpenAiClient(reasonHandler, 10, 8);
        List<Dictionary<string, object>> rHist = new List<Dictionary<string, object>>();
        rHist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "如何设水口？" } });
        OpenAiLoopResult rRes = await reasonClient.RunToolLoopAsync(
            "https://api.reason-test.local/v1", "sk-r", "deepseek-reasoner", rHist, null, null, null, CancellationToken.None);
        Check(rRes.Success, "reasoning model loop succeeded");
        Check(rRes.ThinkingContent.Contains("水口与锁槽") && rRes.ThinkingContent.Contains("补充纸厚评估"), "captured both reasoning_content and <think>");
        Check(!rRes.ReplyText.Contains("<think>") && rRes.ReplyText.Contains("2.5 mm"), "clean answer stripped <think>");

        // Multimodal vision screenshot injection + seamless auto-fallback to text-only when endpoint rejects image_url
        OpenAiClient.ClearCapabilityCaches();
        FakeTool visionTool = new FakeTool("ui_inspect_workspace", "Inspect live UI", AiToolSafety.ReadOnly, "home", delegate(Dictionary<string, object> args)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["summary"] = "当前为包装刀线 HX1";
            d["screenshotBase64"] = "AAAAABBBBBCCCCCDDDDDEEEEEFFFFF";
            d["screenshotMime"] = "image/jpeg";
            return AiToolResult.Ok("已读取界面状态", d);
        });
        ScriptedHttpHandler visionFallbackHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return JsonResp(HttpStatusCode.OK,
                    "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"call_vis_1\",\"type\":\"function\",\"function\":{\"name\":\"ui_inspect_workspace\",\"arguments\":\"{\\\"captureImage\\\":true}\"}}]}}]}");
            }
            if (idx == 1)
            {
                // Verify multimodal image_url was attempted first and tool JSON stripped raw base64
                if (!body.Contains("image_url") || !body.Contains("data:image/jpeg;base64,"))
                    return JsonResp(HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"expected image_url\"}}");
                return JsonResp(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"unknown variant `image_url`, expected a string\"}}");
            }
            // Retry #2 after automatic downgrade to text-only must omit image_url and succeed transparently!
            if (body.Contains("image_url"))
                return JsonResp(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"still contained image_url\"}}");
            return JsonResp(HttpStatusCode.OK,
                "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"已结合界面参数检查完成，当前为 HX1。\"}}]}");
        });
        OpenAiClient visionClient = new OpenAiClient(visionFallbackHandler, 10, 8);
        List<Dictionary<string, object>> vHist = new List<Dictionary<string, object>>();
        vHist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "看看我现在的界面" } });
        OpenAiLoopResult vRes = await visionClient.RunToolLoopAsync(
            "https://api.textonly-test.local/v1",
            "sk-v",
            "text-only-model",
            vHist,
            new List<IAiTool> { visionTool },
            delegate(AiToolCall call, CancellationToken ct)
            {
                AiToolResult r = visionTool.Execute(call.Arguments, null, ct);
                return Task.FromResult(new AiToolDispatchOutcome { Executed = true, Result = r });
            },
            null,
            CancellationToken.None);
        Check(vRes.Success, "vision auto-fallback succeeded transparently with zero user error");
        Check(vRes.DowngradedWithoutVision, "vision auto-fallback flag set");
        CheckEqual(3, visionFallbackHandler.CapturedRequests.Count, "vision fallback executed 3 requests (tool_call -> vision 400 -> text-only 200)");
        Check(vRes.ReplyText.Contains("HX1"), "vision fallback returned final answer");

        // Multi-turn history preservation across consecutive online turns + live workspace context injection
        ScriptedHttpHandler multiTurnHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
                return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"好的，记住了你的项目代号是 BOX-2026。\"}}]}");
            return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"你刚才说的项目代号是 BOX-2026。\"}}]}");
        });
        SettingsStore mtSettings = new SettingsStore();
        mtSettings.BaseUrl = "https://api.multiturn-test.local/v1";
        mtSettings.Model = "chat-model";
        mtSettings.SetApiKey("sk-mt");
        mtSettings.AiAllowWorkspaceVision = true;
        AiOrchestrator mtOrch = new AiOrchestrator(null, mtSettings, null, new OpenAiClient(multiTurnHandler, 10, 8));
        mtOrch.CaptureLiveWorkspaceContext = delegate { return "当前激活工具：包装刀线（N15 300x200x60）"; };

        await mtOrch.SendUserMessageAsync("记住我的项目代号是 BOX-2026", null, CancellationToken.None);
        await mtOrch.SendUserMessageAsync("我刚才说的项目代号是什么？", null, CancellationToken.None);
        CheckEqual(2, multiTurnHandler.CapturedRequests.Count, "multi-turn sent 2 requests");
        Check(multiTurnHandler.CapturedRequests[0].Contains("N15 300x200x60"), "turn 1 injected live workspace context");
        Check(multiTurnHandler.CapturedRequests[1].Contains("BOX-2026") && multiTurnHandler.CapturedRequests[1].Contains("我刚才说的项目代号"), "turn 2 preserved previous multi-turn history");
    }

    private static async Task TestConfirmationGateAndFallbackAsync()
    {
        SettingsStore settings = new SettingsStore();
        settings.ExecutionMode = SettingsStore.ModeConfirmBeforeWrite;

        FakeTool cfgTool = new FakeTool("serial_configure", "Configure serial barcodes", AiToolSafety.AutoRun, "sn", delegate(Dictionary<string, object> args)
        {
            return AiToolResult.Ok("configured");
        });
        FakeTool writeTool = new FakeTool("serial_run_export", "Export serial barcodes", AiToolSafety.ConfirmBeforeWrite, "sn", delegate(Dictionary<string, object> args)
        {
            AiToolResult r = AiToolResult.Ok("exported 100 codes");
            r.OutputFolder = "C:\\out\\sn";
            return r;
        });

        AiOrchestrator orch = new AiOrchestrator(null, settings, new List<IAiTool> { cfgTool, writeTool }, new OpenAiClient());
        AiEngineSource eng1 = await orch.SendUserMessageAsync("生成 100 个 MU627 流水码", null, CancellationToken.None);
        CheckEqual(AiEngineSource.Offline, eng1, "orchestrator used offline without API key");
        CheckEqual(0, writeTool.ExecutionCount, "confirm mode blocked direct execution");
        CheckEqual(1, orch.PendingConfirmations.Count, "confirm mode created 1 pending confirmation");

        string pendingId = orch.PendingConfirmations[0].Id;
        AiToolResult approveRes = await orch.ApproveConfirmationAsync(pendingId, CancellationToken.None);
        Check(approveRes.Success, "approve confirmation executed tool successfully");
        CheckEqual(1, writeTool.ExecutionCount, "approve executed write tool exactly once");
        CheckEqual(0, orch.PendingConfirmations.Count, "no pending confirmation after approve");

        AiToolResult dupRes = await orch.ApproveConfirmationAsync(pendingId, CancellationToken.None);
        Check(!dupRes.Success, "duplicate approve rejected");
        CheckEqual(1, writeTool.ExecutionCount, "duplicate approve did not re-execute tool");

        // Cancel flow
        await orch.SendUserMessageAsync("生成 200 个 MU627 流水码", null, CancellationToken.None);
        CheckEqual(1, orch.PendingConfirmations.Count, "second prompt created pending confirmation");
        string cancelId = orch.PendingConfirmations[0].Id;
        Check(orch.CancelConfirmation(cancelId), "cancel confirmation returned true");
        Check(!orch.CancelConfirmation(cancelId), "duplicate cancel returned false");
        CheckEqual(1, writeTool.ExecutionCount, "cancel did not execute write tool");

        // Auto mode executes directly
        settings.ExecutionMode = SettingsStore.ModeAuto;
        await orch.SendUserMessageAsync("生成 50 个 MU627 流水码", null, CancellationToken.None);
        CheckEqual(2, writeTool.ExecutionCount, "auto mode executed write tool directly");
        CheckEqual(0, orch.PendingConfirmations.Count, "auto mode emitted no pending confirmation");

        // Online failure falls back to Offline
        SettingsStore onlineSettings = new SettingsStore();
        onlineSettings.BaseUrl = "https://api.example.com/v1";
        onlineSettings.Model = "broken-model";
        onlineSettings.SetApiKey("sk-test-fallback");
        FakeTool listTool = new FakeTool("workspace_list_plugins", "List plugins", AiToolSafety.ReadOnly, "home", delegate(Dictionary<string, object> args)
        {
            return AiToolResult.Ok("plugin-list-ok");
        });
        ScriptedHttpHandler failHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            return JsonResp(HttpStatusCode.InternalServerError, "{\"error\":{\"message\":\"server boom\"}}");
        });
        AiOrchestrator fallbackOrch = new AiOrchestrator(null, onlineSettings, new List<IAiTool> { listTool }, new OpenAiClient(failHandler, 10, 4));
        AiEngineSource usedEngine = await fallbackOrch.SendUserMessageAsync("有哪些插件", null, CancellationToken.None);
        CheckEqual(AiEngineSource.Offline, usedEngine, "online failure fell back to offline");
        CheckEqual(1, listTool.ExecutionCount, "fallback executed offline workspace_list_plugins");
        Check(fallbackOrch.Entries.Any(delegate(AiChatEntry e) { return e.CardKind == AiCardKind.ToolTrace && e.Text.Contains("离线"); }), "fallback emitted ToolTrace notice");

        // --- Dieline Orchestrator Flow: Generate -> Continuous Update (bound TaskId) -> Export Confirm Gate ---
        SettingsStore dieSettings = new SettingsStore();
        dieSettings.ExecutionMode = SettingsStore.ModeConfirmBeforeWrite;

        string activeDielineTaskId = "dieline_task_001";
        double curL = 0, curW = 0, curH = 0, curT = 0;
        string curBox = "";

        FakeTool dieGen = new FakeTool("dieline_generate", "Generate dieline", AiToolSafety.AutoRun, "dieline", delegate(Dictionary<string, object> args)
        {
            curBox = args.ContainsKey("box") ? Convert.ToString(args["box"]) : "";
            if (args.ContainsKey("length")) curL = Convert.ToDouble(args["length"]);
            if (args.ContainsKey("width")) curW = Convert.ToDouble(args["width"]);
            if (args.ContainsKey("height")) curH = Convert.ToDouble(args["height"]);
            if (args.ContainsKey("thickness")) curT = Convert.ToDouble(args["thickness"]);
            AiToolResult r = AiToolResult.Ok("已生成 " + curBox + " " + curL + "×" + curW + "×" + curH);
            r.NavigateKey = "dieline";
            r.TargetTaskId = activeDielineTaskId;
            return r;
        });

        FakeTool dieUpd = new FakeTool("dieline_update", "Update active dieline", AiToolSafety.AutoRun, "dieline", delegate(Dictionary<string, object> args)
        {
            if (args.ContainsKey("length")) curL = Convert.ToDouble(args["length"]);
            if (args.ContainsKey("width")) curW = Convert.ToDouble(args["width"]);
            if (args.ContainsKey("height")) curH = Convert.ToDouble(args["height"]);
            if (args.ContainsKey("thickness")) curT = Convert.ToDouble(args["thickness"]);
            AiToolResult r = AiToolResult.Ok("已更新当前盒子为 " + curL + "×" + curW + "×" + curH);
            r.NavigateKey = "dieline";
            r.TargetTaskId = args.ContainsKey("_targetTaskId") ? Convert.ToString(args["_targetTaskId"]) : activeDielineTaskId;
            return r;
        });

        FakeTool dieSearch = new FakeTool("dieline_search_boxes", "Search dieline boxes", AiToolSafety.AutoRun, "dieline", delegate(Dictionary<string, object> args)
        {
            string q = args.ContainsKey("query") ? Convert.ToString(args["query"]) : "";
            AiToolResult r = AiToolResult.Ok("匹配到 9 款" + q);
            r.NavigateKey = "dieline";
            return r;
        });

        FakeTool dieExport = new FakeTool("dieline_export", "Export dieline", AiToolSafety.ConfirmBeforeWrite, "dieline", delegate(Dictionary<string, object> args)
        {
            string fmt = args.ContainsKey("format") ? Convert.ToString(args["format"]) : "all";
            AiToolResult r = AiToolResult.Ok("已导出 " + fmt.ToUpperInvariant());
            r.OutputFolder = "C:\\out\\dieline";
            r.NavigateKey = "dieline";
            r.TargetTaskId = args.ContainsKey("_targetTaskId") ? Convert.ToString(args["_targetTaskId"]) : activeDielineTaskId;
            return r;
        });

        AiOrchestrator dieOrch = new AiOrchestrator(
            null,
            dieSettings,
            new List<IAiTool> { dieGen, dieUpd, dieSearch, dieExport },
            new OpenAiClient());
        dieOrch.ResolveActiveTaskId = delegate(string key)
        {
            return string.Equals(key, "dieline", StringComparison.OrdinalIgnoreCase) ? activeDielineTaskId : null;
        };
        dieOrch.IsTaskOpen = delegate(string tid)
        {
            return string.Equals(tid, activeDielineTaskId, StringComparison.Ordinal);
        };

        // Step A: Generate 飞机盒 300×200×60 (AutoRun, zero confirmation block)
        await dieOrch.SendUserMessageAsync("帮我生成一个长300宽200高60的飞机盒", null, CancellationToken.None);
        CheckEqual(1, dieGen.ExecutionCount, "dieline_generate auto-ran");
        CheckEqual("HX24", curBox, "dieline_generate box=HX24");
        CheckEqual(300.0, curL, "dieline_generate L=300");
        CheckEqual(200.0, curW, "dieline_generate W=200");
        CheckEqual(60.0, curH, "dieline_generate H=60");
        CheckEqual(0, dieOrch.PendingConfirmations.Count, "dieline_generate created no write confirmation");

        // Step B: Continuous modification -> updates L=250 on bound task while preserving W=200, H=60
        await dieOrch.SendUserMessageAsync("把当前盒子的长度修改为250毫米", null, CancellationToken.None);
        CheckEqual(1, dieUpd.ExecutionCount, "dieline_update auto-ran");
        CheckEqual(250.0, curL, "dieline_update updated L=250");
        CheckEqual(200.0, curW, "dieline_update preserved W=200");
        CheckEqual(60.0, curH, "dieline_update preserved H=60");
        Check(dieUpd.LastArgs != null && dieUpd.LastArgs.ContainsKey("_targetTaskId") && Convert.ToString(dieUpd.LastArgs["_targetTaskId"]) == activeDielineTaskId,
            "dieline_update auto-bound active dieline TaskId");

        // Step C: Search boxes ("显示所有飞机盒")
        await dieOrch.SendUserMessageAsync("显示所有飞机盒", null, CancellationToken.None);
        CheckEqual(1, dieSearch.ExecutionCount, "dieline_search_boxes auto-ran");
        CheckEqual("飞机盒", Convert.ToString(dieSearch.LastArgs["query"]), "dieline_search_boxes query=飞机盒");

        // Step D: Export to DXF -> ConfirmBeforeWrite MUST gate execution and bind TaskId!
        await dieOrch.SendUserMessageAsync("把当前刀线导出为DXF", null, CancellationToken.None);
        CheckEqual(0, dieExport.ExecutionCount, "dieline_export blocked pending confirmation");
        CheckEqual(1, dieOrch.PendingConfirmations.Count, "dieline_export created 1 pending confirmation");
        AiPendingConfirmation dieConf = dieOrch.PendingConfirmations[0];
        CheckEqual("dieline_export", dieConf.ToolName, "dieline confirmation tool name");
        CheckEqual("dxf", Convert.ToString(dieConf.ToolArgs["format"]), "dieline confirmation format=dxf");
        CheckEqual(activeDielineTaskId, dieConf.TargetTaskId, "dieline confirmation bound to active TaskId");
        Check(dieConf.WasBoundToExistingTask, "dieline confirmation marked WasBoundToExistingTask");

        // Approve confirmation -> executes once
        AiToolResult dieExpRes = await dieOrch.ApproveConfirmationAsync(dieConf.Id, CancellationToken.None);
        Check(dieExpRes.Success, "dieline_export approved execution succeeded");
        CheckEqual(1, dieExport.ExecutionCount, "dieline_export executed once after approval");
        CheckEqual(0, dieOrch.PendingConfirmations.Count, "dieline_export pending queue cleared");

        // Step E: Online LLM tool-calling loop with dieline_generate
        ScriptedHttpHandler onlineDieHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return JsonResp(HttpStatusCode.OK,
                    "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"call_die_1\",\"type\":\"function\",\"function\":{\"name\":\"dieline_generate\",\"arguments\":\"{\\\"box\\\":\\\"HX39\\\",\\\"length\\\":160,\\\"width\\\":100,\\\"height\\\":40,\\\"thickness\\\":2,\\\"material\\\":\\\"灰板\\\"}\"}}]}}]}");
            }
            return JsonResp(HttpStatusCode.OK,
                "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"已为你生成 160×100×40 的灰板天地盒（HX39）实时预览。\"}}]}");
        });
        SettingsStore onlineDieSettings = new SettingsStore();
        onlineDieSettings.BaseUrl = "https://api.example.com/v1";
        onlineDieSettings.Model = "deepseek-chat";
        onlineDieSettings.SetApiKey("sk-test-dieline");

        AiOrchestrator onlineDieOrch = new AiOrchestrator(
            null,
            onlineDieSettings,
            new List<IAiTool> { dieGen, dieUpd, dieSearch, dieExport },
            new OpenAiClient(onlineDieHandler, 10, 4));
        AiEngineSource onlineDieEng = await onlineDieOrch.SendUserMessageAsync("生成一个天地盒，长160宽100高40，灰板厚度2毫米", null, CancellationToken.None);
        CheckEqual(AiEngineSource.Online, onlineDieEng, "online dieline tool calling used Online engine");
        CheckEqual(2, dieGen.ExecutionCount, "online dieline_generate invoked tool");
        CheckEqual("HX39", curBox, "online dieline_generate set box=HX39");
        CheckEqual(160.0, curL, "online dieline_generate set L=160");
        CheckEqual(2.0, curT, "online dieline_generate set thickness=2");
    }

    private static async Task TestExternalPluginHotPlugAsync(string extDir)
    {
        DummyHost host = new DummyHost { OutDir = extDir };
        PluginManager pm = new PluginManager();
        int loaded = pm.DiscoverExternalDirectory(extDir, host);
        Check(loaded >= 1, "external plugin dir loaded at least 1 valid plugin");

        IToolPlugin ext = pm.Get("test_ext");
        Check(ext != null && ext.Descriptor != null && ext.Descriptor.IsExternal, "TestExt plugin discovered and marked IsExternal");

        IAiTool extTool = pm.FindTool("ext_echo");
        Check(extTool != null, "TestExt AI tool ext_echo discovered");

        bool sawCorruptFail = pm.LoadReports.Any(delegate(PluginLoadReport r) { return !r.Loaded && r.Source != null && r.Source.IndexOf("Corrupt", StringComparison.OrdinalIgnoreCase) >= 0; });
        bool sawThrowingFail = pm.LoadReports.Any(delegate(PluginLoadReport r) { return !r.Loaded && !string.IsNullOrEmpty(r.Error); });
        Check(sawCorruptFail, "corrupt DLL isolated and recorded in LoadReports");
        Check(sawThrowingFail, "throwing DLL isolated and recorded in LoadReports");

        // Verify AiOrchestrator sees and executes external tool
        SettingsStore s = new SettingsStore();
        AiOrchestrator orch = new AiOrchestrator(pm, s, null, new OpenAiClient());
        Check(orch.FindTool("ext_echo") != null, "AiOrchestrator discovers external tool");
        AiToolResult res = extTool.Execute(new Dictionary<string, object> { { "text", "hello-ext" } }, null, CancellationToken.None);
        Check(res.Success && res.Message.Contains("hello-ext"), "external tool executes cleanly");
        await Task.FromResult(0);
    }

    private static void TestSettingsStoreDpapi(string settingsPath)
    {
        if (File.Exists(settingsPath))
            File.Delete(settingsPath);

        string secret = "sk-test-super-secret-987654321";
        SettingsStore store = new SettingsStore(settingsPath);
        store.ApplyPreset("DeepSeek");
        store.SetApiKey(secret);
        store.ExecutionMode = SettingsStore.ModeAuto;
        store.IsDarkTheme = true;
        store.SidebarCollapsed = true;
        store.DefaultOutputRoot = "D:\\ToolboxOut";
        store.PinnedPlugins = new List<string> { "art", "proof" };
        store.AddRecentPrompt("载入校验示例运行", 10);
        store.Save();

        Check(File.Exists(settingsPath), "settings JSON saved to disk");
        string rawJson = File.ReadAllText(settingsPath, Encoding.UTF8);
        Check(!rawJson.Contains(secret), "settings JSON does NOT contain plaintext API key");
        Check(rawJson.Contains("EncryptedApiKey") && store.EncryptedApiKey.Length > 10, "settings JSON contains DPAPI EncryptedApiKey");

        SettingsStore reloaded = SettingsStore.Load(settingsPath);
        CheckEqual(secret, reloaded.GetApiKey(), "DPAPI API key round-trip matches");
        CheckEqual("DeepSeek", reloaded.ProviderPreset, "settings ProviderPreset round-trip");
        CheckEqual(SettingsStore.ModeAuto, reloaded.ExecutionMode, "settings ExecutionMode round-trip");
        CheckEqual(true, reloaded.IsDarkTheme, "settings IsDarkTheme round-trip");
        CheckEqual(true, reloaded.SidebarCollapsed, "settings SidebarCollapsed round-trip");
        CheckEqual("D:\\ToolboxOut", reloaded.DefaultOutputRoot, "settings DefaultOutputRoot round-trip");
        Check(reloaded.PinnedPlugins != null && reloaded.PinnedPlugins.Count == 2 && reloaded.PinnedPlugins[1] == "proof", "settings PinnedPlugins round-trip");
        Check(reloaded.RecentPrompts != null && reloaded.RecentPrompts.Count == 1, "settings RecentPrompts round-trip");

        reloaded.SetApiKey("");
        CheckEqual("", reloaded.EncryptedApiKey, "clearing API key clears EncryptedApiKey");
        Check(!reloaded.HasApiKey(), "HasApiKey false after clear");
    }

    private static HttpResponseMessage SseResp(params string[] dataLines)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < dataLines.Length; i++)
        {
            sb.Append("data: ").Append(dataLines[i]).Append("\n\n");
        }
        HttpResponseMessage msg = new HttpResponseMessage(HttpStatusCode.OK);
        msg.Content = new StringContent(sb.ToString(), Encoding.UTF8, "text/event-stream");
        return msg;
    }

    private static async Task TestSseStreamingAndSixteenStepLoopAsync()
    {
        // 1. DefaultMaxToolRounds raised to 16 & Action-First System Prompt covers new SLQMF variables
        CheckEqual(16, OpenAiClient.DefaultMaxToolRounds, "OpenAiClient.DefaultMaxToolRounds == 16");
        string prompt = OpenAiClient.BuildSystemPrompt(null, null, null, "当前打开：HX7");
        Check(prompt.Contains("先动手执行") && prompt.Contains("16"), "action-first system prompt enforces execute-first and 16 steps");
        Check(prompt.Contains("bottomMainPos") && prompt.Contains("lidEar") && prompt.Contains("bevel") && prompt.Contains("footW") && prompt.Contains("showPartLabels"),
            "system prompt documents SLQMF structural variables");

        // 2. StreamingThinkFilter handles arbitrary 1-char and split-tag chunks without leaking <think>
        StreamingThinkFilter filter = new StreamingThinkFilter();
        StringBuilder fThink = new StringBuilder();
        StringBuilder fContent = new StringBuilder();
        string[] nastyChunks = new string[] { "<", "thi", "nk>", "先查", "HX7", "锁底", "</th", "ink>", "**已完成**", "修改。" };
        for (int i = 0; i < nastyChunks.Length; i++)
        {
            filter.Feed(nastyChunks[i], delegate(string t) { fThink.Append(t); }, delegate(string c) { fContent.Append(c); });
        }
        filter.Flush(delegate(string t) { fThink.Append(t); }, delegate(string c) { fContent.Append(c); });
        CheckEqual("先查HX7锁底", fThink.ToString(), "StreamingThinkFilter extracted split <think> cleanly");
        CheckEqual("**已完成**修改。", fContent.ToString(), "StreamingThinkFilter kept clean answer with zero tag leak");

        // 3. True SSE streaming with incremental reasoning_content + fragmented tool_calls + inline <think> + incremental Markdown
        OpenAiClient.ClearCapabilityCaches();
        int toolCalls = 0;
        string capturedBox = "";
        int capturedBottomPos = -1;
        FakeTool updTool = new FakeTool("dieline_update", "Update dieline", AiToolSafety.AutoRun, "dieline", delegate(Dictionary<string, object> a)
        {
            toolCalls++;
            if (a.ContainsKey("box")) capturedBox = Convert.ToString(a["box"]);
            if (a.ContainsKey("bottomMainPos")) capturedBottomPos = Convert.ToInt32(a["bottomMainPos"]);
            return AiToolResult.Ok("已将 HX7 底部大片切换为下三。");
        });

        ScriptedHttpHandler sseHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return SseResp(
                    "{\"choices\":[{\"delta\":{\"reasoning_content\":\"用户反馈锁底方向不对，\"}}]}",
                    "{\"choices\":[{\"delta\":{\"reasoning_content\":\"立即调 dieline_update 改下三。\"}}]}",
                    "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"call_sse_1\",\"type\":\"function\",\"function\":{\"name\":\"dieline_update\",\"arguments\":\"{\\\"box\\\":\"}}]}}]}",
                    "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"\\\"HX7\\\",\"}}]}}]}",
                    "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"\\\"bottomMainPos\\\":1}\"}}]}}]}",
                    "[DONE]");
            }
            return SseResp(
                "{\"choices\":[{\"delta\":{\"content\":\"<think>核对完成\"}}]}",
                "{\"choices\":[{\"delta\":{\"content\":\"</think>已修正\"}}]}",
                "{\"choices\":[{\"delta\":{\"content\":\"**锁底方向**\"}}]}",
                "{\"choices\":[{\"delta\":{\"content\":\"为下三。\"}}]}",
                "[DONE]");
        });

        List<string> thinkDeltas = new List<string>();
        List<string> contentDeltas = new List<string>();
        OpenAiStreamCallbacks cbs = new OpenAiStreamCallbacks
        {
            OnThinkingDelta = delegate(string d) { thinkDeltas.Add(d); },
            OnContentDelta = delegate(string d) { contentDeltas.Add(d); }
        };

        OpenAiClient sseClient = new OpenAiClient(sseHandler, 10, 16);
        List<Dictionary<string, object>> hist = new List<Dictionary<string, object>>();
        hist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "锁底方向不对，帮我改一下" } });

        OpenAiLoopResult sseRes = await sseClient.RunToolLoopAsync(
            "https://api.sse-test.local/v1",
            "sk-sse",
            "deepseek-reasoner",
            hist,
            new List<IAiTool> { updTool },
            delegate(AiToolCall call, CancellationToken ct)
            {
                AiToolResult r = updTool.Execute(call.Arguments, null, ct);
                return Task.FromResult(new AiToolDispatchOutcome { Executed = true, Result = r });
            },
            cbs,
            null,
            CancellationToken.None);

        Check(sseRes.Success, "SSE streaming tool loop succeeded");
        Check(sseHandler.CapturedRequests[0].Contains("\"stream\":true"), "SSE request sent stream:true");
        CheckEqual(1, toolCalls, "SSE fragmented tool_calls assembled and executed");
        CheckEqual("HX7", capturedBox, "SSE tool arg box=HX7");
        CheckEqual(1, capturedBottomPos, "SSE tool arg bottomMainPos=1");
        Check(thinkDeltas.Count >= 3, "SSE fired incremental OnThinkingDelta callbacks (" + thinkDeltas.Count + ")");
        Check(contentDeltas.Count >= 3, "SSE fired incremental OnContentDelta callbacks (" + contentDeltas.Count + ")");
        Check(sseRes.ThinkingContent.Contains("立即调 dieline_update") && sseRes.ThinkingContent.Contains("核对完成"), "SSE aggregated thinking from reasoning_content and <think>");
        CheckEqual("已修正**锁底方向**为下三。", sseRes.ReplyText, "SSE assembled clean final Markdown answer");

        // 4. Non-SSE application/json proxy compatibility when streaming callbacks are provided
        ScriptedHttpHandler nonSseHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"非流式代理兼容回复\"}}]}");
        });
        List<string> proxyDeltas = new List<string>();
        OpenAiClient proxyClient = new OpenAiClient(nonSseHandler, 10, 16);
        List<Dictionary<string, object>> proxyHist = new List<Dictionary<string, object>>();
        proxyHist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "测试代理" } });
        OpenAiLoopResult proxyRes = await proxyClient.RunToolLoopAsync(
            "https://api.proxy-test.local/v1",
            "sk-p",
            "proxy-model",
            proxyHist,
            null,
            null,
            new OpenAiStreamCallbacks { OnContentDelta = delegate(string d) { proxyDeltas.Add(d); } },
            null,
            CancellationToken.None);
        Check(proxyRes.Success && proxyRes.ReplyText == "非流式代理兼容回复" && proxyDeltas.Count == 1, "non-SSE JSON proxy seamlessly emits content delta and succeeds");

        // 5. 10-round multi-step autonomous loop (> old 8-round cap!) inside AiOrchestrator with live OperationSteps
        int stepCounter = 0;
        FakeTool stepTool = new FakeTool("dieline_update", "Iterative refine", AiToolSafety.AutoRun, "dieline", delegate(Dictionary<string, object> a)
        {
            stepCounter++;
            return AiToolResult.Ok("第 " + stepCounter + " 步微调完成");
        });
        ScriptedHttpHandler tenStepHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx < 10)
            {
                return SseResp(
                    "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"call_s_" + idx + "\",\"type\":\"function\",\"function\":{\"name\":\"dieline_update\",\"arguments\":\"{\\\"length\\\":" + (200 + idx) + "}\"}}]}}]}",
                    "[DONE]");
            }
            return SseResp(
                "{\"choices\":[{\"delta\":{\"content\":\"已完成 10 轮自主排查与迭代优化。\"}}]}",
                "[DONE]");
        });
        SettingsStore tenSettings = new SettingsStore();
        tenSettings.BaseUrl = "https://api.tenstep-test.local/v1";
        tenSettings.Model = "agent-model";
        tenSettings.SetApiKey("sk-ten");
        AiOrchestrator tenOrch = new AiOrchestrator(null, tenSettings, new List<IAiTool> { stepTool }, new OpenAiClient(tenStepHandler, 15, 16));
        int streamingUpdates = 0;
        tenOrch.Updated += delegate(AiTurnUpdate u)
        {
            if (u != null && u.Kind == AiTurnUpdateKind.StreamingUpdated)
                streamingUpdates++;
        };

        AiEngineSource tenEng = await tenOrch.SendUserMessageAsync("帮我连续优化 10 次当前盒子参数", null, CancellationToken.None);
        CheckEqual(AiEngineSource.Online, tenEng, "10-step autonomous loop used Online engine");
        CheckEqual(10, stepCounter, "10-step autonomous loop exceeded old 8-round cap");
        Check(streamingUpdates > 0, "orchestrator emitted live StreamingUpdated events");

        AiChatEntry liveFinal = tenOrch.Entries.LastOrDefault(delegate(AiChatEntry e) { return e.Role == ChatMessageRole.Assistant; });
        Check(liveFinal != null && !liveFinal.IsStreaming && !liveFinal.IsBusy, "live assistant entry finalized cleanly");
        CheckEqual(10, liveFinal.OperationSteps.Count, "live assistant entry recorded all 10 OperationSteps in-place");
        Check(liveFinal.OperationSteps.All(delegate(AiOperationStep s) { return s.IsSuccess && !s.IsRunning; }), "all 10 live OperationSteps marked succeeded");
        Check(liveFinal.Text.Contains("10 轮自主排查"), "live assistant entry holds final answer");
    }

    private static async Task TestAiConversationStoreAndRestoreAsync(string storePath)
    {
        if (File.Exists(storePath))
            File.Delete(storePath);

        AiConversationStore store = new AiConversationStore(storePath);
        CheckEqual(0, store.ListConversations(null).Count, "fresh conversation store starts empty");

        // Build a real multi-turn conversation via AiOrchestrator and export snapshot
        ScriptedHttpHandler convHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return SseResp(
                    "{\"choices\":[{\"delta\":{\"reasoning_content\":\"记住订单编号 ORD-9981\"}}]}",
                    "{\"choices\":[{\"delta\":{\"content\":\"已记住你的订单号 **ORD-9981** 和盒型 HX7。\"}}]}",
                    "[DONE]");
            }
            return SseResp(
                "{\"choices\":[{\"delta\":{\"content\":\"你刚才提到的订单号是 **ORD-9981**。\"}}]}",
                "[DONE]");
        });

        SettingsStore s = new SettingsStore();
        s.BaseUrl = "https://api.history-test.local/v1";
        s.Model = "chat-model";
        s.SetApiKey("sk-hist");

        AiOrchestrator orch1 = new AiOrchestrator(null, s, null, new OpenAiClient(convHandler, 10, 16));
        await orch1.SendUserMessageAsync("记住订单号 ORD-9981，这是 HX7 锁底盒项目", null, CancellationToken.None);

        AiSavedConversation snap = orch1.ExportConversationSnapshot("conv_001", "", "");
        CheckEqual("conv_001", snap.Id, "snapshot id preserved");
        Check(snap.Title.Contains("ORD-9981"), "auto-title generated from first user prompt");
        CheckEqual(2, snap.Turns.Count, "snapshot captured user + assistant turns");
        Check(snap.Turns[1].ThinkingContent.Contains("ORD-9981"), "snapshot preserved thinking content");
        Check(snap.Turns[1].ReplyMarkdown.Contains("ORD-9981"), "snapshot preserved reply markdown");
        Check(snap.ApiHistory.Count >= 2, "snapshot preserved clean user/assistant ApiHistory");

        store.SaveConversation(snap, true);
        Check(File.Exists(storePath), "conversation store written atomically to disk");

        // Reload brand-new store instance from disk (simulating app restart!)
        AiConversationStore reloadedStore = new AiConversationStore(storePath);
        AiSavedConversation loaded = reloadedStore.GetMostRecentNonEmpty();
        Check(loaded != null && loaded.Id == "conv_001", "reloaded store restored last active conversation");
        CheckEqual(1, reloadedStore.ListConversations("HX7").Count, "history search matches prompt/reply text");
        CheckEqual(0, reloadedStore.ListConversations("不存在的关键词XYZ").Count, "history search filters non-matching query");
        Check(!string.IsNullOrWhiteSpace(loaded.FormatRelativeTime()), "FormatRelativeTime returns display string");

        // Restore into a fresh AiOrchestrator and verify continuing the conversation preserves LLM memory!
        AiOrchestrator orch2 = new AiOrchestrator(null, s, null, new OpenAiClient(convHandler, 10, 16));
        bool sawRestoredEvent = false;
        orch2.Updated += delegate(AiTurnUpdate u)
        {
            if (u != null && u.Kind == AiTurnUpdateKind.ConversationRestored) sawRestoredEvent = true;
        };
        orch2.RestoreConversationSnapshot(loaded);
        Check(sawRestoredEvent, "RestoreConversationSnapshot raised ConversationRestored event");
        CheckEqual(2, orch2.Entries.Count, "restored orchestrator has 2 visible entries");
        Check(orch2.Entries[1].ThinkingContent.Contains("ORD-9981"), "restored assistant entry kept thinking content");

        // Continue restored chat -> outbound HTTP request MUST contain ORD-9981 from restored ApiHistory!
        await orch2.SendUserMessageAsync("我刚才的订单号是多少？", null, CancellationToken.None);
        CheckEqual(2, convHandler.CapturedRequests.Count, "continued restored conversation sent follow-up request");
        Check(convHandler.CapturedRequests[1].Contains("ORD-9981"), "continued restored conversation preserved full multi-turn ApiHistory");

        // Delete conversation
        Check(reloadedStore.DeleteConversation("conv_001"), "DeleteConversation removed saved chat");
        CheckEqual(0, reloadedStore.ListConversations(null).Count, "store empty after deleting only chat");

        // Max 60 conversation cap enforcement
        for (int i = 0; i < 65; i++)
        {
            AiSavedConversation c = new AiSavedConversation
            {
                Id = "cap_" + i.ToString("D3"),
                Title = "对话 " + i
            };
            c.Turns.Add(new AiSavedTurn { Role = "user", UserText = "消息 " + i });
            reloadedStore.SaveConversation(c, true);
        }
        List<AiSavedConversation> capped = new AiConversationStore(storePath).ListConversations(null);
        CheckEqual(AiConversationStore.MaxConversations, capped.Count, "store enforces MaxConversations (60) cap across disk reload");
    }

    private static IAiTool FindToolByName(IList<IAiTool> tools, string name)
    {
        for (int i = 0; i < tools.Count; i++)
        {
            if (string.Equals(tools[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return tools[i];
        }
        return null;
    }

    private static double ReadDoubleField(Dictionary<string, object> data, string key)
    {
        if (data == null || !data.ContainsKey(key) || data[key] == null)
            return double.NaN;
        return Convert.ToDouble(data[key]);
    }

    private static async Task TestPackagingBenchmarkEvalAsync(string workDir)
    {
        OfflineIntentRouter router = new OfflineIntentRouter();

        // Real DielineToolPlugin exposes all 7 canonical tools
        DummyHost host = new DummyHost { OutDir = Path.Combine(workDir, "eval_out") };
        DielineToolPlugin diePlugin = new DielineToolPlugin();
        diePlugin.Initialize(host);
        List<IAiTool> realTools = new List<IAiTool>(diePlugin.GetAiTools());
        CheckEqual(7, realTools.Count, "DielineToolPlugin exposes all 7 canonical tools");
        IAiTool tGen = FindToolByName(realTools, "dieline_generate");
        IAiTool tUpd = FindToolByName(realTools, "dieline_update");
        IAiTool tInsp = FindToolByName(realTools, "dieline_inspect");
        IAiTool tRec = FindToolByName(realTools, "dieline_recommend");
        IAiTool tFix = FindToolByName(realTools, "dieline_autofix");
        IAiTool tSearch = FindToolByName(realTools, "dieline_search_boxes");
        IAiTool tExp = FindToolByName(realTools, "dieline_export");
        Check(tGen != null && tUpd != null && tInsp != null && tRec != null && tFix != null && tSearch != null && tExp != null,
            "All 7 canonical tool names registered (generate/update/inspect/recommend/autofix/search/export)");

        // === Group A: Colloquial & Unit/Format Parsing (EVAL-01 .. EVAL-05) ===
        // EVAL-01: 公分 units
        AiRoutePlan e01 = router.Route("帮我做个20公分长、15公分宽、8公分高的飞机盒", null);
        Check(e01.Matched && e01.Steps.Count == 1 && e01.Steps[0].ToolName == "dieline_generate", "EVAL-01 route generate");
        CheckEqual("HX24", e01.Steps[0].Args["box"], "EVAL-01 box=HX24");
        CheckEqual(200.0, e01.Steps[0].Args["length"], "EVAL-01 20公分 -> L=200");
        CheckEqual(150.0, e01.Steps[0].Args["width"], "EVAL-01 15公分 -> W=150");
        CheckEqual(80.0, e01.Steps[0].Args["height"], "EVAL-01 8公分 -> H=80");

        // EVAL-02: per-token mixed units (trailing axis inherits cm!) + window-strip & lid-height non-clobber
        AiRoutePlan e02 = router.Route("做一个20cm×15cm×8的飞机盒", null);
        Check(e02.Matched && e02.Steps[0].ToolName == "dieline_generate", "EVAL-02 route generate");
        CheckEqual(200.0, e02.Steps[0].Args["length"], "EVAL-02 20cm -> L=200");
        CheckEqual(150.0, e02.Steps[0].Args["width"], "EVAL-02 15cm -> W=150");
        CheckEqual(80.0, e02.Steps[0].Args["height"], "EVAL-02 trailing 8 inherits cm -> H=80");

        AiRoutePlan e02b = router.Route("做一个20cm×15cm×80mm的双插盒", null);
        Check(e02b.Matched && e02b.Steps[0].ToolName == "dieline_generate", "EVAL-02b mixed cm+mm route");
        double[] e02bDims = new double[]
        {
            Convert.ToDouble(e02b.Steps[0].Args["length"]),
            Convert.ToDouble(e02b.Steps[0].Args["width"]),
            Convert.ToDouble(e02b.Steps[0].Args["height"])
        };
        Array.Sort(e02bDims);
        Check(Math.Abs(e02bDims[0] - 80.0) < 0.01 && Math.Abs(e02bDims[1] - 150.0) < 0.01 && Math.Abs(e02bDims[2] - 200.0) < 0.01,
            "EVAL-02b mixed 20cm×15cm×80mm parsed as {80,150,200} mm");

        AiRoutePlan e02WinStrip = router.Route("做一个带开窗的200x120x80飞机盒", null);
        Check(e02WinStrip.Matched && e02WinStrip.Steps[0].Args.ContainsKey("length")
            && Convert.ToDouble(e02WinStrip.Steps[0].Args["length"]) == 200.0
            && Convert.ToDouble(e02WinStrip.Steps[0].Args["width"]) == 120.0
            && Convert.ToDouble(e02WinStrip.Steps[0].Args["height"]) == 80.0
            && !e02WinStrip.Steps[0].Args.ContainsKey("winW"),
            "EVAL-02c window prefix did NOT wipe 200x120x80 dims or falsely copy them into winW");

        AiRoutePlan e02Lid = router.Route("做一个160x100x50的天地盒，上盖高度35", null);
        Check(e02Lid.Matched && Convert.ToDouble(e02Lid.Steps[0].Args["height"]) == 50.0
            && Convert.ToDouble(e02Lid.Steps[0].Args["lid"]) == 35.0,
            "EVAL-02d 上盖高度35 sets lid=35 without clobbering box H=50");

        // EVAL-03: 厚50 means box H=50, NOT paper thickness=50!
        AiRoutePlan e03 = router.Route("长220宽140厚50的快递盒，用E瓦", null);
        Check(e03.Matched && e03.Steps[0].ToolName == "dieline_generate", "EVAL-03 route generate");
        CheckEqual(220.0, e03.Steps[0].Args["length"], "EVAL-03 L=220");
        CheckEqual(140.0, e03.Steps[0].Args["width"], "EVAL-03 W=140");
        CheckEqual(50.0, e03.Steps[0].Args["height"], "EVAL-03 厚50 -> H=50");
        CheckEqual(1.5, e03.Steps[0].Args["thickness"], "EVAL-03 E瓦 -> thickness=1.5 (not 50!)");

        // EVAL-04: space-separated triple + N15 + reverseCrease
        AiRoutePlan e04 = router.Route("搞个 300 200 60 的双壁飞机盒，带反压线", null);
        Check(e04.Matched && e04.Steps[0].ToolName == "dieline_generate", "EVAL-04 route generate");
        CheckEqual("N15", e04.Steps[0].Args["box"], "EVAL-04 box=N15");
        CheckEqual(300.0, e04.Steps[0].Args["length"], "EVAL-04 space-sep L=300");
        CheckEqual(200.0, e04.Steps[0].Args["width"], "EVAL-04 space-sep W=200");
        CheckEqual(60.0, e04.Steps[0].Args["height"], "EVAL-04 space-sep H=60");
        CheckEqual(true, e04.Steps[0].Args["enableReverseCrease"], "EVAL-04 enableReverseCrease=true");

        // EVAL-05: tiny lipstick box 25x25x90 白卡 executes cleanly with auto-adapted geometry
        AiRoutePlan e05 = router.Route("做一个口红盒 25x25x90 白卡", null);
        Check(e05.Matched && e05.Steps[0].ToolName == "dieline_generate", "EVAL-05 lipstick route");
        AiToolResult e05Res = tGen.Execute(e05.Steps[0].Args, null, CancellationToken.None);
        Check(e05Res != null && e05Res.Success, "EVAL-05 tiny lipstick box 25x25x90 auto-adapts & builds cleanly: " + (e05Res != null ? e05Res.Message : "null"));
        Check(Math.Abs(ReadDoubleField(e05Res.Data, "thickness") - 0.35) < 0.01, "EVAL-05 lipstick Board=0.35");

        // === Group B: Product & Scenario Box Recommendation (EVAL-06 .. EVAL-10) ===
        // EVAL-06: mechanical keyboard anti-crush -> recommends/selects N19
        AiRoutePlan e06 = router.Route("我要装一把机械键盘（360×140×45），怕快递摔坏，推荐什么盒型", null);
        Check(e06.Matched && e06.Steps.Count >= 1, "EVAL-06 keyboard prompt matched");
        IAiTool e06Tool = FindToolByName(realTools, e06.Steps[0].ToolName);
        Check(e06Tool != null, "EVAL-06 mapped to valid tool: " + e06.Steps[0].ToolName);
        AiToolResult e06Res = e06Tool.Execute(e06.Steps[0].Args, null, CancellationToken.None);
        Check(e06Res != null && e06Res.Success, "EVAL-06 execution succeeded");
        string e06Top = e06Res.Data.ContainsKey("topBoxCode") ? Convert.ToString(e06Res.Data["topBoxCode"]) : Convert.ToString(e06Res.Data["boxCode"]);
        CheckEqual("N19", e06Top, "EVAL-06 mechanical keyboard anti-crush picks N19");

        // EVAL-07: 2kg hardware, NOT tuck box -> heavy-duty non-tuck box
        AiRoutePlan e07 = router.Route("装2公斤重的五金配件，不要普通双插盒，要承重好不易塌底", null);
        Check(e07.Matched && e07.Steps.Count >= 1, "EVAL-07 heavy hardware matched");
        IAiTool e07Tool = FindToolByName(realTools, e07.Steps[0].ToolName);
        AiToolResult e07Res = e07Tool.Execute(e07.Steps[0].Args, null, CancellationToken.None);
        Check(e07Res != null && e07Res.Success, "EVAL-07 execution succeeded");
        string e07Code = e07Res.Data.ContainsKey("topBoxCode") ? Convert.ToString(e07Res.Data["topBoxCode"]) : Convert.ToString(e07Res.Data["boxCode"]);
        DielineDesign e07Design = DielineCatalog.TryGetByCode(e07Code);
        Check(e07Design != null && !e07Design.Profile.IsTuckBox && e07Design.Profile.LoadRating >= 3,
            "EVAL-07 rejects tuck box and picks heavy-duty box (got " + e07Code + ")");

        // EVAL-08: 30ml serum glass bottle 35x35x110 standing carton
        AiRoutePlan e08 = router.Route("装一瓶30ml精华液玻璃瓶，35×35×110，想要立着放的彩盒", null);
        Check(e08.Matched && e08.Steps.Count >= 1, "EVAL-08 serum bottle matched");
        AiToolResult e08Res = FindToolByName(realTools, e08.Steps[0].ToolName).Execute(e08.Steps[0].Args, null, CancellationToken.None);
        Check(e08Res != null && e08Res.Success, "EVAL-08 execution succeeded");
        string e08Code = e08Res.Data.ContainsKey("topBoxCode") ? Convert.ToString(e08Res.Data["topBoxCode"]) : Convert.ToString(e08Res.Data["boxCode"]);
        DielineDesign e08Design = DielineCatalog.TryGetByCode(e08Code);
        Check(e08Design != null && e08Design.IsTubularCarton, "EVAL-08 picks tubular standing carton (got " + e08Code + ")");
        if (e08Res.Data.ContainsKey("height"))
            Check(ReadDoubleField(e08Res.Data, "height") >= 110.0, "EVAL-08 standing H >= 110");

        // EVAL-09: easy-tear & returnable e-commerce mailer -> N22 or N01
        AiRoutePlan e09 = router.Route("做一个电商发货用的快递盒，希望客户收到好拆、退货还能二次封箱，280×180×70", null);
        Check(e09.Matched && e09.Steps.Count >= 1, "EVAL-09 return mailer matched");
        string e09Box = e09.Steps[0].Args.ContainsKey("box") ? Convert.ToString(e09.Steps[0].Args["box"]) : "";
        Check(e09Box == "N22" || e09Box == "N01", "EVAL-09 easy-tear returnable mailer -> N22/N01 (got " + e09Box + ")");

        // EVAL-10: retail hanging + visible product -> hanger box + window
        AiRoutePlan e10 = router.Route("商超货架挂起来卖的数码数据线包装，前面要能看到产品，推荐盒型", null);
        Check(e10.Matched && e10.Steps.Count >= 1, "EVAL-10 retail hanging+window matched");
        AiToolResult e10Res = FindToolByName(realTools, e10.Steps[0].ToolName).Execute(e10.Steps[0].Args, null, CancellationToken.None);
        Check(e10Res != null && e10Res.Success, "EVAL-10 execution succeeded");
        string e10Code = e10Res.Data.ContainsKey("topBoxCode") ? Convert.ToString(e10Res.Data["topBoxCode"]) : Convert.ToString(e10Res.Data["boxCode"]);
        DielineDesign e10Design = DielineCatalog.TryGetByCode(e10Code);
        Check(e10Design != null && e10Design.Profile.HasHanger && e10Design.SupportsWindow,
            "EVAL-10 picks retail hanger supporting window (got " + e10Code + ")");

        // === Group C: Inner/Outer Sizing & Product Clearance (EVAL-11 .. EVAL-13) ===
        // EVAL-11: 内径 -> basis=1 & effectiveInner/Outer envelope
        AiRoutePlan e11 = router.Route("内径长200宽120高50的三层E瓦飞机盒", null);
        Check(e11.Matched && e11.Steps[0].ToolName == "dieline_generate", "EVAL-11 inner dims route");
        CheckEqual(1, e11.Steps[0].Args["basis"], "EVAL-11 basis=1 (内尺寸)");
        AiToolResult e11Res = tGen.Execute(e11.Steps[0].Args, null, CancellationToken.None);
        Check(e11Res != null && e11Res.Success, "EVAL-11 generate succeeded");
        Check(Math.Abs(ReadDoubleField(e11Res.Data, "effectiveInnerL") - 200.0) < 0.01
            && Math.Abs(ReadDoubleField(e11Res.Data, "effectiveOuterL") - 203.0) < 0.01,
            "EVAL-11 effectiveInnerL=200 & effectiveOuterL=203 returned in snapshot");

        // EVAL-12: 外径 -> basis=2
        AiRoutePlan e12 = router.Route("外径不能超过300×200×80的灰板天地盒", null);
        Check(e12.Matched && e12.Steps[0].ToolName == "dieline_generate", "EVAL-12 outer dims route");
        CheckEqual("HX39", e12.Steps[0].Args["box"], "EVAL-12 box=HX39");
        CheckEqual(2, e12.Steps[0].Args["basis"], "EVAL-12 basis=2 (外尺寸)");
        AiToolResult e12Res = tGen.Execute(e12.Steps[0].Args, null, CancellationToken.None);
        Check(e12Res != null && e12Res.Success && Math.Abs(ReadDoubleField(e12Res.Data, "effectiveOuterL") - 300.0) < 0.01
            && ReadDoubleField(e12Res.Data, "effectiveInnerL") < 300.0,
            "EVAL-12 outer=300 & inner < 300 returned in snapshot");

        // EVAL-13: product 100x60x40 + 2mm clearance each side -> basis=1, 104x64x44
        AiRoutePlan e13 = router.Route("里面装的东西是100×60×40，每边留2毫米海绵余量，做个天地盖", null);
        Check(e13.Matched && e13.Steps[0].ToolName == "dieline_generate", "EVAL-13 product clearance route");
        CheckEqual("HX39", e13.Steps[0].Args["box"], "EVAL-13 box=HX39");
        AiToolResult e13Res = tGen.Execute(e13.Steps[0].Args, null, CancellationToken.None);
        Check(e13Res != null && e13Res.Success, "EVAL-13 product clearance execute succeeded");
        CheckEqual(1, Convert.ToInt32(e13Res.Data["basis"]), "EVAL-13 basis=1 (内尺寸)");
        Check(Math.Abs(ReadDoubleField(e13Res.Data, "effectiveInnerL") - 104.0) < 0.01
            && Math.Abs(ReadDoubleField(e13Res.Data, "effectiveInnerW") - 64.0) < 0.01
            && Math.Abs(ReadDoubleField(e13Res.Data, "effectiveInnerH") - 44.0) < 0.01,
            "EVAL-13 inner dims = 104x64x44 (product + 2*2mm)");

        // === Group D: Negations & Contrastive Corrections (EVAL-14 .. EVAL-16) ===
        // EVAL-14: 不要双插盒，换成扣底盒 -> HX7 update keeping dims!
        AiRoutePlan e14 = router.Route("不要双插盒，换成扣底盒", null);
        Check(e14.Matched && e14.Steps[0].ToolName == "dieline_update", "EVAL-14 negated switch -> dieline_update");
        CheckEqual("HX7", e14.Steps[0].Args["box"], "EVAL-14 ignores negated 双插盒 and picks HX7");
        CheckEqual(true, e14.Steps[0].Args["keepDimensions"], "EVAL-14 keepDimensions=true");

        // EVAL-15: 保留水口，但关闭反压线，去掉开窗
        AiRoutePlan e15 = router.Route("保留水口，但关闭反压线，去掉开窗", null);
        Check(e15.Matched && e15.Steps[0].ToolName == "dieline_update", "EVAL-15 craft polarity route");
        CheckEqual(true, e15.Steps[0].Args["enableRelief"], "EVAL-15 enableRelief=true");
        CheckEqual(false, e15.Steps[0].Args["enableReverseCrease"], "EVAL-15 enableReverseCrease=false");
        CheckEqual(false, e15.Steps[0].Args["window"], "EVAL-15 window=false");

        // EVAL-16: 别用大面做底，改回小面立式锁底，也不要底部双插
        AiRoutePlan e16 = router.Route("别用大面做底，改回小面立式锁底，也不要底部双插", null);
        Check(e16.Matched && e16.Steps[0].ToolName == "dieline_update", "EVAL-16 negated flat orient route");
        CheckEqual("standing", e16.Steps[0].Args["bottomOrientation"], "EVAL-16 bottomOrientation=standing");
        CheckEqual(2, e16.Steps[0].Args["bottomDoubleLock"], "EVAL-16 bottomDoubleLock=2 (否)");

        // === Group E: Relative & Qualitative Edits (EVAL-17 .. EVAL-20) ===
        // Seed real session with N15 300x200x60, Board=1.5, ReliefGap=2.0
        AiToolResult seedRes = tGen.Execute(new Dictionary<string, object>
        {
            { "box", "N15" }, { "length", 300.0 }, { "width", 200.0 }, { "height", 60.0 },
            { "thickness", 1.5 }, { "reliefGap", 2.0 }
        }, null, CancellationToken.None);
        Check(seedRes != null && seedRes.Success, "Group E seed N15 300x200x60");

        // EVAL-17: 加高20 -> H: 60 -> 80
        AiRoutePlan e17 = router.Route("高度加20毫米", null, seedRes.Data);
        Check(e17.Matched && e17.Steps[0].ToolName == "dieline_update", "EVAL-17 relative height route");
        AiToolResult e17Res = tUpd.Execute(e17.Steps[0].Args, null, CancellationToken.None);
        Check(e17Res != null && e17Res.Success
            && Math.Abs(ReadDoubleField(e17Res.Data, "length") - 300.0) < 0.01
            && Math.Abs(ReadDoubleField(e17Res.Data, "width") - 200.0) < 0.01
            && Math.Abs(ReadDoubleField(e17Res.Data, "height") - 80.0) < 0.01,
            "EVAL-17 高度加20毫米 -> 300x200x80");

        // EVAL-18: 长度缩短30，宽度加宽15 -> 270x215x80
        AiRoutePlan e18 = router.Route("长度缩短30，宽度加宽15", null, e17Res.Data);
        Check(e18.Matched && e18.Steps[0].ToolName == "dieline_update", "EVAL-18 relative L/W route");
        AiToolResult e18Res = tUpd.Execute(e18.Steps[0].Args, null, CancellationToken.None);
        Check(e18Res != null && e18Res.Success
            && Math.Abs(ReadDoubleField(e18Res.Data, "length") - 270.0) < 0.01
            && Math.Abs(ReadDoubleField(e18Res.Data, "width") - 215.0) < 0.01
            && Math.Abs(ReadDoubleField(e18Res.Data, "height") - 80.0) < 0.01,
            "EVAL-18 长度缩短30宽度加宽15 -> 270x215x80");

        // EVAL-19: 纸板换厚一点 + 水口加大1毫米 + 锁底改紧一点
        AiRoutePlan e19a = router.Route("纸板换厚一点，水口加大1毫米", null, e18Res.Data);
        Check(e19a.Matched && e19a.Steps[0].ToolName == "dieline_update", "EVAL-19a relative board+relief route");
        AiToolResult e19aRes = tUpd.Execute(e19a.Steps[0].Args, null, CancellationToken.None);
        Check(e19aRes != null && e19aRes.Success
            && ReadDoubleField(e19aRes.Data, "thickness") > 1.5
            && Math.Abs(ReadDoubleField(e19aRes.Data, "effectiveReliefGap") - 3.0) < 0.01,
            "EVAL-19a board stepped up (>1.5mm) and reliefGap 2.0 -> 3.0mm");

        AiRoutePlan e19b = router.Route("锁底改紧一点", null);
        Check(e19b.Matched && e19b.Steps[0].ToolName == "dieline_update"
            && e19b.Steps[0].Args.ContainsKey("lockTightness")
            && Convert.ToString(e19b.Steps[0].Args["lockTightness"]) == "tighter",
            "EVAL-19b 锁底改紧一点 -> lockTightness=tighter");

        // EVAL-20: 整体放大10% (200x150x80 -> 220x165x88)
        AiToolResult e20Seed = tGen.Execute(new Dictionary<string, object>
        {
            { "box", "HX24" }, { "length", 200.0 }, { "width", 150.0 }, { "height", 80.0 }
        }, null, CancellationToken.None);
        AiRoutePlan e20 = router.Route("整体放大10%", null, e20Seed.Data);
        Check(e20.Matched && e20.Steps[0].ToolName == "dieline_update", "EVAL-20 scale 10% route");
        AiToolResult e20Res = tUpd.Execute(e20.Steps[0].Args, null, CancellationToken.None);
        Check(e20Res != null && e20Res.Success
            && Math.Abs(ReadDoubleField(e20Res.Data, "length") - 220.0) < 0.01
            && Math.Abs(ReadDoubleField(e20Res.Data, "width") - 165.0) < 0.01
            && Math.Abs(ReadDoubleField(e20Res.Data, "height") - 88.0) < 0.01,
            "EVAL-20 整体放大10% -> 220x165x88");

        // === Group F: Multi-Turn Real Orchestrator + DielineToolPlugin Chains (EVAL-21 .. EVAL-23) ===
        // EVAL-21: 5-turn real offline chain + compound update+export DXF confirm gate
        SettingsStore chainSettings = new SettingsStore();
        chainSettings.ExecutionMode = SettingsStore.ModeConfirmBeforeWrite;
        DummyHost chainHost = new DummyHost { OutDir = Path.Combine(workDir, "eval21_out") };
        DielineToolPlugin chainPlugin = new DielineToolPlugin();
        chainPlugin.Initialize(chainHost);
        List<IAiTool> chainTools = new List<IAiTool>(chainPlugin.GetAiTools());
        AiOrchestrator chainOrch = new AiOrchestrator(null, chainSettings, chainTools, new OpenAiClient());

        await chainOrch.SendUserMessageAsync("帮我生成一个长300宽200高60的双壁飞机盒", null, CancellationToken.None);
        await chainOrch.SendUserMessageAsync("加高20，换三层B瓦", null, CancellationToken.None);
        await chainOrch.SendUserMessageAsync("开启反压线，加一个100×60的开窗", null, CancellationToken.None);
        IAiTool chainUpd = FindToolByName(chainTools, "dieline_update");
        IAiTool chainInsp = FindToolByName(chainTools, "dieline_inspect");
        AiToolResult shiftWin = chainUpd.Execute(new Dictionary<string, object> { { "offsetX", 10.0 } }, null, CancellationToken.None);
        Check(shiftWin != null && shiftWin.Success, "EVAL-21 turn 4 window offsetX=10 succeeded");

        // Turn 5: compound "update L=280 + export DXF" -> updates L=280 AND gates DXF export!
        await chainOrch.SendUserMessageAsync("把当前盒子长度改280并导出DXF", null, CancellationToken.None);
        AiToolResult cInsp = chainInsp.Execute(new Dictionary<string, object>(), null, CancellationToken.None);
        Check(cInsp != null && cInsp.Success
            && Convert.ToString(cInsp.Data["boxCode"]) == "N15"
            && Math.Abs(ReadDoubleField(cInsp.Data, "length") - 280.0) < 0.01
            && Math.Abs(ReadDoubleField(cInsp.Data, "width") - 200.0) < 0.01
            && Math.Abs(ReadDoubleField(cInsp.Data, "height") - 80.0) < 0.01
            && Math.Abs(ReadDoubleField(cInsp.Data, "thickness") - 2.0) < 0.01
            && Convert.ToBoolean(cInsp.Data["enableReverseCrease"]),
            "EVAL-21 5-turn chain preserved N15 280x200x80 Board=2.0 ReverseCrease=true");
        CheckEqual(1, chainOrch.PendingConfirmations.Count, "EVAL-21 compound update+export queued DXF confirmation");
        CheckEqual("dieline_export", chainOrch.PendingConfirmations[0].ToolName, "EVAL-21 confirmation is dieline_export");
        AiToolResult expApproved = await chainOrch.ApproveConfirmationAsync(chainOrch.PendingConfirmations[0].Id, CancellationToken.None);
        Check(expApproved != null && expApproved.Success && !string.IsNullOrEmpty(expApproved.OutputFolder) && Directory.Exists(expApproved.OutputFolder),
            "EVAL-21 approved DXF export wrote real files to disk");

        // EVAL-22: Box switch HX24 300x200x60 E瓦 -> HX7 keeping dims, valid geometry & FLAT_LOCK_BOTTOM_ORIENTATION warning
        AiToolResult e22Start = tGen.Execute(new Dictionary<string, object>
        {
            { "box", "HX24" }, { "length", 300.0 }, { "width", 200.0 }, { "height", 60.0 }, { "material", "三层E瓦" }
        }, null, CancellationToken.None);
        Check(e22Start != null && e22Start.Success, "EVAL-22 start HX24 300x200x60");
        AiRoutePlan e22Plan = router.Route("换成扣底盒", null, e22Start.Data);
        Check(e22Plan.Matched && e22Plan.Steps[0].ToolName == "dieline_update", "EVAL-22 换成扣底盒 -> dieline_update");
        AiToolResult e22Sw = tUpd.Execute(e22Plan.Steps[0].Args, null, CancellationToken.None);
        Check(e22Sw != null && e22Sw.Success && Convert.ToString(e22Sw.Data["boxCode"]) == "HX7"
            && Math.Abs(ReadDoubleField(e22Sw.Data, "length") - 300.0) < 0.01
            && Math.Abs(ReadDoubleField(e22Sw.Data, "width") - 200.0) < 0.01
            && Math.Abs(ReadDoubleField(e22Sw.Data, "height") - 60.0) < 0.01,
            "EVAL-22 HX24->HX7 kept 300x200x60 with valid geometry");
        IList e22SwWarns = e22Sw.Data["structuredWarnings"] as IList;
        bool hasFlatWarn = false;
        if (e22SwWarns != null)
        {
            foreach (object w in e22SwWarns)
            {
                Dictionary<string, object> wd = w as Dictionary<string, object>;
                if (wd != null && Convert.ToString(wd["code"]) == "FLAT_LOCK_BOTTOM_ORIENTATION") hasFlatWarn = true;
            }
        }
        Check(hasFlatWarn, "EVAL-22 HX24->HX7 flat lock-bottom emits structured FLAT_LOCK_BOTTOM_ORIENTATION warning");

        // EVAL-23: Scale-down safety chain (200x120x250 w/ 100x80 window -> 40x30x60 without ValidatePart crash!)
        AiToolResult e23Big = tGen.Execute(new Dictionary<string, object>
        {
            { "box", "HX1" }, { "length", 200.0 }, { "width", 120.0 }, { "height", 250.0 },
            { "winW", 100.0 }, { "winH", 80.0 }, { "tuck", 25.0 }, { "glue", 20.0 }
        }, null, CancellationToken.None);
        Check(e23Big != null && e23Big.Success, "EVAL-23 start big HX1 with window");
        AiToolResult e23Small = tUpd.Execute(new Dictionary<string, object>
        {
            { "length", 40.0 }, { "width", 30.0 }, { "height", 60.0 }
        }, null, CancellationToken.None);
        Check(e23Small != null && e23Small.Success, "EVAL-23 scale-down 200x120x250 -> 40x30x60 succeeded with ZERO geometry crash");
        List<string> e23Adapted = e23Small.Data["adaptedParams"] as List<string>;
        Check(e23Adapted != null && e23Adapted.Count > 0, "EVAL-23 adaptedParams recorded dependent clamps on scale-down");

        // === Group G: Engineering Traps, AutoFix & Inapplicable Params (EVAL-24 .. EVAL-26) ===
        // EVAL-24: Craft trap -> dieline_inspect -> dieline_autofix clears craft warnings
        AiToolResult e24Gen = tGen.Execute(new Dictionary<string, object>
        {
            { "box", "N15" }, { "length", 300.0 }, { "width", 200.0 }, { "height", 60.0 },
            { "thickness", 2.5 }, { "reliefGap", 1.0 }, { "slotWidth", 1.5 }, { "slot", 2.8 }
        }, null, CancellationToken.None);
        Check(e24Gen != null && e24Gen.Success && Convert.ToInt32(e24Gen.Data["autoFixableCount"]) >= 3,
            "EVAL-24 N15 craft trap exposes autoFixableCount >= 3");
        AiRoutePlan e24FixPlan = router.Route("一键自动修复工艺警告", null, e24Gen.Data);
        Check(e24FixPlan.Matched && e24FixPlan.Steps[0].ToolName == "dieline_autofix", "EVAL-24 router -> dieline_autofix");
        AiToolResult e24FixRes = tFix.Execute(e24FixPlan.Steps[0].Args, null, CancellationToken.None);
        Check(e24FixRes != null && e24FixRes.Success && Convert.ToInt32(e24FixRes.Data["warningsAfter"]) == 0,
            "EVAL-24 dieline_autofix cleared all craft warnings to 0");

        // EVAL-25: WIDE_LOCK_BOTTOM_RATIO auto-fix + adapter string-with-unit normalization ("28cm"/"6公分")
        AiToolResult e25Gen = tGen.Execute(new Dictionary<string, object>
        {
            { "box", "HX7" }, { "length", "28cm" }, { "width", "6公分" }, { "height", "120mm" }, { "bottomDoubleLock", 2 }
        }, null, CancellationToken.None);
        Check(e25Gen != null && e25Gen.Success
            && Math.Abs(ReadDoubleField(e25Gen.Data, "length") - 280.0) < 0.01
            && Math.Abs(ReadDoubleField(e25Gen.Data, "width") - 60.0) < 0.01,
            "EVAL-25 BuiltInAdapters normalized 28cm/6公分 -> 280x60mm");
        AiToolResult e25Fix = tFix.Execute(new Dictionary<string, object>(), null, CancellationToken.None);
        Check(e25Fix != null && e25Fix.Success && Convert.ToInt32(e25Fix.Data["bottomDoubleLock"]) == 1,
            "EVAL-25 dieline_autofix enabled bottomDoubleLock=1 for wide HX7");

        // EVAL-26: Inapplicable parameter guard (footW/bottomMainPos on N15, lidEar on HX39)
        tGen.Execute(new Dictionary<string, object> { { "box", "N15" }, { "length", 300.0 }, { "width", 200.0 }, { "height", 60.0 } }, null, CancellationToken.None);
        AiToolResult e26a = tUpd.Execute(new Dictionary<string, object> { { "footW", 30.0 }, { "bottomMainPos", 1 } }, null, CancellationToken.None);
        List<string> e26aIgnored = e26a.Data["ignoredParams"] as List<string>;
        Check(e26a != null && e26a.Success && e26aIgnored != null && e26aIgnored.Contains("footW") && e26aIgnored.Contains("bottomMainPos"),
            "EVAL-26a N15 explicitly reports footW & bottomMainPos in ignoredParams");
        Check(e26a.Message.Contains("不适用") || e26a.Message.Contains("忽略"), "EVAL-26a message informs user/AI about ignored params");

        tGen.Execute(new Dictionary<string, object> { { "box", "HX39" }, { "length", 160.0 }, { "width", 100.0 }, { "height", 50.0 } }, null, CancellationToken.None);
        AiToolResult e26b = tUpd.Execute(new Dictionary<string, object> { { "lidEar", 30.0 } }, null, CancellationToken.None);
        List<string> e26bIgnored = e26b.Data["ignoredParams"] as List<string>;
        Check(e26b != null && e26b.Success && e26bIgnored != null && e26bIgnored.Contains("lidEar"),
            "EVAL-26b HX39 explicitly reports lidEar in ignoredParams");

        // === Group H: Online/Offline Boundary & Autonomous Multi-Round Self-Correction (EVAL-27 .. EVAL-28) ===
        // EVAL-27: Consultative / comparison queries are NOT hijacked into dieline_generate or Help!
        AiRoutePlan q1 = router.Route("飞机盒和扣底盒哪个承重更好？", null);
        Check(q1.Matched && q1.ActionKind == AiRouteActionKind.Chat && q1.IsAdvisoryQuery && q1.NeedsOnlineReasoning && q1.Steps.Count == 0 && !string.IsNullOrWhiteSpace(q1.ReplyText),
            "EVAL-27a advisory comparison returns Chat+IsAdvisoryQuery+NeedsOnlineReasoning with 0 steps");

        AiRoutePlan q2 = router.Route("锁底盒怎么用不塌底？", null);
        Check(q2.Matched && q2.ActionKind == AiRouteActionKind.Chat && q2.IsAdvisoryQuery && q2.NeedsOnlineReasoning && q2.Steps.Count == 0,
            "EVAL-27b 锁底盒怎么用不塌底 is NOT hijacked into Help Center");

        AiRoutePlan q3 = router.Route("水口怎么用？", null);
        Check(q3.Matched && q3.ActionKind == AiRouteActionKind.Chat && q3.IsAdvisoryQuery && q3.NeedsOnlineReasoning && q3.Steps.Count == 0,
            "EVAL-27c 水口怎么用 is NOT hijacked into Help Center");

        // Online orchestrator PreviewOfflineRoute lets Online AI take over advisory queries
        SettingsStore boundarySettings = new SettingsStore();
        boundarySettings.BaseUrl = "https://api.boundary-test.local/v1";
        boundarySettings.Model = "deepseek-chat";
        boundarySettings.SetApiKey("sk-boundary");
        AiOrchestrator boundaryOrch = new AiOrchestrator(null, boundarySettings, realTools, new OpenAiClient());
        AiRoutePlan previewOnline = boundaryOrch.PreviewOfflineRoute("锁底盒怎么用不塌底？", null);
        Check(!previewOnline.Matched, "EVAL-27d PreviewOfflineRoute yields advisory Q&A to Online AI when configured");

        // EVAL-28: Real AiOrchestrator + real DielineToolPlugin + ScriptedHttpHandler autonomous self-correction loop
        DummyHost autoHost = new DummyHost { OutDir = Path.Combine(workDir, "eval28_out") };
        DielineToolPlugin autoPlugin = new DielineToolPlugin();
        autoPlugin.Initialize(autoHost);
        List<IAiTool> autoTools = new List<IAiTool>(autoPlugin.GetAiTools());

        ScriptedHttpHandler selfFixHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return SseResp(
                    "{\"choices\":[{\"delta\":{\"reasoning_content\":\"先生成用户要求的 HX7 135x80x40 看看工艺诊断。\"}}]}",
                    "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"call_e28_1\",\"type\":\"function\",\"function\":{\"name\":\"dieline_generate\",\"arguments\":\"{\\\"box\\\":\\\"HX7\\\",\\\"length\\\":135,\\\"width\\\":80,\\\"height\\\":40,\\\"thickness\\\":0.35}\"}}]}}]}",
                    "[DONE]");
            }
            if (idx == 1)
            {
                return SseResp(
                    "{\"choices\":[{\"delta\":{\"reasoning_content\":\"工具返回 FLAT_LOCK_BOTTOM_ORIENTATION 警告，立即改小面立式并升级厚卡 0.5mm。\"}}]}",
                    "{\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"call_e28_2\",\"type\":\"function\",\"function\":{\"name\":\"dieline_update\",\"arguments\":\"{\\\"bottomOrientation\\\":\\\"standing\\\",\\\"material\\\":\\\"厚卡\\\"}\"}}]}}]}",
                    "[DONE]");
            }
            return SseResp(
                "{\"choices\":[{\"delta\":{\"content\":\"已生成并自检修正为立式锁底盒 HX7（80×40×135 mm，0.5 mm 厚卡），0 项工艺警告。\"}}]}",
                "[DONE]");
        });

        SettingsStore e28Settings = new SettingsStore();
        e28Settings.BaseUrl = "https://api.eval28-test.local/v1";
        e28Settings.Model = "deepseek-reasoner";
        e28Settings.SetApiKey("sk-eval28");
        e28Settings.AiAllowWorkspaceVision = false;

        AiOrchestrator e28Orch = new AiOrchestrator(null, e28Settings, autoTools, new OpenAiClient(selfFixHandler, 15, 16));
        AiEngineSource e28Eng = await e28Orch.SendUserMessageAsync("做个135×80×40的锁底盒，纸厚0.35", null, CancellationToken.None);
        CheckEqual(AiEngineSource.Online, e28Eng, "EVAL-28 autonomous loop used Online engine");
        CheckEqual(3, selfFixHandler.CapturedRequests.Count, "EVAL-28 executed 3 HTTP rounds (generate -> self-correct -> final summary)");
        Check(selfFixHandler.CapturedRequests[1].Contains("FLAT_LOCK_BOTTOM_ORIENTATION") && selfFixHandler.CapturedRequests[1].Contains("_verificationHint"),
            "EVAL-28 round 2 received structured FLAT_LOCK_BOTTOM_ORIENTATION + _verificationHint from real tool");

        IAiTool autoInsp = FindToolByName(autoTools, "dieline_inspect");
        AiToolResult e28FinalState = autoInsp.Execute(new Dictionary<string, object>(), null, CancellationToken.None);
        Check(e28FinalState != null && e28FinalState.Success
            && Math.Abs(ReadDoubleField(e28FinalState.Data, "length") - 80.0) < 0.01
            && Math.Abs(ReadDoubleField(e28FinalState.Data, "width") - 40.0) < 0.01
            && Math.Abs(ReadDoubleField(e28FinalState.Data, "height") - 135.0) < 0.01
            && Math.Abs(ReadDoubleField(e28FinalState.Data, "thickness") - 0.5) < 0.01,
            "EVAL-28 real session self-corrected to standing HX7 80x40x135 Board=0.5");
        List<string> e28FinalWarns = e28FinalState.Data["warnings"] as List<string>;
        Check(e28FinalWarns != null && e28FinalWarns.Count == 0, "EVAL-28 final craft warnings cleared to 0");

        // Verify OpenAiClient malformed tool JSON argument error feedback (does NOT silently run {})
        int badArgToolCalls = 0;
        FakeTool badArgGuard = new FakeTool("dieline_update", "Update", AiToolSafety.AutoRun, "dieline", delegate(Dictionary<string, object> a)
        {
            badArgToolCalls++;
            return AiToolResult.Ok("updated");
        });
        ScriptedHttpHandler badJsonHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
            {
                return JsonResp(HttpStatusCode.OK,
                    "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"call_bad\",\"type\":\"function\",\"function\":{\"name\":\"dieline_update\",\"arguments\":\"{not valid json\"}}]}}]}");
            }
            return JsonResp(HttpStatusCode.OK,
                "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"已收到参数解析错误反馈。\"}}]}");
        });
        OpenAiClient badJsonClient = new OpenAiClient(badJsonHandler, 10, 8);
        List<Dictionary<string, object>> bjHist = new List<Dictionary<string, object>>();
        bjHist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "改长250" } });
        OpenAiLoopResult bjRes = await badJsonClient.RunToolLoopAsync(
            "https://api.badjson-test.local/v1", "sk-bj", "chat", bjHist,
            new List<IAiTool> { badArgGuard },
            delegate(AiToolCall call, CancellationToken ct)
            {
                AiToolResult r = badArgGuard.Execute(call.Arguments, null, ct);
                return Task.FromResult(new AiToolDispatchOutcome { Executed = true, Result = r });
            },
            null, CancellationToken.None);
        Check(bjRes.Success && badArgToolCalls == 0, "EVAL-28b malformed tool JSON did NOT silently execute empty {}");
        Check(badJsonHandler.CapturedRequests.Count == 2 && badJsonHandler.CapturedRequests[1].Contains("JSON"),
            "EVAL-28b malformed tool JSON fed actionable error back to LLM");
    }

    private static async Task TestPhase6SseTimeoutAndScreenshotPruningAsync()
    {
        // 1. Real local HttpListener tests for (a) stalled SSE stream timeout & (b) missing [DONE] after finish_reason="stop"
        int port = 23200 + (Math.Abs(Guid.NewGuid().GetHashCode()) % 4000);
        string prefix = "http://127.0.0.1:" + port + "/";
        HttpListener listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();
        CancellationTokenSource serverCts = new CancellationTokenSource();

        Task serverTask = Task.Run(async delegate
        {
            while (!serverCts.IsCancellationRequested)
            {
                HttpListenerContext ctx = null;
                try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                catch { break; }

                // Handle each stalled socket concurrently so listener never blocks
                Task ignored = Task.Run(async delegate
                {
                    try
                    {
                        string path = ctx.Request.Url.AbsolutePath ?? "";
                        using (StreamReader sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                            await sr.ReadToEndAsync().ConfigureAwait(false);

                        ctx.Response.StatusCode = 200;
                        ctx.Response.ContentType = "text/event-stream; charset=utf-8";
                        ctx.Response.SendChunked = true;

                        if (path.StartsWith("/stall-sse/"))
                        {
                            byte[] chunk = Encoding.UTF8.GetBytes("data: {\"choices\":[{\"delta\":{\"content\":\"开始分析\"}}]}\n\n");
                            await ctx.Response.OutputStream.WriteAsync(chunk, 0, chunk.Length).ConfigureAwait(false);
                            await ctx.Response.OutputStream.FlushAsync().ConfigureAwait(false);
                            try { await Task.Delay(15000, serverCts.Token).ConfigureAwait(false); } catch { }
                        }
                        else if (path.StartsWith("/no-done-sse/"))
                        {
                            byte[] c1 = Encoding.UTF8.GetBytes("data: {\"choices\":[{\"delta\":{\"content\":\"已完成无DONE流式回复。\"}}]}\n\n");
                            byte[] c2 = Encoding.UTF8.GetBytes("data: {\"choices\":[{\"delta\":{},\"finish_reason\":\"stop\"}]}\n\n");
                            await ctx.Response.OutputStream.WriteAsync(c1, 0, c1.Length).ConfigureAwait(false);
                            await ctx.Response.OutputStream.WriteAsync(c2, 0, c2.Length).ConfigureAwait(false);
                            await ctx.Response.OutputStream.FlushAsync().ConfigureAwait(false);
                            try { await Task.Delay(15000, serverCts.Token).ConfigureAwait(false); } catch { }
                        }
                        try { ctx.Response.Close(); } catch { }
                    }
                    catch
                    {
                        try { ctx.Response.Abort(); } catch { }
                    }
                });
                if (ignored == null) { }
            }
        });

        try
        {
            OpenAiClient.ClearCapabilityCaches();

            // (a) Stalled SSE stream MUST abort cleanly with TimedOut=true in < 6s (NEVER hang forever!)
            OpenAiClient stallClient = new OpenAiClient(null, 2, 4);
            List<Dictionary<string, object>> stallHist = new List<Dictionary<string, object>>();
            stallHist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "测试卡死超时" } });
            OpenAiStreamCallbacks stallCb = new OpenAiStreamCallbacks { OnContentDelta = delegate(string d) { } };
            System.Diagnostics.Stopwatch swStall = System.Diagnostics.Stopwatch.StartNew();
            OpenAiLoopResult stallRes = await stallClient.RunToolLoopAsync(
                prefix + "stall-sse/v1", "sk-stall", "gpt-4o-mini", stallHist,
                new List<IAiTool>(),
                delegate(AiToolCall c, CancellationToken ct) { return Task.FromResult(new AiToolDispatchOutcome { Executed = false }); },
                stallCb, null, CancellationToken.None);
            swStall.Stop();
            Check(!stallRes.Success && stallRes.TimedOut && swStall.ElapsedMilliseconds < 6000,
                "P6-SSE stalled stream aborted cleanly with TimedOut=true (" + swStall.ElapsedMilliseconds + "ms)");

            // (b) SSE stream sending finish_reason="stop" WITHOUT data:[DONE] MUST complete cleanly in < 3.5s!
            OpenAiClient noDoneClient = new OpenAiClient(null, 10, 4);
            List<Dictionary<string, object>> ndHist = new List<Dictionary<string, object>>();
            ndHist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "测试无DONE正常收尾" } });
            OpenAiStreamCallbacks ndCb = new OpenAiStreamCallbacks { OnContentDelta = delegate(string d) { } };
            System.Diagnostics.Stopwatch swNoDone = System.Diagnostics.Stopwatch.StartNew();
            OpenAiLoopResult ndRes = await noDoneClient.RunToolLoopAsync(
                prefix + "no-done-sse/v1", "sk-nodone", "gpt-4o-mini", ndHist,
                new List<IAiTool>(),
                delegate(AiToolCall c, CancellationToken ct) { return Task.FromResult(new AiToolDispatchOutcome { Executed = false }); },
                ndCb, null, CancellationToken.None);
            swNoDone.Stop();
            Check(ndRes.Success && !ndRes.TimedOut && swNoDone.ElapsedMilliseconds < 3500
                && ndRes.ReplyText != null && ndRes.ReplyText.Contains("已完成无DONE流式回复"),
                "P6-SSE finish_reason=stop without [DONE] completed cleanly (" + swNoDone.ElapsedMilliseconds + "ms)");
        }
        finally
        {
            serverCts.Cancel();
            try { listener.Stop(); listener.Close(); } catch { }
            try { serverTask.Wait(300); } catch { }
        }

        // 2. Multi-round ui_inspect_workspace screenshot pruning: keep ONLY the latest screenshot!
        OpenAiClient.ClearCapabilityCaches();
        int shotIdx = 0;
        FakeTool multiShotTool = new FakeTool("ui_inspect_workspace", "Inspect UI", AiToolSafety.ReadOnly, "home", delegate(Dictionary<string, object> a)
        {
            shotIdx++;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["summary"] = "round " + shotIdx;
            d["screenshotBase64"] = "SHOT_PAYLOAD_ROUND_" + shotIdx + "_XYZ";
            d["screenshotMime"] = "image/jpeg";
            return AiToolResult.Ok("ok " + shotIdx, d);
        });
        ScriptedHttpHandler pruneHandler = new ScriptedHttpHandler(delegate(string body, int idx)
        {
            if (idx == 0)
                return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"c_p1\",\"type\":\"function\",\"function\":{\"name\":\"ui_inspect_workspace\",\"arguments\":\"{\\\"captureImage\\\":true}\"}}]}}]}");
            if (idx == 1)
                return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"c_p2\",\"type\":\"function\",\"function\":{\"name\":\"ui_inspect_workspace\",\"arguments\":\"{\\\"captureImage\\\":true}\"}}]}}]}");
            return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"双轮截图已精简完成。\"}}]}");
        });
        OpenAiClient pruneClient = new OpenAiClient(pruneHandler, 10, 8);
        List<Dictionary<string, object>> pHist = new List<Dictionary<string, object>>();
        pHist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", "连续检查界面" } });
        OpenAiLoopResult pRes = await pruneClient.RunToolLoopAsync(
            "https://api.prune-test.local/v1", "sk-prune", "gpt-4o", pHist,
            new List<IAiTool> { multiShotTool },
            delegate(AiToolCall c, CancellationToken ct)
            {
                return Task.FromResult(new AiToolDispatchOutcome { Executed = true, Result = multiShotTool.Execute(c.Arguments, null, ct) });
            },
            null, CancellationToken.None);
        Check(pRes.Success && pruneHandler.CapturedRequests.Count == 3, "P6-PRUNE completed 3-round multi-screenshot loop");
        string round3Req = pruneHandler.CapturedRequests[2];
        Check(!round3Req.Contains("SHOT_PAYLOAD_ROUND_1_XYZ") && round3Req.Contains("SHOT_PAYLOAD_ROUND_2_XYZ")
            && round3Req.Contains("较早轮次界面截图已自动压缩省略"),
            "P6-PRUNE pruned stale round-1 screenshot while retaining latest round-2 screenshot");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            string workDir = args.Length > 0 ? args[0] : Path.GetFullPath("验收1.0");
            string extDir = args.Length > 1 ? args[1] : Path.Combine(workDir, "ext_plugins");
            string settingsPath = Path.Combine(workDir, "settings_dpapi_test.json");
            string convStorePath = Path.Combine(workDir, "ai_conversations_test.json");

            TestOfflineIntentRouter();
            TestMarkdownAndThinkingParser();
            TestOpenAiClientAsync().GetAwaiter().GetResult();
            TestSseStreamingAndSixteenStepLoopAsync().GetAwaiter().GetResult();
            TestPhase6SseTimeoutAndScreenshotPruningAsync().GetAwaiter().GetResult();
            TestAiConversationStoreAndRestoreAsync(convStorePath).GetAwaiter().GetResult();
            TestConfirmationGateAndFallbackAsync().GetAwaiter().GetResult();
            TestExternalPluginHotPlugAsync(extDir).GetAwaiter().GetResult();
            TestSettingsStoreDpapi(settingsPath);
            TestPackagingBenchmarkEvalAsync(workDir).GetAwaiter().GetResult();
            TestWpfMarkdownTableAndCodeBlockLayout();

            Console.WriteLine("ALL PLUGIN/AI TESTS PASSED (" + _passed + " assertions)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}
