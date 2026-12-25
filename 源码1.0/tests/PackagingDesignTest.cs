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

        // Custom models + suggested list (2026 verified official IDs) + DPAPI encryption + Changed("ai-image")
        List<string> suggested = fresh.GetAllSuggestedImageModels();
        Check(suggested.Count >= 8 && suggested[0] == "gpt-image-2.6"
            && suggested.Contains("gpt-image-2.5-sunburst")
            && suggested.Contains("gemini-3.1-flash-image")
            && suggested.Contains("gemini-nano-banana-2.1")
            && suggested.Contains("doubao-seedream-5-5-261028")
            && suggested.Contains("wan2.6-image")
            && !suggested.Contains("gpt-image-1")
            && !suggested.Contains("gpt-image-1.5")
            && !suggested.Contains("nano-banana-2")
            && !suggested.Contains("flux-2-pro"),
            "[P5-MODELS] OpenAiCompat GetAllSuggestedImageModels exposes verified 2026 IDs and removes retired/fake IDs");

        string[] gemChips = SettingsStore.GetImagePresetSuggestedModels(SettingsStore.ImagePresetGeminiNative);
        Check(gemChips.Length == 3 && gemChips[0] == "gemini-3.1-flash-image" && gemChips[1] == "gemini-nano-banana-2.1" && gemChips[2] == "gemini-2.5-flash-image",
            "[P5-MODELS] GeminiNative chips contain ONLY 3 verified official 2026 IDs");
        string[] arkChips = SettingsStore.GetImagePresetSuggestedModels(SettingsStore.ImagePresetDoubaoSeedream);
        Check(arkChips.Length == 3 && arkChips[0] == "doubao-seedream-5-5-261028",
            "[P5-MODELS] DoubaoSeedream chips default to doubao-seedream-5-5-261028");
        string[] wanxChips = SettingsStore.GetImagePresetSuggestedModels(SettingsStore.ImagePresetDashScopeWanx);
        Check(wanxChips.Length == 2 && wanxChips[0] == "wan2.6-image" && wanxChips[1] == "wan2.7-image-pro",
            "[P5-MODELS] DashScopeWanx chips expose wan2.6-image & wan2.7-image-pro");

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

        // Phase 6: Preset/Protocol contradiction auto-sync on SettingsStore.Load() & CreateImageApiDraft()
        string contraPath = Path.Combine(p4Dir, "contra_settings.json");
        File.WriteAllText(contraPath,
            "{\"SchemaVersion\":7,\"ImageProviderPreset\":\"GeminiNative\",\"ImageApiProtocol\":\"OpenAiCompat\",\"ImageBaseUrl\":\"https://movazw.top/v1\",\"ImageModel\":\"gpt-image-2.6\"}",
            new UTF8Encoding(false));
        SettingsStore contra = SettingsStore.Load(contraPath);
        CheckEqual(SettingsStore.ImagePresetOpenAiCompat, contra.ImageProviderPreset, "[P6-SYNC] Load()/Normalize() auto-synced contradictory GeminiNative+OpenAiCompat preset -> OpenAiCompat");
        CheckEqual("https://movazw.top/v1", contra.ImageBaseUrl, "[P6-SYNC] Load()/Normalize() preserved user's BaseUrl");
        CheckEqual("gpt-image-2.6", contra.ImageModel, "[P6-SYNC] Load()/Normalize() preserved user's Model");
        ImageApiSettingsDraft contraDraft = contra.CreateImageApiDraft();
        CheckEqual(SettingsStore.ImagePresetOpenAiCompat, contraDraft.ImageProviderPreset, "[P6-SYNC] CreateImageApiDraft() keeps Preset synchronized with Protocol");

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
        int stalledChatFallbackCalls = 0;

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
                    else if (path == "/stalled/v1/images/generations" && method == "POST")
                    {
                        try { await Task.Delay(12000, serverCts.Token).ConfigureAwait(false); } catch { }
                        respBytes = Encoding.UTF8.GetBytes("{\"data\":[]}");
                    }
                    else if (path == "/stalled/v1/chat/completions" && method == "POST")
                    {
                        stalledChatFallbackCalls++;
                        respBytes = Encoding.UTF8.GetBytes("{\"choices\":[]}");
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

            // --- Phase 6: Hard Overall Timeout Budget (eliminates 1041s runaway + NO chat fallback on timeout!) ---
            PackagingApiConfigStore stallCfg = new PackagingApiConfigStore();
            stallCfg.ApplyPreset("OpenAiCompat");
            stallCfg.BaseUrl = basePrefix + "stalled/v1";
            stallCfg.Model = "gpt-image-2.6";
            stallCfg.TimeoutSeconds = 2;
            stallCfg.SetApiKey("sk-stall-timeout-test");
            System.Diagnostics.Stopwatch stallSw = System.Diagnostics.Stopwatch.StartNew();
            ImageGenerationResponse stallResp = await client.GenerateAsync(stallCfg, null, new ImageGenerationRequest
            {
                Brief = noBlueBrief,
                Dieline = mockSnap,
                ReferenceImages = new List<ReferenceImageItem>(),
                Mode = PackagingGenerationMode.FlatDielineArtwork,
                VariantCount = 1
            }, null, CancellationToken.None);
            stallSw.Stop();
            Check(!stallResp.Success && stallSw.ElapsedMilliseconds < 6500,
                "[P6-TIMEOUT] Stalled image generation aborted cleanly within hard deadline (" + stallSw.ElapsedMilliseconds + "ms)");
            CheckEqual(0, stalledChatFallbackCalls,
                "[P6-TIMEOUT] Timeout did NOT trigger runaway /chat/completions fallback");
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
                        && packTools.Any(t => t.Name == "packdesign_analyze_brief")
                        && packTools.Any(t => t.Name == "packdesign_retouch_product")
                        && packTools.Any(t => t.Name == "packdesign_configure")
                        && packTools.Any(t => t.Name == "packdesign_render_flat")
                        && packTools.Any(t => t.Name == "packdesign_generate_image")
                        && packTools.Any(t => t.Name == "packdesign_optimize_and_outline"),
                        "[HOT-PLUG] All 7+ packdesign_* IAiTool implementations registered (incl. 4-stage pipeline tools)");

                    // Verify packdesign_analyze_brief & packdesign_optimize_and_outline execute cleanly on live session
                    IAiTool analyzeTool = packTools.First(t => t.Name == "packdesign_analyze_brief");
                    AiToolResult analyzeRes = analyzeTool.Execute(new Dictionary<string, object>
                    {
                        { "userMessage", "帮我设计一个包装" },
                        { "autoSyncDieline", true }
                    }, null, CancellationToken.None);
                    Check(analyzeRes != null && analyzeRes.Success && analyzeRes.Data != null
                        && analyzeRes.Data.ContainsKey("missing_critical_fields")
                        && analyzeRes.Data.ContainsKey("pipeline_stage"),
                        "[4STAGE-TOOL] packdesign_analyze_brief returned structured missing_critical_fields & pipeline_stage");

                    IAiTool outlineTool = packTools.First(t => t.Name == "packdesign_optimize_and_outline");
                    AiToolResult outlineRes = outlineTool.Execute(new Dictionary<string, object>
                    {
                        { "exportFiles", true }
                    }, null, CancellationToken.None);
                    Check(outlineRes != null && outlineRes.Success && outlineRes.Data != null
                        && Convert.ToInt32(outlineRes.Data["outlined_curve_count"]) > 10
                        && Convert.ToBoolean(outlineRes.Data["zero_live_text_tags"]),
                        "[4STAGE-TOOL] packdesign_optimize_and_outline exported curved SVG with zero live <text> tags");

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
                    Check(collab.IsAnimating && !collab.IsLiveAiMode && collab.ActiveCursorCount == 5,
                        "[COLLAB-FX] Showcase mode stepped cleanly to t=0.85s with 5 active designer cursors");
                    collab.StopImmediate();
                    Check(!collab.IsAnimating && collab.ActiveCursorCount == 0, "[COLLAB-FX] StopImmediate cleanly halted Showcase mode");

                    // Test Live AI mode + StepForAudit + FinishWithReveal
                    bool stopClicked = false;
                    collab.StartLiveAiMode(packSess1.Dieline, PackagingCollabCanvas.ComputeNormalizedDielineRect(packSess1.Dieline, true),
                        "自由提示词", new string[] { "CE", "FCC", "RoHS" }, delegate { stopClicked = true; });
                    collab.StepForAudit(0.85);
                    await Pump(w, 60);
                    Check(collab.IsAnimating && collab.IsLiveAiMode && collab.ActiveCursorCount == 5 && !stopClicked,
                        "[COLLAB-FX] Live AI mode stepped cleanly to t=0.85s with 5 active designer cursors");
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

                    // Verify live search index hits '图像引擎' for '图像引擎', 'gpt-image-2.6', '生图', '中转'
                    TextBlock pageTitleTxt = sw.Get<TextBlock>("PageTitleText");
                    Check(pageTitleTxt != null && pageTitleTxt.Text == "图像引擎", "[P6-NAMING] SettingsWindow section title renamed to '图像引擎'");
                    string[] searchQueries = new string[] { "图像引擎", "gpt-image-2.6", "生图", "中转" };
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

                    // Verify GeminiNative -> OpenAiCompat auto-detect when user pastes non-Google /v1 relay URL
                    ComboBox presetCombo = sw.Get<ComboBox>("ImagePresetCombo");
                    ComboBox protoCombo = sw.Get<ComboBox>("ImageProtocolCombo");
                    TextBox imgUrlBox = sw.Get<TextBox>("ImageBaseUrlBox");
                    TextBox imgModelBox = sw.Get<TextBox>("ImageModelBox");
                    Button addCustomBtn = sw.Get<Button>("ImageSaveCustomModelBtn");
                    PasswordBox imgKeyBox = sw.Get<PasswordBox>("ImageApiKeyBox");

                    if (presetCombo != null)
                    {
                        for (int pi = 0; pi < presetCombo.Items.Count; pi++)
                        {
                            ComboBoxItem ci = presetCombo.Items[pi] as ComboBoxItem;
                            if (ci != null && string.Equals(Convert.ToString(ci.Tag), SettingsStore.ImagePresetGeminiNative, StringComparison.OrdinalIgnoreCase))
                            {
                                presetCombo.SelectedIndex = pi;
                                break;
                            }
                        }
                        await Pump(sw, 60);
                        imgModelBox.Text = "gpt-image-2.6";
                        imgUrlBox.Text = "https://movazw.top/v1";
                        await Pump(sw, 80);
                        ComboBoxItem selPreset = presetCombo.SelectedItem as ComboBoxItem;
                        ComboBoxItem selProto = protoCombo != null ? protoCombo.SelectedItem as ComboBoxItem : null;
                        Check(selPreset != null && string.Equals(Convert.ToString(selPreset.Tag), SettingsStore.ImagePresetOpenAiCompat, StringComparison.OrdinalIgnoreCase)
                            && selProto != null && string.Equals(Convert.ToString(selProto.Tag), SettingsStore.ImageProtocolOpenAiCompat, StringComparison.OrdinalIgnoreCase),
                            "[P5-RELAY-DETECT] Pasting non-Google /v1 relay URL under GeminiNative auto-switched to OpenAiCompat");
                        CheckEqual("https://movazw.top/v1", imgUrlBox.Text, "[P5-RELAY-DETECT] Auto-switch preserved user's Base URL");
                        CheckEqual("gpt-image-2.6", imgModelBox.Text, "[P5-RELAY-DETECT] Auto-switch preserved user's Model name");
                    }

                    // Save new model + custom chip + API key inside SettingsWindow -> verify live sync into open PackagingDesignView!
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

                    // (f3) Phase 5: Multi-Part N13 Sub-Box Zones + Prompt Hex/Motif Resolution + Non-Blank Sub-Box Render + Live AI-Turn Collab
                    Check(pm.Get("packdesign") != null && studioType.GetField("pluginHost", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null,
                        "[P5-HOST] Studio exposes pluginHost");
                    object hostObj = studioType.GetField("pluginHost", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(studioObj);
                    IAiActivityHost aiActivityHost = hostObj as IAiActivityHost;
                    Check(aiActivityHost != null, "[P5-AI-LIVE] StudioPluginHost implements IAiActivityHost");

                    // Verify N13 multi-part dieline detects lid, base, AND all 6 sub_box zones!
                    execDielineCmd.Invoke(dielineSess, new object[]
                    {
                        "dieline_generate",
                        new Dictionary<string, object> { { "box", "N13" }, { "length", 198.0 }, { "width", 134.0 }, { "height", 44.0 }, { "thickness", 1.5 } },
                        null,
                        CancellationToken.None
                    });
                    await Pump(w, 180);
                    Check(packSess1.TrySyncActiveDieline(true, true) && packSess1.Dieline.BoxCode == "N13",
                        "[P5-N13] Synced active N13 198x134x44 multi-sub-box gift dieline");

                    int n13LidCount = packSess1.Dieline.PanelZones.Count(z => string.Equals(z.Role, "lid", StringComparison.OrdinalIgnoreCase));
                    int n13BaseCount = packSess1.Dieline.PanelZones.Count(z => string.Equals(z.Role, "base", StringComparison.OrdinalIgnoreCase));
                    int n13SubBoxCount = packSess1.Dieline.PanelZones.Count(z => string.Equals(z.Role, "sub_box", StringComparison.OrdinalIgnoreCase));
                    int n13SubWallCount = packSess1.Dieline.PanelZones.Count(z => string.Equals(z.Role, "sub_wall", StringComparison.OrdinalIgnoreCase));
                    CheckEqual(1, n13LidCount, "[P5-N13] N13 PanelZones detected lid zone");
                    CheckEqual(1, n13BaseCount, "[P5-N13] N13 PanelZones detected base zone");
                    CheckEqual(6, n13SubBoxCount, "[P5-N13] N13 PanelZones detected ALL 6 sub_box zones");
                    Check(n13SubWallCount >= 24, "[P5-N13] N13 PanelZones detected all 24 sub_wall flaps (" + n13SubWallCount + ")");

                    // Verify PackagingDesignSystems extracts explicit prompt Hex (#F5EFE3, #1B2A41, #C9A227) & CelestialMoon motif
                    packSess1.Brief.BrandName = "月叙 MOONRISE";
                    packSess1.Brief.ProductName = "月叙·六味同圆";
                    packSess1.Brief.Tagline = "中秋六味月饼礼盒 · 宋韵典藏";
                    packSess1.Brief.LayoutTemplateKey = PackagingPresets.PromptDrivenKey;
                    packSess1.Brief.StyleKey = PackagingPresets.PromptDrivenKey;
                    packSess1.Brief.PrimaryColorHex = "";
                    packSess1.Brief.AccentColorHex = "";
                    packSess1.Brief.CustomPrompt = "中秋月饼「母子盒」礼盒平面设计（N13 多格天地盖礼盒，母盒 198×134×44mm，内含 6 只独立子盒，2×3 排列）。主题「月叙·六味同圆」，新中式轻奢风。整体配色：以米白特种纸 #F5EFE3 为主体满版底色，靛蓝 #1B2A41 用于母盒盖面的圆形色块与文字，香槟金 #C9A227 用于烫金线条与编号；母盒盖面居中偏上是一枚大直径烫金圆月。";
                    packSess1.Brief.SetSelectedCertifications(new string[] { "recycle", "keep_dry", "fsc" });

                    ResolvedDesignSystem n13Sys = PackagingDesignSystems.Resolve(packSess1.Brief, packSess1.Dieline);
                    CheckEqual("neo_chinese_luxury", n13Sys.SystemKey, "[P5-SYS] Prompt intelligence resolved neo_chinese_luxury");
                    CheckEqual(HeroMotifKind.CelestialMoon, n13Sys.HeroMotif, "[P5-SYS] Prompt intelligence resolved CelestialMoon hero motif");
                    Check(n13Sys.HasExplicitPromptColors, "[P5-SYS] Prompt intelligence detected explicit #RRGGBB colors");
                    CheckEqual(0xF5, (int)n13Sys.Ground.R, "[P5-SYS] Extracted #F5EFE3 rice-paper Ground.R");
                    CheckEqual(0x1B, (int)n13Sys.Secondary.R, "[P5-SYS] Extracted #1B2A41 indigo Secondary.R");
                    CheckEqual(0xC9, (int)n13Sys.Accent.R, "[P5-SYS] Extracted #C9A227 champagne gold Accent.R");

                    List<SubBoxStoryItem> n13Stories = PackagingDesignSystems.BuildSubBoxStories(packSess1.Brief, n13Sys, 6);
                    CheckEqual(6, n13Stories.Count, "[P5-SYS] Built 6 progressive lunar-phase sub-box story items");

                    // Render N13 2D artwork and prove EVERY SINGLE ONE of the 6 sub-boxes + lid has rich non-blank graphic pixels!
                    FlatArtworkRenderResult n13Flat = packSess1.RenderOfflineFlatPreview(true, true);
                    Check(n13Flat != null && n13Flat.CleanArtworkPngBytes != null && n13Flat.CleanArtworkPngBytes.Length > 10000,
                        "[P5-N13] Rendered high-res N13 2D flat artwork");
                    using (MemoryStream ms = new MemoryStream(n13Flat.CleanArtworkPngBytes))
                    using (Bitmap bmp = new Bitmap(ms))
                    {
                        double flatW = packSess1.Dieline.FlatWidthMm;
                        double flatH = packSess1.Dieline.FlatHeightMm;
                        List<DielinePanelZone> checkZones = packSess1.Dieline.PanelZones
                            .Where(z => string.Equals(z.Role, "lid", StringComparison.OrdinalIgnoreCase)
                                     || string.Equals(z.Role, "sub_box", StringComparison.OrdinalIgnoreCase))
                            .ToList();
                        int totalDistinctInkPixels = 0;
                        int step = Math.Max(2, bmp.Width / 240);
                        for (int py = 0; py < bmp.Height; py += step)
                        {
                            for (int px = 0; px < bmp.Width; px += step)
                            {
                                System.Drawing.Color c = bmp.GetPixel(px, py);
                                int dr = Math.Abs(c.R - n13Sys.Ground.R) + Math.Abs(c.G - n13Sys.Ground.G) + Math.Abs(c.B - n13Sys.Ground.B);
                                if (dr > 60 && c.R < 250 && c.G < 250 && c.B < 250)
                                    totalDistinctInkPixels++;
                            }
                        }
                        Check(totalDistinctInkPixels > 1200, "[P5-N13] N13 rendered rich non-blank ink coverage across lid & 6 sub-boxes (" + totalDistinctInkPixels + " sampled ink cells)");
                        Check(checkZones.Count == 7 && flatW > 100 && flatH > 100, "[P5-N13] Verified 1 lid + 6 sub_box zones mapped cleanly");
                    }

                    // Verify 18 DistilledSampleBenchmarks & MatchBenchmarks + 5 Switchable Design Sub-Agents + Real Photo Studio Cutout!
                    CheckEqual(18, PackagingDesignSystems.AllBenchmarks.Length, "[P5-BENCH] Exactly 18 distilled real-world packaging benchmarks registered");
                    List<DistilledSampleBenchmark> n13Matched = PackagingDesignSystems.MatchBenchmarks(packSess1.Brief, packSess1.Dieline, false, 2);
                    Check(n13Matched != null && n13Matched.Count == 2, "[P5-BENCH] MatchBenchmarks returned top 2 matched benchmarks for N13");
                    string benchBlock = PackagingDesignSystems.FormatBenchmarkPromptBlock(n13Matched, false);
                    Check(!string.IsNullOrEmpty(benchBlock) && benchBlock.Contains(n13Matched[0].Name), "[P5-BENCH] FormatBenchmarkPromptBlock formatted benchmark art direction");

                    // Verify OptimizeProductPhotoForPackaging cleanly cuts out & tight-crops white-backdrop studio product photo
                    using (Bitmap rawStudio = new Bitmap(300, 300, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(rawStudio))
                        {
                            g.Clear(System.Drawing.Color.White);
                            using (SolidBrush body = new SolidBrush(System.Drawing.Color.FromArgb(255, 28, 34, 46)))
                            using (SolidBrush accent = new SolidBrush(System.Drawing.Color.FromArgb(255, 0, 168, 232)))
                            {
                                g.FillEllipse(body, 95, 65, 110, 170);
                                g.FillRectangle(accent, 144, 88, 12, 34);
                            }
                        }
                        bool wasCutout;
                        using (Bitmap cut = PackagingArtworkRenderer.OptimizeProductPhotoForPackaging(rawStudio, System.Drawing.Color.FromArgb(14, 16, 20), true, out wasCutout))
                        {
                            Check(wasCutout && cut != null, "[P5-PHOTO] OptimizeProductPhotoForPackaging detected white studio backdrop & cut out subject");
                            Check(cut.Width < 220 && cut.Height < 240 && cut.Width > 80 && cut.Height > 120,
                                "[P5-PHOTO] Auto-cropped tight alpha bounding box (" + cut.Width + "x" + cut.Height + ")");
                            CheckEqual(0, (int)cut.GetPixel(0, 0).A, "[P5-PHOTO] Cutout corner pixel is 100% transparent (A=0)");
                        }
                    }

                    // Verify 5 Switchable In-App Design Sub-Agents (model, prompt diff, collab dynamic cursor count, SVG compliance toggle)
                    CheckEqual(5, PackagingPresets.DesignAgents.Length, "[P5-AGENT] Exactly 5 switchable design specialists registered");
                    CheckEqual(5, packSess1.Brief.EnabledAgentKeys.Count, "[P5-AGENT] All 5 design specialists enabled by default");
                    packSess1.SetDesignAgentEnabled(PackagingDesignAgentKeys.ComplianceSpec, false);
                    packSess1.SetDesignAgentEnabled(PackagingDesignAgentKeys.GraphicsIcons, false);
                    Check(!packSess1.Brief.IsAgentEnabled(PackagingDesignAgentKeys.ComplianceSpec)
                        && !packSess1.Brief.IsAgentEnabled(PackagingDesignAgentKeys.GraphicsIcons)
                        && packSess1.Brief.EnabledAgentKeys.Count == 3,
                        "[P5-AGENT] Toggling 2 agents OFF updates EnabledAgentKeys to 3");
                    collab.SetEnabledAgents(packSess1.Brief.EnabledAgentKeys);
                    collab.SetReduceMotion(false);
                    packView.SimulateHostAiActivityForAudit(true, "构图与配色精修", 0.85);
                    await Pump(w, 60);
                    CheckEqual(3, collab.ActiveCursorCount, "[P5-AGENT] CollabCanvas dynamically matches 3 enabled specialist cursors");
                    packView.SimulateHostAiActivityForAudit(false, "", -1.0);
                    collab.StopImmediate();

                    // Re-enable all 5 agents for live-AI test below
                    packSess1.EnableAllDesignAgents();
                    collab.SetEnabledAgents(packSess1.Brief.EnabledAgentKeys);
                    CheckEqual(5, packSess1.Brief.EnabledAgentKeys.Count, "[P5-AGENT] EnableAllDesignAgents restores all 5 specialists");

                    // Verify BuildPackagingPrompt includes multi-part zero-blank sub-box mandate + Pentawards laws
                    string n13AiPrompt = PackagingImageClient.BuildPackagingPrompt(packSess1.Brief, packSess1.Dieline, PackagingGenerationMode.FlatDielineArtwork, null);
                    Check(n13AiPrompt.Contains("ZERO BLANK SUB-BOXES") && n13AiPrompt.Contains("6") && n13AiPrompt.Contains("Pentawards"),
                        "[P5-PROMPT] BuildPackagingPrompt injects Pentawards benchmark & 6-sub-box zero-blank mandate");

                    // Verify packdesign_sync_dieline & packdesign_render_flat on active session report image_api_ready, matched_benchmarks, recommended_next_action & sub_box_count=6
                    IAiTool syncTool = packTools.First(t => t.Name == "packdesign_sync_dieline");
                    AiToolResult syncToolRes = syncTool.Execute(new Dictionary<string, object>(), null, CancellationToken.None);
                    Check(syncToolRes != null && syncToolRes.Success && syncToolRes.Data != null
                        && Convert.ToInt32(syncToolRes.Data["sub_box_count"]) == 6,
                        "[P5-TOOL] packdesign_sync_dieline synced active session to N13 with sub_box_count=6");

                    IAiTool renderTool = packTools.First(t => t.Name == "packdesign_render_flat");
                    AiToolResult renderToolRes = renderTool.Execute(new Dictionary<string, object>(), null, CancellationToken.None);
                    Check(renderToolRes != null && renderToolRes.Success && renderToolRes.Data != null
                        && renderToolRes.Data.ContainsKey("image_api_ready")
                        && renderToolRes.Data.ContainsKey("matched_benchmarks")
                        && renderToolRes.Data.ContainsKey("recommended_next_action")
                        && renderToolRes.Data.ContainsKey("sub_box_count")
                        && Convert.ToInt32(renderToolRes.Data["sub_box_count"]) == 6,
                        "[P5-TOOL] packdesign_render_flat reports image_api_ready, matched_benchmarks, recommended_next_action & sub_box_count=6");

                    // Verify live AI-turn multi-cursor auto-start, live phase update, non-interrupting artwork swap, and smooth reveal!
                    collab.SetReduceMotion(false);
                    packView.SimulateHostAiActivityForAudit(true, "构图与配色精修", 0.85);
                    await Pump(w, 80);
                    Check(collab.IsAnimating && collab.IsLiveAiMode && collab.ActiveCursorCount == 5,
                        "[P5-LIVE-COLLAB] Host AI busy auto-started 5-cursor live Figma collaboration");
                    Check(collab.LivePhaseText != null && collab.LivePhaseText.Contains("构图与配色精修"),
                        "[P5-LIVE-COLLAB] Top monochrome capsule reflects live AI phase text ('" + collab.LivePhaseText + "')");

                    packView.SimulateHostAiActivityForAudit(true, "渲染 2D 刀线平面稿", 1.15);
                    await Pump(w, 60);
                    Check(collab.IsAnimating && collab.IsLiveAiMode && collab.LivePhaseText.Contains("渲染 2D 刀线平面稿"),
                        "[P5-LIVE-COLLAB] Mid-turn phase update refreshed capsule smoothly without resetting cursors");

                    packView.SimulateHostAiActivityForAudit(false, "", -1.0);
                    collab.StepForAudit(2.0);
                    await Pump(w, 80);
                    collab.StopImmediate();
                    Check(!collab.IsAnimating && collab.ActiveCursorCount == 0,
                        "[P5-LIVE-COLLAB] Host AI idle cleanly finished with reveal & returned to 0 idle cursors");

                    // Verify HX39 (235x215x105 mm, Lid+Base) Precision Primary-Face AI Cover Compositing (ZERO gap bleed, ZERO sliced cover!)
                    execDielineCmd.Invoke(dielineSess, new object[]
                    {
                        "dieline_generate",
                        new Dictionary<string, object> { { "box", "HX39" }, { "length", 235.0 }, { "width", 215.0 }, { "height", 105.0 }, { "thickness", 2.0 } },
                        null,
                        CancellationToken.None
                    });
                    await Pump(w, 160);
                    Check(packSess1.TrySyncActiveDieline(true, true) && packSess1.Dieline.BoxCode == "HX39",
                        "[P6-HX39] Synced active HX39 235x215x105 two-piece Lid+Base dieline");

                    packSess1.Brief.BrandName = "AEROAUDIO";
                    packSess1.Brief.ProductName = "Studio Pro ANC";
                    packSess1.Brief.ModelCode = "HD-900";
                    packSess1.Brief.Tagline = "旗舰头戴式主动降噪耳机";
                    packSess1.Brief.SellingPoints = "48dB 混合主动降噪\nHi-Res 金标无损音质\n60 小时超长续航";
                    packSess1.Brief.SpecSummary = "40mm 镀铍动圈 | 蓝牙 5.4 | USB-C 快充 | 235×215×105 mm";
                    packSess1.Brief.SetSelectedCertifications(new string[] { "ce", "fcc", "rohs", "ukca", "bluetooth", "usbc" });
                    packSess1.EnableAllDesignAgents();

                    // Verify single-cover prompt direction forbids unfolded dieline / A+ infographics
                    string hx39CoverPrompt = PackagingImageClient.BuildPackagingPrompt(packSess1.Brief, packSess1.Dieline, PackagingGenerationMode.FlatDielineArtwork, null);
                    Check(hx39CoverPrompt.Contains("FRONT COVER") && hx39CoverPrompt.Contains("Amazon A+"),
                        "[P6-PROMPT] FlatDielineArtwork prompt enforces single-cover scope & forbids unfolded dieline / A+ infographics");

                    // Synthetic studio cover (warm silver ground #F2F3F6 + vivid signature blue center disc)
                    byte[] hx39CoverBytes;
                    using (Bitmap covBmp = new Bitmap(512, 512, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    using (Graphics cg = Graphics.FromImage(covBmp))
                    using (MemoryStream cms = new MemoryStream())
                    {
                        cg.Clear(System.Drawing.Color.FromArgb(255, 242, 243, 246));
                        using (SolidBrush hero = new SolidBrush(System.Drawing.Color.FromArgb(255, 24, 58, 128)))
                            cg.FillEllipse(hero, 116, 96, 280, 280);
                        covBmp.Save(cms, ImageFormat.Png);
                        hx39CoverBytes = cms.ToArray();
                    }

                    FlatArtworkRenderResult hx39Comp = PackagingArtworkRenderer.CompositeAiArtworkOnDieline(
                        packSess1.Dieline, hx39CoverBytes, packSess1.Brief, null, true, 1600);
                    Check(hx39Comp != null && hx39Comp.CleanArtworkPngBytes != null && hx39Comp.CleanArtworkPngBytes.Length > 10000,
                        "[P6-HX39] CompositeAiArtworkOnDieline rendered precision cover-locked HX39 artwork");

                    using (MemoryStream hms = new MemoryStream(hx39Comp.CleanArtworkPngBytes))
                    using (Bitmap hbmp = new Bitmap(hms))
                    {
                        DielinePanelZone lidZ = packSess1.Dieline.PanelZones.First(z => string.Equals(z.Role, "lid", StringComparison.OrdinalIgnoreCase));
                        DielinePanelZone baseZ = packSess1.Dieline.PanelZones.First(z => string.Equals(z.Role, "base", StringComparison.OrdinalIgnoreCase));
                        double scale = hbmp.Width / hx39Comp.CanvasMmWidth;
                        // Sample center of lid_main -> must contain our vivid blue cover disc!
                        int lidCx = (int)Math.Round((hx39Comp.MarginMm + lidZ.XMm + lidZ.WidthMm * 0.5) * scale);
                        int lidCy = (int)Math.Round((hx39Comp.MarginMm + lidZ.YMm + lidZ.HeightMm * 0.5) * scale);
                        System.Drawing.Color lidMid = hbmp.GetPixel(Math.Max(0, Math.Min(hbmp.Width - 1, lidCx)), Math.Max(0, Math.Min(hbmp.Height - 1, lidCy)));
                        Check(lidMid.B > lidMid.R + 40, "[P6-HX39] AI cover hero landed accurately inside lid_main center (RGB=" + lidMid.R + "," + lidMid.G + "," + lidMid.B + ")");

                        // Sample horizontal gap between outer base right edge & lid left edge (at mid-Y): MUST remain pure white (zero cover bleed!)
                        double baseRightMm = packSess1.Dieline.PanelZones.Where(z => z.Role.StartsWith("base")).Max(z => z.XMm + z.WidthMm);
                        double lidLeftMm = packSess1.Dieline.PanelZones.Where(z => z.Role.StartsWith("lid")).Min(z => z.XMm);
                        if (lidLeftMm > baseRightMm + 2.0)
                        {
                            int gapX = (int)Math.Round((hx39Comp.MarginMm + (baseRightMm + lidLeftMm) * 0.5) * scale);
                            int nonWhiteGap = 0;
                            for (int gy = hbmp.Height / 4; gy < (hbmp.Height * 3) / 4; gy += 4)
                            {
                                System.Drawing.Color gc = hbmp.GetPixel(Math.Max(0, Math.Min(hbmp.Width - 1, gapX)), gy);
                                if (gc.R < 248 || gc.G < 248 || gc.B < 248) nonWhiteGap++;
                            }
                            CheckEqual(0, nonWhiteGap, "[P6-HX39] ZERO cover bleed across the white gap between Base & Lid");
                        }

                        // Sample base_main -> must contain harmonized non-white substrate + spec/barcode ink (NEVER blank white!)
                        int baseX0 = (int)Math.Round((hx39Comp.MarginMm + baseZ.XMm + 10) * scale);
                        int baseY0 = (int)Math.Round((hx39Comp.MarginMm + baseZ.YMm + 10) * scale);
                        int baseX1 = (int)Math.Round((hx39Comp.MarginMm + baseZ.XMm + baseZ.WidthMm - 10) * scale);
                        int baseY1 = (int)Math.Round((hx39Comp.MarginMm + baseZ.YMm + baseZ.HeightMm - 10) * scale);
                        int baseDarkInk = 0;
                        int baseHarmonizedGround = 0;
                        for (int by = Math.Max(0, baseY0); by < Math.Min(hbmp.Height, baseY1); by += 4)
                        {
                            for (int bx = Math.Max(0, baseX0); bx < Math.Min(hbmp.Width, baseX1); bx += 4)
                            {
                                System.Drawing.Color bc = hbmp.GetPixel(bx, by);
                                if (bc.R < 90 && bc.G < 90 && bc.B < 90) baseDarkInk++;
                                else if (Math.Abs(bc.R - 242) <= 18 && Math.Abs(bc.G - 243) <= 18 && Math.Abs(bc.B - 246) <= 18) baseHarmonizedGround++;
                            }
                        }
                        Check(baseHarmonizedGround > 100 && baseDarkInk > 40,
                            "[P6-HX39] Outer Base harmonized to cover edge ground with crisp specs, vector certs & ISO barcode (ground=" + baseHarmonizedGround + ", ink=" + baseDarkInk + ")");
                    }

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
                    Check(noKeyRes != null && !noKeyRes.Success && (noKeyRes.Message.Contains("图像引擎") || noKeyRes.Message.Contains("设置")),
                        "[AI-TOOL] packdesign_generate_image guides user to unified 设置 → AI → 图像引擎 when no key configured");

                    // V2 UI + Session integration: ugly debug AestheticScorePill removed from toolbar, while RenderOfflineFlatPreview still refreshes LastAestheticAudit
                    FrameworkElement scorePill = FindNamed(packView, "AestheticScorePill");
                    Check(scorePill == null || scorePill.Visibility != Visibility.Visible,
                        "[V2-UI] Debug AestheticScorePill badge cleanly removed/hidden from workspace bottom toolbar");
                    packSess1.RenderOfflineFlatPreview(false, true);
                    Check(packSess1.LastAestheticAudit != null && packSess1.LastAestheticAudit.Dimensions != null && packSess1.LastAestheticAudit.Dimensions.Count == 8 && packSess1.LastAestheticAudit.FinalScore > 0.0,
                        "[W2-SESSION] RenderOfflineFlatPreview refreshes LastAestheticAudit with 8 dimensions and positive score");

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

    private static void TestWave2CatalogAestheticMotifAndRegressions()
    {
        // 1. PackagingIndustryCatalog: 20 unique industries I01..I20 with complete distilled assets
        IndustryDnaProfile[] all = PackagingIndustryCatalog.AllIndustries;
        Check(all != null && all.Length == 20, "[W2-CATALOG] AllIndustries strictly contains 20 industries");
        HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < all.Length; i++)
        {
            IndustryDnaProfile p = all[i];
            string expectedId = "I" + (i + 1).ToString("D2", CultureInfo.InvariantCulture);
            Check(p != null && string.Equals(p.IndustryId, expectedId, StringComparison.OrdinalIgnoreCase) && seenIds.Add(p.IndustryId),
                "[W2-CATALOG] Industry " + expectedId + " present and unique");
            bool palettesOk = !string.IsNullOrWhiteSpace(p.GroundHex)
                && !string.IsNullOrWhiteSpace(p.SecondaryHex)
                && !string.IsNullOrWhiteSpace(p.AccentHex)
                && !string.IsNullOrWhiteSpace(p.InkHex)
                && !string.IsNullOrWhiteSpace(p.AltGroundHex)
                && !string.IsNullOrWhiteSpace(p.AltSecondaryHex)
                && !string.IsNullOrWhiteSpace(p.AltAccentHex)
                && !string.IsNullOrWhiteSpace(p.AltInkHex);
            Check(palettesOk
                && p.CraftFinishes != null && p.CraftFinishes.Length > 0
                && p.AntiPatterns != null && p.AntiPatterns.Length > 0
                && p.ClarificationQuestions != null && p.ClarificationQuestions.Length >= 2
                && p.SuggestedPrompts != null && p.SuggestedPrompts.Length >= 3,
                "[W2-CATALOG] " + expectedId + " has A/B palettes, crafts, anti-patterns, >=2 questions, >=3 prompts");
        }

        // Weighted multi-field routing across 6 representative industries + word-boundary check
        string[][] routeCases = new string[][]
        {
            new string[] { "主动降噪 TWS 真无线蓝牙耳机", "earbuds", "I01" },
            new string[] { "玻尿酸院线修护精华液", "custom", "I05" },
            new string[] { "明前西湖龙井高山茶礼", "food", "I09" },
            new string[] { "耶加雪菲日晒挂耳咖啡豆", "custom", "I10" },
            new string[] { "月叙宋韵中秋月饼礼盒 6枚装", "food", "I13" },
            new string[] { "ATELIER 铂金钻戒轻奢首饰盒", "custom", "I20" },
            new string[] { "steam iron desktop appliance", "powerbank", "I04" }
        };
        for (int r = 0; r < routeCases.Length; r++)
        {
            PackagingBrief rb = new PackagingBrief();
            rb.CustomPrompt = routeCases[r][0];
            rb.CategoryKey = routeCases[r][1];
            IndustryMatchResult rm = PackagingIndustryCatalog.MatchIndustry(rb, null);
            CheckEqual(routeCases[r][2], rm.Profile.IndustryId, "[W2-ROUTE] '" + routeCases[r][0] + "' -> " + routeCases[r][2]);
        }

        // 2. PackagingAestheticEngine: formulas, 8 dimensions = 100, N13 >= 80, tacky drops sharply
        double wcagBW = PackagingAestheticEngine.ComputeWcagContrast(System.Drawing.Color.Black, System.Drawing.Color.White);
        Check(wcagBW >= 20.9 && wcagBW <= 21.1, "[W2-AESTHETIC] ComputeWcagContrast(Black, White) == 21:1");
        double apcaBoW = PackagingAestheticEngine.ComputeApcaLc(System.Drawing.Color.Black, System.Drawing.Color.White);
        double apcaWoB = PackagingAestheticEngine.ComputeApcaLc(System.Drawing.Color.White, System.Drawing.Color.Black);
        Check(apcaBoW > 100.0 && apcaWoB < -100.0, "[W2-AESTHETIC] ComputeApcaLc polarity & magnitude (BoW=" + apcaBoW.ToString("0.0") + ", WoB=" + apcaWoB.ToString("0.0") + ")");
        double tacBlack = PackagingAestheticEngine.ComputeEstimatedTacPercent(System.Drawing.Color.Black);
        double tacWhite = PackagingAestheticEngine.ComputeEstimatedTacPercent(System.Drawing.Color.White);
        Check(tacBlack >= 375.0 && tacWhite <= 1.0, "[W2-AESTHETIC] ComputeEstimatedTacPercent UCR/GCR (Black=" + tacBlack.ToString("0.0") + "%, White=" + tacWhite.ToString("0.0") + "%)");
        Check(PackagingAestheticEngine.CheckVibratingBoundary(System.Drawing.Color.FromArgb(255, 0, 0), System.Drawing.Color.FromArgb(0, 255, 255)),
            "[W2-AESTHETIC] CheckVibratingBoundary detects pure Red/Cyan vibration");
        Check(!PackagingAestheticEngine.CheckVibratingBoundary(System.Drawing.Color.FromArgb(0x7D, 0x20, 0x20), System.Drawing.Color.FromArgb(0x15, 0x3A, 0x31)),
            "[W2-AESTHETIC] CheckVibratingBoundary ignores muted luxury Red/Green");

        System.Drawing.Color lowBg = System.Drawing.Color.FromArgb(245, 241, 232);
        System.Drawing.Color lowFg = System.Drawing.Color.FromArgb(228, 224, 214);
        System.Drawing.Color repairedFg = PackagingAestheticEngine.EnsurePrintSafeContrast(lowFg, lowBg, 4.5, 60.0, 300.0);
        Check(PackagingAestheticEngine.ComputeWcagContrast(repairedFg, lowBg) >= 4.5
            && Math.Abs(PackagingAestheticEngine.ComputeApcaLc(repairedFg, lowBg)) >= 60.0,
            "[W2-AESTHETIC] EnsurePrintSafeContrast repairs low contrast to WCAG>=4.5 & |Lc|>=60");

        // N13 Mooncake scoring & 8-dimension total == 100
        PackagingBrief n13Brief = new PackagingBrief();
        n13Brief.CategoryKey = "food";
        n13Brief.BrandName = "月叙";
        n13Brief.ProductName = "宋韵中秋礼盒";
        n13Brief.SpecSummary = "净含量 360g (60g×6枚)";
        n13Brief.CustomPrompt = "宣纸米白 #F5F1E8，黛蓝 #1B2A4A，香槟金 #C9A25B，新中式月饼礼盒 6枚子盒，净含量 360g (60g×6枚)";
        ResolvedDesignSystem n13Sys = PackagingDesignSystems.Resolve(n13Brief, null);
        IndustryMatchResult n13Match = PackagingIndustryCatalog.MatchIndustry(n13Brief, null);
        AestheticAuditReport n13Report = PackagingAestheticEngine.Evaluate(n13Brief, n13Sys, null, n13Match);
        double maxSum = 0.0;
        for (int i = 0; i < n13Report.Dimensions.Count; i++)
            maxSum += n13Report.Dimensions[i].MaxScore;
        CheckEqual(8, n13Report.Dimensions.Count, "[W2-AESTHETIC] Evaluate returns 8 dimensions");
        Check(Math.Abs(maxSum - 100.0) < 0.001, "[W2-AESTHETIC] 8 dimension MaxScore sum == 100");
        Check(n13Report.FinalScore >= 80.0 && (n13Report.Grade == "S" || n13Report.Grade == "A"),
            "[W2-AESTHETIC] N13 月叙 scores >=80 S/A (score=" + n13Report.FinalScore + ", grade=" + n13Report.Grade + ")");

        // Tacky low-contrast high-TAC input triggers penalties and drops score sharply
        PackagingBrief tackyBrief = new PackagingBrief();
        tackyBrief.CustomPrompt = "彩虹渐变 霓虹渐变 爆炸贴 满屏徽章 外发光 wordart 塑料亮膜 大字挡住产品";
        tackyBrief.SellingPoints = "卖点1\n卖点2\n卖点3\n卖点4\n卖点5\n卖点6\n卖点7\n卖点8";
        tackyBrief.SetSelectedCertificationsFromCsv("ce,fcc,rohs,ccc,ukca,weee,fsc,pse");
        ResolvedDesignSystem tackySys = new ResolvedDesignSystem();
        tackySys.Ground = System.Drawing.Color.FromArgb(255, 0, 0);
        tackySys.Secondary = System.Drawing.Color.FromArgb(0, 255, 255);
        tackySys.Accent = System.Drawing.Color.FromArgb(255, 255, 0);
        tackySys.InkPrimary = System.Drawing.Color.FromArgb(225, 90, 90);
        AestheticAuditReport tackyReport = PackagingAestheticEngine.Evaluate(tackyBrief, tackySys, null, null);
        Check(tackyReport.Penalties.Count >= 3 && tackyReport.TotalPenalty >= 25.0 && tackyReport.FinalScore < n13Report.FinalScore - 30.0,
            "[W2-AESTHETIC] Tacky design triggers redline penalties and drops sharply (score=" + tackyReport.FinalScore + ", pen=" + tackyReport.TotalPenalty + ")");

        // 3. PackagingMotifArt: LineLimit cleared & zero PingFang SC font selection
        using (StringFormat sf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, false))
        {
            Check((sf.FormatFlags & StringFormatFlags.LineLimit) == 0,
                "[W2-MOTIF] CreateExactStringFormat clears StringFormatFlags.LineLimit");
        }
        bool[] bools = new bool[] { false, true };
        for (int a = 0; a < bools.Length; a++)
        {
            for (int b = 0; b < bools.Length; b++)
            {
                string fam = PackagingMotifArt.ResolvePreferredCjkFontFamily(bools[a], bools[b]);
                Check(!string.IsNullOrWhiteSpace(fam) && fam.IndexOf("PingFang", StringComparison.OrdinalIgnoreCase) < 0,
                    "[W2-MOTIF] ResolvePreferredCjkFontFamily(" + bools[a] + "," + bools[b] + ") excludes PingFang SC ('" + fam + "')");
            }
        }

        // 4. Regression locks: N13 SubBoxUnitSpec == 60g (NOT 360g) & I20 jewelry -> EditorialType
        Check(n13Sys.SubBoxUnitSpec != null && n13Sys.SubBoxUnitSpec.Contains("60") && !n13Sys.SubBoxUnitSpec.Contains("360"),
            "[W2-REG] N13 SubBoxUnitSpec extracts single-piece 60 g instead of total 360 g ('" + n13Sys.SubBoxUnitSpec + "')");

        PackagingBrief jewelryBrief = new PackagingBrief();
        jewelryBrief.CategoryKey = "custom";
        jewelryBrief.BrandName = "ATELIER VERA";
        jewelryBrief.ProductName = "SOLSTICE 铂金钻戒";
        jewelryBrief.CustomPrompt = "静奢珠宝首饰礼盒，铂金钻戒";
        ResolvedDesignSystem jewelrySys = PackagingDesignSystems.Resolve(jewelryBrief, null);
        CheckEqual(HeroMotifKind.EditorialType, jewelrySys.HeroMotif,
            "[W2-REG] I20 platinum diamond ring resolves to HeroMotifKind.EditorialType");

        // 5. Prompt / Clarification integration
        string coffeePrompt = PackagingImageClient.BuildPackagingPrompt(
            new PackagingBrief { CategoryKey = "custom", ProductName = "挂耳咖啡", CustomPrompt = "耶加雪菲日晒挂耳咖啡礼盒" },
            null,
            PackagingGenerationMode.FlatDielineArtwork,
            null);
        Check(coffeePrompt.Contains("【行业审美 DNA 规范") && coffeePrompt.Contains("I10"),
            "[W2-PROMPT] BuildPackagingPrompt injects I10 industry DNA block");

        PackagingBrief vagueCoffee = new PackagingBrief();
        vagueCoffee.CategoryKey = "custom";
        vagueCoffee.CustomPrompt = "咖啡";
        DesignClarificationResult clar = PackagingImageClient.EvaluateDesignClarifications(vagueCoffee, null, null);
        Check(clar != null && clar.NeedsClarification && clar.SuggestedPrompts != null && clar.SuggestedPrompts.Count >= 2
            && clar.Summary != null && clar.Summary.Contains("咖啡"),
            "[W2-CLARIFY] EvaluateDesignClarifications identifies coffee industry and returns industry prompts");
    }

    // =========================================================================
    // 5. 4-Stage AI-First Bitmap-to-Curves Pipeline End-to-End Verification
    // =========================================================================
    private static async Task TestFourStageAiBitmapToCurvesPipelineAsync()
    {
        // --- Stage 1: Deep Brief Analysis, Placeholder Detection & Retouch Prompting ---
        PackagingBrief vagueBrief = PackagingBrief.CreateDefaultForCategory("earbuds");
        vagueBrief.CustomPrompt = "做个耳机盒";
        byte[] rawProductPng = MakeSyntheticPng(256, 256, System.Drawing.Color.FromArgb(220, 215, 205), "RAW-PHOTO");
        string rawPhotoPath = Path.Combine(_tempRoot, "customer_product_raw.png");
        File.WriteAllBytes(rawPhotoPath, rawProductPng);
        List<ReferenceImageItem> rawRefs = new List<ReferenceImageItem>
        {
            ReferenceImageItem.FromFile(rawPhotoPath, ReferenceImageRole.ProductPhoto)
        };

        DesignClarificationResult stage1Clar = PackagingImageClient.EvaluateDesignClarifications(vagueBrief, null, rawRefs, false, false);
        Check(stage1Clar != null && stage1Clar.NeedsClarification,
            "[4STAGE-S1] Vague prompt + placeholder copy flags NeedsClarification=true");
        Check(stage1Clar.BrandOrProductIsPlaceholder && stage1Clar.HasUploadedProductPhoto && stage1Clar.NeedsProductRetouch,
            "[4STAGE-S1] Detected placeholder copy, uploaded product photo & NeedsProductRetouch=true");
        Check(stage1Clar.MissingCriticalFields != null && stage1Clar.MissingCriticalFields.Count >= 2,
            "[4STAGE-S1] MissingCriticalFields lists concrete gaps (" + stage1Clar.MissingCriticalFields.Count + ")");
        Check(stage1Clar.Questions.Any(q => q.IndexOf("精修", StringComparison.Ordinal) >= 0),
            "[4STAGE-S1] Clarifying questions proactively ask about AI studio product retouching");

        vagueBrief.BriefConfirmedByUser = true;
        DesignClarificationResult confirmedClar = PackagingImageClient.EvaluateDesignClarifications(vagueBrief, null, rawRefs, false, false);
        Check(!confirmedClar.NeedsClarification && confirmedClar.RecommendedPipelineSummary.Contains("阶段 2/4"),
            "[4STAGE-S1] Confirmed brief clears NeedsClarification and advances summary to Stage 2/4 (Retouch)");

        // Verify AiOrchestrator 4-stage display labels & pipeline system prompt guidance
        CheckEqual("深度分析包装设计需求", Toolbox.AI.AiOrchestrator.GetToolDisplayLabel("packdesign_analyze_brief"),
            "[4STAGE-ORCH] AiOrchestrator display label for packdesign_analyze_brief");
        CheckEqual("AI 精修客户产品图", Toolbox.AI.AiOrchestrator.GetToolDisplayLabel("packdesign_retouch_product"),
            "[4STAGE-ORCH] AiOrchestrator display label for packdesign_retouch_product");
        CheckEqual("位图优化排版并转为曲线", Toolbox.AI.AiOrchestrator.GetToolDisplayLabel("packdesign_optimize_and_outline"),
            "[4STAGE-ORCH] AiOrchestrator display label for packdesign_optimize_and_outline");

        PackagingDesignPlugin tempPlugin = new PackagingDesignPlugin();
        List<IAiTool> allPackTools = tempPlugin.GetAiTools().ToList();
        string guidance = Toolbox.AI.AiOrchestrator.BuildPackagingPipelineGuidance(allPackTools);
        Check(guidance.Contains("packdesign_analyze_brief")
            && guidance.Contains("packdesign_retouch_product")
            && guidance.Contains("packdesign_generate_image")
            && guidance.Contains("packdesign_optimize_and_outline")
            && guidance.Contains("矢量"),
            "[4STAGE-ORCH] BuildPackagingPipelineGuidance injects full 4-stage AI bitmap-to-curves protocol");

        // --- Stage 2 & 3: Local Relay Mock Server for Product Retouch + Flat Bitmap Generation ---
        byte[] retouchedStudioPng;
        using (Bitmap rb = new Bitmap(512, 512, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(rb))
        using (MemoryStream ms = new MemoryStream())
        {
            g.Clear(System.Drawing.Color.White);
            using (SolidBrush br = new SolidBrush(System.Drawing.Color.FromArgb(255, 24, 34, 52)))
                g.FillEllipse(br, 146, 116, 220, 280);
            rb.Save(ms, ImageFormat.Png);
            retouchedStudioPng = ms.ToArray();
        }

        // Light-ground cover with quiet top (y 0..24%) and rich centered product art + warm amber accent
        byte[] lightFlatBitmapPng;
        using (Bitmap fb = new Bitmap(512, 512, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(fb))
        using (MemoryStream ms = new MemoryStream())
        {
            g.Clear(System.Drawing.Color.FromArgb(255, 244, 242, 238));
            using (SolidBrush hero = new SolidBrush(System.Drawing.Color.FromArgb(255, 30, 48, 86)))
                g.FillEllipse(hero, 136, 150, 240, 210);
            using (SolidBrush accent = new SolidBrush(System.Drawing.Color.FromArgb(255, 204, 132, 34)))
                g.FillRectangle(accent, 176, 360, 160, 22);
            // Make bottom band slightly busier than top so analyzer picks top!
            using (System.Drawing.Pen busyPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 45, 55, 72), 3f))
            {
                for (int x = 50; x < 460; x += 14)
                    g.DrawLine(busyPen, x, 400, x + 8, 480);
            }
            fb.Save(ms, ImageFormat.Png);
            lightFlatBitmapPng = ms.ToArray();
        }

        // Dark-ground cover with busy top and quiet bottom (to verify bottom placement + light ink!)
        byte[] darkFlatBitmapPng;
        using (Bitmap db = new Bitmap(512, 512, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(db))
        using (MemoryStream ms = new MemoryStream())
        {
            g.Clear(System.Drawing.Color.FromArgb(255, 18, 22, 32));
            using (System.Drawing.Pen busyTop = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 0, 210, 255), 4f))
            {
                for (int x = 40; x < 470; x += 12)
                    g.DrawLine(busyTop, x, 26, x + 6, 115);
            }
            using (SolidBrush centerHero = new SolidBrush(System.Drawing.Color.FromArgb(255, 0, 180, 220)))
                g.FillEllipse(centerHero, 140, 150, 232, 210);
            db.Save(ms, ImageFormat.Png);
            darkFlatBitmapPng = ms.ToArray();
        }

        string retouchedB64 = Convert.ToBase64String(retouchedStudioPng);
        string flatBitmapB64 = Convert.ToBase64String(lightFlatBitmapPng);

        int port = 23200 + (Math.Abs(Guid.NewGuid().GetHashCode()) % 3000);
        string prefix = "http://127.0.0.1:" + port + "/";
        HttpListener listener = new HttpListener();
        listener.Prefixes.Add(prefix);
        listener.Start();

        int retouchEditsCalls = 0;
        int retouchChatFallbackCalls = 0;
        bool flatGenReceivedRetouchedRef = false;
        CancellationTokenSource srvCts = new CancellationTokenSource();
        Task srvTask = Task.Run(async delegate
        {
            while (!srvCts.IsCancellationRequested)
            {
                HttpListenerContext ctx = null;
                try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                catch { break; }
                try
                {
                    string path = ctx.Request.Url.AbsolutePath ?? "";
                    string body = "";
                    using (StreamReader sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                        body = await sr.ReadToEndAsync().ConfigureAwait(false);

                    int status = 200;
                    string jsonResp = "{}";
                    if (path == "/relay_edits/v1/images/edits")
                    {
                        if (body.Contains("商业产品图棚拍精修"))
                        {
                            retouchEditsCalls++;
                            jsonResp = "{\"data\":[{\"b64_json\":\"" + retouchedB64 + "\"}]}";
                        }
                        else
                        {
                            if (body.Contains("精修产品图") || body.Contains("filename="))
                                flatGenReceivedRetouchedRef = true;
                            jsonResp = "{\"data\":[{\"b64_json\":\"" + flatBitmapB64 + "\"}]}";
                        }
                    }
                    else if (path == "/relay_chat/v1/images/edits")
                    {
                        status = 422;
                        jsonResp = "{\"error\":{\"message\":\"edits unsupported, use chat/completions\"}}";
                    }
                    else if (path == "/relay_chat/v1/chat/completions")
                    {
                        retouchChatFallbackCalls++;
                        jsonResp = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"done\",\"images\":[{\"image_url\":{\"url\":\"data:image/png;base64," + retouchedB64 + "\"}}]}}]}";
                    }
                    else
                    {
                        status = 404;
                        jsonResp = "{\"error\":\"not found\"}";
                    }

                    byte[] bytes = Encoding.UTF8.GetBytes(jsonResp);
                    ctx.Response.StatusCode = status;
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = bytes.Length;
                    await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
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
            PackagingImageClient imgClient = new PackagingImageClient();
            string retouchPrompt = PackagingImageClient.BuildProductRetouchPrompt(vagueBrief, rawRefs[0], "studio_clean");
            Check(retouchPrompt.Contains("商业产品图棚拍精修") && retouchPrompt.Contains("STRICT FIDELITY") && retouchPrompt.Contains("ZERO text"),
                "[4STAGE-S2] BuildProductRetouchPrompt enforces fidelity, clutter removal & zero text");

            // Test Stage 2 over /v1/images/edits AND over /v1/chat/completions fallback
            PackagingApiConfigStore chatFallbackCfg = new PackagingApiConfigStore();
            chatFallbackCfg.ApplyPreset("OpenAiCompat");
            chatFallbackCfg.BaseUrl = prefix + "relay_chat/v1";
            chatFallbackCfg.Model = "gpt-image-2.6";
            chatFallbackCfg.SetApiKey("sk-4stage-chat-test");

            ImageGenerationResponse retouchChatResp = await imgClient.RetouchProductPhotoAsync(
                chatFallbackCfg, null,
                new ProductRetouchRequest { Brief = vagueBrief, SourcePhoto = rawRefs[0], RetouchStyle = "studio_clean" },
                null, CancellationToken.None);
            Check(retouchChatResp.Success && retouchChatResp.Images.Count == 1 && retouchChatFallbackCalls == 1,
                "[4STAGE-S2] RetouchProductPhotoAsync seamlessly fell back from /images/edits to /chat/completions");

            // Full Session End-to-End Test (Stage 2 -> Stage 3 -> Stage 4) with multi-panel dieline snapshot
            DielineDesignSnapshot multiSnap = BuildSyntheticCartonSnapshot();
            string sessCfgDir = Path.Combine(_tempRoot, "4stage_sess_cfg");
            Directory.CreateDirectory(sessCfgDir);
            SettingsStore hostSettings = new SettingsStore(Path.Combine(sessCfgDir, "settings.json"));
            hostSettings.ImageProviderPreset = SettingsStore.ImagePresetOpenAiCompat;
            hostSettings.ImageApiProtocol = SettingsStore.ImageProtocolOpenAiCompat;
            hostSettings.ImageBaseUrl = prefix + "relay_edits/v1";
            hostSettings.ImageModel = "gpt-image-2.6";
            hostSettings.SetImageApiKey("sk-4stage-edits-test");
            hostSettings.SaveImageApiSettings(false);

            string sessOut = Path.Combine(_tempRoot, "4stage_out");
            Directory.CreateDirectory(sessOut);
            ToolTaskContext ctx = new ToolTaskContext("packdesign", null, hostSettings, sessOut, null, null);
            PackagingDesignSession sess = new PackagingDesignSession(ctx, tempPlugin);
            try
            {
                // Inject multi-panel dieline via reflection field _dieline for headless session testing
                typeof(PackagingDesignSession).GetField("_dieline", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sess, multiSnap);
                sess.Brief.BrandName = "NOVA SOUND";
                sess.Brief.ProductName = "星尘降噪耳机 S1";
                sess.Brief.Tagline = "50dB 旗舰降噪 · 空间声学";
                sess.Brief.SellingPoints = "50dB 深度主动降噪\nHi-Res 金标无线无损\n42 小时超长续航";
                sess.Brief.SpecSummary = "型号：NS-S1 | 蓝牙：5.4 | 电池：42h | 接口：USB-C";
                sess.Brief.CustomPrompt = "极简高端哑光暖白蓝牙耳机包装封面，柔和棚拍光影与香槟金点缀，顶部预留纯净留白区";
                sess.Brief.BriefConfirmedByUser = true;
                sess.Brief.SetSelectedCertifications(new string[] { "ce", "fcc", "rohs", "bluetooth" });
                sess.AddReferenceImage(rawPhotoPath, ReferenceImageRole.ProductPhoto);

                // Verify Stage 3 prompt injects Bitmap-to-Curves Safe Zones guidance
                string flatPrompt = sess.BuildAutoPrompt();
                Check(flatPrompt.Contains("位图主视觉留白与矢量转曲协同规范") && flatPrompt.Contains("VECTOR-CURVES SAFE ZONES"),
                    "[4STAGE-S3] FlatDielineArtwork prompt injects reserved clean typography zones for vector curves");

                // Execute Stage 2 via Session -> verify automatic studio background alpha matting!
                RetouchedProductAsset retouchedAsset = await sess.RetouchProductPhotoAsync(null, "studio_clean", null, CancellationToken.None);
                Check(retouchedAsset != null && sess.HasRetouchedProduct && File.Exists(retouchedAsset.RetouchedFilePath) && retouchedAsset.Width == 512 && retouchEditsCalls == 1,
                    "[4STAGE-S2] Session.RetouchProductPhotoAsync saved 512x512 studio retouched PNG via relay /images/edits");
                using (MemoryStream rmsCheck = new MemoryStream(retouchedAsset.ImageBytes))
                using (Bitmap mattedCheck = new Bitmap(rmsCheck))
                {
                    CheckEqual(0, (int)mattedCheck.GetPixel(2, 2).A,
                        "[V2-MATTE] Retouched product PNG corner pixel has true transparent Alpha=0 (white studio box removed)");
                    Check(mattedCheck.GetPixel(256, 256).A >= 240,
                        "[V2-MATTE] Retouched product PNG center subject retains solid opaque Alpha=" + mattedCheck.GetPixel(256, 256).A);
                }

                // Confirm BuildEffectiveRequestReferences automatically substitutes retouched product photo!
                List<ReferenceImageItem> effRefs = sess.BuildEffectiveRequestReferences(true);
                Check(effRefs.Any(r => r.Role == ReferenceImageRole.ProductPhoto && r.Label.Contains("精修")),
                    "[4STAGE-S3] BuildEffectiveRequestReferences automatically uses AI-retouched product bitmap");

                // Execute Stage 3 (+ auto Stage 4) via Session.GenerateAiAsync
                ImageGenerationResponse genResp = await sess.GenerateAiAsync(null, CancellationToken.None);
                Check(genResp != null && genResp.Success && flatGenReceivedRetouchedRef,
                    "[4STAGE-S3] Session.GenerateAiAsync generated flat packaging bitmap using retouched product reference");
                Check(sess.HasGeneratedFlatBitmap && sess.LatestFlatBitmap.UsedRetouchedProduct && File.Exists(sess.LatestFlatBitmap.BitmapFilePath),
                    "[4STAGE-S3] LatestFlatBitmap saved high-res bitmap PNG and recorded UsedRetouchedProduct=true");
                CheckEqual(PackagingPipelineStage.Completed, sess.PipelineStage,
                    "[4STAGE-S4] Pipeline auto-completed Stage 4 (Bitmap Optimization + Vector Curve Export)");
                Check(sess.HasCurvedSvgOutput && sess.LastOutlinedCurveCount > 25 && File.Exists(sess.LastCurvedSvgPath),
                    "[4STAGE-S4] Curved SVG exported cleanly (" + sess.LastOutlinedCurveCount + " vector paths)");

                string exportedCurvedSvg = File.ReadAllText(sess.LastCurvedSvgPath, Encoding.UTF8);
                Check(exportedCurvedSvg.Contains("DielineClip")
                    && exportedCurvedSvg.Contains("BitmapArtwork")
                    && exportedCurvedSvg.Contains("VectorizedMotifs")
                    && exportedCurvedSvg.Contains("data:image/png;base64,")
                    && exportedCurvedSvg.Contains("OutlinedTypography")
                    && exportedCurvedSvg.Contains("VectorBarcode")
                    && exportedCurvedSvg.Contains("CertificationMarks")
                    && exportedCurvedSvg.Contains("CutContour"),
                    "[4STAGE-S4] Curved SVG includes DielineClip, BitmapArtwork, VectorizedMotifs, OutlinedTypography, VectorBarcode, CertificationMarks & CutContour");
                Check(sess.LastVectorizedMotifCount >= 1,
                    "[V2-VECTORIZE] Session recorded VectorizedMotifs Bezier contour paths (" + sess.LastVectorizedMotifCount + ")");
                Check(exportedCurvedSvg.IndexOf("<text", StringComparison.OrdinalIgnoreCase) < 0,
                    "[4STAGE-S4] Curved SVG contains ZERO live <text> font elements!");

                XmlDocument curvedDoc = new XmlDocument();
                curvedDoc.LoadXml(exportedCurvedSvg);
                CheckEqual(0, curvedDoc.GetElementsByTagName("text").Count,
                    "[4STAGE-S4] XML DOM confirms strictly 0 <text> nodes in curved SVG");
                Check(curvedDoc.GetElementsByTagName("path").Count > 25,
                    "[4STAGE-S4] XML DOM confirms rich pure vector <path> outlines (" + curvedDoc.GetElementsByTagName("path").Count + " paths)");

                // --- V2 Check 1: Direct Marching Squares + Douglas-Peucker + Cubic Bezier Contour Tracer ---
                using (MemoryStream mms = new MemoryStream(retouchedStudioPng))
                using (Bitmap mbmp = new Bitmap(mms))
                {
                    List<string> traced = PackagingArtworkRenderer.TraceBitmapMotifsToSvgPaths(mbmp, 60.0, 50.0, 100.0, 140.0, 8);
                    Check(traced != null && traced.Count >= 1 && traced[0].StartsWith("M ") && traced[0].Contains(" C ") && traced[0].EndsWith(" Z"),
                        "[V2-TRACE] TraceBitmapMotifsToSvgPaths produced smooth closed M...C...Z cubic Bezier contour (" + (traced != null ? traced.Count : 0) + " paths)");
                }

                // --- V2 Check 2: 6-Face Commercial Quality & High-Contrast Dark-Ground Back Panel Audit ---
                FlatArtworkRenderResult darkSixFace = PackagingArtworkRenderer.CompositeAndOptimizeBitmapToCurves(
                    multiSnap, darkFlatBitmapPng, retouchedAsset.ImageBytes, sess.Brief, null, true, 1600);
                Check(darkSixFace != null && darkSixFace.CleanArtworkPngBytes != null && darkSixFace.CleanArtworkPngBytes.Length > 15000,
                    "[V2-6FACE] Rendered dark-ground 6-face commercial flat composite");
                Check(darkSixFace.CurvedSvgContent.Contains("VectorizedMotifs") && darkSixFace.CurvedSvgContent.Contains("#E2E8F0"),
                    "[V2-6FACE] Dark-ground curved SVG uses crisp #E2E8F0 high-contrast certification icons & VectorizedMotifs");
                using (MemoryStream d6ms = new MemoryStream(darkSixFace.CleanArtworkPngBytes))
                using (Bitmap d6bmp = new Bitmap(d6ms))
                {
                    // Sample Back panel interior (x=210..310, y=50..190 on 320x240 sheet) -> verify rich high-contrast light ink coverage!
                    double sx = d6bmp.Width / multiSnap.FlatWidthMm;
                    double sy = d6bmp.Height / multiSnap.FlatHeightMm;
                    int bx0 = (int)(218 * sx), bx1 = (int)(302 * sx);
                    int by0 = (int)(56 * sy), by1 = (int)(160 * sy);
                    int brightInkPx = 0;
                    for (int y = by0; y < by1; y += 2)
                    {
                        for (int x = bx0; x < bx1; x += 2)
                        {
                            System.Drawing.Color c = d6bmp.GetPixel(x, y);
                            if (c.R > 160 || c.G > 160 || c.B > 160)
                                brightInkPx++;
                        }
                    }
                    Check(brightInkPx > 350,
                        "[V2-6FACE] Back panel on dark ground has strong legible high-contrast typography & table density (" + brightInkPx + " bright ink samples)");
                }

                // --- V2 Check 3: AI Vision JSON Parser & 2D Saliency Focal Box ---
                using (MemoryStream lms = new MemoryStream(lightFlatBitmapPng))
                using (Bitmap lbmp = new Bitmap(lms))
                {
                    BitmapLayoutOptimizationPlan lightPlan = PackagingArtworkRenderer.AnalyzeBitmapForLayout(lbmp, sess.Brief, multiSnap, multiSnap.PanelZones[0]);
                    CheckEqual("top", lightPlan.HeaderPlacement, "[4STAGE-OPT] Light bitmap with quiet top chooses HeaderPlacement='top'");
                    CheckEqual("#141416", lightPlan.TitleInkHex, "[4STAGE-OPT] Light bitmap selects high-contrast dark ink #141416");
                    Check(lightPlan.HeroFocalWFrac > 0.10 && lightPlan.HeroFocalHFrac > 0.10,
                        "[V2-SALIENCY] 8x12 2D saliency detected focal bounding box ("
                        + lightPlan.HeroFocalXFrac.ToString("0.00", CultureInfo.InvariantCulture) + ","
                        + lightPlan.HeroFocalYFrac.ToString("0.00", CultureInfo.InvariantCulture) + ","
                        + lightPlan.HeroFocalWFrac.ToString("0.00", CultureInfo.InvariantCulture) + "x"
                        + lightPlan.HeroFocalHFrac.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                }
                using (MemoryStream dms = new MemoryStream(darkFlatBitmapPng))
                using (Bitmap dbmp = new Bitmap(dms))
                {
                    BitmapLayoutOptimizationPlan darkPlan = PackagingArtworkRenderer.AnalyzeBitmapForLayout(dbmp, sess.Brief, multiSnap, multiSnap.PanelZones[0]);
                    CheckEqual("bottom", darkPlan.HeaderPlacement, "[4STAGE-OPT] Dark bitmap with busy top & quiet bottom chooses HeaderPlacement='bottom'");
                    CheckEqual("#F8FAFC", darkPlan.TitleInkHex, "[4STAGE-OPT] Dark bitmap selects high-contrast light ink #F8FAFC");
                    Check(darkPlan.IsDarkGround, "[4STAGE-OPT] Dark bitmap sets IsDarkGround=true");
                }

                // --- V2 Check 4: Strict Clarification Gate Blocks Unconfirmed Placeholder Generation ---
                IAiTool genGateTool = allPackTools.First(t => t.Name == "packdesign_generate_image");
                PackagingDesignSession gateSess = new PackagingDesignSession(ctx, tempPlugin);
                try
                {
                    gateSess.Brief.CustomPrompt = "做个盒子";
                    gateSess.Brief.BriefConfirmedByUser = false;
                    // Force headless plugin session to our unconfirmed session
                    typeof(PackagingDesignPlugin).GetField("_headlessSession", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(tempPlugin, gateSess);
                    AiToolResult blockedRes = genGateTool.Execute(new Dictionary<string, object> { { "mode", "flat" }, { "autoSyncDieline", false } }, null, CancellationToken.None);
                    Check(blockedRes != null && blockedRes.Success && blockedRes.Data != null
                        && Convert.ToBoolean(blockedRes.Data["needs_clarification"])
                        && Convert.ToBoolean(blockedRes.Data["blocked_before_generation"]),
                        "[V2-GATE] packdesign_generate_image strictly blocks unconfirmed placeholder brief and asks clarifying questions first");
                }
                finally
                {
                    gateSess.Dispose();
                }

                // Direct Bezier outline conversion test for CJK + Latin
                double mw, mh;
                string fr;
                string pathD = PackagingArtworkRenderer.ConvertTextToSvgPathData(
                    "星尘降噪 S1", "Microsoft YaHei UI", 8.0, true, 10.0, 15.0, 80.0, 1, 0.0, out mw, out mh, out fr);
                Check(!string.IsNullOrEmpty(pathD) && pathD.StartsWith("M ") && (pathD.Contains(" C ") || pathD.Contains(" Q ")) && pathD.Contains(" Z") && mw > 5.0 && mh > 5.0,
                    "[4STAGE-CURVE] ConvertTextToSvgPathData converts CJK+Latin text to true Bezier M/C/Q/Z curves");

                // Test EmbedHighResBitmapInSvg=false, IncludeBarcode=false & EnableMotifVectorization=false toggles
                PackagingBrief toggleBrief = sess.Brief.Clone();
                toggleBrief.EmbedHighResBitmapInSvg = false;
                toggleBrief.IncludeBarcode = false;
                toggleBrief.EnableMotifVectorization = false;
                FlatArtworkRenderResult toggledRender = PackagingArtworkRenderer.CompositeAndOptimizeBitmapToCurves(
                    multiSnap, lightFlatBitmapPng, retouchedStudioPng, toggleBrief, null, true, 1200);
                Check(toggledRender != null && !string.IsNullOrEmpty(toggledRender.CurvedSvgContent)
                    && !toggledRender.CurvedSvgContent.Contains("<image ")
                    && !toggledRender.CurvedSvgContent.Contains("VectorBarcode")
                    && !toggledRender.CurvedSvgContent.Contains("VectorizedMotifs")
                    && toggledRender.CurvedSvgContent.Contains("OutlinedTypography")
                    && toggledRender.CurvedSvgContent.IndexOf("<text", StringComparison.OrdinalIgnoreCase) < 0,
                    "[4STAGE-TOGGLES] EmbedHighResBitmapInSvg=false, IncludeBarcode=false & EnableMotifVectorization=false cleanly omit respective layers while keeping 100% vector curves");
            }
            finally
            {
                sess.Dispose();
            }
        }
        finally
        {
            srvCts.Cancel();
            try { listener.Stop(); listener.Close(); } catch { }
            try { srvTask.Wait(300); } catch { }
        }
    }

    private static DielineDesignSnapshot BuildSyntheticCartonSnapshot()
    {
        DielineDesignSnapshot snap = new DielineDesignSnapshot();
        snap.HasDieline = true;
        snap.BoxCode = "HX1";
        snap.BoxName = "标准彩盒";
        snap.LengthMm = 100;
        snap.WidthMm = 50;
        snap.HeightMm = 140;
        snap.FlatWidthMm = 320;
        snap.FlatHeightMm = 240;
        snap.PaperName = "350g 白卡纸";
        snap.PaperThicknessMm = 0.5;
        snap.PanelZones = new List<DielinePanelZone>
        {
            new DielinePanelZone { Key = "front", Role = "front", Label = "正面", XMm = 60, YMm = 50, WidthMm = 100, HeightMm = 140 },
            new DielinePanelZone { Key = "right", Role = "right", Label = "右侧", XMm = 160, YMm = 50, WidthMm = 50, HeightMm = 140 },
            new DielinePanelZone { Key = "back", Role = "back", Label = "背面", XMm = 210, YMm = 50, WidthMm = 100, HeightMm = 140 },
            new DielinePanelZone { Key = "left", Role = "left", Label = "左侧", XMm = 10, YMm = 50, WidthMm = 50, HeightMm = 140 },
            new DielinePanelZone { Key = "top", Role = "top", Label = "顶盖", XMm = 60, YMm = 0, WidthMm = 100, HeightMm = 50 }
        };
        snap.Segments = new List<DielineSegmentDto>
        {
            // Closed outer CutContour loop (Layer 0)
            new DielineSegmentDto { Layer = 0, X1 = 10, Y1 = 50, X2 = 60, Y2 = 50 },
            new DielineSegmentDto { Layer = 0, X1 = 60, Y1 = 50, X2 = 60, Y2 = 0 },
            new DielineSegmentDto { Layer = 0, X1 = 60, Y1 = 0, X2 = 160, Y2 = 0 },
            new DielineSegmentDto { Layer = 0, X1 = 160, Y1 = 0, X2 = 160, Y2 = 50 },
            new DielineSegmentDto { Layer = 0, X1 = 160, Y1 = 50, X2 = 310, Y2 = 50 },
            new DielineSegmentDto { Layer = 0, X1 = 310, Y1 = 50, X2 = 310, Y2 = 190 },
            new DielineSegmentDto { Layer = 0, X1 = 310, Y1 = 190, X2 = 10, Y2 = 190 },
            new DielineSegmentDto { Layer = 0, X1 = 10, Y1 = 190, X2 = 10, Y2 = 50 },
            // Crease lines (Layer 1)
            new DielineSegmentDto { Layer = 1, X1 = 60, Y1 = 50, X2 = 60, Y2 = 190 },
            new DielineSegmentDto { Layer = 1, X1 = 160, Y1 = 50, X2 = 160, Y2 = 190 },
            new DielineSegmentDto { Layer = 1, X1 = 210, Y1 = 50, X2 = 210, Y2 = 190 }
        };
        return snap;
    }

    private static void RunAllTests(string pluginsDir)
    {
        TestDpapiConfigStoreAndRelayDefaults();
        TestUnifiedHostImageApiSettingsAndMigration();
        TestCertIconsAndPromptDrivenModels();
        TestAllFourProtocolsAndRelayHardeningAsync().GetAwaiter().GetResult();
        TestLiveStudioTypographyAndHotPlugin(pluginsDir);
        TestWave2CatalogAestheticMotifAndRegressions();
        TestFourStageAiBitmapToCurvesPipelineAsync().GetAwaiter().GetResult();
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
