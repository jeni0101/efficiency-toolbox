using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Toolbox.Core;
using Toolbox.PackagingDesign;

class PackagingDesignTest
{
    private static int _passed = 0;
    private static string _tempRoot;

    private static void Check(bool cond, string label)
    {
        if (!cond)
            throw new Exception("FAILED: " + label);
        _passed++;
        Console.WriteLine("OK [" + _passed + "] " + label);
    }

    private static void CheckEqual(object expected, object actual, string label)
    {
        if (!object.Equals(expected, actual))
            throw new Exception("FAILED: " + label + " (expected=" + (expected ?? "null") + ", actual=" + (actual ?? "null") + ")");
        _passed++;
        Console.WriteLine("OK [" + _passed + "] " + label);
    }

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
            w.Dispatcher.Invoke(DispatcherPriority.Background, new Action(delegate { }));
        }
    }

    private static byte[] MakeSyntheticPng(int width, int height, System.Drawing.Color fillColor, string label)
    {
        using (Bitmap bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        using (MemoryStream ms = new MemoryStream())
        {
            g.Clear(fillColor);
            using (SolidBrush br = new SolidBrush(System.Drawing.Color.FromArgb(240, 255, 255, 255)))
            using (System.Drawing.Pen pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(200, 40, 90, 220), 4f))
            using (Font f = new Font("Segoe UI", 16f, System.Drawing.FontStyle.Bold))
            {
                g.DrawRectangle(pen, 8, 8, width - 16, height - 16);
                g.DrawString(label ?? "TEST", f, br, 16f, 16f);
            }
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    private static FrameworkElement FindNamed(DependencyObject root, string name)
    {
        if (root == null || string.IsNullOrEmpty(name)) return null;
        FrameworkElement fe = root as FrameworkElement;
        if (fe != null && string.Equals(fe.Name, name, StringComparison.Ordinal))
            return fe;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            FrameworkElement hit = FindNamed(VisualTreeHelper.GetChild(root, i), name);
            if (hit != null) return hit;
        }
        return null;
    }

    // =========================================================================
    // 1. DPAPI Config Persistence, Masking & ReuseMainAiKey Isolation
    // =========================================================================
    private static void TestDpapiConfigStore()
    {
        string cfgDir = Path.Combine(_tempRoot, "dpapi_cfg");
        Directory.CreateDirectory(cfgDir);

        string prevCfg = Environment.GetEnvironmentVariable("TOOLBOX_CONFIG_DIR");
        string prevLocal = Environment.GetEnvironmentVariable("TOOLBOX_LOCALAPPDATA");
        Environment.SetEnvironmentVariable("TOOLBOX_CONFIG_DIR", cfgDir);
        Environment.SetEnvironmentVariable("TOOLBOX_LOCALAPPDATA", null);
        try
        {
            PackagingApiConfigStore def = PackagingApiConfigStore.Load();
            CheckEqual("GeminiNative", def.ProviderPreset, "[DPAPI] Default preset is GeminiNative");
            CheckEqual(ImageApiProtocol.GeminiNative, def.Protocol, "[DPAPI] Default protocol is GeminiNative");
            Check(!def.HasOwnApiKey(), "[DPAPI] Clean store has no own key");

            // Test all 5 presets
            PackagingProviderPresetInfo[] presets = PackagingApiConfigStore.GetPresets();
            CheckEqual(5, presets.Length, "[DPAPI] Exactly 5 provider presets available");
            def.ApplyPreset("DoubaoSeedream");
            CheckEqual(ImageApiProtocol.DoubaoSeedream, def.Protocol, "[DPAPI] ApplyPreset DoubaoSeedream");
            def.ApplyPreset("DashScopeWanx");
            CheckEqual(ImageApiProtocol.DashScopeWanx, def.Protocol, "[DPAPI] ApplyPreset DashScopeWanx");
            def.ApplyPreset("OpenAiCompat");
            CheckEqual(ImageApiProtocol.OpenAiCompat, def.Protocol, "[DPAPI] ApplyPreset OpenAiCompat");
            def.ApplyPreset("Custom");
            CheckEqual("Custom", def.ProviderPreset, "[DPAPI] ApplyPreset Custom");
            def.ApplyPreset("GeminiNative");

            // Encrypt secret via DPAPI and ensure plaintext NEVER appears on disk
            string secret = "AIzaSy-TestSecret-PackDesign-99887766";
            def.SetApiKey(secret);
            def.Save();
            string rawJson = File.ReadAllText(def.FilePath, Encoding.UTF8);
            Check(!rawJson.Contains(secret), "[DPAPI] Plaintext API key NEVER written to disk JSON");
            Check(rawJson.Contains("EncryptedApiKey"), "[DPAPI] EncryptedApiKey persisted to disk");

            PackagingApiConfigStore reloaded = PackagingApiConfigStore.Load();
            Check(reloaded.HasOwnApiKey(), "[DPAPI] Reloaded config reports HasOwnApiKey=true");
            CheckEqual(secret, reloaded.GetApiKey(), "[DPAPI] Reloaded DPAPI key decrypts exact secret");
            string masked = reloaded.GetMaskedApiKey();
            Check(!string.IsNullOrEmpty(masked) && !masked.Contains("TestSecret") && (masked.Contains("…") || masked.Contains("*") || masked.Contains("•") || masked.Contains("...")),
                "[DPAPI] Masked key hides middle characters (" + masked + ")");

            // ReuseMainAiKey fallback
            SettingsStore hostSettings = new SettingsStore(Path.Combine(cfgDir, "settings.json"));
            hostSettings.SetApiKey("sk-main-host-reusable-123456");
            reloaded.ClearApiKey();
            reloaded.ReuseMainAiKey = true;
            reloaded.Save();

            string srcLabel;
            string effective = reloaded.ResolveEffectiveApiKey(hostSettings, out srcLabel);
            CheckEqual("sk-main-host-reusable-123456", effective, "[DPAPI] ReuseMainAiKey resolves host SettingsStore key when own key empty");
            Check(reloaded.HasEffectiveApiKey(hostSettings), "[DPAPI] HasEffectiveApiKey true via ReuseMainAiKey");

            reloaded.ReuseMainAiKey = false;
            string noneKey = reloaded.ResolveEffectiveApiKey(hostSettings, out srcLabel);
            CheckEqual("", noneKey, "[DPAPI] ReuseMainAiKey=false returns empty key when own key cleared");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TOOLBOX_CONFIG_DIR", prevCfg);
            Environment.SetEnvironmentVariable("TOOLBOX_LOCALAPPDATA", prevLocal);
        }
    }

    // =========================================================================
    // 2. Real Local HttpListener Mock Server Tests for ALL 4 Protocols + Errors
    // =========================================================================
    private static async Task TestAllFourProtocolsWithLocalHttpListenerAsync()
    {
        byte[] sampleResultPng = MakeSyntheticPng(256, 256, System.Drawing.Color.FromArgb(20, 26, 42), "AI-OUT");
        string sampleResultB64 = Convert.ToBase64String(sampleResultPng);
        byte[] sampleRefPhoto = MakeSyntheticPng(128, 128, System.Drawing.Color.FromArgb(245, 247, 250), "PRODUCT");
        byte[] sampleLogo = MakeSyntheticPng(96, 48, System.Drawing.Color.FromArgb(37, 99, 235), "LOGO");
        byte[] sampleBlueprint = MakeSyntheticPng(160, 120, System.Drawing.Color.White, "BLUEPRINT");

        int port = 19200 + (Math.Abs(Guid.NewGuid().GetHashCode()) % 4000);
        string basePrefix = "http://127.0.0.1:" + port + "/";
        HttpListener listener = new HttpListener();
        listener.Prefixes.Add(basePrefix);
        listener.Start();

        bool geminiSawHeaderKey = false;
        bool geminiSawInlineData = false;
        bool openAiEditsSawMultipartRefs = false;
        bool openAiGenSawJson = false;
        bool openAiChatFallbackTriggered = false;
        bool seedreamSawBase64Refs = false;
        bool wanxSubmittedAsync = false;
        int wanxPollCount = 0;

        CancellationTokenSource serverCts = new CancellationTokenSource();
        Task serverLoop = Task.Run(async delegate
        {
            while (!serverCts.IsCancellationRequested)
            {
                HttpListenerContext ctx = null;
                try
                {
                    ctx = await listener.GetContextAsync().ConfigureAwait(false);
                }
                catch
                {
                    break;
                }

                try
                {
                    string path = ctx.Request.Url.AbsolutePath ?? "";
                    string method = ctx.Request.HttpMethod ?? "GET";
                    string auth = ctx.Request.Headers["Authorization"] ?? "";
                    string googKey = ctx.Request.Headers["x-goog-api-key"] ?? "";
                    string bodyText = "";
                    using (StreamReader sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                        bodyText = await sr.ReadToEndAsync().ConfigureAwait(false);

                    byte[] respBytes = null;
                    string contentType = "application/json";
                    int statusCode = 200;

                    if (path.StartsWith("/error401"))
                    {
                        statusCode = 401;
                        respBytes = Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"Invalid API key sk-top-secret-leak-check\"}}");
                    }
                    else if (path.StartsWith("/gemini/v1beta/models/") && path.EndsWith(":generateContent") && method == "POST")
                    {
                        geminiSawHeaderKey = (googKey == "gem-test-key");
                        geminiSawInlineData = bodyText.Contains("\"inlineData\"") && bodyText.Contains("\"responseModalities\"");
                        string json = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Gemini mockup ready\"},{\"inlineData\":{\"mimeType\":\"image/png\",\"data\":\"" + sampleResultB64 + "\"}}]}}]}";
                        respBytes = Encoding.UTF8.GetBytes(json);
                    }
                    else if (path.StartsWith("/gemini/v1beta/models/") && method == "GET")
                    {
                        if (googKey == "gem-test-key")
                            respBytes = Encoding.UTF8.GetBytes("{\"name\":\"models/gemini-2.5-flash-image\"}");
                        else
                        {
                            statusCode = 403;
                            respBytes = Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"Forbidden\"}}");
                        }
                    }
                    else if (path == "/openai/v1/models" && method == "GET")
                    {
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"id\":\"gpt-image-1\"}]}");
                    }
                    else if (path == "/openai/v1/images/edits" && method == "POST")
                    {
                        string ctHdr = ctx.Request.ContentType ?? "";
                        openAiEditsSawMultipartRefs = ctHdr.IndexOf("multipart/form-data", StringComparison.OrdinalIgnoreCase) >= 0
                            && (bodyText.Contains("name=\"image[]\"") || bodyText.Contains("name=image[]") || bodyText.Contains("filename="))
                            && (bodyText.Contains("name=\"prompt\"") || bodyText.Contains("name=prompt"));
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"b64_json\":\"" + sampleResultB64 + "\",\"revised_prompt\":\"openai edits ok\"}]}");
                    }
                    else if (path == "/openai/v1/images/generations" && method == "POST")
                    {
                        openAiGenSawJson = bodyText.Contains("\"model\"") && bodyText.Contains("\"prompt\"") && auth == "Bearer oai-test-key";
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"url\":\"" + basePrefix + "assets/out.png\"}]}");
                    }
                    else if (path == "/relay/v1/images/edits" && method == "POST")
                    {
                        statusCode = 404;
                        respBytes = Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"Not supported, use chat/completions\"}}");
                    }
                    else if (path == "/relay/v1/chat/completions" && method == "POST")
                    {
                        openAiChatFallbackTriggered = bodyText.Contains("\"image_url\"") && bodyText.Contains("data:image/png;base64,");
                        string dataUri = "data:image/png;base64," + sampleResultB64;
                        respBytes = Encoding.UTF8.GetBytes("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"已完成设计！![result](" + basePrefix + "assets/out.png)\",\"images\":[{\"image_url\":{\"url\":\"" + dataUri + "\"}}]}}]}");
                    }
                    else if (path == "/ark/api/v3/models" && method == "GET")
                    {
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"id\":\"doubao-seedream-4-5-251128\"}]}");
                    }
                    else if (path == "/ark/api/v3/images/generations" && method == "POST")
                    {
                        seedreamSawBase64Refs = auth == "Bearer ark-test-key"
                            && bodyText.Contains("\"image\":[")
                            && bodyText.Contains("data:image/png;base64,");
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"b64_json\":\"" + sampleResultB64 + "\"}]}");
                    }
                    else if (path == "/dashscope/compatible-mode/v1/models" && method == "GET")
                    {
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"id\":\"wan2.6-image\"}]}");
                    }
                    else if (path == "/dashscope/api/v1/services/aigc/multimodal-generation/generation" && method == "POST")
                    {
                        wanxSubmittedAsync = (ctx.Request.Headers["X-DashScope-Async"] == "enable")
                            && auth == "Bearer ds-test-key"
                            && bodyText.Contains("data:image/png;base64,");
                        respBytes = Encoding.UTF8.GetBytes("{\"output\":{\"task_id\":\"task_wanx_001\",\"task_status\":\"PENDING\"}}");
                    }
                    else if (path == "/dashscope/api/v1/tasks/task_wanx_001" && method == "GET")
                    {
                        wanxPollCount++;
                        if (wanxPollCount == 1)
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"output\":{\"task_id\":\"task_wanx_001\",\"task_status\":\"RUNNING\"}}");
                        }
                        else
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"output\":{\"task_id\":\"task_wanx_001\",\"task_status\":\"SUCCEEDED\",\"results\":[{\"url\":\"" + basePrefix + "assets/out.png\"}]}}");
                        }
                    }
                    else if (path == "/assets/out.png" && method == "GET")
                    {
                        contentType = "image/png";
                        respBytes = sampleResultPng;
                    }
                    else
                    {
                        statusCode = 404;
                        respBytes = Encoding.UTF8.GetBytes("{\"error\":\"unhandled path " + path + "\"}");
                    }

                    ctx.Response.StatusCode = statusCode;
                    ctx.Response.ContentType = contentType;
                    ctx.Response.ContentLength64 = respBytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(respBytes, 0, respBytes.Length).ConfigureAwait(false);
                    ctx.Response.Close();
                }
                catch
                {
                    try { ctx.Response.Close(); } catch { }
                }
            }
        });

        try
        {
            PackagingImageClient client = new PackagingImageClient();
            DielineDesignSnapshot mockSnap = new DielineDesignSnapshot
            {
                HasDieline = true,
                BoxCode = "HX1",
                BoxName = "薄卡反插",
                LengthMm = 120,
                WidthMm = 60,
                HeightMm = 160,
                FlatWidthMm = 375,
                FlatHeightMm = 312,
                PaperThicknessMm = 0.5,
                PaperName = "白卡纸",
                BlueprintPngBytes = sampleBlueprint
            };
            PackagingBrief brief = PackagingBrief.CreateDefaultForCategory("earbuds");

            List<ReferenceImageItem> refs = new List<ReferenceImageItem>
            {
                ReferenceImageItem.FromBytes(sampleRefPhoto, "image/png", ReferenceImageRole.ProductPhoto, "earbuds.png"),
                ReferenceImageItem.FromBytes(sampleLogo, "image/png", ReferenceImageRole.BrandLogo, "logo.png")
            };

            // Prompt builder verification
            string builtPrompt = PackagingImageClient.BuildPackagingPrompt(brief, mockSnap, PackagingGenerationMode.Studio3DMockup, refs);
            Check(builtPrompt.Contains("HX1") && builtPrompt.Contains("120") && builtPrompt.Contains("earbuds.png") && builtPrompt.Contains("logo.png"),
                "[API-MOCK] BuildPackagingPrompt includes box spec, dimensions, product brief & reference roles");

            // --- Protocol 1: GeminiNative ---
            PackagingApiConfigStore gemCfg = new PackagingApiConfigStore();
            gemCfg.ApplyPreset("GeminiNative");
            gemCfg.BaseUrl = basePrefix + "gemini";
            gemCfg.SetApiKey("gem-test-key");
            ConnectionTestResult gemTest = await client.TestConnectionAsync(gemCfg, null, CancellationToken.None);
            Check(gemTest.Success, "[API-MOCK] GeminiNative TestConnectionAsync succeeded");

            ImageGenerationResponse gemResp = await client.GenerateAsync(gemCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.Studio3DMockup,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(gemResp.Success && gemResp.Images.Count == 1 && gemResp.Images[0].Width == 256, "[API-MOCK] GeminiNative generated 256x256 PNG");
            Check(geminiSawHeaderKey && geminiSawInlineData, "[API-MOCK] GeminiNative sent x-goog-api-key header + inlineData reference images");

            // --- Protocol 2a: OpenAiCompat multipart /images/edits (with refs) ---
            PackagingApiConfigStore oaiCfg = new PackagingApiConfigStore();
            oaiCfg.ApplyPreset("OpenAiCompat");
            oaiCfg.BaseUrl = basePrefix + "openai/v1";
            oaiCfg.SetApiKey("oai-test-key");
            ConnectionTestResult oaiTest = await client.TestConnectionAsync(oaiCfg, null, CancellationToken.None);
            Check(oaiTest.Success, "[API-MOCK] OpenAiCompat TestConnectionAsync succeeded");

            ImageGenerationResponse oaiEditResp = await client.GenerateAsync(oaiCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.Studio3DMockup,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(oaiEditResp.Success && oaiEditResp.Images.Count == 1 && openAiEditsSawMultipartRefs,
                "[API-MOCK] OpenAiCompat /images/edits sent multipart/form-data image[] refs and parsed b64_json");

            // --- Protocol 2b: OpenAiCompat text-only /images/generations (with remote URL download) ---
            PackagingBrief noBlueBrief = brief.Clone();
            noBlueBrief.AttachDielineBlueprintAsRef = false;
            ImageGenerationResponse oaiGenResp = await client.GenerateAsync(oaiCfg, null, new ImageGenerationRequest
            {
                Brief = noBlueBrief,
                Dieline = mockSnap,
                ReferenceImages = new List<ReferenceImageItem>(),
                Mode = PackagingGenerationMode.Studio3DMockup,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(oaiGenResp.Success && oaiGenResp.Images.Count == 1 && openAiGenSawJson,
                "[API-MOCK] OpenAiCompat /images/generations downloaded image from returned URL");

            // --- Protocol 2c: OpenAiCompat relay 404 -> automatic /chat/completions fallback ---
            PackagingApiConfigStore relayCfg = new PackagingApiConfigStore();
            relayCfg.ApplyPreset("OpenAiCompat");
            relayCfg.BaseUrl = basePrefix + "relay/v1";
            relayCfg.SetApiKey("oai-relay-key");
            ImageGenerationResponse relayResp = await client.GenerateAsync(relayCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.Studio3DMockup,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(relayResp.Success && relayResp.Images.Count >= 1 && openAiChatFallbackTriggered,
                "[API-MOCK] OpenAiCompat auto-fell back from 404 /images/edits to /chat/completions with base64 refs");

            // --- Protocol 3: DoubaoSeedream (Volcengine Ark) ---
            PackagingApiConfigStore arkCfg = new PackagingApiConfigStore();
            arkCfg.ApplyPreset("DoubaoSeedream");
            arkCfg.BaseUrl = basePrefix + "ark/api/v3";
            arkCfg.SetApiKey("ark-test-key");
            ConnectionTestResult arkTest = await client.TestConnectionAsync(arkCfg, null, CancellationToken.None);
            Check(arkTest.Success, "[API-MOCK] DoubaoSeedream TestConnectionAsync succeeded");

            ImageGenerationResponse arkResp = await client.GenerateAsync(arkCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.Studio3DMockup,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(arkResp.Success && arkResp.Images.Count == 1 && seedreamSawBase64Refs,
                "[API-MOCK] DoubaoSeedream sent base64 data URI image[] refs and parsed output");

            // --- Protocol 4: DashScopeWanx (async submit + task poll + download) ---
            PackagingApiConfigStore dsCfg = new PackagingApiConfigStore();
            dsCfg.ApplyPreset("DashScopeWanx");
            dsCfg.BaseUrl = basePrefix + "dashscope";
            dsCfg.SetApiKey("ds-test-key");
            ConnectionTestResult dsTest = await client.TestConnectionAsync(dsCfg, null, CancellationToken.None);
            Check(dsTest.Success, "[API-MOCK] DashScopeWanx TestConnectionAsync succeeded");

            ImageGenerationResponse dsResp = await client.GenerateAsync(dsCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.Studio3DMockup,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(dsResp.Success && dsResp.Images.Count == 1 && wanxSubmittedAsync && wanxPollCount >= 2,
                "[API-MOCK] DashScopeWanx submitted X-DashScope-Async, polled RUNNING->SUCCEEDED (" + wanxPollCount + " polls) & downloaded PNG");

            // --- Error Handling & Secret Redaction ---
            PackagingApiConfigStore errCfg = new PackagingApiConfigStore();
            errCfg.ApplyPreset("OpenAiCompat");
            errCfg.BaseUrl = basePrefix + "error401";
            errCfg.SetApiKey("sk-top-secret-leak-check");
            ConnectionTestResult errTest = await client.TestConnectionAsync(errCfg, null, CancellationToken.None);
            Check(!errTest.Success && errTest.HttpStatusCode == 401, "[API-MOCK] HTTP 401 handled cleanly");
            Check(!errTest.Message.Contains("sk-top-secret-leak-check") && !(errTest.Detail ?? "").Contains("sk-top-secret-leak-check"),
                "[API-MOCK] Error responses redact secret API keys completely");
        }
        finally
        {
            serverCts.Cancel();
            try { listener.Stop(); listener.Close(); } catch { }
            try { serverLoop.Wait(300); } catch { }
        }
    }

    // =========================================================================
    // 3. Live WPF Studio Integration: Typography + Hot-Load Plugin + Dieline Bridge + Multi-Instance + 2D Render/Export
    // =========================================================================
    private static void TestLiveStudioTypographyAndHotPlugin(string hostPluginsDir)
    {
        string isoCfg = Path.Combine(_tempRoot, "live_studio_cfg");
        Directory.CreateDirectory(isoCfg);
        string prevCfg = Environment.GetEnvironmentVariable(SettingsStore.EnvConfigDir);
        string prevLocal = Environment.GetEnvironmentVariable(SettingsStore.EnvLocalAppData);
        string prevPath = Environment.GetEnvironmentVariable(SettingsStore.EnvSettingsPath);
        Environment.SetEnvironmentVariable(SettingsStore.EnvConfigDir, isoCfg);
        Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, null);
        Environment.SetEnvironmentVariable(SettingsStore.EnvSettingsPath, null);

        try
        {
            // (a) Global Typography Verification
            System.Windows.Media.FontFamily uiFont = UiTheme.ResolveUiFontFamily();
            System.Windows.Media.FontFamily monoFont = UiTheme.ResolveMonoFontFamily();
            Check(uiFont != null && uiFont.Source.IndexOf("PingFang", StringComparison.OrdinalIgnoreCase) < 0,
                "[TYPO] UiTheme.ResolveUiFontFamily() excludes broken PingFang SC (" + (uiFont != null ? uiFont.Source : "null") + ")");
            Check(uiFont.Source.IndexOf("Microsoft YaHei", StringComparison.OrdinalIgnoreCase) >= 0,
                "[TYPO] UiTheme.ResolveUiFontFamily() includes hinted Microsoft YaHei UI");
            Check(monoFont != null && monoFont.Source.IndexOf("PingFang", StringComparison.OrdinalIgnoreCase) < 0,
                "[TYPO] UiTheme.ResolveMonoFontFamily() excludes broken PingFang SC (" + (monoFont != null ? monoFont.Source : "null") + ")");

            Application app = Application.Current ?? new Application();
            Exception uiFailure = null;
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                uiFailure = e.Exception;
                e.Handled = true;
                app.Shutdown(2);
            };

            Type studioType = typeof(Toolbox.Core.PluginManager).Assembly.GetType("Studio", true);
            object studioObj = Activator.CreateInstance(studioType, true);
            Window w = studioType.GetField("win", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(studioObj) as Window;
            PluginManager pm = studioType.GetField("pluginManager", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(studioObj) as PluginManager;
            SettingsStore settings = studioType.GetField("settings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(studioObj) as SettingsStore;
            settings.ReduceMotion = true;
            UiMotion.UserReducedMotion = true;
            w.ShowInTaskbar = false;

            w.ContentRendered += async delegate
            {
                if (w.Tag != null) return;
                w.Tag = 1;
                try
                {
                    await Pump(w, 220);

                    // Check Typography & zero curved UIElement.Clip on WorkspaceHost / AiDockClipHost
                    CheckEqual(TextFormattingMode.Display, TextOptions.GetTextFormattingMode(w), "[TYPO] Main Window uses TextFormattingMode.Display");
                    CheckEqual(TextRenderingMode.ClearType, TextOptions.GetTextRenderingMode(w), "[TYPO] Main Window uses TextRenderingMode.ClearType");
                    CheckEqual(ClearTypeHint.Enabled, RenderOptions.GetClearTypeHint(w), "[TYPO] Main Window enables RenderOptions.ClearTypeHint");

                    FrameworkElement wsHost = w.FindName("WorkspaceHost") as FrameworkElement;
                    FrameworkElement aiClipHost = w.FindName("AiDockClipHost") as FrameworkElement;
                    FrameworkElement aiRoot = FindNamed(w, "UnifiedAiRoot");
                    FrameworkElement aiScroll = FindNamed(w, "AiChatScroll");
                    Check(wsHost != null && wsHost.Clip == null, "[TYPO] WorkspaceHost has ZERO curved UIElement.Clip");
                    Check(aiClipHost != null && aiClipHost.Clip == null, "[TYPO] AiDockClipHost has ZERO curved UIElement.Clip");
                    Check(aiRoot != null && RenderOptions.GetClearTypeHint(aiRoot) == ClearTypeHint.Enabled, "[TYPO] UnifiedAiRoot enables ClearTypeHint");
                    Check(aiScroll != null && RenderOptions.GetClearTypeHint(aiScroll) == ClearTypeHint.Enabled, "[TYPO] AiChatScroll enables ClearTypeHint");

                    // Check IconGeoPackDesign resource exists in theme.xaml
                    object packIconRes = w.TryFindResource("IconGeoPackDesign");
                    Check(packIconRes is Geometry, "[PLUGIN-UI] IconGeoPackDesign vector Geometry resource present in theme.xaml");

                    // Verify OpenAiClient system prompt knows about packdesign_* tools
                    string sysPrompt = Toolbox.AI.OpenAiClient.BuildSystemPrompt(new List<PluginDescriptor>(), new List<Toolbox.AI.AiAttachment>());
                    Check(sysPrompt.Contains("packdesign_sync_dieline") && sysPrompt.Contains("packdesign_generate_image"),
                        "[AI-PROMPT] OpenAiClient.BuildSystemPrompt includes packaging design tool guidance");

                    // (b) Standalone PackagingDesignPlugin.dll hot-loaded cleanly via PluginManager!
                    IToolPlugin loadedPack = pm.Get("packdesign");
                    Check(loadedPack != null, "[HOT-PLUG] PackagingDesignPlugin.dll hot-loaded cleanly by PluginManager (Key='packdesign')");
                    CheckEqual("包装设计", loadedPack.Descriptor.Name, "[HOT-PLUG] Plugin name == '包装设计'");
                    Check(loadedPack.Descriptor.IsExternal && loadedPack.Descriptor.SupportsMultiInstance, "[HOT-PLUG] Plugin marked external & multi-instance");

                    List<IAiTool> packTools = loadedPack.GetAiTools().ToList();
                    Check(packTools.Any(t => t.Name == "packdesign_sync_dieline")
                        && packTools.Any(t => t.Name == "packdesign_configure")
                        && packTools.Any(t => t.Name == "packdesign_render_flat")
                        && packTools.Any(t => t.Name == "packdesign_generate_image"),
                        "[HOT-PLUG] All 4 packdesign_* IAiTool implementations registered");

                    // Open Dieline first and check DielineView typography + live sync for HX1, HX37, N15
                    MethodInfo openToolMethod = studioType.GetMethod("OpenOrFocusTool", BindingFlags.Instance | BindingFlags.Public);
                    MethodInfo createNewTaskMethod = studioType.GetMethod("CreateNewTask", BindingFlags.Instance | BindingFlags.Public);

                    IToolTaskSession dielineSess = openToolMethod.Invoke(studioObj, new object[] { "dieline" }) as IToolTaskSession;
                    await Pump(w, 220);
                    Check(dielineSess != null && dielineSess.View != null, "[BRIDGE] Opened Dieline tool session");
                    CheckEqual(TextFormattingMode.Display, TextOptions.GetTextFormattingMode(dielineSess.View), "[TYPO] DielineView uses TextFormattingMode.Display");
                    CheckEqual(TextRenderingMode.ClearType, TextOptions.GetTextRenderingMode(dielineSess.View), "[TYPO] DielineView uses TextRenderingMode.ClearType");

                    IDielineDesignBridge bridge = pm.Get("dieline") as IDielineDesignBridge;
                    Check(bridge != null, "[BRIDGE] DielineToolPlugin implements IDielineDesignBridge");

                    // Open two PackagingDesign tabs to test multi-instance isolation + live dieline sync
                    PackagingDesignSession packSess1 = createNewTaskMethod.Invoke(studioObj, new object[] { "packdesign", null }) as PackagingDesignSession;
                    await Pump(w, 200);
                    Check(packSess1 != null && packSess1.View != null, "[PLUGIN] Created PackagingDesign session #1");
                    Check(packSess1.HasDieline, "[BRIDGE] PackagingDesign session #1 auto-synced active HX1 dieline (" + packSess1.FormatDielineBadgeText() + ")");
                    Check(packSess1.Dieline.Segments.Count > 10 && packSess1.Dieline.PanelZones.Count > 0 && packSess1.Dieline.BlueprintPngBytes != null && packSess1.Dieline.BlueprintPngBytes.Length > 500,
                        "[BRIDGE] Synced HX1 snapshot includes segments, panel zones & blueprint PNG");

                    // Test HX37 and N15 via live dieline generation + sync
                    MethodInfo execDielineCmd = dielineSess.GetType().GetMethod("ExecuteAiCommand", BindingFlags.Instance | BindingFlags.Public);
                    execDielineCmd.Invoke(dielineSess, new object[]
                    {
                        "dieline_generate",
                        new Dictionary<string, object> { { "box", "HX37" }, { "length", 240.0 }, { "width", 180.0 }, { "height", 35.0 }, { "thickness", 2.5 } },
                        null,
                        CancellationToken.None
                    });
                    await Pump(w, 120);
                    Check(packSess1.TrySyncActiveDieline(true, true) && packSess1.Dieline.BoxCode == "HX37",
                        "[BRIDGE] Live sync updated snapshot to HX37 240x180x35 (" + packSess1.Dieline.PanelZones.Count + " zones)");

                    // Export HX37 SpecJson to file and test LoadDielineFromJsonFile (plus N15!)
                    string hx37JsonPath = Path.Combine(_tempRoot, "hx37_test.json");
                    File.WriteAllText(hx37JsonPath, packSess1.Dieline.SpecJson, new UTF8Encoding(false));

                    execDielineCmd.Invoke(dielineSess, new object[]
                    {
                        "dieline_generate",
                        new Dictionary<string, object> { { "box", "N15" }, { "length", 300.0 }, { "width", 200.0 }, { "height", 60.0 }, { "thickness", 1.5 } },
                        null,
                        CancellationToken.None
                    });
                    await Pump(w, 120);
                    Check(packSess1.TrySyncActiveDieline(true, true) && packSess1.Dieline.BoxCode == "N15",
                        "[BRIDGE] Live sync updated snapshot to N15 300x200x60 (" + packSess1.Dieline.PanelZones.Count + " zones)");

                    // Session #2 loads HX37 from .json -> verify strict multi-instance isolation!
                    PackagingDesignSession packSess2 = createNewTaskMethod.Invoke(studioObj, new object[] { "packdesign", null }) as PackagingDesignSession;
                    await Pump(w, 180);
                    Check(packSess2 != null && !string.Equals(packSess1.TaskId, packSess2.TaskId, StringComparison.OrdinalIgnoreCase),
                        "[ISOLATION] Created independent PackagingDesign session #2");
                    Check(packSess2.LoadDielineFromJsonFile(hx37JsonPath, true, true) && packSess2.Dieline.BoxCode == "HX37",
                        "[BRIDGE] Session #2 loaded HX37 cleanly from .json file");
                    packSess1.ApplyCategoryPreset("earbuds", true);
                    packSess2.ApplyCategoryPreset("keyboard", true);
                    CheckEqual("N15", packSess1.Dieline.BoxCode, "[ISOLATION] Session #1 kept N15 dieline isolated from Session #2");
                    CheckEqual("HX37", packSess2.Dieline.BoxCode, "[ISOLATION] Session #2 kept HX37 dieline isolated from Session #1");
                    CheckEqual("earbuds", packSess1.Brief.CategoryKey, "[ISOLATION] Session #1 brief category == earbuds");
                    CheckEqual("keyboard", packSess2.Brief.CategoryKey, "[ISOLATION] Session #2 brief category == keyboard");

                    // Reference image attach + Offline 2D render + PNG/1:1mm SVG Export
                    string refPhotoPath = Path.Combine(_tempRoot, "sample_earbuds.png");
                    string refLogoPath = Path.Combine(_tempRoot, "sample_logo.png");
                    File.WriteAllBytes(refPhotoPath, MakeSyntheticPng(320, 320, System.Drawing.Color.FromArgb(30, 42, 68), "TWS"));
                    File.WriteAllBytes(refLogoPath, MakeSyntheticPng(200, 80, System.Drawing.Color.FromArgb(37, 99, 235), "NOVA"));
                    packSess1.AddReferenceImage(refPhotoPath, ReferenceImageRole.ProductPhoto);
                    packSess1.AddReferenceImage(refLogoPath, ReferenceImageRole.BrandLogo);
                    CheckEqual(2, packSess1.ReferenceImages.Count, "[REFS] Attached product photo & brand logo to Session #1");
                    CheckEqual(0, packSess2.ReferenceImages.Count, "[ISOLATION] Session #2 reference images remained isolated (0)");

                    FlatArtworkRenderResult flatRes = packSess1.RenderOfflineFlatPreview(true, true);
                    Check(flatRes != null && flatRes.PreviewPngBytes.Length > 5000 && flatRes.CleanArtworkPngBytes.Length > 5000,
                        "[RENDER] Offline 2D flat layout rendered high-res preview & clean PNG (" + flatRes.PixelWidth + "x" + flatRes.PixelHeight + ")");

                    string exportOutDir = Path.Combine(_tempRoot, "pack_export");
                    Directory.CreateDirectory(exportOutDir);
                    PackagingExportResult expRes = PackagingArtworkRenderer.ExportFlatPackage(exportOutDir, packSess1.Dieline, packSess1.Brief, flatRes, "AutoSuffix");
                    Check(expRes != null && File.Exists(expRes.PreviewPngPath) && File.Exists(expRes.CleanPngPath) && File.Exists(expRes.SvgPath) && File.Exists(expRes.BriefJsonPath),
                        "[EXPORT] ExportFlatPackage wrote Preview PNG, Clean PNG, 1:1mm SVG, and Brief JSON");
                    string svgText = File.ReadAllText(expRes.SvgPath, Encoding.UTF8);
                    Check(svgText.Contains("mm\"") && svgText.Contains("data:image/png;base64,") && svgText.Contains("CutContour"),
                        "[EXPORT] 1:1 mm SVG combines embedded artwork <image> + CutContour vector layer");

                    // Test packdesign_generate_image gracefully instructs user when no API key is configured
                    IAiTool genImgTool = packTools.First(t => t.Name == "packdesign_generate_image");
                    AiToolResult noKeyRes = genImgTool.Execute(new Dictionary<string, object> { { "mode", "3d" } }, null, CancellationToken.None);
                    Check(noKeyRes != null && !noKeyRes.Success && (noKeyRes.Message.Contains("API") || noKeyRes.Message.Contains("密钥")),
                        "[AI-TOOL] packdesign_generate_image guides user cleanly when no API key configured");

                    w.Close();
                }
                catch (Exception ex)
                {
                    uiFailure = ex;
                    w.Close();
                }
            };

            app.Run(w);
            if (uiFailure != null)
                throw uiFailure;
        }
        finally
        {
            Environment.SetEnvironmentVariable(SettingsStore.EnvConfigDir, prevCfg);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, prevLocal);
            Environment.SetEnvironmentVariable(SettingsStore.EnvSettingsPath, prevPath);
        }
    }

    private static void RegisterPluginAssemblyResolver(string pluginsDir)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string simpleName = new AssemblyName(e.Name).Name;
            string candidate = Path.Combine(pluginsDir, simpleName + ".dll");
            if (File.Exists(candidate))
                return Assembly.LoadFrom(candidate);
            return null;
        };
    }

    private static void RunAllTests(string pluginsDir)
    {
        TestDpapiConfigStore();
        TestAllFourProtocolsWithLocalHttpListenerAsync().GetAwaiter().GetResult();
        TestLiveStudioTypographyAndHotPlugin(pluginsDir);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            string outDir = args.Length > 0 ? args[0] : Path.GetFullPath("验收1.0");
            string pluginsDir = args.Length > 1 ? args[1] : Path.GetFullPath("提效工具箱1.0\\Plugins");
            Directory.CreateDirectory(outDir);
            _tempRoot = Path.Combine(outDir, "_packdesign_test_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(_tempRoot);

            RegisterPluginAssemblyResolver(pluginsDir);
            RunAllTests(pluginsDir);

            try { Directory.Delete(_tempRoot, true); } catch { }
            Console.WriteLine("ALL PACKAGING DESIGN & TYPOGRAPHY TESTS PASSED (" + _passed + " assertions)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            try { if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { }
            return 1;
        }
    }
}
