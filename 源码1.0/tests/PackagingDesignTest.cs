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
using System.Xml;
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
    // 1. Relay-First Default Config (gpt-image-2.6), Custom Models, URL Normalization & DPAPI
    // =========================================================================
    private static void TestDpapiConfigStoreAndRelayDefaults()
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
            CheckEqual("OpenAiCompat", def.ProviderPreset, "[DPAPI] Default preset is OpenAiCompat (Relay-First)");
            CheckEqual(ImageApiProtocol.OpenAiCompat, def.Protocol, "[DPAPI] Default protocol is OpenAiCompat");
            CheckEqual("gpt-image-2.6", def.Model, "[DPAPI] Default image model is gpt-image-2.6");
            Check(!def.HasOwnApiKey(), "[DPAPI] Clean store has no own key");

            // Smart NormalizeRelayBaseUrl (zero double /v1/v1!)
            CheckEqual("https://api.relay.com/v1", PackagingApiConfigStore.NormalizeRelayBaseUrl("https://api.relay.com"), "[RELAY-URL] Bare host -> /v1");
            CheckEqual("https://api.relay.com/v1", PackagingApiConfigStore.NormalizeRelayBaseUrl("https://api.relay.com/"), "[RELAY-URL] Trailing slash -> /v1");
            CheckEqual("https://api.relay.com/v1", PackagingApiConfigStore.NormalizeRelayBaseUrl("https://api.relay.com/v1"), "[RELAY-URL] Already /v1 kept clean");
            CheckEqual("https://api.relay.com/v1", PackagingApiConfigStore.NormalizeRelayBaseUrl("https://api.relay.com/v1/v1"), "[RELAY-URL] Double /v1/v1 collapsed cleanly");
            CheckEqual("https://api.relay.com/v1", PackagingApiConfigStore.NormalizeRelayBaseUrl("https://api.relay.com/v1/images/generations"), "[RELAY-URL] Full /images/generations stripped to /v1");
            CheckEqual("https://api.relay.com/v1", PackagingApiConfigStore.NormalizeRelayBaseUrl("https://api.relay.com/v1/chat/completions"), "[RELAY-URL] Full /chat/completions stripped to /v1");

            // Custom models persistence
            List<string> baseSuggested = def.GetAllSuggestedModels();
            Check(baseSuggested.Count > 0 && baseSuggested[0] == "gpt-image-2.6", "[MODELS] Suggested models starts with gpt-image-2.6");
            Check(def.AddCustomModel("my-custom-pack-model-v3"), "[MODELS] AddCustomModel accepted new custom model");
            Check(!def.AddCustomModel("my-custom-pack-model-v3"), "[MODELS] AddCustomModel deduplicates existing custom model");
            def.Save();
            PackagingApiConfigStore afterCustomSave = PackagingApiConfigStore.Load();
            Check(afterCustomSave.CustomModels.Contains("my-custom-pack-model-v3") && afterCustomSave.GetAllSuggestedModels().Contains("my-custom-pack-model-v3"),
                "[MODELS] CustomModels persisted and included in GetAllSuggestedModels()");
            Check(afterCustomSave.RemoveCustomModel("my-custom-pack-model-v3"), "[MODELS] RemoveCustomModel removed custom model");

            // Test all 5 presets
            PackagingProviderPresetInfo[] presets = PackagingApiConfigStore.GetPresets();
            CheckEqual(5, presets.Length, "[DPAPI] Exactly 5 provider presets available");
            def.ApplyPreset("DoubaoSeedream");
            CheckEqual(ImageApiProtocol.DoubaoSeedream, def.Protocol, "[DPAPI] ApplyPreset DoubaoSeedream");
            def.ApplyPreset("DashScopeWanx");
            CheckEqual(ImageApiProtocol.DashScopeWanx, def.Protocol, "[DPAPI] ApplyPreset DashScopeWanx");
            def.ApplyPreset("GeminiNative");
            CheckEqual(ImageApiProtocol.GeminiNative, def.Protocol, "[DPAPI] ApplyPreset GeminiNative");
            def.ApplyPreset("Custom");
            CheckEqual("Custom", def.ProviderPreset, "[DPAPI] ApplyPreset Custom");
            def.ApplyPreset("OpenAiCompat");
            CheckEqual("gpt-image-2.6", def.Model, "[DPAPI] ApplyPreset OpenAiCompat restores default gpt-image-2.6");

            // Encrypt secret via DPAPI and ensure plaintext NEVER appears on disk
            string secret = "sk-relay-TestSecret-PackDesign-99887766";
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
    // 1b. Phase 4: Unified Host SettingsStore Image API + One-Time Legacy Migration + Sync
    // =========================================================================
    private static void TestUnifiedHostImageApiSettingsAndMigration()
    {
        CheckEqual(7, SettingsStore.CurrentSchemaVersion, "[P4-HOST] SettingsStore.CurrentSchemaVersion preserved at 7");

        string p4Dir = Path.Combine(_tempRoot, "p4_host_settings");
        Directory.CreateDirectory(p4Dir);
        string settingsPath = Path.Combine(p4Dir, "settings.json");

        SettingsStore fresh = SettingsStore.Load(settingsPath);
        CheckEqual("OpenAiCompat", fresh.ImageProviderPreset, "[P4-HOST] Default ImageProviderPreset is OpenAiCompat");
        CheckEqual("OpenAiCompat", fresh.ImageApiProtocol, "[P4-HOST] Default ImageApiProtocol is OpenAiCompat");
        CheckEqual("https://api.openai.com/v1", fresh.ImageBaseUrl, "[P4-HOST] Default ImageBaseUrl is OpenAI /v1");
        CheckEqual("gpt-image-2.6", fresh.ImageModel, "[P4-HOST] Default ImageModel is gpt-image-2.6");
        CheckEqual(120, fresh.ImageTimeoutSeconds, "[P4-HOST] Default ImageTimeoutSeconds is 120");
        Check(!fresh.ImageReuseMainAiKey, "[P4-HOST] Default ImageReuseMainAiKey is false");
        Check(fresh.ImageCustomModels != null, "[P4-HOST] ImageCustomModels list never null");
        Check(!fresh.HasOwnImageApiKey() && !fresh.HasEffectiveImageApiKey(), "[P4-HOST] Clean store has no image API key");

        // NormalizeImageRelayBaseUrl edge cases
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com"), "[P4-URL] Bare host -> /v1");
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com/"), "[P4-URL] Trailing slash -> /v1");
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com/v1"), "[P4-URL] /v1 kept clean");
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com/v1/v1"), "[P4-URL] Double /v1/v1 collapsed");
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com/v1/images/generations"), "[P4-URL] /images/generations stripped");
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com/v1/images/edits"), "[P4-URL] /images/edits stripped");
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com/v1/chat/completions"), "[P4-URL] /chat/completions stripped");
        CheckEqual("https://relay.example.com/v1", SettingsStore.NormalizeImageRelayBaseUrl("https://relay.example.com/v1/models"), "[P4-URL] /models stripped");

        // Custom models + suggested list + DPAPI encryption + Changed("ai-image")
        List<string> suggested = fresh.GetAllSuggestedImageModels();
        Check(suggested.Count > 0 && suggested[0] == "gpt-image-2.6", "[P4-MODELS] GetAllSuggestedImageModels starts with gpt-image-2.6");
        Check(fresh.AddImageCustomModel("relay-studio-pro-v4"), "[P4-MODELS] AddImageCustomModel adds custom model");
        Check(!fresh.AddImageCustomModel("relay-studio-pro-v4"), "[P4-MODELS] AddImageCustomModel deduplicates");
        Check(fresh.GetAllSuggestedImageModels().Contains("relay-studio-pro-v4"), "[P4-MODELS] Custom model included in suggested list");

        string changedSection = null;
        fresh.Changed += delegate(SettingsStore sender, string section) { changedSection = section; };

        string secretKey = "sk-host-image-secret-P4-778899";
        fresh.SetImageApiKey("  Bearer " + secretKey + "  ");
        fresh.ImageBaseUrl = SettingsStore.NormalizeImageRelayBaseUrl("https://my-relay.example.com/v1/images/generations");
        fresh.ImageModel = "relay-studio-pro-v4";
        fresh.SaveImageApiSettings(true);

        CheckEqual("ai-image", changedSection, "[P4-EVENT] SaveImageApiSettings fired Changed(\"ai-image\")");
        string rawSettingsJson = File.ReadAllText(settingsPath, Encoding.UTF8);
        Check(!rawSettingsJson.Contains(secretKey), "[P4-DPAPI] Plaintext image API key NEVER written to settings.json");
        Check(rawSettingsJson.Contains("ImageEncryptedApiKey"), "[P4-DPAPI] ImageEncryptedApiKey saved in settings.json");

        SettingsStore reloaded = SettingsStore.Load(settingsPath);
        Check(reloaded.HasOwnImageApiKey(), "[P4-DPAPI] Reloaded SettingsStore reports HasOwnImageApiKey=true");
        CheckEqual(secretKey, reloaded.GetImageApiKey(), "[P4-DPAPI] Reloaded SettingsStore decrypts exact key (stripped Bearer)");
        string masked = reloaded.GetMaskedImageApiKey();
        Check(!string.IsNullOrEmpty(masked) && !masked.Contains("secret"), "[P4-DPAPI] GetMaskedImageApiKey masks secret (" + masked + ")");
        Check(reloaded.ImageCustomModels.Contains("relay-studio-pro-v4"), "[P4-MODELS] Custom model persisted across reload");
        Check(reloaded.RemoveImageCustomModel("relay-studio-pro-v4"), "[P4-MODELS] RemoveImageCustomModel removed custom model");

        // PackagingApiConfigStore.FromHostSettings & SyncFromHostSettings
        PackagingApiConfigStore hostBacked = PackagingApiConfigStore.FromHostSettings(reloaded);
        Check(hostBacked != null && hostBacked.IsHostBacked, "[P4-SYNC] FromHostSettings created host-backed config");
        CheckEqual("relay-studio-pro-v4", hostBacked.Model, "[P4-SYNC] FromHostSettings synced ImageModel");
        CheckEqual("https://my-relay.example.com/v1", hostBacked.BaseUrl, "[P4-SYNC] FromHostSettings synced ImageBaseUrl");
        string resolvedSrc;
        CheckEqual(secretKey, hostBacked.ResolveEffectiveApiKey(null, out resolvedSrc), "[P4-SYNC] Host-backed config resolves host key even with null arg");
        Check(hostBacked.HasEffectiveApiKey(null), "[P4-SYNC] Host-backed config reports HasEffectiveApiKey=true");

        // ReuseMainAiKey fallback via host SettingsStore
        reloaded.SetApiKey("sk-host-main-fallback-2026");
        reloaded.ClearImageApiKey();
        reloaded.ImageReuseMainAiKey = true;
        reloaded.ImageModel = "gpt-image-2.6";
        reloaded.SaveImageApiSettings(true);

        string reuseSrc;
        CheckEqual("sk-host-main-fallback-2026", reloaded.ResolveEffectiveImageApiKey(out reuseSrc), "[P4-REUSE] ImageReuseMainAiKey resolves main AI key");
        Check(reloaded.HasEffectiveImageApiKey(), "[P4-REUSE] HasEffectiveImageApiKey true via main AI key");

        hostBacked.SyncFromHostSettings(reloaded);
        CheckEqual("gpt-image-2.6", hostBacked.Model, "[P4-SYNC] SyncFromHostSettings updated Model");
        CheckEqual("sk-host-main-fallback-2026", hostBacked.ResolveEffectiveApiKey(reloaded, out reuseSrc), "[P4-SYNC] SyncFromHostSettings resolves reused main AI key");

        reloaded.ImageReuseMainAiKey = false;
        CheckEqual("", reloaded.ResolveEffectiveImageApiKey(out reuseSrc), "[P4-REUSE] ImageReuseMainAiKey=false returns empty key when own key cleared");

        // TryApplyImageApiSettings fires Changed("ai-image")
        string draftChangedSection = null;
        reloaded.Changed += delegate(SettingsStore sender, string section) { draftChangedSection = section; };
        ImageApiSettingsDraft draft = reloaded.CreateImageApiDraft();
        draft.ImageModel = "gpt-image-1.5";
        draft.ImageTimeoutSeconds = 180;
        SettingsValidationResult draftVal;
        Check(reloaded.TryApplyImageApiSettings(draft, out draftVal, true) && draftVal.IsValid, "[P4-DRAFT] TryApplyImageApiSettings succeeded");
        CheckEqual("ai-image", draftChangedSection, "[P4-DRAFT] TryApplyImageApiSettings fired Changed(\"ai-image\")");
        CheckEqual("gpt-image-1.5", reloaded.ImageModel, "[P4-DRAFT] TryApplyImageApiSettings applied ImageModel");

        // One-time legacy packaging_design_config.json migration
        string migDir = Path.Combine(_tempRoot, "p4_legacy_migration");
        Directory.CreateDirectory(migDir);
        string legacyPath = Path.Combine(migDir, "packaging_design_config.json");
        string migSettingsPath = Path.Combine(migDir, "settings.json");

        PackagingApiConfigStore legacyCfg = PackagingApiConfigStore.Load(legacyPath);
        legacyCfg.ApplyPreset("GeminiNative");
        legacyCfg.BaseUrl = "https://legacy-gemini.example.com";
        legacyCfg.Model = "gemini-2.5-flash-image";
        legacyCfg.AddCustomModel("legacy-custom-banana");
        legacyCfg.SetApiKey("AIzaLegacyMigrateSecret2026");
        legacyCfg.TimeoutSeconds = 150;
        legacyCfg.Save();

        SettingsStore migrated = SettingsStore.Load(migSettingsPath);
        CheckEqual("GeminiNative", migrated.ImageProviderPreset, "[P4-MIG] Migrated legacy ImageProviderPreset");
        CheckEqual("GeminiNative", migrated.ImageApiProtocol, "[P4-MIG] Migrated legacy ImageApiProtocol");
        CheckEqual("https://legacy-gemini.example.com", migrated.ImageBaseUrl, "[P4-MIG] Migrated legacy ImageBaseUrl");
        CheckEqual("gemini-2.5-flash-image", migrated.ImageModel, "[P4-MIG] Migrated legacy ImageModel");
        CheckEqual(150, migrated.ImageTimeoutSeconds, "[P4-MIG] Migrated legacy ImageTimeoutSeconds");
        Check(migrated.ImageCustomModels.Contains("legacy-custom-banana"), "[P4-MIG] Migrated legacy CustomModels");
        CheckEqual("AIzaLegacyMigrateSecret2026", migrated.GetImageApiKey(), "[P4-MIG] Re-encrypted legacy DPAPI key cleanly under host entropy");

        // Clearing key after migration must NOT resurrect legacy key on reload
        migrated.ClearImageApiKey();
        migrated.SaveImageApiSettings(true);
        SettingsStore afterClearReload = SettingsStore.Load(migSettingsPath);
        Check(!afterClearReload.HasOwnImageApiKey() && string.IsNullOrEmpty(afterClearReload.GetImageApiKey()),
            "[P4-MIG] Cleared key is NOT resurrected from legacy packaging_design_config.json on reload");
    }

    // =========================================================================
    // 2. 16 Authentic Vector Certification Icons (GDI+, WPF, SVG) + Prompt-First Defaults + Clarifications
    // =========================================================================
    private static void TestCertIconsAndPromptDrivenModels()
    {
        // All 16 icons & 5 presets
        CheckEqual(16, PackagingCertIcons.AllIcons.Length, "[CERTS] Exactly 16 authentic certification icons registered");
        CheckEqual(5, PackagingCertIcons.Presets.Length, "[CERTS] Exactly 5 regional/scenario certification presets registered");

        string[] expected16 = new string[]
        {
            "ce", "fcc", "rohs", "ccc", "ukca", "weee", "bluetooth", "usbc",
            "hires", "recycle", "keep_dry", "fragile", "this_side_up", "pse", "kc", "fsc"
        };
        for (int i = 0; i < expected16.Length; i++)
        {
            CertificationIconInfo info = PackagingCertIcons.FindById(expected16[i]);
            Check(info != null && !string.IsNullOrWhiteSpace(info.Code) && !string.IsNullOrWhiteSpace(info.Name),
                "[CERTS] Found icon '" + expected16[i] + "' (" + (info != null ? info.Code : "null") + ")");

            // GDI+ non-empty vector draw
            using (Bitmap bmp = new Bitmap(64, 64, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(System.Drawing.Color.Transparent);
                    PackagingCertIcons.DrawIconGdi(g, info.Id, new RectangleF(4, 4, 56, 56), System.Drawing.Color.Black);
                }
                int nonTransparent = 0;
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                        if (bmp.GetPixel(x, y).A > 10) nonTransparent++;
                Check(nonTransparent > 40, "[CERTS-GDI] Icon '" + info.Id + "' rendered visible vector pixels (" + nonTransparent + " px)");
            }

            // WPF vector preview
            FrameworkElement wpfEl = PackagingCertIcons.CreateWpfPreviewElement(info.Id, System.Windows.Media.Brushes.Black, 24.0);
            Check(wpfEl != null, "[CERTS-WPF] Icon '" + info.Id + "' created crisp WPF preview element");

            // SVG vector group valid XML
            string svgGroup = PackagingCertIcons.BuildSvgIconGroup(info.Id, 10.0, 20.0, 8.0, 8.0, "#111827");
            Check(!string.IsNullOrWhiteSpace(svgGroup) && svgGroup.Contains("<g ") && svgGroup.Contains("</g>"),
                "[CERTS-SVG] Icon '" + info.Id + "' emitted valid vector SVG <g> markup");
            XmlDocument xdoc = new XmlDocument();
            xdoc.LoadXml("<svg xmlns=\"http://www.w3.org/2000/svg\">" + svgGroup + "</svg>");
        }

        // 2D Flat default & prompt_driven defaults
        PackagingBrief defBrief = PackagingBrief.CreateDefaultForCategory("earbuds");
        CheckEqual(PackagingGenerationMode.FlatDielineArtwork, defBrief.Mode, "[P3-MODEL] Default generation mode is FlatDielineArtwork (2D)");
        CheckEqual(PackagingPresets.PromptDrivenKey, defBrief.StyleKey, "[P3-MODEL] Default StyleKey is prompt_driven");
        CheckEqual(PackagingPresets.PromptDrivenKey, defBrief.LayoutTemplateKey, "[P3-MODEL] Default LayoutTemplateKey is prompt_driven");
        Check(PackagingPresets.LayoutTemplates.Length == 7 && PackagingPresets.LayoutTemplates[0].Key == PackagingPresets.PromptDrivenKey,
            "[P3-MODEL] LayoutTemplates has prompt_driven first + 6 studio archetypes");
        Check(PackagingPresets.VisualStyles.Length == 7 && PackagingPresets.VisualStyles[0].Key == PackagingPresets.PromptDrivenKey,
            "[P3-MODEL] VisualStyles has prompt_driven first + 6 optional styles");

        // Prompt-First ordering & zero conflicting rigid boilerplate in prompt_driven mode
        defBrief.CustomPrompt = "极简高端雾面钛灰蓝牙耳机礼盒，正面大图+细铜线点缀，大片高级留白";
        string promptDrivenOut = PackagingImageClient.BuildPackagingPrompt(defBrief, null, PackagingGenerationMode.FlatDielineArtwork, null);
        int idxUserPrompt = promptDrivenOut.IndexOf("极简高端雾面钛灰蓝牙耳机礼盒", StringComparison.Ordinal);
        int idxStruct = promptDrivenOut.IndexOf("【包装结构", StringComparison.Ordinal);
        Check(idxUserPrompt >= 0 && (idxStruct < 0 || idxUserPrompt < idxStruct),
            "[P3-PROMPT] User custom prompt placed FIRST as primary art direction");
        Check(promptDrivenOut.Contains("CE") && promptDrivenOut.Contains("FCC") && promptDrivenOut.Contains("RoHS"),
            "[P3-PROMPT] Prompt includes user's selected certification marks");

        // Clarifications helper: blank brief triggers clarification, rich brief passes
        PackagingBrief blankBrief = new PackagingBrief();
        blankBrief.ProductName = "";
        blankBrief.BrandName = "";
        blankBrief.CustomPrompt = "";
        DesignClarificationResult clarBlank = PackagingImageClient.EvaluateDesignClarifications(blankBrief, null, null);
        Check(clarBlank != null && clarBlank.NeedsClarification && clarBlank.Questions.Count >= 1 && clarBlank.SuggestedPrompts.Count >= 2,
            "[P3-CLARIFY] Blank/vague brief flags NeedsClarification with concise questions & suggested prompts");

        DesignClarificationResult clarRich = PackagingImageClient.EvaluateDesignClarifications(defBrief, null, null);
        Check(clarRich != null && !clarRich.NeedsClarification,
            "[P3-CLARIFY] Brief with explicit custom prompt + product name clears NeedsClarification");
    }

    // =========================================================================
    // 3. Real Local HttpListener Mock Server Tests (All 4 Protocols + Relay gpt-image-2.6 + FetchModels)
    // =========================================================================
    private static async Task TestAllFourProtocolsAndRelayHardeningAsync()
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
        int gpt26GenCalls = 0;
        bool gpt26RetriedWithoutResponseFormat = false;
        bool openAiChatFallbackTriggered = false;
        bool relayMarkdownDataUriParsed = false;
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
                    else if (path == "/gemini/v1beta/models" && method == "GET")
                    {
                        respBytes = Encoding.UTF8.GetBytes("{\"models\":[{\"name\":\"models/gemini-2.5-flash-image\"},{\"name\":\"models/gemini-2.5-pro\"}]}");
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
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"id\":\"gpt-4o-mini\"},{\"id\":\"gpt-image-2.6\"},{\"id\":\"nano-banana-2\"},{\"id\":\"flux-2-pro\"}]}");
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
                    else if (path == "/gpt26/v1/images/generations" && method == "POST")
                    {
                        gpt26GenCalls++;
                        if (bodyText.Contains("\"response_format\""))
                        {
                            statusCode = 400;
                            respBytes = Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"Unknown parameter: 'response_format' is not supported for gpt-image-2.6\"}}");
                        }
                        else
                        {
                            gpt26RetriedWithoutResponseFormat = bodyText.Contains("gpt-image-2.6");
                            respBytes = Encoding.UTF8.GetBytes("{\"data\":[{\"b64_json\":\"" + sampleResultB64 + "\"}]}");
                        }
                    }
                    else if (path == "/relay/v1/images/edits" && method == "POST")
                    {
                        statusCode = 422;
                        respBytes = Encoding.UTF8.GetBytes("{\"error\":{\"message\":\"Model gpt-image-2.6 edits not supported, use chat/completions\"}}");
                    }
                    else if (path == "/relay/v1/chat/completions" && method == "POST")
                    {
                        openAiChatFallbackTriggered = bodyText.Contains("\"image_url\"") && bodyText.Contains("data:image/png;base64,");
                        string dataUri = "data:image/png;base64," + sampleResultB64;
                        respBytes = Encoding.UTF8.GetBytes("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"已完成设计！![result](" + basePrefix + "assets/out.png)\",\"images\":[{\"image_url\":{\"url\":\"" + dataUri + "\"}}]}}]}");
                    }
                    else if (path == "/relaymd/v1/chat/completions" && method == "POST")
                    {
                        relayMarkdownDataUriParsed = true;
                        string dataUri = "data:image/png;base64," + sampleResultB64;
                        respBytes = Encoding.UTF8.GetBytes("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"这是为您生成的 2D 平面包装设计稿：\\n\\n![pack](" + dataUri + ")\"}}]}");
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
            brief.CustomPrompt = "极简高端雾面黑无线耳机包装，细金线条，大片呼吸留白";

            List<ReferenceImageItem> refs = new List<ReferenceImageItem>
            {
                ReferenceImageItem.FromBytes(sampleRefPhoto, "image/png", ReferenceImageRole.ProductPhoto, "earbuds.png"),
                ReferenceImageItem.FromBytes(sampleLogo, "image/png", ReferenceImageRole.BrandLogo, "logo.png")
            };

            // Prompt builder verification
            string builtPrompt = PackagingImageClient.BuildPackagingPrompt(brief, mockSnap, PackagingGenerationMode.FlatDielineArtwork, refs);
            Check(builtPrompt.Contains("HX1") && builtPrompt.Contains("120") && builtPrompt.Contains("earbuds.png") && builtPrompt.Contains("logo.png"),
                "[API-MOCK] BuildPackagingPrompt includes box spec, dimensions, product brief & reference roles");

            // --- Protocol 1: GeminiNative + FetchModelsAsync ---
            PackagingApiConfigStore gemCfg = new PackagingApiConfigStore();
            gemCfg.ApplyPreset("GeminiNative");
            gemCfg.BaseUrl = basePrefix + "gemini";
            gemCfg.SetApiKey("gem-test-key");
            ConnectionTestResult gemTest = await client.TestConnectionAsync(gemCfg, null, CancellationToken.None);
            Check(gemTest.Success, "[API-MOCK] GeminiNative TestConnectionAsync succeeded");

            ModelListResult gemModels = await client.FetchModelsAsync(gemCfg, null, CancellationToken.None);
            Check(gemModels.Success && gemModels.ImageModels.Contains("gemini-2.5-flash-image"),
                "[API-MOCK] GeminiNative FetchModelsAsync returned image models");

            ImageGenerationResponse gemResp = await client.GenerateAsync(gemCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.FlatDielineArtwork,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(gemResp.Success && gemResp.Images.Count == 1 && gemResp.Images[0].Width == 256, "[API-MOCK] GeminiNative generated 256x256 PNG");
            Check(geminiSawHeaderKey && geminiSawInlineData, "[API-MOCK] GeminiNative sent x-goog-api-key header + inlineData reference images");

            // --- Protocol 2a: OpenAiCompat FetchModelsAsync + multipart /images/edits (with refs) ---
            PackagingApiConfigStore oaiCfg = new PackagingApiConfigStore();
            oaiCfg.ApplyPreset("OpenAiCompat");
            oaiCfg.BaseUrl = basePrefix + "openai"; // deliberately omit /v1 to test NormalizeRelayBaseUrl!
            oaiCfg.SetApiKey("oai-test-key");
            ConnectionTestResult oaiTest = await client.TestConnectionAsync(oaiCfg, null, CancellationToken.None);
            Check(oaiTest.Success, "[API-MOCK] OpenAiCompat TestConnectionAsync succeeded (auto-appended /v1)");

            ModelListResult oaiModels = await client.FetchModelsAsync(oaiCfg, null, CancellationToken.None);
            Check(oaiModels.Success && oaiModels.ImageModels.Contains("gpt-image-2.6") && oaiModels.ImageModels.Contains("nano-banana-2"),
                "[API-MOCK] OpenAiCompat FetchModelsAsync prioritized image models (" + oaiModels.ImageModels.Count + ")");

            ImageGenerationResponse oaiEditResp = await client.GenerateAsync(oaiCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.FlatDielineArtwork,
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
                Mode = PackagingGenerationMode.FlatDielineArtwork,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(oaiGenResp.Success && oaiGenResp.Images.Count == 1 && openAiGenSawJson,
                "[API-MOCK] OpenAiCompat /images/generations downloaded image from returned URL");

            // --- Protocol 2c: gpt-image-2.6 without response_format (zero 400 failure) ---
            PackagingApiConfigStore gpt26Cfg = new PackagingApiConfigStore();
            gpt26Cfg.ApplyPreset("OpenAiCompat");
            gpt26Cfg.BaseUrl = basePrefix + "gpt26/v1";
            gpt26Cfg.Model = "gpt-image-2.6";
            gpt26Cfg.SetApiKey("oai-26-key");
            ImageGenerationResponse gpt26Resp = await client.GenerateAsync(gpt26Cfg, null, new ImageGenerationRequest
            {
                Brief = noBlueBrief,
                Dieline = mockSnap,
                ReferenceImages = new List<ReferenceImageItem>(),
                Mode = PackagingGenerationMode.FlatDielineArtwork,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(gpt26Resp.Success && gpt26Resp.Images.Count == 1 && gpt26RetriedWithoutResponseFormat,
                "[API-MOCK] OpenAiCompat gpt-image-2.6 cleanly handled without response_format (calls=" + gpt26GenCalls + ")");

            // --- Protocol 2d: OpenAiCompat relay 422 -> automatic /chat/completions fallback (message.images + markdown URL) ---
            PackagingApiConfigStore relayCfg = new PackagingApiConfigStore();
            relayCfg.ApplyPreset("OpenAiCompat");
            relayCfg.BaseUrl = basePrefix + "relay/v1";
            relayCfg.Model = "gpt-image-2.6";
            relayCfg.SetApiKey("oai-relay-key");
            ImageGenerationResponse relayResp = await client.GenerateAsync(relayCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.FlatDielineArtwork,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(relayResp.Success && relayResp.Images.Count >= 1 && openAiChatFallbackTriggered,
                "[API-MOCK] OpenAiCompat auto-fell back from 422 /images/edits to /chat/completions with base64 refs");

            // --- Protocol 2e: OpenAiChatImage markdown data-URI extraction ---
            PackagingApiConfigStore mdChatCfg = new PackagingApiConfigStore();
            mdChatCfg.ApplyPreset("OpenAiCompat");
            mdChatCfg.Protocol = ImageApiProtocol.OpenAiChatImage;
            mdChatCfg.BaseUrl = basePrefix + "relaymd/v1";
            mdChatCfg.Model = "gpt-image-2.6";
            mdChatCfg.SetApiKey("oai-relay-md-key");
            ImageGenerationResponse mdChatResp = await client.GenerateAsync(mdChatCfg, null, new ImageGenerationRequest
            {
                Brief = brief,
                Dieline = mockSnap,
                ReferenceImages = refs,
                Mode = PackagingGenerationMode.FlatDielineArtwork,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(mdChatResp.Success && mdChatResp.Images.Count == 1 && relayMarkdownDataUriParsed,
                "[API-MOCK] OpenAiChatImage extracted markdown data:image/png;base64 URI cleanly");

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
                Mode = PackagingGenerationMode.FlatDielineArtwork,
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
                Mode = PackagingGenerationMode.FlatDielineArtwork,
                VariantCount = 1
            }, null, CancellationToken.None);
            Check(dsResp.Success && dsResp.Images.Count == 1 && wanxSubmittedAsync && wanxPollCount >= 2,
                "[API-MOCK] DashScopeWanx submitted X-DashScope-Async, polled RUNNING->SUCCEEDED (" + wanxPollCount + " polls) & downloaded PNG");

            // --- Error Handling & Secret Redaction ---
            PackagingApiConfigStore errCfg = new PackagingApiConfigStore();
            errCfg.ApplyPreset("OpenAiCompat");
            errCfg.BaseUrl = basePrefix + "error401/v1";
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
    // 4. Live WPF Studio Integration: Typography + Hot-Load + All 6 Archetypes + SVG Certs + CollabCanvas + AI Tools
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

                    object packIconRes = w.TryFindResource("IconGeoPackDesign");
                    Check(packIconRes is Geometry, "[PLUGIN-UI] IconGeoPackDesign vector Geometry resource present in theme.xaml");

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

                    // (c) Verify ALL 6 Studio Layout Archetypes + prompt_driven render cleanly across earbuds/mouse/keyboard!
                    string[] archetypes = new string[]
                    {
                        "prompt_driven", "swiss_minimal", "modern_tech", "gaming_cyber", "matte_luxury", "industrial_grid", "eco_kraft"
                    };
                    string[] cats = new string[] { "earbuds", "mouse", "keyboard" };
                    for (int a = 0; a < archetypes.Length; a++)
                    {
                        PackagingBrief tb = PackagingBrief.CreateDefaultForCategory(cats[a % cats.Length]);
                        tb.LayoutTemplateKey = archetypes[a];
                        if (archetypes[a] == "prompt_driven")
                            tb.CustomPrompt = "暗黑电竞风格无线鼠标包装，电光绿线条与网格点阵";
                        FlatArtworkRenderResult ar = PackagingArtworkRenderer.RenderOfflineFlatLayout(packSess1.Dieline, tb, null, true, 1200);
                        Check(ar != null && ar.PreviewPngBytes.Length > 4000 && ar.CleanArtworkPngBytes.Length > 4000,
                            "[ARCHETYPE] Rendered '" + archetypes[a] + "' for '" + cats[a % cats.Length] + "' (" + ar.PixelWidth + "x" + ar.PixelHeight + ")");
                    }

                    // (d) Live sync HX37 & N15 + JSON load + strict multi-instance isolation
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

                    // (e) Export 1:1 mm SVG with authentic vector CertificationMarks layer!
                    packSess1.Brief.SetSelectedCertifications(new string[] { "ce", "fcc", "rohs", "ccc", "weee", "bluetooth" });
                    FlatArtworkRenderResult flatRes = packSess1.RenderOfflineFlatPreview(true, true);
                    string exportOutDir = Path.Combine(_tempRoot, "pack_export");
                    Directory.CreateDirectory(exportOutDir);
                    PackagingExportResult expRes = PackagingArtworkRenderer.ExportFlatPackage(exportOutDir, packSess1.Dieline, packSess1.Brief, flatRes, "AutoSuffix");
                    Check(expRes != null && File.Exists(expRes.PreviewPngPath) && File.Exists(expRes.CleanPngPath) && File.Exists(expRes.SvgPath) && File.Exists(expRes.BriefJsonPath),
                        "[EXPORT] ExportFlatPackage wrote Preview PNG, Clean PNG, 1:1mm SVG, and Brief JSON");
                    string svgText = File.ReadAllText(expRes.SvgPath, Encoding.UTF8);
                    Check(svgText.Contains("mm\"") && svgText.Contains("data:image/png;base64,") && svgText.Contains("CutContour") && svgText.Contains("CertificationMarks"),
                        "[EXPORT] 1:1 mm SVG combines embedded artwork <image>, CutContour, and vector CertificationMarks");
                    XmlDocument svgXml = new XmlDocument();
                    svgXml.LoadXml(svgText);
                    Check(svgXml.DocumentElement != null, "[EXPORT] Exported 1:1 mm SVG parses cleanly as valid XML");

                    // (f) PackagingCollabCanvas verification (Live AI mode, Showcase mode, StepForAudit(0.85), ReduceMotion, StopImmediate)
                    PackagingDesignView packView = packSess1.View as PackagingDesignView;
                    Check(packView != null && packView.CollabCanvas != null, "[COLLAB-FX] PackagingDesignView exposes mounted PackagingCollabCanvas");
                    PackagingCollabCanvas collab = packView.CollabCanvas;

                    // Test ReduceMotion = true instant completion
                    bool midInvoked = false;
                    bool doneInvoked = false;
                    collab.SetReduceMotion(true);
                    collab.PlayDesignShowcase(packSess1.Dieline, new Rect(0.05, 0.05, 0.9, 0.9), "测试风格", new string[] { "CE", "FCC" },
                        delegate { midInvoked = true; }, delegate { doneInvoked = true; });
                    Check(midInvoked && doneInvoked && !collab.IsAnimating, "[COLLAB-FX] ReduceMotion=true immediately invokes callbacks with zero animation");

                    // Test Showcase mode + deterministic StepForAudit(0.85) with 4 active cursors
                    collab.SetReduceMotion(false);
                    collab.SetArtboardViewportRect(new Rect(40, 20, 620, 480));
                    collab.PlayDesignShowcase(packSess1.Dieline, PackagingCollabCanvas.ComputeNormalizedDielineRect(packSess1.Dieline, true),
                        "极简瑞士网格", new string[] { "CE", "FCC", "RoHS", "WEEE" }, null, null);
                    collab.StepForAudit(0.85);
                    await Pump(w, 60);
                    Check(collab.IsAnimating && !collab.IsLiveAiMode && collab.ActiveCursorCount == 4,
                        "[COLLAB-FX] Showcase mode stepped cleanly to t=0.85s with 4 active designer cursors");
                    collab.StopImmediate();
                    Check(!collab.IsAnimating && collab.ActiveCursorCount == 0, "[COLLAB-FX] StopImmediate cleanly halted Showcase mode");

                    // Test Live AI mode + StepForAudit + FinishWithReveal
                    bool stopClicked = false;
                    collab.StartLiveAiMode(packSess1.Dieline, PackagingCollabCanvas.ComputeNormalizedDielineRect(packSess1.Dieline, true),
                        "自由提示词", new string[] { "CE", "FCC", "RoHS" }, delegate { stopClicked = true; });
                    collab.StepForAudit(0.85);
                    await Pump(w, 60);
                    Check(collab.IsAnimating && collab.IsLiveAiMode && collab.ActiveCursorCount == 4 && !stopClicked,
                        "[COLLAB-FX] Live AI mode stepped cleanly to t=0.85s with 4 active designer cursors");
                    bool revealFired = false;
                    collab.FinishWithReveal(delegate { revealFired = true; }, null);
                    collab.StepForAudit(2.0);
                    await Pump(w, 60);
                    collab.StopImmediate();
                    Check(revealFired && !collab.IsAnimating, "[COLLAB-FX] FinishWithReveal + StopImmediate completed cleanly");

                    // (f2) Phase 4: 3-Tab Right Panel (NO 【API】 tab) + Unified SettingsWindow ("ai-image") + Live Sync
                    Check(FindNamed(packView, "TabContent") != null && FindNamed(packView, "TabRefs") != null && FindNamed(packView, "TabGenerate") != null,
                        "[P4-UI] PackagingDesignView exposes exactly 3 creative tabs (Content, Refs, Generate)");
                    Check(FindNamed(packView, "TabApi") == null && FindNamed(packView, "PanelApi") == null && FindNamed(packView, "TabApiBtn") == null,
                        "[P4-UI] Legacy 4th 【API】 tab & panel completely removed from PackagingDesignView");

                    packView.SelectRightTabForAudit("generate");
                    await Pump(w, 80);
                    Border apiBanner = FindNamed(packView, "ApiStatusBanner") as Border;
                    TextBlock apiTitle = FindNamed(packView, "GenApiStatusTitle") as TextBlock;
                    Button openApiSettingsBtn = FindNamed(packView, "OpenImageApiSettingsBtn") as Button;
                    Check(apiBanner != null && apiTitle != null && openApiSettingsBtn != null,
                        "[P4-UI] Generate tab exposes ApiStatusBanner & OpenImageApiSettingsBtn");
                    Check(!packSess1.HasEffectiveApiKey() && Convert.ToString(openApiSettingsBtn.Content) == "前往设置配置",
                        "[P4-UI] Unconfigured state shows '前往设置配置' button");

                    // Click OpenImageApiSettingsBtn -> opens host SettingsWindow directly to SectionAiImage ("ai-image")
                    openApiSettingsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Pump(w, 160);
                    PropertyInfo activeWinProp = studioType.GetProperty("ActiveSettingsWindow", BindingFlags.Instance | BindingFlags.Public);
                    SettingsWindow sw = activeWinProp.GetValue(studioObj, null) as SettingsWindow;
                    Check(sw != null && sw.IsLoaded, "[P4-WIN] Clicking OpenImageApiSettingsBtn opened host SettingsWindow");
                    CheckEqual(SettingsWindow.SectionAiImage, sw.CurrentSectionKey, "[P4-WIN] SettingsWindow opened directly to SectionAiImage ('ai-image')");
                    CheckEqual(TextFormattingMode.Display, TextOptions.GetTextFormattingMode(sw), "[P4-TYPO] SettingsWindow uses TextFormattingMode.Display");
                    CheckEqual(TextRenderingMode.ClearType, TextOptions.GetTextRenderingMode(sw), "[P4-TYPO] SettingsWindow uses TextRenderingMode.ClearType");

                    // Verify all unified Image API controls rendered cleanly
                    Check(sw.Get<TextBox>("ImageBaseUrlBox") != null
                        && sw.Get<TextBox>("ImageModelBox") != null
                        && sw.Get<Button>("ImageSaveCustomModelBtn") != null
                        && sw.Get<Button>("ImageFetchModelsBtn") != null
                        && sw.Get<WrapPanel>("ImageModelChipsPanel") != null
                        && sw.Get<PasswordBox>("ImageApiKeyBox") != null
                        && sw.Get<Button>("ImageClearApiKeyBtn") != null
                        && sw.Get<CheckBox>("ImageReuseMainAiKeyCheck") != null
                        && sw.Get<TextBox>("ImageTimeoutBox") != null
                        && sw.Get<Button>("ImageTestConnBtn") != null,
                        "[P4-WIN] SettingsWindow '生图 API' section rendered all required relay/model/DPAPI/test controls");

                    // Verify live search index hits '生图 API' for 'gpt-image-2.6', '生图', '中转'
                    string[] searchQueries = new string[] { "gpt-image-2.6", "生图", "中转" };
                    for (int sq = 0; sq < searchQueries.Length; sq++)
                    {
                        sw.SetSearchQuery(searchQueries[sq]);
                        await Pump(sw, 80);
                        StackPanel bodyHost = sw.Get<StackPanel>("PageBodyHost");
                        bool foundMatch = bodyHost != null && bodyHost.Children.Count > 0;
                        Check(foundMatch, "[P4-SEARCH] SettingsWindow live search matched query '" + searchQueries[sq] + "'");
                    }
                    sw.SetSearchQuery("");
                    sw.NavigateTo(SettingsWindow.SectionAiImage, null);
                    await Pump(sw, 100);

                    // Save new model + custom chip + API key inside SettingsWindow -> verify live sync into open PackagingDesignView!
                    TextBox imgUrlBox = sw.Get<TextBox>("ImageBaseUrlBox");
                    TextBox imgModelBox = sw.Get<TextBox>("ImageModelBox");
                    Button addCustomBtn = sw.Get<Button>("ImageSaveCustomModelBtn");
                    PasswordBox imgKeyBox = sw.Get<PasswordBox>("ImageApiKeyBox");
                    imgUrlBox.Text = "https://relay-live-sync.example.com";
                    imgModelBox.Text = "my-phase4-live-model";
                    addCustomBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    imgKeyBox.Password = "sk-phase4-live-sync-key-2026";
                    await Pump(sw, 80);

                    Check(sw.HasUnsavedChanges, "[P4-WIN] Editing image API fields marks SettingsWindow dirty");
                    Check(sw.TrySaveAll(), "[P4-WIN] SettingsWindow.TrySaveAll() validated and saved unified Image API settings");
                    await Pump(w, 120);

                    Check(settings.HasOwnImageApiKey() && settings.ImageModel == "my-phase4-live-model" && settings.ImageCustomModels.Contains("my-phase4-live-model"),
                        "[P4-WIN] SettingsStore persisted unified ImageModel, ImageCustomModels & DPAPI key");
                    Check(packSess1.HasEffectiveApiKey() && packSess1.ApiConfig.Model == "my-phase4-live-model",
                        "[P4-LIVE-SYNC] Open PackagingDesignSession live-synced immediately on Settings.Changed('ai-image')");
                    Check(apiTitle.Text.Contains("已就绪") && apiTitle.Text.Contains("my-phase4-live-model") && Convert.ToString(openApiSettingsBtn.Content) == "更改设置",
                        "[P4-LIVE-SYNC] Open PackagingDesignView banner live-updated to ready + '更改设置'");

                    sw.Close();
                    await Pump(w, 80);

                    // Clear image key before missing-key AI tool check
                    settings.ClearImageApiKey();
                    settings.ImageReuseMainAiKey = false;
                    settings.SaveImageApiSettings(true);
                    await Pump(w, 80);
                    Check(!packSess1.HasEffectiveApiKey() && Convert.ToString(openApiSettingsBtn.Content) == "前往设置配置",
                        "[P4-LIVE-SYNC] Clearing key in SettingsStore live-reverted PackagingDesignView banner to unconfigured");

                    // (g) AI Tool packdesign_configure accepts layout_template + certifications + emits clarifying fields
                    IAiTool cfgTool = packTools.First(t => t.Name == "packdesign_configure");
                    AiToolResult cfgRes = cfgTool.Execute(new Dictionary<string, object>
                    {
                        { "category", "mouse" },
                        { "layout_template", "gaming_cyber" },
                        { "certifications", "ce,fcc,rohs,weee,bluetooth" },
                        { "renderFlat", true }
                    }, null, CancellationToken.None);
                    Check(cfgRes != null && cfgRes.Success && cfgRes.Data != null && cfgRes.Data.ContainsKey("needs_clarification"),
                        "[AI-TOOL] packdesign_configure accepted layout_template & certifications and emitted clarification metadata");

                    IAiTool genImgTool = packTools.First(t => t.Name == "packdesign_generate_image");
                    AiToolResult noKeyRes = genImgTool.Execute(new Dictionary<string, object> { { "mode", "flat" }, { "force", true } }, null, CancellationToken.None);
                    Check(noKeyRes != null && !noKeyRes.Success && (noKeyRes.Message.Contains("生图 API") || noKeyRes.Message.Contains("设置")),
                        "[AI-TOOL] packdesign_generate_image guides user to unified 设置 → AI → 生图 API when no key configured");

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
        TestDpapiConfigStoreAndRelayDefaults();
        TestUnifiedHostImageApiSettingsAndMigration();
        TestCertIconsAndPromptDrivenModels();
        TestAllFourProtocolsAndRelayHardeningAsync().GetAwaiter().GetResult();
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
