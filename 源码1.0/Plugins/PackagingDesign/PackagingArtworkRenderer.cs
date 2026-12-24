using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;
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

        public FlatArtworkRenderResult()
        {
            PreviewPngBytes = new byte[0];
            CleanArtworkPngBytes = new byte[0];
            PixelWidth = 0;
            PixelHeight = 0;
            CanvasMmWidth = 0;
            CanvasMmHeight = 0;
            MarginMm = 0;
        }
    }

    public sealed class PackagingExportResult
    {
        public string OutputDirectory { get; set; }
        public string PreviewPngPath { get; set; }
        public string CleanPngPath { get; set; }
        public string SvgPath { get; set; }
        public string BriefJsonPath { get; set; }
        public List<string> WrittenFiles { get; set; }
        public string Summary { get; set; }

        public PackagingExportResult()
        {
            OutputDirectory = "";
            PreviewPngPath = "";
            CleanPngPath = "";
            SvgPath = "";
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

        private sealed class ResolvedPalette
        {
            public Color Primary;
            public Color Secondary;
            public Color SurfaceElevated;
            public Color Accent;
            public Color AccentSoft;
            public Color TextPrimary;
            public Color TextSecondary;
            public Color TextMuted;
            public Color OnAccent;
            public Color Hairline;
            public Color CardSurface;
            public Color CardBorder;
            public Color ComplianceInk;
            public bool IsDark;
        }

        private sealed class ResolvedFonts
        {
            public string DisplayFamily;
            public string UiFamily;
            public string MonoFamily;
        }

        private sealed class SpecPair
        {
            public string Key;
            public string Value;
        }

        private sealed class HighlightMetric
        {
            public string Metric;
            public string Label;
        }

        private sealed class CertIconSlot
        {
            public string IconId;
            public double X;
            public double Y;
            public double W;
            public double H;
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
            VisualStylePreset style = PackagingPresets.GetVisualStyle(b.StyleKey);
            ProductCategoryPreset cat = PackagingPresets.GetCategory(b.CategoryKey);
            string archetype = ResolveLayoutArchetype(b, style);
            ResolvedPalette pal = ResolvePalette(b, style, archetype);
            ResolvedFonts fonts = ResolveFontNames();

            double flatW = Math.Max(40.0, snap.FlatWidthMm);
            double flatH = Math.Max(40.0, snap.FlatHeightMm);
            int safeMaxEdge = Math.Max(640, Math.Min(3600, maxEdgePx));

            double pxPerMm = ComputePixelsPerMm(flatW, flatH, safeMaxEdge);
            int cleanW = Math.Max(320, (int)Math.Round(flatW * pxPerMm));
            int cleanH = Math.Max(320, (int)Math.Round(flatH * pxPerMm));

            Image productImg = LoadFirstImageByRole(refImages, ReferenceImageRole.ProductPhoto);
            Image logoImg = LoadFirstImageByRole(refImages, ReferenceImageRole.BrandLogo);

            try
            {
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

                            PaintSheetSubstrate(g, cleanW, cleanH, archetype, style, pal, pxPerMm);
                            PaintPanelContents(g, snap, b, cat, style, archetype, pal, fonts, productImg, logoImg, pxPerMm);

                            g.Restore(st);
                        }
                    }
                    cleanBytes = EncodePng(cleanBmp);
                }

                return ComposeFinalRenderResult(snap, b, archetype, cleanBytes, includeDielineOverlay, safeMaxEdge);
            }
            finally
            {
                if (productImg != null) productImg.Dispose();
                if (logoImg != null) logoImg.Dispose();
            }
        }

        public static FlatArtworkRenderResult CompositeAiArtworkOnDieline(
            DielineDesignSnapshot dieline,
            byte[] aiArtworkBytes,
            bool includeDielineOverlay = true,
            int maxEdgePx = 2200)
        {
            if (aiArtworkBytes == null || aiArtworkBytes.Length == 0)
                throw new ArgumentException("AI 包装设计稿图像数据不能为空。", "aiArtworkBytes");

            DielineDesignSnapshot snap = EnsureEffectiveSnapshot(dieline);
            double flatW = Math.Max(40.0, snap.FlatWidthMm);
            double flatH = Math.Max(40.0, snap.FlatHeightMm);
            int safeMaxEdge = Math.Max(640, Math.Min(3600, maxEdgePx));
            double pxPerMm = ComputePixelsPerMm(flatW, flatH, safeMaxEdge);
            int cleanW = Math.Max(320, (int)Math.Round(flatW * pxPerMm));
            int cleanH = Math.Max(320, (int)Math.Round(flatH * pxPerMm));

            byte[] cleanBytes;
            using (MemoryStream ms = new MemoryStream(aiArtworkBytes))
            using (Image srcImg = Image.FromStream(ms))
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

                        RectangleF destRect = ComputeAspectFillRect(srcImg.Width, srcImg.Height, new RectangleF(0, 0, cleanW, cleanH));
                        g.DrawImage(srcImg, destRect);

                        g.Restore(st);
                    }
                }
                cleanBytes = EncodePng(cleanBmp);
            }

            return ComposeFinalRenderResult(snap, null, "", cleanBytes, includeDielineOverlay, safeMaxEdge);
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

            if (cleanArtworkPngBytes != null && cleanArtworkPngBytes.Length > 0)
            {
                string b64 = Convert.ToBase64String(cleanArtworkPngBytes);
                sb.AppendLine("  <g id=\"Artwork\" inkscape:groupmode=\"layer\" inkscape:label=\"Artwork\">");
                sb.AppendLine("    <image x=\"0\" y=\"0\" width=\"" + FmtCoord(flatW) + "\" height=\"" + FmtCoord(flatH)
                    + "\" preserveAspectRatio=\"none\" href=\"data:image/png;base64," + b64
                    + "\" xlink:href=\"data:image/png;base64," + b64 + "\" />");
                sb.AppendLine("  </g>");
            }

            // Emit genuine scalable 1:1 mm vector certification symbols layer aligned with Back panel footer
            if (brief != null)
            {
                List<string> certIds = ResolveSelectedCertificationIds(brief);
                DielinePanelZone backZone = FindBackPanelZone(snap);
                if (certIds.Count > 0 && backZone != null && backZone.WidthMm >= 18.0 && backZone.HeightMm >= 18.0)
                {
                    VisualStylePreset style = PackagingPresets.GetVisualStyle(brief.StyleKey);
                    string archetype = ResolveLayoutArchetype(brief, style);
                    ResolvedPalette pal = ResolvePalette(brief, style, archetype);
                    string hexInk = ColorToHex(pal.ComplianceInk);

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
                    sb.AppendLine("    <line x1=\"" + FmtCoord(s.X1) + "\" y1=\"" + FmtCoord(s.Y1)
                        + "\" x2=\"" + FmtCoord(s.X2) + "\" y2=\"" + FmtCoord(s.Y2) + "\" />");
                }
                sb.AppendLine("  </g>");
            }

            sb.Append("</svg>");
            return sb.ToString();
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

            string svgContent = BuildCompositeSvg(snap, renderResult.CleanArtworkPngBytes, 4.0, b);
            string svgPath = Path.Combine(dir, stem + "_刀线合成.svg");
            if (!skip || !File.Exists(svgPath))
                File.WriteAllText(svgPath, svgContent, utf8NoBom);
            res.SvgPath = svgPath;
            res.WrittenFiles.Add(svgPath);

            string briefJsonPath = Path.Combine(dir, stem + "_设计简报.json");
            if (!skip || !File.Exists(briefJsonPath))
                File.WriteAllText(briefJsonPath, SerializeDesignBriefJson(snap, b, null), utf8NoBom);
            res.BriefJsonPath = briefJsonPath;
            res.WrittenFiles.Add(briefJsonPath);

            res.Summary = "已导出 " + res.WrittenFiles.Count + " 个包装设计文件（PNG + 1:1 mm SVG 矢量认证标识 + 设计简报）至 " + dir;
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

        // ==================== Print-Proof Compositing & Crisp Dieline Overlay ====================

        private static FlatArtworkRenderResult ComposeFinalRenderResult(
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            string archetype,
            byte[] cleanArtworkBytes,
            bool includeDielineOverlay,
            int maxEdgePx)
        {
            double flatW = Math.Max(40.0, snap.FlatWidthMm);
            double flatH = Math.Max(40.0, snap.FlatHeightMm);
            double marginMm = includeDielineOverlay ? Math.Max(10.0, Math.Min(20.0, Math.Max(flatW, flatH) * 0.042)) : 4.0;
            double footerMm = includeDielineOverlay ? Math.Max(11.0, Math.Min(17.0, flatH * 0.060)) : 0.0;

            double totalMmW = flatW + marginMm * 2.0;
            double totalMmH = flatH + marginMm * 2.0 + footerMm;
            double pxPerMm = ComputePixelsPerMm(totalMmW, totalMmH, maxEdgePx);

            int outW = Math.Max(360, (int)Math.Round(totalMmW * pxPerMm));
            int outH = Math.Max(360, (int)Math.Round(totalMmH * pxPerMm));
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
                    // Clean gallery-grade proof backdrop
                    g.Clear(Color.FromArgb(255, 245, 246, 248)); // plugin-lint: allow-canvas-color

                    float padSheet = Math.Max(4f, (float)(marginMm * 0.45 * pxPerMm));
                    RectangleF sheetRect = new RectangleF(
                        Math.Max(2f, offX - padSheet),
                        Math.Max(2f, offY - padSheet),
                        Math.Min(outW - 4f, artW + padSheet * 2f),
                        Math.Min(outH - 4f, artH + padSheet * 2f));

                    // Subtle crisp paper drop-shadow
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
                        DrawSubtlePanelZoneTags(g, snap.PanelZones, pxPerMm, offX, offY);
                        DrawTechnicalFooter(g, snap, brief, archetype, outW, outH, (float)(footerMm * pxPerMm), offX);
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

            float baseWidth = Math.Max(1.0f, Math.Min(2.1f, (float)(pxPerMm * 0.28)));

            Color cutColor = Color.FromArgb(235, 215, 43, 88);      // plugin-lint: allow-canvas-color
            Color creaseColor = Color.FromArgb(205, 20, 106, 199); // plugin-lint: allow-canvas-color
            Color perfColor = Color.FromArgb(215, 0, 132, 103);    // plugin-lint: allow-canvas-color
            Color glueColor = Color.FromArgb(195, 170, 100, 0);    // plugin-lint: allow-canvas-color
            Color revColor = Color.FromArgb(210, 147, 51, 234);    // plugin-lint: allow-canvas-color

            using (Pen cutPen = new Pen(cutColor, baseWidth * 1.15f))
            using (Pen creasePen = new Pen(creaseColor, baseWidth * 0.92f))
            using (Pen perfPen = new Pen(perfColor, baseWidth * 0.92f))
            using (Pen gluePen = new Pen(glueColor, baseWidth * 0.85f))
            using (Pen revPen = new Pen(revColor, baseWidth * 0.92f))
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

        /// <summary>
        /// Subtle engineering proof corner tabs placed outside primary typography areas (bottom-left hairline tag on flaps, never covering brand lockups).
        /// </summary>
        private static void DrawSubtlePanelZoneTags(
            Graphics g,
            List<DielinePanelZone> zones,
            double pxPerMm,
            float offX,
            float offY)
        {
            if (zones == null || zones.Count == 0)
                return;

            string uiFont = ResolveFontNames().UiFamily;
            float fontPx = ClampF((float)(pxPerMm * 1.9), 8.5f, 11.0f);
            using (Font f = new Font(uiFont, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush pillBg = new SolidBrush(Color.FromArgb(128, 20, 24, 32))) // plugin-lint: allow-canvas-color
            using (Pen pillBorder = new Pen(Color.FromArgb(75, 255, 255, 255), 0.75f)) // plugin-lint: allow-canvas-color
            using (SolidBrush pillFg = new SolidBrush(Color.FromArgb(230, 248, 250, 252))) // plugin-lint: allow-canvas-color
            {
                for (int i = 0; i < zones.Count; i++)
                {
                    DielinePanelZone z = zones[i];
                    if (z == null || z.WidthMm < 26.0 || z.HeightMm < 22.0)
                        continue;
                    string roleTag = FriendlyZoneTag(z);
                    if (string.IsNullOrEmpty(roleTag))
                        continue;

                    float zx = offX + (float)(z.XMm * pxPerMm);
                    float zy = offY + (float)(z.YMm * pxPerMm);
                    float zw = (float)(z.WidthMm * pxPerMm);
                    float zh = (float)(z.HeightMm * pxPerMm);
                    SizeF sz = g.MeasureString(roleTag, f);
                    float bw = sz.Width + 8f;
                    float bh = sz.Height + 3f;
                    if (bw > zw * 0.62f || bh > zh * 0.30f)
                        continue;

                    // Tuck cleanly at top-center crease edge so corners stay 100% unobstructed for brand & model codes
                    RectangleF badge = new RectangleF(zx + (zw - bw) * 0.5f, zy + 2.5f, bw, bh);
                    FillRoundedRect(g, pillBg, badge, 3f);
                    DrawRoundedRect(g, pillBorder, badge, 3f);
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(roleTag, f, pillFg, badge, sf);
                }
            }
        }

        private static void DrawTechnicalFooter(
            Graphics g,
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            string archetype,
            int outW,
            int outH,
            float footerH,
            float leftMargin)
        {
            if (footerH < 14f)
                return;

            float yTop = outH - footerH;
            string uiFont = ResolveFontNames().UiFamily;
            float fontPx = ClampF(footerH * 0.39f, 10.0f, 14.5f);

            using (Pen divider = new Pen(Color.FromArgb(255, 224, 228, 235), 1.0f)) // plugin-lint: allow-canvas-color
                g.DrawLine(divider, leftMargin, yTop, outW - leftMargin, yTop);

            string boxDesc = ((snap.BoxCode ?? "").Trim() + " " + (snap.BoxName ?? "").Trim()).Trim();
            if (string.IsNullOrEmpty(boxDesc)) boxDesc = "标准包装刀线";
            string certSummary = "";
            if (brief != null)
            {
                List<string> certs = ResolveSelectedCertificationIds(brief);
                if (certs.Count > 0)
                    certSummary = "  ·  认证 " + PackagingCertIcons.FormatShortCodes(certs);
            }
            string archLabel = "";
            if (!string.IsNullOrEmpty(archetype))
            {
                bool isPromptFree = brief != null && PackagingPresets.IsPromptDriven(brief.LayoutTemplateKey);
                archLabel = isPromptFree
                    ? ("  ·  提示词自由（" + FriendlyArchetypeLabel(archetype) + "）")
                    : ("  ·  " + FriendlyArchetypeLabel(archetype));
            }

            string leftText = boxDesc + "  ·  "
                + FmtMm(snap.LengthMm) + " × " + FmtMm(snap.WidthMm) + " × " + FmtMm(snap.HeightMm) + " mm"
                + "  |  展开 " + FmtMm(snap.FlatWidthMm) + " × " + FmtMm(snap.FlatHeightMm) + " mm"
                + archLabel + certSummary;

            using (Font f = new Font(uiFont, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(255, 68, 76, 88))) // plugin-lint: allow-canvas-color
            using (SolidBrush cutBrush = new SolidBrush(Color.FromArgb(255, 215, 43, 88))) // plugin-lint: allow-canvas-color
            using (SolidBrush creaseBrush = new SolidBrush(Color.FromArgb(255, 20, 106, 199))) // plugin-lint: allow-canvas-color
            {
                float textY = yTop + (footerH - fontPx) * 0.44f;
                string legendRight = "■ 刀线 Cut   ┄ 压痕 Crease";
                float legendW = g.MeasureString(legendRight, f).Width;
                float maxLeftW = Math.Max(80f, outW - leftMargin * 2f - legendW - 20f);

                StringFormat trimFmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                g.DrawString(leftText, f, textBrush, new RectangleF(leftMargin, textY, maxLeftW, fontPx * 1.5f), trimFmt);

                float lx = outW - leftMargin - legendW;
                if (lx > leftMargin + 80f)
                {
                    string part1 = "■ 刀线 Cut   ";
                    g.DrawString(part1, f, cutBrush, lx, textY);
                    float w1 = g.MeasureString(part1, f).Width;
                    g.DrawString("┄ 压痕 Crease", f, creaseBrush, lx + w1, textY);
                }
            }
        }

        // ==================== Sheet Substrate & Tactile Material Finish ====================

        private static void PaintSheetSubstrate(
            Graphics g,
            int w,
            int h,
            string archetype,
            VisualStylePreset style,
            ResolvedPalette pal,
            double pxPerMm)
        {
            RectangleF full = new RectangleF(0, 0, w, h);
            using (LinearGradientBrush bg = new LinearGradientBrush(full, pal.Primary, pal.Secondary, 130f))
                g.FillRectangle(bg, full);

            if (archetype == "eco_kraft")
            {
                // Subtle realistic natural paperboard horizontal pulp fibers + tiny organic flecks
                using (Pen fiberLight = new Pen(Color.FromArgb(18, 255, 245, 228), 1.0f)) // plugin-lint: allow-canvas-color
                using (Pen fiberDark = new Pen(Color.FromArgb(20, 74, 54, 34), 1.0f)) // plugin-lint: allow-canvas-color
                {
                    float step = Math.Max(4.5f, h / 170f);
                    for (float y = 2f; y < h; y += step)
                    {
                        int seed = (int)(y * 13.7f);
                        g.DrawLine((seed & 1) == 0 ? fiberDark : fiberLight, 0, y, w, y + ((seed % 5) - 2) * 0.4f);
                    }
                }
                using (SolidBrush fleck = new SolidBrush(Color.FromArgb(26, 68, 48, 30))) // plugin-lint: allow-canvas-color
                {
                    int rng = 4129;
                    int count = Math.Min(650, Math.Max(180, (w * h) / 6500));
                    for (int i = 0; i < count; i++)
                    {
                        rng = unchecked(rng * 1664525 + 1013904223);
                        float fx = (float)((uint)rng % (uint)w);
                        rng = unchecked(rng * 1664525 + 1013904223);
                        float fy = (float)((uint)rng % (uint)h);
                        float sz = 1.0f + ((rng >> 24) & 3) * 0.55f;
                        g.FillEllipse(fleck, fx, fy, sz, sz * 0.75f);
                    }
                }
            }
            else if (archetype == "industrial_grid")
            {
                // Precision Swiss dot-matrix micro-grid
                float gridStep = ClampF((float)(pxPerMm * 6.0), 12f, 28f);
                Color dotCol = pal.IsDark
                    ? Color.FromArgb(28, 255, 255, 255) // plugin-lint: allow-canvas-color
                    : Color.FromArgb(26, 20, 28, 42);   // plugin-lint: allow-canvas-color
                using (SolidBrush dotBrush = new SolidBrush(dotCol))
                {
                    for (float y = gridStep * 0.5f; y < h; y += gridStep)
                    {
                        for (float x = gridStep * 0.5f; x < w; x += gridStep)
                            g.FillRectangle(dotBrush, x, y, 1.35f, 1.35f);
                    }
                }
            }
            else if (archetype == "gaming_cyber")
            {
                // Stealth subtle carbon micro-grid (cleanly uniform without awkward cross-panel stripes)
                float gridStep = ClampF((float)(pxPerMm * 7.5), 14f, 32f);
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(20, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                {
                    for (float y = gridStep * 0.5f; y < h; y += gridStep)
                    {
                        for (float x = gridStep * 0.5f; x < w; x += gridStep)
                            g.FillRectangle(dot, x, y, 1.2f, 1.2f);
                    }
                }
            }
            else if (archetype == "matte_luxury")
            {
                // Clean, band-free tactile satin matte finish (subtle warm diagonal sheen, zero concentric rings)
                Color topTone = pal.IsDark ? AdjustBrightness(pal.Primary, 1.07f) : AdjustBrightness(pal.Primary, 1.015f);
                Color botTone = pal.IsDark ? AdjustBrightness(pal.Primary, 0.92f) : AdjustBrightness(pal.Primary, 0.965f);
                using (LinearGradientBrush satin = new LinearGradientBrush(full, topTone, botTone, 135f))
                    g.FillRectangle(satin, full);
            }
            else if (style != null && string.Equals(style.Key, "fresh_guochao", StringComparison.OrdinalIgnoreCase))
            {
                // Delicate botanical ambient circles
                using (Pen arcPen = new Pen(Color.FromArgb(24, pal.Accent.R, pal.Accent.G, pal.Accent.B), Math.Max(1.0f, w * 0.0014f))) // plugin-lint: allow-canvas-color
                {
                    float r = Math.Min(w, h) * 0.40f;
                    g.DrawEllipse(arcPen, w * 0.10f - r * 0.4f, h * 0.24f - r * 0.4f, r, r);
                    g.DrawEllipse(arcPen, w * 0.80f - r * 0.4f, h * 0.72f - r * 0.4f, r * 0.82f, r * 0.82f);
                }
            }
        }

        // ==================== Panel Dispatch ====================

        private static void PaintPanelContents(
            Graphics g,
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            VisualStylePreset style,
            string archetype,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg,
            double pxPerMm)
        {
            List<DielinePanelZone> zones = snap.PanelZones;
            if (zones == null || zones.Count == 0)
            {
                RectangleF fallbackRect = new RectangleF(
                    (float)(snap.FlatWidthMm * 0.1 * pxPerMm),
                    (float)(snap.FlatHeightMm * 0.1 * pxPerMm),
                    (float)(snap.FlatWidthMm * 0.8 * pxPerMm),
                    (float)(snap.FlatHeightMm * 0.8 * pxPerMm));
                PaintFrontHeroPanel(g, fallbackRect, brief, cat, archetype, pal, fonts, productImg, logoImg);
                return;
            }

            bool hasPaintedFront = false;
            for (int i = 0; i < zones.Count; i++)
            {
                DielinePanelZone z = zones[i];
                if (z == null || z.WidthMm < 14.0 || z.HeightMm < 14.0)
                    continue;

                RectangleF rect = new RectangleF(
                    (float)(z.XMm * pxPerMm),
                    (float)(z.YMm * pxPerMm),
                    (float)(z.WidthMm * pxPerMm),
                    (float)(z.HeightMm * pxPerMm));

                string role = (z.Role ?? "").Trim().ToLowerInvariant();
                if (role == "front" || (role == "lid" && !hasPaintedFront))
                {
                    PaintFrontHeroPanel(g, rect, brief, cat, archetype, pal, fonts, productImg, logoImg);
                    hasPaintedFront = true;
                }
                else if (role == "back")
                {
                    PaintBackSpecPanel(g, rect, brief, cat, archetype, pal, fonts);
                }
                else if (role == "left" || role == "right")
                {
                    PaintSidePanel(g, rect, brief, cat, archetype, pal, fonts, role == "left");
                }
                else if (role == "top" || role == "lid" || role == "spine")
                {
                    PaintTopFlapPanel(g, rect, brief, cat, archetype, pal, fonts, logoImg);
                }
                else if (role == "bottom")
                {
                    PaintBottomFlapPanel(g, rect, brief, cat, archetype, pal, fonts);
                }
            }

            if (!hasPaintedFront && zones.Count > 0)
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
                    PaintFrontHeroPanel(g, r, brief, cat, archetype, pal, fonts, productImg, logoImg);
                }
            }
        }

        // ==================== FRONT HERO PANEL (6 Distinct Studio Archetypes) ====================

        private static void PaintFrontHeroPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            string archetype,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float padX = Math.Max(10f, panel.Width * 0.080f);
            float padY = Math.Max(12f, panel.Height * 0.072f);
            RectangleF inner = new RectangleF(
                panel.X + padX,
                panel.Y + padY,
                Math.Max(12f, panel.Width - padX * 2f),
                Math.Max(12f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            string brand = ResolveBrand(brief, cat);
            string prodName = ResolveProductName(brief, cat);
            string model = ResolveModelCode(brief, cat);
            string tagline = ResolveTagline(brief, cat);
            List<HighlightMetric> metrics = ExtractHighlightMetrics(brief, cat);

            if (archetype == "modern_tech")
            {
                PaintFrontModernTech(g, panel, inner, unit, cat.Key, brand, prodName, model, tagline, metrics, pal, fonts, productImg, logoImg);
            }
            else if (archetype == "gaming_cyber")
            {
                PaintFrontGamingCyber(g, panel, inner, unit, cat.Key, brand, prodName, model, tagline, metrics, pal, fonts, productImg, logoImg);
            }
            else if (archetype == "matte_luxury")
            {
                PaintFrontMatteLuxury(g, panel, inner, unit, cat.Key, brand, prodName, model, tagline, pal, fonts, productImg, logoImg);
            }
            else if (archetype == "industrial_grid")
            {
                PaintFrontIndustrialGrid(g, panel, inner, unit, cat.Key, brand, prodName, model, tagline, metrics, pal, fonts, productImg, logoImg);
            }
            else if (archetype == "eco_kraft")
            {
                PaintFrontEcoKraft(g, panel, inner, unit, cat.Key, brand, prodName, model, tagline, pal, fonts, productImg, logoImg);
            }
            else
            {
                PaintFrontSwissMinimal(g, panel, inner, unit, cat.Key, brand, prodName, model, tagline, metrics, pal, fonts, productImg, logoImg);
            }

            g.Restore(st);
        }

        // Archetype 1: Swiss Minimal (Apple / Braun studio aesthetic)
        private static void PaintFrontSwissMinimal(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string categoryKey,
            string brand,
            string prodName,
            string model,
            string tagline,
            List<HighlightMetric> metrics,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            // Quiet header lockup: crisp tracked brand left + understated hairline model tag right
            float headerH = Math.Max(18f, inner.Height * 0.088f);
            RectangleF headerRect = new RectangleF(inner.X, inner.Y + Math.Max(4f, unit * 0.015f), inner.Width, headerH);

            DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.56f, headerH),
                brand, logoImg, pal.TextPrimary, fonts, false, StringAlignment.Near, unit * 0.056f);

            if (!string.IsNullOrWhiteSpace(model))
            {
                float mPx = ClampF(unit * 0.036f, 8.0f, 13.0f);
                using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(pal.TextMuted))
                using (Pen mp = new Pen(pal.Hairline, 1.0f))
                {
                    SizeF msz = g.MeasureString(model, mf);
                    float pw = Math.Min(headerRect.Width * 0.38f, msz.Width + mPx * 1.15f);
                    float ph = msz.Height + mPx * 0.42f;
                    RectangleF pill = new RectangleF(headerRect.Right - pw, headerRect.Y + (headerH - ph) * 0.35f, pw, ph);
                    DrawRoundedRect(g, mp, pill, ph * 0.48f);
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(model, mf, mb, pill, sf);
                }
            }

            // Generous calm hero centerpiece (51% height)
            float heroTop = headerRect.Bottom + inner.Height * 0.020f;
            float heroH = inner.Height * 0.50f;
            RectangleF heroRect = new RectangleF(inner.X, heroTop, inner.Width, heroH);
            DrawHeroVisualStage(g, heroRect, categoryKey, productImg, pal, fonts, "swiss_minimal");

            // Crisp asymmetric editorial typography block at bottom
            float textTop = heroRect.Bottom + inner.Height * 0.028f;
            float bottomStripH = metrics.Count > 0 ? Math.Max(14f, unit * 0.068f) : 0f;
            float copyBottom = inner.Bottom - bottomStripH;

            // Whisper-thin accent indicator dash
            float barW = Math.Max(18f, inner.Width * 0.11f);
            float barH = Math.Max(2.2f, unit * 0.0085f);
            using (SolidBrush ab = new SolidBrush(pal.Accent))
                FillRoundedRect(g, ab, new RectangleF(inner.X, textTop, barW, barH), barH * 0.5f);

            float yCur = textTop + barH + Math.Max(5f, unit * 0.022f);
            float titleAvailH = Math.Max(16f, copyBottom - yCur - Math.Max(14f, unit * 0.055f));
            float titlePx = FitFontSize(g, prodName, fonts.DisplayFamily, FontStyle.Bold, inner.Width, titleAvailH,
                ClampF(unit * 0.072f, 11.5f, 28.0f), 10.0f, false);

            using (Font tf = new Font(fonts.DisplayFamily, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
            {
                StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                SizeF measured = g.MeasureString(prodName, tf, (int)inner.Width, wf);
                float drawnH = Math.Min(titleAvailH, measured.Height + 2f);
                g.DrawString(prodName, tf, tb, new RectangleF(inner.X, yCur, inner.Width, drawnH + 2f), wf);
                yCur += drawnH + Math.Max(3f, unit * 0.014f);
            }

            if (!string.IsNullOrWhiteSpace(tagline) && yCur + 10f < copyBottom)
            {
                float subAvailH = Math.Max(10f, copyBottom - yCur);
                float subPx = FitFontSize(g, tagline, fonts.UiFamily, FontStyle.Regular, inner.Width, subAvailH,
                    ClampF(unit * 0.039f, 8.5f, 14.5f), 8.0f, false);
                using (Font sf = new Font(fonts.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(pal.TextMuted))
                {
                    g.DrawString(tagline, sf, sb, new RectangleF(inner.X, yCur, inner.Width, subAvailH),
                        new StringFormat { Trimming = StringTrimming.EllipsisWord });
                }
            }

            // Ultra-clean dot-separated spec footer line (Apple spec whisper)
            if (metrics.Count > 0 && bottomStripH > 0f)
            {
                float ruleY = inner.Bottom - bottomStripH;
                using (Pen hp = new Pen(pal.Hairline, 0.85f))
                    g.DrawLine(hp, inner.X, ruleY, inner.Right, ruleY);

                StringBuilder specLine = new StringBuilder();
                for (int i = 0; i < metrics.Count && i < 3; i++)
                {
                    if (i > 0) specLine.Append("   ·   ");
                    specLine.Append(metrics[i].Metric);
                    if (!string.IsNullOrWhiteSpace(metrics[i].Label))
                        specLine.Append(" ").Append(metrics[i].Label);
                }
                string summary = specLine.ToString();
                float sPx = FitFontSize(g, summary, fonts.UiFamily, FontStyle.Regular, inner.Width, bottomStripH * 0.85f,
                    ClampF(unit * 0.034f, 8.0f, 12.0f), 7.5f, true);
                using (Font ff = new Font(fonts.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush fb = new SolidBrush(pal.TextSecondary))
                {
                    StringFormat sfmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(summary, ff, fb, new RectangleF(inner.X, ruleY + 2f, inner.Width, bottomStripH - 2f), sfmt);
                }
            }
        }

        // Archetype 2: Modern Tech (Anker / Logitech G geometric band + KPI feature cards)
        private static void PaintFrontModernTech(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string categoryKey,
            string brand,
            string prodName,
            string model,
            string tagline,
            List<HighlightMetric> metrics,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            // Signature precision geometric diagonal energy band anchored to upper-right corner
            using (SolidBrush bandSoft = new SolidBrush(Color.FromArgb(pal.IsDark ? 34 : 24, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
            {
                PointF[] wedge = new PointF[]
                {
                    new PointF(panel.X + panel.Width * 0.56f, panel.Y),
                    new PointF(panel.Right, panel.Y),
                    new PointF(panel.Right, panel.Y + panel.Height * 0.34f),
                    new PointF(panel.X + panel.Width * 0.78f, panel.Y + panel.Height * 0.34f)
                };
                g.FillPolygon(bandSoft, wedge);
            }
            // Crisp left-edge vertical tech accent tab
            using (SolidBrush tab = new SolidBrush(pal.Accent))
            {
                float tabW = Math.Max(3.5f, panel.Width * 0.022f);
                g.FillRectangle(tab, panel.X, panel.Y + panel.Height * 0.08f, tabW, panel.Height * 0.14f);
            }

            // Header: bold Brand left + solid accent Model pill right
            float headerH = Math.Max(18f, inner.Height * 0.090f);
            RectangleF headerRect = new RectangleF(inner.X, inner.Y + Math.Max(4f, unit * 0.015f), inner.Width, headerH);
            DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.55f, headerH),
                brand, logoImg, pal.TextPrimary, fonts, false, StringAlignment.Near, unit * 0.062f);

            if (!string.IsNullOrWhiteSpace(model))
            {
                float mPx = ClampF(unit * 0.038f, 8.0f, 13.5f);
                using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush bg = new SolidBrush(pal.Accent))
                using (SolidBrush fg = new SolidBrush(pal.OnAccent))
                {
                    SizeF msz = g.MeasureString(model, mf);
                    float pw = Math.Min(headerRect.Width * 0.40f, msz.Width + mPx * 1.25f);
                    float ph = msz.Height + mPx * 0.48f;
                    RectangleF pill = new RectangleF(headerRect.Right - pw, headerRect.Y + (headerH - ph) * 0.32f, pw, ph);
                    FillRoundedRect(g, bg, pill, 4f);
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(model, mf, fg, pill, sf);
                }
            }

            // Center hero product stage (42% height)
            float heroTop = headerRect.Bottom + inner.Height * 0.012f;
            float heroH = inner.Height * 0.42f;
            RectangleF heroRect = new RectangleF(inner.X, heroTop, inner.Width, heroH);
            DrawHeroVisualStage(g, heroRect, categoryKey, productImg, pal, fonts, "modern_tech");

            // 3 sleek KPI Feature Stat Cards row
            float kpiTop = heroRect.Bottom + inner.Height * 0.020f;
            float kpiH = metrics.Count > 0 ? ClampF(inner.Height * 0.145f, 34f, 66f) : 0f;
            if (metrics.Count > 0 && kpiH >= 28f)
            {
                int count = Math.Min(3, metrics.Count);
                float gap = Math.Max(5f, inner.Width * 0.028f);
                float cardW = (inner.Width - gap * (count - 1)) / count;
                for (int i = 0; i < count; i++)
                {
                    RectangleF card = new RectangleF(inner.X + i * (cardW + gap), kpiTop, cardW, kpiH);
                    using (SolidBrush cBg = new SolidBrush(pal.CardSurface))
                    using (Pen cBorder = new Pen(pal.CardBorder, 1.0f))
                    using (SolidBrush topAccent = new SolidBrush(pal.Accent))
                    {
                        FillRoundedRect(g, cBg, card, 5f);
                        DrawRoundedRect(g, cBorder, card, 5f);
                        g.FillRectangle(topAccent, card.X + 6f, card.Y, Math.Min(card.Width - 12f, Math.Max(14f, card.Width * 0.34f)), 2.5f);
                    }

                    float valPx = FitFontSize(g, metrics[i].Metric, fonts.DisplayFamily, FontStyle.Bold, card.Width - 8f, card.Height * 0.48f,
                        ClampF(unit * 0.056f, 10.0f, 19.0f), 8.5f, true);
                    float lblPx = FitFontSize(g, metrics[i].Label, fonts.UiFamily, FontStyle.Regular, card.Width - 8f, card.Height * 0.34f,
                        ClampF(unit * 0.032f, 7.5f, 11.5f), 7.0f, true);

                    using (Font vf = new Font(fonts.DisplayFamily, valPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Font lf = new Font(fonts.UiFamily, lblPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush vb = new SolidBrush(pal.TextPrimary))
                    using (SolidBrush lb = new SolidBrush(pal.TextMuted))
                    {
                        StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                        g.DrawString(metrics[i].Metric, vf, vb, new RectangleF(card.X + 4f, card.Y + card.Height * 0.14f, card.Width - 8f, card.Height * 0.48f), csf);
                        g.DrawString(metrics[i].Label, lf, lb, new RectangleF(card.X + 4f, card.Y + card.Height * 0.58f, card.Width - 8f, card.Height * 0.34f), csf);
                    }
                }
            }

            // Bottom tonal typography dock
            float textTop = (kpiH > 0f ? (kpiTop + kpiH) : heroRect.Bottom) + inner.Height * 0.025f;
            float textH = Math.Max(22f, inner.Bottom - textTop);
            float titlePx = FitFontSize(g, prodName, fonts.DisplayFamily, FontStyle.Bold, inner.Width, textH * 0.62f,
                ClampF(unit * 0.070f, 11.0f, 25.0f), 9.5f, false);
            using (Font tf = new Font(fonts.DisplayFamily, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
            {
                StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                SizeF msz = g.MeasureString(prodName, tf, (int)inner.Width, wf);
                float th = Math.Min(textH * 0.65f, msz.Height + 2f);
                g.DrawString(prodName, tf, tb, new RectangleF(inner.X, textTop, inner.Width, th + 2f), wf);

                float tagY = textTop + th + Math.Max(3f, unit * 0.012f);
                if (!string.IsNullOrWhiteSpace(tagline) && tagY + 9f < inner.Bottom)
                {
                    float subH = Math.Max(10f, inner.Bottom - tagY);
                    float subPx = FitFontSize(g, tagline, fonts.UiFamily, FontStyle.Regular, inner.Width, subH,
                        ClampF(unit * 0.037f, 8.0f, 13.5f), 7.5f, false);
                    using (Font sf = new Font(fonts.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(pal.TextMuted))
                    {
                        g.DrawString(tagline, sf, sb, new RectangleF(inner.X, tagY, inner.Width, subH), wf);
                    }
                }
            }
        }

        // Archetype 3: Gaming Cyber (Razer / ROG stealth HUD brackets + neon halo + stat bars)
        private static void PaintFrontGamingCyber(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string categoryKey,
            string brand,
            string prodName,
            string model,
            string tagline,
            List<HighlightMetric> metrics,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            // 4 chamfered L-shaped corner targeting brackets inside safe margin
            float bLen = ClampF(unit * 0.085f, 10f, 24f);
            float inset = Math.Max(6f, unit * 0.038f);
            RectangleF hud = new RectangleF(panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
            using (Pen bp = new Pen(Color.FromArgb(190, pal.Accent.R, pal.Accent.G, pal.Accent.B), Math.Max(1.4f, unit * 0.007f))) // plugin-lint: allow-canvas-color
            {
                // TL
                g.DrawLine(bp, hud.X, hud.Y + bLen, hud.X, hud.Y);
                g.DrawLine(bp, hud.X, hud.Y, hud.X + bLen, hud.Y);
                // TR
                g.DrawLine(bp, hud.Right - bLen, hud.Y, hud.Right, hud.Y);
                g.DrawLine(bp, hud.Right, hud.Y, hud.Right, hud.Y + bLen);
                // BL
                g.DrawLine(bp, hud.X, hud.Bottom - bLen, hud.X, hud.Bottom);
                g.DrawLine(bp, hud.X, hud.Bottom, hud.X + bLen, hud.Bottom);
                // BR
                g.DrawLine(bp, hud.Right - bLen, hud.Bottom, hud.Right, hud.Bottom);
                g.DrawLine(bp, hud.Right, hud.Bottom, hud.Right, hud.Bottom - bLen);
            }

            // Header: "// BRAND" left + 45-degree chamfered neon tech model tag right
            float headerH = Math.Max(18f, inner.Height * 0.088f);
            RectangleF headerRect = new RectangleF(inner.X, inner.Y + Math.Max(5f, unit * 0.018f), inner.Width, headerH);
            if (logoImg != null)
            {
                DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.52f, headerH),
                    brand, logoImg, pal.TextPrimary, fonts, false, StringAlignment.Near, unit * 0.060f);
            }
            else
            {
                string cyberBrand = "// " + brand.ToUpperInvariant();
                float bPx = FitFontSize(g, cyberBrand, fonts.DisplayFamily, FontStyle.Bold, headerRect.Width * 0.56f, headerH,
                    ClampF(unit * 0.060f, 10.0f, 20.0f), 8.5f, true);
                using (Font bf = new Font(fonts.DisplayFamily, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush ab = new SolidBrush(pal.Accent))
                using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
                {
                    float yMid = headerRect.Y + (headerH - bPx) * 0.35f;
                    g.DrawString("// ", bf, ab, headerRect.X, yMid);
                    float slashW = g.MeasureString("// ", bf).Width * 0.85f;
                    g.DrawString(brand.ToUpperInvariant(), bf, tb, headerRect.X + slashW, yMid);
                }
            }

            if (!string.IsNullOrWhiteSpace(model))
            {
                float mPx = ClampF(unit * 0.036f, 8.0f, 13.0f);
                using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(38, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                using (Pen outline = new Pen(pal.Accent, 1.2f))
                using (SolidBrush fg = new SolidBrush(pal.Accent))
                {
                    SizeF msz = g.MeasureString(model, mf);
                    float pw = Math.Min(headerRect.Width * 0.42f, msz.Width + mPx * 1.4f);
                    float ph = msz.Height + mPx * 0.45f;
                    float px = headerRect.Right - pw;
                    float py = headerRect.Y + (headerH - ph) * 0.30f;
                    float cut = Math.Min(7f, ph * 0.32f);
                    PointF[] chamf = new PointF[]
                    {
                        new PointF(px + cut, py),
                        new PointF(px + pw, py),
                        new PointF(px + pw, py + ph - cut),
                        new PointF(px + pw - cut, py + ph),
                        new PointF(px, py + ph),
                        new PointF(px, py + cut)
                    };
                    g.FillPolygon(fill, chamf);
                    g.DrawPolygon(outline, chamf);
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(model, mf, fg, new RectangleF(px, py, pw, ph), sf);
                }
            }

            // Luminous radial neon halo stage + product hero
            float heroTop = headerRect.Bottom + inner.Height * 0.015f;
            float heroH = inner.Height * 0.46f;
            RectangleF heroRect = new RectangleF(inner.X, heroTop, inner.Width, heroH);
            DrawHeroVisualStage(g, heroRect, categoryKey, productImg, pal, fonts, "gaming_cyber");

            // Neon hairline horizon divider
            float divY = heroRect.Bottom + inner.Height * 0.018f;
            using (LinearGradientBrush lineBrush = new LinearGradientBrush(
                new PointF(inner.X, divY), new PointF(inner.Right, divY),
                pal.Accent, Color.FromArgb(20, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
            using (Pen glowPen = new Pen(lineBrush, Math.Max(1.5f, unit * 0.007f)))
            {
                g.DrawLine(glowPen, inner.X, divY, inner.Right, divY);
            }

            // High-contrast bold title + tagline + tactical stat bars
            float textTop = divY + Math.Max(6f, unit * 0.022f);
            float statsH = metrics.Count > 0 ? ClampF(inner.Height * 0.12f, 26f, 48f) : 0f;
            float copyBottom = inner.Bottom - statsH - (statsH > 0f ? 6f : 0f);

            float titlePx = FitFontSize(g, prodName, fonts.DisplayFamily, FontStyle.Bold, inner.Width, Math.Max(16f, copyBottom - textTop - 14f),
                ClampF(unit * 0.074f, 11.5f, 27.0f), 9.5f, false);
            using (Font tf = new Font(fonts.DisplayFamily, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
            {
                StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                SizeF msz = g.MeasureString(prodName, tf, (int)inner.Width, wf);
                float th = Math.Min(Math.Max(16f, copyBottom - textTop - 10f), msz.Height + 2f);
                g.DrawString(prodName, tf, tb, new RectangleF(inner.X, textTop, inner.Width, th + 2f), wf);

                float subY = textTop + th + 3f;
                if (!string.IsNullOrWhiteSpace(tagline) && subY + 9f < copyBottom)
                {
                    float subH = Math.Max(9f, copyBottom - subY);
                    float subPx = FitFontSize(g, tagline, fonts.UiFamily, FontStyle.Regular, inner.Width, subH,
                        ClampF(unit * 0.036f, 8.0f, 13.0f), 7.5f, false);
                    using (Font sf = new Font(fonts.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(pal.TextMuted))
                    {
                        g.DrawString(tagline, sf, sb, new RectangleF(inner.X, subY, inner.Width, subH), wf);
                    }
                }
            }

            // Bottom 3 cyber stat pills with neon micro-level bars
            if (metrics.Count > 0 && statsH > 0f)
            {
                int count = Math.Min(3, metrics.Count);
                float gap = Math.Max(5f, inner.Width * 0.025f);
                float sw = (inner.Width - gap * (count - 1)) / count;
                float sy = inner.Bottom - statsH;
                float[] fills = new float[] { 0.92f, 0.84f, 0.78f };

                for (int i = 0; i < count; i++)
                {
                    RectangleF cell = new RectangleF(inner.X + i * (sw + gap), sy, sw, statsH);
                    float vPx = FitFontSize(g, metrics[i].Metric, fonts.MonoFamily, FontStyle.Bold, cell.Width, cell.Height * 0.46f,
                        ClampF(unit * 0.044f, 8.5f, 15.0f), 7.5f, true);
                    float lPx = FitFontSize(g, metrics[i].Label, fonts.UiFamily, FontStyle.Regular, cell.Width, cell.Height * 0.34f,
                        ClampF(unit * 0.029f, 7.0f, 10.5f), 6.5f, true);

                    using (Font vf = new Font(fonts.MonoFamily, vPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Font lf = new Font(fonts.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush vb = new SolidBrush(pal.Accent))
                    using (SolidBrush lb = new SolidBrush(pal.TextMuted))
                    using (SolidBrush track = new SolidBrush(pal.CardBorder))
                    {
                        StringFormat nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                        g.DrawString(metrics[i].Metric, vf, vb, new RectangleF(cell.X, cell.Y, cell.Width, cell.Height * 0.46f), nf);
                        g.DrawString(metrics[i].Label, lf, lb, new RectangleF(cell.X, cell.Y + cell.Height * 0.44f, cell.Width, cell.Height * 0.34f), nf);

                        float barY = cell.Bottom - 3.5f;
                        g.FillRectangle(track, cell.X, barY, cell.Width, 2.5f);
                        g.FillRectangle(vb, cell.X, barY, cell.Width * fills[i % fills.Length], 2.5f);
                    }
                }
            }
        }

        // Archetype 4: Matte Luxury (B&O / Diptyque double foil frame + centered editorial symmetry)
        private static void PaintFrontMatteLuxury(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string categoryKey,
            string brand,
            string prodName,
            string model,
            string tagline,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            // Ultra-thin double foil frame inset
            float outInset = Math.Max(6f, unit * 0.036f);
            float inInset = outInset + Math.Max(3.5f, unit * 0.016f);
            using (Pen outerPen = new Pen(Color.FromArgb(145, pal.Accent.R, pal.Accent.G, pal.Accent.B), Math.Max(0.9f, unit * 0.004f))) // plugin-lint: allow-canvas-color
            using (Pen innerPen = new Pen(Color.FromArgb(65, pal.Accent.R, pal.Accent.G, pal.Accent.B), Math.Max(0.7f, unit * 0.0025f))) // plugin-lint: allow-canvas-color
            {
                g.DrawRectangle(outerPen, panel.X + outInset, panel.Y + outInset, panel.Width - outInset * 2f, panel.Height - outInset * 2f);
                g.DrawRectangle(innerPen, panel.X + inInset, panel.Y + inInset, panel.Width - inInset * 2f, panel.Height - inInset * 2f);
            }

            RectangleF luxInner = new RectangleF(
                panel.X + inInset + Math.Max(8f, unit * 0.045f),
                panel.Y + inInset + Math.Max(10f, unit * 0.055f),
                Math.Max(12f, panel.Width - (inInset + Math.Max(8f, unit * 0.045f)) * 2f),
                Math.Max(12f, panel.Height - (inInset + Math.Max(10f, unit * 0.055f)) * 2f));

            // Centered wide-tracked Brand Lockup
            float topH = Math.Max(18f, luxInner.Height * 0.095f);
            if (logoImg != null)
            {
                DrawBrandLockup(g, new RectangleF(luxInner.X, luxInner.Y, luxInner.Width, topH),
                    brand, logoImg, pal.Accent, fonts, true, StringAlignment.Center, unit * 0.055f);
            }
            else
            {
                float bPx = FitFontSize(g, brand.ToUpperInvariant(), fonts.DisplayFamily, FontStyle.Regular, luxInner.Width * 0.72f, topH,
                    ClampF(unit * 0.054f, 9.5f, 19.0f), 8.5f, true);
                using (Font bf = new Font(fonts.DisplayFamily, bPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(pal.Accent))
                {
                    DrawTrackedString(g, brand.ToUpperInvariant(), bf, br, luxInner.X, luxInner.Y + (topH - bPx) * 0.3f,
                        Math.Max(1.8f, bPx * 0.24f), StringAlignment.Center, luxInner.Width);
                }
            }

            // Delicate centered foil ornament: hairline + tiny diamond
            float ornY = luxInner.Y + topH + Math.Max(4f, unit * 0.015f);
            float cx = luxInner.X + luxInner.Width * 0.5f;
            float lineHalf = Math.Min(luxInner.Width * 0.22f, 44f);
            using (Pen op = new Pen(Color.FromArgb(140, pal.Accent.R, pal.Accent.G, pal.Accent.B), 0.9f)) // plugin-lint: allow-canvas-color
            using (SolidBrush ob = new SolidBrush(pal.Accent))
            {
                g.DrawLine(op, cx - lineHalf, ornY, cx - 5f, ornY);
                g.DrawLine(op, cx + 5f, ornY, cx + lineHalf, ornY);
                PointF[] diamond = new PointF[]
                {
                    new PointF(cx, ornY - 3f),
                    new PointF(cx + 3f, ornY),
                    new PointF(cx, ornY + 3f),
                    new PointF(cx - 3f, ornY)
                };
                g.FillPolygon(ob, diamond);
            }

            // Calm gallery hero stage
            float heroTop = ornY + Math.Max(8f, luxInner.Height * 0.03f);
            float heroH = luxInner.Height * 0.49f;
            RectangleF heroRect = new RectangleF(luxInner.X, heroTop, luxInner.Width, heroH);
            DrawHeroVisualStage(g, heroRect, categoryKey, productImg, pal, fonts, "matte_luxury");

            // Centered editorial Product Name + Tagline + understated Model footer
            float textTop = heroRect.Bottom + luxInner.Height * 0.032f;
            float modelFootH = !string.IsNullOrWhiteSpace(model) ? Math.Max(12f, unit * 0.055f) : 0f;
            float copyBottom = luxInner.Bottom - modelFootH;

            float titlePx = FitFontSize(g, prodName, fonts.DisplayFamily, FontStyle.Bold, luxInner.Width, Math.Max(16f, copyBottom - textTop - 12f),
                ClampF(unit * 0.066f, 11.0f, 24.0f), 9.5f, false);
            using (Font tf = new Font(fonts.DisplayFamily, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
            {
                StringFormat cwf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
                SizeF msz = g.MeasureString(prodName, tf, (int)luxInner.Width, cwf);
                float th = Math.Min(Math.Max(16f, copyBottom - textTop - 8f), msz.Height + 2f);
                g.DrawString(prodName, tf, tb, new RectangleF(luxInner.X, textTop, luxInner.Width, th + 2f), cwf);

                float subY = textTop + th + Math.Max(4f, unit * 0.016f);
                if (!string.IsNullOrWhiteSpace(tagline) && subY + 9f < copyBottom)
                {
                    float subH = Math.Max(9f, copyBottom - subY);
                    float subPx = FitFontSize(g, tagline, fonts.UiFamily, FontStyle.Regular, luxInner.Width, subH,
                        ClampF(unit * 0.036f, 8.0f, 13.0f), 7.5f, false);
                    using (Font sf = new Font(fonts.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(pal.TextMuted))
                    {
                        g.DrawString(tagline, sf, sb, new RectangleF(luxInner.X, subY, luxInner.Width, subH), cwf);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(model) && modelFootH > 0f)
            {
                float mPx = ClampF(unit * 0.032f, 7.5f, 11.5f);
                using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(pal.Accent))
                {
                    DrawTrackedString(g, model.ToUpperInvariant(), mf, mb, luxInner.X, luxInner.Bottom - modelFootH * 0.72f,
                        Math.Max(1.5f, mPx * 0.22f), StringAlignment.Center, luxInner.Width);
                }
            }
        }

        // Archetype 5: Industrial Grid (Nothing / Teenage Engineering blueprint grid + numbered callouts)
        private static void PaintFrontIndustrialGrid(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string categoryKey,
            string brand,
            string prodName,
            string model,
            string tagline,
            List<HighlightMetric> metrics,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            using (Pen gridPen = new Pen(pal.CardBorder, 0.9f))
            using (SolidBrush accentBrush = new SolidBrush(pal.Accent))
            using (SolidBrush onAccentBrush = new SolidBrush(pal.OnAccent))
            {
                // Outer technical blueprint frame
                g.DrawRectangle(gridPen, inner.X, inner.Y, inner.Width, inner.Height);

                // Top technical header row
                float headH = Math.Max(18f, inner.Height * 0.092f);
                g.DrawLine(gridPen, inner.X, inner.Y + headH, inner.Right, inner.Y + headH);

                // Stark solid accent index block in top-right corner ("01")
                float idxW = Math.Max(headH * 1.15f, unit * 0.11f);
                RectangleF idxBox = new RectangleF(inner.Right - idxW, inner.Y, idxW, headH);
                g.FillRectangle(accentBrush, idxBox);
                float idxPx = ClampF(headH * 0.48f, 8.5f, 14.5f);
                using (Font idxf = new Font(fonts.MonoFamily, idxPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("01", idxf, onAccentBrush, idxBox, csf);
                }

                // Monospace technical header text left of index box
                float hPad = Math.Max(6f, unit * 0.025f);
                string techHeader = brand.ToUpperInvariant() + (string.IsNullOrWhiteSpace(model) ? "" : (" // " + model.ToUpperInvariant()));
                float thPx = FitFontSize(g, techHeader, fonts.MonoFamily, FontStyle.Bold, inner.Width - idxW - hPad * 2f, headH * 0.72f,
                    ClampF(unit * 0.044f, 8.5f, 14.5f), 7.5f, true);
                using (Font hf = new Font(fonts.MonoFamily, thPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
                {
                    StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(techHeader, hf, tb, new RectangleF(inner.X + hPad, inner.Y, inner.Width - idxW - hPad * 2f, headH), lsf);
                }

                // Reticle Hero Cell (47% height)
                float heroTop = inner.Y + headH;
                float heroH = inner.Height * 0.47f;
                RectangleF heroCell = new RectangleF(inner.X, heroTop, inner.Width, heroH);
                g.DrawLine(gridPen, inner.X, heroCell.Bottom, inner.Right, heroCell.Bottom);

                // Precision crosshair ticks & FIG.01 coordinate tag
                DrawCrosshair(g, gridPen, heroCell.X + hPad + 4f, heroCell.Y + hPad + 4f, 4.5f);
                DrawCrosshair(g, gridPen, heroCell.Right - hPad - 4f, heroCell.Bottom - hPad - 4f, 4.5f);

                float microPx = ClampF(unit * 0.028f, 7.0f, 10.0f);
                using (Font mf = new Font(fonts.MonoFamily, microPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(pal.TextMuted))
                {
                    g.DrawString("FIG.01 / HERO", mf, mb, heroCell.X + hPad + 12f, heroCell.Y + hPad - 1f);
                }

                // Dotted circular engineering guide behind hero
                float guideD = Math.Min(heroCell.Width, heroCell.Height) * 0.72f;
                using (Pen dotCircle = new Pen(pal.Hairline, 1.0f))
                {
                    dotCircle.DashPattern = new float[] { 2.0f, 3.0f };
                    g.DrawEllipse(dotCircle,
                        heroCell.X + (heroCell.Width - guideD) * 0.5f,
                        heroCell.Y + (heroCell.Height - guideD) * 0.5f,
                        guideD, guideD);
                }

                RectangleF heroStage = new RectangleF(heroCell.X + hPad, heroCell.Y + hPad * 1.4f, heroCell.Width - hPad * 2f, heroCell.Height - hPad * 2.2f);
                DrawHeroVisualStage(g, heroStage, categoryKey, productImg, pal, fonts, "industrial_grid");

                // Middle typography cell
                float specRowH = metrics.Count > 0 ? Math.Max(26f, inner.Height * 0.145f) : 0f;
                float titleCellTop = heroCell.Bottom;
                float titleCellH = Math.Max(22f, inner.Bottom - specRowH - titleCellTop);
                RectangleF titleCell = new RectangleF(inner.X + hPad, titleCellTop + hPad * 0.8f, inner.Width - hPad * 2f, titleCellH - hPad * 1.2f);

                float titlePx = FitFontSize(g, prodName, fonts.DisplayFamily, FontStyle.Bold, titleCell.Width, titleCell.Height * 0.62f,
                    ClampF(unit * 0.068f, 10.5f, 24.0f), 9.0f, false);
                using (Font tf = new Font(fonts.DisplayFamily, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
                {
                    StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                    SizeF msz = g.MeasureString(prodName, tf, (int)titleCell.Width, wf);
                    float th = Math.Min(titleCell.Height * 0.65f, msz.Height + 2f);
                    g.DrawString(prodName, tf, tb, new RectangleF(titleCell.X, titleCell.Y, titleCell.Width, th + 2f), wf);

                    float subY = titleCell.Y + th + 3f;
                    if (!string.IsNullOrWhiteSpace(tagline) && subY + 8f < titleCell.Bottom)
                    {
                        float subH = Math.Max(9f, titleCell.Bottom - subY);
                        float subPx = FitFontSize(g, tagline, fonts.MonoFamily, FontStyle.Regular, titleCell.Width, subH,
                            ClampF(unit * 0.032f, 7.5f, 11.5f), 7.0f, false);
                        using (Font sf = new Font(fonts.MonoFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (SolidBrush sb = new SolidBrush(pal.TextMuted))
                        {
                            g.DrawString(tagline, sf, sb, new RectangleF(titleCell.X, subY, titleCell.Width, subH), wf);
                        }
                    }
                }

                // Bottom numbered 3-column spec cells (01 / 02 / 03)
                if (metrics.Count > 0 && specRowH > 0f)
                {
                    float rowY = inner.Bottom - specRowH;
                    g.DrawLine(gridPen, inner.X, rowY, inner.Right, rowY);
                    int count = Math.Min(3, metrics.Count);
                    float colW = inner.Width / count;

                    for (int i = 0; i < count; i++)
                    {
                        float cx = inner.X + i * colW;
                        if (i > 0) g.DrawLine(gridPen, cx, rowY, cx, inner.Bottom);

                        float cPad = Math.Max(4f, colW * 0.08f);
                        string numTag = "0" + (i + 1).ToString(CultureInfo.InvariantCulture);
                        float numPx = ClampF(unit * 0.028f, 7.0f, 10.0f);
                        float valPx = FitFontSize(g, metrics[i].Metric, fonts.MonoFamily, FontStyle.Bold, colW - cPad * 2f, specRowH * 0.40f,
                            ClampF(unit * 0.042f, 8.0f, 13.5f), 7.0f, true);
                        float lblPx = FitFontSize(g, metrics[i].Label, fonts.UiFamily, FontStyle.Regular, colW - cPad * 2f, specRowH * 0.30f,
                            ClampF(unit * 0.028f, 6.8f, 10.0f), 6.5f, true);

                        using (Font nf = new Font(fonts.MonoFamily, numPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (Font vf = new Font(fonts.MonoFamily, valPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (Font lf = new Font(fonts.UiFamily, lblPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
                        using (SolidBrush mb = new SolidBrush(pal.TextMuted))
                        {
                            StringFormat oneLine = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                            g.DrawString(numTag, nf, accentBrush, cx + cPad, rowY + 3f);
                            g.DrawString(metrics[i].Metric, vf, tb, new RectangleF(cx + cPad, rowY + specRowH * 0.32f, colW - cPad * 2f, specRowH * 0.38f), oneLine);
                            g.DrawString(metrics[i].Label, lf, mb, new RectangleF(cx + cPad, rowY + specRowH * 0.66f, colW - cPad * 2f, specRowH * 0.30f), oneLine);
                        }
                    }
                }
            }
        }

        // Archetype 6: Eco Kraft (Muji / utilitarian 1-2 ink organic paperboard craft)
        private static void PaintFrontEcoKraft(
            Graphics g,
            RectangleF panel,
            RectangleF inner,
            float unit,
            string categoryKey,
            string brand,
            string prodName,
            string model,
            string tagline,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            // Clean utilitarian ink outer border inset
            float inset = Math.Max(7f, unit * 0.042f);
            using (Pen inkPen = new Pen(pal.TextPrimary, Math.Max(1.0f, unit * 0.0045f)))
            {
                g.DrawRectangle(inkPen, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
            }

            // Stamp-boxed Brand header left + serial model right
            float headerH = Math.Max(18f, inner.Height * 0.092f);
            RectangleF headerRect = new RectangleF(inner.X, inner.Y + Math.Max(4f, unit * 0.014f), inner.Width, headerH);

            if (logoImg != null)
            {
                DrawBrandLockup(g, new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.48f, headerH),
                    brand, logoImg, pal.TextPrimary, fonts, false, StringAlignment.Near, unit * 0.056f);
            }
            else
            {
                float bPx = FitFontSize(g, brand.ToUpperInvariant(), fonts.DisplayFamily, FontStyle.Bold, headerRect.Width * 0.50f, headerH * 0.72f,
                    ClampF(unit * 0.052f, 9.0f, 17.0f), 8.0f, true);
                using (Font bf = new Font(fonts.DisplayFamily, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
                using (Pen stampPen = new Pen(pal.TextPrimary, 1.25f))
                {
                    SizeF bsz = g.MeasureString(brand.ToUpperInvariant(), bf);
                    float bw = Math.Min(headerRect.Width * 0.55f, bsz.Width + bPx * 0.95f);
                    float bh = bsz.Height + bPx * 0.36f;
                    RectangleF stamp = new RectangleF(headerRect.X, headerRect.Y + (headerH - bh) * 0.30f, bw, bh);
                    g.DrawRectangle(stampPen, stamp.X, stamp.Y, stamp.Width, stamp.Height);
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(brand.ToUpperInvariant(), bf, tb, stamp, sf);
                }
            }

            if (!string.IsNullOrWhiteSpace(model))
            {
                float mPx = ClampF(unit * 0.036f, 8.0f, 12.5f);
                using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(pal.TextMuted))
                {
                    StringFormat rsf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString("NO. " + model, mf, mb, new RectangleF(headerRect.X + headerRect.Width * 0.54f, headerRect.Y, headerRect.Width * 0.46f, headerH), rsf);
                }
            }

            // Framed quiet hero illustration bay
            float heroTop = headerRect.Bottom + inner.Height * 0.022f;
            float heroH = inner.Height * 0.47f;
            RectangleF heroRect = new RectangleF(inner.X, heroTop, inner.Width, heroH);
            using (Pen framePen = new Pen(pal.Hairline, 1.0f))
                g.DrawRectangle(framePen, heroRect.X, heroRect.Y, heroRect.Width, heroRect.Height);
            DrawHeroVisualStage(g, new RectangleF(heroRect.X + 4f, heroRect.Y + 4f, heroRect.Width - 8f, heroRect.Height - 8f),
                categoryKey, productImg, pal, fonts, "eco_kraft");

            // Utilitarian typography block + soy-ink eco badge footer
            float textTop = heroRect.Bottom + inner.Height * 0.028f;
            float ecoFootH = Math.Max(16f, unit * 0.075f);
            float copyBottom = inner.Bottom - ecoFootH;

            float titlePx = FitFontSize(g, prodName, fonts.DisplayFamily, FontStyle.Bold, inner.Width, Math.Max(16f, copyBottom - textTop - 12f),
                ClampF(unit * 0.068f, 10.5f, 24.0f), 9.5f, false);
            using (Font tf = new Font(fonts.DisplayFamily, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(pal.TextPrimary))
            {
                StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                SizeF msz = g.MeasureString(prodName, tf, (int)inner.Width, wf);
                float th = Math.Min(Math.Max(16f, copyBottom - textTop - 8f), msz.Height + 2f);
                g.DrawString(prodName, tf, tb, new RectangleF(inner.X, textTop, inner.Width, th + 2f), wf);

                float subY = textTop + th + 3f;
                if (!string.IsNullOrWhiteSpace(tagline) && subY + 8f < copyBottom)
                {
                    float subH = Math.Max(9f, copyBottom - subY);
                    float subPx = FitFontSize(g, tagline, fonts.UiFamily, FontStyle.Regular, inner.Width, subH,
                        ClampF(unit * 0.036f, 8.0f, 13.0f), 7.5f, false);
                    using (Font sf = new Font(fonts.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(pal.TextMuted))
                    {
                        g.DrawString(tagline, sf, sb, new RectangleF(inner.X, subY, inner.Width, subH), wf);
                    }
                }
            }

            // Eco sustainability footer stamp with crisp mini vector recycle symbol
            float footY = inner.Bottom - ecoFootH;
            using (Pen hp = new Pen(pal.Hairline, 0.9f))
                g.DrawLine(hp, inner.X, footY, inner.Right, footY);

            float icoSz = Math.Min(ecoFootH * 0.72f, 16f);
            PackagingCertIcons.DrawIconGdi(g, "recycle",
                new RectangleF(inner.X, footY + (ecoFootH - icoSz) * 0.55f, icoSz, icoSz), pal.ComplianceInk);

            string ecoNote = "100% RECYCLABLE PAPERBOARD · SOY INK";
            float ePx = FitFontSize(g, ecoNote, fonts.MonoFamily, FontStyle.Regular, inner.Width - icoSz - 8f, ecoFootH * 0.8f,
                ClampF(unit * 0.029f, 7.0f, 10.5f), 6.5f, true);
            using (Font ef = new Font(fonts.MonoFamily, ePx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush eb = new SolidBrush(pal.TextMuted))
            {
                StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(ecoNote, ef, eb, new RectangleF(inner.X + icoSz + 6f, footY + 1f, inner.Width - icoSz - 6f, ecoFootH - 1f), lsf);
            }
        }

        // ==================== BACK SPECIFICATION PANEL (Structured Grid + Real Cert Marks + EAN-13) ====================

        private static void PaintBackSpecPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            string archetype,
            ResolvedPalette pal,
            ResolvedFonts fonts)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float padX = Math.Max(10f, panel.Width * 0.080f);
            float padY = Math.Max(12f, panel.Height * 0.070f);
            RectangleF inner = new RectangleF(
                panel.X + padX,
                panel.Y + padY,
                Math.Max(12f, panel.Width - padX * 2f),
                Math.Max(12f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            // Subtle luxury or eco frame continuity on back panel
            if (archetype == "matte_luxury" || archetype == "eco_kraft")
            {
                float inset = Math.Max(6f, unit * 0.036f);
                Color fCol = archetype == "matte_luxury"
                    ? Color.FromArgb(100, pal.Accent.R, pal.Accent.G, pal.Accent.B) // plugin-lint: allow-canvas-color
                    : pal.Hairline;
                using (Pen fp = new Pen(fCol, 0.9f))
                    g.DrawRectangle(fp, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
            }

            string brand = ResolveBrand(brief, cat);
            string prodName = ResolveProductName(brief, cat);
            string model = ResolveModelCode(brief, cat);
            List<string> certIds = ResolveSelectedCertificationIds(brief);

            float yCur = inner.Y + Math.Max(3f, unit * 0.012f);

            // 1. Clean Masthead: small uppercase Brand + Model over Product Title
            float metaPx = ClampF(unit * 0.032f, 7.5f, 11.5f);
            using (Font mf = new Font(fonts.MonoFamily, metaPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush mb = new SolidBrush(archetype == "swiss_minimal" ? pal.TextMuted : pal.Accent))
            {
                string topMeta = brand.ToUpperInvariant() + (string.IsNullOrWhiteSpace(model) ? "" : ("  /  " + model.ToUpperInvariant()));
                g.DrawString(topMeta, mf, mb, new RectangleF(inner.X, yCur, inner.Width, metaPx * 1.4f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += metaPx * 1.55f;
            }

            float headPx = FitFontSize(g, prodName, fonts.DisplayFamily, FontStyle.Bold, inner.Width, Math.Max(14f, inner.Height * 0.085f),
                ClampF(unit * 0.058f, 10.0f, 20.0f), 8.5f, true);
            using (Font hf = new Font(fonts.DisplayFamily, headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
            using (Pen rule = new Pen(pal.Hairline, 1.0f))
            {
                g.DrawString(prodName, hf, fg, new RectangleF(inner.X, yCur, inner.Width, headPx * 1.45f),
                    new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                yCur += headPx * 1.52f;
                g.DrawLine(rule, inner.X, yCur, inner.Right, yCur);
                yCur += Math.Max(7f, unit * 0.030f);
            }

            // Compute exact shared compliance + barcode footer rectangle
            RectangleF footerArea = ComputeBackFooterRect(panel);
            float contentBottom = footerArea.Y - Math.Max(6f, unit * 0.025f);

            float sectionPx = ClampF(unit * 0.031f, 7.5f, 11.0f);
            float bodyPx = ClampF(unit * 0.039f, 8.0f, 13.5f);
            float specPx = ClampF(unit * 0.034f, 7.5f, 12.0f);

            using (Font secFont = new Font(fonts.MonoFamily, sectionPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font bodyFont = new Font(fonts.UiFamily, bodyPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font specKeyFont = new Font(fonts.UiFamily, specPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font specValFont = new Font(fonts.UiFamily, specPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
            using (SolidBrush secBrush = new SolidBrush(pal.TextSecondary))
            using (SolidBrush muted = new SolidBrush(pal.TextMuted))
            using (SolidBrush accent = new SolidBrush(pal.Accent))
            using (Pen hairline = new Pen(pal.Hairline, 0.85f))
            {
                // 2. Structured Key Features Section
                List<string> points = brief.GetSellingPointLines();
                float specSectionMinH = Math.Max(46f, inner.Height * 0.25f);
                float featuresMaxBottom = contentBottom - specSectionMinH;

                if (points.Count > 0 && yCur + bodyPx * 2.2f < featuresMaxBottom)
                {
                    string featLabel = archetype == "industrial_grid" ? "01 / KEY FEATURES" : "KEY FEATURES  ·  核心亮点";
                    g.DrawString(featLabel, secFont, accent, inner.X, yCur);
                    yCur += sectionPx * 1.65f;

                    for (int i = 0; i < points.Count && i < 4; i++)
                    {
                        float availLineH = featuresMaxBottom - yCur;
                        if (availLineH < bodyPx * 1.35f)
                            break;

                        float markerW = Math.Max(14f, bodyPx * 1.55f);
                        if (archetype == "industrial_grid" || archetype == "gaming_cyber")
                        {
                            string idxTxt = "0" + (i + 1).ToString(CultureInfo.InvariantCulture);
                            g.DrawString(idxTxt, secFont, accent, inner.X, yCur + (bodyPx - sectionPx) * 0.35f);
                        }
                        else
                        {
                            float dSz = Math.Max(3.6f, bodyPx * 0.34f);
                            g.FillEllipse(accent, inner.X + 1f, yCur + bodyPx * 0.48f - dSz * 0.5f, dSz, dSz);
                            markerW = dSz + Math.Max(6f, bodyPx * 0.55f);
                        }

                        float maxItemH = Math.Min(availLineH, bodyPx * 2.75f);
                        RectangleF txtRect = new RectangleF(inner.X + markerW, yCur, inner.Width - markerW, maxItemH);
                        StringFormat wf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
                        SizeF msz = g.MeasureString(points[i], bodyFont, (int)txtRect.Width, wf);
                        float h = Math.Min(maxItemH, msz.Height + 1f);
                        g.DrawString(points[i], bodyFont, fg, new RectangleF(txtRect.X, txtRect.Y, txtRect.Width, h + 1f), wf);
                        yCur += h + Math.Max(4f, bodyPx * 0.36f);
                    }
                    yCur += Math.Max(4f, unit * 0.018f);
                }

                // 3. Structured 2-Column Technical Specifications Table
                string specRaw = string.IsNullOrWhiteSpace(brief.SpecSummary) ? cat.DefaultSpecSummary : brief.SpecSummary.Trim();
                List<SpecPair> pairs = ParseSpecPairs(specRaw);
                if (pairs.Count > 0 && yCur + sectionPx * 3.0f < contentBottom)
                {
                    string specLabel = archetype == "industrial_grid" ? "02 / SPECIFICATIONS" : "SPECIFICATIONS  ·  产品规格";
                    g.DrawString(specLabel, secFont, accent, inner.X, yCur);
                    yCur += sectionPx * 1.65f;

                    float maxTableH = Math.Max(20f, contentBottom - yCur);
                    float tPadX = (archetype == "swiss_minimal" || archetype == "eco_kraft") ? 2f : Math.Max(8f, unit * 0.032f);
                    float tPadY = Math.Max(6f, unit * 0.024f);
                    bool twoCol = pairs.Count >= 4 && inner.Width >= 150f;
                    int cols = twoCol ? 2 : 1;
                    int rows = (pairs.Count + cols - 1) / cols;
                    float availRowsH = Math.Max(12f, maxTableH - tPadY * 2f);
                    float idealRowH = Math.Max(specPx * 2.15f, unit * 0.072f);
                    float rowH = Math.Min(idealRowH, availRowsH / Math.Max(1, rows));
                    if (rowH < specPx * 1.22f)
                    {
                        rows = Math.Max(1, (int)(availRowsH / (specPx * 1.28f)));
                        rowH = availRowsH / rows;
                    }

                    // Hug actual spec rows cleanly (zero giant empty gray dead space!)
                    float actualTableH = Math.Min(maxTableH, tPadY * 2f + rows * rowH);
                    RectangleF tableBox = new RectangleF(inner.X, yCur, inner.Width, actualTableH);

                    if (archetype != "swiss_minimal" && archetype != "eco_kraft")
                    {
                        using (SolidBrush cardBg = new SolidBrush(pal.CardSurface))
                        using (Pen cardBd = new Pen(pal.CardBorder, 0.9f))
                        {
                            FillRoundedRect(g, cardBg, tableBox, 5f);
                            DrawRoundedRect(g, cardBd, tableBox, 5f);
                        }
                    }
                    else
                    {
                        g.DrawLine(hairline, tableBox.X, tableBox.Y, tableBox.Right, tableBox.Y);
                    }

                    float colGap = twoCol ? Math.Max(10f, unit * 0.04f) : 0f;
                    float colW = (tableBox.Width - tPadX * 2f - colGap * (cols - 1)) / cols;
                    StringFormat clipFmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };

                    for (int r = 0; r < rows; r++)
                    {
                        float ry = tableBox.Y + tPadY + r * rowH;
                        if (r > 0)
                            g.DrawLine(hairline, tableBox.X + tPadX, ry, tableBox.Right - tPadX, ry);

                        for (int c = 0; c < cols; c++)
                        {
                            int idx = r * cols + c;
                            if (idx >= pairs.Count) break;
                            SpecPair sp = pairs[idx];
                            float cx = tableBox.X + tPadX + c * (colW + colGap);

                            if (!string.IsNullOrEmpty(sp.Key))
                            {
                                float kW = Math.Min(colW * 0.44f, g.MeasureString(sp.Key, specKeyFont).Width + 4f);
                                g.DrawString(sp.Key, specKeyFont, muted, new RectangleF(cx, ry, kW, rowH), clipFmt);
                                g.DrawString(sp.Value, specValFont, secBrush, new RectangleF(cx + kW + 3f, ry, Math.Max(10f, colW - kW - 3f), rowH), clipFmt);
                            }
                            else
                            {
                                g.DrawString(sp.Value, specValFont, secBrush, new RectangleF(cx, ry, colW, rowH), clipFmt);
                            }
                        }
                    }

                    // Understated studio colophon below spec table if generous room remains
                    float afterTableY = tableBox.Bottom + Math.Max(10f, unit * 0.04f);
                    if (contentBottom - afterTableY > sectionPx * 2.4f)
                    {
                        string colophon = "DESIGNED BY " + brand.ToUpperInvariant() + " STUDIO  ·  QUALITY ASSURED";
                        g.DrawString(colophon, secFont, muted, new RectangleF(inner.X, contentBottom - sectionPx * 1.6f, inner.Width, sectionPx * 1.5f),
                            new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter });
                    }
                }

                // 4. Bottom Compliance Vector Icons + Print-Ready EAN-13 Barcode
                g.DrawLine(hairline, inner.X, footerArea.Y - 4f, inner.Right, footerArea.Y - 4f);
                DrawBackComplianceAndBarcode(g, panel, footerArea, brief, certIds, pal, fonts);
            }

            g.Restore(st);
        }

        private static void DrawBackComplianceAndBarcode(
            Graphics g,
            RectangleF panel,
            RectangleF footerArea,
            PackagingBrief brief,
            List<string> certIds,
            ResolvedPalette pal,
            ResolvedFonts fonts)
        {
            if (footerArea.Width < 36f || footerArea.Height < 18f)
                return;

            // Left: Authentic Vector Certification Icons via PackagingCertIcons.DrawIconGdi (aligned with SVG mm coordinates!)
            if (certIds != null && certIds.Count > 0)
            {
                List<CertIconSlot> slots = ComputeBackComplianceIconSlots(
                    panel.X, panel.Y, panel.Width, panel.Height, certIds);
                for (int i = 0; i < slots.Count; i++)
                {
                    CertIconSlot slot = slots[i];
                    PackagingCertIcons.DrawIconGdi(g, slot.IconId,
                        new RectangleF((float)slot.X, (float)slot.Y, (float)slot.W, (float)slot.H),
                        pal.ComplianceInk);
                }
            }
            else
            {
                // Clean minimal origin/brand colophon when user chose 0 certification icons
                float fPx = ClampF(footerArea.Height * 0.24f, 7.5f, 11.0f);
                string colophon = ((brief.BrandName ?? "").Trim() + "  ·  " + (brief.ModelCode ?? "").Trim()).Trim().Trim('·', ' ');
                if (!string.IsNullOrEmpty(colophon))
                {
                    using (Font cf = new Font(fonts.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush cb = new SolidBrush(pal.TextMuted))
                    {
                        StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                        g.DrawString(colophon, cf, cb, new RectangleF(footerArea.X, footerArea.Y, footerArea.Width * 0.52f, footerArea.Height - 2f), lsf);
                    }
                }
            }

            // Right: Crisp Authentic EAN-13 Barcode Plate
            float bcW = Math.Min(footerArea.Width * 0.39f, Math.Max(54f, footerArea.Height * 1.95f));
            float bcH = Math.Min(footerArea.Height, Math.Max(26f, bcW * 0.56f));
            RectangleF bcBox = new RectangleF(footerArea.Right - bcW, footerArea.Bottom - bcH, bcW, bcH);
            DrawAuthenticEan13Barcode(g, bcBox, brief, fonts, pal);
        }

        private static void DrawAuthenticEan13Barcode(
            Graphics g,
            RectangleF bcBox,
            PackagingBrief brief,
            ResolvedFonts fonts,
            ResolvedPalette pal)
        {
            string digits = BuildDeterministicEan13Digits(brief);
            string bits = EncodeEan13Modules(digits); // 95 binary modules

            using (SolidBrush whitePlate = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) // plugin-lint: allow-canvas-color
            using (Pen plateBorder = new Pen(pal.IsDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(35, 18, 24, 34), 0.75f)) // plugin-lint: allow-canvas-color
            using (SolidBrush blackInk = new SolidBrush(Color.FromArgb(255, 16, 18, 22))) // plugin-lint: allow-canvas-color
            {
                g.FillRectangle(whitePlate, bcBox);
                g.DrawRectangle(plateBorder, bcBox.X, bcBox.Y, bcBox.Width, bcBox.Height);

                float padTop = Math.Max(3f, bcBox.Height * 0.09f);
                float numH = ClampF(bcBox.Height * 0.25f, 8.0f, 15.0f);
                float barH = Math.Max(6f, bcBox.Height - padTop - numH - 2f);
                float guardH = barH + numH * 0.30f;

                // EAN-13 quiet zones: 11 modules left (holds leading digit), 95 bar modules, 7 modules right => 113 total
                float totalMods = 113f;
                float modW = (bcBox.Width - 4f) / totalMods;
                float startX = bcBox.X + 2f + 11f * modW;

                for (int m = 0; m < bits.Length; m++)
                {
                    if (bits[m] != '1') continue;
                    bool isGuard = (m < 3) || (m >= 45 && m < 50) || (m >= 92);
                    float h = isGuard ? guardH : barH;
                    g.FillRectangle(blackInk, startX + m * modW, bcBox.Y + padTop, Math.Max(0.75f, modW * 0.96f), h);
                }

                // Authentic 1 - 6 - 6 EAN-13 human-readable numerals
                float digitPx = ClampF(numH * 0.80f, 6.5f, 11.5f);
                using (Font df = new Font(fonts.MonoFamily, digitPx, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    float dy = bcBox.Bottom - numH;
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                    g.DrawString(digits.Substring(0, 1), df, blackInk, new RectangleF(bcBox.X + 1f, dy, 11f * modW, numH), csf);
                    g.DrawString(digits.Substring(1, 6), df, blackInk, new RectangleF(startX + 3f * modW, dy, 42f * modW, numH), csf);
                    g.DrawString(digits.Substring(7, 6), df, blackInk, new RectangleF(startX + 50f * modW, dy, 42f * modW, numH), csf);
                }
            }
        }

        // ==================== SIDE PANELS (Left KPI Stack / Right Vertical Spine) ====================

        private static void PaintSidePanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            string archetype,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            bool isLeft)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float padX = Math.Max(6f, panel.Width * 0.12f);
            float padY = Math.Max(10f, panel.Height * 0.075f);
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(8f, panel.Width - padX * 2f), Math.Max(8f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            string brand = ResolveBrand(brief, cat);
            string prodName = ResolveProductName(brief, cat);
            string model = ResolveModelCode(brief, cat);
            List<HighlightMetric> metrics = ExtractHighlightMetrics(brief, cat);

            // Subtle archetype edge accent line
            if (archetype == "gaming_cyber" || archetype == "modern_tech")
            {
                using (SolidBrush accent = new SolidBrush(pal.Accent))
                {
                    float sw = Math.Max(2.5f, panel.Width * 0.042f);
                    g.FillRectangle(accent, isLeft ? panel.X : (panel.Right - sw), panel.Y + panel.Height * 0.12f, sw, panel.Height * 0.18f);
                }
            }
            else if (archetype == "matte_luxury")
            {
                float inset = Math.Max(5f, unit * 0.06f);
                using (Pen fp = new Pen(Color.FromArgb(95, pal.Accent.R, pal.Accent.G, pal.Accent.B), 0.85f)) // plugin-lint: allow-canvas-color
                    g.DrawRectangle(fp, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
            }
            else if (archetype == "industrial_grid")
            {
                // Subtle millimeter ruler ticks along side edge
                using (Pen tp = new Pen(pal.Hairline, 0.85f))
                {
                    float tickX = isLeft ? (panel.X + 4f) : (panel.Right - 4f);
                    float dir = isLeft ? 1f : -1f;
                    int idx = 0;
                    for (float ty = inner.Y; ty <= inner.Bottom; ty += Math.Max(7f, inner.Height / 28f))
                    {
                        float len = (idx % 5 == 0) ? 7f : 3.5f;
                        g.DrawLine(tp, tickX, ty, tickX + dir * len, ty);
                        idx++;
                    }
                }
            }

            bool isTallNarrow = panel.Width < panel.Height * 0.68f;

            if (isLeft)
            {
                // LEFT SIDE: Clean Brand top + 3 spacious stacked Metric Highlights + Model tag at bottom
                float brandPx = FitFontSize(g, brand.ToUpperInvariant(), fonts.DisplayFamily, FontStyle.Bold, inner.Width, Math.Max(14f, inner.Height * 0.08f),
                    ClampF(unit * 0.125f, 8.5f, 15.0f), 7.5f, true);
                using (Font bf = new Font(fonts.DisplayFamily, brandPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
                using (SolidBrush muted = new SolidBrush(pal.TextMuted))
                using (SolidBrush accent = new SolidBrush(pal.Accent))
                using (Pen rule = new Pen(pal.Hairline, 0.9f))
                {
                    StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(brand.ToUpperInvariant(), bf, fg, new RectangleF(inner.X, inner.Y + 4f, inner.Width, brandPx * 1.5f), csf);

                    float accentY = inner.Y + brandPx * 1.9f + 4f;
                    float barW = Math.Min(inner.Width * 0.36f, 22f);
                    g.FillRectangle(accent, inner.X + (inner.Width - barW) * 0.5f, accentY, barW, 2.0f);

                    // Stacked metric blocks (up to 3 crisp highlights)
                    float stackTop = accentY + Math.Max(12f, inner.Height * 0.07f);
                    float modelZoneH = Math.Max(20f, inner.Height * 0.10f);
                    float stackH = Math.Max(20f, inner.Bottom - modelZoneH - stackTop);
                    int count = Math.Min(3, metrics.Count);

                    if (count > 0 && stackH > 40f)
                    {
                        float slotH = Math.Min(stackH / count, Math.Max(36f, unit * 0.62f));
                        float totalUsedH = slotH * count;
                        float startY = stackTop + (stackH - totalUsedH) * 0.45f;

                        for (int i = 0; i < count; i++)
                        {
                            float sy = startY + i * slotH;
                            if (i > 0)
                                g.DrawLine(rule, inner.X + inner.Width * 0.22f, sy, inner.Right - inner.Width * 0.22f, sy);

                            float valPx = FitFontSize(g, metrics[i].Metric, fonts.DisplayFamily, FontStyle.Bold, inner.Width, slotH * 0.46f,
                                ClampF(unit * 0.16f, 10.0f, 20.0f), 8.0f, true);
                            float lblPx = FitFontSize(g, metrics[i].Label, fonts.UiFamily, FontStyle.Regular, inner.Width, slotH * 0.32f,
                                ClampF(unit * 0.095f, 7.5f, 12.0f), 7.0f, true);

                            using (Font vf = new Font(fonts.DisplayFamily, valPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            using (Font lf = new Font(fonts.UiFamily, lblPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            {
                                g.DrawString(metrics[i].Metric, vf, archetype == "gaming_cyber" ? accent : fg,
                                    new RectangleF(inner.X, sy + slotH * 0.14f, inner.Width, slotH * 0.44f), csf);
                                g.DrawString(metrics[i].Label, lf, muted,
                                    new RectangleF(inner.X, sy + slotH * 0.56f, inner.Width, slotH * 0.32f), csf);
                            }
                        }
                    }

                    // Bottom model code pill
                    if (!string.IsNullOrWhiteSpace(model))
                    {
                        float mPx = FitFontSize(g, model, fonts.MonoFamily, FontStyle.Bold, inner.Width - 6f, modelZoneH * 0.6f,
                            ClampF(unit * 0.095f, 7.5f, 12.0f), 7.0f, true);
                        using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            float tagH = mPx * 1.75f;
                            RectangleF tagRect = new RectangleF(inner.X, inner.Bottom - tagH, inner.Width, tagH);
                            using (SolidBrush cBg = new SolidBrush(pal.CardSurface))
                                FillRoundedRect(g, cBg, tagRect, 3.5f);
                            g.DrawString(model, mf, accent, tagRect, csf);
                        }
                    }
                }
            }
            else
            {
                // RIGHT SIDE: Classic Apple/Sony/B&O rotated vertical editorial spine!
                if (isTallNarrow)
                {
                    float spineAvailLen = inner.Height * 0.72f;
                    string spineText = brand.ToUpperInvariant() + "   —   " + prodName;
                    float spinePx = FitFontSize(g, spineText, fonts.DisplayFamily, FontStyle.Bold, spineAvailLen, inner.Width * 0.52f,
                        ClampF(unit * 0.145f, 9.0f, 18.0f), 8.0f, true);

                    GraphicsState rotState = g.Save();
                    try
                    {
                        float cx = inner.X + inner.Width * 0.5f;
                        float cy = inner.Y + inner.Height * 0.46f;
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(90f);

                        using (Font sf = new Font(fonts.DisplayFamily, spinePx, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
                        {
                            StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                            g.DrawString(spineText, sf, fg, new RectangleF(-spineAvailLen * 0.5f, -inner.Width * 0.45f, spineAvailLen, inner.Width * 0.90f), csf);
                        }
                    }
                    finally
                    {
                        g.Restore(rotState);
                    }

                    // Bottom horizontal edition / model micro-stamp
                    if (!string.IsNullOrWhiteSpace(model))
                    {
                        float mPx = FitFontSize(g, model, fonts.MonoFamily, FontStyle.Regular, inner.Width, 16f,
                            ClampF(unit * 0.09f, 7.5f, 11.5f), 7.0f, true);
                        using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (SolidBrush mb = new SolidBrush(pal.TextMuted))
                        using (Pen hp = new Pen(pal.Hairline, 0.85f))
                        {
                            float footY = inner.Bottom - mPx * 1.9f;
                            g.DrawLine(hp, inner.X + inner.Width * 0.2f, footY - 4f, inner.Right - inner.Width * 0.2f, footY - 4f);
                            StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                            g.DrawString(model, mf, mb, new RectangleF(inner.X, footY, inner.Width, mPx * 1.8f), csf);
                        }
                    }
                }
                else
                {
                    // Wide side panel: clean centered horizontal Brand + Product Name + Model
                    float bPx = FitFontSize(g, brand.ToUpperInvariant(), fonts.DisplayFamily, FontStyle.Bold, inner.Width, inner.Height * 0.26f,
                        ClampF(unit * 0.12f, 9.0f, 18.0f), 8.0f, true);
                    float pPx = FitFontSize(g, prodName, fonts.UiFamily, FontStyle.Regular, inner.Width, inner.Height * 0.30f,
                        ClampF(unit * 0.09f, 8.0f, 14.0f), 7.5f, false);
                    using (Font bf = new Font(fonts.DisplayFamily, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Font pf = new Font(fonts.UiFamily, pPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
                    using (SolidBrush muted = new SolidBrush(pal.TextMuted))
                    {
                        StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
                        g.DrawString(brand.ToUpperInvariant(), bf, fg, new RectangleF(inner.X, inner.Y + inner.Height * 0.22f, inner.Width, inner.Height * 0.26f), csf);
                        g.DrawString(prodName, pf, muted, new RectangleF(inner.X, inner.Y + inner.Height * 0.50f, inner.Width, inner.Height * 0.30f), csf);
                    }
                }
            }

            g.Restore(st);
        }

        // ==================== TOP LID & BOTTOM FLAP (Restrained Luxury Proportions) ====================

        private static void PaintTopFlapPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            string archetype,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image logoImg)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            string brand = ResolveBrand(brief, cat);
            string model = ResolveModelCode(brief, cat);

            // Subtle luxury hairline border on top lid (kept cleanly inside fold area)
            if (archetype == "matte_luxury")
            {
                float insetX = Math.Max(7f, panel.Width * 0.065f);
                float insetY = Math.Max(7f, panel.Height * 0.14f);
                using (Pen fp = new Pen(Color.FromArgb(100, pal.Accent.R, pal.Accent.G, pal.Accent.B), 0.85f)) // plugin-lint: allow-canvas-color
                    g.DrawRectangle(fp, panel.X + insetX, panel.Y + insetY, panel.Width - insetX * 2f, panel.Height - insetY * 2f);
            }

            // Constrain logo/wordmark to calm modest retail proportions (max 44% width, 30% height!)
            RectangleF markBox = new RectangleF(
                panel.X + panel.Width * 0.28f,
                panel.Y + panel.Height * 0.34f,
                panel.Width * 0.44f,
                panel.Height * 0.30f);

            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, markBox, true);
                g.DrawImage(logoImg, fit);
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                float fontPx = FitFontSize(g, brand.ToUpperInvariant(), fonts.DisplayFamily, FontStyle.Bold, markBox.Width, markBox.Height,
                    ClampF(Math.Min(panel.Height * 0.22f, panel.Width * 0.075f), 8.5f, 16.5f), 8.0f, true);
                using (Font f = new Font(fonts.DisplayFamily, fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(archetype == "matte_luxury" ? pal.Accent : pal.TextPrimary))
                {
                    DrawTrackedString(g, brand.ToUpperInvariant(), f, fg,
                        panel.X + panel.Width * 0.12f,
                        panel.Y + (panel.Height - fontPx) * 0.44f,
                        Math.Max(1.4f, fontPx * 0.22f),
                        StringAlignment.Center,
                        panel.Width * 0.76f);
                }

                // Tiny refined accent rule below brand on taller lids
                if (panel.Height > 44f)
                {
                    float ruleY = panel.Y + panel.Height * 0.64f;
                    float ruleW = Math.Min(panel.Width * 0.14f, 26f);
                    using (SolidBrush ab = new SolidBrush(pal.Accent))
                        g.FillRectangle(ab, panel.X + (panel.Width - ruleW) * 0.5f, ruleY, ruleW, 1.8f);

                    if (!string.IsNullOrWhiteSpace(model) && panel.Height > 66f)
                    {
                        float mPx = ClampF(panel.Height * 0.11f, 7.5f, 10.5f);
                        using (Font mf = new Font(fonts.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (SolidBrush mb = new SolidBrush(pal.TextMuted))
                        {
                            StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                            g.DrawString(model, mf, mb, new RectangleF(panel.X + panel.Width * 0.2f, ruleY + 4f, panel.Width * 0.6f, mPx * 1.5f), csf);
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
            string archetype,
            ResolvedPalette pal,
            ResolvedFonts fonts)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            string brand = ResolveBrand(brief, cat).ToUpperInvariant();
            string model = ResolveModelCode(brief, cat);
            string text = string.IsNullOrWhiteSpace(model) ? brand : (brand + "  ·  " + model);

            if (!string.IsNullOrWhiteSpace(text))
            {
                float fontPx = FitFontSize(g, text, fonts.MonoFamily, FontStyle.Regular, panel.Width * 0.76f, panel.Height * 0.28f,
                    ClampF(Math.Min(panel.Height * 0.18f, panel.Width * 0.055f), 7.5f, 12.0f), 7.0f, true);
                using (Font f = new Font(fonts.MonoFamily, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush muted = new SolidBrush(pal.TextMuted))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(text, f, muted, panel, sf);
                }
            }

            g.Restore(st);
        }

        // ==================== STUDIO PRODUCT HERO STAGE & HIGH-CRAFT VECTOR ILLUSTRATIONS ====================

        private static void DrawHeroVisualStage(
            Graphics g,
            RectangleF heroRect,
            string categoryKey,
            Image productImg,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            string archetype)
        {
            float cx = heroRect.X + heroRect.Width * 0.5f;
            float cy = heroRect.Y + heroRect.Height * 0.5f;

            // Archetype-specific studio lighting backdrop behind hero
            if (archetype == "gaming_cyber")
            {
                float rx = heroRect.Width * 0.46f;
                float ry = heroRect.Height * 0.46f;
                if (rx > 10f && ry > 10f)
                {
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                        using (PathGradientBrush pgb = new PathGradientBrush(gp))
                        {
                            pgb.CenterColor = Color.FromArgb(pal.IsDark ? 78 : 48, pal.Accent.R, pal.Accent.G, pal.Accent.B); // plugin-lint: allow-canvas-color
                            pgb.SurroundColors = new Color[] { Color.FromArgb(0, pal.Accent.R, pal.Accent.G, pal.Accent.B) }; // plugin-lint: allow-canvas-color
                            g.FillPath(pgb, gp);
                        }
                    }
                    float ringR = Math.Min(heroRect.Width, heroRect.Height) * 0.40f;
                    using (Pen ringPen = new Pen(Color.FromArgb(46, pal.Accent.R, pal.Accent.G, pal.Accent.B), 1.0f)) // plugin-lint: allow-canvas-color
                        g.DrawEllipse(ringPen, cx - ringR, cy - ringR, ringR * 2f, ringR * 2f);
                }
            }
            else if (archetype == "matte_luxury" || archetype == "modern_tech")
            {
                float rx = heroRect.Width * 0.42f;
                float ry = heroRect.Height * 0.42f;
                if (rx > 10f && ry > 10f)
                {
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                        using (PathGradientBrush pgb = new PathGradientBrush(gp))
                        {
                            pgb.CenterColor = Color.FromArgb(pal.IsDark ? 34 : 26, pal.Accent.R, pal.Accent.G, pal.Accent.B); // plugin-lint: allow-canvas-color
                            pgb.SurroundColors = new Color[] { Color.FromArgb(0, pal.Accent.R, pal.Accent.G, pal.Accent.B) }; // plugin-lint: allow-canvas-color
                            g.FillPath(pgb, gp);
                        }
                    }
                }
            }

            if (productImg != null)
            {
                RectangleF paddedHero = new RectangleF(
                    heroRect.X + heroRect.Width * 0.06f,
                    heroRect.Y + heroRect.Height * 0.04f,
                    heroRect.Width * 0.88f,
                    heroRect.Height * 0.86f);
                RectangleF fit = ComputeAspectFitRect(productImg.Width, productImg.Height, paddedHero, true);

                // Soft layered studio cast shadow beneath attached product photo
                DrawSoftContactShadow(g, fit.X + fit.Width * 0.5f, fit.Bottom + Math.Max(2f, heroRect.Height * 0.02f),
                    fit.Width * 0.72f, Math.Max(6f, heroRect.Height * 0.07f), pal.IsDark);

                g.DrawImage(productImg, fit);
            }
            else
            {
                DrawCategoryHeroIllustration(g, heroRect, categoryKey, pal, fonts);
            }
        }

        private static void DrawSoftContactShadow(Graphics g, float cx, float cy, float w, float h, bool isDark)
        {
            if (w < 6f || h < 3f) return;
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - w * 0.5f, cy - h * 0.5f, w, h);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(isDark ? 115 : 46, 0, 0, 0); // plugin-lint: allow-canvas-color
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, 0, 0, 0) }; // plugin-lint: allow-canvas-color
                    g.FillPath(pgb, gp);
                }
            }
        }

        private static void DrawCategoryHeroIllustration(Graphics g, RectangleF heroRect, string categoryKey, ResolvedPalette pal, ResolvedFonts fonts)
        {
            float cx = heroRect.X + heroRect.Width * 0.5f;
            float cy = heroRect.Y + heroRect.Height * 0.49f;
            float s = Math.Min(heroRect.Width, heroRect.Height) * 0.78f;
            if (s < 18f) return;

            Color bodyHi = pal.IsDark
                ? Color.FromArgb(255, 68, 76, 94)    // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color
            Color bodyMid = pal.IsDark
                ? Color.FromArgb(255, 38, 44, 58)    // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 238, 242, 248); // plugin-lint: allow-canvas-color
            Color bodyLo = pal.IsDark
                ? Color.FromArgb(255, 20, 24, 34)    // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 212, 220, 232); // plugin-lint: allow-canvas-color
            Color strokeCol = pal.IsDark
                ? Color.FromArgb(170, 148, 164, 192) // plugin-lint: allow-canvas-color
                : Color.FromArgb(165, 76, 88, 108);  // plugin-lint: allow-canvas-color
            Color specLight = Color.FromArgb(pal.IsDark ? 72 : 185, 255, 255, 255); // plugin-lint: allow-canvas-color
            Color darkRecess = Color.FromArgb(240, 18, 22, 30); // plugin-lint: allow-canvas-color

            float lw = Math.Max(1.1f, s * 0.015f);

            // Realistic grounded ambient shadow
            DrawSoftContactShadow(g, cx, cy + s * 0.41f, s * 0.78f, s * 0.15f, pal.IsDark);

            using (LinearGradientBrush bodyGrad = new LinearGradientBrush(
                new RectangleF(cx - s * 0.5f, cy - s * 0.5f, s, s), bodyHi, bodyLo, 138f))
            using (Pen rimPen = new Pen(strokeCol, lw))
            using (Pen specPen = new Pen(specLight, lw * 1.1f))
            using (Pen accentPen = new Pen(pal.Accent, lw * 1.35f))
            using (SolidBrush accentBrush = new SolidBrush(pal.Accent))
            using (SolidBrush recessBrush = new SolidBrush(darkRecess))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { bodyHi, bodyMid, bodyLo };
                cb.Positions = new float[] { 0f, 0.45f, 1f };
                bodyGrad.InterpolationColors = cb;

                if (categoryKey == "earbuds")
                {
                    // Pebble charging case (sculpted studio lighting + hinge lip + glowing status LED)
                    RectangleF caseRect = new RectangleF(cx - s * 0.34f, cy - s * 0.04f, s * 0.68f, s * 0.43f);
                    FillRoundedRect(g, bodyGrad, caseRect, s * 0.17f);
                    // Upper glossy studio dome specular sheen
                    using (LinearGradientBrush sheen = new LinearGradientBrush(
                        new RectangleF(caseRect.X, caseRect.Y, caseRect.Width, caseRect.Height * 0.45f),
                        Color.FromArgb(pal.IsDark ? 55 : 170, 255, 255, 255), // plugin-lint: allow-canvas-color
                        Color.FromArgb(0, 255, 255, 255), 90f)) // plugin-lint: allow-canvas-color
                    {
                        FillRoundedRect(g, sheen, new RectangleF(caseRect.X + s * 0.04f, caseRect.Y + s * 0.02f, caseRect.Width - s * 0.08f, caseRect.Height * 0.34f), s * 0.12f);
                    }
                    DrawRoundedRect(g, rimPen, caseRect, s * 0.17f);

                    // Crisp lid parting seam + ergonomic thumb notch
                    float seamY = caseRect.Y + caseRect.Height * 0.35f;
                    g.DrawLine(rimPen, caseRect.X + s * 0.02f, seamY, caseRect.Right - s * 0.02f, seamY);
                    using (SolidBrush notch = new SolidBrush(Color.FromArgb(pal.IsDark ? 120 : 80, strokeCol.R, strokeCol.G, strokeCol.B))) // plugin-lint: allow-canvas-color
                        FillRoundedRect(g, notch, new RectangleF(cx - s * 0.09f, seamY - s * 0.014f, s * 0.18f, s * 0.028f), s * 0.014f);

                    // Glowing charging LED indicator + soft halo
                    using (SolidBrush ledGlow = new SolidBrush(Color.FromArgb(70, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                        g.FillEllipse(ledGlow, cx - s * 0.042f, caseRect.Y + caseRect.Height * 0.56f - s * 0.042f, s * 0.084f, s * 0.084f);
                    g.FillEllipse(accentBrush, cx - s * 0.020f, caseRect.Y + caseRect.Height * 0.56f - s * 0.020f, s * 0.040f, s * 0.040f);

                    // Twin floating sculpted TWS earbuds above case
                    DrawSculptedEarbud(g, cx - s * 0.20f, cy - s * 0.25f, s * 0.28f, true, bodyGrad, rimPen, specPen, recessBrush, accentBrush);
                    DrawSculptedEarbud(g, cx + s * 0.20f, cy - s * 0.25f, s * 0.28f, false, bodyGrad, rimPen, specPen, recessBrush, accentBrush);
                }
                else if (categoryKey == "mouse")
                {
                    // Sculpted aerodynamic ultralight gaming mouse with tapered waist & recessed scroll wheel
                    float mw = s * 0.52f;
                    float mh = s * 0.84f;
                    float mx = cx - mw * 0.5f;
                    float my = cy - mh * 0.50f;

                    using (GraphicsPath mousePath = new GraphicsPath())
                    {
                        mousePath.AddBezier(cx, my, cx + mw * 0.44f, my, cx + mw * 0.52f, my + mh * 0.22f, cx + mw * 0.46f, my + mh * 0.48f);
                        mousePath.AddBezier(cx + mw * 0.46f, my + mh * 0.48f, cx + mw * 0.44f, my + mh * 0.72f, cx + mw * 0.48f, my + mh * 0.98f, cx, my + mh);
                        mousePath.AddBezier(cx, my + mh, cx - mw * 0.48f, my + mh * 0.98f, cx - mw * 0.44f, my + mh * 0.72f, cx - mw * 0.46f, my + mh * 0.48f);
                        mousePath.AddBezier(cx - mw * 0.46f, my + mh * 0.48f, cx - mw * 0.52f, my + mh * 0.22f, cx - mw * 0.44f, my, cx, my);
                        mousePath.CloseFigure();

                        // Subtle neon ambient underglow on dark themes
                        if (pal.IsDark)
                        {
                            using (Pen glow = new Pen(Color.FromArgb(65, pal.Accent.R, pal.Accent.G, pal.Accent.B), lw * 4.5f)) // plugin-lint: allow-canvas-color
                                g.DrawPath(glow, mousePath);
                        }
                        g.FillPath(bodyGrad, mousePath);
                        g.DrawPath(rimPen, mousePath);
                    }

                    // Ergonomic side thumb buttons on left flank
                    FillRoundedRect(g, recessBrush, new RectangleF(mx - s * 0.012f, my + mh * 0.34f, s * 0.028f, mh * 0.11f), s * 0.01f);
                    FillRoundedRect(g, recessBrush, new RectangleF(mx - s * 0.012f, my + mh * 0.47f, s * 0.028f, mh * 0.11f), s * 0.01f);

                    // Left/Right paddle split seam & curved palm ridge
                    g.DrawLine(rimPen, cx, my + 2f, cx, my + mh * 0.35f);
                    g.DrawArc(rimPen, mx + mw * 0.06f, my + mh * 0.28f, mw * 0.88f, mh * 0.16f, 15f, 150f);

                    // Recessed scroll wheel slot + textured accent wheel
                    RectangleF slot = new RectangleF(cx - mw * 0.095f, my + mh * 0.11f, mw * 0.19f, mh * 0.19f);
                    FillRoundedRect(g, recessBrush, slot, mw * 0.09f);
                    RectangleF wheel = new RectangleF(cx - mw * 0.062f, my + mh * 0.13f, mw * 0.124f, mh * 0.15f);
                    FillRoundedRect(g, accentBrush, wheel, mw * 0.05f);
                    using (Pen tread = new Pen(Color.FromArgb(110, 0, 0, 0), 1.0f)) // plugin-lint: allow-canvas-color
                    {
                        for (float ty = wheel.Y + 3f; ty < wheel.Bottom - 2f; ty += Math.Max(2.5f, wheel.Height * 0.18f))
                            g.DrawLine(tread, wheel.X + 1.5f, ty, wheel.Right - 1.5f, ty);
                    }

                    // DPI indicator LED + subtle luminous tail arc + smooth palm sheen
                    g.FillEllipse(accentBrush, cx - s * 0.016f, my + mh * 0.36f, s * 0.032f, s * 0.032f);
                    g.DrawArc(accentPen, mx + mw * 0.18f, my + mh * 0.72f, mw * 0.64f, mh * 0.19f, 20f, 140f);
                    using (SolidBrush palmSheen = new SolidBrush(Color.FromArgb(pal.IsDark ? 20 : 85, 255, 255, 255))) // plugin-lint: allow-canvas-color
                        g.FillEllipse(palmSheen, cx - mw * 0.24f, my + mh * 0.45f, mw * 0.48f, mh * 0.26f);
                }
                else if (categoryKey == "keyboard")
                {
                    // 75% CNC Aluminum Gasket Mechanical Keyboard + Rotary Knob + Two-Tone Keycaps
                    float kw = Math.Min(heroRect.Width * 0.90f, s * 1.48f);
                    float kh = kw * 0.42f;
                    RectangleF chassis = new RectangleF(cx - kw * 0.5f, cy - kh * 0.5f, kw, kh);

                    // Outer chamfered CNC metallic frame
                    FillRoundedRect(g, bodyGrad, chassis, kh * 0.09f);
                    DrawRoundedRect(g, rimPen, chassis, kh * 0.09f);
                    // Inner recessed dark switch plate
                    float bezel = kh * 0.075f;
                    RectangleF plate = new RectangleF(chassis.X + bezel, chassis.Y + bezel, chassis.Width - bezel * 2f, chassis.Height - bezel * 2f);
                    FillRoundedRect(g, recessBrush, plate, kh * 0.05f);

                    int rows = 5;
                    int cols = 14;
                    float pPad = kh * 0.045f;
                    float gap = Math.Max(1.6f, kw * 0.010f);
                    float keyW = (plate.Width - pPad * 2f - gap * (cols - 1)) / cols;
                    float keyH = (plate.Height - pPad * 2f - gap * (rows - 1)) / rows;

                    Color alphaCol = pal.IsDark ? Color.FromArgb(255, 58, 66, 84) : Color.FromArgb(255, 246, 248, 252); // plugin-lint: allow-canvas-color
                    Color modCol = pal.IsDark ? Color.FromArgb(255, 42, 48, 62) : Color.FromArgb(255, 214, 222, 234);   // plugin-lint: allow-canvas-color

                    using (SolidBrush alphaBrush = new SolidBrush(alphaCol))
                    using (SolidBrush modBrush = new SolidBrush(modCol))
                    using (Pen keyHi = new Pen(Color.FromArgb(pal.IsDark ? 45 : 140, 255, 255, 255), 0.7f)) // plugin-lint: allow-canvas-color
                    {
                        for (int r = 0; r < rows; r++)
                        {
                            for (int c = 0; c < cols; c++)
                            {
                                // Top-right CNC rotary knob!
                                if (r == 0 && c == cols - 1)
                                {
                                    float knobD = Math.Min(keyW, keyH) * 1.08f;
                                    float kx = plate.X + pPad + c * (keyW + gap) + (keyW - knobD) * 0.5f;
                                    float ky = plate.Y + pPad + (keyH - knobD) * 0.5f;
                                    g.FillEllipse(bodyGrad, kx, ky, knobD, knobD);
                                    g.DrawEllipse(accentPen, kx, ky, knobD, knobD);
                                    continue;
                                }
                                if (r == rows - 1 && c > 3 && c < 9) continue;

                                float x = plate.X + pPad + c * (keyW + gap);
                                float y = plate.Y + pPad + r * (keyH + gap);
                                float wSpan = (r == rows - 1 && c == 3) ? (keyW * 6f + gap * 5f) : keyW;
                                bool isAccent = (r == 0 && c == 0) || (r == 2 && c == cols - 2);
                                bool isMod = (c == 0 || c >= cols - 2 || r == rows - 1);

                                RectangleF kRect = new RectangleF(x, y, wSpan, keyH);
                                FillRoundedRect(g, isAccent ? accentBrush : (isMod ? modBrush : alphaBrush), kRect, Math.Max(1.2f, keyH * 0.16f));
                                g.DrawLine(keyHi, kRect.X + 1.5f, kRect.Y + 1f, kRect.Right - 1.5f, kRect.Y + 1f);
                            }
                        }
                    }
                }
                else if (categoryKey == "powerbank")
                {
                    // Monolithic Anodized GaN 100W Powerbank with OLED Telemetry Window & Dual USB-C
                    RectangleF pb = new RectangleF(cx - s * 0.27f, cy - s * 0.42f, s * 0.54f, s * 0.82f);
                    FillRoundedRect(g, bodyGrad, pb, s * 0.08f);
                    // Vertical metallic chamfer sheen
                    using (LinearGradientBrush sheen = new LinearGradientBrush(pb,
                        Color.FromArgb(0, 255, 255, 255), Color.FromArgb(pal.IsDark ? 36 : 120, 255, 255, 255), 0f)) // plugin-lint: allow-canvas-color
                    {
                        FillRoundedRect(g, sheen, new RectangleF(pb.X + pb.Width * 0.08f, pb.Y + 2f, pb.Width * 0.22f, pb.Height - 4f), s * 0.03f);
                    }
                    DrawRoundedRect(g, rimPen, pb, s * 0.08f);

                    // Recessed dark-glass OLED telemetry screen
                    RectangleF screen = new RectangleF(pb.X + pb.Width * 0.14f, pb.Y + pb.Height * 0.13f, pb.Width * 0.72f, pb.Height * 0.34f);
                    FillRoundedRect(g, recessBrush, screen, s * 0.045f);
                    DrawRoundedRect(g, rimPen, screen, s * 0.045f);

                    using (Font wf = new Font(fonts.MonoFamily, Math.Max(10f, s * 0.125f), FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Font mf = new Font(fonts.MonoFamily, Math.Max(6.5f, s * 0.052f), FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush whiteTxt = new SolidBrush(Color.FromArgb(215, 238, 245, 255))) // plugin-lint: allow-canvas-color
                    {
                        StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                        g.DrawString("100W", wf, accentBrush, new RectangleF(screen.X + 2f, screen.Y + screen.Height * 0.10f, screen.Width - 4f, screen.Height * 0.54f), csf);
                        g.DrawString("PD 3.1 GaN", mf, whiteTxt, new RectangleF(screen.X + 2f, screen.Y + screen.Height * 0.62f, screen.Width - 4f, screen.Height * 0.30f), csf);
                    }

                    // Dual precision USB-C port recesses
                    for (int p = 0; p < 2; p++)
                    {
                        float px = pb.X + pb.Width * (0.24f + p * 0.32f);
                        RectangleF port = new RectangleF(px, pb.Bottom - pb.Height * 0.22f, pb.Width * 0.20f, pb.Height * 0.062f);
                        FillRoundedRect(g, recessBrush, port, s * 0.025f);
                        DrawRoundedRect(g, accentPen, port, s * 0.025f);
                    }
                }
                else if (categoryKey == "wearable")
                {
                    // Flagship Titanium Smartwatch with ribbed straps, crown dial, OLED activity rings & glass highlight
                    RectangleF strap = new RectangleF(cx - s * 0.15f, cy - s * 0.46f, s * 0.30f, s * 0.90f);
                    FillRoundedRect(g, recessBrush, strap, s * 0.06f);
                    using (Pen rib = new Pen(Color.FromArgb(55, 255, 255, 255), 1.0f)) // plugin-lint: allow-canvas-color
                    {
                        for (int r = 0; r < 3; r++)
                        {
                            g.DrawLine(rib, strap.X + 4f, strap.Y + s * (0.06f + r * 0.045f), strap.Right - 4f, strap.Y + s * (0.06f + r * 0.045f));
                            g.DrawLine(rib, strap.X + 4f, strap.Bottom - s * (0.06f + r * 0.045f), strap.Right - 4f, strap.Bottom - s * (0.06f + r * 0.045f));
                        }
                    }

                    // Digital crown & action button on right case flank
                    FillRoundedRect(g, bodyGrad, new RectangleF(cx + s * 0.26f, cy - s * 0.09f, s * 0.065f, s * 0.11f), s * 0.02f);
                    DrawRoundedRect(g, rimPen, new RectangleF(cx + s * 0.26f, cy - s * 0.09f, s * 0.065f, s * 0.11f), s * 0.02f);

                    // Brushed titanium bezel & deep AMOLED dial
                    RectangleF bezel = new RectangleF(cx - s * 0.29f, cy - s * 0.29f, s * 0.58f, s * 0.58f);
                    g.FillEllipse(bodyGrad, bezel);
                    g.DrawEllipse(rimPen, bezel);

                    RectangleF dial = new RectangleF(cx - s * 0.23f, cy - s * 0.23f, s * 0.46f, s * 0.46f);
                    g.FillEllipse(recessBrush, dial);
                    // Activity arc ring + hands + crisp glass glare
                    g.DrawArc(accentPen, cx - s * 0.18f, cy - s * 0.18f, s * 0.36f, s * 0.36f, -90f, 255f);
                    g.DrawLine(specPen, cx, cy, cx - s * 0.07f, cy - s * 0.11f);
                    g.DrawLine(accentPen, cx, cy, cx + s * 0.11f, cy - s * 0.08f);
                    g.FillEllipse(accentBrush, cx - s * 0.02f, cy - s * 0.02f, s * 0.04f, s * 0.04f);
                    g.DrawArc(specPen, dial.X + 4f, dial.Y + 4f, dial.Width - 8f, dial.Height - 8f, 200f, 65f);
                }
                else if (categoryKey == "beauty")
                {
                    // Luxury frosted-glass skincare serum dropper bottle with metallic collar & editorial label
                    RectangleF bulb = new RectangleF(cx - s * 0.065f, cy - s * 0.44f, s * 0.13f, s * 0.17f);
                    FillRoundedRect(g, recessBrush, bulb, s * 0.06f);
                    RectangleF collar = new RectangleF(cx - s * 0.105f, bulb.Bottom - 2f, s * 0.21f, s * 0.095f);
                    FillRoundedRect(g, accentBrush, collar, s * 0.02f);

                    RectangleF bottle = new RectangleF(cx - s * 0.23f, collar.Bottom + 1f, s * 0.46f, s * 0.56f);
                    FillRoundedRect(g, bodyGrad, bottle, s * 0.085f);
                    DrawRoundedRect(g, rimPen, bottle, s * 0.085f);
                    // Vertical glass highlight reflection
                    using (SolidBrush glassGlare = new SolidBrush(Color.FromArgb(pal.IsDark ? 36 : 155, 255, 255, 255))) // plugin-lint: allow-canvas-color
                        FillRoundedRect(g, glassGlare, new RectangleF(bottle.X + bottle.Width * 0.11f, bottle.Y + bottle.Height * 0.08f, bottle.Width * 0.10f, bottle.Height * 0.82f), s * 0.03f);
                    // Fine editorial bottle label
                    RectangleF label = new RectangleF(bottle.X + bottle.Width * 0.17f, bottle.Y + bottle.Height * 0.24f, bottle.Width * 0.66f, bottle.Height * 0.48f);
                    g.DrawRectangle(accentPen, label.X, label.Y, label.Width, label.Height);
                    g.DrawLine(accentPen, label.X + label.Width * 0.22f, label.Y + label.Height * 0.50f, label.Right - label.Width * 0.22f, label.Y + label.Height * 0.50f);
                }
                else if (categoryKey == "food")
                {
                    // Artisanal matte-ceramic/tin tea canister with metallic lid band & botanical seal
                    RectangleF lid = new RectangleF(cx - s * 0.26f, cy - s * 0.36f, s * 0.52f, s * 0.13f);
                    FillRoundedRect(g, bodyGrad, lid, s * 0.045f);
                    DrawRoundedRect(g, rimPen, lid, s * 0.045f);

                    RectangleF tin = new RectangleF(cx - s * 0.25f, lid.Bottom - 2f, s * 0.50f, s * 0.60f);
                    FillRoundedRect(g, bodyGrad, tin, s * 0.055f);
                    DrawRoundedRect(g, rimPen, tin, s * 0.055f);
                    g.DrawLine(accentPen, tin.X, tin.Y + 2f, tin.Right, tin.Y + 2f);

                    // Embossed circular botanical tea-leaf crest
                    RectangleF seal = new RectangleF(cx - s * 0.135f, tin.Y + tin.Height * 0.27f, s * 0.27f, s * 0.27f);
                    g.DrawEllipse(accentPen, seal);
                    float lcx = seal.X + seal.Width * 0.5f;
                    float lcy = seal.Y + seal.Height * 0.5f;
                    float lr = seal.Width * 0.30f;
                    using (GraphicsPath leaf = new GraphicsPath())
                    {
                        leaf.AddBezier(lcx - lr * 0.55f, lcy + lr * 0.65f, lcx - lr * 0.80f, lcy - lr * 0.20f, lcx - lr * 0.05f, lcy - lr * 0.85f, lcx + lr * 0.70f, lcy - lr * 0.70f);
                        leaf.AddBezier(lcx + lr * 0.70f, lcy - lr * 0.70f, lcx + lr * 0.80f, lcy + lr * 0.15f, lcx + lr * 0.15f, lcy + lr * 0.80f, lcx - lr * 0.55f, lcy + lr * 0.65f);
                        leaf.CloseFigure();
                        g.DrawPath(accentPen, leaf);
                    }
                    g.DrawLine(accentPen, lcx - lr * 0.55f, lcy + lr * 0.65f, lcx + lr * 0.42f, lcy - lr * 0.42f);
                }
                else
                {
                    // Sleek machined aluminum desktop hardware monolith + tactile control dial
                    RectangleF slab = new RectangleF(cx - s * 0.34f, cy - s * 0.32f, s * 0.68f, s * 0.64f);
                    FillRoundedRect(g, bodyGrad, slab, s * 0.11f);
                    DrawRoundedRect(g, rimPen, slab, s * 0.11f);
                    RectangleF dial = new RectangleF(cx - s * 0.17f, cy - s * 0.17f, s * 0.34f, s * 0.34f);
                    g.FillEllipse(recessBrush, dial);
                    g.DrawEllipse(accentPen, dial);
                    g.DrawLine(accentPen, cx, cy, cx + s * 0.09f, cy - s * 0.09f);
                    g.FillEllipse(accentBrush, slab.X + s * 0.08f, slab.Y + s * 0.08f, s * 0.036f, s * 0.036f);
                }
            }
        }

        private static void DrawSculptedEarbud(
            Graphics g,
            float cx,
            float cy,
            float sz,
            bool isLeft,
            Brush bodyGrad,
            Pen rimPen,
            Pen specPen,
            Brush recessBrush,
            Brush accentBrush)
        {
            float dir = isLeft ? -1f : 1f;
            // Sculpted tapered stem
            RectangleF stem = new RectangleF(cx - sz * 0.11f, cy + sz * 0.06f, sz * 0.22f, sz * 0.54f);
            FillRoundedRect(g, bodyGrad, stem, sz * 0.10f);
            DrawRoundedRect(g, rimPen, stem, sz * 0.10f);
            // Stem metallic pinch accent
            g.FillRectangle(accentBrush, stem.X + stem.Width * 0.25f, stem.Bottom - sz * 0.11f, stem.Width * 0.50f, sz * 0.045f);

            // Ergonomic acoustic head bulb
            RectangleF head = new RectangleF(cx - sz * 0.30f + dir * sz * 0.06f, cy - sz * 0.30f, sz * 0.60f, sz * 0.52f);
            g.FillEllipse(bodyGrad, head);
            g.DrawEllipse(rimPen, head);
            // Glossy curved highlight
            g.DrawArc(specPen, head.X + sz * 0.07f, head.Y + sz * 0.06f, head.Width * 0.72f, head.Height * 0.62f, 200f, 95f);
            // Acoustic ANC vent mesh dot
            g.FillEllipse(recessBrush, cx - sz * 0.05f - dir * sz * 0.06f, cy - sz * 0.11f, sz * 0.11f, sz * 0.17f);
        }

        // ==================== Shared Geometry for GDI+ & 1:1 mm SVG Certification Marks ====================

        private static RectangleF ComputeBackFooterRect(RectangleF panel)
        {
            float padX = Math.Max(10f, panel.Width * 0.080f);
            float padY = Math.Max(12f, panel.Height * 0.070f);
            float innerW = Math.Max(12f, panel.Width - padX * 2f);
            float innerH = Math.Max(12f, panel.Height - padY * 2f);
            float footerH = Math.Max(26f, innerH * 0.195f);
            return new RectangleF(panel.X + padX, panel.Y + padY + innerH - footerH, innerW, footerH);
        }

        /// <summary>
        /// Computes exact certification icon slot coordinates inside any panel coordinate space (mm or px),
        /// guaranteeing 1:1 geometric registration between GDI+ preview and exported SVG vector CertificationMarks.
        /// </summary>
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

            double padX = panelW * 0.080;
            double padY = panelH * 0.070;
            double innerW = Math.Max(1.0, panelW - padX * 2.0);
            double innerH = Math.Max(1.0, panelH - padY * 2.0);
            double footerH = innerH * 0.195;
            double footX = panelX + padX;
            double footY = panelY + padY + innerH - footerH;

            // Reserve right 42% of footer for authentic EAN-13 barcode plate
            double certZoneW = innerW * 0.56;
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

        private static DielinePanelZone FindBackPanelZone(DielineDesignSnapshot snap)
        {
            if (snap == null || snap.PanelZones == null || snap.PanelZones.Count == 0)
                return null;
            for (int i = 0; i < snap.PanelZones.Count; i++)
            {
                DielinePanelZone z = snap.PanelZones[i];
                if (z != null && string.Equals((z.Role ?? "").Trim(), "back", StringComparison.OrdinalIgnoreCase))
                    return z;
            }
            // Fallback to largest non-front zone or first valid zone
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
            List<DielineSegmentDto> segs,
            double pxPerMm,
            float offX,
            float offY)
        {
            List<List<PointF>> loops = new List<List<PointF>>();
            bool[] used = new bool[segs.Count];
            const double tol = 0.25;

            for (int startIdx = 0; startIdx < segs.Count; startIdx++)
            {
                if (used[startIdx])
                    continue;
                DielineSegmentDto first = segs[startIdx];
                if (first == null || DistMm(first.X1, first.Y1, first.X2, first.Y2) < 0.01)
                {
                    used[startIdx] = true;
                    continue;
                }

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
                        if (used[j] || segs[j] == null) continue;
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

                if (pts.Count >= 4 && DistMm(pts[pts.Count - 1][0], pts[pts.Count - 1][1], pts[0][0], pts[0][1]) <= 1.2)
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
                return dieline;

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

        // ==================== Typography, Parsing & Metric Extraction Helpers ====================

        private static string ResolveLayoutArchetype(PackagingBrief brief, VisualStylePreset style)
        {
            string raw = brief != null ? (brief.LayoutTemplateKey ?? "").Trim().ToLowerInvariant() : "";
            if (raw == "swiss_minimal" || raw == "modern_tech" || raw == "gaming_cyber"
                || raw == "matte_luxury" || raw == "industrial_grid" || raw == "eco_kraft")
            {
                return raw;
            }

            // Prompt-driven mode: adapt gracefully to user's creative prompt keywords first
            string prompt = brief != null ? (brief.CustomPrompt ?? "").Trim() : "";
            if (!string.IsNullOrEmpty(prompt))
            {
                string inferred = InferArchetypeFromPrompt(prompt);
                if (!string.IsNullOrEmpty(inferred))
                    return inferred;
            }

            string sk = style != null ? (style.Key ?? "").Trim().ToLowerInvariant() : "";
            if (!PackagingPresets.IsPromptDriven(sk))
            {
                if (sk == "gaming_dark") return "gaming_cyber";
                if (sk == "matte_luxury") return "matte_luxury";
                if (sk == "kraft_eco") return "eco_kraft";
                if (sk == "vibrant_pop") return "modern_tech";
            }
            return "swiss_minimal";
        }

        private static string InferArchetypeFromPrompt(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt))
                return "";
            string p = prompt.ToLowerInvariant();

            if (ContainsAny(p, "电竞", "赛博", "机甲", "霓虹", "雷蛇", "炫光", "cyber", "gaming", "esport", "razer", "rog", "neon", "hud"))
                return "gaming_cyber";
            if (ContainsAny(p, "轻奢", "奢华", "烫金", "细金线", "杂志", "礼盒", "高级雾面黑", "雾面黑", "丝绒", "典雅", "luxury", "editorial", "b&o", "boutique", "foil", "perfume"))
                return "matte_luxury";
            if (ContainsAny(p, "点阵", "工业", "蓝图", "工程", "机械", "坐标", "nothing", "teenage", "industrial", "blueprint", "dot-matrix", "dot matrix", "grid"))
                return "industrial_grid";
            if (ContainsAny(p, "牛皮", "原浆", "无印", "环保纸", "再生纸", "可持续", "瓦楞", "kraft", "muji", "eco", "recycled", "organic"))
                return "eco_kraft";
            if (ContainsAny(p, "机能", "撞色", "活力", "潮流", "运动", "anker", "罗技", "logitech", "modern tech", "vibrant", "pop", "color block"))
                return "modern_tech";
            if (ContainsAny(p, "极简", "苹果", "留白", "瑞士", "素雅", "干净", "apple", "swiss", "minimal", "clean"))
                return "swiss_minimal";
            return "";
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack) || needles == null)
                return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (!string.IsNullOrEmpty(needles[i]) && haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static string FriendlyArchetypeLabel(string archetype)
        {
            if (archetype == "swiss_minimal") return "极简瑞士网格";
            if (archetype == "modern_tech") return "现代科技机能";
            if (archetype == "gaming_cyber") return "暗黑电竞机能";
            if (archetype == "matte_luxury") return "轻奢杂志质感";
            if (archetype == "industrial_grid") return "工业点阵设计";
            if (archetype == "eco_kraft") return "自然环保牛皮";
            return "";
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
            return (cat != null && !string.IsNullOrWhiteSpace(cat.DefaultProductName)) ? cat.DefaultProductName.Trim() : "Pro Packaging";
        }

        private static string ResolveModelCode(PackagingBrief brief, ProductCategoryPreset cat)
        {
            string v = brief != null ? (brief.ModelCode ?? "").Trim() : "";
            if (!string.IsNullOrEmpty(v)) return v;
            return (cat != null && !string.IsNullOrWhiteSpace(cat.DefaultModelCode)) ? cat.DefaultModelCode.Trim() : "";
        }

        private static string ResolveTagline(PackagingBrief brief, ProductCategoryPreset cat)
        {
            string v = brief != null ? (brief.Tagline ?? "").Trim() : "";
            if (!string.IsNullOrEmpty(v)) return v;
            return (cat != null && !string.IsNullOrWhiteSpace(cat.DefaultTagline)) ? cat.DefaultTagline.Trim() : "";
        }

        private static void DrawBrandLockup(
            Graphics g,
            RectangleF slot,
            string brand,
            Image logoImg,
            Color textColor,
            ResolvedFonts fonts,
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

            string upper = brand.ToUpperInvariant();
            float px = FitFontSize(g, upper, fonts.DisplayFamily, FontStyle.Bold, slot.Width * 0.88f, slot.Height,
                ClampF(idealPx, 9.5f, 20.0f), 8.0f, true);
            using (Font bf = new Font(fonts.DisplayFamily, px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(textColor))
            {
                DrawTrackedString(g, upper, bf, br, slot.X, slot.Y + (slot.Height - px) * 0.30f,
                    Math.Max(1.0f, px * 0.14f), align, slot.Width);
            }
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

            // If tracked string exceeds available width, reduce tracking cleanly to avoid overflow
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
                return minPx;

            float hi = Math.Max(minPx, idealPx);
            float safeW = Math.Max(4f, maxWidth - 3.5f);
            float step = Math.Max(0.75f, (hi - minPx) / 14f);
            StringFormat sf = singleLine
                ? new StringFormat { FormatFlags = StringFormatFlags.NoWrap }
                : new StringFormat { Trimming = StringTrimming.EllipsisWord };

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
            return minPx;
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

        private static List<HighlightMetric> ExtractHighlightMetrics(PackagingBrief brief, ProductCategoryPreset cat)
        {
            List<HighlightMetric> result = new List<HighlightMetric>();
            List<string> lines = brief != null ? brief.GetSellingPointLines() : new List<string>();
            if (lines.Count == 0 && cat != null && !string.IsNullOrWhiteSpace(cat.DefaultSellingPoints))
            {
                PackagingBrief tmp = new PackagingBrief();
                tmp.SellingPoints = cat.DefaultSellingPoints;
                lines = tmp.GetSellingPointLines();
            }

            for (int i = 0; i < lines.Count && result.Count < 3; i++)
            {
                HighlightMetric hm = ParseMetricFromLine(lines[i]);
                if (hm != null)
                    result.Add(hm);
            }
            return result;
        }

        private static HighlightMetric ParseMetricFromLine(string rawLine)
        {
            if (string.IsNullOrWhiteSpace(rawLine))
                return null;
            string s = rawLine.Trim();

            // Tokenize preserving hyphenated / alphanumeric tech symbols (Hi-Res, BT 5.4, USB-C, PAW3950, 48dB, 100W, L1+L5)
            string[] tokens = s.Split(new char[] { ' ', '，', ',', '·', '（', '(', '）', ')', '：', ':', '、' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
                return null;

            string bestMetric = null;
            int bestIdx = -1;

            // Priority 1: numeric spec token (48dB, 49g, 8KHz, 100W, 20000mAh, 1.43", 5ATM, PAW3950, L1+L5, 38H, 5.4)
            for (int i = 0; i < tokens.Length; i++)
            {
                string tk = tokens[i].Trim();
                if (tk.Length == 0 || tk.Length > 10) continue;
                bool hasDigit = false;
                for (int c = 0; c < tk.Length; c++)
                {
                    if (char.IsDigit(tk[c])) { hasDigit = true; break; }
                }
                if (hasDigit)
                {
                    // Combine "蓝牙" + "5.4" -> "BT 5.4", or "38" + "小时" -> "38H"
                    if (i > 0 && string.Equals(tokens[i - 1], "蓝牙", StringComparison.OrdinalIgnoreCase))
                    {
                        bestMetric = "BT " + tk;
                        bestIdx = i;
                    }
                    else if (i + 1 < tokens.Length && tokens[i + 1].StartsWith("小时", StringComparison.Ordinal))
                    {
                        bestMetric = tk + "H";
                        bestIdx = i;
                    }
                    else
                    {
                        bestMetric = tk.Replace("小时", "H").Replace("万次", "W");
                        bestIdx = i;
                    }
                    break;
                }
            }

            // Priority 2: recognizable ASCII tech badge (Hi-Res, CNC, Gasket, TFT, AMOLED, USB-C, ANC, RGB, GPS)
            if (bestMetric == null)
            {
                for (int i = 0; i < tokens.Length; i++)
                {
                    string tk = tokens[i].Trim();
                    if (tk.Length >= 2 && tk.Length <= 8 && IsAsciiTechToken(tk))
                    {
                        bestMetric = tk;
                        bestIdx = i;
                        break;
                    }
                }
            }

            HighlightMetric hm = new HighlightMetric();
            if (bestMetric != null)
            {
                hm.Metric = bestMetric;
                // Pick the cleanest complete Chinese/descriptive label token(s) after or before the metric
                string chosenLabel = "";
                for (int i = bestIdx + 1; i < tokens.Length; i++)
                {
                    string cand = tokens[i].Trim();
                    if (cand.Length < 2) continue;
                    if (cand.StartsWith("小时", StringComparison.Ordinal))
                    {
                        cand = cand.Substring(2).Trim();
                        if (cand.Length < 2) continue;
                    }
                    if (!IsAsciiTechToken(cand) || cand.Length >= 3)
                    {
                        chosenLabel = TrimCleanPhrase(cand, 6);
                        break;
                    }
                }
                if (string.IsNullOrEmpty(chosenLabel))
                {
                    for (int i = 0; i < bestIdx; i++)
                    {
                        string cand = tokens[i].Trim();
                        if (cand.Length >= 2 && !string.Equals(cand, "蓝牙", StringComparison.Ordinal))
                        {
                            chosenLabel = TrimCleanPhrase(cand, 6);
                            break;
                        }
                    }
                }
                hm.Label = string.IsNullOrEmpty(chosenLabel) ? "旗舰配置" : chosenLabel;
                return hm;
            }

            // Pure Chinese phrase fallback: split cleanly on delimiter or clean 4-char semantic pair
            if (tokens.Length >= 2)
            {
                hm.Metric = TrimCleanPhrase(tokens[0], 5);
                hm.Label = TrimCleanPhrase(tokens[1], 6);
            }
            else
            {
                string one = tokens[0];
                if (one.Length >= 8)
                {
                    hm.Metric = one.Substring(0, 4);
                    hm.Label = one.Substring(4, Math.Min(4, one.Length - 4));
                }
                else if (one.Length >= 5)
                {
                    hm.Metric = one.Substring(0, 4);
                    hm.Label = one.Substring(4);
                }
                else
                {
                    hm.Metric = one;
                    hm.Label = "匠心工艺";
                }
            }
            return hm;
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

        private static string TrimCleanPhrase(string phrase, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(phrase)) return "";
            string p = phrase.Trim();
            if (p.Length <= maxChars) return p;
            // Avoid leaving dangling 1-char tail or splitting ASCII word mid-way
            int cut = maxChars;
            while (cut > 2 && cut < p.Length && p[cut] <= 127 && char.IsLetterOrDigit(p[cut]) && p[cut - 1] <= 127 && char.IsLetterOrDigit(p[cut - 1]))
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

            // Start with GS1 China/Global prefix "69" + 10 deterministic digits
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

            sb.Append("101"); // Left guard
            for (int i = 1; i <= 6; i++)
            {
                int dig = digits13[i] - '0';
                sb.Append(parity[i - 1] == 'L' ? EanLCode[dig] : EanGCode[dig]);
            }
            sb.Append("01010"); // Center guard
            for (int i = 7; i <= 12; i++)
            {
                int dig = digits13[i] - '0';
                sb.Append(EanRCode[dig]);
            }
            sb.Append("101"); // Right guard
            return sb.ToString();
        }

        private static void DrawCrosshair(Graphics g, Pen pen, float cx, float cy, float arm)
        {
            g.DrawLine(pen, cx - arm, cy, cx + arm, cy);
            g.DrawLine(pen, cx, cy - arm, cx, cy + arm);
        }

        // ==================== Color & Utility Functions ====================

        private static ResolvedPalette ResolvePalette(PackagingBrief brief, VisualStylePreset style, string archetype)
        {
            VisualStylePreset st = style ?? PackagingPresets.VisualStyles[0];
            bool isPromptStyle = brief == null || PackagingPresets.IsPromptDriven(brief.StyleKey);
            bool hasExplicitPrimary = brief != null && !string.IsNullOrWhiteSpace(brief.PrimaryColorHex);
            bool hasExplicitAccent = brief != null && !string.IsNullOrWhiteSpace(brief.AccentColorHex);

            Color fallbackPrimary = Color.FromArgb(255, 246, 247, 249); // plugin-lint: allow-canvas-color
            Color fallbackAccent = Color.FromArgb(255, 37, 99, 235);    // plugin-lint: allow-canvas-color

            if (!isPromptStyle)
            {
                fallbackPrimary = ParseHexColor(st.PrimaryColorHex, fallbackPrimary);
                fallbackAccent = ParseHexColor(st.AccentColorHex, fallbackAccent);
            }
            else
            {
                InferPromptDrivenColors(brief != null ? brief.CustomPrompt : "", archetype, out fallbackPrimary, out fallbackAccent);
            }

            Color primary = hasExplicitPrimary ? ParseHexColor(brief.PrimaryColorHex, fallbackPrimary) : fallbackPrimary;
            Color accent = hasExplicitAccent ? ParseHexColor(brief.AccentColorHex, fallbackAccent) : fallbackAccent;

            double lum = ComputeLuminance(primary);
            bool isDark = lum < 0.44;

            Color secondary = isDark
                ? AdjustBrightness(primary, 1.14f)
                : AdjustBrightness(primary, 0.965f);

            ResolvedPalette p = new ResolvedPalette();
            p.Primary = primary;
            p.Secondary = secondary;
            p.SurfaceElevated = isDark ? AdjustBrightness(primary, 1.24f) : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color
            p.Accent = accent;
            p.AccentSoft = Color.FromArgb(isDark ? 36 : 24, accent.R, accent.G, accent.B); // plugin-lint: allow-canvas-color
            p.IsDark = isDark;
            p.TextPrimary = isDark
                ? Color.FromArgb(255, 245, 247, 252) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 18, 22, 30);   // plugin-lint: allow-canvas-color
            p.TextSecondary = isDark
                ? Color.FromArgb(255, 214, 222, 236) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 48, 56, 68);   // plugin-lint: allow-canvas-color
            p.TextMuted = isDark
                ? Color.FromArgb(255, 160, 174, 196) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 96, 106, 120); // plugin-lint: allow-canvas-color
            p.OnAccent = ComputeLuminance(accent) > 0.54
                ? Color.FromArgb(255, 16, 20, 28)    // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color
            p.Hairline = isDark
                ? Color.FromArgb(46, 255, 255, 255)  // plugin-lint: allow-canvas-color
                : Color.FromArgb(36, 18, 26, 40);    // plugin-lint: allow-canvas-color
            p.CardSurface = isDark
                ? Color.FromArgb(22, 255, 255, 255)  // plugin-lint: allow-canvas-color
                : Color.FromArgb(190, 255, 255, 255); // plugin-lint: allow-canvas-color
            p.CardBorder = isDark
                ? Color.FromArgb(48, 255, 255, 255)  // plugin-lint: allow-canvas-color
                : Color.FromArgb(34, 18, 28, 46);    // plugin-lint: allow-canvas-color
            p.ComplianceInk = isDark
                ? Color.FromArgb(228, 218, 226, 238) // plugin-lint: allow-canvas-color
                : Color.FromArgb(232, 32, 38, 48);   // plugin-lint: allow-canvas-color

            if (archetype == "eco_kraft" && !isDark)
            {
                p.ComplianceInk = Color.FromArgb(238, 36, 30, 24); // plugin-lint: allow-canvas-color
            }

            return p;
        }

        private static void InferPromptDrivenColors(string prompt, string archetype, out Color primary, out Color accent)
        {
            // Airy Apple/Swiss neutral default
            primary = Color.FromArgb(255, 246, 247, 249); // plugin-lint: allow-canvas-color
            accent = Color.FromArgb(255, 37, 99, 235);    // plugin-lint: allow-canvas-color

            // Archetype baseline harmony when user leaves colors blank
            if (archetype == "gaming_cyber")
            {
                primary = Color.FromArgb(255, 18, 22, 34);  // plugin-lint: allow-canvas-color
                accent = Color.FromArgb(255, 0, 220, 245);  // plugin-lint: allow-canvas-color
            }
            else if (archetype == "matte_luxury")
            {
                primary = Color.FromArgb(255, 28, 27, 32);    // plugin-lint: allow-canvas-color
                accent = Color.FromArgb(255, 200, 164, 100);  // plugin-lint: allow-canvas-color
            }
            else if (archetype == "eco_kraft")
            {
                primary = Color.FromArgb(255, 215, 188, 153); // plugin-lint: allow-canvas-color
                accent = Color.FromArgb(255, 42, 36, 30);     // plugin-lint: allow-canvas-color
            }
            else if (archetype == "industrial_grid")
            {
                primary = Color.FromArgb(255, 242, 243, 245); // plugin-lint: allow-canvas-color
                accent = Color.FromArgb(255, 220, 38, 38);    // plugin-lint: allow-canvas-color
            }

            if (string.IsNullOrWhiteSpace(prompt))
                return;

            string p = prompt.ToLowerInvariant();
            bool wantsDark = ContainsAny(p, "黑", "暗黑", "曜石", "碳黑", "雾面黑", "深灰", "石墨", "暗夜", "dark", "black", "obsidian", "charcoal", "stealth");
            bool wantsLight = ContainsAny(p, "白", "纯白", "哑白", "奶白", "米白", "暖白", "象牙", "留白", "浅色", "white", "ivory", "cream", "pearl", "light");

            // Surface mood from prompt
            if (ContainsAny(p, "牛皮", "原浆", "瓦楞", "卡其", "砂岩", "kraft", "sandstone"))
            {
                primary = Color.FromArgb(255, 215, 188, 153); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "深蓝", "午夜蓝", "藏青", "星空蓝", "navy", "midnight"))
            {
                primary = Color.FromArgb(255, 20, 29, 46); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "墨绿", "深绿", "森林绿", "forest", "dark green"))
            {
                primary = Color.FromArgb(255, 22, 42, 35); // plugin-lint: allow-canvas-color
            }
            else if (wantsDark)
            {
                primary = ContainsAny(p, "金", "轻奢", "礼盒", "香槟", "luxury", "gold")
                    ? Color.FromArgb(255, 28, 27, 32)   // plugin-lint: allow-canvas-color
                    : Color.FromArgb(255, 18, 22, 32);  // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "青瓷", "竹绿", "薄荷", "抹茶", "国潮", "celadon", "sage", "mint"))
            {
                primary = Color.FromArgb(255, 239, 244, 238); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "樱花", "粉", "玫瑰", "桃粉", "blush", "rose", "pink"))
            {
                primary = Color.FromArgb(255, 249, 240, 242); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "米白", "暖白", "奶白", "象牙", "奶油", "ivory", "cream", "warm"))
            {
                primary = Color.FromArgb(255, 247, 243, 236); // plugin-lint: allow-canvas-color
            }
            else if (wantsLight)
            {
                primary = Color.FromArgb(255, 246, 247, 249); // plugin-lint: allow-canvas-color
            }

            // Accent color from prompt
            if (ContainsAny(p, "金", "烫金", "香槟金", "鎏金", "金线", "gold", "champagne", "brass"))
            {
                accent = Color.FromArgb(255, 200, 164, 100); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "荧光绿", "雷蛇绿", "毒液绿", "霓虹绿", "razer", "lime", "neon green"))
            {
                accent = Color.FromArgb(255, 34, 229, 100); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "荧光青", "霓虹青", "电光青", "冰蓝", "青色", "cyan", "neon"))
            {
                accent = Color.FromArgb(255, 0, 216, 245); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "紫", "电光紫", "赛博紫", "薰衣草", "purple", "violet"))
            {
                accent = Color.FromArgb(255, 139, 92, 246); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "橙", "活力橙", "朱红", "珊瑚", "落日", "orange", "coral", "vermilion"))
            {
                accent = Color.FromArgb(255, 240, 82, 40); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "红", "绯红", "中国红", "酒红", "crimson", "red"))
            {
                accent = Color.FromArgb(255, 214, 54, 68); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "绿", "竹绿", "翡翠", "环保绿", "green", "jade"))
            {
                accent = Color.FromArgb(255, 38, 124, 96); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "蓝", "科技蓝", "钴蓝", "宝蓝", "blue", "cobalt"))
            {
                accent = Color.FromArgb(255, 37, 99, 235); // plugin-lint: allow-canvas-color
            }
            else if (ContainsAny(p, "银", "钛", "黑白", "单色", "silver", "titanium", "monochrome"))
            {
                accent = ComputeLuminance(primary) < 0.44
                    ? Color.FromArgb(255, 203, 213, 225) // plugin-lint: allow-canvas-color
                    : Color.FromArgb(255, 71, 85, 105);  // plugin-lint: allow-canvas-color
            }
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return fallback;
            string s = hex.Trim().TrimStart('#');
            try
            {
                if (s.Length == 6)
                {
                    int r = int.Parse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int g = int.Parse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int b = int.Parse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Color.FromArgb(255, r, g, b); // plugin-lint: allow-canvas-color
                }
                if (s.Length == 8)
                {
                    int a = int.Parse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int r = int.Parse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int g = int.Parse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int b = int.Parse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Color.FromArgb(a, r, g, b); // plugin-lint: allow-canvas-color
                }
            }
            catch
            {
            }
            return fallback;
        }

        private static string ColorToHex(Color c)
        {
            return "#" + c.R.ToString("X2", CultureInfo.InvariantCulture)
                + c.G.ToString("X2", CultureInfo.InvariantCulture)
                + c.B.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static double ComputeLuminance(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        }

        private static Color AdjustBrightness(Color c, float factor)
        {
            int r = Math.Max(0, Math.Min(255, (int)Math.Round(c.R * factor)));
            int g = Math.Max(0, Math.Min(255, (int)Math.Round(c.G * factor)));
            int b = Math.Max(0, Math.Min(255, (int)Math.Round(c.B * factor)));
            return Color.FromArgb(c.A, r, g, b); // plugin-lint: allow-canvas-color
        }

        private static ResolvedFonts ResolveFontNames()
        {
            ResolvedFonts rf = new ResolvedFonts();
            rf.DisplayFamily = "Microsoft YaHei UI";
            rf.UiFamily = "Microsoft YaHei UI";
            rf.MonoFamily = "Consolas";
            try
            {
                using (InstalledFontCollection ifc = new InstalledFontCollection())
                {
                    bool hasYaHeiUi = false;
                    bool hasYaHei = false;
                    bool hasConsolas = false;
                    for (int i = 0; i < ifc.Families.Length; i++)
                    {
                        string name = ifc.Families[i].Name;
                        if (string.Equals(name, "Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)) hasYaHeiUi = true;
                        else if (string.Equals(name, "Microsoft YaHei", StringComparison.OrdinalIgnoreCase)) hasYaHei = true;
                        else if (string.Equals(name, "Consolas", StringComparison.OrdinalIgnoreCase)) hasConsolas = true;
                    }
                    rf.UiFamily = hasYaHeiUi ? "Microsoft YaHei UI" : (hasYaHei ? "Microsoft YaHei" : "Segoe UI");
                    rf.DisplayFamily = rf.UiFamily;
                    rf.MonoFamily = hasConsolas ? "Consolas" : rf.UiFamily;
                }
            }
            catch
            {
            }
            return rf;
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

        private static void FillRoundedRect(Graphics g, Brush brush, RectangleF rect, float radius)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath gp = CreateRoundedRectPath(rect, radius))
                g.FillPath(brush, gp);
        }

        private static void DrawRoundedRect(Graphics g, Pen pen, RectangleF rect, float radius)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath gp = CreateRoundedRectPath(rect, radius))
                g.DrawPath(pen, gp);
        }

        private static GraphicsPath CreateRoundedRectPath(RectangleF r, float radius)
        {
            GraphicsPath gp = new GraphicsPath();
            float rad = Math.Max(0f, Math.Min(radius, Math.Min(r.Width, r.Height) * 0.5f));
            if (rad <= 0.2f)
            {
                gp.AddRectangle(r);
                return gp;
            }
            float d = rad * 2f;
            gp.AddArc(r.X, r.Y, d, d, 180f, 90f);
            gp.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            gp.CloseFigure();
            return gp;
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

        private static string FriendlyZoneTag(DielinePanelZone z)
        {
            if (!string.IsNullOrWhiteSpace(z.Label))
                return z.Label.Trim();
            string r = (z.Role ?? "").Trim().ToLowerInvariant();
            if (r == "front") return "正面";
            if (r == "back") return "背面";
            if (r == "left") return "左侧";
            if (r == "right") return "右侧";
            if (r == "top") return "顶盖";
            if (r == "bottom") return "底盖";
            if (r == "lid") return "盒盖";
            if (r == "spine") return "书脊";
            return "";
        }

        private static string ShortenForChip(string raw, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            int sep = s.IndexOfAny(new char[] { '，', ',', '。', '·', '；', ';' });
            if (sep >= 2 && sep <= maxChars + 2)
                return s.Substring(0, sep).Trim();
            if (s.Length <= maxChars)
                return s;
            return s.Substring(0, maxChars).Trim();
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
