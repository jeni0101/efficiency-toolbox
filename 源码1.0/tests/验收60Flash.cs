using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SerialTool;
using Toolbox.AI;
using Toolbox.Core;
using Toolbox.Extractor;

class Verify60Flash
{
    private static int _passed = 0;
    private static string _workDir;

    private static void Assert(bool cond, string label)
    {
        if (!cond)
            throw new Exception("FAILED: " + label);
        _passed++;
        Console.WriteLine("OK [" + _passed + "] " + label);
    }

    private static void AssertEqual(object expected, object actual, string label)
    {
        if (!object.Equals(expected, actual))
            throw new Exception("FAILED: " + label + " (expected=" + (expected ?? "null") + ", actual=" + (actual ?? "null") + ")");
        _passed++;
        Console.WriteLine("OK [" + _passed + "] " + label);
    }

    private static async Task Pump(Window w, int delayMs = 60)
    {
        if (w != null)
        {
            w.UpdateLayout();
            w.Dispatcher.Invoke(DispatcherPriority.Render, new Action(delegate { }));
            w.UpdateLayout();
        }
        if (delayMs > 0)
            await Task.Delay(delayMs);
        if (w != null)
        {
            w.UpdateLayout();
            w.Dispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
        }
    }

    private static void ClickBtn(Button btn)
    {
        Assert(btn != null, "ClickBtn target non-null");
        btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    // -------------------------------------------------------------------------
    // Synthetic Vector Keyboard PDF Fixture Generator (triggers real Extractor layout + Logo detection)
    // -------------------------------------------------------------------------
    private static void GenerateSyntheticKeyboardPdf(string path, int variantSeed)
    {
        StringBuilder content = new StringBuilder();
        content.Append("0.98 0.98 0.99 rg 0 0 1100 500 re f\n");
        // Draw 6 rows x 15 cols of filled vector keycap legend shapes (pitch ~54pt, small fills w<40, h<30)
        // Plus a separate client Logo cluster above/right of keyboard so Logo detection also triggers
        content.Append("0.08 0.09 0.12 rg\n");
        for (int row = 0; row < 6; row++)
        {
            double y = 390.0 - row * 54.0;
            for (int col = 0; col < 15; col++)
            {
                double x = 90.0 + col * 54.0 + ((row % 2 == 1) ? 8.0 : 0.0);
                // Small letter-like L-shape vector path
                content.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "{0:0.##} {1:0.##} 10 14 re f\n", x, y);
                content.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "{0:0.##} {1:0.##} 7 5 re f\n", x + 12.0 + (variantSeed % 3), y + 4.0);
            }
        }
        // Subtle outer border frame
        content.Append("0.6 0.6 0.6 RG 0.5 w 60 70 880 370 re S\n");
        // Client Logo block inside top-right margin (multi-path vector brand cluster)
        content.Append("0.1 0.1 0.1 rg\n");
        for (int i = 0; i < 6; i++)
        {
            double lx = 945.0 + i * 11.0;
            content.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "{0:0.##} 395 8 18 re f\n", lx);
        }

        string streamBody = content.ToString();
        string obj1 = "<< /Type /Catalog /Pages 2 0 R >>";
        string obj2 = "<< /Type /Pages /Count 1 /Kids [3 0 R] >>";
        string obj3 = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1100 500] /Contents 4 0 R >>";
        string obj4 = "<< /Length " + Encoding.ASCII.GetByteCount(streamBody) + " >>\nstream\n" + streamBody + "endstream";

        string[] objs = new string[] { obj1, obj2, obj3, obj4 };
        StringBuilder pdf = new StringBuilder("%PDF-1.4\n");
        StringBuilder xref = new StringBuilder("xref\n0 " + (objs.Length + 1) + "\n0000000000 65535 f \n");
        for (int i = 0; i < objs.Length; i++)
        {
            xref.Append(pdf.Length.ToString("D10") + " 00000 n \n");
            pdf.Append((i + 1) + " 0 obj\n" + objs[i] + "\nendobj\n");
        }
        int startXref = pdf.Length;
        pdf.Append(xref).Append("trailer\n<< /Size " + (objs.Length + 1) + " /Root 1 0 R >>\nstartxref\n" + startXref + "\n%%EOF\n");
        File.WriteAllText(path, pdf.ToString(), Encoding.ASCII);
    }

    // -------------------------------------------------------------------------
    // 1. Offline Settings Migration, 5.0 Backup, Validation Protection, Defaults
    // -------------------------------------------------------------------------
    private static void TestSettingsMigrationAndValidation()
    {
        string migDir = Path.Combine(_workDir, "mig_test_" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Directory.CreateDirectory(migDir);
        string legacy50Path = Path.Combine(migDir, "Toolbox50", "settings.json");
        string target60Path = Path.Combine(migDir, "Toolbox60Flash", "settings.json");
        string backup50Path = Path.Combine(migDir, "Toolbox60Flash", "settings.5.0.backup.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacy50Path));

        string raw50 = "{\"ProviderPreset\":\"OpenAI\",\"BaseUrl\":\"https://api.openai.com/v1\",\"Model\":\"gpt-4o-mini\",\"EncryptedApiKey\":\"\",\"ExecutionMode\":\"Auto\",\"IsDarkTheme\":true,\"DefaultOutputRoot\":\"D:\\\\LegacyOut\",\"PinnedPlugins\":[\"art\"],\"SidebarCollapsed\":true,\"RecentPrompts\":[\"生成 100 个流水码\"]}";
        File.WriteAllText(legacy50Path, raw50, Encoding.UTF8);

        SettingsStore migrated = SettingsStore.LoadWithMigration(target60Path, legacy50Path, null, backup50Path);
        Assert(File.Exists(backup50Path), "5.0 migration created backup file settings.5.0.backup.json");
        AssertEqual(raw50, File.ReadAllText(backup50Path, Encoding.UTF8), "5.0 backup preserves exact original JSON");
        Assert(File.Exists(target60Path), "6.0-flash migrated settings.json written");
        AssertEqual("5.0", migrated.MigratedFromVersion, "MigratedFromVersion == 5.0");
        AssertEqual("OpenAI", migrated.ProviderPreset, "Migrated ProviderPreset preserved");
        AssertEqual(SettingsStore.ModeAuto, migrated.ExecutionMode, "Migrated ExecutionMode preserved");
        AssertEqual(true, migrated.IsDarkTheme, "Migrated IsDarkTheme preserved");
        AssertEqual("D:\\LegacyOut", migrated.DefaultOutputRoot, "Migrated DefaultOutputRoot preserved");

        // Important settings validation: invalid draft must NOT overwrite memory or disk
        string beforeDisk = File.ReadAllText(target60Path, Encoding.UTF8);
        ImportantSettingsDraft badDraft = migrated.CreateImportantDraft();
        badDraft.BaseUrl = "not-a-valid-url";
        badDraft.AiTimeoutSeconds = 9999;
        badDraft.DefaultOutputRoot = "relative\\not-rooted";
        SettingsValidationResult valRes;
        bool ok = migrated.TryApplyImportantSettings(badDraft, out valRes, true);
        Assert(!ok && !valRes.IsValid && valRes.Errors.Count >= 3, "Invalid important settings rejected with errors");
        AssertEqual("https://api.openai.com/v1", migrated.BaseUrl, "Invalid BaseUrl did not overwrite memory");
        AssertEqual(SettingsStore.DefaultAiTimeoutSeconds, migrated.AiTimeoutSeconds, "Invalid timeout did not overwrite memory");
        AssertEqual("D:\\LegacyOut", migrated.DefaultOutputRoot, "Invalid path did not overwrite memory");
        AssertEqual(beforeDisk, File.ReadAllText(target60Path, Encoding.UTF8), "Invalid settings did not overwrite disk file");

        // Invalid plugin defaults must NOT overwrite original value
        Dictionary<string, object> artDefBefore = migrated.GetPluginDefaults("art");
        AssertEqual(20, Convert.ToInt32(artDefBefore["scale"]), "Art factory default scale == 20");
        Dictionary<string, object> badArt = new Dictionary<string, object> { { "scale", 999 } };
        SettingsValidationResult artVal;
        bool artOk = migrated.TryUpdatePluginDefaults("art", badArt, null, out artVal, true);
        Assert(!artOk && !artVal.IsValid, "Invalid art scale 999 rejected");
        AssertEqual(20, Convert.ToInt32(migrated.GetPluginDefaults("art")["scale"]), "Invalid art scale preserved original 20");
    }

    // -------------------------------------------------------------------------
    // 2. Full End-to-End UI & Scenario Verification on Live Studio Window
    // -------------------------------------------------------------------------
    private static async Task RunLiveStudioScenarios(Studio studio, Window w)
    {
        // -------------------- A. Top Bar, Chrome & Home + AI --------------------
        studio.SelectPage("home");
        await Pump(w, 120);
        Border titleBar = w.FindName("TitleBar") as Border;
        if (titleBar == null) titleBar = w.FindName("CompactTopBar") as Border;
        Assert(titleBar != null && (Math.Abs(titleBar.ActualHeight - 44.0) <= 2.0 || Math.Abs(titleBar.ActualHeight - 40.0) <= 2.0), "7.0 top bar height is 44px (compact) or 40px (workspace) (actual=" + (titleBar != null ? titleBar.ActualHeight.ToString("0.##") : "null") + ")");

        // No "new standalone window" button in top bar
        object oldNewWinBtn = w.FindName("NewWindow") ?? w.FindName("NewWin") ?? w.FindName("OpenNewWindowBtn");
        Assert(oldNewWinBtn == null, "Removed standalone new window button from top bar");

        // 7.0 active tab uses solid neutral pill brush (no gradient, no bottom underline)
        object tabActiveBrush = Application.Current.TryFindResource("TabActiveBg");
        Assert(tabActiveBrush is SolidColorBrush, "7.0 TabActiveBg is SolidColorBrush (solid neutral pill)");

        // Home: examples hidden by default
        Assert(!studio.IsHomeExamplesExpanded, "Home example prompts hidden by default");
        studio.ToggleHomeExamples(true);
        await Pump(w, 60);
        Assert(studio.IsHomeExamplesExpanded, "Home example prompts can be expanded");
        studio.ToggleHomeExamples(false);
        await Pump(w, 60);
        Assert(!studio.IsHomeExamplesExpanded, "Home example prompts collapse again");

        // Home AI Scenario 1: "生成 100 个流水码" -> opens prefilled serial tab (count=100, AI prefill mark, executable)
        IToolTaskSession aiSn100 = await studio.SubmitHomeAiPromptAsync("生成 100 个流水码", null);
        await Pump(w, 120);
        SerialTaskSession sn100Sess = aiSn100 as SerialTaskSession;
        Assert(sn100Sess != null, "AI prompt '生成 100 个流水码' opened SerialTaskSession");
        Assert(sn100Sess.Studio.Current != null && sn100Sess.Studio.Current.Count == 100, "AI prefilled count == 100");
        Assert(sn100Sess.Studio.AiPrefilledFields.Any(f => string.Equals(f, "count", StringComparison.OrdinalIgnoreCase)), "AI prefilled mark set on count field");
        Assert(sn100Sess.Studio.CanExecute, "AI prefilled 100 serial task is executable");
        Button runBtn100 = sn100Sess.Studio.View.FindName("Run") as Button;
        Assert(runBtn100 != null && runBtn100.IsEnabled, "Run button enabled when prefill is complete");

        // Home AI Scenario 2: "生成一批流水码" -> count left empty, highlighted, focused, Run disabled & blocked
        studio.SelectPage("home");
        await Pump(w, 80);
        IToolTaskSession aiSnEmpty = await studio.SubmitHomeAiPromptAsync("生成一批流水码", null);
        await Pump(w, 140);
        SerialTaskSession snEmptySess = aiSnEmpty as SerialTaskSession;
        Assert(snEmptySess != null, "AI prompt '生成一批流水码' opened SerialTaskSession");
        TextBox countBoxEmpty = snEmptySess.Studio.View.FindName("Count") as TextBox;
        Button runBtnEmpty = snEmptySess.Studio.View.FindName("Run") as Button;
        Assert(countBoxEmpty != null && string.IsNullOrWhiteSpace(countBoxEmpty.Text), "Missing count field is left empty");
        Assert(string.Equals(countBoxEmpty.Tag as string, "Missing", StringComparison.OrdinalIgnoreCase) || string.Equals(countBoxEmpty.Tag as string, "Error", StringComparison.OrdinalIgnoreCase), "Missing count field has Missing/Error visual state tag");
        Assert(!snEmptySess.Studio.CanExecute && snEmptySess.Studio.MissingFields.Any(f => string.Equals(f, "count", StringComparison.OrdinalIgnoreCase)), "Missing count blocks CanExecute");
        Assert(runBtnEmpty != null && !runBtnEmpty.IsEnabled, "Run button is disabled before missing field is filled");
        bool blockedExport = false;
        try
        {
            await snEmptySess.Studio.ExportAsync(true, null, CancellationToken.None);
        }
        catch (Exception)
        {
            blockedExport = true;
        }
        Assert(blockedExport, "ExportAsync refuses execution while missing field is empty");

        // Fill in count -> Run re-enables
        countBoxEmpty.Text = "80";
        await Pump(w, 80);
        Assert(snEmptySess.Studio.CanExecute && runBtnEmpty.IsEnabled, "Filling missing count clears block and enables Run");
        studio.CloseTask(snEmptySess.TaskId);
        studio.CloseTask(sn100Sess.TaskId);
        await Pump(w, 60);

        // -------------------- B. Serial (流水码) Scenarios --------------------
        SerialTaskSession snSess = studio.CreateNewTask("sn", null) as SerialTaskSession;
        Assert(snSess != null, "Created fresh Serial task");
        await Pump(w, 100);
        SerialTool.Studio sn = snSess.Studio;

        // 1) 121 codes, 50 per box, each box fits 1 page (435x196 default): 3 boxes, 3 pages, last page has 21 codes
        ((TextBox)sn.View.FindName("Start")).Text = "1";
        ((TextBox)sn.View.FindName("Digits")).Text = "5";
        ((TextBox)sn.View.FindName("Count")).Text = "121";
        ((TextBox)sn.View.FindName("PerBox")).Text = "50";
        await Pump(w, 80);
        Assert(sn.Current != null && sn.Current.Boxes == 3 && sn.Current.Pages == 3, "121/50 produces 3 boxes and 3 pages");
        sn.RefreshPreview(2);
        await Pump(w, 60);
        AssertEqual(21, sn.CurrentPageQuantity, "Last page (page 3) has strictly 21 barcodes");
        string stats121 = ((TextBlock)sn.View.FindName("StatsBar") ?? (TextBlock)sn.View.FindName("State") ?? new TextBlock()).Text;
        // Check status/summary contains 3 箱 and 21
        TextBlock statsTxt = sn.View.FindName("StatsSummary") as TextBlock ?? sn.View.FindName("State") as TextBlock;
        string allSerialText = CollectTextBlocksText(sn.View);
        Assert(allSerialText.Contains("3 箱") && allSerialText.Contains("21"), "Serial summary shows 3 箱 and 21 on last page");

        // 2) Canvas too small for 1 full box -> shows boxes AND pages separately
        sn.SetActiveParamTab("layout");
        await Pump(w, 60);
        ((TextBox)sn.View.FindName("TW")).Text = "210";
        ((TextBox)sn.View.FindName("TH")).Text = "100";
        await Pump(w, 80);
        Assert(sn.Current != null && sn.Current.Boxes == 3 && sn.Current.Pages > sn.Current.Boxes, "Small canvas (210x100) has Pages (" + sn.Current.Pages + ") > Boxes (" + sn.Current.Boxes + ")");
        string smallCanvasText = CollectTextBlocksText(sn.View);
        Assert(smallCanvasText.Contains(sn.Current.Boxes + " 箱") && smallCanvasText.Contains(sn.Current.Pages + " 页"), "Small canvas shows boxes and pages separately");

        // 3) Switch Coding / Layout / Export tabs preserves inputs, first/last codes & preview
        string savedFirst = sn.Current.Code(0);
        string savedLast = sn.Current.Code(sn.Current.Count - 1);
        sn.SetActiveParamTab("export");
        await Pump(w, 50);
        sn.SetActiveParamTab("coding");
        await Pump(w, 50);
        AssertEqual("121", ((TextBox)sn.View.FindName("Count")).Text, "Switching coding/layout/export preserves Count=121");
        AssertEqual(savedFirst, sn.Current.Code(0), "Switching tabs preserves First code");
        AssertEqual(savedLast, sn.Current.Code(sn.Current.Count - 1), "Switching tabs preserves Last code");

        // 4) Advance next batch: new Start == old Last + 1, Count unchanged (121)
        long oldLastNum = sn.Current.Last; // 121
        bool advanced = sn.AdvanceNextBatch();
        await Pump(w, 80);
        Assert(advanced, "AdvanceNextBatch returned true");
        AssertEqual(oldLastNum + 1, sn.Current.Start, "Next batch Start == previous Last + 1 (122)");
        AssertEqual(121, sn.Current.Count, "Next batch Count remains unchanged (121)");
        AssertEqual(242L, sn.Current.Last, "Next batch Last == 242");

        // -------------------- C. Proof (包装校验) Scenarios --------------------
        ProofTaskSession proofSess = studio.CreateNewTask("proof", null) as ProofTaskSession;
        Assert(proofSess != null, "Created Proof task");
        await Pump(w, 100);
        ProofPanel pp = proofSess.Panel;
        string oldPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "旧版.pdf");
        string newPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "新版.pdf");
        if (!File.Exists(oldPdf))
        {
            oldPdf = Path.GetFullPath("提效工具箱1.0\\包装校验示例\\旧版.pdf");
            newPdf = Path.GetFullPath("提效工具箱1.0\\包装校验示例\\新版.pdf");
        }
        Assert(File.Exists(oldPdf) && File.Exists(newPdf), "Sample proof PDFs exist");
        pp.Set(oldPdf, newPdf);
        await pp.Run();
        await Pump(w, 140);
        Assert(pp.LastResult != null && pp.LastResult.Pages.Count >= 1 && pp.LastResult.Pages[0].Boxes.Count == 3, "Proof detected 3 diff regions");

        // Mode switches: Diff / Pair / Old / New
        RadioButton rbDiff = pp.Get<RadioButton>("Diff");
        RadioButton rbPair = pp.Get<RadioButton>("Pair");
        RadioButton rbOld = pp.Get<RadioButton>("Old");
        RadioButton rbNew = pp.Get<RadioButton>("New");
        Assert(rbDiff != null && rbPair != null && rbOld != null && rbNew != null, "Proof has Diff/Pair/Old/New view buttons");

        // Click/focus diff item 0 -> auto switch to Pair and zoom sync
        rbDiff.IsChecked = true;
        await Pump(w, 60);
        pp.FocusRegion(0, true);
        await Pump(w, 100);
        Assert(rbPair.IsChecked == true && pp.IsZoomedToRegion && pp.SelectedRegionIndex == 0, "Focusing region 0 switches to Pair and zooms");
        Int32Rect? crop0 = pp.CurrentCropRect;
        Assert(crop0.HasValue && crop0.Value.Width > 0, "Pair zoomed crop rect populated for region 0");

        // Move to next region -> zoom, crop location, and list selection all stay synced
        pp.MoveBox(1);
        await Pump(w, 100);
        AssertEqual(1, pp.SelectedRegionIndex, "MoveBox(1) moved to region index 1");
        Assert(rbPair.IsChecked == true && pp.IsZoomedToRegion, "MoveBox(1) stayed in zoomed Pair mode");
        Int32Rect? crop1 = pp.CurrentCropRect;
        Assert(crop1.HasValue && (!crop0.HasValue || crop1.Value.X != crop0.Value.X || crop1.Value.Y != crop0.Value.Y), "MoveBox(1) updated crop position");
        TextBlock counterTxt = pp.Get<TextBlock>("Counter");
        Assert(counterTxt != null && counterTxt.Text.Contains("2 / 3"), "Counter synced to 2 / 3");

        // Return to whole page -> preserves originally selected region (index 1)
        pp.ReturnToWholePage(true);
        await Pump(w, 100);
        Assert(!pp.IsZoomedToRegion && pp.SelectedRegionIndex == 1, "ReturnToWholePage preserves selected region index 1");

        // Change compare settings -> triggers non-blocking stale banner "校验条件已变更，请重新校验"
        Assert(!pp.IsStaleBannerVisible, "Stale banner hidden before condition change");
        pp.SetActiveRightTab("settings");
        await Pump(w, 60);
        pp.UseOcr = !pp.UseOcr;
        await Pump(w, 80);
        Assert(pp.IsSettingsDirty && pp.IsStaleBannerVisible, "Changing compare condition shows re-compare prompt banner");
        pp.UseOcr = !pp.UseOcr;
        await Pump(w, 60);

        // -------------------- D. Extractor (文版提取) Scenarios --------------------
        // First ensure factory default scale is 20x
        studio.settings.ResetPluginDefaults("art", false);

        ExtractorSession artA = studio.CreateNewTask("art", null) as ExtractorSession;
        Assert(artA != null, "Created Extractor task A");
        await Pump(w, 120);
        ExtractorView viewA = artA.ExtractorView;
        AssertEqual(20, artA.BatchSettings.Scale, "Task A starts with default 20x scale");

        // Load two synthetic vector keyboard PDFs into Extractor A to test view-filtered tool rail, edits, undo, Esc cancel, file isolation
        string extPdf1 = Path.Combine(_workDir, "synth_kbd_A.pdf");
        string extPdf2 = Path.Combine(_workDir, "synth_kbd_B.pdf");
        GenerateSyntheticKeyboardPdf(extPdf1, 1);
        GenerateSyntheticKeyboardPdf(extPdf2, 2);
        artA.AddFiles(new string[] { extPdf1, extPdf2 });
        for (int wait = 0; wait < 80 && artA.IsLoadingDocument; wait++)
            await Pump(w, 50);
        await Pump(w, 180);
        AssertEqual(2, artA.ItemCount, "Extractor A loaded 2 synthetic keyboard PDFs into queue");
        Assert(artA.Plans.Count > 0 && artA.Plans[0].Keys != null, "Extractor recognized keyboard layout on synthetic PDF");

        // Left vertical tool rail strictly filtered by view: Source vs Keys vs Logo
        RadioButton rbSource = viewA.Get<RadioButton>("Source");
        RadioButton rbKeys = viewA.Get<RadioButton>("Keys");
        RadioButton rbLogo = viewA.Get<RadioButton>("Logo");
        Button btnPan = viewA.Get<Button>("ToolPan");
        Button btnCropKeys = viewA.Get<Button>("CropKeys");
        Button btnCropLogo = viewA.Get<Button>("CropLogo");
        Button btnExclude = viewA.Get<Button>("Exclude");
        Button btnLasso = viewA.Get<Button>("Lasso");
        Button btnPick = viewA.Get<Button>("Pick");

        rbSource.IsChecked = true;
        await Pump(w, 80);
        Assert(btnPan.Visibility == Visibility.Visible && btnCropKeys.Visibility == Visibility.Visible && btnCropLogo.Visibility == Visibility.Visible, "Source view shows Pan/CropKeys/CropLogo");
        Assert(btnExclude.Visibility == Visibility.Collapsed && btnLasso.Visibility == Visibility.Collapsed && btnPick.Visibility == Visibility.Collapsed, "Source view hides Keys delete tools");

        rbKeys.IsChecked = true;
        await Pump(w, 80);
        Assert(btnPan.Visibility == Visibility.Visible && btnExclude.Visibility == Visibility.Visible && btnLasso.Visibility == Visibility.Visible && btnPick.Visibility == Visibility.Visible, "Keys view shows Pan/Exclude/Lasso/Pick");
        Assert(btnCropKeys.Visibility == Visibility.Collapsed && btnCropLogo.Visibility == Visibility.Collapsed, "Keys view hides Source crop tools");

        // Tool enter, delete, undo, Esc/CancelTool
        int hitsBefore = artA.Plans[0].Hits.Count;
        Assert(hitsBefore > 60, "Synthetic keyboard has >60 editable vector shapes (actual=" + hitsBefore + ")");
        viewA.ChooseTool(ExtractorTool.ClickDelete);
        await Pump(w, 40);
        AssertEqual(ExtractorTool.ClickDelete, viewA.CurrentTool, "Activated ClickDelete tool");
        Grid viewportA = viewA.Get<Grid>("Viewport");
        Point clickTarget = new Point(viewportA.ActualWidth / 2.0, viewportA.ActualHeight / 2.0);
        bool foundHit = false;
        for (int dy = -60; dy <= 60 && !foundHit; dy += 6)
        {
            for (int dx = -180; dx <= 180 && !foundHit; dx += 6)
            {
                Point cand = new Point(viewportA.ActualWidth / 2.0 + dx, viewportA.ActualHeight / 2.0 + dy);
                if (viewA.Hit(cand) >= 0) { clickTarget = cand; foundHit = true; }
            }
        }
        Assert(foundHit, "Found clickable vector shape on synthetic keyboard");
        viewA.Begin(clickTarget);
        viewA.Finish(clickTarget);
        await Pump(w, 60);
        AssertEqual(hitsBefore - 1, artA.Plans[0].Hits.Count, "ClickDelete removed 1 vector shape");

        // Undo restores deleted shape
        viewA.Undo();
        await Pump(w, 60);
        AssertEqual(hitsBefore, artA.Plans[0].Hits.Count, "Undo restored deleted shape");

        // RectDelete & Undo
        viewA.ChooseTool(ExtractorTool.RectDelete);
        await Pump(w, 30);
        viewA.Begin(new Point(clickTarget.X - 18, clickTarget.Y - 18));
        viewA.Finish(new Point(clickTarget.X + 18, clickTarget.Y + 18));
        await Pump(w, 60);
        Assert(artA.Plans[0].Hits.Count < hitsBefore, "RectDelete removed shapes in box");
        viewA.Undo();
        await Pump(w, 60);
        AssertEqual(hitsBefore, artA.Plans[0].Hits.Count, "Undo restored RectDelete");

        // LassoDelete & Undo
        viewA.ChooseTool(ExtractorTool.LassoDelete);
        await Pump(w, 30);
        Point[] lassoPts = new Point[]
        {
            new Point(clickTarget.X - 24, clickTarget.Y - 24),
            new Point(clickTarget.X + 26, clickTarget.Y - 18),
            new Point(clickTarget.X + 22, clickTarget.Y + 26),
            new Point(clickTarget.X - 22, clickTarget.Y + 22)
        };
        viewA.Begin(lassoPts[0]);
        for (int li = 1; li < lassoPts.Length; li++) viewA.Drag(lassoPts[li]);
        viewA.Finish(lassoPts[lassoPts.Length - 1]);
        await Pump(w, 60);
        Assert(artA.Plans[0].Hits.Count < hitsBefore, "LassoDelete removed shapes in polygon");
        // Keep one edit on file 1 to verify file switching isolation!

        // Exit tool via CancelTool
        viewA.CancelTool();
        await Pump(w, 40);
        AssertEqual(ExtractorTool.Pan, viewA.CurrentTool, "CancelTool exited back to Pan");

        // Logo view filtering (if enabled)
        if (rbLogo.IsEnabled)
        {
            rbLogo.IsChecked = true;
            await Pump(w, 80);
            Assert(btnCropKeys.Visibility == Visibility.Collapsed && btnExclude.Visibility == Visibility.Collapsed && btnLasso.Visibility == Visibility.Collapsed && btnPick.Visibility == Visibility.Collapsed, "Logo view hides Source & Keys edit tools");
            rbKeys.IsChecked = true;
            await Pump(w, 60);
        }

        // Per-file style AND edit isolation when switching files
        int file1EditedHits = artA.Plans[0].Hits.Count;
        ComboBox fileStyleA = viewA.Get<ComboBox>("FileStyle");
        fileStyleA.SelectedIndex = 3; // file 0 custom style
        await Pump(w, 60);
        ListBox queueA = viewA.Get<ListBox>("Queue");
        queueA.SelectedIndex = 1;
        for (int wait = 0; wait < 80 && artA.IsLoadingDocument; wait++)
            await Pump(w, 50);
        await Pump(w, 120);
        AssertEqual(0, fileStyleA.SelectedIndex, "Switching to file 2 isolates per-file style (no leakage)");
        AssertEqual(hitsBefore, artA.Plans[0].Hits.Count, "File 2 edits are isolated from File 1");
        queueA.SelectedIndex = 0;
        for (int wait = 0; wait < 80 && artA.IsLoadingDocument; wait++)
            await Pump(w, 50);
        await Pump(w, 120);
        AssertEqual(3, fileStyleA.SelectedIndex, "Switching back to file 1 restores its per-file style");
        AssertEqual(file1EditedHits, artA.Plans[0].Hits.Count, "Switching back to file 1 preserves its lasso edit");
        viewA.Undo();
        await Pump(w, 60);
        AssertEqual(hitsBefore, artA.Plans[0].Hits.Count, "File 1 undo works after switching back");

        // Left & Right panel independent collapse
        viewA.SetQueuePanelOpen(false, false);
        await Pump(w, 40);
        Assert(!viewA.IsQueuePanelOpen && viewA.IsParamsPanelOpen, "Left queue panel collapsed independently");
        viewA.SetParamsPanelOpen(false, false);
        await Pump(w, 40);
        Assert(!viewA.IsQueuePanelOpen && !viewA.IsParamsPanelOpen, "Right params panel collapsed independently");
        viewA.SetQueuePanelOpen(true, false);
        viewA.SetParamsPanelOpen(true, false);
        await Pump(w, 60);

        // -------------------- E. Standalone Settings & Default Isolation (A/B/C) --------------------
        // Default 20x -> A changes to 10x -> new B is still 20x -> A clicks "设为默认" -> new C is 10x, B stays 20x
        ComboBox scaleA = viewA.Get<ComboBox>("Scale");
        scaleA.SelectedIndex = 1; // 10x
        await Pump(w, 60);
        AssertEqual(10, artA.BatchSettings.Scale, "Task A changed to 10x");

        ExtractorSession artB = studio.CreateNewTask("art", null) as ExtractorSession;
        await Pump(w, 100);
        Assert(artB != null && artB.TaskId != artA.TaskId, "Created isolated Extractor task B");
        AssertEqual(20, artB.BatchSettings.Scale, "Task B still starts at default 20x while A is 10x");

        // Set A as default
        SettingsValidationResult setDefRes = artA.SaveCurrentAsPluginDefaults();
        Assert(setDefRes != null && setDefRes.IsValid, "Task A '设为默认' saved 10x as plugin default");

        ExtractorSession artC = studio.CreateNewTask("art", null) as ExtractorSession;
        await Pump(w, 100);
        AssertEqual(10, artC.BatchSettings.Scale, "New Task C reads updated default 10x");
        AssertEqual(20, artB.BatchSettings.Scale, "Existing Task B remains isolated at 20x");

        // Open standalone SettingsWindow: movable, resizable, invalid config blocked
        studio.OpenSettings(SettingsWindow.SectionPlugins, "art");
        await Pump(w, 150);
        SettingsWindow sw = studio.ActiveSettingsWindow;
        Assert(sw != null && sw.IsLoaded, "Standalone SettingsWindow opened");
        Assert(sw.ResizeMode == ResizeMode.CanResize || sw.ResizeMode == ResizeMode.CanResizeWithGrip, "SettingsWindow is resizable");
        double origLeft = sw.Left;
        double origW = sw.Width;
        sw.Left = origLeft + 25;
        sw.Width = origW + 30;
        await Pump(w, 40);
        Assert(Math.Abs(sw.Left - (origLeft + 25)) < 1.0 && Math.Abs(sw.Width - (origW + 30)) < 1.0, "SettingsWindow can move and resize");

        // Test invalid config in SettingsWindow AI Connection section does not overwrite
        string prevBaseUrl = studio.settings.BaseUrl;
        sw.NavigateTo(SettingsWindow.SectionAiConnection, null);
        await Pump(w, 80);
        TextBox baseUrlBox = sw.Get<TextBox>("AiBaseUrlBox");
        if (baseUrlBox != null)
        {
            baseUrlBox.Text = "invalid://bad host";
            await Pump(w, 50);
            bool saved = sw.TrySaveAll();
            Assert(!saved, "SettingsWindow rejected invalid BaseUrl");
            AssertEqual(prevBaseUrl, studio.settings.BaseUrl, "SettingsWindow did not overwrite original BaseUrl on invalid save");
            Button discardBtn = sw.Get<Button>("DiscardBtn");
            if (discardBtn != null)
            {
                discardBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Pump(w, 40);
            }
            else
            {
                baseUrlBox.Text = prevBaseUrl;
                await Pump(w, 40);
            }
        }
        sw.Close();
        await Pump(w, 80);

        // Reset art default back to 20x for clean state
        studio.settings.ResetPluginDefaults("art", false);

        // -------------------- F. Tabs & Split-Pane Scenarios --------------------
        TabSplitHost host = studio.TabHost;
        Assert(host != null, "TabSplitHost available");

        // Sidebar single click returns to most recent task of tool (not spawning a duplicate)
        int artCountBefore = studio.pluginManager.GetSessionsByPlugin("art").Count;
        IToolTaskSession focusedArt = studio.OpenOrFocusTool("art");
        await Pump(w, 60);
        AssertEqual(artCountBefore, studio.pluginManager.GetSessionsByPlugin("art").Count, "Single-click tool focuses most recent task without creating duplicate");
        AssertEqual(artC.TaskId, focusedArt.TaskId, "Focused most recent art task C");

        // Split two Extractor batches A and B side by side
        TabItemModel tabA = host.FindTab(artA.TaskId);
        TabItemModel tabB = host.FindTab(artB.TaskId);
        TabItemModel tabProof = host.FindTab(proofSess.TaskId);
        Assert(tabA != null && tabB != null && tabProof != null, "Found tabs for artA, artB, proof");
        object viewInstanceA = tabA.View;
        object viewInstanceB = tabB.View;

        host.ActivateTab(tabA.Id, 0);
        host.SetSplitMode(SplitLayoutMode.Horizontal, tabB, 0.5);
        await Pump(w, 120);
        AssertEqual(SplitLayoutMode.Horizontal, host.Mode, "Horizontal split active");
        AssertEqual(tabA.Id, host.Pane0Tab.Id, "Left pane holds artA");
        AssertEqual(tabB.Id, host.Pane1Tab.Id, "Right pane holds artB");

        // Right pane B changes scale to 5x, switches right pane to Proof, then switches back to B -> still 5x & same instance!
        artB.ExtractorView.Get<ComboBox>("Scale").SelectedIndex = 2; // 5x
        await Pump(w, 60);
        AssertEqual(5, artB.BatchSettings.Scale, "Right pane artB changed to 5x");

        host.ActivateTab(tabProof.Id, 1);
        await Pump(w, 80);
        AssertEqual(tabProof.Id, host.Pane1Tab.Id, "Right pane switched to Proof");
        AssertEqual(tabA.Id, host.Pane0Tab.Id, "Left pane artA untouched during right pane switch");

        host.ActivateTab(tabB.Id, 1);
        await Pump(w, 80);
        AssertEqual(5, artB.BatchSettings.Scale, "Returning to right pane artB retains 5x scale");
        Assert(object.ReferenceEquals(viewInstanceB, tabB.View), "artB View instance preserved without copy/restart");
        Assert(object.ReferenceEquals(viewInstanceA, tabA.View), "artA View instance preserved without copy/restart");

        // Reorder tabs, swap panes, vertical split, equalize, merge back to single
        int idxBefore = host.Tabs.IndexOf(tabB);
        int targetIdx = idxBefore > 1 ? 1 : host.Tabs.Count - 1;
        host.ReorderTab(tabB.Id, targetIdx);
        await Pump(w, 40);
        AssertEqual(targetIdx, host.Tabs.IndexOf(tabB), "Tab reorder moved tabB to target index");

        host.SwapPanes();
        await Pump(w, 60);
        AssertEqual(tabB.Id, host.Pane0Tab.Id, "SwapPanes swapped pane0 and pane1");
        AssertEqual(tabA.Id, host.Pane1Tab.Id, "SwapPanes put artA in pane1");

        host.SetSplitRatio(0.62);
        await Pump(w, 40);
        Assert(Math.Abs(host.SplitRatio - 0.62) < 0.02, "Split ratio adjusted to 0.62");

        host.SetSplitMode(SplitLayoutMode.Vertical, tabA, 0.55);
        await Pump(w, 80);
        AssertEqual(SplitLayoutMode.Vertical, host.Mode, "Vertical split mode active");
        Assert(object.ReferenceEquals(viewInstanceA, tabA.View) && object.ReferenceEquals(viewInstanceB, tabB.View), "Vertical split preserved live views");

        host.EqualizePanes();
        await Pump(w, 40);
        Assert(Math.Abs(host.SplitRatio - 0.5) < 0.02, "EqualizePanes restored 0.5 ratio");

        // -------------------- G. Built-in Help & F1 Split Restore Scenarios --------------------
        // Case 1: Existing split (Horizontal, ratio 0.64, Pane0=sn, Pane1=proof) -> F1 on Pane0(sn) temporarily uses Pane1 for Help -> closing Help restores Pane1=proof & ratio 0.64!
        TabItemModel tabSn = host.FindTab(snSess.TaskId);
        host.ActivateTab(tabSn.Id, 0);
        host.SetSplitMode(SplitLayoutMode.Horizontal, tabProof, 0.64);
        host.FocusPane(0);
        await Pump(w, 100);
        AssertEqual(tabSn.Id, host.Pane0Tab.Id, "Before F1: Pane0 is Serial");
        AssertEqual(tabProof.Id, host.Pane1Tab.Id, "Before F1: Pane1 is Proof");

        studio.OpenContextualHelp();
        await Pump(w, 140);
        Assert(host.Mode == SplitLayoutMode.Horizontal, "F1 kept horizontal split");
        AssertEqual(tabSn.Id, host.Pane0Tab.Id, "F1 preserved active Serial tool in Pane0");
        Assert(host.Pane1Tab != null && host.Pane1Tab.IsHelpTab, "F1 temporarily placed Help tab in Pane1");
        Assert(studio.ActiveHelpView != null && studio.ActiveHelpView.CurrentTopicId.StartsWith("serial", StringComparison.OrdinalIgnoreCase), "F1 navigated Help to serial topic (" + (studio.ActiveHelpView != null ? studio.ActiveHelpView.CurrentTopicId : "null") + ")");

        // Repeat F1 reuses the exact same Help tab (no duplicate)
        int helpTabsBefore = host.Tabs.Count(t => t.IsHelpTab);
        string helpTabId = host.Pane1Tab.Id;
        studio.OpenContextualHelp();
        await Pump(w, 80);
        AssertEqual(helpTabsBefore, host.Tabs.Count(t => t.IsHelpTab), "Repeated F1 reuses single Help tab");
        AssertEqual(helpTabId, host.Pane1Tab.Id, "Repeated F1 kept same Help tab Id");

        // Close Help -> restores original Pane1 (Proof) and split ratio (0.64)
        host.CloseTab(helpTabId, true);
        await Pump(w, 120);
        AssertEqual(SplitLayoutMode.Horizontal, host.Mode, "Closing Help restored Horizontal split");
        AssertEqual(tabSn.Id, host.Pane0Tab.Id, "Closing Help kept Pane0 Serial");
        AssertEqual(tabProof.Id, host.Pane1Tab.Id, "Closing Help restored original Pane1 Proof");
        Assert(Math.Abs(host.SplitRatio - 0.64) < 0.03, "Closing Help restored original split ratio (~0.64, actual=" + host.SplitRatio.ToString("0.00") + ")");

        // Case 2: Single pane -> F1 auto-splits -> closing Help returns to single pane
        host.SetSplitMode(SplitLayoutMode.Single);
        host.ActivateTab(tabProof.Id, 0);
        await Pump(w, 80);
        studio.OpenContextualHelp();
        await Pump(w, 120);
        AssertEqual(SplitLayoutMode.Horizontal, host.Mode, "F1 in single pane auto-splits horizontally");
        AssertEqual(tabProof.Id, host.Pane0Tab.Id, "F1 kept Proof in left pane");
        Assert(host.Pane1Tab != null && host.Pane1Tab.IsHelpTab, "F1 opened Help in right pane");
        AssertEqual("proof", studio.ActiveHelpView.CurrentTopicId, "F1 in Proof auto-navigated to proof topic");
        host.CloseTab(host.Pane1Tab.Id, true);
        await Pump(w, 100);
        AssertEqual(SplitLayoutMode.Single, host.Mode, "Closing F1 Help from single-pane state restores Single mode");
        AssertEqual(tabProof.Id, host.Pane0Tab.Id, "Restored Proof as active single pane");

        // Clean up extra tasks
        studio.CloseTask(artA.TaskId);
        studio.CloseTask(artB.TaskId);
        studio.CloseTask(artC.TaskId);
        studio.CloseTask(snSess.TaskId);
        studio.CloseTask(proofSess.TaskId);
        await Pump(w, 60);
    }

    private static string CollectTextBlocksText(DependencyObject root)
    {
        StringBuilder sb = new StringBuilder();
        CollectTextRecursive(root, sb);
        return sb.ToString();
    }

    private static void CollectTextRecursive(DependencyObject node, StringBuilder sb)
    {
        if (node == null) return;
        TextBlock tb = node as TextBlock;
        if (tb != null && !string.IsNullOrEmpty(tb.Text))
        {
            sb.Append(tb.Text);
            sb.Append(' ');
        }
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
            CollectTextRecursive(VisualTreeHelper.GetChild(node, i), sb);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            _workDir = args.Length > 0 ? args[0] : Path.GetFullPath("验收1.0");
            Directory.CreateDirectory(_workDir);

            string isoCfgDir = Path.Combine(_workDir, "_iso_cfg_60_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(isoCfgDir);
            Environment.SetEnvironmentVariable(SettingsStore.EnvConfigDir, isoCfgDir);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, null);
            Environment.SetEnvironmentVariable(SettingsStore.EnvSettingsPath, null);

            TestSettingsMigrationAndValidation();

            Application app = new Application();
            app.DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs e)
            {
                Console.Error.WriteLine("UNHANDLED UI EXCEPTION: " + e.Exception);
                app.Shutdown(3);
            };

            Studio studio = new Studio();
            studio.settings.ReduceMotion = true;
            Window w = studio.win;
            w.ShowInTaskbar = false;

            int exitCode = 0;
            w.ContentRendered += async delegate (object s, EventArgs e)
            {
                if (w.Tag != null) return;
                w.Tag = 1;
                try
                {
                    await RunLiveStudioScenarios(studio, w);
                    Console.WriteLine("ALL 6.0-FLASH ACCEPTANCE SCENARIOS PASSED (" + _passed + " assertions)");
                    w.Close();
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.ToString());
                    exitCode = 2;
                    app.Shutdown(2);
                }
            };

            int runCode = app.Run(w);
            return exitCode != 0 ? exitCode : runCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}
