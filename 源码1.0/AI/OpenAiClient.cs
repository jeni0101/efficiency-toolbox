using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Toolbox.Core;

namespace Toolbox.AI
{
    public sealed class OpenAiClient
    {
        public const int DefaultMaxToolRounds = 16;
        public const int DefaultTimeoutSeconds = 120;
        public const int DefaultMaxTokens = 4096;

        private static int _appContextSwitchesApplied;
        private static readonly object VisionCacheSync = new object();
        private static readonly HashSet<string> TextOnlyEndpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> NoMaxTokensEndpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> NoStreamEndpoints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly HttpMessageHandler _handler;
        private readonly int _timeoutSeconds;
        private readonly int _maxToolRounds;

        public static void ClearCapabilityCaches()
        {
            lock (VisionCacheSync)
            {
                TextOnlyEndpoints.Clear();
                NoMaxTokensEndpoints.Clear();
                NoStreamEndpoints.Clear();
            }
        }

        private static string BuildEndpointModelKey(string url, string model)
        {
            return (url ?? "").Trim().ToLowerInvariant() + "|" + (model ?? "").Trim().ToLowerInvariant();
        }

        private static bool IsCachedTextOnly(string key)
        {
            lock (VisionCacheSync) { return TextOnlyEndpoints.Contains(key); }
        }

        private static void MarkEndpointTextOnly(string key)
        {
            lock (VisionCacheSync) { TextOnlyEndpoints.Add(key); }
        }

        private static bool IsCachedNoMaxTokens(string key)
        {
            lock (VisionCacheSync) { return NoMaxTokensEndpoints.Contains(key); }
        }

        private static void MarkEndpointNoMaxTokens(string key)
        {
            lock (VisionCacheSync) { NoMaxTokensEndpoints.Add(key); }
        }

        private static bool IsCachedNoStream(string key)
        {
            lock (VisionCacheSync) { return NoStreamEndpoints.Contains(key); }
        }

        private static void MarkEndpointNoStream(string key)
        {
            lock (VisionCacheSync) { NoStreamEndpoints.Add(key); }
        }

        static OpenAiClient()
        {
            EnsureTlsConfigured();
        }

