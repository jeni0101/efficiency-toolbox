using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    public sealed class ImageGenerationRequest
    {
        public PackagingBrief Brief { get; set; }
        public DielineDesignSnapshot Dieline { get; set; }
        public List<ReferenceImageItem> ReferenceImages { get; set; }
        public PackagingGenerationMode Mode { get; set; }
        public string PromptOverride { get; set; }
        public string OutputSize { get; set; }
        public string AspectRatio { get; set; }
        public int VariantCount { get; set; }

        public ImageGenerationRequest()
        {
            Brief = new PackagingBrief();
            ReferenceImages = new List<ReferenceImageItem>();
            Mode = PackagingGenerationMode.Studio3DMockup;
            PromptOverride = "";
            OutputSize = "1024x1024";
            AspectRatio = "1:1";
            VariantCount = 1;
        }
    }

    public sealed class GeneratedImagePayload
    {
        public byte[] Bytes { get; set; }
        public string MimeType { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public string RevisedPrompt { get; set; }

        public GeneratedImagePayload()
        {
            Bytes = new byte[0];
            MimeType = "image/png";
            Width = 0;
            Height = 0;
            RevisedPrompt = "";
        }
    }

    public sealed class ImageGenerationResponse
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string PromptUsed { get; set; }
        public string AssistantNote { get; set; }
        public string ProviderName { get; set; }
        public string ModelName { get; set; }
        public long ElapsedMs { get; set; }
        public List<GeneratedImagePayload> Images { get; set; }

        public ImageGenerationResponse()
        {
            Success = false;
            ErrorMessage = "";
            PromptUsed = "";
            AssistantNote = "";
            ProviderName = "";
            ModelName = "";
            ElapsedMs = 0;
            Images = new List<GeneratedImagePayload>();
        }

        public static ImageGenerationResponse Fail(string error, string promptUsed, string providerName, string modelName, long elapsedMs)
        {
            ImageGenerationResponse r = new ImageGenerationResponse();
            r.Success = false;
            r.ErrorMessage = error ?? "生图请求失败。";
            r.PromptUsed = promptUsed ?? "";
            r.ProviderName = providerName ?? "";
            r.ModelName = modelName ?? "";
            r.ElapsedMs = elapsedMs;
            return r;
        }
    }

    public sealed class ConnectionTestResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string Detail { get; set; }
        public int HttpStatusCode { get; set; }
        public long ElapsedMs { get; set; }

        public ConnectionTestResult()
        {
            Success = false;
            Message = "";
            Detail = "";
            HttpStatusCode = 0;
            ElapsedMs = 0;
        }
    }

    public sealed class PackagingImageClient
    {
        private static int _tlsInitialized;
        private readonly HttpMessageHandler _customHandler;

        private sealed class LoadedRefImage
        {
            public ReferenceImageItem Item;
            public byte[] Bytes;
            public string MimeType;
            public string FileName;
        }

        static PackagingImageClient()
        {
            EnsureTlsConfigured();
        }

        public PackagingImageClient()
            : this(null)
        {
        }

        public PackagingImageClient(HttpMessageHandler customHandler)
        {
            _customHandler = customHandler;
        }

        public static void EnsureTlsConfigured()
        {
            if (Interlocked.Exchange(ref _tlsInitialized, 1) == 0)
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
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }

            try
            {
                const SecurityProtocolType tls13 = (SecurityProtocolType)12288;
                ServicePointManager.SecurityProtocol |= tls13;
            }
            catch
            {
            }
        }

        private HttpClient CreateHttpClient(int timeoutSeconds)
        {
            EnsureTlsConfigured();
            int clamped = timeoutSeconds;
            if (clamped < PackagingApiConfigStore.MinTimeoutSeconds)
                clamped = PackagingApiConfigStore.DefaultTimeoutSeconds;
            if (clamped > PackagingApiConfigStore.MaxTimeoutSeconds)
                clamped = PackagingApiConfigStore.MaxTimeoutSeconds;

            HttpClient client;
            if (_customHandler != null)
            {
                client = new HttpClient(_customHandler, false);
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
                client = new HttpClient(handler, true);
            }

            client.Timeout = TimeSpan.FromSeconds(clamped);
            return client;
        }

        public static string BuildPackagingPrompt(
            PackagingBrief brief,
            DielineDesignSnapshot dieline,
            PackagingGenerationMode mode,
            IList<ReferenceImageItem> refImages)
        {
            PackagingBrief b = brief ?? new PackagingBrief();
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);
            VisualStylePreset style = PackagingPresets.GetVisualStyle(b.StyleKey);
            RenderAnglePreset angle = PackagingPresets.GetRenderAngle(b.AngleKey);

            StringBuilder sb = new StringBuilder();
            if (mode == PackagingGenerationMode.FlatDielineArtwork)
            {
                sb.AppendLine("【任务目标】商业级包装刀线展开平面设计稿（Orthographic 2D Flat Packaging Dieline Artwork）。");
                sb.AppendLine("请严格按照展开包装结构绘制平铺印刷级平面主视觉稿件：纯正视图零透视畸变、无 3D 立体阴影或桌面场景、各面板内容严格对齐折痕区域、四周保留干净出血，文字清晰工整。");
            }
            else
            {
                sb.AppendLine("【任务目标】商业棚拍级 3D 成品包装效果图（Commercial 3D Retail Packaging Mockup Photography）。");
                sb.AppendLine("视角与构图：" + angle.DisplayName + " — " + angle.PromptAngleZh + "。");
                sb.AppendLine("Studio Camera Direction: " + angle.PromptAngleEn + ".");
            }

            sb.AppendLine();
            sb.AppendLine("【包装结构与尺寸】");
            if (dieline != null && dieline.HasDieline)
            {
                string boxTitle = ((dieline.BoxCode ?? "").Trim() + " " + (dieline.BoxName ?? "").Trim()).Trim();
                if (string.IsNullOrEmpty(boxTitle))
                    boxTitle = "标准包装盒";
                sb.AppendLine("- 盒型结构：" + boxTitle + (string.IsNullOrWhiteSpace(dieline.Category) ? "" : ("（" + dieline.Category + "）")));
                sb.AppendLine("- 成品尺寸：" + FormatMm(dieline.LengthMm) + " × " + FormatMm(dieline.WidthMm) + " × " + FormatMm(dieline.HeightMm) + " mm"
                    + (string.IsNullOrWhiteSpace(dieline.SizeBasisName) ? "" : ("（" + dieline.SizeBasisName + "）")));
                sb.AppendLine("- 刀线展开尺寸：" + FormatMm(dieline.FlatWidthMm) + " × " + FormatMm(dieline.FlatHeightMm) + " mm");
                if (!string.IsNullOrWhiteSpace(dieline.PaperName) || dieline.PaperThicknessMm > 0)
                {
                    sb.AppendLine("- 纸材工艺：" + (string.IsNullOrWhiteSpace(dieline.PaperName) ? "卡纸" : dieline.PaperName)
                        + "（纸厚 " + FormatMm(dieline.PaperThicknessMm) + " mm）");
                }
                if (dieline.PanelZones != null && dieline.PanelZones.Count > 0)
                {
                    List<string> zoneSummaries = new List<string>();
                    for (int i = 0; i < dieline.PanelZones.Count && i < 8; i++)
                    {
                        DielinePanelZone z = dieline.PanelZones[i];
                        if (z == null || z.WidthMm <= 0 || z.HeightMm <= 0)
                            continue;
                        string lbl = !string.IsNullOrWhiteSpace(z.Label) ? z.Label : z.Role;
                        zoneSummaries.Add(lbl + "(" + FormatMm(z.WidthMm) + "×" + FormatMm(z.HeightMm) + "mm)");
                    }
                    if (zoneSummaries.Count > 0)
                        sb.AppendLine("- 面板分区：" + string.Join("，", zoneSummaries.ToArray()));
                }
            }
            else
            {
                sb.AppendLine("- 盒型结构：标准精品消费品折叠彩盒（120 × 60 × 160 mm 比例），挺括折角与精准纸盒接缝。");
            }

            sb.AppendLine();
            sb.AppendLine("【产品信息与排版文案】");
            sb.AppendLine("- 品类定位：" + cat.DisplayName + " — " + cat.PromptKeywordsZh + " (" + cat.PromptKeywordsEn + ")");
            if (!string.IsNullOrWhiteSpace(b.BrandName))
                sb.AppendLine("- 品牌名称：" + b.BrandName.Trim());
            if (!string.IsNullOrWhiteSpace(b.ProductName))
                sb.AppendLine("- 产品名称：" + b.ProductName.Trim());
            if (!string.IsNullOrWhiteSpace(b.ModelCode))
                sb.AppendLine("- 产品型号：" + b.ModelCode.Trim());
            if (!string.IsNullOrWhiteSpace(b.Tagline))
                sb.AppendLine("- 主标语 / 副标题：" + b.Tagline.Trim());

            List<string> points = b.GetSellingPointLines();
            if (points.Count > 0)
            {
                sb.AppendLine("- 核心卖点：" + string.Join("；", points.ToArray()));
            }
            if (!string.IsNullOrWhiteSpace(b.SpecSummary))
                sb.AppendLine("- 背面/侧面参数：" + b.SpecSummary.Trim());
            if (!string.IsNullOrWhiteSpace(cat.LayoutHint))
                sb.AppendLine("- 版式建议：" + cat.LayoutHint);
            if (b.IncludeComplianceIcons)
                sb.AppendLine("- 背面底部包含规整的条形码与 CE / RoHS / 环保回收等合规标识区。");

            sb.AppendLine();
            sb.AppendLine("【视觉风格与色彩工艺】");
            sb.AppendLine("- 视觉风格：" + style.DisplayName + " — " + style.PromptStyleZh);
            sb.AppendLine("- Visual Style: " + style.PromptStyleEn + ".");
            sb.AppendLine("- 表面工艺：" + style.FinishDescription);
            string primaryHex = string.IsNullOrWhiteSpace(b.PrimaryColorHex) ? style.PrimaryColorHex : b.PrimaryColorHex.Trim();
            string accentHex = string.IsNullOrWhiteSpace(b.AccentColorHex) ? style.AccentColorHex : b.AccentColorHex.Trim();
            sb.AppendLine("- 主色调：" + primaryHex + "；点缀强调色：" + accentHex + "。");

            if (refImages != null && refImages.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【多参考图角色指令（按附件顺序严格遵循）】");
                for (int i = 0; i < refImages.Count; i++)
                {
                    ReferenceImageItem r = refImages[i];
                    if (r == null)
                        continue;
                    int idx = i + 1;
                    if (r.Role == ReferenceImageRole.ProductPhoto)
                    {
                        sb.AppendLine("- 参考图 #" + idx + "（产品实拍图 " + r.Label + "）：必须忠实还原该实拍产品的外观造型、配色、细节纹理，作为包装主视觉图精准印制在盒身正面（若为开盒视角则同时置于内托中）。");
                    }
                    else if (r.Role == ReferenceImageRole.BrandLogo)
                    {
                        sb.AppendLine("- 参考图 #" + idx + "（品牌 Logo " + r.Label + "）：原样保留该品牌标志的图形比例与字形，清晰印制于盒身正面顶部与顶盖，严禁变形或拼写错误。");
                    }
                    else if (r.Role == ReferenceImageRole.StyleReference)
                    {
                        sb.AppendLine("- 参考图 #" + idx + "（风格参考图 " + r.Label + "）：参考其色调层次、材质质感、版面构成与光影氛围，不可照搬无关产品主体。");
                    }
                    else if (r.Role == ReferenceImageRole.DielineBlueprint)
                    {
                        if (mode == PackagingGenerationMode.FlatDielineArtwork)
                        {
                            sb.AppendLine("- 参考图 #" + idx + "（刀线结构蓝图 " + r.Label + "）：严格参照该展开刀线的长宽高比例与面板折痕布局填排画面图形与文案，使画面可直接套印于刀线内。");
                        }
                        else
                        {
                            sb.AppendLine("- 参考图 #" + idx + "（刀线结构蓝图 " + r.Label + "）：严格按照该刀线折叠成型后的盒型结构、开盖方式与长宽高比例渲染真实 3D 纸盒，切勿将红蓝工程刀线印在成品表面。");
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(b.CustomPrompt))
            {
                sb.AppendLine();
                sb.AppendLine("【设计师补充指令】");
                sb.AppendLine(b.CustomPrompt.Trim());
            }

            sb.AppendLine();
            sb.Append("High-resolution commercial packaging artwork, crisp print typography, clean studio lighting, no watermarks, no gibberish artifacts.");
            return sb.ToString();
        }

        public async Task<ConnectionTestResult> TestConnectionAsync(
            PackagingApiConfigStore config,
            SettingsStore hostSettings,
            CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            ConnectionTestResult res = new ConnectionTestResult();

            if (config == null)
            {
                res.Message = "API 配置为空。";
                return res;
            }

            SettingsValidationResult validation = config.Validate(hostSettings, true);
            if (!validation.IsValid)
            {
                res.Message = validation.FirstError;
                res.ElapsedMs = sw.ElapsedMilliseconds;
                return res;
            }

            string keySource;
            string apiKey = config.ResolveEffectiveApiKey(hostSettings, out keySource);
            if (!ValidateApiKeyChars(apiKey))
            {
                res.Message = "API 密钥包含空格、换行或非法字符，请重新粘贴。";
                res.ElapsedMs = sw.ElapsedMilliseconds;
                return res;
            }

            string baseUrl = NormalizeBaseUrl(config.BaseUrl, config.Protocol);
            string model = (config.Model ?? "").Trim();

            try
            {
                using (HttpClient client = CreateHttpClient(Math.Min(config.TimeoutSeconds, 30)))
                {
                    if (config.Protocol == ImageApiProtocol.GeminiNative)
                    {
                        string modelUrl = BuildGeminiModelInfoUrl(baseUrl, model);
                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, modelUrl))
                        {
                            req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                            using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                            {
                                string body = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                                res.HttpStatusCode = (int)resp.StatusCode;
                                res.ElapsedMs = sw.ElapsedMilliseconds;

                                if (resp.IsSuccessStatusCode)
                                {
                                    res.Success = true;
                                    res.Message = "连接成功 · Gemini 模型 " + model + " 可用（" + keySource + "，耗时 " + res.ElapsedMs + " ms）";
                                    res.Detail = ExtractConciseDetail(body, apiKey);
                                    return res;
                                }

                                if (resp.StatusCode == HttpStatusCode.NotFound)
                                {
                                    // Probe model list to distinguish valid key + model name typo from bad endpoint
                                    string listUrl = BuildGeminiModelsListUrl(baseUrl);
                                    using (HttpRequestMessage listReq = new HttpRequestMessage(HttpMethod.Get, listUrl))
                                    {
                                        listReq.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                                        using (HttpResponseMessage listResp = await client.SendAsync(listReq, ct).ConfigureAwait(false))
                                        {
                                            res.ElapsedMs = sw.ElapsedMilliseconds;
                                            if (listResp.IsSuccessStatusCode)
                                            {
                                                res.Success = false;
                                                res.HttpStatusCode = 404;
                                                res.Message = "密钥认证通过，但未找到模型 \"" + model + "\"，请检查模型名称拼写。";
                                                return res;
                                            }
                                        }
                                    }
                                }

                                res.Success = false;
                                res.Message = FormatFriendlyHttpError("Gemini", resp.StatusCode, body, apiKey);
                                res.Detail = ExtractConciseDetail(body, apiKey);
                                return res;
                            }
                        }
                    }

                    if (config.Protocol == ImageApiProtocol.DashScopeWanx)
                    {
                        string modelsUrl = BuildDashScopeTestUrl(baseUrl);
                        using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, modelsUrl))
                        {
                            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                            using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                            {
                                string body = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                                res.HttpStatusCode = (int)resp.StatusCode;
                                res.ElapsedMs = sw.ElapsedMilliseconds;

                                if (resp.IsSuccessStatusCode)
                                {
                                    res.Success = true;
                                    res.Message = "连接成功 · 通义万相服务认证通过（" + keySource + "，耗时 " + res.ElapsedMs + " ms）";
                                    res.Detail = ExtractConciseDetail(body, apiKey);
                                    return res;
                                }
                                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                                {
                                    res.Success = false;
                                    res.Message = FormatFriendlyHttpError("阿里百炼 / 通义万相", resp.StatusCode, body, apiKey);
                                    res.Detail = ExtractConciseDetail(body, apiKey);
                                    return res;
                                }

                                // Fallback lightweight check on DashScope tasks endpoint (401/403 = bad key, 200/400/404 with DashScope JSON = reachable)
                                string pingUrl = BuildDashScopeBaseRoot(baseUrl) + "/api/v1/tasks/connectivity-check";
                                using (HttpRequestMessage pingReq = new HttpRequestMessage(HttpMethod.Get, pingUrl))
                                {
                                    pingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                                    using (HttpResponseMessage pingResp = await client.SendAsync(pingReq, ct).ConfigureAwait(false))
                                    {
                                        string pingBody = await ReadBodySafeAsync(pingResp).ConfigureAwait(false);
                                        res.HttpStatusCode = (int)pingResp.StatusCode;
                                        res.ElapsedMs = sw.ElapsedMilliseconds;
                                        if (pingResp.StatusCode == HttpStatusCode.Unauthorized || pingResp.StatusCode == HttpStatusCode.Forbidden)
                                        {
                                            res.Success = false;
                                            res.Message = FormatFriendlyHttpError("阿里百炼 / 通义万相", pingResp.StatusCode, pingBody, apiKey);
                                            res.Detail = ExtractConciseDetail(pingBody, apiKey);
                                            return res;
                                        }
                                        if (pingResp.IsSuccessStatusCode || pingResp.StatusCode == HttpStatusCode.BadRequest || pingResp.StatusCode == HttpStatusCode.NotFound)
                                        {
                                            res.Success = true;
                                            res.Message = "连接成功 · 通义万相接口可达且鉴权已通过（" + keySource + "，耗时 " + res.ElapsedMs + " ms）";
                                            res.Detail = ExtractConciseDetail(pingBody, apiKey);
                                            return res;
                                        }
                                        res.Success = false;
                                        res.Message = FormatFriendlyHttpError("阿里百炼 / 通义万相", pingResp.StatusCode, pingBody, apiKey);
                                        return res;
                                    }
                                }
                            }
                        }
                    }

                    // OpenAiCompat, OpenAiChatImage, DoubaoSeedream -> GET {base}/models
                    string listModelsUrl = baseUrl + "/models";
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, listModelsUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            string body = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                            res.HttpStatusCode = (int)resp.StatusCode;
                            res.ElapsedMs = sw.ElapsedMilliseconds;

                            if (resp.IsSuccessStatusCode)
                            {
                                bool modelMatched = ContainsModelId(body, model);
                                res.Success = true;
                                res.Message = modelMatched
                                    ? ("连接成功 · 已确认模型 " + model + " 可用（" + keySource + "，耗时 " + res.ElapsedMs + " ms）")
                                    : ("连接成功 · 服务鉴权通过（" + keySource + "，模型列表未显式包含 " + model + "，仍可直接测试生图，耗时 " + res.ElapsedMs + " ms）");
                                res.Detail = ExtractConciseDetail(body, apiKey);
                                return res;
                            }

                            string providerLabel = config.Protocol == ImageApiProtocol.DoubaoSeedream ? "火山方舟 · 豆包" : "OpenAI 兼容接口";
                            if (resp.StatusCode == HttpStatusCode.NotFound || resp.StatusCode == HttpStatusCode.MethodNotAllowed)
                            {
                                res.Success = false;
                                res.Message = providerLabel + " 服务可达，但未开放 /models 查询端点（HTTP " + (int)resp.StatusCode + "）。请确认 Base URL 路径正确（通常以 /v1 或 /api/v3 结尾）。";
                                res.Detail = ExtractConciseDetail(body, apiKey);
                                return res;
                            }

                            res.Success = false;
                            res.Message = FormatFriendlyHttpError(providerLabel, resp.StatusCode, body, apiKey);
                            res.Detail = ExtractConciseDetail(body, apiKey);
                            return res;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.Message = ct.IsCancellationRequested ? "已取消连接测试。" : "连接超时，请检查网络、代理或 Base URL。";
                return res;
            }
            catch (Exception ex)
            {
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.Message = "连接失败：" + RedactSecrets(FlattenExceptionMessage(ex), apiKey);
                return res;
            }
        }

        public async Task<ImageGenerationResponse> GenerateAsync(
            PackagingApiConfigStore config,
            SettingsStore hostSettings,
            ImageGenerationRequest request,
            Action<string> progress,
            CancellationToken ct)
        {
            Stopwatch sw = Stopwatch.StartNew();
            if (config == null)
                return ImageGenerationResponse.Fail("缺少生图 API 配置。", "", "", "", 0);
            if (request == null)
                return ImageGenerationResponse.Fail("生图请求参数不能为空。", "", config.ProviderPreset, config.Model, 0);

            SettingsValidationResult validation = config.Validate(hostSettings, true);
            if (!validation.IsValid)
                return ImageGenerationResponse.Fail(validation.FirstError, "", config.ProviderPreset, config.Model, sw.ElapsedMilliseconds);

            string keySource;
            string apiKey = config.ResolveEffectiveApiKey(hostSettings, out keySource);
            if (!ValidateApiKeyChars(apiKey))
                return ImageGenerationResponse.Fail("API 密钥包含空格、换行或非法字符，请重新检查。", "", config.ProviderPreset, config.Model, sw.ElapsedMilliseconds);

            PackagingBrief brief = request.Brief ?? new PackagingBrief();
            string providerDisplay = PackagingApiConfigStore.GetPreset(config.ProviderPreset).DisplayName;
            string model = (config.Model ?? "").Trim();
            string baseUrl = NormalizeBaseUrl(config.BaseUrl, config.Protocol);

            List<ReferenceImageItem> effectiveRefItems = CollectEffectiveRefItems(request);
            List<LoadedRefImage> loadedRefs = LoadRefImagesForTransport(effectiveRefItems, 1536);

            string promptUsed = !string.IsNullOrWhiteSpace(request.PromptOverride)
                ? request.PromptOverride.Trim()
                : BuildPackagingPrompt(brief, request.Dieline, request.Mode, effectiveRefItems);

            double flatW = (request.Dieline != null && request.Dieline.HasDieline) ? request.Dieline.FlatWidthMm : 0;
            double flatH = (request.Dieline != null && request.Dieline.HasDieline) ? request.Dieline.FlatHeightMm : 0;
            string size = PackagingPresets.ResolveSizeForAspectRatio(
                !string.IsNullOrWhiteSpace(request.AspectRatio) ? request.AspectRatio : brief.AspectRatio,
                !string.IsNullOrWhiteSpace(request.OutputSize) ? request.OutputSize : brief.OutputSize,
                flatW,
                flatH);

            int variantCount = request.VariantCount > 0 ? request.VariantCount : brief.GetClampedVariantCount();
            if (variantCount < 1) variantCount = 1;
            if (variantCount > 4) variantCount = 4;

            ReportProgress(progress, "正在连接 " + providerDisplay + "（" + model + "）…");

            try
            {
                using (HttpClient client = CreateHttpClient(config.TimeoutSeconds))
                {
                    ImageGenerationResponse response;
                    switch (config.Protocol)
                    {
                        case ImageApiProtocol.GeminiNative:
                            response = await ExecuteGeminiNativeAsync(client, baseUrl, model, apiKey, promptUsed, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        case ImageApiProtocol.DoubaoSeedream:
                            response = await ExecuteDoubaoSeedreamAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        case ImageApiProtocol.DashScopeWanx:
                            response = await ExecuteDashScopeWanxAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        case ImageApiProtocol.OpenAiChatImage:
                            response = await ExecuteOpenAiChatImageAsync(client, baseUrl, model, apiKey, promptUsed, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                        default:
                            response = await ExecuteOpenAiCompatAsync(client, baseUrl, model, apiKey, promptUsed, size, loadedRefs, variantCount, progress, ct).ConfigureAwait(false);
                            break;
                    }

                    response.PromptUsed = promptUsed;
                    response.ProviderName = providerDisplay;
                    response.ModelName = model;
                    response.ElapsedMs = sw.ElapsedMilliseconds;
                    if (response.Images != null)
                    {
                        for (int i = 0; i < response.Images.Count; i++)
                            PopulateImageDimensions(response.Images[i]);
                    }
                    return response;
                }
            }
            catch (OperationCanceledException)
            {
                string msg = ct.IsCancellationRequested ? "已取消本次包装效果图生成。" : "生图请求超时，可适当调大超时或稍后重试。";
                return ImageGenerationResponse.Fail(msg, promptUsed, providerDisplay, model, sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                string msg = "生图请求失败：" + RedactSecrets(FlattenExceptionMessage(ex), apiKey);
                return ImageGenerationResponse.Fail(msg, promptUsed, providerDisplay, model, sw.ElapsedMilliseconds);
            }
        }

        // ==================== Protocol 1: GeminiNative ====================

        private async Task<ImageGenerationResponse> ExecuteGeminiNativeAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            string endpoint = BuildGeminiGenerateUrl(baseUrl, model);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            List<string> notes = new List<string>();

            for (int v = 0; v < variantCount; v++)
            {
                ct.ThrowIfCancellationRequested();
                ReportProgress(progress, variantCount > 1
                    ? ("Gemini 正在生成第 " + (v + 1) + "/" + variantCount + " 张包装图…")
                    : "Gemini 正在结合参考图生成包装效果图…");

                List<object> parts = new List<object>();
                parts.Add(new Dictionary<string, object> { { "text", prompt } });
                for (int i = 0; i < refs.Count; i++)
                {
                    LoadedRefImage rf = refs[i];
                    Dictionary<string, object> inlineData = new Dictionary<string, object>();
                    inlineData["mimeType"] = rf.MimeType;
                    inlineData["data"] = Convert.ToBase64String(rf.Bytes);
                    parts.Add(new Dictionary<string, object> { { "inlineData", inlineData } });
                }

                Dictionary<string, object> contentObj = new Dictionary<string, object>();
                contentObj["role"] = "user";
                contentObj["parts"] = parts;

                Dictionary<string, object> genCfg = new Dictionary<string, object>();
                genCfg["responseModalities"] = new string[] { "TEXT", "IMAGE" };

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["contents"] = new object[] { contentObj };
                payload["generationConfig"] = genCfg;

                string jsonBody = serializer.Serialize(payload);

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("Gemini", resp.StatusCode, respBody, apiKey);
                            return result;
                        }

                        int beforeCount = result.Images.Count;
                        ParseGeminiResponse(serializer, respBody, result.Images, notes);
                        if (result.Images.Count == beforeCount)
                        {
                            string blockReason = ExtractGeminiBlockReason(serializer, respBody);
                            string noteText = notes.Count > 0 ? ("（模型回复：" + Truncate(notes[notes.Count - 1], 180) + "）") : "";
                            result.Success = false;
                            result.ErrorMessage = string.IsNullOrEmpty(blockReason)
                                ? ("Gemini 返回成功但未包含图片数据，请确认当前模型支持生图（如 gemini-2.5-flash-image）" + noteText)
                                : ("Gemini 未返回图片（拦截原因：" + blockReason + "）");
                            return result;
                        }
                    }
                }
            }

            result.Success = result.Images.Count > 0;
            result.AssistantNote = string.Join("\n", notes.ToArray());
            return result;
        }

        private static void ParseGeminiResponse(
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            List<string> outNotes)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null)
                return;

            ArrayList candidates = GetArray(root, "candidates");
            if (candidates == null)
                return;

            for (int c = 0; c < candidates.Count; c++)
            {
                Dictionary<string, object> cand = candidates[c] as Dictionary<string, object>;
                if (cand == null) continue;
                Dictionary<string, object> content = GetDict(cand, "content");
                if (content == null) continue;
                ArrayList parts = GetArray(content, "parts");
                if (parts == null) continue;

                for (int p = 0; p < parts.Count; p++)
                {
                    Dictionary<string, object> part = parts[p] as Dictionary<string, object>;
                    if (part == null) continue;

                    string text = GetString(part, "text");
                    if (!string.IsNullOrWhiteSpace(text))
                        outNotes.Add(text.Trim());

                    Dictionary<string, object> inline = GetDict(part, "inlineData") ?? GetDict(part, "inline_data");
                    if (inline != null)
                    {
                        string dataB64 = GetString(inline, "data");
                        string mime = GetString(inline, "mimeType");
                        if (string.IsNullOrWhiteSpace(mime))
                            mime = GetString(inline, "mime_type");
                        byte[] imgBytes = TryDecodeBase64(dataB64);
                        if (imgBytes != null && imgBytes.Length > 0)
                        {
                            outImages.Add(new GeneratedImagePayload
                            {
                                Bytes = imgBytes,
                                MimeType = string.IsNullOrWhiteSpace(mime) ? "image/png" : mime.Trim()
                            });
                        }
                    }
                }
            }
        }

        private static string ExtractGeminiBlockReason(JavaScriptSerializer serializer, string respBody)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null) return "";
            Dictionary<string, object> pf = GetDict(root, "promptFeedback");
            if (pf != null)
            {
                string r = GetString(pf, "blockReason");
                if (!string.IsNullOrWhiteSpace(r))
                    return r;
            }
            ArrayList candidates = GetArray(root, "candidates");
            if (candidates != null && candidates.Count > 0)
            {
                Dictionary<string, object> c0 = candidates[0] as Dictionary<string, object>;
                if (c0 != null)
                {
                    string fr = GetString(c0, "finishReason");
                    if (!string.IsNullOrWhiteSpace(fr) && !string.Equals(fr, "STOP", StringComparison.OrdinalIgnoreCase))
                        return fr;
                }
            }
            return "";
        }

        // ==================== Protocol 2: OpenAiCompat & OpenAiChatImage ====================

        private async Task<ImageGenerationResponse> ExecuteOpenAiCompatAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            string size,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            bool isGptImage = model.StartsWith("gpt-image", StringComparison.OrdinalIgnoreCase);

            if (refs != null && refs.Count > 0)
            {
                string editUrl = baseUrl + "/images/edits";
                ReportProgress(progress, "正在上传 " + refs.Count + " 张参考图至 /images/edits 生成包装图…");

                using (MultipartFormDataContent form = new MultipartFormDataContent())
                {
                    form.Add(new StringContent(model, Encoding.UTF8), "model");
                    form.Add(new StringContent(prompt, Encoding.UTF8), "prompt");
                    if (!string.IsNullOrWhiteSpace(size))
                        form.Add(new StringContent(size, Encoding.UTF8), "size");
                    form.Add(new StringContent(variantCount.ToString(CultureInfo.InvariantCulture), Encoding.UTF8), "n");
                    if (!isGptImage)
                        form.Add(new StringContent("b64_json", Encoding.UTF8), "response_format");

                    string fieldName = refs.Count > 1 ? "image[]" : "image";
                    for (int i = 0; i < refs.Count; i++)
                    {
                        LoadedRefImage rf = refs[i];
                        ByteArrayContent imgContent = new ByteArrayContent(rf.Bytes);
                        imgContent.Headers.ContentType = new MediaTypeHeaderValue(rf.MimeType);
                        form.Add(imgContent, fieldName, rf.FileName);
                    }

                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, editUrl))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                        req.Content = form;

                        using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                        {
                            string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                            if (resp.IsSuccessStatusCode)
                            {
                                await ParseOpenAiImageDataArrayAsync(client, serializer, respBody, result.Images, ct).ConfigureAwait(false);
                                if (result.Images.Count > 0)
                                {
                                    result.Success = true;
                                    return result;
                                }
                            }

                            if (ShouldFallbackToChatImage(resp.StatusCode, respBody))
                            {
                                ReportProgress(progress, "当前中转端点不支持 /images/edits，自动切换 /chat/completions 生图模式…");
                                return await ExecuteOpenAiChatImageAsync(client, baseUrl, model, apiKey, prompt, refs, variantCount, progress, ct).ConfigureAwait(false);
                            }

                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("OpenAI 兼容接口 (/images/edits)", resp.StatusCode, respBody, apiKey);
                            return result;
                        }
                    }
                }
            }
            else
            {
                string genUrl = baseUrl + "/images/generations";
                ReportProgress(progress, "正在调用 /images/generations 生成包装图…");

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = model;
                payload["prompt"] = prompt;
                if (!string.IsNullOrWhiteSpace(size))
                    payload["size"] = size;
                payload["n"] = variantCount;
                if (!isGptImage)
                    payload["response_format"] = "b64_json";

                string jsonBody = serializer.Serialize(payload);
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, genUrl))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                        if (resp.IsSuccessStatusCode)
                        {
                            await ParseOpenAiImageDataArrayAsync(client, serializer, respBody, result.Images, ct).ConfigureAwait(false);
                            if (result.Images.Count > 0)
                            {
                                result.Success = true;
                                return result;
                            }
                            result.Success = false;
                            result.ErrorMessage = "接口返回成功但未解析到图片（既无 b64_json 也无有效 url）。";
                            return result;
                        }

                        if (ShouldFallbackToChatImage(resp.StatusCode, respBody))
                        {
                            ReportProgress(progress, "当前中转端点不支持 /images/generations，自动切换 /chat/completions 生图模式…");
                            return await ExecuteOpenAiChatImageAsync(client, baseUrl, model, apiKey, prompt, refs, variantCount, progress, ct).ConfigureAwait(false);
                        }

                        result.Success = false;
                        result.ErrorMessage = FormatFriendlyHttpError("OpenAI 兼容接口 (/images/generations)", resp.StatusCode, respBody, apiKey);
                        return result;
                    }
                }
            }
        }

        private async Task<ImageGenerationResponse> ExecuteOpenAiChatImageAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            string chatUrl = baseUrl + "/chat/completions";
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            List<string> notes = new List<string>();

            for (int v = 0; v < variantCount; v++)
            {
                ct.ThrowIfCancellationRequested();
                ReportProgress(progress, variantCount > 1
                    ? ("正在通过 Chat 生图通道生成第 " + (v + 1) + "/" + variantCount + " 张…")
                    : "正在通过 Chat 生图通道生成包装效果图…");

                List<object> contentParts = new List<object>();
                contentParts.Add(new Dictionary<string, object>
                {
                    { "type", "text" },
                    { "text", prompt }
                });

                if (refs != null)
                {
                    for (int i = 0; i < refs.Count; i++)
                    {
                        LoadedRefImage rf = refs[i];
                        string dataUri = "data:" + rf.MimeType + ";base64," + Convert.ToBase64String(rf.Bytes);
                        contentParts.Add(new Dictionary<string, object>
                        {
                            { "type", "image_url" },
                            { "image_url", new Dictionary<string, object> { { "url", dataUri } } }
                        });
                    }
                }

                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["role"] = "user";
                msg["content"] = contentParts;

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = model;
                payload["messages"] = new object[] { msg };
                payload["modalities"] = new string[] { "image", "text" };

                string jsonBody = serializer.Serialize(payload);
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, chatUrl))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("OpenAI Chat 生图接口", resp.StatusCode, respBody, apiKey);
                            return result;
                        }

                        int before = result.Images.Count;
                        await ParseOpenAiChatImageResponseAsync(client, serializer, respBody, result.Images, notes, ct).ConfigureAwait(false);
                        if (result.Images.Count == before)
                        {
                            result.Success = false;
                            result.ErrorMessage = "Chat 生图接口返回成功，但未在回复中提取到图片（可能所选模型仅支持纯文本对话）。";
                            result.AssistantNote = string.Join("\n", notes.ToArray());
                            return result;
                        }
                    }
                }
            }

            result.Success = result.Images.Count > 0;
            result.AssistantNote = string.Join("\n", notes.ToArray());
            return result;
        }

        private static bool ShouldFallbackToChatImage(HttpStatusCode status, string body)
        {
            if (status == HttpStatusCode.NotFound || status == HttpStatusCode.MethodNotAllowed || status == HttpStatusCode.NotImplemented)
                return true;
            if (status == HttpStatusCode.BadRequest && !string.IsNullOrEmpty(body))
            {
                string low = body.ToLowerInvariant();
                if (low.Contains("chat/completions")
                    || low.Contains("unrecognized request url")
                    || low.Contains("does not support image edit")
                    || low.Contains("not supported"))
                {
                    return true;
                }
            }
            return false;
        }

        private async Task ParseOpenAiImageDataArrayAsync(
            HttpClient client,
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            CancellationToken ct)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null)
                return;

            ArrayList dataArr = GetArray(root, "data");
            if (dataArr == null)
                return;

            for (int i = 0; i < dataArr.Count; i++)
            {
                Dictionary<string, object> item = dataArr[i] as Dictionary<string, object>;
                if (item == null) continue;

                string revised = GetString(item, "revised_prompt");
                string b64 = GetString(item, "b64_json");
                if (!string.IsNullOrWhiteSpace(b64))
                {
                    string mime = "image/png";
                    byte[] bytes = DecodeBase64OrDataUri(b64, ref mime);
                    if (bytes != null && bytes.Length > 0)
                    {
                        outImages.Add(new GeneratedImagePayload
                        {
                            Bytes = bytes,
                            MimeType = mime,
                            RevisedPrompt = revised
                        });
                        continue;
                    }
                }

                string url = GetString(item, "url");
                if (!string.IsNullOrWhiteSpace(url))
                {
                    GeneratedImagePayload downloaded = await DownloadImageUrlAsync(client, url, ct).ConfigureAwait(false);
                    if (downloaded != null)
                    {
                        downloaded.RevisedPrompt = revised;
                        outImages.Add(downloaded);
                    }
                }
            }
        }

        private async Task ParseOpenAiChatImageResponseAsync(
            HttpClient client,
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            List<string> outNotes,
            CancellationToken ct)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null) return;
            ArrayList choices = GetArray(root, "choices");
            if (choices == null) return;

            for (int i = 0; i < choices.Count; i++)
            {
                Dictionary<string, object> choice = choices[i] as Dictionary<string, object>;
                if (choice == null) continue;
                Dictionary<string, object> msg = GetDict(choice, "message");
                if (msg == null) continue;

                // Pattern A: message.images[] (OpenRouter / Gemini-via-OpenAI)
                ArrayList msgImages = GetArray(msg, "images");
                if (msgImages != null)
                {
                    for (int j = 0; j < msgImages.Count; j++)
                    {
                        Dictionary<string, object> imgObj = msgImages[j] as Dictionary<string, object>;
                        if (imgObj == null) continue;
                        string urlVal = "";
                        Dictionary<string, object> iu = GetDict(imgObj, "image_url");
                        if (iu != null) urlVal = GetString(iu, "url");
                        if (string.IsNullOrWhiteSpace(urlVal)) urlVal = GetString(imgObj, "url");
                        if (string.IsNullOrWhiteSpace(urlVal)) urlVal = GetString(imgObj, "b64_json");
                        await TryAddImageFromStringAsync(client, urlVal, outImages, ct).ConfigureAwait(false);
                    }
                }

                // Pattern B: message.content as array of blocks
                object contentObj;
                if (msg.TryGetValue("content", out contentObj) && contentObj != null)
                {
                    ArrayList blocks = contentObj as ArrayList;
                    if (blocks != null)
                    {
                        for (int b = 0; b < blocks.Count; b++)
                        {
                            Dictionary<string, object> blk = blocks[b] as Dictionary<string, object>;
                            if (blk == null) continue;
                            string text = GetString(blk, "text");
                            if (!string.IsNullOrWhiteSpace(text))
                                outNotes.Add(text.Trim());

                            Dictionary<string, object> iu = GetDict(blk, "image_url");
                            if (iu != null)
                                await TryAddImageFromStringAsync(client, GetString(iu, "url"), outImages, ct).ConfigureAwait(false);

                            string b64 = GetString(blk, "b64_json");
                            if (!string.IsNullOrWhiteSpace(b64))
                                await TryAddImageFromStringAsync(client, b64, outImages, ct).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        string textContent = Convert.ToString(contentObj, CultureInfo.InvariantCulture) ?? "";
                        if (!string.IsNullOrWhiteSpace(textContent))
                        {
                            // Extract embedded data URIs
                            MatchCollection dataMatches = Regex.Matches(textContent, @"data:image/([a-zA-Z0-9+.-]+);base64,([A-Za-z0-9+/=\r\n]+)");
                            for (int m = 0; m < dataMatches.Count; m++)
                            {
                                string mime = "image/" + dataMatches[m].Groups[1].Value;
                                string rawB64 = dataMatches[m].Groups[2].Value.Replace("\r", "").Replace("\n", "");
                                byte[] bytes = TryDecodeBase64(rawB64);
                                if (bytes != null && bytes.Length > 0)
                                    outImages.Add(new GeneratedImagePayload { Bytes = bytes, MimeType = mime });
                            }

                            // Extract markdown image URLs ![alt](https://...)
                            MatchCollection mdMatches = Regex.Matches(textContent, @"!\[[^\]]*\]\((https?://[^)\s]+)\)");
                            for (int m = 0; m < mdMatches.Count; m++)
                            {
                                string imgUrl = mdMatches[m].Groups[1].Value;
                                GeneratedImagePayload dl = await DownloadImageUrlAsync(client, imgUrl, ct).ConfigureAwait(false);
                                if (dl != null)
                                    outImages.Add(dl);
                            }

                            string cleanNote = Regex.Replace(textContent, @"data:image/[a-zA-Z0-9+.-]+;base64,[A-Za-z0-9+/=\r\n]+", "[已返回图片]");
                            if (!string.IsNullOrWhiteSpace(cleanNote))
                                outNotes.Add(Truncate(cleanNote.Trim(), 300));
                        }
                    }
                }
            }
        }

        // ==================== Protocol 3: DoubaoSeedream (Volcengine Ark) ====================

        private async Task<ImageGenerationResponse> ExecuteDoubaoSeedreamAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            string size,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            string endpoint = baseUrl + "/images/generations";
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            List<string> refDataUris = new List<string>();
            if (refs != null)
            {
                for (int i = 0; i < refs.Count; i++)
                {
                    refDataUris.Add("data:" + refs[i].MimeType + ";base64," + Convert.ToBase64String(refs[i].Bytes));
                }
            }

            string seedreamSize = MapSeedreamSize(size);

            for (int v = 0; v < variantCount; v++)
            {
                ct.ThrowIfCancellationRequested();
                ReportProgress(progress, variantCount > 1
                    ? ("豆包 Seedream 正在生成第 " + (v + 1) + "/" + variantCount + " 张包装图…")
                    : "豆包 Seedream 正在生成包装效果图…");

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = model;
                payload["prompt"] = prompt;
                payload["size"] = seedreamSize;
                payload["response_format"] = "b64_json";
                payload["watermark"] = false;

                if (refDataUris.Count == 1)
                    payload["image"] = refDataUris[0];
                else if (refDataUris.Count > 1)
                    payload["image"] = refDataUris.ToArray();

                string jsonBody = serializer.Serialize(payload);
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("火山方舟 · 豆包 Seedream", resp.StatusCode, respBody, apiKey);
                            return result;
                        }

                        int before = result.Images.Count;
                        await ParseOpenAiImageDataArrayAsync(client, serializer, respBody, result.Images, ct).ConfigureAwait(false);
                        if (result.Images.Count == before)
                        {
                            result.Success = false;
                            result.ErrorMessage = "豆包 Seedream 返回成功，但响应中未包含图片数据。";
                            return result;
                        }
                        if (result.Images.Count >= variantCount)
                            break;
                    }
                }
            }

            result.Success = result.Images.Count > 0;
            return result;
        }

        private static string MapSeedreamSize(string size)
        {
            string s = (size ?? "").Trim().ToLowerInvariant();
            if (s.IndexOf('x') > 0)
                return s;
            return "2048x2048";
        }

        // ==================== Protocol 4: DashScopeWanx (Alibaba Cloud) ====================

        private async Task<ImageGenerationResponse> ExecuteDashScopeWanxAsync(
            HttpClient client,
            string baseUrl,
            string model,
            string apiKey,
            string prompt,
            string size,
            List<LoadedRefImage> refs,
            int variantCount,
            Action<string> progress,
            CancellationToken ct)
        {
            ImageGenerationResponse result = new ImageGenerationResponse();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;

            string root = BuildDashScopeBaseRoot(baseUrl);
            string wanxSize = (size ?? "1024x1024").Replace('x', '*').Replace('X', '*');
            bool useMultimodal = (refs != null && refs.Count > 0)
                || model.StartsWith("wan2.6", StringComparison.OrdinalIgnoreCase)
                || model.IndexOf("multimodal", StringComparison.OrdinalIgnoreCase) >= 0
                || model.IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0;

            string submitUrl = useMultimodal
                ? (root + "/api/v1/services/aigc/multimodal-generation/generation")
                : (root + "/api/v1/services/aigc/text2image/image-synthesis");

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = model;

            if (useMultimodal)
            {
                List<object> content = new List<object>();
                content.Add(new Dictionary<string, object> { { "text", prompt } });
                if (refs != null)
                {
                    for (int i = 0; i < refs.Count; i++)
                    {
                        string uri = "data:" + refs[i].MimeType + ";base64," + Convert.ToBase64String(refs[i].Bytes);
                        content.Add(new Dictionary<string, object> { { "image", uri } });
                    }
                }
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["role"] = "user";
                msg["content"] = content;

                payload["input"] = new Dictionary<string, object>
                {
                    { "messages", new object[] { msg } }
                };
                payload["parameters"] = new Dictionary<string, object>
                {
                    { "size", wanxSize },
                    { "n", variantCount },
                    { "watermark", false }
                };
            }
            else
            {
                payload["input"] = new Dictionary<string, object>
                {
                    { "prompt", prompt }
                };
                payload["parameters"] = new Dictionary<string, object>
                {
                    { "size", wanxSize },
                    { "n", variantCount },
                    { "watermark", false }
                };
            }

            ReportProgress(progress, "正在向阿里百炼 · 通义万相提交生图任务…");

            string jsonBody = serializer.Serialize(payload);
            string taskId = "";

            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, submitUrl))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                req.Headers.TryAddWithoutValidation("X-DashScope-Async", "enable");
                req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string respBody = await ReadBodySafeAsync(resp).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        result.Success = false;
                        result.ErrorMessage = FormatFriendlyHttpError("阿里百炼 · 通义万相", resp.StatusCode, respBody, apiKey);
                        return result;
                    }

                    // Check if provider returned images synchronously right away
                    await ParseDashScopeOutputImagesAsync(client, serializer, respBody, result.Images, ct).ConfigureAwait(false);
                    if (result.Images.Count > 0)
                    {
                        result.Success = true;
                        return result;
                    }

                    Dictionary<string, object> rootObj = DeserializeDict(serializer, respBody);
                    Dictionary<string, object> outputObj = rootObj != null ? GetDict(rootObj, "output") : null;
                    taskId = outputObj != null ? GetString(outputObj, "task_id") : "";
                    if (string.IsNullOrWhiteSpace(taskId))
                    {
                        string errMsg = ExtractProviderErrorMessage(respBody);
                        result.Success = false;
                        result.ErrorMessage = string.IsNullOrEmpty(errMsg)
                            ? "通义万相未返回任务 ID 或图片结果。"
                            : ("通义万相返回错误：" + RedactSecrets(errMsg, apiKey));
                        return result;
                    }
                }
            }

            // Poll async task status until SUCCEEDED or FAILED
            string taskUrl = root + "/api/v1/tasks/" + Uri.EscapeDataString(taskId);
            int pollAttempt = 0;
            Stopwatch pollSw = Stopwatch.StartNew();
            int maxPollMs = 240000;

            while (pollSw.ElapsedMilliseconds < maxPollMs)
            {
                ct.ThrowIfCancellationRequested();
                int delayMs = pollAttempt == 0 ? 300 : (pollAttempt < 4 ? 600 : 1500);
                pollAttempt++;
                await Task.Delay(delayMs, ct).ConfigureAwait(false);

                using (HttpRequestMessage pollReq = new HttpRequestMessage(HttpMethod.Get, taskUrl))
                {
                    pollReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    using (HttpResponseMessage pollResp = await client.SendAsync(pollReq, ct).ConfigureAwait(false))
                    {
                        string pollBody = await ReadBodySafeAsync(pollResp).ConfigureAwait(false);
                        if (!pollResp.IsSuccessStatusCode)
                        {
                            result.Success = false;
                            result.ErrorMessage = FormatFriendlyHttpError("通义万相任务轮询", pollResp.StatusCode, pollBody, apiKey);
                            return result;
                        }

                        Dictionary<string, object> rootObj = DeserializeDict(serializer, pollBody);
                        Dictionary<string, object> outputObj = rootObj != null ? GetDict(rootObj, "output") : null;
                        string status = outputObj != null ? GetString(outputObj, "task_status") : "";

                        if (string.Equals(status, "SUCCEEDED", StringComparison.OrdinalIgnoreCase))
                        {
                            ReportProgress(progress, "通义万相生成完成，正在下载成图…");
                            await ParseDashScopeOutputImagesAsync(client, serializer, pollBody, result.Images, ct).ConfigureAwait(false);
                            if (result.Images.Count > 0)
                            {
                                result.Success = true;
                                return result;
                            }
                            result.Success = false;
                            result.ErrorMessage = "通义万相任务已完成，但未能提取到有效图片地址或数据。";
                            return result;
                        }

                        if (string.Equals(status, "FAILED", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(status, "CANCELED", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(status, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
                        {
                            string failMsg = outputObj != null ? GetString(outputObj, "message") : "";
                            if (string.IsNullOrWhiteSpace(failMsg))
                                failMsg = ExtractProviderErrorMessage(pollBody);
                            result.Success = false;
                            result.ErrorMessage = "通义万相任务失败（" + status + "）：" + (string.IsNullOrWhiteSpace(failMsg) ? "请检查模型权限或提示词合规性。" : RedactSecrets(failMsg, apiKey));
                            return result;
                        }

                        ReportProgress(progress, "通义万相生图任务处理中（" + (string.IsNullOrWhiteSpace(status) ? "RUNNING" : status) + "）…");
                    }
                }
            }

            result.Success = false;
            result.ErrorMessage = "通义万相异步生图轮询超时，请稍后重试。";
            return result;
        }

        private async Task ParseDashScopeOutputImagesAsync(
            HttpClient client,
            JavaScriptSerializer serializer,
            string respBody,
            List<GeneratedImagePayload> outImages,
            CancellationToken ct)
        {
            Dictionary<string, object> root = DeserializeDict(serializer, respBody);
            if (root == null) return;
            Dictionary<string, object> output = GetDict(root, "output");
            if (output == null) return;

            // Format A: output.results[*].url / b64_json
            ArrayList results = GetArray(output, "results");
            if (results != null)
            {
                for (int i = 0; i < results.Count; i++)
                {
                    Dictionary<string, object> item = results[i] as Dictionary<string, object>;
                    if (item == null) continue;
                    string b64 = GetString(item, "b64_json");
                    if (!string.IsNullOrWhiteSpace(b64))
                    {
                        await TryAddImageFromStringAsync(client, b64, outImages, ct).ConfigureAwait(false);
                        continue;
                    }
                    string url = GetString(item, "url");
                    if (!string.IsNullOrWhiteSpace(url))
                        await TryAddImageFromStringAsync(client, url, outImages, ct).ConfigureAwait(false);
                }
            }

            // Format B: output.choices[*].message.content[*].image
            ArrayList choices = GetArray(output, "choices");
            if (choices != null)
            {
                for (int c = 0; c < choices.Count; c++)
                {
                    Dictionary<string, object> ch = choices[c] as Dictionary<string, object>;
                    if (ch == null) continue;
                    Dictionary<string, object> msg = GetDict(ch, "message");
                    if (msg == null) continue;
                    ArrayList content = GetArray(msg, "content");
                    if (content == null) continue;
                    for (int p = 0; p < content.Count; p++)
                    {
                        Dictionary<string, object> part = content[p] as Dictionary<string, object>;
                        if (part == null) continue;
                        string imgVal = GetString(part, "image");
                        if (!string.IsNullOrWhiteSpace(imgVal))
                            await TryAddImageFromStringAsync(client, imgVal, outImages, ct).ConfigureAwait(false);
                    }
                }
            }
        }

        // ==================== Shared Transport & Parsing Helpers ====================

        private static List<ReferenceImageItem> CollectEffectiveRefItems(ImageGenerationRequest request)
        {
            List<ReferenceImageItem> list = new List<ReferenceImageItem>();
            bool hasBlueprint = false;

            if (request.ReferenceImages != null)
            {
                for (int i = 0; i < request.ReferenceImages.Count; i++)
                {
                    ReferenceImageItem item = request.ReferenceImages[i];
                    if (item == null) continue;
                    if (item.Role == ReferenceImageRole.DielineBlueprint)
                        hasBlueprint = true;
                    list.Add(item);
                }
            }

            bool wantBlueprint = request.Brief == null || request.Brief.AttachDielineBlueprintAsRef;
            if (wantBlueprint
                && !hasBlueprint
                && request.Dieline != null
                && request.Dieline.HasDieline
                && request.Dieline.BlueprintPngBytes != null
                && request.Dieline.BlueprintPngBytes.Length > 0)
            {
                string label = string.IsNullOrWhiteSpace(request.Dieline.BoxCode)
                    ? "dieline_blueprint.png"
                    : (request.Dieline.BoxCode.Trim() + "_blueprint.png");
                list.Add(ReferenceImageItem.FromBytes(
                    request.Dieline.BlueprintPngBytes,
                    "image/png",
                    ReferenceImageRole.DielineBlueprint,
                    label));
            }

            return list;
        }

        private static List<LoadedRefImage> LoadRefImagesForTransport(IList<ReferenceImageItem> items, int maxEdgePx)
        {
            List<LoadedRefImage> loaded = new List<LoadedRefImage>();
            if (items == null) return loaded;

            for (int i = 0; i < items.Count; i++)
            {
                ReferenceImageItem item = items[i];
                if (item == null) continue;
                try
                {
                    string mime;
                    byte[] bytes = item.LoadBytes(maxEdgePx, out mime);
                    if (bytes == null || bytes.Length == 0)
                        continue;

                    string ext = ".png";
                    if (string.Equals(mime, "image/jpeg", StringComparison.OrdinalIgnoreCase)) ext = ".jpg";
                    else if (string.Equals(mime, "image/webp", StringComparison.OrdinalIgnoreCase)) ext = ".webp";

                    loaded.Add(new LoadedRefImage
                    {
                        Item = item,
                        Bytes = bytes,
                        MimeType = string.IsNullOrWhiteSpace(mime) ? "image/png" : mime,
                        FileName = "ref_" + (i + 1) + "_" + item.Role.ToString().ToLowerInvariant() + ext
                    });
                }
                catch
                {
                }
            }
            return loaded;
        }

        private async Task TryAddImageFromStringAsync(
            HttpClient client,
            string rawValue,
            List<GeneratedImagePayload> outImages,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                return;
            string s = rawValue.Trim();
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                GeneratedImagePayload dl = await DownloadImageUrlAsync(client, s, ct).ConfigureAwait(false);
                if (dl != null)
                    outImages.Add(dl);
                return;
            }

            string mime = "image/png";
            byte[] bytes = DecodeBase64OrDataUri(s, ref mime);
            if (bytes != null && bytes.Length > 0)
            {
                outImages.Add(new GeneratedImagePayload
                {
                    Bytes = bytes,
                    MimeType = mime
                });
            }
        }

        private async Task<GeneratedImagePayload> DownloadImageUrlAsync(HttpClient client, string url, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
            using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode)
                    return null;
                byte[] bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                if (bytes == null || bytes.Length == 0)
                    return null;
                string mime = (resp.Content.Headers != null && resp.Content.Headers.ContentType != null)
                    ? resp.Content.Headers.ContentType.MediaType
                    : "image/png";
                if (string.IsNullOrWhiteSpace(mime) || !mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    mime = "image/png";
                return new GeneratedImagePayload
                {
                    Bytes = bytes,
                    MimeType = mime
                };
            }
        }

        private static void PopulateImageDimensions(GeneratedImagePayload payload)
        {
            if (payload == null || payload.Bytes == null || payload.Bytes.Length == 0)
                return;
            try
            {
                using (MemoryStream ms = new MemoryStream(payload.Bytes))
                using (Image img = Image.FromStream(ms, false, false))
                {
                    payload.Width = img.Width;
                    payload.Height = img.Height;
                }
            }
            catch
            {
            }
        }

        private static string NormalizeBaseUrl(string rawBaseUrl, ImageApiProtocol protocol)
        {
            string s = (rawBaseUrl ?? "").Trim().TrimEnd('/');
            if (protocol == ImageApiProtocol.OpenAiCompat || protocol == ImageApiProtocol.OpenAiChatImage || protocol == ImageApiProtocol.DoubaoSeedream)
            {
                string[] suffixes = new string[] { "/images/generations", "/images/edits", "/chat/completions" };
                for (int i = 0; i < suffixes.Length; i++)
                {
                    if (s.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                        s = s.Substring(0, s.Length - suffixes[i].Length).TrimEnd('/');
                }
            }
            return s;
        }

        private static string BuildGeminiRoot(string baseUrl)
        {
            string s = (baseUrl ?? "").Trim().TrimEnd('/');
            if (s.EndsWith("/v1beta/openai", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - "/v1beta/openai".Length);
            else if (s.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - "/v1beta".Length);
            return s.TrimEnd('/');
        }

        private static string BuildGeminiGenerateUrl(string baseUrl, string model)
        {
            string cleanModel = (model ?? "").Trim();
            if (cleanModel.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                cleanModel = cleanModel.Substring("models/".Length);
            return BuildGeminiRoot(baseUrl) + "/v1beta/models/" + Uri.EscapeDataString(cleanModel) + ":generateContent";
        }

        private static string BuildGeminiModelInfoUrl(string baseUrl, string model)
        {
            string cleanModel = (model ?? "").Trim();
            if (cleanModel.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                cleanModel = cleanModel.Substring("models/".Length);
            return BuildGeminiRoot(baseUrl) + "/v1beta/models/" + Uri.EscapeDataString(cleanModel);
        }

        private static string BuildGeminiModelsListUrl(string baseUrl)
        {
            return BuildGeminiRoot(baseUrl) + "/v1beta/models";
        }

        private static string BuildDashScopeBaseRoot(string baseUrl)
        {
            string s = (baseUrl ?? "").Trim().TrimEnd('/');
            int apiIdx = s.IndexOf("/api/v1", StringComparison.OrdinalIgnoreCase);
            if (apiIdx > 0)
                s = s.Substring(0, apiIdx);
            int compatIdx = s.IndexOf("/compatible-mode", StringComparison.OrdinalIgnoreCase);
            if (compatIdx > 0)
                s = s.Substring(0, compatIdx);
            return s.TrimEnd('/');
        }

        private static string BuildDashScopeTestUrl(string baseUrl)
        {
            return BuildDashScopeBaseRoot(baseUrl) + "/compatible-mode/v1/models";
        }

        private static bool ValidateApiKeyChars(string key)
        {
            if (string.IsNullOrEmpty(key))
                return false;
            for (int i = 0; i < key.Length; i++)
            {
                char ch = key[i];
                if (ch < 0x21 || ch > 0x7E)
                    return false;
            }
            return true;
        }

        private static byte[] DecodeBase64OrDataUri(string input, ref string mimeType)
        {
            if (string.IsNullOrWhiteSpace(input))
                return null;
            string s = input.Trim();
            if (s.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = s.IndexOf(',');
                if (comma > 0)
                {
                    string header = s.Substring(5, comma - 5);
                    int semi = header.IndexOf(';');
                    if (semi > 0)
                        mimeType = header.Substring(0, semi).Trim();
                    s = s.Substring(comma + 1);
                }
            }
            return TryDecodeBase64(s);
        }

        private static byte[] TryDecodeBase64(string b64)
        {
            if (string.IsNullOrWhiteSpace(b64))
                return null;
            try
            {
                return Convert.FromBase64String(b64.Trim());
            }
            catch
            {
                return null;
            }
        }

        private static async Task<string> ReadBodySafeAsync(HttpResponseMessage resp)
        {
            if (resp == null || resp.Content == null)
                return "";
            try
            {
                return await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            catch
            {
                return "";
            }
        }

        private static Dictionary<string, object> DeserializeDict(JavaScriptSerializer serializer, string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                return serializer.Deserialize<Dictionary<string, object>>(json);
            }
            catch
            {
                return null;
            }
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key))
                return null;
            object val;
            if (map.TryGetValue(key, out val))
                return val as Dictionary<string, object>;
            return null;
        }

        private static ArrayList GetArray(Dictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key))
                return null;
            object val;
            if (map.TryGetValue(key, out val))
                return val as ArrayList;
            return null;
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key))
                return "";
            object val;
            if (map.TryGetValue(key, out val) && val != null)
                return Convert.ToString(val, CultureInfo.InvariantCulture) ?? "";
            return "";
        }

        private static bool ContainsModelId(string jsonBody, string model)
        {
            if (string.IsNullOrWhiteSpace(jsonBody) || string.IsNullOrWhiteSpace(model))
                return false;
            return jsonBody.IndexOf("\"" + model.Trim() + "\"", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ExtractProviderErrorMessage(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return "";
            try
            {
                JavaScriptSerializer s = new JavaScriptSerializer();
                Dictionary<string, object> root = s.Deserialize<Dictionary<string, object>>(body);
                if (root != null)
                {
                    Dictionary<string, object> errObj = GetDict(root, "error");
                    if (errObj != null)
                    {
                        string m = GetString(errObj, "message");
                        if (!string.IsNullOrWhiteSpace(m)) return m;
                    }
                    string topMsg = GetString(root, "message");
                    if (!string.IsNullOrWhiteSpace(topMsg)) return topMsg;
                    string detail = GetString(root, "detail");
                    if (!string.IsNullOrWhiteSpace(detail)) return detail;
                }
            }
            catch
            {
            }
            return Truncate(body.Trim(), 240);
        }

        private static string FormatFriendlyHttpError(string providerLabel, HttpStatusCode status, string body, string apiKey)
        {
            int code = (int)status;
            string detail = RedactSecrets(ExtractProviderErrorMessage(body), apiKey);
            string suffix = string.IsNullOrWhiteSpace(detail) ? "" : (" — " + Truncate(detail, 220));

            if (code == 401 || code == 403)
                return providerLabel + " 鉴权失败（HTTP " + code + "）：请核对 API 密钥是否正确、余额充足且已开通生图权限" + suffix;
            if (code == 404)
                return providerLabel + " 端点或模型不存在（HTTP 404）：请检查 Base URL 与模型名拼写" + suffix;
            if (code == 429)
                return providerLabel + " 触发限流或配额不足（HTTP 429）：请稍后重试或检查账户额度" + suffix;
            if (code >= 500)
                return providerLabel + " 服务端暂时异常（HTTP " + code + "）：请稍后重试" + suffix;
            return providerLabel + " 请求被拒绝（HTTP " + code + "）" + suffix;
        }

        private static string ExtractConciseDetail(string body, string apiKey)
        {
            if (string.IsNullOrWhiteSpace(body))
                return "";
            return RedactSecrets(Truncate(body.Replace("\r", " ").Replace("\n", " ").Trim(), 240), apiKey);
        }

        private static string RedactSecrets(string text, string apiKey)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            string clean = text;
            if (!string.IsNullOrEmpty(apiKey) && apiKey.Length >= 6)
                clean = clean.Replace(apiKey, "***");
            return clean;
        }

        private static string FlattenExceptionMessage(Exception ex)
        {
            if (ex == null) return "未知错误";
            Exception cur = ex;
            while (cur.InnerException != null)
                cur = cur.InnerException;
            return string.IsNullOrWhiteSpace(cur.Message) ? ex.Message : cur.Message;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen)
                return s ?? "";
            return s.Substring(0, maxLen) + "…";
        }

        private static string FormatMm(double v)
        {
            double r = Math.Round(v, 2);
            if (Math.Abs(r) < 0.005) r = 0;
            return r.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static void ReportProgress(Action<string> progress, string message)
        {
            if (progress == null) return;
            try { progress(message); }
            catch { }
        }
    }
}
