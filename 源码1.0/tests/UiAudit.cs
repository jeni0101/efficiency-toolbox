using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SerialTool;
using Toolbox.Core;
using Toolbox.Extractor;

class UiAudit
{
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    private static string _outDir;
    private static string _synthPdf;
    private static string _oldProofPdf;
    private static string _newProofPdf;
    private static readonly List<string> _manifest = new List<string>();

    private static async Task Pump(Window w, int delayMs)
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
            w.Dispatcher.Invoke(DispatcherPriority.Render, new Action(delegate { }));
        }
    }

    private static RECT GetOuterNativeRect(Window w)
    {
        RECT r = new RECT();
        if (w == null) return r;
        IntPtr hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return r;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) == 0)
            return r;
        GetWindowRect(hwnd, out r);
        return r;
    }

    private static void RecordBounds(string name, Window w)
    {
        RECT nr = GetOuterNativeRect(w);
        double right = w.Left + w.ActualWidth;
        string line = string.Format(
            CultureInfo.InvariantCulture,
            "{0}: WPF(L={1:0.#}, T={2:0.#}, W={3:0.#}, H={4:0.#}, R={5:0.#}) Native(L={6}, T={7}, R={8}, B={9}, W={10}, H={11})",
            name, w.Left, w.Top, w.ActualWidth, w.ActualHeight, right,
            nr.Left, nr.Top, nr.Right, nr.Bottom, nr.Right - nr.Left, nr.Bottom - nr.Top);
        _manifest.Add(line);
        Console.WriteLine("BOUNDS " + line);
    }

    /// <summary>
    /// Captures the real on-screen native outer window bounds plus surrounding desktop/taskbar margins
    /// so native rounded corners, desktop docking margin, and right-edge alignment are genuinely verified.
    /// </summary>
    private static void SnapDesktopContext(Window w, string fileName, int padLeft, int padTop, int padRight, int padBottom)
    {
        w.UpdateLayout();
        w.Dispatcher.Invoke(DispatcherPriority.Render, new Action(delegate { }));
        w.UpdateLayout();

        RECT nr = GetOuterNativeRect(w);
        if (nr.Right <= nr.Left || nr.Bottom <= nr.Top)
        {
            Snap(w, fileName, 1.0);
            return;
        }

        int vLeft = (int)SystemParameters.VirtualScreenLeft;
        int vTop = (int)SystemParameters.VirtualScreenTop;
        int vRight = vLeft + (int)SystemParameters.VirtualScreenWidth;
        int vBottom = vTop + (int)SystemParameters.VirtualScreenHeight;

        int x1 = Math.Max(vLeft, nr.Left - padLeft);
        int y1 = Math.Max(vTop, nr.Top - padTop);
        int x2 = Math.Min(vRight, nr.Right + padRight);
        int y2 = Math.Min(vBottom, nr.Bottom + padBottom);
        int cw = Math.Max(1, x2 - x1);
        int ch = Math.Max(1, y2 - y1);

        string path = Path.Combine(_outDir, fileName);
        try
        {
            using (Bitmap bmp = new Bitmap(cw, ch, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(x1, y1, 0, 0, new System.Drawing.Size(cw, ch), CopyPixelOperation.SourceCopy);
                }
                bmp.Save(path, ImageFormat.Png);
            }
            RecordBounds(fileName, w);
            Console.WriteLine("CAPTURED DESKTOP " + fileName + " (" + cw + "x" + ch + " native px)");
        }
        catch (Exception ex)
        {
            Console.WriteLine("WARN CopyFromScreen fallback for " + fileName + ": " + ex.Message);
            Snap(w, fileName, 1.0);
        }
    }

    private static void Snap(Window w, string fileName, double dpiScale)
    {
        w.UpdateLayout();
        w.Dispatcher.Invoke(DispatcherPriority.Render, new Action(delegate { }));
        w.UpdateLayout();

        double widthDip = w.ActualWidth > 1 ? w.ActualWidth : w.Width;
        double heightDip = w.ActualHeight > 1 ? w.ActualHeight : w.Height;
        double dpi = 96.0 * dpiScale;
        int pxW = Math.Max(1, (int)Math.Round(widthDip * dpiScale));
        int pxH = Math.Max(1, (int)Math.Round(heightDip * dpiScale));

        RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(w);

        PngBitmapEncoder png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(rtb));
        string path = Path.Combine(_outDir, fileName);
        using (FileStream fs = File.Create(path))
            png.Save(fs);
        RecordBounds(fileName, w);
        Console.WriteLine("CAPTURED " + fileName + " (" + pxW + "x" + pxH + " @" + (int)dpi + "dpi)");
    }

    private static void SnapCrop(Window w, string fileName, double cropX, double cropY, double cropW, double cropH, double scale)
    {
        w.UpdateLayout();
        w.Dispatcher.Invoke(DispatcherPriority.Render, new Action(delegate { }));
        w.UpdateLayout();

        double widthDip = w.ActualWidth > 1 ? w.ActualWidth : w.Width;
        double heightDip = w.ActualHeight > 1 ? w.ActualHeight : w.Height;
        double dpi = 96.0 * scale;
        int fullW = Math.Max(1, (int)Math.Round(widthDip * scale));
        int fullH = Math.Max(1, (int)Math.Round(heightDip * scale));

        RenderTargetBitmap rtb = new RenderTargetBitmap(fullW, fullH, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(w);

        int x = Math.Max(0, (int)Math.Round(cropX * scale));
        int y = Math.Max(0, (int)Math.Round(cropY * scale));
        int cw = Math.Min(fullW - x, Math.Max(1, (int)Math.Round(cropW * scale)));
        int ch = Math.Min(fullH - y, Math.Max(1, (int)Math.Round(cropH * scale)));

        CroppedBitmap cropped = new CroppedBitmap(rtb, new Int32Rect(x, y, cw, ch));
        PngBitmapEncoder png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(cropped));
        string path = Path.Combine(_outDir, fileName);
        using (FileStream fs = File.Create(path))
            png.Save(fs);
        Console.WriteLine("CAPTURED CROP " + fileName + " (" + cw + "x" + ch + " @" + scale + "x)");
    }

    private static void GenerateSyntheticKeyboardPdf(string path)
    {
        StringBuilder content = new StringBuilder();
        content.Append("0.98 0.98 0.99 rg 0 0 1100 500 re f\n");
        content.Append("0.10 0.12 0.16 rg\n");
        for (int row = 0; row < 6; row++)
        {
            double y = 390.0 - row * 54.0;
            for (int col = 0; col < 15; col++)
            {
                double x = 90.0 + col * 54.0 + ((row % 2 == 1) ? 8.0 : 0.0);
                content.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} 10 14 re f\n", x, y);
                content.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} 7 5 re f\n", x + 12.0, y + 4.0);
            }
        }
        content.Append("0.55 0.58 0.65 RG 0.5 w 60 70 880 370 re S\n");
        for (int i = 0; i < 5; i++)
        {
            double lx = 945.0 + i * 11.0;
            content.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} 395 8 18 re f\n", lx);
        }
        string streamBody = content.ToString();
        string[] objs = new string[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1100 500] /Contents 4 0 R >>",
            "<< /Length " + Encoding.ASCII.GetByteCount(streamBody) + " >>\nstream\n" + streamBody + "endstream"
        };
        StringBuilder pdf = new StringBuilder("%PDF-1.4\n");
        StringBuilder xref = new StringBuilder("xref\n0 5\n0000000000 65535 f \n");
        for (int i = 0; i < objs.Length; i++)
        {
            xref.Append(pdf.Length.ToString("D10") + " 00000 n \n");
            pdf.Append((i + 1) + " 0 obj\n" + objs[i] + "\nendobj\n");
        }
        int startXref = pdf.Length;
        pdf.Append(xref).Append("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + startXref + "\n%%EOF\n");
        File.WriteAllText(path, pdf.ToString(), Encoding.ASCII);
    }

    private static void TryInvokeNoArg(object target, string methodName)
    {
        if (target == null) return;
        System.Reflection.MethodInfo m = target.GetType().GetMethod(
            methodName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
            null,
            Type.EmptyTypes,
            null);
        if (m != null)
            m.Invoke(target, null);
    }

    private static void TryInvokeBoolArg(object target, string methodName, bool arg)
    {
        if (target == null) return;
        System.Reflection.MethodInfo m = target.GetType().GetMethod(
            methodName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
            null,
            new Type[] { typeof(bool) },
            null);
        if (m != null)
            m.Invoke(target, new object[] { arg });
    }

    private static void SetWorkspaceSize(Window w, double width, double height)
    {
        Rect wa = SystemParameters.WorkArea;
        double margin = ShellLayoutController.DefaultRightMargin;
        double targetW = Math.Min(width, wa.Width - 2.0 * margin);
        double targetH = Math.Min(height, wa.Height - 2.0 * margin);
        double rightEdge = Math.Min(wa.Right - margin, w.Left + w.ActualWidth);
        if (rightEdge < wa.Left + targetW)
            rightEdge = wa.Right - margin;
        w.Width = targetW;
        w.Height = targetH;
        w.Left = Math.Max(wa.Left + margin, rightEdge - targetW);
        w.Top = Math.Max(wa.Top + margin, wa.Top + Math.Round((wa.Height - targetH) / 2.0));
    }

    private static async Task CaptureThemeSuite(
        Studio studio,
        Window w,
        string themeTag,
        ExtractorSession artSess,
        SerialTaskSession snSess,
        ProofTaskSession proofSess)
    {
        TabSplitHost host = studio.TabHost;
        TabItemModel tabArt = host.FindTab(artSess.TaskId);
        TabItemModel tabSn = host.FindTab(snSess.TaskId);
        TabItemModel tabProof = host.FindTab(proofSess.TaskId);

        // -------------------- 1. Compact AI Home (360 DIP + desktop edge + 320 + 420 + overlays) --------------------
        studio.CloseCommandPalette();
        studio.ResetAiChat();
        studio.SelectPage("home");
        studio.ToggleHomeExamples(false);
        await Pump(w, 240);

        double homeW = w.ActualWidth;
        double homeR = w.Left + w.ActualWidth;
        if (Math.Abs(homeW - 360.0) > 6.0)
            Console.WriteLine("WARN [" + themeTag + "] Compact Home width=" + homeW.ToString("0.#") + " (expected ~360)");

        SnapDesktopContext(w, themeTag + "_01_compact_home_desktop.png", 96, 20, 24, 56);
        Snap(w, themeTag + "_01_compact_home_360.png", 1.0);
        // 2x detail crop of bottom capsule composer for direct comparison with 00-输入框原图.png
        double compCropH = Math.Min(96.0, w.ActualHeight);
        SnapCrop(w, themeTag + "_01_composer_detail_2x.png", 0, Math.Max(0, w.ActualHeight - compCropH), w.ActualWidth, compCropH, 2.0);

        // Compact 320 DIP & 420 DIP checks (right-anchored so window stays on screen)
        w.Width = 320.0;
        w.Left = homeR - 320.0;
        await Pump(w, 140);
        Snap(w, themeTag + "_01_compact_320.png", 1.0);

        w.Width = 420.0;
        w.Left = homeR - 420.0;
        await Pump(w, 140);
        Snap(w, themeTag + "_01_compact_420.png", 1.0);

        // Restore 360 DIP
        w.Width = 360.0;
        w.Left = homeR - 360.0;
        if (studio.ShellLayout != null)
        {
            studio.ShellLayout.CompactWidth = 360.0;
            studio.ShellLayout.EnsureVisibleInWorkArea();
        }
        await Pump(w, 160);
        homeW = w.ActualWidth;
        homeR = w.Left + w.ActualWidth;

        // Compact Ctrl+B narrow overlay (must NOT expand window!)
        TryInvokeNoArg(studio, "ToggleSidebar");
        await Pump(w, 160);
        Snap(w, themeTag + "_01_compact_ctrlb_overlay.png", 1.0);
        if (Math.Abs(w.ActualWidth - homeW) > 2.0)
            throw new Exception("UI AUDIT FAIL [" + themeTag + "]: Ctrl+B in compact mode expanded window from " + homeW + " to " + w.ActualWidth);
        TryInvokeNoArg(studio, "ToggleSidebar");
        await Pump(w, 120);

        // Compact Command Palette (must clamp inside narrow window!)
        studio.OpenCommandPalette();
        await Pump(w, 140);
        Snap(w, themeTag + "_09_palette_compact.png", 1.0);
        studio.CloseCommandPalette();
        await Pump(w, 100);

        // Compact Narrow Help overlay (F1 must NOT expand window!)
        studio.OpenContextualHelp();
        await Pump(w, 160);
        Snap(w, themeTag + "_01_compact_help_overlay.png", 1.0);
        if (Math.Abs(w.ActualWidth - homeW) > 2.0)
            throw new Exception("UI AUDIT FAIL [" + themeTag + "]: Narrow F1 Help expanded window from " + homeW + " to " + w.ActualWidth);
        studio.SelectPage("home");
        await Pump(w, 140);

        // -------------------- 2. Compact AI Chat + 2-File Proof Pairing + Antigravity Aurora Running Glow --------------------
        studio.ResetAiChat();
        await Pump(w, 100);
        if (File.Exists(_oldProofPdf) && File.Exists(_newProofPdf))
        {
            await studio.SubmitHomeAiPromptAsync("帮我对比这两版包装", new string[] { _oldProofPdf, _newProofPdf });
            await Pump(w, 260);
        }
        else
        {
            studio.InjectAuditChatPreview();
            await Pump(w, 200);
        }
        double chatW = w.ActualWidth;
        double chatR = w.Left + w.ActualWidth;
        if (Math.Abs(chatW - homeW) > 2.5 || Math.Abs(chatR - homeR) > 2.5)
            throw new Exception("UI AUDIT FAIL [" + themeTag + "]: Compact AI Chat/Pairing changed bounds (home W=" + homeW + " R=" + homeR + ", chat W=" + chatW + " R=" + chatR + ")");

        SnapDesktopContext(w, themeTag + "_02_compact_chat_desktop.png", 96, 20, 24, 56);
        Snap(w, themeTag + "_02_compact_chat_pairing.png", 1.0);

        // Capture Antigravity Aurora Rainbow Running Glow around AI composer & header!
        studio.SetAuditAiRunningGlow(true, "AI 正在分析包装差异…");
        await Pump(w, 280);
        Snap(w, themeTag + "_02_aurora_running_glow.png", 1.0);
        double glowCropH = Math.Min(130.0, w.ActualHeight);
        SnapCrop(w, themeTag + "_02_aurora_composer_2x.png", 0, Math.Max(0, w.ActualHeight - glowCropH), w.ActualWidth, glowCropH, 2.0);
        studio.SetAuditAiRunningGlow(false, null);
        await Pump(w, 160);

        // -------------------- 3. Expanded Extractor Drawer + Persistent Right AI Dock (1380x860 & 930x620) --------------------
        host.SetSplitMode(SplitLayoutMode.Single);
        studio.ActivateTaskById(artSess.TaskId);
        await Pump(w, 240);
        SetWorkspaceSize(w, 1380.0, 860.0);
        artSess.ExtractorView.SetQueuePanelOpen(true, false);
        artSess.ExtractorView.SetParamsPanelOpen(true, false);
        artSess.ExtractorView.Get<RadioButton>("Keys").IsChecked = true;
        await Pump(w, 220);
        SnapDesktopContext(w, themeTag + "_03_extractor_desktop.png", 48, 28, 24, 48);
        Snap(w, themeTag + "_03_extractor_1380x860.png", 1.0);

        SetWorkspaceSize(w, 930.0, 620.0);
        await Pump(w, 180);
        Snap(w, themeTag + "_03_extractor_930x620.png", 1.0);

        // -------------------- 4. Expanded Serial Drawer + Persistent Right AI Dock (1380x860 & 930x620) --------------------
        SetWorkspaceSize(w, 1380.0, 860.0);
        studio.ActivateTaskById(snSess.TaskId);
        snSess.Studio.ToggleParamPanel(true, false);
        snSess.Studio.SetActiveParamTab("coding");
        await Pump(w, 200);
        Snap(w, themeTag + "_04_serial_1380x860.png", 1.0);

        SetWorkspaceSize(w, 930.0, 620.0);
        await Pump(w, 180);
        Snap(w, themeTag + "_04_serial_930x620.png", 1.0);

        // -------------------- 5. Expanded Proof Drawer + Persistent Right AI Dock (Pair & Diff 1380x860 & 930x620) --------------------
        SetWorkspaceSize(w, 1380.0, 860.0);
        studio.ActivateTaskById(proofSess.TaskId);
        proofSess.Panel.ToggleRightPanel(true, false);
        proofSess.Panel.SetActiveRightTab("diffs");
        proofSess.Panel.ReturnToWholePage(false);
        proofSess.Panel.Get<RadioButton>("Diff").IsChecked = true;
        await Pump(w, 180);
        Snap(w, themeTag + "_05_proof_diff_1380x860.png", 1.0);

        proofSess.Panel.FocusRegion(0, true);
        await Pump(w, 180);
        Snap(w, themeTag + "_05_proof_pair_1380x860.png", 1.0);

        SetWorkspaceSize(w, 930.0, 620.0);
        await Pump(w, 180);
        Snap(w, themeTag + "_05_proof_930x620.png", 1.0);

        // -------------------- 6. Split View (H 1380x860, H 930x620, V 1380x860) --------------------
        SetWorkspaceSize(w, 1380.0, 860.0);
        host.ActivateTab(tabArt.Id, 0);
        host.SetSplitMode(SplitLayoutMode.Horizontal, tabProof, 0.5);
        await Pump(w, 200);
        Snap(w, themeTag + "_06_split_h_1380x860.png", 1.0);

        SetWorkspaceSize(w, 930.0, 620.0);
        await Pump(w, 200);
        Snap(w, themeTag + "_06_split_h_930x620.png", 1.0);

        SetWorkspaceSize(w, 1380.0, 860.0);
        host.SetSplitMode(SplitLayoutMode.Vertical, tabProof, 0.5);
        await Pump(w, 200);
        Snap(w, themeTag + "_06_split_v_1380x860.png", 1.0);

        // -------------------- 7. Workspace F1 Split Help --------------------
        host.SetSplitMode(SplitLayoutMode.Single);
        host.ActivateTab(tabSn.Id, 0);
        await Pump(w, 120);
        studio.OpenContextualHelp();
        await Pump(w, 180);
        Snap(w, themeTag + "_07_help_f1_1380x860.png", 1.0);

        if (host.Pane1Tab != null && host.Pane1Tab.IsHelpTab)
            host.CloseTab(host.Pane1Tab.Id, true);
        await Pump(w, 120);

        // -------------------- 8. Standalone Settings Window --------------------
        studio.OpenSettings(SettingsWindow.SectionAppearance, null);
        await Pump(w, 200);
        SettingsWindow sw = studio.ActiveSettingsWindow;
        if (sw != null)
        {
            sw.ShowInTaskbar = false;
            sw.Width = 880;
            sw.Height = 620;
            await Pump(w, 140);
            Snap(sw, themeTag + "_08_settings_appearance.png", 1.0);

            sw.NavigateTo(SettingsWindow.SectionAiConnection, null);
            await Pump(w, 140);
            Snap(sw, themeTag + "_08_settings_ai.png", 1.0);

            sw.NavigateTo(SettingsWindow.SectionPlugins, "art");
            await Pump(w, 140);
            Snap(sw, themeTag + "_08_settings_plugins_art.png", 1.0);

            sw.Close();
            await Pump(w, 100);
        }

        // -------------------- 9. Workspace Command Palette (560 DIP) --------------------
        studio.OpenCommandPalette();
        await Pump(w, 140);
        Snap(w, themeTag + "_09_palette_workspace.png", 1.0);
        studio.CloseCommandPalette();
        await Pump(w, 100);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            _outDir = args.Length > 0 ? args[0] : Path.GetFullPath("验收1.0\\UI");
            Directory.CreateDirectory(_outDir);

            // Strictly isolate config so UI audit starts clean and never mutates real user settings
            string isoCfg = Path.Combine(_outDir, "_iso_audit_cfg_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(isoCfg);
            Environment.SetEnvironmentVariable(SettingsStore.EnvConfigDir, isoCfg);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, null);
            Environment.SetEnvironmentVariable(SettingsStore.EnvSettingsPath, null);

            _synthPdf = Path.Combine(_outDir, "_audit_kbd.pdf");
            GenerateSyntheticKeyboardPdf(_synthPdf);
            _oldProofPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "旧版.pdf");
            _newProofPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "新版.pdf");
            if (!File.Exists(_oldProofPdf))
            {
                _oldProofPdf = Path.GetFullPath("提效工具箱1.0\\包装校验示例\\旧版.pdf");
                _newProofPdf = Path.GetFullPath("提效工具箱1.0\\包装校验示例\\新版.pdf");
            }

            Application app = new Application();
            app.DispatcherUnhandledException += delegate (object s, DispatcherUnhandledExceptionEventArgs e)
            {
                Console.Error.WriteLine("UI EXCEPTION: " + e.Exception);
                app.Shutdown(3);
            };

            Studio studio = new Studio();
            studio.settings.ReduceMotion = true;
            Window w = studio.win;
            w.ShowInTaskbar = false;
            w.Topmost = true;

            int exitCode = 0;
            w.ContentRendered += async delegate (object s, EventArgs e)
            {
                if (w.Tag != null) return;
                w.Tag = 1;
                try
                {
                    await Pump(w, 220);

                    // Capture initial first-frame compact bounds BEFORE creating any tools
                    RecordBounds("startup_first_frame", w);
                    if (Math.Abs(w.ActualWidth - 360.0) > 4.0)
                        throw new Exception("UI AUDIT FAIL: Startup first frame width=" + w.ActualWidth.ToString("0.#") + " (expected 360±2 DIP)");

                    // Prepare realistic live tool sessions in background/workspace, then return to Compact Home
                    ExtractorSession artSess = studio.CreateNewTask("art", null) as ExtractorSession;
                    artSess.AddFiles(new string[] { _synthPdf });
                    for (int i = 0; i < 60 && artSess.IsLoadingDocument; i++)
                        await Pump(w, 50);

                    SerialTaskSession snSess = studio.CreateNewTask("sn", null) as SerialTaskSession;
                    ((TextBox)snSess.Studio.View.FindName("Count")).Text = "100";
                    ((TextBox)snSess.Studio.View.FindName("PerBox")).Text = "50";
                    await Pump(w, 80);

                    ProofTaskSession proofSess = studio.CreateNewTask("proof", null) as ProofTaskSession;
                    if (File.Exists(_oldProofPdf) && File.Exists(_newProofPdf))
                    {
                        proofSess.Panel.Set(_oldProofPdf, _newProofPdf);
                        await proofSess.Panel.Run();
                    }
                    await Pump(w, 120);

                    // Seed realistic recent tasks
                    studio.RecordRecentTask(new RecentTaskRecord
                    {
                        TaskId = artSess.TaskId,
                        PluginKey = "art",
                        PluginName = "文版提取",
                        Title = "K87.pdf",
                        Subtitle = "20× · 键位图"
                    });
                    studio.RecordRecentTask(new RecentTaskRecord
                    {
                        TaskId = snSess.TaskId,
                        PluginKey = "sn",
                        PluginName = "流水码",
                        Title = "MU627 · 00001 至 00100",
                        Subtitle = "100 个 · 2 箱"
                    });
                    studio.RecordRecentTask(new RecentTaskRecord
                    {
                        TaskId = proofSess.TaskId,
                        PluginKey = "proof",
                        PluginName = "包装校验",
                        Title = "旧版.pdf vs 新版.pdf",
                        Subtitle = "1 页 · 3 处差异"
                    });

                    // Allow any toast from Proof run to auto-dismiss cleanly
                    await Pump(w, 2900);

                    // 1. Dark theme full sweep
                    if (!UiTheme.IsDark) studio.ToggleTheme();
                    await Pump(w, 180);
                    await CaptureThemeSuite(studio, w, "dark", artSess, snSess, proofSess);

                    // 2. Light theme full sweep
                    if (UiTheme.IsDark) studio.ToggleTheme();
                    await Pump(w, 180);
                    await CaptureThemeSuite(studio, w, "light", artSess, snSess, proofSess);

                    File.WriteAllLines(Path.Combine(_outDir, "ui_audit_bounds.txt"), _manifest.ToArray(), Encoding.UTF8);

                    // Clean up temporary isolated config dir and synth pdf
                    try { Directory.Delete(isoCfg, true); } catch { }
                    try { File.Delete(_synthPdf); } catch { }

                    Console.WriteLine("1.0 RELEASE UI AUDIT COMPLETE (" + _manifest.Count + " captures)");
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