        public static void EnsureTlsConfigured()
        {
            if (Interlocked.Exchange(ref _appContextSwitchesApplied, 1) == 0)
            {
                try
                {
                    AppContext.SetSwitch("Switch.System.Net.DontEnableSystemDefaultTlsVersions", false);
                    AppContext.SetSwitch("Switch.System.Net.DontEnableSchUseStrongCrypto", false);
                }
                catch
                {
                }
            }

            try
            {
                ServicePointManager.Expect100Continue = false;
            }
            catch
            {
            }

            try
            {
                const SecurityProtocolType tls12 = (SecurityProtocolType)3072;
                const SecurityProtocolType tls13 = (SecurityProtocolType)12288;
                SecurityProtocolType current = ServicePointManager.SecurityProtocol;

                // Keep SystemDefault (0) when enabled by app.config / AppContext so Windows Schannel
                // negotiates TLS 1.3 (Win11) or TLS 1.2 (Win10) natively.
                // Otherwise (e.g. missing app.config or legacy v4.0 Ssl3|Tls default), explicitly enable TLS 1.2/1.3.
                if (current != (SecurityProtocolType)0 && (current & tls12) == 0)
                {
                    try
                    {
                        ServicePointManager.SecurityProtocol = tls12 | tls13;
                    }
                    catch
                    {
                        try
                        {
                            ServicePointManager.SecurityProtocol = tls12;
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public static string SanitizeApiKey(string rawKey)
        {
            if (string.IsNullOrWhiteSpace(rawKey))
                return "";

            StringBuilder sb = new StringBuilder(rawKey.Length);
            for (int i = 0; i < rawKey.Length; i++)
            {
                char ch = rawKey[i];
                if (ch == '\r' || ch == '\n'
                    || ch == '\uFEFF' || ch == '\u200B' || ch == '\u200C'
                    || ch == '\u200D' || ch == '\u200E' || ch == '\u200F')
                {
                    continue;
                }
                if (ch == '\u00A0' || ch == '\u3000')
                    ch = ' ';
                sb.Append(ch);
            }

            string s = sb.ToString().Trim();
            bool stripped = true;
            while (stripped && s.Length > 0)
            {
                stripped = false;
                if (s.Length >= 2)
                {
                    char first = s[0];
                    char last = s[s.Length - 1];
                    if ((first == '"' && last == '"')
                        || (first == '\'' && last == '\'')
                        || (first == '`' && last == '`')
                        || (first == '\u201C' && last == '\u201D')
                        || (first == '\u2018' && last == '\u2019'))
                    {
                        s = s.Substring(1, s.Length - 2).Trim();
                        stripped = true;
                        continue;
                    }
                }

                if (s.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring("Authorization:".Length).Trim();
                    stripped = true;
                    continue;
                }

                if (s.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    || s.StartsWith("Bearer\t", StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(6).Trim();
                    stripped = true;
                }
            }

            return s;
        }

        private static void ValidateApiKeyHeaderValue(string cleanKey)
        {
            if (string.IsNullOrEmpty(cleanKey))
                return;

            for (int i = 0; i < cleanKey.Length; i++)
            {
                char ch = cleanKey[i];
                if (ch < 0x21 || ch > 0x7E)
                {
                    throw new InvalidOperationException("API Key 包含空格、换行或无效字符，请检查后重新粘贴。");
                }
            }
        }

        public int MaxToolRounds
        {
            get { return _maxToolRounds; }
        }

        public int TimeoutSeconds
        {
            get { return _timeoutSeconds; }
        }

        public OpenAiClient()
            : this(null, DefaultTimeoutSeconds, DefaultMaxToolRounds)
        {
        }

        public OpenAiClient(HttpMessageHandler handler)
            : this(handler, DefaultTimeoutSeconds, DefaultMaxToolRounds)
        {
        }

        public OpenAiClient(HttpMessageHandler handler, int timeoutSeconds, int maxToolRounds)
        {
            _handler = handler;
            _timeoutSeconds = timeoutSeconds > 0 ? timeoutSeconds : DefaultTimeoutSeconds;
            _maxToolRounds = maxToolRounds > 0 ? maxToolRounds : DefaultMaxToolRounds;
        }

        private HttpClient CreateHttpClient(int timeoutSeconds)
        {
            EnsureTlsConfigured();
            HttpClient client;
            if (_handler != null)
            {
                client = new HttpClient(_handler, false);
            }
            else
            {
                HttpClientHandler handler = new HttpClientHandler();
                try
                {
                    handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                }
                catch
                {
                }
                try
                {
                    handler.UseProxy = true;
                }
                catch
                {
                }
                client = new HttpClient(handler, true);
            }
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds > 0 ? timeoutSeconds : _timeoutSeconds);
            return client;
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 100;
            return serializer;
        }

        public static string NormalizeBaseUrl(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                return "";
            string trimmed = baseUrl
                .Replace("\uFEFF", "")
                .Replace("\u200B", "")
                .Trim()
                .Trim('"', '\'', '`', '\u201C', '\u201D', '\u2018', '\u2019')
                .Trim()
                .TrimEnd('/');
            if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - "/chat/completions".Length).TrimEnd('/');
            }
            return trimmed;
        }

        public static string ResolveChatCompletionsUrl(string baseUrl)
        {
            string normalized = NormalizeBaseUrl(baseUrl);
            if (string.IsNullOrEmpty(normalized))
                throw new InvalidOperationException("未配置 API Base URL。");

            string lower = normalized.ToLowerInvariant();
            if (lower.EndsWith("/chat/completions"))
                return normalized;

            Uri uri;
            string path = "";
            if (Uri.TryCreate(normalized, UriKind.Absolute, out uri))
                path = (uri.AbsolutePath ?? "").TrimEnd('/').ToLowerInvariant();

            if (path.EndsWith("/v1")
                || path.EndsWith("/v1beta")
                || path.EndsWith("/v2")
                || path.EndsWith("/v3")
                || path.EndsWith("/v4")
                || path.EndsWith("/openai")
                || path.EndsWith("/compatible-mode")
                || path.Contains("/v1/")
                || path.Contains("/v1beta/")
                || path.Contains("/openai/")
                || path.Contains("/compatible-mode/"))
            {
                return normalized + "/chat/completions";
            }

            return normalized + "/v1/chat/completions";
        }

        public static bool IsLocalEndpoint(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                return false;
            Uri uri;
            if (!Uri.TryCreate(NormalizeBaseUrl(baseUrl), UriKind.Absolute, out uri))
                return false;
            string host = (uri.Host ?? "").ToLowerInvariant();
            return host == "localhost" || host == "127.0.0.1" || host == "::1" || host == "0.0.0.0";
        }

        public static string BuildSystemPrompt(IList<PluginDescriptor> plugins, IList<AiAttachment> attachments)
        {
            return BuildSystemPrompt(plugins, attachments, null, null);
        }

        public static string BuildSystemPrompt(
            IList<PluginDescriptor> plugins,
            IList<AiAttachment> attachments,
            AiPathAliasMap aliasMap)
        {
            return BuildSystemPrompt(plugins, attachments, aliasMap, null);
        }

        public static string BuildSystemPrompt(
            IList<PluginDescriptor> plugins,
            IList<AiAttachment> attachments,
            AiPathAliasMap aliasMap,
            string liveWorkspaceContext)
        {
            AiPathAliasMap map = aliasMap ?? new AiPathAliasMap();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("你是「提效工具箱 1.0」内置的全能智能助手，同时也是资深的包装结构、印前工艺与模切刀线工程专家，并且能够直接查看与操控当前软件界面，替用户完成各类操作。");
            sb.AppendLine();
            sb.AppendLine("【核心工作风格（极其重要）】");
            sb.AppendLine("1. **先动手执行，再简洁汇报**：只要用户要求生成、修改、修复或排查（例如「锁底方向不对，帮我改一下」「把盖耳改成30，斜距25」「做一个飞机盒」「检查当前刀线」），**必须立即调用工具直接执行并验证**！严禁先输出长篇大论分析、严禁抛出 3–4 个反问让用户填表才肯动手。若缺少非关键细节，先采用合理工程默认值直接改好并呈现结果，最后用一句简短提示补充“如需微调某项可直接告诉我”。");
            sb.AppendLine("2. **多步自主闭环与自检（最多 16 步）**：每次调用工具后，主动核对返回的结构参数、展开尺寸、`warnings` 或界面截图。如发现错误、警告或结构方向与用户诉求不符，立即继续调用工具修正，直到结果达标后再总结回复。");
            sb.AppendLine("3. **结论先行、拒绝啰嗦**：用清晰的 Markdown 输出——先用 1 句话交代完成了什么，再用 2–4 条短要点或紧凑参数表列出核心改动；可选工程建议严格控制在 3 行以内，避免重复套话。");
            sb.AppendLine("4. **全能开放问答**：对于非工具操控类的任意提问（包装结构、印刷/模切/后道工艺、数学计算、编程、文案、数据分析、日常问答），直接专业作答，不无故拒绝。");
            sb.AppendLine("5. **界面视觉与状态感知**：下方已附带当前软件实时状态；若需确认画布细节、排版/刀线实际几何或排查问题，优先调用 `ui_inspect_workspace` 读取实时参数与截图。严禁编造未执行工具的结果或虚构文件路径。");
            sb.AppendLine("6. **包装刀线专业术语与真实参数（务必精准调用）**：");
            sb.AppendLine("   - 「水口」（避位缺口 / 避位清角槽，参数 `enableRelief` / `reliefGap`）：折耳、侧翼、插舌、糊口与主壁板交汇处的工艺避位间隙，防止折边顶死或起皱。");
            sb.AppendLine("   - 「实体锁槽」（`slotWidth`）：飞机盒底板/前壁用于插入锁扣耳的实体长圆孔/矩形槽；「反压线」（`enableReverseCrease`，图层 `ReverseCrease`）用于双壁回折压痕。");
            sb.AppendLine("   - 盒型库内置 148 款盒型：含厂用双壁飞机盒 `N15`–`N22`、锁底/扣底盒 `HX7`、常规飞机盒 `HX24`、双插盒 `HX1`、天地盒 `HX39` 等。纸材预设含 350对裱(1.2mm)、三层E瓦(1.5mm)、三层B瓦(2.0mm)、五层瓦(2.5–4.0mm) 及白卡/厚卡/灰板。");
            sb.AppendLine("   - **飞机盒细部结构参数**：`foldFlap`（折边）、`tabH`（凸A）、`tabW`（凸B）、`sideEar`（侧耳）、`lidEar`（盖耳）、`bevel`（斜距）、`gap`（背脊/间隙）、`slotWidth`（开槽）。");
            sb.AppendLine("   - **盒型三边尺寸与「哪一面做底/开口」的行业正常逻辑（极其重要！）**：");
            sb.AppendLine("     * 本工具所有盒型中，`length (L)` × `width (W)` 永远代表**底面与开口面**（且须 `L ≥ W`），`height (H)` 代表底面到顶盖的垂直高度。");
            sb.AppendLine("     * **盘式/平装盒（飞机盒 HX17–HX24/N15–N22、天地盒 HX39、书型盒 HX37、抽屉盒 N02、托盘等）**：最大面做底、最薄边做高（如 `135×80×40` → `length=135, width=80, height=40`）。");
            sb.AppendLine("     * **管式彩盒（锁底盒 HX7、自动底盒 HX8、双插盒 HX1–HX6、挂耳盒、手提盒、手提袋等）**：用户给三个降序尺寸（如「生成 135×80×40 的锁底盒」）且未明确说「高40/扁盒/大面做底」时，**严禁把最大面 `135×80` 当锁底（宽 80 > 高 40 会导致底片比盒身高、费纸 56% 且易塌底）**！常规包装逻辑应以**最小面 `80×40` 做锁底/开口面、最长边 `135` 做盒高**（即 `length=80, width=40, height=135`）；若用户明确要横版正视则用窄面 `135×40` 做底、高 `80`（`bottomOrientation=\"landscape\"`）；若用户明确指定「用 A×B 做底」则把 `max(A,B)` 给 `length`、`min(A,B)` 给 `width`、第三边给 `height`；仅当用户明确要求「高 40 / 扁盒 / 大面做底」时才用扁底并简短提醒可考虑飞机盒或天地盒。");
            sb.AppendLine("   - **扣底/翻盖别底方向与结构参数**：`topPanelPos`（盖子位置：0=上一 / 1=上三）、`bottomMainPos`（底部大片位置：0=下一[第1面板放底部大片、第3面板放锁底插片] / 1=下三[第3面板放底部大片、第1面板放锁底插片]）、`bottomOrientation`（锁底面朝向：`standing` 小面做底 / `landscape` 窄面做底 / `flat` 大面做底）、`footH`（插脚高）、`footW`（插脚宽）、`bottomDoubleLock`（底部是否双插：0=自动 / 1=是 / 2=否）、`glue`（糊口）、`tuck`（插口/插舌）、`lock` / `lockSlit`（锁口）、`ear`（耳朵）、`showPartLabels`（是否显示画布部件名称标注）。");
            sb.AppendLine("7. **安全与隐私**：用户本地附件已映射为安全别名（如 `file_1.pdf`、`folder_1`），调用工具时直接使用别名即可；如工具返回等待确认（导出文件或核对新旧稿顺序），一句话提示用户在卡片点击确认即可。");

            if (!string.IsNullOrWhiteSpace(liveWorkspaceContext))
            {
                sb.AppendLine();
                sb.AppendLine("【当前软件实时界面状态】");
                sb.AppendLine(liveWorkspaceContext.Trim());
            }

            if (plugins != null && plugins.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【当前已安装工具模块】");
                for (int i = 0; i < plugins.Count; i++)
                {
                    PluginDescriptor p = plugins[i];
                    if (p == null)
                        continue;
                    string cat = PluginCategory.DisplayName(p.Category);
                    string line = "- [" + p.Key + "] " + p.Name + "（" + cat + "）：" + (p.Summary ?? "");
                    if (p.SupportedExtensions != null && p.SupportedExtensions.Length > 0)
                        line += "，支持文件：" + string.Join(", ", p.SupportedExtensions);
                    if (p.IsExternal)
                        line += " [扩展]";
                    sb.AppendLine(line);
                }
            }

            if (attachments != null && attachments.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【本次附带文件别名】");
                for (int i = 0; i < attachments.Count; i++)
                {
                    AiAttachment a = attachments[i];
                    if (a == null || string.IsNullOrEmpty(a.Path))
                        continue;
                    string alias = map.RegisterAttachment(a);
                    string kind = a.IsDirectory
                        ? "目录"
                        : ("文件" + (string.IsNullOrEmpty(a.Extension) ? "" : (" " + a.Extension))
                            + (string.IsNullOrEmpty(a.SizeText) ? "" : (" · " + a.SizeText)));
                    sb.AppendLine("- " + alias + "（" + kind.Trim() + "）");
                }
            }

            return sb.ToString();
        }

        public async Task<AiConnectionTestResult> TestConnectionAsync(
            string baseUrl,
            string apiKey,
            string model,
            CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                string url = ResolveChatCompletionsUrl(baseUrl);
                string useModel = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model.Trim();
                bool local = IsLocalEndpoint(baseUrl);
                string cleanKey = SanitizeApiKey(apiKey);

                if (!local && string.IsNullOrEmpty(cleanKey))
                {
                    return new AiConnectionTestResult(false, "请先填写 API Key（本地 Ollama / LM Studio 可留空）。", 0);
                }

                ValidateApiKeyHeaderValue(cleanKey);

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = useModel;
                payload["max_tokens"] = 16;
                payload["temperature"] = 0;
                List<object> messages = new List<object>();
                Dictionary<string, object> userMsg = new Dictionary<string, object>();
                userMsg["role"] = "user";
                userMsg["content"] = "Reply with OK.";
                messages.Add(userMsg);
                payload["messages"] = messages;

                HttpCompletionResponse resp = await PostJsonAsync(url, cleanKey, payload, Math.Min(_timeoutSeconds, 25), ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode && IsProbeParameterUnsupportedError(resp.StatusCode, resp.Body))
                {
                    Dictionary<string, object> minimalPayload = new Dictionary<string, object>();
                    minimalPayload["model"] = useModel;
                    minimalPayload["messages"] = messages;
                    resp = await PostJsonAsync(url, cleanKey, minimalPayload, Math.Min(_timeoutSeconds, 25), ct).ConfigureAwait(false);
                }
                sw.Stop();

                if (!resp.IsSuccessStatusCode)
                {
                    string err = ExtractErrorMessage(resp.Body, resp.StatusCode);
                    return new AiConnectionTestResult(false, "连接失败（HTTP " + (int)resp.StatusCode + "）：" + err, sw.ElapsedMilliseconds);
                }

                string reply = ExtractAssistantText(resp.Body);
                string okMsg = "连接成功 · 模型 " + useModel + " · " + sw.ElapsedMilliseconds + " ms";
                if (!string.IsNullOrWhiteSpace(reply))
                {
                    string trimmed = reply.Trim().Replace("\r", " ").Replace("\n", " ");
                    if (trimmed.Length > 40)
                        trimmed = trimmed.Substring(0, 40) + "…";
                    okMsg += "（" + trimmed + "）";
                }
                return new AiConnectionTestResult(true, okMsg, sw.ElapsedMilliseconds);
            }
            catch (OperationCanceledException)
            {
                sw.Stop();
                return new AiConnectionTestResult(false, ct.IsCancellationRequested ? "连接测试已取消。" : "连接超时。", sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new AiConnectionTestResult(false, "连接异常：" + ex.GetBaseException().Message, sw.ElapsedMilliseconds);
            }
        }

        public Task<OpenAiLoopResult> RunToolLoopAsync(
            string baseUrl,
            string apiKey,
            string model,
            IList<Dictionary<string, object>> conversationMessages,
            IList<IAiTool> tools,
            Func<AiToolCall, CancellationToken, Task<AiToolDispatchOutcome>> executeToolAsync,
            Action<string> statusCallback,
            CancellationToken ct)
        {
            return RunToolLoopAsync(baseUrl, apiKey, model, conversationMessages, tools, executeToolAsync, statusCallback, null, ct);
        }

        public Task<OpenAiLoopResult> RunToolLoopAsync(
            string baseUrl,
            string apiKey,
            string model,
            IList<Dictionary<string, object>> conversationMessages,
            IList<IAiTool> tools,
            Func<AiToolCall, CancellationToken, Task<AiToolDispatchOutcome>> executeToolAsync,
            Action<string> statusCallback,
            AiPathAliasMap aliasMap,
            CancellationToken ct)
        {
            OpenAiStreamCallbacks cb = statusCallback != null
                ? new OpenAiStreamCallbacks { OnStatus = statusCallback }
                : null;
            return RunToolLoopAsync(baseUrl, apiKey, model, conversationMessages, tools, executeToolAsync, cb, aliasMap, ct);
        }

        public async Task<OpenAiLoopResult> RunToolLoopAsync(
            string baseUrl,
            string apiKey,
            string model,
            IList<Dictionary<string, object>> conversationMessages,
            IList<IAiTool> tools,
            Func<AiToolCall, CancellationToken, Task<AiToolDispatchOutcome>> executeToolAsync,
            OpenAiStreamCallbacks streamCallbacks,
            AiPathAliasMap aliasMap,
            CancellationToken ct)
        {
            OpenAiLoopResult outcome = new OpenAiLoopResult();
            Action<string> statusCallback = streamCallbacks != null ? streamCallbacks.OnStatus : null;
            Action<string> onThinkingDelta = streamCallbacks != null ? streamCallbacks.OnThinkingDelta : null;
            Action<string> onContentDelta = streamCallbacks != null ? streamCallbacks.OnContentDelta : null;
            Action<int> onRoundStarted = streamCallbacks != null ? streamCallbacks.OnRoundStarted : null;

            string url;
            try
            {
                url = ResolveChatCompletionsUrl(baseUrl);
            }
            catch (Exception ex)
            {
                outcome.Success = false;
                outcome.ErrorMessage = ex.Message;
                return outcome;
            }

            string useModel = string.IsNullOrWhiteSpace(model) ? "deepseek-chat" : model.Trim();
            string endpointKey = BuildEndpointModelKey(url, useModel);
            List<object> toolSchemas = BuildOpenAiToolSchemas(tools);
            bool allowTools = toolSchemas.Count > 0 && executeToolAsync != null;
            bool allowVision = !IsCachedTextOnly(endpointKey);
            bool includeMaxTokens = !IsCachedNoMaxTokens(endpointKey);
            bool wantStream = (onThinkingDelta != null || onContentDelta != null) && !IsCachedNoStream(endpointKey);
            StringBuilder collectedThinking = new StringBuilder();
            long totalThinkingMs = 0;

            List<Dictionary<string, object>> workingMessages = new List<Dictionary<string, object>>();
            if (conversationMessages != null)
            {
                for (int i = 0; i < conversationMessages.Count; i++)
                    workingMessages.Add(conversationMessages[i]);
            }

            for (int round = 0; round < _maxToolRounds; round++)
            {
                ct.ThrowIfCancellationRequested();
                if (onRoundStarted != null)
                {
                    try { onRoundStarted(round); } catch { }
                }
                if (statusCallback != null)
                {
                    statusCallback(round == 0 ? "正在连接在线模型…" : ("正在分析工具结果并规划下一步（第 " + (round + 1) + " 步）…"));
                }

                List<Dictionary<string, object>> requestMessages = allowVision
                    ? workingMessages
                    : FlattenVisionMessagesToText(workingMessages);

                Dictionary<string, object> payload = BuildCompletionPayload(
                    useModel,
                    requestMessages,
                    allowTools ? toolSchemas : null,
                    includeMaxTokens,
                    wantStream);

                bool roundThinkingStarted = false;
                Action<string> roundThinkCb = onThinkingDelta == null ? (Action<string>)null : delegate(string delta)
                {
                    if (string.IsNullOrEmpty(delta)) return;
                    if (!roundThinkingStarted)
                    {
                        roundThinkingStarted = true;
                        if (collectedThinking.Length > 0)
                            onThinkingDelta("\n\n");
                    }
                    onThinkingDelta(delta);
                };

                Stopwatch roundSw = Stopwatch.StartNew();
                StreamedCompletionResult resp = await SendCompletionWithStreamSafeAsync(
                    url, apiKey, payload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                if (resp == null)
                    return outcome;

                // Seamless fallback if endpoint rejects `stream: true`
                if (!resp.IsSuccessStatusCode && wantStream && IsStreamUnsupportedError(resp.StatusCode, resp.Body))
                {
                    wantStream = false;
                    MarkEndpointNoStream(endpointKey);
                    payload = BuildCompletionPayload(useModel, requestMessages, allowTools ? toolSchemas : null, includeMaxTokens, false);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, payload, false, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                // Seamless multimodal -> text-only auto-fallback (caches endpoint+model for session, ZERO user error!)
                if (!resp.IsSuccessStatusCode && allowVision && ContainsMultimodalMessages(requestMessages) && IsVisionUnsupportedError(resp.StatusCode, resp.Body))
                {
                    allowVision = false;
                    outcome.DowngradedWithoutVision = true;
                    MarkEndpointTextOnly(endpointKey);
                    if (statusCallback != null)
                        statusCallback("当前模型为纯文本模型，已自动切换为结构化界面上下文继续处理…");

                    requestMessages = FlattenVisionMessagesToText(workingMessages);
                    payload = BuildCompletionPayload(useModel, requestMessages, allowTools ? toolSchemas : null, includeMaxTokens, wantStream);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, payload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                // Seamless fallback if endpoint/reasoning-model rejects max_tokens / temperature
                if (!resp.IsSuccessStatusCode && includeMaxTokens && IsProbeParameterUnsupportedError(resp.StatusCode, resp.Body))
                {
                    includeMaxTokens = false;
                    MarkEndpointNoMaxTokens(endpointKey);
                    payload = BuildCompletionPayload(useModel, requestMessages, allowTools ? toolSchemas : null, false, wantStream);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, payload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                // Automatic downgrade retry if endpoint/model rejects `tools` or `tool_choice`.
                if (!resp.IsSuccessStatusCode && allowTools && IsToolsUnsupportedError(resp.StatusCode, resp.Body))
                {
                    allowTools = false;
                    outcome.DowngradedWithoutTools = true;
                    if (statusCallback != null)
                        statusCallback("当前模型不支持函数调用，已自动切换为纯对话模式…");

                    Dictionary<string, object> fallbackPayload = BuildCompletionPayload(useModel, requestMessages, null, includeMaxTokens, wantStream);
                    resp = await SendCompletionWithStreamSafeAsync(
                        url, apiKey, fallbackPayload, wantStream, roundThinkCb, onContentDelta, outcome, ct).ConfigureAwait(false);
                    if (resp == null)
                        return outcome;
                }

                roundSw.Stop();

                if (!resp.IsSuccessStatusCode)
                {
                    outcome.Success = false;
                    outcome.ErrorMessage = "HTTP " + (int)resp.StatusCode + "：" + ExtractErrorMessage(resp.Body, resp.StatusCode);
                    return outcome;
                }

                ParsedCompletion parsed = resp.Parsed;
                if (parsed == null)
                {
                    try
                    {
                        parsed = ParseCompletionResponse(resp.Body);
                    }
                    catch (Exception ex)
                    {
                        outcome.Success = false;
                        outcome.ErrorMessage = "响应解析失败：" + ex.Message;
                        return outcome;
                    }
                }

                string cleanText;
                string roundThinking;
                AiMarkdownParser.ExtractThinking(parsed.Content, parsed.ReasoningContent, out cleanText, out roundThinking);

                // If server responded non-SSE JSON while caller supplied live callbacks, emit once so UI updates smoothly!
                if (!resp.WasStreamed)
                {
                    if (!string.IsNullOrWhiteSpace(roundThinking) && roundThinkCb != null)
                    {
                        try { roundThinkCb(roundThinking); } catch { }
                    }
                    if (!string.IsNullOrEmpty(cleanText) && onContentDelta != null)
                    {
                        try { onContentDelta(cleanText); } catch { }
                    }
                }

                if (!string.IsNullOrWhiteSpace(roundThinking))
                {
                    if (collectedThinking.Length > 0)
                        collectedThinking.AppendLine().AppendLine();
                    collectedThinking.Append(roundThinking);
                    totalThinkingMs += (resp.ThinkingElapsedMs > 0 ? resp.ThinkingElapsedMs : roundSw.ElapsedMilliseconds);
                }

                if (parsed.ToolCalls == null || parsed.ToolCalls.Count == 0 || !allowTools)
                {
                    outcome.Success = true;
                    outcome.ReplyText = cleanText ?? "";
                    outcome.ThinkingContent = collectedThinking.ToString().Trim();
                    outcome.ThinkingDurationMs = totalThinkingMs;
                    if (!string.IsNullOrEmpty(outcome.ReplyText))
                    {
                        Dictionary<string, object> assistantMsg = new Dictionary<string, object>();
                        assistantMsg["role"] = "assistant";
                        assistantMsg["content"] = aliasMap != null ? aliasMap.RedactText(outcome.ReplyText) : outcome.ReplyText;
                        conversationMessages.Add(assistantMsg);
                    }
                    return outcome;
                }

                // Append assistant message with tool_calls (keeping aliased args in model history).
                Dictionary<string, object> assistantToolMsg = BuildAssistantToolCallsMessage(cleanText, parsed.ToolCalls);
                workingMessages.Add(assistantToolMsg);
                conversationMessages.Add(assistantToolMsg);

                outcome.ToolRoundsExecuted = round + 1;
                bool pausedForConfirm = false;
                List<KeyValuePair<string, string>> capturedVisionImages = new List<KeyValuePair<string, string>>();

                for (int t = 0; t < parsed.ToolCalls.Count; t++)
                {
                    ct.ThrowIfCancellationRequested();
                    AiToolCall call = parsed.ToolCalls[t];

                    // Resolve aliased paths back to real local paths ONLY for local dispatch.
                    AiToolCall localCall = call;
                    if (aliasMap != null && call.Arguments != null)
                    {
                        localCall = new AiToolCall();
                        localCall.Id = call.Id;
                        localCall.Name = call.Name;
                        localCall.RawArgumentsJson = call.RawArgumentsJson;
                        localCall.Arguments = aliasMap.ResolveArguments(call.Arguments);
                    }

                    outcome.ToolCallsExecuted.Add(localCall);

                    if (statusCallback != null)
                        statusCallback("正在执行：" + AiOrchestrator.GetToolDisplayLabel(localCall.Name) + "…");

                    AiToolDispatchOutcome dispatch = await executeToolAsync(localCall, ct).ConfigureAwait(false);
                    if (dispatch != null && dispatch.WriteStarted)
                    {
                        outcome.WriteToolStarted = true;
                    }

                    // Extract any captured UI screenshot for follow-up multimodal vision turn (stripped from tool JSON so token budget stays lean!)
                    string imgBase64;
                    string imgMime;
                    if (TryExtractScreenshotPayload(dispatch, out imgBase64, out imgMime))
                    {
                        capturedVisionImages.Add(new KeyValuePair<string, string>(imgMime, imgBase64));
                    }

                    string toolContentJson = SerializeToolOutcomeForModel(dispatch, aliasMap);

                    Dictionary<string, object> toolMsg = new Dictionary<string, object>();
                    toolMsg["role"] = "tool";
                    toolMsg["tool_call_id"] = string.IsNullOrEmpty(call.Id) ? ("call_" + t) : call.Id;
                    toolMsg["name"] = call.Name;
                    toolMsg["content"] = toolContentJson;

                    workingMessages.Add(toolMsg);
                    conversationMessages.Add(toolMsg);

                    if (dispatch != null && dispatch.WaitingForConfirmation)
                    {
                        pausedForConfirm = true;
                    }
                }

                // If a tool captured a live UI screenshot and endpoint supports vision, inject it in workingMessages for the next round!
                if (!pausedForConfirm && capturedVisionImages.Count > 0 && allowVision)
                {
                    Dictionary<string, object> visionFollowUp = BuildMultimodalUserMessage(
                        "以上是刚才通过界面感知工具捕获的软件实时截图，请结合图像与结构化参数继续分析或操作。",
                        capturedVisionImages);
                    workingMessages.Add(visionFollowUp);
                }

                if (pausedForConfirm)
                {
                    outcome.Success = true;
                    outcome.PausedForConfirmation = true;
                    outcome.ThinkingContent = collectedThinking.ToString().Trim();
                    outcome.ThinkingDurationMs = totalThinkingMs;
                    outcome.ReplyText = string.IsNullOrWhiteSpace(cleanText)
                        ? ""
                        : cleanText;
                    return outcome;
                }
            }

            outcome.Success = true;
            outcome.ThinkingContent = collectedThinking.ToString().Trim();
            outcome.ThinkingDurationMs = totalThinkingMs;
            outcome.ReplyText = "已完成多轮工具调用（达到单次最大 " + _maxToolRounds + " 步上限），请查看上方执行步骤与结果。";
            return outcome;
        }

        private async Task<StreamedCompletionResult> SendCompletionWithStreamSafeAsync(
            string url,
            string apiKey,
            Dictionary<string, object> payload,
            bool wantStream,
            Action<string> onThinkingDelta,
            Action<string> onContentDelta,
            OpenAiLoopResult outcome,
            CancellationToken ct)
        {
            try
            {
                if (!wantStream)
                {
                    HttpCompletionResponse plain = await PostJsonAsync(url, apiKey, payload, _timeoutSeconds, ct).ConfigureAwait(false);
                    return new StreamedCompletionResult(plain.StatusCode, plain.IsSuccessStatusCode, plain.Body, null, false, 0);
                }
                return await PostStreamingCompletionAsync(url, apiKey, payload, _timeoutSeconds, onThinkingDelta, onContentDelta, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested)
                {
                    outcome.Cancelled = true;
                    throw;
                }
                outcome.Success = false;
                outcome.TimedOut = true;
                outcome.ErrorMessage = "在线模型请求超时（超过 " + _timeoutSeconds + " 秒）。";
                return null;
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested)
                {
                    outcome.Cancelled = true;
                    throw new OperationCanceledException(ct);
                }
                outcome.Success = false;
                outcome.ErrorMessage = ex.GetBaseException().Message;
                return null;
            }
        }

        public static Dictionary<string, object> BuildMultimodalUserMessage(
            string text,
            IList<KeyValuePair<string, string>> mimeAndBase64Images)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["role"] = "user";

            if (mimeAndBase64Images == null || mimeAndBase64Images.Count == 0)
            {
                msg["content"] = text ?? "";
                return msg;
            }

            List<object> parts = new List<object>();
            if (!string.IsNullOrWhiteSpace(text))
            {
                Dictionary<string, object> txtPart = new Dictionary<string, object>();
                txtPart["type"] = "text";
                txtPart["text"] = text;
                parts.Add(txtPart);
            }

            for (int i = 0; i < mimeAndBase64Images.Count; i++)
            {
                string mime = string.IsNullOrWhiteSpace(mimeAndBase64Images[i].Key) ? "image/jpeg" : mimeAndBase64Images[i].Key.Trim();
                string b64 = mimeAndBase64Images[i].Value;
                if (string.IsNullOrWhiteSpace(b64))
                    continue;
                Dictionary<string, object> imgUrl = new Dictionary<string, object>();
                imgUrl["url"] = "data:" + mime + ";base64," + b64.Trim();

                Dictionary<string, object> imgPart = new Dictionary<string, object>();
                imgPart["type"] = "image_url";
                imgPart["image_url"] = imgUrl;
                parts.Add(imgPart);
            }

            msg["content"] = parts.Count > 0 ? (object)parts : (text ?? "");
            return msg;
        }

        private static bool TryExtractScreenshotPayload(AiToolDispatchOutcome dispatch, out string base64, out string mime)
        {
            base64 = "";
            mime = "image/jpeg";
            if (dispatch == null || dispatch.Result == null || dispatch.Result.Data == null)
                return false;

            object b64Obj;
            if (!dispatch.Result.Data.TryGetValue("screenshotBase64", out b64Obj) || b64Obj == null)
                return false;
            string s = b64Obj.ToString().Trim();
            if (s.Length < 16)
                return false;

            base64 = s;
            object mimeObj;
            if (dispatch.Result.Data.TryGetValue("screenshotMime", out mimeObj) && mimeObj != null)
            {
                string m = mimeObj.ToString().Trim();
                if (m.Length > 0) mime = m;
            }
            return true;
        }

        private static bool ContainsMultimodalMessages(IList<Dictionary<string, object>> messages)
        {
            if (messages == null) return false;
            for (int i = 0; i < messages.Count; i++)
            {
                Dictionary<string, object> m = messages[i];
                object contentObj;
                if (m != null && m.TryGetValue("content", out contentObj) && contentObj is IList && !(contentObj is string))
                    return true;
            }
            return false;
        }

        private static List<Dictionary<string, object>> FlattenVisionMessagesToText(IList<Dictionary<string, object>> messages)
        {
            List<Dictionary<string, object>> flat = new List<Dictionary<string, object>>();
            if (messages == null) return flat;

            for (int i = 0; i < messages.Count; i++)
            {
                Dictionary<string, object> src = messages[i];
                if (src == null) continue;

                object contentObj;
                if (src.TryGetValue("content", out contentObj) && contentObj is IList && !(contentObj is string))
                {
                    IList parts = (IList)contentObj;
                    StringBuilder sb = new StringBuilder();
                    int imageCount = 0;
                    for (int p = 0; p < parts.Count; p++)
                    {
                        Dictionary<string, object> part = parts[p] as Dictionary<string, object>;
                        if (part == null) continue;
                        object typeObj;
                        string pType = part.TryGetValue("type", out typeObj) && typeObj != null ? typeObj.ToString() : "";
                        if (string.Equals(pType, "text", StringComparison.OrdinalIgnoreCase))
                        {
                            object tObj;
                            if (part.TryGetValue("text", out tObj) && tObj != null)
                            {
                                if (sb.Length > 0) sb.AppendLine();
                                sb.Append(tObj.ToString());
                            }
                        }
                        else if (string.Equals(pType, "image_url", StringComparison.OrdinalIgnoreCase))
                        {
                            imageCount++;
                        }
                    }

                    if (imageCount > 0 && sb.Length == 0)
                        sb.Append("（已附带 " + imageCount + " 张图片，当前模型仅支持文本输入）");

                    // Skip synthetic follow-up image-only turns if flattened to avoid empty noise
                    string flatText = sb.ToString().Trim();
                    if (flatText.Length == 0)
                        continue;

                    Dictionary<string, object> copy = new Dictionary<string, object>();
                    foreach (KeyValuePair<string, object> kv in src)
                        copy[kv.Key] = kv.Key == "content" ? (object)flatText : kv.Value;
                    flat.Add(copy);
                }
                else
                {
                    flat.Add(src);
                }
            }
            return flat;
        }

        public static bool IsVisionUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 422 && code != 501)
                return false;

            string lower = (responseBody ?? "").ToLowerInvariant();
            if (lower.Contains("image_url")
                || lower.Contains("vision")
                || lower.Contains("multimodal")
                || lower.Contains("multi-modal")
                || lower.Contains("image input")
                || lower.Contains("images are not")
                || lower.Contains("does not support image")
                || lower.Contains("unknown variant `image_url`")
                || lower.Contains("expected a string")
                || lower.Contains("content must be a string")
                || lower.Contains("invalid type for `messages")
                || lower.Contains("invalid_request_error") && lower.Contains("content") && lower.Contains("array"))
            {
                return true;
            }
            return false;
        }

        private static Dictionary<string, object> BuildCompletionPayload(
            string model,
            List<Dictionary<string, object>> messages,
            List<object> toolSchemas,
            bool includeMaxTokens,
            bool enableStream)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = model;
            payload["messages"] = messages;
            if (includeMaxTokens)
            {
                payload["temperature"] = 0.3;
                payload["max_tokens"] = DefaultMaxTokens;
            }
            if (enableStream)
            {
                payload["stream"] = true;
            }

            if (toolSchemas != null && toolSchemas.Count > 0)
            {
                payload["tools"] = toolSchemas;
                payload["tool_choice"] = "auto";
            }

            return payload;
        }

        private static List<object> BuildOpenAiToolSchemas(IList<IAiTool> tools)
        {
            List<object> list = new List<object>();
            if (tools == null)
                return list;

            JavaScriptSerializer serializer = CreateSerializer();
            for (int i = 0; i < tools.Count; i++)
            {
                IAiTool tool = tools[i];
                if (tool == null || string.IsNullOrWhiteSpace(tool.Name))
                    continue;

                object paramsObj = null;
                if (!string.IsNullOrWhiteSpace(tool.ParametersJsonSchema))
                {
                    try
                    {
                        paramsObj = serializer.DeserializeObject(tool.ParametersJsonSchema);
                    }
                    catch
                    {
                        paramsObj = null;
                    }
                }

                if (paramsObj == null)
                {
                    Dictionary<string, object> emptySchema = new Dictionary<string, object>();
                    emptySchema["type"] = "object";
                    emptySchema["properties"] = new Dictionary<string, object>();
                    paramsObj = emptySchema;
                }

                Dictionary<string, object> fn = new Dictionary<string, object>();
                fn["name"] = tool.Name;
                fn["description"] = tool.Description ?? "";
                fn["parameters"] = paramsObj;

                Dictionary<string, object> wrapper = new Dictionary<string, object>();
                wrapper["type"] = "function";
                wrapper["function"] = fn;
                list.Add(wrapper);
            }

            return list;
        }

        private static Dictionary<string, object> BuildAssistantToolCallsMessage(string content, List<AiToolCall> calls)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["role"] = "assistant";
            msg["content"] = content ?? "";

            List<object> tcList = new List<object>();
            for (int i = 0; i < calls.Count; i++)
            {
                AiToolCall c = calls[i];
                Dictionary<string, object> fn = new Dictionary<string, object>();
                fn["name"] = c.Name;
                fn["arguments"] = string.IsNullOrEmpty(c.RawArgumentsJson) ? "{}" : c.RawArgumentsJson;

                Dictionary<string, object> item = new Dictionary<string, object>();
                item["id"] = string.IsNullOrEmpty(c.Id) ? ("call_" + i) : c.Id;
                item["type"] = "function";
                item["function"] = fn;
                tcList.Add(item);
            }

            msg["tool_calls"] = tcList;
            return msg;
        }

        private static string SerializeToolOutcomeForModel(AiToolDispatchOutcome dispatch, AiPathAliasMap aliasMap)
        {
            JavaScriptSerializer serializer = CreateSerializer();
            Dictionary<string, object> obj = new Dictionary<string, object>();

            if (dispatch == null)
            {
                obj["success"] = false;
                obj["message"] = "工具未返回结果。";
                return serializer.Serialize(obj);
            }

            if (dispatch.WaitingForConfirmation)
            {
                obj["status"] = "pending_confirmation";
                obj["success"] = true;
                obj["message"] = dispatch.PendingConfirmation != null && dispatch.PendingConfirmation.IsProofPairing
                    ? "已向用户展示新旧文件顺序核对卡片，等待用户核对后点击「开始校验」。"
                    : "已向用户展示确认卡片，等待用户点击确认后执行。";
                if (dispatch.PendingConfirmation != null && dispatch.PendingConfirmation.Spec != null)
                {
                    string rawSummary = dispatch.PendingConfirmation.Spec.Summary ?? "";
                    obj["summary"] = aliasMap != null ? aliasMap.RedactText(rawSummary) : rawSummary;
                }
                return serializer.Serialize(obj);
            }

            AiToolResult r = dispatch.Result;
            if (r == null)
            {
                obj["success"] = false;
                obj["message"] = "工具结果为空。";
                return serializer.Serialize(obj);
            }

            obj["success"] = r.Success;
            obj["message"] = aliasMap != null ? aliasMap.RedactText(r.Message ?? "") : (r.Message ?? "");
            if (!string.IsNullOrEmpty(r.OutputFolder))
                obj["outputFolder"] = aliasMap != null ? aliasMap.RegisterPath(r.OutputFolder) : r.OutputFolder;
            if (!string.IsNullOrEmpty(r.ReportPath))
                obj["reportPath"] = aliasMap != null ? aliasMap.RegisterPath(r.ReportPath) : r.ReportPath;
            if (!string.IsNullOrEmpty(r.NavigateKey))
                obj["navigateKey"] = r.NavigateKey;
            if (r.PreviewPaths != null && r.PreviewPaths.Count > 0)
                obj["previewCount"] = r.PreviewPaths.Count;
            if (r.Data != null && r.Data.Count > 0)
            {
                Dictionary<string, object> cleanData = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in r.Data)
                {
                    // Strip raw base64 blobs from tool JSON (injected cleanly via multimodal image_url when supported)
                    if (string.Equals(kv.Key, "screenshotBase64", StringComparison.OrdinalIgnoreCase))
                    {
                        cleanData["screenshotCaptured"] = true;
                        continue;
                    }
                    cleanData[kv.Key] = kv.Value;
                }
                obj["data"] = aliasMap != null ? aliasMap.RedactObject(cleanData) : cleanData;
            }

            return serializer.Serialize(obj);
        }

