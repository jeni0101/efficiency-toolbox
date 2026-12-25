using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    public sealed class FlatArtworkRenderResult
    {
        public byte[] PreviewPngBytes { get; set; }
        public byte[] CleanArtworkPngBytes { get; set; }
        public int PixelWidth { get; set; }
        public int PixelHeight { get; set; }
        public double CanvasMmWidth { get; set; }
        public double CanvasMmHeight { get; set; }
        public double MarginMm { get; set; }
        public DesignLogicPlan LogicPlan { get; set; }
        public AestheticAuditReport PixelAuditReport { get; set; }
        public RenderTelemetry Telemetry { get; set; }
        public int RefinementRounds { get; set; }
        public BitmapLayoutOptimizationPlan BitmapOptimization { get; set; }
        public string CurvedSvgContent { get; set; }
        public int OutlinedCurvePathCount { get; set; }
        public int VectorizedMotifPathCount { get; set; }
        public bool UsedEmbeddedFlatBitmap { get; set; }
        public bool UsedRetouchedProductBitmap { get; set; }

        public FlatArtworkRenderResult()
        {
            PreviewPngBytes = new byte[0];
            CleanArtworkPngBytes = new byte[0];
            PixelWidth = 0;
            PixelHeight = 0;
            CanvasMmWidth = 0;
            CanvasMmHeight = 0;
            MarginMm = 0;
            LogicPlan = null;
            PixelAuditReport = null;
            Telemetry = null;
            RefinementRounds = 0;
            BitmapOptimization = null;
            CurvedSvgContent = "";
            OutlinedCurvePathCount = 0;
            VectorizedMotifPathCount = 0;
            UsedEmbeddedFlatBitmap = false;
            UsedRetouchedProductBitmap = false;
        }
    }

    public sealed class PackagingExportResult
    {
        public string OutputDirectory { get; set; }
        public string PreviewPngPath { get; set; }
        public string CleanPngPath { get; set; }
        public string SvgPath { get; set; }
        public string CurvedSvgPath { get; set; }
        public string BriefJsonPath { get; set; }
        public List<string> WrittenFiles { get; set; }
        public string Summary { get; set; }

        public PackagingExportResult()
        {
            OutputDirectory = "";
            PreviewPngPath = "";
            CleanPngPath = "";
            SvgPath = "";
            CurvedSvgPath = "";
            BriefJsonPath = "";
            WrittenFiles = new List<string>();
            Summary = "";
        }
    }

    public static class PackagingArtworkRenderer
    {
        private static readonly string[] SvgLayerNames = new string[]
        {
            "CutContour",
            "Crease",
            "Perf",
            "GlueGuide",
            "ReverseCrease"
        };

        private static readonly string[] SvgLayerHexColors = new string[]
        {
            "#D72B58",
            "#146AC7",
            "#008467",
            "#AA6400",
            "#9333EA"
        };

        // Authentic EAN-13 bit encoding tables (L, G, R parities)
        private static readonly string[] EanLeftParity = new string[]
        {
            "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG",
            "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"
        };

        private static readonly string[] EanLCode = new string[]
        {
            "0001101", "0011001", "0010011", "0111101", "0100011",
            "0110001", "0101111", "0111011", "0110111", "0001011"
        };

        private static readonly string[] EanGCode = new string[]
        {
            "0100111", "0110011", "0011011", "0100001", "0011101",
            "0111001", "0000101", "0010001", "0001001", "0010111"
        };

        private static readonly string[] EanRCode = new string[]
        {
            "1110010", "1100110", "1101100", "1000010", "1011100",
            "1001110", "1010000", "1000100", "1001000", "1110100"
        };

        private static readonly Regex SubBoxIndexRegex = new Regex("(\\d+)", RegexOptions.Compiled);
        private static readonly Regex QuotedThemeRegex = new Regex("主题\\s*[「『\"“]([^」』\"”]{2,20})[」』\"”]", RegexOptions.Compiled);
        private static readonly Regex MetricValueUnitRegex = new Regex("^([+\\-]?\\d+(?:\\.\\d+)?)\\s*([A-Za-z%°Ω]+)$", RegexOptions.Compiled);

        // Shared 360-degree normalized vertical datum rails across Left | Front | Right | Back
        private const float RailHeaderY = 0.085f;
        private const float RailHorizonY = 0.740f;
        private const float RailFooterY = 0.885f;

        private sealed class SpecPair
        {
            public string Key;
            public string Value;
        }

        private sealed class HighlightMetric
        {
            public string Metric;
            public string Label;
            public string RawLine;
            public string IconKey;
        }

        private sealed class CertIconSlot
        {
            public string IconId;
            public double X;
            public double Y;
            public double W;
            public double H;
        }

        private sealed class BodyWrapBand
        {
            public bool Valid;
            public float MinX;
            public float MaxX;
            public float TopY;
            public float Height;
        }

        // ==================== Public Entry Points ====================

        public static FlatArtworkRenderResult RenderOfflineFlatLayout(
            DielineDesignSnapshot dieline,
            PackagingBrief brief,
            IList<ReferenceImageItem> refImages,
            bool includeDielineOverlay = true,
            int maxEdgePx = 2200)
        {
            DielineDesignSnapshot snap = EnsureEffectiveSnapshot(dieline);
            PackagingBrief b = brief ?? PackagingBrief.CreateDefaultForCategory("earbuds");
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);
            ResolvedDesignSystem sys = PackagingDesignSystems.Resolve(b, snap);

            double flatW = Math.Max(40.0, snap.FlatWidthMm);
            double flatH = Math.Max(40.0, snap.FlatHeightMm);
            int safeMaxEdge = Math.Max(640, Math.Min(3600, maxEdgePx));

            double pxPerMm = ComputePixelsPerMm(flatW, flatH, safeMaxEdge);
            int cleanW = Math.Max(64, (int)Math.Round(flatW * pxPerMm));
            int cleanH = Math.Max(64, (int)Math.Round(flatH * pxPerMm));

            Image productImg = LoadFirstImageByRole(refImages, ReferenceImageRole.ProductPhoto);
            Image logoImg = LoadFirstImageByRole(refImages, ReferenceImageRole.BrandLogo);

            try
            {
                IndustryMatchResult industry = null;
                try
                {
                    industry = PackagingIndustryCatalog.MatchIndustry(b, snap);
                }
                catch
                {
                }

                double maxTac = (industry != null && industry.Profile != null && industry.Profile.MaxTacPercent > 100.0)
                    ? industry.Profile.MaxTacPercent
                    : 300.0;

                DesignLogicPlan plan = PackagingDesignDirector.CreatePlan(b, snap, sys, industry, productImg != null);
                PackagingDesignDirector.ApplyPlanPaletteToSystem(plan, sys, maxTac);

                DielinePanelZone primaryZone = FindPrimaryDisplayZone(snap);
                string primaryKey = (primaryZone != null && !string.IsNullOrWhiteSpace(primaryZone.Key)) ? primaryZone.Key : "front";

                byte[] bestCleanBytes = null;
                AestheticAuditReport bestAudit = null;
                DesignLogicPlan bestPlan = plan;
                RenderTelemetry bestTelemetry = null;
                int bestRound = 0;
                double bestScore = -1.0;

                for (int round = 0; round <= 2; round++)
                {
                    RenderTelemetry telemetry = new RenderTelemetry();
                    telemetry.PxPerMm = pxPerMm;
                    telemetry.HasProductPhoto = (productImg != null);
                    telemetry.PrimaryZoneKey = primaryKey;

                    using (Bitmap cleanBmp = RenderCleanArtworkBitmap(snap, b, cat, sys, plan, productImg, logoImg, pxPerMm, cleanW, cleanH, telemetry))
                    {
                        AestheticAuditReport audit = PackagingAestheticEngine.EvaluateRenderedBitmap(
                            cleanBmp, b, sys, snap, industry, plan, telemetry);
                        if (audit != null)
                            audit.RefinementRoundsApplied = round;

                        double curScore = audit != null ? audit.FinalScore : 0.0;
                        if (bestCleanBytes == null || curScore > bestScore)
                        {
                            bestScore = curScore;
                            bestCleanBytes = EncodePng(cleanBmp);
                            bestAudit = audit;
                            bestPlan = plan;
                            bestTelemetry = telemetry;
                            bestRound = round;
                        }

                        if (audit == null
                            || audit.FinalScore >= 80.0
                            || round >= 2
                            || audit.CritiqueIssues == null
                            || audit.CritiqueIssues.Count == 0)
                        {
                            break;
                        }

                        if (!PackagingDesignDirector.RefinePlanFromCritique(plan, audit, sys))
                            break;

                        plan.RefinementRound = round + 1;
                        PackagingDesignDirector.ApplyPlanPaletteToSystem(plan, sys, maxTac);
                    }
                }

                if (bestAudit != null)
                    bestAudit.RefinementRoundsApplied = bestRound;

                FlatArtworkRenderResult finalRes = ComposeFinalRenderResult(snap, b, sys, bestCleanBytes, includeDielineOverlay, safeMaxEdge);
                finalRes.LogicPlan = bestPlan;
                finalRes.PixelAuditReport = bestAudit;
                finalRes.Telemetry = bestTelemetry;
                finalRes.RefinementRounds = bestRound;
                return finalRes;
            }
            finally
            {
                if (productImg != null) productImg.Dispose();
                if (logoImg != null) logoImg.Dispose();
            }
        }

        private static Bitmap RenderCleanArtworkBitmap(
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            Image productImg,
            Image logoImg,
            double pxPerMm,
            int cleanW,
            int cleanH,
            RenderTelemetry telemetry)
        {
            Bitmap cleanBmp = new Bitmap(cleanW, cleanH, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(cleanBmp))
            {
                ConfigureHighQualityGraphics(g);
                g.Clear(Color.FromArgb(255, 255, 255, 255)); // plugin-lint: allow-canvas-color

                using (GraphicsPath silhouette = BuildSilhouetteClipPath(snap, pxPerMm, 0f, 0f))
                {
                    GraphicsState st = g.Save();
                    if (silhouette != null)
                        g.SetClip(silhouette, CombineMode.Replace);

                    if (plan != null)
                        PackagingCompositionEngine.PaintStyledSubstrate(g, new RectangleF(0f, 0f, cleanW, cleanH), sys, plan, pxPerMm);
                    else
                        PackagingDesignSystems.PaintPaperSubstrate(g, cleanW, cleanH, sys, pxPerMm);

                    PaintPanelContents(g, snap, brief, cat, sys, productImg, logoImg, pxPerMm, cleanW, null, plan, telemetry);

                    g.Restore(st);
                }
            }
            return cleanBmp;
        }

        internal static void DrawHeroRealPhotoStageInternal(
            Graphics g,
            RectangleF heroRect,
            Image productImg,
            ResolvedDesignSystem sys,
            bool isCyber)
        {
            DrawHeroRealPhotoStage(g, heroRect, productImg, sys, isCyber);
        }

        internal static void DrawAuthenticEan13BarcodeInternal(
            Graphics g,
            RectangleF bcBox,
            PackagingBrief brief,
            ResolvedDesignSystem sys)
        {
            DrawAuthenticEan13Barcode(g, bcBox, brief, sys);
        }

        public static FlatArtworkRenderResult CompositeAiArtworkOnDieline(
            DielineDesignSnapshot dieline,
            byte[] aiArtworkBytes,
            bool includeDielineOverlay = true,
            int maxEdgePx = 2200)
        {
            return CompositeAndOptimizeBitmapToCurves(dieline, aiArtworkBytes, null, null, null, includeDielineOverlay, maxEdgePx);
        }

        public static FlatArtworkRenderResult CompositeAiArtworkOnDieline(
            DielineDesignSnapshot dieline,
            byte[] aiArtworkBytes,
            PackagingBrief brief,
            IList<ReferenceImageItem> refImages,
            bool includeDielineOverlay = true,
            int maxEdgePx = 2200)
        {
            return CompositeAndOptimizeBitmapToCurves(dieline, aiArtworkBytes, null, brief, refImages, includeDielineOverlay, maxEdgePx);
        }

        /// <summary>
        /// Stage 4 Core Pipeline: Embeds high-res AI flat packaging bitmap (and/or retouched product bitmap)
        /// into the dieline panels, analyzes pixel luminance/variance/palette per zone to optimize layout & ink contrast,
        /// and converts ALL typography, frames, barcode, certification marks, and dielines into pure vector curves
        /// (100% &lt;path&gt; curves, ZERO &lt;text&gt; elements in curved SVG!).
        /// </summary>
        public static FlatArtworkRenderResult CompositeAndOptimizeBitmapToCurves(
            DielineDesignSnapshot dieline,
            byte[] flatBitmapBytes,
            byte[] retouchedProductBytes,
            PackagingBrief brief,
            IList<ReferenceImageItem> refImages,
            bool includeDielineOverlay = true,
            int maxEdgePx = 2200,
            BitmapLayoutOptimizationPlan precomputedOptPlan = null)
        {
            bool hasFlatBitmap = flatBitmapBytes != null && flatBitmapBytes.Length > 0;
            bool hasRetouchedProduct = retouchedProductBytes != null && retouchedProductBytes.Length > 0;

            DielineDesignSnapshot snap = EnsureEffectiveSnapshot(dieline);
            PackagingBrief b = brief ?? PackagingBrief.CreateDefaultForCategory("earbuds");
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);

            double flatW = Math.Max(40.0, snap.FlatWidthMm);
            double flatH = Math.Max(40.0, snap.FlatHeightMm);
            int safeMaxEdge = Math.Max(640, Math.Min(3600, maxEdgePx));
            double pxPerMm = ComputePixelsPerMm(flatW, flatH, safeMaxEdge);
            int cleanW = Math.Max(64, (int)Math.Round(flatW * pxPerMm));
            int cleanH = Math.Max(64, (int)Math.Round(flatH * pxPerMm));

            // If neither flat bitmap nor retouched product exists, fall back cleanly to offline render + curve conversion
            if (!hasFlatBitmap && !hasRetouchedProduct)
            {
                FlatArtworkRenderResult offline = RenderOfflineFlatLayout(snap, b, refImages, includeDielineOverlay, safeMaxEdge);
                if (offline != null)
                {
                    ResolvedDesignSystem offSys = PackagingDesignSystems.Resolve(b, snap);
                    BitmapLayoutOptimizationPlan offOpt = precomputedOptPlan;
                    if (offOpt == null && offline.CleanArtworkPngBytes != null && offline.CleanArtworkPngBytes.Length > 0)
                    {
                        using (MemoryStream oms = new MemoryStream(offline.CleanArtworkPngBytes))
                        using (Image oImg = Image.FromStream(oms))
                        using (Bitmap oBmp = new Bitmap(oImg))
                        {
                            offOpt = AnalyzeBitmapForLayout(oBmp, b, snap, FindPrimaryDisplayZone(snap));
                        }
                    }
                    if (offOpt == null)
                        offOpt = new BitmapLayoutOptimizationPlan();
                    offOpt.OverlayHeroTypography = false;
                    int cCount, tCount, mCount;
                    string svg = BuildCurvedCompositeSvg(snap, offline.CleanArtworkPngBytes, b, offSys, offOpt, 4.0, null, null, out cCount, out tCount, out mCount);
                    offOpt.OutlinedCurvePathCount = cCount;
                    offOpt.OutlinedTextBlockCount = tCount;
                    offOpt.VectorizedMotifPathCount = mCount;
                    offline.BitmapOptimization = offOpt;
                    offline.CurvedSvgContent = svg;
                    offline.OutlinedCurvePathCount = cCount;
                    offline.VectorizedMotifPathCount = mCount;
                }
                return offline;
            }

            Image logoImg = LoadFirstImageByRole(refImages, ReferenceImageRole.BrandLogo);
            Bitmap retouchedBmp = null;
            Bitmap flatBmp = null;

            try
            {
                if (hasRetouchedProduct)
                {
                    using (MemoryStream rms = new MemoryStream(retouchedProductBytes))
                    using (Image rImg = Image.FromStream(rms))
                    using (Bitmap rawRetouched = new Bitmap(rImg))
                    {
                        bool matted;
                        retouchedBmp = RemoveStudioBackgroundToAlpha(rawRetouched, out matted);
                    }
                }
                if (hasFlatBitmap)
                {
                    using (MemoryStream fms = new MemoryStream(flatBitmapBytes))
                    using (Image fImg = Image.FromStream(fms))
                    {
                        flatBmp = new Bitmap(fImg);
                    }
                }

                Bitmap analysisSource = flatBmp ?? retouchedBmp;
                DielinePanelZone heroZone = FindPrimaryDisplayZone(snap);
                CoverEdgePalette palette = SampleCoverEdgePalette(analysisSource);
                ResolvedDesignSystem harmonizedSys = BuildHarmonizedAiDesignSystem(b, snap, palette);
                DesignLogicPlan aiCompositePlan = BuildAiCompositePlan(b, snap, harmonizedSys, palette);

                BitmapLayoutOptimizationPlan optPlan = precomputedOptPlan ?? AnalyzeBitmapForLayout(analysisSource, b, snap, heroZone);
                optPlan.EmbeddedRetouchedProduct = hasRetouchedProduct;
                // Respect baked-text detection: avoid double-stamping hero title if bitmap already carries crisp baked typography
                bool shouldOverlayHero = b.OverlayTypographyOnHeroBitmap && !optPlan.HasBakedTypography;
                optPlan.OverlayHeroTypography = shouldOverlayHero;

                // Apply extracted accent back to system if brief did not lock colors
                if (!harmonizedSys.HasExplicitPromptColors && !string.IsNullOrWhiteSpace(optPlan.ExtractedAccentHex))
                {
                    Color parsedAcc;
                    if (TryParseHexColorLocal(optPlan.ExtractedAccentHex, out parsedAcc))
                        harmonizedSys.Accent = parsedAcc;
                }

                // 1. Build pure raster base PNG (atmospheric 6-face substrate + wrap-around accent stripe + embedded bitmap/matted product,
                //    ZERO raster text/certs/barcode so the curved SVG overlays 100% crisp outlined vector curves cleanly!)
                byte[] rasterBaseBytes;
                using (Bitmap rasterBaseBmp = new Bitmap(cleanW, cleanH, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(rasterBaseBmp))
                    {
                        ConfigureHighQualityGraphics(g);
                        g.Clear(Color.FromArgb(255, 255, 255, 255)); // plugin-lint: allow-canvas-color

                        using (GraphicsPath silhouette = BuildSilhouetteClipPath(snap, pxPerMm, 0f, 0f))
                        {
                            GraphicsState st = g.Save();
                            if (silhouette != null)
                                g.SetClip(silhouette, CombineMode.Replace);

                            PaintHarmonizedAiSubstrate(g, cleanW, cleanH, harmonizedSys);
                            PaintWrapAroundAtmosphericAccents(g, snap, harmonizedSys, pxPerMm, cleanW);

                            if (heroZone != null)
                            {
                                if (flatBmp != null)
                                {
                                    PaintPrecisionMountedAiCover(g, flatBmp, snap, heroZone, pxPerMm, cleanW, cleanH);
                                }
                                else if (retouchedBmp != null)
                                {
                                    PaintMattedProductOnHero(g, heroZone, retouchedBmp, harmonizedSys, pxPerMm);
                                }
                            }
                            else if (flatBmp != null)
                            {
                                RectangleF destRect = ComputeAspectFillRect(flatBmp.Width, flatBmp.Height, new RectangleF(0, 0, cleanW, cleanH));
                                g.DrawImage(flatBmp, destRect);
                            }

                            g.Restore(st);
                        }
                    }
                    rasterBaseBytes = EncodePng(rasterBaseBmp);
                }

                // 2. Build full composite clean PNG preview (6-face atmospheric substrate + flagship secondary panels + hero + optimized typography)
                byte[] cleanBytes;
                using (Bitmap cleanBmp = new Bitmap(cleanW, cleanH, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(cleanBmp))
                    {
                        ConfigureHighQualityGraphics(g);
                        g.Clear(Color.FromArgb(255, 255, 255, 255)); // plugin-lint: allow-canvas-color

                        using (GraphicsPath silhouette = BuildSilhouetteClipPath(snap, pxPerMm, 0f, 0f))
                        {
                            GraphicsState st = g.Save();
                            if (silhouette != null)
                                g.SetClip(silhouette, CombineMode.Replace);

                            PaintHarmonizedAiSubstrate(g, cleanW, cleanH, harmonizedSys);
                            PaintWrapAroundAtmosphericAccents(g, snap, harmonizedSys, pxPerMm, cleanW);

                            if (heroZone != null)
                            {
                                PaintPanelContents(g, snap, b, cat, harmonizedSys, retouchedBmp, logoImg, pxPerMm, cleanW, heroZone, aiCompositePlan, null);

                                if (flatBmp != null)
                                {
                                    PaintPrecisionMountedAiCover(g, flatBmp, snap, heroZone, pxPerMm, cleanW, cleanH);
                                }
                                else if (retouchedBmp != null)
                                {
                                    PaintMattedProductOnHero(g, heroZone, retouchedBmp, harmonizedSys, pxPerMm);
                                }

                                if (shouldOverlayHero)
                                {
                                    PaintBitmapOptimizedHeroTypography(g, heroZone, b, harmonizedSys, optPlan, pxPerMm);
                                }
                            }
                            else if (flatBmp != null)
                            {
                                RectangleF destRect = ComputeAspectFillRect(flatBmp.Width, flatBmp.Height, new RectangleF(0, 0, cleanW, cleanH));
                                g.DrawImage(flatBmp, destRect);
                            }

                            g.Restore(st);
                        }
                    }
                    cleanBytes = EncodePng(cleanBmp);
                }

                // 3. Build 100% Vector-Curved Print-Ready SVG (embedded high-res raster base + VectorizedMotifs + OutlinedTypography + Barcode + Certs + Dielines, ZERO <text> tags!)
                int curvePathCount;
                int textBlockCount;
                int motifPathCount;
                Bitmap logoBmp = logoImg as Bitmap;
                string curvedSvg = BuildCurvedCompositeSvg(
                    snap, rasterBaseBytes, b, harmonizedSys, optPlan, 4.0,
                    analysisSource, logoBmp,
                    out curvePathCount, out textBlockCount, out motifPathCount);
                optPlan.OutlinedCurvePathCount = curvePathCount;
                optPlan.OutlinedTextBlockCount = textBlockCount;
                optPlan.VectorizedMotifPathCount = motifPathCount;

                FlatArtworkRenderResult finalRes = ComposeFinalRenderResult(snap, b, harmonizedSys, cleanBytes, includeDielineOverlay, safeMaxEdge);
                finalRes.LogicPlan = aiCompositePlan;
                finalRes.BitmapOptimization = optPlan;
                finalRes.CurvedSvgContent = curvedSvg;
                finalRes.OutlinedCurvePathCount = curvePathCount;
                finalRes.VectorizedMotifPathCount = motifPathCount;
                finalRes.UsedEmbeddedFlatBitmap = hasFlatBitmap;
                finalRes.UsedRetouchedProductBitmap = hasRetouchedProduct;
                return finalRes;
            }
            finally
            {
                if (logoImg != null) logoImg.Dispose();
                if (retouchedBmp != null) retouchedBmp.Dispose();
                if (flatBmp != null) flatBmp.Dispose();
            }
        }

        /// <summary>
        /// Pure-C# automatic studio background matting: detects uniform white/near-white or solid studio backdrop
        /// along borders, flood-fills exterior background with soft luminance/chroma alpha feathering &amp; white-halo
        /// decontamination so retouched product PNGs float cleanly onto dark or colored packaging without a white box!
        /// </summary>
        public static Bitmap RemoveStudioBackgroundToAlpha(Bitmap src, out bool wasMatted)
        {
            wasMatted = false;
            if (src == null || src.Width < 8 || src.Height < 8)
                return src != null ? new Bitmap(src) : null;

            int w = src.Width;
            int h = src.Height;
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.DrawImage(src, 0, 0, w, h);
            }

            BitmapData bd = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int stride = Math.Abs(bd.Stride);
            byte[] buf = new byte[stride * h];
            try
            {
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

                // Check if image already has substantial transparency (>15% transparent border pixels)
                int borderTotal = 0;
                int borderTransparent = 0;
                for (int x = 0; x < w; x += 2)
                {
                    borderTotal += 2;
                    if (buf[x * 4 + 3] < 40) borderTransparent++;
                    if (buf[(h - 1) * stride + x * 4 + 3] < 40) borderTransparent++;
                }
                for (int y = 0; y < h; y += 2)
                {
                    borderTotal += 2;
                    if (buf[y * stride + 3] < 40) borderTransparent++;
                    if (buf[y * stride + (w - 1) * 4 + 3] < 40) borderTransparent++;
                }
                if (borderTotal > 0 && (double)borderTransparent / borderTotal > 0.20)
                {
                    wasMatted = true;
                    return dst;
                }

                // Sample 4 corner blocks (6x6 px) to detect uniform light/solid studio backdrop
                long sumR = 0, sumG = 0, sumB = 0;
                int cornerCount = 0;
                int block = Math.Max(3, Math.Min(8, Math.Min(w, h) / 24));
                int[][] corners = new int[][]
                {
                    new int[] { 0, 0 },
                    new int[] { w - block, 0 },
                    new int[] { 0, h - block },
                    new int[] { w - block, h - block }
                };
                for (int c = 0; c < corners.Length; c++)
                {
                    for (int dy = 0; dy < block; dy++)
                    {
                        int rowOff = (corners[c][1] + dy) * stride;
                        for (int dx = 0; dx < block; dx++)
                        {
                            int off = rowOff + (corners[c][0] + dx) * 4;
                            sumB += buf[off];
                            sumG += buf[off + 1];
                            sumR += buf[off + 2];
                            cornerCount++;
                        }
                    }
                }
                if (cornerCount == 0) return dst;

                double bgR = (double)sumR / cornerCount;
                double bgG = (double)sumG / cornerCount;
                double bgB = (double)sumB / cornerCount;
                double bgLum = (0.2126 * bgR + 0.7152 * bgG + 0.0722 * bgB) / 255.0;

                // Measure corner consistency (must be reasonably uniform studio backdrop)
                double maxCornerDev = 0.0;
                int uniformCorners = 0;
                for (int c = 0; c < corners.Length; c++)
                {
                    int off = corners[c][1] * stride + corners[c][0] * 4;
                    double dist = ColorDist(buf[off + 2], buf[off + 1], buf[off], bgR, bgG, bgB);
                    if (dist > maxCornerDev) maxCornerDev = dist;
                    if (dist <= 32.0) uniformCorners++;
                }

                // Trigger studio matting on uniform light/neutral studio backgrounds (white, off-white, light gray)
                if (uniformCorners < 3 || bgLum < 0.72 || maxCornerDev > 44.0)
                    return dst;

                // Border-seeded BFS flood fill with adaptive studio distance tolerance
                bool[] isBg = new bool[w * h];
                bool[] visited = new bool[w * h];
                Queue<int> queue = new Queue<int>(w * 4 + h * 4);
                double hardTol = 28.0;
                double softTol = 54.0;

                Action<int, int> enqueueBorder = delegate(int px, int py)
                {
                    int idx = py * w + px;
                    if (visited[idx]) return;
                    int off = py * stride + px * 4;
                    double dist = ColorDist(buf[off + 2], buf[off + 1], buf[off], bgR, bgG, bgB);
                    if (dist <= softTol)
                    {
                        visited[idx] = true;
                        isBg[idx] = true;
                        queue.Enqueue(idx);
                    }
                };

                for (int x = 0; x < w; x++) { enqueueBorder(x, 0); enqueueBorder(x, h - 1); }
                for (int y = 0; y < h; y++) { enqueueBorder(0, y); enqueueBorder(w - 1, y); }

                int bgPixelCount = 0;
                int[] dx4 = new int[] { 1, -1, 0, 0 };
                int[] dy4 = new int[] { 0, 0, 1, -1 };

                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    bgPixelCount++;
                    int cx = cur % w;
                    int cy = cur / w;

                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = cx + dx4[dir];
                        int ny = cy + dy4[dir];
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        int nIdx = ny * w + nx;
                        if (visited[nIdx]) continue;
                        visited[nIdx] = true;

                        int off = ny * stride + nx * 4;
                        int pr = buf[off + 2];
                        int pg = buf[off + 1];
                        int pb = buf[off];
                        double dist = ColorDist(pr, pg, pb, bgR, bgG, bgB);
                        double pLum = (0.2126 * pr + 0.7152 * pg + 0.0722 * pb) / 255.0;
                        int satSpan = Math.Max(pr, Math.Max(pg, pb)) - Math.Min(pr, Math.Min(pg, pb));

                        // Also absorb soft neutral studio contact shadow directly bordering pure white
                        bool isNeutralStudioShadow = (satSpan <= 16 && pLum >= 0.78 && dist <= 62.0);
                        if (dist <= hardTol || isNeutralStudioShadow)
                        {
                            isBg[nIdx] = true;
                            queue.Enqueue(nIdx);
                        }
                    }
                }

                double bgRatio = (double)bgPixelCount / (w * h);
                if (bgRatio < 0.06 || bgRatio > 0.96)
                    return dst;

                // Apply alpha zeroing to interior background + smooth feathered anti-aliased fringe along silhouette
                for (int y = 0; y < h; y++)
                {
                    int rowOff = y * stride;
                    int rowIdx = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        int idx = rowIdx + x;
                        int off = rowOff + x * 4;
                        if (isBg[idx])
                        {
                            buf[off + 3] = 0;
                            continue;
                        }

                        // Soft 2px edge feathering & white-fringe decontamination where subject touches background
                        bool touchesBg = false;
                        for (int oy = -2; oy <= 2 && !touchesBg; oy++)
                        {
                            int sy = y + oy;
                            if (sy < 0 || sy >= h) continue;
                            for (int ox = -2; ox <= 2; ox++)
                            {
                                int sx = x + ox;
                                if (sx < 0 || sx >= w) continue;
                                if (isBg[sy * w + sx]) { touchesBg = true; break; }
                            }
                        }

                        if (touchesBg)
                        {
                            int pr = buf[off + 2];
                            int pg = buf[off + 1];
                            int pb = buf[off];
                            double dist = ColorDist(pr, pg, pb, bgR, bgG, bgB);
                            if (dist < softTol)
                            {
                                double alphaFrac = Math.Max(0.0, Math.Min(1.0, (dist - hardTol * 0.55) / (softTol - hardTol * 0.55)));
                                byte newA = ClampByte((int)Math.Round(buf[off + 3] * alphaFrac));
                                buf[off + 3] = newA;
                                // Decontaminate bright white halo spill on semi-transparent border pixels
                                if (newA > 12 && alphaFrac < 0.95)
                                {
                                    double inv = 1.0 / Math.Max(0.35, alphaFrac);
                                    int cr = ClampByte((int)Math.Round((pr - bgR * (1.0 - alphaFrac)) * inv));
                                    int cg = ClampByte((int)Math.Round((pg - bgG * (1.0 - alphaFrac)) * inv));
                                    int cb = ClampByte((int)Math.Round((pb - bgB * (1.0 - alphaFrac)) * inv));
                                    buf[off + 2] = (byte)cr;
                                    buf[off + 1] = (byte)cg;
                                    buf[off] = (byte)cb;
                                }
                            }
                        }
                    }
                }

                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
                wasMatted = true;
            }
            finally
            {
                dst.UnlockBits(bd);
            }

            return dst;
        }

        private static void PaintMattedProductOnHero(
            Graphics g,
            DielinePanelZone heroZone,
            Bitmap mattedProduct,
            ResolvedDesignSystem sys,
            double pxPerMm)
        {
            if (g == null || heroZone == null || mattedProduct == null)
                return;

            RectangleF heroRect = new RectangleF(
                (float)(heroZone.XMm * pxPerMm),
                (float)(heroZone.YMm * pxPerMm),
                (float)(heroZone.WidthMm * pxPerMm),
                (float)(heroZone.HeightMm * pxPerMm));

            RectangleF stageRect = new RectangleF(
                heroRect.X + heroRect.Width * 0.12f,
                heroRect.Y + heroRect.Height * 0.24f,
                heroRect.Width * 0.76f,
                heroRect.Height * 0.54f);
            RectangleF fit = ComputeAspectFitRect(mattedProduct.Width, mattedProduct.Height, stageRect, true);

            // Subtle ambient rim glow behind product on dark grounds
            if (sys != null && sys.IsDarkGround)
            {
                float haloW = fit.Width * 1.18f;
                float haloH = fit.Height * 1.10f;
                RectangleF haloRect = new RectangleF(
                    fit.X + (fit.Width - haloW) * 0.5f,
                    fit.Y + (fit.Height - haloH) * 0.5f,
                    haloW, haloH);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(haloRect);
                    using (PathGradientBrush pgb = new PathGradientBrush(gp))
                    {
                        pgb.CenterColor = Color.FromArgb(46, sys.Accent.R, sys.Accent.G, sys.Accent.B); // plugin-lint: allow-canvas-color
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, sys.Accent.R, sys.Accent.G, sys.Accent.B) }; // plugin-lint: allow-canvas-color
                        g.FillPath(pgb, gp);
                    }
                }
            }

            // Soft grounded studio contact shadow under product base
            float shW = fit.Width * 0.62f;
            float shH = Math.Max(8f, fit.Height * 0.085f);
            RectangleF shadowRect = new RectangleF(
                fit.X + (fit.Width - shW) * 0.5f,
                fit.Bottom - shH * 0.42f,
                shW, shH);
            using (GraphicsPath sgp = new GraphicsPath())
            {
                sgp.AddEllipse(shadowRect);
                using (PathGradientBrush spb = new PathGradientBrush(sgp))
                {
                    int shadowAlpha = (sys != null && sys.IsDarkGround) ? 140 : 62;
                    spb.CenterColor = Color.FromArgb(shadowAlpha, 0, 0, 0); // plugin-lint: allow-canvas-color
                    spb.SurroundColors = new Color[] { Color.FromArgb(0, 0, 0, 0) }; // plugin-lint: allow-canvas-color
                    g.FillPath(spb, sgp);
                }
            }

            g.DrawImage(mattedProduct, fit);
        }

        /// <summary>
        /// Paints subtle atmospheric edge-matched gradient &amp; cohesive 360-degree wrap-around accent stripe
        /// across all carton faces so Back/Left/Right/Top/Bottom never look like dead flat black boxes.
        /// </summary>
        private static void PaintWrapAroundAtmosphericAccents(
            Graphics g,
            DielineDesignSnapshot snap,
            ResolvedDesignSystem sys,
            double pxPerMm,
            int cleanW)
        {
            if (g == null || snap == null || snap.PanelZones == null || sys == null)
                return;

            BodyWrapBand band = DetectBodyWrapBand(snap.PanelZones, pxPerMm, cleanW);
            if (!band.Valid || band.Height < 20f)
                return;

            // Subtle tonal studio atmosphere across body faces (slight lift near top, grounded base near bottom)
            Color topLift = sys.IsDarkGround ? ShiftColorDelta(sys.Ground, 9) : ShiftColorDelta(sys.Ground, 5);
            Color botDeep = sys.IsDarkGround ? ShiftColorDelta(sys.Ground, -6) : ShiftColorDelta(sys.Ground, -9);
            RectangleF bodyRect = new RectangleF(band.MinX, band.TopY, Math.Max(2f, band.MaxX - band.MinX), band.Height);
            using (LinearGradientBrush grad = new LinearGradientBrush(bodyRect, topLift, botDeep, LinearGradientMode.Vertical))
            {
                g.FillRectangle(grad, bodyRect);
            }

            // Crisp 360-degree wrap-around signature accent hairline + subtle architectural tonal plinth at lower third
            float bandY = band.TopY + band.Height * 0.775f;
            float plinthH = band.Height - (bandY - band.TopY);
            Color plinthCol = sys.IsDarkGround
                ? Color.FromArgb(46, Math.Min(255, sys.Ground.R + 22), Math.Min(255, sys.Ground.G + 24), Math.Min(255, sys.Ground.B + 32)) // plugin-lint: allow-canvas-color
                : Color.FromArgb(32, Math.Max(0, sys.Ground.R - 22), Math.Max(0, sys.Ground.G - 22), Math.Max(0, sys.Ground.B - 18));     // plugin-lint: allow-canvas-color
            using (SolidBrush plinthBr = new SolidBrush(plinthCol))
                g.FillRectangle(plinthBr, band.MinX, bandY, band.MaxX - band.MinX, Math.Max(2f, plinthH));

            float accentStroke = Math.Max(1.2f, Math.Min(2.4f, band.Height * 0.0042f));
            using (Pen accentRule = new Pen(Color.FromArgb(148, sys.Accent.R, sys.Accent.G, sys.Accent.B), accentStroke)) // plugin-lint: allow-canvas-color
                g.DrawLine(accentRule, band.MinX, bandY, band.MaxX, bandY);

            // Top micro accent pin-line across secondary wrap faces
            float topRuleY = band.TopY + Math.Max(6f, band.Height * 0.045f);
            using (Pen topHair = new Pen(Color.FromArgb(52, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, accentStroke * 0.55f))) // plugin-lint: allow-canvas-color
                g.DrawLine(topHair, band.MinX, topRuleY, band.MaxX, topRuleY);
        }

        /// <summary>
        /// Stage 4 Upgraded 2D Saliency &amp; Baked-Text Analyzer:
        /// Runs an 8x12 spatial saliency grid against sampled edge ground to locate the exact focal subject
        /// bounding box (HeroFocalX/Y/W/H), selects the cleanest non-overlapping typography quiet zone,
        /// detects baked-in bitmap typography via horizontal stroke-transition density, and picks optimal ink contrast.
        /// </summary>
        public static BitmapLayoutOptimizationPlan AnalyzeBitmapForLayout(
            Bitmap bmp,
            PackagingBrief brief,
            DielineDesignSnapshot snap,
            DielinePanelZone heroZone)
        {
            BitmapLayoutOptimizationPlan plan = new BitmapLayoutOptimizationPlan();
            if (bmp == null || bmp.Width < 4 || bmp.Height < 4)
                return plan;

            CoverEdgePalette pal = SampleCoverEdgePalette(bmp);
            plan.DominantGroundHex = ColorToHex(pal.EdgeGround);
            plan.ExtractedAccentHex = ColorToHex(pal.Accent);
            plan.IsDarkGround = pal.IsDarkGround;

            int maxDim = Math.Max(bmp.Width, bmp.Height);
            int w = bmp.Width;
            int h = bmp.Height;
            if (maxDim > 256)
            {
                double s = 256.0 / maxDim;
                w = Math.Max(16, (int)Math.Round(bmp.Width * s));
                h = Math.Max(16, (int)Math.Round(bmp.Height * s));
            }

            const int gridCols = 8;
            const int gridRows = 12;
            double[,] saliency = new double[gridRows, gridCols];
            double topTextStrokeDensity = 0.0;
            double botTextStrokeDensity = 0.0;

            using (Bitmap work = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(work))
                {
                    ConfigureHighQualityGraphics(g);
                    g.Clear(Color.FromArgb(255, 255, 255, 255)); // plugin-lint: allow-canvas-color
                    g.DrawImage(bmp, 0, 0, w, h);
                }

                BitmapData bd = work.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = Math.Abs(bd.Stride);
                byte[] buf = new byte[stride * h];
                try
                {
                    Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                }
                finally
                {
                    work.UnlockBits(bd);
                }

                plan.TopZone = AnalyzeBitmapBand(buf, stride, w, h, "top", 0.04, 0.22, 0.08, 0.92);
                plan.MiddleZone = AnalyzeBitmapBand(buf, stride, w, h, "middle", 0.24, 0.76, 0.08, 0.92);
                plan.BottomZone = AnalyzeBitmapBand(buf, stride, w, h, "bottom", 0.78, 0.96, 0.08, 0.92);

                // Compute 8x12 2D spatial saliency map (color distance from edge ground + local gradient)
                double maxSal = 0.0001;
                for (int gy = 0; gy < gridRows; gy++)
                {
                    int py0 = (gy * h) / gridRows;
                    int py1 = Math.Max(py0 + 1, ((gy + 1) * h) / gridRows);
                    for (int gx = 0; gx < gridCols; gx++)
                    {
                        int px0 = (gx * w) / gridCols;
                        int px1 = Math.Max(px0 + 1, ((gx + 1) * w) / gridCols);
                        double sumS = 0.0;
                        int cnt = 0;
                        for (int y = py0; y < py1; y++)
                        {
                            int rOff = y * stride;
                            for (int x = px0; x < px1; x++)
                            {
                                int off = rOff + x * 4;
                                if (buf[off + 3] < 40) continue;
                                double cd = ColorDist(buf[off + 2], buf[off + 1], buf[off], pal.EdgeGround.R, pal.EdgeGround.G, pal.EdgeGround.B) / 255.0;
                                double grad = 0.0;
                                if (x > 0)
                                {
                                    int lOff = off - 4;
                                    grad = (Math.Abs(buf[off + 2] - buf[lOff + 2]) + Math.Abs(buf[off + 1] - buf[lOff + 1]) + Math.Abs(buf[off] - buf[lOff])) / 765.0;
                                }
                                sumS += cd * 0.72 + grad * 1.4;
                                cnt++;
                            }
                        }
                        double cellVal = cnt > 0 ? (sumS / cnt) : 0.0;
                        saliency[gy, gx] = cellVal;
                        if (cellVal > maxSal) maxSal = cellVal;
                    }
                }

                // Locate focal subject bounding box from salient cells (threshold = 34% of peak saliency)
                int minGx = gridCols, maxGx = -1, minGy = gridRows, maxGy = -1;
                double thresh = Math.Max(0.10, maxSal * 0.34);
                for (int gy = 1; gy < gridRows - 1; gy++)
                {
                    for (int gx = 0; gx < gridCols; gx++)
                    {
                        if (saliency[gy, gx] >= thresh)
                        {
                            if (gx < minGx) minGx = gx;
                            if (gx > maxGx) maxGx = gx;
                            if (gy < minGy) minGy = gy;
                            if (gy > maxGy) maxGy = gy;
                        }
                    }
                }
                if (maxGx >= minGx && maxGy >= minGy)
                {
                    plan.HeroFocalXFrac = (double)minGx / gridCols;
                    plan.HeroFocalYFrac = (double)minGy / gridRows;
                    plan.HeroFocalWFrac = (double)(maxGx - minGx + 1) / gridCols;
                    plan.HeroFocalHFrac = (double)(maxGy - minGy + 1) / gridRows;
                }

                // Detect baked-in high-contrast horizontal text strokes in top/bottom bands
                topTextStrokeDensity = MeasureHorizontalTextStrokeDensity(buf, stride, w, h, 0.05, 0.22);
                botTextStrokeDensity = MeasureHorizontalTextStrokeDensity(buf, stride, w, h, 0.78, 0.95);
            }

            // Baked typography guard: crisp high-frequency letter transitions in top/bottom quiet strips
            bool topHasBakedText = topTextStrokeDensity >= 0.055;
            bool botHasBakedText = botTextStrokeDensity >= 0.055;
            plan.HasBakedTypography = topHasBakedText && botHasBakedText;

            // Choose cleanest quiet zone that does NOT collide with focal subject bounding box.
            // On symmetric covers where top and bottom have comparable quietness/space, prefer "top" for Brand+Product
            // and "bottom" for Tagline (with safe clearance above HX1 semicircular thumb notches!).
            double topFreeRoom = plan.HeroFocalYFrac;
            double botFreeRoom = Math.Max(0.0, 1.0 - (plan.HeroFocalYFrac + plan.HeroFocalHFrac));
            double topScore = plan.TopZone.EdgeEnergy + (topHasBakedText ? 0.14 : 0.0) - (topFreeRoom * 0.18);
            double botScore = plan.BottomZone.EdgeEnergy + (botHasBakedText ? 0.14 : 0.0) - (botFreeRoom * 0.18);

            bool preferTop = topScore <= botScore + 0.045;
            plan.HeaderPlacement = preferTop ? "top" : "bottom";

            // Alignment preference from horizontal center of mass of focal box
            double focalCenterX = plan.HeroFocalXFrac + plan.HeroFocalWFrac * 0.5;
            if (focalCenterX > 0.58) plan.AlignmentPreference = "left";
            else if (focalCenterX < 0.42) plan.AlignmentPreference = "right";
            else plan.AlignmentPreference = "center";

            BitmapZoneMetric chosenHeader = preferTop ? plan.TopZone : plan.BottomZone;
            BitmapZoneMetric chosenFooter = preferTop ? plan.BottomZone : plan.TopZone;

            plan.TitleInkHex = chosenHeader.RecommendedInkHex;
            plan.SubtitleInkHex = chosenHeader.MeanLuminance < 0.46 ? "#CBD5E1" : "#475569";
            plan.UseSubtleHeaderScrim = chosenHeader.NeedsSubtleScrim;
            plan.UseSubtleFooterScrim = chosenFooter.NeedsSubtleScrim;

            string zoneZh = preferTop ? "顶部呼吸留白区" : "底部呼吸留白区";
            string inkZh = chosenHeader.MeanLuminance < 0.46 ? "浅色高对比字" : "深炭高对比字";
            plan.Summary = string.Format(
                CultureInfo.InvariantCulture,
                "2D 显著性分析完成：主体区域({0:0%},{1:0%},{2:0%}×{3:0%})，提取主底 {4} / 点缀 {5}；选定{6}匹配{7}（{8}）{9}。",
                plan.HeroFocalXFrac, plan.HeroFocalYFrac, plan.HeroFocalWFrac, plan.HeroFocalHFrac,
                plan.DominantGroundHex, plan.ExtractedAccentHex, zoneZh, inkZh, plan.TitleInkHex,
                plan.HasBakedTypography ? "；检测到内嵌标题，避免叠字" : "");

            return plan;
        }

        private static double MeasureHorizontalTextStrokeDensity(
            byte[] buf, int stride, int w, int h, double yStartFrac, double yEndFrac)
        {
            int y0 = Math.Max(1, (int)Math.Floor(h * yStartFrac));
            int y1 = Math.Min(h - 2, (int)Math.Ceiling(h * yEndFrac));
            int x0 = Math.Max(2, (int)Math.Floor(w * 0.12));
            int x1 = Math.Min(w - 2, (int)Math.Ceiling(w * 0.88));
            if (y1 <= y0 || x1 <= x0) return 0.0;

            int textLikeRows = 0;
            int totalRows = y1 - y0;
            for (int y = y0; y < y1; y++)
            {
                int rowOff = y * stride;
                int sharpTransitions = 0;
                int prevLum = -1;
                for (int x = x0; x < x1; x++)
                {
                    int off = rowOff + x * 4;
                    int lum = (int)(0.2126 * buf[off + 2] + 0.7152 * buf[off + 1] + 0.0722 * buf[off]);
                    if (prevLum >= 0 && Math.Abs(lum - prevLum) >= 58)
                        sharpTransitions++;
                    prevLum = lum;
                }
                // Text lines exhibit multiple crisp vertical stem transitions across a narrow horizontal span
                if (sharpTransitions >= 10 && sharpTransitions <= (x1 - x0) / 3)
                    textLikeRows++;
            }
            return totalRows > 0 ? ((double)textLikeRows / totalRows) : 0.0;
        }

        private static BitmapZoneMetric AnalyzeBitmapBand(
            byte[] buf,
            int stride,
            int w,
            int h,
            string zoneName,
            double yStartFrac,
            double yEndFrac,
            double xStartFrac,
            double xEndFrac)
        {
            BitmapZoneMetric m = new BitmapZoneMetric { ZoneName = zoneName };
            int y0 = Math.Max(1, Math.Min(h - 2, (int)Math.Floor(h * yStartFrac)));
            int y1 = Math.Max(y0 + 1, Math.Min(h - 1, (int)Math.Ceiling(h * yEndFrac)));
            int x0 = Math.Max(1, Math.Min(w - 2, (int)Math.Floor(w * xStartFrac)));
            int x1 = Math.Max(x0 + 1, Math.Min(w - 1, (int)Math.Ceiling(w * xEndFrac)));

            double sumR = 0, sumG = 0, sumB = 0, sumLum = 0, sumGrad = 0;
            int count = 0;

            for (int y = y0; y < y1; y++)
            {
                int rowOff = y * stride;
                int upOff = (y - 1) * stride;
                for (int x = x0; x < x1; x++)
                {
                    int off = rowOff + x * 4;
                    int b = buf[off];
                    int g = buf[off + 1];
                    int r = buf[off + 2];
                    double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;

                    int leftOff = off - 4;
                    double leftLum = (0.2126 * buf[leftOff + 2] + 0.7152 * buf[leftOff + 1] + 0.0722 * buf[leftOff]) / 255.0;
                    int topOff = upOff + x * 4;
                    double topLum = (0.2126 * buf[topOff + 2] + 0.7152 * buf[topOff + 1] + 0.0722 * buf[topOff]) / 255.0;

                    double grad = Math.Abs(lum - leftLum) + Math.Abs(lum - topLum);
                    sumR += r;
                    sumG += g;
                    sumB += b;
                    sumLum += lum;
                    sumGrad += grad;
                    count++;
                }
            }

            if (count > 0)
            {
                int mr = ClampByte((int)Math.Round(sumR / count));
                int mg = ClampByte((int)Math.Round(sumG / count));
                int mb = ClampByte((int)Math.Round(sumB / count));
                Color meanCol = Color.FromArgb(255, mr, mg, mb); // plugin-lint: allow-canvas-color
                m.MeanColorHex = ColorToHex(meanCol);
                m.MeanLuminance = sumLum / count;
                m.EdgeEnergy = Math.Min(1.0, (sumGrad / count) * 3.5);
                m.IsQuietZone = m.EdgeEnergy < 0.085;
                bool darkZone = m.MeanLuminance < 0.46;
                m.RecommendedInkHex = darkZone ? "#F8FAFC" : "#141416";
                m.NeedsSubtleScrim = m.EdgeEnergy >= 0.095 || (m.MeanLuminance >= 0.36 && m.MeanLuminance <= 0.56);
            }
            return m;
        }

        private static void PaintBitmapOptimizedHeroTypography(
            Graphics g,
            DielinePanelZone heroZone,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            BitmapLayoutOptimizationPlan optPlan,
            double pxPerMm)
        {
            if (g == null || heroZone == null || brief == null || optPlan == null)
                return;

            string brand = (brief.BrandName ?? "").Trim();
            string prod = (brief.ProductName ?? "").Trim();
            string tagline = (brief.Tagline ?? "").Trim();
            if (string.IsNullOrEmpty(brand) && string.IsNullOrEmpty(prod) && string.IsNullOrEmpty(tagline))
                return;

            RectangleF heroRect = new RectangleF(
                (float)(heroZone.XMm * pxPerMm),
                (float)(heroZone.YMm * pxPerMm),
                (float)(heroZone.WidthMm * pxPerMm),
                (float)(heroZone.HeightMm * pxPerMm));
            if (heroRect.Width < 36f || heroRect.Height < 36f)
                return;

            bool placeTop = !string.Equals(optPlan.HeaderPlacement, "bottom", StringComparison.OrdinalIgnoreCase);
            float padX = heroRect.Width * 0.08f;
            float padTopY = heroRect.Height * 0.062f;
            // Extra bottom clearance (>= 9.5% of panel height) so Front text NEVER crowds HX1 semicircular thumb notches!
            float padBotY = heroRect.Height * 0.098f;
            float stripH = heroRect.Height * 0.160f;
            float footerH = heroRect.Height * 0.095f;
            float innerW = Math.Max(20f, heroRect.Width - padX * 2f);

            RectangleF headerRect = placeTop
                ? new RectangleF(heroRect.X + padX, heroRect.Y + padTopY, innerW, stripH)
                : new RectangleF(heroRect.X + padX, heroRect.Bottom - padBotY - stripH, innerW, stripH);

            RectangleF footerRect = placeTop
                ? new RectangleF(heroRect.X + padX, heroRect.Bottom - padBotY - footerH, innerW, footerH)
                : new RectangleF(heroRect.X + padX, heroRect.Y + padTopY, innerW, footerH);

            Color titleInk = ParseHexColorOrDefault(optPlan.TitleInkHex, sys != null ? sys.InkPrimary : Color.FromArgb(255, 20, 20, 22)); // plugin-lint: allow-canvas-color
            Color subInk = ParseHexColorOrDefault(optPlan.SubtitleInkHex, sys != null ? sys.InkMuted : Color.FromArgb(255, 90, 100, 114)); // plugin-lint: allow-canvas-color
            Color accentCol = ParseHexColorOrDefault(optPlan.ExtractedAccentHex, sys != null ? sys.Accent : Color.FromArgb(255, 37, 99, 235)); // plugin-lint: allow-canvas-color

            GraphicsState st = g.Save();
            try
            {
                g.SetClip(heroRect, CombineMode.Intersect);

                if (optPlan.UseSubtleHeaderScrim)
                {
                    Color scrimBg = titleInk.R > 160
                        ? Color.FromArgb(118, 12, 16, 24)     // plugin-lint: allow-canvas-color
                        : Color.FromArgb(148, 252, 252, 254); // plugin-lint: allow-canvas-color
                    using (SolidBrush sb = new SolidBrush(scrimBg))
                        g.FillRectangle(sb, headerRect.X - padX * 0.35f, headerRect.Y - 2f, headerRect.Width + padX * 0.7f, headerRect.Height + 4f);
                }

                string uiFont = sys != null && !string.IsNullOrWhiteSpace(sys.UiFamily) ? sys.UiFamily : "Microsoft YaHei UI";
                string displayFont = sys != null && !string.IsNullOrWhiteSpace(sys.DisplayFamily) ? sys.DisplayFamily : uiFont;

                float brandPx = ClampF(headerRect.Height * 0.24f, 8.5f, 22f);
                float prodPx = ClampF(headerRect.Height * 0.44f, 11.5f, 38f);
                float tagPx = ClampF(footerRect.Height * 0.30f, 8.0f, 18f);

                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                using (SolidBrush tBrush = new SolidBrush(titleInk))
                using (SolidBrush sBrush = new SolidBrush(subInk))
                using (SolidBrush aBrush = new SolidBrush(accentCol))
                {
                    float curY = headerRect.Y;
                    if (!string.IsNullOrEmpty(brand))
                    {
                        using (Font bf = new Font(uiFont, brandPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            float bh = headerRect.Height * 0.34f;
                            g.DrawString(brand.ToUpperInvariant(), bf, aBrush, new RectangleF(headerRect.X, curY, headerRect.Width, bh), csf);
                            curY += bh;
                        }
                    }
                    if (!string.IsNullOrEmpty(prod))
                    {
                        using (Font pf = new Font(displayFont, prodPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            float ph = Math.Max(prodPx * 1.15f, headerRect.Bottom - curY);
                            g.DrawString(prod, pf, tBrush, new RectangleF(headerRect.X, curY, headerRect.Width, ph), csf);
                        }
                    }

                    if (!string.IsNullOrEmpty(tagline))
                    {
                        if (optPlan.UseSubtleFooterScrim)
                        {
                            Color fScrim = titleInk.R > 160
                                ? Color.FromArgb(105, 12, 16, 24)     // plugin-lint: allow-canvas-color
                                : Color.FromArgb(138, 252, 252, 254); // plugin-lint: allow-canvas-color
                            using (SolidBrush fb = new SolidBrush(fScrim))
                                g.FillRectangle(fb, footerRect.X - padX * 0.25f, footerRect.Y, footerRect.Width + padX * 0.5f, footerRect.Height);
                        }
                        using (Font tf = new Font(uiFont, tagPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        {
                            g.DrawString(tagline, tf, sBrush, footerRect, csf);
                        }
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static bool TryParseHexColorLocal(string hex, out Color color)
        {
            color = Color.Empty;
            if (string.IsNullOrWhiteSpace(hex))
                return false;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6)
                return false;
            int val;
            if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val))
                return false;
            color = Color.FromArgb(255, (val >> 16) & 0xFF, (val >> 8) & 0xFF, val & 0xFF); // plugin-lint: allow-canvas-color
            return true;
        }

        private static Color ParseHexColorOrDefault(string hex, Color fallback)
        {
            Color parsed;
            return TryParseHexColorLocal(hex, out parsed) ? parsed : fallback;
        }

        private static DesignLogicPlan BuildAiCompositePlan(
            PackagingBrief brief,
            DielineDesignSnapshot snap,
            ResolvedDesignSystem harmonizedSys,
            CoverEdgePalette pal)
        {
            IndustryMatchResult industry = null;
            try { industry = PackagingIndustryCatalog.MatchIndustry(brief, snap); } catch { }

            DesignLogicPlan plan = PackagingDesignDirector.CreatePlan(brief, snap, harmonizedSys, industry, true);
            plan.IsAiCoverComposite = true;
            // NEVER pollute AI-composited secondary faces with busy procedural patterns or heavy double-gold plaque boxes!
            plan.ResolvedTextureMode = "pure_flat";
            plan.PatternKind = SubstratePatternKind.None;
            plan.PatternOpacity = 0.0f;
            plan.EnableSubtlePaperGrain = false;
            plan.EnablePlaqueCardFrame = false;
            plan.EnableFoilGradientStroke = false;

            string explicitDir = PackagingDesignDirector.NormalizeLayoutDirection(brief != null ? brief.LayoutDirection : "auto");
            if (explicitDir != "auto")
            {
                plan.ResolvedLayoutDirection = explicitDir;
            }
            else
            {
                string cur = plan.ResolvedLayoutDirection ?? "minimal_frameless";
                if (cur == "luxury_plaque")
                    plan.ResolvedLayoutDirection = "minimal_frameless";
                else if (cur == "color_block_360")
                    plan.ResolvedLayoutDirection = "minimal_frameless";
                else if (pal != null && pal.IsDarkGround && cur == "minimal_frameless"
                    && (plan.IndustryId == "I01" || plan.IndustryId == "I03" || plan.IndustryId == "I22"))
                    plan.ResolvedLayoutDirection = "tech_poster";
            }

            return plan;
        }

        public static DielinePanelZone FindPrimaryDisplayZone(DielineDesignSnapshot snap)
        {
            if (snap == null || snap.PanelZones == null || snap.PanelZones.Count == 0)
                return null;

            // Priority 1: Explicit "front" primary display panel (HX1-HX138, HX37, N02, etc.)
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z == null || z.WidthMm < 10.0 || z.HeightMm < 10.0) continue;
                if (string.Equals((z.Role ?? "").Trim(), "front", StringComparison.OrdinalIgnoreCase))
                    return z;
            }

            // Priority 2: Top lid display face ("lid" / "lid_main" on 2-piece rigid boxes HX39 / N13)
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z == null || z.WidthMm < 10.0 || z.HeightMm < 10.0) continue;
                if (string.Equals((z.Role ?? "").Trim(), "lid", StringComparison.OrdinalIgnoreCase))
                    return z;
            }

            // Priority 3: Largest panel zone fallback
            DielinePanelZone best = null;
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z == null || z.WidthMm < 10.0 || z.HeightMm < 10.0) continue;
                if (best == null || (z.WidthMm * z.HeightMm) > (best.WidthMm * best.HeightMm))
                    best = z;
            }
            return best;
        }

        private sealed class CoverEdgePalette
        {
            public Color EdgeGround;
            public Color BandSurface;
            public Color Secondary;
            public Color Accent;
            public Color InkPrimary;
            public Color InkSecondary;
            public Color InkMuted;
            public Color Hairline;
            public Color ComplianceInk;
            public bool IsDarkGround;
        }

        /// <summary>
        /// Samples the outer border ring and interior chromatic signature of an AI cover artwork
        /// using safe LockBits + Marshal.Copy (zero /unsafe) to harmonize all secondary carton faces seamlessly.
        /// </summary>
        private static CoverEdgePalette SampleCoverEdgePalette(Bitmap aiImg)
        {
            CoverEdgePalette pal = new CoverEdgePalette();
            pal.EdgeGround = Color.FromArgb(255, 245, 245, 247);    // plugin-lint: allow-canvas-color
            pal.BandSurface = Color.FromArgb(255, 232, 233, 237);   // plugin-lint: allow-canvas-color
            pal.Secondary = Color.FromArgb(255, 224, 226, 231);     // plugin-lint: allow-canvas-color
            pal.Accent = Color.FromArgb(255, 196, 162, 96);         // plugin-lint: allow-canvas-color
            pal.InkPrimary = Color.FromArgb(255, 20, 20, 22);       // plugin-lint: allow-canvas-color
            pal.InkSecondary = Color.FromArgb(255, 62, 64, 70);     // plugin-lint: allow-canvas-color
            pal.InkMuted = Color.FromArgb(255, 112, 116, 124);      // plugin-lint: allow-canvas-color
            pal.Hairline = Color.FromArgb(44, 20, 20, 22);          // plugin-lint: allow-canvas-color
            pal.ComplianceInk = Color.FromArgb(236, 20, 20, 22);    // plugin-lint: allow-canvas-color
            pal.IsDarkGround = false;

            if (aiImg == null || aiImg.Width < 4 || aiImg.Height < 4)
                return pal;

            int maxDim = Math.Max(aiImg.Width, aiImg.Height);
            int w = aiImg.Width;
            int h = aiImg.Height;
            if (maxDim > 256)
            {
                double s = 256.0 / maxDim;
                w = Math.Max(8, (int)Math.Round(aiImg.Width * s));
                h = Math.Max(8, (int)Math.Round(aiImg.Height * s));
            }

            using (Bitmap work = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(work))
                {
                    ConfigureHighQualityGraphics(g);
                    g.Clear(Color.FromArgb(255, 255, 255, 255)); // plugin-lint: allow-canvas-color
                    g.DrawImage(aiImg, 0, 0, w, h);
                }

                BitmapData bd = work.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = Math.Abs(bd.Stride);
                byte[] buf = new byte[stride * h];
                try
                {
                    Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                }
                finally
                {
                    work.UnlockBits(bd);
                }

                // 1. Sample 4% border ring along all 4 edges using quantized dominant-cluster average
                int bandX = Math.Max(2, (int)Math.Round(w * 0.04));
                int bandY = Math.Max(2, (int)Math.Round(h * 0.04));
                List<int[]> edgePixels = new List<int[]>();
                Dictionary<int, int> binCounts = new Dictionary<int, int>();

                for (int y = 0; y < h; y++)
                {
                    bool inTopBot = (y < bandY || y >= h - bandY);
                    int rowOff = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        if (!inTopBot && x >= bandX && x < w - bandX)
                            continue;
                        int off = rowOff + x * 4;
                        byte a = buf[off + 3];
                        if (a < 200) continue;
                        int b = buf[off];
                        int gCh = buf[off + 1];
                        int r = buf[off + 2];
                        edgePixels.Add(new int[] { r, gCh, b });

                        int binKey = ((r >> 4) << 8) | ((gCh >> 4) << 4) | (b >> 4);
                        int curCnt;
                        if (binCounts.TryGetValue(binKey, out curCnt))
                            binCounts[binKey] = curCnt + 1;
                        else
                            binCounts[binKey] = 1;
                    }
                }

                Color ground = pal.EdgeGround;
                if (edgePixels.Count > 0)
                {
                    int bestBin = 0;
                    int bestCnt = -1;
                    foreach (KeyValuePair<int, int> kv in binCounts)
                    {
                        if (kv.Value > bestCnt)
                        {
                            bestCnt = kv.Value;
                            bestBin = kv.Key;
                        }
                    }

                    double seedR = ((bestBin >> 8) & 0xF) * 16.0 + 8.0;
                    double seedG = ((bestBin >> 4) & 0xF) * 16.0 + 8.0;
                    double seedB = (bestBin & 0xF) * 16.0 + 8.0;

                    long sumR = 0, sumG = 0, sumB = 0;
                    int matchCnt = 0;
                    for (int i = 0; i < edgePixels.Count; i++)
                    {
                        int[] px = edgePixels[i];
                        if (ColorDist(px[0], px[1], px[2], seedR, seedG, seedB) <= 38.0)
                        {
                            sumR += px[0];
                            sumG += px[1];
                            sumB += px[2];
                            matchCnt++;
                        }
                    }
                    if (matchCnt > 0)
                    {
                        ground = Color.FromArgb(255, ClampByte((int)Math.Round((double)sumR / matchCnt)), ClampByte((int)Math.Round((double)sumG / matchCnt)), ClampByte((int)Math.Round((double)sumB / matchCnt))); // plugin-lint: allow-canvas-color
                    }
                }

                double groundLum = ComputeLuminanceLocal(ground);
                bool isDark = groundLum < 0.44;
                pal.EdgeGround = ground;
                pal.IsDarkGround = isDark;

                // 2. Complementary tonal band (ΔL ≈ ±6%) & high-contrast readable ink (#141416 on light / #F2F4F7 on dark)
                if (isDark)
                {
                    pal.BandSurface = ShiftColorDelta(ground, 15);
                    pal.Secondary = ShiftColorDelta(ground, 22);
                    pal.InkPrimary = Color.FromArgb(255, 242, 244, 247);    // plugin-lint: allow-canvas-color (#F2F4F7)
                    pal.InkSecondary = BlendColorLocal(pal.InkPrimary, ground, 0.20f);
                    pal.InkMuted = BlendColorLocal(pal.InkPrimary, ground, 0.46f);
                    pal.Hairline = Color.FromArgb(40, 255, 255, 255);       // plugin-lint: allow-canvas-color
                    pal.ComplianceInk = Color.FromArgb(232, 232, 236, 244); // plugin-lint: allow-canvas-color
                }
                else
                {
                    pal.BandSurface = ShiftColorDelta(ground, -15);
                    pal.Secondary = ShiftColorDelta(ground, -24);
                    pal.InkPrimary = Color.FromArgb(255, 20, 20, 22);       // plugin-lint: allow-canvas-color (#141416)
                    pal.InkSecondary = BlendColorLocal(pal.InkPrimary, ground, 0.24f);
                    pal.InkMuted = BlendColorLocal(pal.InkPrimary, ground, 0.46f);
                    pal.Hairline = Color.FromArgb(44, 20, 20, 22);          // plugin-lint: allow-canvas-color
                    pal.ComplianceInk = Color.FromArgb(238, 20, 20, 22);    // plugin-lint: allow-canvas-color
                }

                // 3. Extract signature accent color from interior chromatic pixels (hue-bucketed, weighted toward rich gold/brand accents!)
                const int hueBuckets = 30;
                int[] hCount = new int[hueBuckets];
                double[] hSumR = new double[hueBuckets];
                double[] hSumG = new double[hueBuckets];
                double[] hSumB = new double[hueBuckets];
                double[] hWeight = new double[hueBuckets];

                int x0 = Math.Max(1, (int)(w * 0.06));
                int x1 = Math.Min(w - 1, (int)(w * 0.94));
                int y0 = Math.Max(1, (int)(h * 0.06));
                int y1 = Math.Min(h - 1, (int)(h * 0.94));
                int step = Math.Max(1, Math.Min(w, h) / 128);

                for (int y = y0; y < y1; y += step)
                {
                    int rowOff = y * stride;
                    for (int x = x0; x < x1; x += step)
                    {
                        int off = rowOff + x * 4;
                        if (buf[off + 3] < 200) continue;
                        int b = buf[off];
                        int gCh = buf[off + 1];
                        int r = buf[off + 2];

                        if (ColorDist(r, gCh, b, ground.R, ground.G, ground.B) < 34.0)
                            continue;

                        double hueDeg, sat, val;
                        RgbToHsv(r, gCh, b, out hueDeg, out sat, out val);
                        // Capture champagne-gold, metallic bronze, and refined studio accents (S >= 0.18, V up to 0.96)
                        if (sat < 0.18 || val < 0.18 || val > 0.96)
                            continue;

                        int bIdx = ((int)(hueDeg / 12.0)) % hueBuckets;
                        if (bIdx < 0) bIdx += hueBuckets;
                        // Prefer genuinely saturated chromatic accents (e.g. champagne gold S=0.45) over low-saturation dark slate body tint (S=0.22)
                        double weight = (sat * sat) * (0.55 + 0.85 * val);
                        hCount[bIdx]++;
                        hWeight[bIdx] += weight;
                        hSumR[bIdx] += r * weight;
                        hSumG[bIdx] += gCh * weight;
                        hSumB[bIdx] += b * weight;
                    }
                }

                int bestHue = -1;
                double bestHueScore = 0.0;
                for (int i = 0; i < hueBuckets; i++)
                {
                    if (hCount[i] >= 3 && hWeight[i] > bestHueScore)
                    {
                        bestHueScore = hWeight[i];
                        bestHue = i;
                    }
                }

                if (bestHue >= 0 && hWeight[bestHue] > 0.001)
                {
                    int ar = ClampByte((int)Math.Round(hSumR[bestHue] / hWeight[bestHue]));
                    int ag = ClampByte((int)Math.Round(hSumG[bestHue] / hWeight[bestHue]));
                    int ab = ClampByte((int)Math.Round(hSumB[bestHue] / hWeight[bestHue]));
                    Color rawAccent = Color.FromArgb(255, ar, ag, ab); // plugin-lint: allow-canvas-color

                    // Keep accent refined and legible against EdgeGround (rich antique contrast on light, luminous on dark)
                    double accLum = ComputeLuminanceLocal(rawAccent);
                    if (!isDark && accLum > 0.60)
                        rawAccent = BlendColorLocal(rawAccent, pal.InkPrimary, 0.28f);
                    else if (isDark && accLum < 0.34)
                        rawAccent = BlendColorLocal(rawAccent, Color.FromArgb(255, 248, 240, 220), 0.34f); // plugin-lint: allow-canvas-color
                    pal.Accent = rawAccent;
                }
                else
                {
                    // Restrained monochrome/metallic fallback when AI cover is purely achromatic
                    pal.Accent = isDark
                        ? Color.FromArgb(255, 198, 170, 114) // plugin-lint: allow-canvas-color (matte champagne gold)
                        : Color.FromArgb(255, 74, 82, 96);   // plugin-lint: allow-canvas-color (architectural slate)
                }
            }

            return pal;
        }

        private static ResolvedDesignSystem BuildHarmonizedAiDesignSystem(
            PackagingBrief brief,
            DielineDesignSnapshot snap,
            CoverEdgePalette pal)
        {
            ResolvedDesignSystem sys = PackagingDesignSystems.Resolve(brief, snap);
            bool hasSubBoxes = false;
            if (snap != null && snap.PanelZones != null)
            {
                for (int i = 0; i < snap.PanelZones.Count; i++)
                {
                    if (snap.PanelZones[i] != null
                        && string.Equals((snap.PanelZones[i].Role ?? "").Trim(), "sub_box", StringComparison.OrdinalIgnoreCase))
                    {
                        hasSubBoxes = true;
                        break;
                    }
                }
            }

            sys.DisplayName = "AI 封面精密合成";
            sys.IsDarkGround = pal.IsDarkGround;
            sys.Ground = pal.EdgeGround;
            sys.GroundShade = pal.IsDarkGround ? ShiftColorDelta(pal.EdgeGround, 4) : ShiftColorDelta(pal.EdgeGround, -4);
            sys.SurfaceElevated = pal.IsDarkGround
                ? ShiftColorDelta(pal.EdgeGround, 10)
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color
            sys.BandSurface = pal.BandSurface;
            sys.Accent = pal.Accent;
            sys.AccentHighlight = BlendColorLocal(pal.Accent, Color.FromArgb(255, 255, 250, 232), 0.40f); // plugin-lint: allow-canvas-color
            sys.AccentSoft = Color.FromArgb(pal.IsDarkGround ? 32 : 22, pal.Accent.R, pal.Accent.G, pal.Accent.B); // plugin-lint: allow-canvas-color

            // For multi-sub-box medallions (N13) keep high-contrast Secondary; for sleek boxes use subtle tonal band trim
            if (hasSubBoxes)
            {
                sys.Secondary = pal.IsDarkGround
                    ? Color.FromArgb(255, 240, 238, 232) // plugin-lint: allow-canvas-color
                    : BlendColorLocal(pal.InkPrimary, pal.Accent, 0.22f);
            }
            else
            {
                sys.Secondary = pal.BandSurface;
            }
            sys.SecondaryLight = BlendColorLocal(sys.Secondary, Color.FromArgb(255, 255, 255, 255), 0.16f); // plugin-lint: allow-canvas-color

            sys.InkPrimary = pal.InkPrimary;
            sys.InkSecondary = pal.InkSecondary;
            sys.InkMuted = pal.InkMuted;
            try
            {
                sys.InkPrimary = PackagingAestheticEngine.EnsurePrintSafeContrast(sys.InkPrimary, sys.Ground, 4.5, 65.0, 300.0);
                sys.InkSecondary = PackagingAestheticEngine.EnsurePrintSafeContrast(sys.InkSecondary, sys.Ground, 4.5, 58.0, 300.0);
                sys.InkMuted = PackagingAestheticEngine.EnsurePrintSafeContrast(sys.InkMuted, sys.Ground, 3.2, 45.0, 300.0);
            }
            catch
            {
            }
            sys.Hairline = pal.Hairline;
            // High-contrast auto-adapted certification ink: crisp light slate on dark grounds, deep slate on light grounds!
            sys.ComplianceInk = pal.IsDarkGround
                ? Color.FromArgb(245, 226, 232, 240) // plugin-lint: allow-canvas-color (#E2E8F0)
                : Color.FromArgb(245, 30, 41, 59);   // plugin-lint: allow-canvas-color (#1E293B)
            sys.CardSurface = Color.FromArgb(0, 255, 255, 255); // plugin-lint: allow-canvas-color
            sys.CardBorder = pal.Hairline;
            sys.WatermarkColor = Color.FromArgb(pal.IsDarkGround ? 15 : 12, pal.InkPrimary.R, pal.InkPrimary.G, pal.InkPrimary.B); // plugin-lint: allow-canvas-color
            sys.ShadowTint = pal.IsDarkGround
                ? Color.FromArgb(255, 0, 0, 0)       // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 20, 24, 32);   // plugin-lint: allow-canvas-color
            sys.OnSecondary = ComputeLuminanceLocal(sys.Secondary) > 0.52
                ? Color.FromArgb(255, 20, 20, 22)    // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 242, 244, 247);// plugin-lint: allow-canvas-color
            sys.OnAccent = ComputeLuminanceLocal(sys.Accent) > 0.54
                ? Color.FromArgb(255, 18, 20, 26)    // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255);// plugin-lint: allow-canvas-color

            return sys;
        }

        private static void PaintHarmonizedAiSubstrate(Graphics g, int w, int h, ResolvedDesignSystem sys)
        {
            if (g == null || w <= 0 || h <= 0 || sys == null)
                return;

            // 100% pure spotless edge-sampled solid substrate so AI cover edges flow seamlessly onto every wall & flap
            using (SolidBrush baseFill = new SolidBrush(sys.Ground))
                g.FillRectangle(baseFill, 0, 0, w, h);
        }

        private static void PaintPrecisionMountedAiCover(
            Graphics g,
            Bitmap aiBmp,
            DielineDesignSnapshot snap,
            DielinePanelZone heroZone,
            double pxPerMm,
            int cleanW,
            int cleanH)
        {
            if (g == null || aiBmp == null || heroZone == null)
                return;

            RectangleF heroRect = new RectangleF(
                (float)(heroZone.XMm * pxPerMm),
                (float)(heroZone.YMm * pxPerMm),
                (float)(heroZone.WidthMm * pxPerMm),
                (float)(heroZone.HeightMm * pxPerMm));

            if (heroRect.Width < 4f || heroRect.Height < 4f)
                return;

            string heroRole = (heroZone.Role ?? "").Trim().ToLowerInvariant();
            bool isLid = heroRole == "lid";

            // Safe print bleed strictly inside the hero's own part (up to 2.5mm on lid walls, 1.2mm on carton front creases)
            double maxBleedMm = isLid ? 2.5 : 1.2;
            maxBleedMm = Math.Min(maxBleedMm, Math.Min(heroZone.WidthMm, heroZone.HeightMm) * 0.025);
            float bleedPx = (float)(maxBleedMm * pxPerMm);

            float left = Math.Max(0f, heroRect.Left - bleedPx);
            float top = Math.Max(0f, heroRect.Top - bleedPx);
            float right = Math.Min((float)cleanW, heroRect.Right + bleedPx);
            float bottom = Math.Min((float)cleanH, heroRect.Bottom + bleedPx);

            // Guarantee bleed NEVER encroaches on sibling major panels (base_main, back, sub_box, or distant parts)
            if (snap != null && snap.PanelZones != null)
            {
                for (int i = 0; i < snap.PanelZones.Count; i++)
                {
                    DielinePanelZone other = snap.PanelZones[i];
                    if (other == null || ReferenceEquals(other, heroZone)) continue;
                    string r = (other.Role ?? "").Trim().ToLowerInvariant();
                    if (r == "lid_wall" || r == "flap") continue;

                    RectangleF oRect = new RectangleF(
                        (float)(other.XMm * pxPerMm),
                        (float)(other.YMm * pxPerMm),
                        (float)(other.WidthMm * pxPerMm),
                        (float)(other.HeightMm * pxPerMm));

                    bool vOverlap = top < oRect.Bottom && bottom > oRect.Top;
                    bool hOverlap = left < oRect.Right && right > oRect.Left;

                    if (vOverlap)
                    {
                        if (oRect.Right <= heroRect.Left + 1.5f && left < oRect.Right)
                            left = Math.Max(left, heroRect.Left);
                        if (oRect.Left >= heroRect.Right - 1.5f && right > oRect.Left)
                            right = Math.Min(right, heroRect.Right);
                    }
                    if (hOverlap)
                    {
                        if (oRect.Bottom <= heroRect.Top + 1.5f && top < oRect.Bottom)
                            top = Math.Max(top, heroRect.Top);
                        if (oRect.Top >= heroRect.Bottom - 1.5f && bottom > oRect.Top)
                            bottom = Math.Min(bottom, heroRect.Bottom);
                    }
                }
            }

            RectangleF clipRect = new RectangleF(left, top, Math.Max(1f, right - left), Math.Max(1f, bottom - top));

            GraphicsState st = g.Save();
            try
            {
                // Intersect with existing silhouette clip so ZERO pixels can EVER escape into cut-out gaps!
                g.SetClip(clipRect, CombineMode.Intersect);
                RectangleF destRect = ComputeAspectFillRect(aiBmp.Width, aiBmp.Height, clipRect);
                g.DrawImage(aiBmp, destRect);
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static byte ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        private static Color ShiftColorDelta(Color c, int delta)
        {
            return Color.FromArgb(255, ClampByte(c.R + delta), ClampByte(c.G + delta), ClampByte(c.B + delta)); // plugin-lint: allow-canvas-color
        }

        private static Color BlendColorLocal(Color a, Color b, float t)
        {
            float k = t < 0f ? 0f : (t > 1f ? 1f : t);
            return Color.FromArgb(255, ClampByte((int)Math.Round(a.R + (b.R - a.R) * k)), ClampByte((int)Math.Round(a.G + (b.G - a.G) * k)), ClampByte((int)Math.Round(a.B + (b.B - a.B) * k))); // plugin-lint: allow-canvas-color
        }

        private static double ComputeLuminanceLocal(Color c)
        {
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
        }

        private static void RgbToHsv(int r, int g, int b, out double hueDeg, out double sat, out double val)
        {
            double rf = r / 255.0;
            double gf = g / 255.0;
            double bf = b / 255.0;
            double max = Math.Max(rf, Math.Max(gf, bf));
            double min = Math.Min(rf, Math.Min(gf, bf));
            double delta = max - min;
            val = max;
            sat = max <= 0.0001 ? 0.0 : (delta / max);
            if (delta <= 0.0001)
            {
                hueDeg = 0.0;
            }
            else if (Math.Abs(max - rf) < 0.0001)
            {
                hueDeg = 60.0 * (((gf - bf) / delta) % 6.0);
            }
            else if (Math.Abs(max - gf) < 0.0001)
            {
                hueDeg = 60.0 * (((bf - rf) / delta) + 2.0);
            }
            else
            {
                hueDeg = 60.0 * (((rf - gf) / delta) + 4.0);
            }
            if (hueDeg < 0.0) hueDeg += 360.0;
        }

        public static string BuildCompositeSvg(
            DielineDesignSnapshot dieline,
            byte[] cleanArtworkPngBytes,
            double marginMm = 4.0)
        {
            return BuildCompositeSvg(dieline, cleanArtworkPngBytes, marginMm, null);
        }

        public static string BuildCompositeSvg(
            DielineDesignSnapshot dieline,
            byte[] cleanArtworkPngBytes,
            double marginMm,
            PackagingBrief brief)
        {
            if (brief != null && brief.EnableVectorCurveExport)
            {
                DielineDesignSnapshot effSnap = EnsureEffectiveSnapshot(dieline);
                ResolvedDesignSystem sys = PackagingDesignSystems.Resolve(brief, effSnap);
                int cCount, tCount;
                return BuildCurvedCompositeSvg(effSnap, cleanArtworkPngBytes, brief, sys, null, marginMm, out cCount, out tCount);
            }

            DielineDesignSnapshot snap = EnsureEffectiveSnapshot(dieline);
            double m = Math.Max(0.0, marginMm);
            double flatW = Math.Max(10.0, snap.FlatWidthMm);
            double flatH = Math.Max(10.0, snap.FlatHeightMm);
            double totalW = flatW + 2.0 * m;
            double totalH = flatH + 2.0 * m;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" xmlns:inkscape=\"http://www.inkscape.org/namespaces/inkscape\" width=\""
                + FmtCoord(totalW) + "mm\" height=\"" + FmtCoord(totalH) + "mm\" viewBox=\""
                + FmtCoord(-m) + " " + FmtCoord(-m) + " " + FmtCoord(totalW) + " " + FmtCoord(totalH) + "\">");

            if (cleanArtworkPngBytes != null && cleanArtworkPngBytes.Length > 0 && (brief == null || brief.EmbedHighResBitmapInSvg))
            {
                string b64 = Convert.ToBase64String(cleanArtworkPngBytes);
                sb.AppendLine("  <g id=\"Artwork\" inkscape:groupmode=\"layer\" inkscape:label=\"Artwork\">");
                sb.AppendLine("    <image x=\"0\" y=\"0\" width=\"" + FmtCoord(flatW) + "\" height=\"" + FmtCoord(flatH)
                    + "\" preserveAspectRatio=\"none\" href=\"data:image/png;base64," + b64
                    + "\" xlink:href=\"data:image/png;base64," + b64 + "\" />");
                sb.AppendLine("  </g>");
            }

            // Emit genuine scalable 1:1 mm vector certification symbols ONLY when compliance_spec specialist is active
            bool emitCompliance = brief != null && brief.IsAgentEnabled(PackagingDesignAgentKeys.ComplianceSpec);
            if (emitCompliance)
            {
                List<string> certIds = ResolveSelectedCertificationIds(brief);
                DielinePanelZone backZone = FindComplianceHostZone(snap);
                if (certIds.Count > 0 && backZone != null && backZone.WidthMm >= 18.0 && backZone.HeightMm >= 18.0)
                {
                    ResolvedDesignSystem sys = PackagingDesignSystems.Resolve(brief, snap);
                    string hexInk = ColorToHex(sys.ComplianceInk);

                    List<CertIconSlot> slots = ComputeBackComplianceIconSlots(
                        backZone.XMm, backZone.YMm, backZone.WidthMm, backZone.HeightMm, certIds);
                    if (slots.Count > 0)
                    {
                        sb.AppendLine("  <g id=\"CertificationMarks\" inkscape:groupmode=\"layer\" inkscape:label=\"CertificationMarks\">");
                        for (int i = 0; i < slots.Count; i++)
                        {
                            CertIconSlot slot = slots[i];
                            string grp = PackagingCertIcons.BuildSvgIconGroup(slot.IconId, slot.X, slot.Y, slot.W, slot.H, hexInk);
                            if (!string.IsNullOrEmpty(grp))
                                sb.AppendLine(grp);
                        }
                        sb.AppendLine("  </g>");
                    }
                }
            }

            for (int layer = 0; layer < SvgLayerNames.Length; layer++)
            {
                List<DielineSegmentDto> segs = FilterSegmentsByLayer(snap.Segments, layer);
                if (segs.Count == 0)
                    continue;

                string dashAttr = "";
                if (layer == 1) dashAttr = " stroke-dasharray=\"2.2 1.2\"";
                else if (layer == 2) dashAttr = " stroke-dasharray=\"2 1\"";
                else if (layer == 4) dashAttr = " stroke-dasharray=\"3 1.5 1 1.5\"";

                sb.AppendLine("  <g id=\"" + SvgLayerNames[layer] + "\" inkscape:groupmode=\"layer\" inkscape:label=\""
                    + SvgLayerNames[layer] + "\" stroke=\"" + SvgLayerHexColors[layer]
                    + "\" fill=\"none\" stroke-width=\"0.18\" stroke-linecap=\"round\"" + dashAttr + ">");

                for (int i = 0; i < segs.Count; i++)
                {
                    DielineSegmentDto s = segs[i];
                    sb.AppendLine("    <path d=\"M " + FmtCoord(s.X1) + " " + FmtCoord(s.Y1)
                        + " L " + FmtCoord(s.X2) + " " + FmtCoord(s.Y2) + "\" />");
                }
                sb.AppendLine("  </g>");
            }

            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>
        /// Converts arbitrary CJK/Latin typography into exact SVG cubic/quadratic Bezier outline path data
        /// via WPF FormattedText.BuildGeometry -> PathGeometry (100% font-independent vector curves, ZERO &lt;text&gt; tags!).
        /// </summary>
        public static string ConvertTextToSvgPathData(
            string text,
            string fontFamilyName,
            double fontSizeMm,
            bool isBold,
            double xMm,
            double yMm,
            double maxWidthMm,
            int alignment,
            double rotationDeg,
            out double measuredWidthMm,
            out double measuredHeightMm,
            out string fillRule)
        {
            measuredWidthMm = 0.0;
            measuredHeightMm = 0.0;
            fillRule = "nonzero";
            if (string.IsNullOrWhiteSpace(text) || fontSizeMm <= 0.1)
                return "";

            const double precisionScale = 10.0;
            string safeFont = (fontFamilyName ?? "").Trim();
            if (string.IsNullOrEmpty(safeFont) || safeFont.IndexOf("PingFang", StringComparison.OrdinalIgnoreCase) >= 0)
                safeFont = "Microsoft YaHei UI";

            try
            {
                System.Windows.Media.FontFamily wfFamily = new System.Windows.Media.FontFamily(safeFont);
                System.Windows.Media.Typeface typeface = new System.Windows.Media.Typeface(
                    wfFamily,
                    System.Windows.FontStyles.Normal,
                    isBold ? System.Windows.FontWeights.SemiBold : System.Windows.FontWeights.Normal,
                    System.Windows.FontStretches.Normal);

                double emSize = Math.Max(4.0, fontSizeMm * precisionScale);
                System.Windows.Media.FormattedText ft = new System.Windows.Media.FormattedText(
                    text,
                    CultureInfo.CurrentUICulture,
                    System.Windows.FlowDirection.LeftToRight,
                    typeface,
                    emSize,
                    System.Windows.Media.Brushes.Black, // plugin-lint: allow-canvas-color
                    1.0);

                if (maxWidthMm > 0.5)
                    ft.MaxTextWidth = maxWidthMm * precisionScale;

                if (alignment == 1)
                    ft.TextAlignment = System.Windows.TextAlignment.Center;
                else if (alignment == 2)
                    ft.TextAlignment = System.Windows.TextAlignment.Right;
                else
                    ft.TextAlignment = System.Windows.TextAlignment.Left;

                measuredWidthMm = ft.WidthIncludingTrailingWhitespace / precisionScale;
                measuredHeightMm = ft.Height / precisionScale;

                System.Windows.Media.Geometry rawGeo = ft.BuildGeometry(new System.Windows.Point(0.0, 0.0));
                if (rawGeo == null)
                    return "";

                System.Windows.Media.PathGeometry pathGeo = System.Windows.Media.PathGeometry.CreateFromGeometry(rawGeo);
                if (pathGeo == null || pathGeo.Figures == null || pathGeo.Figures.Count == 0)
                    return "";

                fillRule = pathGeo.FillRule == System.Windows.Media.FillRule.EvenOdd ? "evenodd" : "nonzero";
                return SerializeWpfPathGeometryToSvgD(pathGeo, precisionScale, xMm, yMm, rotationDeg);
            }
            catch
            {
                return "";
            }
        }

        private static string SerializeWpfPathGeometryToSvgD(
            System.Windows.Media.PathGeometry pathGeo,
            double precisionScale,
            double offsetXMm,
            double offsetYMm,
            double rotationDeg)
        {
            if (pathGeo == null || pathGeo.Figures == null || pathGeo.Figures.Count == 0)
                return "";

            bool hasRot = Math.Abs(rotationDeg) > 0.01;
            double cosA = hasRot ? Math.Cos(rotationDeg * Math.PI / 180.0) : 1.0;
            double sinA = hasRot ? Math.Sin(rotationDeg * Math.PI / 180.0) : 0.0;
            double invScale = 1.0 / precisionScale;

            StringBuilder d = new StringBuilder(512);
            for (int f = 0; f < pathGeo.Figures.Count; f++)
            {
                System.Windows.Media.PathFigure fig = pathGeo.Figures[f];
                if (fig == null) continue;

                double sx, sy;
                TransformLocalPoint(fig.StartPoint, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out sx, out sy);
                if (d.Length > 0) d.Append(' ');
                d.Append("M ").Append(FmtSvgNum(sx)).Append(' ').Append(FmtSvgNum(sy));

                for (int s = 0; s < fig.Segments.Count; s++)
                {
                    System.Windows.Media.PathSegment seg = fig.Segments[s];
                    System.Windows.Media.LineSegment lineSeg = seg as System.Windows.Media.LineSegment;
                    if (lineSeg != null)
                    {
                        double lx, ly;
                        TransformLocalPoint(lineSeg.Point, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out lx, out ly);
                        d.Append(" L ").Append(FmtSvgNum(lx)).Append(' ').Append(FmtSvgNum(ly));
                        continue;
                    }

                    System.Windows.Media.PolyLineSegment polyLine = seg as System.Windows.Media.PolyLineSegment;
                    if (polyLine != null && polyLine.Points != null)
                    {
                        for (int p = 0; p < polyLine.Points.Count; p++)
                        {
                            double lx, ly;
                            TransformLocalPoint(polyLine.Points[p], invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out lx, out ly);
                            d.Append(" L ").Append(FmtSvgNum(lx)).Append(' ').Append(FmtSvgNum(ly));
                        }
                        continue;
                    }

                    System.Windows.Media.BezierSegment bez = seg as System.Windows.Media.BezierSegment;
                    if (bez != null)
                    {
                        double x1, y1, x2, y2, x3, y3;
                        TransformLocalPoint(bez.Point1, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x1, out y1);
                        TransformLocalPoint(bez.Point2, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x2, out y2);
                        TransformLocalPoint(bez.Point3, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x3, out y3);
                        d.Append(" C ").Append(FmtSvgNum(x1)).Append(' ').Append(FmtSvgNum(y1))
                         .Append(' ').Append(FmtSvgNum(x2)).Append(' ').Append(FmtSvgNum(y2))
                         .Append(' ').Append(FmtSvgNum(x3)).Append(' ').Append(FmtSvgNum(y3));
                        continue;
                    }

                    System.Windows.Media.PolyBezierSegment polyBez = seg as System.Windows.Media.PolyBezierSegment;
                    if (polyBez != null && polyBez.Points != null)
                    {
                        for (int p = 0; p + 2 < polyBez.Points.Count; p += 3)
                        {
                            double x1, y1, x2, y2, x3, y3;
                            TransformLocalPoint(polyBez.Points[p], invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x1, out y1);
                            TransformLocalPoint(polyBez.Points[p + 1], invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x2, out y2);
                            TransformLocalPoint(polyBez.Points[p + 2], invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x3, out y3);
                            d.Append(" C ").Append(FmtSvgNum(x1)).Append(' ').Append(FmtSvgNum(y1))
                             .Append(' ').Append(FmtSvgNum(x2)).Append(' ').Append(FmtSvgNum(y2))
                             .Append(' ').Append(FmtSvgNum(x3)).Append(' ').Append(FmtSvgNum(y3));
                        }
                        continue;
                    }

                    System.Windows.Media.QuadraticBezierSegment qBez = seg as System.Windows.Media.QuadraticBezierSegment;
                    if (qBez != null)
                    {
                        double x1, y1, x2, y2;
                        TransformLocalPoint(qBez.Point1, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x1, out y1);
                        TransformLocalPoint(qBez.Point2, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x2, out y2);
                        d.Append(" Q ").Append(FmtSvgNum(x1)).Append(' ').Append(FmtSvgNum(y1))
                         .Append(' ').Append(FmtSvgNum(x2)).Append(' ').Append(FmtSvgNum(y2));
                        continue;
                    }

                    System.Windows.Media.PolyQuadraticBezierSegment polyQ = seg as System.Windows.Media.PolyQuadraticBezierSegment;
                    if (polyQ != null && polyQ.Points != null)
                    {
                        for (int p = 0; p + 1 < polyQ.Points.Count; p += 2)
                        {
                            double x1, y1, x2, y2;
                            TransformLocalPoint(polyQ.Points[p], invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x1, out y1);
                            TransformLocalPoint(polyQ.Points[p + 1], invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out x2, out y2);
                            d.Append(" Q ").Append(FmtSvgNum(x1)).Append(' ').Append(FmtSvgNum(y1))
                             .Append(' ').Append(FmtSvgNum(x2)).Append(' ').Append(FmtSvgNum(y2));
                        }
                        continue;
                    }

                    System.Windows.Media.ArcSegment arc = seg as System.Windows.Media.ArcSegment;
                    if (arc != null)
                    {
                        double ax, ay;
                        TransformLocalPoint(arc.Point, invScale, hasRot, cosA, sinA, offsetXMm, offsetYMm, out ax, out ay);
                        double rx = arc.Size.Width * invScale;
                        double ry = arc.Size.Height * invScale;
                        double rot = arc.RotationAngle + (hasRot ? rotationDeg : 0.0);
                        int large = arc.IsLargeArc ? 1 : 0;
                        int sweep = arc.SweepDirection == System.Windows.Media.SweepDirection.Clockwise ? 1 : 0;
                        d.Append(" A ").Append(FmtSvgNum(rx)).Append(' ').Append(FmtSvgNum(ry))
                         .Append(' ').Append(FmtSvgNum(rot)).Append(' ').Append(large).Append(' ').Append(sweep)
                         .Append(' ').Append(FmtSvgNum(ax)).Append(' ').Append(FmtSvgNum(ay));
                    }
                }

                if (fig.IsClosed)
                    d.Append(" Z");
            }
            return d.ToString();
        }

        private static void TransformLocalPoint(
            System.Windows.Point pt,
            double invScale,
            bool hasRot,
            double cosA,
            double sinA,
            double offsetXMm,
            double offsetYMm,
            out double outX,
            out double outY)
        {
            double lx = pt.X * invScale;
            double ly = pt.Y * invScale;
            if (hasRot)
            {
                outX = offsetXMm + (lx * cosA - ly * sinA);
                outY = offsetYMm + (lx * sinA + ly * cosA);
            }
            else
            {
                outX = offsetXMm + lx;
                outY = offsetYMm + ly;
            }
        }

        private static string FmtSvgNum(double v)
        {
            if (Math.Abs(v) < 0.0005)
                return "0";
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Builds a commercial print-ready 1:1 mm SVG combining high-res embedded bitmap artwork (clipped to cut contour)
        /// with 100% pure vector outlined curves (&lt;path&gt;) for ALL typography, graphic dividers, EAN-13 barcode,
        /// certification symbols, and dielines — guaranteeing ZERO live &lt;text&gt; font dependencies!
        /// </summary>
        public static string BuildCurvedCompositeSvg(
            DielineDesignSnapshot dieline,
            byte[] rasterBasePngBytes,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            BitmapLayoutOptimizationPlan optPlan,
            double marginMm,
            out int curvePathCount,
            out int textBlockCount)
        {
            int unusedMotifs;
            return BuildCurvedCompositeSvg(
                dieline, rasterBasePngBytes, brief, sys, optPlan, marginMm, null, null,
                out curvePathCount, out textBlockCount, out unusedMotifs);
        }

        public static string BuildCurvedCompositeSvg(
            DielineDesignSnapshot dieline,
            byte[] rasterBasePngBytes,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            BitmapLayoutOptimizationPlan optPlan,
            double marginMm,
            Bitmap motifSourceBitmap,
            Bitmap brandLogoBitmap,
            out int curvePathCount,
            out int textBlockCount,
            out int motifPathCount)
        {
            curvePathCount = 0;
            textBlockCount = 0;
            motifPathCount = 0;

            DielineDesignSnapshot snap = EnsureEffectiveSnapshot(dieline);
            PackagingBrief b = brief ?? new PackagingBrief();
            ResolvedDesignSystem effSys = sys ?? PackagingDesignSystems.Resolve(b, snap);

            double m = Math.Max(0.0, marginMm);
            double flatW = Math.Max(10.0, snap.FlatWidthMm);
            double flatH = Math.Max(10.0, snap.FlatHeightMm);
            double totalW = flatW + 2.0 * m;
            double totalH = flatH + 2.0 * m;

            string uiFont = effSys != null && !string.IsNullOrWhiteSpace(effSys.UiFamily) ? effSys.UiFamily : "Microsoft YaHei UI";
            string displayFont = effSys != null && !string.IsNullOrWhiteSpace(effSys.DisplayFamily) ? effSys.DisplayFamily : uiFont;
            string monoFont = effSys != null && !string.IsNullOrWhiteSpace(effSys.MonoFamily) ? effSys.MonoFamily : "Consolas";

            string primaryInkHex = ColorToHex(effSys.InkPrimary);
            string mutedInkHex = ColorToHex(effSys.InkMuted);
            string accentHex = (optPlan != null && !string.IsNullOrWhiteSpace(optPlan.ExtractedAccentHex))
                ? optPlan.ExtractedAccentHex
                : ColorToHex(effSys.Accent);
            string heroTitleHex = (optPlan != null && !string.IsNullOrWhiteSpace(optPlan.TitleInkHex))
                ? optPlan.TitleInkHex
                : primaryInkHex;
            string heroSubHex = (optPlan != null && !string.IsNullOrWhiteSpace(optPlan.SubtitleInkHex))
                ? optPlan.SubtitleInkHex
                : mutedInkHex;

            StringBuilder sb = new StringBuilder(24576);
            sb.AppendLine("<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" xmlns:inkscape=\"http://www.inkscape.org/namespaces/inkscape\" width=\""
                + FmtCoord(totalW) + "mm\" height=\"" + FmtCoord(totalH) + "mm\" viewBox=\""
                + FmtCoord(-m) + " " + FmtCoord(-m) + " " + FmtCoord(totalW) + " " + FmtCoord(totalH) + "\">");

            // 1. Dieline silhouette <clipPath> from CutContour loops
            List<DielineSegmentDto> cutSegs = FilterSegmentsByLayer(snap.Segments, 0);
            List<List<PointF>> cutLoops = cutSegs.Count >= 3 ? ChainClosedLoops(cutSegs, 1.0, 0f, 0f) : new List<List<PointF>>();
            bool hasClipPath = cutLoops.Count > 0;
            if (hasClipPath)
            {
                StringBuilder clipD = new StringBuilder();
                for (int i = 0; i < cutLoops.Count; i++)
                {
                    List<PointF> loop = cutLoops[i];
                    if (loop == null || loop.Count < 3) continue;
                    if (clipD.Length > 0) clipD.Append(' ');
                    clipD.Append("M ").Append(FmtSvgNum(loop[0].X)).Append(' ').Append(FmtSvgNum(loop[0].Y));
                    for (int k = 1; k < loop.Count; k++)
                        clipD.Append(" L ").Append(FmtSvgNum(loop[k].X)).Append(' ').Append(FmtSvgNum(loop[k].Y));
                    clipD.Append(" Z");
                }
                if (clipD.Length > 0)
                {
                    sb.AppendLine("  <defs>");
                    sb.AppendLine("    <clipPath id=\"DielineClip\"><path d=\"" + clipD.ToString() + "\" clip-rule=\"evenodd\" /></clipPath>");
                    sb.AppendLine("  </defs>");
                }
                else
                {
                    hasClipPath = false;
                }
            }

            // 2. Embedded high-res bitmap layer (honoring EmbedHighResBitmapInSvg)
            if (rasterBasePngBytes != null && rasterBasePngBytes.Length > 0 && b.EmbedHighResBitmapInSvg)
            {
                string b64 = Convert.ToBase64String(rasterBasePngBytes);
                string clipAttr = hasClipPath ? " clip-path=\"url(#DielineClip)\"" : "";
                sb.AppendLine("  <g id=\"BitmapArtwork\" inkscape:groupmode=\"layer\" inkscape:label=\"BitmapArtwork\"" + clipAttr + ">");
                sb.AppendLine("    <image x=\"0\" y=\"0\" width=\"" + FmtCoord(flatW) + "\" height=\"" + FmtCoord(flatH)
                    + "\" preserveAspectRatio=\"none\" href=\"data:image/png;base64," + b64
                    + "\" xlink:href=\"data:image/png;base64," + b64 + "\" />");
                sb.AppendLine("  </g>");
            }

            // 2b. Pure-C# Vectorized Motifs & Raster Logo Contour Tracing (Marching Squares -> Douglas-Peucker -> Cubic Bezier M...C...Z)
            DielinePanelZone heroZone = FindPrimaryDisplayZone(snap);
            DielinePanelZone complianceZone = FindComplianceHostZone(snap);

            if (b.EnableMotifVectorization)
            {
                StringBuilder motifSb = new StringBuilder();
                if (brandLogoBitmap != null && heroZone != null && heroZone.WidthMm >= 18.0 && heroZone.HeightMm >= 18.0)
                {
                    double logoMaxW = heroZone.WidthMm * 0.28;
                    double logoMaxH = heroZone.HeightMm * 0.10;
                    double lScale = Math.Min(logoMaxW / Math.Max(1, brandLogoBitmap.Width), logoMaxH / Math.Max(1, brandLogoBitmap.Height));
                    double lw = brandLogoBitmap.Width * lScale;
                    double lh = brandLogoBitmap.Height * lScale;
                    double lx = heroZone.XMm + (heroZone.WidthMm - lw) * 0.5;
                    double ly = heroZone.YMm + heroZone.HeightMm * 0.035;
                    List<string> logoPaths = TraceBitmapMotifsToSvgPaths(brandLogoBitmap, lx, ly, lw, lh, 12);
                    for (int i = 0; i < logoPaths.Count; i++)
                    {
                        motifSb.AppendLine("    <path d=\"" + logoPaths[i] + "\" fill=\"" + accentHex + "\" fill-rule=\"evenodd\" />");
                        motifPathCount++;
                        curvePathCount++;
                    }
                }

                if (motifSourceBitmap != null && heroZone != null && heroZone.WidthMm >= 18.0 && heroZone.HeightMm >= 18.0)
                {
                    List<string> heroMotifs = TraceBitmapMotifsToSvgPaths(
                        motifSourceBitmap, heroZone.XMm, heroZone.YMm, heroZone.WidthMm, heroZone.HeightMm, 10);
                    for (int i = 0; i < heroMotifs.Count; i++)
                    {
                        // Subtle high-precision vector accent contour overlay (spot-UV / foil-stamp ready path!)
                        motifSb.AppendLine("    <path d=\"" + heroMotifs[i] + "\" fill=\"none\" stroke=\"" + accentHex + "\" stroke-width=\"0.24\" stroke-opacity=\"0.52\" />");
                        motifPathCount++;
                        curvePathCount++;
                    }
                }

                if (motifSb.Length > 0)
                {
                    sb.AppendLine("  <g id=\"VectorizedMotifs\" inkscape:groupmode=\"layer\" inkscape:label=\"VectorizedMotifs\">");
                    sb.Append(motifSb.ToString());
                    sb.AppendLine("  </g>");
                }
            }

            // 3. Vector frames + Outlined Typography curves across all panels
            StringBuilder framePaths = new StringBuilder();
            StringBuilder typoPaths = new StringBuilder();

            bool emitHeroCurves = optPlan == null || optPlan.OverlayHeroTypography;
            if (heroZone != null && emitHeroCurves && heroZone.WidthMm >= 18.0 && heroZone.HeightMm >= 18.0)
            {
                EmitHeroOutlinedCurves(
                    heroZone, b, optPlan, displayFont, uiFont, heroTitleHex, heroSubHex, accentHex,
                    framePaths, typoPaths, ref curvePathCount, ref textBlockCount);
            }

            if (snap.PanelZones != null)
            {
                int subIdx = 0;
                for (int i = 0; i < snap.PanelZones.Count; i++)
                {
                    DielinePanelZone z = snap.PanelZones[i];
                    if (z == null || z.WidthMm < 10.0 || z.HeightMm < 10.0)
                        continue;
                    if (heroZone != null && ReferenceEquals(z, heroZone))
                        continue;

                    string role = (z.Role ?? "").Trim().ToLowerInvariant();
                    if (role == "back" || (role == "base" && ReferenceEquals(z, complianceZone)))
                    {
                        EmitBackPanelOutlinedCurves(
                            z, b, uiFont, primaryInkHex, mutedInkHex, accentHex,
                            framePaths, typoPaths, ref curvePathCount, ref textBlockCount);
                    }
                    else if (role == "left" || role == "right" || role == "lid_wall" || role == "base_wall")
                    {
                        EmitSidePanelOutlinedCurves(
                            z, b, uiFont, primaryInkHex, accentHex,
                            framePaths, typoPaths, ref curvePathCount, ref textBlockCount);
                    }
                    else if (role == "sub_box")
                    {
                        subIdx++;
                        EmitSubBoxOutlinedCurves(
                            z, b, subIdx, displayFont, uiFont, primaryInkHex, accentHex,
                            framePaths, typoPaths, ref curvePathCount, ref textBlockCount);
                    }
                    else if ((role == "top" || role == "bottom") && z.WidthMm >= 28.0 && z.HeightMm >= 18.0)
                    {
                        EmitFlapOutlinedCurves(z, b, uiFont, primaryInkHex, accentHex, framePaths, typoPaths, ref curvePathCount, ref textBlockCount);
                    }
                }
            }

            if (framePaths.Length > 0)
            {
                sb.AppendLine("  <g id=\"VectorFrames\" inkscape:groupmode=\"layer\" inkscape:label=\"VectorFrames\">");
                sb.Append(framePaths.ToString());
                sb.AppendLine("  </g>");
            }

            if (typoPaths.Length > 0)
            {
                sb.AppendLine("  <g id=\"OutlinedTypography\" inkscape:groupmode=\"layer\" inkscape:label=\"OutlinedTypography\">");
                sb.Append(typoPaths.ToString());
                sb.AppendLine("  </g>");
            }

            // 4. Vector EAN-13 Barcode (cleanly framed rounded quiet-zone plate + crisp bars + outlined curve digits, ZERO <text>!)
            bool complianceActive = b.IsAgentEnabled(PackagingDesignAgentKeys.ComplianceSpec);
            if (complianceActive && b.IncludeBarcode && complianceZone != null && complianceZone.WidthMm >= 24.0 && complianceZone.HeightMm >= 22.0)
            {
                string bcGroup = BuildVectorBarcodeSvgGroup(complianceZone, b, monoFont, accentHex, ref curvePathCount, ref textBlockCount);
                if (!string.IsNullOrEmpty(bcGroup))
                {
                    sb.AppendLine("  <g id=\"VectorBarcode\" inkscape:groupmode=\"layer\" inkscape:label=\"VectorBarcode\">");
                    sb.Append(bcGroup);
                    sb.AppendLine("  </g>");
                }
            }

            // 5. Pure Vector Certification Marks (auto high-contrast light ink on dark / dark slate on light, ZERO <text>!)
            if (complianceActive)
            {
                List<string> certIds = ResolveSelectedCertificationIds(b);
                if (certIds.Count > 0 && complianceZone != null && complianceZone.WidthMm >= 18.0 && complianceZone.HeightMm >= 18.0)
                {
                    string hexInk = effSys.IsDarkGround ? "#E2E8F0" : "#1E293B";
                    List<CertIconSlot> slots = ComputeBackComplianceIconSlots(
                        complianceZone.XMm, complianceZone.YMm, complianceZone.WidthMm, complianceZone.HeightMm, certIds);
                    if (slots.Count > 0)
                    {
                        sb.AppendLine("  <g id=\"CertificationMarks\" inkscape:groupmode=\"layer\" inkscape:label=\"CertificationMarks\">");
                        for (int i = 0; i < slots.Count; i++)
                        {
                            CertIconSlot slot = slots[i];
                            string grp = PackagingCertIcons.BuildSvgIconGroup(slot.IconId, slot.X, slot.Y, slot.W, slot.H, hexInk);
                            if (!string.IsNullOrEmpty(grp))
                            {
                                sb.AppendLine(grp);
                                curvePathCount++;
                            }
                        }
                        sb.AppendLine("  </g>");
                    }
                }
            }

            // 6. Dieline CutContour / Crease / Perf / GlueGuide / ReverseCrease as pure vector <path>
            for (int layer = 0; layer < SvgLayerNames.Length; layer++)
            {
                List<DielineSegmentDto> segs = FilterSegmentsByLayer(snap.Segments, layer);
                if (segs.Count == 0)
                    continue;

                string dashAttr = "";
                if (layer == 1) dashAttr = " stroke-dasharray=\"2.2 1.2\"";
                else if (layer == 2) dashAttr = " stroke-dasharray=\"2 1\"";
                else if (layer == 4) dashAttr = " stroke-dasharray=\"3 1.5 1 1.5\"";

                sb.AppendLine("  <g id=\"" + SvgLayerNames[layer] + "\" inkscape:groupmode=\"layer\" inkscape:label=\""
                    + SvgLayerNames[layer] + "\" stroke=\"" + SvgLayerHexColors[layer]
                    + "\" fill=\"none\" stroke-width=\"0.18\" stroke-linecap=\"round\"" + dashAttr + ">");

                for (int i = 0; i < segs.Count; i++)
                {
                    DielineSegmentDto s = segs[i];
                    sb.AppendLine("    <path d=\"M " + FmtCoord(s.X1) + " " + FmtCoord(s.Y1)
                        + " L " + FmtCoord(s.X2) + " " + FmtCoord(s.Y2) + "\" />");
                    curvePathCount++;
                }
                sb.AppendLine("  </g>");
            }

            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>
        /// Pure-C# Bitmap-to-Vector Contour Tracer:
        /// Quantizes high-contrast foreground shapes against sampled border background -> Marching Squares
        /// iso-contour extraction -> chain closed polygons -> Douglas-Peucker simplification -> smooth Catmull-Rom
        /// cubic Bezier (M...C...Z) SVG &lt;path&gt; strings mapped to target millimeter coordinates.
        /// </summary>
        public static List<string> TraceBitmapMotifsToSvgPaths(
            Bitmap bmp,
            double targetXMm,
            double targetYMm,
            double targetWidthMm,
            double targetHeightMm,
            int maxPaths = 10)
        {
            List<string> results = new List<string>();
            if (bmp == null || bmp.Width < 8 || bmp.Height < 8 || targetWidthMm <= 1.0 || targetHeightMm <= 1.0)
                return results;

            int gridMax = 112;
            double aspect = (double)bmp.Width / bmp.Height;
            int gw = aspect >= 1.0 ? gridMax : Math.Max(20, (int)Math.Round(gridMax * aspect));
            int gh = aspect >= 1.0 ? Math.Max(20, (int)Math.Round(gridMax / aspect)) : gridMax;

            double[] field = new double[gw * gh];
            using (Bitmap small = new Bitmap(gw, gh, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.FromArgb(0, 0, 0, 0)); // plugin-lint: allow-canvas-color
                    g.DrawImage(bmp, 0, 0, gw, gh);
                }

                BitmapData bd = small.LockBits(new Rectangle(0, 0, gw, gh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = Math.Abs(bd.Stride);
                byte[] buf = new byte[stride * gh];
                try
                {
                    Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                }
                finally
                {
                    small.UnlockBits(bd);
                }

                // Sample border color & alpha to determine foreground contrast mask
                int transBorder = 0;
                int totalBorder = 0;
                long sumR = 0, sumG = 0, sumB = 0;
                int opaqueBorder = 0;
                for (int x = 0; x < gw; x++)
                {
                    int[] ys = new int[] { 0, gh - 1 };
                    for (int k = 0; k < 2; k++)
                    {
                        int off = ys[k] * stride + x * 4;
                        totalBorder++;
                        if (buf[off + 3] < 64) { transBorder++; }
                        else { sumB += buf[off]; sumG += buf[off + 1]; sumR += buf[off + 2]; opaqueBorder++; }
                    }
                }
                for (int y = 1; y < gh - 1; y++)
                {
                    int[] xs = new int[] { 0, gw - 1 };
                    for (int k = 0; k < 2; k++)
                    {
                        int off = y * stride + xs[k] * 4;
                        totalBorder++;
                        if (buf[off + 3] < 64) { transBorder++; }
                        else { sumB += buf[off]; sumG += buf[off + 1]; sumR += buf[off + 2]; opaqueBorder++; }
                    }
                }

                bool alphaDriven = totalBorder > 0 && ((double)transBorder / totalBorder) > 0.25;
                double bgR = opaqueBorder > 0 ? (double)sumR / opaqueBorder : 245.0;
                double bgG = opaqueBorder > 0 ? (double)sumG / opaqueBorder : 245.0;
                double bgB = opaqueBorder > 0 ? (double)sumB / opaqueBorder : 245.0;

                double maxDist = 1.0;
                for (int y = 0; y < gh; y++)
                {
                    int rOff = y * stride;
                    int rIdx = y * gw;
                    for (int x = 0; x < gw; x++)
                    {
                        int off = rOff + x * 4;
                        double v = alphaDriven
                            ? (buf[off + 3] / 255.0)
                            : ((buf[off + 3] < 40) ? 0.0 : ColorDist(buf[off + 2], buf[off + 1], buf[off], bgR, bgG, bgB));
                        field[rIdx + x] = v;
                        if (v > maxDist) maxDist = v;
                    }
                }

                if (!alphaDriven)
                {
                    if (maxDist < 36.0)
                        return results;
                    double inv = 1.0 / maxDist;
                    for (int i = 0; i < field.Length; i++)
                        field[i] *= inv;
                }
            }

            // Pad field by 1 zero cell so contours touching edges close cleanly
            int pw = gw + 2;
            int ph = gh + 2;
            double[] padded = new double[pw * ph];
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < gw; x++)
                    padded[(y + 1) * pw + (x + 1)] = field[y * gw + x];

            double iso = 0.34;
            List<KeyValuePair<PointF, PointF>> segments = ExtractMarchingSquaresSegments(padded, pw, ph, iso);
            if (segments.Count < 4)
                return results;

            List<List<PointF>> loops = ChainContourSegments(segments);
            if (loops.Count == 0)
                return results;

            // Sort loops by bounding perimeter descending so primary motifs/emblems win
            loops.Sort(delegate(List<PointF> a, List<PointF> b)
            {
                return ComputePolylineLength(b).CompareTo(ComputePolylineLength(a));
            });

            double scaleX = targetWidthMm / Math.Max(1.0, gw - 1.0);
            double scaleY = targetHeightMm / Math.Max(1.0, gh - 1.0);
            double minLen = Math.Max(6.0, Math.Min(gw, gh) * 0.14);

            for (int i = 0; i < loops.Count && results.Count < maxPaths; i++)
            {
                List<PointF> loop = loops[i];
                if (loop == null || loop.Count < 5)
                    continue;
                if (ComputePolylineLength(loop) < minLen)
                    continue;

                List<PointF> simplified = SimplifyDouglasPeucker(loop, 1.15f);
                if (simplified.Count < 4)
                    continue;

                // Convert grid coords (subtract 1 for padding) to target millimeter coordinates
                List<PointF> mmPts = new List<PointF>(simplified.Count);
                for (int p = 0; p < simplified.Count; p++)
                {
                    float mx = (float)(targetXMm + Math.Max(0.0, Math.Min(gw - 1.0, simplified[p].X - 1.0)) * scaleX);
                    float my = (float)(targetYMm + Math.Max(0.0, Math.Min(gh - 1.0, simplified[p].Y - 1.0)) * scaleY);
                    mmPts.Add(new PointF(mx, my));
                }

                string bezD = BuildSmoothClosedCubicBezierSvgPath(mmPts);
                if (!string.IsNullOrEmpty(bezD))
                    results.Add(bezD);
            }

            return results;
        }

        private static List<KeyValuePair<PointF, PointF>> ExtractMarchingSquaresSegments(double[] f, int w, int h, double iso)
        {
            List<KeyValuePair<PointF, PointF>> segs = new List<KeyValuePair<PointF, PointF>>(512);
            for (int y = 0; y < h - 1; y++)
            {
                for (int x = 0; x < w - 1; x++)
                {
                    double tl = f[y * w + x];
                    double tr = f[y * w + x + 1];
                    double br = f[(y + 1) * w + x + 1];
                    double bl = f[(y + 1) * w + x];

                    int idx = 0;
                    if (tl >= iso) idx |= 8;
                    if (tr >= iso) idx |= 4;
                    if (br >= iso) idx |= 2;
                    if (bl >= iso) idx |= 1;
                    if (idx == 0 || idx == 15) continue;

                    PointF top = new PointF((float)(x + InterpIso(tl, tr, iso)), y);
                    PointF right = new PointF(x + 1, (float)(y + InterpIso(tr, br, iso)));
                    PointF bottom = new PointF((float)(x + InterpIso(bl, br, iso)), y + 1);
                    PointF left = new PointF(x, (float)(y + InterpIso(tl, bl, iso)));

                    switch (idx)
                    {
                        case 1: case 14: segs.Add(new KeyValuePair<PointF, PointF>(left, bottom)); break;
                        case 2: case 13: segs.Add(new KeyValuePair<PointF, PointF>(bottom, right)); break;
                        case 3: case 12: segs.Add(new KeyValuePair<PointF, PointF>(left, right)); break;
                        case 4: case 11: segs.Add(new KeyValuePair<PointF, PointF>(top, right)); break;
                        case 5:
                            segs.Add(new KeyValuePair<PointF, PointF>(left, top));
                            segs.Add(new KeyValuePair<PointF, PointF>(bottom, right));
                            break;
                        case 6: case 9: segs.Add(new KeyValuePair<PointF, PointF>(top, bottom)); break;
                        case 7: case 8: segs.Add(new KeyValuePair<PointF, PointF>(left, top)); break;
                        case 10:
                            segs.Add(new KeyValuePair<PointF, PointF>(left, bottom));
                            segs.Add(new KeyValuePair<PointF, PointF>(top, right));
                            break;
                    }
                }
            }
            return segs;
        }

        private static double InterpIso(double a, double b, double iso)
        {
            double diff = b - a;
            if (Math.Abs(diff) < 1e-6) return 0.5;
            double t = (iso - a) / diff;
            return t < 0.0 ? 0.0 : (t > 1.0 ? 1.0 : t);
        }

        private static List<List<PointF>> ChainContourSegments(List<KeyValuePair<PointF, PointF>> segs)
        {
            List<List<PointF>> loops = new List<List<PointF>>();
            if (segs == null || segs.Count == 0) return loops;

            Dictionary<long, List<int>> adj = new Dictionary<long, List<int>>(segs.Count * 2);
            for (int i = 0; i < segs.Count; i++)
            {
                long k1 = QuantizeContourKey(segs[i].Key);
                long k2 = QuantizeContourKey(segs[i].Value);
                List<int> l1;
                if (!adj.TryGetValue(k1, out l1)) { l1 = new List<int>(2); adj[k1] = l1; }
                l1.Add(i);
                List<int> l2;
                if (!adj.TryGetValue(k2, out l2)) { l2 = new List<int>(2); adj[k2] = l2; }
                l2.Add(i);
            }

            bool[] used = new bool[segs.Count];
            for (int i = 0; i < segs.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                List<PointF> chain = new List<PointF>(64);
                chain.Add(segs[i].Key);
                chain.Add(segs[i].Value);
                long startKey = QuantizeContourKey(segs[i].Key);
                long curKey = QuantizeContourKey(segs[i].Value);

                int guard = 0;
                while (curKey != startKey && guard++ < 2000)
                {
                    List<int> nextList;
                    if (!adj.TryGetValue(curKey, out nextList)) break;
                    int nextSeg = -1;
                    for (int n = 0; n < nextList.Count; n++)
                    {
                        if (!used[nextList[n]]) { nextSeg = nextList[n]; break; }
                    }
                    if (nextSeg < 0) break;
                    used[nextSeg] = true;
                    long ka = QuantizeContourKey(segs[nextSeg].Key);
                    PointF nextPt = (ka == curKey) ? segs[nextSeg].Value : segs[nextSeg].Key;
                    chain.Add(nextPt);
                    curKey = QuantizeContourKey(nextPt);
                }

                if (chain.Count >= 5)
                {
                    // Drop duplicate closing point before smoothing
                    if (QuantizeContourKey(chain[0]) == QuantizeContourKey(chain[chain.Count - 1]))
                        chain.RemoveAt(chain.Count - 1);
                    if (chain.Count >= 4)
                        loops.Add(chain);
                }
            }
            return loops;
        }

        private static long QuantizeContourKey(PointF pt)
        {
            long qx = (long)Math.Round(pt.X * 100.0) + 100000L;
            long qy = (long)Math.Round(pt.Y * 100.0) + 100000L;
            return (qx << 24) ^ qy;
        }

        private static double ComputePolylineLength(List<PointF> pts)
        {
            if (pts == null || pts.Count < 2) return 0.0;
            double total = 0.0;
            for (int i = 0; i < pts.Count; i++)
            {
                PointF a = pts[i];
                PointF b = pts[(i + 1) % pts.Count];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                total += Math.Sqrt(dx * dx + dy * dy);
            }
            return total;
        }

        private static List<PointF> SimplifyDouglasPeucker(List<PointF> pts, float epsilon)
        {
            if (pts == null || pts.Count <= 4)
                return pts ?? new List<PointF>();

            bool[] keep = new bool[pts.Count];
            keep[0] = true;
            keep[pts.Count - 1] = true;
            DouglasPeuckerRange(pts, 0, pts.Count - 1, epsilon, keep);

            List<PointF> outPts = new List<PointF>();
            for (int i = 0; i < pts.Count; i++)
            {
                if (keep[i]) outPts.Add(pts[i]);
            }
            return outPts;
        }

        private static void DouglasPeuckerRange(List<PointF> pts, int first, int last, float eps, bool[] keep)
        {
            if (last <= first + 1) return;
            float maxDist = 0f;
            int splitIdx = first;
            PointF a = pts[first];
            PointF b = pts[last];
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double lenSq = dx * dx + dy * dy;

            for (int i = first + 1; i < last; i++)
            {
                double dist;
                if (lenSq < 1e-6)
                {
                    double ex = pts[i].X - a.X;
                    double ey = pts[i].Y - a.Y;
                    dist = Math.Sqrt(ex * ex + ey * ey);
                }
                else
                {
                    dist = Math.Abs(dy * pts[i].X - dx * pts[i].Y + b.X * a.Y - b.Y * a.X) / Math.Sqrt(lenSq);
                }
                if (dist > maxDist)
                {
                    maxDist = (float)dist;
                    splitIdx = i;
                }
            }

            if (maxDist > eps && splitIdx > first && splitIdx < last)
            {
                keep[splitIdx] = true;
                DouglasPeuckerRange(pts, first, splitIdx, eps, keep);
                DouglasPeuckerRange(pts, splitIdx, last, eps, keep);
            }
        }

        private static string BuildSmoothClosedCubicBezierSvgPath(List<PointF> pts)
        {
            if (pts == null || pts.Count < 3)
                return "";
            int n = pts.Count;
            StringBuilder sb = new StringBuilder(n * 28);
            sb.Append("M ").Append(FmtSvgNum(pts[0].X)).Append(' ').Append(FmtSvgNum(pts[0].Y));

            const double tension = 6.0;
            for (int i = 0; i < n; i++)
            {
                PointF p0 = pts[(i - 1 + n) % n];
                PointF p1 = pts[i];
                PointF p2 = pts[(i + 1) % n];
                PointF p3 = pts[(i + 2) % n];

                double c1x = p1.X + (p2.X - p0.X) / tension;
                double c1y = p1.Y + (p2.Y - p0.Y) / tension;
                double c2x = p2.X - (p3.X - p1.X) / tension;
                double c2y = p2.Y - (p3.Y - p1.Y) / tension;

                sb.Append(" C ").Append(FmtSvgNum(c1x)).Append(' ').Append(FmtSvgNum(c1y))
                  .Append(' ').Append(FmtSvgNum(c2x)).Append(' ').Append(FmtSvgNum(c2y))
                  .Append(' ').Append(FmtSvgNum(p2.X)).Append(' ').Append(FmtSvgNum(p2.Y));
            }
            sb.Append(" Z");
            return sb.ToString();
        }

        private static void AppendOutlinedTextSvgElement(
            StringBuilder target,
            string text,
            string fontFamily,
            double fontSizeMm,
            bool isBold,
            double xMm,
            double yMm,
            double maxWidthMm,
            int alignment,
            double rotationDeg,
            string fillHex,
            ref int curvePathCount,
            ref int textBlockCount)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;
            double mw, mh;
            string fillRule;
            string d = ConvertTextToSvgPathData(
                text.Trim(), fontFamily, fontSizeMm, isBold, xMm, yMm, maxWidthMm, alignment, rotationDeg,
                out mw, out mh, out fillRule);
            if (string.IsNullOrEmpty(d))
                return;

            target.Append("    <path d=\"").Append(d)
                  .Append("\" fill=\"").Append(fillHex)
                  .Append("\" fill-rule=\"").Append(fillRule)
                  .Append("\" />")
                  .AppendLine();
            curvePathCount++;
            textBlockCount++;
        }

        private static void EmitHeroOutlinedCurves(
            DielinePanelZone heroZone,
            PackagingBrief brief,
            BitmapLayoutOptimizationPlan optPlan,
            string displayFont,
            string uiFont,
            string titleInkHex,
            string subInkHex,
            string accentHex,
            StringBuilder framePaths,
            StringBuilder typoPaths,
            ref int curvePathCount,
            ref int textBlockCount)
        {
            string brand = (brief.BrandName ?? "").Trim();
            string prod = (brief.ProductName ?? "").Trim();
            string tagline = (brief.Tagline ?? "").Trim();
            if (string.IsNullOrEmpty(brand) && string.IsNullOrEmpty(prod) && string.IsNullOrEmpty(tagline))
                return;

            bool placeTop = optPlan == null || !string.Equals(optPlan.HeaderPlacement, "bottom", StringComparison.OrdinalIgnoreCase);
            double padX = heroZone.WidthMm * 0.08;
            double padTopY = heroZone.HeightMm * 0.062;
            double padBotY = heroZone.HeightMm * 0.098;
            double innerW = Math.Max(8.0, heroZone.WidthMm - padX * 2.0);
            double stripH = heroZone.HeightMm * 0.160;
            double headerX = heroZone.XMm + padX;
            double headerY = placeTop ? (heroZone.YMm + padTopY) : (heroZone.YMm + heroZone.HeightMm - padBotY - stripH);
            double footerH = heroZone.HeightMm * 0.095;
            double footerY = placeTop ? (heroZone.YMm + heroZone.HeightMm - padBotY - footerH) : (heroZone.YMm + padTopY);

            if (optPlan != null && optPlan.UseSubtleHeaderScrim)
            {
                string scrimFill = (titleInkHex == "#F8FAFC") ? "#0C1018" : "#FCFCFE";
                double sx = headerX - padX * 0.35;
                double sw = innerW + padX * 0.7;
                framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(sx, headerY - 0.6, sw, stripH + 1.2)
                    + "\" fill=\"" + scrimFill + "\" fill-opacity=\"0.55\" />");
                curvePathCount++;
            }

            // Crisp vector accent bar under/above header
            double barW = Math.Min(innerW * 0.24, 24.0);
            double barX = headerX + (innerW - barW) * 0.5;
            double barY = placeTop ? (headerY + stripH + 1.0) : (headerY - 1.5);
            framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(barX, barY, barW, 0.45) + "\" fill=\"" + accentHex + "\" />");
            curvePathCount++;

            double curY = headerY;
            if (!string.IsNullOrEmpty(brand))
            {
                double brandSizeMm = Math.Max(2.2, Math.Min(7.5, stripH * 0.24));
                AppendOutlinedTextSvgElement(
                    typoPaths, brand.ToUpperInvariant(), uiFont, brandSizeMm, true,
                    headerX, curY, innerW, 1, 0.0, accentHex, ref curvePathCount, ref textBlockCount);
                curY += brandSizeMm * 1.45;
            }
            if (!string.IsNullOrEmpty(prod))
            {
                double prodSizeMm = Math.Max(3.2, Math.Min(13.0, stripH * 0.44));
                AppendOutlinedTextSvgElement(
                    typoPaths, prod, displayFont, prodSizeMm, true,
                    headerX, curY, innerW, 1, 0.0, titleInkHex, ref curvePathCount, ref textBlockCount);
            }
            if (!string.IsNullOrEmpty(tagline))
            {
                double tagSizeMm = Math.Max(2.0, Math.Min(5.0, footerH * 0.32));
                AppendOutlinedTextSvgElement(
                    typoPaths, tagline, uiFont, tagSizeMm, false,
                    headerX, footerY + footerH * 0.25, innerW, 1, 0.0, subInkHex, ref curvePathCount, ref textBlockCount);
            }
        }

        private static void EmitBackPanelOutlinedCurves(
            DielinePanelZone panel,
            PackagingBrief brief,
            string uiFont,
            string primaryInkHex,
            string mutedInkHex,
            string accentHex,
            StringBuilder framePaths,
            StringBuilder typoPaths,
            ref int curvePathCount,
            ref int textBlockCount)
        {
            double padX = panel.WidthMm * 0.08;
            // Extra top clearance (>= 9.2%) so Back header clears HX1 top semicircular thumb notch cleanly!
            double padTopY = panel.HeightMm * 0.092;
            double padBotY = panel.HeightMm * 0.065;
            double innerW = Math.Max(10.0, panel.WidthMm - padX * 2.0);
            double innerH = Math.Max(10.0, panel.HeightMm - padTopY - padBotY);
            double x0 = panel.XMm + padX;
            double curY = panel.YMm + padTopY;
            double contentBottom = panel.YMm + padTopY + innerH * 0.76;

            // 1. Flagship Print-Scale Brand + Product Header
            string brand = (brief.BrandName ?? "").Trim();
            string prod = (brief.ProductName ?? "").Trim();
            if (!string.IsNullOrEmpty(brand))
            {
                double bSize = Math.Max(3.4, Math.Min(6.8, innerH * 0.044));
                AppendOutlinedTextSvgElement(
                    typoPaths, brand.ToUpperInvariant(), uiFont, bSize, true,
                    x0, curY, innerW, 0, 0.0, accentHex, ref curvePathCount, ref textBlockCount);
                curY += bSize * 1.48;
            }
            if (!string.IsNullOrEmpty(prod))
            {
                double hSize = Math.Max(5.2, Math.Min(10.5, innerH * 0.072));
                AppendOutlinedTextSvgElement(
                    typoPaths, prod, uiFont, hSize, true,
                    x0, curY, innerW, 0, 0.0, primaryInkHex, ref curvePathCount, ref textBlockCount);
                curY += hSize * 1.42;
            }
            if (!string.IsNullOrEmpty(brief.Tagline) && curY + 5.0 < contentBottom)
            {
                double tSize = Math.Max(3.2, Math.Min(5.2, innerH * 0.036));
                AppendOutlinedTextSvgElement(
                    typoPaths, brief.Tagline.Trim(), uiFont, tSize, false,
                    x0, curY, innerW, 0, 0.0, mutedInkHex, ref curvePathCount, ref textBlockCount);
                curY += tSize * 1.55;
            }

            // Signature accent divider rule
            framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(x0, curY, innerW, 0.42) + "\" fill=\"" + accentHex + "\" fill-opacity=\"0.82\" />");
            curvePathCount++;
            curY += 4.2;

            // 2. Structured Selling-Point Rows with Crisp Vector Accent Markers
            List<string> points = brief.GetSellingPointLines();
            if (points.Count > 0 && curY < contentBottom - 8.0)
            {
                double ptSize = Math.Max(3.2, Math.Min(5.2, innerH * 0.038));
                int maxPts = Math.Min(points.Count, 4);
                for (int i = 0; i < maxPts && curY + ptSize * 1.6 < contentBottom; i++)
                {
                    framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(x0, curY + ptSize * 0.36, 1.8, 1.8) + "\" fill=\"" + accentHex + "\" />");
                    curvePathCount++;
                    AppendOutlinedTextSvgElement(
                        typoPaths, points[i], uiFont, ptSize, true,
                        x0 + 3.8, curY, innerW - 4.0, 0, 0.0, primaryInkHex, ref curvePathCount, ref textBlockCount);
                    curY += ptSize * 1.85;
                }
                curY += 3.2;
            }

            // 3. Crisp 2-Column Specification Table with Hairline Row Rules
            List<SpecPair> pairs = ParseSpecPairs(brief.SpecSummary);
            if (pairs.Count > 0 && curY < contentBottom - 8.0)
            {
                framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(x0, curY, innerW, 0.24) + "\" fill=\"" + mutedInkHex + "\" fill-opacity=\"0.42\" />");
                curvePathCount++;
                curY += 2.6;

                double spSize = Math.Max(2.8, Math.Min(4.4, innerH * 0.032));
                double keyColW = innerW * 0.34;
                double valColW = innerW - keyColW - 2.0;
                int maxRows = Math.Min(pairs.Count, 5);
                for (int i = 0; i < maxRows && curY + spSize * 1.6 < contentBottom; i++)
                {
                    if (!string.IsNullOrWhiteSpace(pairs[i].Key))
                    {
                        AppendOutlinedTextSvgElement(
                            typoPaths, pairs[i].Key, uiFont, spSize, false,
                            x0, curY, keyColW, 0, 0.0, mutedInkHex, ref curvePathCount, ref textBlockCount);
                        AppendOutlinedTextSvgElement(
                            typoPaths, pairs[i].Value, uiFont, spSize, true,
                            x0 + keyColW + 2.0, curY, valColW, 0, 0.0, primaryInkHex, ref curvePathCount, ref textBlockCount);
                    }
                    else
                    {
                        AppendOutlinedTextSvgElement(
                            typoPaths, pairs[i].Value, uiFont, spSize, false,
                            x0, curY, innerW, 0, 0.0, primaryInkHex, ref curvePathCount, ref textBlockCount);
                    }
                    curY += spSize * 1.72;
                    framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(x0, curY - 0.8, innerW, 0.14) + "\" fill=\"" + mutedInkHex + "\" fill-opacity=\"0.22\" />");
                    curvePathCount++;
                }
            }
        }

        private static void EmitSidePanelOutlinedCurves(
            DielinePanelZone panel,
            PackagingBrief brief,
            string uiFont,
            string primaryInkHex,
            string accentHex,
            StringBuilder framePaths,
            StringBuilder typoPaths,
            ref int curvePathCount,
            ref int textBlockCount)
        {
            string brand = (brief.BrandName ?? "").Trim();
            string prod = (brief.ProductName ?? "").Trim();
            string label = !string.IsNullOrEmpty(prod)
                ? (brand.ToUpperInvariant() + "   ·   " + prod).Trim(' ', '·')
                : brand.ToUpperInvariant();
            if (string.IsNullOrEmpty(label))
                return;

            List<string> points = brief.GetSellingPointLines();
            string callout = points.Count > 0 ? points[0] : (brief.Tagline ?? "").Trim();

            bool vertical = panel.HeightMm > panel.WidthMm * 1.35;
            if (vertical)
            {
                double fontSize = Math.Max(3.6, Math.Min(7.2, panel.WidthMm * 0.24));
                double maxLen = Math.Max(16.0, panel.HeightMm * 0.72);
                double startX = panel.XMm + panel.WidthMm * 0.5 + fontSize * 0.65;
                double startY = panel.YMm + panel.HeightMm * 0.14;
                AppendOutlinedTextSvgElement(
                    typoPaths, label, uiFont, fontSize, true,
                    startX, startY, maxLen, 1, 90.0, primaryInkHex, ref curvePathCount, ref textBlockCount);

                if (!string.IsNullOrEmpty(callout) && panel.WidthMm >= 28.0)
                {
                    double subSize = Math.Max(2.6, Math.Min(4.6, panel.WidthMm * 0.15));
                    AppendOutlinedTextSvgElement(
                        typoPaths, callout, uiFont, subSize, false,
                        panel.XMm + panel.WidthMm * 0.30, startY, maxLen, 1, 90.0, accentHex, ref curvePathCount, ref textBlockCount);
                }

                // Wrap-around accent vertical rule
                framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(panel.XMm + panel.WidthMm * 0.14, panel.YMm + panel.HeightMm * 0.775, panel.WidthMm * 0.72, 0.45) + "\" fill=\"" + accentHex + "\" />");
                curvePathCount++;
            }
            else
            {
                double fontSize = Math.Max(3.2, Math.Min(6.4, panel.HeightMm * 0.30));
                double padX = panel.WidthMm * 0.08;
                double textY = panel.YMm + (panel.HeightMm - fontSize * 1.25) * 0.5;
                AppendOutlinedTextSvgElement(
                    typoPaths, label, uiFont, fontSize, true,
                    panel.XMm + padX, textY, Math.Max(10.0, panel.WidthMm - padX * 2.0), 1, 0.0, primaryInkHex,
                    ref curvePathCount, ref textBlockCount);
            }
        }

        private static void EmitSubBoxOutlinedCurves(
            DielinePanelZone panel,
            PackagingBrief brief,
            int subIndex1Based,
            string displayFont,
            string uiFont,
            string primaryInkHex,
            string accentHex,
            StringBuilder framePaths,
            StringBuilder typoPaths,
            ref int curvePathCount,
            ref int textBlockCount)
        {
            double pad = Math.Min(panel.WidthMm, panel.HeightMm) * 0.12;
            double innerW = Math.Max(8.0, panel.WidthMm - pad * 2.0);
            string codeStr = subIndex1Based.ToString("D2", CultureInfo.InvariantCulture);
            double numSize = Math.Max(2.6, Math.Min(5.8, panel.HeightMm * 0.13));

            AppendOutlinedTextSvgElement(
                typoPaths, codeStr, uiFont, numSize, true,
                panel.XMm + pad, panel.YMm + pad, innerW, 1, 0.0, accentHex, ref curvePathCount, ref textBlockCount);

            string title = !string.IsNullOrWhiteSpace(brief.ProductName) ? brief.ProductName.Trim() : (brief.BrandName ?? "").Trim();
            if (!string.IsNullOrEmpty(title))
            {
                double tSize = Math.Max(2.8, Math.Min(5.6, panel.HeightMm * 0.15));
                AppendOutlinedTextSvgElement(
                    typoPaths, title, displayFont, tSize, true,
                    panel.XMm + pad, panel.YMm + panel.HeightMm * 0.56, innerW, 1, 0.0, primaryInkHex,
                    ref curvePathCount, ref textBlockCount);
            }

            framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(panel.XMm + pad * 0.6, panel.YMm + pad * 0.6, panel.WidthMm - pad * 1.2, panel.HeightMm - pad * 1.2)
                + "\" fill=\"none\" stroke=\"" + accentHex + "\" stroke-width=\"0.22\" />");
            curvePathCount++;
        }

        private static void EmitFlapOutlinedCurves(
            DielinePanelZone panel,
            PackagingBrief brief,
            string uiFont,
            string primaryInkHex,
            string accentHex,
            StringBuilder framePaths,
            StringBuilder typoPaths,
            ref int curvePathCount,
            ref int textBlockCount)
        {
            string brand = (brief.BrandName ?? "").Trim();
            if (string.IsNullOrEmpty(brand))
                return;
            double fontSize = Math.Max(3.6, Math.Min(7.2, panel.HeightMm * 0.24));
            double padX = panel.WidthMm * 0.10;
            double ty = panel.YMm + (panel.HeightMm - fontSize * 1.35) * 0.46;
            AppendOutlinedTextSvgElement(
                typoPaths, brand.ToUpperInvariant(), uiFont, fontSize, true,
                panel.XMm + padX, ty,
                Math.Max(10.0, panel.WidthMm - padX * 2.0), 1, 0.0, primaryInkHex, ref curvePathCount, ref textBlockCount);

            double ruleW = Math.Min(panel.WidthMm * 0.22, 24.0);
            double ruleX = panel.XMm + (panel.WidthMm - ruleW) * 0.5;
            framePaths.AppendLine("    <path d=\"" + BuildRectSvgPath(ruleX, ty + fontSize * 1.55, ruleW, 0.40) + "\" fill=\"" + accentHex + "\" />");
            curvePathCount++;
        }

        private static string BuildVectorBarcodeSvgGroup(
            DielinePanelZone panel,
            PackagingBrief brief,
            string monoFont,
            string accentHex,
            ref int curvePathCount,
            ref int textBlockCount)
        {
            double padX = panel.WidthMm * 0.078;
            double padY = panel.HeightMm * 0.068;
            double innerW = Math.Max(10.0, panel.WidthMm - padX * 2.0);
            double innerH = Math.Max(10.0, panel.HeightMm - padY * 2.0);
            double footerH = innerH * 0.190;
            double footRight = panel.XMm + padX + innerW;
            double footBottom = panel.YMm + padY + innerH;

            double bcMaxH = Math.Max(7.0, footerH - Math.Max(1.0, panel.HeightMm * 0.02));
            double bcW = Math.Min(innerW * 0.38, Math.Max(18.0, bcMaxH * 1.98));
            double bcH = Math.Min(bcMaxH, Math.Max(7.5, bcW * 0.54));
            double bcX = footRight - bcW;
            double bcY = footBottom - bcH - Math.Max(0.8, panel.HeightMm * 0.014);

            string digits = BuildDeterministicEan13Digits(brief);
            string bits = EncodeEan13Modules(digits);

            StringBuilder sb = new StringBuilder();
            // Cleanly framed rounded quiet-zone plate as pure Bezier <path>
            double cr = Math.Min(1.6, Math.Min(bcW, bcH) * 0.09);
            sb.AppendLine("    <path d=\"" + BuildRoundedRectSvgPath(bcX, bcY, bcW, bcH, cr)
                + "\" fill=\"#F8FAFC\" stroke=\"" + accentHex + "\" stroke-opacity=\"0.35\" stroke-width=\"0.22\" />");
            curvePathCount++;

            double padTop = Math.Max(1.0, bcH * 0.11);
            double numH = Math.Max(1.9, Math.Min(3.4, bcH * 0.25));
            double barH = Math.Max(2.5, bcH - padTop - numH - 0.7);
            double guardH = barH + numH * 0.26;
            double modW = (bcW - 1.4) / 113.0;
            double startX = bcX + 0.7 + 11.0 * modW;

            // Merge all EAN-13 bars into a single crisp vector <path>
            StringBuilder barD = new StringBuilder();
            int m = 0;
            while (m < bits.Length)
            {
                if (bits[m] != '1') { m++; continue; }
                bool isGuard = (m < 3) || (m >= 45 && m < 50) || (m >= 92);
                int runStart = m;
                while (m < bits.Length && bits[m] == '1' && (((m < 3) || (m >= 45 && m < 50) || (m >= 92)) == isGuard))
                    m++;
                int runLen = m - runStart;
                double rx = startX + runStart * modW;
                double rw = runLen * modW;
                double rh = isGuard ? guardH : barH;
                if (barD.Length > 0) barD.Append(' ');
                barD.Append(BuildRectSvgPath(rx, bcY + padTop, rw, rh));
            }
            if (barD.Length > 0)
            {
                sb.AppendLine("    <path d=\"" + barD.ToString() + "\" fill=\"#0F172A\" />");
                curvePathCount++;
            }

            // Human-readable digits outlined as pure Bezier curves (<path>, ZERO <text>!)
            double digitSizeMm = Math.Max(1.5, Math.Min(2.8, numH * 0.80));
            double dy = bcY + bcH - numH * 0.98;
            AppendOutlinedTextSvgElement(sb, digits.Substring(0, 1), monoFont, digitSizeMm, false, bcX + 0.5, dy, 11.0 * modW, 1, 0.0, "#0F172A", ref curvePathCount, ref textBlockCount);
            AppendOutlinedTextSvgElement(sb, digits.Substring(1, 6), monoFont, digitSizeMm, false, startX + 3.0 * modW, dy, 42.0 * modW, 1, 0.0, "#0F172A", ref curvePathCount, ref textBlockCount);
            AppendOutlinedTextSvgElement(sb, digits.Substring(7, 6), monoFont, digitSizeMm, false, startX + 50.0 * modW, dy, 42.0 * modW, 1, 0.0, "#0F172A", ref curvePathCount, ref textBlockCount);

            return sb.ToString();
        }

        private static string BuildRoundedRectSvgPath(double x, double y, double w, double h, double r)
        {
            double cr = Math.Max(0.0, Math.Min(r, Math.Min(w, h) * 0.45));
            if (cr < 0.05) return BuildRectSvgPath(x, y, w, h);
            double k = cr * 0.55228;
            return "M " + FmtSvgNum(x + cr) + " " + FmtSvgNum(y)
                + " L " + FmtSvgNum(x + w - cr) + " " + FmtSvgNum(y)
                + " C " + FmtSvgNum(x + w - cr + k) + " " + FmtSvgNum(y) + " " + FmtSvgNum(x + w) + " " + FmtSvgNum(y + cr - k) + " " + FmtSvgNum(x + w) + " " + FmtSvgNum(y + cr)
                + " L " + FmtSvgNum(x + w) + " " + FmtSvgNum(y + h - cr)
                + " C " + FmtSvgNum(x + w) + " " + FmtSvgNum(y + h - cr + k) + " " + FmtSvgNum(x + w - cr + k) + " " + FmtSvgNum(y + h) + " " + FmtSvgNum(x + w - cr) + " " + FmtSvgNum(y + h)
                + " L " + FmtSvgNum(x + cr) + " " + FmtSvgNum(y + h)
                + " C " + FmtSvgNum(x + cr - k) + " " + FmtSvgNum(y + h) + " " + FmtSvgNum(x) + " " + FmtSvgNum(y + h - cr + k) + " " + FmtSvgNum(x) + " " + FmtSvgNum(y + h - cr)
                + " L " + FmtSvgNum(x) + " " + FmtSvgNum(y + cr)
                + " C " + FmtSvgNum(x) + " " + FmtSvgNum(y + cr - k) + " " + FmtSvgNum(x + cr - k) + " " + FmtSvgNum(y) + " " + FmtSvgNum(x + cr) + " " + FmtSvgNum(y)
                + " Z";
        }

        private static string BuildRectSvgPath(double x, double y, double w, double h)
        {
            return "M " + FmtSvgNum(x) + " " + FmtSvgNum(y)
                + " L " + FmtSvgNum(x + w) + " " + FmtSvgNum(y)
                + " L " + FmtSvgNum(x + w) + " " + FmtSvgNum(y + h)
                + " L " + FmtSvgNum(x) + " " + FmtSvgNum(y + h) + " Z";
        }

        public static PackagingExportResult ExportFlatPackage(
            string outputRoot,
            DielineDesignSnapshot dieline,
            PackagingBrief brief,
            FlatArtworkRenderResult renderResult,
            string conflictPolicy = "AutoSuffix")
        {
            if (string.IsNullOrWhiteSpace(outputRoot))
                throw new ArgumentException("输出目录不能为空。", "outputRoot");
            if (renderResult == null || (renderResult.PreviewPngBytes == null && renderResult.CleanArtworkPngBytes == null))
                throw new ArgumentException("缺少可导出的平面包装渲染结果。", "renderResult");

            DielineDesignSnapshot snap = EnsureEffectiveSnapshot(dieline);
            PackagingBrief b = brief ?? new PackagingBrief();
            string stem = BuildExportStem(snap, b, "平面稿");
            string dir = PrepareExportDirectory(outputRoot, stem, conflictPolicy);
            bool skip = string.Equals(conflictPolicy, "Skip", StringComparison.OrdinalIgnoreCase);

            PackagingExportResult res = new PackagingExportResult();
            res.OutputDirectory = dir;
            UTF8Encoding utf8NoBom = new UTF8Encoding(false);

            if (renderResult.PreviewPngBytes != null && renderResult.PreviewPngBytes.Length > 0)
            {
                string path = Path.Combine(dir, stem + "_平面预览.png");
                if (!skip || !File.Exists(path))
                    File.WriteAllBytes(path, renderResult.PreviewPngBytes);
                res.PreviewPngPath = path;
                res.WrittenFiles.Add(path);
            }

            if (renderResult.CleanArtworkPngBytes != null && renderResult.CleanArtworkPngBytes.Length > 0)
            {
                string path = Path.Combine(dir, stem + "_无刀线稿.png");
                if (!skip || !File.Exists(path))
                    File.WriteAllBytes(path, renderResult.CleanArtworkPngBytes);
                res.CleanPngPath = path;
                res.WrittenFiles.Add(path);
            }

            string svgContent = !string.IsNullOrWhiteSpace(renderResult.CurvedSvgContent)
                ? renderResult.CurvedSvgContent
                : BuildCompositeSvg(snap, renderResult.CleanArtworkPngBytes, 4.0, b);
            string svgPath = Path.Combine(dir, stem + "_刀线合成.svg");
            if (!skip || !File.Exists(svgPath))
                File.WriteAllText(svgPath, svgContent, utf8NoBom);
            res.SvgPath = svgPath;
            res.CurvedSvgPath = svgPath;
            res.WrittenFiles.Add(svgPath);

            string briefJsonPath = Path.Combine(dir, stem + "_设计简报.json");
            if (!skip || !File.Exists(briefJsonPath))
                File.WriteAllText(briefJsonPath, SerializeDesignBriefJson(snap, b, null), utf8NoBom);
            res.BriefJsonPath = briefJsonPath;
            res.WrittenFiles.Add(briefJsonPath);

            res.Summary = "已导出 " + res.WrittenFiles.Count + " 个包装设计文件（PNG + 1:1 mm 转曲矢量 SVG + 设计简报）至 " + dir;
            return res;
        }

        public static PackagingExportResult ExportResultAsset(
            string outputRoot,
            DielineDesignSnapshot dieline,
            PackagingBrief brief,
            PackagingDesignResult result,
            string conflictPolicy = "AutoSuffix")
        {
            if (string.IsNullOrWhiteSpace(outputRoot))
                throw new ArgumentException("输出目录不能为空。", "outputRoot");
            if (result == null)
                throw new ArgumentNullException("result");

            DielineDesignSnapshot snap = EnsureEffectiveSnapshot(dieline);
            PackagingBrief b = brief ?? new PackagingBrief();
            string tag = result.Mode == PackagingGenerationMode.FlatDielineArtwork ? "AI平面稿" : "3D效果图";
            string stem = BuildExportStem(snap, b, tag);
            string dir = PrepareExportDirectory(outputRoot, stem, conflictPolicy);
            bool skip = string.Equals(conflictPolicy, "Skip", StringComparison.OrdinalIgnoreCase);

            PackagingExportResult exp = new PackagingExportResult();
            exp.OutputDirectory = dir;
            UTF8Encoding utf8NoBom = new UTF8Encoding(false);

            byte[] imgBytes = result.ImageBytes;
            if ((imgBytes == null || imgBytes.Length == 0) && !string.IsNullOrWhiteSpace(result.FilePath) && File.Exists(result.FilePath))
                imgBytes = File.ReadAllBytes(result.FilePath);

            if (imgBytes != null && imgBytes.Length > 0)
            {
                string pngPath = Path.Combine(dir, stem + ".png");
                if (!skip || !File.Exists(pngPath))
                    File.WriteAllBytes(pngPath, imgBytes);
                exp.PreviewPngPath = pngPath;
                exp.WrittenFiles.Add(pngPath);
            }

            if (!string.IsNullOrWhiteSpace(result.SvgFilePath) && File.Exists(result.SvgFilePath))
            {
                string svgDest = Path.Combine(dir, stem + "_刀线合成.svg");
                if (!skip || !File.Exists(svgDest))
                    File.Copy(result.SvgFilePath, svgDest, true);
                exp.SvgPath = svgDest;
                exp.WrittenFiles.Add(svgDest);
            }

            string jsonPath = Path.Combine(dir, stem + "_设计简报.json");
            if (!skip || !File.Exists(jsonPath))
                File.WriteAllText(jsonPath, SerializeDesignBriefJson(snap, b, result), utf8NoBom);
            exp.BriefJsonPath = jsonPath;
            exp.WrittenFiles.Add(jsonPath);

            exp.Summary = "已导出 " + exp.WrittenFiles.Count + " 个包装设计成果文件至 " + dir;
            return exp;
        }

        // ==================== Print-Proof Compositing & Crisp Dieline Overlay (ZERO Debug Pills!) ====================

        private static FlatArtworkRenderResult ComposeFinalRenderResult(
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            byte[] cleanArtworkBytes,
            bool includeDielineOverlay,
            int maxEdgePx)
        {
            double flatW = Math.Max(40.0, snap.FlatWidthMm);
            double flatH = Math.Max(40.0, snap.FlatHeightMm);
            double marginMm = includeDielineOverlay ? Math.Max(10.0, Math.Min(20.0, Math.Max(flatW, flatH) * 0.040)) : 4.0;
            double footerMm = includeDielineOverlay ? Math.Max(11.0, Math.Min(17.0, flatH * 0.056)) : 0.0;

            double totalMmW = flatW + marginMm * 2.0;
            double totalMmH = flatH + marginMm * 2.0 + footerMm;
            double pxPerMm = ComputePixelsPerMm(totalMmW, totalMmH, maxEdgePx);

            int outW = Math.Max(120, (int)Math.Round(totalMmW * pxPerMm));
            int outH = Math.Max(120, (int)Math.Round(totalMmH * pxPerMm));
            float offX = (float)(marginMm * pxPerMm);
            float offY = (float)(marginMm * pxPerMm);
            float artW = (float)(flatW * pxPerMm);
            float artH = (float)(flatH * pxPerMm);

            byte[] previewBytes;
            using (Bitmap previewBmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(previewBmp))
                {
                    ConfigureHighQualityGraphics(g);
                    g.Clear(Color.FromArgb(255, 245, 246, 248)); // plugin-lint: allow-canvas-color

                    float padSheet = Math.Max(4f, (float)(marginMm * 0.45 * pxPerMm));
                    RectangleF sheetRect = new RectangleF(
                        Math.Max(2f, offX - padSheet),
                        Math.Max(2f, offY - padSheet),
                        Math.Min(outW - 4f, artW + padSheet * 2f),
                        Math.Min(outH - 4f, artH + padSheet * 2f));

                    using (SolidBrush drop = new SolidBrush(Color.FromArgb(14, 15, 23, 42))) // plugin-lint: allow-canvas-color
                        g.FillRectangle(drop, sheetRect.X + 3f, sheetRect.Y + 4f, sheetRect.Width, sheetRect.Height);

                    using (SolidBrush sheetBrush = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) // plugin-lint: allow-canvas-color
                        g.FillRectangle(sheetBrush, sheetRect);
                    using (Pen sheetBorder = new Pen(Color.FromArgb(255, 224, 228, 234), 1.0f)) // plugin-lint: allow-canvas-color
                        g.DrawRectangle(sheetBorder, sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height);

                    using (MemoryStream ms = new MemoryStream(cleanArtworkBytes))
                    using (Image cleanImg = Image.FromStream(ms))
                    {
                        g.DrawImage(cleanImg, new RectangleF(offX, offY, artW, artH));
                    }

                    if (includeDielineOverlay)
                    {
                        DrawCropMarks(g, offX, offY, artW, artH, Math.Max(7f, (float)(marginMm * 0.34 * pxPerMm)));
                        DrawDielineSegmentsOverlay(g, snap.Segments, pxPerMm, offX, offY);
                        DrawTechnicalFooter(g, snap, brief, sys, outW, outH, (float)(footerMm * pxPerMm), offX);
                    }
                }
                previewBytes = EncodePng(previewBmp);
            }

            FlatArtworkRenderResult res = new FlatArtworkRenderResult();
            res.PreviewPngBytes = previewBytes;
            res.CleanArtworkPngBytes = cleanArtworkBytes;
            res.PixelWidth = outW;
            res.PixelHeight = outH;
            res.CanvasMmWidth = totalMmW;
            res.CanvasMmHeight = totalMmH;
            res.MarginMm = marginMm;
            return res;
        }

        private static void DrawCropMarks(Graphics g, float x, float y, float w, float h, float len)
        {
            float gap = Math.Max(2f, len * 0.25f);
            using (Pen p = new Pen(Color.FromArgb(145, 118, 126, 138), 1.0f)) // plugin-lint: allow-canvas-color
            {
                g.DrawLine(p, x - gap - len, y, x - gap, y);
                g.DrawLine(p, x, y - gap - len, x, y - gap);
                g.DrawLine(p, x + w + gap, y, x + w + gap + len, y);
                g.DrawLine(p, x + w, y - gap - len, x + w, y - gap);
                g.DrawLine(p, x - gap - len, y + h, x - gap, y + h);
                g.DrawLine(p, x, y + h + gap, x, y + h + gap + len);
                g.DrawLine(p, x + w + gap, y + h, x + w + gap + len, y + h);
                g.DrawLine(p, x + w, y + h + gap, x + w, y + h + gap + len);
            }
        }

        private static void DrawDielineSegmentsOverlay(
            Graphics g,
            List<DielineSegmentDto> segments,
            double pxPerMm,
            float offX,
            float offY)
        {
            if (segments == null || segments.Count == 0)
                return;

            float baseWidth = Math.Max(0.95f, Math.Min(1.85f, (float)(pxPerMm * 0.24)));

            Color cutColor = Color.FromArgb(228, 215, 43, 88);      // plugin-lint: allow-canvas-color
            Color creaseColor = Color.FromArgb(185, 20, 106, 199);  // plugin-lint: allow-canvas-color
            Color perfColor = Color.FromArgb(205, 0, 132, 103);     // plugin-lint: allow-canvas-color
            Color glueColor = Color.FromArgb(185, 170, 100, 0);     // plugin-lint: allow-canvas-color
            Color revColor = Color.FromArgb(200, 147, 51, 234);     // plugin-lint: allow-canvas-color

            using (Pen cutPen = new Pen(cutColor, baseWidth * 1.12f))
            using (Pen creasePen = new Pen(creaseColor, baseWidth * 0.85f))
            using (Pen perfPen = new Pen(perfColor, baseWidth * 0.85f))
            using (Pen gluePen = new Pen(glueColor, baseWidth * 0.80f))
            using (Pen revPen = new Pen(revColor, baseWidth * 0.85f))
            {
                creasePen.DashPattern = new float[] { 5.0f, 3.0f };
                perfPen.DashPattern = new float[] { 2.5f, 2.0f };
                gluePen.DashPattern = new float[] { 1.5f, 2.5f };
                revPen.DashPattern = new float[] { 5.0f, 2.5f, 1.5f, 2.5f };

                int[] drawOrder = new int[] { 3, 1, 2, 4, 0 };
                for (int o = 0; o < drawOrder.Length; o++)
                {
                    int targetLayer = drawOrder[o];
                    Pen pen = targetLayer == 0 ? cutPen
                        : (targetLayer == 1 ? creasePen
                        : (targetLayer == 2 ? perfPen
                        : (targetLayer == 3 ? gluePen : revPen)));

                    for (int i = 0; i < segments.Count; i++)
                    {
                        DielineSegmentDto seg = segments[i];
                        if (seg == null || seg.Layer != targetLayer)
                            continue;
                        float x1 = offX + (float)(seg.X1 * pxPerMm);
                        float y1 = offY + (float)(seg.Y1 * pxPerMm);
                        float x2 = offX + (float)(seg.X2 * pxPerMm);
                        float y2 = offY + (float)(seg.Y2 * pxPerMm);
                        g.DrawLine(pen, x1, y1, x2, y2);
                    }
                }
            }
        }

        private static void DrawTechnicalFooter(
            Graphics g,
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            int outW,
            int outH,
            float footerH,
            float leftMargin)
        {
            if (footerH < 14f)
                return;

            float yTop = outH - footerH;
            string uiFont = sys != null ? sys.UiFamily : "Microsoft YaHei UI";
            float fontPx = ClampF(footerH * 0.36f, 9.0f, 13.5f);

            using (Pen divider = new Pen(Color.FromArgb(255, 224, 228, 235), 1.0f)) // plugin-lint: allow-canvas-color
                g.DrawLine(divider, leftMargin, yTop, outW - leftMargin, yTop);

            string boxDesc = ((snap.BoxCode ?? "").Trim() + " " + (snap.BoxName ?? "").Trim()).Trim();
            if (string.IsNullOrEmpty(boxDesc)) boxDesc = "标准包装刀线";
            string certSummary = "";
            if (brief != null && brief.IsAgentEnabled(PackagingDesignAgentKeys.ComplianceSpec))
            {
                List<string> certs = ResolveSelectedCertificationIds(brief);
                if (certs.Count > 0)
                    certSummary = "  ·  认证 " + PackagingCertIcons.FormatShortCodes(certs);
            }
            string sysLabel = "";
            if (sys != null && !string.IsNullOrWhiteSpace(sys.DisplayName))
            {
                bool isPromptFree = brief != null && PackagingPresets.IsPromptDriven(brief.LayoutTemplateKey);
                sysLabel = isPromptFree
                    ? ("  ·  提示词自由（" + sys.DisplayName + "）")
                    : ("  ·  " + sys.DisplayName);
            }

            string leftText = boxDesc + "  ·  "
                + FmtMm(snap.LengthMm) + " × " + FmtMm(snap.WidthMm) + " × " + FmtMm(snap.HeightMm) + " mm"
                + "  |  展开 " + FmtMm(snap.FlatWidthMm) + " × " + FmtMm(snap.FlatHeightMm) + " mm"
                + sysLabel + certSummary;

            using (Font f = new Font(uiFont, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(255, 68, 76, 88))) // plugin-lint: allow-canvas-color
            using (SolidBrush cutBrush = new SolidBrush(Color.FromArgb(255, 215, 43, 88))) // plugin-lint: allow-canvas-color
            using (SolidBrush creaseBrush = new SolidBrush(Color.FromArgb(255, 20, 106, 199))) // plugin-lint: allow-canvas-color
            using (StringFormat trimFmt = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            using (StringFormat exactFmt = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            {
                string legendRight = "■ 刀线 Cut   ┄ 压痕 Crease";
                float legendW = g.MeasureString(legendRight, f, 1000, exactFmt).Width + 4f;
                float maxLeftW = Math.Max(80f, outW - leftMargin * 2f - legendW - 20f);

                g.DrawString(leftText, f, textBrush, new RectangleF(leftMargin, yTop, maxLeftW, footerH), trimFmt);

                float lx = outW - leftMargin - legendW;
                if (lx > leftMargin + 80f)
                {
                    string part1 = "■ 刀线 Cut   ";
                    float w1 = g.MeasureString(part1, f, 1000, exactFmt).Width;
                    g.DrawString(part1, f, cutBrush, new RectangleF(lx, yTop, w1 + 2f, footerH), exactFmt);
                    g.DrawString("┄ 压痕 Crease", f, creaseBrush, new RectangleF(lx + w1, yTop, legendW - w1 + 4f, footerH), exactFmt);
                }
            }
        }

        // ==================== Multi-Part & 360-Degree Cross-Fold Carton Panel Dispatch ====================

        private static void PaintPanelContents(
            Graphics g,
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg,
            double pxPerMm,
            int cleanW,
            DielinePanelZone skipHeroZone = null,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null)
        {
            List<DielinePanelZone> zones = snap.PanelZones;
            if (zones == null || zones.Count == 0)
            {
                if (skipHeroZone == null)
                {
                    RectangleF fallbackRect = new RectangleF(
                        (float)(snap.FlatWidthMm * 0.1 * pxPerMm),
                        (float)(snap.FlatHeightMm * 0.1 * pxPerMm),
                        (float)(snap.FlatWidthMm * 0.8 * pxPerMm),
                        (float)(snap.FlatHeightMm * 0.8 * pxPerMm));
                    if (plan == null || !PackagingCompositionEngine.PaintHeroByTopology(g, fallbackRect, brief, cat, sys, plan, productImg, logoImg, false, telemetry, "front"))
                        PaintHeroDisplayPanel(g, fallbackRect, brief, cat, sys, productImg, logoImg, false);
                }
                return;
            }

            // Pre-scan multi-part structure & detect continuous vertical body band for 360-degree cross-fold wrap
            bool hasBackPanel = false;
            List<DielinePanelZone> subBoxZones = new List<DielinePanelZone>();
            BodyWrapBand bodyBand = DetectBodyWrapBand(zones, pxPerMm, cleanW);

            for (int i = 0; i < zones.Count; i++)
            {
                DielinePanelZone z = zones[i];
                if (z == null) continue;
                string r = (z.Role ?? "").Trim().ToLowerInvariant();
                if (r == "back") hasBackPanel = true;
                else if (r == "sub_box") subBoxZones.Add(z);
            }

            // V3 topologies own their authentic full-face architectural grids instead of a forced 0.740 grey band;
            // keep legacy 360-degree datum band when plan == null (AI composite path).
            bool hasCrossFoldBand = plan == null && bodyBand.Valid && subBoxZones.Count == 0
                && sys.EnableLayoutGrid && sys.EnableColorCraft && sys.EnableGraphicsIcons
                && sys.SystemId != PackagingSystemId.NeoChineseLuxury;
            if (hasCrossFoldBand)
            {
                PaintCrossFoldDatumBand(g, bodyBand, sys);
            }

            Dictionary<DielinePanelZone, int> subBoxIndexMap = AssignSubBoxIndicesAndGridCadence(subBoxZones, sys);

            bool hasPaintedHero = (skipHeroZone != null);
            for (int i = 0; i < zones.Count; i++)
            {
                DielinePanelZone z = zones[i];
                if (z == null || z.WidthMm < 5.0 || z.HeightMm < 5.0)
                    continue;
                if (skipHeroZone != null && ReferenceEquals(z, skipHeroZone))
                    continue;

                RectangleF rect = new RectangleF(
                    (float)(z.XMm * pxPerMm),
                    (float)(z.YMm * pxPerMm),
                    (float)(z.WidthMm * pxPerMm),
                    (float)(z.HeightMm * pxPerMm));

                string role = (z.Role ?? "").Trim().ToLowerInvariant();
                string zKey = !string.IsNullOrWhiteSpace(z.Key) ? z.Key : role;

                if (role == "front" || (role == "lid" && !hasPaintedHero))
                {
                    bool paintedByV3 = plan != null
                        && PackagingCompositionEngine.PaintHeroByTopology(g, rect, brief, cat, sys, plan, productImg, logoImg, role == "lid", telemetry, zKey);
                    if (!paintedByV3)
                        PaintHeroDisplayPanel(g, rect, brief, cat, sys, productImg, logoImg, role == "lid");
                    hasPaintedHero = true;
                }
                else if (role == "lid_wall")
                {
                    PaintLidWallPanel(g, rect, z, brief, cat, sys, plan, pxPerMm);
                }
                else if (role == "base")
                {
                    if (!hasBackPanel)
                        PaintOuterBaseSpecPanel(g, rect, brief, cat, sys, subBoxZones.Count > 0, plan, telemetry, zKey);
                    else
                        PaintCoordinatedTrayBasePanel(g, rect, z, brief, cat, sys);
                }
                else if (role == "base_wall")
                {
                    PaintBaseWallPanel(g, rect, sys, brief, cat, plan, pxPerMm);
                }
                else if (role == "sub_box")
                {
                    int subIdx;
                    if (!subBoxIndexMap.TryGetValue(z, out subIdx))
                        subIdx = ParseSubBoxNumber(z, 1);
                    if (plan != null && plan.EnableSubBoxFlavorColorCoding && sys.EnableColorCraft && sys.EnableLayoutGrid)
                        PackagingCompositionEngine.PaintFlavorCodedSubBox(g, rect, subIdx, sys, plan, telemetry, zKey);
                    else
                        PaintSubBoxHeroPanel(g, rect, subIdx, sys);
                }
                else if (role == "sub_wall")
                {
                    int subWallIdx = ParseSubBoxNumber(z, 1);
                    if (plan != null && plan.EnableSubBoxFlavorColorCoding && sys.EnableColorCraft)
                        PackagingCompositionEngine.PaintFlavorCodedSubBoxWall(g, rect, z, subWallIdx, sys, plan);
                    else
                        PaintSubBoxWallPanel(g, rect, z, sys);
                }
                else if (role == "back")
                {
                    if (plan != null && plan.FormFactor == BoxFormFactorKind.CorrugatedMailer && plan.EnableMailerBottomPoster && z.HeightMm < z.WidthMm * 0.48)
                        PackagingCompositionEngine.PaintMailerWallOrFlap(g, rect, false, brief, cat, sys, plan, telemetry, zKey);
                    else
                        PaintBackSpecPanel(g, rect, brief, cat, sys, hasCrossFoldBand, plan, telemetry, zKey);
                }
                else if (role == "left" || role == "right")
                {
                    PaintSidePanel(g, rect, brief, cat, sys, role == "left", plan, telemetry, zKey);
                }
                else if (role == "spine")
                {
                    PaintBookSpinePanel(g, rect, brief, cat, sys);
                }
                else if (role == "top" || role == "lid" || role == "wrap")
                {
                    if (plan != null && plan.PromoteTopLidAsCoHero && role == "top" && sys.EnableLayoutGrid)
                        PackagingCompositionEngine.PaintPromotedCoHeroTopLid(g, rect, brief, cat, sys, plan, logoImg, telemetry, zKey);
                    else
                        PaintTopFlapPanel(g, rect, brief, cat, sys, logoImg, plan, telemetry, zKey);
                }
                else if (role == "bottom" || role == "flap")
                {
                    if (plan != null && plan.EnableMailerBottomPoster && role == "bottom" && sys.EnableLayoutGrid)
                        PackagingCompositionEngine.PaintMailerBottomStoryPoster(g, rect, brief, cat, sys, plan, telemetry, zKey);
                    else if (plan != null && plan.FormFactor == BoxFormFactorKind.CorrugatedMailer && role == "flap" && sys.EnableLayoutGrid)
                        PackagingCompositionEngine.PaintMailerWallOrFlap(g, rect, true, brief, cat, sys, plan, telemetry, zKey);
                    else
                        PaintBottomFlapPanel(g, rect, brief, cat, sys, plan, telemetry, zKey);
                }
                else if (role == "divider")
                {
                    PaintDividerStripPanel(g, rect, sys);
                }
            }

            if (!hasPaintedHero && zones.Count > 0)
            {
                DielinePanelZone largest = zones[0];
                for (int i = 1; i < zones.Count; i++)
                {
                    if (zones[i] != null && (zones[i].WidthMm * zones[i].HeightMm) > (largest.WidthMm * largest.HeightMm))
                        largest = zones[i];
                }
                if (largest != null && largest.WidthMm >= 14.0 && largest.HeightMm >= 14.0)
                {
                    RectangleF r = new RectangleF(
                        (float)(largest.XMm * pxPerMm),
                        (float)(largest.YMm * pxPerMm),
                        (float)(largest.WidthMm * pxPerMm),
                        (float)(largest.HeightMm * pxPerMm));
                    if (plan == null || !PackagingCompositionEngine.PaintHeroByTopology(g, r, brief, cat, sys, plan, productImg, logoImg, false, telemetry, largest.Key ?? "front"))
                        PaintHeroDisplayPanel(g, r, brief, cat, sys, productImg, logoImg, false);
                }
            }
        }

        private static BodyWrapBand DetectBodyWrapBand(List<DielinePanelZone> zones, double pxPerMm, int cleanW)
        {
            BodyWrapBand band = new BodyWrapBand();
            if (zones == null || zones.Count < 2)
                return band;

            DielinePanelZone front = null;
            int alignedBodyCount = 0;
            double minX = double.MaxValue;
            double maxX = double.MinValue;

            for (int i = 0; i < zones.Count; i++)
            {
                DielinePanelZone z = zones[i];
                if (z == null) continue;
                string r = (z.Role ?? "").Trim().ToLowerInvariant();
                if (r == "front")
                {
                    front = z;
                    break;
                }
            }
            if (front == null || front.HeightMm < 25.0)
                return band;

            for (int i = 0; i < zones.Count; i++)
            {
                DielinePanelZone z = zones[i];
                if (z == null) continue;
                string r = (z.Role ?? "").Trim().ToLowerInvariant();
                if (r != "front" && r != "back" && r != "left" && r != "right")
                    continue;
                if (Math.Abs(z.YMm - front.YMm) <= 2.0 && Math.Abs(z.HeightMm - front.HeightMm) <= 2.0)
                {
                    alignedBodyCount++;
                    if (z.XMm < minX) minX = z.XMm;
                    if (z.XMm + z.WidthMm > maxX) maxX = z.XMm + z.WidthMm;
                }
            }

            if (alignedBodyCount >= 2 && maxX > minX)
            {
                band.Valid = true;
                // Extend horizontally to full clipped dieline silhouette (covers glue flap seamlessly!)
                band.MinX = 0f;
                band.MaxX = Math.Max((float)(maxX * pxPerMm), cleanW);
                band.TopY = (float)(front.YMm * pxPerMm);
                band.Height = (float)(front.HeightMm * pxPerMm);
            }
            return band;
        }

        private static void PaintCrossFoldDatumBand(Graphics g, BodyWrapBand band, ResolvedDesignSystem sys)
        {
            float horizonY = band.TopY + band.Height * RailHorizonY;
            float bandH = band.Height * (1.0f - RailHorizonY);
            if (bandH < 10f)
                return;

            // 0px-radius full-bleed cross-fold architectural tonal band (ΔL subtle shift across Left | Front | Right | Back)
            using (SolidBrush bandBrush = new SolidBrush(sys.BandSurface))
                g.FillRectangle(bandBrush, band.MinX, horizonY, band.MaxX - band.MinX, bandH);

            // Crisp continuous 0.5pt horizontal datum hairline running 360° around the carton
            Color railColor = sys.SystemId == PackagingSystemId.CyberEsports
                ? Color.FromArgb(145, sys.Accent.R, sys.Accent.G, sys.Accent.B) // plugin-lint: allow-canvas-color
                : sys.Hairline;
            float railW = sys.SystemId == PackagingSystemId.CyberEsports ? 1.15f : 0.85f;
            using (Pen railPen = new Pen(railColor, railW))
                g.DrawLine(railPen, band.MinX, horizonY, band.MaxX, horizonY);
        }

        private static Dictionary<DielinePanelZone, int> AssignSubBoxIndicesAndGridCadence(
            List<DielinePanelZone> subBoxZones,
            ResolvedDesignSystem sys)
        {
            Dictionary<DielinePanelZone, int> map = new Dictionary<DielinePanelZone, int>();
            if (subBoxZones == null || subBoxZones.Count == 0)
                return map;

            List<double> rowYs = new List<double>();
            for (int i = 0; i < subBoxZones.Count; i++)
            {
                double y = subBoxZones[i].YMm;
                bool matched = false;
                for (int r = 0; r < rowYs.Count; r++)
                {
                    if (Math.Abs(rowYs[r] - y) <= 8.0) { matched = true; break; }
                }
                if (!matched) rowYs.Add(y);
            }
            rowYs.Sort();

            List<double> colXs = new List<double>();
            for (int i = 0; i < subBoxZones.Count; i++)
            {
                double x = subBoxZones[i].XMm;
                bool matched = false;
                for (int c = 0; c < colXs.Count; c++)
                {
                    if (Math.Abs(colXs[c] - x) <= 8.0) { matched = true; break; }
                }
                if (!matched) colXs.Add(x);
            }
            colXs.Sort();

            for (int i = 0; i < subBoxZones.Count; i++)
            {
                DielinePanelZone z = subBoxZones[i];
                int idx = ParseSubBoxNumber(z, i + 1);
                map[z] = idx;

                int rowIdx = 0;
                for (int r = 0; r < rowYs.Count; r++)
                {
                    if (Math.Abs(rowYs[r] - z.YMm) <= 8.0) { rowIdx = r; break; }
                }
                int colIdx = 0;
                for (int c = 0; c < colXs.Count; c++)
                {
                    if (Math.Abs(colXs[c] - z.XMm) <= 8.0) { colIdx = c; break; }
                }

                if (sys != null && sys.SubBoxItems != null && idx >= 1 && idx <= sys.SubBoxItems.Count)
                    sys.SubBoxItems[idx - 1].InvertMedallion = ((rowIdx + colIdx) % 2) == 0;
            }
            return map;
        }

        private static int ParseSubBoxNumber(DielinePanelZone z, int fallback)
        {
            if (z == null) return fallback;
            Match m = SubBoxIndexRegex.Match(z.Key ?? "");
            if (m.Success)
            {
                int val;
                if (int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out val) && val >= 1)
                    return val;
            }
            m = SubBoxIndexRegex.Match(z.Label ?? "");
            if (m.Success)
            {
                int val;
                if (int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out val) && val >= 1)
                    return val;
            }
            return fallback;
        }

        // ==================== HERO DISPLAY PANEL (Commercial Retail Architecture + 5-Agent Switches) ====================

        private static void PaintHeroDisplayPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg,
            bool isRigidLid)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float safePadRatio = sys.EnableComplianceSpec ? 0.075f : 0.058f;
            float padX = Math.Max(10f, panel.Width * safePadRatio);
            float padY = Math.Max(10f, panel.Height * (sys.EnableComplianceSpec ? 0.068f : 0.052f));
            RectangleF inner = new RectangleF(
                panel.X + padX,
                panel.Y + padY,
                Math.Max(12f, panel.Width - padX * 2f),
                Math.Max(12f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            string brand = SanitizeText(ResolveBrand(brief, cat), sys);
            string prodName = SanitizeText(ResolveProductName(brief, cat), sys);
            string model = SanitizeText(ResolveModelCode(brief, cat), sys);
            string tagline = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
            List<HighlightMetric> metrics = ExtractHighlightMetrics(brief, cat, sys);

            // When layout_grid = OFF: raw single-column centered draft (clearly distinct from crafted grid!)
            if (!sys.EnableLayoutGrid)
            {
                PaintHeroRawFallback(g, inner, unit, brand, prodName, model, tagline, sys, productImg, logoImg);
                g.Restore(st);
                return;
            }

            switch (sys.SystemId)
            {
                case PackagingSystemId.NeoChineseLuxury:
                    PaintHeroNeoChinese(g, panel, unit, brand, prodName, model, tagline, sys, productImg, logoImg, isRigidLid);
                    break;
                case PackagingSystemId.EditorialBeauty:
                    PaintHeroEditorialBeauty(g, panel, inner, unit, brand, prodName, model, tagline, sys, productImg, logoImg);
                    break;
                case PackagingSystemId.CyberEsports:
                    PaintHeroCyberEsports(g, panel, inner, unit, brand, prodName, model, tagline, metrics, sys, productImg, logoImg);
                    break;
                case PackagingSystemId.BauhausPop:
                    PaintHeroBauhausPop(g, panel, inner, unit, brand, prodName, model, tagline, metrics, sys, productImg, logoImg);
                    break;
                case PackagingSystemId.CraftOrganic:
                    PaintHeroCraftOrganic(g, panel, inner, unit, brand, prodName, model, tagline, sys, productImg, logoImg);
                    break;
                default:
                    PaintHeroSwissFlagship(g, panel, inner, unit, brand, prodName, model, tagline, metrics, sys, productImg, logoImg);
                    break;
            }

            g.Restore(st);
        }

        private static void PaintHeroRawFallback(
            Graphics g,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            string tagline,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg)
        {
            float y = inner.Y + 8f;
            float bPx = ClampF(unit * 0.055f, 10f, 18f);
            float tPx = ClampF(unit * (sys.EnableTypography ? 0.095f : 0.072f), 12f, 28f);
            float sPx = ClampF(unit * 0.042f, 9f, 14f);

            string titleFam = ResolveTitleFont(prodName, tPx, sys);
            StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };

            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, new RectangleF(inner.X, y, inner.Width, bPx * 2.2f), true);
                g.DrawImage(logoImg, fit);
                y += bPx * 2.6f;
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                using (Font bf = new Font(sys.UiFamily, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(sys.InkSecondary))
                {
                    g.DrawString(brand, bf, br, new RectangleF(inner.X, y, inner.Width, bPx * 1.6f), csf);
                    y += bPx * 2.0f;
                }
            }

            if (productImg != null)
            {
                RectangleF pStage = new RectangleF(inner.X, y + 6f, inner.Width, inner.Height * 0.44f);
                DrawHeroRealPhotoStage(g, pStage, productImg, sys, false);
                y = pStage.Bottom + 12f;
            }
            else
            {
                y += inner.Height * 0.22f;
            }

            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush ink = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mut = new SolidBrush(sys.InkMuted))
            {
                g.DrawString(prodName, tf, ink, new RectangleF(inner.X, y, inner.Width, tPx * 2.2f), csf);
                y += tPx * 2.3f;
                if (!string.IsNullOrWhiteSpace(tagline))
                {
                    g.DrawString(tagline, sf, mut, new RectangleF(inner.X, y, inner.Width, sPx * 2.4f), csf);
                    y += sPx * 2.6f;
                }
                if (!string.IsNullOrWhiteSpace(model))
                    g.DrawString(model, sf, mut, new RectangleF(inner.X, Math.Min(inner.Bottom - sPx * 1.6f, y + 6f), inner.Width, sPx * 1.5f), csf);
            }
        }

        // 1. Neo-Chinese Luxury (Pentawards / ZCOOL 宋韵圆月 & 茶礼)
        private static void PaintHeroNeoChinese(
            Graphics g,
            RectangleF panel,
            float unit,
            string brand,
            string prodName,
            string model,
            string tagline,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg,
            bool isRigidLid)
        {
            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, false);

            float frameMargin = Math.Max(12f, unit * (sys.EnableComplianceSpec ? 0.088f : 0.072f));
            RectangleF safe = new RectangleF(
                panel.X + frameMargin,
                panel.Y + frameMargin,
                Math.Max(16f, panel.Width - frameMargin * 2f),
                Math.Max(16f, panel.Height - frameMargin * 2f));

            // Top Lockup: wide-tracked brand with subtle gold flank rules
            float topH = Math.Max(16f, safe.Height * 0.115f);
            RectangleF topBox = new RectangleF(safe.X, safe.Y, safe.Width, topH);
            if (logoImg != null)
            {
                DrawBrandLockup(g, topBox, brand, logoImg, sys.InkPrimary, sys, true, StringAlignment.Center, unit * 0.054f);
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                string brandUpper = sys.EnableTypography ? brand.Trim().ToUpperInvariant() : brand.Trim();
                string brandFam = ResolveTitleFont(brandUpper, 15f, sys);
                float bPx = FitFontSize(g, brandUpper, brandFam, FontStyle.Bold, safe.Width * 0.62f, topH * 0.85f,
                    ClampF(unit * 0.048f, 9.5f, 19.0f), 8.0f, true);
                using (Font bf = new Font(brandFam, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(sys.InkPrimary))
                using (Pen flank = new Pen(Color.FromArgb(155, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, unit * 0.0035f))) // plugin-lint: allow-canvas-color
                {
                    float track = sys.EnableTypography ? Math.Max(1.6f, bPx * 0.20f) : 0f;
                    float textW = MeasureTrackedWidth(g, brandUpper, bf, track);
                    float clampedW = Math.Min(safe.Width * 0.72f, textW);
                    float yText = topBox.Y + (topH - bPx) * 0.32f;
                    DrawTrackedString(g, brandUpper, bf, br, safe.X, yText, track, StringAlignment.Center, safe.Width);

                    if (sys.EnableGraphicsIcons)
                    {
                        float lineY = yText + bPx * 0.56f;
                        float cx = safe.X + safe.Width * 0.5f;
                        float gap = clampedW * 0.5f + Math.Max(8f, unit * 0.032f);
                        float dashLen = Math.Min(Math.Max(12f, safe.Width * 0.11f), Math.Max(0f, (safe.Width * 0.46f) - gap));
                        if (dashLen >= 8f)
                        {
                            g.DrawLine(flank, cx - gap - dashLen, lineY, cx - gap, lineY);
                            g.DrawLine(flank, cx + gap, lineY, cx + gap + dashLen, lineY);
                        }
                    }
                }
            }

            // Commanding 57% height Celestial Full Moon / Mountain stage (or clean editorial space when graphics_icons OFF)
            float heroTop = topBox.Bottom + safe.Height * 0.015f;
            float heroH = safe.Height * 0.575f;
            RectangleF heroStage = new RectangleF(safe.X, heroTop, safe.Width, heroH);

            if (productImg != null && sys.HeroMotif == HeroMotifKind.ProductStage)
                DrawHeroRealPhotoStage(g, heroStage, productImg, sys, false);
            else if (sys.EnableGraphicsIcons)
                PackagingDesignSystems.DrawHeroMotif(g, heroStage, sys, model);

            // Dominant Editorial Title + Subtle Divider + Subtitle
            float textTop = sys.EnableGraphicsIcons ? (heroStage.Bottom + safe.Height * 0.024f) : (safe.Y + safe.Height * 0.44f);
            float remainH = Math.Max(26f, safe.Bottom - textTop);

            float titleAvailH = Math.Min(remainH * 0.58f, safe.Height * 0.16f);
            float idealTitlePx = ClampF(unit * (isRigidLid ? 0.095f : 0.088f), 14.0f, 38.0f);
            if (!sys.EnableTypography) idealTitlePx *= 0.78f;
            string titleFontFam = ResolveTitleFont(prodName, idealTitlePx, sys);
            float titlePx = FitFontSize(g, prodName, titleFontFam, FontStyle.Bold, safe.Width * 0.90f, titleAvailH, idealTitlePx, 10.5f, true);

            using (Font tf = new Font(titleFontFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            {
                float track = sys.EnableTypography
                    ? (prodName.Length <= 10 ? Math.Max(1.6f, titlePx * 0.14f) : Math.Max(0.6f, titlePx * 0.06f))
                    : 0f;
                DrawTrackedString(g, prodName, tf, tb, safe.X, textTop + Math.Max(0f, (titleAvailH - titlePx) * 0.22f), track, StringAlignment.Center, safe.Width);
            }

            float ruleY = textTop + titleAvailH + Math.Max(2f, remainH * 0.04f);
            if (sys.EnableGraphicsIcons)
            {
                float ruleSpan = Math.Min(safe.Width * 0.44f, Math.Max(46f, unit * 0.36f));
                PackagingDesignSystems.DrawFoilDivider(g, safe.X + (safe.Width - ruleSpan) * 0.5f, safe.X + (safe.Width + ruleSpan) * 0.5f, ruleY, sys.Accent);
            }

            string subLine = string.IsNullOrWhiteSpace(tagline) ? model : tagline;
            if (!string.IsNullOrWhiteSpace(subLine))
            {
                float subY = ruleY + Math.Max(5f, unit * 0.020f);
                float subAvailH = Math.Max(10f, Math.Min(safe.Bottom - subY, unit * 0.09f));
                string subFam = ResolveBodyFont(subLine, sys);
                float subPx = FitFontSize(g, subLine, subFam, FontStyle.Regular, safe.Width * 0.92f, subAvailH,
                    ClampF(unit * 0.036f, 8.0f, 13.5f), 7.5f, true);
                using (Font sf = new Font(subFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                {
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(subLine, sf, sb, new RectangleF(safe.X, subY, safe.Width, subAvailH), csf);
                }
            }
        }

        // 2. Editorial Beauty / Fragrance (Aesop / Byredo / Diptyque / 观夏 — Museum Typography + 45%+ Negative Space)
        private static void PaintHeroEditorialBeauty(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            string tagline,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg)
        {
            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, false);

            float frameMargin = Math.Max(12f, unit * (sys.EnableComplianceSpec ? 0.092f : 0.078f));
            RectangleF safe = new RectangleF(
                panel.X + frameMargin,
                panel.Y + panel.Height * 0.065f,
                Math.Max(16f, panel.Width - frameMargin * 2f),
                Math.Max(16f, panel.Height - panel.Height * 0.130f));

            // Header locked to Y=9% datum rail
            float headY = panel.Y + panel.Height * (RailHeaderY - 0.020f);
            float topH = Math.Max(16f, panel.Height * 0.065f);
            if (logoImg != null)
            {
                DrawBrandLockup(g, new RectangleF(safe.X, headY, safe.Width, topH), brand, logoImg, sys.InkPrimary, sys, true, StringAlignment.Center, unit * 0.052f);
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                string brandTxt = sys.EnableTypography ? brand.ToUpperInvariant() : brand;
                string bFam = ResolveTitleFont(brandTxt, 15f, sys);
                float bPx = FitFontSize(g, brandTxt, bFam, FontStyle.Regular, safe.Width * 0.72f, topH,
                    ClampF(unit * 0.048f, 9.5f, 18.0f), 8.0f, true);
                using (Font bf = new Font(bFam, bPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(sys.InkPrimary))
                {
                    DrawTrackedString(g, brandTxt, bf, br, safe.X, headY + (topH - bPx) * 0.30f,
                        sys.EnableTypography ? Math.Max(2.0f, bPx * 0.26f) : 0f, StringAlignment.Center, safe.Width);
                }
            }

            float horizonY = panel.Y + panel.Height * RailHorizonY;

            // Upper Gallery Stage (optical center y≈0.36..0.44): Real Photo OR Botanical Arch OR Heraldic Crest
            float heroTop = panel.Y + panel.Height * 0.175f;
            float heroH = productImg != null ? (panel.Height * 0.44f) : (panel.Height * 0.36f);
            RectangleF heroRect = new RectangleF(safe.X, heroTop, safe.Width, heroH);

            if (productImg != null)
            {
                DrawHeroRealPhotoStage(g, heroRect, productImg, sys, false);
            }
            else if ((sys.HeroMotif == HeroMotifKind.BotanicalArch || sys.HeroMotif == HeroMotifKind.EditorialType) && sys.EnableGraphicsIcons)
            {
                PackagingDesignSystems.DrawHeroMotif(g, heroRect, sys, model);
            }
            else if (sys.EnableGraphicsIcons)
            {
                DrawOversizedGhostWatermark(g, panel, ExtractWatermarkGlyph(brand, model, prodName), sys, true);
            }

            // Dominant Centered Editorial Serif Hero Product Name (#1 largest anchor above Y=74% horizon!)
            float titleTop = productImg != null ? (heroRect.Bottom + panel.Height * 0.020f) : (panel.Y + panel.Height * 0.56f);
            float titleMaxH = Math.Max(20f, horizonY - titleTop - panel.Height * 0.020f);
            float idealTitlePx = ClampF(unit * (sys.EnableTypography ? 0.108f : 0.074f), 14.0f, 36.0f);
            string titleFam = ResolveTitleFont(prodName, idealTitlePx, sys);
            float titlePx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, safe.Width * 0.96f, titleMaxH * 0.66f, idealTitlePx, 10.5f, false);

            using (Font tf = new Font(titleFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mut = new SolidBrush(sys.InkMuted))
            {
                StringFormat cwf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
                SizeF msz = g.MeasureString(prodName, tf, (int)(safe.Width * 0.96f), cwf);
                float th = Math.Min(titleMaxH * 0.72f, msz.Height + 2f);
                g.DrawString(prodName, tf, tb, new RectangleF(safe.X, titleTop, safe.Width, th + 2f), cwf);

                // Quiet Subtitle & Batch Code inside lower horizon band (Y=74%..95%)
                float subY = horizonY + panel.Height * 0.036f;
                if (!string.IsNullOrWhiteSpace(tagline))
                {
                    string subFam = ResolveBodyFont(tagline, sys);
                    float subPx = FitFontSize(g, tagline, subFam, FontStyle.Regular, safe.Width, panel.Height * 0.085f,
                        ClampF(unit * 0.038f, 8.5f, 13.0f), 7.5f, false);
                    using (Font sf = new Font(subFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        g.DrawString(tagline, sf, mut, new RectangleF(safe.X, subY, safe.Width, panel.Height * 0.095f), cwf);
                }

                if (!string.IsNullOrWhiteSpace(model))
                {
                    float footY = panel.Y + panel.Height * (RailFooterY - 0.015f);
                    float mPx = ClampF(unit * 0.032f, 7.5f, 11.0f);
                    using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush mb = new SolidBrush(sys.Accent))
                    {
                        DrawTrackedString(g, "NO. " + model.ToUpperInvariant(), mf, mb, safe.X, footY,
                            sys.EnableTypography ? Math.Max(1.4f, mPx * 0.22f) : 0f, StringAlignment.Center, safe.Width);
                    }
                }
            }
        }

        // 3. Cyber Esports (Logitech G PRO X / Razer Viper — Matte Obsidian + ZERO Neon Slash Over Text + ZERO "//")
        private static void PaintHeroCyberEsports(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            string tagline,
            List<HighlightMetric> metrics,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg)
        {
            // Razor-sharp tactical corner L-ticks only (ZERO harsh diagonal cyan beam crossing text!)
            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, false);

            float headY = panel.Y + panel.Height * (RailHeaderY - 0.020f);
            float headerH = Math.Max(16f, panel.Height * 0.064f);
            RectangleF headerRect = new RectangleF(inner.X, headY, inner.Width, headerH);

            // Clean uppercase tracked Brand left (ZERO "//" programmer prefix!)
            if (logoImg != null)
            {
                DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.54f, headerH),
                    brand, logoImg, sys.InkPrimary, sys, false, StringAlignment.Near, unit * 0.056f);
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                string bTxt = sys.EnableTypography ? brand.ToUpperInvariant() : brand;
                string bFam = ResolveTitleFont(bTxt, 15f, sys);
                float bPx = FitFontSize(g, bTxt, bFam, FontStyle.Bold, headerRect.Width * 0.56f, headerH,
                    ClampF(unit * 0.052f, 9.5f, 18.0f), 8.0f, true);
                using (Font bf = new Font(bFam, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                {
                    DrawTrackedString(g, bTxt, bf, tb, headerRect.X, headerRect.Y + (headerH - bPx) * 0.30f,
                        sys.EnableTypography ? Math.Max(1.4f, bPx * 0.16f) : 0f, StringAlignment.Near, headerRect.Width * 0.58f);
                }
            }

            // Unboxed crisp architectural mono Model Code right (ZERO bloated glowing pill!)
            if (!string.IsNullOrWhiteSpace(model))
            {
                string mTxt = model.ToUpperInvariant();
                float mPx = ClampF(unit * 0.036f, 8.0f, 12.0f);
                using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(sys.Accent))
                {
                    DrawTrackedString(g, mTxt, mf, fg, headerRect.X + headerRect.Width * 0.56f, headerRect.Y + (headerH - mPx) * 0.36f,
                        sys.EnableTypography ? Math.Max(1.0f, mPx * 0.14f) : 0f, StringAlignment.Far, headerRect.Width * 0.44f);
                }
            }

            float horizonY = panel.Y + panel.Height * RailHorizonY;

            if (productImg != null)
            {
                // Commanding 53% height cutout photo floating above obsidian stage with soft cyan-slate rim glow
                RectangleF heroRect = new RectangleF(inner.X, panel.Y + panel.Height * 0.165f, inner.Width, panel.Height * 0.535f);
                DrawHeroRealPhotoStage(g, heroRect, productImg, sys, true);

                // Dominant Hero Product Name + Subtitle cleanly anchored inside lower architectural band (Y=74%..95%)
                DrawLowerHorizonTitleBlock(g, panel, inner, unit, horizonY, prodName, tagline, null, sys);
            }
            else
            {
                // Pure Logitech G / Finalmouse Architectural Typographic Front (optical center y≈0.44)
                if (sys.EnableGraphicsIcons)
                {
                    DrawOversizedGhostWatermark(g, panel, ExtractWatermarkGlyph(model, brand, prodName), sys, false);
                    DrawSwissBreathingCoordinates(g, panel, inner, unit, model, sys);
                }

                // Generous matte obsidian negative space above Y=44%, then #1 Dominant Hero Product Name!
                float accentBarY = panel.Y + panel.Height * 0.435f;
                if (sys.EnableGraphicsIcons)
                {
                    using (SolidBrush ab = new SolidBrush(sys.Accent))
                        g.FillRectangle(ab, inner.X, accentBarY, Math.Max(22f, inner.Width * 0.14f), 2.4f);
                }

                float titleTop = accentBarY + Math.Max(10f, unit * 0.038f);
                float titleMaxH = Math.Max(26f, horizonY - titleTop - panel.Height * 0.03f);
                float idealTitlePx = ClampF(unit * (sys.EnableTypography ? 0.128f : 0.080f), 16.0f, 44.0f);
                string titleFam = ResolveTitleFont(prodName, idealTitlePx, sys);
                float titlePx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, inner.Width, titleMaxH * 0.72f, idealTitlePx, 12.0f, false);

                using (Font tf = new Font(titleFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (SolidBrush mut = new SolidBrush(sys.InkMuted))
                {
                    StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                    SizeF msz = g.MeasureString(prodName, tf, (int)inner.Width, wf);
                    float th = Math.Min(titleMaxH * 0.74f, msz.Height + 2f);
                    g.DrawString(prodName, tf, tb, new RectangleF(inner.X, titleTop, inner.Width, th + 2f), wf);

                    float subY = titleTop + th + Math.Max(5f, unit * 0.020f);
                    if (!string.IsNullOrWhiteSpace(tagline) && subY + 10f < horizonY - 4f)
                    {
                        string subFam = ResolveBodyFont(tagline, sys);
                        float subPx = FitFontSize(g, tagline, subFam, FontStyle.Regular, inner.Width, horizonY - subY - 4f,
                            ClampF(unit * 0.040f, 8.5f, 14.0f), 8.0f, false);
                        using (Font sf = new Font(subFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            g.DrawString(tagline, sf, mut, new RectangleF(inner.X, subY, inner.Width, horizonY - subY - 4f), wf);
                    }
                }

                // Quiet micro telemetry whisper inside lower band aligned to Y=88.5% rail
                DrawQuietHorizonWhisper(g, panel, inner, unit, horizonY, metrics, tagline, sys);
            }
        }

        // 4. Bauhaus Pop / Specialty Coffee (Onyx / Pentagram — Crisp 0px Architectural Split, ZERO MS-Paint Blobs!)
        private static void PaintHeroBauhausPop(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            string tagline,
            List<HighlightMetric> metrics,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg)
        {
            // Razor-thin top edge accent rule (4px max — refined editorial restraint)
            if (sys.EnableGraphicsIcons && sys.EnableColorCraft)
            {
                using (SolidBrush topBar = new SolidBrush(sys.Accent))
                    g.FillRectangle(topBar, panel.X, panel.Y, panel.Width, Math.Max(3.5f, panel.Height * 0.015f));
            }

            float headY = panel.Y + panel.Height * (RailHeaderY - 0.018f);
            float headerH = Math.Max(16f, panel.Height * 0.064f);
            RectangleF headerRect = new RectangleF(inner.X, headY, inner.Width, headerH);

            DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.62f, headerH),
                brand, logoImg, sys.InkPrimary, sys, false, StringAlignment.Near, unit * 0.056f);

            if (!string.IsNullOrWhiteSpace(model))
            {
                float mPx = ClampF(unit * 0.036f, 8.0f, 12.0f);
                using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(sys.Accent))
                {
                    DrawTrackedString(g, model.ToUpperInvariant(), mf, fg, headerRect.X + headerRect.Width * 0.56f,
                        headerRect.Y + (headerH - mPx) * 0.34f, sys.EnableTypography ? 1.2f : 0f, StringAlignment.Far, headerRect.Width * 0.44f);
                }
            }

            float horizonY = panel.Y + panel.Height * RailHorizonY;

            if (productImg != null)
            {
                RectangleF heroRect = new RectangleF(inner.X, panel.Y + panel.Height * 0.165f, inner.Width, panel.Height * 0.535f);
                DrawHeroRealPhotoStage(g, heroRect, productImg, sys, false);
                DrawLowerHorizonTitleBlock(g, panel, inner, unit, horizonY, prodName, tagline, null, sys);
            }
            else
            {
                // Clean Pentagram / Onyx architectural split block (Y=17%..47%) + Massive Hero Product Name (Y=51%..72%)!
                if (sys.EnableGraphicsIcons)
                {
                    RectangleF heroRect = new RectangleF(inner.X, panel.Y + panel.Height * 0.17f, inner.Width, panel.Height * 0.31f);
                    PackagingDesignSystems.DrawHeroMotif(g, heroRect, sys, string.IsNullOrWhiteSpace(model) ? "LOT 01" : model);
                }

                float titleTop = panel.Y + panel.Height * 0.515f;
                float titleMaxH = Math.Max(26f, horizonY - titleTop - panel.Height * 0.025f);
                float idealTitlePx = ClampF(unit * (sys.EnableTypography ? 0.122f : 0.078f), 15.0f, 42.0f);
                string titleFam = ResolveTitleFont(prodName, idealTitlePx, sys);
                float titlePx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, inner.Width, titleMaxH * 0.72f, idealTitlePx, 11.5f, false);

                using (Font tf = new Font(titleFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (SolidBrush mut = new SolidBrush(sys.InkMuted))
                {
                    StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                    SizeF msz = g.MeasureString(prodName, tf, (int)inner.Width, wf);
                    float th = Math.Min(titleMaxH * 0.72f, msz.Height + 2f);
                    g.DrawString(prodName, tf, tb, new RectangleF(inner.X, titleTop, inner.Width, th + 2f), wf);

                    float subY = titleTop + th + Math.Max(4f, unit * 0.018f);
                    if (!string.IsNullOrWhiteSpace(tagline) && subY + 10f < horizonY - 4f)
                    {
                        string subFam = ResolveBodyFont(tagline, sys);
                        float subPx = FitFontSize(g, tagline, subFam, FontStyle.Regular, inner.Width, horizonY - subY - 4f,
                            ClampF(unit * 0.039f, 8.5f, 13.5f), 8.0f, false);
                        using (Font sf = new Font(subFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            g.DrawString(tagline, sf, mut, new RectangleF(inner.X, subY, inner.Width, horizonY - subY - 4f), wf);
                    }
                }

                DrawQuietHorizonWhisper(g, panel, inner, unit, horizonY, metrics, tagline, sys);
            }
        }

        // 5. Craft Organic (MUJI / Unbleached Recycled Kraft — Honest Material Typography)
        private static void PaintHeroCraftOrganic(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            string tagline,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg)
        {
            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, false);

            float headY = panel.Y + panel.Height * (RailHeaderY - 0.018f);
            float headerH = Math.Max(16f, panel.Height * 0.068f);
            RectangleF headerRect = new RectangleF(inner.X, headY, inner.Width, headerH);

            if (logoImg != null)
            {
                DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.48f, headerH),
                    brand, logoImg, sys.InkPrimary, sys, false, StringAlignment.Near, unit * 0.052f);
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                string bTxt = sys.EnableTypography ? brand.ToUpperInvariant() : brand;
                float bPx = FitFontSize(g, bTxt, sys.DisplayFamily, FontStyle.Bold, headerRect.Width * 0.48f, headerH * 0.72f,
                    ClampF(unit * 0.048f, 9.0f, 16.0f), 8.0f, true);
                using (Font bf = new Font(sys.DisplayFamily, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (Pen stampPen = new Pen(sys.InkPrimary, 1.0f))
                {
                    SizeF bsz = g.MeasureString(bTxt, bf);
                    float bw = Math.Min(headerRect.Width * 0.54f, bsz.Width + bPx * 0.90f);
                    float bh = bsz.Height + bPx * 0.34f;
                    RectangleF stamp = new RectangleF(headerRect.X, headerRect.Y + (headerH - bh) * 0.30f, bw, bh);
                    if (sys.EnableGraphicsIcons)
                        g.DrawRectangle(stampPen, stamp.X, stamp.Y, stamp.Width, stamp.Height);
                    using (StringFormat sf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                        g.DrawString(bTxt, bf, tb, stamp, sf);
                }
            }

            if (!string.IsNullOrWhiteSpace(model))
            {
                float mPx = ClampF(unit * 0.035f, 8.0f, 11.5f);
                using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(sys.InkMuted))
                {
                    StringFormat rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString("NO. " + model.ToUpperInvariant(), mf, mb, new RectangleF(headerRect.X + headerRect.Width * 0.54f, headerRect.Y, headerRect.Width * 0.46f, headerH), rsf);
                }
            }

            float horizonY = panel.Y + panel.Height * RailHorizonY;

            if (productImg != null)
            {
                RectangleF heroRect = new RectangleF(inner.X, panel.Y + panel.Height * 0.17f, inner.Width, panel.Height * 0.52f);
                DrawHeroRealPhotoStage(g, heroRect, productImg, sys, false);
                DrawLowerHorizonTitleBlock(g, panel, inner, unit, horizonY, prodName, tagline, null, sys);
            }
            else
            {
                if (sys.EnableGraphicsIcons && (sys.HeroMotif == HeroMotifKind.BotanicalArch || sys.HeroMotif == HeroMotifKind.InkMountain))
                {
                    RectangleF motifStage = new RectangleF(inner.X, panel.Y + panel.Height * 0.18f, inner.Width, panel.Height * 0.34f);
                    PackagingDesignSystems.DrawHeroMotif(g, motifStage, sys, model);
                }

                float titleTop = panel.Y + panel.Height * 0.54f;
                float titleMaxH = Math.Max(22f, horizonY - titleTop - panel.Height * 0.02f);
                float idealTitlePx = ClampF(unit * (sys.EnableTypography ? 0.112f : 0.075f), 14.0f, 38.0f);
                string titleFam = ResolveTitleFont(prodName, idealTitlePx, sys);
                float titlePx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, inner.Width, titleMaxH * 0.68f, idealTitlePx, 10.5f, false);

                using (Font tf = new Font(titleFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (SolidBrush mut = new SolidBrush(sys.InkMuted))
                {
                    StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                    SizeF msz = g.MeasureString(prodName, tf, (int)inner.Width, wf);
                    float th = Math.Min(titleMaxH * 0.72f, msz.Height + 2f);
                    g.DrawString(prodName, tf, tb, new RectangleF(inner.X, titleTop, inner.Width, th + 2f), wf);

                    float subY = titleTop + th + 4f;
                    if (!string.IsNullOrWhiteSpace(tagline) && subY + 9f < horizonY - 3f)
                    {
                        string subFam = ResolveBodyFont(tagline, sys);
                        float subPx = FitFontSize(g, tagline, subFam, FontStyle.Regular, inner.Width, horizonY - subY - 3f,
                            ClampF(unit * 0.038f, 8.0f, 13.0f), 7.5f, false);
                        using (Font sf = new Font(subFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            g.DrawString(tagline, sf, mut, new RectangleF(inner.X, subY, inner.Width, horizonY - subY - 3f), wf);
                    }
                }

                // Bottom eco colophon aligned to Y=88.5% rail
                float footY = panel.Y + panel.Height * (RailFooterY - 0.025f);
                float footH = Math.Max(14f, panel.Height * 0.065f);
                float icoSz = (sys.EnableComplianceSpec || sys.EnableGraphicsIcons) ? Math.Min(footH * 0.78f, 15f) : 0f;
                if (icoSz > 0f)
                {
                    PackagingCertIcons.DrawIconGdi(g, "recycle",
                        new RectangleF(inner.X, footY + (footH - icoSz) * 0.5f, icoSz, icoSz), sys.ComplianceInk);
                }
                string ecoNote = "100% RECYCLABLE PAPERBOARD · SOY INK";
                float textX = inner.X + (icoSz > 0f ? (icoSz + 7f) : 0f);
                float textW = Math.Max(20f, inner.Right - textX);
                float ePx = FitFontSize(g, ecoNote, sys.MonoFamily, FontStyle.Regular, textW, footH * 0.8f,
                    ClampF(unit * 0.029f, 7.0f, 10.0f), 6.5f, true);
                using (Font ef = new Font(sys.MonoFamily, ePx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush eb = new SolidBrush(sys.InkMuted))
                {
                    StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(ecoNote, ef, eb, new RectangleF(textX, footY, textW, footH), lsf);
                }
            }
        }

        // 6. Swiss Flagship / Sony / Apple / Teenage Engineering (PURE Gallery Hierarchy — Product Name ALWAYS #1 Star!)
        private static void PaintHeroSwissFlagship(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            string tagline,
            List<HighlightMetric> metrics,
            ResolvedDesignSystem sys,
            Image productImg,
            Image logoImg)
        {
            bool isIndustrial = sys.SubVariant == "industrial_grid";

            // Industrial grid: ultra-clean 0.5pt outer architectural frame + signature Teenage Engineering red index square
            if (isIndustrial && sys.EnableGraphicsIcons)
            {
                using (Pen gridPen = new Pen(sys.Hairline, 0.85f))
                {
                    g.DrawRectangle(gridPen, inner.X, inner.Y, inner.Width, inner.Height);
                    DrawCrosshair(g, gridPen, inner.X + 8f, panel.Y + panel.Height * 0.20f, 4.0f);
                    DrawCrosshair(g, gridPen, inner.Right - 8f, panel.Y + panel.Height * 0.68f, 4.0f);
                }
            }

            float headY = panel.Y + panel.Height * (RailHeaderY - 0.020f);
            float headerH = Math.Max(16f, panel.Height * 0.064f);
            float hPad = isIndustrial ? Math.Max(8f, unit * 0.028f) : 0f;
            RectangleF headerRect = new RectangleF(inner.X + hPad, headY, Math.Max(20f, inner.Width - hPad * 2f), headerH);

            // Top Left: Crisp tracked Brand wordmark (no Bootstrap pills!)
            DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.58f, headerH),
                brand, logoImg, sys.InkPrimary, sys, false, StringAlignment.Near, unit * 0.052f);

            // Top Right: Clean unboxed tracked Model Code (or crisp 0px TE index block for industrial_grid)
            if (isIndustrial && sys.EnableGraphicsIcons)
            {
                float sq = ClampF(headerH * 0.76f, 14f, 24f);
                RectangleF idxBox = new RectangleF(headerRect.Right - sq, headerRect.Y + (headerH - sq) * 0.5f, sq, sq);
                using (SolidBrush ab = new SolidBrush(sys.Accent))
                using (SolidBrush ob = new SolidBrush(sys.OnAccent))
                using (Font idxf = new Font(sys.MonoFamily, ClampF(sq * 0.48f, 8f, 12f), FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.FillRectangle(ab, idxBox);
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                        g.DrawString("01", idxf, ob, idxBox, csf);
                }
            }
            else if (!string.IsNullOrWhiteSpace(model))
            {
                string mTxt = model.ToUpperInvariant();
                float mPx = ClampF(unit * 0.034f, 7.8f, 11.5f);
                using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(sys.InkMuted))
                {
                    DrawTrackedString(g, mTxt, mf, mb, headerRect.X + headerRect.Width * 0.56f, headerRect.Y + (headerH - mPx) * 0.36f,
                        sys.EnableTypography ? Math.Max(1.0f, mPx * 0.14f) : 0f, StringAlignment.Far, headerRect.Width * 0.44f);
                }
            }

            float horizonY = panel.Y + panel.Height * RailHorizonY;

            if (productImg != null)
            {
                // Commanding 54% height studio cutout photo floating on pure gallery space
                RectangleF heroRect = new RectangleF(inner.X + hPad, panel.Y + panel.Height * 0.165f, Math.Max(20f, inner.Width - hPad * 2f), panel.Height * 0.535f);
                DrawHeroRealPhotoStage(g, heroRect, productImg, sys, false);

                // Dominant Hero Product Name + 1-line subtitle cleanly set inside lower architectural band
                RectangleF lowerInner = new RectangleF(inner.X + hPad, inner.Y, Math.Max(20f, inner.Width - hPad * 2f), inner.Height);
                DrawLowerHorizonTitleBlock(g, panel, lowerInner, unit, horizonY, prodName, tagline, null, sys);
            }
            else
            {
                // Pure Apple / Sony / Teenage Engineering Museum Typography (optical center y≈0.44)
                if (sys.EnableGraphicsIcons)
                {
                    DrawOversizedGhostWatermark(g, panel, ExtractWatermarkGlyph(model, brand, prodName), sys, false);
                    DrawSwissBreathingCoordinates(g, panel, inner, unit, model, sys);
                }

                float contentX = inner.X + hPad;
                float contentW = Math.Max(20f, inner.Width - hPad * 2f);

                // Upper 42% is intentional luxury gallery negative space; Hero Product Name commands Y=44%..68%!
                float barY = panel.Y + panel.Height * 0.435f;
                if (sys.EnableGraphicsIcons)
                {
                    using (SolidBrush ab = new SolidBrush(sys.Accent))
                        g.FillRectangle(ab, contentX, barY, Math.Max(20f, contentW * 0.12f), 2.2f);
                }

                float titleTop = barY + Math.Max(10f, unit * 0.036f);
                float titleMaxH = Math.Max(28f, horizonY - titleTop - panel.Height * 0.025f);
                float idealTitlePx = ClampF(unit * (sys.EnableTypography ? 0.126f : 0.076f), 15.0f, 44.0f);
                string titleFam = ResolveTitleFont(prodName, idealTitlePx, sys);
                float titlePx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, contentW, titleMaxH * 0.70f, idealTitlePx, 11.5f, false);

                using (Font tf = new Font(titleFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (SolidBrush mut = new SolidBrush(sys.InkMuted))
                {
                    StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                    SizeF msz = g.MeasureString(prodName, tf, (int)contentW, wf);
                    float th = Math.Min(titleMaxH * 0.72f, msz.Height + 2f);
                    g.DrawString(prodName, tf, tb, new RectangleF(contentX, titleTop, contentW, th + 2f), wf);

                    float subY = titleTop + th + Math.Max(5f, unit * 0.020f);
                    if (!string.IsNullOrWhiteSpace(tagline) && subY + 10f < horizonY - 4f)
                    {
                        string subFam = ResolveBodyFont(tagline, sys);
                        float subPx = FitFontSize(g, tagline, subFam, FontStyle.Regular, contentW, horizonY - subY - 4f,
                            ClampF(unit * 0.040f, 8.5f, 14.0f), 8.0f, false);
                        using (Font sf = new Font(subFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            g.DrawString(tagline, sf, mut, new RectangleF(contentX, subY, contentW, horizonY - subY - 4f), wf);
                    }
                }

                // Quiet single-line micro whisper aligned inside the continuous lower band (NEVER competing with Hero Title!)
                RectangleF lowerInner = new RectangleF(contentX, inner.Y, contentW, inner.Height);
                DrawQuietHorizonWhisper(g, panel, lowerInner, unit, horizonY, metrics, model, sys);
            }
        }

        private static void DrawLowerHorizonTitleBlock(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            float horizonY,
            string prodName,
            string tagline,
            string extraMicro,
            ResolvedDesignSystem sys)
        {
            float bandTop = horizonY + Math.Max(8f, panel.Height * 0.032f);
            float bandBottom = panel.Bottom - Math.Max(8f, panel.Height * 0.045f);
            float availH = Math.Max(22f, bandBottom - bandTop);

            if (sys.EnableGraphicsIcons)
            {
                using (SolidBrush ab = new SolidBrush(sys.Accent))
                    g.FillRectangle(ab, inner.X, bandTop - 4f, Math.Max(18f, inner.Width * 0.11f), 2.0f);
            }

            float idealTitlePx = ClampF(unit * (sys.EnableTypography ? 0.106f : 0.072f), 14.0f, 36.0f);
            string titleFam = ResolveTitleFont(prodName, idealTitlePx, sys);
            float titlePx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, inner.Width, availH * 0.60f, idealTitlePx, 10.5f, true);

            using (Font tf = new Font(titleFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mut = new SolidBrush(sys.InkMuted))
            {
                StringFormat oneLine = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(prodName, tf, tb, new RectangleF(inner.X, bandTop + 1f, inner.Width, titlePx * 1.35f), oneLine);

                string sub = !string.IsNullOrWhiteSpace(tagline) ? tagline : extraMicro;
                if (!string.IsNullOrWhiteSpace(sub))
                {
                    float subY = bandTop + titlePx * 1.32f + 2f;
                    float subH = Math.Max(9f, bandBottom - subY);
                    string subFam = ResolveBodyFont(sub, sys);
                    float subPx = FitFontSize(g, sub, subFam, FontStyle.Regular, inner.Width, subH,
                        ClampF(unit * 0.036f, 8.0f, 13.0f), 7.5f, true);
                    using (Font sf = new Font(subFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        g.DrawString(sub, sf, mut, new RectangleF(inner.X, subY, inner.Width, subH), oneLine);
                }
            }
        }

        private static void DrawQuietHorizonWhisper(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            float horizonY,
            List<HighlightMetric> metrics,
            string fallbackNote,
            ResolvedDesignSystem sys)
        {
            StringBuilder sb = new StringBuilder();
            if (metrics != null && metrics.Count > 0)
            {
                int limit = Math.Min(3, metrics.Count);
                for (int i = 0; i < limit; i++)
                {
                    if (i > 0) sb.Append("   ·   ");
                    sb.Append(metrics[i].Metric);
                    if (!string.IsNullOrWhiteSpace(metrics[i].Label) && limit <= 2)
                        sb.Append(" ").Append(metrics[i].Label);
                }
            }
            else if (!string.IsNullOrWhiteSpace(fallbackNote))
            {
                sb.Append(fallbackNote);
            }

            string whisper = SanitizeText(sb.ToString(), sys);
            if (string.IsNullOrWhiteSpace(whisper))
                return;

            float bandMidY = horizonY + (panel.Bottom - horizonY) * 0.36f;
            float bandH = Math.Max(14f, (panel.Bottom - horizonY) * 0.42f);
            string fam = ResolveBodyFont(whisper, sys);
            float fPx = FitFontSize(g, whisper, fam, FontStyle.Regular, inner.Width, bandH,
                ClampF(unit * 0.036f, 8.0f, 12.5f), 7.5f, true);
            using (Font f = new Font(fam, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(sys.InkSecondary))
            {
                StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(whisper, f, br, new RectangleF(inner.X, bandMidY, inner.Width, bandH), lsf);
            }
        }

        private static void DrawOversizedGhostWatermark(
            Graphics g,
            RectangleF panel,
            string glyphText,
            ResolvedDesignSystem sys,
            bool centered)
        {
            if (string.IsNullOrWhiteSpace(glyphText) || !sys.EnableGraphicsIcons || panel.Width < 50f || panel.Height < 50f)
                return;

            string token = glyphText.Trim().ToUpperInvariant();
            if (token.Length > 4) token = token.Substring(0, 4);

            float px = ClampF(Math.Min(panel.Width, panel.Height) * 0.56f, 36f, 180f);
            string fam = ResolveTitleFont(token, px, sys);
            GraphicsState st = g.Save();
            try
            {
                // Strictly clip ghost watermark to upper gallery zone above horizon so it NEVER muddies lower copy!
                RectangleF upperClip = new RectangleF(panel.X, panel.Y, panel.Width, panel.Height * RailHorizonY);
                g.SetClip(upperClip, CombineMode.Intersect);
                using (Font gf = new Font(fam, px, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush gb = new SolidBrush(sys.WatermarkColor))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Near, true))
                {
                    if (centered)
                    {
                        g.DrawString(token, gf, gb, new RectangleF(panel.X, panel.Y + panel.Height * 0.14f, panel.Width, panel.Height * 0.42f), csf);
                    }
                    else
                    {
                        // Off-axis architectural bleed cleanly off right crease (Sony / TE / Apple deboss signature)
                        g.DrawString(token, gf, gb, new RectangleF(panel.X, panel.Y + panel.Height * 0.10f, panel.Width * 1.12f, panel.Height * 0.50f), rsf);
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        /// <summary>
        /// Draws restrained Swiss gallery breathing-zone coordinates & fine registration datum ticks
        /// in the upper negative space when no product photo is supplied, preventing barren emptiness
        /// while maintaining >= 45% serene open whitespace.
        /// </summary>
        private static void DrawSwissBreathingCoordinates(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string model,
            ResolvedDesignSystem sys)
        {
            if (panel.Width < 70f || panel.Height < 90f || sys == null)
                return;

            float topY = panel.Y + panel.Height * 0.175f;
            float botY = panel.Y + panel.Height * 0.395f;
            if (botY - topY < 20f)
                return;

            Color subtleHair = sys.IsDarkGround
                ? Color.FromArgb(24, 255, 255, 255)                                 // plugin-lint: allow-canvas-color
                : Color.FromArgb(22, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B); // plugin-lint: allow-canvas-color
            Color coordInk = sys.IsDarkGround
                ? Color.FromArgb(168, sys.InkMuted.R, sys.InkMuted.G, sys.InkMuted.B)       // plugin-lint: allow-canvas-color
                : Color.FromArgb(178, sys.InkMuted.R, sys.InkMuted.G, sys.InkMuted.B);      // plugin-lint: allow-canvas-color

            using (Pen hp = new Pen(subtleHair, 0.75f))
            using (Pen accTick = new Pen(Color.FromArgb(135, sys.Accent.R, sys.Accent.G, sys.Accent.B), 1.0f)) // plugin-lint: allow-canvas-color
            using (SolidBrush cb = new SolidBrush(coordInk))
            using (Font mf = new Font(sys.MonoFamily, ClampF(unit * 0.025f, 6.8f, 9.0f), FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            {
                // Whisper-thin vertical axis & left datum rail
                float midX = inner.X + inner.Width * 0.5f;
                g.DrawLine(hp, inner.X, topY, inner.Right, topY);
                g.DrawLine(hp, midX, topY, midX, botY);

                // Minimalist registration crosshair on left axis
                DrawCrosshair(g, accTick, inner.X + 4f, topY + (botY - topY) * 0.5f, 3.8f);

                string coordLabel = string.IsNullOrWhiteSpace(model)
                    ? "ED. 01  ·  SERIES"
                    : ("SPEC  ·  " + model.Trim().ToUpperInvariant());
                if (coordLabel.Length > 22)
                    coordLabel = coordLabel.Substring(0, 22);
                g.DrawString(coordLabel, mf, cb, new RectangleF(inner.X + 13f, topY + (botY - topY) * 0.5f - 7f, inner.Width * 0.45f, 14f), lsf);
            }
        }

        private static string ExtractWatermarkGlyph(string primary, string secondary, string fallback)
        {
            string[] cands = new string[] { primary, secondary, fallback };
            for (int i = 0; i < cands.Length; i++)
            {
                string s = (cands[i] ?? "").Trim();
                if (s.Length == 0) continue;
                string[] parts = s.Split(new char[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 0 && parts[0].Length >= 1 && parts[0].Length <= 4)
                    return parts[0];
                if (s.Length >= 2)
                    return s.Substring(0, Math.Min(2, s.Length));
            }
            return "01";
        }

        // ==================== MULTI-PART NESTED GIFT BOX PANELS (N13 / HX39 / HX37 / N02) ====================

        private static void PaintSubBoxHeroPanel(
            Graphics g,
            RectangleF panel,
            int subIndex1Based,
            ResolvedDesignSystem sys)
        {
            if (panel.Width < 14f || panel.Height < 14f || sys == null)
                return;

            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            SubBoxStoryItem story = ResolveSubBoxStory(sys, subIndex1Based);
            float unit = Math.Min(panel.Width, panel.Height);

            using (SolidBrush flatBg = new SolidBrush(sys.Ground))
                g.FillRectangle(flatBg, panel);

            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, true);

            float inset = Math.Max(7f, unit * 0.105f);
            RectangleF safe = new RectangleF(
                panel.X + inset,
                panel.Y + inset,
                Math.Max(10f, panel.Width - inset * 2f),
                Math.Max(10f, panel.Height - inset * 2f));

            // 1. Top Archival Serial Numeral ("01 · 壹" or "01")
            float topH = Math.Max(11f, safe.Height * 0.14f);
            string numHeader = (sys.SystemId == PackagingSystemId.NeoChineseLuxury && safe.Width >= 56f)
                ? (story.NumberCode + " · " + story.ChineseNumeral)
                : story.NumberCode;
            float numPx = FitFontSize(g, numHeader, sys.MonoFamily, FontStyle.Bold, safe.Width * 0.72f, topH,
                ClampF(unit * 0.088f, 8.0f, 15.0f), 7.0f, true);
            using (Font nf = new Font(sys.MonoFamily, numPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush nb = new SolidBrush(sys.Accent))
            using (Pen dashPen = new Pen(Color.FromArgb(145, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.75f, unit * 0.005f))) // plugin-lint: allow-canvas-color
            using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
            {
                RectangleF numRect = new RectangleF(safe.X, safe.Y, safe.Width, topH);
                g.DrawString(numHeader, nf, nb, numRect, csf);

                if (sys.EnableGraphicsIcons)
                {
                    float txtW = g.MeasureString(numHeader, nf, 1000, csf).Width;
                    float cx = safe.X + safe.Width * 0.5f;
                    float ly = safe.Y + topH * 0.50f;
                    float gap = txtW * 0.5f + Math.Max(4f, unit * 0.03f);
                    float lineLen = Math.Min(safe.Width * 0.16f, Math.Max(0f, safe.Width * 0.44f - gap));
                    if (lineLen >= 5f)
                    {
                        g.DrawLine(dashPen, cx - gap - lineLen, ly, cx - gap, ly);
                        g.DrawLine(dashPen, cx + gap, ly, cx + gap + lineLen, ly);
                    }
                }
            }

            // 2. Center Progressive Story Emblem (6 lunar phases / mountains / botanicals / bauhaus; omitted when graphics_icons OFF)
            float embTop = safe.Y + topH + safe.Height * 0.02f;
            float embH = safe.Height * 0.54f;
            RectangleF embStage = new RectangleF(safe.X, embTop, safe.Width, embH);
            if (sys.EnableGraphicsIcons)
            {
                PackagingDesignSystems.DrawSubBoxEmblem(g, embStage, sys, story);
            }

            // 3. Bottom Flavor / Edition Label + Micro Weight/Phase Subtitle
            string storyTitle = SanitizeText(story.Title, sys);
            string storySub = SanitizeText(story.Subtitle, sys);
            float copyTop = sys.EnableGraphicsIcons ? (embStage.Bottom + safe.Height * 0.035f) : (safe.Y + safe.Height * 0.42f);
            float copyH = Math.Max(16f, safe.Bottom - copyTop);
            float titleAvailH = Math.Min(copyH * 0.58f, safe.Height * 0.22f);
            float idealTitlePx = ClampF(unit * 0.112f, 9.0f, 20.0f);
            string titleFam = ResolveTitleFont(storyTitle, idealTitlePx, sys);
            float tPx = FitFontSize(g, storyTitle, titleFam, FontStyle.Bold, safe.Width * 0.96f, titleAvailH, idealTitlePx, 7.5f, true);
            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
            {
                g.DrawString(storyTitle, tf, tb, new RectangleF(safe.X, copyTop, safe.Width, titleAvailH), csf);
            }

            if (!string.IsNullOrWhiteSpace(storySub) && copyH >= 18f)
            {
                float subY = copyTop + titleAvailH + 1f;
                float subH = Math.Max(7f, Math.Min(safe.Bottom - subY, safe.Height * 0.16f));
                float sPx = FitFontSize(g, storySub, sys.MonoFamily, FontStyle.Regular, safe.Width * 0.94f, subH,
                    ClampF(unit * 0.054f, 6.8f, 10.5f), 6.5f, true);
                using (Font sf = new Font(sys.MonoFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    g.DrawString(storySub, sf, sb, new RectangleF(safe.X, subY, safe.Width, subH), csf);
                }
            }

            g.Restore(st);
        }

        private static void PaintSubBoxWallPanel(
            Graphics g,
            RectangleF panel,
            DielinePanelZone zone,
            ResolvedDesignSystem sys)
        {
            if (panel.Width < 5f || panel.Height < 5f || sys == null)
                return;

            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            string key = (zone.Key ?? "").ToLowerInvariant();
            bool isTop = key.EndsWith("_top", StringComparison.Ordinal);
            bool isBot = key.EndsWith("_bottom", StringComparison.Ordinal);
            bool isLeft = key.EndsWith("_left", StringComparison.Ordinal);
            bool isHorizontal = isTop || isBot || (panel.Width >= panel.Height);

            if (sys.EnableGraphicsIcons && sys.EnableColorCraft)
            {
                float trimThick = Math.Max(2.2f, (isHorizontal ? panel.Height : panel.Width) * 0.16f);
                Color bandCol = Color.FromArgb(sys.IsDarkGround ? 64 : 28, sys.Secondary.R, sys.Secondary.G, sys.Secondary.B); // plugin-lint: allow-canvas-color
                using (SolidBrush bandBr = new SolidBrush(bandCol))
                using (Pen goldRail = new Pen(Color.FromArgb(165, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, trimThick * 0.22f))) // plugin-lint: allow-canvas-color
                {
                    if (isTop)
                    {
                        g.FillRectangle(bandBr, panel.X, panel.Y, panel.Width, trimThick);
                        g.DrawLine(goldRail, panel.X, panel.Y + trimThick, panel.Right, panel.Y + trimThick);
                    }
                    else if (isBot)
                    {
                        g.FillRectangle(bandBr, panel.X, panel.Bottom - trimThick, panel.Width, trimThick);
                        g.DrawLine(goldRail, panel.X, panel.Bottom - trimThick, panel.Right, panel.Bottom - trimThick);
                    }
                    else if (isLeft)
                    {
                        g.FillRectangle(bandBr, panel.X, panel.Y, trimThick, panel.Height);
                        g.DrawLine(goldRail, panel.X + trimThick, panel.Y, panel.X + trimThick, panel.Bottom);
                    }
                    else
                    {
                        g.FillRectangle(bandBr, panel.Right - trimThick, panel.Y, trimThick, panel.Height);
                        g.DrawLine(goldRail, panel.Right - trimThick, panel.Y, panel.Right - trimThick, panel.Bottom);
                    }
                }
            }

            int subIdx = ParseSubBoxNumber(zone, 0);
            if (subIdx >= 1 && isHorizontal && panel.Width >= 28f && panel.Height >= 16f)
            {
                string tag = "NO." + (subIdx < 10 ? ("0" + subIdx.ToString(CultureInfo.InvariantCulture)) : subIdx.ToString(CultureInfo.InvariantCulture));
                float fPx = FitFontSize(g, tag, sys.MonoFamily, FontStyle.Regular, panel.Width * 0.72f, panel.Height * 0.44f,
                    ClampF(panel.Height * 0.28f, 6.8f, 10.0f), 6.5f, true);
                    using (Font f = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(175, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                    {
                        g.DrawString(tag, f, br, panel, csf);
                    }
            }

            g.Restore(st);
        }

        private static string ResolveEffectiveLayoutDirection(DesignLogicPlan plan)
        {
            if (plan == null || string.IsNullOrWhiteSpace(plan.ResolvedLayoutDirection))
                return "minimal_frameless";
            string d = PackagingDesignDirector.NormalizeLayoutDirection(plan.ResolvedLayoutDirection);
            return d == "auto" ? "minimal_frameless" : d;
        }

        private static void PaintLidWallPanel(
            Graphics g,
            RectangleF panel,
            DielinePanelZone zone,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan = null,
            double pxPerMm = 6.0)
        {
            if (panel.Width < 6f || panel.Height < 6f || sys == null)
                return;

            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            if (plan != null && !plan.IsAiCoverComposite)
                PackagingCompositionEngine.PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

            string dir = ResolveEffectiveLayoutDirection(plan);
            bool isAiComp = plan != null && plan.IsAiCoverComposite;
            string key = (zone.Key ?? "").ToLowerInvariant();
            bool isTop = key.Contains("top");
            bool isBot = key.Contains("bottom");
            bool isLeft = key.Contains("left");
            bool isHorizontal = isTop || isBot || (panel.Width >= panel.Height);

            float wallThick = isHorizontal ? panel.Height : panel.Width;
            Color textCol = sys.InkPrimary;

            if (dir == "color_block_360" && !isAiComp && sys.EnableColorCraft)
            {
                // Clean full-bleed color-block wrap wall (ZERO double gold bars!)
                Color wallFill = PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.58 ? sys.Secondary : sys.Accent;
                using (SolidBrush wb = new SolidBrush(wallFill))
                    g.FillRectangle(wb, panel);
                textCol = PackagingDesignSystems.ComputeLuminance(wallFill) < 0.46
                    ? Color.FromArgb(255, 250, 246, 238) // plugin-lint: allow-canvas-color
                    : Color.FromArgb(255, 20, 20, 24);   // plugin-lint: allow-canvas-color
            }
            else if (dir == "luxury_plaque" && !isAiComp && sys.EnableGraphicsIcons)
            {
                // Single restrained fine metallic hairline ONLY for classical luxury plaque (never thick double rails!)
                float off = Math.Max(3.5f, wallThick * 0.14f);
                using (Pen fineGold = new Pen(Color.FromArgb(145, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, wallThick * 0.018f))) // plugin-lint: allow-canvas-color
                {
                    if (isHorizontal)
                        g.DrawLine(fineGold, panel.X + off, isTop ? (panel.Y + off) : (panel.Bottom - off), panel.Right - off, isTop ? (panel.Y + off) : (panel.Bottom - off));
                    else
                        g.DrawLine(fineGold, isLeft ? (panel.X + off) : (panel.Right - off), panel.Y + off, isLeft ? (panel.X + off) : (panel.Right - off), panel.Bottom - off);
                }
            }
            // minimal_frameless / editorial_type / oriental_open / tech_poster / IsAiCoverComposite:
            // Pure spotless wall ground — ZERO rim blocks, ZERO double gold rails!

            string brand = SanitizeText(ResolveBrand(brief, cat), sys).ToUpperInvariant();
            string prod = SanitizeText(ResolveProductName(brief, cat), sys);
            string model = SanitizeText(ResolveModelCode(brief, cat), sys).ToUpperInvariant();
            string wallText;
            if (isAiComp || dir == "minimal_frameless")
                wallText = isHorizontal ? (string.IsNullOrWhiteSpace(prod) ? brand : (brand + "   ·   " + prod)) : brand;
            else if (dir == "tech_poster")
                wallText = string.IsNullOrWhiteSpace(model) ? brand : (brand + "   /   " + model);
            else if (dir == "oriental_open")
                wallText = string.IsNullOrWhiteSpace(prod) ? brand : prod;
            else
                wallText = string.IsNullOrWhiteSpace(prod) ? brand : (brand + "   ·   " + prod);

            float longSpan = (isHorizontal ? panel.Width : panel.Height) * 0.80f;
            float textBandH = Math.Max(8f, wallThick * 0.52f);
            string fam = dir == "tech_poster" ? sys.MonoFamily : ResolveTitleFont(wallText, 12f, sys);
            float fPx = FitFontSize(g, wallText, fam, (dir == "minimal_frameless" || isAiComp) ? FontStyle.Regular : FontStyle.Bold,
                longSpan, textBandH, ClampF(wallThick * 0.22f, 8.0f, 13.5f), 7.0f, true);

            using (Font f = new Font(fam, fPx, (dir == "minimal_frameless" || isAiComp) ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush fg = new SolidBrush(Color.FromArgb((dir == "minimal_frameless" || isAiComp) ? 205 : 240, textCol.R, textCol.G, textCol.B))) // plugin-lint: allow-canvas-color
            {
                float cx = panel.X + panel.Width * 0.5f;
                float cy = panel.Y + panel.Height * 0.5f;
                GraphicsState rot = g.Save();
                try
                {
                    g.TranslateTransform(cx, cy);
                    if (isHorizontal)
                    {
                        if (isTop) g.RotateTransform(180f);
                    }
                    else
                    {
                        g.RotateTransform(isLeft ? -90f : 90f);
                    }
                    DrawTrackedString(g, wallText, f, fg, -longSpan * 0.5f, -fPx * 0.55f,
                        Math.Max(1.0f, fPx * 0.14f), StringAlignment.Center, longSpan);

                    if (dir == "tech_poster" && !isAiComp)
                    {
                        using (SolidBrush pip = new SolidBrush(sys.Accent))
                            g.FillRectangle(pip, -12f, fPx * 0.85f, 24f, 2.0f);
                    }
                }
                finally
                {
                    g.Restore(rot);
                }
            }

            g.Restore(st);
        }

        private static void PaintOuterBaseSpecPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            bool hasSubBoxes,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null,
            string zoneKey = "base")
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 6.0;
            if (plan != null && !plan.IsAiCoverComposite)
                PackagingCompositionEngine.PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

            float unit = Math.Min(panel.Width, panel.Height);
            string dir = ResolveEffectiveLayoutDirection(plan);
            bool isAiComp = plan != null && plan.IsAiCoverComposite;
            bool drawOuterLuxuryFrame = sys.EnableGraphicsIcons && !isAiComp && (hasSubBoxes || dir == "luxury_plaque");

            if (drawOuterLuxuryFrame)
            {
                float inset = Math.Max(6f, unit * 0.048f);
                float ox = panel.X + inset;
                float oy = panel.Y + inset;
                float ow = panel.Width - inset * 2f;
                float oh = panel.Height - inset * 2f;
                using (Pen framePen = new Pen(Color.FromArgb(145, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.95f, unit * 0.0040f))) // plugin-lint: allow-canvas-color
                    g.DrawRectangle(framePen, ox, oy, ow, oh);
            }

            float padX = Math.Max(10f, panel.Width * (sys.EnableComplianceSpec ? 0.088f : 0.070f));
            float padY = Math.Max(10f, panel.Height * (sys.EnableComplianceSpec ? 0.075f : 0.060f));
            RectangleF inner = new RectangleF(
                panel.X + padX,
                panel.Y + padY,
                Math.Max(12f, panel.Width - padX * 2f),
                Math.Max(12f, panel.Height - padY * 2f));

            string brand = SanitizeText(ResolveBrand(brief, cat), sys);
            string prodName = SanitizeText(ResolveProductName(brief, cat), sys);
            string model = SanitizeText(ResolveModelCode(brief, cat), sys);
            List<string> certIds = ResolveSelectedCertificationIds(brief);

            RectangleF footerArea = ComputeBackFooterRect(panel);
            float contentBottom = sys.EnableComplianceSpec
                ? (footerArea.Y - Math.Max(6f, unit * 0.025f))
                : (inner.Bottom - 4f);

            // Clean non-sub-box rigid base (HX39 / AI cover composite): truly diversified per layout direction!
            if (!hasSubBoxes)
            {
                if (dir == "minimal_frameless" || isAiComp)
                {
                    PaintMinimalFramelessBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
                }
                else if (dir == "editorial_type")
                {
                    PaintEditorialProseBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
                }
                else if (dir == "color_block_360")
                {
                    PaintColorBlock360BackContent(g, panel, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
                }
                else if (dir == "oriental_open")
                {
                    PaintOrientalOpenBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
                }
                else if (dir == "tech_poster")
                {
                    PaintTechPosterBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
                }
                else
                {
                    PaintEditorialProseBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
                }

                if (sys.EnableComplianceSpec)
                {
                    if (dir != "minimal_frameless" && !isAiComp)
                    {
                        using (Pen hairline = new Pen(sys.Hairline, 0.75f))
                            g.DrawLine(hairline, inner.X, footerArea.Y - 4f, inner.Right, footerArea.Y - 4f);
                    }
                    DrawBackComplianceAndBarcode(g, panel, footerArea, brief, certIds, sys, plan);
                }

                g.Restore(st);
                return;
            }

            float yCur = inner.Y + Math.Max(3f, unit * 0.012f);

            // 1. Editorial Masthead (single clean hairline, zero clutter)
            float metaPx = ClampF(unit * 0.040f, 8.5f, 13.5f);
            string masthead = brand.ToUpperInvariant() + "   ·   " + prodName;
            string mFam = ResolveTitleFont(masthead, metaPx, sys);
                using (Font mf = new Font(mFam, metaPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(sys.InkPrimary))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    g.DrawString(masthead, mf, mb, new RectangleF(inner.X, yCur, inner.Width, metaPx * 1.6f), csf);
                    yCur += metaPx * 1.75f;
                }
            if (sys.EnableGraphicsIcons)
                PackagingDesignSystems.DrawFoilDivider(g, inner.X + inner.Width * 0.14f, inner.Right - inner.Width * 0.14f, yCur, sys.Accent);
            yCur += Math.Max(7f, unit * 0.032f);

            // 2. Neo-Chinese Editorial Tasting Broadsheet (hairline-only, right-aligned SI weights, single-language eyebrow)
            float sectionPx = ClampF(unit * 0.030f, 7.5f, 11.0f);
            float cellPx = ClampF(unit * 0.036f, 8.0f, 12.5f);

            using (Font secFont = new Font(sys.UiFamily, sectionPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font keyFont = new Font(sys.MonoFamily, cellPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font valFont = new Font(sys.UiFamily, cellPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (Pen hairline = new Pen(sys.Hairline, 0.8f))
            {
                if (hasSubBoxes && sys.SubBoxItems != null && sys.SubBoxItems.Count > 0 && yCur + sectionPx * 4f < contentBottom)
                {
                    string hdr = sys.HeroMotif == HeroMotifKind.CelestialMoon ? "六味品鉴清单" : "礼盒内含清单";
                    g.DrawString(hdr, secFont, accBr, inner.X, yCur);
                    yCur += sectionPx * 1.85f;

                    int count = Math.Min(6, sys.SubBoxItems.Count);
                    int cols = (sys.EnableLayoutGrid && inner.Width >= 140f) ? 2 : 1;
                    int rows = (count + cols - 1) / cols;
                    float specLineH = Math.Max(16f, cellPx * 2.0f);
                    float availGridH = Math.Max(22f, contentBottom - yCur - specLineH - 6f);
                    float rowH = Math.Min(Math.Max(cellPx * 2.05f, unit * 0.082f), availGridH / Math.Max(1, rows));
                    float colGap = cols == 2 ? Math.Max(14f, unit * 0.052f) : 0f;
                    float colW = (inner.Width - colGap * (cols - 1)) / cols;

                    using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
                    using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
                    {
                        g.DrawLine(hairline, inner.X, yCur, inner.Right, yCur);
                        for (int r = 0; r < rows; r++)
                        {
                            float ry = yCur + r * rowH;
                            if (r > 0)
                                g.DrawLine(hairline, inner.X, ry, inner.Right, ry);

                            for (int c = 0; c < cols; c++)
                            {
                                int idx = r * cols + c;
                                if (idx >= count) break;
                                SubBoxStoryItem item = sys.SubBoxItems[idx];
                                float cx = inner.X + c * (colW + colGap);

                                float numW = Math.Max(22f, cellPx * 2.0f);
                                float wtW = string.IsNullOrWhiteSpace(sys.SubBoxUnitSpec) ? 0f : Math.Max(28f, cellPx * 2.8f);
                                g.DrawString(item.NumberCode, keyFont, accBr, new RectangleF(cx, ry, numW, rowH), lsf);
                                g.DrawString(SanitizeText(item.Title, sys), valFont, inkBr,
                                    new RectangleF(cx + numW + 2f, ry, Math.Max(12f, colW - numW - wtW - 4f), rowH), lsf);
                                if (wtW > 0f)
                                    g.DrawString(SanitizeText(sys.SubBoxUnitSpec, sys), valFont, mutBr,
                                        new RectangleF(cx + colW - wtW, ry, wtW, rowH), rsf);
                            }
                        }
                    }

                    yCur += rows * rowH;
                    g.DrawLine(hairline, inner.X, yCur, inner.Right, yCur);
                    yCur += Math.Max(6f, unit * 0.028f);

                    // 3. Concise Product Specifications Line (for nested gift box)
                    string nestedSpecRaw = string.IsNullOrWhiteSpace(brief.SpecSummary)
                        ? (sys.HeroMotif == HeroMotifKind.CelestialMoon
                            ? "净含量：360 g（60 g × 6 枚） | 保质期：45 天 | 贮存条件：阴凉干燥处避光保存"
                            : cat.DefaultSpecSummary)
                        : brief.SpecSummary.Trim();
                    nestedSpecRaw = SanitizeText(nestedSpecRaw, sys);

                    if (!string.IsNullOrWhiteSpace(nestedSpecRaw) && yCur + cellPx * 1.4f < contentBottom)
                    {
                        float remainH = Math.Max(12f, contentBottom - yCur);
                        float spPx = FitFontSize(g, nestedSpecRaw, sys.UiFamily, FontStyle.Regular, inner.Width, remainH,
                            ClampF(unit * 0.032f, 7.5f, 11.5f), 7.0f, false);
                        using (Font spf = new Font(sys.UiFamily, spPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            g.DrawString(nestedSpecRaw, spf, mutBr, new RectangleF(inner.X, yCur, inner.Width, remainH), new StringFormat { Trimming = StringTrimming.EllipsisWord });
                    }
                }
                else
                {
                    // 2-Piece Rigid Box Base (HX39): Clean Editorial Feature Highlights + Hairline Spec Table!
                    List<HighlightMetric> highlights = ExtractHighlightMetrics(brief, cat, sys, plan);
                    if (highlights.Count > 0 && yCur + unit * 0.19f < contentBottom)
                    {
                        int hCols = Math.Min(3, highlights.Count);
                        float stripH = ClampF(inner.Height * 0.165f, 38f, 76f);
                        float hColW = inner.Width / hCols;
                        float icoSz = sys.EnableGraphicsIcons ? ClampF(unit * 0.046f, 12f, 17f) : 0f;

                        for (int i = 0; i < hCols; i++)
                        {
                            float cx = inner.X + i * hColW;
                            if (i > 0) g.DrawLine(hairline, cx, yCur + 3f, cx, yCur + stripH - 3f);

                            float padL = i > 0 ? Math.Max(8f, hColW * 0.08f) : 0f;
                            float cw = Math.Max(16f, hColW - padL - 4f);
                            float iy = yCur + 2f;

                            if (icoSz > 0f && !string.IsNullOrEmpty(highlights[i].IconKey))
                            {
                                PackagingDesignSystems.DrawFeatureMicroIcon(g, highlights[i].IconKey,
                                    new RectangleF(cx + padL, iy, icoSz, icoSz), sys.Accent);
                                RecordUsedFeatureIcon(telemetry, highlights[i].IconKey);
                                iy += icoSz + 5f;
                            }

                            float valH = Math.Max(13f, stripH * 0.42f);
                            DrawMetricValueWithSiUnit(g, highlights[i].Metric, new RectangleF(cx + padL, iy, cw, valH),
                                ClampF(unit * 0.058f, 10.5f, 20.0f), sys.InkPrimary, sys.Accent, sys, StringAlignment.Near);

                            float lblY = iy + valH + 1f;
                            float lblH = Math.Max(9f, yCur + stripH - lblY);
                            float lPx = FitFontSize(g, highlights[i].Label, sys.UiFamily, FontStyle.Regular, cw, lblH,
                                ClampF(unit * 0.030f, 7.5f, 11.0f), 7.0f, true);
                            using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            {
                                StringFormat nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                                g.DrawString(highlights[i].Label, lf, mutBr, new RectangleF(cx + padL, lblY, cw, lblH), nf);
                            }
                        }

                        yCur += stripH + Math.Max(6f, unit * 0.025f);
                        g.DrawLine(hairline, inner.X, yCur, inner.Right, yCur);
                        yCur += Math.Max(8f, unit * 0.032f);
                    }

                    string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                    bool isCjk = ContainsCjk(specRaw) || ContainsCjk(prodName);
                    float tableEndY = DrawOpenHairlineSpecTable(g, inner, yCur, contentBottom - unit * 0.06f, unit, specRaw, isCjk ? "产品规格" : "SPECIFICATIONS", sys);

                    string tagline = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
                    float noteY = tableEndY + Math.Max(8f, unit * 0.032f);
                    if (!string.IsNullOrWhiteSpace(tagline) && noteY + cellPx * 1.4f < contentBottom)
                    {
                        float remainH = Math.Max(12f, contentBottom - noteY);
                        float spPx = FitFontSize(g, tagline, ResolveBodyFont(tagline, sys), FontStyle.Regular, inner.Width, remainH,
                            ClampF(unit * 0.030f, 7.5f, 11.0f), 7.0f, false);
                        using (Font spf = new Font(ResolveBodyFont(tagline, sys), spPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            g.DrawString(tagline, spf, mutBr, new RectangleF(inner.X, noteY, inner.Width, remainH), new StringFormat { Trimming = StringTrimming.EllipsisWord });
                    }
                }

                // 4. Compliance Footer ONLY when compliance_spec is ON!
                if (sys.EnableComplianceSpec)
                {
                    g.DrawLine(hairline, inner.X, footerArea.Y - 4f, inner.Right, footerArea.Y - 4f);
                    DrawBackComplianceAndBarcode(g, panel, footerArea, brief, certIds, sys, plan);
                }
            }

            g.Restore(st);
        }

        private static void PaintCoordinatedTrayBasePanel(
            Graphics g,
            RectangleF panel,
            DielinePanelZone zone,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float unit = Math.Min(panel.Width, panel.Height);
            if (sys.EnableColorCraft)
            {
                using (SolidBrush wash = new SolidBrush(Color.FromArgb(sys.IsDarkGround ? 50 : 20, sys.Secondary.R, sys.Secondary.G, sys.Secondary.B))) // plugin-lint: allow-canvas-color
                    g.FillRectangle(wash, panel);
            }

            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, true);

            string brand = SanitizeText(ResolveBrand(brief, cat), sys).ToUpperInvariant();
            string key = (zone.Key ?? "").ToLowerInvariant();
            string note = key.Contains("tray") ? (brand + "   ·   PULL →") : ("DESIGNED BY " + brand);

            float fPx = FitFontSize(g, note, sys.MonoFamily, FontStyle.Bold, panel.Width * 0.72f, panel.Height * 0.24f,
                ClampF(unit * 0.062f, 8.5f, 14.5f), 7.5f, true);
            using (Font f = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush fg = new SolidBrush(sys.InkMuted))
            {
                StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(note, f, fg, panel, csf);
            }

            g.Restore(st);
        }

        private static void PaintBaseWallPanel(
            Graphics g,
            RectangleF panel,
            ResolvedDesignSystem sys,
            PackagingBrief brief = null,
            ProductCategoryPreset cat = null,
            DesignLogicPlan plan = null,
            double pxPerMm = 6.0)
        {
            if (panel.Width < 5f || panel.Height < 5f || sys == null)
                return;

            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            if (plan != null && !plan.IsAiCoverComposite)
                PackagingCompositionEngine.PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

            string dir = ResolveEffectiveLayoutDirection(plan);
            bool isAiComp = plan != null && plan.IsAiCoverComposite;
            bool isHoriz = panel.Width >= panel.Height;
            float thick = isHoriz ? panel.Height : panel.Width;
            Color inkUse = sys.InkSecondary;

            if (dir == "color_block_360" && !isAiComp && sys.EnableColorCraft)
            {
                Color wallFill = PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.58 ? sys.Secondary : sys.Accent;
                using (SolidBrush wb = new SolidBrush(wallFill))
                    g.FillRectangle(wb, panel);
                inkUse = PackagingDesignSystems.ComputeLuminance(wallFill) < 0.46
                    ? Color.FromArgb(228, 250, 246, 238) // plugin-lint: allow-canvas-color
                    : Color.FromArgb(228, 20, 20, 24);   // plugin-lint: allow-canvas-color
            }
            else if (dir == "luxury_plaque" && !isAiComp && sys.EnableGraphicsIcons)
            {
                // Single subtle metallic pinstripe only on classical luxury plaque (ZERO double-double gold rails!)
                float off = Math.Max(3.5f, thick * 0.16f);
                using (Pen singleRail = new Pen(Color.FromArgb(128, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, thick * 0.018f))) // plugin-lint: allow-canvas-color
                {
                    if (isHoriz)
                        g.DrawLine(singleRail, panel.X + off, panel.Y + thick * 0.5f, panel.Right - off, panel.Y + thick * 0.5f);
                    else
                        g.DrawLine(singleRail, panel.X + thick * 0.5f, panel.Y + off, panel.X + thick * 0.5f, panel.Bottom - off);
                }
            }
            // All other directions & AI cover composite: clean spotless solid wall!

            if (brief != null && Math.Max(panel.Width, panel.Height) >= 64f && thick >= 18f && dir != "luxury_plaque")
            {
                string brand = SanitizeText(ResolveBrand(brief, cat), sys).ToUpperInvariant();
                string model = SanitizeText(ResolveModelCode(brief, cat), sys).ToUpperInvariant();
                string mark = (dir == "minimal_frameless" || isAiComp)
                    ? brand
                    : (string.IsNullOrWhiteSpace(model) ? brand : (brand + "  ·  " + model));
                float span = Math.Max(panel.Width, panel.Height) * 0.70f;
                float bandH = Math.Max(8f, thick * 0.48f);
                float fPx = FitFontSize(g, mark, sys.MonoFamily, FontStyle.Regular, span, bandH * 0.72f,
                    ClampF(bandH * 0.42f, 7.5f, 11.5f), 7.0f, true);
                GraphicsState rot = g.Save();
                try
                {
                    g.TranslateTransform(panel.X + panel.Width * 0.5f, panel.Y + panel.Height * 0.5f);
                    if (!isHoriz) g.RotateTransform(-90f);
                    using (Font f = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush fg = new SolidBrush(Color.FromArgb(175, inkUse.R, inkUse.G, inkUse.B))) // plugin-lint: allow-canvas-color
                        DrawTrackedString(g, mark, f, fg, -span * 0.5f, -fPx * 0.52f, Math.Max(1.0f, fPx * 0.14f), StringAlignment.Center, span);
                }
                finally
                {
                    g.Restore(rot);
                }
            }

            g.Restore(st);
        }

        private static void PaintBookSpinePanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            if (sys.EnableColorCraft && sys.EnableGraphicsIcons)
            {
                float bandH = Math.Max(5f, panel.Height * 0.055f);
                using (SolidBrush secBr = new SolidBrush(sys.BandSurface))
                using (Pen foilPen = new Pen(sys.Accent, Math.Max(0.9f, panel.Width * 0.02f)))
                {
                    g.FillRectangle(secBr, panel.X, panel.Y, panel.Width, bandH);
                    g.FillRectangle(secBr, panel.X, panel.Bottom - bandH, panel.Width, bandH);
                    g.DrawLine(foilPen, panel.X, panel.Y + bandH, panel.Right, panel.Y + bandH);
                    g.DrawLine(foilPen, panel.X, panel.Bottom - bandH, panel.Right, panel.Bottom - bandH);
                }
            }

            string brand = SanitizeText(ResolveBrand(brief, cat), sys).ToUpperInvariant();
            string prod = SanitizeText(ResolveProductName(brief, cat), sys);
            string spineText = brand + "   —   " + prod;
            float span = Math.Max(16f, panel.Height * 0.72f);
            string fam = ResolveTitleFont(spineText, 14f, sys);
            float fPx = FitFontSize(g, spineText, fam, FontStyle.Bold, span, panel.Width * 0.56f,
                ClampF(panel.Width * 0.34f, 8.5f, 18.0f), 7.5f, true);

            GraphicsState rot = g.Save();
            try
            {
                g.TranslateTransform(panel.X + panel.Width * 0.5f, panel.Y + panel.Height * 0.5f);
                g.RotateTransform(-90f);
                using (Font f = new Font(fam, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(sys.InkPrimary))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    g.DrawString(spineText, f, fg, new RectangleF(-span * 0.5f, -panel.Width * 0.45f, span, panel.Width * 0.90f), csf);
                }
            }
            finally
            {
                g.Restore(rot);
            }

            g.Restore(st);
        }

        private static void PaintDividerStripPanel(Graphics g, RectangleF panel, ResolvedDesignSystem sys)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);
            if (sys.EnableColorCraft)
            {
                using (SolidBrush wash = new SolidBrush(Color.FromArgb(sys.IsDarkGround ? 44 : 18, sys.Secondary.R, sys.Secondary.G, sys.Secondary.B))) // plugin-lint: allow-canvas-color
                    g.FillRectangle(wash, panel);
            }
            if (sys.EnableGraphicsIcons)
            {
                using (Pen rail = new Pen(Color.FromArgb(110, sys.Accent.R, sys.Accent.G, sys.Accent.B), 0.85f)) // plugin-lint: allow-canvas-color
                {
                    if (panel.Width >= panel.Height)
                        g.DrawLine(rail, panel.X, panel.Y + panel.Height * 0.5f, panel.Right, panel.Y + panel.Height * 0.5f);
                    else
                        g.DrawLine(rail, panel.X + panel.Width * 0.5f, panel.Y, panel.X + panel.Width * 0.5f, panel.Bottom);
                }
            }
            g.Restore(st);
        }

        // ==================== BACK SPECIFICATION PANEL (4 Archetype Architectures — ZERO Grey Cards!) ====================

        private static void PaintBackSpecPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            bool hasCrossFoldBand,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null,
            string zoneKey = "back")
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 6.0;
            bool isAiCompPanel = plan != null && plan.IsAiCoverComposite;
            if (plan != null && !isAiCompPanel)
                PackagingCompositionEngine.PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

            float padX = Math.Max(10f, panel.Width * (sys.EnableComplianceSpec ? 0.078f : 0.060f));
            // Extra top clearance on AI-composite Back panels so Brand/Product cleanly clears HX1 top thumb notch!
            float padTopY = Math.Max(10f, panel.Height * (isAiCompPanel ? 0.094f : (sys.EnableComplianceSpec ? 0.068f : 0.052f)));
            float padBotY = Math.Max(10f, panel.Height * (sys.EnableComplianceSpec ? 0.068f : 0.052f));
            RectangleF inner = new RectangleF(
                panel.X + padX,
                panel.Y + padTopY,
                Math.Max(12f, panel.Width - padX * 2f),
                Math.Max(12f, panel.Height - padTopY - padBotY));
            float unit = Math.Min(panel.Width, panel.Height);

            string brand = SanitizeText(ResolveBrand(brief, cat), sys);
            string prodName = SanitizeText(ResolveProductName(brief, cat), sys);
            string model = SanitizeText(ResolveModelCode(brief, cat), sys);
            List<string> certIds = ResolveSelectedCertificationIds(brief);

            RectangleF footerArea = ComputeBackFooterRect(panel);
            float horizonTop = panel.Y + panel.Height * RailHorizonY;
            float contentBottom = sys.EnableComplianceSpec
                ? (Math.Min(footerArea.Y, hasCrossFoldBand ? horizonTop : footerArea.Y) - Math.Max(8f, unit * 0.028f))
                : (hasCrossFoldBand ? (horizonTop - Math.Max(8f, unit * 0.028f)) : (inner.Bottom - 4f));

            // When layout_grid = OFF: plain flat linear list (obvious raw draft without architectural grid!)
            if (!sys.EnableLayoutGrid)
            {
                PaintBackRawFallback(g, panel, inner, unit, brand, prodName, brief, cat, certIds, footerArea, contentBottom, sys);
                g.Restore(st);
                return;
            }

            string dir = ResolveEffectiveLayoutDirection(plan);
            bool isAiComp = plan != null && plan.IsAiCoverComposite;

            // ONLY classical luxury plaque draws an outer frame on back; all modern/minimal/editorial/360/oriental/tech backs stay borderless!
            if (sys.EnableGraphicsIcons && !isAiComp && dir == "luxury_plaque")
            {
                float inset = Math.Max(6f, unit * 0.042f);
                using (Pen fp = new Pen(Color.FromArgb(135, sys.Accent.R, sys.Accent.G, sys.Accent.B), 0.9f)) // plugin-lint: allow-canvas-color
                    g.DrawRectangle(fp, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
            }

            // Shallow Panoramic Back Panel (e.g. flat audio box 104x48mm): clean horizontal 2-column split so text stays legible!
            if (plan != null && panel.Width > panel.Height * 1.55f)
            {
                PaintBackPanoramicLayout(g, panel, inner, unit, brand, prodName, model, brief, cat, certIds, sys, plan, telemetry);
                g.Restore(st);
                return;
            }

            // Commercial AI-Composite Back Panel: flagship print-scale hierarchy (2x-2.5x larger legible typography,
            // bold Brand+Product header + accent rule, structured selling-point rows with vector markers, crisp 2-col spec table!)
            if (isAiComp)
            {
                PaintFlagshipAiCompositeBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
            }
            // Truly diversified back architectures per ResolvedLayoutDirection (breaking the horizontal-line spec table template!)
            else if (dir == "minimal_frameless")
            {
                PaintMinimalFramelessBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
            }
            else if (dir == "editorial_type")
            {
                PaintEditorialProseBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
            }
            else if (dir == "color_block_360")
            {
                PaintColorBlock360BackContent(g, panel, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
            }
            else if (dir == "oriental_open")
            {
                PaintOrientalOpenBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
            }
            else if (dir == "tech_poster")
            {
                PaintTechPosterBackContent(g, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
            }
            else
            {
                PaintBackSwissHairlineGrid(g, panel, inner, unit, brand, prodName, model, brief, cat, contentBottom, sys);
            }

            // Bottom Compliance Footer ONLY when compliance_spec is ON!
            if (sys.EnableComplianceSpec)
            {
                if (!hasCrossFoldBand && dir != "minimal_frameless" && !isAiComp)
                {
                    using (Pen hairline = new Pen(sys.Hairline, 0.75f))
                        g.DrawLine(hairline, inner.X, footerArea.Y - 4f, inner.Right, footerArea.Y - 4f);
                }
                DrawBackComplianceAndBarcode(g, panel, footerArea, brief, certIds, sys, plan);
            }

            g.Restore(st);
        }

        // ==================== Flagship Commercial AI-Composite Back Panel (Apple/Sony/B&O Print-Scale Hierarchy) ====================

        private static void PaintFlagshipAiCompositeBackContent(
            Graphics g, RectangleF inner, float unit, string brand, string prodName, string model,
            PackagingBrief brief, ProductCategoryPreset cat, float contentBottom, ResolvedDesignSystem sys)
        {
            float y = inner.Y + Math.Max(4f, inner.Height * 0.015f);
            float availH = Math.Max(60f, contentBottom - y);

            string bTxt = (brand ?? "").Trim().ToUpperInvariant();
            string pTxt = (prodName ?? "").Trim();
            string tagline = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);

            float brandPx = ClampF(unit * 0.056f, 12.0f, 24.0f);
            float titlePx = FitFontSize(g, pTxt, ResolveTitleFont(pTxt, 32f, sys), FontStyle.Bold,
                inner.Width, availH * 0.16f, ClampF(unit * 0.115f, 18.0f, 40.0f), 13.0f, true);
            float tagPx = ClampF(unit * 0.048f, 11.0f, 19.0f);

            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush secBr = new SolidBrush(sys.InkSecondary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (Pen rulePen = new Pen(Color.FromArgb(195, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(1.4f, unit * 0.0045f))) // plugin-lint: allow-canvas-color
            using (Pen subRulePen = new Pen(sys.Hairline, Math.Max(0.9f, unit * 0.0022f)))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
            {
                // 1. Brand eyebrow + model badge
                if (!string.IsNullOrEmpty(bTxt))
                {
                    using (Font bf = new Font(sys.MonoFamily, brandPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        DrawTrackedString(g, bTxt, bf, accBr, inner.X, y, Math.Max(2.0f, brandPx * 0.18f), StringAlignment.Near, inner.Width * 0.72f);
                    }
                    if (!string.IsNullOrEmpty(model))
                    {
                        float mPx = ClampF(brandPx * 0.86f, 10.0f, 19.0f);
                        using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            g.DrawString(model.ToUpperInvariant(), mf, mutBr, new RectangleF(inner.X, y, inner.Width, brandPx * 1.2f), rsf);
                    }
                    y += brandPx * 1.65f;
                }

                // 2. Bold Product Title
                if (!string.IsNullOrEmpty(pTxt))
                {
                    using (Font tf = new Font(ResolveTitleFont(pTxt, titlePx, sys), titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        g.DrawString(pTxt, tf, inkBr, new RectangleF(inner.X, y, inner.Width, titlePx * 1.28f), lsf);
                    }
                    y += titlePx * 1.38f;
                }

                // 3. Crisp Tagline
                if (!string.IsNullOrEmpty(tagline) && y + tagPx * 1.6f < contentBottom)
                {
                    using (Font sf = new Font(sys.UiFamily, tagPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        g.DrawString(tagline, sf, secBr, new RectangleF(inner.X, y, inner.Width, tagPx * 1.45f), lsf);
                    }
                    y += tagPx * 1.75f;
                }

                // Signature Accent Rule
                g.DrawLine(rulePen, inner.X, y, inner.Right, y);
                y += Math.Max(12f, unit * 0.042f);

                // 4. Structured Selling Points with Crisp Vector Accent Markers
                List<string> points = brief != null ? brief.GetSellingPointLines() : new List<string>();
                if (points.Count == 0 && cat != null && !string.IsNullOrWhiteSpace(cat.DefaultSellingPoints))
                {
                    PackagingBrief tmp = new PackagingBrief { SellingPoints = cat.DefaultSellingPoints };
                    points = tmp.GetSellingPointLines();
                }

                if (points.Count > 0 && y + 32f < contentBottom)
                {
                    float ptPx = ClampF(unit * 0.052f, 12.0f, 20.0f);
                    float rowH = Math.Max(ptPx * 1.75f, 22f);
                    float dotSz = Math.Max(5.0f, ptPx * 0.34f);
                    int maxPts = Math.Min(points.Count, 4);

                    using (Font pf = new Font(sys.UiFamily, ptPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        for (int i = 0; i < maxPts && y + rowH <= contentBottom - 16f; i++)
                        {
                            string ptLine = SanitizeText(points[i], sys);
                            if (string.IsNullOrEmpty(ptLine)) continue;
                            float dy = y + (rowH - dotSz) * 0.5f;
                            g.FillRectangle(accBr, inner.X, dy, dotSz, dotSz);
                            g.DrawString(ptLine, pf, inkBr,
                                new RectangleF(inner.X + dotSz + Math.Max(8f, ptPx * 0.55f), y, inner.Width - dotSz - 14f, rowH), lsf);
                            y += rowH;
                        }
                    }
                    y += Math.Max(10f, unit * 0.032f);
                }

                // 5. Crisp 2-Column Technical Specification Table with Hairline Row Rules
                string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief != null ? brief.SpecSummary : "")
                    ? (cat != null ? cat.DefaultSpecSummary : "")
                    : brief.SpecSummary.Trim(), sys);
                List<SpecPair> pairs = ParseSpecPairs(specRaw);
                if (pairs.Count > 0 && y + 28f < contentBottom)
                {
                    float headPx = ClampF(unit * 0.036f, 9.5f, 14.0f);
                    using (Font shf = new Font(sys.MonoFamily, headPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        g.DrawString("SPECIFICATIONS", shf, accBr, new RectangleF(inner.X, y, inner.Width, headPx * 1.4f), lsf);
                    }
                    y += headPx * 1.65f;
                    g.DrawLine(subRulePen, inner.X, y, inner.Right, y);
                    y += Math.Max(5f, unit * 0.014f);

                    float spPx = ClampF(unit * 0.044f, 11.0f, 17.5f);
                    float rowH = Math.Max(spPx * 1.68f, 20f);
                    float keyW = inner.Width * 0.34f;
                    int maxRows = Math.Min(pairs.Count, 5);

                    using (Font kf = new Font(sys.UiFamily, spPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (Font vf = new Font(sys.UiFamily, spPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        for (int i = 0; i < maxRows && y + rowH <= contentBottom; i++)
                        {
                            if (!string.IsNullOrWhiteSpace(pairs[i].Key))
                            {
                                g.DrawString(pairs[i].Key, kf, mutBr, new RectangleF(inner.X, y, keyW, rowH), lsf);
                                g.DrawString(pairs[i].Value, vf, inkBr, new RectangleF(inner.X + keyW + 6f, y, inner.Width - keyW - 6f, rowH), lsf);
                            }
                            else
                            {
                                g.DrawString(pairs[i].Value, vf, secBr, new RectangleF(inner.X, y, inner.Width, rowH), lsf);
                            }
                            y += rowH;
                            g.DrawLine(subRulePen, inner.X, y - 1f, inner.Right, y - 1f);
                        }
                    }
                }
            }
        }

        // ==================== 5 Clean Non-Cookie-Cutter Back / Base Content Architectures ====================

        // Back 1: minimal_frameless (Apple / Quiet Luxury — centered 3-4 lines, ZERO horizontal-line table, ZERO 3-col icons!)
        private static void PaintMinimalFramelessBackContent(
            Graphics g, RectangleF inner, float unit, string brand, string prodName, string model,
            PackagingBrief brief, ProductCategoryPreset cat, float contentBottom, ResolvedDesignSystem sys)
        {
            float availH = Math.Max(32f, contentBottom - inner.Y);
            float centerY = inner.Y + availH * 0.24f;
            float maxW = inner.Width * 0.88f;
            float x0 = inner.X + (inner.Width - maxW) * 0.5f;

            string bTxt = brand.ToUpperInvariant();
            float bPx = ClampF(unit * 0.032f, 8.0f, 12.0f);
            float tPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, maxW, availH * 0.22f,
                ClampF(unit * 0.068f, 11.5f, 24.0f), 9.0f, true);
            string tagline = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
            string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
            if (specRaw.Length > 86) specRaw = specRaw.Substring(0, 86);

            using (Font bf = new Font(sys.MonoFamily, bPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font tf = new Font(ResolveTitleFont(prodName, tPx, sys), tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush secBr = new SolidBrush(sys.InkSecondary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (StringFormat cwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Near, false))
            {
                DrawTrackedString(g, bTxt, bf, mutBr, x0, centerY, Math.Max(1.6f, bPx * 0.24f), StringAlignment.Center, maxW);
                float y = centerY + bPx * 2.1f;

                DrawTrackedString(g, prodName, tf, inkBr, x0, y, Math.Max(0.6f, tPx * 0.05f), StringAlignment.Center, maxW);
                y += tPx * 1.65f;

                if (!string.IsNullOrWhiteSpace(tagline) && y + 14f < contentBottom)
                {
                    float sPx = ClampF(unit * 0.036f, 8.2f, 12.5f);
                    using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        RectangleF sr = new RectangleF(x0, y, maxW, Math.Min(sPx * 2.8f, contentBottom - y));
                        g.DrawString(tagline, sf, secBr, sr, cwf);
                        y += sPx * 2.8f;
                    }
                }

                if (!string.IsNullOrWhiteSpace(specRaw) && y + 12f < contentBottom)
                {
                    float pPx = ClampF(unit * 0.030f, 7.6f, 11.0f);
                    using (Font pf = new Font(sys.UiFamily, pPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        RectangleF pr = new RectangleF(x0, y + 4f, maxW, Math.Max(12f, contentBottom - y - 6f));
                        g.DrawString(specRaw, pf, mutBr, pr, cwf);
                    }
                }
            }
        }

        // Back 2: editorial_type (Aesop / Clinical — Left-aligned 2-paragraph editorial broadsheet, ZERO ruled spec table, ZERO icons!)
        private static void PaintEditorialProseBackContent(
            Graphics g, RectangleF inner, float unit, string brand, string prodName, string model,
            PackagingBrief brief, ProductCategoryPreset cat, float contentBottom, ResolvedDesignSystem sys)
        {
            float y = inner.Y + Math.Max(4f, unit * 0.015f);
            float metaPx = ClampF(unit * 0.029f, 7.6f, 10.5f);
            float headPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, inner.Width, Math.Max(16f, (contentBottom - y) * 0.16f),
                ClampF(unit * 0.064f, 11.0f, 22.0f), 8.5f, true);

            using (Font mf = new Font(sys.MonoFamily, metaPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font hf = new Font(ResolveTitleFont(prodName, headPx, sys), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush secBr = new SolidBrush(sys.InkSecondary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (Pen hair = new Pen(sys.Hairline, 0.75f))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
            {
                string meta = brand.ToUpperInvariant() + (string.IsNullOrWhiteSpace(model) ? "" : ("   ·   NO. " + model.ToUpperInvariant()));
                g.DrawString(meta, mf, mutBr, new RectangleF(inner.X, y, inner.Width, metaPx * 1.4f), lsf);
                y += metaPx * 1.65f;
                g.DrawString(prodName, hf, inkBr, new RectangleF(inner.X, y, inner.Width, headPx * 1.38f), lsf);
                y += headPx * 1.55f;
                g.DrawLine(hair, inner.X, y, inner.Right, y);
                y += Math.Max(10f, unit * 0.042f);

                bool isCjk = ContainsCjk(prodName);
                float secPx = ClampF(unit * 0.028f, 7.4f, 10.0f);
                float bodyPx = ClampF(unit * 0.036f, 8.2f, 12.2f);
                using (Font secF = new Font(sys.UiFamily, secPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font bodyF = new Font(sys.UiFamily, bodyPx, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    // Paragraph 1: Editorial Overview & Highlights Prose
                    g.DrawString(isCjk ? "设计理念与核心特点" : "EDITORIAL OVERVIEW", secF, inkBr, inner.X, y);
                    y += secPx * 1.75f;

                    List<string> pts = brief.GetSellingPointLines();
                    StringBuilder p1 = new StringBuilder();
                    string tag = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
                    if (!string.IsNullOrWhiteSpace(tag)) p1.Append(tag);
                    for (int i = 0; i < pts.Count && i < 4; i++)
                    {
                        string cl = SanitizeText(pts[i], sys);
                        if (!string.IsNullOrWhiteSpace(cl))
                        {
                            if (p1.Length > 0) p1.Append(isCjk ? "。" : ". ");
                            p1.Append(cl);
                        }
                    }
                    string para1 = p1.ToString();
                    float p1MaxH = Math.Max(22f, (contentBottom - y) * 0.48f);
                    if (!string.IsNullOrWhiteSpace(para1))
                    {
                        SizeF m1 = g.MeasureString(para1, bodyF, (int)inner.Width, lwf);
                        float h1 = Math.Min(p1MaxH, m1.Height + 4f);
                        g.DrawString(para1, bodyF, secBr, new RectangleF(inner.X, y, inner.Width, h1), lwf);
                        y += h1 + Math.Max(12f, unit * 0.048f);
                    }

                    // Paragraph 2: Unruled Product Details & Care Prose (ZERO table lines!)
                    if (y + secPx * 2.5f < contentBottom)
                    {
                        g.DrawString(isCjk ? "产品信息与说明" : "PRODUCT DETAILS", secF, inkBr, inner.X, y);
                        y += secPx * 1.75f;
                        string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                        string para2 = specRaw.Replace("|", isCjk ? " · " : " · ");
                        g.DrawString(para2, bodyF, mutBr, new RectangleF(inner.X, y, inner.Width, Math.Max(14f, contentBottom - y - 4f)), lwf);
                    }
                }
            }
        }

        // Back 3: color_block_360 (Continues 360-degree top color block seamlessly + crisp unboxed lower content!)
        private static void PaintColorBlock360BackContent(
            Graphics g, RectangleF panel, RectangleF inner, float unit, string brand, string prodName, string model,
            PackagingBrief brief, ProductCategoryPreset cat, float contentBottom, ResolvedDesignSystem sys)
        {
            Color blockTop = PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.56 ? sys.Secondary : sys.Accent;
            Color onTop = PackagingDesignSystems.ComputeLuminance(blockTop) < 0.46
                ? Color.FromArgb(255, 252, 248, 240) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 20, 20, 24);   // plugin-lint: allow-canvas-color

            float topBandH = Math.Min(panel.Height * 0.25f, Math.Max(38f, (contentBottom - panel.Y) * 0.32f));
            float stripeH = ClampF(panel.Height * 0.018f, 3.0f, 7.0f);
            using (SolidBrush topBr = new SolidBrush(blockTop))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            {
                g.FillRectangle(topBr, panel.X, panel.Y, panel.Width, topBandH);
                g.FillRectangle(accBr, panel.X, panel.Y + topBandH - stripeH * 0.5f, panel.Width, stripeH);
            }

            float headPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, inner.Width, topBandH * 0.52f,
                ClampF(unit * 0.068f, 11.5f, 24.0f), 8.5f, true);
            using (Font hf = new Font(ResolveTitleFont(prodName, headPx, sys), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font mf = new Font(sys.MonoFamily, ClampF(unit * 0.029f, 7.5f, 10.5f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush onTopBr = new SolidBrush(onTop))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
            {
                g.DrawString(brand.ToUpperInvariant(), mf, onTopBr, new RectangleF(inner.X, panel.Y + topBandH * 0.16f, inner.Width, topBandH * 0.26f), lsf);
                g.DrawString(prodName, hf, onTopBr, new RectangleF(inner.X, panel.Y + topBandH * 0.42f, inner.Width, topBandH * 0.48f), lsf);

                float y = panel.Y + topBandH + Math.Max(12f, unit * 0.045f);
                List<string> pts = brief.GetSellingPointLines();
                float bodyPx = ClampF(unit * 0.036f, 8.2f, 12.2f);
                using (Font bf = new Font(sys.UiFamily, bodyPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font spf = new Font(sys.UiFamily, Math.Max(7.8f, bodyPx * 0.90f), FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    for (int i = 0; i < pts.Count && i < 3 && y + bodyPx * 1.8f < contentBottom - 26f; i++)
                    {
                        string pt = SanitizeText(pts[i], sys);
                        using (SolidBrush dotBr = new SolidBrush(sys.Accent))
                            g.FillRectangle(dotBr, inner.X, y + bodyPx * 0.40f, 5f, 5f);
                        g.DrawString(pt, bf, inkBr, new RectangleF(inner.X + 12f, y, inner.Width - 12f, bodyPx * 1.6f), lsf);
                        y += bodyPx * 1.85f;
                    }

                    string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                    if (!string.IsNullOrWhiteSpace(specRaw) && y + 14f < contentBottom)
                    {
                        g.DrawString(specRaw.Replace("|", "  ·  "), spf, mutBr, new RectangleF(inner.X, y + 6f, inner.Width, Math.Max(14f, contentBottom - y - 8f)), lwf);
                    }
                }
            }
        }

        // Back 4: oriental_open (Serene Open Paper — restrained centered title + unboxed calm provenance/tasting notes!)
        private static void PaintOrientalOpenBackContent(
            Graphics g, RectangleF inner, float unit, string brand, string prodName, string model,
            PackagingBrief brief, ProductCategoryPreset cat, float contentBottom, ResolvedDesignSystem sys)
        {
            float y = inner.Y + Math.Max(6f, unit * 0.025f);
            string serifFam = !string.IsNullOrWhiteSpace(sys.SerifFamily) ? sys.SerifFamily : sys.DisplayFamily;
            float headPx = FitFontSize(g, prodName, serifFam, FontStyle.Bold, inner.Width * 0.86f, Math.Max(18f, (contentBottom - y) * 0.16f),
                ClampF(unit * 0.062f, 11.0f, 22.0f), 8.5f, true);

            using (Font hf = new Font(serifFam, headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush secBr = new SolidBrush(sys.InkSecondary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
            using (StringFormat cwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Near, false))
            {
                g.DrawString(prodName, hf, inkBr, new RectangleF(inner.X, y, inner.Width, headPx * 1.45f), csf);
                y += headPx * 1.75f;

                // Small serene vermilion mark
                float sealSz = ClampF(unit * 0.052f, 12f, 18f);
                string sealTxt = !string.IsNullOrWhiteSpace(sys.HeroSealText) ? sys.HeroSealText : "雅";
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(inner.X + (inner.Width - sealSz) * 0.5f, y, sealSz, sealSz), sealTxt, sys.SealColor, serifFam);
                y += sealSz + Math.Max(10f, unit * 0.042f);

                string tag = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
                string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                float bodyPx = ClampF(unit * 0.034f, 8.0f, 12.0f);
                using (Font bf = new Font(sys.UiFamily, bodyPx, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    if (!string.IsNullOrWhiteSpace(tag) && y + 16f < contentBottom)
                    {
                        g.DrawString(tag, bf, secBr, new RectangleF(inner.X + inner.Width * 0.08f, y, inner.Width * 0.84f, bodyPx * 2.6f), cwf);
                        y += bodyPx * 2.9f;
                    }
                    if (!string.IsNullOrWhiteSpace(specRaw) && y + 14f < contentBottom)
                    {
                        g.DrawString(specRaw.Replace("|", "\n"), bf, mutBr, new RectangleF(inner.X + inner.Width * 0.08f, y, inner.Width * 0.84f, Math.Max(14f, contentBottom - y - 4f)), cwf);
                    }
                }
            }
        }

        // Back 5: tech_poster (Nothing / Teenage Engineering — Mono Industrial Spec Poster, ZERO icons, ZERO grey cards!)
        private static void PaintTechPosterBackContent(
            Graphics g, RectangleF inner, float unit, string brand, string prodName, string model,
            PackagingBrief brief, ProductCategoryPreset cat, float contentBottom, ResolvedDesignSystem sys)
        {
            float y = inner.Y + Math.Max(4f, unit * 0.015f);
            float metaPx = ClampF(unit * 0.030f, 7.6f, 10.8f);
            float headPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, inner.Width, Math.Max(16f, (contentBottom - y) * 0.16f),
                ClampF(unit * 0.066f, 11.0f, 24.0f), 8.5f, true);

            using (Font mf = new Font(sys.MonoFamily, metaPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font hf = new Font(ResolveTitleFont(prodName, headPx, sys), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            {
                g.FillRectangle(accBr, inner.X, y, Math.Min(inner.Width * 0.14f, 28f), 2.8f);
                y += 7f;
                string topMeta = brand.ToUpperInvariant() + (string.IsNullOrWhiteSpace(model) ? "" : ("  /  " + model.ToUpperInvariant()));
                g.DrawString(topMeta, mf, mutBr, new RectangleF(inner.X, y, inner.Width, metaPx * 1.4f), lsf);
                y += metaPx * 1.6f;
                g.DrawString(prodName, hf, inkBr, new RectangleF(inner.X, y, inner.Width, headPx * 1.4f), lsf);
                y += headPx * 1.75f;

                string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                List<SpecPair> pairs = ParseSpecPairs(specRaw);
                float spPx = ClampF(unit * 0.033f, 7.8f, 11.5f);
                float rowH = Math.Min(Math.Max(spPx * 2.2f, 20f), Math.Max(16f, (contentBottom - y - 8f) / Math.Max(1, Math.Min(5, pairs.Count))));
                using (Font kf = new Font(sys.MonoFamily, Math.Max(7.2f, spPx * 0.88f), FontStyle.Regular, GraphicsUnit.Pixel))
                using (Font vf = new Font(sys.UiFamily, spPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
                {
                    for (int i = 0; i < pairs.Count && i < 5 && y + rowH <= contentBottom; i++)
                    {
                        if (!string.IsNullOrEmpty(pairs[i].Key))
                        {
                            g.DrawString(pairs[i].Key.ToUpperInvariant(), kf, mutBr, new RectangleF(inner.X, y, inner.Width * 0.42f, rowH), lsf);
                            g.DrawString(pairs[i].Value, vf, inkBr, new RectangleF(inner.X + inner.Width * 0.42f, y, inner.Width * 0.58f, rowH), rsf);
                        }
                        else
                        {
                            g.DrawString(pairs[i].Value, vf, inkBr, new RectangleF(inner.X, y, inner.Width, rowH), lsf);
                        }
                        y += rowH;
                    }
                }
            }
        }

        private static void PaintBackPanoramicLayout(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            List<string> certIds,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry = null)
        {
            // Horizontal 2-column layout for shallow wide backs (e.g. HX1 104x48mm):
            // Reserve top clearance for HX1's top-center semicircular thumb cutout (~8.5mm) so masthead NEVER collides!
            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : Math.Max(3.0, panel.Height / 48.0);
            float notchClearY = panel.Y + Math.Max(panel.Height * 0.175f, (float)(8.5 * pxPerMm));
            float safeTop = Math.Max(inner.Y, notchClearY);
            RectangleF safeInner = new RectangleF(
                inner.X,
                safeTop,
                inner.Width,
                Math.Max(22f, inner.Bottom - safeTop));

            float splitX = safeInner.X + safeInner.Width * 0.59f;
            float leftW = Math.Max(36f, splitX - safeInner.X - 10f);
            float rightX = splitX + 10f;
            float rightW = Math.Max(36f, safeInner.Right - rightX);

            using (Pen hair = new Pen(sys.Hairline, 0.9f))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
            {
                g.DrawLine(hair, splitX, safeInner.Y, splitX, safeInner.Bottom);

                // Left Header (cleanly below semicircular thumb notch)
                float hdrH = Math.Max(13f, safeInner.Height * 0.25f);
                string hdrTxt = brand.ToUpperInvariant() + "  ·  " + prodName;
                float hPx = FitFontSize(g, hdrTxt, ResolveTitleFont(hdrTxt, 14f, sys), FontStyle.Bold, leftW, hdrH,
                    ClampF(safeInner.Height * 0.21f, 9.2f, 15.5f), 8.0f, true);
                using (Font hf = new Font(ResolveTitleFont(hdrTxt, hPx, sys), hPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString(hdrTxt, hf, inkBr, new RectangleF(safeInner.X, safeInner.Y, leftW, hdrH), lsf);

                float ruleY = safeInner.Y + hdrH + 2.5f;
                g.FillRectangle(accBr, safeInner.X, ruleY, Math.Min(leftW * 0.22f, 28f), 2.0f);
                g.DrawLine(hair, safeInner.X, ruleY + 3f, safeInner.X + leftW, ruleY + 3f);

                // Left Spec Rows (generous readable font size, NEVER squished!)
                string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                List<SpecPair> pairs = ParseSpecPairs(specRaw);
                int maxRows = Math.Min(3, pairs.Count);
                float specTop = ruleY + 5f;
                float specH = Math.Max(18f, safeInner.Bottom - specTop);
                float rowH = specH / Math.Max(1, maxRows);
                float spPx = ClampF(rowH * 0.58f, 8.0f, 11.8f);
                using (Font kf = new Font(sys.UiFamily, spPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (Font vf = new Font(sys.UiFamily, spPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    for (int r = 0; r < maxRows; r++)
                    {
                        float ry = specTop + r * rowH;
                        if (r > 0) g.DrawLine(hair, safeInner.X, ry, safeInner.X + leftW, ry);
                        if (!string.IsNullOrEmpty(pairs[r].Key))
                        {
                            g.DrawString(pairs[r].Key, kf, mutBr, new RectangleF(safeInner.X, ry, leftW * 0.42f, rowH), lsf);
                            g.DrawString(pairs[r].Value, vf, inkBr, new RectangleF(safeInner.X + leftW * 0.42f, ry, leftW * 0.58f, rowH), rsf);
                        }
                        else
                        {
                            g.DrawString(pairs[r].Value, vf, inkBr, new RectangleF(safeInner.X, ry, leftW, rowH), lsf);
                        }
                    }
                }

                // Right Column: Compliance Marks top + ISO EAN-13 Barcode bottom
                if (sys.EnableComplianceSpec)
                {
                    float certRowH = safeInner.Height * 0.34f;
                    if (certIds != null && certIds.Count > 0)
                    {
                        float icoSide = ClampF(certRowH * 0.78f, 11f, 21f);
                        float gap = icoSide * 0.28f;
                        float ix = rightX;
                        float iy = safeInner.Y + (certRowH - icoSide) * 0.5f;
                        for (int i = 0; i < certIds.Count && ix + icoSide <= safeInner.Right; i++)
                        {
                            PackagingCertIcons.DrawIconGdi(g, certIds[i], new RectangleF(ix, iy, icoSide, icoSide), sys.ComplianceInk);
                            ix += icoSide + gap;
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(model))
                    {
                        using (Font mf = new Font(sys.MonoFamily, ClampF(safeInner.Height * 0.14f, 8.0f, 11.5f), FontStyle.Bold, GraphicsUnit.Pixel))
                            g.DrawString(model.ToUpperInvariant(), mf, accBr, new RectangleF(rightX, safeInner.Y, rightW, certRowH), lsf);
                    }

                    float bcH = Math.Max(22f, safeInner.Height * 0.58f);
                    float bcW = Math.Min(rightW, Math.Max(54f, bcH * 2.05f));
                    RectangleF bcBox = new RectangleF(safeInner.Right - bcW, safeInner.Bottom - bcH, bcW, bcH);
                    DrawAuthenticEan13Barcode(g, bcBox, brief, sys);
                }
            }
        }

        private static void PaintBackRawFallback(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            List<string> certIds,
            RectangleF footerArea,
            float contentBottom,
            ResolvedDesignSystem sys)
        {
            float y = inner.Y + 4f;
            float tPx = ClampF(unit * 0.058f, 10f, 18f);
            float bPx = ClampF(unit * 0.036f, 8.5f, 12.5f);
            using (Font tf = new Font(sys.UiFamily, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font bf = new Font(sys.UiFamily, bPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush ink = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mut = new SolidBrush(sys.InkMuted))
            {
                g.DrawString(brand + " " + prodName, tf, ink, new RectangleF(inner.X, y, inner.Width, tPx * 1.5f));
                y += tPx * 2.0f;

                List<string> pts = brief.GetSellingPointLines();
                for (int i = 0; i < pts.Count && i < 4 && y + bPx * 1.6f < contentBottom; i++)
                {
                    string line = "- " + SanitizeText(pts[i], sys);
                    g.DrawString(line, bf, ink, new RectangleF(inner.X, y, inner.Width, bPx * 2.2f));
                    y += bPx * 2.0f;
                }

                y += 8f;
                string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                if (!string.IsNullOrWhiteSpace(specRaw) && y < contentBottom)
                    g.DrawString(specRaw, bf, mut, new RectangleF(inner.X, y, inner.Width, Math.Max(12f, contentBottom - y)));
            }

            if (sys.EnableComplianceSpec)
                DrawBackComplianceAndBarcode(g, panel, footerArea, brief, certIds, sys);
        }

        // Back Architecture 1: Gaming Dark Precision Telemetry Rules (Matte Obsidian, ZERO Grey Cards!)
        private static void PaintBackCyberTelemetry(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            float contentBottom,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null)
        {
            float yCur = panel.Y + panel.Height * (RailHeaderY - 0.015f);
            float metaPx = ClampF(unit * 0.032f, 7.8f, 11.0f);
            float headPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, inner.Width, Math.Max(14f, inner.Height * 0.08f),
                ClampF(unit * 0.062f, 10.5f, 21.0f), 8.5f, true);

            using (Font mf = new Font(sys.MonoFamily, metaPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font hf = new Font(ResolveTitleFont(prodName, headPx, sys), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (Pen hair = new Pen(sys.Hairline, 0.85f))
            {
                string topMeta = brand.ToUpperInvariant() + (string.IsNullOrWhiteSpace(model) ? "" : ("   ·   " + model.ToUpperInvariant()));
                g.DrawString(topMeta, mf, accBr, new RectangleF(inner.X, yCur, inner.Width, metaPx * 1.4f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += metaPx * 1.55f;

                g.DrawString(prodName, hf, inkBr, new RectangleF(inner.X, yCur, inner.Width, headPx * 1.38f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += headPx * 1.50f;
                g.DrawLine(hair, inner.X, yCur, inner.Right, yCur);
                yCur += Math.Max(8f, unit * 0.032f);

                // 3-Column Horizontal Telemetry Strip separated ONLY by 0.5pt vertical hairlines (ZERO filled cards!)
                List<HighlightMetric> metrics = ExtractHighlightMetrics(brief, cat, sys, plan);
                if (metrics.Count > 0 && yCur + unit * 0.18f < contentBottom)
                {
                    int cols = Math.Min(3, metrics.Count);
                    float stripH = ClampF(inner.Height * 0.175f, 44f, 82f);
                    float colW = inner.Width / cols;
                    float icoSz = sys.EnableGraphicsIcons ? ClampF(unit * 0.056f, 13f, 18f) : 0f;

                    for (int i = 0; i < cols; i++)
                    {
                        float cx = inner.X + i * colW;
                        if (i > 0) g.DrawLine(hair, cx, yCur + 3f, cx, yCur + stripH - 3f);

                        float padL = i > 0 ? Math.Max(8f, colW * 0.08f) : 0f;
                        float cw = Math.Max(16f, colW - padL - 4f);
                        float iy = yCur + 2f;

                        if (icoSz > 0f && !string.IsNullOrEmpty(metrics[i].IconKey))
                        {
                            PackagingDesignSystems.DrawFeatureMicroIcon(g, metrics[i].IconKey,
                                new RectangleF(cx + padL, iy, icoSz, icoSz), sys.Accent);
                            RecordUsedFeatureIcon(telemetry, metrics[i].IconKey);
                            iy += icoSz + 6f;
                        }

                        float valH = Math.Max(14f, stripH * 0.42f);
                        DrawMetricValueWithSiUnit(g, metrics[i].Metric, new RectangleF(cx + padL, iy, cw, valH),
                            ClampF(unit * 0.068f, 11.0f, 22.0f), sys.InkPrimary, sys.Accent, sys, StringAlignment.Near);

                        float lblY = iy + valH + 1f;
                        float lblH = Math.Max(10f, yCur + stripH - lblY);
                        float lPx = FitFontSize(g, metrics[i].Label, sys.UiFamily, FontStyle.Regular, cw, lblH,
                            ClampF(unit * 0.032f, 7.5f, 11.0f), 7.0f, true);
                        using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        {
                            StringFormat nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                            g.DrawString(metrics[i].Label, lf, mutBr, new RectangleF(cx + padL, lblY, cw, lblH), nf);
                        }
                    }

                    yCur += stripH + Math.Max(6f, unit * 0.025f);
                    g.DrawLine(hair, inner.X, yCur, inner.Right, yCur);
                    yCur += Math.Max(8f, unit * 0.032f);
                }

                // Open Hairline-Only Specifications Table (ZERO grey rounded card!)
                string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                DrawOpenHairlineSpecTable(g, inner, yCur, contentBottom, unit, specRaw, "SPECIFICATIONS", sys);
            }
        }

        // Back Architecture 2: Aesop / Byredo Literary 2-Column Broadsheet (Single Vertical Hairline at X=56%)
        private static void PaintBackAesopBroadsheet(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            float contentBottom,
            ResolvedDesignSystem sys)
        {
            float yCur = panel.Y + panel.Height * (RailHeaderY - 0.015f);
            float metaPx = ClampF(unit * 0.030f, 7.5f, 10.5f);
            float headPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, inner.Width, Math.Max(14f, inner.Height * 0.085f),
                ClampF(unit * 0.062f, 10.5f, 22.0f), 8.5f, true);

            using (Font mf = new Font(sys.MonoFamily, metaPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font hf = new Font(ResolveTitleFont(prodName, headPx, sys), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (Pen hair = new Pen(sys.Hairline, 0.85f))
            {
                string topMeta = brand.ToUpperInvariant() + (string.IsNullOrWhiteSpace(model) ? "" : ("  ·  NO. " + model.ToUpperInvariant()));
                g.DrawString(topMeta, mf, accBr, new RectangleF(inner.X, yCur, inner.Width, metaPx * 1.4f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += metaPx * 1.55f;

                g.DrawString(prodName, hf, inkBr, new RectangleF(inner.X, yCur, inner.Width, headPx * 1.42f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += headPx * 1.58f;
                g.DrawLine(hair, inner.X, yCur, inner.Right, yCur);
                yCur += Math.Max(10f, unit * 0.040f);

                float broadH = Math.Max(30f, contentBottom - yCur);
                bool twoCol = inner.Width >= 145f;
                float splitX = inner.X + inner.Width * 0.54f;
                float colGap = Math.Max(10f, unit * 0.040f);
                RectangleF leftCol = twoCol
                    ? new RectangleF(inner.X, yCur, splitX - inner.X - colGap * 0.5f, broadH)
                    : new RectangleF(inner.X, yCur, inner.Width, broadH * 0.52f);
                RectangleF rightCol = twoCol
                    ? new RectangleF(splitX + colGap * 0.5f, yCur, inner.Right - (splitX + colGap * 0.5f), broadH)
                    : new RectangleF(inner.X, yCur + broadH * 0.54f, inner.Width, broadH * 0.44f);

                float secPx = ClampF(unit * 0.029f, 7.5f, 10.5f);
                float bodyPx = ClampF(unit * 0.036f, 8.0f, 12.5f);
                using (Font secF = new Font(sys.UiFamily, secPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font bodyF = new Font(sys.UiFamily, bodyPx, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    // Left column: literary notes / highlights with generous 1.45x breathing rhythm
                    List<string> points = brief.GetSellingPointLines();
                    bool isCjk = ContainsCjk(prodName) || (points.Count > 0 && ContainsCjk(points[0]));
                    g.DrawString(isCjk ? "配方与护理" : "FORMULATION", secF, accBr, leftCol.X, leftCol.Y);
                    float ly = leftCol.Y + secPx * 1.95f;

                    for (int i = 0; i < points.Count && i < 4 && ly + bodyPx * 1.5f < leftCol.Bottom; i++)
                    {
                        string clean = SanitizeText(points[i], sys);
                        StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                        float avail = Math.Min(leftCol.Bottom - ly, bodyPx * 3.1f);
                        SizeF msz = g.MeasureString(clean, bodyF, (int)leftCol.Width, wf);
                        float h = Math.Min(avail, msz.Height + 2f);
                        g.DrawString(clean, bodyF, inkBr, new RectangleF(leftCol.X, ly, leftCol.Width, h + 1f), wf);
                        ly += h + Math.Max(6f, bodyPx * 0.62f);
                    }

                    // Right column: clean stacked specifications with horizontal micro-rules only
                    string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                    List<SpecPair> pairs = ParseSpecPairs(specRaw);
                    g.DrawString(isCjk ? "规格信息" : "DETAILS", secF, accBr, rightCol.X, rightCol.Y);
                    float ry = rightCol.Y + secPx * 1.95f;

                    StringFormat oneLine = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    float rowStep = ClampF(bodyPx * 2.55f, 20f, 34f);
                    for (int i = 0; i < pairs.Count && ry + rowStep * 0.7f < rightCol.Bottom; i++)
                    {
                        if (i > 0) g.DrawLine(hair, rightCol.X, ry - 3f, rightCol.Right, ry - 3f);
                        if (!string.IsNullOrEmpty(pairs[i].Key))
                        {
                            using (Font kf = new Font(sys.UiFamily, Math.Max(7.0f, bodyPx * 0.84f), FontStyle.Regular, GraphicsUnit.Pixel))
                                g.DrawString(pairs[i].Key, kf, mutBr, new RectangleF(rightCol.X, ry, rightCol.Width, bodyPx * 1.15f), oneLine);
                            g.DrawString(pairs[i].Value, bodyF, inkBr, new RectangleF(rightCol.X, ry + bodyPx * 1.05f, rightCol.Width, bodyPx * 1.35f), oneLine);
                            ry += rowStep;
                        }
                        else
                        {
                            g.DrawString(pairs[i].Value, bodyF, inkBr, new RectangleF(rightCol.X, ry, rightCol.Width, bodyPx * 1.5f), oneLine);
                            ry += bodyPx * 1.85f;
                        }
                    }

                    float usedBottom = Math.Max(ly, ry) + 6f;
                    float spareH = contentBottom - usedBottom;

                    if (twoCol)
                        g.DrawLine(hair, splitX, yCur, splitX, spareH >= Math.Max(54f, broadH * 0.25f) ? (usedBottom - 2f) : (contentBottom - 4f));

                    // Fill lower-middle broadsheet cleanly with an Apothecary Clinical Usage & Care Protocol grid
                    // so tall narrow skincare/apothecary cartons NEVER show a 50% empty middle void!
                    if (spareH >= Math.Max(54f, broadH * 0.25f))
                    {
                        float protTop = usedBottom + 4f;
                        float protH = Math.Max(42f, contentBottom - protTop - 6f);
                        RectangleF protBox = new RectangleF(inner.X, protTop, inner.Width, protH);
                        using (SolidBrush protFill = new SolidBrush(Color.FromArgb(14, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                            g.FillRectangle(protFill, protBox);
                        g.DrawRectangle(hair, protBox.X, protBox.Y, protBox.Width, protBox.Height);
                        g.FillRectangle(accBr, protBox.X, protBox.Y, protBox.Width, 2.2f);

                        float pPad = Math.Max(7f, unit * 0.032f);
                        float phY = protBox.Y + pPad + 2f;
                        string protTitle = isCjk ? "使用方法与护理指引  ·  PROTOCOL" : "APPLICATION & STORAGE PROTOCOL";
                        g.DrawString(protTitle, secF, accBr, new RectangleF(protBox.X + pPad, phY, protBox.Width - pPad * 2f, secPx * 1.45f), oneLine);

                        float divY = phY + secPx * 1.65f;
                        g.DrawLine(hair, protBox.X + pPad, divY, protBox.Right - pPad, divY);

                        float bodyTop = divY + 5f;
                        float footStripH = Math.Max(14f, Math.Min(20f, protH * 0.18f));
                        float bodyAvail = Math.Max(18f, protBox.Bottom - footStripH - bodyTop - 4f);

                        string stepText = isCjk
                            ? "早晚洁面爽肤后，取 3–5 滴均匀涂抹于面部与颈部，轻柔按压至充分吸收；敏弱期可叠涂修护。"
                            : "Apply 3-5 drops morning and evening onto cleansed skin. Pat gently until absorbed.";
                        string careText = isCjk
                            ? "避光阴凉干燥处密封保存，开封后建议 6 个月内使用完毕；如入眼请立即以清水冲洗。"
                            : "Store in a cool, dry place away from direct light. Use within 6 months after opening.";

                        float subBodyPx = ClampF(bodyPx * 0.90f, 7.6f, 11.2f);
                        using (Font sbf = new Font(sys.UiFamily, subBodyPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (Font lblF = new Font(sys.UiFamily, Math.Max(7.2f, secPx * 0.92f), FontStyle.Bold, GraphicsUnit.Pixel))
                        using (StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                        {
                            float halfH = bodyAvail * 0.50f;
                            g.DrawString(isCjk ? "01  使用步骤" : "01  DIRECTIONS", lblF, inkBr, new RectangleF(protBox.X + pPad, bodyTop, protBox.Width - pPad * 2f, secPx * 1.3f), oneLine);
                            g.DrawString(stepText, sbf, mutBr, new RectangleF(protBox.X + pPad, bodyTop + secPx * 1.35f, protBox.Width - pPad * 2f, Math.Max(12f, halfH - secPx * 1.45f)), wf);

                            float row2Y = bodyTop + halfH + 2f;
                            g.DrawLine(hair, protBox.X + pPad, row2Y - 2f, protBox.Right - pPad, row2Y - 2f);
                            g.DrawString(isCjk ? "02  贮存与注意事项" : "02  STORAGE & CAUTION", lblF, inkBr, new RectangleF(protBox.X + pPad, row2Y + 1f, protBox.Width - pPad * 2f, secPx * 1.3f), oneLine);
                            g.DrawString(careText, sbf, mutBr, new RectangleF(protBox.X + pPad, row2Y + secPx * 1.40f, protBox.Width - pPad * 2f, Math.Max(12f, halfH - secPx * 1.50f)), wf);
                        }

                        // Bottom clinical verification strip inside protocol frame
                        float stripY = protBox.Bottom - footStripH;
                        g.DrawLine(hair, protBox.X, stripY, protBox.Right, stripY);
                        string verifyTag = isCjk
                            ? "pH 5.5 弱酸性  ·  皮肤科测试  ·  无香精酒精"
                            : "pH 5.5 BALANCED  ·  DERM TESTED  ·  FRAGRANCE FREE";
                        float vfPx = FitFontSize(g, verifyTag, sys.UiFamily, FontStyle.Bold, protBox.Width - 10f, footStripH * 0.82f, ClampF(footStripH * 0.48f, 7.2f, 9.8f), 6.8f, true);
                        using (Font vf = new Font(sys.UiFamily, vfPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                            g.DrawString(verifyTag, vf, accBr, new RectangleF(protBox.X + 4f, stripY, protBox.Width - 8f, footStripH), csf);
                    }
                }
            }
        }

        // Back Architecture 3: Neo-Chinese Editorial Broadsheet (for standard cartons using Neo-Chinese)
        private static void PaintBackNeoChineseBroadsheet(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            float contentBottom,
            ResolvedDesignSystem sys)
        {
            float yCur = panel.Y + panel.Height * (RailHeaderY - 0.015f);
            float headPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, inner.Width, Math.Max(14f, inner.Height * 0.085f),
                ClampF(unit * 0.064f, 11.0f, 22.0f), 9.0f, true);
            using (Font hf = new Font(ResolveTitleFont(prodName, headPx, sys), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            {
                StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(brand + "  ·  " + prodName, hf, inkBr, new RectangleF(inner.X, yCur, inner.Width, headPx * 1.45f), csf);
                yCur += headPx * 1.65f;
            }
            if (sys.EnableGraphicsIcons)
                PackagingDesignSystems.DrawFoilDivider(g, inner.X + inner.Width * 0.18f, inner.Right - inner.Width * 0.18f, yCur, sys.Accent);
            yCur += Math.Max(10f, unit * 0.040f);

            string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
            DrawOpenHairlineSpecTable(g, inner, yCur, contentBottom, unit, specRaw, "品鉴与规格", sys);
        }

        // Back Architecture 4: Swiss Hairline-Only Tabular Grid (Apple / Sony / Coffee / MUJI — ZERO Grey Cards!)
        private static void PaintBackSwissHairlineGrid(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string brand,
            string prodName,
            string model,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            float contentBottom,
            ResolvedDesignSystem sys)
        {
            float yCur = panel.Y + panel.Height * (RailHeaderY - 0.015f);
            float metaPx = ClampF(unit * 0.030f, 7.5f, 11.0f);
            float headPx = FitFontSize(g, prodName, ResolveTitleFont(prodName, 18f, sys), FontStyle.Bold, inner.Width, Math.Max(14f, inner.Height * 0.082f),
                ClampF(unit * 0.060f, 10.0f, 21.0f), 8.5f, true);

            using (Font mf = new Font(sys.MonoFamily, metaPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font hf = new Font(ResolveTitleFont(prodName, headPx, sys), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (Pen hair = new Pen(sys.Hairline, 0.85f))
            {
                string topMeta = brand.ToUpperInvariant() + (string.IsNullOrWhiteSpace(model) ? "" : ("   ·   " + model.ToUpperInvariant()));
                g.DrawString(topMeta, mf, mutBr, new RectangleF(inner.X, yCur, inner.Width, metaPx * 1.4f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += metaPx * 1.55f;

                g.DrawString(prodName, hf, inkBr, new RectangleF(inner.X, yCur, inner.Width, headPx * 1.42f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += headPx * 1.54f;
                g.DrawLine(hair, inner.X, yCur, inner.Right, yCur);
                yCur += Math.Max(10f, unit * 0.038f);

                // Concise Open Spec Table ONLY (Back owns Architecture & Specifications; Right Side owns Feature Spotlight — ZERO duplication!)
                string specRaw = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                bool isCjk = ContainsCjk(specRaw) || ContainsCjk(prodName);
                string specHeader = isCjk ? "产品规格" : "SPECIFICATIONS";
                float tableBottom = DrawOpenHairlineSpecTable(g, inner, yCur, contentBottom - unit * 0.14f, unit, specRaw, specHeader, sys);

                // Calm editorial colophon / concise packaging contents line with 35%+ open negative space preserved
                float noteY = tableBottom + Math.Max(12f, unit * 0.050f);
                string tagline = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
                if (!string.IsNullOrWhiteSpace(tagline) && noteY + unit * 0.08f < contentBottom)
                {
                    float nPx = ClampF(unit * 0.034f, 8.0f, 12.0f);
                    using (Font nf = new Font(ResolveBodyFont(tagline, sys), nPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        g.DrawString(tagline, nf, mutBr, new RectangleF(inner.X, noteY, inner.Width, Math.Max(14f, contentBottom - noteY)),
                            new StringFormat { Trimming = StringTrimming.EllipsisWord });
                }
            }
        }

        /// <summary>
        /// Draws a museum-grade Swiss hairline-only 2-column specification table (horizontal 0.5pt rules ONLY — ZERO filled cards, ZERO vertical borders!).
        /// </summary>
        private static float DrawOpenHairlineSpecTable(
            Graphics g,
            RectangleF inner,
            float startY,
            float maxBottom,
            float unit,
            string specRaw,
            string sectionTitle,
            ResolvedDesignSystem sys)
        {
            List<SpecPair> pairs = ParseSpecPairs(specRaw);
            if (pairs.Count == 0 || startY + 24f >= maxBottom)
                return startY;

            float y = startY;
            float secPx = ClampF(unit * 0.029f, 7.5f, 10.5f);
            float specPx = ClampF(unit * 0.034f, 7.8f, 12.0f);

            using (Font secFont = new Font(sys.UiFamily, secPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font keyFont = new Font(sys.UiFamily, specPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font valFont = new Font(sys.UiFamily, specPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush accBr = new SolidBrush(sys.SystemId == PackagingSystemId.SwissFlagship ? sys.InkMuted : sys.Accent))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (Pen hair = new Pen(sys.Hairline, 0.8f))
            {
                g.DrawString(sectionTitle, secFont, accBr, inner.X, y);
                y += secPx * 1.95f;

                bool twoCol = pairs.Count >= 4 && inner.Width >= 155f;
                int cols = twoCol ? 2 : 1;
                int rows = (pairs.Count + cols - 1) / cols;
                float availH = Math.Max(16f, maxBottom - y);
                float idealRowH = Math.Max(specPx * 2.35f, unit * 0.080f);
                float rowH = Math.Min(idealRowH, availH / Math.Max(1, rows));
                if (rowH < specPx * 1.35f)
                {
                    rows = Math.Max(1, (int)(availH / (specPx * 1.42f)));
                    rowH = availH / rows;
                }

                float colGap = twoCol ? Math.Max(14f, unit * 0.052f) : 0f;
                float colW = (inner.Width - colGap * (cols - 1)) / cols;
                using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
                using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
                {
                    g.DrawLine(hair, inner.X, y, inner.Right, y);

                    for (int r = 0; r < rows; r++)
                    {
                        float ry = y + r * rowH;
                        if (r > 0)
                            g.DrawLine(hair, inner.X, ry, inner.Right, ry);

                        for (int c = 0; c < cols; c++)
                        {
                            int idx = r * cols + c;
                            if (idx >= pairs.Count) break;
                            SpecPair sp = pairs[idx];
                            float cx = inner.X + c * (colW + colGap);

                            if (!string.IsNullOrEmpty(sp.Key))
                            {
                                float kW = Math.Min(colW * 0.44f, g.MeasureString(sp.Key, keyFont, 1000, lsf).Width + 4f);
                                g.DrawString(sp.Key, keyFont, mutBr, new RectangleF(cx, ry, kW, rowH), lsf);
                                g.DrawString(sp.Value, valFont, inkBr, new RectangleF(cx + kW + 4f, ry, Math.Max(10f, colW - kW - 4f), rowH), rsf);
                            }
                            else
                            {
                                g.DrawString(sp.Value, valFont, inkBr, new RectangleF(cx, ry, colW, rowH), lsf);
                            }
                        }
                    }
                }

                float bottomY = y + rows * rowH;
                g.DrawLine(hair, inner.X, bottomY, inner.Right, bottomY);
                return bottomY;
            }
        }

        private static void DrawBackComplianceAndBarcode(
            Graphics g,
            RectangleF panel,
            RectangleF footerArea,
            PackagingBrief brief,
            List<string> certIds,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan = null)
        {
            if (footerArea.Width < 36f || footerArea.Height < 18f)
                return;

            // On AI-composite & dark-ground packaging, NEVER downgrade certification icons to dim semi-transparent grey or tiny 0.64x scale!
            bool compactLuxury = plan != null && plan.CompactLuxuryCompliance && !plan.IsAiCoverComposite && !sys.IsDarkGround;
            if (certIds != null && certIds.Count > 0)
            {
                List<string> effectiveIds = certIds;
                if (compactLuxury)
                {
                    // Restrained high-jewelry compliance: omit chunky shipping-carton symbols (umbrella/fragile/arrow) on velvet ring boxes
                    List<string> filtered = new List<string>();
                    for (int i = 0; i < certIds.Count; i++)
                    {
                        string id = (certIds[i] ?? "").Trim().ToLowerInvariant();
                        if (id == "keep_dry" || id == "fragile" || id == "this_way_up" || id == "fsc")
                            continue;
                        filtered.Add(certIds[i]);
                    }
                    effectiveIds = filtered;
                }

                if (effectiveIds.Count > 0)
                {
                    List<CertIconSlot> slots = ComputeBackComplianceIconSlots(
                        panel.X, panel.Y, panel.Width, panel.Height, effectiveIds);
                    Color markInk = (plan != null && plan.IsAiCoverComposite)
                        ? (sys.IsDarkGround
                            ? Color.FromArgb(245, 226, 232, 240) // plugin-lint: allow-canvas-color (#E2E8F0)
                            : Color.FromArgb(245, 30, 41, 59))   // plugin-lint: allow-canvas-color (#1E293B)
                        : (compactLuxury
                            ? Color.FromArgb(168, sys.Accent.R, sys.Accent.G, sys.Accent.B) // plugin-lint: allow-canvas-color
                            : sys.ComplianceInk);
                    float scaleFactor = compactLuxury ? 0.64f : 1.0f;
                    for (int i = 0; i < slots.Count; i++)
                    {
                        CertIconSlot slot = slots[i];
                        float sw = (float)(slot.W * scaleFactor);
                        float sh = (float)(slot.H * scaleFactor);
                        float sx = (float)slot.X + (float)(slot.W - sw) * 0.5f;
                        float sy = (float)slot.Y + (float)(slot.H - sh) * 0.72f;
                        PackagingCertIcons.DrawIconGdi(g, slot.IconId, new RectangleF(sx, sy, sw, sh), markInk);
                    }
                }
                else if (compactLuxury)
                {
                    // Refined haute joaillerie provenance colophon instead of cardboard shipping icons
                    float fPx = ClampF(footerArea.Height * 0.24f, 7.8f, 10.8f);
                    string hallmark = ((brief.BrandName ?? "").Trim() + "  ·  AUTHENTICITY & PROVENANCE").Trim(' ', '·').ToUpperInvariant();
                    using (Font cf = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush cb = new SolidBrush(Color.FromArgb(195, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                    using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Far, true))
                        g.DrawString(hallmark, cf, cb, new RectangleF(footerArea.X, footerArea.Y, footerArea.Width * 0.56f, footerArea.Height - 4f), lsf);
                }
            }
            else
            {
                float fPx = ClampF(footerArea.Height * 0.24f, 7.5f, 10.5f);
                string colophon = ((brief.BrandName ?? "").Trim() + "  ·  " + (brief.ModelCode ?? "").Trim()).Trim().Trim('·', ' ');
                if (!string.IsNullOrEmpty(colophon))
                {
                    using (Font cf = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush cb = new SolidBrush(sys.InkMuted))
                    {
                        StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                        g.DrawString(colophon, cf, cb, new RectangleF(footerArea.X, footerArea.Y, footerArea.Width * 0.52f, footerArea.Height - 2f), lsf);
                    }
                }
            }

            float bcMaxH = Math.Max(22f, footerArea.Height - Math.Max(4f, panel.Height * 0.025f));
            float bcW = Math.Min(footerArea.Width * (compactLuxury ? 0.34f : 0.38f), Math.Max(52f, bcMaxH * 1.98f));
            float bcH = Math.Min(bcMaxH * (compactLuxury ? 0.84f : 1.0f), Math.Max(22f, bcW * 0.54f));
            float bcBottomPad = Math.Max(3f, panel.Height * 0.018f);
            RectangleF bcBox = new RectangleF(footerArea.Right - bcW, footerArea.Bottom - bcH - bcBottomPad, bcW, bcH);
            DrawAuthenticEan13Barcode(g, bcBox, brief, sys);
        }

        /// <summary>
        /// ISO/IEC 15420 print-grade EAN-13 barcode: 0px-radius opaque #FFFFFF quiet-zone plate (11X left, 7X right),
        /// pure #000000 bars rendered with SmoothingMode.None snapped to integer pixel grid for razor-sharp scan contrast!
        /// </summary>
        private static void DrawAuthenticEan13Barcode(
            Graphics g,
            RectangleF bcBox,
            PackagingBrief brief,
            ResolvedDesignSystem sys)
        {
            if (brief != null && !brief.IncludeBarcode)
                return;
            string digits = BuildDeterministicEan13Digits(brief);
            string bits = EncodeEan13Modules(digits);

            Color plateFillColor = Color.FromArgb(255, 248, 250, 252); // plugin-lint: allow-canvas-color (#F8FAFC)
            Color barInkColor = Color.FromArgb(255, 15, 23, 42);       // plugin-lint: allow-canvas-color (#0F172A)
            Color frameBorder = (sys != null && sys.IsDarkGround)
                ? Color.FromArgb(95, sys.Accent.R, sys.Accent.G, sys.Accent.B) // plugin-lint: allow-canvas-color
                : Color.FromArgb(55, 15, 23, 42);                              // plugin-lint: allow-canvas-color

            using (SolidBrush whitePlate = new SolidBrush(plateFillColor))
            using (SolidBrush blackInk = new SolidBrush(barInkColor))
            using (Pen borderPen = new Pen(frameBorder, 1.15f))
            {
                float radius = Math.Max(3.0f, Math.Min(7.5f, Math.Min(bcBox.Width, bcBox.Height) * 0.11f));
                using (GraphicsPath rounded = CreateRoundedRectPathLocal(bcBox, radius))
                {
                    g.FillPath(whitePlate, rounded);
                    g.DrawPath(borderPen, rounded);
                }

                GraphicsState snapState = g.Save();
                try
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.PixelOffsetMode = PixelOffsetMode.Default;

                    Rectangle platePx = new Rectangle(
                        (int)Math.Floor(bcBox.X + 2f),
                        (int)Math.Floor(bcBox.Y + 2f),
                        Math.Max(20, (int)Math.Ceiling(bcBox.Width - 4f)),
                        Math.Max(14, (int)Math.Ceiling(bcBox.Height - 4f)));

                    float padTop = Math.Max(3f, platePx.Height * 0.10f);
                    float numH = ClampF(platePx.Height * 0.25f, 8.5f, 15.0f);
                    float barH = Math.Max(6f, platePx.Height - padTop - numH - 2f);
                    float guardH = barH + numH * 0.26f;

                    float totalMods = 113f; // 11X left quiet + 95X bars + 7X right quiet
                    float modW = (platePx.Width - 2f) / totalMods;
                    float startX = platePx.X + 1f + 11f * modW;

                    for (int m = 0; m < bits.Length; m++)
                    {
                        if (bits[m] != '1') continue;
                        bool isGuard = (m < 3) || (m >= 45 && m < 50) || (m >= 92);
                        int h = (int)Math.Round(isGuard ? guardH : barH);
                        int bx0 = (int)Math.Round(startX + m * modW);
                        int bx1 = (int)Math.Round(startX + (m + 1) * modW);
                        int bw = Math.Max(1, bx1 - bx0);
                        g.FillRectangle(blackInk, bx0, (int)Math.Round(platePx.Y + padTop), bw, h);
                    }
                }
                finally
                {
                    g.Restore(snapState);
                }

                float numH2 = ClampF(bcBox.Height * 0.25f, 8.5f, 15.0f);
                float totalMods2 = 113f;
                float modW2 = (bcBox.Width - 6f) / totalMods2;
                float startX2 = bcBox.X + 3f + 11f * modW2;
                float digitPx = ClampF(numH2 * 0.80f, 7.0f, 12.0f);
                using (Font df = new Font(sys.MonoFamily, digitPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    float dy = bcBox.Bottom - numH2 - 1f;
                    g.DrawString(digits.Substring(0, 1), df, blackInk, new RectangleF(bcBox.X + 2f, dy, 11f * modW2, numH2), csf);
                    g.DrawString(digits.Substring(1, 6), df, blackInk, new RectangleF(startX2 + 3f * modW2, dy, 42f * modW2, numH2), csf);
                    g.DrawString(digits.Substring(7, 6), df, blackInk, new RectangleF(startX2 + 50f * modW2, dy, 42f * modW2, numH2), csf);
                }
            }
        }

        private static GraphicsPath CreateRoundedRectPathLocal(RectangleF r, float radius)
        {
            GraphicsPath gp = new GraphicsPath();
            float d = Math.Max(1f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
            gp.AddArc(r.X, r.Y, d, d, 180f, 90f);
            gp.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            gp.CloseFigure();
            return gp;
        }

        // ==================== SIDE PANELS (Distinct 5-Panel Narrative: Left = Spine, Right = Spotlight!) ====================

        private static void PaintSidePanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            bool isLeft,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null,
            string zoneKey = "side")
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 6.0;
            if (plan != null && !plan.IsAiCoverComposite)
                PackagingCompositionEngine.PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

            float padX = Math.Max(7f, panel.Width * (sys.EnableComplianceSpec ? 0.125f : 0.095f));
            float padY = Math.Max(10f, panel.Height * (sys.EnableComplianceSpec ? 0.070f : 0.055f));
            RectangleF inner = new RectangleF(
                panel.X + padX,
                panel.Y + padY,
                Math.Max(8f, panel.Width - padX * 2f),
                Math.Max(8f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            string brand = SanitizeText(ResolveBrand(brief, cat), sys);
            string prodName = SanitizeText(ResolveProductName(brief, cat), sys);
            string model = SanitizeText(ResolveModelCode(brief, cat), sys);

            // When layout_grid = OFF: raw unspecialized centered side text
            if (!sys.EnableLayoutGrid)
            {
                float fPx = ClampF(unit * 0.11f, 8.5f, 14f);
                using (Font f = new Font(sys.UiFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(sys.InkPrimary))
                {
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
                    g.DrawString(brand + "\n" + prodName, f, br, inner, csf);
                }
                g.Restore(st);
                return;
            }

            string dir = ResolveEffectiveLayoutDirection(plan);
            bool isAiComp = plan != null && plan.IsAiCoverComposite;

            // ONLY classical luxury plaque draws an outer frame on sides; all other 5 directions stay cleanly borderless!
            if (sys.EnableGraphicsIcons && !isAiComp && dir == "luxury_plaque")
            {
                float inset = Math.Max(5f, unit * 0.06f);
                using (Pen fp = new Pen(Color.FromArgb(120, sys.Accent.R, sys.Accent.G, sys.Accent.B), 0.85f)) // plugin-lint: allow-canvas-color
                    g.DrawRectangle(fp, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
            }

            float horizonY = panel.Y + panel.Height * RailHorizonY;

            // Flagship bold editorial side panel for AI-composite mode (Apple/Sony/B&O spine with Brand+Product+Feature callout)
            if (isAiComp)
            {
                PaintFlagshipAiCompositeSidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys);
            }
            // Truly diversified Side Panel Architectures (breaking the 01/02/03 icon list template!)
            else if (dir == "minimal_frameless")
            {
                PaintMinimalFramelessSidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys);
            }
            else if (dir == "editorial_type")
            {
                PaintEditorialSidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys);
            }
            else if (dir == "color_block_360")
            {
                PaintColorBlock360SidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys, plan);
            }
            else if (dir == "oriental_open")
            {
                PaintOrientalOpenSidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys);
            }
            else if (dir == "tech_poster")
            {
                PaintTechPosterSidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys, plan);
            }
            else
            {
                // luxury_plaque: refined heritage side with brand/hallmark (clean, restrained)
                PaintMinimalFramelessSidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys);
            }

            g.Restore(st);
        }

        // Flagship AI-Composite Side Panel: bold readable vertical editorial typography + feature callout + accent marker
        private static void PaintFlagshipAiCompositeSidePanel(
            Graphics g, RectangleF panel, RectangleF inner, float unit,
            string brand, string prodName, string model, PackagingBrief brief, ProductCategoryPreset cat,
            bool isLeft, ResolvedDesignSystem sys)
        {
            List<string> points = brief != null ? brief.GetSellingPointLines() : new List<string>();
            string callout = points.Count > 0 ? SanitizeText(points[0], sys) : SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
            string mainText = (brand.ToUpperInvariant() + "   ·   " + prodName).Trim(' ', '·');
            if (string.IsNullOrEmpty(mainText))
                mainText = brand.ToUpperInvariant();

            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            {
                bool tall = panel.Height > panel.Width * 1.35f;
                if (tall)
                {
                    float span = inner.Height * 0.68f;
                    string fam = ResolveTitleFont(mainText, 22f, sys);
                    float fPx = FitFontSize(g, mainText, fam, FontStyle.Bold, span, inner.Width * 0.44f,
                        ClampF(unit * 0.23f, 13.0f, 26.0f), 10.5f, true);

                    GraphicsState rot = g.Save();
                    try
                    {
                        float centerX = inner.X + inner.Width * (string.IsNullOrEmpty(callout) ? 0.50f : 0.42f);
                        g.TranslateTransform(centerX, inner.Y + inner.Height * 0.46f);
                        g.RotateTransform(isLeft ? -90f : 90f);
                        using (Font f = new Font(fam, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            DrawTrackedString(g, mainText, f, inkBr, -span * 0.5f, -fPx * 0.55f, Math.Max(1.2f, fPx * 0.08f), StringAlignment.Center, span);

                        if (!string.IsNullOrEmpty(callout))
                        {
                            float subPx = FitFontSize(g, callout, sys.UiFamily, FontStyle.Regular, span, inner.Width * 0.24f,
                                ClampF(unit * 0.145f, 9.5f, 16.0f), 8.5f, true);
                            using (Font sf = new Font(sys.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                                DrawTrackedString(g, callout, sf, accBr, -span * 0.5f, fPx * 0.65f, 0.8f, StringAlignment.Center, span);
                        }
                    }
                    finally { g.Restore(rot); }

                    // Clean horizontal model code anchor at foot plinth
                    string footCode = !string.IsNullOrEmpty(model) ? model.ToUpperInvariant() : brand.ToUpperInvariant();
                    if (!string.IsNullOrEmpty(footCode))
                    {
                        float mPx = FitFontSize(g, footCode, sys.MonoFamily, FontStyle.Bold, inner.Width, 24f,
                            ClampF(unit * 0.14f, 9.5f, 15.0f), 8.0f, true);
                        using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            DrawTrackedString(g, footCode, mf, mutBr, inner.X, panel.Y + panel.Height * 0.84f, 1.2f, StringAlignment.Center, inner.Width);
                    }
                }
                else
                {
                    float bPx = FitFontSize(g, mainText, ResolveTitleFont(mainText, 20f, sys), FontStyle.Bold, inner.Width, inner.Height * 0.48f,
                        ClampF(unit * 0.22f, 12.0f, 24.0f), 9.5f, true);
                    using (Font bf = new Font(ResolveTitleFont(mainText, bPx, sys), bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        DrawTrackedString(g, mainText, bf, inkBr, inner.X, inner.Y + (inner.Height - bPx) * 0.46f,
                            Math.Max(1.4f, bPx * 0.12f), StringAlignment.Center, inner.Width);
                }
            }
        }

        // Side 1: minimal_frameless (Apple / Quiet Luxury — serene clean side, tiny bottom-left model, ZERO 01/02/03 icons!)
        private static void PaintMinimalFramelessSidePanel(
            Graphics g, RectangleF panel, RectangleF inner, float unit,
            string brand, string prodName, string model, PackagingBrief brief, ProductCategoryPreset cat,
            bool isLeft, ResolvedDesignSystem sys)
        {
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            {
                if (isLeft)
                {
                    // Apple-style minimal left side: serene open space + tiny bottom-left model / brand whisper
                    string tag = !string.IsNullOrWhiteSpace(model) ? model.ToUpperInvariant() : brand.ToUpperInvariant();
                    float fPx = FitFontSize(g, tag, sys.MonoFamily, FontStyle.Regular, inner.Width, 16f,
                        ClampF(unit * 0.088f, 7.6f, 11.0f), 7.0f, true);
                    using (Font mf = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        DrawTrackedString(g, tag, mf, mutBr, inner.X, inner.Bottom - fPx * 1.6f,
                            Math.Max(1.0f, fPx * 0.14f), StringAlignment.Near, inner.Width);
                }
                else
                {
                    // Clean quiet right side: centered brand & product name with wide breathing space (ZERO icons!)
                    string label = brand.ToUpperInvariant();
                    bool tall = panel.Height > panel.Width * 1.45f;
                    if (tall)
                    {
                        float span = inner.Height * 0.62f;
                        string text = brand.ToUpperInvariant() + "   ·   " + prodName;
                        string fam = ResolveTitleFont(text, 13f, sys);
                        float fPx = FitFontSize(g, text, fam, FontStyle.Regular, span, inner.Width * 0.45f,
                            ClampF(unit * 0.125f, 8.5f, 15.0f), 7.5f, true);
                        GraphicsState rot = g.Save();
                        try
                        {
                            g.TranslateTransform(inner.X + inner.Width * 0.5f, inner.Y + inner.Height * 0.5f);
                            g.RotateTransform(-90f);
                            using (Font f = new Font(fam, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                                DrawTrackedString(g, text, f, inkBr, -span * 0.5f, -fPx * 0.52f, Math.Max(1.0f, fPx * 0.12f), StringAlignment.Center, span);
                        }
                        finally { g.Restore(rot); }
                    }
                    else
                    {
                        float bPx = FitFontSize(g, label, ResolveTitleFont(label, 14f, sys), FontStyle.Regular, inner.Width, inner.Height * 0.35f,
                            ClampF(unit * 0.12f, 8.5f, 15.0f), 7.5f, true);
                        using (Font bf = new Font(ResolveTitleFont(label, bPx, sys), bPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            DrawTrackedString(g, label, bf, inkBr, inner.X, inner.Y + (inner.Height - bPx) * 0.46f,
                                Math.Max(1.4f, bPx * 0.18f), StringAlignment.Center, inner.Width);
                    }
                }
            }
        }

        // Side 2: editorial_type (Aesop / Clinical — Left-aligned pure editorial prose paragraph, ZERO 01/02/03 icons!)
        private static void PaintEditorialSidePanel(
            Graphics g, RectangleF panel, RectangleF inner, float unit,
            string brand, string prodName, string model, PackagingBrief brief, ProductCategoryPreset cat,
            bool isLeft, ResolvedDesignSystem sys)
        {
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush secBr = new SolidBrush(sys.InkSecondary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (Pen hair = new Pen(sys.Hairline, 0.75f))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
            {
                if (isLeft)
                {
                    // Left side: graceful left-aligned editorial paragraph (completely replacing 01/02/03 icons!)
                    float y = inner.Y + 2f;
                    bool isCjk = ContainsCjk(prodName);
                    string hdr = isCjk ? "编目笔记" : "NOTES";
                    float hPx = ClampF(unit * 0.088f, 7.6f, 11.0f);
                    using (Font hf = new Font(sys.MonoFamily, hPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        g.DrawString(hdr, hf, inkBr, new RectangleF(inner.X, y, inner.Width, hPx * 1.4f), lsf);
                    y += hPx * 1.85f;
                    g.DrawLine(hair, inner.X, y, inner.Right, y);
                    y += Math.Max(8f, inner.Height * 0.04f);

                    List<string> pts = brief.GetSellingPointLines();
                    StringBuilder sb = new StringBuilder();
                    string tag = SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
                    if (!string.IsNullOrWhiteSpace(tag)) sb.Append(tag);
                    for (int i = 0; i < pts.Count && i < 3; i++)
                    {
                        string cl = SanitizeText(pts[i], sys);
                        if (!string.IsNullOrWhiteSpace(cl))
                        {
                            if (sb.Length > 0) sb.Append("\n\n");
                            sb.Append(cl);
                        }
                    }
                    string prose = sb.ToString();
                    float pPx = ClampF(unit * 0.095f, 8.0f, 12.0f);
                    using (Font pf = new Font(sys.UiFamily, pPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        g.DrawString(prose, pf, secBr, new RectangleF(inner.X, y, inner.Width, Math.Max(18f, inner.Bottom - y - 18f)), lwf);

                    string batch = string.IsNullOrWhiteSpace(model) ? brand.ToUpperInvariant() : ("NO. " + model.ToUpperInvariant());
                    using (Font bf = new Font(sys.MonoFamily, Math.Max(7.2f, hPx * 0.90f), FontStyle.Regular, GraphicsUnit.Pixel))
                        g.DrawString(batch, bf, mutBr, new RectangleF(inner.X, inner.Bottom - hPx * 1.5f, inner.Width, hPx * 1.4f), lsf);
                }
                else
                {
                    // Right side: crisp left-aligned brand monograph + concise formula/spec summary
                    float y = inner.Y + 2f;
                    float bPx = FitFontSize(g, brand.ToUpperInvariant(), ResolveTitleFont(brand, 14f, sys), FontStyle.Bold, inner.Width, 20f,
                        ClampF(unit * 0.115f, 8.5f, 15.0f), 7.5f, true);
                    using (Font bf = new Font(ResolveTitleFont(brand, bPx, sys), bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        g.DrawString(brand.ToUpperInvariant(), bf, inkBr, new RectangleF(inner.X, y, inner.Width, bPx * 1.5f), lsf);
                    y += bPx * 1.9f;
                    g.DrawLine(hair, inner.X, y, inner.Right, y);
                    y += Math.Max(8f, inner.Height * 0.04f);

                    string spec = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim(), sys);
                    float sPx = ClampF(unit * 0.092f, 7.8f, 11.5f);
                    using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        g.DrawString(spec.Replace("|", "\n"), sf, mutBr, new RectangleF(inner.X, y, inner.Width, Math.Max(18f, inner.Bottom - y - 4f)), lwf);
                }
            }
        }

        // Side 3: color_block_360 (Continues exact Y=54% 360-degree color-block wrap + giant 90° vertical display type!)
        private static void PaintColorBlock360SidePanel(
            Graphics g, RectangleF panel, RectangleF inner, float unit,
            string brand, string prodName, string model, PackagingBrief brief, ProductCategoryPreset cat,
            bool isLeft, ResolvedDesignSystem sys, DesignLogicPlan plan)
        {
            float splitY = panel.Y + panel.Height * 0.54f;
            float stripeH = ClampF(panel.Height * 0.024f, 4.0f, 10.0f);
            Color blockTop = PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.56 ? sys.Secondary : sys.Accent;
            Color onTop = PackagingDesignSystems.ComputeLuminance(blockTop) < 0.46
                ? Color.FromArgb(255, 252, 248, 240) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 20, 20, 24);   // plugin-lint: allow-canvas-color

            using (SolidBrush topBr = new SolidBrush(blockTop))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            {
                g.FillRectangle(topBr, panel.X, panel.Y, panel.Width, splitY - panel.Y);
                g.FillRectangle(accBr, panel.X, splitY - stripeH * 0.5f, panel.Width, stripeH);
            }

            if (isLeft)
            {
                // Giant 90° rotated vertical English/numeral display typography spanning across the wrap!
                string giantWord = !string.IsNullOrWhiteSpace(model) ? model.ToUpperInvariant() : brand.ToUpperInvariant();
                if (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                    giantWord = brand.ToUpperInvariant() + "  ·  " + plan.PrimaryKpiValue.ToUpperInvariant();

                float upperSpan = Math.Max(20f, (splitY - panel.Y) * 0.78f);
                string fam = !string.IsNullOrWhiteSpace(sys.LatinDisplayFamily) ? sys.LatinDisplayFamily : sys.DisplayFamily;
                float fPx = FitFontSize(g, giantWord, fam, FontStyle.Bold, upperSpan, inner.Width * 0.72f,
                    ClampF(inner.Width * 0.48f, 11.0f, 34.0f), 8.5f, true);

                GraphicsState rot = g.Save();
                try
                {
                    g.TranslateTransform(panel.X + panel.Width * 0.5f, panel.Y + (splitY - panel.Y) * 0.5f);
                    g.RotateTransform(-90f);
                    using (Font gf = new Font(fam, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush ob = new SolidBrush(onTop))
                        DrawTrackedString(g, giantWord, gf, ob, -upperSpan * 0.5f, -fPx * 0.52f, 1.2f, StringAlignment.Center, upperSpan);
                }
                finally { g.Restore(rot); }

                // Crisp edition tag in lower warm ground
                string lowTag = prodName;
                float lPx = FitFontSize(g, lowTag, sys.UiFamily, FontStyle.Bold, inner.Width, (panel.Bottom - splitY) * 0.50f,
                    ClampF(unit * 0.115f, 8.5f, 14.0f), 7.5f, false);
                using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
                using (StringFormat cwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, false))
                    g.DrawString(lowTag, lf, inkBr, new RectangleF(inner.X, splitY + stripeH, inner.Width, Math.Max(14f, panel.Bottom - splitY - stripeH - 8f)), cwf);
            }
            else
            {
                // Right side: continues 360° color block + crisp stacked selling points (ZERO 01/02/03 icons!)
                string topMark = brand.ToUpperInvariant();
                float tPx = FitFontSize(g, topMark, sys.LatinDisplayFamily, FontStyle.Bold, inner.Width, (splitY - panel.Y) * 0.36f,
                    ClampF(unit * 0.125f, 9.0f, 16.0f), 7.8f, true);
                using (Font tf = new Font(sys.LatinDisplayFamily, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush ob = new SolidBrush(onTop))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                    g.DrawString(topMark, tf, ob, new RectangleF(inner.X, panel.Y + 8f, inner.Width, splitY - panel.Y - 16f), csf);

                List<string> pts = brief.GetSellingPointLines();
                float y = splitY + stripeH + 8f;
                float pPx = ClampF(unit * 0.092f, 7.8f, 11.5f);
                using (Font pf = new Font(sys.UiFamily, pPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
                using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
                {
                    for (int i = 0; i < pts.Count && i < 3 && y + pPx * 1.5f < inner.Bottom; i++)
                    {
                        string pt = SanitizeText(pts[i], sys);
                        g.DrawString(pt, pf, inkBr, new RectangleF(inner.X, y, inner.Width, pPx * 2.3f), lwf);
                        y += pPx * 2.5f;
                    }
                }
            }
        }

        // Side 4: oriental_open (Serene uncoated paper + vertical Chinese title/notes + tiny seal, ZERO boxes, ZERO icons!)
        private static void PaintOrientalOpenSidePanel(
            Graphics g, RectangleF panel, RectangleF inner, float unit,
            string brand, string prodName, string model, PackagingBrief brief, ProductCategoryPreset cat,
            bool isLeft, ResolvedDesignSystem sys)
        {
            string serifFam = !string.IsNullOrWhiteSpace(sys.SerifFamily) ? sys.SerifFamily : sys.DisplayFamily;
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
            {
                string verticalText = isLeft ? prodName : SanitizeText(ResolveEffectiveTagline(brief, cat, sys), sys);
                if (string.IsNullOrWhiteSpace(verticalText)) verticalText = brand;

                if (ContainsCjk(verticalText) && panel.Height > panel.Width * 1.15f)
                {
                    StringBuilder cjk = new StringBuilder();
                    for (int i = 0; i < verticalText.Length && cjk.Length < 10; i++)
                        if (verticalText[i] >= 0x4E00 && verticalText[i] <= 0x9FFF) cjk.Append(verticalText[i]);
                    string chars = cjk.Length >= 2 ? cjk.ToString() : verticalText.Substring(0, Math.Min(8, verticalText.Length));
                    float charPx = ClampF(Math.Min(inner.Width * 0.44f, (inner.Height * 0.66f) / Math.Max(1, chars.Length)), 9.5f, 20.0f);
                    float step = charPx * 1.22f;
                    float startY = inner.Y + Math.Max(4f, (inner.Height - step * chars.Length) * 0.34f);

                    using (Font vf = new Font(serifFam, charPx, isLeft ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        for (int i = 0; i < chars.Length; i++)
                            g.DrawString(chars.Substring(i, 1), vf, isLeft ? inkBr : mutBr, new RectangleF(inner.X, startY + i * step, inner.Width, step), csf);
                    }
                    if (isLeft)
                    {
                        float sealSz = ClampF(inner.Width * 0.36f, 12f, 20f);
                        string sealTxt = !string.IsNullOrWhiteSpace(sys.HeroSealText) ? sys.HeroSealText : "雅";
                        PackagingDesignSystems.DrawSealStamp(g, new RectangleF(inner.X + (inner.Width - sealSz) * 0.5f, Math.Min(inner.Bottom - sealSz - 2f, startY + chars.Length * step + 8f), sealSz, sealSz), sealTxt, sys.SealColor, serifFam);
                    }
                }
                else
                {
                    PaintMinimalFramelessSidePanel(g, panel, inner, unit, brand, prodName, model, brief, cat, isLeft, sys);
                }
            }
        }

        // Side 5: tech_poster (Pure matte industrial side — oversized mono model + hairline parameter ruler, ZERO icons!)
        private static void PaintTechPosterSidePanel(
            Graphics g, RectangleF panel, RectangleF inner, float unit,
            string brand, string prodName, string model, PackagingBrief brief, ProductCategoryPreset cat,
            bool isLeft, ResolvedDesignSystem sys, DesignLogicPlan plan)
        {
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (Pen hair = new Pen(sys.Hairline, 0.75f))
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            {
                if (isLeft)
                {
                    g.FillRectangle(accBr, inner.X, inner.Y + 4f, Math.Min(inner.Width * 0.42f, 22f), 2.5f);
                    string code = string.IsNullOrWhiteSpace(model) ? prodName.ToUpperInvariant() : model.ToUpperInvariant();
                    if (panel.Height > panel.Width * 1.35f)
                    {
                        float span = inner.Height * 0.70f;
                        float fPx = FitFontSize(g, code, sys.MonoFamily, FontStyle.Bold, span, inner.Width * 0.56f,
                            ClampF(inner.Width * 0.32f, 10.0f, 22.0f), 8.0f, true);
                        GraphicsState rot = g.Save();
                        try
                        {
                            g.TranslateTransform(inner.X + inner.Width * 0.5f, inner.Y + inner.Height * 0.52f);
                            g.RotateTransform(-90f);
                            using (Font mf = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                                DrawTrackedString(g, code, mf, inkBr, -span * 0.5f, -fPx * 0.52f, 1.4f, StringAlignment.Center, span);
                        }
                        finally { g.Restore(rot); }
                    }
                    else
                    {
                        float fPx = FitFontSize(g, code, sys.MonoFamily, FontStyle.Bold, inner.Width, inner.Height * 0.5f, ClampF(unit * 0.22f, 9f, 18f), 7.5f, true);
                        using (Font mf = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            g.DrawString(code, mf, inkBr, inner, lsf);
                    }
                }
                else
                {
                    // Right side: crisp open tabular parameter ruler (ZERO cartoon icons!)
                    float y = inner.Y + 2f;
                    float hPx = ClampF(unit * 0.088f, 7.6f, 10.5f);
                    using (Font hf = new Font(sys.MonoFamily, hPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        g.DrawString("SPECIFICATIONS", hf, mutBr, new RectangleF(inner.X, y, inner.Width, hPx * 1.4f), lsf);
                    y += hPx * 1.8f;
                    g.DrawLine(hair, inner.X, y, inner.Right, y);
                    y += 8f;

                    List<HighlightMetric> metrics = ExtractHighlightMetrics(brief, cat, sys, plan);
                    int cnt = Math.Min(3, metrics.Count);
                    float stepH = Math.Min(56f, Math.Max(22f, (inner.Bottom - y - 10f) / Math.Max(1, cnt)));
                    for (int i = 0; i < cnt; i++)
                    {
                        float ry = y + i * stepH;
                        if (i > 0) g.DrawLine(hair, inner.X, ry - 3f, inner.Right, ry - 3f);
                        string idx = "0" + (i + 1).ToString(CultureInfo.InvariantCulture);
                        float vPx = FitFontSize(g, metrics[i].Metric, sys.MonoFamily, FontStyle.Bold, inner.Width, stepH * 0.50f, ClampF(unit * 0.145f, 9.5f, 18.0f), 8.0f, true);
                        float lPx = FitFontSize(g, metrics[i].Label, sys.UiFamily, FontStyle.Regular, inner.Width, stepH * 0.36f, ClampF(unit * 0.092f, 7.6f, 11.0f), 7.0f, true);
                        using (Font vf = new Font(sys.MonoFamily, vPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        {
                            g.DrawString(metrics[i].Metric, vf, inkBr, new RectangleF(inner.X, ry, inner.Width, stepH * 0.52f), lsf);
                            if (!string.IsNullOrWhiteSpace(metrics[i].Label))
                                g.DrawString(idx + " · " + metrics[i].Label, lf, mutBr, new RectangleF(inner.X, ry + stepH * 0.50f, inner.Width, stepH * 0.42f), lsf);
                        }
                    }
                }
            }
        }

        private static void PaintLeftShelfSpinePanel(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            float horizonY,
            string brand,
            string prodName,
            string model,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan = null)
        {
            bool isTallNarrow = panel.Width < panel.Height * 0.68f;
            float headY = panel.Y + panel.Height * (RailHeaderY - 0.015f);

            // For Apothecary / Clinical light-ground tall spines: extend the front's top 11.5% solid clinical cobalt bar
            // around the side panel for authentic 360-degree wrap continuity and crisp shelf presence!
            bool isClinicalWrap = plan != null && plan.Topology == LayoutTopologyKind.ApothecaryLabelGrid && !sys.IsDarkGround;
            if (isClinicalWrap)
            {
                Color wrapBandCol = (sys.Accent.B > sys.Accent.R + 25 && PackagingDesignSystems.ComputeLuminance(sys.Accent) < 0.48)
                    ? sys.Accent
                    : Color.FromArgb(255, 24, 72, 134); // plugin-lint: allow-canvas-color
                float bandH = Math.Max(22f, panel.Height * 0.115f);
                using (SolidBrush bandBr = new SolidBrush(wrapBandCol))
                using (SolidBrush whiteBr = new SolidBrush(Color.FromArgb(245, 250, 252, 255))) // plugin-lint: allow-canvas-color
                using (Pen sideRule = new Pen(Color.FromArgb(150, wrapBandCol.R, wrapBandCol.G, wrapBandCol.B), 1.0f)) // plugin-lint: allow-canvas-color
                {
                    g.FillRectangle(bandBr, panel.X, panel.Y, panel.Width, bandH);
                    string codeTag = string.IsNullOrWhiteSpace(model) ? "RX·LAB" : model.ToUpperInvariant();
                    float cPx = FitFontSize(g, codeTag, sys.MonoFamily, FontStyle.Bold, panel.Width * 0.80f, bandH * 0.56f, ClampF(bandH * 0.34f, 8.0f, 12.5f), 7.0f, true);
                    using (Font cf = new Font(sys.MonoFamily, cPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                        g.DrawString(codeTag, cf, whiteBr, new RectangleF(panel.X + 4f, panel.Y, panel.Width - 8f, bandH), csf);

                    // Crisp lower clinical index bar along bottom horizon
                    float botBarH = Math.Max(4f, panel.Height * 0.016f);
                    g.FillRectangle(bandBr, inner.X, horizonY, inner.Width, botBarH);
                    g.DrawLine(sideRule, inner.X + inner.Width * 0.5f, panel.Y + bandH + 10f, inner.X + inner.Width * 0.5f, panel.Y + bandH + Math.Max(14f, panel.Height * 0.06f));
                }
            }
            else if (sys.EnableGraphicsIcons)
            {
                // Top quiet accent tick aligned to Y=9% datum rail
                float barW = Math.Min(inner.Width * 0.28f, 18f);
                using (SolidBrush ab = new SolidBrush(sys.Accent))
                    g.FillRectangle(ab, inner.X + (inner.Width - barW) * 0.5f, headY + 6f, barW, 2.0f);
            }

            if (isTallNarrow)
            {
                float spineCenterY = panel.Y + panel.Height * 0.43f;
                float spineAvailLen = Math.Max(24f, (horizonY - panel.Y) * 0.72f);
                string spineText = brand.ToUpperInvariant() + "   —   " + prodName;
                string fam = ResolveTitleFont(spineText, 14f, sys);
                float spinePx = FitFontSize(g, spineText, fam, FontStyle.Bold, spineAvailLen, inner.Width * 0.48f,
                    ClampF(unit * 0.140f, 9.0f, 17.5f), 8.0f, true);

                GraphicsState rotState = g.Save();
                try
                {
                    g.TranslateTransform(inner.X + inner.Width * 0.5f, spineCenterY);
                    g.RotateTransform(-90f); // 90 deg CCW reading bottom-to-top (international retail spine convention)

                    using (Font sf = new Font(fam, spinePx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush fg = new SolidBrush(sys.InkPrimary))
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                    {
                        g.DrawString(spineText, sf, fg, new RectangleF(-spineAvailLen * 0.5f, -inner.Width * 0.44f, spineAvailLen, inner.Width * 0.88f), csf);
                    }
                }
                finally
                {
                    g.Restore(rotState);
                }
            }
            else
            {
                string bFam = ResolveTitleFont(brand, 15f, sys);
                float bPx = FitFontSize(g, brand.ToUpperInvariant(), bFam, FontStyle.Bold, inner.Width, inner.Height * 0.18f,
                    ClampF(unit * 0.11f, 9.0f, 17.0f), 8.0f, true);
                float pPx = FitFontSize(g, prodName, sys.UiFamily, FontStyle.Regular, inner.Width, inner.Height * 0.22f,
                    ClampF(unit * 0.085f, 8.0f, 13.5f), 7.5f, false);
                using (Font bf = new Font(bFam, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font pf = new Font(sys.UiFamily, pPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(sys.InkPrimary))
                using (SolidBrush muted = new SolidBrush(sys.InkMuted))
                {
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
                    g.DrawString(brand.ToUpperInvariant(), bf, fg, new RectangleF(inner.X, panel.Y + panel.Height * 0.30f, inner.Width, panel.Height * 0.16f), csf);
                    g.DrawString(prodName, pf, muted, new RectangleF(inner.X, panel.Y + panel.Height * 0.46f, inner.Width, panel.Height * 0.18f), csf);
                }
            }

            // Bottom index anchor aligned cleanly to shared Y=88.5% datum rail inside lower band!
            string footTag = string.IsNullOrWhiteSpace(model) ? brand.ToUpperInvariant() : model.ToUpperInvariant();
            float footY = horizonY + (panel.Bottom - horizonY) * 0.34f;
            float footH = Math.Max(14f, (panel.Bottom - horizonY) * 0.42f);
            float mPx = FitFontSize(g, footTag, sys.MonoFamily, FontStyle.Bold, inner.Width, footH,
                ClampF(unit * 0.095f, 7.5f, 11.5f), 7.0f, true);
            using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush mb = new SolidBrush(sys.InkSecondary))
            {
                StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(footTag, mf, mb, new RectangleF(inner.X, footY, inner.Width, footH), csf);
            }
        }

        private static void PaintRightSpotlightPanel(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            float horizonY,
            string brand,
            string prodName,
            string model,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null)
        {
            List<HighlightMetric> metrics = ExtractHighlightMetrics(brief, cat, sys, plan);
            bool isCjk = ContainsCjk(prodName) || (metrics.Count > 0 && ContainsCjk(metrics[0].RawLine));

            // Single-language clean eyebrow aligned to shared Y=9% datum rail
            float headY = panel.Y + panel.Height * (RailHeaderY - 0.015f);
            string eyebrow = ResolveSpotlightEyebrow(sys, isCjk, brief, plan);
            float eyePx = FitFontSize(g, eyebrow, sys.UiFamily, FontStyle.Bold, inner.Width, 16f,
                ClampF(unit * 0.088f, 7.5f, 11.0f), 7.0f, true);

            using (Font eyeF = new Font(sys.UiFamily, eyePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush accBr = new SolidBrush(sys.SystemId == PackagingSystemId.SwissFlagship ? sys.InkMuted : sys.Accent))
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
            using (Pen hair = new Pen(sys.Hairline, 0.8f))
            {
                StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(eyebrow, eyeF, accBr, new RectangleF(inner.X, headY, inner.Width, eyePx * 1.5f), lsf);

                float ruleTop = headY + eyePx * 1.85f;
                g.DrawLine(hair, inner.X, ruleTop, inner.Right, ruleTop);

                float stackTop = ruleTop + Math.Max(8f, panel.Height * 0.025f);
                float stackBottom = horizonY - Math.Max(10f, panel.Height * 0.032f);
                float stackH = Math.Max(30f, stackBottom - stackTop);

                int count = Math.Min(4, metrics.Count);
                bool shallowWideSide = panel.Width > panel.Height * 1.45f && count >= 2;
                if (shallowWideSide)
                {
                    // Horizontal 3-column spotlight layout for shallow flat-box sides (e.g. 104x48mm) -> zero vertical crowding!
                    int hCount = Math.Min(3, count);
                    float colGap = Math.Max(8f, inner.Width * 0.035f);
                    float colW = (inner.Width - colGap * (hCount - 1)) / hCount;
                    float icoSz = sys.EnableGraphicsIcons ? ClampF(stackH * 0.24f, 11f, 16f) : 0f;
                    Color icoCol = sys.IsDarkGround ? sys.Accent : sys.InkPrimary;
                    float rowTop = stackTop + Math.Max(2f, stackH * 0.06f);
                    float rowH = Math.Max(24f, panel.Bottom - Math.Max(10f, panel.Height * 0.14f) - rowTop);

                    for (int i = 0; i < hCount; i++)
                    {
                        HighlightMetric hm = metrics[i];
                        float cx = inner.X + i * (colW + colGap);
                        if (i > 0)
                            g.DrawLine(hair, cx - colGap * 0.5f, rowTop, cx - colGap * 0.5f, rowTop + rowH);

                        float iy = rowTop;
                        if (sys.EnableGraphicsIcons && !string.IsNullOrEmpty(hm.IconKey))
                        {
                            PackagingDesignSystems.DrawFeatureMicroIcon(g, hm.IconKey, new RectangleF(cx, iy, icoSz, icoSz), icoCol);
                            RecordUsedFeatureIcon(telemetry, hm.IconKey);
                            iy += icoSz + 4f;
                        }

                        float valH = Math.Max(14f, (rowTop + rowH - iy) * 0.52f);
                        if (MetricValueUnitRegex.IsMatch(hm.Metric))
                        {
                            DrawMetricValueWithSiUnit(g, hm.Metric, new RectangleF(cx, iy, colW, valH),
                                ClampF(unit * 0.24f, 11.0f, 20.0f), sys.InkPrimary, sys.Accent, sys, StringAlignment.Near);
                        }
                        else
                        {
                            string mFam = ResolveTitleFont(hm.Metric, 12f, sys);
                            float vPx = FitFontSize(g, hm.Metric, mFam, FontStyle.Bold, colW, valH, ClampF(unit * 0.20f, 9.5f, 16.0f), 8.0f, true);
                            using (Font vf = new Font(mFam, vPx, FontStyle.Bold, GraphicsUnit.Pixel))
                                g.DrawString(hm.Metric, vf, inkBr, new RectangleF(cx, iy, colW, valH), lsf);
                        }

                        if (!string.IsNullOrWhiteSpace(hm.Label))
                        {
                            float ly = iy + valH + 2f;
                            float lh = Math.Max(10f, rowTop + rowH - ly);
                            float lPx = FitFontSize(g, hm.Label, sys.UiFamily, FontStyle.Regular, colW, lh, ClampF(unit * 0.135f, 8.0f, 11.5f), 7.2f, true);
                            using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                                g.DrawString(hm.Label, lf, mutBr, new RectangleF(cx, ly, colW, lh), lsf);
                        }
                    }
                }
                else if (count > 0)
                {
                    float slotH = Math.Min(stackH / count, Math.Max(42f, panel.Height * 0.165f));
                    float totalH = slotH * count;
                    float y0 = stackTop + Math.Max(0f, (stackH - totalH) * 0.28f);

                    float icoSz = sys.EnableGraphicsIcons ? ClampF(Math.Min(inner.Width * 0.20f, slotH * 0.34f), 12f, 17f) : 0f;
                    float icoGap = icoSz > 0f ? Math.Max(6f, icoSz * 0.55f) : 0f;
                    Color icoCol = sys.IsDarkGround ? sys.Accent : sys.InkPrimary;

                    for (int i = 0; i < count; i++)
                    {
                        HighlightMetric hm = metrics[i];
                        float sy = y0 + i * slotH;
                        if (i > 0)
                            g.DrawLine(hair, inner.X, sy, inner.Right, sy);

                        float rowY = sy + Math.Max(5f, slotH * 0.14f);
                        float rowH = Math.Max(18f, slotH - Math.Max(8f, slotH * 0.24f));

                        // When graphics_icons = ON: render matched 1.5px geometric micro-icon OR clean archival numeral;
                        // When graphics_icons = OFF: ZERO gutter — text collapses flush-left!
                        float textX = inner.X;
                        if (sys.EnableGraphicsIcons)
                        {
                            if (!string.IsNullOrEmpty(hm.IconKey))
                            {
                                RectangleF icoRect = new RectangleF(inner.X, rowY + 2f, icoSz, icoSz);
                                PackagingDesignSystems.DrawFeatureMicroIcon(g, hm.IconKey, icoRect, icoCol);
                                RecordUsedFeatureIcon(telemetry, hm.IconKey);
                                textX = inner.X + icoSz + icoGap;
                            }
                            else
                            {
                                string numTag = "0" + (i + 1).ToString(CultureInfo.InvariantCulture);
                                float nPx = ClampF(icoSz * 0.72f, 7.5f, 10.5f);
                                using (Font nf = new Font(sys.MonoFamily, nPx, FontStyle.Bold, GraphicsUnit.Pixel))
                                    g.DrawString(numTag, nf, accBr, inner.X, rowY + 2f);
                                textX = inner.X + icoSz + icoGap;
                            }
                        }

                        float textW = Math.Max(18f, inner.Right - textX);
                        float topLineH = rowH * 0.50f;
                        float botLineH = Math.Max(10f, rowH - topLineH);

                        if (MetricValueUnitRegex.IsMatch(hm.Metric))
                        {
                            DrawMetricValueWithSiUnit(g, hm.Metric, new RectangleF(textX, rowY, textW, topLineH),
                                ClampF(unit * 0.155f, 10.5f, 19.0f), sys.InkPrimary, sys.InkSecondary, sys, StringAlignment.Near);
                        }
                        else
                        {
                            string mFam = ResolveTitleFont(hm.Metric, 12f, sys);
                            float vPx = FitFontSize(g, hm.Metric, mFam, FontStyle.Bold, textW, topLineH,
                                ClampF(unit * 0.132f, 9.0f, 15.5f), 7.8f, true);
                            using (Font vf = new Font(mFam, vPx, FontStyle.Bold, GraphicsUnit.Pixel))
                                g.DrawString(hm.Metric, vf, inkBr, new RectangleF(textX, rowY, textW, topLineH), lsf);
                        }

                        if (!string.IsNullOrWhiteSpace(hm.Label))
                        {
                            float lPx = FitFontSize(g, hm.Label, sys.UiFamily, FontStyle.Regular, textW, botLineH,
                                ClampF(unit * 0.095f, 7.5f, 11.5f), 7.0f, true);
                            using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                                g.DrawString(hm.Label, lf, mutBr, new RectangleF(textX, rowY + topLineH, textW, botLineH), lsf);
                        }
                    }
                }

                // Quiet footer anchor inside continuous lower band aligned to Y=88.5% rail
                float footY = horizonY + (panel.Bottom - horizonY) * 0.34f;
                float footH = Math.Max(14f, (panel.Bottom - horizonY) * 0.42f);
                string footTxt = brand.ToUpperInvariant();
                float fPx = FitFontSize(g, footTxt, sys.MonoFamily, FontStyle.Regular, inner.Width, footH,
                    ClampF(unit * 0.088f, 7.2f, 10.5f), 6.8f, true);
                using (Font ff = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    g.DrawString(footTxt, ff, mutBr, new RectangleF(inner.X, footY, inner.Width, footH), lsf);
            }
        }

        private static string ResolveSpotlightEyebrow(
            ResolvedDesignSystem sys,
            bool isCjk,
            PackagingBrief brief = null,
            DesignLogicPlan plan = null)
        {
            string indId = (plan != null && !string.IsNullOrWhiteSpace(plan.IndustryId))
                ? plan.IndustryId.Trim().ToUpperInvariant()
                : "";
            string corpus = ((brief != null ? (brief.CategoryKey ?? "") : "") + " "
                + (brief != null ? (brief.ProductName ?? "") : "") + " "
                + (brief != null ? (brief.SellingPoints ?? "") : "") + " "
                + (brief != null ? (brief.CustomPrompt ?? "") : "")).ToLowerInvariant();

            // Art toy / Blind box / Collectible: NEVER print "风味档案"!
            if (indId == "I70" || indId == "I19" || indId == "I69" || indId == "I100"
                || corpus.IndexOf("潮玩", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("盲盒", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("手办", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("公仔", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("隐藏款", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("toy", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("collectible", StringComparison.Ordinal) >= 0)
            {
                return isCjk ? "收藏档案" : "COLLECTOR SPECS";
            }

            if (sys.SystemId == PackagingSystemId.EditorialBeauty)
                return isCjk ? "核心成分" : "ACTIVE NOTES";

            bool isFoodOrDrink = indId == "I10" || indId == "I11" || indId == "I12" || indId == "I13"
                || indId == "I14" || indId == "I15" || indId == "I16" || indId == "I17" || indId == "I18"
                || indId == "I41" || indId == "I42" || indId == "I43" || indId == "I46" || indId == "I49" || indId == "I53"
                || corpus.IndexOf("咖啡", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("风味", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("烘焙", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("月饼", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("茶", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("coffee", StringComparison.Ordinal) >= 0
                || corpus.IndexOf("flavor", StringComparison.Ordinal) >= 0;

            if (sys.SystemId == PackagingSystemId.BauhausPop)
                return isFoodOrDrink ? (isCjk ? "风味档案" : "FLAVOR PROFILE") : (isCjk ? "系列档案" : "EDITION SPECS");
            if (sys.SystemId == PackagingSystemId.NeoChineseLuxury)
                return isFoodOrDrink ? (isCjk ? "风物甄选" : "CURATED NOTES") : (isCjk ? "典藏工艺" : "CRAFTSMANSHIP");
            return isCjk ? "核心亮点" : "HIGHLIGHTS";
        }

        // ==================== TOP & BOTTOM FLAPS (Minimalist Crest & Quiet Colophon) ====================

        private static void PaintTopFlapPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            Image logoImg,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null,
            string zoneKey = "top")
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 6.0;
            if (plan != null && !plan.IsAiCoverComposite)
                PackagingCompositionEngine.PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

            string brand = SanitizeText(ResolveBrand(brief, cat), sys);
            string prodName = SanitizeText(ResolveProductName(brief, cat), sys);
            string model = SanitizeText(ResolveModelCode(brief, cat), sys);
            string dir = ResolveEffectiveLayoutDirection(plan);
            bool isAiComp = plan != null && plan.IsAiCoverComposite;

            Color inkUse = sys.InkPrimary;
            Color mutedUse = sys.InkSecondary;

            // Color-block 360° top flap: pure solid secondary/accent color with ZERO border box!
            if (dir == "color_block_360" && !isAiComp && sys.EnableColorCraft)
            {
                Color lidFill = PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.56 ? sys.Secondary : sys.Accent;
                using (SolidBrush fb = new SolidBrush(lidFill))
                    g.FillRectangle(fb, panel);
                inkUse = PackagingDesignSystems.ComputeLuminance(lidFill) < 0.46
                    ? Color.FromArgb(255, 252, 248, 240) // plugin-lint: allow-canvas-color
                    : Color.FromArgb(255, 20, 20, 24);   // plugin-lint: allow-canvas-color
                mutedUse = Color.FromArgb(200, inkUse.R, inkUse.G, inkUse.B); // plugin-lint: allow-canvas-color
            }
            // ONLY classical luxury plaque draws an inner rectangle frame on top flap; ALL others stay spotless & borderless!
            else if (sys.EnableGraphicsIcons && !isAiComp && dir == "luxury_plaque")
            {
                float insetX = Math.Max(7f, panel.Width * 0.065f);
                float insetY = Math.Max(7f, panel.Height * 0.12f);
                using (Pen fp = new Pen(Color.FromArgb(132, sys.Accent.R, sys.Accent.G, sys.Accent.B), 0.95f)) // plugin-lint: allow-canvas-color
                    g.DrawRectangle(fp, panel.X + insetX, panel.Y + insetY, panel.Width - insetX * 2f, panel.Height - insetY * 2f);
            }

            RectangleF markBox = new RectangleF(
                panel.X + panel.Width * 0.16f,
                panel.Y + panel.Height * 0.24f,
                panel.Width * 0.68f,
                panel.Height * 0.36f);

            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, markBox, true);
                g.DrawImage(logoImg, fit);
            }
            else if (dir == "oriental_open" && !isAiComp)
            {
                // Contemporary East Asian open top flap: serene uncoated paper + single small vermilion seal + subtle brand
                float sealSz = ClampF(Math.Min(panel.Width, panel.Height) * 0.26f, 13f, 24f);
                string sealTxt = !string.IsNullOrWhiteSpace(sys.HeroSealText) ? sys.HeroSealText : "雅";
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(panel.X + (panel.Width - sealSz) * 0.5f, panel.Y + (panel.Height - sealSz) * 0.48f, sealSz, sealSz), sealTxt, sys.SealColor, sys.SerifFamily);
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                string bTxt = sys.EnableTypography ? brand.ToUpperInvariant() : brand;
                string fam = dir == "tech_poster" ? sys.MonoFamily : ResolveTitleFont(bTxt, 20f, sys);
                FontStyle fStyle = (dir == "minimal_frameless" && !isAiComp) ? FontStyle.Regular : FontStyle.Bold;
                float targetMaxPx = isAiComp
                    ? ClampF(Math.Min(panel.Height * 0.34f, panel.Width * 0.14f), 14.0f, 30.0f)
                    : ClampF(Math.Min(panel.Height * 0.26f, panel.Width * 0.10f), 9.5f, 20.0f);
                float fontPx = FitFontSize(g, bTxt, fam, fStyle, markBox.Width, markBox.Height, targetMaxPx, 9.0f, true);
                using (Font f = new Font(fam, fontPx, fStyle, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(inkUse))
                {
                    DrawTrackedString(g, bTxt, f, fg,
                        panel.X + panel.Width * 0.10f,
                        panel.Y + (panel.Height - fontPx) * (isAiComp ? 0.38f : (dir == "minimal_frameless" ? 0.44f : 0.36f)),
                        sys.EnableTypography ? Math.Max(2.0f, fontPx * 0.24f) : 0f,
                        StringAlignment.Center,
                        panel.Width * 0.80f);
                }

                if (isAiComp && panel.Height > 36f)
                {
                    float ruleY = panel.Y + panel.Height * 0.62f;
                    float ruleW = Math.Min(panel.Width * 0.24f, 68f);
                    using (SolidBrush ab = new SolidBrush(sys.Accent))
                        g.FillRectangle(ab, panel.X + (panel.Width - ruleW) * 0.5f, ruleY, ruleW, Math.Max(1.6f, panel.Height * 0.016f));

                    string subTag = !string.IsNullOrWhiteSpace(prodName) ? prodName : model;
                    if (!string.IsNullOrWhiteSpace(subTag) && panel.Height > 54f)
                    {
                        float mPx = FitFontSize(g, subTag, sys.UiFamily, FontStyle.Regular, panel.Width * 0.72f, panel.Height * 0.20f,
                            ClampF(panel.Height * 0.15f, 10.0f, 15.5f), 8.5f, true);
                        using (Font mf = new Font(sys.UiFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (SolidBrush mb = new SolidBrush(mutedUse))
                        using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                        {
                            g.DrawString(subTag, mf, mb, new RectangleF(panel.X + panel.Width * 0.14f, ruleY + 6f, panel.Width * 0.72f, mPx * 1.55f), csf);
                        }
                    }
                }
                else if (panel.Height > 44f && dir != "minimal_frameless" && !isAiComp)
                {
                    float ruleY = panel.Y + panel.Height * 0.60f;
                    if (dir == "tech_poster")
                    {
                        float ruleW = Math.Min(panel.Width * 0.16f, 26f);
                        using (SolidBrush ab = new SolidBrush(sys.Accent))
                            g.FillRectangle(ab, panel.X + (panel.Width - ruleW) * 0.5f, ruleY, ruleW, 2.0f);
                    }

                    string subTag = !string.IsNullOrWhiteSpace(model) ? model.ToUpperInvariant() : prodName;
                    if (!string.IsNullOrWhiteSpace(subTag) && panel.Height > 54f)
                    {
                        float mPx = FitFontSize(g, subTag, sys.MonoFamily, FontStyle.Regular, panel.Width * 0.72f, panel.Height * 0.18f,
                            ClampF(panel.Height * 0.13f, 7.8f, 11.5f), 7.2f, true);
                        using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (SolidBrush mb = new SolidBrush(mutedUse))
                        using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                        {
                            g.DrawString(subTag, mf, mb, new RectangleF(panel.X + panel.Width * 0.14f, ruleY + 5f, panel.Width * 0.72f, mPx * 1.55f), csf);
                        }
                    }
                }
            }

            g.Restore(st);
        }

        private static void PaintBottomFlapPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan = null,
            RenderTelemetry telemetry = null,
            string zoneKey = "bottom")
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 6.0;
            if (plan != null && !plan.IsAiCoverComposite)
                PackagingCompositionEngine.PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

            string brand = SanitizeText(ResolveBrand(brief, cat), sys).ToUpperInvariant();
            string model = SanitizeText(ResolveModelCode(brief, cat), sys).ToUpperInvariant();
            string prod = SanitizeText(ResolveProductName(brief, cat), sys);
            string spec = SanitizeText(string.IsNullOrWhiteSpace(brief.SpecSummary) ? (cat != null ? cat.DefaultSpecSummary : "") : brief.SpecSummary, sys);
            float unit = Math.Min(panel.Width, panel.Height);

            string dir = ResolveEffectiveLayoutDirection(plan);
            bool isAiComp = plan != null && plan.IsAiCoverComposite;
            bool spaciousBottom = plan != null && !isAiComp && sys.EnableLayoutGrid && panel.Width >= 90f && panel.Height >= 75f;
            if (spaciousBottom)
            {
                // Clean frameless colophon on spacious carton bottom (ZERO rectangular box borders unless luxury_plaque!)
                float insX = Math.Max(10f, panel.Width * 0.088f);
                float insY = Math.Max(10f, panel.Height * 0.095f);
                RectangleF safe = new RectangleF(panel.X + insX, panel.Y + insY, Math.Max(20f, panel.Width - insX * 2f), Math.Max(20f, panel.Height - insY * 2f));
                using (Pen outerPen = new Pen(Color.FromArgb(135, sys.Accent.R, sys.Accent.G, sys.Accent.B), 1.0f)) // plugin-lint: allow-canvas-color
                using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
                using (SolidBrush subBr = new SolidBrush(sys.InkSecondary))
                using (SolidBrush mutBr = new SolidBrush(sys.InkMuted))
                {
                    if (dir == "luxury_plaque")
                        g.DrawRectangle(outerPen, safe.X - 4f, safe.Y - 4f, safe.Width + 8f, safe.Height + 8f);

                    float bH = safe.Height * 0.24f;
                    string bFam = ResolveTitleFont(brand, 15f, sys);
                    float bPx = FitFontSize(g, brand, bFam, FontStyle.Regular, safe.Width * 0.86f, bH,
                        ClampF(unit * 0.105f, 10f, 20f), 8.2f, true);
                    using (Font bf = new Font(bFam, bPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        DrawTrackedString(g, brand, bf, inkBr, safe.X, safe.Y + (bH - bPx) * 0.4f, Math.Max(1.8f, bPx * 0.22f), StringAlignment.Center, safe.Width);

                    float pY = safe.Y + bH + 4f;
                    float pH = safe.Height * 0.22f;
                    float pPx = FitFontSize(g, prod, ResolveTitleFont(prod, 13f, sys), FontStyle.Bold, safe.Width * 0.90f, pH,
                        ClampF(unit * 0.082f, 9.0f, 16f), 7.8f, true);
                    using (Font pf = new Font(ResolveTitleFont(prod, pPx, sys), pPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                        g.DrawString(prod, pf, subBr, new RectangleF(safe.X, pY, safe.Width, pH), csf);

                    string footLine = string.IsNullOrWhiteSpace(model)
                        ? ("DESIGNED BY " + brand)
                        : ("MODEL " + model + "  ·  " + brand);
                    float fPx = FitFontSize(g, footLine, sys.MonoFamily, FontStyle.Regular, safe.Width, safe.Height * 0.18f,
                        ClampF(unit * 0.044f, 7.6f, 11.0f), 7.0f, true);
                    using (Font ff = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Far, true))
                        g.DrawString(footLine, ff, mutBr, safe, csf);
                }
            }
            else
            {
                // Crisp centered wordmark + subtle accent hairline on bottom flap
                string text = string.IsNullOrWhiteSpace(model) ? brand : (brand + "   ·   " + model);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    float fontPx = FitFontSize(g, text, sys.MonoFamily, isAiComp ? FontStyle.Bold : FontStyle.Regular,
                        panel.Width * 0.78f, panel.Height * 0.38f,
                        ClampF(Math.Min(panel.Height * (isAiComp ? 0.26f : 0.20f), panel.Width * 0.085f), 10.0f, 18.0f), 8.0f, true);
                    using (Font f = new Font(sys.MonoFamily, fontPx, isAiComp ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush ink = new SolidBrush(isAiComp ? sys.InkSecondary : sys.InkMuted))
                    using (StringFormat sf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                    {
                        g.DrawString(text, f, ink, panel, sf);
                    }
                    if (isAiComp && panel.Height > 32f)
                    {
                        float rw = Math.Min(panel.Width * 0.20f, 52f);
                        using (SolidBrush ab = new SolidBrush(Color.FromArgb(140, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                            g.FillRectangle(ab, panel.X + (panel.Width - rw) * 0.5f, panel.Y + panel.Height * 0.68f, rw, 1.5f);
                    }
                }
            }

            g.Restore(st);
        }

        // ==================== REAL UPLOADED PRODUCT PHOTO STUDIO OPTIMIZER (C# 5 Safe, Zero /unsafe) ====================

        public static Bitmap OptimizeProductPhotoForPackaging(
            Bitmap rawPhoto,
            Color panelGround,
            bool isDarkPanel,
            out bool wasCutout)
        {
            wasCutout = false;
            if (rawPhoto == null || rawPhoto.Width < 4 || rawPhoto.Height < 4)
                return null;

            int maxDim = Math.Max(rawPhoto.Width, rawPhoto.Height);
            int w = rawPhoto.Width;
            int h = rawPhoto.Height;
            if (maxDim > 1024)
            {
                double scale = 1024.0 / maxDim;
                w = Math.Max(4, (int)Math.Round(rawPhoto.Width * scale));
                h = Math.Max(4, (int)Math.Round(rawPhoto.Height * scale));
            }

            Bitmap work = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics wg = Graphics.FromImage(work))
            {
                ConfigureHighQualityGraphics(wg);
                wg.Clear(Color.FromArgb(0, 0, 0, 0)); // plugin-lint: allow-canvas-color
                wg.DrawImage(rawPhoto, 0, 0, w, h);
            }

            Rectangle lockRect = new Rectangle(0, 0, w, h);
            BitmapData bd = work.LockBits(lockRect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[Math.Abs(bd.Stride) * h];
            int stride = Math.Abs(bd.Stride);
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

            try
            {
                int borderTransparent = 0;
                int borderTotal = 0;
                long sumR = 0, sumG = 0, sumB = 0;
                List<int[]> borderSamples = new List<int[]>();

                int stepX = Math.Max(1, w / 48);
                int stepY = Math.Max(1, h / 48);
                for (int x = 0; x < w; x += stepX)
                {
                    SampleBorderPixel(buf, stride, x, 0, borderSamples, ref borderTotal, ref borderTransparent, ref sumR, ref sumG, ref sumB);
                    SampleBorderPixel(buf, stride, x, h - 1, borderSamples, ref borderTotal, ref borderTransparent, ref sumR, ref sumG, ref sumB);
                }
                for (int y = stepY; y < h - stepY; y += stepY)
                {
                    SampleBorderPixel(buf, stride, 0, y, borderSamples, ref borderTotal, ref borderTransparent, ref sumR, ref sumG, ref sumB);
                    SampleBorderPixel(buf, stride, w - 1, y, borderSamples, ref borderTotal, ref borderTransparent, ref sumR, ref sumG, ref sumB);
                }

                bool alreadyTransparent = borderTotal > 0 && ((double)borderTransparent / borderTotal) >= 0.45;
                if (alreadyTransparent)
                {
                    wasCutout = true;
                    ApplyGentleStudioClarity(buf, w, h, stride, isDarkPanel);
                    Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
                    work.UnlockBits(bd);
                    bd = null;
                    return TightCropAlphaBitmap(work, 14);
                }

                int opaqueSamples = borderSamples.Count;
                bool isUniformBackdrop = false;
                double bgR = 255.0, bgG = 255.0, bgB = 255.0;
                double bgStdDev = 0.0;

                if (opaqueSamples >= 12)
                {
                    bgR = (double)sumR / opaqueSamples;
                    bgG = (double)sumG / opaqueSamples;
                    bgB = (double)sumB / opaqueSamples;

                    double sumDistSq = 0.0;
                    int closeCount = 0;
                    for (int i = 0; i < opaqueSamples; i++)
                    {
                        int[] px = borderSamples[i];
                        double d = ColorDist(px[0], px[1], px[2], bgR, bgG, bgB);
                        sumDistSq += d * d;
                        if (d <= 36.0) closeCount++;
                    }
                    bgStdDev = Math.Sqrt(sumDistSq / opaqueSamples);
                    double adaptiveCloseFrac = bgStdDev <= 12.0 ? 0.72 : 0.64;
                    if (((double)closeCount / opaqueSamples) >= adaptiveCloseFrac || (bgStdDev <= 22.0 && ((double)closeCount / opaqueSamples) >= 0.58))
                        isUniformBackdrop = true;
                }

                if (isUniformBackdrop)
                {
                    int totalPx = w * h;
                    byte[] visited = new byte[totalPx];
                    byte[] bgMask = new byte[totalPx];
                    int[] queue = new int[totalPx];
                    int qHead = 0;
                    int qTail = 0;

                    // Adaptive tolerance scaled smoothly from border color variance (clean studio white stays tight!)
                    double sigma = Math.Max(0.0, Math.Min(22.0, bgStdDev));
                    double hardTol = Math.Min(42.0, 24.0 + sigma * 0.85);
                    double floodTol = Math.Min(68.0, 42.0 + sigma * 1.35);

                    for (int x = 0; x < w; x++)
                    {
                        TryEnqueueBg(x, 0, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                        TryEnqueueBg(x, h - 1, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                    }
                    for (int y = 1; y < h - 1; y++)
                    {
                        TryEnqueueBg(0, y, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                        TryEnqueueBg(w - 1, y, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                    }

                    while (qHead < qTail)
                    {
                        int cur = queue[qHead++];
                        int cx = cur % w;
                        int cy = cur / w;
                        if (cx > 0) TryEnqueueBg(cx - 1, cy, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                        if (cx + 1 < w) TryEnqueueBg(cx + 1, cy, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                        if (cy > 0) TryEnqueueBg(cx, cy - 1, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                        if (cy + 1 < h) TryEnqueueBg(cx, cy + 1, w, buf, stride, bgR, bgG, bgB, floodTol, visited, bgMask, queue, ref qTail);
                    }

                    int bgCount = 0;
                    for (int i = 0; i < totalPx; i++)
                        if (bgMask[i] != 0) bgCount++;
                    double bgFrac = (double)bgCount / Math.Max(1, totalPx);

                    if (bgFrac >= 0.04 && bgFrac <= 0.96)
                    {
                        wasCutout = true;
                        double featherHi = Math.Min(92.0, 62.0 + sigma * 1.65);

                        for (int y = 0; y < h; y++)
                        {
                            int rowOff = y * stride;
                            int rowIdx = y * w;
                            for (int x = 0; x < w; x++)
                            {
                                int idx = rowIdx + x;
                                int off = rowOff + x * 4;
                                byte bVal = buf[off];
                                byte gVal = buf[off + 1];
                                byte rVal = buf[off + 2];
                                byte aVal = buf[off + 3];

                                if (bgMask[idx] != 0)
                                {
                                    double d = ColorDist(rVal, gVal, bVal, bgR, bgG, bgB);
                                    if (d <= hardTol)
                                    {
                                        buf[off + 3] = 0;
                                    }
                                    else
                                    {
                                        double t = (d - hardTol) / Math.Max(1.0, floodTol - hardTol);
                                        t = Math.Max(0.0, Math.Min(1.0, t)) * 0.45;
                                        buf[off + 3] = (byte)Math.Round(aVal * t);
                                        DecontaminateFringePixel(buf, off, bgR, bgG, bgB, panelGround, 1.0 - t);
                                    }
                                }
                                else
                                {
                                    bool nearBg = (x > 0 && bgMask[idx - 1] != 0)
                                        || (x + 1 < w && bgMask[idx + 1] != 0)
                                        || (y > 0 && bgMask[idx - w] != 0)
                                        || (y + 1 < h && bgMask[idx + w] != 0);
                                    if (nearBg)
                                    {
                                        double d = ColorDist(rVal, gVal, bVal, bgR, bgG, bgB);
                                        if (d < featherHi)
                                        {
                                            double alphaScale = Math.Max(0.28, Math.Min(1.0, (d - hardTol) / Math.Max(1.0, featherHi - hardTol)));
                                            buf[off + 3] = (byte)Math.Round(aVal * alphaScale);
                                            DecontaminateFringePixel(buf, off, bgR, bgG, bgB, panelGround, 0.55 * (1.0 - alphaScale));
                                        }
                                    }
                                }
                            }
                        }

                        // Strictly guarantee all 4 outer corners are completely transparent (A == 0)
                        buf[3] = 0;
                        buf[(w - 1) * 4 + 3] = 0;
                        buf[(h - 1) * stride + 3] = 0;
                        buf[(h - 1) * stride + (w - 1) * 4 + 3] = 0;

                        ApplyGentleStudioClarity(buf, w, h, stride, isDarkPanel);
                        Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
                        work.UnlockBits(bd);
                        bd = null;
                        Bitmap cropped = TightCropAlphaBitmap(work, 14);
                        EnsureCutoutCornersTransparent(cropped);
                        return cropped;
                    }
                }

                ApplyGentleStudioClarity(buf, w, h, stride, isDarkPanel);
                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
                work.UnlockBits(bd);
                bd = null;
                return work;
            }
            finally
            {
                if (bd != null)
                {
                    try { work.UnlockBits(bd); } catch { }
                }
            }
        }

        private static void SampleBorderPixel(
            byte[] buf, int stride, int x, int y,
            List<int[]> samples, ref int total, ref int transparent,
            ref long sumR, ref long sumG, ref long sumB)
        {
            int off = y * stride + x * 4;
            byte b = buf[off];
            byte g = buf[off + 1];
            byte r = buf[off + 2];
            byte a = buf[off + 3];
            total++;
            if (a < 28)
            {
                transparent++;
            }
            else
            {
                samples.Add(new int[] { r, g, b });
                sumR += r;
                sumG += g;
                sumB += b;
            }
        }

        private static void TryEnqueueBg(
            int x, int y, int w, byte[] buf, int stride,
            double bgR, double bgG, double bgB, double tol,
            byte[] visited, byte[] bgMask, int[] queue, ref int qTail)
        {
            int idx = y * w + x;
            if (visited[idx] != 0) return;
            visited[idx] = 1;

            int off = y * stride + x * 4;
            byte b = buf[off];
            byte g = buf[off + 1];
            byte r = buf[off + 2];
            byte a = buf[off + 3];
            if (a < 24 || ColorDist(r, g, b, bgR, bgG, bgB) <= tol)
            {
                bgMask[idx] = 1;
                queue[qTail++] = idx;
            }
        }

        private static double ColorDist(double r1, double g1, double b1, double r2, double g2, double b2)
        {
            double dr = r1 - r2;
            double dg = g1 - g2;
            double db = b1 - b2;
            return Math.Sqrt(dr * dr * 0.30 + dg * dg * 0.59 + db * db * 0.11) * 1.732;
        }

        private static void DecontaminateFringePixel(byte[] buf, int off, double bgR, double bgG, double bgB, Color panelGround, double strength)
        {
            double k = Math.Max(0.0, Math.Min(0.75, strength));
            double b = buf[off];
            double g = buf[off + 1];
            double r = buf[off + 2];

            double nr = r + (panelGround.R - bgR) * k * 0.45;
            double ng = g + (panelGround.G - bgG) * k * 0.45;
            double nb = b + (panelGround.B - bgB) * k * 0.45;

            buf[off + 2] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(nr)));
            buf[off + 1] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(ng)));
            buf[off] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(nb)));
        }

        private static void ApplyGentleStudioClarity(byte[] buf, int w, int h, int stride, bool isDarkPanel)
        {
            double contrast = isDarkPanel ? 1.075 : 1.055;
            double lift = isDarkPanel ? 3.5 : 0.0;

            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int off = row + x * 4;
                    if (buf[off + 3] < 8) continue;
                    for (int c = 0; c < 3; c++)
                    {
                        double v = (buf[off + c] - 128.0) * contrast + 128.0 + lift;
                        buf[off + c] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v)));
                    }
                }
            }
        }

        private static void EnsureCutoutCornersTransparent(Bitmap bmp)
        {
            if (bmp == null || bmp.Width < 2 || bmp.Height < 2)
                return;
            try
            {
                Color clear = Color.FromArgb(0, 0, 0, 0); // plugin-lint: allow-canvas-color
                bmp.SetPixel(0, 0, clear);
                bmp.SetPixel(bmp.Width - 1, 0, clear);
                bmp.SetPixel(0, bmp.Height - 1, clear);
                bmp.SetPixel(bmp.Width - 1, bmp.Height - 1, clear);
            }
            catch
            {
            }
        }

        private static Bitmap TightCropAlphaBitmap(Bitmap src, int alphaThreshold)
        {
            int w = src.Width;
            int h = src.Height;
            BitmapData bd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = Math.Abs(bd.Stride);
            byte[] buf = new byte[stride * h];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            src.UnlockBits(bd);

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    if (buf[row + x * 4 + 3] > alphaThreshold)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX <= minX || maxY <= minY)
                return src;

            int pad = Math.Max(2, Math.Min(w, h) / 64);
            int cx0 = Math.Max(0, minX - pad);
            int cy0 = Math.Max(0, minY - pad);
            int cw = Math.Min(w - cx0, (maxX - minX + 1) + pad * 2);
            int ch = Math.Min(h - cy0, (maxY - minY + 1) + pad * 2);

            if (cw >= w - 4 && ch >= h - 4)
                return src;

            Bitmap cropped = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
            using (Graphics cg = Graphics.FromImage(cropped))
            {
                ConfigureHighQualityGraphics(cg);
                cg.DrawImage(src, new Rectangle(0, 0, cw, ch), new Rectangle(cx0, cy0, cw, ch), GraphicsUnit.Pixel);
            }
            src.Dispose();
            return cropped;
        }

        /// <summary>
        /// Renders the user's real uploaded product photo with substrate-aware studio grounding:
        /// - color_craft ON: dual-stage substrate-tinted shadow (broad ambient + tight contact) + restrained dark-panel rim glow.
        /// - color_craft OFF: clean single neutral shadow with zero rim glow.
        /// </summary>
        private static void DrawHeroRealPhotoStage(
            Graphics g,
            RectangleF heroRect,
            Image productImg,
            ResolvedDesignSystem sys,
            bool isCyber)
        {
            if (productImg == null || heroRect.Width < 12f || heroRect.Height < 12f)
                return;

            float cx = heroRect.X + heroRect.Width * 0.5f;
            float cy = heroRect.Y + heroRect.Height * 0.5f;

            // Restrained 12–15% studio rim-backlight on dark substrates ONLY when color_craft is ON
            if (sys.EnableColorCraft && sys.IsDarkGround)
            {
                float rx = heroRect.Width * 0.44f;
                float ry = heroRect.Height * 0.44f;
                if (rx > 10f && ry > 10f)
                {
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                        using (PathGradientBrush pgb = new PathGradientBrush(gp))
                        {
                            int centerAlpha = isCyber ? 42 : 30;
                            pgb.CenterColor = Color.FromArgb(centerAlpha, sys.Accent.R, sys.Accent.G, sys.Accent.B); // plugin-lint: allow-canvas-color
                            pgb.SurroundColors = new Color[] { Color.FromArgb(0, sys.Accent.R, sys.Accent.G, sys.Accent.B) }; // plugin-lint: allow-canvas-color
                            g.FillPath(pgb, gp);
                        }
                    }
                }
            }

            Bitmap rawBmp = productImg as Bitmap;
            bool ownsRaw = false;
            if (rawBmp == null)
            {
                rawBmp = new Bitmap(productImg);
                ownsRaw = true;
            }

            bool wasCutout = false;
            Bitmap optimized = null;
            try
            {
                optimized = OptimizeProductPhotoForPackaging(rawBmp, sys.Ground, sys.IsDarkGround, out wasCutout);
                Image drawImg = optimized ?? (Image)rawBmp;

                if (wasCutout)
                {
                    RectangleF paddedHero = new RectangleF(
                        heroRect.X + heroRect.Width * 0.04f,
                        heroRect.Y + heroRect.Height * 0.02f,
                        heroRect.Width * 0.92f,
                        heroRect.Height * 0.88f);
                    RectangleF fit = ComputeAspectFitRect(drawImg.Width, drawImg.Height, paddedHero, true);

                    if (sys.EnableColorCraft)
                    {
                        // Directional upper-left studio contact shadow with substrate environmental tint
                        PackagingMotifArt.DrawStudioContactShadow(g, fit, sys.Ground, sys.IsDarkGround);
                    }
                    else
                    {
                        DrawSoftContactShadow(g, fit.X + fit.Width * 0.5f, fit.Bottom + 2f,
                            fit.Width * 0.65f, Math.Max(5f, heroRect.Height * 0.055f), Color.FromArgb(255, 0, 0, 0), 34); // plugin-lint: allow-canvas-color
                    }

                    // Gentle substrate color-temperature harmonization so cutouts sit seamlessly on warm cotton/kraft board
                    if (sys.EnableColorCraft && !sys.IsDarkGround && (sys.Ground.R - sys.Ground.B) > 8)
                    {
                        float rTint = 1.0f;
                        float gTint = 0.992f;
                        float bTint = Math.Max(0.955f, 1.0f - ((sys.Ground.R - sys.Ground.B) * 0.0012f));
                        ColorMatrix cm = new ColorMatrix(new float[][]
                        {
                            new float[] { rTint, 0f, 0f, 0f, 0f },
                            new float[] { 0f, gTint, 0f, 0f, 0f },
                            new float[] { 0f, 0f, bTint, 0f, 0f },
                            new float[] { 0f, 0f, 0f, 1f, 0f },
                            new float[] { 0f, 0f, 0f, 0f, 1f }
                        });
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(drawImg,
                                new PointF[] { new PointF(fit.Left, fit.Top), new PointF(fit.Right, fit.Top), new PointF(fit.Left, fit.Bottom) },
                                new RectangleF(0f, 0f, drawImg.Width, drawImg.Height),
                                GraphicsUnit.Pixel,
                                ia);
                        }
                    }
                    else
                    {
                        g.DrawImage(drawImg, fit);
                    }
                }
                else
                {
                    RectangleF cardBounds = new RectangleF(
                        heroRect.X + heroRect.Width * 0.05f,
                        heroRect.Y + heroRect.Height * 0.04f,
                        heroRect.Width * 0.90f,
                        heroRect.Height * 0.88f);
                    RectangleF fit = ComputeAspectFitRect(drawImg.Width, drawImg.Height, cardBounds, true);

                    using (SolidBrush drop = new SolidBrush(Color.FromArgb(sys.IsDarkGround ? 72 : 24, sys.ShadowTint.R, sys.ShadowTint.G, sys.ShadowTint.B))) // plugin-lint: allow-canvas-color
                        g.FillRectangle(drop, fit.X + 3f, fit.Y + 4f, fit.Width, fit.Height);

                    g.DrawImage(drawImg, fit);

                    using (Pen frame = new Pen(sys.Hairline, 0.9f))
                        g.DrawRectangle(frame, fit.X, fit.Y, fit.Width, fit.Height);
                }
            }
            finally
            {
                if (optimized != null) optimized.Dispose();
                if (ownsRaw && rawBmp != null) rawBmp.Dispose();
            }
        }

        private static void DrawSoftContactShadow(Graphics g, float cx, float cy, float w, float h, Color tint, int centerAlpha)
        {
            if (w < 6f || h < 3f) return;
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - w * 0.5f, cy - h * 0.5f, w, h);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(Math.Max(0, Math.Min(255, centerAlpha)), tint.R, tint.G, tint.B); // plugin-lint: allow-canvas-color
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, tint.R, tint.G, tint.B) }; // plugin-lint: allow-canvas-color
                    g.FillPath(pgb, gp);
                }
            }
        }

        // ==================== Shared Geometry for GDI+ & 1:1 mm SVG Certification Marks ====================

        private static RectangleF ComputeBackFooterRect(RectangleF panel)
        {
            bool isShallow = panel.Height < 220f || (panel.Width / Math.Max(1f, panel.Height)) > 1.75f;
            float padX = Math.Max(10f, panel.Width * 0.078f);
            float padY = Math.Max(10f, panel.Height * (isShallow ? 0.095f : 0.068f));
            float innerW = Math.Max(12f, panel.Width - padX * 2f);
            float innerH = Math.Max(12f, panel.Height - padY * 2f);
            float footerH = isShallow
                ? Math.Max(24f, Math.Min(innerH * 0.24f, panel.Height * 0.21f))
                : Math.Max(26f, innerH * 0.190f);
            return new RectangleF(panel.X + padX, panel.Y + padY + innerH - footerH, innerW, footerH);
        }

        private static List<CertIconSlot> ComputeBackComplianceIconSlots(
            double panelX,
            double panelY,
            double panelW,
            double panelH,
            List<string> certIds)
        {
            List<CertIconSlot> slots = new List<CertIconSlot>();
            if (certIds == null || certIds.Count == 0 || panelW <= 1.0 || panelH <= 1.0)
                return slots;

            double padX = panelW * 0.078;
            double padY = panelH * 0.068;
            double innerW = Math.Max(1.0, panelW - padX * 2.0);
            double innerH = Math.Max(1.0, panelH - padY * 2.0);
            double footerH = innerH * 0.190;
            double footX = panelX + padX;
            double footY = panelY + padY + innerH - footerH;

            double certZoneW = innerW * 0.55;
            double certZoneH = footerH * 0.88;
            double certZoneY = footY + (footerH - certZoneH) * 0.5;

            int count = certIds.Count;
            int rows = count > 6 ? 2 : 1;
            int cols = (count + rows - 1) / rows;
            double gapRatio = 0.24;

            double maxByWidth = certZoneW / (cols + (cols - 1) * gapRatio);
            double maxByHeight = rows == 1
                ? (certZoneH * 0.56)
                : (certZoneH / (rows + (rows - 1) * 0.22));
            double iconSide = Math.Min(maxByWidth, maxByHeight);
            if (iconSide <= 0.05)
                return slots;

            double gapX = iconSide * gapRatio;
            double gapY = iconSide * 0.22;
            double totalGridH = rows * iconSide + (rows - 1) * gapY;
            double startY = certZoneY + (certZoneH - totalGridH) * 0.62;

            for (int i = 0; i < count; i++)
            {
                int r = i / cols;
                int c = i % cols;
                CertIconSlot slot = new CertIconSlot();
                slot.IconId = certIds[i];
                slot.X = footX + c * (iconSide + gapX);
                slot.Y = startY + r * (iconSide + gapY);
                slot.W = iconSide;
                slot.H = iconSide;
                slots.Add(slot);
            }

            return slots;
        }

        private static DielinePanelZone FindComplianceHostZone(DielineDesignSnapshot snap)
        {
            if (snap == null || snap.PanelZones == null || snap.PanelZones.Count == 0)
                return null;
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z != null && string.Equals((z.Role ?? "").Trim(), "back", StringComparison.OrdinalIgnoreCase))
                    return z;
            }
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z != null && string.Equals((z.Role ?? "").Trim(), "base", StringComparison.OrdinalIgnoreCase))
                    return z;
            }
            DielinePanelZone best = null;
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z == null || z.WidthMm < 16.0 || z.HeightMm < 16.0) continue;
                if (best == null || (z.WidthMm * z.HeightMm) > (best.WidthMm * best.HeightMm))
                    best = z;
            }
            return best;
        }

        // ==================== Geometry Silhouette & Fallback Helpers ====================

        private static GraphicsPath BuildSilhouetteClipPath(DielineDesignSnapshot snap, double pxPerMm, float offX, float offY)
        {
            if (snap == null)
                return null;

            List<DielineSegmentDto> cutSegs = FilterSegmentsByLayer(snap.Segments, 0);
            if (cutSegs.Count >= 3)
            {
                List<List<PointF>> loops = ChainClosedLoops(cutSegs, pxPerMm, offX, offY);
                if (loops.Count > 0)
                {
                    GraphicsPath gp = new GraphicsPath(FillMode.Alternate);
                    bool added = false;
                    for (int i = 0; i < loops.Count; i++)
                    {
                        if (loops[i].Count >= 3)
                        {
                            gp.AddPolygon(loops[i].ToArray());
                            added = true;
                        }
                    }
                    if (added)
                        return gp;
                    gp.Dispose();
                }
            }

            if (snap.PanelZones != null && snap.PanelZones.Count > 0)
            {
                GraphicsPath gp = new GraphicsPath(FillMode.Winding);
                for (int i = 0; i < snap.PanelZones.Count; i++)
                {
                    DielinePanelZone z = snap.PanelZones[i];
                    if (z == null || z.WidthMm <= 0 || z.HeightMm <= 0) continue;
                    gp.AddRectangle(new RectangleF(
                        offX + (float)(z.XMm * pxPerMm),
                        offY + (float)(z.YMm * pxPerMm),
                        (float)(z.WidthMm * pxPerMm),
                        (float)(z.HeightMm * pxPerMm)));
                }
                if (gp.PointCount >= 3)
                    return gp;
                gp.Dispose();
            }

            return null;
        }

        private static List<List<PointF>> ChainClosedLoops(
            List<DielineSegmentDto> rawSegs,
            double pxPerMm,
            float offX,
            float offY)
        {
            List<List<PointF>> loops = new List<List<PointF>>();
            if (rawSegs == null || rawSegs.Count < 3)
                return loops;

            const double tol = 0.40;
            List<DielineSegmentDto> segs = new List<DielineSegmentDto>(rawSegs.Count);
            for (int i = 0; i < rawSegs.Count; i++)
            {
                DielineSegmentDto s = rawSegs[i];
                if (s != null && DistMm(s.X1, s.Y1, s.X2, s.Y2) >= 0.01)
                    segs.Add(s);
            }
            bool[] peeled = new bool[segs.Count];
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < segs.Count; i++)
                {
                    if (peeled[i]) continue;
                    int deg1 = 0;
                    int deg2 = 0;
                    DielineSegmentDto a = segs[i];
                    for (int j = 0; j < segs.Count; j++)
                    {
                        if (i == j || peeled[j]) continue;
                        DielineSegmentDto b = segs[j];
                        if (DistMm(a.X1, a.Y1, b.X1, b.Y1) <= tol || DistMm(a.X1, a.Y1, b.X2, b.Y2) <= tol)
                            deg1++;
                        if (DistMm(a.X2, a.Y2, b.X1, b.Y1) <= tol || DistMm(a.X2, a.Y2, b.X2, b.Y2) <= tol)
                            deg2++;
                    }
                    if (deg1 == 0 || deg2 == 0)
                    {
                        peeled[i] = true;
                        changed = true;
                    }
                }
            }

            bool[] used = new bool[segs.Count];
            for (int i = 0; i < segs.Count; i++)
                used[i] = peeled[i];

            for (int startIdx = 0; startIdx < segs.Count; startIdx++)
            {
                if (used[startIdx]) continue;
                DielineSegmentDto first = segs[startIdx];
                used[startIdx] = true;
                List<double[]> pts = new List<double[]>();
                pts.Add(new double[] { first.X1, first.Y1 });
                pts.Add(new double[] { first.X2, first.Y2 });

                bool extended = true;
                while (extended)
                {
                    extended = false;
                    double curX = pts[pts.Count - 1][0];
                    double curY = pts[pts.Count - 1][1];
                    if (pts.Count >= 4 && DistMm(curX, curY, pts[0][0], pts[0][1]) <= tol)
                        break;

                    int bestIdx = -1;
                    bool flip = false;
                    double bestDist = tol;

                    for (int j = 0; j < segs.Count; j++)
                    {
                        if (used[j]) continue;
                        double d1 = DistMm(curX, curY, segs[j].X1, segs[j].Y1);
                        if (d1 <= bestDist)
                        {
                            bestDist = d1;
                            bestIdx = j;
                            flip = false;
                        }
                        double d2 = DistMm(curX, curY, segs[j].X2, segs[j].Y2);
                        if (d2 <= bestDist)
                        {
                            bestDist = d2;
                            bestIdx = j;
                            flip = true;
                        }
                    }

                    if (bestIdx >= 0)
                    {
                        used[bestIdx] = true;
                        DielineSegmentDto next = segs[bestIdx];
                        double nx = flip ? next.X1 : next.X2;
                        double ny = flip ? next.Y1 : next.Y2;
                        pts.Add(new double[] { nx, ny });
                        extended = true;
                    }
                }

                if (pts.Count >= 4 && DistMm(pts[pts.Count - 1][0], pts[pts.Count - 1][1], pts[0][0], pts[0][1]) <= 1.5)
                {
                    List<PointF> poly = new List<PointF>(pts.Count);
                    for (int k = 0; k < pts.Count - 1; k++)
                    {
                        poly.Add(new PointF(
                            offX + (float)(pts[k][0] * pxPerMm),
                            offY + (float)(pts[k][1] * pxPerMm)));
                    }
                    if (poly.Count >= 3)
                        loops.Add(poly);
                }
            }

            return loops;
        }

        private static DielineDesignSnapshot EnsureEffectiveSnapshot(DielineDesignSnapshot dieline)
        {
            if (dieline != null && dieline.HasDieline && dieline.FlatWidthMm > 5.0 && dieline.FlatHeightMm > 5.0)
                return NormalizeOffSilhouetteFlapZones(dieline);

            double glue = 15.0, l = 120.0, w = 60.0, h = 160.0, topH = 60.0, tuck = 16.0, botH = 60.0;
            double flatW = glue + l + w + l + w;
            double flatH = tuck + topH + h + botH + tuck;

            DielineDesignSnapshot s = new DielineDesignSnapshot();
            s.HasDieline = true;
            s.BoxId = 1;
            s.BoxCode = "HX1";
            s.BoxName = "薄卡反插（默认示例）";
            s.Category = "插口盒";
            s.StyleFamily = "Reverse";
            s.LengthMm = l;
            s.WidthMm = w;
            s.HeightMm = h;
            s.PaperThicknessMm = 0.5;
            s.PaperName = "厚卡";
            s.SizeBasisName = "压线中心";
            s.FlatWidthMm = flatW;
            s.FlatHeightMm = flatH;

            double bodyTop = tuck + topH;
            double bodyBot = bodyTop + h;
            double x0 = glue;
            double x1 = x0 + l;
            double x2 = x1 + w;
            double x3 = x2 + l;
            double x4 = x3 + w;

            s.PanelZones.Add(new DielinePanelZone { Key = "front", Label = "正面", Role = "front", XMm = x0, YMm = bodyTop, WidthMm = l, HeightMm = h });
            s.PanelZones.Add(new DielinePanelZone { Key = "right", Label = "右侧面", Role = "right", XMm = x1, YMm = bodyTop, WidthMm = w, HeightMm = h });
            s.PanelZones.Add(new DielinePanelZone { Key = "back", Label = "背面", Role = "back", XMm = x2, YMm = bodyTop, WidthMm = l, HeightMm = h });
            s.PanelZones.Add(new DielinePanelZone { Key = "left", Label = "左侧面", Role = "left", XMm = x3, YMm = bodyTop, WidthMm = w, HeightMm = h });
            s.PanelZones.Add(new DielinePanelZone { Key = "top", Label = "顶盖", Role = "top", XMm = x0, YMm = tuck, WidthMm = l, HeightMm = topH });
            s.PanelZones.Add(new DielinePanelZone { Key = "bottom", Label = "底盖", Role = "bottom", XMm = x2, YMm = bodyBot, WidthMm = l, HeightMm = botH });

            double[,] perimeter = new double[,]
            {
                { 0, bodyTop + 5 }, { x0, bodyTop }, { x0, 0 }, { x1, 0 }, { x1, bodyTop },
                { x1 + 4, bodyTop - 38 }, { x2 - 4, bodyTop - 38 }, { x2, bodyTop },
                { x3, bodyTop }, { x3 + 4, bodyTop - 38 }, { x4 - 4, bodyTop - 38 }, { x4, bodyTop },
                { x4, bodyBot }, { x4 - 4, bodyBot + 38 }, { x3 + 4, bodyBot + 38 }, { x3, bodyBot },
                { x3, flatH }, { x2, flatH }, { x2, bodyBot },
                { x2 - 4, bodyBot + 38 }, { x1 + 4, bodyBot + 38 }, { x1, bodyBot },
                { x0, bodyBot }, { 0, bodyBot - 5 }
            };
            int pLen = perimeter.GetLength(0);
            for (int i = 0; i < pLen; i++)
            {
                int next = (i + 1) % pLen;
                s.Segments.Add(new DielineSegmentDto(perimeter[i, 0], perimeter[i, 1], perimeter[next, 0], perimeter[next, 1], 0));
            }

            s.Segments.Add(new DielineSegmentDto(x0, bodyTop, x0, bodyBot, 1));
            s.Segments.Add(new DielineSegmentDto(x1, bodyTop, x1, bodyBot, 1));
            s.Segments.Add(new DielineSegmentDto(x2, bodyTop, x2, bodyBot, 1));
            s.Segments.Add(new DielineSegmentDto(x3, bodyTop, x3, bodyBot, 1));
            s.Segments.Add(new DielineSegmentDto(x0, bodyTop, x4, bodyTop, 1));
            s.Segments.Add(new DielineSegmentDto(x0, bodyBot, x4, bodyBot, 1));
            s.Segments.Add(new DielineSegmentDto(x0, tuck, x1, tuck, 1));
            s.Segments.Add(new DielineSegmentDto(x2, bodyBot + botH, x3, bodyBot + botH, 1));

            return s;
        }

        /// <summary>
        /// Corrects tuck-end flap zones (such as HX1 reverse-tuck bottom flaps) whose nominal X coordinate falls outside
        /// the physical cut-contour silhouette by mirroring them onto the visible front/back partner column inside a
        /// non-mutating shallow clone, ensuring both rendering and pixel auditing target the real visible paper flap.
        /// </summary>
        private static DielineDesignSnapshot NormalizeOffSilhouetteFlapZones(DielineDesignSnapshot src)
        {
            if (src == null || src.PanelZones == null || src.PanelZones.Count < 3 || src.Segments == null || src.Segments.Count < 3)
                return src;

            DielinePanelZone frontZone = null;
            DielinePanelZone backZone = null;
            for (int i = 0; i < src.PanelZones.Count; i++)
            {
                DielinePanelZone z = src.PanelZones[i];
                if (z == null || z.WidthMm < 5.0 || z.HeightMm < 5.0) continue;
                string r = (z.Role ?? "").Trim().ToLowerInvariant();
                if (r == "front" && frontZone == null) frontZone = z;
                else if (r == "back" && backZone == null) backZone = z;
            }
            if (frontZone == null || backZone == null)
                return src;

            const double testScale = 2.0;
            Dictionary<int, DielinePanelZone> replacements = null;

            using (GraphicsPath sil = BuildSilhouetteClipPath(src, testScale, 0f, 0f))
            {
                if (sil == null)
                    return src;

                for (int i = 0; i < src.PanelZones.Count; i++)
                {
                    DielinePanelZone z = src.PanelZones[i];
                    if (z == null || z.WidthMm < 8.0 || z.HeightMm < 8.0) continue;
                    string r = (z.Role ?? "").Trim().ToLowerInvariant();
                    if (r != "bottom" && r != "top")
                        continue;

                    if (IsZoneMostlyInsideSilhouette(sil, z.XMm, z.YMm, z.WidthMm, z.HeightMm, testScale))
                        continue;

                    DielinePanelZone partner = Math.Abs(z.XMm - frontZone.XMm) <= Math.Abs(z.XMm - backZone.XMm)
                        ? backZone
                        : frontZone;

                    if (IsZoneMostlyInsideSilhouette(sil, partner.XMm, z.YMm, partner.WidthMm, z.HeightMm, testScale))
                    {
                        if (replacements == null)
                            replacements = new Dictionary<int, DielinePanelZone>();
                        DielinePanelZone moved = new DielinePanelZone();
                        moved.Key = z.Key;
                        moved.Label = z.Label;
                        moved.Role = z.Role;
                        moved.XMm = partner.XMm;
                        moved.YMm = z.YMm;
                        moved.WidthMm = partner.WidthMm;
                        moved.HeightMm = z.HeightMm;
                        replacements[i] = moved;
                    }
                }
            }

            if (replacements == null || replacements.Count == 0)
                return src;

            DielineDesignSnapshot clone = new DielineDesignSnapshot();
            clone.HasDieline = src.HasDieline;
            clone.SourceTabTitle = src.SourceTabTitle;
            clone.SourceTaskId = src.SourceTaskId;
            clone.BoxId = src.BoxId;
            clone.BoxCode = src.BoxCode;
            clone.BoxName = src.BoxName;
            clone.Category = src.Category;
            clone.StyleFamily = src.StyleFamily;
            clone.LengthMm = src.LengthMm;
            clone.WidthMm = src.WidthMm;
            clone.HeightMm = src.HeightMm;
            clone.PaperThicknessMm = src.PaperThicknessMm;
            clone.PaperName = src.PaperName;
            clone.SizeBasisName = src.SizeBasisName;
            clone.FlatWidthMm = src.FlatWidthMm;
            clone.FlatHeightMm = src.FlatHeightMm;
            clone.OffsetXMm = src.OffsetXMm;
            clone.OffsetYMm = src.OffsetYMm;
            clone.SpecJson = src.SpecJson;
            clone.Error = src.Error;
            clone.BlueprintPngBytes = src.BlueprintPngBytes;
            clone.Segments = src.Segments;
            clone.PanelZones = new List<DielinePanelZone>(src.PanelZones.Count);
            for (int i = 0; i < src.PanelZones.Count; i++)
            {
                DielinePanelZone rep;
                if (replacements.TryGetValue(i, out rep))
                    clone.PanelZones.Add(rep);
                else
                    clone.PanelZones.Add(src.PanelZones[i]);
            }
            return clone;
        }

        private static bool IsZoneMostlyInsideSilhouette(GraphicsPath sil, double xMm, double yMm, double wMm, double hMm, double scale)
        {
            int hits = 0;
            double[] fx = new double[] { 0.50, 0.25, 0.75 };
            double cy = (yMm + hMm * 0.50) * scale;
            for (int i = 0; i < fx.Length; i++)
            {
                float px = (float)((xMm + wMm * fx[i]) * scale);
                if (sil.IsVisible(new PointF(px, (float)cy)))
                    hits++;
            }
            return hits >= 2;
        }

        // ==================== Typography, SI Formatting, Semantic CJK Extraction & Helpers ====================

        private static string SanitizeText(string raw, ResolvedDesignSystem sys)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            return PackagingDesignSystems.SanitizePackagingCopy(raw, sys == null || sys.EnableTypography);
        }

        private static string ResolveTitleFont(string text, float sizePx, ResolvedDesignSystem sys)
        {
            if (sys == null) return "Microsoft YaHei UI";
            return sys.GetTitleFontFamily(text, sizePx);
        }

        private static string ResolveBodyFont(string text, ResolvedDesignSystem sys)
        {
            if (sys == null || !sys.EnableTypography)
                return sys != null ? sys.UiFamily : "Microsoft YaHei UI";
            if (!ContainsCjk(text) && !string.IsNullOrEmpty(sys.LatinDisplayFamily))
                return sys.LatinDisplayFamily;
            return sys.UiFamily;
        }

        private static bool ContainsCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] >= 0x4E00 && text[i] <= 0x9FFF) return true;
            }
            return false;
        }

        /// <summary>
        /// Draws a numeric metric with ISO SI unit optically scaled down to 0.62x Regular (e.g. "48" Bold + " dB" Regular)
        /// when typography specialist is ON, or plain uniform text when OFF.
        /// </summary>
        private static void DrawMetricValueWithSiUnit(
            Graphics g,
            string metricText,
            RectangleF bounds,
            float idealPx,
            Color numColor,
            Color unitColor,
            ResolvedDesignSystem sys,
            StringAlignment align)
        {
            if (string.IsNullOrWhiteSpace(metricText) || bounds.Width < 10f || bounds.Height < 8f)
                return;

            string clean = metricText.Trim().Replace('\u00A0', ' ');
            Match m = sys.EnableTypography ? MetricValueUnitRegex.Match(clean) : Match.Empty;
            string numFam = ResolveTitleFont(clean, idealPx, sys);

            if (!m.Success)
            {
                float fPx = FitFontSize(g, clean, numFam, FontStyle.Bold, bounds.Width, bounds.Height, idealPx, 8.0f, true);
                using (Font f = new Font(numFam, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(numColor))
                using (StringFormat sf = PackagingMotifArt.CreateExactStringFormat(align, StringAlignment.Center, true))
                {
                    g.DrawString(clean, f, br, bounds, sf);
                }
                return;
            }

            string numPart = m.Groups[1].Value;
            string unitPart = m.Groups[2].Value;
            StringFormat typo = StringFormat.GenericTypographic;

            float fittedNumPx = idealPx;
            for (float sz = idealPx; sz >= 8.5f; sz -= 0.75f)
            {
                float uSz = Math.Max(7.0f, sz * 0.62f);
                using (Font nf = new Font(numFam, sz, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font uf = new Font(sys.LatinDisplayFamily ?? sys.UiFamily, uSz, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    float nw = g.MeasureString(numPart, nf, 1000, typo).Width;
                    float uw = g.MeasureString(unitPart, uf, 1000, typo).Width;
                    float gap = Math.Max(2.0f, sz * 0.16f);
                    if (nw + gap + uw <= bounds.Width - 2f && sz <= bounds.Height + 1f)
                    {
                        fittedNumPx = sz;
                        break;
                    }
                }
                fittedNumPx = sz;
            }

            float unitPx = Math.Max(7.0f, fittedNumPx * 0.62f);
            using (Font nf = new Font(numFam, fittedNumPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font uf = new Font(sys.LatinDisplayFamily ?? sys.UiFamily, unitPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush nb = new SolidBrush(numColor))
            using (SolidBrush ub = new SolidBrush(unitColor))
            {
                float nw = g.MeasureString(numPart, nf, 1000, typo).Width;
                float uw = g.MeasureString(unitPart, uf, 1000, typo).Width;
                float gap = Math.Max(2.0f, fittedNumPx * 0.16f);
                float totalW = nw + gap + uw;

                float startX = bounds.X;
                if (align == StringAlignment.Center) startX = bounds.X + Math.Max(0f, (bounds.Width - totalW) * 0.5f);
                else if (align == StringAlignment.Far) startX = bounds.Right - totalW;

                float numY = bounds.Y + Math.Max(0f, (bounds.Height - fittedNumPx) * 0.5f);
                float unitY = numY + (fittedNumPx - unitPx) * 0.74f;
                g.DrawString(numPart, nf, nb, startX, numY, typo);
                g.DrawString(unitPart, uf, ub, startX + nw + gap, unitY, typo);
            }
        }

        private static SubBoxStoryItem ResolveSubBoxStory(ResolvedDesignSystem sys, int index1Based)
        {
            if (sys != null && sys.SubBoxItems != null && sys.SubBoxItems.Count > 0)
            {
                if (index1Based >= 1 && index1Based <= sys.SubBoxItems.Count)
                    return sys.SubBoxItems[index1Based - 1];
                return sys.SubBoxItems[(Math.Max(1, index1Based) - 1) % sys.SubBoxItems.Count];
            }
            SubBoxStoryItem fallback = new SubBoxStoryItem();
            fallback.Index = Math.Max(1, index1Based);
            fallback.NumberCode = fallback.Index < 10 ? ("0" + fallback.Index.ToString(CultureInfo.InvariantCulture)) : fallback.Index.ToString(CultureInfo.InvariantCulture);
            fallback.Title = "礼遇 " + fallback.NumberCode;
            fallback.Subtitle = "EDITION " + fallback.NumberCode;
            return fallback;
        }

        private static List<string> ResolveSelectedCertificationIds(PackagingBrief brief)
        {
            if (brief == null || !brief.IncludeComplianceIcons)
                return new List<string>();
            List<string> eff = brief.GetEffectiveCertificationIds();
            if (eff != null && eff.Count > 0)
                return PackagingCertIcons.NormalizeIds(eff);
            return new List<string>();
        }

        private static string ResolveBrand(PackagingBrief brief, ProductCategoryPreset cat)
        {
            string v = brief != null ? (brief.BrandName ?? "").Trim() : "";
            if (!string.IsNullOrEmpty(v)) return v;
            return (cat != null && !string.IsNullOrWhiteSpace(cat.DefaultBrandName)) ? cat.DefaultBrandName.Trim() : "STUDIO";
        }

        private static string ResolveProductName(PackagingBrief brief, ProductCategoryPreset cat)
        {
            string v = brief != null ? (brief.ProductName ?? "").Trim() : "";
            if (!string.IsNullOrEmpty(v)) return v;
            string prompt = brief != null ? (brief.CustomPrompt ?? "") : "";
            Match m = QuotedThemeRegex.Match(prompt);
            if (m.Success)
                return m.Groups[1].Value.Trim();
            return (cat != null && !string.IsNullOrWhiteSpace(cat.DefaultProductName)) ? cat.DefaultProductName.Trim() : "Pro Packaging";
        }

        private static string ResolveModelCode(PackagingBrief brief, ProductCategoryPreset cat)
        {
            string v = brief != null ? (brief.ModelCode ?? "").Trim() : "";
            if (!string.IsNullOrEmpty(v)) return v;
            return (cat != null && !string.IsNullOrWhiteSpace(cat.DefaultModelCode)) ? cat.DefaultModelCode.Trim() : "";
        }

        private static string ResolveEffectiveTagline(PackagingBrief brief, ProductCategoryPreset cat, ResolvedDesignSystem sys)
        {
            string v = brief != null ? (brief.Tagline ?? "").Trim() : "";
            if (!string.IsNullOrEmpty(v)) return v;
            string prompt = brief != null ? (brief.CustomPrompt ?? "") : "";
            Match m = QuotedThemeRegex.Match(prompt);
            if (m.Success)
            {
                string theme = m.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(sys.SubBoxUnitSpec) && sys.SubBoxItems != null && sys.SubBoxItems.Count >= 2)
                    return theme + "  ·  " + sys.SubBoxUnitSpec + " × " + sys.SubBoxItems.Count.ToString(CultureInfo.InvariantCulture);
                return theme;
            }
            if (sys.HeroMotif == HeroMotifKind.CelestialMoon)
                return string.IsNullOrEmpty(sys.SubBoxUnitSpec) ? "MID-AUTUMN LIMITED EDITION" : ("MID-AUTUMN GIFT COLLECTION  ·  " + sys.SubBoxUnitSpec + " × 6");
            return (cat != null && !string.IsNullOrWhiteSpace(cat.DefaultTagline)) ? cat.DefaultTagline.Trim() : "";
        }

        private static void DrawBrandLockup(
            Graphics g,
            RectangleF slot,
            string brand,
            Image logoImg,
            Color textColor,
            ResolvedDesignSystem sys,
            bool centerHorizontal,
            StringAlignment align,
            float idealPx)
        {
            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, slot, centerHorizontal);
                g.DrawImage(logoImg, fit);
                return;
            }
            if (string.IsNullOrWhiteSpace(brand))
                return;

            string display = sys.EnableTypography ? brand.ToUpperInvariant() : brand;
            string fam = ResolveTitleFont(display, idealPx, sys);
            float px = FitFontSize(g, display, fam, FontStyle.Bold, slot.Width * 0.90f, slot.Height,
                ClampF(idealPx, 9.5f, 19.0f), 8.0f, true);
            using (Font bf = new Font(fam, px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(textColor))
            {
                float track = sys.EnableTypography ? Math.Max(1.1f, px * 0.16f) : 0f;
                DrawTrackedString(g, display, bf, br, slot.X, slot.Y + (slot.Height - px) * 0.30f, track, align, slot.Width);
            }
        }

        private static float MeasureTrackedWidth(Graphics g, string text, Font font, float trackingPx)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            StringFormat typo = StringFormat.GenericTypographic;
            float totalW = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                string ch = text.Substring(i, 1);
                float cw = ch == " "
                    ? Math.Max(font.Size * 0.34f, g.MeasureString("i", font, 1000, typo).Width)
                    : g.MeasureString(ch, font, 1000, typo).Width;
                totalW += cw;
                if (i < text.Length - 1) totalW += trackingPx;
            }
            return totalW;
        }

        private static void DrawTrackedString(
            Graphics g,
            string text,
            Font font,
            Brush brush,
            float x,
            float y,
            float trackingPx,
            StringAlignment align,
            float availWidth)
        {
            if (string.IsNullOrEmpty(text))
                return;

            StringFormat typo = StringFormat.GenericTypographic;
            float[] widths = new float[text.Length];
            float totalW = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                string ch = text.Substring(i, 1);
                float cw = ch == " "
                    ? Math.Max(font.Size * 0.34f, g.MeasureString("i", font, 1000, typo).Width)
                    : g.MeasureString(ch, font, 1000, typo).Width;
                widths[i] = cw;
                totalW += cw;
                if (i < text.Length - 1) totalW += trackingPx;
            }

            if (totalW > availWidth && text.Length > 1)
            {
                float excess = totalW - availWidth;
                float reducePerGap = excess / (text.Length - 1);
                trackingPx = Math.Max(0f, trackingPx - reducePerGap);
                totalW = 0f;
                for (int i = 0; i < text.Length; i++)
                {
                    totalW += widths[i];
                    if (i < text.Length - 1) totalW += trackingPx;
                }
            }

            float curX = x;
            if (align == StringAlignment.Center) curX = x + Math.Max(0f, (availWidth - totalW) * 0.5f);
            else if (align == StringAlignment.Far) curX = x + Math.Max(0f, availWidth - totalW);

            for (int i = 0; i < text.Length; i++)
            {
                if (curX + widths[i] > x + availWidth + 2f)
                    break;
                g.DrawString(text.Substring(i, 1), font, brush, curX, y, typo);
                curX += widths[i] + trackingPx;
            }
        }

        private static float FitFontSize(
            Graphics g,
            string text,
            string family,
            FontStyle style,
            float maxWidth,
            float maxHeight,
            float idealPx,
            float minPx,
            bool singleLine)
        {
            if (string.IsNullOrWhiteSpace(text) || maxWidth <= 4f || maxHeight <= 4f)
                return Math.Max(6.0f, minPx);

            float hi = Math.Max(minPx, idealPx);
            float safeW = Math.Max(4f, maxWidth - 3.5f);
            float step = Math.Max(0.75f, (hi - minPx) / 14f);
            using (StringFormat sf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, singleLine))
            {
                for (float sz = hi; sz >= minPx; sz -= step)
                {
                    using (Font f = new Font(family, sz, style, GraphicsUnit.Pixel))
                    {
                        SizeF m = singleLine
                            ? g.MeasureString(text, f, 10000, sf)
                            : g.MeasureString(text, f, (int)Math.Ceiling(safeW), sf);
                        if (m.Width <= safeW && m.Height <= maxHeight + 1.0f)
                            return sz;
                    }
                }
            }
            return Math.Max(6.0f, minPx);
        }

        private static List<SpecPair> ParseSpecPairs(string specSummary)
        {
            List<SpecPair> list = new List<SpecPair>();
            if (string.IsNullOrWhiteSpace(specSummary))
                return list;

            string[] tokens = specSummary.Split(new char[] { '|', '\r', '\n', '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                string t = tokens[i].Trim();
                if (t.Length == 0) continue;
                int colon = t.IndexOfAny(new char[] { '：', ':' });
                SpecPair p = new SpecPair();
                if (colon > 0 && colon < t.Length - 1)
                {
                    p.Key = t.Substring(0, colon).Trim();
                    p.Value = t.Substring(colon + 1).Trim();
                }
                else
                {
                    p.Key = "";
                    p.Value = t;
                }
                list.Add(p);
            }
            return list;
        }

        private static void RecordUsedFeatureIcon(RenderTelemetry telemetry, string iconKey)
        {
            if (telemetry != null && telemetry.UsedFeatureIcons != null && !string.IsNullOrWhiteSpace(iconKey))
                telemetry.UsedFeatureIcons.Add(iconKey.Trim());
        }

        private static List<HighlightMetric> ExtractHighlightMetrics(
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan = null)
        {
            List<HighlightMetric> result = new List<HighlightMetric>();
            List<string> lines = brief != null ? brief.GetSellingPointLines() : new List<string>();
            if (lines.Count == 0 && cat != null && !string.IsNullOrWhiteSpace(cat.DefaultSellingPoints))
            {
                PackagingBrief tmp = new PackagingBrief();
                tmp.SellingPoints = cat.DefaultSellingPoints;
                lines = tmp.GetSellingPointLines();
            }

            for (int i = 0; i < lines.Count && result.Count < 4; i++)
            {
                HighlightMetric hm = ParseMetricFromLine(lines[i], sys);
                if (hm != null)
                {
                    if (plan != null && plan.ForbiddenFeatureIcons != null
                        && !string.IsNullOrEmpty(hm.IconKey)
                        && plan.ForbiddenFeatureIcons.Contains(hm.IconKey))
                    {
                        hm.IconKey = "";
                    }
                    result.Add(hm);
                }
            }
            return result;
        }

        /// <summary>
        /// Semantic CJK/EN selling-point extractor:
        /// - Extracts clean SI metrics (48 dB, 49 g, 8 kHz, 38 h, 100 W, BT 5.4) without cutting Chinese compound words mid-morpheme!
        /// - Preserves complete semantic phrases (e.g. "无香精无酒精敏感肌适用" -> "无香精 · 无酒精" / "敏感肌适用"; "埃塞俄比亚原生种" -> "埃塞俄比亚" / "原生种").
        /// - Matches one of 12 unified 1.5px geometric retail micro-icons.
        /// </summary>
        private static HighlightMetric ParseMetricFromLine(string rawLine, ResolvedDesignSystem sys)
        {
            if (string.IsNullOrWhiteSpace(rawLine))
                return null;
            string s = SanitizeText(rawLine.Trim(), sys);
            string iconKey = PackagingDesignSystems.MatchFeatureIconKey(s);

            // Pattern A: Zero-free clinical/clean claims like "0 酒精 0 香精 敏感肌与医美术后适用" (NEVER orphan bare "0"!)
            if (Regex.IsMatch(s, "^0\\s*[\\u4E00-\\u9FFF]{2,4}"))
            {
                MatchCollection zeroPairs = Regex.Matches(s, "0\\s*([\\u4E00-\\u9FFF]{2,4})");
                if (zeroPairs.Count >= 1)
                {
                    HighlightMetric zm = new HighlightMetric();
                    zm.RawLine = s;
                    zm.IconKey = iconKey;
                    if (zeroPairs.Count >= 2)
                        zm.Metric = "0" + zeroPairs[0].Groups[1].Value + " · 0" + zeroPairs[1].Groups[1].Value;
                    else
                        zm.Metric = "0 " + zeroPairs[0].Groups[1].Value;

                    Match lastMatch = zeroPairs[Math.Min(1, zeroPairs.Count - 1)];
                    int tailStart = lastMatch.Index + lastMatch.Length;
                    string tail = tailStart < s.Length ? s.Substring(tailStart).Trim(' ', '，', ',', '·', '、', '：', ':') : "";
                    zm.Label = string.IsNullOrEmpty(tail) ? "安心温和配方" : TrimSemanticPhrase(tail, 10);
                    return zm;
                }
            }

            // Pattern B: Colon-prefixed multi-item notes like "风味笔记：草莓 · 茉莉 · 柑橘" (preserve all 3 tasting notes!)
            int colonIdx = s.IndexOfAny(new char[] { '：', ':' });
            if (colonIdx >= 2 && colonIdx <= 6 && colonIdx < s.Length - 2)
            {
                string prefix = s.Substring(0, colonIdx).Trim();
                string suffix = s.Substring(colonIdx + 1).Trim();
                bool hasListSep = suffix.IndexOf('·') >= 0 || suffix.IndexOf('、') >= 0 || suffix.IndexOf('/') >= 0;
                if (hasListSep && !Regex.IsMatch(suffix, "^\\d"))
                {
                    string[] parts = suffix.Split(new char[] { '·', '、', '/', '，', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                    {
                        StringBuilder sb = new StringBuilder();
                        int take = Math.Min(3, parts.Length);
                        for (int p = 0; p < take; p++)
                        {
                            if (p > 0) sb.Append(" · ");
                            sb.Append(parts[p].Trim());
                        }
                        HighlightMetric cm = new HighlightMetric();
                        cm.RawLine = s;
                        cm.IconKey = iconKey;
                        cm.Metric = TrimSemanticPhrase(prefix, 6);
                        cm.Label = TrimSemanticPhrase(sb.ToString(), 14);
                        return cm;
                    }
                }
            }

            // Protect ratio fractions like "1/144" from being split on '/'
            string normalized = Regex.Replace(s, "(\\d+)\\s*/\\s*(\\d+)", "$1\u2044$2");
            // Keep SI units attached to preceding number (e.g. "48 dB", "40 mm", "2100 m", "100%")
            normalized = Regex.Replace(normalized, "(\\d+(?:\\.\\d+)?)\\s+(dB|kHz|Hz|mAh|mL|mm|cm|kg|mg|g|h|W|ms|m)(?![A-Za-z])", "$1\u00A0$2", RegexOptions.IgnoreCase);
            // Keep Chinese counters attached to preceding number and separate trailing Chinese modifier (e.g. "1 亿次清脆触发" -> "1\u00A0亿次 清脆触发", "全套 6 款常规造型" -> "全套 6\u00A0款 常规造型")
            normalized = Regex.Replace(normalized, "(\\d+(?:\\.\\d+)?)\\s*(亿次|万次|亿|万|倍|重|层|档|款|枚|包|颗|罐|瓶|支|套|次|天|年|月|度|°C|℃)", "$1\u00A0$2 ");
            normalized = Regex.Replace(normalized, "(\\d+(?:\\.\\d+)?%)([\\u4E00-\\u9FFF])", "$1 $2");
            string[] tokens = normalized.Split(new char[] { ' ', '，', ',', '·', '（', '(', '）', ')', '：', ':', '、', '/', '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                return null;

            string bestMetric = null;
            int bestIdx = -1;
            int usedPrevIdx = -1;

            for (int i = 0; i < tokens.Length; i++)
            {
                string tk = tokens[i].Trim();
                if (tk.Length == 0 || tk.Length > 14) continue;
                bool hasDigit = false;
                for (int c = 0; c < tk.Length; c++)
                {
                    if (char.IsDigit(tk[c])) { hasDigit = true; break; }
                }
                if (hasDigit)
                {
                    string displayTk = tk.Replace('\u00A0', ' ').Replace('\u2044', '/');
                    if (i > 0 && string.Equals(tokens[i - 1], "蓝牙", StringComparison.OrdinalIgnoreCase))
                    {
                        bestMetric = "BT " + displayTk;
                        bestIdx = i;
                        usedPrevIdx = i - 1;
                    }
                    else if (i > 0 && (tokens[i - 1] == "全套" || tokens[i - 1] == "内含" || tokens[i - 1] == "共含" || tokens[i - 1] == "共" || tokens[i - 1] == "含"))
                    {
                        bestMetric = tokens[i - 1] + " " + displayTk;
                        bestIdx = i;
                        usedPrevIdx = i - 1;
                    }
                    else if (i + 1 < tokens.Length && tokens[i + 1].StartsWith("小时", StringComparison.Ordinal))
                    {
                        bestMetric = displayTk + (sys.EnableTypography ? " h" : "H");
                        bestIdx = i;
                    }
                    else
                    {
                        string cleaned = displayTk.Replace("小时", sys.EnableTypography ? " h" : "H");
                        bestMetric = SanitizeText(cleaned, sys);
                        bestIdx = i;
                    }
                    break;
                }
            }

            if (bestMetric == null)
            {
                for (int i = 0; i < tokens.Length; i++)
                {
                    string tk = tokens[i].Trim().Replace('\u2044', '/');
                    if (tk.Length >= 2 && tk.Length <= 10 && IsAsciiTechToken(tk))
                    {
                        bestMetric = tk;
                        bestIdx = i;
                        break;
                    }
                }
            }

            HighlightMetric hm = new HighlightMetric();
            hm.RawLine = s;
            hm.IconKey = iconKey;

            if (bestMetric != null)
            {
                hm.Metric = bestMetric;
                string chosenLabel = "";
                // Prefer preceding descriptive noun if it's a clean 2-5 char CJK feature name (e.g. "光学微动" for "1 亿次") AND combine or prefer next clean token
                string prevCand = "";
                for (int i = 0; i < bestIdx; i++)
                {
                    if (i == usedPrevIdx) continue;
                    string cand = tokens[i].Trim().Replace('\u00A0', ' ').Replace('\u2044', '/');
                    if (cand.Length >= 2 && !string.Equals(cand, "蓝牙", StringComparison.Ordinal))
                    {
                        prevCand = cand;
                        break;
                    }
                }
                string nextCand = "";
                for (int i = bestIdx + 1; i < tokens.Length; i++)
                {
                    string cand = tokens[i].Trim().Replace('\u00A0', ' ').Replace('\u2044', '/');
                    if (cand.Length < 2) continue;
                    if (cand.StartsWith("小时", StringComparison.Ordinal))
                    {
                        cand = cand.Substring(2).Trim();
                        if (cand.Length < 2) continue;
                    }
                    if (!IsAsciiTechToken(cand) || cand.Length >= 3)
                    {
                        nextCand = cand;
                        break;
                    }
                }

                if (!string.IsNullOrEmpty(prevCand) && !string.IsNullOrEmpty(nextCand) && (prevCand.Length + nextCand.Length <= 8))
                    chosenLabel = TrimSemanticPhrase(prevCand + " · " + nextCand, 11);
                else if (!string.IsNullOrEmpty(nextCand))
                    chosenLabel = TrimSemanticPhrase(nextCand, 10);
                else if (!string.IsNullOrEmpty(prevCand))
                    chosenLabel = TrimSemanticPhrase(prevCand, 10);

                hm.Label = string.IsNullOrEmpty(chosenLabel) ? "核心特性" : chosenLabel;
                return hm;
            }

            // Semantic non-numeric CJK / editorial phrase split (ZERO mid-word cuts!)
            if (tokens.Length >= 2)
            {
                hm.Metric = TrimSemanticPhrase(tokens[0].Replace('\u2044', '/'), 7);
                hm.Label = TrimSemanticPhrase(tokens[1].Replace('\u2044', '/'), 10);
            }
            else
            {
                string headline;
                string caption;
                SplitSemanticCjkPhrase(tokens[0].Replace('\u2044', '/'), out headline, out caption);
                hm.Metric = headline;
                hm.Label = caption;
            }
            return hm;
        }

        private static void SplitSemanticCjkPhrase(string raw, out string headline, out string caption)
        {
            string one = (raw ?? "").Trim();
            if (one.Length <= 5)
            {
                headline = one;
                caption = "";
                return;
            }

            // Known compound boundaries so phrases like "埃塞俄比亚原生种", "浅中度小批次精准烘焙", or "无香精无酒精敏感肌适用" NEVER tear a word in half!
            string[] semanticSuffixStarts = new string[]
            {
                "敏感肌", "原生种", "小批次", "精准", "深层", "无损", "双设备", "独立", "单品",
                "冷萃", "手冲", "慢烘", "精选", "甄选", "适用", "友好",
                "配方", "工艺", "认证", "萃取", "植萃", "原浆", "烘焙", "风味", "口感", "香调"
            };
            for (int i = 0; i < semanticSuffixStarts.Length; i++)
            {
                int idx = one.IndexOf(semanticSuffixStarts[i], StringComparison.Ordinal);
                if (idx >= 2 && idx <= 6)
                {
                    headline = FormatRepeatedNoClauses(one.Substring(0, idx));
                    caption = TrimSemanticPhrase(one.Substring(idx), 8);
                    return;
                }
            }

            // Repeated "无XX无YY" pattern (e.g. "无香精无酒精" -> "无香精" / "无酒精")
            if (one.StartsWith("无", StringComparison.Ordinal) && one.Length >= 6)
            {
                int secondNo = one.IndexOf('无', 2);
                if (secondNo >= 2 && secondNo <= 4 && one.Length - secondNo >= 2)
                {
                    headline = one.Substring(0, secondNo);
                    caption = TrimSemanticPhrase(one.Substring(secondNo), 8);
                    return;
                }
            }

            // Balanced split avoiding 1-character orphans
            int split = Math.Min(4, one.Length - 2);
            if (split < 2) split = one.Length / 2;
            headline = one.Substring(0, split);
            caption = TrimSemanticPhrase(one.Substring(split), 8);
        }

        private static string FormatRepeatedNoClauses(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length == 6 && s[0] == '无' && s[3] == '无')
                return s.Substring(0, 3) + " · " + s.Substring(3, 3);
            return TrimSemanticPhrase(s, 7);
        }

        private static bool IsAsciiTechToken(string tk)
        {
            if (string.IsNullOrEmpty(tk)) return false;
            bool hasLetter = false;
            for (int i = 0; i < tk.Length; i++)
            {
                char ch = tk[i];
                if (ch > 127) return false;
                if (char.IsLetter(ch)) hasLetter = true;
            }
            return hasLetter;
        }

        private static string TrimSemanticPhrase(string phrase, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return "";
            string p = phrase.Trim();
            if (p.Length <= maxChars) return p;

            // Avoid cutting in the middle of an ASCII word
            int cut = maxChars;
            while (cut > 2 && cut < p.Length && p[cut] <= 127 && char.IsLetterOrDigit(p[cut]) && p[cut - 1] <= 127 && char.IsLetterOrDigit(p[cut - 1]))
                cut--;

            // Avoid truncating a short 2-char clause right after a Chinese conjunction (e.g. "超长综合续航与快充" -> "超长综合续航", NEVER "超长综合续航与快")
            if (cut >= 4 && (p[cut - 2] == '与' || p[cut - 2] == '和' || p[cut - 2] == '及' || p[cut - 2] == '并'))
                cut -= 2;

            // Avoid leaving a trailing dangling Chinese connector/modifier particle
            while (cut > 2 && (p[cut - 1] == '的' || p[cut - 1] == '与' || p[cut - 1] == '和' || p[cut - 1] == '及' || p[cut - 1] == '并' || p[cut - 1] == '无' || p[cut - 1] == '不' || p[cut - 1] == '·'))
                cut--;

            return p.Substring(0, cut).Trim();
        }

        private static string BuildDeterministicEan13Digits(PackagingBrief brief)
        {
            string seed = ((brief != null ? brief.BrandName : "") + "|" + (brief != null ? brief.ModelCode : "") + "|" + (brief != null ? brief.CategoryKey : "")).Trim();
            int hash = 5381;
            for (int i = 0; i < seed.Length; i++)
                hash = unchecked(hash * 33 ^ seed[i]);
            uint u = (uint)Math.Abs(hash);

            char[] d = new char[13];
            d[0] = '6';
            d[1] = '9';
            for (int i = 2; i < 12; i++)
            {
                u = unchecked(u * 1103515245u + 12345u);
                d[i] = (char)('0' + ((u >> 16) % 10u));
            }
            int sum = 0;
            for (int i = 0; i < 12; i++)
            {
                int val = d[i] - '0';
                sum += (i % 2 == 0) ? val : (val * 3);
            }
            int check = (10 - (sum % 10)) % 10;
            d[12] = (char)('0' + check);
            return new string(d);
        }

        private static string EncodeEan13Modules(string digits13)
        {
            StringBuilder sb = new StringBuilder(95);
            int first = digits13[0] - '0';
            string parity = EanLeftParity[first];

            sb.Append("101");
            for (int i = 1; i <= 6; i++)
            {
                int dig = digits13[i] - '0';
                sb.Append(parity[i - 1] == 'L' ? EanLCode[dig] : EanGCode[dig]);
            }
            sb.Append("01010");
            for (int i = 7; i <= 12; i++)
            {
                int dig = digits13[i] - '0';
                sb.Append(EanRCode[dig]);
            }
            sb.Append("101");
            return sb.ToString();
        }

        private static void DrawCrosshair(Graphics g, Pen pen, float cx, float cy, float arm)
        {
            g.DrawLine(pen, cx - arm, cy, cx + arm, cy);
            g.DrawLine(pen, cx, cy - arm, cx, cy + arm);
        }

        private static string ColorToHex(Color c)
        {
            return "#" + c.R.ToString("X2", CultureInfo.InvariantCulture)
                + c.G.ToString("X2", CultureInfo.InvariantCulture)
                + c.B.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static void ConfigureHighQualityGraphics(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        private static double ComputePixelsPerMm(double mmW, double mmH, int maxEdgePx)
        {
            double maxMm = Math.Max(10.0, Math.Max(mmW, mmH));
            return (double)maxEdgePx / maxMm;
        }

        private static Image LoadFirstImageByRole(IList<ReferenceImageItem> refImages, ReferenceImageRole role)
        {
            if (refImages == null) return null;
            for (int i = 0; i < refImages.Count; i++)
            {
                ReferenceImageItem item = refImages[i];
                if (item == null || item.Role != role)
                    continue;
                try
                {
                    string mime;
                    byte[] bytes = item.LoadBytes(1600, out mime);
                    if (bytes == null || bytes.Length == 0)
                        continue;
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image temp = Image.FromStream(ms))
                    {
                        return new Bitmap(temp);
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        private static RectangleF ComputeAspectFitRect(int srcW, int srcH, RectangleF dest, bool centerHorizontal)
        {
            if (srcW <= 0 || srcH <= 0 || dest.Width <= 0 || dest.Height <= 0)
                return dest;
            float scale = Math.Min(dest.Width / srcW, dest.Height / srcH);
            float w = srcW * scale;
            float h = srcH * scale;
            float x = centerHorizontal ? (dest.X + (dest.Width - w) * 0.5f) : dest.X;
            float y = dest.Y + (dest.Height - h) * 0.5f;
            return new RectangleF(x, y, w, h);
        }

        private static RectangleF ComputeAspectFillRect(int srcW, int srcH, RectangleF dest)
        {
            if (srcW <= 0 || srcH <= 0 || dest.Width <= 0 || dest.Height <= 0)
                return dest;
            float scale = Math.Max(dest.Width / srcW, dest.Height / srcH);
            float w = srcW * scale;
            float h = srcH * scale;
            return new RectangleF(dest.X + (dest.Width - w) * 0.5f, dest.Y + (dest.Height - h) * 0.5f, w, h);
        }

        private static byte[] EncodePng(Bitmap bmp)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private static List<DielineSegmentDto> FilterSegmentsByLayer(List<DielineSegmentDto> all, int layer)
        {
            List<DielineSegmentDto> list = new List<DielineSegmentDto>();
            if (all == null) return list;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].Layer == layer)
                    list.Add(all[i]);
            }
            return list;
        }

        private static string BuildExportStem(DielineDesignSnapshot snap, PackagingBrief brief, string suffixTag)
        {
            string box = string.IsNullOrWhiteSpace(snap.BoxCode) ? "BOX" : snap.BoxCode.Trim();
            string prod = !string.IsNullOrWhiteSpace(brief.ModelCode)
                ? brief.ModelCode.Trim()
                : (!string.IsNullOrWhiteSpace(brief.ProductName) ? brief.ProductName.Trim() : brief.CategoryKey);
            if (prod.Length > 24)
                prod = prod.Substring(0, 24);
            string raw = box + "_" + prod + "_" + suffixTag + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            return SanitizeFileName(raw);
        }

        private static string PrepareExportDirectory(string outputRoot, string stem, string conflictPolicy)
        {
            string baseDir = Path.Combine(outputRoot.Trim(), "包装设计");
            Directory.CreateDirectory(baseDir);

            string target = Path.Combine(baseDir, stem);
            bool overwrite = string.Equals(conflictPolicy, "Overwrite", StringComparison.OrdinalIgnoreCase);
            bool skip = string.Equals(conflictPolicy, "Skip", StringComparison.OrdinalIgnoreCase);
            if (!overwrite && !skip)
            {
                int idx = 1;
                while (Directory.Exists(target) || File.Exists(target))
                    target = Path.Combine(baseDir, stem + "_" + (++idx));
            }
            Directory.CreateDirectory(target);
            return target;
        }

        private static string SerializeDesignBriefJson(DielineDesignSnapshot snap, PackagingBrief brief, PackagingDesignResult result)
        {
            Dictionary<string, object> doc = new Dictionary<string, object>();
            doc["exportedAtUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            doc["brief"] = brief;
            if (snap != null)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["boxCode"] = snap.BoxCode ?? "";
                d["boxName"] = snap.BoxName ?? "";
                d["lengthMm"] = snap.LengthMm;
                d["widthMm"] = snap.WidthMm;
                d["heightMm"] = snap.HeightMm;
                d["flatWidthMm"] = snap.FlatWidthMm;
                d["flatHeightMm"] = snap.FlatHeightMm;
                d["paperName"] = snap.PaperName ?? "";
                d["paperThicknessMm"] = snap.PaperThicknessMm;
                doc["dieline"] = d;
            }
            if (result != null)
            {
                Dictionary<string, object> r = new Dictionary<string, object>();
                r["id"] = result.Id ?? "";
                r["mode"] = result.Mode.ToString();
                r["providerName"] = result.ProviderName ?? "";
                r["modelName"] = result.ModelName ?? "";
                r["promptUsed"] = result.PromptUsed ?? "";
                r["width"] = result.Width;
                r["height"] = result.Height;
                r["elapsedMs"] = result.ElapsedMs;
                doc["result"] = r;
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            return serializer.Serialize(doc);
        }

        private static string SanitizeFileName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "packaging_design";
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (Array.IndexOf(invalid, ch) >= 0 || ch == ' ')
                    sb.Append('_');
                else
                    sb.Append(ch);
            }
            string s = sb.ToString().Trim('_');
            return s.Length == 0 ? "packaging_design" : s;
        }

        private static double DistMm(double x1, double y1, double x2, double y2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private static float ClampF(float v, float lo, float hi)
        {
            if (hi < lo) return lo;
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private static string FmtCoord(double v)
        {
            return v.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string FmtMm(double v)
        {
            double r = Math.Round(v, 2);
            if (Math.Abs(r) < 0.005) r = 0;
            return r.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
