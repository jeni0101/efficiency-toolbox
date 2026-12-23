using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Security;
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

        private sealed class ResolvedPalette
        {
            public Color Primary;
            public Color Secondary;
            public Color Accent;
            public Color TextPrimary;
            public Color TextMuted;
            public Color OnAccent;
            public Color CardSurface;
            public Color CardBorder;
            public bool IsDark;
        }

        private sealed class ResolvedFonts
        {
            public string UiFamily;
            public string MonoFamily;
        }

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
            ResolvedPalette pal = ResolvePalette(b, style);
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

                            PaintBaseStyleBackground(g, cleanW, cleanH, style, pal);
                            PaintPanelContents(g, snap, b, cat, style, pal, fonts, productImg, logoImg, pxPerMm);

                            g.Restore(st);
                        }
                    }
                    cleanBytes = EncodePng(cleanBmp);
                }

                return ComposeFinalRenderResult(snap, cleanBytes, includeDielineOverlay, safeMaxEdge, pal);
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

                        // Aspect-fill AI artwork cleanly inside the unfolded dieline sheet
                        RectangleF destRect = ComputeAspectFillRect(srcImg.Width, srcImg.Height, new RectangleF(0, 0, cleanW, cleanH));
                        g.DrawImage(srcImg, destRect);

                        g.Restore(st);
                    }
                }
                cleanBytes = EncodePng(cleanBmp);
            }

            ResolvedPalette defaultPal = ResolvePalette(new PackagingBrief(), PackagingPresets.VisualStyles[0]);
            return ComposeFinalRenderResult(snap, cleanBytes, includeDielineOverlay, safeMaxEdge, defaultPal);
        }

        public static string BuildCompositeSvg(
            DielineDesignSnapshot dieline,
            byte[] cleanArtworkPngBytes,
            double marginMm = 4.0)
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

            string svgContent = BuildCompositeSvg(snap, renderResult.CleanArtworkPngBytes, 4.0);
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

            res.Summary = "已导出 " + res.WrittenFiles.Count + " 个包装设计文件（PNG + 1:1 mm SVG + 设计简报）至 " + dir;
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

        // ==================== Compositing & Overlay ====================

        private static FlatArtworkRenderResult ComposeFinalRenderResult(
            DielineDesignSnapshot snap,
            byte[] cleanArtworkBytes,
            bool includeDielineOverlay,
            int maxEdgePx,
            ResolvedPalette pal)
        {
            double flatW = Math.Max(40.0, snap.FlatWidthMm);
            double flatH = Math.Max(40.0, snap.FlatHeightMm);
            double marginMm = includeDielineOverlay ? Math.Max(10.0, Math.Min(22.0, Math.Max(flatW, flatH) * 0.045)) : 4.0;
            double footerMm = includeDielineOverlay ? Math.Max(11.0, Math.Min(18.0, flatH * 0.065)) : 0.0;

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
                    // Clean bright print-proof artboard backdrop
                    g.Clear(Color.FromArgb(255, 248, 249, 251)); // plugin-lint: allow-canvas-color

                    // Subtle white sheet plate under dieline bounds
                    float padSheet = Math.Max(4f, (float)(marginMm * 0.45 * pxPerMm));
                    RectangleF sheetRect = new RectangleF(
                        Math.Max(2f, offX - padSheet),
                        Math.Max(2f, offY - padSheet),
                        Math.Min(outW - 4f, artW + padSheet * 2f),
                        Math.Min(outH - 4f, artH + padSheet * 2f));
                    using (SolidBrush sheetBrush = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) // plugin-lint: allow-canvas-color
                        g.FillRectangle(sheetBrush, sheetRect);
                    using (Pen sheetBorder = new Pen(Color.FromArgb(255, 224, 229, 236), 1.0f)) // plugin-lint: allow-canvas-color
                        g.DrawRectangle(sheetBorder, sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height);

                    // Draw clean artwork aligned at (offX, offY)
                    using (MemoryStream ms = new MemoryStream(cleanArtworkBytes))
                    using (Image cleanImg = Image.FromStream(ms))
                    {
                        g.DrawImage(cleanImg, new RectangleF(offX, offY, artW, artH));
                    }

                    if (includeDielineOverlay)
                    {
                        DrawCropMarks(g, offX, offY, artW, artH, Math.Max(8f, (float)(marginMm * 0.35 * pxPerMm)));
                        DrawDielineSegmentsOverlay(g, snap.Segments, pxPerMm, offX, offY);
                        DrawPanelZoneBadges(g, snap.PanelZones, pxPerMm, offX, offY);
                        DrawTechnicalFooter(g, snap, outW, outH, (float)(footerMm * pxPerMm), offX);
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
            using (Pen p = new Pen(Color.FromArgb(160, 110, 120, 134), 1.0f)) // plugin-lint: allow-canvas-color
            {
                // Top-Left
                g.DrawLine(p, x - gap - len, y, x - gap, y);
                g.DrawLine(p, x, y - gap - len, x, y - gap);
                // Top-Right
                g.DrawLine(p, x + w + gap, y, x + w + gap + len, y);
                g.DrawLine(p, x + w, y - gap - len, x + w, y - gap);
                // Bottom-Left
                g.DrawLine(p, x - gap - len, y + h, x - gap, y + h);
                g.DrawLine(p, x, y + h + gap, x, y + h + gap + len);
                // Bottom-Right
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

            float baseWidth = Math.Max(1.1f, Math.Min(2.4f, (float)(pxPerMm * 0.32)));

            Color cutColor = Color.FromArgb(235, 215, 43, 88);      // plugin-lint: allow-canvas-color
            Color creaseColor = Color.FromArgb(215, 20, 106, 199); // plugin-lint: allow-canvas-color
            Color perfColor = Color.FromArgb(220, 0, 132, 103);    // plugin-lint: allow-canvas-color
            Color glueColor = Color.FromArgb(200, 170, 100, 0);    // plugin-lint: allow-canvas-color
            Color revColor = Color.FromArgb(215, 147, 51, 234);    // plugin-lint: allow-canvas-color

            using (Pen cutPen = new Pen(cutColor, baseWidth * 1.15f))
            using (Pen creasePen = new Pen(creaseColor, baseWidth))
            using (Pen perfPen = new Pen(perfColor, baseWidth))
            using (Pen gluePen = new Pen(glueColor, baseWidth * 0.9f))
            using (Pen revPen = new Pen(revColor, baseWidth))
            {
                creasePen.DashPattern = new float[] { 5.0f, 3.0f };
                perfPen.DashPattern = new float[] { 2.5f, 2.0f };
                gluePen.DashPattern = new float[] { 1.5f, 2.5f };
                revPen.DashPattern = new float[] { 5.0f, 2.5f, 1.5f, 2.5f };

                // Draw non-cut layers first, then CutContour crisp on top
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

        private static void DrawPanelZoneBadges(
            Graphics g,
            List<DielinePanelZone> zones,
            double pxPerMm,
            float offX,
            float offY)
        {
            if (zones == null || zones.Count == 0)
                return;

            string uiFont = ResolveFontNames().UiFamily;
            float fontPx = Math.Max(9.0f, Math.Min(13.0f, (float)(pxPerMm * 2.4)));
            using (Font f = new Font(uiFont, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush pillBg = new SolidBrush(Color.FromArgb(165, 18, 22, 30))) // plugin-lint: allow-canvas-color
            using (SolidBrush pillFg = new SolidBrush(Color.FromArgb(245, 255, 255, 255))) // plugin-lint: allow-canvas-color
            {
                for (int i = 0; i < zones.Count; i++)
                {
                    DielinePanelZone z = zones[i];
                    if (z == null || z.WidthMm < 24.0 || z.HeightMm < 20.0)
                        continue;
                    string roleTag = FriendlyZoneTag(z);
                    if (string.IsNullOrEmpty(roleTag))
                        continue;

                    float zx = offX + (float)(z.XMm * pxPerMm);
                    float zy = offY + (float)(z.YMm * pxPerMm);
                    SizeF sz = g.MeasureString(roleTag, f);
                    float bw = sz.Width + 10f;
                    float bh = sz.Height + 4f;
                    if (bw > (float)(z.WidthMm * pxPerMm) * 0.7f)
                        continue;

                    RectangleF badge = new RectangleF(zx + 6f, zy + 6f, bw, bh);
                    FillRoundedRect(g, pillBg, badge, 4f);
                    g.DrawString(roleTag, f, pillFg, badge.X + 5f, badge.Y + 2f);
                }
            }
        }

        private static void DrawTechnicalFooter(
            Graphics g,
            DielineDesignSnapshot snap,
            int outW,
            int outH,
            float footerH,
            float leftMargin)
        {
            if (footerH < 14f)
                return;

            float yTop = outH - footerH;
            string uiFont = ResolveFontNames().UiFamily;
            float fontPx = Math.Max(10.5f, Math.Min(16.0f, footerH * 0.42f));

            using (Pen divider = new Pen(Color.FromArgb(255, 222, 227, 234), 1.0f)) // plugin-lint: allow-canvas-color
                g.DrawLine(divider, leftMargin, yTop, outW - leftMargin, yTop);

            string boxDesc = ((snap.BoxCode ?? "").Trim() + " " + (snap.BoxName ?? "").Trim()).Trim();
            if (string.IsNullOrEmpty(boxDesc)) boxDesc = "标准包装刀线";
            string leftText = boxDesc + "  ·  "
                + FmtMm(snap.LengthMm) + " × " + FmtMm(snap.WidthMm) + " × " + FmtMm(snap.HeightMm) + " mm"
                + "  |  展开 " + FmtMm(snap.FlatWidthMm) + " × " + FmtMm(snap.FlatHeightMm) + " mm"
                + (string.IsNullOrWhiteSpace(snap.PaperName) ? "" : ("  ·  " + snap.PaperName + " " + FmtMm(snap.PaperThicknessMm) + "mm"));

            using (Font f = new Font(uiFont, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(255, 62, 72, 86))) // plugin-lint: allow-canvas-color
            using (SolidBrush cutBrush = new SolidBrush(Color.FromArgb(255, 215, 43, 88))) // plugin-lint: allow-canvas-color
            using (SolidBrush creaseBrush = new SolidBrush(Color.FromArgb(255, 20, 106, 199))) // plugin-lint: allow-canvas-color
            {
                float textY = yTop + (footerH - fontPx) * 0.45f;
                g.DrawString(leftText, f, textBrush, leftMargin, textY);

                string legendRight = "■ 刀线 Cut   ┄ 压痕 Crease";
                SizeF legendSz = g.MeasureString(legendRight, f);
                float lx = outW - leftMargin - legendSz.Width;
                if (lx > leftMargin + g.MeasureString(leftText, f).Width + 16f)
                {
                    string part1 = "■ 刀线 Cut   ";
                    g.DrawString(part1, f, cutBrush, lx, textY);
                    float w1 = g.MeasureString(part1, f).Width;
                    g.DrawString("┄ 压痕 Crease", f, creaseBrush, lx + w1, textY);
                }
            }
        }

        // ==================== Base Style & Panel Content Painting ====================

        private static void PaintBaseStyleBackground(
            Graphics g,
            int w,
            int h,
            VisualStylePreset style,
            ResolvedPalette pal)
        {
            RectangleF full = new RectangleF(0, 0, w, h);
            using (LinearGradientBrush bg = new LinearGradientBrush(full, pal.Primary, pal.Secondary, 125f))
                g.FillRectangle(bg, full);

            string sk = style != null ? style.Key : "tech_white";

            if (string.Equals(sk, "gaming_dark", StringComparison.OrdinalIgnoreCase))
            {
                // Sleek cyber diagonal energy stripes & subtle tech grid
                using (SolidBrush stripe = new SolidBrush(Color.FromArgb(26, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                {
                    PointF[] poly1 = new PointF[]
                    {
                        new PointF(w * 0.08f, 0),
                        new PointF(w * 0.22f, 0),
                        new PointF(w * 0.02f, h),
                        new PointF(-w * 0.12f, h)
                    };
                    g.FillPolygon(stripe, poly1);

                    PointF[] poly2 = new PointF[]
                    {
                        new PointF(w * 0.72f, 0),
                        new PointF(w * 0.80f, 0),
                        new PointF(w * 0.60f, h),
                        new PointF(w * 0.52f, h)
                    };
                    g.FillPolygon(stripe, poly2);
                }
                using (Pen glowLine = new Pen(Color.FromArgb(30, pal.Accent.R, pal.Accent.G, pal.Accent.B), Math.Max(1.2f, w * 0.0014f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawLine(glowLine, w * 0.08f, 0, -w * 0.12f, h);
                    g.DrawLine(glowLine, w * 0.22f, 0, w * 0.02f, h);
                    g.DrawLine(glowLine, w * 0.72f, 0, w * 0.52f, h);
                }
            }
            else if (string.Equals(sk, "vibrant_pop", StringComparison.OrdinalIgnoreCase))
            {
                // Bold pop geometric color block wave across lower third
                using (SolidBrush block = new SolidBrush(Color.FromArgb(34, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                {
                    PointF[] diag = new PointF[]
                    {
                        new PointF(0, h * 0.68f),
                        new PointF(w, h * 0.56f),
                        new PointF(w, h),
                        new PointF(0, h)
                    };
                    g.FillPolygon(block, diag);
                }
                using (SolidBrush topStrip = new SolidBrush(Color.FromArgb(210, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                {
                    g.FillRectangle(topStrip, 0, 0, w, Math.Max(6f, h * 0.018f));
                }
            }
            else if (string.Equals(sk, "kraft_eco", StringComparison.OrdinalIgnoreCase))
            {
                // Subtle organic kraft fiber micro-striations
                using (Pen fiber = new Pen(Color.FromArgb(22, 90, 68, 44), 1.0f)) // plugin-lint: allow-canvas-color
                {
                    float step = Math.Max(5f, h / 120f);
                    for (float y = 0; y < h; y += step)
                    {
                        g.DrawLine(fiber, 0, y, w, y + ((int)y % 3 - 1));
                    }
                }
            }
            else if (string.Equals(sk, "matte_luxury", StringComparison.OrdinalIgnoreCase))
            {
                // Subtle diagonal satin sheen
                using (SolidBrush sheen = new SolidBrush(Color.FromArgb(18, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                {
                    PointF[] band = new PointF[]
                    {
                        new PointF(w * 0.25f, 0),
                        new PointF(w * 0.58f, 0),
                        new PointF(w * 0.35f, h),
                        new PointF(w * 0.02f, h)
                    };
                    g.FillPolygon(sheen, band);
                }
            }
            else if (string.Equals(sk, "fresh_guochao", StringComparison.OrdinalIgnoreCase))
            {
                // Soft concentric botanical halo arcs
                using (Pen arcPen = new Pen(Color.FromArgb(35, pal.Accent.R, pal.Accent.G, pal.Accent.B), Math.Max(1.2f, w * 0.0018f))) // plugin-lint: allow-canvas-color
                {
                    float r = Math.Min(w, h) * 0.42f;
                    g.DrawEllipse(arcPen, w * 0.12f - r * 0.5f, h * 0.25f - r * 0.5f, r, r);
                    g.DrawEllipse(arcPen, w * 0.78f - r * 0.4f, h * 0.72f - r * 0.4f, r * 0.85f, r * 0.85f);
                }
            }
            else
            {
                // Tech white architectural subtle accent header rule
                using (SolidBrush topBar = new SolidBrush(Color.FromArgb(225, pal.Accent.R, pal.Accent.G, pal.Accent.B))) // plugin-lint: allow-canvas-color
                    g.FillRectangle(topBar, 0, 0, w, Math.Max(5f, h * 0.012f));
            }
        }

        private static void PaintPanelContents(
            Graphics g,
            DielineDesignSnapshot snap,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            VisualStylePreset style,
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
                PaintFrontHeroPanel(g, fallbackRect, brief, cat, style, pal, fonts, productImg, logoImg);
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
                    PaintFrontHeroPanel(g, rect, brief, cat, style, pal, fonts, productImg, logoImg);
                    hasPaintedFront = true;
                }
                else if (role == "back")
                {
                    PaintBackSpecPanel(g, rect, brief, style, pal, fonts);
                }
                else if (role == "left" || role == "right")
                {
                    PaintSidePanel(g, rect, brief, style, pal, fonts, role == "left");
                }
                else if (role == "top" || role == "lid" || role == "spine")
                {
                    PaintTopFlapPanel(g, rect, brief, pal, fonts, logoImg);
                }
                else if (role == "bottom")
                {
                    PaintBottomFlapPanel(g, rect, brief, pal, fonts);
                }
            }

            // Guarantee at least one hero panel if custom dieline only had generic roles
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
                    PaintFrontHeroPanel(g, r, brief, cat, style, pal, fonts, productImg, logoImg);
                }
            }
        }

        private static void PaintFrontHeroPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            VisualStylePreset style,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image productImg,
            Image logoImg)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float padX = Math.Max(8f, panel.Width * 0.085f);
            float padY = Math.Max(8f, panel.Height * 0.065f);
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(10f, panel.Width - padX * 2f), Math.Max(10f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            // Luxury / Guochao fine decorative frame inside hero panel
            if (style != null && (style.Key == "matte_luxury" || style.Key == "fresh_guochao" || style.Key == "kraft_eco"))
            {
                float inset = Math.Max(5f, unit * 0.032f);
                using (Pen framePen = new Pen(Color.FromArgb(120, pal.Accent.R, pal.Accent.G, pal.Accent.B), Math.Max(1.0f, unit * 0.005f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawRectangle(framePen, panel.X + inset, panel.Y + inset, panel.Width - inset * 2f, panel.Height - inset * 2f);
                }
            }

            // 1. Top Header Band: Brand Logo / Name (left) + Model Code Pill (right)
            float headerH = Math.Max(16f, inner.Height * 0.105f);
            RectangleF headerRect = new RectangleF(inner.X, inner.Y + Math.Max(2f, unit * 0.015f), inner.Width, headerH);

            string brandText = string.IsNullOrWhiteSpace(brief.BrandName) ? cat.DefaultBrandName : brief.BrandName.Trim();
            string modelText = string.IsNullOrWhiteSpace(brief.ModelCode) ? cat.DefaultModelCode : brief.ModelCode.Trim();

            if (logoImg != null)
            {
                RectangleF logoSlot = new RectangleF(headerRect.X, headerRect.Y, headerRect.Width * 0.48f, headerRect.Height * 0.88f);
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, logoSlot, false);
                g.DrawImage(logoImg, fit);
            }
            else if (!string.IsNullOrWhiteSpace(brandText))
            {
                float brandFontPx = ClampF(unit * 0.068f, 10f, Math.Max(12f, headerH * 0.68f));
                using (Font bf = new Font(fonts.UiFamily, brandFontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(pal.TextPrimary))
                {
                    g.DrawString(brandText.ToUpperInvariant(), bf, br, headerRect.X, headerRect.Y + (headerH - brandFontPx) * 0.22f);
                }
            }

            if (!string.IsNullOrWhiteSpace(modelText))
            {
                float pillFontPx = ClampF(unit * 0.042f, 8.5f, 15.5f);
                using (Font mf = new Font(fonts.MonoFamily, pillFontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    SizeF msz = g.MeasureString(modelText, mf);
                    float pw = Math.Min(headerRect.Width * 0.42f, msz.Width + pillFontPx * 1.1f);
                    float ph = msz.Height + pillFontPx * 0.45f;
                    RectangleF pill = new RectangleF(headerRect.Right - pw, headerRect.Y + (headerH - ph) * 0.22f, pw, ph);
                    using (SolidBrush pillBg = new SolidBrush(pal.Accent))
                    using (SolidBrush pillFg = new SolidBrush(pal.OnAccent))
                    {
                        FillRoundedRect(g, pillBg, pill, ph * 0.48f);
                        StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
                        g.DrawString(modelText, mf, pillFg, pill, sf);
                    }
                }
            }

            // 2. Center Hero Visual Area (Product Photo or crisp Category Vector Silhouette)
            float heroTop = headerRect.Bottom + inner.Height * 0.018f;
            float heroH = inner.Height * 0.42f;
            RectangleF heroRect = new RectangleF(inner.X, heroTop, inner.Width, heroH);

            // Soft studio radial spotlight behind hero product
            DrawStudioSpotlight(g, heroRect, pal);

            if (productImg != null)
            {
                RectangleF paddedHero = new RectangleF(
                    heroRect.X + heroRect.Width * 0.06f,
                    heroRect.Y + heroRect.Height * 0.04f,
                    heroRect.Width * 0.88f,
                    heroRect.Height * 0.92f);
                RectangleF fit = ComputeAspectFitRect(productImg.Width, productImg.Height, paddedHero, true);
                g.DrawImage(productImg, fit);
            }
            else
            {
                DrawCategoryHeroSilhouette(g, heroRect, cat.Key, pal);
            }

            // 3. Lower Typography Block: Product Name + Tagline + Highlight Chips
            float textTop = heroRect.Bottom + inner.Height * 0.025f;
            float textAvailH = Math.Max(24f, inner.Bottom - textTop);

            string prodName = string.IsNullOrWhiteSpace(brief.ProductName) ? cat.DefaultProductName : brief.ProductName.Trim();
            string tagline = string.IsNullOrWhiteSpace(brief.Tagline) ? cat.DefaultTagline : brief.Tagline.Trim();

            float titleScale = prodName.Length > 14 ? 0.064f : 0.074f;
            float titlePx = ClampF(unit * titleScale, 10.5f, Math.Max(13f, textAvailH * 0.27f));
            float subPx = ClampF(unit * 0.041f, 8.5f, Math.Max(9.5f, textAvailH * 0.145f));

            using (Font titleFont = new Font(fonts.UiFamily, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font subFont = new Font(fonts.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush titleBrush = new SolidBrush(pal.TextPrimary))
            using (SolidBrush subBrush = new SolidBrush(pal.TextMuted))
            using (SolidBrush accentBrush = new SolidBrush(pal.Accent))
            {
                // Accent micro bar above product title
                float barW = Math.Max(18f, inner.Width * 0.15f);
                float barH = Math.Max(2.5f, unit * 0.011f);
                FillRoundedRect(g, accentBrush, new RectangleF(inner.X, textTop, barW, barH), barH * 0.5f);

                float yCur = textTop + barH + Math.Max(4f, unit * 0.018f);
                StringFormat wrapFmt = new StringFormat { Trimming = StringTrimming.EllipsisWord };

                List<string> pts = brief.GetSellingPointLines();
                float chipFontPx = ClampF(unit * 0.036f, 8f, 12.5f);
                float chipReserveH = pts.Count > 0 ? (chipFontPx * 2.15f) : 0f;
                float copyBottom = inner.Bottom - chipReserveH;

                float maxTitleH = Math.Min(titlePx * 2.75f, Math.Max(titlePx * 1.4f, copyBottom - yCur - subPx * 1.4f));
                SizeF measuredTitle = g.MeasureString(prodName, titleFont, (int)inner.Width, wrapFmt);
                float drawnTitleH = Math.Min(maxTitleH, measuredTitle.Height + 2f);
                g.DrawString(prodName, titleFont, titleBrush, new RectangleF(inner.X, yCur, inner.Width, drawnTitleH + 2f), wrapFmt);
                yCur += drawnTitleH + Math.Max(4f, unit * 0.014f);

                if (!string.IsNullOrWhiteSpace(tagline) && yCur + subPx * 1.15f <= copyBottom)
                {
                    float tagMaxH = Math.Max(subPx * 1.35f, copyBottom - yCur);
                    SizeF measuredTag = g.MeasureString(tagline, subFont, (int)inner.Width, wrapFmt);
                    float drawnTagH = Math.Min(tagMaxH, measuredTag.Height + 2f);
                    g.DrawString(tagline, subFont, subBrush, new RectangleF(inner.X, yCur, inner.Width, drawnTagH + 2f), wrapFmt);
                }

                // Bottom compact highlight chips (up to 3 short keywords from SellingPoints)
                if (pts.Count > 0 && chipReserveH > 0f)
                {
                    using (Font chipFont = new Font(fonts.UiFamily, chipFontPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush chipBg = new SolidBrush(pal.CardSurface))
                    using (Pen chipBorder = new Pen(pal.CardBorder, 1.0f))
                    {
                        float cx = inner.X;
                        float chipH = chipFontPx * 1.75f;
                        float cy = inner.Bottom - chipH;
                        for (int i = 0; i < pts.Count && i < 3; i++)
                        {
                            string shortPt = ShortenForChip(pts[i], 9);
                            SizeF csz = g.MeasureString(shortPt, chipFont);
                            float cw = csz.Width + chipFontPx * 1.1f;
                            if (cx + cw > inner.Right + 1f)
                                break;
                            RectangleF chipRect = new RectangleF(cx, cy, cw, chipH);
                            FillRoundedRect(g, chipBg, chipRect, chipH * 0.45f);
                            DrawRoundedRect(g, chipBorder, chipRect, chipH * 0.45f);
                            StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                            g.DrawString(shortPt, chipFont, titleBrush, chipRect, csf);
                            cx += cw + Math.Max(4f, unit * 0.018f);
                        }
                    }
                }
            }

            g.Restore(st);
        }

        private static void PaintBackSpecPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            VisualStylePreset style,
            ResolvedPalette pal,
            ResolvedFonts fonts)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float padX = Math.Max(8f, panel.Width * 0.085f);
            float padY = Math.Max(8f, panel.Height * 0.065f);
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(10f, panel.Width - padX * 2f), Math.Max(10f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            float headPx = ClampF(unit * 0.062f, 9.5f, 22f);
            float bodyPx = ClampF(unit * 0.044f, 8f, 15.5f);
            float smallPx = ClampF(unit * 0.036f, 7.5f, 13f);

            float yCur = inner.Y;

            // Header
            using (Font headFont = new Font(fonts.UiFamily, headPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font labelFont = new Font(fonts.UiFamily, smallPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font bodyFont = new Font(fonts.UiFamily, bodyPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
            using (SolidBrush muted = new SolidBrush(pal.TextMuted))
            using (SolidBrush accent = new SolidBrush(pal.Accent))
            using (Pen rule = new Pen(pal.CardBorder, 1.0f))
            {
                string headerTitle = string.IsNullOrWhiteSpace(brief.ProductName) ? "产品特性与规格" : brief.ProductName.Trim();
                g.DrawString(headerTitle, headFont, fg, new RectangleF(inner.X, yCur, inner.Width, headPx * 1.55f),
                    new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
                yCur += headPx * 1.55f;

                g.DrawLine(rule, inner.X, yCur, inner.Right, yCur);
                yCur += Math.Max(6f, unit * 0.028f);

                // Reserve bottom compliance + barcode height
                float bottomReserve = brief.IncludeComplianceIcons ? Math.Max(34f, inner.Height * 0.22f) : Math.Max(18f, inner.Height * 0.10f);
                float contentBottom = inner.Bottom - bottomReserve;

                // Selling Points list
                List<string> points = brief.GetSellingPointLines();
                if (points.Count > 0 && yCur + bodyPx * 2f < contentBottom)
                {
                    g.DrawString("核心卖点  /  KEY FEATURES", labelFont, accent, inner.X, yCur);
                    yCur += smallPx * 1.6f;

                    float dotR = Math.Max(2.2f, bodyPx * 0.22f);
                    for (int i = 0; i < points.Count && i < 5; i++)
                    {
                        if (yCur + bodyPx * 1.4f > contentBottom - inner.Height * 0.14f)
                            break;
                        g.FillEllipse(accent, inner.X, yCur + bodyPx * 0.45f - dotR, dotR * 2f, dotR * 2f);
                        RectangleF ptRect = new RectangleF(inner.X + dotR * 3.5f, yCur, inner.Width - dotR * 3.5f, bodyPx * 2.5f);
                        SizeF sz = g.MeasureString(points[i], bodyFont, (int)ptRect.Width);
                        float h = Math.Min(ptRect.Height, sz.Height);
                        g.DrawString(points[i], bodyFont, fg, new RectangleF(ptRect.X, ptRect.Y, ptRect.Width, h + 2f));
                        yCur += h + Math.Max(4f, bodyPx * 0.35f);
                    }
                    yCur += Math.Max(4f, unit * 0.02f);
                }

                // Spec Card
                if (!string.IsNullOrWhiteSpace(brief.SpecSummary) && yCur + smallPx * 3f < contentBottom)
                {
                    float cardH = Math.Min(contentBottom - yCur - 4f, Math.Max(smallPx * 3.6f, inner.Height * 0.24f));
                    RectangleF specCard = new RectangleF(inner.X, yCur, inner.Width, cardH);
                    using (SolidBrush cardBg = new SolidBrush(pal.CardSurface))
                    {
                        FillRoundedRect(g, cardBg, specCard, Math.Max(4f, unit * 0.02f));
                        DrawRoundedRect(g, rule, specCard, Math.Max(4f, unit * 0.02f));
                    }
                    float cPad = Math.Max(6f, unit * 0.025f);
                    g.DrawString("规格参数  /  SPECIFICATIONS", labelFont, accent, specCard.X + cPad, specCard.Y + cPad * 0.75f);
                    RectangleF specTextRect = new RectangleF(
                        specCard.X + cPad,
                        specCard.Y + cPad * 0.75f + smallPx * 1.45f,
                        specCard.Width - cPad * 2f,
                        Math.Max(10f, specCard.Height - cPad * 1.5f - smallPx * 1.45f));
                    g.DrawString(brief.SpecSummary.Trim(), bodyFont, muted, specTextRect);
                }

                // Bottom Compliance Icons & Vector Barcode Block
                RectangleF footerArea = new RectangleF(inner.X, inner.Bottom - bottomReserve + 4f, inner.Width, bottomReserve - 4f);
                if (brief.IncludeComplianceIcons)
                {
                    DrawComplianceAndBarcodeBlock(g, footerArea, brief, pal, fonts);
                }
                else
                {
                    string brandFoot = (string.IsNullOrWhiteSpace(brief.BrandName) ? "" : (brief.BrandName.Trim() + "  ·  "))
                        + (brief.ModelCode ?? "").Trim();
                    g.DrawString(brandFoot, bodyFont, muted, footerArea.X, footerArea.Bottom - bodyPx * 1.35f);
                }
            }

            g.Restore(st);
        }

        private static void PaintSidePanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            VisualStylePreset style,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            bool isLeft)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float padX = Math.Max(5f, panel.Width * 0.12f);
            float padY = Math.Max(8f, panel.Height * 0.08f);
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(8f, panel.Width - padX * 2f), Math.Max(8f, panel.Height - padY * 2f));
            float unit = Math.Min(panel.Width, panel.Height);

            // Side vertical accent stripe
            using (SolidBrush accent = new SolidBrush(pal.Accent))
            {
                float sw = Math.Max(3f, panel.Width * 0.05f);
                g.FillRectangle(accent, isLeft ? panel.X : (panel.Right - sw), panel.Y + panel.Height * 0.08f, sw, panel.Height * 0.84f);
            }

            string brand = string.IsNullOrWhiteSpace(brief.BrandName) ? "STUDIO" : brief.BrandName.Trim().ToUpperInvariant();
            string prod = string.IsNullOrWhiteSpace(brief.ProductName) ? "" : brief.ProductName.Trim();
            string model = string.IsNullOrWhiteSpace(brief.ModelCode) ? "" : brief.ModelCode.Trim();

            float brandPx = ClampF(unit * 0.115f, 8.5f, 17f);
            float bodyPx = ClampF(unit * 0.082f, 7.5f, 13f);

            using (Font bf = new Font(fonts.UiFamily, brandPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font mf = new Font(fonts.UiFamily, bodyPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
            using (SolidBrush muted = new SolidBrush(pal.TextMuted))
            using (SolidBrush accent = new SolidBrush(pal.Accent))
            using (Pen rule = new Pen(pal.CardBorder, 1.0f))
            {
                StringFormat centerFmt = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
                g.DrawString(brand, bf, fg, new RectangleF(inner.X, inner.Y + Math.Max(6f, unit * 0.05f), inner.Width, brandPx * 2.2f), centerFmt);

                float midY = inner.Y + inner.Height * 0.28f;
                g.DrawLine(rule, inner.X + inner.Width * 0.22f, midY - 10f, inner.Right - inner.Width * 0.22f, midY - 10f);
                if (!string.IsNullOrWhiteSpace(prod))
                {
                    g.DrawString(prod, mf, fg, new RectangleF(inner.X, midY, inner.Width, inner.Height * 0.22f), centerFmt);
                }

                List<string> pts = brief.GetSellingPointLines();
                if (pts.Count > 0)
                {
                    float py = inner.Y + inner.Height * 0.54f;
                    for (int i = 0; i < pts.Count && i < 2; i++)
                    {
                        string chip = ShortenForChip(pts[i], 10);
                        g.DrawString("· " + chip, mf, muted, new RectangleF(inner.X, py, inner.Width, bodyPx * 1.9f), centerFmt);
                        py += bodyPx * 2.0f;
                    }
                }

                // Bottom model tag
                if (!string.IsNullOrWhiteSpace(model))
                {
                    float tagH = bodyPx * 1.9f;
                    RectangleF tagRect = new RectangleF(inner.X, inner.Bottom - tagH, inner.Width, tagH);
                    using (SolidBrush cardBg = new SolidBrush(pal.CardSurface))
                        FillRoundedRect(g, cardBg, tagRect, 4f);
                    StringFormat tf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(model, mf, accent, tagRect, tf);
                }
            }

            g.Restore(st);
        }

        private static void PaintTopFlapPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ResolvedPalette pal,
            ResolvedFonts fonts,
            Image logoImg)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            float padX = Math.Max(6f, panel.Width * 0.10f);
            float padY = Math.Max(4f, panel.Height * 0.14f);
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(8f, panel.Width - padX * 2f), Math.Max(8f, panel.Height - padY * 2f));

            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, inner, true);
                g.DrawImage(logoImg, fit);
            }
            else
            {
                string label = string.IsNullOrWhiteSpace(brief.BrandName) ? brief.ProductName : brief.BrandName.Trim().ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(label))
                {
                    float fontPx = ClampF(Math.Min(inner.Height * 0.42f, inner.Width * 0.14f), 9f, 22f);
                    using (Font f = new Font(fonts.UiFamily, fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush fg = new SolidBrush(pal.TextPrimary))
                    {
                        StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
                        g.DrawString(label, f, fg, inner, sf);
                    }
                }
            }

            g.Restore(st);
        }

        private static void PaintBottomFlapPanel(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ResolvedPalette pal,
            ResolvedFonts fonts)
        {
            GraphicsState st = g.Save();
            g.SetClip(panel, CombineMode.Intersect);

            string text = ((brief.BrandName ?? "").Trim() + "  " + (brief.ModelCode ?? "").Trim()).Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                float fontPx = ClampF(Math.Min(panel.Height * 0.28f, panel.Width * 0.08f), 8f, 14f);
                using (Font f = new Font(fonts.MonoFamily, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush muted = new SolidBrush(pal.TextMuted))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
                    g.DrawString(text, f, muted, panel, sf);
                }
            }

            g.Restore(st);
        }

        private static void DrawStudioSpotlight(Graphics g, RectangleF heroRect, ResolvedPalette pal)
        {
            float cx = heroRect.X + heroRect.Width * 0.5f;
            float cy = heroRect.Y + heroRect.Height * 0.5f;
            float rx = heroRect.Width * 0.44f;
            float ry = heroRect.Height * 0.44f;
            if (rx < 8f || ry < 8f) return;

            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = pal.IsDark
                        ? Color.FromArgb(62, pal.Accent.R, pal.Accent.G, pal.Accent.B) // plugin-lint: allow-canvas-color
                        : Color.FromArgb(42, pal.Accent.R, pal.Accent.G, pal.Accent.B); // plugin-lint: allow-canvas-color
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, pal.Accent.R, pal.Accent.G, pal.Accent.B) }; // plugin-lint: allow-canvas-color
                    g.FillPath(pgb, gp);
                }
            }
        }

        private static void DrawCategoryHeroSilhouette(Graphics g, RectangleF heroRect, string categoryKey, ResolvedPalette pal)
        {
            float cx = heroRect.X + heroRect.Width * 0.5f;
            float cy = heroRect.Y + heroRect.Height * 0.5f;
            float s = Math.Min(heroRect.Width, heroRect.Height) * 0.72f;
            if (s < 16f) return;

            Color bodyFill = pal.IsDark
                ? Color.FromArgb(245, 38, 45, 62)   // plugin-lint: allow-canvas-color
                : Color.FromArgb(245, 255, 255, 255); // plugin-lint: allow-canvas-color
            Color bodyShade = pal.IsDark
                ? Color.FromArgb(245, 24, 29, 42)   // plugin-lint: allow-canvas-color
                : Color.FromArgb(245, 226, 232, 240); // plugin-lint: allow-canvas-color
            Color strokeCol = pal.IsDark
                ? Color.FromArgb(210, 140, 160, 195) // plugin-lint: allow-canvas-color
                : Color.FromArgb(190, 60, 72, 92);   // plugin-lint: allow-canvas-color

            float lw = Math.Max(1.4f, s * 0.022f);

            // Soft contact shadow ellipse underneath product silhouette
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(pal.IsDark ? 85 : 35, 0, 0, 0))) // plugin-lint: allow-canvas-color
            {
                g.FillEllipse(shadow, cx - s * 0.38f, cy + s * 0.34f, s * 0.76f, s * 0.14f);
            }

            using (LinearGradientBrush bodyBrush = new LinearGradientBrush(
                new RectangleF(cx - s * 0.5f, cy - s * 0.5f, s, s), bodyFill, bodyShade, 135f))
            using (Pen strokePen = new Pen(strokeCol, lw))
            using (Pen accentPen = new Pen(pal.Accent, lw * 1.15f))
            using (SolidBrush accentBrush = new SolidBrush(pal.Accent))
            {
                if (categoryKey == "earbuds")
                {
                    // Charging case + twin TWS earbuds
                    RectangleF caseRect = new RectangleF(cx - s * 0.32f, cy - s * 0.12f, s * 0.64f, s * 0.44f);
                    FillRoundedRect(g, bodyBrush, caseRect, s * 0.16f);
                    DrawRoundedRect(g, strokePen, caseRect, s * 0.16f);
                    g.DrawLine(strokePen, caseRect.X + s * 0.04f, caseRect.Y + caseRect.Height * 0.34f, caseRect.Right - s * 0.04f, caseRect.Y + caseRect.Height * 0.34f);
                    g.FillEllipse(accentBrush, cx - s * 0.025f, caseRect.Y + caseRect.Height * 0.52f, s * 0.05f, s * 0.05f);

                    // Left & Right floating earbuds above case
                    RectangleF budL = new RectangleF(cx - s * 0.24f, cy - s * 0.36f, s * 0.16f, s * 0.16f);
                    RectangleF budR = new RectangleF(cx + s * 0.08f, cy - s * 0.36f, s * 0.16f, s * 0.16f);
                    g.FillEllipse(bodyBrush, budL); g.DrawEllipse(strokePen, budL);
                    g.FillEllipse(bodyBrush, budR); g.DrawEllipse(strokePen, budR);
                    FillRoundedRect(g, bodyBrush, new RectangleF(budL.X + s * 0.05f, budL.Bottom - s * 0.03f, s * 0.06f, s * 0.18f), s * 0.03f);
                    DrawRoundedRect(g, strokePen, new RectangleF(budL.X + s * 0.05f, budL.Bottom - s * 0.03f, s * 0.06f, s * 0.18f), s * 0.03f);
                    FillRoundedRect(g, bodyBrush, new RectangleF(budR.X + s * 0.05f, budR.Bottom - s * 0.03f, s * 0.06f, s * 0.18f), s * 0.03f);
                    DrawRoundedRect(g, strokePen, new RectangleF(budR.X + s * 0.05f, budR.Bottom - s * 0.03f, s * 0.06f, s * 0.18f), s * 0.03f);
                }
                else if (categoryKey == "mouse")
                {
                    // Streamlined symmetric gaming mouse
                    RectangleF body = new RectangleF(cx - s * 0.24f, cy - s * 0.42f, s * 0.48f, s * 0.80f);
                    FillRoundedRect(g, bodyBrush, body, s * 0.22f);
                    DrawRoundedRect(g, strokePen, body, s * 0.22f);
                    g.DrawLine(strokePen, cx, body.Y, cx, body.Y + body.Height * 0.34f);
                    g.DrawLine(strokePen, body.X + s * 0.04f, body.Y + body.Height * 0.34f, body.Right - s * 0.04f, body.Y + body.Height * 0.34f);
                    RectangleF wheel = new RectangleF(cx - s * 0.035f, body.Y + body.Height * 0.11f, s * 0.07f, body.Height * 0.16f);
                    FillRoundedRect(g, accentBrush, wheel, s * 0.03f);
                    g.DrawArc(accentPen, body.X + s * 0.08f, body.Bottom - s * 0.22f, body.Width - s * 0.16f, s * 0.14f, 15f, 150f);
                }
                else if (categoryKey == "keyboard")
                {
                    // 75% mechanical keyboard top-down chassis + keycap grid
                    float kw = Math.Min(heroRect.Width * 0.86f, s * 1.45f);
                    float kh = kw * 0.40f;
                    RectangleF kb = new RectangleF(cx - kw * 0.5f, cy - kh * 0.5f, kw, kh);
                    FillRoundedRect(g, bodyBrush, kb, kh * 0.10f);
                    DrawRoundedRect(g, strokePen, kb, kh * 0.10f);

                    int rows = 5;
                    int cols = 13;
                    float pad = kh * 0.10f;
                    float gap = Math.Max(1.5f, kw * 0.012f);
                    float keyW = (kw - pad * 2f - gap * (cols - 1)) / cols;
                    float keyH = (kh - pad * 2f - gap * (rows - 1)) / rows;
                    using (SolidBrush keyFill = new SolidBrush(Color.FromArgb(pal.IsDark ? 180 : 120, strokeCol.R, strokeCol.G, strokeCol.B))) // plugin-lint: allow-canvas-color
                    {
                        for (int r = 0; r < rows; r++)
                        {
                            for (int c = 0; c < cols; c++)
                            {
                                bool isAccentKey = (r == 0 && c == 0) || (r == rows - 1 && c == cols - 1) || (r == 2 && c == cols - 1);
                                float kx = kb.X + pad + c * (keyW + gap);
                                float ky = kb.Y + pad + r * (keyH + gap);
                                float wSpan = (r == rows - 1 && c == 4) ? (keyW * 4f + gap * 3f) : keyW;
                                if (r == rows - 1 && c > 4 && c < 8) continue;
                                FillRoundedRect(g, isAccentKey ? accentBrush : keyFill, new RectangleF(kx, ky, wSpan, keyH), Math.Max(1.2f, keyH * 0.18f));
                            }
                        }
                    }
                }
                else if (categoryKey == "powerbank")
                {
                    // GaN fast charger / powerbank with digital power screen & USB-C ports
                    RectangleF pb = new RectangleF(cx - s * 0.28f, cy - s * 0.40f, s * 0.56f, s * 0.78f);
                    FillRoundedRect(g, bodyBrush, pb, s * 0.09f);
                    DrawRoundedRect(g, strokePen, pb, s * 0.09f);
                    RectangleF screen = new RectangleF(pb.X + pb.Width * 0.16f, pb.Y + pb.Height * 0.14f, pb.Width * 0.68f, pb.Height * 0.30f);
                    using (SolidBrush scrBg = new SolidBrush(Color.FromArgb(240, 16, 20, 28))) // plugin-lint: allow-canvas-color
                        FillRoundedRect(g, scrBg, screen, s * 0.04f);
                    using (Font wf = new Font(ResolveFontNames().MonoFamily, Math.Max(9f, s * 0.12f), FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                        g.DrawString("100W", wf, accentBrush, screen, sf);
                    }
                    // USB-C port slots
                    for (int p = 0; p < 2; p++)
                    {
                        float px = pb.X + pb.Width * (0.26f + p * 0.30f);
                        FillRoundedRect(g, strokePen.Brush, new RectangleF(px, pb.Bottom - pb.Height * 0.18f, pb.Width * 0.18f, pb.Height * 0.055f), s * 0.02f);
                    }
                }
                else if (categoryKey == "wearable")
                {
                    // Smartwatch bands + circular bezel + hands
                    RectangleF band = new RectangleF(cx - s * 0.14f, cy - s * 0.44f, s * 0.28f, s * 0.86f);
                    FillRoundedRect(g, bodyBrush, band, s * 0.08f);
                    DrawRoundedRect(g, strokePen, band, s * 0.08f);
                    RectangleF dial = new RectangleF(cx - s * 0.28f, cy - s * 0.28f, s * 0.56f, s * 0.56f);
                    g.FillEllipse(bodyBrush, dial);
                    g.DrawEllipse(accentPen, dial);
                    RectangleF innerDial = new RectangleF(cx - s * 0.22f, cy - s * 0.22f, s * 0.44f, s * 0.44f);
                    using (SolidBrush dialBg = new SolidBrush(Color.FromArgb(240, 18, 22, 30))) // plugin-lint: allow-canvas-color
                        g.FillEllipse(dialBg, innerDial);
                    g.DrawLine(accentPen, cx, cy, cx + s * 0.11f, cy - s * 0.10f);
                    g.DrawLine(strokePen, cx, cy, cx - s * 0.07f, cy - s * 0.13f);
                }
                else if (categoryKey == "beauty")
                {
                    // Minimalist glass serum dropper bottle
                    RectangleF cap = new RectangleF(cx - s * 0.08f, cy - s * 0.42f, s * 0.16f, s * 0.18f);
                    FillRoundedRect(g, accentBrush, cap, s * 0.04f);
                    RectangleF neck = new RectangleF(cx - s * 0.11f, cap.Bottom - 1f, s * 0.22f, s * 0.08f);
                    g.FillRectangle(bodyBrush, neck); g.DrawRectangle(strokePen, neck.X, neck.Y, neck.Width, neck.Height);
                    RectangleF bottle = new RectangleF(cx - s * 0.22f, neck.Bottom, s * 0.44f, s * 0.52f);
                    FillRoundedRect(g, bodyBrush, bottle, s * 0.09f);
                    DrawRoundedRect(g, strokePen, bottle, s * 0.09f);
                    RectangleF label = new RectangleF(bottle.X + bottle.Width * 0.16f, bottle.Y + bottle.Height * 0.24f, bottle.Width * 0.68f, bottle.Height * 0.46f);
                    g.DrawRectangle(accentPen, label.X, label.Y, label.Width, label.Height);
                }
                else if (categoryKey == "food")
                {
                    // Artisanal cylindrical tea canister + leaf emblem
                    RectangleF tin = new RectangleF(cx - s * 0.26f, cy - s * 0.34f, s * 0.52f, s * 0.68f);
                    FillRoundedRect(g, bodyBrush, tin, s * 0.07f);
                    DrawRoundedRect(g, strokePen, tin, s * 0.07f);
                    g.DrawLine(accentPen, tin.X, tin.Y + tin.Height * 0.18f, tin.Right, tin.Y + tin.Height * 0.18f);
                    RectangleF seal = new RectangleF(cx - s * 0.12f, cy - s * 0.08f, s * 0.24f, s * 0.24f);
                    g.DrawEllipse(accentPen, seal);
                    g.DrawArc(accentPen, seal.X + s * 0.04f, seal.Y + s * 0.05f, s * 0.16f, s * 0.14f, 200f, 140f);
                }
                else
                {
                    // Sleek isometric tech prism placeholder
                    RectangleF box = new RectangleF(cx - s * 0.30f, cy - s * 0.30f, s * 0.60f, s * 0.60f);
                    FillRoundedRect(g, bodyBrush, box, s * 0.10f);
                    DrawRoundedRect(g, strokePen, box, s * 0.10f);
                    g.DrawEllipse(accentPen, cx - s * 0.14f, cy - s * 0.14f, s * 0.28f, s * 0.28f);
                }
            }
        }

        private static void DrawComplianceAndBarcodeBlock(
            Graphics g,
            RectangleF area,
            PackagingBrief brief,
            ResolvedPalette pal,
            ResolvedFonts fonts)
        {
            if (area.Width < 30f || area.Height < 18f)
                return;

            // Left: Compliance icons (CE, RoHS, FCC, Recycle)
            float iconAreaW = area.Width * 0.48f;
            float badgeFontPx = ClampF(area.Height * 0.24f, 7.5f, 12.5f);
            string[] marks = new string[] { "CE", "RoHS", "FCC", "♻" };

            using (Font mf = new Font(fonts.MonoFamily, badgeFontPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Pen borderPen = new Pen(pal.TextMuted, 1.0f))
            using (SolidBrush textBrush = new SolidBrush(pal.TextMuted))
            {
                float mx = area.X;
                float bh = Math.Min(area.Height * 0.44f, badgeFontPx * 1.9f);
                float by = area.Bottom - bh - 2f;
                for (int i = 0; i < marks.Length; i++)
                {
                    SizeF sz = g.MeasureString(marks[i], mf);
                    float bw = sz.Width + 6f;
                    if (mx + bw > area.X + iconAreaW)
                        break;
                    RectangleF r = new RectangleF(mx, by, bw, bh);
                    DrawRoundedRect(g, borderPen, r, 3f);
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(marks[i], mf, textBrush, r, sf);
                    mx += bw + 4f;
                }
            }

            // Right: High-contrast white barcode label block with deterministic EAN-13 bars
            float bcW = Math.Min(area.Width * 0.46f, Math.Max(46f, area.Height * 2.1f));
            float bcH = Math.Min(area.Height, bcW * 0.56f);
            RectangleF bcBox = new RectangleF(area.Right - bcW, area.Bottom - bcH, bcW, bcH);

            using (SolidBrush whiteBg = new SolidBrush(Color.FromArgb(255, 255, 255, 255))) // plugin-lint: allow-canvas-color
            using (SolidBrush blackInk = new SolidBrush(Color.FromArgb(255, 18, 20, 24)))   // plugin-lint: allow-canvas-color
            {
                g.FillRectangle(whiteBg, bcBox);
                float padX = Math.Max(4f, bcW * 0.08f);
                float padTop = Math.Max(3f, bcH * 0.10f);
                float numH = Math.Max(8f, bcH * 0.24f);
                float barsW = bcW - padX * 2f;
                float barsH = Math.Max(6f, bcH - padTop - numH - 2f);

                string seedText = ((brief.BrandName ?? "") + (brief.ModelCode ?? "6901234567892")).Trim();
                int hash = 17;
                for (int i = 0; i < seedText.Length; i++)
                    hash = unchecked(hash * 31 + seedText[i]);
                uint bits = (uint)Math.Abs(hash);

                int modules = 55;
                float modW = barsW / modules;
                for (int m = 0; m < modules; m++)
                {
                    bool isGuard = (m == 0 || m == 2 || m == 26 || m == 28 || m == 52 || m == 54);
                    bool drawBar = isGuard || ((((bits >> (m % 29)) ^ (uint)(m * 7 + 3)) & 1u) == 1u);
                    if (drawBar)
                    {
                        float bh = isGuard ? (barsH + numH * 0.25f) : barsH;
                        g.FillRectangle(blackInk, bcBox.X + padX + m * modW, bcBox.Y + padTop, Math.Max(0.8f, modW * 0.92f), bh);
                    }
                }

                string codeDigits = "6 901234 " + (Math.Abs(hash) % 900000 + 100000).ToString(CultureInfo.InvariantCulture);
                using (Font df = new Font(fonts.MonoFamily, Math.Max(6.5f, numH * 0.78f), FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(codeDigits, df, blackInk, new RectangleF(bcBox.X, bcBox.Bottom - numH, bcBox.Width, numH), sf);
                }
            }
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

            // Fallback: union PanelZones rects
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
            const double tol = 0.25; // mm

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

            // Default fallback HX1 120x60x160 mm tubular carton unfolded layout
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

            // Closed outer cut perimeter (Layer 0)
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

            // Crease lines (Layer 1)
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

        // ==================== Utilities ====================

        private static ResolvedPalette ResolvePalette(PackagingBrief brief, VisualStylePreset style)
        {
            VisualStylePreset st = style ?? PackagingPresets.VisualStyles[0];
            Color primary = ParseHexColor(brief != null ? brief.PrimaryColorHex : null, ParseHexColor(st.PrimaryColorHex, Color.FromArgb(255, 245, 247, 250))); // plugin-lint: allow-canvas-color
            Color accent = ParseHexColor(brief != null ? brief.AccentColorHex : null, ParseHexColor(st.AccentColorHex, Color.FromArgb(255, 37, 99, 235))); // plugin-lint: allow-canvas-color

            double lum = ComputeLuminance(primary);
            bool isDark = lum < 0.42;

            Color secondary = isDark
                ? AdjustBrightness(primary, 1.18f)
                : AdjustBrightness(primary, 0.94f);

            ResolvedPalette p = new ResolvedPalette();
            p.Primary = primary;
            p.Secondary = secondary;
            p.Accent = accent;
            p.IsDark = isDark;
            p.TextPrimary = isDark
                ? Color.FromArgb(255, 244, 247, 252) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 19, 24, 34);   // plugin-lint: allow-canvas-color
            p.TextMuted = isDark
                ? Color.FromArgb(255, 198, 210, 228) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 86, 98, 114);  // plugin-lint: allow-canvas-color
            p.OnAccent = ComputeLuminance(accent) > 0.52
                ? Color.FromArgb(255, 18, 22, 30)    // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 255, 255, 255); // plugin-lint: allow-canvas-color
            p.CardSurface = isDark
                ? Color.FromArgb(24, 255, 255, 255)  // plugin-lint: allow-canvas-color
                : Color.FromArgb(185, 255, 255, 255); // plugin-lint: allow-canvas-color
            p.CardBorder = isDark
                ? Color.FromArgb(52, 255, 255, 255)  // plugin-lint: allow-canvas-color
                : Color.FromArgb(42, 20, 32, 52);    // plugin-lint: allow-canvas-color
            return p;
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
            if (sep >= 3 && sep <= maxChars + 2)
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