        private async Task<HttpCompletionResponse> PostJsonAsync(
            string url,
            string apiKey,
            Dictionary<string, object> payload,
            int timeoutSeconds,
            CancellationToken ct)
        {
            string cleanKey = SanitizeApiKey(apiKey);
            ValidateApiKeyHeaderValue(cleanKey);

            JavaScriptSerializer serializer = CreateSerializer();
            string json = serializer.Serialize(payload);

            using (HttpClient client = CreateHttpClient(timeoutSeconds))
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                try { req.Headers.UserAgent.TryParseAdd("Toolbox-AI/1.0"); } catch { }
                if (!string.IsNullOrEmpty(cleanKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cleanKey);
                }

                using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return new HttpCompletionResponse(resp.StatusCode, resp.IsSuccessStatusCode, body);
                }
            }
        }

        private async Task<StreamedCompletionResult> PostStreamingCompletionAsync(
            string url,
            string apiKey,
            Dictionary<string, object> payload,
            int timeoutSeconds,
            Action<string> onThinkingDelta,
            Action<string> onContentDelta,
            CancellationToken ct)
        {
            string cleanKey = SanitizeApiKey(apiKey);
            ValidateApiKeyHeaderValue(cleanKey);

            JavaScriptSerializer serializer = CreateSerializer();
            string json = serializer.Serialize(payload);

            using (HttpClient client = CreateHttpClient(timeoutSeconds))
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                try { req.Headers.UserAgent.TryParseAdd("Toolbox-AI/1.0"); } catch { }
                if (!string.IsNullOrEmpty(cleanKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cleanKey);
                }

                using (HttpResponseMessage resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        string errBody = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        return new StreamedCompletionResult(resp.StatusCode, false, errBody, null, false, 0);
                    }

                    string mediaType = resp.Content != null && resp.Content.Headers != null && resp.Content.Headers.ContentType != null
                        ? (resp.Content.Headers.ContentType.MediaType ?? "").ToLowerInvariant()
                        : "";
                    bool headerSaysSse = mediaType.Contains("text/event-stream");

                    using (CancellationTokenRegistration cancelReg = ct.Register(delegate
                    {
                        try { resp.Dispose(); } catch { }
                    }))
                    using (Stream stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        // Peek first non-empty line to distinguish true SSE from non-streaming JSON proxies!
                        string firstLine = null;
                        while (true)
                        {
                            ct.ThrowIfCancellationRequested();
                            string line = await reader.ReadLineAsync().ConfigureAwait(false);
                            if (line == null)
                                break;
                            if (!string.IsNullOrWhiteSpace(line))
                            {
                                firstLine = line;
                                break;
                            }
                        }

                        if (firstLine == null)
                        {
                            return new StreamedCompletionResult(resp.StatusCode, true, "", new ParsedCompletion(), headerSaysSse, 0);
                        }

                        string firstTrim = firstLine.TrimStart();
                        bool isSse = headerSaysSse
                            || firstTrim.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
                            || firstTrim.StartsWith("event:", StringComparison.OrdinalIgnoreCase)
                            || firstTrim.StartsWith(":");

                        if (!isSse)
                        {
                            string rest = await reader.ReadToEndAsync().ConfigureAwait(false);
                            string fullJson = firstLine + (string.IsNullOrEmpty(rest) ? "" : ("\n" + rest));
                            return new StreamedCompletionResult(resp.StatusCode, true, fullJson, null, false, 0);
                        }

                        // True line-by-line SSE streaming parser!
                        StringBuilder contentSb = new StringBuilder();
                        StringBuilder reasoningSb = new StringBuilder();
                        SortedDictionary<int, StreamedToolCallAcc> toolAccMap = new SortedDictionary<int, StreamedToolCallAcc>();
                        StreamingThinkFilter thinkFilter = new StreamingThinkFilter();
                        Stopwatch thinkSw = new Stopwatch();

                        Action<string> emitThink = delegate(string piece)
                        {
                            if (string.IsNullOrEmpty(piece)) return;
                            if (!thinkSw.IsRunning) thinkSw.Start();
                            reasoningSb.Append(piece);
                            if (onThinkingDelta != null)
                            {
                                try { onThinkingDelta(piece); } catch { }
                            }
                        };

                        Action<string> emitContent = delegate(string piece)
                        {
                            if (string.IsNullOrEmpty(piece)) return;
                            if (thinkSw.IsRunning) thinkSw.Stop();
                            contentSb.Append(piece);
                            if (onContentDelta != null)
                            {
                                try { onContentDelta(piece); } catch { }
                            }
                        };

                        bool sawDone = ProcessSseLine(firstLine, serializer, thinkFilter, emitThink, emitContent, toolAccMap, thinkSw);
                        while (!sawDone)
                        {
                            ct.ThrowIfCancellationRequested();
                            string line = await reader.ReadLineAsync().ConfigureAwait(false);
                            if (line == null)
                                break;
                            sawDone = ProcessSseLine(line, serializer, thinkFilter, emitThink, emitContent, toolAccMap, thinkSw);
                        }

                        thinkFilter.Flush(emitThink, emitContent);
                        if (thinkSw.IsRunning) thinkSw.Stop();

                        ParsedCompletion parsed = new ParsedCompletion();
                        parsed.Content = contentSb.ToString();
                        parsed.ReasoningContent = reasoningSb.ToString();

                        foreach (KeyValuePair<int, StreamedToolCallAcc> kv in toolAccMap)
                        {
                            StreamedToolCallAcc acc = kv.Value;
                            if (acc == null || string.IsNullOrWhiteSpace(acc.Name))
                                continue;
                            AiToolCall call = new AiToolCall();
                            call.Id = string.IsNullOrEmpty(acc.Id) ? ("call_" + kv.Key) : acc.Id;
                            call.Name = acc.Name.Trim();
                            string rawArgs = acc.Arguments.ToString();
                            call.RawArgumentsJson = string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs;
                            call.Arguments = ParseArgumentsJson(serializer, call.RawArgumentsJson);
                            parsed.ToolCalls.Add(call);
                        }

                        return new StreamedCompletionResult(resp.StatusCode, true, "", parsed, true, thinkSw.ElapsedMilliseconds);
                    }
                }
            }
        }

        private static bool ProcessSseLine(
            string rawLine,
            JavaScriptSerializer serializer,
            StreamingThinkFilter thinkFilter,
            Action<string> emitThink,
            Action<string> emitContent,
            SortedDictionary<int, StreamedToolCallAcc> toolAccMap,
            Stopwatch thinkSw)
        {
            if (string.IsNullOrWhiteSpace(rawLine))
                return false;

            string line = rawLine.Trim();
            if (line.StartsWith(":"))
                return false;
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                return false;

            string payload = line.Substring(5).Trim();
            if (payload.Length == 0)
                return false;
            if (string.Equals(payload, "[DONE]", StringComparison.OrdinalIgnoreCase))
                return true;

            Dictionary<string, object> root;
            try
            {
                root = serializer.Deserialize<Dictionary<string, object>>(payload);
            }
            catch
            {
                return false;
            }
            if (root == null)
                return false;

            object choicesObj;
            if (!root.TryGetValue("choices", out choicesObj) || choicesObj == null)
                return false;

            IList choices = choicesObj as IList;
            if (choices == null || choices.Count == 0)
                return false;

            Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
            if (first == null)
                return false;

            object deltaObj;
            Dictionary<string, object> delta = null;
            if (first.TryGetValue("delta", out deltaObj) && deltaObj != null)
                delta = deltaObj as Dictionary<string, object>;
            else if (first.TryGetValue("message", out deltaObj) && deltaObj != null)
                delta = deltaObj as Dictionary<string, object>;

            if (delta == null)
                return false;

            object reasonObj;
            if (delta.TryGetValue("reasoning_content", out reasonObj) && reasonObj != null)
            {
                string rText = reasonObj.ToString();
                if (rText.Length > 0) emitThink(rText);
            }
            else if (delta.TryGetValue("reasoning", out reasonObj) && reasonObj != null)
            {
                string rText = reasonObj.ToString();
                if (rText.Length > 0) emitThink(rText);
            }

            object contentObj;
            if (delta.TryGetValue("content", out contentObj) && contentObj != null)
            {
                string cText = ExtractContentPiece(contentObj);
                if (cText.Length > 0)
                    thinkFilter.Feed(cText, emitThink, emitContent);
            }

            object tcObj;
            if (delta.TryGetValue("tool_calls", out tcObj) && tcObj != null)
            {
                IList tcList = tcObj as IList;
                if (tcList != null && tcList.Count > 0)
                {
                    if (thinkSw.IsRunning) thinkSw.Stop();
                    for (int i = 0; i < tcList.Count; i++)
                    {
                        Dictionary<string, object> tc = tcList[i] as Dictionary<string, object>;
                        if (tc == null) continue;

                        int idx = i;
                        object idxObj;
                        if (tc.TryGetValue("index", out idxObj) && idxObj != null)
                        {
                            try { idx = Convert.ToInt32(idxObj); } catch { idx = i; }
                        }

                        StreamedToolCallAcc acc;
                        if (!toolAccMap.TryGetValue(idx, out acc))
                        {
                            acc = new StreamedToolCallAcc();
                            toolAccMap[idx] = acc;
                        }

                        object idObj;
                        if (tc.TryGetValue("id", out idObj) && idObj != null)
                        {
                            string idStr = idObj.ToString();
                            if (!string.IsNullOrEmpty(idStr)) acc.Id = idStr;
                        }

                        object fnObj;
                        if (tc.TryGetValue("function", out fnObj) && fnObj != null)
                        {
                            Dictionary<string, object> fn = fnObj as Dictionary<string, object>;
                            if (fn != null)
                            {
                                object nameObj;
                                if (fn.TryGetValue("name", out nameObj) && nameObj != null)
                                {
                                    string nm = nameObj.ToString();
                                    if (!string.IsNullOrEmpty(nm))
                                        acc.Name = acc.Name + nm;
                                }
                                object argObj;
                                if (fn.TryGetValue("arguments", out argObj) && argObj != null)
                                {
                                    string frag = argObj is string ? (string)argObj : serializer.Serialize(argObj);
                                    if (!string.IsNullOrEmpty(frag))
                                        acc.Arguments.Append(frag);
                                }
                            }
                        }
                    }
                }
            }

            return false;
        }

        private static string ExtractContentPiece(object contentObj)
        {
            if (contentObj == null) return "";
            if (contentObj is string) return (string)contentObj;
            IList parts = contentObj as IList;
            if (parts != null)
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < parts.Count; i++)
                {
                    Dictionary<string, object> part = parts[i] as Dictionary<string, object>;
                    object textObj;
                    if (part != null && part.TryGetValue("text", out textObj) && textObj != null)
                        sb.Append(textObj.ToString());
                }
                return sb.ToString();
            }
            return contentObj.ToString();
        }

        private static bool IsStreamUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 422 && code != 501)
                return false;
            string lower = (responseBody ?? "").ToLowerInvariant();
            return lower.Contains("stream")
                && (lower.Contains("unsupported")
                    || lower.Contains("not support")
                    || lower.Contains("does not support")
                    || lower.Contains("invalid")
                    || lower.Contains("not allowed"));
        }

        private static bool IsProbeParameterUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 422)
                return false;

            string lower = (responseBody ?? "").ToLowerInvariant();
            bool mentionsParam = lower.Contains("max_tokens") || lower.Contains("temperature");
            if (!mentionsParam)
                return false;

            return lower.Contains("unsupported")
                || lower.Contains("not support")
                || lower.Contains("does not support")
                || lower.Contains("invalid")
                || lower.Contains("unknown")
                || lower.Contains("unrecognized")
                || lower.Contains("not allowed");
        }

        public static bool IsToolsUnsupportedError(HttpStatusCode statusCode, string responseBody)
        {
            int code = (int)statusCode;
            if (code != 400 && code != 404 && code != 422 && code != 501)
                return false;

            string lower = (responseBody ?? "").ToLowerInvariant();
            if (lower.Contains("tool_choice") || lower.Contains("tools"))
            {
                if (lower.Contains("not support")
                    || lower.Contains("unsupported")
                    || lower.Contains("does not support")
                    || lower.Contains("unknown")
                    || lower.Contains("unrecognized")
                    || lower.Contains("invalid")
                    || lower.Contains("not allowed")
                    || lower.Contains("extra fields")
                    || lower.Contains("function calling"))
                {
                    return true;
                }
            }

            if (lower.Contains("function calling is not supported")
                || lower.Contains("does not support tool")
                || lower.Contains("tool calling is not supported")
                || lower.Contains("tools are not supported"))
            {
                return true;
            }

            return false;
        }

        private static string ExtractErrorMessage(string body, HttpStatusCode statusCode)
        {
            if (string.IsNullOrWhiteSpace(body))
                return statusCode.ToString();

            try
            {
                JavaScriptSerializer serializer = CreateSerializer();
                Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(body);
                if (root != null)
                {
                    object errObj;
                    if (root.TryGetValue("error", out errObj))
                    {
                        Dictionary<string, object> errDict = errObj as Dictionary<string, object>;
                        if (errDict != null)
                        {
                            object msgObj;
                            if (errDict.TryGetValue("message", out msgObj) && msgObj != null)
                                return msgObj.ToString();
                        }
                        if (errObj is string)
                            return (string)errObj;
                    }

                    object messageObj;
                    if (root.TryGetValue("message", out messageObj) && messageObj != null)
                        return messageObj.ToString();
                }
            }
            catch
            {
                // Ignore parse error and fall back to truncated body.
            }

            string clean = body.Trim().Replace("\r", " ").Replace("\n", " ");
            return clean.Length > 200 ? clean.Substring(0, 200) + "…" : clean;
        }

        private static string ExtractAssistantText(string body)
        {
            try
            {
                ParsedCompletion parsed = ParseCompletionResponse(body);
                return parsed.Content ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static ParsedCompletion ParseCompletionResponse(string body)
        {
            ParsedCompletion result = new ParsedCompletion();
            JavaScriptSerializer serializer = CreateSerializer();
            Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(body);
            if (root == null)
                throw new InvalidOperationException("响应 JSON 为空。");

            object choicesObj;
            if (!root.TryGetValue("choices", out choicesObj))
                throw new InvalidOperationException("响应缺少 choices 字段。");

            ArrayList choices = choicesObj as ArrayList;
            if (choices == null)
            {
                object[] choiceArr = choicesObj as object[];
                if (choiceArr != null)
                    choices = new ArrayList(choiceArr);
            }

            if (choices == null || choices.Count == 0)
                throw new InvalidOperationException("响应 choices 为空。");

            Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
            if (first == null)
                throw new InvalidOperationException("choices[0] 格式无效。");

            object msgObj;
            if (!first.TryGetValue("message", out msgObj))
                return result;

            Dictionary<string, object> msg = msgObj as Dictionary<string, object>;
            if (msg == null)
                return result;

            object reasoningObj;
            if (msg.TryGetValue("reasoning_content", out reasoningObj) && reasoningObj != null)
            {
                result.ReasoningContent = reasoningObj.ToString();
            }
            else if (msg.TryGetValue("reasoning", out reasoningObj) && reasoningObj != null)
            {
                result.ReasoningContent = reasoningObj.ToString();
            }

            object contentObj;
            if (msg.TryGetValue("content", out contentObj) && contentObj != null)
            {
                if (contentObj is string)
                {
                    result.Content = (string)contentObj;
                }
                else
                {
                    ArrayList parts = contentObj as ArrayList;
                    if (parts != null)
                    {
                        StringBuilder sb = new StringBuilder();
                        for (int i = 0; i < parts.Count; i++)
                        {
                            Dictionary<string, object> part = parts[i] as Dictionary<string, object>;
                            object textObj;
                            if (part != null && part.TryGetValue("text", out textObj) && textObj != null)
                                sb.Append(textObj.ToString());
                        }
                        result.Content = sb.ToString();
                    }
                    else
                    {
                        result.Content = contentObj.ToString();
                    }
                }
            }

            object toolCallsObj;
            if (msg.TryGetValue("tool_calls", out toolCallsObj) && toolCallsObj != null)
            {
                ArrayList tcList = toolCallsObj as ArrayList;
                if (tcList == null)
                {
                    object[] tcArr = toolCallsObj as object[];
                    if (tcArr != null)
                        tcList = new ArrayList(tcArr);
                }

                if (tcList != null)
                {
                    for (int i = 0; i < tcList.Count; i++)
                    {
                        Dictionary<string, object> tc = tcList[i] as Dictionary<string, object>;
                        if (tc == null)
                            continue;

                        AiToolCall call = new AiToolCall();
                        object idObj;
                        if (tc.TryGetValue("id", out idObj) && idObj != null)
                            call.Id = idObj.ToString();
                        if (string.IsNullOrEmpty(call.Id))
                            call.Id = "call_" + i;

                        object fnObj;
                        if (tc.TryGetValue("function", out fnObj))
                        {
                            Dictionary<string, object> fn = fnObj as Dictionary<string, object>;
                            if (fn != null)
                            {
                                object nameObj;
                                if (fn.TryGetValue("name", out nameObj) && nameObj != null)
                                    call.Name = nameObj.ToString();

                                object argsObj;
                                if (fn.TryGetValue("arguments", out argsObj) && argsObj != null)
                                {
                                    if (argsObj is string)
                                    {
                                        call.RawArgumentsJson = (string)argsObj;
                                        call.Arguments = ParseArgumentsJson(serializer, call.RawArgumentsJson);
                                    }
                                    else if (argsObj is Dictionary<string, object>)
                                    {
                                        call.Arguments = (Dictionary<string, object>)argsObj;
                                        call.RawArgumentsJson = serializer.Serialize(call.Arguments);
                                    }
                                }
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(call.Name))
                            result.ToolCalls.Add(call);
                    }
                }
            }

            return result;
        }

        private static Dictionary<string, object> ParseArgumentsJson(JavaScriptSerializer serializer, string rawJson)
        {
            if (string.IsNullOrWhiteSpace(rawJson))
                return new Dictionary<string, object>();

            try
            {
                Dictionary<string, object> dict = serializer.Deserialize<Dictionary<string, object>>(rawJson);
                return dict ?? new Dictionary<string, object>();
            }
            catch
            {
                return new Dictionary<string, object>();
            }
        }

        private sealed class HttpCompletionResponse
        {
            public HttpStatusCode StatusCode;
            public bool IsSuccessStatusCode;
            public string Body;

            public HttpCompletionResponse(HttpStatusCode statusCode, bool isSuccess, string body)
            {
                StatusCode = statusCode;
                IsSuccessStatusCode = isSuccess;
                Body = body ?? "";
            }
        }

        private sealed class ParsedCompletion
        {
            public string Content = "";
            public string ReasoningContent = "";
            public List<AiToolCall> ToolCalls = new List<AiToolCall>();
        }

        private sealed class StreamedToolCallAcc
        {
            public string Id = "";
            public string Name = "";
            public StringBuilder Arguments = new StringBuilder();
        }

        private sealed class StreamedCompletionResult
        {
            public HttpStatusCode StatusCode;
            public bool IsSuccessStatusCode;
            public string Body;
            public ParsedCompletion Parsed;
            public bool WasStreamed;
            public long ThinkingElapsedMs;

            public StreamedCompletionResult(
                HttpStatusCode statusCode,
                bool isSuccess,
                string body,
                ParsedCompletion parsed,
                bool wasStreamed,
                long thinkingElapsedMs)
            {
                StatusCode = statusCode;
                IsSuccessStatusCode = isSuccess;
                Body = body ?? "";
                Parsed = parsed;
                WasStreamed = wasStreamed;
                ThinkingElapsedMs = thinkingElapsedMs;
            }
        }
    }
}
