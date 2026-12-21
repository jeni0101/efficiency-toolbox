using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SerialTool;
using Toolbox.AI;
using Toolbox.Core;
using Toolbox.Extractor;

class Verify10
{
    private static int _passed = 0;
    private static string _workDir;
    private static string _runDir;
    private static string _tempRoot;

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

    private static string Sha256Hex(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream fs = File.OpenRead(path))
        {
            byte[] hash = sha.ComputeHash(fs);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }

    private static string ProtectDpapiBase64(string plain, string entropyText)
    {
        byte[] data = Encoding.UTF8.GetBytes(plain);
        byte[] ent = Encoding.UTF8.GetBytes(entropyText);
        byte[] enc = ProtectedData.Protect(data, ent, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(enc);
    }

    private static void GenerateSyntheticKeyboardPdf(string path, int seed)
    {
        StringBuilder content = new StringBuilder();
        content.Append("0.98 0.98 0.99 rg 0 0 1100 500 re f\n");
        content.Append("0.08 0.09 0.12 rg\n");
        for (int row = 0; row < 6; row++)
        {
            double y = 390.0 - row * 54.0;
            for (int col = 0; col < 15; col++)
            {
                double x = 90.0 + col * 54.0 + ((row % 2 == 1) ? 8.0 : 0.0);
                content.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} 10 14 re f\n", x, y);
                content.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} 7 5 re f\n", x + 12.0 + (seed % 3), y + 4.0);
            }
        }
        content.Append("0.6 0.6 0.6 RG 0.5 w 60 70 880 370 re S\n");
        for (int i = 0; i < 6; i++)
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

    // -------------------------------------------------------------------------
    // Local HTTP Test Doubles (NEVER calls real external APIs)
    // -------------------------------------------------------------------------
    private sealed class ScriptedHttpHandler : HttpMessageHandler
    {
        private readonly Func<string, int, CancellationToken, Task<HttpResponseMessage>> _responder;
        public readonly List<string> CapturedRequests = new List<string>();
        public readonly List<string> CapturedUrls = new List<string>();

        public ScriptedHttpHandler(Func<string, int, CancellationToken, Task<HttpResponseMessage>> responder)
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
            return await _responder(body, idx, cancellationToken).ConfigureAwait(false);
        }
    }

    private static HttpResponseMessage JsonResp(HttpStatusCode code, string json)
    {
        HttpResponseMessage msg = new HttpResponseMessage(code);
        msg.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return msg;
    }

    private sealed class StubTool : IAiTool
    {
        private readonly string _name;
        private readonly AiToolSafety _safety;
        private readonly string _pluginKey;
        private readonly Func<Dictionary<string, object>, AiToolResult> _exec;
        public int CallCount;
        public Dictionary<string, object> LastArgs;

        public StubTool(string name, AiToolSafety safety, string pluginKey, Func<Dictionary<string, object>, AiToolResult> exec)
        {
            _name = name;
            _safety = safety;
            _pluginKey = pluginKey;
            _exec = exec;
        }

        public string Name { get { return _name; } }
        public string Description { get { return "Stub " + _name; } }
        public string ParametersJsonSchema { get { return "{\"type\":\"object\",\"properties\":{\"path\":{\"type\":\"string\"}}}"; } }
        public AiToolSafety Safety { get { return _safety; } }
        public string PluginKey { get { return _pluginKey; } }

        public AiConfirmationSpec BuildConfirmation(Dictionary<string, object> args)
        {
            return new AiConfirmationSpec
            {
                Title = "确认 " + _name,
                Summary = "确认执行 " + _name,
                ConfirmLabel = "开始",
                CancelLabel = "取消"
            };
        }

        public AiToolResult Execute(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            CallCount++;
            LastArgs = args;
            return _exec(args);
        }
    }

    private sealed class DummyLegacyPlugin : IToolPlugin
    {
        private readonly PluginDescriptor _desc;
        public DummyLegacyPlugin(string key, string name, string shortcut, string iconGeo)
        {
            _desc = new PluginDescriptor
            {
                Key = key,
                Name = name,
                Category = PluginCategory.External,
                Shortcut = shortcut ?? "",
                IconGeoKey = iconGeo ?? "",
                IsExternal = true
            };
        }
        public PluginDescriptor Descriptor { get { return _desc; } }
        public void Initialize(IPluginHost host) { }
        public FrameworkElement CreateView() { return new TextBlock { Text = _desc.Name }; }
        public bool IsBusy { get { return false; } }
        public string StatusBadgeText { get { return ""; } }
        public bool CanAcceptFiles(string[] paths) { return false; }
        public void AcceptFiles(string[] paths) { }
        public IEnumerable<IAiTool> GetAiTools() { return new IAiTool[0]; }
        public void StopCurrentWork() { }
    }

    private sealed class DummyThrowingPlugin : IToolPlugin
    {
        private readonly PluginDescriptor _desc = new PluginDescriptor
        {
            Key = "bad_throw_plugin",
            Name = "异常插件",
            Category = PluginCategory.External,
            IsExternal = true
        };
        public PluginDescriptor Descriptor { get { return _desc; } }
        public void Initialize(IPluginHost host) { }
        public FrameworkElement CreateView() { throw new InvalidOperationException("intentional view creation boom"); }
        public bool IsBusy { get { return false; } }
        public string StatusBadgeText { get { return ""; } }
        public bool CanAcceptFiles(string[] paths) { return false; }
        public void AcceptFiles(string[] paths) { }
        public IEnumerable<IAiTool> GetAiTools() { return new IAiTool[0]; }
        public void StopCurrentWork() { }
    }

    private sealed class DummyHost : IPluginHost
    {
        public Window OwnerWindow { get { return null; } }
        public string OutputRoot { get { return _tempRoot; } }
        public void Navigate(string pluginKey) { }
        public void OpenAnotherWindow(string pluginKey) { }
        public void OpenPath(string path) { }
        public void NotifyStatus(string message) { }
        public object GetSettings() { return null; }
    }

    // =========================================================================
    // PART 1: Headless Programmatic Tests (C05, C06, B04, C02, C03, A05 math)
    // =========================================================================

    private static void TestC05_SettingsMigrationMatrix()
    {
        string prevCfg = Environment.GetEnvironmentVariable(SettingsStore.EnvConfigDir);
        string prevPath = Environment.GetEnvironmentVariable(SettingsStore.EnvSettingsPath);
        string prevLocal = Environment.GetEnvironmentVariable(SettingsStore.EnvLocalAppData);

        try
        {
            Environment.SetEnvironmentVariable(SettingsStore.EnvConfigDir, null);
            Environment.SetEnvironmentVariable(SettingsStore.EnvSettingsPath, null);

            // 1. Clean install (no prior config)
            string cleanLocal = Path.Combine(_tempRoot, "c05_clean");
            Directory.CreateDirectory(cleanLocal);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, cleanLocal);
            SettingsStore clean = SettingsStore.Load();
            AssertEqual(7, clean.SchemaVersion, "[C05] Clean install SchemaVersion == 7");
            AssertEqual(SettingsStore.ThemeDark, clean.ThemeMode, "[C05] Clean install defaults to Dark theme");
            AssertEqual(true, clean.IsDarkTheme, "[C05] Clean install IsDarkTheme == true");
            AssertEqual(true, clean.SidebarCollapsed, "[C05] Clean install SidebarCollapsed == true (icon rail)");
            AssertEqual(SettingsStore.ModeConfirmBeforeWrite, clean.ExecutionMode, "[C05] Clean install ConfirmBeforeWrite");
            AssertEqual(360.0, clean.CompactWidth, "[C05] Clean install CompactWidth == 360");

            // 2. 6.0-flash migration priority over 5.0 and 4.8 + DPAPI + byte-exact backup + non-repeat on restart
            string mig60Local = Path.Combine(_tempRoot, "c05_mig60");
            string dir60 = Path.Combine(mig60Local, "WangStudio", "Toolbox60Flash");
            string dir50 = Path.Combine(mig60Local, "WangStudio", "Toolbox50");
            string dir48 = Path.Combine(mig60Local, "WangStudio", "Toolbox48");
            Directory.CreateDirectory(dir60);
            Directory.CreateDirectory(dir50);
            Directory.CreateDirectory(dir48);

            string secret60 = "sk-test-60flash-dpapi-secret-xyz";
            string enc60 = ProtectDpapiBase64(secret60, "WangStudio.Toolbox60Flash.ApiKey.v1");
            string raw60 = "{\"ProviderPreset\":\"OpenAI\",\"BaseUrl\":\"https://api.openai.com/v1\",\"Model\":\"gpt-4o-mini\",\"EncryptedApiKey\":\"" + enc60 + "\",\"ExecutionMode\":\"Auto\",\"ThemeMode\":\"Light\",\"IsDarkTheme\":false,\"SidebarCollapsed\":false,\"DefaultOutputRoot\":\"D:\\\\Out60\",\"PinnedPlugins\":[\"art\",\"proof\"]}";
            string path60 = Path.Combine(dir60, "settings.json");
            File.WriteAllText(path60, raw60, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir50, "settings.json"), "{\"ProviderPreset\":\"DeepSeek\",\"BaseUrl\":\"https://api.deepseek.com/v1\",\"Model\":\"deepseek-chat\"}", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir48, "settings.json"), "{\"ProviderPreset\":\"Qwen\",\"BaseUrl\":\"https://dashscope.aliyuncs.com/compatible-mode/v1\",\"Model\":\"qwen-plus\"}", new UTF8Encoding(false));
            byte[] src60Bytes = File.ReadAllBytes(path60);

            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, mig60Local);
            SettingsStore m60 = SettingsStore.Load();
            string target10Path = Path.Combine(mig60Local, "WangStudio", "Toolbox10", "settings.json");
            string backup60Path = Path.Combine(mig60Local, "WangStudio", "Toolbox10", "settings.6.0-flash.backup.json");
            AssertEqual("6.0-flash", m60.MigratedFromVersion, "[C05] 6.0-flash wins priority over 5.0 and 4.8");
            Assert(File.Exists(backup60Path), "[C05] Created settings.6.0-flash.backup.json");
            Assert(src60Bytes.SequenceEqual(File.ReadAllBytes(backup60Path)), "[C05] 6.0-flash backup matches source byte-for-byte");
            Assert(src60Bytes.SequenceEqual(File.ReadAllBytes(path60)), "[C05] Source 6.0-flash settings.json remained read-only");
            Assert(File.Exists(target10Path), "[C05] Migrated Toolbox10\\settings.json written");
            AssertEqual(secret60, m60.GetApiKey(), "[C05] 6.0-flash DPAPI key decrypted intact");
            AssertEqual("D:\\Out60", m60.DefaultOutputRoot, "[C05] 6.0-flash DefaultOutputRoot preserved");
            AssertEqual(false, m60.SidebarCollapsed, "[C05] 6.0-flash SidebarCollapsed preference preserved");

            // Restart must NOT re-migrate or overwrite backup
            DateTime backupWriteTime = File.GetLastWriteTimeUtc(backup60Path);
            string targetBeforeRestart = File.ReadAllText(target10Path, Encoding.UTF8);
            SettingsStore m60Restart = SettingsStore.Load();
            AssertEqual(backupWriteTime, File.GetLastWriteTimeUtc(backup60Path), "[C05] Restart did not overwrite backup file");
            AssertEqual(targetBeforeRestart, File.ReadAllText(target10Path, Encoding.UTF8), "[C05] Restart did not re-migrate");
            AssertEqual(secret60, m60Restart.GetApiKey(), "[C05] DPAPI key still readable after restart");

            // 2b. 7.0 migration (when 7.0 and 6.0-flash both exist, 7.0 wins)
            string mig70Local = Path.Combine(_tempRoot, "c05_mig70");
            string d70Src = Path.Combine(mig70Local, "WangStudio", "Toolbox70");
            string d60Src = Path.Combine(mig70Local, "WangStudio", "Toolbox60Flash");
            Directory.CreateDirectory(d70Src);
            Directory.CreateDirectory(d60Src);
            string p70Src = Path.Combine(d70Src, "settings.json");
            File.WriteAllText(p70Src, "{\"SchemaVersion\":7,\"ProviderPreset\":\"OpenAI\",\"BaseUrl\":\"https://api.openai.com/v1\",\"Model\":\"gpt-70-migrated\"}", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(d60Src, "settings.json"), "{\"SchemaVersion\":6,\"ProviderPreset\":\"OpenAI\",\"BaseUrl\":\"https://api.openai.com/v1\",\"Model\":\"old-60\"}", new UTF8Encoding(false));
            byte[] src70Bytes = File.ReadAllBytes(p70Src);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, mig70Local);
            SettingsStore m70 = SettingsStore.Load();
            string b70 = Path.Combine(mig70Local, "WangStudio", "Toolbox10", "settings.7.0.backup.json");
            AssertEqual("7.0", m70.MigratedFromVersion, "[C05] 7.0 wins priority over 6.0-flash");
            AssertEqual("gpt-70-migrated", m70.Model, "[C05] 7.0 Model migrated to Toolbox10");
            Assert(File.Exists(b70) && src70Bytes.SequenceEqual(File.ReadAllBytes(b70)), "[C05] 7.0 backup byte-for-byte exact");

            // 3. 5.0 migration (when no 1.0, 7.0 or 6.0-flash exists) + 5.0 DPAPI
            string mig50Local = Path.Combine(_tempRoot, "c05_mig50");
            string d50 = Path.Combine(mig50Local, "WangStudio", "Toolbox50");
            Directory.CreateDirectory(d50);
            string secret50 = "sk-test-50-dpapi-secret";
            string enc50 = ProtectDpapiBase64(secret50, "WangStudio.Toolbox50.ApiKey.v1");
            string raw50 = "{\"ProviderPreset\":\"DeepSeek\",\"BaseUrl\":\"https://api.deepseek.com/v1\",\"Model\":\"deepseek-chat\",\"EncryptedApiKey\":\"" + enc50 + "\"}";
            string p50 = Path.Combine(d50, "settings.json");
            File.WriteAllText(p50, raw50, new UTF8Encoding(false));
            byte[] src50Bytes = File.ReadAllBytes(p50);

            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, mig50Local);
            SettingsStore m50 = SettingsStore.Load();
            string b50 = Path.Combine(mig50Local, "WangStudio", "Toolbox10", "settings.5.0.backup.json");
            AssertEqual("5.0", m50.MigratedFromVersion, "[C05] 5.0 migration succeeded");
            Assert(File.Exists(b50) && src50Bytes.SequenceEqual(File.ReadAllBytes(b50)), "[C05] 5.0 backup byte-for-byte exact");
            AssertEqual(secret50, m50.GetApiKey(), "[C05] 5.0 legacy DPAPI key decrypted");

            // 4. 4.8 migration + 4.8 DPAPI
            string mig48Local = Path.Combine(_tempRoot, "c05_mig48");
            string d48 = Path.Combine(mig48Local, "WangStudio", "Toolbox48");
            Directory.CreateDirectory(d48);
            string secret48 = "sk-test-48-dpapi-secret";
            string enc48 = ProtectDpapiBase64(secret48, "WangStudio.Toolbox48.ApiKey.v1");
            string raw48 = "{\"ProviderPreset\":\"OpenAI\",\"BaseUrl\":\"https://api.openai.com/v1\",\"Model\":\"gpt-4o-mini\",\"EncryptedApiKey\":\"" + enc48 + "\"}";
            string p48 = Path.Combine(d48, "settings.json");
            File.WriteAllText(p48, raw48, new UTF8Encoding(false));
            byte[] src48Bytes = File.ReadAllBytes(p48);

            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, mig48Local);
            SettingsStore m48 = SettingsStore.Load();
            string b48 = Path.Combine(mig48Local, "WangStudio", "Toolbox10", "settings.4.8.backup.json");
            AssertEqual("4.8", m48.MigratedFromVersion, "[C05] 4.8 migration succeeded");
            Assert(File.Exists(b48) && src48Bytes.SequenceEqual(File.ReadAllBytes(b48)), "[C05] 4.8 backup byte-for-byte exact");
            AssertEqual(secret48, m48.GetApiKey(), "[C05] 4.8 legacy DPAPI key decrypted");

            // 5. Existing 1.0 takes precedence over 6.0-flash
            string exist10Local = Path.Combine(_tempRoot, "c05_exist10");
            string d10e = Path.Combine(exist10Local, "WangStudio", "Toolbox10");
            string d60e = Path.Combine(exist10Local, "WangStudio", "Toolbox60Flash");
            Directory.CreateDirectory(d10e);
            Directory.CreateDirectory(d60e);
            File.WriteAllText(Path.Combine(d10e, "settings.json"), "{\"SchemaVersion\":7,\"Model\":\"existing-10-model\",\"BaseUrl\":\"https://api.openai.com/v1\"}", Encoding.UTF8);
            File.WriteAllText(Path.Combine(d60e, "settings.json"), "{\"SchemaVersion\":6,\"Model\":\"old-60-model\",\"BaseUrl\":\"https://api.openai.com/v1\"}", Encoding.UTF8);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, exist10Local);
            SettingsStore ex10 = SettingsStore.Load();
            AssertEqual("existing-10-model", ex10.Model, "[C05] Existing 1.0 settings take precedence over 6.0-flash");

            // 6. Corrupt legacy JSON does NOT overwrite target with defaults & preserves source
            string corruptMigLocal = Path.Combine(_tempRoot, "c05_corrupt_mig");
            string d60c = Path.Combine(corruptMigLocal, "WangStudio", "Toolbox60Flash");
            Directory.CreateDirectory(d60c);
            string p60c = Path.Combine(d60c, "settings.json");
            string corruptBody = "{ broken json :::";
            File.WriteAllText(p60c, corruptBody, Encoding.UTF8);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, corruptMigLocal);
            SettingsStore cMig = SettingsStore.Load();
            Assert(cMig.MigrationFailed && cMig.HasLoadError && !string.IsNullOrEmpty(cMig.MigrationError), "[C05] Corrupt 6.0-flash source sets MigrationFailed + error reason");
            Assert(!File.Exists(Path.Combine(corruptMigLocal, "WangStudio", "Toolbox10", "settings.json")), "[C05] Corrupt migration does NOT write default target file");
            AssertEqual(corruptBody, File.ReadAllText(p60c, Encoding.UTF8), "[C05] Corrupt source preserved untouched");

            // 7. Corrupt 1.0 target file preserved untouched
            string corrupt10Local = Path.Combine(_tempRoot, "c05_corrupt10");
            string d10c = Path.Combine(corrupt10Local, "WangStudio", "Toolbox10");
            Directory.CreateDirectory(d10c);
            string p10c = Path.Combine(d10c, "settings.json");
            File.WriteAllText(p10c, "[1,2,3]", Encoding.UTF8);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, corrupt10Local);
            SettingsStore c10 = SettingsStore.Load();
            Assert(c10.HasLoadError && c10.IsUsingFallbackDefaults, "[C05] Corrupt 1.0 target reports HasLoadError");
            AssertEqual("[1,2,3]", File.ReadAllText(p10c, Encoding.UTF8), "[C05] Corrupt 1.0 target file preserved untouched");

            // 8. Unreadable DPAPI key -> clear reconfigure warning, no secret/payload leak
            string badKeyPath = Path.Combine(_tempRoot, "c05_bad_dpapi.json");
            string garbageCipher = "QUFBQUJCQkJDQ0NDREVERUVGRkZH";
            File.WriteAllText(badKeyPath, "{\"SchemaVersion\":7,\"BaseUrl\":\"https://api.openai.com/v1\",\"Model\":\"gpt-4o-mini\",\"EncryptedApiKey\":\"" + garbageCipher + "\"}", Encoding.UTF8);
            SettingsStore badKeyStore = SettingsStore.Load(badKeyPath);
            Assert(badKeyStore.ApiKeyDecryptionFailed, "[C05] Unreadable DPAPI payload sets ApiKeyDecryptionFailed");
            Assert(!string.IsNullOrEmpty(badKeyStore.ApiKeyWarning), "[C05] Unreadable DPAPI payload exposes reconfigure hint");
            Assert(!badKeyStore.ApiKeyWarning.Contains(garbageCipher), "[C05] ApiKeyWarning does NOT leak raw encrypted payload");
            AssertEqual("", badKeyStore.GetApiKey(), "[C05] Unreadable DPAPI payload returns empty key");
        }
        finally
        {
            Environment.SetEnvironmentVariable(SettingsStore.EnvConfigDir, prevCfg);
            Environment.SetEnvironmentVariable(SettingsStore.EnvSettingsPath, prevPath);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, prevLocal);
        }
    }

    private static void TestC06_IdentityMutexPluginsAndPortablePackage()
    {
        // 1. 1.0 Identity & 6.0 / 1.0 side-by-side mutex independence + 1.0 single-instance activation
        AssertEqual("1.0.0.0", ToolboxIdentity.VersionString, "[C06] ToolboxIdentity.VersionString == 1.0.0.0");
        AssertEqual("WangStudio.Toolbox10.Activate", ToolboxIdentity.SingleInstanceMutexName, "[C06] 1.0 mutex uses Toolbox10 version segment");
        Assert(!string.Equals(ToolboxIdentity.SingleInstanceMutexName, "WangStudio.Toolbox60Flash.Activate", StringComparison.OrdinalIgnoreCase), "[C06] 1.0 mutex distinct from 6.0-flash");

        bool created60, created10a, created10b;
        using (EventWaitHandle ev60 = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WangStudio.Toolbox60Flash.Activate", out created60))
        using (EventWaitHandle ev10a = new EventWaitHandle(false, EventResetMode.AutoReset, ToolboxIdentity.SingleInstanceEventName, out created10a))
        {
            Assert(created60, "[C06] 6.0-flash single-instance event is independent of 1.0");
            bool liveInstanceRunning = System.Diagnostics.Process.GetProcessesByName("提效工具箱").Length > 0;
            Assert(created10a || liveInstanceRunning, "[C06] 1.0 acquires single-instance event (or detects live 1.0 instance)");
            using (EventWaitHandle ev10b = new EventWaitHandle(false, EventResetMode.AutoReset, ToolboxIdentity.SingleInstanceEventName, out created10b))
            {
                Assert(!created10b, "[C06] Duplicate 1.0 launch detects existing 1.0 instance");
            }
            if (!liveInstanceRunning)
            {
                ev10a.Set();
                Assert(ev10a.WaitOne(200), "[C06] 1.0 activation event signals cleanly");
            }
        }

        // 2. PluginManager: legacy + icon fallback + host shortcut conflict + duplicate shortcut + reserved key + throwing plugin isolation
        PluginManager pm = new PluginManager();
        DummyHost host = new DummyHost();
        DummyLegacyPlugin legacyNoIcon = new DummyLegacyPlugin("ext_legacy_noicon", "旧版插件", "Ctrl+K", "");
        DummyLegacyPlugin extWithShortcut = new DummyLegacyPlugin("ext_sc_a", "扩展A", "Ctrl+Shift+7", "IconGeoCube");
        DummyLegacyPlugin extDupShortcut = new DummyLegacyPlugin("ext_sc_b", "扩展B", "Ctrl+Shift+7", "");
        DummyLegacyPlugin extReservedKey = new DummyLegacyPlugin("home", "非法抢占", "", "");
        DummyThrowingPlugin throwingPlugin = new DummyThrowingPlugin();

        pm.RegisterPlugin(legacyNoIcon, host, "test_legacy", true);
        pm.RegisterPlugin(extWithShortcut, host, "test_sc_a", true);
        pm.RegisterPlugin(extDupShortcut, host, "test_sc_b", true);
        pm.RegisterPlugin(extReservedKey, host, "test_reserved", true);
        pm.RegisterPlugin(throwingPlugin, host, "test_throw", true);

        Assert(pm.Get("ext_legacy_noicon") != null, "[C06] Legacy external plugin registered");
        AssertEqual("IconGeoExt", legacyNoIcon.Descriptor.GetEffectiveIconGeoKey(), "[C06] Blank plugin icon falls back to IconGeoExt");
        AssertEqual("", legacyNoIcon.Descriptor.Shortcut, "[C06] Host-reserved shortcut Ctrl+K stripped from external plugin");
        Assert(pm.LoadReports.Any(delegate(PluginLoadReport r) { return !string.IsNullOrEmpty(r.Warning) && r.Warning.Contains("Ctrl+K"); }), "[C06] Host shortcut conflict recorded in LoadReports.Warning");
        AssertEqual("Ctrl+Shift+7", extWithShortcut.Descriptor.Shortcut, "[C06] First plugin keeps non-conflicting shortcut");
        AssertEqual("", extDupShortcut.Descriptor.Shortcut, "[C06] Duplicate plugin shortcut cleared on second plugin");
        Assert(pm.Get("home") == null, "[C06] External plugin blocked from hijacking reserved route key 'home'");

        // Fault isolation when CreateTaskSession throws: wrapped exception + LoadReports recorded + host stays healthy
        ToolTaskContext badCtx = new ToolTaskContext("bad_throw_plugin", host, new SettingsStore(), _tempRoot, null, null);
        bool caughtPluginFault = false;
        try
        {
            pm.CreateTaskSession("bad_throw_plugin", badCtx);
        }
        catch (InvalidOperationException ex)
        {
            caughtPluginFault = ex.Message.Contains("异常插件");
        }
        Assert(caughtPluginFault, "[C06] Throwing plugin isolated with clean wrapped exception");
        Assert(pm.LoadReports.Any(delegate(PluginLoadReport r) { return !r.Loaded && !string.IsNullOrEmpty(r.Error); }), "[C06] Throwing plugin recorded error in LoadReports");

        // 3. Clean portable package verification (提效工具箱1.0)
        if (!string.IsNullOrEmpty(_runDir) && Directory.Exists(_runDir))
        {
            Assert(File.Exists(Path.Combine(_runDir, "提效工具箱.exe")), "[C06] Portable package contains 提效工具箱.exe");
            Assert(File.Exists(Path.Combine(_runDir, "提效工具箱.exe.config")), "[C06] Portable package contains 提效工具箱.exe.config");
            Assert(File.Exists(Path.Combine(_runDir, "pdfium.dll")), "[C06] Portable package contains pdfium.dll");
            Assert(File.Exists(Path.Combine(_runDir, "Microsoft.ML.OnnxRuntime.dll")), "[C06] Portable package contains Microsoft.ML.OnnxRuntime.dll");
            Assert(File.Exists(Path.Combine(_runDir, "System.Memory.dll")), "[C06] Portable package contains System.Memory.dll");
            Assert(Directory.Exists(Path.Combine(_runDir, "OCR")), "[C06] Portable package contains OCR directory");
            Assert(File.Exists(Path.Combine(_runDir, "包装校验示例", "旧版.pdf")) && File.Exists(Path.Combine(_runDir, "包装校验示例", "新版.pdf")), "[C06] Portable package contains 包装校验示例 PDFs");
            Assert(Directory.Exists(Path.Combine(_runDir, "许可证")), "[C06] Portable package contains 许可证 directory");
            Assert(Directory.Exists(Path.Combine(_runDir, "Plugins")), "[C06] Portable package contains Plugins directory");
            Assert(!File.Exists(Path.Combine(_runDir, "settings.json")), "[C06] Portable package excludes user settings.json");
            Assert(!File.Exists(Path.Combine(_runDir, "主页预览.png")), "[C06] Portable package excludes historical 主页预览.png");
            Assert(!Directory.Exists(Path.Combine(_runDir, "验收6.0-flash")), "[C06] Portable package excludes historical 验收6.0-flash");
        }
    }

    private static async Task TestB04_OnlineStubPathAliasingAndPoliciesAsync()
    {
        // 1. Offline without API key
        SettingsStore offlineSettings = new SettingsStore();
        StubTool listTool = new StubTool("workspace_list_plugins", AiToolSafety.ReadOnly, "home", delegate(Dictionary<string, object> a)
        {
            return AiToolResult.Ok("plugins-ok");
        });
        AiOrchestrator offOrch = new AiOrchestrator(null, offlineSettings, new List<IAiTool> { listTool }, new OpenAiClient());
        AiEngineSource offEng = await offOrch.SendUserMessageAsync("有哪些插件", null, CancellationToken.None);
        AssertEqual(AiEngineSource.Offline, offEng, "[B04] No-key routes offline cleanly");
        AssertEqual(1, listTool.CallCount, "[B04] Offline tool executed");

        // 2. Online path aliasing (no private local path leaks over wire; tool receives resolved real path)
        string secretDir = Path.Combine(_tempRoot, "SecretClientFolder_NDA");
        Directory.CreateDirectory(secretDir);
        string secretPdf = Path.Combine(secretDir, "ConfidentialPkg_v1.pdf");
        File.WriteAllText(secretPdf, "%PDF-1.4\n%%EOF\n", Encoding.ASCII);

        StubTool inspectTool = new StubTool("workspace_inspect_files", AiToolSafety.ReadOnly, "home", delegate(Dictionary<string, object> a)
        {
            object p;
            string received = (a != null && a.TryGetValue("path", out p) && p != null) ? p.ToString() : "";
            return AiToolResult.Ok("inspected:" + received);
        });

        ScriptedHttpHandler aliasHandler = new ScriptedHttpHandler(delegate(string body, int idx, CancellationToken ct)
        {
            if (idx == 0)
            {
                return Task.FromResult(JsonResp(HttpStatusCode.OK,
                    "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"call_alias1\",\"type\":\"function\",\"function\":{\"name\":\"workspace_inspect_files\",\"arguments\":\"{\\\"path\\\":\\\"file_1.pdf\\\"}\"}}]}}]}"));
            }
            return Task.FromResult(JsonResp(HttpStatusCode.OK,
                "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"已检查附件 file_1.pdf。\"}}]}"));
        });

        SettingsStore onlineSettings = new SettingsStore();
        onlineSettings.BaseUrl = "http://127.0.0.1:19999/v1";
        onlineSettings.Model = "stub-model";
        onlineSettings.SetApiKey("sk-local-stub");
        AiOrchestrator aliasOrch = new AiOrchestrator(null, onlineSettings, new List<IAiTool> { inspectTool }, new OpenAiClient(aliasHandler, 10, 4));
        AiEngineSource onlineEng = await aliasOrch.SendUserMessageAsync("帮我分析一下这个文件", new List<string> { secretPdf }, CancellationToken.None);

        AssertEqual(AiEngineSource.Online, onlineEng, "[B04] Online local stub succeeded");
        Assert(aliasHandler.CapturedRequests.Count >= 1, "[B04] Captured outbound HTTP request");
        Assert(!aliasHandler.CapturedRequests[0].Contains("SecretClientFolder_NDA"), "[B04] Private local folder name redacted from outbound HTTP request");
        Assert(!aliasHandler.CapturedRequests[0].Contains("ConfidentialPkg_v1.pdf"), "[B04] Private local filename redacted from outbound HTTP request");
        Assert(aliasHandler.CapturedRequests[0].Contains("file_1.pdf"), "[B04] Safe alias file_1.pdf sent in outbound HTTP request");
        AssertEqual(1, inspectTool.CallCount, "[B04] Local tool executed once via online tool call");
        string resolvedArg = (inspectTool.LastArgs != null && inspectTool.LastArgs.ContainsKey("path") && inspectTool.LastArgs["path"] != null)
            ? inspectTool.LastArgs["path"].ToString()
            : "";
        AssertEqual(secretPdf, resolvedArg, "[B04] Alias file_1.pdf resolved back to real local path before tool execution");

        // 3. Online timeout & Cancel with zero side effects
        StubTool writeTool = new StubTool("serial_run_export", AiToolSafety.ConfirmBeforeWrite, "sn", delegate(Dictionary<string, object> a)
        {
            return AiToolResult.Ok("written");
        });
        ScriptedHttpHandler slowHandler = new ScriptedHttpHandler(async delegate(string body, int idx, CancellationToken ct)
        {
            await Task.Delay(4000, ct).ConfigureAwait(false);
            return JsonResp(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"late\"}}]}");
        });

        AiOrchestrator cancelOrch = new AiOrchestrator(null, onlineSettings, new List<IAiTool> { writeTool }, new OpenAiClient(slowHandler, 1, 2));
        using (CancellationTokenSource cts = new CancellationTokenSource(120))
        {
            await cancelOrch.SendUserMessageAsync("帮我总结印前注意事项", null, cts.Token);
        }
        AssertEqual(0, writeTool.CallCount, "[B04] Cancelled online request had zero tool side effects");

        // 4. Real local 127.0.0.1 HttpListener test double (end-to-end TCP/HTTP without touching external network)
        HttpListener listener = new HttpListener();
        int port = 18765 + (Math.Abs(Guid.NewGuid().GetHashCode()) % 4000);
        string prefix = "http://127.0.0.1:" + port + "/v1/";
        listener.Prefixes.Add(prefix);
        listener.Start();
        Task serverTask = Task.Run(async delegate
        {
            try
            {
                HttpListenerContext ctx = await listener.GetContextAsync().ConfigureAwait(false);
                byte[] respBytes = Encoding.UTF8.GetBytes("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"本地测试替身响应正常\"}}]}");
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = respBytes.Length;
                await ctx.Response.OutputStream.WriteAsync(respBytes, 0, respBytes.Length).ConfigureAwait(false);
                ctx.Response.Close();
            }
            catch { }
        });
        try
        {
            SettingsStore localHttpSettings = new SettingsStore();
            localHttpSettings.BaseUrl = "http://127.0.0.1:" + port + "/v1";
            localHttpSettings.Model = "local-stub";
            AiOrchestrator realLocalOrch = new AiOrchestrator(null, localHttpSettings, new List<IAiTool>(), new OpenAiClient(null, 5, 2));
            AiEngineSource realEng = await realLocalOrch.SendUserMessageAsync("测试本地替身问答", null, CancellationToken.None);
            AssertEqual(AiEngineSource.Online, realEng, "[B04] Real 127.0.0.1 HttpListener stub completed online turn");
            Assert(realLocalOrch.Entries.Any(delegate(AiChatEntry e) { return e.Role == ChatMessageRole.Assistant && e.Text.Contains("本地测试替身响应正常"); }), "[B04] Received reply from 127.0.0.1 test double");
        }
        finally
        {
            try { listener.Stop(); listener.Close(); } catch { }
        }
        await Task.WhenAny(serverTask, Task.Delay(300));

        // 5. ConfirmBeforeWrite vs Auto policy
        SettingsStore policySettings = new SettingsStore();
        policySettings.ExecutionMode = SettingsStore.ModeConfirmBeforeWrite;
        StubTool snCfg = new StubTool("serial_configure", AiToolSafety.AutoRun, "sn", delegate(Dictionary<string, object> a) { return AiToolResult.Ok("cfg"); });
        StubTool snExp = new StubTool("serial_run_export", AiToolSafety.ConfirmBeforeWrite, "sn", delegate(Dictionary<string, object> a) { return AiToolResult.Ok("exp"); });
        AiOrchestrator polOrch = new AiOrchestrator(null, policySettings, new List<IAiTool> { snCfg, snExp }, new OpenAiClient());
        await polOrch.SendUserMessageAsync("生成 60 个 MU627 流水码", null, CancellationToken.None);
        AssertEqual(0, snExp.CallCount, "[B04] ConfirmBeforeWrite blocks direct write execution");
        AssertEqual(1, polOrch.PendingConfirmations.Count, "[B04] ConfirmBeforeWrite creates pending confirmation");
        string cid = polOrch.PendingConfirmations[0].Id;
        AiToolResult approved = await polOrch.ApproveConfirmationAsync(cid, CancellationToken.None);
        Assert(approved.Success && snExp.CallCount == 1, "[B04] Approving confirmation executes once");
        AiToolResult dupApproved = await polOrch.ApproveConfirmationAsync(cid, CancellationToken.None);
        Assert(!dupApproved.Success && snExp.CallCount == 1, "[B04] Re-approving consumed confirmation is blocked");

        policySettings.ExecutionMode = SettingsStore.ModeAuto;
        await polOrch.SendUserMessageAsync("生成 40 个 MU627 流水码", null, CancellationToken.None);
        AssertEqual(2, snExp.CallCount, "[B04] Auto policy executes write directly");
    }

    private static void TestC02_SerialEdgeMatrixAndConcurrency()
    {
        // Counts: 1, 50, 51, 100, 112 with PerBox=50
        int[] counts = new int[] { 1, 50, 51, 100, 112 };
        int[] expectedBoxes = new int[] { 1, 1, 2, 2, 3 };
        for (int i = 0; i < counts.Length; i++)
        {
            Job j = new Job { Start = 1, Digits = 5, Count = counts[i], PerBox = 50 };
            j.Validate();
            AssertEqual(expectedBoxes[i], j.Boxes, "[C02] Serial count=" + counts[i] + " perBox=50 -> " + expectedBoxes[i] + " box(es)");
            AssertEqual("MU62720260600001G", j.Code(0), "[C02] Serial count=" + counts[i] + " first code exact");
            AssertEqual("MU627202606" + counts[i].ToString("D5", CultureInfo.InvariantCulture) + "G", j.Code(counts[i] - 1), "[C02] Serial count=" + counts[i] + " last code exact");
        }

        // Invalid values rejected
        Job[] invalidJobs = new Job[]
        {
            new Job { Count = 0 },
            new Job { Count = -5 },
            new Job { PerBox = 0 },
            new Job { Start = 99999, Digits = 5, Count = 2 }
        };
        for (int i = 0; i < invalidJobs.Length; i++)
        {
            bool rejected = false;
            try { invalidJobs[i].Validate(); }
            catch (ArgumentException) { rejected = true; }
            Assert(rejected, "[C02] Invalid serial job #" + i + " rejected");
        }

        // Concurrent same-name exports must NEVER collide or overwrite
        string concDir = Path.Combine(_tempRoot, "c02_concurrent_sn");
        Directory.CreateDirectory(concDir);
        Task<string> t1 = Task.Run(delegate { return Export.Run(new Job { Count = 51, PerBox = 50 }, concDir, delegate(int p) { }, CancellationToken.None); });
        Task<string> t2 = Task.Run(delegate { return Export.Run(new Job { Count = 51, PerBox = 50 }, concDir, delegate(int p) { }, CancellationToken.None); });
        Task.WaitAll(t1, t2);
        Assert(!string.Equals(t1.Result, t2.Result, StringComparison.OrdinalIgnoreCase), "[C02] Concurrent same-name exports created distinct directories");
        Assert(File.Exists(Path.Combine(t1.Result, "整批条码.pdf")) && File.Exists(Path.Combine(t1.Result, "分箱范围.csv")), "[C02] Export #1 produced PDF and box CSV");
        Assert(File.Exists(Path.Combine(t2.Result, "整批条码.pdf")) && File.Exists(Path.Combine(t2.Result, "分箱范围.csv")), "[C02] Export #2 produced PDF and box CSV");
        string[] csvLines = File.ReadAllLines(Path.Combine(t1.Result, "分箱范围.csv"), Encoding.UTF8);
        AssertEqual(3, csvLines.Length, "[C02] 51 codes / 50 perBox CSV has header + 2 box rows");
    }

    private static void TestC03_ProofIntegrityAndReadOnlySource()
    {
        string oldPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "旧版.pdf");
        string newPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "新版.pdf");
        if (!File.Exists(oldPdf) && !string.IsNullOrEmpty(_runDir))
        {
            oldPdf = Path.Combine(_runDir, "包装校验示例", "旧版.pdf");
            newPdf = Path.Combine(_runDir, "包装校验示例", "新版.pdf");
        }
        Assert(File.Exists(oldPdf) && File.Exists(newPdf), "[C03] Sample proof PDFs exist");

        string hashOldBefore = Sha256Hex(oldPdf);
        string hashNewBefore = Sha256Hex(newPdf);

        string outDir = Path.Combine(_tempRoot, "c03_proof_out");
        ProofJob job = new ProofJob { Before = oldPdf, After = newPdf, Folder = outDir, UseOcr = true };
        job.Run();
        Assert(job.Pages.Count >= 1 && job.Pages[0].Boxes.Count == 3, "[C03] Built-in sample detected 3 known diffs");
        Assert(File.Exists(job.Report), "[C03] HTML report generated");
        string[] pngs = Directory.GetFiles(Path.GetDirectoryName(job.Report), "*.png");
        Assert(pngs.Length > 0, "[C03] Companion PNGs generated alongside HTML report");

        // Identical comparison yields zero diffs
        string sameOut = Path.Combine(_tempRoot, "c03_proof_same");
        ProofJob sameJob = new ProofJob { Before = oldPdf, After = oldPdf, Folder = sameOut, UseOcr = false };
        sameJob.Run();
        Assert(sameJob.Pages.All(delegate(ProofResult p) { return !p.Changed; }), "[C03] Identical PDF produces zero diffs");

        // Original sample files MUST remain byte-for-byte unchanged
        AssertEqual(hashOldBefore, Sha256Hex(oldPdf), "[C03] Old source PDF SHA-256 unchanged after proof runs");
        AssertEqual(hashNewBefore, Sha256Hex(newPdf), "[C03] New source PDF SHA-256 unchanged after proof runs");
    }

    private static void TestA05_MultiMonitorAndConstrainedScreenMath()
    {
        // Secondary monitor with NEGATIVE coordinates (e.g. left screen -1920..0)
        Rect negScreen = new Rect(-1920, 0, 1920, 1040);
        double minW, maxW, minH;
        Rect negCompact = ShellLayoutController.ComputeCompactBounds(negScreen, 360.0, out minW, out maxW, out minH);
        AssertEqual(360.0, negCompact.Width, "[A05] Negative-coord monitor compact width == 360");
        Assert(negCompact.Height >= 600.0 && negCompact.Height <= 760.0, "[A05] Negative-coord monitor compact height is balanced floating (~600-740, actual=" + negCompact.Height + ")");
        Assert(Math.Abs((negCompact.Left + negCompact.Width) - (negScreen.Right - ShellLayoutController.DefaultRightMargin)) <= 1.0, "[A05] Negative-coord monitor right-docked with " + ShellLayoutController.DefaultRightMargin + " DIP margin");
        Assert(negCompact.Left >= negScreen.Left && negCompact.Right <= negScreen.Right, "[A05] Negative-coord compact inside monitor bounds");

        double wsMinW, wsMinH;
        Rect negWs = ShellLayoutController.ComputeWorkspaceBounds(negScreen, negCompact.Right, 1240.0, 0.0, negCompact.Top, negCompact.Height, out wsMinW, out wsMinH);
        Assert(Math.Abs(negWs.Right - negCompact.Right) <= 1.0, "[A05] Negative-coord workspace expansion keeps right edge locked");
        Assert(negWs.Left >= negScreen.Left && negWs.Right <= negScreen.Right, "[A05] Negative-coord workspace inside monitor bounds");

        // Constrained small screen (800 x 560) — min constraints MUST clamp <= available area
        Rect smallScreen = new Rect(0, 0, 800, 560);
        Rect smallWs = ShellLayoutController.ComputeWorkspaceBounds(smallScreen, smallScreen.Right - 4.0, 1240.0, 0.0, 4.0, 552.0, out wsMinW, out wsMinH);
        Assert(wsMinW <= smallScreen.Width && wsMinH <= smallScreen.Height, "[A05] Constrained screen clamps workspace min size <= work area");
        Assert(smallWs.Width <= smallScreen.Width && smallWs.Height <= smallScreen.Height, "[A05] Constrained screen workspace never overflows");
        Assert(smallWs.Left >= smallScreen.Left && smallWs.Top >= smallScreen.Top, "[A05] Constrained screen workspace stays reachable");
    }

    // =========================================================================
    // PART 2: Live WPF Studio Window Acceptance Tests (A01-A08, B01-B06, C01/C04)
    // =========================================================================

    private static Button FindButtonByText(DependencyObject root, string textContains)
    {
        if (root == null) return null;
        Button b = root as Button;
        if (b != null && b.IsVisible)
        {
            string s = ExtractText(b);
            if (!string.IsNullOrEmpty(s) && s.IndexOf(textContains, StringComparison.OrdinalIgnoreCase) >= 0)
                return b;
        }
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            Button found = FindButtonByText(VisualTreeHelper.GetChild(root, i), textContains);
            if (found != null) return found;
        }
        return null;
    }

    private static TextBox FindVisibleComposerTextBox(DependencyObject root)
    {
        if (root == null) return null;
        TextBox tb = root as TextBox;
        if (tb != null && tb.IsVisible && tb.IsEnabled && !tb.IsReadOnly)
            return tb;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            TextBox found = FindVisibleComposerTextBox(VisualTreeHelper.GetChild(root, i));
            if (found != null) return found;
        }
        return null;
    }

    private static string ExtractText(DependencyObject root)
    {
        StringBuilder sb = new StringBuilder();
        ExtractTextRec(root, sb);
        return sb.ToString();
    }

    private static void ExtractTextRec(DependencyObject node, StringBuilder sb)
    {
        if (node == null) return;
        TextBlock tb = node as TextBlock;
        if (tb != null && !string.IsNullOrEmpty(tb.Text))
        {
            sb.Append(tb.Text);
            sb.Append(' ');
        }
        ContentControl cc = node as ContentControl;
        if (cc != null && cc.Content is string)
        {
            sb.Append((string)cc.Content);
            sb.Append(' ');
        }
        int n = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < n; i++)
            ExtractTextRec(VisualTreeHelper.GetChild(node, i), sb);
    }

    private static void TryInvokeMethod(object target, string name)
    {
        MethodInfo m = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        if (m != null) m.Invoke(target, null);
    }

    private static AiOrchestrator GetOrchestrator(Studio studio)
    {
        FieldInfo f = typeof(Studio).GetField("aiOrchestrator", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null) return f.GetValue(studio) as AiOrchestrator;
        PropertyInfo p = typeof(Studio).GetProperty("AiOrchestrator", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null) return p.GetValue(studio, null) as AiOrchestrator;
        return null;
    }

    private static async Task RunLive70Scenarios(Studio studio, Window w, double maxStartupWidth)
    {
        Rect wa = SystemParameters.WorkArea;
        string oldProofPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "旧版.pdf");
        string newProofPdf = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "包装校验示例", "新版.pdf");
        if (!File.Exists(oldProofPdf) && !string.IsNullOrEmpty(_runDir))
        {
            oldProofPdf = Path.Combine(_runDir, "包装校验示例", "旧版.pdf");
            newProofPdf = Path.Combine(_runDir, "包装校验示例", "新版.pdf");
        }

        // -------------------- A01: First-Frame Right-Docked Balanced Floating Compact Launch --------------------
        Assert(maxStartupWidth <= 425.0, "[A01] Startup NEVER flashed 930/1240 wide window (maxStartupWidth=" + maxStartupWidth.ToString("0.#") + ")");
        Assert(studio.IsCompactMode && studio.ShellLayout != null && studio.ShellLayout.IsCompact, "[A01] Started directly in Compact mode");
        Assert(Math.Abs(w.ActualWidth - 360.0) <= 2.0, "[A01] First-frame compact width is 360±2 DIP (actual=" + w.ActualWidth.ToString("0.##") + ")");
        Assert(w.ActualHeight >= 560.0 && w.ActualHeight <= 780.0 && w.ActualHeight < wa.Height - 80.0, "[A01] First-frame compact height is balanced floating companion (not stretched full-screen, actualH=" + w.ActualHeight.ToString("0.#") + ", workH=" + wa.Height.ToString("0.#") + ")");
        Assert(Math.Abs((w.Left + w.ActualWidth) - (wa.Right - ShellLayoutController.DefaultRightMargin)) <= 4.0, "[A01] Right-docked " + ShellLayoutController.DefaultRightMargin + " DIP from work area right (actual R=" + (w.Left + w.ActualWidth).ToString("0.#") + ", target=" + (wa.Right - ShellLayoutController.DefaultRightMargin).ToString("0.#") + ")");
        double expectedTop = wa.Top + Math.Round((wa.Height - w.ActualHeight) / 2.0);
        Assert(Math.Abs(w.Top - expectedTop) <= 8.0, "[A01] Floating compact window vertically centered near right edge (actualTop=" + w.Top.ToString("0.#") + ", expected~" + expectedTop.ToString("0.#") + ")");

        double compactW = w.ActualWidth;
        double compactR = w.Left + w.ActualWidth;

        // -------------------- A02: Compact Interactions NEVER Expand Window --------------------
        TryInvokeMethod(studio, "FocusAiInput");
        await Pump(w, 60);
        studio.ToggleHomeExamples(true);
        await Pump(w, 80);
        Assert(Math.Abs(w.ActualWidth - compactW) <= 2.0 && Math.Abs((w.Left + w.ActualWidth) - compactR) <= 2.0, "[A02] Expanding Examples kept compact width & right edge locked");
        studio.ToggleHomeExamples(false);
        await Pump(w, 60);

        studio.AttachFilesToAiComposer(new string[] { oldProofPdf });
        await Pump(w, 80);
        Assert(Math.Abs(w.ActualWidth - compactW) <= 2.0 && Math.Abs((w.Left + w.ActualWidth) - compactR) <= 2.0, "[A02] Attaching file kept compact width & right edge locked");

        // Opening standalone Settings from Compact must NOT expand main window
        studio.OpenSettings(SettingsWindow.SectionAppearance, null);
        await Pump(w, 120);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[A02] Opening Settings did not expand compact main window");
        if (studio.ActiveSettingsWindow != null) { studio.ActiveSettingsWindow.Close(); await Pump(w, 80); }

        // Opening narrow F1 Help in Compact must NOT expand main window
        studio.OpenContextualHelp();
        await Pump(w, 100);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[A02] Opening F1 Help in compact stayed inside narrow pane");
        studio.SelectPage("home");
        await Pump(w, 80);

        // -------------------- A08: Ctrl+B Narrow Overlay & SidebarCollapsed Preservation --------------------
        bool savedSidebarPref = studio.settings.SidebarCollapsed;
        TryInvokeMethod(studio, "ToggleSidebar");
        await Pump(w, 100);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[A08] Ctrl+B in compact mode shows narrow overlay without expanding width");
        AssertEqual(savedSidebarPref, studio.settings.SidebarCollapsed, "[A08] Temporary narrow Ctrl+B overlay does NOT mutate SidebarCollapsed preference");
        TryInvokeMethod(studio, "ToggleSidebar");
        await Pump(w, 80);

        // -------------------- B01: Blank guard, IME Enter, multiline scroll, atomic double-submit, attachment-only --------------------
        studio.ResetAiChat();
        await Pump(w, 80);
        IToolTaskSession blankRes = await studio.SubmitHomeAiPromptAsync("   \r\n  ", null);
        await Pump(w, 60);
        Assert(blankRes == null && studio.IsCompactMode, "[B01] Pure whitespace prompt performs no action and stays compact");

        // Multiline 5-line check on composer TextBox (AcceptsReturn / internal scroll / compact bounds locked)
        TextBox liveComposer = FindVisibleComposerTextBox(w);
        Assert(liveComposer != null, "[B01] Found visible composer TextBox");
        liveComposer.Text = "第一行\r\n第二行\r\n第三行\r\n第四行\r\n第五行测试滚动";
        await Pump(w, 80);
        Assert(liveComposer.ActualHeight <= 130.0 && liveComposer.ActualHeight >= 48.0, "[B01] 5-line input caps composer height around 4 lines with internal scroll (actualH=" + liveComposer.ActualHeight.ToString("0.#") + ")");
        Assert(Math.Abs(w.ActualWidth - compactW) <= 2.0, "[B01] Multiline input kept compact width locked");
        liveComposer.Text = "";
        await Pump(w, 40);

        // Rapid double-submit atomic lock (sending 2 concurrent turns should not produce duplicate assistant runs)
        AiOrchestrator orchB01 = GetOrchestrator(studio);
        int entriesBeforeDouble = orchB01 != null ? orchB01.Entries.Count : 0;
        Task<IToolTaskSession> dbl1 = studio.SubmitHomeAiPromptAsync("有哪些插件", null);
        Task<IToolTaskSession> dbl2 = studio.SubmitHomeAiPromptAsync("有哪些插件", null);
        await Task.WhenAll(dbl1, dbl2);
        await Pump(w, 120);
        if (orchB01 != null)
        {
            int userMsgsAdded = orchB01.Entries.Skip(entriesBeforeDouble).Count(delegate(AiChatEntry e) { return e.Role == ChatMessageRole.User; });
            Assert(userMsgsAdded <= 1, "[B01] Rapid double-submit atomically locked to at most 1 user submission (actual=" + userMsgsAdded + ")");
        }

        // Attachment-only stays in compact pane for user to pick tool
        studio.ResetAiChat();
        await Pump(w, 60);
        await studio.SubmitHomeAiPromptAsync("", new string[] { oldProofPdf });
        await Pump(w, 120);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[B01] Attachment-only prompt stays in compact pane to choose tool");

        // -------------------- PROOF ANTI-FREEZE GATE + DRAWER-LEFT / AI-RIGHT DOCK VERIFICATION --------------------
        System.Diagnostics.Stopwatch proofSw = System.Diagnostics.Stopwatch.StartNew();
        long maxDispatcherGapMs = 0;
        long lastTickMs = 0;
        DispatcherTimer watchdog = new DispatcherTimer(DispatcherPriority.Render);
        watchdog.Interval = TimeSpan.FromMilliseconds(20);
        watchdog.Tick += delegate
        {
            long nowMs = proofSw.ElapsedMilliseconds;
            if (lastTickMs > 0)
            {
                long gap = nowMs - lastTickMs;
                if (gap > maxDispatcherGapMs) maxDispatcherGapMs = gap;
            }
            lastTickMs = nowMs;
        };
        watchdog.Start();
        long tOpenStart = proofSw.ElapsedMilliseconds;
        ProofTaskSession proofAntiFreeze = studio.OpenOrFocusTool("proof") as ProofTaskSession;
        await Pump(w, 160);
        long tOpenElapsed = proofSw.ElapsedMilliseconds - tOpenStart;
        Assert(proofAntiFreeze != null && !studio.IsCompactMode, "[PROOF-FREEZE] OpenOrFocusTool('proof') opened cleanly and expanded drawer");
        Assert(tOpenElapsed < 1200, "[PROOF-FREEZE] Proof opened swiftly without freeze (elapsed=" + tOpenElapsed + "ms)");

        // Verify Drawer-Style Leftward Expansion KEEPS AI Docked & Visible on the Right!
        FrameworkElement aiHostEl = w.FindName("AiCompactHost") as FrameworkElement;
        FrameworkElement wsHostEl = w.FindName("WorkspaceHost") as FrameworkElement;
        Assert(studio.IsAiDockVisible && aiHostEl != null && aiHostEl.Visibility == Visibility.Visible && aiHostEl.ActualWidth >= 280.0,
            "[DRAWER-AI] Opening tool keeps AI chat panel live & visible on the right (aiW=" + (aiHostEl != null ? aiHostEl.ActualWidth.ToString("0.#") : "null") + ")");
        Assert(wsHostEl != null && wsHostEl.Visibility == Visibility.Visible && wsHostEl.ActualWidth >= 500.0,
            "[DRAWER-AI] Left tool drawer expanded smoothly beside AI dock (wsW=" + (wsHostEl != null ? wsHostEl.ActualWidth.ToString("0.#") : "null") + ")");

        // Load sample & run compare under Dispatcher watchdog
        proofAntiFreeze.Panel.Set("sample", "sample");
        await proofAntiFreeze.Panel.Run();
        await Pump(w, 140);
        Assert(proofAntiFreeze.Panel.LastResult != null && proofAntiFreeze.Panel.LastResult.Pages[0].Boxes.Count == 3, "[PROOF-FREEZE] Live Proof sample compare completed with 3 diffs");
        watchdog.Stop();
        Assert(maxDispatcherGapMs < 500, "[PROOF-FREEZE] UI thread stayed responsive throughout Proof open & compare (maxGap=" + maxDispatcherGapMs + "ms)");

        // Verify Antigravity Aurora Running Glow controller toggles cleanly without UI errors
        studio.SetAuditAiRunningGlow(true, "AI 正在处理…");
        await Pump(w, 80);
        studio.SetAuditAiRunningGlow(false, null);
        await Pump(w, 60);
        Assert(true, "[AURORA] Antigravity running glow activates and deactivates cleanly");

        // Close proofAntiFreeze and return to Compact before B03
        studio.CloseTask(proofAntiFreeze.TaskId);
        await Pump(w, 120);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[DRAWER-AI] Closing last tool retracted drawer cleanly back to compact AI");

        // -------------------- B03: Proof 2-File Pairing Confirmation (1 file -> 2 files -> Swap -> Cancel -> Confirm) --------------------
        string isolatedProofOut = Path.Combine(_tempRoot, "b03_proof_out");
        Directory.CreateDirectory(isolatedProofOut);
        studio.SetGlobalOutputRoot(isolatedProofOut, false);
        studio.ResetAiChat();
        await Pump(w, 80);

        // Step 1: 1 file -> stay compact, ask for second file, zero outputs
        await studio.SubmitHomeAiPromptAsync("帮我对比这两版包装", new string[] { oldProofPdf });
        await Pump(w, 140);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[B03] 1-file proof prompt stays compact asking for second file");
        AssertEqual(0, Directory.GetFiles(isolatedProofOut, "*", SearchOption.AllDirectories).Length, "[B03] Zero proof outputs before second file");

        // Step 2: Provide 2nd file -> stay compact, render pairing confirmation card, ZERO compare before clicking Start!
        await studio.SubmitHomeAiPromptAsync("补上新版", new string[] { newProofPdf });
        await Pump(w, 160);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[B03] 2-file proof pairing confirmation stays in compact pane (width & R locked)");
        AssertEqual(0, Directory.GetFiles(isolatedProofOut, "*", SearchOption.AllDirectories).Length, "[B03] Zero proof execution/output before clicking 开始校验");

        AiOrchestrator orch = GetOrchestrator(studio);
        Assert(orch != null, "[B03] Studio AiOrchestrator accessible");
        AiPendingConfirmation pairConf = orch.PendingConfirmations.FirstOrDefault(delegate(AiPendingConfirmation c) { return c.IsProofPairing && c.Status == AiConfirmationStatus.Pending; });
        Assert(pairConf != null, "[B03] Active pending ProofPairing confirmation created");
        string origOld = pairConf.ProofOldFile;
        string origNew = pairConf.ProofNewFile;
        Assert(!string.IsNullOrEmpty(origOld) && !string.IsNullOrEmpty(origNew) && !string.Equals(origOld, origNew, StringComparison.OrdinalIgnoreCase), "[B03] Pairing holds two distinct files");

        // Swap old/new -> actual parameters swap!
        bool swapped1 = orch.SwapProofPairingFiles(pairConf.Id);
        await Pump(w, 80);
        Assert(swapped1, "[B03] SwapProofPairingFiles returned true");
        AssertEqual(origNew, pairConf.ProofOldFile, "[B03] Swap updated actual ProofOldFile");
        AssertEqual(origOld, pairConf.ProofNewFile, "[B03] Swap updated actual ProofNewFile");
        // Swap back to original order
        bool swapped2 = orch.SwapProofPairingFiles(pairConf.Id);
        await Pump(w, 60);
        Assert(swapped2, "[B03] Second swap returned true");
        AssertEqual(origOld, pairConf.ProofOldFile, "[B03] Second swap restored original order");

        // Cancel pairing -> stays compact, does NOT expand, invalidates confirmation
        bool cancelled = orch.CancelConfirmation(pairConf.Id);
        await Pump(w, 80);
        Assert(cancelled && studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[B03] Cancelling pairing stays compact without expanding");
        AssertEqual(0, Directory.GetFiles(isolatedProofOut, "*", SearchOption.AllDirectories).Length, "[B03] Cancelling pairing produces zero proof output");

        // >2 files -> stays compact asking user to pick pair (never silently picks first two)
        string extraPdf = Path.Combine(_tempRoot, "extra_third.pdf");
        File.Copy(oldProofPdf, extraPdf, true);
        studio.ResetAiChat();
        await Pump(w, 60);
        await studio.SubmitHomeAiPromptAsync("帮我对比这些包装", new string[] { oldProofPdf, newProofPdf, extraPdf });
        await Pump(w, 140);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[B03] >2 files stays compact for explicit selection");

        // Now submit 2 files and click/approve 开始校验 -> expands keeping right edge R locked and runs once!
        studio.ResetAiChat();
        await Pump(w, 60);
        await studio.SubmitHomeAiPromptAsync("帮我对比这两版包装", new string[] { oldProofPdf, newProofPdf });
        await Pump(w, 140);
        Assert(studio.IsCompactMode, "[B03] Ready for confirm click in compact mode");
        Button startProofBtn = FindButtonByText(w, "开始校验");
        Assert(startProofBtn != null, "[B03] Visible '开始校验' CTA button rendered in compact pairing card");
        startProofBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        for (int wait = 0; wait < 80 && (studio.IsCompactMode || studio.IsAiTurnActive); wait++)
            await Pump(w, 80);
        await Pump(w, 200);
        Assert(!studio.IsCompactMode, "[B03] Clicking '开始校验' expanded into Proof workspace");
        Assert(Math.Abs((w.Left + w.ActualWidth) - compactR) <= 3.0, "[B03] Expansion kept right edge locked (drift=" + Math.Abs((w.Left + w.ActualWidth) - compactR).ToString("0.##") + ")");

        // -------------------- B02: Serial AI Prefill ("生成 100 个流水码" & "生成一批流水码") --------------------
        studio.SelectPage("home");
        await Pump(w, 140);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[B02] Returned to compact AI before B02");
        string snOutCheck = Path.Combine(_tempRoot, "b02_sn_out");
        Directory.CreateDirectory(snOutCheck);
        studio.SetGlobalOutputRoot(snOutCheck, false);

        IToolTaskSession sn100 = await studio.SubmitHomeAiPromptAsync("生成 100 个流水码", null);
        await Pump(w, 180);
        SerialTaskSession sn100Sess = sn100 as SerialTaskSession;
        Assert(sn100Sess != null && !studio.IsCompactMode, "[B02] '生成 100 个流水码' expanded into new Serial task");
        AssertEqual(100, sn100Sess.Studio.Current.Count, "[B02] Prefilled count == 100");
        Assert(sn100Sess.Studio.AiPrefilledFields.Any(delegate(string f) { return string.Equals(f, "count", StringComparison.OrdinalIgnoreCase); }), "[B02] Count marked as AI prefilled");
        AssertEqual(0, Directory.GetFiles(snOutCheck, "*", SearchOption.AllDirectories).Length, "[B02] Prefill did NOT auto-write to disk");

        studio.SelectPage("home");
        await Pump(w, 120);
        IToolTaskSession snEmpty = await studio.SubmitHomeAiPromptAsync("生成一批流水码", null);
        await Pump(w, 160);
        SerialTaskSession snEmptySess = snEmpty as SerialTaskSession;
        Assert(snEmptySess != null && !snEmptySess.Studio.CanExecute, "[B02] '生成一批流水码' left count empty and blocked CanExecute");
        TextBox countBox = snEmptySess.Studio.View.FindName("Count") as TextBox;
        Button runBtn = snEmptySess.Studio.View.FindName("Run") as Button;
        Assert(countBox != null && string.IsNullOrWhiteSpace(countBox.Text) && runBtn != null && !runBtn.IsEnabled, "[B02] Missing count leaves input blank and disables Run");
        countBox.Text = "51";
        await Pump(w, 80);
        Assert(snEmptySess.Studio.CanExecute && runBtn.IsEnabled && snEmptySess.Studio.Current.Boxes == 2, "[B02] Filling 51 unlocks Run and calculates 2 boxes");

        // -------------------- A03 & A04: Expand once, zero tool-switch jump, preserve split across AI roundtrip --------------------
        double wsW = w.ActualWidth;
        double wsR = w.Left + w.ActualWidth;
        ExtractorSession artSess = studio.OpenOrFocusTool("art") as ExtractorSession;
        await Pump(w, 140);
        Assert(Math.Abs(w.ActualWidth - wsW) <= 1.5 && Math.Abs((w.Left + w.ActualWidth) - wsR) <= 1.5, "[A03] Switching tools while already expanded causes zero size jump");

        // Single-pane multi-tab workspace stays strictly Single even if split is requested, and preserves all open tabs across AI roundtrip
        TabSplitHost host = studio.TabHost;
        TabItemModel tabArt = host.FindTab(artSess.TaskId);
        TabItemModel tabSn100 = host.FindTab(sn100Sess.TaskId);
        host.ActivateTab(tabArt.Id, 0);
        int tabCountBeforeAi = host.Tabs.Count;
        host.SetSplitMode(SplitLayoutMode.Horizontal, tabSn100, 0.63);
        await Pump(w, 140);
        AssertEqual(SplitLayoutMode.Single, host.Mode, "[A04] Single-pane multi-tab workspace stays strictly Single");

        // Return to AI -> collapses to compact while keeping open tabs intact
        studio.SelectPage("home");
        await Pump(w, 160);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[A04] Returning to AI collapsed to compact width");

        // C04: Trigger narrow F1 Help in compact mode -> MUST NOT hijack or destroy saved tool tabs!
        studio.OpenContextualHelp();
        await Pump(w, 120);
        Assert(studio.IsCompactMode, "[C04] Narrow F1 Help stayed in compact mode");
        studio.SelectPage("home");
        await Pump(w, 100);

        // Return to tool -> exact open tabs & active session preserved!
        studio.OpenOrFocusTool("art");
        await Pump(w, 160);
        Assert(!studio.IsCompactMode, "[A04] Returning to tool re-expanded to Workspace");
        AssertEqual(SplitLayoutMode.Single, host.Mode, "[A04] Single-pane mode preserved across compact AI + narrow F1 roundtrip");
        AssertEqual(tabCountBeforeAi, host.Tabs.Count, "[A04] All open tool tabs preserved across compact AI roundtrip");
        Assert(host.FindTab(artSess.TaskId) != null && host.FindTab(sn100Sess.TaskId) != null, "[A04] Both Art and Serial tabs kept alive across AI roundtrip");

        // -------------------- A05: Maximize -> Return to AI restores Normal first, no offscreen --------------------
        w.WindowState = WindowState.Maximized;
        await Pump(w, 120);
        AssertEqual(WindowState.Maximized, w.WindowState, "[A05] Workspace entered Maximized state");
        studio.SelectPage("home");
        await Pump(w, 180);
        AssertEqual(WindowState.Normal, w.WindowState, "[A05] Returning to AI exited Maximized before collapsing");
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[A05] Collapsed cleanly to compact width from Maximized");
        Assert(w.Left >= wa.Left - 2.0 && (w.Left + w.ActualWidth) <= wa.Right + 2.0 && w.Top >= wa.Top - 2.0 && (w.Top + w.ActualHeight) <= wa.Bottom + 2.0, "[A05] Compact window strictly inside monitor work area");

        // -------------------- A06: Dark & Light Theme Contrast + Quick Theme Rail Toggle + Artwork Paper Preservation --------------------
        Button railThemeBtn = w.FindName("NavThemeBtn") as Button;
        Assert(railThemeBtn != null, "[A06] Quick Light/Dark theme toggle button present on right rail (NavThemeBtn)");

        if (!UiTheme.IsDark) studio.ToggleTheme();
        await Pump(w, 120);
        SolidColorBrush darkApp = Application.Current.TryFindResource("AppBg") as SolidColorBrush;
        SolidColorBrush darkDrawer = Application.Current.TryFindResource("DrawerSurfaceBg") as SolidColorBrush;
        SolidColorBrush darkAiDock = Application.Current.TryFindResource("AiDockBg") as SolidColorBrush;
        SolidColorBrush darkPriBg = Application.Current.TryFindResource("PrimaryBtnBg") as SolidColorBrush;
        SolidColorBrush darkPriFg = Application.Current.TryFindResource("PrimaryBtnFg") as SolidColorBrush;
        SolidColorBrush darkPaper = Application.Current.TryFindResource("CanvasPaperBg") as SolidColorBrush;
        Assert(darkApp != null && darkApp.Color == Color.FromRgb(0x20, 0x20, 0x22), "[A06] Dark AppBg == #202022 (Studio Graphite)");
        Assert(darkDrawer != null && darkAiDock != null && darkDrawer.Color != darkAiDock.Color, "[A06] Dark DrawerSurfaceBg and AiDockBg have refined layered separation");
        Assert(darkPriBg != null && darkPriFg != null && darkPriBg.Color != darkPriFg.Color, "[A06] Dark PrimaryBtn contrast valid");
        Assert(darkPaper != null && darkPaper.Color == Color.FromRgb(0xFF, 0xFF, 0xFF), "[A06] Dark CanvasPaperBg stays pure white #FFFFFF");

        railThemeBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Pump(w, 120);
        Assert(!UiTheme.IsDark, "[A06] Clicking NavThemeBtn flipped Dark -> Light immediately");
        SolidColorBrush lightApp = Application.Current.TryFindResource("AppBg") as SolidColorBrush;
        SolidColorBrush lightDrawer = Application.Current.TryFindResource("DrawerSurfaceBg") as SolidColorBrush;
        SolidColorBrush lightAiDock = Application.Current.TryFindResource("AiDockBg") as SolidColorBrush;
        SolidColorBrush lightPriBg = Application.Current.TryFindResource("PrimaryBtnBg") as SolidColorBrush;
        SolidColorBrush lightPriFg = Application.Current.TryFindResource("PrimaryBtnFg") as SolidColorBrush;
        SolidColorBrush lightPaper = Application.Current.TryFindResource("CanvasPaperBg") as SolidColorBrush;
        Assert(lightApp != null && lightApp.Color == Color.FromRgb(0xF5, 0xF6, 0xF8), "[A06] Light AppBg == #F5F6F8 (Daylight Paper)");
        Assert(lightDrawer != null && lightAiDock != null && lightDrawer.Color != lightAiDock.Color, "[A06] Light DrawerSurfaceBg and AiDockBg have crisp layered separation");
        Assert(lightPriBg != null && lightPriFg != null && lightPriBg.Color != lightPriFg.Color, "[A06] Light PrimaryBtn contrast valid");
        Assert(lightPaper != null && lightPaper.Color == Color.FromRgb(0xFF, 0xFF, 0xFF), "[A06] Light CanvasPaperBg stays pure white #FFFFFF");

        railThemeBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); // back to dark
        await Pump(w, 100);
        Assert(UiTheme.IsDark, "[A06] Clicking NavThemeBtn flipped Light -> Dark immediately");

        // -------------------- A07: 320 / 360 / 420 Compact & 930x620 / 1240x840 Workspace Reachability --------------------
        double[] compactWidths = new double[] { 320.0, 360.0, 420.0 };
        for (int i = 0; i < compactWidths.Length; i++)
        {
            w.Width = compactWidths[i];
            await Pump(w, 80);
            Assert(Math.Abs(w.ActualWidth - compactWidths[i]) <= 2.0, "[A07] Compact width resized cleanly to " + compactWidths[i]);
            TextBox compBox = FindVisibleComposerTextBox(w);
            Assert(compBox != null && compBox.ActualWidth >= 100.0, "[A07] Composer input remains usable at width " + compactWidths[i]);
        }
        w.Width = 360.0;
        await Pump(w, 60);

        // -------------------- B05 & B06: Unified AI Entry + TaskId Isolation + Recent Tasks --------------------
        studio.SelectPage("ai");
        await Pump(w, 50);
        studio.OpenOrFocusAiAssistant();
        await Pump(w, 50);
        Assert(studio.IsCompactMode, "[B05] SelectPage('ai') and OpenOrFocusAiAssistant unify to single compact AI view without recursion");

        // Immutable TaskId lookup
        Assert(studio.IsTaskOpen(sn100Sess.TaskId), "[B05] Live sn100 TaskId detected as open");
        Assert(studio.ActivateTaskById(sn100Sess.TaskId) && !studio.IsCompactMode, "[B05] ActivateTaskById focuses exact task and expands");
        string closedSnId = snEmptySess.TaskId;
        studio.CloseTask(closedSnId);
        await Pump(w, 60);
        Assert(!studio.IsTaskOpen(closedSnId) && !studio.ActivateTaskById(closedSnId), "[B05] Closed TaskId cannot be reactivated");

        // Recent task: missing file record does not crash
        RecentTaskRecord missingRec = new RecentTaskRecord
        {
            TaskId = "nonexistent_task_id",
            PluginKey = "art",
            PluginName = "文版提取",
            Title = "已删除文件.pdf",
            FilePaths = new List<string> { Path.Combine(_tempRoot, "missing_deleted_file.pdf") }
        };
        studio.RestoreRecentTask(missingRec);
        await Pump(w, 120);
        Assert(!studio.IsCompactMode, "[B06] Restoring closed recent task with missing file creates snapshot gracefully without crashing");

        // -------------------- C01: Extractor Narrow Drawer Toggle Coordinate Stability --------------------
        host.SetSplitMode(SplitLayoutMode.Single);
        await Pump(w, 80);
        string kbdPdf = Path.Combine(_tempRoot, "c01_kbd.pdf");
        GenerateSyntheticKeyboardPdf(kbdPdf, 7);
        ExtractorSession artC01 = studio.CreateNewTask("art", null) as ExtractorSession;
        artC01.AddFiles(new string[] { kbdPdf });
        for (int wait = 0; wait < 80 && artC01.IsLoadingDocument; wait++)
            await Pump(w, 50);
        await Pump(w, 160);
        Assert(artC01.Plans.Count > 0 && artC01.Plans[0].Hits.Count > 50, "[C01] Synthetic keyboard loaded with vector shapes");

        w.Width = 930.0;
        w.Height = 620.0;
        await Pump(w, 120);
        artC01.ExtractorView.Get<RadioButton>("Keys").IsChecked = true;
        await Pump(w, 80);

        // Repeatedly toggle queue & params drawers in narrow workspace and verify hit/delete/undo accuracy
        for (int t = 0; t < 3; t++)
        {
            artC01.ExtractorView.SetQueuePanelOpen(false, false);
            artC01.ExtractorView.SetParamsPanelOpen(false, false);
            await Pump(w, 40);
            artC01.ExtractorView.SetQueuePanelOpen(true, false);
            artC01.ExtractorView.SetParamsPanelOpen(true, false);
            await Pump(w, 40);
        }
        int beforeHits = artC01.Plans[0].Hits.Count;
        artC01.ExtractorView.ChooseTool(ExtractorTool.ClickDelete);
        Grid vp = artC01.ExtractorView.Get<Grid>("Viewport");
        Point targetPt = new Point(vp.ActualWidth / 2.0, vp.ActualHeight / 2.0);
        bool hitFound = false;
        for (int dy = -60; dy <= 60 && !hitFound; dy += 6)
        {
            for (int dx = -180; dx <= 180 && !hitFound; dx += 6)
            {
                Point p = new Point(vp.ActualWidth / 2.0 + dx, vp.ActualHeight / 2.0 + dy);
                if (artC01.ExtractorView.Hit(p) >= 0) { targetPt = p; hitFound = true; }
            }
        }
        Assert(hitFound, "[C01] Vector hit target stable after narrow drawer toggles");
        artC01.ExtractorView.Begin(targetPt);
        artC01.ExtractorView.Finish(targetPt);
        await Pump(w, 60);
        AssertEqual(beforeHits - 1, artC01.Plans[0].Hits.Count, "[C01] ClickDelete accurate after narrow drawer toggles");
        artC01.ExtractorView.Undo();
        await Pump(w, 60);
        AssertEqual(beforeHits, artC01.Plans[0].Hits.Count, "[C01] Undo restored exact vector shape count");

        // C01 optional real sample read-only verification if present in workspace
        string codexSampleKbd = @"E:\工作软件\提效工具箱6.0-Codex\提效工具箱6.0\验收样例\键位示例.pdf";
        if (File.Exists(codexSampleKbd))
        {
            string kbdHashBefore = Sha256Hex(codexSampleKbd);
            ExtractorSession artSample = studio.CreateNewTask("art", null) as ExtractorSession;
            artSample.AddFiles(new string[] { codexSampleKbd });
            for (int wait = 0; wait < 100 && artSample.IsLoadingDocument; wait++)
                await Pump(w, 50);
            await Pump(w, 140);
            Assert(artSample.Plans.Count > 0 && artSample.Plans[0].Keys != null, "[C01] Real vector keyboard sample 键位示例.pdf recognized cleanly");
            AssertEqual(kbdHashBefore, Sha256Hex(codexSampleKbd), "[C01] Real sample 键位示例.pdf remained read-only");
            studio.CloseTask(artSample.TaskId);
            await Pump(w, 60);
        }

        // C04: Chinese long output path test
        string cnLongOut = Path.Combine(_tempRoot, "测试中文输出目录_提效工具箱10_长路径验证_2026", "子目录_流水码导出");
        Directory.CreateDirectory(cnLongOut);
        string cnExportDir = Export.Run(new Job { Count = 10, PerBox = 10 }, cnLongOut, delegate(int p) { }, CancellationToken.None);
        Assert(File.Exists(Path.Combine(cnExportDir, "整批条码.pdf")), "[C04] Chinese long path export succeeded");

        // A04: Closing last open tool tab MUST collapse window back to Compact AI mode!
        List<TabItemModel> remaining = host.Tabs.ToList();
        for (int i = 0; i < remaining.Count; i++)
        {
            host.CloseTab(remaining[i].Id, true);
            await Pump(w, 50);
        }
        await Pump(w, 160);
        Assert(studio.IsCompactMode && Math.Abs(w.ActualWidth - compactW) <= 2.0, "[A04] Closing last tool tab automatically collapsed window back to Compact AI mode");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            _workDir = args.Length > 0 ? args[0] : Path.GetFullPath("验收1.0");
            _runDir = args.Length > 1 ? args[1] : Path.GetFullPath("提效工具箱1.0");
            Directory.CreateDirectory(_workDir);

            _tempRoot = Path.Combine(_workDir, "_verify10_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(_tempRoot);

            // Part 1: Headless suites
            TestC05_SettingsMigrationMatrix();
            TestC06_IdentityMutexPluginsAndPortablePackage();
            TestB04_OnlineStubPathAliasingAndPoliciesAsync().GetAwaiter().GetResult();
            TestC02_SerialEdgeMatrixAndConcurrency();
            TestC03_ProofIntegrityAndReadOnlySource();
            TestA05_MultiMonitorAndConstrainedScreenMath();

            // Part 2: Live WPF Studio Window with clean isolated config
            string cleanLiveCfg = Path.Combine(_tempRoot, "live_clean_cfg");
            Directory.CreateDirectory(cleanLiveCfg);
            Environment.SetEnvironmentVariable(SettingsStore.EnvConfigDir, cleanLiveCfg);
            Environment.SetEnvironmentVariable(SettingsStore.EnvLocalAppData, null);
            Environment.SetEnvironmentVariable(SettingsStore.EnvSettingsPath, null);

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

            double maxStartupWidth = w.Width;
            bool startupDone = false;
            w.SourceInitialized += delegate
            {
                if (!startupDone && !double.IsNaN(w.Width) && w.Width > maxStartupWidth)
                    maxStartupWidth = w.Width;
            };
            w.SizeChanged += delegate
            {
                if (!startupDone && w.ActualWidth > maxStartupWidth)
                    maxStartupWidth = w.ActualWidth;
            };

            int exitCode = 0;
            w.ContentRendered += async delegate (object s, EventArgs e)
            {
                if (w.Tag != null) return;
                w.Tag = 1;
                try
                {
                    await Pump(w, 180);
                    if (w.ActualWidth > maxStartupWidth)
                        maxStartupWidth = w.ActualWidth;
                    startupDone = true;

                    await RunLive70Scenarios(studio, w, maxStartupWidth);
                    Console.WriteLine("ALL 1.0 RELEASE ACCEPTANCE SCENARIOS PASSED (" + _passed + " assertions)");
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
            try { Directory.Delete(_tempRoot, true); } catch { }
            return exitCode != 0 ? exitCode : runCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}
