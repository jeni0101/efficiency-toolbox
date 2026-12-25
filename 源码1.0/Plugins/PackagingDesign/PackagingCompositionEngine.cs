using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Toolbox.Core;

namespace Toolbox.PackagingDesign
{
    /// <summary>
    /// V3 高定商业平面构成与艺术排印引擎（纯 C# 5 GDI+，零 /unsafe，零外部依赖）。
    /// 提供 8 种程序化低对比暗纹、5 段拉丝金属烫金渐变、双影压边精装铭牌、
    /// 右起竖排中文题签、超大出血展示字标、超级数字 KPI 锚点、院线药房规格表、
    /// 精品咖啡烘焙度与风味可视化、音频声学频谱 / 电竞遥测蓝图 HUD，
    /// 以及全部 12 大商业构图拓扑与全盒面反荒漠渲染（扁盒顶盖晋升、N15 巨幅海报、N13 一味一色子盒与 24 壁彩带）。
    /// </summary>
    public static class PackagingCompositionEngine
    {
        [ThreadStatic]
        private static RectangleF _activePanelBounds;

        private static readonly Regex KpiSplitRegex = new Regex(
            "^\\s*([A-Za-z]{0,3}\\s*\\d+(?:\\.\\d+)?)\\s*([A-Za-z%°Ω\\u4E00-\\u9FFF]{0,6})\\s*$",
            RegexOptions.Compiled);

        private static readonly Regex NumberUnitRegex = new Regex(
            "(\\d+(?:\\.\\d+)?)\\s*(dB|kHz|Hz|mAh|mL|mm|cm|kg|mg|g|h|W|ms|m|%|ct|K|DPI|°C)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // ==================== 1. Substrate & 8 Procedural Low-Contrast Patterns ====================

        /// <summary>按需求动态绘制纯净实底、轻柔特种纸触感或低对比工艺暗纹。</summary>
        public static void PaintStyledSubstrate(
            Graphics g,
            RectangleF bounds,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            double pxPerMm)
        {
            if (g == null || sys == null || bounds.Width < 2f || bounds.Height < 2f)
                return;

            if (!sys.EnableColorCraft)
            {
                using (SolidBrush flat = new SolidBrush(sys.Ground))
                    g.FillRectangle(flat, bounds);
                return;
            }

            // Demand-driven paper grain: ONLY enabled when plan explicitly requests subtle_paper (or legacy plan==null light cotton/kraft)
            bool isCottonOrKraft;
            if (plan != null)
            {
                isCottonOrKraft = plan.EnableSubtlePaperGrain && !plan.IsAiCoverComposite;
            }
            else
            {
                isCottonOrKraft = sys.SystemId == PackagingSystemId.NeoChineseLuxury
                    || sys.SystemId == PackagingSystemId.CraftOrganic
                    || sys.SystemId == PackagingSystemId.EditorialBeauty;
            }

            if (isCottonOrKraft && !sys.IsDarkGround)
            {
                int seed = ((int)sys.SystemId + 1) * 419 + sys.Ground.R * 23 + sys.Ground.G * 11 + sys.Ground.B * 5;
                PackagingMotifArt.PaintOrganicPaperTexture(g, bounds, sys.Ground, false, true, seed);
            }
            else
            {
                // 100% spotless pure flat solid print ground (zero noise, zero glare, zero vignette)
                using (SolidBrush flat = new SolidBrush(sys.Ground))
                    g.FillRectangle(flat, bounds);
            }

            if (!sys.EnableGraphicsIcons || plan == null || plan.IsAiCoverComposite || plan.PatternKind == SubstratePatternKind.None)
                return;

            Color tint = ResolvePatternTint(sys, plan.PatternKind);
            // Strictly restrained low-contrast watermark opacity (0.05..0.095) so typography stays razor sharp
            float opacity = ClampF(plan.PatternOpacity > 0.005f ? plan.PatternOpacity : 0.075f, 0.045f, 0.095f);
            PaintProceduralPattern(g, bounds, plan.PatternKind, tint, opacity, pxPerMm);
        }

        /// <summary>在指定区域叠绘 8 种程序化低对比暗纹底纹。</summary>
        public static void PaintProceduralPattern(
            Graphics g,
            RectangleF bounds,
            SubstratePatternKind pattern,
            Color tintColor,
            float opacity,
            double pxPerMm)
        {
            if (g == null || pattern == SubstratePatternKind.None || bounds.Width < 8f || bounds.Height < 8f)
                return;

            float alphaScale = ClampF(opacity, 0.03f, 0.30f);
            int baseAlpha = ClampByte((int)Math.Round(alphaScale * 255.0));
            if (baseAlpha < 6)
                baseAlpha = 6;

            GraphicsState st = g.Save();
            try
            {
                g.SetClip(bounds, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                switch (pattern)
                {
                    case SubstratePatternKind.GuillocheFine:
                        PaintPatternGuilloche(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                    case SubstratePatternKind.SongIceCrackle:
                        PaintPatternSongIceCrackle(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                    case SubstratePatternKind.CarbonTwill45:
                        PaintPatternCarbonTwill45(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                    case SubstratePatternKind.SwissDotMatrix:
                        PaintPatternSwissDotMatrix(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                    case SubstratePatternKind.CopperEtchGrid:
                        PaintPatternCopperEtchGrid(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                    case SubstratePatternKind.RicePaperCloudSilk:
                        PaintPatternRicePaperCloudSilk(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                    case SubstratePatternKind.TopographicContour:
                        PaintPatternTopographicContour(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                    case SubstratePatternKind.MonogramDiamondLattice:
                        PaintPatternMonogramDiamondLattice(g, bounds, tintColor, baseAlpha, pxPerMm);
                        break;
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static Color ResolvePatternTint(ResolvedDesignSystem sys, SubstratePatternKind pattern)
        {
            if (sys.IsDarkGround)
            {
                if (pattern == SubstratePatternKind.GuillocheFine
                    || pattern == SubstratePatternKind.SongIceCrackle
                    || pattern == SubstratePatternKind.MonogramDiamondLattice)
                    return sys.AccentHighlight;
                if (pattern == SubstratePatternKind.CarbonTwill45)
                    return Color.FromArgb(255, 224, 232, 245); // plugin-lint: allow-canvas-color
                return BlendColor(sys.AccentHighlight, Color.FromArgb(255, 245, 247, 252), 0.45f); // plugin-lint: allow-canvas-color
            }

            if (pattern == SubstratePatternKind.CopperEtchGrid || pattern == SubstratePatternKind.SwissDotMatrix)
                return Color.FromArgb(255, 36, 52, 74); // plugin-lint: allow-canvas-color
            if (pattern == SubstratePatternKind.GuillocheFine || pattern == SubstratePatternKind.SongIceCrackle)
                return BlendColor(sys.Accent, sys.Secondary, 0.35f);
            return BlendColor(sys.InkPrimary, sys.Accent, 0.30f);
        }

        private static void PaintPatternGuilloche(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            // Banknote / Cartier fine engine-turned sinusoidal weave + concentric rose guilloche medallions
            int waveAlpha = Math.Min(72, Math.Max(14, (int)(alpha * 1.15)));
            int roseAlpha = Math.Min(82, Math.Max(16, (int)(alpha * 1.25)));
            float pitch = ClampF((float)(Math.Max(3.0, pxPerMm) * 4.2), 14f, 28f);
            float amp = pitch * 0.46f;
            float stepX = Math.Max(4f, pitch * 0.28f);
            int ptCount = Math.Min(160, Math.Max(12, (int)(b.Width / stepX) + 2));

            using (Pen p1 = new Pen(Color.FromArgb(waveAlpha, tint.R, tint.G, tint.B), 0.72f)) // plugin-lint: allow-canvas-color
            using (Pen p2 = new Pen(Color.FromArgb((int)(waveAlpha * 0.70), tint.R, tint.G, tint.B), 0.62f)) // plugin-lint: allow-canvas-color
            {
                PointF[] pts = new PointF[ptCount];
                int rowIndex = 0;
                for (float y0 = b.Y - pitch; y0 <= b.Bottom + pitch; y0 += pitch)
                {
                    for (int strand = 0; strand < 3; strand++)
                    {
                        double phase = (rowIndex * 0.75) + (strand * Math.PI * 2.0 / 3.0);
                        for (int i = 0; i < ptCount; i++)
                        {
                            float px = b.X + (i / (float)(ptCount - 1)) * b.Width;
                            double theta = (px - b.X) / (pitch * 1.15) + phase;
                            float py = y0 + (float)(Math.Sin(theta) * amp + Math.Sin(theta * 2.0 + strand) * (amp * 0.24));
                            pts[i] = new PointF(px, py);
                        }
                        g.DrawCurve(strand == 0 ? p1 : p2, pts, 0.5f);
                    }
                    rowIndex++;
                }
            }

            // Centered subtle guilloche rosette medallion halo
            float cx = b.X + b.Width * 0.5f;
            float cy = b.Y + b.Height * 0.5f;
            float maxR = Math.Min(b.Width, b.Height) * 0.46f;
            if (maxR >= 24f)
            {
                using (Pen rp = new Pen(Color.FromArgb(roseAlpha, tint.R, tint.G, tint.B), 0.68f)) // plugin-lint: allow-canvas-color
                {
                    int segs = 120;
                    PointF[] ring = new PointF[segs];
                    for (int k = 0; k < 4; k++)
                    {
                        float baseR = maxR * (0.58f + k * 0.13f);
                        float petalAmp = baseR * 0.085f;
                        double ph = k * 0.38;
                        for (int i = 0; i < segs; i++)
                        {
                            double a = (i * Math.PI * 2.0) / segs;
                            float rr = baseR + (float)(Math.Sin(a * 16.0 + ph) * petalAmp);
                            ring[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
                        }
                        g.DrawClosedCurve(rp, ring, 0.45f, FillMode.Winding);
                    }
                }
            }
        }

        private static void PaintPatternSongIceCrackle(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            // 1. Ge-ware (哥窑) fine ceramic ice-crackle irregular polygon web (refined low-contrast silk subtlety)
            float cell = ClampF((float)(Math.Max(3.0, pxPerMm) * 10.5), 26f, 58f);
            int cols = Math.Min(28, Math.Max(3, (int)Math.Ceiling(b.Width / cell) + 1));
            int rows = Math.Min(28, Math.Max(3, (int)Math.Ceiling(b.Height / cell) + 1));
            PointF[,] grid = new PointF[rows + 1, cols + 1];

            int rng = 13877;
            for (int r = 0; r <= rows; r++)
            {
                for (int c = 0; c <= cols; c++)
                {
                    float jx = (NextUnit(ref rng) - 0.5f) * cell * 0.60f;
                    float jy = (NextUnit(ref rng) - 0.5f) * cell * 0.60f;
                    grid[r, c] = new PointF(b.X + c * cell + jx, b.Y + r * cell + jy);
                }
            }

            int crackAlpha = Math.Min(34, Math.Max(10, (int)(alpha * 0.72)));
            int glintAlpha = Math.Min(52, Math.Max(16, (int)(alpha * 1.05)));
            using (Pen crackPen = new Pen(Color.FromArgb(crackAlpha, tint.R, tint.G, tint.B), 0.70f)) // plugin-lint: allow-canvas-color
            using (Pen glintPen = new Pen(Color.FromArgb(glintAlpha, tint.R, tint.G, tint.B), 0.90f)) // plugin-lint: allow-canvas-color
            {
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        PointF p00 = grid[r, c];
                        PointF p10 = grid[r, c + 1];
                        PointF p01 = grid[r + 1, c];
                        PointF p11 = grid[r + 1, c + 1];
                        Pen useH = ((r + c) % 5 == 0) ? glintPen : crackPen;
                        Pen useV = ((r * 3 + c) % 7 == 0) ? glintPen : crackPen;
                        g.DrawLine(useH, p00, p10);
                        g.DrawLine(useV, p00, p01);
                        if (((r + c) & 1) == 0)
                            g.DrawLine(crackPen, p00, p11);
                    }
                }
            }

            // 2. Song-dynasty architectural Key-Fret (回纹) perimeter border corridor
            float inset = ClampF(Math.Min(b.Width, b.Height) * 0.036f, 6f, 16f);
            float fretStep = ClampF(inset * 1.15f, 8f, 16f);
            if (b.Width > inset * 6f && b.Height > inset * 6f)
            {
                using (Pen fretPen = new Pen(Color.FromArgb(Math.Min(92, (int)(alpha * 1.6)), tint.R, tint.G, tint.B), 0.85f)) // plugin-lint: allow-canvas-color
                {
                    float x1 = b.X + inset;
                    float y1 = b.Y + inset;
                    float x2 = b.Right - inset;
                    float y2 = b.Bottom - inset;
                    g.DrawRectangle(fretPen, x1, y1, x2 - x1, y2 - y1);
                    g.DrawRectangle(fretPen, x1 + 3.5f, y1 + 3.5f, (x2 - x1) - 7f, (y2 - y1) - 7f);

                    for (float fx = x1 + fretStep; fx < x2 - fretStep; fx += fretStep)
                    {
                        DrawMiniKeyFret(g, fretPen, fx, y1 + 1.8f, fretStep * 0.42f, true);
                        DrawMiniKeyFret(g, fretPen, fx, y2 - 1.8f, fretStep * 0.42f, true);
                    }
                }
            }
        }

        private static void DrawMiniKeyFret(Graphics g, Pen pen, float cx, float cy, float h, bool horizontal)
        {
            float r = Math.Max(2.0f, h * 0.5f);
            if (horizontal)
            {
                g.DrawLine(pen, cx - r, cy - r * 0.5f, cx + r, cy - r * 0.5f);
                g.DrawLine(pen, cx + r, cy - r * 0.5f, cx + r, cy + r * 0.5f);
                g.DrawLine(pen, cx - r * 0.4f, cy + r * 0.5f, cx + r * 0.4f, cy + r * 0.5f);
            }
        }

        private static void PaintPatternCarbonTwill45(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            // Authentic ultra-stealth matte 2x2 45-degree forged carbon fiber weave + whisper-quiet CAD coordinate grid
            float cell = ClampF((float)(Math.Max(3.0, pxPerMm) * 1.85), 5.5f, 10.0f);
            int hiA = Math.Min(11, Math.Max(5, (int)(alpha * 0.24)));
            int loA = Math.Min(15, Math.Max(6, (int)(alpha * 0.34)));

            GraphicsState st = g.Save();
            try
            {
                float cx = b.X + b.Width * 0.5f;
                float cy = b.Y + b.Height * 0.5f;
                g.TranslateTransform(cx, cy);
                g.RotateTransform(-45f);

                float diag = (float)Math.Sqrt(b.Width * b.Width + b.Height * b.Height) * 0.62f;
                using (SolidBrush brHi = new SolidBrush(Color.FromArgb(hiA, tint.R, tint.G, tint.B))) // plugin-lint: allow-canvas-color
                using (SolidBrush brLo = new SolidBrush(Color.FromArgb(loA, 0, 0, 0)))                 // plugin-lint: allow-canvas-color
                {
                    int rowIdx = 0;
                    for (float y = -diag; y <= diag; y += cell)
                    {
                        float shift = (rowIdx % 4) * (cell * 0.5f);
                        for (float x = -diag - cell * 2f + shift; x <= diag; x += cell * 2f)
                        {
                            g.FillRectangle(brHi, x, y, cell * 1.35f, cell * 0.62f);
                            g.FillRectangle(brLo, x + cell * 0.85f, y + cell * 0.38f, cell * 0.95f, cell * 0.56f);
                        }
                        rowIdx++;
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }

            // Ultra-fine CAD technical blueprint hairline grid over carbon weave
            float cadStep = ClampF((float)(Math.Max(3.0, pxPerMm) * 14.0), 34f, 64f);
            using (Pen cadPen = new Pen(Color.FromArgb(Math.Max(7, (int)(alpha * 0.32)), tint.R, tint.G, tint.B), 0.60f)) // plugin-lint: allow-canvas-color
            {
                for (float gx = b.X + cadStep; gx < b.Right; gx += cadStep)
                    g.DrawLine(cadPen, gx, b.Y, gx, b.Bottom);
                for (float gy = b.Y + cadStep; gy < b.Bottom; gy += cadStep)
                    g.DrawLine(cadPen, b.X, gy, b.Right, gy);
            }
        }

        private static void PaintPatternSwissDotMatrix(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            float step = ClampF((float)(Math.Max(3.0, pxPerMm) * 4.5), 10f, 18f);
            int dotA = Math.Min(64, Math.Max(16, (int)(alpha * 1.35)));
            int crossA = Math.Min(88, Math.Max(22, (int)(alpha * 1.75)));
            float dotSz = ClampF(step * 0.11f, 1.2f, 2.0f);

            using (SolidBrush dotBr = new SolidBrush(Color.FromArgb(dotA, tint.R, tint.G, tint.B))) // plugin-lint: allow-canvas-color
            using (Pen crossPen = new Pen(Color.FromArgb(crossA, tint.R, tint.G, tint.B), 0.75f))  // plugin-lint: allow-canvas-color
            {
                int iy = 0;
                for (float y = b.Y + step * 0.5f; y < b.Bottom - 2f; y += step)
                {
                    int ix = 0;
                    for (float x = b.X + step * 0.5f; x < b.Right - 2f; x += step)
                    {
                        if (ix > 0 && iy > 0 && (ix % 6 == 0) && (iy % 6 == 0))
                        {
                            g.DrawLine(crossPen, x - 3.2f, y, x + 3.2f, y);
                            g.DrawLine(crossPen, x, y - 3.2f, x, y + 3.2f);
                        }
                        else
                        {
                            g.FillEllipse(dotBr, x - dotSz * 0.5f, y - dotSz * 0.5f, dotSz, dotSz);
                        }
                        ix++;
                    }
                    iy++;
                }
            }
        }

        private static void PaintPatternCopperEtchGrid(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            // Clinical pharmacy / Aesop / SkinCeuticals millimeter copperplate micro-grid + ruler ticks
            float minor = ClampF((float)(Math.Max(3.0, pxPerMm) * 3.8), 9f, 16f);
            int minorA = Math.Min(34, Math.Max(10, (int)(alpha * 0.72)));
            int majorA = Math.Min(62, Math.Max(18, (int)(alpha * 1.25)));

            using (Pen minorPen = new Pen(Color.FromArgb(minorA, tint.R, tint.G, tint.B), 0.55f)) // plugin-lint: allow-canvas-color
            using (Pen majorPen = new Pen(Color.FromArgb(majorA, tint.R, tint.G, tint.B), 0.80f)) // plugin-lint: allow-canvas-color
            {
                int ix = 0;
                for (float x = b.X; x <= b.Right; x += minor)
                {
                    g.DrawLine((ix % 4 == 0) ? majorPen : minorPen, x, b.Y, x, b.Bottom);
                    if (ix % 2 == 0)
                        g.DrawLine(majorPen, x, b.Y, x, b.Y + ((ix % 4 == 0) ? 5.5f : 3.0f));
                    ix++;
                }
                int iy = 0;
                for (float y = b.Y; y <= b.Bottom; y += minor)
                {
                    g.DrawLine((iy % 4 == 0) ? majorPen : minorPen, b.X, y, b.Right, y);
                    if (iy % 2 == 0)
                        g.DrawLine(majorPen, b.X, y, b.X + ((iy % 4 == 0) ? 5.5f : 3.0f), y);
                    iy++;
                }
            }
        }

        private static void PaintPatternRicePaperCloudSilk(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            int silkA = Math.Min(52, Math.Max(12, alpha));
            int rng = 29173;
            int ribbonCount = Math.Min(26, Math.Max(8, (int)(b.Height / 32f)));
            using (Pen silkPen = new Pen(Color.FromArgb(silkA, tint.R, tint.G, tint.B), 0.85f)) // plugin-lint: allow-canvas-color
            {
                silkPen.StartCap = LineCap.Round;
                silkPen.EndCap = LineCap.Round;
                for (int i = 0; i < ribbonCount; i++)
                {
                    float y0 = b.Y + NextUnit(ref rng) * b.Height;
                    float x0 = b.X + NextUnit(ref rng) * b.Width * 0.45f;
                    float span = b.Width * (0.35f + NextUnit(ref rng) * 0.55f);
                    float wave = (NextUnit(ref rng) - 0.5f) * 26f;
                    g.DrawBezier(
                        silkPen,
                        x0, y0,
                        x0 + span * 0.32f, y0 - wave,
                        x0 + span * 0.68f, y0 + wave * 0.85f,
                        x0 + span, y0 - wave * 0.25f);
                }
            }
        }

        private static void PaintPatternTopographicContour(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            // Coffee highland altitude contour nests / acoustic iso-potential rings
            int lineA = Math.Min(76, Math.Max(18, (int)(alpha * 1.45)));
            int boldA = Math.Min(108, Math.Max(26, (int)(alpha * 1.95)));

            float[,] centers = new float[,]
            {
                { b.X + b.Width * 0.78f, b.Y + b.Height * 0.26f, Math.Max(b.Width, b.Height) * 0.72f },
                { b.X + b.Width * 0.16f, b.Y + b.Height * 0.78f, Math.Max(b.Width, b.Height) * 0.56f }
            };

            using (Pen finePen = new Pen(Color.FromArgb(lineA, tint.R, tint.G, tint.B), 0.82f)) // plugin-lint: allow-canvas-color
            using (Pen idxPen = new Pen(Color.FromArgb(boldA, tint.R, tint.G, tint.B), 1.15f))  // plugin-lint: allow-canvas-color
            {
                int segs = 64;
                PointF[] loop = new PointF[segs];
                for (int c = 0; c < 2; c++)
                {
                    float cx = centers[c, 0];
                    float cy = centers[c, 1];
                    float maxR = centers[c, 2];
                    int rings = 9;
                    for (int rIdx = 1; rIdx <= rings; rIdx++)
                    {
                        float rr = maxR * (rIdx / (float)rings);
                        double ph1 = c * 1.4 + rIdx * 0.18;
                        double ph2 = c * 2.1 - rIdx * 0.12;
                        for (int s = 0; s < segs; s++)
                        {
                            double a = (s * Math.PI * 2.0) / segs;
                            float warp = 1.0f
                                + (float)(0.16 * Math.Sin(a * 3.0 + ph1))
                                + (float)(0.09 * Math.Cos(a * 5.0 + ph2));
                            loop[s] = new PointF(
                                cx + (float)Math.Cos(a) * rr * warp,
                                cy + (float)Math.Sin(a) * rr * warp * 0.82f);
                        }
                        g.DrawClosedCurve((rIdx % 3 == 0) ? idxPen : finePen, loop, 0.55f, FillMode.Winding);
                    }
                }
            }
        }

        private static void PaintPatternMonogramDiamondLattice(Graphics g, RectangleF b, Color tint, int alpha, double pxPerMm)
        {
            // Haute couture 45-degree quilted diamond trellis + four-point micro-star nodes
            float cell = ClampF((float)(Math.Max(3.0, pxPerMm) * 6.5), 18f, 34f);
            float halfW = cell * 0.5f;
            float halfH = cell * 0.62f;
            int lineA = Math.Min(68, Math.Max(16, (int)(alpha * 1.30)));
            int starA = Math.Min(96, Math.Max(24, (int)(alpha * 1.75)));

            using (Pen latticePen = new Pen(Color.FromArgb(lineA, tint.R, tint.G, tint.B), 0.75f)) // plugin-lint: allow-canvas-color
            using (Pen innerPen = new Pen(Color.FromArgb((int)(lineA * 0.55), tint.R, tint.G, tint.B), 0.55f)) // plugin-lint: allow-canvas-color
            using (SolidBrush starBr = new SolidBrush(Color.FromArgb(starA, tint.R, tint.G, tint.B))) // plugin-lint: allow-canvas-color
            {
                int row = 0;
                for (float cy = b.Y - halfH; cy <= b.Bottom + halfH; cy += halfH)
                {
                    float offsetX = ((row & 1) == 0) ? 0f : halfW;
                    for (float cx = b.X - cell + offsetX; cx <= b.Right + cell; cx += cell)
                    {
                        PointF[] outer = new PointF[]
                        {
                            new PointF(cx, cy - halfH),
                            new PointF(cx + halfW, cy),
                            new PointF(cx, cy + halfH),
                            new PointF(cx - halfW, cy)
                        };
                        g.DrawPolygon(latticePen, outer);

                        float iw = halfW * 0.62f;
                        float ih = halfH * 0.62f;
                        PointF[] inner = new PointF[]
                        {
                            new PointF(cx, cy - ih),
                            new PointF(cx + iw, cy),
                            new PointF(cx, cy + ih),
                            new PointF(cx - iw, cy)
                        };
                        g.DrawPolygon(innerPen, inner);

                        // Micro diamond sparkle at trellis center
                        float dm = Math.Max(1.4f, cell * 0.085f);
                        PointF[] dot = new PointF[]
                        {
                            new PointF(cx, cy - dm),
                            new PointF(cx + dm, cy),
                            new PointF(cx, cy + dm),
                            new PointF(cx - dm, cy)
                        };
                        g.FillPolygon(starBr, dot);
                    }
                    row++;
                }
            }
        }

        // ==================== 2. Spot Metallic Foil Brush & Flat Print Luxury Plaque ====================

        /// <summary>创建纯净均匀的单色专色烫金画刷（兼容公开签名，零爆白伪高光渐变）。</summary>
        public static LinearGradientBrush CreateMetallicFoilBrush(
            RectangleF rect,
            Color baseMetallic,
            float angleDeg)
        {
            RectangleF safeRect = new RectangleF(
                rect.X,
                rect.Y,
                Math.Max(2f, rect.Width),
                Math.Max(2f, rect.Height));

            // Pure uniform flat Pantone spot-foil ink (zero blown-out white reflection bands)
            return new LinearGradientBrush(safeRect, baseMetallic, baseMetallic, angleDeg);
        }

        /// <summary>绘制纯净平面印刷贴标铭牌（均匀实涂底色 + 单色烫金双线框 + 内切角与菱形饰点，零拟物投影与高光倒角）。</summary>
        public static void DrawLuxuryPlaqueFrame(
            Graphics g,
            RectangleF plaqueRect,
            Color plaqueGround,
            Color foilBase,
            bool isDarkOuter,
            bool doubleInnerLine)
        {
            if (g == null || plaqueRect.Width < 16f || plaqueRect.Height < 16f)
                return;

            float unit = Math.Min(plaqueRect.Width, plaqueRect.Height);

            // 1. 100% pure uniform flat spot-color plaque fill (zero drop shadows, zero gradient, zero bevel glare)
            using (SolidBrush fillBr = new SolidBrush(plaqueGround))
                g.FillRectangle(fillBr, plaqueRect);

            // 2. Crisp uniform spot-foil outer frame + optional inner hairline, corner filigree notches & diamond accents
            float outerW = ClampF(unit * 0.0095f, 1.4f, 2.6f);
            using (Pen outerPen = new Pen(foilBase, outerW))
            using (SolidBrush rivetBr = new SolidBrush(foilBase))
            {
                g.DrawRectangle(outerPen, plaqueRect.X, plaqueRect.Y, plaqueRect.Width, plaqueRect.Height);

                if (doubleInnerLine)
                {
                    float inset = ClampF(unit * 0.032f, 4.5f, 10.5f);
                    RectangleF innerR = new RectangleF(
                        plaqueRect.X + inset,
                        plaqueRect.Y + inset,
                        Math.Max(4f, plaqueRect.Width - inset * 2f),
                        Math.Max(4f, plaqueRect.Height - inset * 2f));
                    using (Pen innerPen = new Pen(foilBase, Math.Max(0.85f, outerW * 0.45f)))
                        g.DrawRectangle(innerPen, innerR.X, innerR.Y, innerR.Width, innerR.Height);

                    // Corner inward filigree notches + precision diamond dots
                    float notch = Math.Max(3.0f, inset * 0.72f);
                    using (Pen notchPen = new Pen(foilBase, Math.Max(0.90f, outerW * 0.52f)))
                    {
                        g.DrawLine(notchPen, innerR.Left, innerR.Top + notch, innerR.Left + notch, innerR.Top);
                        g.DrawLine(notchPen, innerR.Right - notch, innerR.Top, innerR.Right, innerR.Top + notch);
                        g.DrawLine(notchPen, innerR.Left, innerR.Bottom - notch, innerR.Left + notch, innerR.Bottom);
                        g.DrawLine(notchPen, innerR.Right - notch, innerR.Bottom, innerR.Right, innerR.Bottom - notch);
                    }

                    float dm = ClampF(inset * 0.30f, 1.8f, 3.6f);
                    DrawDiamond(g, rivetBr, plaqueRect.Left + inset * 0.5f, plaqueRect.Top + inset * 0.5f, dm);
                    DrawDiamond(g, rivetBr, plaqueRect.Right - inset * 0.5f, plaqueRect.Top + inset * 0.5f, dm);
                    DrawDiamond(g, rivetBr, plaqueRect.Left + inset * 0.5f, plaqueRect.Bottom - inset * 0.5f, dm);
                    DrawDiamond(g, rivetBr, plaqueRect.Right - inset * 0.5f, plaqueRect.Bottom - inset * 0.5f, dm);
                }
                else if (!isDarkOuter)
                {
                    using (Pen edgeHair = new Pen(Color.FromArgb(90, foilBase.R, foilBase.G, foilBase.B), 1.0f)) // plugin-lint: allow-canvas-color
                        g.DrawRectangle(edgeHair, plaqueRect.X, plaqueRect.Y, plaqueRect.Width, plaqueRect.Height);
                }
            }
        }

        // ==================== 3. Commercial Typography & Data Visualization Toolkit ====================

        /// <summary>精确控制字距 Tracking 的单行排版，自动记录至 RenderTelemetry。</summary>
        public static RectangleF DrawTrackedStringExact(
            Graphics g,
            string text,
            Font font,
            Brush brush,
            RectangleF box,
            float trackingPx,
            StringAlignment hAlign,
            StringAlignment vAlign,
            RenderTelemetry telemetry,
            string roleTag,
            string zoneKey)
        {
            if (g == null || string.IsNullOrEmpty(text) || font == null || brush == null || box.Width < 2f || box.Height < 2f)
                return RectangleF.Empty;

            StringFormat typo = StringFormat.GenericTypographic;
            float[] widths = new float[text.Length];
            float totalW = 0f;
            float effTrack = trackingPx;

            for (int i = 0; i < text.Length; i++)
            {
                string ch = text.Substring(i, 1);
                float cw = ch == " "
                    ? Math.Max(font.Size * 0.34f, g.MeasureString("i", font, 1000, typo).Width)
                    : g.MeasureString(ch, font, 1000, typo).Width;
                widths[i] = cw;
                totalW += cw;
                if (i < text.Length - 1)
                    totalW += effTrack;
            }

            if (totalW > box.Width && text.Length > 1)
            {
                float excess = totalW - box.Width;
                effTrack = Math.Max(-font.Size * 0.04f, effTrack - excess / (text.Length - 1));
                totalW = 0f;
                for (int i = 0; i < text.Length; i++)
                {
                    totalW += widths[i];
                    if (i < text.Length - 1) totalW += effTrack;
                }
            }

            float lineH = Math.Max(font.Size, g.MeasureString("Hg国", font, 1000, typo).Height);
            float startX = box.X;
            if (hAlign == StringAlignment.Center)
                startX = box.X + Math.Max(0f, (box.Width - totalW) * 0.5f);
            else if (hAlign == StringAlignment.Far)
                startX = box.X + Math.Max(0f, box.Width - totalW);

            float startY = box.Y;
            if (vAlign == StringAlignment.Center)
                startY = box.Y + Math.Max(0f, (box.Height - lineH) * 0.5f);
            else if (vAlign == StringAlignment.Far)
                startY = box.Y + Math.Max(0f, box.Height - lineH);

            float curX = startX;
            float drawnMaxX = startX;
            for (int i = 0; i < text.Length; i++)
            {
                if (curX + widths[i] > box.Right + 1.5f)
                    break;
                g.DrawString(text.Substring(i, 1), font, brush, curX, startY, typo);
                drawnMaxX = curX + widths[i];
                curX += widths[i] + effTrack;
            }

            RectangleF actualBounds = new RectangleF(
                startX,
                startY,
                Math.Max(1f, Math.Min(box.Width, drawnMaxX - startX)),
                Math.Min(box.Height, lineH));

            RecordTextMetric(telemetry, zoneKey, roleTag, text, font.Size, actualBounds);
            return actualBounds;
        }

        /// <summary>中国传统右起竖排中文题签（多列从右向左 + 细金竖栏 + 可选底部朱砂篆印）。</summary>
        public static void DrawVerticalCjkPlaqueText(
            Graphics g,
            RectangleF region,
            string primaryTitle,
            string verticalSubline,
            string sealText,
            ResolvedDesignSystem sys,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || region.Width < 18f || region.Height < 28f)
                return;

            string titleClean = ExtractVerticalTitleChars(primaryTitle);
            if (string.IsNullOrWhiteSpace(titleClean))
                titleClean = "茗茶";

            string subClean = CleanVerticalSubline(verticalSubline);
            bool hasSub = !string.IsNullOrWhiteSpace(subClean) && region.Width >= 42f;
            bool hasSeal = !string.IsNullOrWhiteSpace(sealText);

            Color inkDark = Color.FromArgb(255, 22, 34, 30); // plugin-lint: allow-canvas-color
            Color inkSub = Color.FromArgb(255, 76, 86, 80);  // plugin-lint: allow-canvas-color
            Color foil = sys.Accent;

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 8.0;

            // Column 1 (Rightmost): Dominant Vertical Song-Serif Title
            float mainColW = hasSub ? (region.Width * 0.54f) : region.Width;
            float mainColX = region.Right - mainColW;

            int titleChars = titleClean.Length;
            float sealReserveH = (!hasSub && hasSeal) ? Math.Min(mainColW * 0.85f, region.Height * 0.22f) : 0f;
            float availMainH = Math.Max(24f, region.Height - sealReserveH - 6f);
            float lineFactor = titleChars >= 8 ? 1.07f : 1.16f;
            float maxCharByH = availMainH / Math.Max(1.0f, titleChars * lineFactor);
            float maxCharByW = mainColW * 0.84f;
            float minTitlePx = (float)(5.0 * pxPerMm);
            float titlePx = ClampF(Math.Min(maxCharByH, maxCharByW), Math.Min(minTitlePx, maxCharByW), Math.Max(minTitlePx, 46f));
            titlePx = Math.Min(titlePx, Math.Min(maxCharByH, maxCharByW));
            if (titlePx < 10f) titlePx = 10f;

            float stepY = titlePx * lineFactor;
            float totalTitleH = stepY * titleChars;
            float startY = region.Y + Math.Max(2f, (availMainH - totalTitleH) * 0.28f);

            string serifFam = !string.IsNullOrWhiteSpace(sys.SerifFamily) ? sys.SerifFamily : sys.DisplayFamily;
            using (Font tf = new Font(serifFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(inkDark))
            using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
            {
                for (int i = 0; i < titleChars; i++)
                {
                    RectangleF cell = new RectangleF(mainColX, startY + i * stepY, mainColW, stepY);
                    g.DrawString(titleClean.Substring(i, 1), tf, tb, cell, csf);
                }
            }

            RectangleF titleRect = new RectangleF(
                mainColX + (mainColW - titlePx) * 0.5f,
                startY,
                titlePx,
                totalTitleH);
            RecordTextMetric(telemetry, zoneKey, "title", titleClean, titlePx, titleRect);

            // Delicate vertical metallic foil rule separating Column 1 (right) and Column 2 (left)
            if (hasSub)
            {
                float dividerX = mainColX - Math.Max(3f, region.Width * 0.04f);
                RectangleF divRect = new RectangleF(dividerX - 1f, region.Y + 4f, 2f, Math.Max(12f, region.Height - 8f));
                using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(divRect, foil, 90f))
                using (Pen divPen = new Pen(foilBr, 1.0f))
                    g.DrawLine(divPen, dividerX, region.Y + 6f, dividerX, region.Bottom - 6f);

                // Column 2 (Left of divider): Vertical Subtitle + Precision-Aligned Vermilion Seal right beneath!
                float subColW = Math.Max(14f, dividerX - region.X - 3f);
                float subColX = region.X;
                int maxSubChars = Math.Min(subClean.Length, 10);
                string subShow = subClean.Substring(0, maxSubChars);
                float sealSize = hasSeal ? ClampF(Math.Min(subColW * 0.78f, region.Height * 0.16f), 14f, 30f) : 0f;
                float subAvailH = Math.Max(20f, region.Height - sealSize - 14f);
                float subPx = ClampF(
                    Math.Min(subColW * 0.58f, subAvailH / Math.Max(1f, subShow.Length * 1.18f)),
                    Math.Max(8.5f, (float)(1.8 * pxPerMm)),
                    Math.Min(18f, titlePx * 0.54f));
                subPx = Math.Min(subPx, Math.Min(subColW * 0.78f, subAvailH / Math.Max(1f, subShow.Length * 1.12f)));

                float subStep = subPx * 1.15f;
                float subStartY = startY + titlePx * 0.15f;
                using (Font sf = new Font(serifFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(inkSub))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    for (int i = 0; i < subShow.Length; i++)
                    {
                        float cy = subStartY + i * subStep;
                        if (cy + subStep > region.Bottom - sealSize - 6f)
                            break;
                        g.DrawString(subShow.Substring(i, 1), sf, sb, new RectangleF(subColX, cy, subColW, subStep), csf);
                    }
                }

                float subActualH = Math.Min(subShow.Length * subStep, Math.Max(subStep, region.Bottom - sealSize - 6f - subStartY));
                RecordTextMetric(telemetry, zoneKey, "subtitle", subShow, subPx,
                    new RectangleF(subColX + (subColW - subPx) * 0.5f, subStartY, subPx, subActualH));

                if (hasSeal && sealSize >= 12f)
                {
                    float sealX = subColX + (subColW - sealSize) * 0.5f;
                    float sealY = Math.Min(region.Bottom - sealSize - 2f, subStartY + subActualH + Math.Max(6f, subPx * 0.55f));
                    PackagingDesignSystems.DrawSealStamp(g, new RectangleF(sealX, sealY, sealSize, sealSize), sealText, sys.SealColor, serifFam);
                }
            }
            else if (hasSeal)
            {
                float sealSize = ClampF(Math.Min(mainColW * 0.62f, region.Height * 0.18f), 14f, 30f);
                float sealX = mainColX + (mainColW - sealSize) * 0.5f;
                float sealY = Math.Min(region.Bottom - sealSize - 2f, startY + totalTitleH + Math.Max(5f, titlePx * 0.28f));
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(sealX, sealY, sealSize, sealSize), sealText, sys.SealColor, serifFam);
            }
        }

        /// <summary>超大出血展示字母/汉字锚点（在面板裁剪内构建高张力构图底景）。</summary>
        public static void DrawOversizedBleedGlyph(
            Graphics g,
            RectangleF panel,
            string glyphText,
            string fontFamily,
            Color color,
            bool italic,
            float heightRatio)
        {
            if (g == null || string.IsNullOrWhiteSpace(glyphText) || panel.Width < 24f || panel.Height < 24f)
                return;

            string token = glyphText.Trim().ToUpperInvariant();
            if (token.Length > 5)
                token = token.Substring(0, 5);

            float ratio = ClampF(heightRatio, 0.45f, 0.92f);
            float fPx = ClampF(panel.Height * ratio, 36f, 280f);
            string fam = string.IsNullOrWhiteSpace(fontFamily) ? "Segoe UI" : fontFamily;
            FontStyle style = italic ? (FontStyle.Bold | FontStyle.Italic) : FontStyle.Bold;

            GraphicsState st = g.Save();
            try
            {
                g.SetClip(panel, CombineMode.Intersect);
                using (Font f = new Font(fam, fPx, style, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(color))
                using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Near, true))
                {
                    RectangleF bleedBox = new RectangleF(
                        panel.X - panel.Width * 0.04f,
                        panel.Y + panel.Height * 0.04f,
                        panel.Width * 1.12f,
                        panel.Height * 0.96f);
                    g.DrawString(token, f, br, bleedBox, rsf);
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        /// <summary>超级数字 + 单位视觉主锚点（如 49g / 8000Hz / B5 5% / 2050m / 48dB / Pt950，数字=单位 2.2× 强对比）。</summary>
        public static void DrawHeroKpiAnchorBlock(
            Graphics g,
            RectangleF box,
            string kpiValue,
            string kpiLabel,
            ResolvedDesignSystem sys,
            Color accentColor,
            bool centered,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || box.Width < 20f || box.Height < 18f)
                return;

            string raw = string.IsNullOrWhiteSpace(kpiValue) ? "01" : kpiValue.Trim();
            string mainPart;
            string unitPart;
            SplitHeroKpiParts(raw, out mainPart, out unitPart);

            bool hasLabel = !string.IsNullOrWhiteSpace(kpiLabel) && box.Height >= 34f;
            float numAreaH = hasLabel ? (box.Height * 0.72f) : box.Height;
            float lblAreaH = Math.Max(10f, box.Height - numAreaH);

            string numFam = !string.IsNullOrWhiteSpace(sys.LatinDisplayFamily) ? sys.LatinDisplayFamily : sys.DisplayFamily;
            if (ContainsCjk(mainPart)) numFam = sys.DisplayFamily;

            // Fit giant main number with 2.2x ratio against optical unit suffix
            float idealMainPx = ClampF(numAreaH * 0.94f, 16f, 128f);
            float mainPx = idealMainPx;
            StringFormat typo = StringFormat.GenericTypographic;
            for (float sz = idealMainPx; sz >= 12f; sz -= 1.2f)
            {
                float uSz = Math.Max(9f, sz / 2.2f);
                using (Font mf = new Font(numFam, sz, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font uf = new Font(sys.MonoFamily, uSz, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    float mw = g.MeasureString(mainPart, mf, 1000, typo).Width;
                    float uw = string.IsNullOrEmpty(unitPart) ? 0f : (g.MeasureString(unitPart, uf, 1000, typo).Width + sz * 0.12f);
                    if (mw + uw <= box.Width - 4f && sz <= numAreaH * 1.04f)
                    {
                        mainPx = sz;
                        break;
                    }
                }
                mainPx = sz;
            }

            float unitPx = Math.Max(9f, mainPx / 2.2f);
            using (Font mf = new Font(numFam, mainPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font uf = new Font(sys.MonoFamily, unitPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush mainBr = new SolidBrush(accentColor))
            using (SolidBrush unitBr = new SolidBrush(BlendColor(accentColor, sys.InkPrimary, 0.35f)))
            {
                float mw = g.MeasureString(mainPart, mf, 1000, typo).Width;
                float gap = string.IsNullOrEmpty(unitPart) ? 0f : Math.Max(3f, mainPx * 0.10f);
                float uw = string.IsNullOrEmpty(unitPart) ? 0f : g.MeasureString(unitPart, uf, 1000, typo).Width;
                float totalW = mw + gap + uw;

                float startX = centered ? (box.X + Math.Max(0f, (box.Width - totalW) * 0.5f)) : box.X;
                float mainY = box.Y + Math.Max(0f, (numAreaH - mainPx) * 0.42f);
                float unitY = mainY + (mainPx - unitPx) * 0.72f;

                g.DrawString(mainPart, mf, mainBr, startX, mainY, typo);
                if (!string.IsNullOrEmpty(unitPart))
                    g.DrawString(unitPart, uf, unitBr, startX + mw + gap, unitY, typo);

                RecordTextMetric(telemetry, zoneKey, "kpi", raw, mainPx,
                    new RectangleF(startX, mainY, Math.Min(box.Width, totalW), mainPx));

                // Precision rule + crisp label caption beneath KPI numeral
                if (hasLabel)
                {
                    float barY = box.Y + numAreaH + 1f;
                    float barW = Math.Min(box.Width * 0.42f, Math.Max(22f, totalW * 0.55f));
                    float barX = centered ? (box.X + (box.Width - barW) * 0.5f) : box.X;
                    using (SolidBrush barBr = new SolidBrush(accentColor))
                        g.FillRectangle(barBr, barX, barY, barW, 2.0f);

                    float lPx = FitFontSize(g, kpiLabel, sys.UiFamily, FontStyle.Bold, box.Width, Math.Max(10f, lblAreaH - 4f),
                        ClampF(lblAreaH * 0.66f, 8.5f, 15.0f), 8.0f, true);
                    using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush lb = new SolidBrush(sys.InkSecondary))
                    {
                        DrawTrackedStringExact(g, kpiLabel, lf, lb,
                            new RectangleF(box.X, barY + 4f, box.Width, Math.Max(10f, box.Bottom - barY - 4f)),
                            0.8f, centered ? StringAlignment.Center : StringAlignment.Near, StringAlignment.Center,
                            telemetry, "subtitle", zoneKey);
                    }
                }
            }
        }

        /// <summary>院线药房双栏实验规格/活性成分信息块（Aesop / 修丽可 / The Ordinary 风格）。</summary>
        public static void DrawApothecaryGridTable(
            Graphics g,
            RectangleF box,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || box.Width < 36f || box.Height < 36f)
                return;

            Color clinicalInk = Color.FromArgb(255, 18, 28, 44);                                       // plugin-lint: allow-canvas-color
            Color clinicalMuted = Color.FromArgb(255, 72, 86, 108);                                    // plugin-lint: allow-canvas-color
            Color clinicalBlue = ResolveClinicalAccent(sys);
            Color tableSurface = Color.FromArgb(232, 252, 253, 255);                                   // plugin-lint: allow-canvas-color
            Color ruleCol = Color.FromArgb(148, 28, 44, 68);                                           // plugin-lint: allow-canvas-color

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 8.0;

            using (SolidBrush bg = new SolidBrush(tableSurface))
            using (Pen borderPen = new Pen(clinicalInk, 1.15f))
            using (Pen rulePen = new Pen(ruleCol, 0.75f))
            using (SolidBrush blueBr = new SolidBrush(clinicalBlue))
            using (SolidBrush inkBr = new SolidBrush(clinicalInk))
            using (SolidBrush mutBr = new SolidBrush(clinicalMuted))
            {
                g.FillRectangle(bg, box);
                g.DrawRectangle(borderPen, box.X, box.Y, box.Width, box.Height);

                // Row 1: Clinical Lab Table Header Strip
                float hdrH = ClampF(box.Height * 0.17f, 15f, 24f);
                using (SolidBrush hdrFill = new SolidBrush(Color.FromArgb(24, clinicalBlue.R, clinicalBlue.G, clinicalBlue.B))) // plugin-lint: allow-canvas-color
                    g.FillRectangle(hdrFill, box.X, box.Y, box.Width, hdrH);
                g.DrawLine(borderPen, box.X, box.Y + hdrH, box.Right, box.Y + hdrH);

                string batch = (brief != null && !string.IsNullOrWhiteSpace(brief.ModelCode))
                    ? brief.ModelCode.Trim().ToUpperInvariant()
                    : "RX-B5-05";
                float hdrPx = ClampF(hdrH * 0.54f, Math.Max(7.8f, (float)(1.6 * pxPerMm)), 11.5f);
                using (Font hf = new Font(sys.MonoFamily, hdrPx, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    DrawTrackedStringExact(g, "CLINICAL FORMULA", hf, inkBr,
                        new RectangleF(box.X + 6f, box.Y, box.Width * 0.62f, hdrH),
                        0.6f, StringAlignment.Near, StringAlignment.Center, telemetry, "spec", zoneKey);
                    DrawTrackedStringExact(g, batch, hf, blueBr,
                        new RectangleF(box.X + box.Width * 0.58f, box.Y, box.Width * 0.42f - 6f, hdrH),
                        0.5f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);
                }

                // Row 2: Active Concentration Bars (42% height)
                float barsTop = box.Y + hdrH + 4f;
                float barsH = box.Height * 0.41f;
                List<KeyValuePair<string, float>> actives = ExtractClinicalActives(brief, plan);
                int barRows = Math.Min(3, actives.Count);
                float rowStep = (barsH - 4f) / Math.Max(1, barRows);
                float lblPx = ClampF(rowStep * 0.44f, Math.Max(7.6f, (float)(1.55 * pxPerMm)), 11.0f);

                using (Font lf = new Font(sys.UiFamily, lblPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font mf = new Font(sys.MonoFamily, lblPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush trackBr = new SolidBrush(Color.FromArgb(30, clinicalBlue.R, clinicalBlue.G, clinicalBlue.B))) // plugin-lint: allow-canvas-color
                using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
                using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
                {
                    for (int i = 0; i < barRows; i++)
                    {
                        float ry = barsTop + i * rowStep;
                        string label = actives[i].Key;
                        float fillFrac = ClampF(actives[i].Value, 0.25f, 0.96f);
                        string pctTag = ((int)Math.Round(fillFrac * 100f)).ToString(CultureInfo.InvariantCulture) + "%";
                        if (label.IndexOf("%", StringComparison.Ordinal) >= 0)
                            pctTag = "ACTIVE";

                        g.DrawString(label, lf, inkBr, new RectangleF(box.X + 6f, ry, box.Width * 0.68f, rowStep * 0.55f), lsf);
                        g.DrawString(pctTag, mf, blueBr, new RectangleF(box.X + box.Width * 0.68f, ry, box.Width * 0.32f - 6f, rowStep * 0.55f), rsf);

                        float barY = ry + rowStep * 0.62f;
                        float barH = Math.Max(3.2f, rowStep * 0.22f);
                        float barW = Math.Max(12f, box.Width - 12f);
                        g.FillRectangle(trackBr, box.X + 6f, barY, barW, barH);
                        g.FillRectangle(blueBr, box.X + 6f, barY, barW * fillFrac, barH);
                    }
                }

                // Row 3: Ruled 2-Column Laboratory Specification Matrix (remaining height)
                float matTop = box.Y + hdrH + barsH + 2f;
                float matH = Math.Max(20f, box.Bottom - matTop);
                g.DrawLine(borderPen, box.X, matTop, box.Right, matTop);

                List<KeyValuePair<string, string>> specs = ExtractCompactSpecRows(brief, 4, true);
                int rCount = Math.Max(1, Math.Min(2, (specs.Count + 1) / 2));
                float cellH = matH / rCount;
                float midX = box.X + box.Width * 0.5f;
                g.DrawLine(rulePen, midX, matTop, midX, box.Bottom);

                float kPx = ClampF(cellH * 0.30f, Math.Max(7.2f, (float)(1.45 * pxPerMm)), 10.0f);
                float vPx = ClampF(cellH * 0.38f, Math.Max(7.8f, (float)(1.60 * pxPerMm)), 11.5f);
                using (Font kf = new Font(sys.UiFamily, kPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (Font vf = new Font(sys.UiFamily, vPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
                {
                    for (int r = 0; r < rCount; r++)
                    {
                        float cy = matTop + r * cellH;
                        if (r > 0) g.DrawLine(rulePen, box.X, cy, box.Right, cy);
                        for (int c = 0; c < 2; c++)
                        {
                            int idx = r * 2 + c;
                            if (idx >= specs.Count) break;
                            float cx = c == 0 ? (box.X + 6f) : (midX + 6f);
                            float cw = Math.Max(14f, box.Width * 0.5f - 10f);
                            g.DrawString(specs[idx].Key, kf, mutBr, new RectangleF(cx, cy + 1f, cw, cellH * 0.44f), lsf);
                            g.DrawString(specs[idx].Value, vf, inkBr, new RectangleF(cx, cy + cellH * 0.44f, cw, cellH * 0.52f), lsf);
                            RecordTextMetric(telemetry, zoneKey, "spec", specs[idx].Value, vPx,
                                new RectangleF(cx, cy + cellH * 0.44f, cw, cellH * 0.52f));
                        }
                    }
                }
            }
        }

        /// <summary>精品咖啡 5 格烘焙度刻度条 + 3 维风味强度条形图 + 风味胶囊。</summary>
        public static void DrawRoastAndFlavorVisualizer(
            Graphics g,
            RectangleF box,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || box.Width < 36f || box.Height < 36f)
                return;

            string text = BuildCombinedBriefText(brief);
            int roastLevel = DetectCoffeeRoastLevel(text); // 1..5
            string roastLabel = FormatRoastLabel(roastLevel);
            float acidity;
            float sweetness;
            float body;
            DetectFlavorProfile(text, roastLevel, out acidity, out sweetness, out body);
            List<string> notes = ExtractCoffeeNotes(text);

            Color inkDark = Color.FromArgb(255, 30, 22, 18);     // plugin-lint: allow-canvas-color
            Color inkMuted = Color.FromArgb(255, 106, 92, 82);   // plugin-lint: allow-canvas-color
            Color accent = Color.FromArgb(255, 200, 82, 42);     // plugin-lint: allow-canvas-color
            if (PackagingDesignSystems.ComputeLuminance(sys.Accent) < 0.62)
                accent = sys.Accent;
            Color trackCol = Color.FromArgb(38, 30, 22, 18);     // plugin-lint: allow-canvas-color

            double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 8.0;
            float lblPx = ClampF(box.Height * 0.115f, Math.Max(7.8f, (float)(1.6 * pxPerMm)), 12.0f);

            using (Font lblF = new Font(sys.UiFamily, lblPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font monoF = new Font(sys.MonoFamily, Math.Max(7.5f, lblPx * 0.92f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush inkBr = new SolidBrush(inkDark))
            using (SolidBrush mutBr = new SolidBrush(inkMuted))
            using (SolidBrush accBr = new SolidBrush(accent))
            using (SolidBrush trkBr = new SolidBrush(trackCol))
            using (Pen hairPen = new Pen(Color.FromArgb(62, 30, 22, 18), 0.75f)) // plugin-lint: allow-canvas-color
            using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
            using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
            {
                // 1. 5-Segment Roast Level Gauge (top 30%)
                float y = box.Y;
                float headH = Math.Max(11f, box.Height * 0.14f);
                g.DrawString("ROAST · 烘焙度", monoF, mutBr, new RectangleF(box.X, y, box.Width * 0.56f, headH), lsf);
                g.DrawString(roastLabel, lblF, accBr, new RectangleF(box.X + box.Width * 0.44f, y, box.Width * 0.56f, headH), rsf);
                RecordTextMetric(telemetry, zoneKey, "spec", roastLabel, lblPx, new RectangleF(box.X + box.Width * 0.44f, y, box.Width * 0.56f, headH));

                y += headH + 3f;
                float segH = ClampF(box.Height * 0.105f, 5.5f, 11.0f);
                float gap = 4f;
                float segW = (box.Width - gap * 4f) / 5f;
                for (int s = 0; s < 5; s++)
                {
                    float sx = box.X + s * (segW + gap);
                    bool active = (s + 1) <= roastLevel;
                    bool isCurrent = (s + 1) == roastLevel;
                    g.FillRectangle(active ? (isCurrent ? accBr : inkBr) : trkBr, sx, y, segW, segH);
                    if (isCurrent)
                    {
                        using (Pen hi = new Pen(accent, 1.3f))
                            g.DrawRectangle(hi, sx - 1f, y - 1f, segW + 2f, segH + 2f);
                    }
                }

                y += segH + Math.Max(6f, box.Height * 0.07f);
                g.DrawLine(hairPen, box.X, y, box.Right, y);
                y += Math.Max(5f, box.Height * 0.05f);

                // 2. 3-Dimension Flavor Intensity Horizontal Bar Chart (44%)
                string[] dimLabels = new string[] { "果酸 ACIDITY", "甜感 SWEET", "醇厚 BODY" };
                float[] dimVals = new float[] { acidity, sweetness, body };
                float capReserve = notes.Count > 0 ? Math.Max(18f, box.Height * 0.24f) : 2f;
                float dimsH = Math.Max(24f, box.Bottom - y - capReserve);
                float dimStep = dimsH / 3f;
                float nameW = Math.Min(box.Width * 0.44f, 108f);
                float barX = box.X + nameW + 6f;
                float barMaxW = Math.Max(18f, box.Right - barX - 24f);

                using (Font dimF = new Font(sys.UiFamily, Math.Max(7.6f, lblPx * 0.92f), FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    for (int d = 0; d < 3; d++)
                    {
                        float dy = y + d * dimStep;
                        g.DrawString(dimLabels[d], dimF, inkBr, new RectangleF(box.X, dy, nameW, dimStep), lsf);

                        float bh = Math.Max(4.0f, dimStep * 0.34f);
                        float by = dy + (dimStep - bh) * 0.5f;
                        g.FillRectangle(trkBr, barX, by, barMaxW, bh);
                        g.FillRectangle(d == 0 ? accBr : inkBr, barX, by, barMaxW * ClampF(dimVals[d] / 5.0f, 0.15f, 1.0f), bh);

                        string scoreTxt = dimVals[d].ToString("0.0", CultureInfo.InvariantCulture);
                        g.DrawString(scoreTxt, monoF, mutBr, new RectangleF(barX + barMaxW + 2f, dy, 22f, dimStep), rsf);
                    }
                }

                // 3. Flavor Tasting Note Capsules along bottom
                if (notes.Count > 0)
                {
                    float capY = box.Bottom - capReserve + 3f;
                    float capH = Math.Max(14f, capReserve - 4f);
                    int nCount = Math.Min(3, notes.Count);
                    float capGap = 5f;
                    float capW = (box.Width - capGap * (nCount - 1)) / nCount;
                    float capPx = ClampF(capH * 0.52f, Math.Max(7.6f, (float)(1.5 * pxPerMm)), 11.5f);

                    using (Font cf = new Font(sys.UiFamily, capPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Pen capPen = new Pen(accent, 1.0f))
                    using (SolidBrush capFill = new SolidBrush(Color.FromArgb(22, accent.R, accent.G, accent.B))) // plugin-lint: allow-canvas-color
                    using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                    {
                        for (int i = 0; i < nCount; i++)
                        {
                            RectangleF cr = new RectangleF(box.X + i * (capW + capGap), capY, capW, capH);
                            g.FillRectangle(capFill, cr);
                            g.DrawRectangle(capPen, cr.X, cr.Y, cr.Width, cr.Height);
                            g.DrawString(notes[i], cf, inkBr, cr, csf);
                            RecordTextMetric(telemetry, zoneKey, "spec", notes[i], capPx, cr);
                        }
                    }
                }
            }
        }

        /// <summary>音频声学脉冲频谱（44 根对称波形） / 电竞遥测蓝图 HUD（24° 斜带 + CAD 网格 + 3 栏遥测矩阵）。</summary>
        public static void DrawAcousticOrTelemetryVisual(
            Graphics g,
            RectangleF box,
            bool isEsportsHud,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || box.Width < 32f || box.Height < 24f)
                return;

            if (isEsportsHud)
                DrawEsportsTelemetryHud(g, box, brief, sys, plan, telemetry, zoneKey);
            else
                DrawAcousticSpectrumStage(g, box, brief, sys, plan, telemetry, zoneKey);
        }

        private static void DrawAcousticSpectrumStage(
            Graphics g,
            RectangleF box,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(box, CombineMode.Intersect);
                bool darkStage = sys.IsDarkGround || box.Width < box.Height * 1.15f;
                Color wavePrimary = darkStage
                    ? Color.FromArgb(255, 240, 244, 250)                                // plugin-lint: allow-canvas-color
                    : Color.FromArgb(255, 22, 26, 34);                                  // plugin-lint: allow-canvas-color
                Color waveAccent = sys.Accent;
                if (darkStage && PackagingDesignSystems.ComputeLuminance(waveAccent) < 0.35)
                    waveAccent = Color.FromArgb(255, 56, 189, 248);                     // plugin-lint: allow-canvas-color
                Color axisCol = Color.FromArgb(88, wavePrimary.R, wavePrimary.G, wavePrimary.B); // plugin-lint: allow-canvas-color

                float cx = box.X + box.Width * 0.5f;
                float cy = box.Y + box.Height * 0.50f;
                float innerW = box.Width * 0.88f;
                float startX = cx - innerW * 0.5f;
                bool showMicroTags = box.Height >= 92f && box.Width >= 140f;
                float maxHalfH = box.Height * (showMicroTags ? 0.38f : 0.44f);

                // Subtle acoustic frequency concentric arcs behind waveform
                using (Pen arcPen = new Pen(Color.FromArgb(32, waveAccent.R, waveAccent.G, waveAccent.B), 0.85f)) // plugin-lint: allow-canvas-color
                {
                    float ar1 = Math.Min(box.Width, box.Height) * 0.38f;
                    float ar2 = ar1 * 1.32f;
                    g.DrawEllipse(arcPen, cx - ar1, cy - ar1, ar1 * 2f, ar1 * 2f);
                    g.DrawEllipse(arcPen, cx - ar2, cy - ar2, ar2 * 2f, ar2 * 2f);
                }

                // 44 symmetrical precision acoustic ANC pulse bars
                const int barCount = 44;
                float pitch = innerW / barCount;
                float barW = Math.Max(1.4f, pitch * 0.52f);

                using (SolidBrush brMain = new SolidBrush(Color.FromArgb(215, wavePrimary.R, wavePrimary.G, wavePrimary.B))) // plugin-lint: allow-canvas-color
                using (SolidBrush brAcc = new SolidBrush(waveAccent))
                using (SolidBrush brGhost = new SolidBrush(Color.FromArgb(72, wavePrimary.R, wavePrimary.G, wavePrimary.B))) // plugin-lint: allow-canvas-color
                using (Pen axisPen = new Pen(axisCol, 0.85f))
                using (Pen phasePen = new Pen(Color.FromArgb(210, waveAccent.R, waveAccent.G, waveAccent.B), 1.35f)) // plugin-lint: allow-canvas-color
                {
                    g.DrawLine(axisPen, startX, cy, startX + innerW, cy);

                    PointF[] phaseCurve = new PointF[barCount];
                    for (int i = 0; i < barCount; i++)
                    {
                        double u = (i / (double)(barCount - 1)) * 2.0 - 1.0; // -1..+1
                        double gauss = Math.Exp(-u * u * 3.1);
                        double harm = 0.58 + 0.42 * Math.Abs(Math.Cos(u * Math.PI * 3.5));
                        double ripple = 0.84 + 0.16 * Math.Sin(u * Math.PI * 9.0 + 0.6);
                        float h = (float)(maxHalfH * (0.10 + 0.90 * gauss * harm * ripple));

                        float bx = startX + i * pitch + (pitch - barW) * 0.5f;
                        bool inCore = Math.Abs(u) <= 0.36;
                        bool outerEdge = Math.Abs(u) > 0.72;
                        SolidBrush bUse = inCore ? brAcc : (outerEdge ? brGhost : brMain);

                        g.FillRectangle(bUse, bx, cy - h, barW, h * 2f);
                        float py = cy + (float)(Math.Sin(u * Math.PI * 3.0) * maxHalfH * 0.52 * gauss);
                        phaseCurve[i] = new PointF(bx + barW * 0.5f, py);
                    }

                    g.DrawCurve(phasePen, phaseCurve, 0.5f);
                }

                // Corner acoustic calibration tags ONLY when stage is spacious (avoid crowding shallow 48mm fronts!)
                if (showMicroTags)
                {
                    double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 8.0;
                    float tagPx = ClampF(box.Height * 0.10f, Math.Max(7.2f, (float)(1.45 * pxPerMm)), 10.5f);
                    string kpiTag = (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                        ? (plan.PrimaryKpiValue.ToUpperInvariant() + " ANC")
                        : "48 dB ANC";
                    using (Font mf = new Font(sys.MonoFamily, tagPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush mb = new SolidBrush(Color.FromArgb(185, wavePrimary.R, wavePrimary.G, wavePrimary.B))) // plugin-lint: allow-canvas-color
                    using (SolidBrush ab = new SolidBrush(waveAccent))
                    using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, true))
                    using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Far, true))
                    {
                        g.DrawString("20 Hz — 40 kHz", mf, mb, new RectangleF(box.X + 4f, box.Y + 2f, box.Width * 0.60f, tagPx * 1.4f), lsf);
                        g.DrawString(kpiTag, mf, ab, new RectangleF(box.X + box.Width * 0.38f, box.Bottom - tagPx * 1.5f, box.Width * 0.62f - 4f, tagPx * 1.4f), rsf);
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static void DrawEsportsTelemetryHud(
            Graphics g,
            RectangleF box,
            PackagingBrief brief,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(box, CombineMode.Intersect);

                Color accent = sys.Accent;
                Color inkBright = Color.FromArgb(255, 244, 247, 252); // plugin-lint: allow-canvas-color
                Color inkDim = Color.FromArgb(255, 146, 158, 178);    // plugin-lint: allow-canvas-color
                Color gridCol = Color.FromArgb(34, accent.R, accent.G, accent.B); // plugin-lint: allow-canvas-color

                // 1. Orthogonal CAD Blueprint Grid inside Telemetry Stage
                float gStep = ClampF(Math.Min(box.Width, box.Height) * 0.12f, 14f, 28f);
                using (Pen gp = new Pen(gridCol, 0.7f))
                {
                    for (float gx = box.X + gStep; gx < box.Right; gx += gStep)
                        g.DrawLine(gp, gx, box.Y, gx, box.Bottom);
                    for (float gy = box.Y + gStep; gy < box.Bottom; gy += gStep)
                        g.DrawLine(gp, box.X, gy, box.Right, gy);
                }

                // 2. 24-degree Flat Geometric Stealth Carbon Slash Band (clean solid dark fill + crisp accent edge, zero gradient glare)
                float slashH = box.Height * 0.62f;
                float slantDx = slashH * 0.445f; // tan(24 deg) ~= 0.445
                PointF[] slashPoly = new PointF[]
                {
                    new PointF(box.X + box.Width * 0.06f, box.Y + slashH),
                    new PointF(box.X + box.Width * 0.06f + slantDx, box.Y + 4f),
                    new PointF(box.X + box.Width * 0.42f + slantDx, box.Y + 4f),
                    new PointF(box.X + box.Width * 0.42f, box.Y + slashH)
                };
                using (SolidBrush slashBr = new SolidBrush(Color.FromArgb(145, 16, 20, 30))) // plugin-lint: allow-canvas-color
                using (Pen slashEdge = new Pen(Color.FromArgb(228, accent.R, accent.G, accent.B), 2.2f)) // plugin-lint: allow-canvas-color
                using (Pen speedThin = new Pen(Color.FromArgb(105, inkBright.R, inkBright.G, inkBright.B), 0.9f)) // plugin-lint: allow-canvas-color
                {
                    g.FillPolygon(slashBr, slashPoly);
                    g.DrawLine(slashEdge, slashPoly[0], slashPoly[1]);
                    g.DrawLine(speedThin,
                        slashPoly[2].X + 8f, slashPoly[2].Y,
                        slashPoly[3].X + 8f, slashPoly[3].Y);
                }

                // 3. Giant Optical Super-Numeral KPI Anchor (e.g. "49 g" or "8000 Hz") + CAD Target Crosshair
                string primaryKpi = (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                    ? plan.PrimaryKpiValue
                    : ExtractFirstNumericKpi(BuildCombinedBriefText(brief), "49 g");
                string primaryLbl = (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel))
                    ? plan.PrimaryKpiLabel
                    : "ULTRA-LIGHT CARBON CHASSIS";

                RectangleF kpiRect = new RectangleF(
                    box.X + box.Width * 0.06f,
                    box.Y + box.Height * 0.06f,
                    box.Width * 0.88f,
                    box.Height * 0.56f);
                DrawHeroKpiAnchorBlock(g, kpiRect, primaryKpi, primaryLbl, sys, accent, false, telemetry, zoneKey);

                // Precision CAD optical targeting crosshair on upper-right
                float retCx = box.Right - box.Width * 0.16f;
                float retCy = box.Y + box.Height * 0.24f;
                float retR = ClampF(Math.Min(box.Width, box.Height) * 0.13f, 10f, 26f);
                using (Pen retPen = new Pen(Color.FromArgb(140, accent.R, accent.G, accent.B), 0.95f)) // plugin-lint: allow-canvas-color
                {
                    g.DrawEllipse(retPen, retCx - retR, retCy - retR, retR * 2f, retR * 2f);
                    g.DrawLine(retPen, retCx - retR * 1.45f, retCy, retCx - retR * 0.55f, retCy);
                    g.DrawLine(retPen, retCx + retR * 0.55f, retCy, retCx + retR * 1.45f, retCy);
                    g.DrawLine(retPen, retCx, retCy - retR * 1.45f, retCx, retCy - retR * 0.55f);
                    g.DrawLine(retPen, retCx, retCy + retR * 0.55f, retCx, retCy + retR * 1.45f);
                }

                // 4. Bottom 3-Column High-Contrast Telemetry Matrix (e.g. PAW3950 | 8000 Hz | 49 g)
                float matTop = box.Y + box.Height * 0.66f;
                float matH = Math.Max(22f, box.Bottom - matTop - 2f);
                List<KeyValuePair<string, string>> cells = ExtractEsportsTelemetryCells(brief, plan);
                int cols = Math.Min(3, cells.Count);
                float colW = box.Width / Math.Max(1, cols);
                double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 8.0;

                using (SolidBrush cellBg = new SolidBrush(Color.FromArgb(145, 18, 23, 34))) // plugin-lint: allow-canvas-color
                using (Pen cellBorder = new Pen(Color.FromArgb(95, accent.R, accent.G, accent.B), 0.9f)) // plugin-lint: allow-canvas-color
                using (SolidBrush valBr = new SolidBrush(inkBright))
                using (SolidBrush lblBr = new SolidBrush(inkDim))
                using (SolidBrush accBr = new SolidBrush(accent))
                using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
                {
                    g.FillRectangle(cellBg, box.X, matTop, box.Width, matH);
                    g.DrawRectangle(cellBorder, box.X, matTop, box.Width, matH);

                    float vPx = ClampF(matH * 0.38f, Math.Max(9.0f, (float)(1.85 * pxPerMm)), 16.5f);
                    float lPx = ClampF(matH * 0.24f, Math.Max(7.2f, (float)(1.45 * pxPerMm)), 10.0f);
                    using (Font vf = new Font(sys.MonoFamily, vPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        for (int c = 0; c < cols; c++)
                        {
                            float cx = box.X + c * colW;
                            if (c > 0)
                                g.DrawLine(cellBorder, cx, matTop + 3f, cx, matTop + matH - 3f);

                            float pad = 6f;
                            float cw = Math.Max(12f, colW - pad * 2f);
                            g.DrawString(cells[c].Key, vf, c == 0 ? accBr : valBr, new RectangleF(cx + pad, matTop + 3f, cw, matH * 0.44f), lsf);
                            g.DrawString(cells[c].Value, lf, lblBr, new RectangleF(cx + pad, matTop + matH * 0.46f, cw, matH * 0.30f), lsf);

                            // Segmented speed-meter progress bar along cell bottom
                            float segY = matTop + matH - 5.5f;
                            int segs = 6;
                            float sw = (cw - (segs - 1) * 2f) / segs;
                            int lit = c == 0 ? 6 : (c == 1 ? 5 : 5);
                            for (int s = 0; s < segs; s++)
                            {
                                using (SolidBrush sb = new SolidBrush(s < lit ? accent : Color.FromArgb(46, 255, 255, 255))) // plugin-lint: allow-canvas-color
                                    g.FillRectangle(sb, cx + pad + s * (sw + 2f), segY, sw, 2.5f);
                            }

                            RecordTextMetric(telemetry, zoneKey, "spec", cells[c].Key, vPx,
                                new RectangleF(cx + pad, matTop + 3f, cw, matH * 0.44f));
                        }
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        // ==================== 4. 12 Commercial Topologies Master Hero Dispatcher ====================

        /// <summary>
        /// 统一调度 12 大商业构图拓扑绘制主展面（自动适配扁平盒横向双栏、无图超级撑场与有图棚拍合成）。
        /// 返回 true 表示已完整绘制主展面；仅当 !sys.EnableLayoutGrid 时交回旧 raw fallback。
        /// </summary>
        public static bool PaintHeroByTopology(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            Image productImg,
            Image logoImg,
            bool isRigidLid,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || plan == null || !sys.EnableLayoutGrid || panel.Width < 20f || panel.Height < 20f)
                return false;

            RectangleF prevBounds = _activePanelBounds;
            _activePanelBounds = panel;
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(panel, CombineMode.Intersect);
                double pxPerMm = (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 8.0;

                // Ensure panel-local styled substrate with demand-driven texture
                PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

                // Multi-sub-box nested gift boxes (e.g. N13 6-piece mooncake) keep their bespoke FlavorSeriesMatrix lid
                if (plan.Topology == LayoutTopologyKind.FlavorSeriesMatrix)
                {
                    PaintHeroFlavorSeriesMatrix(g, panel, brief, cat, sys, plan, productImg, logoImg, isRigidLid, telemetry, zoneKey);
                    return true;
                }

                // Route strictly by ResolvedLayoutDirection to guarantee 6 truly diverse, non-cookie-cutter hero systems!
                string dir = PackagingDesignDirector.NormalizeLayoutDirection(plan.ResolvedLayoutDirection);

                // Panoramic shallow wide fronts (e.g. 104x48mm) use direction-aware clean panoramic layout
                if (panel.Width > panel.Height * 1.68f && dir != "color_block_360" && dir != "oriental_open")
                {
                    if (dir == "minimal_frameless")
                    {
                        PaintHeroMinimalFrameless(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    }
                    if (dir == "tech_poster")
                    {
                        PaintHeroTechPoster(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    }
                    if (dir == "editorial_type")
                    {
                        PaintHeroEditorialTypeDirection(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    }
                }

                if (dir == "minimal_frameless")
                {
                    PaintHeroMinimalFrameless(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                    return true;
                }
                if (dir == "editorial_type")
                {
                    PaintHeroEditorialTypeDirection(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                    return true;
                }
                if (dir == "color_block_360")
                {
                    PaintHeroColorBlock360Direction(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                    return true;
                }
                if (dir == "oriental_open")
                {
                    PaintHeroOrientalOpenDirection(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                    return true;
                }
                if (dir == "tech_poster")
                {
                    PaintHeroTechPoster(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                    return true;
                }
                if (dir == "luxury_plaque")
                {
                    PaintHeroMonogramPatternFrame(g, panel, brief, cat, sys, plan, productImg, logoImg, false, telemetry, zoneKey);
                    return true;
                }

                // Fallback to legacy topology dispatch only if dir was unset
                switch (plan.Topology)
                {
                    case LayoutTopologyKind.OrientalScrollPlaque:
                        PaintHeroOrientalOpenDirection(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    case LayoutTopologyKind.ApothecaryLabelGrid:
                        PaintHeroEditorialTypeDirection(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    case LayoutTopologyKind.SplitColorPoster:
                    case LayoutTopologyKind.BauhausModularPoster:
                        PaintHeroColorBlock360Direction(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    case LayoutTopologyKind.MonogramPatternFrame:
                        PaintHeroMonogramPatternFrame(g, panel, brief, cat, sys, plan, productImg, logoImg, false, telemetry, zoneKey);
                        return true;
                    case LayoutTopologyKind.CyberTechBlueprint:
                        PaintHeroTechPoster(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    case LayoutTopologyKind.CraftStampWoodcut:
                        PaintHeroOrientalOpenDirection(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    case LayoutTopologyKind.WindowCutoutTheater:
                        PaintHeroWindowCutoutTheater(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                    default:
                        PaintHeroMinimalFrameless(g, panel, brief, cat, sys, plan, productImg, logoImg, telemetry, zoneKey);
                        return true;
                }
            }
            finally
            {
                g.Restore(st);
                _activePanelBounds = prevBounds;
            }
        }

        // ==================== 6 Distinct Anti-Cookie-Cutter Direction Heroes ====================

        // Direction 1: minimal_frameless (Apple / B&O / Quiet Luxury — ZERO borders, ZERO plaques, pure typography & breathing space)
        private static void PaintHeroMinimalFrameless(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            float padX = Math.Max(panel.Width * 0.105f, (float)(4.2 * pxPerMm));
            float padTop = Math.Max(panel.Height * 0.088f, (float)(3.8 * pxPerMm));
            float padBot = Math.Max(ResolveBottomThumbNotchClearance(panel, plan, pxPerMm), panel.Height * 0.085f);
            RectangleF safe = new RectangleF(panel.X + padX, panel.Y + padTop, Math.Max(20f, panel.Width - padX * 2f), Math.Max(20f, panel.Height - padTop - padBot));

            bool isWide = safe.Width > safe.Height * 1.55f;

            // Top quiet wide-tracked brand wordmark (ZERO flanking lines, ZERO boxes)
            float brandH = Math.Max(14f, safe.Height * (isWide ? 0.22f : 0.11f));
            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, new RectangleF(safe.X, safe.Y, safe.Width, brandH), true);
                g.DrawImage(logoImg, fit);
            }
            else if (!string.IsNullOrWhiteSpace(brand))
            {
                string bTxt = brand.ToUpperInvariant();
                string bFam = sys.GetTitleFontFamily(bTxt, 14f);
                float bPx = FitFontSize(g, bTxt, bFam, FontStyle.Regular, safe.Width * 0.76f, brandH * 0.85f,
                    ClampF(unit * (isWide ? 0.115f : 0.044f), Math.Max(8.5f, (float)(1.9 * pxPerMm)), 16.5f), 7.8f, true);
                using (Font bf = new Font(bFam, bPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(sys.InkMuted))
                {
                    DrawTrackedStringExact(g, bTxt, bf, br, new RectangleF(safe.X, safe.Y, safe.Width, brandH),
                        Math.Max(2.2f, bPx * 0.28f), StringAlignment.Center, StringAlignment.Center, telemetry, "brand", zoneKey);
                }
            }

            if (productImg != null)
            {
                // Centered product cutout with generous Apple-style breathing margin
                float photoTop = safe.Y + brandH + safe.Height * 0.04f;
                float photoH = safe.Height * (isWide ? 0.44f : 0.54f);
                RectangleF photoStage = new RectangleF(safe.X, photoTop, safe.Width, Math.Max(24f, photoH));
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, photoStage, productImg, sys, false);

                float titleTop = photoStage.Bottom + safe.Height * 0.04f;
                float remainH = Math.Max(20f, safe.Bottom - titleTop);
                float titleH = remainH * 0.58f;
                float idealTitlePx = Math.Max((float)(5.0 * pxPerMm), ClampF(unit * 0.108f * plan.TitleScaleMultiplier, 14f, 38f));
                string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
                float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, safe.Width, titleH, idealTitlePx, 10.5f, true);
                using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                    DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(safe.X, titleTop, safe.Width, titleH),
                        Math.Max(0.8f, tPx * 0.05f), StringAlignment.Center, StringAlignment.Center, telemetry, "title", zoneKey);

                string sub = !string.IsNullOrWhiteSpace(tagline) ? tagline : model;
                if (!string.IsNullOrWhiteSpace(sub))
                {
                    float sY = titleTop + titleH + 2f;
                    float sH = Math.Max(10f, safe.Bottom - sY);
                    float sPx = FitFontSize(g, sub, sys.UiFamily, FontStyle.Regular, safe.Width, sH,
                        ClampF(unit * 0.038f, Math.Max(8.0f, (float)(1.6 * pxPerMm)), 12.5f), 7.5f, true);
                    using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                        DrawTrackedStringExact(g, sub, sf, sb, new RectangleF(safe.X, sY, safe.Width, sH),
                            0.4f, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }
                return;
            }

            // Pure Typographic Minimalist Frameless Composition (ZERO borders, ZERO plaques, pure optical proportion!)
            float centerBlockY = safe.Y + safe.Height * (isWide ? 0.28f : 0.37f);
            float titleAvailH = Math.Max(22f, safe.Height * (isWide ? 0.42f : 0.22f));
            float minTitlePx = (float)(5.2 * pxPerMm);
            float idealTitlePx2 = Math.Max(minTitlePx, ClampF(unit * (isWide ? 0.25f : 0.135f) * plan.TitleScaleMultiplier, 18f, 52f));
            string tFam2 = sys.GetTitleFontFamily(prodName, idealTitlePx2);
            float tPx2 = FitFontSize(g, prodName, tFam2, FontStyle.Bold, safe.Width * 0.94f, titleAvailH, idealTitlePx2, 11.5f, true);

            using (Font tf = new Font(tFam2, tPx2, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(safe.X, centerBlockY, safe.Width, titleAvailH),
                    Math.Max(1.0f, tPx2 * 0.06f), StringAlignment.Center, StringAlignment.Center, telemetry, "title", zoneKey);

            // Whisper-thin single 28px centered accent rule (not a box, just an optical anchor)
            float ruleY = centerBlockY + titleAvailH + Math.Max(4f, safe.Height * 0.032f);
            float ruleW = Math.Min(safe.Width * 0.14f, 34f);
            using (SolidBrush accBr = new SolidBrush(Color.FromArgb(175, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                g.FillRectangle(accBr, safe.X + (safe.Width - ruleW) * 0.5f, ruleY, ruleW, 1.8f);

            string calmSub = !string.IsNullOrWhiteSpace(tagline) ? tagline : BuildConciseFooterSpec(brief, model, "", "");
            if (!string.IsNullOrWhiteSpace(calmSub))
            {
                float subY = ruleY + Math.Max(6f, safe.Height * 0.035f);
                float subH = Math.Max(12f, safe.Height * (isWide ? 0.18f : 0.10f));
                float sPx = FitFontSize(g, calmSub, sys.UiFamily, FontStyle.Regular, safe.Width * 0.88f, subH,
                    ClampF(unit * (isWide ? 0.095f : 0.040f), Math.Max(8.2f, (float)(1.65 * pxPerMm)), 13.5f), 7.6f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkSecondary))
                    DrawTrackedStringExact(g, calmSub, sf, sb, new RectangleF(safe.X, subY, safe.Width, subH),
                        0.6f, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);
            }

            // Quiet bottom single-line specification whisper (e.g. model / KPI / volume)
            string footWhisper = !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue)
                ? (plan.PrimaryKpiValue + (string.IsNullOrWhiteSpace(model) ? "" : ("   ·   " + model.ToUpperInvariant())))
                : (string.IsNullOrWhiteSpace(model) ? "" : model.ToUpperInvariant());
            if (!string.IsNullOrWhiteSpace(footWhisper) && !isWide)
            {
                float footH = Math.Max(12f, safe.Height * 0.075f);
                float fPx = FitFontSize(g, footWhisper, sys.MonoFamily, FontStyle.Regular, safe.Width * 0.86f, footH,
                    ClampF(unit * 0.032f, Math.Max(7.8f, (float)(1.5 * pxPerMm)), 11.5f), 7.2f, true);
                using (Font mf = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(sys.InkMuted))
                    DrawTrackedStringExact(g, footWhisper, mf, mb, new RectangleF(safe.X, safe.Bottom - footH, safe.Width, footH),
                        1.4f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
            }
        }

        // Direction 2: editorial_type (Aesop / Byredo / Clinical Left-Aligned Pure Typography — ZERO icons, ZERO box grids!)
        private static void PaintHeroEditorialTypeDirection(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            float padX = Math.Max(panel.Width * 0.088f, (float)(3.8 * pxPerMm));
            float padTop = Math.Max(panel.Height * 0.072f, (float)(3.4 * pxPerMm));
            float padBot = Math.Max(ResolveBottomThumbNotchClearance(panel, plan, pxPerMm), panel.Height * 0.072f);
            RectangleF safe = new RectangleF(panel.X + padX, panel.Y + padTop, Math.Max(20f, panel.Width - padX * 2f), Math.Max(20f, panel.Height - padTop - padBot));
            bool isWide = safe.Width > safe.Height * 1.55f;

            // Top strict left-aligned masthead + single razor 0.75pt horizontal hairline (NO boxes, NO filled header bars!)
            float hdrH = Math.Max(14f, safe.Height * (isWide ? 0.20f : 0.095f));
            DrawHeaderBrandMark(g, new RectangleF(safe.X, safe.Y, safe.Width * 0.68f, hdrH),
                brand, logoImg, sys.InkPrimary, sys.Accent, sys, false, telemetry, zoneKey);

            string batchTag = string.IsNullOrWhiteSpace(model) ? "NO. 01" : ("NO. " + model.ToUpperInvariant());
            float bPx = FitFontSize(g, batchTag, sys.MonoFamily, FontStyle.Regular, safe.Width * 0.32f, hdrH * 0.76f,
                ClampF(hdrH * 0.48f, Math.Max(7.8f, (float)(1.5 * pxPerMm)), 11.5f), 7.2f, true);
            using (Font mf = new Font(sys.MonoFamily, bPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush mb = new SolidBrush(sys.InkMuted))
                DrawTrackedStringExact(g, batchTag, mf, mb, new RectangleF(safe.X + safe.Width * 0.68f, safe.Y, safe.Width * 0.32f, hdrH),
                    0.8f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);

            float ruleTopY = safe.Y + hdrH + Math.Max(4f, safe.Height * 0.018f);
            using (Pen hair = new Pen(sys.Hairline, 0.85f))
                g.DrawLine(hair, safe.X, ruleTopY, safe.Right, ruleTopY);

            float bodyTop = ruleTopY + Math.Max(8f, safe.Height * 0.045f);
            float bodyH = Math.Max(24f, safe.Bottom - bodyTop);

            if (productImg != null && !isWide)
            {
                // Left-aligned editorial title upper + clean photo lower (zero borders)
                float tH = bodyH * 0.24f;
                float idealT = Math.Max((float)(5.0 * pxPerMm), ClampF(unit * 0.118f * plan.TitleScaleMultiplier, 16f, 40f));
                string tFam = sys.GetTitleFontFamily(prodName, idealT);
                float tPx = FitFontSize(g, prodName, tFam, FontStyle.Bold, safe.Width, tH, idealT, 11f, false);
                using (Font tf = new Font(tFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
                {
                    RectangleF tr = new RectangleF(safe.X, bodyTop, safe.Width, tH);
                    g.DrawString(prodName, tf, tb, tr, lwf);
                    RecordTextMetric(telemetry, zoneKey, "title", prodName, tPx, tr);
                }
                RectangleF pBox = new RectangleF(safe.X, bodyTop + tH + 6f, safe.Width, Math.Max(24f, bodyH * 0.56f));
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, pBox, productImg, sys, false);
            }
            else
            {
                // Left-Aligned Editorial Hierarchy: Optional Super-Numeral Active/Edition Line -> Giant Left Title -> Editorial Prose -> Clean Bottom Details
                float curY = bodyTop;
                if (!string.IsNullOrWhiteSpace(plan.PrimaryKpiValue) && !isWide)
                {
                    float kpiH = Math.Min(bodyH * 0.22f, safe.Height * 0.16f);
                    DrawHeroKpiAnchorBlock(g, new RectangleF(safe.X, curY, safe.Width * 0.85f, kpiH),
                        plan.PrimaryKpiValue, plan.PrimaryKpiLabel, sys, sys.Accent, false, telemetry, zoneKey);
                    curY += kpiH + Math.Max(8f, bodyH * 0.055f);
                }

                float titleH = Math.Max(24f, bodyH * (isWide ? 0.44f : 0.28f));
                float idealT = Math.Max((float)(5.2 * pxPerMm), ClampF(unit * (isWide ? 0.24f : 0.132f) * plan.TitleScaleMultiplier, 18f, 48f));
                string tFam = sys.GetTitleFontFamily(prodName, idealT);
                float tPx = FitFontSize(g, prodName, tFam, FontStyle.Bold, safe.Width * 0.94f, titleH, idealT, 11.5f, false);
                using (Font tf = new Font(tFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
                {
                    RectangleF tr = new RectangleF(safe.X, curY, safe.Width, titleH);
                    g.DrawString(prodName, tf, tb, tr, lwf);
                    RecordTextMetric(telemetry, zoneKey, "title", prodName, tPx, tr);
                }
                curY += Math.Min(titleH, tPx * (prodName.Length > 10 ? 2.4f : 1.4f)) + Math.Max(6f, bodyH * 0.03f);

                // Short left-aligned editorial rule (36px)
                using (SolidBrush accBr = new SolidBrush(sys.Accent))
                    g.FillRectangle(accBr, safe.X, curY, Math.Min(safe.Width * 0.16f, 36f), 2.0f);
                curY += Math.Max(8f, bodyH * 0.045f);

                // Clean left-aligned editorial paragraph (Tagline + SellingPoints joined as refined prose, ZERO bullet icons!)
                string prose = BuildEditorialProseSummary(brief, cat, tagline, sys);
                float footReserve = isWide ? 4f : Math.Max(18f, bodyH * 0.14f);
                float proseH = Math.Max(14f, safe.Bottom - footReserve - curY - 4f);
                if (!string.IsNullOrWhiteSpace(prose) && proseH >= 14f)
                {
                    float pPx = FitFontSize(g, prose, sys.UiFamily, FontStyle.Regular, safe.Width * 0.92f, proseH,
                        ClampF(unit * (isWide ? 0.095f : 0.042f), Math.Max(8.4f, (float)(1.7 * pxPerMm)), 13.5f), 7.8f, false);
                    using (Font pf = new Font(sys.UiFamily, pPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush pb = new SolidBrush(sys.InkSecondary))
                    using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
                    {
                        RectangleF pr = new RectangleF(safe.X, curY, safe.Width * 0.94f, proseH);
                        g.DrawString(prose, pf, pb, pr, lwf);
                        RecordTextMetric(telemetry, zoneKey, "subtitle", prose, pPx, pr);
                    }
                }
            }

            // Bottom unboxed single-hairline archival colophon
            if (!isWide)
            {
                float footH = Math.Max(14f, safe.Height * 0.075f);
                float footRuleY = safe.Bottom - footH - 4f;
                using (Pen hair = new Pen(sys.Hairline, 0.75f))
                    g.DrawLine(hair, safe.X, footRuleY, safe.Right, footRuleY);
                string footTxt = BuildConciseFooterSpec(brief, model, "", brand.ToUpperInvariant() + " FORMULATION");
                float fPx = FitFontSize(g, footTxt, sys.MonoFamily, FontStyle.Regular, safe.Width, footH,
                    ClampF(unit * 0.032f, Math.Max(7.8f, (float)(1.5 * pxPerMm)), 11.2f), 7.2f, true);
                using (Font ff = new Font(sys.MonoFamily, fPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush fb = new SolidBrush(sys.InkMuted))
                    DrawTrackedStringExact(g, footTxt, ff, fb, new RectangleF(safe.X, safe.Bottom - footH, safe.Width, footH),
                        0.6f, StringAlignment.Near, StringAlignment.Center, telemetry, "spec", zoneKey);
            }
        }

        // Direction 3: color_block_360 (Modern Full-Bleed 360-Degree Color-Block Poster — ZERO outer border!)
        private static void PaintHeroColorBlock360Direction(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Continuous 360-degree split horizon at Y = 54% (matches Left/Back/Right side wraps seamlessly!)
            float splitY = panel.Y + panel.Height * 0.54f;
            float stripeH = ClampF(panel.Height * 0.024f, 4.0f, 10.0f);

            Color blockTop = PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.56
                ? sys.Secondary
                : Color.FromArgb(255, 28, 58, 128); // plugin-lint: allow-canvas-color
            Color blockBot = sys.Ground;
            Color accentStripe = sys.Accent;
            Color onTop = PackagingDesignSystems.ComputeLuminance(blockTop) < 0.46
                ? Color.FromArgb(255, 252, 248, 240) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 20, 20, 24);   // plugin-lint: allow-canvas-color

            // Full-bleed solid blocks edge-to-edge (ZERO outer frame border!)
            using (SolidBrush topBr = new SolidBrush(blockTop))
            using (SolidBrush botBr = new SolidBrush(blockBot))
            using (SolidBrush accBr = new SolidBrush(accentStripe))
            {
                g.FillRectangle(topBr, panel.X, panel.Y, panel.Width, splitY - panel.Y);
                g.FillRectangle(botBr, panel.X, splitY, panel.Width, panel.Bottom - splitY);
                g.FillRectangle(accBr, panel.X, splitY - stripeH * 0.5f, panel.Width, stripeH);
            }

            float padX = Math.Max(panel.Width * 0.080f, (float)(3.6 * pxPerMm));
            float padTop = Math.Max(panel.Height * 0.056f, (float)(3.2 * pxPerMm));
            float padBot = Math.Max(ResolveBottomThumbNotchClearance(panel, plan, pxPerMm), panel.Height * 0.055f);
            float innerW = Math.Max(20f, panel.Width - padX * 2f);

            // Upper Color Block: Bold reversed brand + oversized cropped geometric letter or product photo or KPI numeral
            float hdrH = Math.Max(15f, (splitY - panel.Y) * 0.18f);
            DrawHeaderBrandMark(g, new RectangleF(panel.X + padX, panel.Y + padTop, innerW * 0.66f, hdrH),
                brand, logoImg, onTop, accentStripe, sys, false, telemetry, zoneKey);

            string lotTag = string.IsNullOrWhiteSpace(model) ? "EDITION 01" : model.ToUpperInvariant();
            float mPx = FitFontSize(g, lotTag, sys.MonoFamily, FontStyle.Bold, innerW * 0.34f, hdrH * 0.72f,
                ClampF(hdrH * 0.48f, 7.8f, 12.0f), 7.2f, true);
            using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush onTopBr = new SolidBrush(onTop))
                DrawTrackedStringExact(g, lotTag, mf, onTopBr,
                    new RectangleF(panel.X + padX + innerW * 0.66f, panel.Y + padTop, innerW * 0.34f, hdrH),
                    0.8f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);

            RectangleF upperStage = new RectangleF(panel.X + padX, panel.Y + padTop + hdrH + 4f, innerW, Math.Max(24f, splitY - stripeH - (panel.Y + padTop + hdrH + 8f)));
            if (productImg != null)
            {
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, upperStage, productImg, sys, false);
            }
            else
            {
                // Clean bold geometric accent disc on upper-right + giant KPI or display monogram
                float discD = Math.Min(upperStage.Width * 0.36f, upperStage.Height * 0.78f);
                if (discD >= 22f)
                {
                    using (SolidBrush dBr = new SolidBrush(Color.FromArgb(228, accentStripe.R, accentStripe.G, accentStripe.B))) // plugin-lint: allow-canvas-color
                        g.FillEllipse(dBr, upperStage.Right - discD, upperStage.Y + (upperStage.Height - discD) * 0.5f, discD, discD);
                }

                string heroVal = !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue)
                    ? plan.PrimaryKpiValue
                    : ExtractShortToken(prodName, "01").ToUpperInvariant();
                string heroLbl = !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel)
                    ? plan.PrimaryKpiLabel
                    : (string.IsNullOrWhiteSpace(model) ? "LIMITED SERIES" : model.ToUpperInvariant());

                ResolvedDesignSystem topSys = new ResolvedDesignSystem();
                topSys.DisplayFamily = sys.DisplayFamily;
                topSys.LatinDisplayFamily = sys.LatinDisplayFamily;
                topSys.UiFamily = sys.UiFamily;
                topSys.MonoFamily = sys.MonoFamily;
                topSys.InkPrimary = onTop;
                topSys.InkSecondary = Color.FromArgb(212, onTop.R, onTop.G, onTop.B); // plugin-lint: allow-canvas-color
                DrawHeroKpiAnchorBlock(g, new RectangleF(upperStage.X, upperStage.Y, upperStage.Width * 0.72f, upperStage.Height),
                    heroVal, heroLbl, topSys, onTop, false, telemetry, zoneKey);
            }

            // Lower Warm/Contrast Field: Massive Stacked Display Product Title + Tagline (or coffee roast bar)
            float lowTop = splitY + stripeH * 0.5f + Math.Max(6f, panel.Height * 0.022f);
            float lowBot = panel.Bottom - padBot;
            float lowH = Math.Max(26f, lowBot - lowTop);

            float titleH = Math.Min(lowH * 0.44f, panel.Height * 0.16f);
            float idealTitlePx = Math.Max((float)(5.2 * pxPerMm), ClampF(unit * 0.130f * plan.TitleScaleMultiplier, 16f, 44f));
            string tFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, tFam, FontStyle.Bold, innerW, titleH, idealTitlePx, 11.5f, true);
            using (Font tf = new Font(tFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(panel.X + padX, lowTop, innerW, titleH),
                    0.5f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);

            float curY = lowTop + titleH + 3f;
            if (!string.IsNullOrWhiteSpace(tagline) && curY + 12f < lowBot)
            {
                float subH = Math.Max(12f, Math.Min(lowH * 0.20f, lowBot - curY));
                float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, innerW, subH,
                    ClampF(unit * 0.042f, Math.Max(8.2f, (float)(1.65 * pxPerMm)), 13.0f), 7.6f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkSecondary))
                    DrawTrackedStringExact(g, tagline, sf, sb, new RectangleF(panel.X + padX, curY, innerW, subH),
                        0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                curY += subH + 5f;
            }

            if (plan.EnableRoastFlavorViz && lowBot - curY >= 40f)
            {
                DrawRoastAndFlavorVisualizer(g, new RectangleF(panel.X + padX, curY, innerW, lowBot - curY), brief, sys, plan, telemetry, zoneKey);
            }
        }

        // Direction 4: oriental_open (Kenya Hara / Toraya / To Summer — Open Serene Paper, Vertical Song Serif + Vermilion Seal + Single Thin Obi Sash, ZERO Pasted White Box!)
        private static void PaintHeroOrientalOpenDirection(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Optional single restrained thin vertical obi sash (素雅单色细腰封) on far left edge (~6% width, ZERO heavy frames, ZERO corner diamonds!)
            float sashW = ClampF(panel.Width * 0.062f, 8f, 22f);
            Color sashCol = PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.55
                ? sys.Secondary
                : Color.FromArgb(255, 38, 62, 52); // plugin-lint: allow-canvas-color
            if (sys.EnableGraphicsIcons && !sys.IsDarkGround)
            {
                using (SolidBrush sb = new SolidBrush(sashCol))
                    g.FillRectangle(sb, panel.X + panel.Width * 0.085f, panel.Y, sashW, panel.Height);
            }
            else if (sys.EnableGraphicsIcons && sys.IsDarkGround)
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(165, sys.Accent.R, sys.Accent.G, sys.Accent.B))) // plugin-lint: allow-canvas-color
                    g.FillRectangle(sb, panel.X + panel.Width * 0.085f, panel.Y, Math.Max(3f, sashW * 0.28f), panel.Height);
            }

            float padR = Math.Max(panel.Width * 0.10f, (float)(4.2 * pxPerMm));
            float padTop = Math.Max(panel.Height * 0.095f, (float)(4.0 * pxPerMm));
            float padBot = Math.Max(ResolveBottomThumbNotchClearance(panel, plan, pxPerMm), panel.Height * 0.090f);
            float leftStart = panel.X + panel.Width * 0.085f + sashW + Math.Max(10f, panel.Width * 0.055f);
            RectangleF openField = new RectangleF(leftStart, panel.Y + padTop, Math.Max(28f, panel.Right - padR - leftStart), Math.Max(28f, panel.Height - padTop - padBot));

            bool isWide = openField.Width > openField.Height * 1.45f;

            // If product photo exists, mount gracefully on left side of the open paper
            if (productImg != null)
            {
                RectangleF photoBox = new RectangleF(openField.X, openField.Y + openField.Height * 0.08f, openField.Width * 0.52f, openField.Height * 0.80f);
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, photoBox, productImg, sys, false);
            }
            else if (openField.Width >= 70f)
            {
                // Whisper-quiet vertical brand caption tucked neatly on the lower-left open paper
                string bTxt = brand.ToUpperInvariant();
                float bPx = FitFontSize(g, bTxt, sys.GetTitleFontFamily(bTxt, 12f), FontStyle.Regular, openField.Width * 0.44f, 18f,
                    ClampF(unit * 0.034f, Math.Max(8.0f, (float)(1.6 * pxPerMm)), 12.5f), 7.2f, true);
                using (Font bf = new Font(sys.GetTitleFontFamily(bTxt, bPx), bPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(sys.InkMuted))
                    DrawTrackedStringExact(g, bTxt, bf, br, new RectangleF(openField.X, openField.Bottom - 22f, openField.Width * 0.48f, 18f),
                        1.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "brand", zoneKey);
            }

            // Right-Aligned Classical Vertical Song-Serif Title + Aligned Small Vermilion Seal (Directly on Open Paper!)
            float colW = isWide ? Math.Min(openField.Width * 0.42f, openField.Height * 0.72f) : Math.Min(openField.Width * 0.62f, openField.Width);
            RectangleF verticalRegion = new RectangleF(openField.Right - colW, openField.Y, colW, openField.Height * 0.86f);
            string sealTxt = !string.IsNullOrWhiteSpace(sys.HeroSealText) ? sys.HeroSealText : ExtractTwoCjkChars(brand, "雅制");

            if (ContainsCjk(prodName))
            {
                DrawOpenOrientalVerticalTypography(g, verticalRegion, prodName, tagline, sealTxt, sys, telemetry, zoneKey);
            }
            else
            {
                // English / Latin oriental open layout: poised serif title right-aligned + vermilion seal
                float idealT = Math.Max((float)(5.0 * pxPerMm), ClampF(unit * 0.112f * plan.TitleScaleMultiplier, 16f, 40f));
                string sFam = !string.IsNullOrWhiteSpace(sys.LatinSerifFamily) ? sys.LatinSerifFamily : sys.DisplayFamily;
                float tPx = FitFontSize(g, prodName, sFam, FontStyle.Bold, openField.Width * 0.86f, openField.Height * 0.30f, idealT, 11f, false);
                using (Font tf = new Font(sFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (StringFormat rwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, false))
                {
                    RectangleF tr = new RectangleF(openField.X, openField.Y + openField.Height * 0.24f, openField.Width, openField.Height * 0.30f);
                    g.DrawString(prodName, tf, tb, tr, rwf);
                    RecordTextMetric(telemetry, zoneKey, "title", prodName, tPx, tr);
                }
                float sealSz = ClampF(unit * 0.088f, 14f, 26f);
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(openField.Right - sealSz, openField.Y + openField.Height * 0.60f, sealSz, sealSz), sealTxt, sys.SealColor, sys.SerifFamily);
            }
        }

        private static void DrawOpenOrientalVerticalTypography(
            Graphics g, RectangleF region, string primaryTitle, string verticalSubline, string sealText,
            ResolvedDesignSystem sys, RenderTelemetry telemetry, string zoneKey)
        {
            string titleClean = ExtractVerticalTitleChars(primaryTitle);
            if (string.IsNullOrWhiteSpace(titleClean)) titleClean = "清雅";
            string subClean = CleanVerticalSubline(verticalSubline);
            bool hasSub = !string.IsNullOrWhiteSpace(subClean) && region.Width >= 46f;
            bool hasSeal = !string.IsNullOrWhiteSpace(sealText);
            double pxPerMm = GetPxPerMm(telemetry);

            Color inkMain = sys.InkPrimary;
            Color inkSub = sys.InkMuted;
            string serifFam = !string.IsNullOrWhiteSpace(sys.SerifFamily) ? sys.SerifFamily : sys.DisplayFamily;

            float mainColW = hasSub ? (region.Width * 0.56f) : region.Width;
            float mainColX = region.Right - mainColW;
            int nChars = titleClean.Length;
            float lineFactor = nChars >= 8 ? 1.08f : 1.18f;
            float sealReserve = (!hasSub && hasSeal) ? Math.Min(mainColW * 0.72f, region.Height * 0.20f) : 0f;
            float availH = Math.Max(24f, region.Height - sealReserve - 6f);
            float maxCharH = availH / Math.Max(1.0f, nChars * lineFactor);
            float maxCharW = mainColW * 0.86f;
            float titlePx = ClampF(Math.Min(maxCharH, maxCharW), Math.Min((float)(5.0 * pxPerMm), maxCharW), 48f);
            titlePx = Math.Min(titlePx, Math.Min(maxCharH, maxCharW));
            if (titlePx < 10f) titlePx = 10f;

            float stepY = titlePx * lineFactor;
            float totalH = stepY * nChars;
            float startY = region.Y + Math.Max(0f, (availH - totalH) * 0.22f);

            using (Font tf = new Font(serifFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(inkMain))
            using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
            {
                for (int i = 0; i < nChars; i++)
                    g.DrawString(titleClean.Substring(i, 1), tf, tb, new RectangleF(mainColX, startY + i * stepY, mainColW, stepY), csf);
            }
            RecordTextMetric(telemetry, zoneKey, "title", titleClean, titlePx, new RectangleF(mainColX + (mainColW - titlePx) * 0.5f, startY, titlePx, totalH));

            if (hasSub)
            {
                float subColW = Math.Max(14f, mainColX - region.X - 6f);
                float subColX = region.X;
                string subShow = subClean.Length > 10 ? subClean.Substring(0, 10) : subClean;
                float sealSz = hasSeal ? ClampF(Math.Min(subColW * 0.74f, region.Height * 0.14f), 14f, 26f) : 0f;
                float subAvail = Math.Max(18f, region.Height - sealSz - 16f);
                float subPx = ClampF(Math.Min(subColW * 0.56f, subAvail / Math.Max(1f, subShow.Length * 1.18f)),
                    Math.Max(8.5f, (float)(1.8 * pxPerMm)), Math.Min(17f, titlePx * 0.50f));
                float subStep = subPx * 1.18f;
                float subStartY = startY + titlePx * 0.35f;

                using (Font sf = new Font(serifFam, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(inkSub))
                using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    for (int i = 0; i < subShow.Length; i++)
                    {
                        float cy = subStartY + i * subStep;
                        if (cy + subStep > region.Bottom - sealSz - 8f) break;
                        g.DrawString(subShow.Substring(i, 1), sf, sb, new RectangleF(subColX, cy, subColW, subStep), csf);
                    }
                }
                float drawnH = Math.Min(subShow.Length * subStep, Math.Max(subStep, region.Bottom - sealSz - 8f - subStartY));
                RecordTextMetric(telemetry, zoneKey, "subtitle", subShow, subPx, new RectangleF(subColX + (subColW - subPx) * 0.5f, subStartY, subPx, drawnH));

                if (hasSeal && sealSz >= 12f)
                {
                    float sx = subColX + (subColW - sealSz) * 0.5f;
                    float sy = Math.Min(region.Bottom - sealSz - 2f, subStartY + drawnH + Math.Max(8f, subPx * 0.65f));
                    PackagingDesignSystems.DrawSealStamp(g, new RectangleF(sx, sy, sealSz, sealSz), sealText, sys.SealColor, serifFam);
                }
            }
            else if (hasSeal)
            {
                float sealSz = ClampF(Math.Min(mainColW * 0.58f, region.Height * 0.16f), 14f, 26f);
                float sx = mainColX + (mainColW - sealSz) * 0.5f;
                float sy = Math.Min(region.Bottom - sealSz - 2f, startY + totalH + Math.Max(6f, titlePx * 0.35f));
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(sx, sy, sealSz, sealSz), sealText, sys.SealColor, serifFam);
            }
        }

        // Direction 5: tech_poster (Nothing / Teenage Engineering Hardcore Pure-Type Industrial Poster — ZERO carbon mesh, ZERO messy wireframes!)
        private static void PaintHeroTechPoster(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            float padX = Math.Max(panel.Width * 0.082f, (float)(3.6 * pxPerMm));
            float padTop = Math.Max(panel.Height * 0.068f, (float)(3.2 * pxPerMm));
            float padBot = Math.Max(ResolveBottomThumbNotchClearance(panel, plan, pxPerMm), panel.Height * 0.068f);
            RectangleF safe = new RectangleF(panel.X + padX, panel.Y + padTop, Math.Max(20f, panel.Width - padX * 2f), Math.Max(20f, panel.Height - padTop - padBot));
            bool isWide = safe.Width > safe.Height * 1.55f;

            // Top crisp industrial mono brand left + model code right (ZERO outer box border!)
            float hdrH = Math.Max(14f, safe.Height * (isWide ? 0.22f : 0.095f));
            DrawHeaderBrandMark(g, new RectangleF(safe.X, safe.Y, safe.Width * 0.62f, hdrH),
                brand, logoImg, sys.InkPrimary, sys.Accent, sys, false, telemetry, zoneKey);

            string codeTxt = string.IsNullOrWhiteSpace(model) ? "SPEC 01" : model.ToUpperInvariant();
            float cPx = FitFontSize(g, codeTxt, sys.MonoFamily, FontStyle.Bold, safe.Width * 0.36f, hdrH * 0.72f,
                ClampF(hdrH * 0.46f, Math.Max(7.8f, (float)(1.5 * pxPerMm)), 12.0f), 7.2f, true);
            using (Font mf = new Font(sys.MonoFamily, cPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush mb = new SolidBrush(sys.InkMuted))
                DrawTrackedStringExact(g, codeTxt, mf, mb, new RectangleF(safe.X + safe.Width * 0.64f, safe.Y, safe.Width * 0.36f, hdrH),
                    1.0f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);

            // Single razor-sharp restrained accent micro-bar (signature Nothing / Teenage Engineering detail)
            float barY = safe.Y + hdrH + Math.Max(6f, safe.Height * (isWide ? 0.04f : 0.06f));
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
                g.FillRectangle(accBr, safe.X, barY, Math.Min(safe.Width * 0.14f, 34f), 3.0f);

            if (productImg != null && !isWide)
            {
                RectangleF photoStage = new RectangleF(safe.X, barY + 10f, safe.Width, safe.Height * 0.48f);
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, photoStage, productImg, sys, sys.IsDarkGround);

                float titleTop = photoStage.Bottom + 8f;
                float titleH = Math.Max(22f, safe.Height * 0.16f);
                float idealT = Math.Max((float)(5.2 * pxPerMm), ClampF(unit * 0.130f * plan.TitleScaleMultiplier, 16f, 44f));
                string tFam = sys.GetTitleFontFamily(prodName, idealT);
                float tPx = FitFontSize(g, prodName, tFam, FontStyle.Bold, safe.Width, titleH, idealT, 11.5f, true);
                using (Font tf = new Font(tFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                    DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(safe.X, titleTop, safe.Width, titleH),
                        0.6f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);
            }
            else
            {
                // Commanding Oversized Sharp Industrial Model Lockup (pure type poster authority!)
                float titleTop = barY + Math.Max(8f, safe.Height * (isWide ? 0.06f : 0.08f));
                float titleH = Math.Max(26f, safe.Height * (isWide ? 0.44f : 0.30f));
                float idealT = Math.Max((float)(5.6 * pxPerMm), ClampF(unit * (isWide ? 0.28f : 0.165f) * plan.TitleScaleMultiplier, 20f, 60f));
                string tFam = sys.GetTitleFontFamily(prodName, idealT);
                float tPx = FitFontSize(g, prodName, tFam, FontStyle.Bold, safe.Width, titleH, idealT, 12f, false);
                using (Font tf = new Font(tFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                using (StringFormat lwf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, false))
                {
                    RectangleF tr = new RectangleF(safe.X, titleTop, safe.Width, titleH);
                    g.DrawString(prodName, tf, tb, tr, lwf);
                    RecordTextMetric(telemetry, zoneKey, "title", prodName, tPx, tr);
                }

                // Giant Super-Numeral KPI anchor cleanly set in middle-lower space (when portrait/square)
                if (!isWide && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                {
                    float kpiTop = titleTop + titleH + Math.Max(6f, safe.Height * 0.04f);
                    float kpiH = Math.Max(26f, safe.Height * 0.22f);
                    DrawHeroKpiAnchorBlock(g, new RectangleF(safe.X, kpiTop, safe.Width * 0.78f, kpiH),
                        plan.PrimaryKpiValue, plan.PrimaryKpiLabel, sys, sys.Accent, false, telemetry, zoneKey);
                }
            }

            // Bottom Precision Parameter Ruler Strip (open hairline scale, ZERO boxes/cards/icons!)
            float rulerH = Math.Max(16f, safe.Height * (isWide ? 0.22f : 0.14f));
            float rulerY = safe.Bottom - rulerH;
            using (Pen hair = new Pen(sys.Hairline, 0.9f))
                g.DrawLine(hair, safe.X, rulerY, safe.Right, rulerY);

            List<KeyValuePair<string, string>> cells = ExtractTechPosterRulerSpecs(brief, plan);
            int cols = Math.Min(3, cells.Count);
            if (cols > 0)
            {
                float colW = safe.Width / cols;
                float valPx = ClampF(rulerH * 0.42f, Math.Max(8.5f, (float)(1.75 * pxPerMm)), 15.0f);
                float lblPx = ClampF(rulerH * 0.26f, Math.Max(7.2f, (float)(1.35 * pxPerMm)), 10.0f);
                using (Font vf = new Font(sys.MonoFamily, valPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font lf = new Font(sys.UiFamily, lblPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush vBr = new SolidBrush(sys.InkPrimary))
                using (SolidBrush lBr = new SolidBrush(sys.InkMuted))
                using (Pen vHair = new Pen(sys.Hairline, 0.75f))
                {
                    for (int c = 0; c < cols; c++)
                    {
                        float cx = safe.X + c * colW;
                        if (c > 0)
                            g.DrawLine(vHair, cx, rulerY + 4f, cx, safe.Bottom - 2f);
                        float padL = c > 0 ? 8f : 0f;
                        float cw = Math.Max(14f, colW - padL - 4f);
                        DrawTrackedStringExact(g, cells[c].Key, vf, vBr, new RectangleF(cx + padL, rulerY + 3f, cw, rulerH * 0.52f),
                            0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "spec", zoneKey);
                        DrawTrackedStringExact(g, cells[c].Value, lf, lBr, new RectangleF(cx + padL, rulerY + rulerH * 0.52f, cw, rulerH * 0.44f),
                            0.2f, StringAlignment.Near, StringAlignment.Center, telemetry, "spec", zoneKey);
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(tagline))
            {
                float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, safe.Width, rulerH - 4f,
                    ClampF(unit * 0.040f, 8.2f, 13.0f), 7.5f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkSecondary))
                    DrawTrackedStringExact(g, tagline, sf, sb, new RectangleF(safe.X, rulerY + 3f, safe.Width, rulerH - 4f),
                        0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
            }
        }

        private static string BuildEditorialProseSummary(PackagingBrief brief, ProductCategoryPreset cat, string tagline, ResolvedDesignSystem sys)
        {
            List<string> parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(tagline))
                parts.Add(tagline.Trim());
            List<string> pts = brief != null ? brief.GetSellingPointLines() : new List<string>();
            for (int i = 0; i < pts.Count && parts.Count < 3; i++)
            {
                string clean = PackagingDesignSystems.SanitizePackagingCopy(pts[i], sys == null || sys.EnableTypography);
                if (!string.IsNullOrWhiteSpace(clean) && !parts.Contains(clean))
                    parts.Add(clean);
            }
            if (parts.Count == 0 && cat != null && !string.IsNullOrWhiteSpace(cat.DefaultTagline))
                parts.Add(cat.DefaultTagline);
            return string.Join("  ·  ", parts.ToArray());
        }

        private static List<KeyValuePair<string, string>> ExtractTechPosterRulerSpecs(PackagingBrief brief, DesignLogicPlan plan)
        {
            List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
            if (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                list.Add(new KeyValuePair<string, string>(plan.PrimaryKpiValue, string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel) ? "CORE SPEC" : plan.PrimaryKpiLabel));
            if (plan != null && !string.IsNullOrWhiteSpace(plan.SecondaryKpiValue))
                list.Add(new KeyValuePair<string, string>(plan.SecondaryKpiValue, string.IsNullOrWhiteSpace(plan.SecondaryKpiLabel) ? "ENGINEERED" : plan.SecondaryKpiLabel));

            List<string> pts = brief != null ? brief.GetSellingPointLines() : new List<string>();
            for (int i = 0; i < pts.Count && list.Count < 3; i++)
            {
                string clean = PackagingDesignSystems.SanitizePackagingCopy(pts[i], true);
                Match m = NumberUnitRegex.Match(clean);
                if (m.Success)
                {
                    string val = m.Groups[1].Value + " " + m.Groups[2].Value;
                    bool dup = false;
                    for (int k = 0; k < list.Count; k++)
                        if (string.Equals(list[k].Key, val, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup)
                    {
                        string lbl = clean.Replace(m.Value, "").Trim(' ', '·', '，', ',', '：', ':');
                        if (lbl.Length > 10) lbl = lbl.Substring(0, 10);
                        list.Add(new KeyValuePair<string, string>(val, string.IsNullOrWhiteSpace(lbl) ? "PERFORMANCE" : lbl));
                    }
                }
            }
            return list;
        }

        // ---------- Topology 1: OrientalScrollPlaque (茶礼 / 白酒 / 宋韵非遗) ----------

        private static void PaintHeroOrientalScrollPlaque(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Outer metallic Song corner filigree frame on full-bleed deep celadon/pine ground
            float outInset = ClampF(unit * 0.042f, 6f, 16f);
            RectangleF outerFrame = new RectangleF(panel.X + outInset, panel.Y + outInset, panel.Width - outInset * 2f, panel.Height - outInset * 2f);
            using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(outerFrame, sys.Accent, 40f))
            using (Pen outerPen = new Pen(foilBr, Math.Max(1.0f, unit * 0.0045f)))
                g.DrawRectangle(outerPen, outerFrame.X, outerFrame.Y, outerFrame.Width, outerFrame.Height);

            // Top brand ribbon above plaque on dark ground
            float topBandH = Math.Max(18f, panel.Height * 0.105f);
            RectangleF topRect = new RectangleF(panel.X + outInset * 1.6f, panel.Y + outInset * 1.15f, panel.Width - outInset * 3.2f, topBandH);
            Color outerInk = sys.IsDarkGround ? Color.FromArgb(255, 244, 236, 218) : sys.InkPrimary; // plugin-lint: allow-canvas-color
            DrawHeaderBrandMark(g, topRect, brand, logoImg, outerInk, sys.Accent, sys, true, telemetry, zoneKey);

            // Centered Luxury Double-Shadow Rice-Paper Plaque (76%W x 76%H)
            float scaleBoost = ClampF(plan.HeroScaleBoost, 1.0f, 1.12f);
            float pW = Math.Min(panel.Width * 0.84f, panel.Width * 0.76f * scaleBoost);
            float pH = Math.Min(panel.Height * 0.76f, panel.Height * 0.72f * scaleBoost);
            float pX = panel.X + (panel.Width - pW) * 0.5f;
            float pY = Math.Max(topRect.Bottom + 3f, panel.Y + (panel.Height - pH) * 0.55f);
            if (pY + pH > panel.Bottom - outInset * 1.3f)
                pH = Math.Max(40f, panel.Bottom - outInset * 1.3f - pY);

            RectangleF plaque = new RectangleF(pX, pY, pW, pH);
            Color ricePlaque = Color.FromArgb(255, 246, 241, 230); // plugin-lint: allow-canvas-color
            DrawLuxuryPlaqueFrame(g, plaque, ricePlaque, sys.Accent, sys.IsDarkGround, true);

            float inPad = ClampF(Math.Min(pW, pH) * 0.075f, 9f, 22f);
            RectangleF content = new RectangleF(plaque.X + inPad, plaque.Y + inPad, Math.Max(20f, plaque.Width - inPad * 2f), Math.Max(20f, plaque.Height - inPad * 2f));

            float footH = Math.Max(16f, content.Height * 0.135f);
            RectangleF bodyArea = new RectangleF(content.X, content.Y, content.Width, Math.Max(24f, content.Height - footH - 6f));

            // Left 54%: Multi-Layered Gongbi Song Landscape Scroll Vignette (or real photo if provided)
            float artW = bodyArea.Width * 0.55f;
            RectangleF artBox = new RectangleF(bodyArea.X, bodyArea.Y, artW, bodyArea.Height);
            if (productImg != null)
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, artBox, productImg, sys, false);
            else
                PackagingMotifArt.DrawSongLandscapeVignette(g, artBox, sys, true);

            // Right 41%: Authentic Right-to-Left Vertical Chinese Title + Gold Column Line + Aligned Vermilion Seal!
            float gap = Math.Max(6f, bodyArea.Width * 0.045f);
            RectangleF textCol = new RectangleF(artBox.Right + gap, bodyArea.Y, Math.Max(24f, bodyArea.Right - artBox.Right - gap), bodyArea.Height);
            string sealTxt = !string.IsNullOrWhiteSpace(sys.HeroSealText) ? sys.HeroSealText : ExtractTwoCjkChars(brand, "茗礼");
            DrawVerticalCjkPlaqueText(g, textCol, prodName, tagline, sealTxt, sys, telemetry, zoneKey);

            // Bottom strip inside plaque: metallic divider + crisp provenance / weight footer
            float divY = bodyArea.Bottom + 3f;
            PackagingDesignSystems.DrawFoilDivider(g, content.X + content.Width * 0.08f, content.Right - content.Width * 0.08f, divY, sys.Accent);

            string footText = BuildConciseFooterSpec(brief, model, tagline, "特级头采 · 东方雅礼");
            float footPx = FitFontSize(g, footText, sys.UiFamily, FontStyle.Bold, content.Width, footH * 0.85f,
                ClampF(footH * 0.56f, Math.Max(8.5f, (float)(1.8 * pxPerMm)), 13.5f), 7.8f, true);
            using (Font ff = new Font(sys.UiFamily, footPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(255, 42, 54, 48))) // plugin-lint: allow-canvas-color
            {
                DrawTrackedStringExact(g, footText, ff, fb,
                    new RectangleF(content.X, divY + 3f, content.Width, Math.Max(10f, content.Bottom - divY - 3f)),
                    1.0f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
            }
        }

        // ---------- Topology 2: FlavorSeriesMatrix (N13 月叙六味母盖 — 100% 尊重显式锁色!) ----------

        private static void PaintHeroFlavorSeriesMatrix(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            bool isRigidLid, RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // 5-stop metallic champagne-gold double frame + Song lattice corners
            float outInset = ClampF(unit * 0.044f, 6f, 16f);
            float inInset = outInset + ClampF(unit * 0.022f, 3.5f, 8.5f);
            RectangleF outR = new RectangleF(panel.X + outInset, panel.Y + outInset, panel.Width - outInset * 2f, panel.Height - outInset * 2f);
            RectangleF inR = new RectangleF(panel.X + inInset, panel.Y + inInset, panel.Width - inInset * 2f, panel.Height - inInset * 2f);

            using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(outR, sys.Accent, 38f))
            using (Pen pOut = new Pen(foilBr, Math.Max(1.6f, unit * 0.0072f)))
            using (Pen pIn = new Pen(foilBr, Math.Max(0.8f, unit * 0.0032f)))
            {
                g.DrawRectangle(pOut, outR.X, outR.Y, outR.Width, outR.Height);
                g.DrawRectangle(pIn, inR.X, inR.Y, inR.Width, inR.Height);
            }
            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, false);

            float safePad = Math.Max(inInset + 6f, (float)(3.6 * pxPerMm));
            RectangleF safe = new RectangleF(panel.X + safePad, panel.Y + safePad, Math.Max(20f, panel.Width - safePad * 2f), Math.Max(20f, panel.Height - safePad * 2f));

            // Top Brand Lockup flanked by 5-stop foil rules
            float topH = Math.Max(18f, safe.Height * 0.12f);
            DrawHeaderBrandMark(g, new RectangleF(safe.X, safe.Y, safe.Width, topH), brand, logoImg, sys.InkPrimary, sys.Accent, sys, true, telemetry, zoneKey);

            // Center Commanding 54% Celestial Moon / Series Hero Stage
            float heroTop = safe.Y + topH + safe.Height * 0.015f;
            float heroH = safe.Height * 0.545f;
            RectangleF heroStage = new RectangleF(safe.X, heroTop, safe.Width, heroH);
            if (productImg != null && sys.HeroMotif == HeroMotifKind.ProductStage)
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, heroStage, productImg, sys, false);
            else
                PackagingDesignSystems.DrawHeroMotif(g, heroStage, sys, model);

            // Bottom Commanding Title + 6-Flavor Color-Code Jewel Dots + Tagline
            float textTop = heroStage.Bottom + safe.Height * 0.020f;
            float remainH = Math.Max(26f, safe.Bottom - textTop);
            float titleH = Math.Min(remainH * 0.52f, safe.Height * 0.165f);
            float minTitlePx = (float)(5.4 * pxPerMm);
            float idealTitlePx = Math.Max(minTitlePx, ClampF(unit * (isRigidLid ? 0.105f : 0.095f) * plan.TitleScaleMultiplier, 16f, 44f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float titlePx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, safe.Width * 0.90f, titleH, idealTitlePx, 11f, true);

            using (Font tf = new Font(titleFam, titlePx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            {
                float trk = prodName.Length <= 10 ? Math.Max(1.8f, titlePx * 0.14f) : Math.Max(0.6f, titlePx * 0.06f);
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(safe.X, textTop, safe.Width, titleH),
                    trk, StringAlignment.Center, StringAlignment.Center, telemetry, "title", zoneKey);
            }

            // 6-Flavor Color-Coded Jewel Dots previewing the 6 interior sub-boxes
            float dotY = textTop + titleH + Math.Max(3f, remainH * 0.06f);
            List<SubBoxColorRecipe> recipes = ResolveSubBoxRecipes(plan, sys, 6);
            float dotD = ClampF(unit * 0.022f, 4.5f, 8.5f);
            float dotGap = dotD * 1.45f;
            float totalDotW = recipes.Count * dotD + (recipes.Count - 1) * dotGap;
            float dotX0 = safe.X + (safe.Width - totalDotW) * 0.5f;
            using (Pen flank = new Pen(Color.FromArgb(148, sys.Accent.R, sys.Accent.G, sys.Accent.B), 0.9f)) // plugin-lint: allow-canvas-color
            {
                g.DrawLine(flank, safe.X + safe.Width * 0.12f, dotY + dotD * 0.5f, dotX0 - 8f, dotY + dotD * 0.5f);
                g.DrawLine(flank, dotX0 + totalDotW + 8f, dotY + dotD * 0.5f, safe.Right - safe.Width * 0.12f, dotY + dotD * 0.5f);
            }
            for (int i = 0; i < recipes.Count; i++)
            {
                using (SolidBrush dbr = new SolidBrush(recipes[i].FrameAccent))
                    g.FillEllipse(dbr, dotX0 + i * (dotD + dotGap), dotY, dotD, dotD);
            }

            string subLine = string.IsNullOrWhiteSpace(tagline) ? "MID-AUTUMN SIX FLAVORS · 60 g × 6" : tagline;
            float subY = dotY + dotD + 3f;
            float subH = Math.Max(10f, safe.Bottom - subY);
            float subPx = FitFontSize(g, subLine, sys.UiFamily, FontStyle.Regular, safe.Width * 0.92f, subH,
                ClampF(unit * 0.038f, Math.Max(8.5f, (float)(1.8 * pxPerMm)), 14.0f), 7.8f, true);
            using (Font sf = new Font(sys.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush sb = new SolidBrush(sys.InkMuted))
            {
                DrawTrackedStringExact(g, subLine, sf, sb, new RectangleF(safe.X, subY, safe.Width, subH),
                    0.8f, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);
            }
        }

        // ---------- Topology 3: ApothecaryLabelGrid (03 B5 院线精华 / OTC / 益生菌 — 零植物叶!) ----------

        private static void PaintHeroApothecaryLabelGrid(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            Color clinicalBlue = ResolveClinicalAccent(sys);
            Color clinicalInk = Color.FromArgb(255, 16, 24, 38);   // plugin-lint: allow-canvas-color
            Color clinicalWhite = Color.FromArgb(255, 250, 252, 255); // plugin-lint: allow-canvas-color

            // Top 11.5% Solid Clinical Cobalt Masthead Strip (Full Width)
            float headerH = Math.Max(22f, panel.Height * 0.115f);
            RectangleF headerBar = new RectangleF(panel.X, panel.Y, panel.Width, headerH);
            using (SolidBrush hb = new SolidBrush(clinicalBlue))
                g.FillRectangle(hb, headerBar);

            float padX = Math.Max(panel.Width * 0.072f, (float)(3.2 * pxPerMm));
            float innerW = Math.Max(20f, panel.Width - padX * 2f);

            // Reversed-out crisp brand left + Rx clinical code right inside top cobalt bar
            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height,
                    new RectangleF(panel.X + padX, panel.Y + headerH * 0.18f, innerW * 0.56f, headerH * 0.64f), false);
                g.DrawImage(logoImg, fit);
            }
            else
            {
                float bPx = FitFontSize(g, brand.ToUpperInvariant(), sys.LatinDisplayFamily, FontStyle.Bold, innerW * 0.66f, headerH * 0.62f,
                    ClampF(headerH * 0.44f, Math.Max(9.5f, (float)(2.1 * pxPerMm)), 18.0f), 8.2f, true);
                using (Font bf = new Font(sys.LatinDisplayFamily, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush wb = new SolidBrush(clinicalWhite))
                {
                    DrawTrackedStringExact(g, brand.ToUpperInvariant(), bf, wb,
                        new RectangleF(panel.X + padX, panel.Y, innerW * 0.68f, headerH),
                        Math.Max(1.4f, bPx * 0.16f), StringAlignment.Near, StringAlignment.Center, telemetry, "brand", zoneKey);
                }
            }

            string rxCode = string.IsNullOrWhiteSpace(model) ? "RX·05" : model.ToUpperInvariant();
            float rxPx = FitFontSize(g, rxCode, sys.MonoFamily, FontStyle.Bold, innerW * 0.34f, headerH * 0.52f,
                ClampF(headerH * 0.32f, 8.0f, 12.5f), 7.2f, true);
            using (Font rxf = new Font(sys.MonoFamily, rxPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(228, 255, 255, 255))) // plugin-lint: allow-canvas-color
            {
                DrawTrackedStringExact(g, rxCode, rxf, wb,
                    new RectangleF(panel.X + padX + innerW * 0.64f, panel.Y, innerW * 0.36f, headerH),
                    0.6f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);
            }

            // Giant Clinical Active KPI Hero Zone (Y = 13.5% .. 47%)
            float kpiTop = headerBar.Bottom + Math.Max(6f, panel.Height * 0.022f);
            float kpiH = panel.Height * 0.325f;
            RectangleF kpiZone = new RectangleF(panel.X + padX, kpiTop, innerW, kpiH);

            string kpiVal = ResolveClinicalKpi(brief, plan);
            string kpiLbl = !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel) ? plan.PrimaryKpiLabel : "PANTHENOL CLINICAL ACTIVE";

            if (productImg != null)
            {
                RectangleF photoBox = new RectangleF(kpiZone.X, kpiZone.Y, kpiZone.Width * 0.54f, kpiZone.Height);
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, photoBox, productImg, sys, false);
                RectangleF badgeBox = new RectangleF(photoBox.Right + 6f, kpiZone.Y + 4f, kpiZone.Width * 0.44f - 6f, kpiZone.Height * 0.86f);
                DrawHeroKpiAnchorBlock(g, badgeBox, kpiVal, kpiLbl, sys, clinicalBlue, false, telemetry, zoneKey);
            }
            else
            {
                // Full-width commanding super-numeral B5 5% + clinical vertical index bar
                using (SolidBrush vbar = new SolidBrush(clinicalBlue))
                    g.FillRectangle(vbar, kpiZone.X, kpiZone.Y + 4f, Math.Max(3.5f, unit * 0.018f), kpiZone.Height * 0.72f);

                RectangleF innerKpi = new RectangleF(kpiZone.X + Math.Max(9f, unit * 0.042f), kpiZone.Y, Math.Max(20f, kpiZone.Width - Math.Max(9f, unit * 0.042f)), kpiZone.Height);
                DrawHeroKpiAnchorBlock(g, innerKpi, kpiVal, kpiLbl, sys, clinicalBlue, false, telemetry, zoneKey);
            }

            // Laboratory Specification & Concentration Grid Table (reserve bottom thumb-notch clearance for tuck boxes!)
            float botNotchPad = ResolveBottomThumbNotchClearance(panel, plan, pxPerMm);
            float tableTop = kpiZone.Bottom + Math.Max(4f, panel.Height * 0.014f);
            float footContentH = Math.Max(26f, panel.Height * 0.145f);
            float tableH = Math.Max(44f, panel.Bottom - botNotchPad - footContentH - tableTop - 5f);
            RectangleF tableRect = new RectangleF(panel.X + padX, tableTop, innerW, tableH);
            DrawApothecaryGridTable(g, tableRect, brief, sys, plan, telemetry, zoneKey);

            // Bottom Clean Pharmaceutical Product Title & Volume Footer (cleanly above HX1 semicircular thumb notch!)
            float footTop = tableRect.Bottom + Math.Max(5f, panel.Height * 0.014f);
            float footH = Math.Max(20f, panel.Bottom - botNotchPad - footTop);
            float titleAvailH = footH * 0.62f;
            float minTitlePx = (float)(5.0 * pxPerMm);
            float idealTitlePx = Math.Max(minTitlePx, ClampF(unit * 0.115f * plan.TitleScaleMultiplier, 14f, 34f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, innerW, titleAvailH, idealTitlePx, 10.5f, true);

            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(clinicalInk))
            {
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(panel.X + padX, footTop, innerW, titleAvailH),
                    0.5f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);
            }

            string volLine = !string.IsNullOrWhiteSpace(tagline) ? tagline : "DERMATOLOGIST TESTED · 30 mL";
            float subY = footTop + titleAvailH + 1f;
            float subH = Math.Max(10f, footTop + footH - subY);
            float sPx = FitFontSize(g, volLine, sys.MonoFamily, FontStyle.Regular, innerW, subH,
                ClampF(unit * 0.044f, Math.Max(8.0f, (float)(1.6 * pxPerMm)), 12.0f), 7.4f, true);
            using (Font sf = new Font(sys.MonoFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(255, 74, 88, 108))) // plugin-lint: allow-canvas-color
            {
                DrawTrackedStringExact(g, volLine, sf, sb, new RectangleF(panel.X + padX, subY, innerW, subH),
                    0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
            }
        }

        // ---------- Topology 4: SplitColorPoster (04 耶加雪菲精品咖啡 / 精酿 / 功能饮) ----------

        private static void PaintHeroSplitColorPoster(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Bold two-zone full-bleed color poster split: deep dark roasted/cobalt upper + warm cream lower
            Color topBg = sys.IsDarkGround
                ? sys.Ground
                : (PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.36
                    ? sys.Secondary
                    : Color.FromArgb(255, 34, 24, 20)); // plugin-lint: allow-canvas-color (rich espresso brown)
            Color botBg = Color.FromArgb(255, 247, 242, 232); // plugin-lint: allow-canvas-color (warm cream)
            Color stripeCol = Color.FromArgb(255, 204, 84, 44); // plugin-lint: allow-canvas-color (terracotta)
            if (PackagingDesignSystems.ComputeLuminance(sys.Accent) > 0.16 && PackagingDesignSystems.ComputeLuminance(sys.Accent) < 0.68)
                stripeCol = sys.Accent;

            float splitYLeft = panel.Y + panel.Height * 0.50f;
            float splitYRight = panel.Y + panel.Height * (plan.EnableDiagonalColorSplit ? 0.43f : 0.50f);
            float stripeThick = ClampF(panel.Height * 0.022f, 4.5f, 11.0f);

            // Fill upper dark color block + topographic altitude contour pattern
            using (GraphicsPath upperPoly = new GraphicsPath())
            {
                upperPoly.AddPolygon(new PointF[]
                {
                    new PointF(panel.X, panel.Y),
                    new PointF(panel.Right, panel.Y),
                    new PointF(panel.Right, splitYRight),
                    new PointF(panel.X, splitYLeft)
                });
                using (SolidBrush topBr = new SolidBrush(topBg))
                    g.FillPath(topBr, upperPoly);

                GraphicsState ust = g.Save();
                g.SetClip(upperPoly, CombineMode.Intersect);
                PaintProceduralPattern(g, new RectangleF(panel.X, panel.Y, panel.Width, splitYLeft - panel.Y + 4f),
                    SubstratePatternKind.TopographicContour, Color.FromArgb(255, 246, 224, 186), 0.16f, pxPerMm); // plugin-lint: allow-canvas-color
                g.Restore(ust);
            }

            // Fill lower warm cream color block
            using (GraphicsPath lowerPoly = new GraphicsPath())
            {
                lowerPoly.AddPolygon(new PointF[]
                {
                    new PointF(panel.X, splitYLeft),
                    new PointF(panel.Right, splitYRight),
                    new PointF(panel.Right, panel.Bottom),
                    new PointF(panel.X, panel.Bottom)
                });
                using (SolidBrush botBr = new SolidBrush(botBg))
                    g.FillPath(botBr, lowerPoly);
            }

            // Crisp terracotta / Klein diagonal divider ribbon
            PointF[] ribbon = new PointF[]
            {
                new PointF(panel.X, splitYLeft - stripeThick * 0.5f),
                new PointF(panel.Right, splitYRight - stripeThick * 0.5f),
                new PointF(panel.Right, splitYRight + stripeThick * 0.5f),
                new PointF(panel.X, splitYLeft + stripeThick * 0.5f)
            };
            using (SolidBrush rBr = new SolidBrush(stripeCol))
                g.FillPolygon(rBr, ribbon);

            float padX = Math.Max(panel.Width * 0.075f, (float)(3.4 * pxPerMm));
            float innerW = Math.Max(20f, panel.Width - padX * 2f);

            // Upper Zone: Reversed white brand + origin pill + giant Altitude / KPI anchor (e.g. "2050 m")
            float topPadY = Math.Max(panel.Height * 0.052f, (float)(3.2 * pxPerMm));
            float hdrH = Math.Max(16f, panel.Height * 0.070f);
            Color upperWhite = Color.FromArgb(255, 250, 246, 238); // plugin-lint: allow-canvas-color
            DrawHeaderBrandMark(g, new RectangleF(panel.X + padX, panel.Y + topPadY, innerW * 0.62f, hdrH),
                brand, logoImg, upperWhite, stripeCol, sys, false, telemetry, zoneKey);

            // Right accent origin capsule
            string originBadge = string.IsNullOrWhiteSpace(model) ? "SINGLE ORIGIN" : model.ToUpperInvariant();
            float bdgW = Math.Min(innerW * 0.36f, 88f);
            RectangleF bdgR = new RectangleF(panel.X + padX + innerW - bdgW, panel.Y + topPadY + 1f, bdgW, hdrH * 0.78f);
            using (SolidBrush bFill = new SolidBrush(stripeCol))
            using (SolidBrush bTxt = new SolidBrush(Color.FromArgb(255, 255, 252, 246))) // plugin-lint: allow-canvas-color
            using (Font mf = new Font(sys.MonoFamily, ClampF(bdgR.Height * 0.48f, 7.5f, 11.0f), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.FillRectangle(bFill, bdgR);
                DrawTrackedStringExact(g, originBadge, mf, bTxt, bdgR, 0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
            }

            string kpiVal = !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue)
                ? plan.PrimaryKpiValue
                : ExtractFirstNumericKpi(BuildCombinedBriefText(brief), "2050 m");
            string kpiLbl = !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel) ? plan.PrimaryKpiLabel : "HIGHLAND SINGLE ORIGIN";

            RectangleF upperStage = new RectangleF(panel.X + padX, panel.Y + topPadY + hdrH + 4f, innerW, Math.Max(30f, splitYRight - (panel.Y + topPadY + hdrH) - 12f));
            if (productImg != null)
            {
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, upperStage, productImg, sys, false);
            }
            else
            {
                ResolvedDesignSystem darkKpiSys = new ResolvedDesignSystem();
                darkKpiSys.DisplayFamily = sys.DisplayFamily;
                darkKpiSys.LatinDisplayFamily = sys.LatinDisplayFamily;
                darkKpiSys.UiFamily = sys.UiFamily;
                darkKpiSys.MonoFamily = sys.MonoFamily;
                darkKpiSys.InkPrimary = upperWhite;
                darkKpiSys.InkSecondary = Color.FromArgb(255, 224, 212, 196); // plugin-lint: allow-canvas-color
                DrawHeroKpiAnchorBlock(g, upperStage, kpiVal, kpiLbl, darkKpiSys,
                    BlendColor(stripeCol, Color.FromArgb(255, 255, 232, 198), 0.35f), false, telemetry, zoneKey); // plugin-lint: allow-canvas-color
            }

            // Lower Zone: Commanding Dark Title + 5-Block Roast & Flavor Visualizer (clear HX1 bottom thumb notch!)
            float lowTop = Math.Max(splitYLeft, splitYRight) + stripeThick + Math.Max(5f, panel.Height * 0.016f);
            float lowBot = panel.Bottom - ResolveBottomThumbNotchClearance(panel, plan, pxPerMm);
            float lowH = Math.Max(40f, lowBot - lowTop);
            Color inkDark = Color.FromArgb(255, 28, 20, 16);   // plugin-lint: allow-canvas-color
            Color inkSub = Color.FromArgb(255, 98, 84, 74);    // plugin-lint: allow-canvas-color

            float titleH = Math.Min(lowH * 0.30f, panel.Height * 0.145f);
            float minTitlePx = (float)(5.2 * pxPerMm);
            float idealTitlePx = Math.Max(minTitlePx, ClampF(unit * 0.118f * plan.TitleScaleMultiplier, 15f, 38f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, innerW, titleH, idealTitlePx, 11f, true);

            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(inkDark))
            {
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(panel.X + padX, lowTop, innerW, titleH),
                    0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);
            }

            float curY = lowTop + titleH + 2f;
            if (!string.IsNullOrWhiteSpace(tagline))
            {
                float subH = Math.Max(11f, lowH * 0.12f);
                float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, innerW, subH,
                    ClampF(unit * 0.042f, Math.Max(8.2f, (float)(1.65 * pxPerMm)), 12.5f), 7.5f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(inkSub))
                {
                    DrawTrackedStringExact(g, tagline, sf, sb, new RectangleF(panel.X + padX, curY, innerW, subH),
                        0.3f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }
                curY += subH + 5f;
            }

            RectangleF vizBox = new RectangleF(panel.X + padX, curY, innerW, Math.Max(34f, lowBot - curY));
            if (plan.EnableRoastFlavorViz || ContainsAny(BuildCombinedBriefText(brief), "咖啡", "挂耳", "烘焙", "耶加", "coffee", "roast", "arabica"))
            {
                DrawRoastAndFlavorVisualizer(g, vizBox, brief, sys, plan, telemetry, zoneKey);
            }
            else
            {
                DrawCompactSpecBadges(g, vizBox, brief, inkDark, stripeCol, sys, telemetry, zoneKey);
            }
        }

        // ---------- Topology 5 & 6: MonogramPatternFrame / QuietLuxuryEmboss (05 铂金钻戒 / 高定香氛 / 腕表) ----------

        private static void PaintHeroMonogramPatternFrame(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            bool quietDebossMode, RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Outer metallic architectural double hairline + corner jewel ornaments
            float outInset = ClampF(unit * 0.045f, 6f, 16f);
            RectangleF outR = new RectangleF(panel.X + outInset, panel.Y + outInset, panel.Width - outInset * 2f, panel.Height - outInset * 2f);
            using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(outR, sys.Accent, 36f))
            using (Pen outPen = new Pen(foilBr, Math.Max(1.3f, unit * 0.006f)))
            using (SolidBrush accBr = new SolidBrush(sys.AccentHighlight))
            {
                g.DrawRectangle(outPen, outR.X, outR.Y, outR.Width, outR.Height);
                float dm = ClampF(unit * 0.015f, 2.2f, 4.8f);
                DrawDiamond(g, accBr, outR.Left, outR.Top, dm);
                DrawDiamond(g, accBr, outR.Right, outR.Top, dm);
                DrawDiamond(g, accBr, outR.Left, outR.Bottom, dm);
                DrawDiamond(g, accBr, outR.Right, outR.Bottom, dm);
            }

            // Centered Luxury Double-Shadow Plaque (68%W x 74%H; tone-on-tone deboss for QuietLuxuryEmboss, ivory cotton or rich velvet for MonogramPatternFrame)
            float scaleBoost = ClampF(plan.HeroScaleBoost, 1.0f, 1.12f);
            float pW = Math.Min(panel.Width * 0.80f, panel.Width * 0.70f * scaleBoost);
            float pH = Math.Min(panel.Height * 0.80f, panel.Height * 0.74f * scaleBoost);
            RectangleF plaque = new RectangleF(
                panel.X + (panel.Width - pW) * 0.5f,
                panel.Y + (panel.Height - pH) * 0.5f,
                pW, pH);

            Color plaqueBg = quietDebossMode
                ? (sys.IsDarkGround ? PackagingDesignSystems.AdjustBrightness(sys.Ground, 1.16f) : PackagingDesignSystems.AdjustBrightness(sys.Ground, 0.94f))
                : (sys.IsDarkGround ? Color.FromArgb(255, 246, 241, 232) : Color.FromArgb(255, 252, 249, 242)); // plugin-lint: allow-canvas-color

            DrawLuxuryPlaqueFrame(g, plaque, plaqueBg, sys.Accent, sys.IsDarkGround, true);

            bool plaqueDark = PackagingDesignSystems.ComputeLuminance(plaqueBg) < 0.42;
            Color inkMain = plaqueDark
                ? Color.FromArgb(255, 245, 238, 224) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 34, 18, 22);   // plugin-lint: allow-canvas-color
            Color inkSub = plaqueDark
                ? Color.FromArgb(255, 206, 188, 156) // plugin-lint: allow-canvas-color
                : Color.FromArgb(255, 108, 86, 74);  // plugin-lint: allow-canvas-color
            Color crestDark = plaqueDark
                ? PackagingDesignSystems.AdjustBrightness(plaqueBg, 0.68f)
                : (sys.IsDarkGround ? sys.Ground : Color.FromArgb(255, 58, 20, 28)); // plugin-lint: allow-canvas-color

            float inPad = ClampF(Math.Min(pW, pH) * 0.088f, 10f, 24f);
            RectangleF safe = new RectangleF(plaque.X + inPad, plaque.Y + inPad, Math.Max(20f, plaque.Width - inPad * 2f), Math.Max(20f, plaque.Height - inPad * 2f));

            // 1. Wide-Tracked Haute Joaillerie Brand Wordmark (ATELIER VERA)
            float topH = Math.Max(16f, safe.Height * 0.16f);
            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, new RectangleF(safe.X, safe.Y, safe.Width, topH), true);
                g.DrawImage(logoImg, fit);
            }
            else
            {
                string brandUpper = brand.ToUpperInvariant();
                string bFam = ContainsCjk(brandUpper) ? sys.SerifFamily : sys.LatinSerifFamily;
                float bPx = FitFontSize(g, brandUpper, bFam, FontStyle.Bold, safe.Width * 0.88f, topH * 0.78f,
                    ClampF(unit * 0.056f, Math.Max(9.5f, (float)(2.1 * pxPerMm)), 20.0f), 8.2f, true);
                using (Font bf = new Font(bFam, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(inkMain))
                {
                    DrawTrackedStringExact(g, brandUpper, bf, br, new RectangleF(safe.X, safe.Y, safe.Width, topH),
                        Math.Max(2.2f, bPx * 0.28f), StringAlignment.Center, StringAlignment.Center, telemetry, "brand", zoneKey);
                }
            }

            // 2. Centerpiece: Faceted Brilliant-Cut 8-Point Diamond Star & Monogram Cartouche (or Product Photo)
            float crestTop = safe.Y + topH + safe.Height * 0.02f;
            float crestH = safe.Height * 0.48f;
            RectangleF crestBox = new RectangleF(safe.X, crestTop, safe.Width, crestH);
            if (productImg != null)
            {
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, crestBox, productImg, sys, false);
            }
            else
            {
                string mono = ExtractMonogramInitials(brand, prodName);
                PackagingMotifArt.DrawFacetedEightPointStarCrest(g, crestBox, sys.Accent, crestDark, mono, sys.LatinSerifFamily);
            }

            // 3. Lower High-Contrast Serif Collection Title + Foil Diamond Divider + Hallmark Stamp (Pt950 · 0.80 ct)
            float botTop = crestBox.Bottom + safe.Height * 0.03f;
            float botH = Math.Max(22f, safe.Bottom - botTop);
            float titleH = botH * 0.52f;
            float minTitlePx = (float)(4.8 * pxPerMm);
            float idealTitlePx = Math.Max(minTitlePx, ClampF(unit * 0.095f * plan.TitleScaleMultiplier, 14f, 34f));
            string titleFam = ContainsCjk(prodName)
                ? (!string.IsNullOrWhiteSpace(sys.SerifFamily) ? sys.SerifFamily : sys.DisplayFamily)
                : (!string.IsNullOrWhiteSpace(sys.LatinSerifFamily) ? sys.LatinSerifFamily : sys.LatinDisplayFamily);
            float titleTrack = prodName.Length > 10 ? 0.30f : Math.Max(0.75f, idealTitlePx * 0.06f);
            float fitWidthForTrack = Math.Max(20f, safe.Width * 0.92f - titleTrack * Math.Max(0, prodName.Length - 1));
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, fitWidthForTrack, titleH, idealTitlePx, 9.0f, true);

            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(inkMain))
            {
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(safe.X, botTop, safe.Width, titleH),
                    titleTrack, StringAlignment.Center, StringAlignment.Center, telemetry, "title", zoneKey);
            }

            float divY = botTop + titleH + 2f;
            PackagingDesignSystems.DrawFoilDivider(g, safe.X + safe.Width * 0.18f, safe.Right - safe.Width * 0.18f, divY, sys.Accent);

            string hallmark = BuildJewelryHallmarkLine(brief, plan, model, tagline);
            float subY = divY + 4f;
            float subH = Math.Max(10f, safe.Bottom - subY);
            float subTrack = hallmark.Length > 18 ? 0.35f : 0.75f;
            float subFitW = Math.Max(20f, safe.Width * 0.92f - subTrack * Math.Max(0, hallmark.Length - 1));
            float sPx = FitFontSize(g, hallmark, sys.MonoFamily, FontStyle.Bold, subFitW, subH,
                ClampF(unit * 0.036f, Math.Max(8.0f, (float)(1.65 * pxPerMm)), 12.0f), 7.2f, true);
            using (Font sf = new Font(sys.MonoFamily, sPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush sb = new SolidBrush(inkSub))
            {
                DrawTrackedStringExact(g, hallmark, sf, sb, new RectangleF(safe.X, subY, safe.Width, subH),
                    subTrack, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);
            }
        }

        // ---------- Topology 7: CyberTechBlueprint (07 X1 PRO 电竞鼠标 / 机械键盘 / 硬核机能) ----------

        private static void PaintHeroCyberTechBlueprint(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            PackagingDesignSystems.DrawArchitecturalFrame(g, panel, sys, false);

            float padX = Math.Max(panel.Width * 0.072f, (float)(3.4 * pxPerMm));
            float padY = Math.Max(panel.Height * 0.056f, (float)(3.2 * pxPerMm));
            float botPadY = ResolveBottomThumbNotchClearance(panel, plan, pxPerMm);
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(20f, panel.Width - padX * 2f), Math.Max(20f, panel.Height - padY - botPadY));

            // 1. Tactical Header Bar (Top 9%)
            float hdrH = Math.Max(18f, inner.Height * 0.095f);
            DrawHeaderBrandMark(g, new RectangleF(inner.X, inner.Y, inner.Width * 0.56f, hdrH),
                brand, logoImg, sys.InkPrimary, sys.Accent, sys, false, telemetry, zoneKey);

            string tagModel = string.IsNullOrWhiteSpace(model) ? "PRO-SERIES" : model.ToUpperInvariant();
            float tagW = Math.Min(inner.Width * 0.42f, 112f);
            RectangleF tagRect = new RectangleF(inner.Right - tagW, inner.Y + hdrH * 0.12f, tagW, hdrH * 0.72f);
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (SolidBrush onAcc = new SolidBrush(sys.OnAccent))
            using (Font mf = new Font(sys.MonoFamily, ClampF(tagRect.Height * 0.54f, 8.0f, 12.0f), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.FillRectangle(accBr, tagRect);
                DrawTrackedStringExact(g, tagModel, mf, onAcc, tagRect, 0.7f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
            }

            float scanY = inner.Y + hdrH + 4f;
            using (Pen scanPen = new Pen(Color.FromArgb(148, sys.Accent.R, sys.Accent.G, sys.Accent.B), 1.0f)) // plugin-lint: allow-canvas-color
                g.DrawLine(scanPen, inner.X, scanY, inner.Right, scanY);

            // 2. High-Energy Telemetry Stage (Mid-Upper 52% — ZERO black dead void!)
            float stageTop = scanY + Math.Max(6f, inner.Height * 0.022f);
            float stageH = inner.Height * 0.525f;
            RectangleF stageBox = new RectangleF(inner.X, stageTop, inner.Width, stageH);

            if (productImg != null)
            {
                // Draw subtle tactical slash behind studio photo cutout + corner super-KPI
                DrawOversizedBleedGlyph(g, stageBox, ExtractShortToken(plan.PrimaryKpiValue, "PRO"),
                    sys.LatinDisplayFamily, Color.FromArgb(24, sys.Accent.R, sys.Accent.G, sys.Accent.B), true, 0.78f); // plugin-lint: allow-canvas-color
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, stageBox, productImg, sys, true);
            }
            else
            {
                DrawEsportsTelemetryHud(g, stageBox, brief, sys, plan, telemetry, zoneKey);
            }

            // 3. Commanding Display Product Title + Accent Strike + Tagline (Lower 22%)
            float titleTop = stageBox.Bottom + Math.Max(8f, inner.Height * 0.030f);
            float remainH = Math.Max(28f, inner.Bottom - titleTop);
            float titleH = Math.Min(remainH * 0.54f, inner.Height * 0.165f);
            float minTitlePx = (float)(5.4 * pxPerMm);
            float idealTitlePx = Math.Max(minTitlePx, ClampF(unit * 0.125f * plan.TitleScaleMultiplier, 16f, 44f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, inner.Width, titleH, idealTitlePx, 11.5f, true);

            using (SolidBrush accBar = new SolidBrush(sys.Accent))
                g.FillRectangle(accBar, inner.X, titleTop - 4f, Math.Max(28f, inner.Width * 0.18f), 2.5f);

            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            {
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(inner.X, titleTop, inner.Width, titleH),
                    0.5f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);
            }

            float subY = titleTop + titleH + 2f;
            float subH = Math.Max(12f, inner.Bottom - subY);
            string subLine = !string.IsNullOrWhiteSpace(tagline) ? tagline : "FORGED CARBON · ESPORTS FLAGSHIP";
            float sPx = FitFontSize(g, subLine, sys.UiFamily, FontStyle.Regular, inner.Width, subH,
                ClampF(unit * 0.044f, Math.Max(8.5f, (float)(1.75 * pxPerMm)), 13.5f), 7.8f, true);
            using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush sb = new SolidBrush(sys.InkSecondary))
            {
                DrawTrackedStringExact(g, subLine, sf, sb, new RectangleF(inner.X, subY, inner.Width, subH),
                    0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
            }
        }

        // ---------- Topology 8: CraftStampWoodcut (08 古树山茶油 / 蜂蜜 / 地标农产) ----------

        private static void PaintHeroCraftStampWoodcut(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Outer heritage double frame on deep botanical camellia green / raw craft ground
            float outInset = ClampF(unit * 0.038f, 6f, 15f);
            RectangleF outR = new RectangleF(panel.X + outInset, panel.Y + outInset, panel.Width - outInset * 2f, panel.Height - outInset * 2f);
            using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(outR, sys.Accent, 38f))
            using (Pen outPen = new Pen(foilBr, Math.Max(1.25f, unit * 0.0055f)))
                g.DrawRectangle(outPen, outR.X, outR.Y, outR.Width, outR.Height);

            // Centered Raw Artisan Paper Woodcut Plaque (80%W x 80%H)
            float scaleBoost = ClampF(plan.HeroScaleBoost, 1.0f, 1.10f);
            float pW = Math.Min(panel.Width * 0.86f, panel.Width * 0.80f * scaleBoost);
            float pH = Math.Min(panel.Height * 0.84f, panel.Height * 0.78f * scaleBoost);
            RectangleF plaque = new RectangleF(
                panel.X + (panel.Width - pW) * 0.5f,
                panel.Y + (panel.Height - pH) * 0.5f,
                pW, pH);

            Color rawPaper = Color.FromArgb(255, 246, 240, 226); // plugin-lint: allow-canvas-color
            Color inkForest = Color.FromArgb(255, 28, 48, 34);   // plugin-lint: allow-canvas-color
            Color inkMuted = Color.FromArgb(255, 86, 94, 78);    // plugin-lint: allow-canvas-color
            Color stampRed = Color.FromArgb(255, 166, 56, 40);   // plugin-lint: allow-canvas-color
            DrawLuxuryPlaqueFrame(g, plaque, rawPaper, sys.Accent, sys.IsDarkGround, true);

            float inPad = ClampF(Math.Min(pW, pH) * 0.072f, 9f, 20f);
            RectangleF safe = new RectangleF(plaque.X + inPad, plaque.Y + inPad, Math.Max(24f, plaque.Width - inPad * 2f), Math.Max(24f, plaque.Height - inPad * 2f));

            bool isWide = safe.Width > safe.Height * 1.18f;
            if (isWide)
            {
                // Wide N15 Lid (e.g. 220x160mm): Split gracefully — Left 41% Woodcut Camellia Engraving, Right 55% Editorial Heritage Lockup!
                float artW = safe.Width * 0.41f;
                RectangleF artBox = new RectangleF(safe.X, safe.Y, artW, safe.Height);
                if (productImg != null)
                    PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, artBox, productImg, sys, false);
                else
                    PackagingMotifArt.DrawWoodcutCamelliaArtwork(g, artBox, sys);

                float gap = Math.Max(8f, safe.Width * 0.036f);
                RectangleF right = new RectangleF(artBox.Right + gap, safe.Y, Math.Max(30f, safe.Right - artBox.Right - gap), safe.Height);

                // Woodcut Brand Stamp Box top-left
                float topH = Math.Max(18f, right.Height * 0.14f);
                DrawCraftBrandStamp(g, new RectangleF(right.X, right.Y, right.Width, topH), brand, model, inkForest, sys, telemetry, zoneKey);

                // Commanding Classical Serif Product Title with semantic 2-line CJK break (NEVER split "山茶油"!)
                float titleY = right.Y + topH + right.Height * 0.055f;
                float titleH = right.Height * 0.34f;
                string titleDisplay = FormatSemanticCjkTwoLineTitle(prodName);
                string longestTitleLine = GetLongestLine(titleDisplay);
                bool twoLines = titleDisplay.IndexOf('\n') >= 0;
                float minTitlePx = (float)(5.6 * pxPerMm);
                float idealTitlePx = Math.Max(minTitlePx, ClampF(unit * 0.118f * plan.TitleScaleMultiplier, 18f, 46f));
                string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
                float singleLineH = twoLines ? (titleH * 0.49f) : titleH;
                float tPx = FitFontSize(g, longestTitleLine, titleFam, FontStyle.Bold, right.Width, singleLineH, idealTitlePx, Math.Max(12f, (float)(4.6 * pxPerMm)), true);
                using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(inkForest))
                using (StringFormat wf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, false))
                {
                    RectangleF tr = new RectangleF(right.X, titleY, right.Width, titleH);
                    g.DrawString(titleDisplay, tf, tb, tr, wf);
                    RecordTextMetric(telemetry, zoneKey, "title", prodName, tPx, tr);
                }

                // Tagline + Engraved Stamp Metric Bar ("83.2% 油酸 · 60°C 冷压") + Vermilion Artisan Seal
                float tagY = titleY + titleH + 3f;
                float tagH = Math.Max(14f, right.Height * 0.14f);
                if (!string.IsNullOrWhiteSpace(tagline))
                {
                    float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, right.Width, tagH,
                        ClampF(unit * 0.040f, Math.Max(8.5f, (float)(1.8 * pxPerMm)), 13.5f), 7.8f, false);
                    using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(inkMuted))
                    using (StringFormat wf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Near, false))
                    {
                        g.DrawString(tagline, sf, sb, new RectangleF(right.X, tagY, right.Width, tagH), wf);
                        RecordTextMetric(telemetry, zoneKey, "subtitle", tagline, sPx, new RectangleF(right.X, tagY, right.Width, tagH));
                    }
                }

                // Bottom Stamp Seal Spec Band (tagged "spec" rather than "kpi" so small seal banner doesn't drag down primary title physical height!)
                float stampH = Math.Max(22f, right.Height * 0.21f);
                RectangleF stampBar = new RectangleF(right.X, right.Bottom - stampH, right.Width, stampH);
                string craftStamp = BuildCraftKeyMetricBanner(brief, plan);
                float sealSz = ClampF(stampH * 0.88f, 16f, 32f);
                RectangleF stampTxtBox = new RectangleF(stampBar.X, stampBar.Y, Math.Max(20f, stampBar.Width - sealSz - 8f), stampBar.Height);
                using (Pen sp = new Pen(inkForest, 1.2f))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(18, inkForest.R, inkForest.G, inkForest.B))) // plugin-lint: allow-canvas-color
                using (Font mf = new Font(sys.UiFamily, FitFontSize(g, craftStamp, sys.UiFamily, FontStyle.Bold, stampTxtBox.Width - 10f, stampTxtBox.Height * 0.72f, ClampF(stampH * 0.44f, 8.5f, 14f), 7.6f, true), FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(inkForest))
                {
                    g.FillRectangle(fill, stampTxtBox);
                    g.DrawRectangle(sp, stampTxtBox.X, stampTxtBox.Y, stampTxtBox.Width, stampTxtBox.Height);
                    DrawTrackedStringExact(g, craftStamp, mf, tb, stampTxtBox, 0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                }
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(stampBar.Right - sealSz, stampBar.Y + (stampBar.Height - sealSz) * 0.5f, sealSz, sealSz),
                    ExtractTwoCjkChars(brand, "冷压"), stampRed, sys.SerifFamily);
            }
            else
            {
                // Portrait / Square Craft Carton: Top stamp + Center Woodcut Engraving + Bottom Serif Title & Seal Bar
                float topH = Math.Max(16f, safe.Height * 0.11f);
                DrawCraftBrandStamp(g, new RectangleF(safe.X, safe.Y, safe.Width, topH), brand, model, inkForest, sys, telemetry, zoneKey);

                float artTop = safe.Y + topH + 6f;
                float artH = safe.Height * 0.50f;
                RectangleF artBox = new RectangleF(safe.X + safe.Width * 0.06f, artTop, safe.Width * 0.88f, artH);
                if (productImg != null)
                    PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, artBox, productImg, sys, false);
                else
                    PackagingMotifArt.DrawWoodcutCamelliaArtwork(g, artBox, sys);

                float botTop = artBox.Bottom + 6f;
                float botH = Math.Max(26f, safe.Bottom - botTop);
                float titleH = botH * 0.50f;
                float idealTitlePx = Math.Max((float)(5.0 * pxPerMm), ClampF(unit * 0.105f * plan.TitleScaleMultiplier, 15f, 36f));
                string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
                float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, safe.Width, titleH, idealTitlePx, 10.5f, true);
                using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(inkForest))
                {
                    DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(safe.X, botTop, safe.Width, titleH),
                        0.6f, StringAlignment.Center, StringAlignment.Center, telemetry, "title", zoneKey);
                }

                string craftStamp = BuildCraftKeyMetricBanner(brief, plan);
                float stampY = botTop + titleH + 4f;
                float stampH = Math.Max(14f, safe.Bottom - stampY);
                float cPx = FitFontSize(g, craftStamp, sys.UiFamily, FontStyle.Bold, safe.Width - 10f, stampH * 0.8f,
                    ClampF(unit * 0.042f, Math.Max(8.0f, (float)(1.65 * pxPerMm)), 13.0f), 7.5f, true);
                using (Pen sp = new Pen(inkForest, 1.0f))
                using (Font cf = new Font(sys.UiFamily, cPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(inkForest))
                {
                    RectangleF sr = new RectangleF(safe.X, stampY, safe.Width, stampH);
                    g.DrawRectangle(sp, sr.X, sr.Y, sr.Width, sr.Height);
                    DrawTrackedStringExact(g, craftStamp, cf, tb, sr, 0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                }
            }
        }

        // ---------- Topology 9: Panoramic Split Front (06 AURA PRO 104×48mm 矮正面 / 超宽键盘盒) ----------

        private static void PaintHeroPanoramicSplit(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Left 56%: Crisp Architectural Light/Ground Zone | Right 44%: Deep Graphite High-Contrast Stage
            float splitX = panel.X + panel.Width * 0.56f;
            RectangleF leftZone = new RectangleF(panel.X, panel.Y, splitX - panel.X, panel.Height);
            RectangleF rightZone = new RectangleF(splitX, panel.Y, panel.Right - splitX, panel.Height);

            Color rightBg = sys.IsDarkGround
                ? PackagingDesignSystems.AdjustBrightness(sys.Ground, 1.35f)
                : Color.FromArgb(255, 22, 26, 36); // plugin-lint: allow-canvas-color (deep architectural graphite)
            Color rightInk = Color.FromArgb(255, 244, 247, 252); // plugin-lint: allow-canvas-color
            Color accCol = sys.Accent;
            if (PackagingDesignSystems.ComputeLuminance(accCol) < 0.30)
                accCol = Color.FromArgb(255, 56, 168, 255); // plugin-lint: allow-canvas-color

            using (SolidBrush rFill = new SolidBrush(rightBg))
            using (SolidBrush accStripe = new SolidBrush(accCol))
            {
                g.FillRectangle(rFill, rightZone);
                g.FillRectangle(accStripe, splitX - 1.5f, panel.Y, 3.0f, panel.Height);
            }

            // Subtle Swiss dot matrix on right dark stage
            PaintProceduralPattern(g, rightZone, SubstratePatternKind.SwissDotMatrix, rightInk, 0.08f, pxPerMm);

            float padX = Math.Max(panel.Width * 0.042f, (float)(3.2 * pxPerMm));
            float topPadY = Math.Max(panel.Height * 0.095f, (float)(3.0 * pxPerMm));
            float botPadY = ResolveBottomThumbNotchClearance(panel, plan, pxPerMm);
            RectangleF leftInner = new RectangleF(leftZone.X + padX, leftZone.Y + topPadY, Math.Max(20f, leftZone.Width - padX * 1.7f), Math.Max(16f, leftZone.Height - topPadY - botPadY));

            // Left Top: Brand + Accent Vertical Bar
            float hdrH = Math.Max(12f, leftInner.Height * 0.24f);
            DrawHeaderBrandMark(g, new RectangleF(leftInner.X, leftInner.Y, leftInner.Width, hdrH),
                brand, logoImg, sys.InkPrimary, accCol, sys, false, telemetry, zoneKey);

            // Left Mid: Commanding Bold Product Title (AURA PRO)
            float titleTop = leftInner.Y + hdrH + 3f;
            float titleH = Math.Max(18f, leftInner.Height * 0.46f);
            float minTitlePx = (float)(5.2 * pxPerMm);
            float idealTitlePx = Math.Max(minTitlePx, ClampF(leftInner.Height * 0.44f * plan.TitleScaleMultiplier, 16f, 44f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, leftInner.Width, titleH, idealTitlePx, 11f, true);
            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            {
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(leftInner.X, titleTop, leftInner.Width, titleH),
                    0.8f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);
            }

            // Left Bottom: Crisp Subtitle & Model Code
            string sub = !string.IsNullOrWhiteSpace(tagline) ? tagline : model;
            if (!string.IsNullOrWhiteSpace(sub))
            {
                float subY = titleTop + titleH + 2f;
                float subH = Math.Max(10f, leftInner.Bottom - subY);
                float sPx = FitFontSize(g, sub, sys.UiFamily, FontStyle.Regular, leftInner.Width, subH,
                    ClampF(leftInner.Height * 0.16f, Math.Max(8.2f, (float)(1.65 * pxPerMm)), 13.0f), 7.5f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                {
                    DrawTrackedStringExact(g, sub, sf, sb, new RectangleF(leftInner.X, subY, leftInner.Width, subH),
                        0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }
            }

            // Right Stage: Real Product Photo OR Symmetrical Acoustic Spectrum + Giant KPI (48 dB)
            float rPad = Math.Max(8f, (float)(3.0 * pxPerMm));
            RectangleF rightInner = new RectangleF(rightZone.X + rPad, rightZone.Y + topPadY * 0.85f, Math.Max(20f, rightZone.Width - rPad * 2f), Math.Max(16f, rightZone.Height - topPadY * 0.85f - botPadY * 0.92f));
            if (productImg != null)
            {
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, rightInner, productImg, sys, true);
            }
            else
            {
                ResolvedDesignSystem darkSub = new ResolvedDesignSystem();
                darkSub.IsDarkGround = true;
                darkSub.Ground = rightBg;
                darkSub.Accent = accCol;
                darkSub.InkPrimary = rightInk;
                darkSub.InkSecondary = Color.FromArgb(255, 198, 208, 224); // plugin-lint: allow-canvas-color
                darkSub.DisplayFamily = sys.DisplayFamily;
                darkSub.LatinDisplayFamily = sys.LatinDisplayFamily;
                darkSub.UiFamily = sys.UiFamily;
                darkSub.MonoFamily = sys.MonoFamily;

                bool esports = plan.Topology == LayoutTopologyKind.CyberTechBlueprint;
                if (esports)
                {
                    DrawEsportsTelemetryHud(g, rightInner, brief, darkSub, plan, telemetry, zoneKey);
                }
                else
                {
                    // Upper 52%: Giant KPI (e.g. "48 dB"), Lower 44%: 44-bar Symmetrical Acoustic ANC Spectrum!
                    string kpiVal = !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue)
                        ? plan.PrimaryKpiValue
                        : ExtractFirstNumericKpi(BuildCombinedBriefText(brief), "48 dB");
                    string kpiLbl = !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel) ? plan.PrimaryKpiLabel : "HYBRID ANC";
                    RectangleF topKpi = new RectangleF(rightInner.X, rightInner.Y, rightInner.Width, rightInner.Height * 0.54f);
                    DrawHeroKpiAnchorBlock(g, topKpi, kpiVal, kpiLbl, darkSub, accCol, true, telemetry, zoneKey);

                    RectangleF waveBox = new RectangleF(rightInner.X, topKpi.Bottom + 2f, rightInner.Width, Math.Max(14f, rightInner.Bottom - topKpi.Bottom - 2f));
                    DrawAcousticSpectrumStage(g, waveBox, brief, darkSub, plan, telemetry, zoneKey);
                }
            }
        }

        // ---------- Topology 10: SwissPosterGrid (Portrait/Square 音频 / 穿戴 / 精密硬件) ----------

        private static void PaintHeroSwissPosterGrid(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            float padX = Math.Max(panel.Width * 0.072f, (float)(3.4 * pxPerMm));
            float padY = Math.Max(panel.Height * 0.058f, (float)(3.2 * pxPerMm));
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(20f, panel.Width - padX * 2f), Math.Max(20f, panel.Height - padY * 2f));

            // Swiss 0.75pt architectural perimeter + top header bar
            using (Pen hair = new Pen(sys.Hairline, 0.9f))
                g.DrawRectangle(hair, inner.X, inner.Y, inner.Width, inner.Height);

            float hdrH = Math.Max(18f, inner.Height * 0.095f);
            RectangleF hdrBox = new RectangleF(inner.X + 8f, inner.Y + 4f, Math.Max(20f, inner.Width - 16f), hdrH);
            DrawHeaderBrandMark(g, new RectangleF(hdrBox.X, hdrBox.Y, hdrBox.Width * 0.68f, hdrH),
                brand, logoImg, sys.InkPrimary, sys.Accent, sys, false, telemetry, zoneKey);

            // Swiss red/accent index square top-right ("01")
            float sq = ClampF(hdrH * 0.72f, 16f, 26f);
            RectangleF idxSq = new RectangleF(hdrBox.Right - sq, hdrBox.Y + (hdrH - sq) * 0.5f, sq, sq);
            using (SolidBrush ab = new SolidBrush(sys.Accent))
            using (SolidBrush onAb = new SolidBrush(sys.OnAccent))
            using (Font idxf = new Font(sys.MonoFamily, ClampF(sq * 0.50f, 8.5f, 12.5f), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.FillRectangle(ab, idxSq);
                DrawTrackedStringExact(g, "01", idxf, onAb, idxSq, 0f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
            }

            float rule1Y = inner.Y + hdrH + 8f;
            using (Pen hair = new Pen(sys.Hairline, 0.9f))
                g.DrawLine(hair, inner.X, rule1Y, inner.Right, rule1Y);

            // Mid-Upper Hero Stage (48%): Real Photo OR Dark Graphite Acoustic/KPI Poster Card!
            float stageH = inner.Height * 0.48f;
            RectangleF stageBox = new RectangleF(inner.X + 8f, rule1Y + 8f, Math.Max(20f, inner.Width - 16f), Math.Max(32f, stageH - 12f));
            if (productImg != null)
            {
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, stageBox, productImg, sys, false);
            }
            else
            {
                Color stageDark = sys.IsDarkGround ? PackagingDesignSystems.AdjustBrightness(sys.Ground, 1.28f) : Color.FromArgb(255, 22, 26, 36); // plugin-lint: allow-canvas-color
                using (SolidBrush sbg = new SolidBrush(stageDark))
                    g.FillRectangle(sbg, stageBox);

                ResolvedDesignSystem darkSub = new ResolvedDesignSystem();
                darkSub.IsDarkGround = true;
                darkSub.Ground = stageDark;
                darkSub.Accent = PackagingDesignSystems.ComputeLuminance(sys.Accent) < 0.30 ? Color.FromArgb(255, 56, 168, 255) : sys.Accent; // plugin-lint: allow-canvas-color
                darkSub.InkPrimary = Color.FromArgb(255, 245, 248, 252); // plugin-lint: allow-canvas-color
                darkSub.InkSecondary = Color.FromArgb(255, 198, 208, 224); // plugin-lint: allow-canvas-color
                darkSub.DisplayFamily = sys.DisplayFamily;
                darkSub.LatinDisplayFamily = sys.LatinDisplayFamily;
                darkSub.UiFamily = sys.UiFamily;
                darkSub.MonoFamily = sys.MonoFamily;

                string kpiVal = !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue) ? plan.PrimaryKpiValue : ExtractFirstNumericKpi(BuildCombinedBriefText(brief), "48 dB");
                string kpiLbl = !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel) ? plan.PrimaryKpiLabel : "PRECISION ENGINEERED";
                RectangleF kpiArea = new RectangleF(stageBox.X + 10f, stageBox.Y + 6f, stageBox.Width - 20f, stageBox.Height * 0.46f);
                DrawHeroKpiAnchorBlock(g, kpiArea, kpiVal, kpiLbl, darkSub, darkSub.Accent, false, telemetry, zoneKey);

                RectangleF waveArea = new RectangleF(stageBox.X + 6f, kpiArea.Bottom + 4f, stageBox.Width - 12f, Math.Max(20f, stageBox.Bottom - kpiArea.Bottom - 10f));
                DrawAcousticSpectrumStage(g, waveArea, brief, darkSub, plan, telemetry, zoneKey);
            }

            // Lower Swiss Typographic Block (Title + Subtitle + 3-Col Micro Specs)
            float rule2Y = stageBox.Bottom + 8f;
            using (Pen hair = new Pen(sys.Hairline, 0.9f))
                g.DrawLine(hair, inner.X, rule2Y, inner.Right, rule2Y);

            float textPad = 10f;
            float textW = Math.Max(20f, inner.Width - textPad * 2f);
            float titleTop = rule2Y + 8f;
            float remainH = Math.Max(28f, inner.Bottom - titleTop - 6f);
            float titleH = Math.Min(remainH * 0.46f, inner.Height * 0.16f);
            float idealTitlePx = Math.Max((float)(5.2 * pxPerMm), ClampF(unit * 0.122f * plan.TitleScaleMultiplier, 16f, 42f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, textW, titleH, idealTitlePx, 11f, true);

            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            {
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(inner.X + textPad, titleTop, textW, titleH),
                    0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);
            }

            float subY = titleTop + titleH + 2f;
            float subH = Math.Max(11f, remainH * 0.22f);
            string sub = !string.IsNullOrWhiteSpace(tagline) ? tagline : model;
            if (!string.IsNullOrWhiteSpace(sub))
            {
                float sPx = FitFontSize(g, sub, sys.UiFamily, FontStyle.Regular, textW, subH,
                    ClampF(unit * 0.042f, Math.Max(8.2f, (float)(1.65 * pxPerMm)), 13.0f), 7.6f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                {
                    DrawTrackedStringExact(g, sub, sf, sb, new RectangleF(inner.X + textPad, subY, textW, subH),
                        0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }
            }

            RectangleF badgeRow = new RectangleF(inner.X + textPad, subY + subH + 4f, textW, Math.Max(12f, inner.Bottom - (subY + subH + 10f)));
            DrawCompactSpecBadges(g, badgeRow, brief, sys.InkPrimary, sys.Accent, sys, telemetry, zoneKey);
        }

        // ---------- Topology 11: EditorialBleedType (杂志出血大字海报) ----------

        private static void PaintHeroEditorialBleedType(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            // Dramatic oversized clipped bleed display letter/monogram across 75% of panel
            string bleedToken = ExtractShortToken(brand, ExtractShortToken(prodName, "A"));
            Color bleedCol = sys.IsDarkGround
                ? Color.FromArgb(30, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B) // plugin-lint: allow-canvas-color
                : Color.FromArgb(24, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B);               // plugin-lint: allow-canvas-color
            DrawOversizedBleedGlyph(g, panel, bleedToken, sys.LatinSerifFamily, bleedCol, true, 0.78f);

            // Asymmetric Editorial Spine Rule at X = 13%
            float spineX = panel.X + Math.Max(panel.Width * 0.135f, (float)(4.2 * pxPerMm));
            using (Pen spinePen = new Pen(sys.Accent, 1.35f))
                g.DrawLine(spinePen, spineX, panel.Y + panel.Height * 0.06f, spineX, panel.Bottom - panel.Height * 0.06f);

            float padR = Math.Max(panel.Width * 0.072f, (float)(3.4 * pxPerMm));
            float padY = Math.Max(panel.Height * 0.062f, (float)(3.2 * pxPerMm));
            RectangleF col = new RectangleF(spineX + 10f, panel.Y + padY, Math.Max(24f, panel.Right - spineX - padR - 10f), Math.Max(24f, panel.Height - padY * 2f));

            // Top Brand
            float hdrH = Math.Max(16f, col.Height * 0.10f);
            DrawHeaderBrandMark(g, new RectangleF(col.X, col.Y, col.Width, hdrH), brand, logoImg, sys.InkPrimary, sys.Accent, sys, false, telemetry, zoneKey);

            // Centerpiece: Photo OR Giant KPI + Acoustic/Editorial Accent Block
            RectangleF midStage = new RectangleF(col.X, col.Y + hdrH + 8f, col.Width, col.Height * 0.44f);
            if (productImg != null)
            {
                PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, midStage, productImg, sys, false);
            }
            else
            {
                string kpiVal = !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue) ? plan.PrimaryKpiValue : ExtractFirstNumericKpi(BuildCombinedBriefText(brief), "NO.01");
                string kpiLbl = !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel) ? plan.PrimaryKpiLabel : (string.IsNullOrWhiteSpace(model) ? "LIMITED EDITION" : model.ToUpperInvariant());
                DrawHeroKpiAnchorBlock(g, midStage, kpiVal, kpiLbl, sys, sys.Accent, false, telemetry, zoneKey);
            }

            // Bottom Commanding Editorial Display Title & Tagline
            float titleTop = midStage.Bottom + 8f;
            float remainH = Math.Max(26f, col.Bottom - titleTop);
            float titleH = remainH * 0.56f;
            float idealTitlePx = Math.Max((float)(5.4 * pxPerMm), ClampF(unit * 0.130f * plan.TitleScaleMultiplier, 16f, 46f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, col.Width, titleH, idealTitlePx, 11f, false);
            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
            using (StringFormat wf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, false))
            {
                RectangleF tr = new RectangleF(col.X, titleTop, col.Width, titleH);
                g.DrawString(prodName, tf, tb, tr, wf);
                RecordTextMetric(telemetry, zoneKey, "title", prodName, tPx, tr);
            }

            if (!string.IsNullOrWhiteSpace(tagline))
            {
                float subY = titleTop + titleH + 3f;
                float subH = Math.Max(11f, col.Bottom - subY);
                float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, col.Width, subH,
                    ClampF(unit * 0.042f, Math.Max(8.2f, (float)(1.65 * pxPerMm)), 13.0f), 7.6f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                {
                    DrawTrackedStringExact(g, tagline, sf, sb, new RectangleF(col.X, subY, col.Width, subH),
                        0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }
            }
        }

        // ---------- Topology 12a: BauhausModularPoster (包豪斯 3×4 网格叠印海报) ----------

        private static void PaintHeroBauhausModularPoster(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);
            string model = ResolveModel(brief, cat, sys);

            float padX = Math.Max(panel.Width * 0.068f, (float)(3.2 * pxPerMm));
            float padY = Math.Max(panel.Height * 0.056f, (float)(3.0 * pxPerMm));
            float padBot = ResolveBottomThumbNotchClearance(panel, plan, pxPerMm);
            RectangleF grid = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(24f, panel.Width - padX * 2f), Math.Max(24f, panel.Height - padY - padBot));

            Color blkPrimary = sys.Accent;
            Color blkSec = Color.FromArgb(255, 27, 72, 152); // plugin-lint: allow-canvas-color (Bauhaus cobalt)
            Color blkWarm = Color.FromArgb(255, 224, 168, 46); // plugin-lint: allow-canvas-color (Bauhaus ochre)
            Color ink = sys.InkPrimary;

            float colW = grid.Width / 3f;
            float rowH = grid.Height / 4f;

            // 3x4 Modular Bauhaus Risograph Overprint Geometric Composition
            using (SolidBrush br1 = new SolidBrush(blkPrimary))
            using (SolidBrush br2 = new SolidBrush(Color.FromArgb(220, blkSec.R, blkSec.G, blkSec.B))) // plugin-lint: allow-canvas-color
            using (SolidBrush br3 = new SolidBrush(Color.FromArgb(205, blkWarm.R, blkWarm.G, blkWarm.B))) // plugin-lint: allow-canvas-color
            using (SolidBrush brInk = new SolidBrush(ink))
            using (SolidBrush brCream = new SolidBrush(Color.FromArgb(255, 255, 252, 246))) // plugin-lint: allow-canvas-color
            using (Pen gridPen = new Pen(ink, 1.35f))
            using (Pen whiteRingPen = new Pen(Color.FromArgb(215, 255, 252, 246), 1.35f)) // plugin-lint: allow-canvas-color
            {
                // Row 0: Brand left (2 cols) + Accent index square right (1 col)
                g.FillRectangle(br1, grid.X + colW * 2f, grid.Y, colW, rowH * 0.80f);
                DrawHeaderBrandMark(g, new RectangleF(grid.X + 4f, grid.Y + 2f, colW * 2f - 8f, rowH * 0.78f),
                    brand, logoImg, ink, blkPrimary, sys, false, telemetry, zoneKey);

                string idxTag = string.IsNullOrWhiteSpace(model) ? "NO.01" : model.ToUpperInvariant();
                float idxPx = FitFontSize(g, idxTag, sys.MonoFamily, FontStyle.Bold, colW - 8f, rowH * 0.56f, ClampF(rowH * 0.30f, 8.2f, 13.5f), 7.2f, true);
                using (Font mf = new Font(sys.MonoFamily, idxPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    DrawTrackedStringExact(g, idxTag, mf, brCream, new RectangleF(grid.X + colW * 2f, grid.Y, colW, rowH * 0.80f),
                        0.6f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);

                // Rows 1-2: Rich Gallery Modular Geometric Overprint Theater (or Real Product Photo!)
                RectangleF artStage = new RectangleF(grid.X, grid.Y + rowH * 0.80f, grid.Width, rowH * 1.98f);
                g.FillRectangle(br3, artStage.X, artStage.Y, colW * 1.45f, artStage.Height);

                // Bauhaus micro-dot matrix in upper-left ochre quadrant
                float dotAreaW = colW * 0.88f;
                float dotAreaH = artStage.Height * 0.40f;
                float dotStepX = dotAreaW / 4.5f;
                float dotStepY = dotAreaH / 4.5f;
                float dotR = ClampF(Math.Min(dotStepX, dotStepY) * 0.22f, 1.8f, 3.8f);
                using (SolidBrush dotBr = new SolidBrush(Color.FromArgb(145, blkSec.R, blkSec.G, blkSec.B))) // plugin-lint: allow-canvas-color
                {
                    for (int dy = 0; dy < 4; dy++)
                    {
                        for (int dx = 0; dx < 4; dx++)
                        {
                            float px = artStage.X + dotStepX * (dx + 0.65f);
                            float py = artStage.Y + dotStepY * (dy + 0.65f);
                            g.FillEllipse(dotBr, px - dotR, py - dotR, dotR * 2f, dotR * 2f);
                        }
                    }
                }

                // Bottom-left crisp Bauhaus horizontal optical rhythm stripes
                float stripeH = artStage.Height * 0.22f;
                float stripeTop = artStage.Bottom - stripeH;
                using (Pen stripePen = new Pen(Color.FromArgb(185, ink.R, ink.G, ink.B), Math.Max(1.6f, stripeH * 0.085f))) // plugin-lint: allow-canvas-color
                {
                    for (int s = 0; s < 4; s++)
                    {
                        float sy = stripeTop + (s + 0.5f) * (stripeH / 4f);
                        g.DrawLine(stripePen, artStage.X + 4f, sy, artStage.X + colW * 0.92f, sy);
                    }
                }

                // Center cobalt semi-circle + concentric cream gallery arc + center anchor dot
                float pieD = artStage.Height * 0.90f;
                float pieX = artStage.X + colW * 0.64f;
                float pieY = artStage.Y + (artStage.Height - pieD) * 0.5f;
                g.FillPie(br2, pieX, pieY, pieD, pieD, 90f, 180f);
                float innerPieD = pieD * 0.62f;
                g.DrawArc(whiteRingPen, pieX + (pieD - innerPieD) * 0.5f, pieY + (pieD - innerPieD) * 0.5f, innerPieD, innerPieD, 95f, 170f);
                float nodeR = ClampF(pieD * 0.045f, 2.6f, 5.2f);
                g.FillEllipse(brCream, pieX + pieD * 0.5f - nodeR, pieY + pieD * 0.5f - nodeR, nodeR * 2f, nodeR * 2f);

                // Right vibrant coral/magenta edition medallion circle with crisp inner ring & strictly fitted emblem
                float circD = Math.Min(colW * 1.18f, artStage.Height * 0.60f);
                float circX = artStage.Right - circD - Math.Max(8f, colW * 0.14f);
                float circY = artStage.Y + (artStage.Height - circD) * 0.44f;
                RectangleF circRect = new RectangleF(circX, circY, circD, circD);
                g.FillEllipse(br1, circRect);
                float ringIns = Math.Max(4f, circD * 0.085f);
                g.DrawEllipse(whiteRingPen, circX + ringIns, circY + ringIns, circD - ringIns * 2f, circD - ringIns * 2f);

                if (productImg != null)
                {
                    PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, artStage, productImg, sys, false);
                }
                else
                {
                    string medBadge = ResolveCompactBauhausBadge(brief, plan, model);
                    RectangleF badgeInner = new RectangleF(
                        circX + circD * 0.16f,
                        circY + circD * 0.18f,
                        circD * 0.68f,
                        circD * 0.64f);
                    float kPx = FitFontSize(g, medBadge, sys.LatinDisplayFamily, FontStyle.Bold,
                        badgeInner.Width, badgeInner.Height, ClampF(circD * 0.40f, 13f, 38f), 9.5f, true);
                    using (Font kf = new Font(sys.LatinDisplayFamily, kPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        DrawTrackedStringExact(g, medBadge, kf, brCream, badgeInner,
                            0.2f, StringAlignment.Center, StringAlignment.Center, telemetry, "kpi", zoneKey);

                    // Crisp collector/series footer strip beneath medallion inside right art quadrant
                    float capY = circRect.Bottom + 4f;
                    float capH = Math.Max(10f, artStage.Bottom - capY - 3f);
                    string capTxt = ContainsAny(BuildCombinedBriefText(brief), "潮玩", "盲盒", "手办", "隐藏", "toy", "collectible")
                        ? "LIMITED · 1/144"
                        : "EDITION ARCHIVE";
                    float capPx = FitFontSize(g, capTxt, sys.MonoFamily, FontStyle.Bold, colW * 1.40f, capH, ClampF(capH * 0.56f, 7.4f, 10.5f), 6.8f, true);
                    using (Font cf = new Font(sys.MonoFamily, capPx, FontStyle.Bold, GraphicsUnit.Pixel))
                        DrawTrackedStringExact(g, capTxt, cf, brInk, new RectangleF(artStage.X + colW * 1.48f, capY, artStage.Width - colW * 1.52f, capH),
                            0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                }

                // Crisp intersecting Bauhaus grid borders
                g.DrawRectangle(gridPen, grid.X, grid.Y, grid.Width, grid.Height);
                g.DrawLine(gridPen, grid.X, artStage.Y, grid.Right, artStage.Y);
                g.DrawLine(gridPen, grid.X, artStage.Bottom, grid.Right, artStage.Bottom);
                g.DrawLine(gridPen, grid.X + colW * 2f, grid.Y, grid.X + colW * 2f, artStage.Y);
                g.DrawLine(gridPen, grid.X + colW * 1.45f, artStage.Y, grid.X + colW * 1.45f, artStage.Bottom);

                // Row 3: Commanding Stacked Title & Tagline
                RectangleF lowBox = new RectangleF(grid.X + 8f, artStage.Bottom + 6f, Math.Max(20f, grid.Width - 16f), Math.Max(22f, grid.Bottom - artStage.Bottom - 10f));
                float titleH = lowBox.Height * 0.58f;
                float idealTitlePx = Math.Max((float)(5.2 * pxPerMm), ClampF(unit * 0.120f * plan.TitleScaleMultiplier, 15f, 40f));
                string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
                float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, lowBox.Width, titleH, idealTitlePx, 11f, true);
                using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    DrawTrackedStringExact(g, prodName, tf, brInk, new RectangleF(lowBox.X, lowBox.Y, lowBox.Width, titleH),
                        0.4f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);

                if (!string.IsNullOrWhiteSpace(tagline))
                {
                    float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, lowBox.Width, lowBox.Height * 0.36f,
                        ClampF(unit * 0.040f, Math.Max(8.2f, (float)(1.65 * pxPerMm)), 13f), 7.5f, true);
                    using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                        DrawTrackedStringExact(g, tagline, sf, sb, new RectangleF(lowBox.X, lowBox.Y + titleH + 2f, lowBox.Width, lowBox.Height - titleH - 2f),
                            0.3f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }
            }
        }

        // ---------- Topology 12b: WindowCutoutTheater (模切拱窗景深剧场) ----------

        private static void PaintHeroWindowCutoutTheater(
            Graphics g, RectangleF panel, PackagingBrief brief, ProductCategoryPreset cat,
            ResolvedDesignSystem sys, DesignLogicPlan plan, Image productImg, Image logoImg,
            RenderTelemetry telemetry, string zoneKey)
        {
            double pxPerMm = GetPxPerMm(telemetry);
            float unit = Math.Min(panel.Width, panel.Height);
            string brand = ResolveBrand(brief, cat, sys);
            string prodName = ResolveProductName(brief, cat, sys);
            string tagline = ResolveTagline(brief, cat, sys);

            float padX = Math.Max(panel.Width * 0.075f, (float)(3.4 * pxPerMm));
            float padY = Math.Max(panel.Height * 0.056f, (float)(3.2 * pxPerMm));
            RectangleF inner = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(20f, panel.Width - padX * 2f), Math.Max(20f, panel.Height - padY * 2f));

            // Top brand crest
            float hdrH = Math.Max(16f, inner.Height * 0.105f);
            DrawHeaderBrandMark(g, new RectangleF(inner.X, inner.Y, inner.Width, hdrH),
                brand, logoImg, sys.InkPrimary, sys.Accent, sys, true, telemetry, zoneKey);

            // Arch Die-Cut Theater Window Frame (pure flat print linework, zero faux-3D inner shadow)
            float winW = inner.Width * 0.82f;
            float winH = inner.Height * 0.56f;
            RectangleF winRect = new RectangleF(inner.X + (inner.Width - winW) * 0.5f, inner.Y + hdrH + 8f, winW, winH);
            using (GraphicsPath winPath = CreateArchPath(winRect))
            {
                Color stageFill = sys.IsDarkGround
                    ? Color.FromArgb(255, 244, 238, 226)                                       // plugin-lint: allow-canvas-color
                    : BlendColor(sys.Ground, sys.Secondary, 0.14f);
                using (SolidBrush sBr = new SolidBrush(stageFill))
                    g.FillPath(sBr, winPath);

                GraphicsState wst = g.Save();
                g.SetClip(winPath, CombineMode.Intersect);
                RectangleF innerArt = new RectangleF(winRect.X + winW * 0.08f, winRect.Y + winH * 0.10f, winW * 0.84f, winH * 0.82f);
                if (productImg != null)
                    PackagingArtworkRenderer.DrawHeroRealPhotoStageInternal(g, innerArt, productImg, sys, false);
                else
                    PackagingMotifArt.DrawWoodcutCamelliaArtwork(g, innerArt, sys);
                g.Restore(wst);

                using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(winRect, sys.Accent, 42f))
                using (Pen rimPen = new Pen(foilBr, Math.Max(1.8f, unit * 0.0085f)))
                    g.DrawPath(rimPen, winPath);

                float innerIns = Math.Max(3.0f, unit * 0.014f);
                RectangleF winInR = new RectangleF(winRect.X + innerIns, winRect.Y + innerIns, Math.Max(8f, winRect.Width - innerIns * 2f), Math.Max(8f, winRect.Height - innerIns * 2f));
                using (GraphicsPath winInPath = CreateArchPath(winInR))
                using (Pen inRim = new Pen(Color.FromArgb(130, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, unit * 0.0038f))) // plugin-lint: allow-canvas-color
                    g.DrawPath(inRim, winInPath);
            }

            // Bottom Ribbon Title & Subtitle
            float botTop = winRect.Bottom + Math.Max(8f, inner.Height * 0.028f);
            float botH = Math.Max(24f, inner.Bottom - botTop);
            float titleH = botH * 0.56f;
            float idealTitlePx = Math.Max((float)(5.2 * pxPerMm), ClampF(unit * 0.112f * plan.TitleScaleMultiplier, 15f, 38f));
            string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
            float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, inner.Width, titleH, idealTitlePx, 10.5f, true);
            using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(inner.X, botTop, inner.Width, titleH),
                    0.8f, StringAlignment.Center, StringAlignment.Center, telemetry, "title", zoneKey);

            if (!string.IsNullOrWhiteSpace(tagline))
            {
                float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, inner.Width, botH * 0.36f,
                    ClampF(unit * 0.040f, Math.Max(8.2f, (float)(1.65 * pxPerMm)), 13.0f), 7.6f, true);
                using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(sys.InkMuted))
                    DrawTrackedStringExact(g, tagline, sf, sb, new RectangleF(inner.X, botTop + titleH + 2f, inner.Width, botH - titleH - 2f),
                        0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);
            }
        }

        // ==================== 5. Anti-Desert Secondary Panels (Top Lid / N15 Mailer / N13 Sub-Boxes) ====================

        /// <summary>扁平盒超大顶盖晋升共主展面绘制（彻底根治 06_I01_audio 死白大顶盖！）。</summary>
        public static void PaintPromotedCoHeroTopLid(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            Image logoImg,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || panel.Width < 24f || panel.Height < 24f)
                return;

            RectangleF prevBounds = _activePanelBounds;
            _activePanelBounds = panel;
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(panel, CombineMode.Intersect);
                double pxPerMm = GetPxPerMm(telemetry);
                float unit = Math.Min(panel.Width, panel.Height);
                string brand = ResolveBrand(brief, cat, sys);
                string prodName = ResolveProductName(brief, cat, sys);
                string tagline = ResolveTagline(brief, cat, sys);
                string model = ResolveModel(brief, cat, sys);

                // 1. Full styled substrate + demand-driven texture continuity
                PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

                // Honor clean non-cookie-cutter layout directions on promoted flat-box top lids too!
                string lidDir = plan != null ? PackagingDesignDirector.NormalizeLayoutDirection(plan.ResolvedLayoutDirection) : "auto";
                if (lidDir == "minimal_frameless")
                {
                    PaintHeroMinimalFrameless(g, panel, brief, cat, sys, plan, null, logoImg, telemetry, zoneKey);
                    return;
                }
                if (lidDir == "editorial_type")
                {
                    PaintHeroEditorialTypeDirection(g, panel, brief, cat, sys, plan, null, logoImg, telemetry, zoneKey);
                    return;
                }
                if (lidDir == "oriental_open")
                {
                    PaintHeroOrientalOpenDirection(g, panel, brief, cat, sys, plan, null, logoImg, telemetry, zoneKey);
                    return;
                }
                if (lidDir == "tech_poster")
                {
                    PaintHeroTechPoster(g, panel, brief, cat, sys, plan, null, logoImg, telemetry, zoneKey);
                    return;
                }
                if (lidDir == "color_block_360")
                {
                    PaintHeroColorBlock360Direction(g, panel, brief, cat, sys, plan, null, logoImg, telemetry, zoneKey);
                    return;
                }

                string indId = (plan != null && !string.IsNullOrWhiteSpace(plan.IndustryId))
                    ? plan.IndustryId.Trim().ToUpperInvariant()
                    : "";
                bool isClinicalApothecary = (plan != null && plan.Topology == LayoutTopologyKind.ApothecaryLabelGrid)
                    || indId == "I05" || indId == "I06" || indId == "I08" || indId == "I17";
                bool isEsports = plan != null && plan.Topology == LayoutTopologyKind.CyberTechBlueprint;
                bool isAudioLid = !isClinicalApothecary && !isEsports && (
                    (plan != null && plan.EnableAcousticOrTelemetryHud)
                    || indId == "I01" || indId == "I24"
                    || ContainsAny(BuildCombinedBriefText(brief), "耳机", "降噪", "声学", "音箱", "earbud", "headphone", "audio", "hi-res"));

                // Specialized Clinical Apothecary Top Lid (ZERO acoustic waveforms, ZERO Hz, ZERO ANC!)
                if (isClinicalApothecary)
                {
                    Color clinicalBlue = ResolveClinicalAccent(sys);
                    Color clinicalInk = Color.FromArgb(255, 16, 24, 38);     // plugin-lint: allow-canvas-color
                    Color clinicalWhite = Color.FromArgb(255, 250, 252, 255); // plugin-lint: allow-canvas-color
                    float padX0 = Math.Max(panel.Width * 0.085f, (float)(3.2 * pxPerMm));
                    float padY0 = Math.Max(panel.Height * 0.085f, (float)(3.0 * pxPerMm));
                    float innerW0 = Math.Max(20f, panel.Width - padX0 * 2f);

                    // Top solid clinical cobalt header strip (28% height)
                    float topBandH = Math.Max(18f, panel.Height * 0.28f);
                    using (SolidBrush cb = new SolidBrush(clinicalBlue))
                    using (SolidBrush wb = new SolidBrush(clinicalWhite))
                    using (SolidBrush inkBr = new SolidBrush(clinicalInk))
                    using (SolidBrush mutBr = new SolidBrush(Color.FromArgb(255, 74, 88, 108))) // plugin-lint: allow-canvas-color
                    using (Pen framePen = new Pen(clinicalBlue, 1.0f))
                    {
                        g.FillRectangle(cb, panel.X, panel.Y, panel.Width, topBandH);
                        string hdrLeft = brand.ToUpperInvariant();
                        float bPx = FitFontSize(g, hdrLeft, sys.LatinDisplayFamily, FontStyle.Bold, innerW0 * 0.66f, topBandH * 0.62f,
                            ClampF(topBandH * 0.46f, 9.0f, 18.0f), 7.8f, true);
                        using (Font bf = new Font(sys.LatinDisplayFamily, bPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            DrawTrackedStringExact(g, hdrLeft, bf, wb,
                                new RectangleF(panel.X + padX0, panel.Y, innerW0 * 0.68f, topBandH),
                                Math.Max(1.0f, bPx * 0.14f), StringAlignment.Near, StringAlignment.Center, telemetry, "brand", zoneKey);

                        string rxBadge = string.IsNullOrWhiteSpace(model) ? "RX·LAB" : model.ToUpperInvariant();
                        float rPx = FitFontSize(g, rxBadge, sys.MonoFamily, FontStyle.Bold, innerW0 * 0.34f, topBandH * 0.54f,
                            ClampF(topBandH * 0.34f, 7.6f, 12.0f), 7.0f, true);
                        using (Font rf = new Font(sys.MonoFamily, rPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            DrawTrackedStringExact(g, rxBadge, rf, wb,
                                new RectangleF(panel.X + padX0 + innerW0 * 0.64f, panel.Y, innerW0 * 0.36f, topBandH),
                                0.5f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);

                        // Lower Clinical Active Emblem & Concentration Bar Box
                        RectangleF bodyBox = new RectangleF(panel.X + padX0, panel.Y + topBandH + Math.Max(5f, padY0 * 0.5f),
                            innerW0, Math.Max(22f, panel.Bottom - (panel.Y + topBandH + Math.Max(5f, padY0 * 0.5f)) - padY0));
                        g.DrawRectangle(framePen, bodyBox.X, bodyBox.Y, bodyBox.Width, bodyBox.Height);

                        string cKpi = ResolveClinicalKpi(brief, plan);
                        string cLbl = (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel))
                            ? plan.PrimaryKpiLabel
                            : "CLINICAL BARRIER FORMULA";
                        RectangleF kArea = new RectangleF(bodyBox.X + 7f, bodyBox.Y + 4f, bodyBox.Width - 14f, bodyBox.Height * 0.68f);
                        DrawHeroKpiAnchorBlock(g, kArea, cKpi, cLbl, sys, clinicalBlue, true, telemetry, zoneKey);

                        // Clean bottom concentration progress bar + batch label
                        float barY = bodyBox.Bottom - Math.Max(12f, bodyBox.Height * 0.22f);
                        float barH = Math.Max(3.5f, bodyBox.Height * 0.065f);
                        using (SolidBrush trackBr = new SolidBrush(Color.FromArgb(36, clinicalBlue.R, clinicalBlue.G, clinicalBlue.B))) // plugin-lint: allow-canvas-color
                        {
                            g.FillRectangle(trackBr, bodyBox.X + 8f, barY, bodyBox.Width - 16f, barH);
                            g.FillRectangle(cb, bodyBox.X + 8f, barY, (bodyBox.Width - 16f) * 0.78f, barH);
                        }
                        string footTxt = "DERM TESTED  ·  pH 5.5";
                        float fPx = FitFontSize(g, footTxt, sys.MonoFamily, FontStyle.Bold, bodyBox.Width - 14f, Math.Max(8f, bodyBox.Bottom - barY - barH - 1f),
                            ClampF(bodyBox.Height * 0.13f, 7.2f, 10.0f), 6.6f, true);
                        using (Font ff = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            DrawTrackedStringExact(g, footTxt, ff, mutBr,
                                new RectangleF(bodyBox.X + 6f, barY + barH + 1f, bodyBox.Width - 12f, Math.Max(8f, bodyBox.Bottom - barY - barH - 1f)),
                                0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                    }
                    return;
                }

                // 2. Architectural Two-Tone Swiss Split: Upper 58% Crisp Silver/Ground + Lower 42% Deep Graphite Stage!
                float splitY = panel.Y + panel.Height * 0.56f;
                RectangleF upperZone = new RectangleF(panel.X, panel.Y, panel.Width, splitY - panel.Y);
                RectangleF lowerZone = new RectangleF(panel.X, splitY, panel.Width, panel.Bottom - splitY);

                Color darkStage = sys.IsDarkGround
                    ? PackagingDesignSystems.AdjustBrightness(sys.Ground, 1.32f)
                    : Color.FromArgb(255, 20, 24, 34); // plugin-lint: allow-canvas-color
                Color darkInk = Color.FromArgb(255, 245, 248, 252); // plugin-lint: allow-canvas-color
                Color accCol = sys.Accent;
                if (PackagingDesignSystems.ComputeLuminance(accCol) < 0.28)
                    accCol = Color.FromArgb(255, 56, 168, 255); // plugin-lint: allow-canvas-color

                using (SolidBrush dBr = new SolidBrush(darkStage))
                using (SolidBrush accBr = new SolidBrush(accCol))
                {
                    g.FillRectangle(dBr, lowerZone);
                    g.FillRectangle(accBr, panel.X, splitY - 1.5f, panel.Width, 3.0f);
                }

                // Oversized subtle architectural ghost glyph across upper zone
                DrawOversizedBleedGlyph(g, upperZone, ExtractShortToken(prodName, "PRO"),
                    sys.LatinDisplayFamily, Color.FromArgb(16, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), false, 0.85f); // plugin-lint: allow-canvas-color

                float padX = Math.Max(panel.Width * 0.075f, (float)(3.5 * pxPerMm));
                float padY = Math.Max(panel.Height * 0.065f, (float)(3.2 * pxPerMm));
                float innerW = Math.Max(24f, panel.Width - padX * 2f);

                // Top Row: Brand left + Model/Series badge right
                float hdrH = Math.Max(16f, upperZone.Height * 0.22f);
                DrawHeaderBrandMark(g, new RectangleF(panel.X + padX, panel.Y + padY, innerW * 0.65f, hdrH),
                    brand, logoImg, sys.InkPrimary, accCol, sys, false, telemetry, zoneKey);

                string modelBadge = string.IsNullOrWhiteSpace(model) ? "FLAGSHIP" : model.ToUpperInvariant();
                using (Font mf = new Font(sys.MonoFamily, ClampF(hdrH * 0.44f, 8.2f, 12.5f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(sys.InkMuted))
                    DrawTrackedStringExact(g, modelBadge, mf, mb,
                        new RectangleF(panel.X + padX + innerW * 0.60f, panel.Y + padY, innerW * 0.40f, hdrH),
                        0.8f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);

                // Upper Center: Giant Commanding Product Title (AURA PRO) + Tagline
                float titleTop = panel.Y + padY + hdrH + upperZone.Height * 0.10f;
                float titleH = Math.Max(22f, upperZone.Bottom - titleTop - upperZone.Height * 0.24f);
                float minTitlePx = (float)(6.2 * pxPerMm);
                float idealTitlePx = Math.Max(minTitlePx, ClampF(unit * 0.145f * (plan != null ? plan.TitleScaleMultiplier : 1.0f), 18f, 52f));
                string titleFam = sys.GetTitleFontFamily(prodName, idealTitlePx);
                float tPx = FitFontSize(g, prodName, titleFam, FontStyle.Bold, innerW, titleH, idealTitlePx, 12f, true);
                using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(sys.InkPrimary))
                    DrawTrackedStringExact(g, prodName, tf, tb, new RectangleF(panel.X + padX, titleTop, innerW, titleH),
                        1.2f, StringAlignment.Near, StringAlignment.Center, telemetry, "title", zoneKey);

                if (!string.IsNullOrWhiteSpace(tagline))
                {
                    float subY = titleTop + titleH + 2f;
                    float subH = Math.Max(12f, upperZone.Bottom - subY - 6f);
                    float sPx = FitFontSize(g, tagline, sys.UiFamily, FontStyle.Regular, innerW, subH,
                        ClampF(unit * 0.044f, Math.Max(8.5f, (float)(1.8 * pxPerMm)), 13.5f), 7.8f, true);
                    using (Font sf = new Font(sys.UiFamily, sPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(sys.InkSecondary))
                        DrawTrackedStringExact(g, tagline, sf, sb, new RectangleF(panel.X + padX, subY, innerW, subH),
                            0.5f, StringAlignment.Near, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }

                // Lower Graphite Stage: Audio gets Acoustic Spectrum; Esports gets Telemetry HUD; all others get Editorial KPI & Spec Banner!
                RectangleF lowInner = new RectangleF(panel.X + padX, lowerZone.Y + Math.Max(8f, lowerZone.Height * 0.12f), innerW, Math.Max(24f, lowerZone.Height - Math.Max(16f, lowerZone.Height * 0.24f)));
                ResolvedDesignSystem darkSub = new ResolvedDesignSystem();
                darkSub.IsDarkGround = true;
                darkSub.Ground = darkStage;
                darkSub.Accent = accCol;
                darkSub.InkPrimary = darkInk;
                darkSub.InkSecondary = Color.FromArgb(255, 198, 208, 224); // plugin-lint: allow-canvas-color
                darkSub.DisplayFamily = sys.DisplayFamily;
                darkSub.LatinDisplayFamily = sys.LatinDisplayFamily;
                darkSub.UiFamily = sys.UiFamily;
                darkSub.MonoFamily = sys.MonoFamily;

                string kpiVal = (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                    ? plan.PrimaryKpiValue
                    : ExtractFirstNumericKpi(BuildCombinedBriefText(brief), isAudioLid ? "48 dB" : "EDITION");
                string kpiLbl = (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel))
                    ? plan.PrimaryKpiLabel
                    : (isAudioLid ? "HYBRID ANC · HI-RES" : (string.IsNullOrWhiteSpace(model) ? "SIGNATURE EDITION" : model.ToUpperInvariant()));

                if (isEsports)
                {
                    RectangleF kpiBox = new RectangleF(lowInner.X, lowInner.Y, lowInner.Width * 0.42f, lowInner.Height);
                    DrawHeroKpiAnchorBlock(g, kpiBox, kpiVal, kpiLbl, darkSub, accCol, false, telemetry, zoneKey);
                    RectangleF hudBox = new RectangleF(kpiBox.Right + 8f, lowInner.Y, Math.Max(24f, lowInner.Right - kpiBox.Right - 8f), lowInner.Height);
                    DrawEsportsTelemetryHud(g, hudBox, brief, darkSub, plan, telemetry, zoneKey);
                }
                else if (isAudioLid)
                {
                    RectangleF kpiBox = new RectangleF(lowInner.X, lowInner.Y, lowInner.Width * 0.42f, lowInner.Height);
                    DrawHeroKpiAnchorBlock(g, kpiBox, kpiVal, kpiLbl, darkSub, accCol, false, telemetry, zoneKey);
                    RectangleF waveBox = new RectangleF(kpiBox.Right + 8f, lowInner.Y, Math.Max(24f, lowInner.Right - kpiBox.Right - 8f), lowInner.Height);
                    DrawAcousticSpectrumStage(g, waveBox, brief, darkSub, plan, telemetry, zoneKey);
                }
                else
                {
                    // Universal non-audio / non-esports co-hero lower band: Centered KPI Anchor + Architectural Hairline Frame
                    using (Pen framePen = new Pen(Color.FromArgb(145, accCol.R, accCol.G, accCol.B), 1.0f)) // plugin-lint: allow-canvas-color
                        g.DrawRectangle(framePen, lowInner.X, lowInner.Y, lowInner.Width, lowInner.Height);
                    RectangleF innerBanner = new RectangleF(lowInner.X + 8f, lowInner.Y + 4f, Math.Max(20f, lowInner.Width - 16f), Math.Max(16f, lowInner.Height - 8f));
                    DrawHeroKpiAnchorBlock(g, innerBanner, kpiVal, kpiLbl, darkSub, accCol, true, telemetry, zoneKey);
                }
            }
            finally
            {
                g.Restore(st);
                _activePanelBounds = prevBounds;
            }
        }

        /// <summary>N15 飞机盒巨幅底面/内展面叙事大海报 + 核心卖点大卡 + 规格合规总表（彻底根治 08_I16 荒漠！）。</summary>
        public static void PaintMailerBottomStoryPoster(
            Graphics g,
            RectangleF panel,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || panel.Width < 36f || panel.Height < 36f)
                return;

            RectangleF prevBounds = _activePanelBounds;
            _activePanelBounds = panel;
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(panel, CombineMode.Intersect);
                double pxPerMm = GetPxPerMm(telemetry);
                float unit = Math.Min(panel.Width, panel.Height);
                string brand = ResolveBrand(brief, cat, sys);
                string prodName = ResolveProductName(brief, cat, sys);
                string tagline = ResolveTagline(brief, cat, sys);
                string model = ResolveModel(brief, cat, sys);

                // 1. Full rich brand ground + pattern border
                PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

                // 2. Inset Editorial Heritage Story Broadsheet Plaque (88%W x 86%H)
                float padX = Math.Max(panel.Width * 0.055f, (float)(4.0 * pxPerMm));
                float padY = Math.Max(panel.Height * 0.062f, (float)(3.8 * pxPerMm));
                RectangleF sheet = new RectangleF(panel.X + padX, panel.Y + padY, Math.Max(30f, panel.Width - padX * 2f), Math.Max(30f, panel.Height - padY * 2f));

                Color paperBg = Color.FromArgb(255, 246, 241, 229); // plugin-lint: allow-canvas-color
                Color inkDark = Color.FromArgb(255, 28, 44, 34);    // plugin-lint: allow-canvas-color
                Color inkMuted = Color.FromArgb(255, 90, 96, 84);   // plugin-lint: allow-canvas-color
                Color accentCol = PackagingDesignSystems.ComputeLuminance(sys.Accent) < 0.65
                    ? sys.Accent
                    : Color.FromArgb(255, 168, 126, 48);            // plugin-lint: allow-canvas-color
                DrawLuxuryPlaqueFrame(g, sheet, paperBg, accentCol, sys.IsDarkGround, true);

                float inPad = ClampF(unit * 0.052f, 10f, 24f);
                RectangleF safe = new RectangleF(sheet.X + inPad, sheet.Y + inPad, Math.Max(24f, sheet.Width - inPad * 2f), Math.Max(24f, sheet.Height - inPad * 2f));

                // Band A (18%): Brand Provenance Story Masthead
                float mastH = safe.Height * 0.18f;
                string storyHead = brand.ToUpperInvariant() + "   ·   " + prodName;
                float headPx = FitFontSize(g, storyHead, sys.GetTitleFontFamily(storyHead, 20f), FontStyle.Bold, safe.Width * 0.92f, mastH * 0.56f,
                    ClampF(unit * 0.068f, Math.Max(11f, (float)(3.0 * pxPerMm)), 24.0f), 9.0f, true);
                using (Font hf = new Font(sys.GetTitleFontFamily(storyHead, headPx), headPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush hb = new SolidBrush(inkDark))
                    DrawTrackedStringExact(g, storyHead, hf, hb, new RectangleF(safe.X, safe.Y, safe.Width, mastH * 0.58f),
                        1.0f, StringAlignment.Center, StringAlignment.Center, telemetry, "brand", zoneKey);

                string storyLine = !string.IsNullOrWhiteSpace(tagline)
                    ? tagline
                    : "源自自然本味 · 匠心甄选每一道风物工艺";
                float subPx = FitFontSize(g, storyLine, sys.UiFamily, FontStyle.Regular, safe.Width * 0.90f, mastH * 0.36f,
                    ClampF(unit * 0.036f, Math.Max(8.2f, (float)(1.7 * pxPerMm)), 13.0f), 7.6f, true);
                using (Font sf = new Font(sys.UiFamily, subPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush sb = new SolidBrush(inkMuted))
                    DrawTrackedStringExact(g, storyLine, sf, sb, new RectangleF(safe.X, safe.Y + mastH * 0.58f, safe.Width, mastH * 0.38f),
                        0.4f, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);

                float div1Y = safe.Y + mastH + 3f;
                PackagingDesignSystems.DrawFoilDivider(g, safe.X + safe.Width * 0.10f, safe.Right - safe.Width * 0.10f, div1Y, accentCol);

                // Band B (32%): 3-Column Feature Highlight Pillars (e.g. 百年高山 | 60°C 冷压 | 83.2% 油酸)
                float cardsTop = div1Y + 8f;
                float cardsH = safe.Height * 0.30f;
                List<KeyValuePair<string, string>> pillars = ExtractThreeFeaturePillars(brief, plan);
                int colCount = Math.Min(3, pillars.Count);
                float gap = 10f;
                float colW = (safe.Width - gap * (colCount - 1)) / Math.Max(1, colCount);

                using (SolidBrush cardFill = new SolidBrush(Color.FromArgb(16, inkDark.R, inkDark.G, inkDark.B))) // plugin-lint: allow-canvas-color
                using (Pen cardPen = new Pen(Color.FromArgb(88, accentCol.R, accentCol.G, accentCol.B), 0.95f))    // plugin-lint: allow-canvas-color
                using (SolidBrush accBr = new SolidBrush(accentCol))
                using (SolidBrush inkBr = new SolidBrush(inkDark))
                using (SolidBrush mutBr = new SolidBrush(inkMuted))
                {
                    for (int i = 0; i < colCount; i++)
                    {
                        RectangleF cr = new RectangleF(safe.X + i * (colW + gap), cardsTop, colW, cardsH);
                        g.FillRectangle(cardFill, cr);
                        g.DrawRectangle(cardPen, cr.X, cr.Y, cr.Width, cr.Height);
                        g.FillRectangle(accBr, cr.X, cr.Y, cr.Width, 2.5f);

                        string idxStr = "0" + (i + 1).ToString(CultureInfo.InvariantCulture);
                        float iPx = ClampF(cardsH * 0.16f, 7.8f, 10.5f);
                        using (Font idxf = new Font(sys.MonoFamily, iPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            DrawTrackedStringExact(g, idxStr, idxf, accBr, new RectangleF(cr.X + 6f, cr.Y + 4f, cr.Width - 12f, cardsH * 0.22f),
                                0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);

                        float vPx = FitFontSize(g, pillars[i].Key, sys.DisplayFamily, FontStyle.Bold, cr.Width - 12f, cardsH * 0.44f,
                            ClampF(cardsH * 0.38f, Math.Max(12f, (float)(2.8 * pxPerMm)), 26.0f), 9.0f, true);
                        using (Font vf = new Font(sys.DisplayFamily, vPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            DrawTrackedStringExact(g, pillars[i].Key, vf, inkBr, new RectangleF(cr.X + 6f, cr.Y + cardsH * 0.26f, cr.Width - 12f, cardsH * 0.40f),
                                0.3f, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);

                        float lPx = FitFontSize(g, pillars[i].Value, sys.UiFamily, FontStyle.Regular, cr.Width - 12f, cardsH * 0.28f,
                            ClampF(cardsH * 0.18f, Math.Max(7.8f, (float)(1.6 * pxPerMm)), 11.5f), 7.2f, true);
                        using (Font lf = new Font(sys.UiFamily, lPx, FontStyle.Regular, GraphicsUnit.Pixel))
                            DrawTrackedStringExact(g, pillars[i].Value, lf, mutBr, new RectangleF(cr.X + 6f, cr.Y + cardsH * 0.68f, cr.Width - 12f, cardsH * 0.26f),
                                0.2f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                    }
                }

                // Band C (26%): Full 2-Column Product Specifications Table
                float specTop = cardsTop + cardsH + 8f;
                float footReserve = sys.EnableComplianceSpec ? Math.Max(34f, safe.Height * 0.20f) : 4f;
                float specH = Math.Max(32f, safe.Bottom - footReserve - specTop - 6f);
                List<KeyValuePair<string, string>> specRows = ExtractCompactSpecRows(brief, 6, false);

                using (Pen hair = new Pen(Color.FromArgb(65, inkDark.R, inkDark.G, inkDark.B), 0.75f)) // plugin-lint: allow-canvas-color
                using (SolidBrush inkBr = new SolidBrush(inkDark))
                using (SolidBrush mutBr = new SolidBrush(inkMuted))
                {
                    int cols = specRows.Count >= 4 ? 2 : 1;
                    int rows = (specRows.Count + cols - 1) / cols;
                    float rowH = specH / Math.Max(1, rows);
                    float sColW = cols == 2 ? ((safe.Width - 14f) * 0.5f) : safe.Width;
                    float spPx = ClampF(rowH * 0.44f, Math.Max(8.0f, (float)(1.65 * pxPerMm)), 12.0f);

                    using (Font kf = new Font(sys.UiFamily, spPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (Font vf = new Font(sys.UiFamily, spPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (StringFormat lsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Near, StringAlignment.Center, true))
                    using (StringFormat rsf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Far, StringAlignment.Center, true))
                    {
                        g.DrawLine(hair, safe.X, specTop, safe.Right, specTop);
                        for (int r = 0; r < rows; r++)
                        {
                            float ry = specTop + r * rowH;
                            if (r > 0) g.DrawLine(hair, safe.X, ry, safe.Right, ry);
                            for (int c = 0; c < cols; c++)
                            {
                                int idx = r * cols + c;
                                if (idx >= specRows.Count) break;
                                float cx = safe.X + c * (sColW + 14f);
                                g.DrawString(specRows[idx].Key, kf, mutBr, new RectangleF(cx, ry, sColW * 0.42f, rowH), lsf);
                                g.DrawString(specRows[idx].Value, vf, inkBr, new RectangleF(cx + sColW * 0.40f, ry, sColW * 0.60f, rowH), rsf);
                            }
                        }
                        g.DrawLine(hair, safe.X, specTop + rows * rowH, safe.Right, specTop + rows * rowH);
                    }
                }

                // Band D (20%): Compliance Icons + Authentic ISO EAN-13 Barcode
                if (sys.EnableComplianceSpec)
                {
                    RectangleF footRect = new RectangleF(safe.X, safe.Bottom - footReserve, safe.Width, footReserve);
                    List<string> certIds = (brief != null && brief.IncludeComplianceIcons)
                        ? PackagingCertIcons.NormalizeIds(brief.GetEffectiveCertificationIds())
                        : new List<string>();
                    if (certIds.Count > 0)
                    {
                        float iconSide = ClampF(footRect.Height * 0.62f, 14f, 34f);
                        float iGap = iconSide * 0.28f;
                        float ix = footRect.X;
                        float iy = footRect.Y + (footRect.Height - iconSide) * 0.55f;
                        for (int i = 0; i < certIds.Count && ix + iconSide < footRect.X + footRect.Width * 0.56f; i++)
                        {
                            PackagingCertIcons.DrawIconGdi(g, certIds[i], new RectangleF(ix, iy, iconSide, iconSide), inkDark);
                            ix += iconSide + iGap;
                        }
                    }

                    float bcH = Math.Min(footRect.Height * 0.88f, 52f);
                    float bcW = Math.Min(footRect.Width * 0.34f, bcH * 2.05f);
                    RectangleF bcRect = new RectangleF(footRect.Right - bcW, footRect.Bottom - bcH, bcW, bcH);
                    PackagingArtworkRenderer.DrawAuthenticEan13BarcodeInternal(g, bcRect, brief, sys);
                }
            }
            finally
            {
                g.Restore(st);
                _activePanelBounds = prevBounds;
            }
        }

        /// <summary>N15 飞机盒前翻盖开箱标语与后侧壁品牌横幅。</summary>
        public static void PaintMailerWallOrFlap(
            Graphics g,
            RectangleF panel,
            bool isFrontUnboxingFlap,
            PackagingBrief brief,
            ProductCategoryPreset cat,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || panel.Width < 18f || panel.Height < 12f)
                return;

            RectangleF prevBounds = _activePanelBounds;
            _activePanelBounds = panel;
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(panel, CombineMode.Intersect);
                double pxPerMm = GetPxPerMm(telemetry);
                PaintStyledSubstrate(g, panel, sys, plan, pxPerMm);

                float insetY = ClampF(panel.Height * 0.14f, 4f, 12f);
                float insetX = ClampF(panel.Width * 0.04f, 6f, 18f);
                RectangleF frameR = new RectangleF(panel.X + insetX, panel.Y + insetY, Math.Max(12f, panel.Width - insetX * 2f), Math.Max(8f, panel.Height - insetY * 2f));

                using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(frameR, sys.Accent, 20f))
                using (Pen borderPen = new Pen(foilBr, 1.2f))
                {
                    g.DrawLine(borderPen, frameR.Left, frameR.Top, frameR.Right, frameR.Top);
                    g.DrawLine(borderPen, frameR.Left, frameR.Bottom, frameR.Right, frameR.Bottom);
                }

                string brand = ResolveBrand(brief, cat, sys).ToUpperInvariant();
                string prodName = ResolveProductName(brief, cat, sys);
                string headline;
                if (isFrontUnboxingFlap)
                {
                    headline = (plan != null && !string.IsNullOrWhiteSpace(plan.MailerUnboxingHeadline))
                        ? plan.MailerUnboxingHeadline
                        : ("启封即见匠心   ·   " + prodName);
                }
                else
                {
                    headline = brand + "   ·   " + prodName;
                }

                Color ink = sys.IsDarkGround ? Color.FromArgb(255, 246, 240, 224) : sys.InkPrimary; // plugin-lint: allow-canvas-color
                string fam = sys.GetTitleFontFamily(headline, 18f);
                float fPx = FitFontSize(g, headline, fam, FontStyle.Bold, frameR.Width * 0.88f, frameR.Height * 0.66f,
                    ClampF(frameR.Height * 0.44f, Math.Max(10f, (float)(2.4 * pxPerMm)), 24.0f), 8.5f, true);
                using (Font f = new Font(fam, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush br = new SolidBrush(ink))
                {
                    DrawTrackedStringExact(g, headline, f, br, frameR,
                        isFrontUnboxingFlap ? 1.2f : Math.Max(1.6f, fPx * 0.16f),
                        StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);
                }
            }
            finally
            {
                g.Restore(st);
                _activePanelBounds = prevBounds;
            }
        }

        /// <summary>N13 多子盒「一味一色」增强绘制（独立风味色码框 + 彩带侧壁 + 递进徽章）。</summary>
        public static void PaintFlavorCodedSubBox(
            Graphics g,
            RectangleF panel,
            int subIndex1Based,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan,
            RenderTelemetry telemetry,
            string zoneKey)
        {
            if (g == null || sys == null || panel.Width < 16f || panel.Height < 16f)
                return;

            RectangleF prevBounds = _activePanelBounds;
            _activePanelBounds = panel;
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(panel, CombineMode.Intersect);
                double pxPerMm = GetPxPerMm(telemetry);
                float unit = Math.Min(panel.Width, panel.Height);

                SubBoxColorRecipe recipe = ResolveRecipeForSubIndex(plan, sys, subIndex1Based);
                SubBoxStoryItem story = ResolveSubBoxStory(sys, subIndex1Based);
                if (telemetry != null && telemetry.SubBoxRepresentativeColors != null)
                    telemetry.SubBoxRepresentativeColors.Add(recipe.FrameAccent);

                // 1. Pure flat flavor-tinted spot-color paper ground (zero diagonal shading)
                using (SolidBrush bg = new SolidBrush(recipe.PanelGround))
                    g.FillRectangle(bg, panel);

                // 2. Bold Flavor Color Outer Perimeter Ribbon + 5-Stop Metallic Champagne Gold Inner Frame
                float bandThick = ClampF(unit * 0.056f, 3.2f, 8.0f);
                using (Pen outerBand = new Pen(recipe.FrameAccent, bandThick))
                    g.DrawRectangle(outerBand, panel.X + bandThick * 0.5f, panel.Y + bandThick * 0.5f, panel.Width - bandThick, panel.Height - bandThick);

                float goldInset = bandThick + Math.Max(2.2f, unit * 0.022f);
                RectangleF goldFrame = new RectangleF(panel.X + goldInset, panel.Y + goldInset, Math.Max(8f, panel.Width - goldInset * 2f), Math.Max(8f, panel.Height - goldInset * 2f));
                using (LinearGradientBrush foilBr = CreateMetallicFoilBrush(goldFrame, sys.Accent, 40f))
                using (Pen goldPen = new Pen(foilBr, Math.Max(0.95f, unit * 0.008f)))
                    g.DrawRectangle(goldPen, goldFrame.X, goldFrame.Y, goldFrame.Width, goldFrame.Height);

                float safePad = goldInset + Math.Max(4f, unit * 0.045f);
                RectangleF safe = new RectangleF(panel.X + safePad, panel.Y + safePad, Math.Max(12f, panel.Width - safePad * 2f), Math.Max(12f, panel.Height - safePad * 2f));

                // 3. Top Colored Flavor Serial Ribbon ("01 · 壹")
                float topH = Math.Max(13f, safe.Height * 0.16f);
                string numHdr = story.NumberCode + " · " + story.ChineseNumeral;
                float tagW = Math.Min(safe.Width * 0.62f, Math.Max(34f, safe.Width * 0.48f));
                RectangleF tagR = new RectangleF(safe.X + (safe.Width - tagW) * 0.5f, safe.Y, tagW, topH);
                using (SolidBrush pillBr = new SolidBrush(recipe.FrameAccent))
                using (SolidBrush pillTxt = new SolidBrush(Color.FromArgb(255, 255, 252, 245))) // plugin-lint: allow-canvas-color
                using (Font nf = new Font(sys.MonoFamily, FitFontSize(g, numHdr, sys.MonoFamily, FontStyle.Bold, tagW - 6f, topH * 0.76f, ClampF(unit * 0.095f, 8.2f, 14f), 7.2f, true), FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.FillRectangle(pillBr, tagR);
                    DrawTrackedStringExact(g, numHdr, nf, pillTxt, tagR, 0.5f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                }

                // 4. Center Jewel-Toned Progressive Lunar Medallion using Flavor Recipe Palette!
                float medTop = tagR.Bottom + safe.Height * 0.03f;
                float medH = safe.Height * 0.50f;
                RectangleF medStage = new RectangleF(safe.X, medTop, safe.Width, medH);
                ResolvedDesignSystem subSys = new ResolvedDesignSystem();
                subSys.SystemId = sys.SystemId;
                subSys.HeroMotif = sys.HeroMotif;
                subSys.EnableGraphicsIcons = sys.EnableGraphicsIcons;
                subSys.Ground = recipe.PanelGround;
                subSys.Secondary = recipe.MedallionFill;
                subSys.Accent = sys.Accent;
                subSys.AccentHighlight = sys.AccentHighlight;
                subSys.InkPrimary = recipe.TitleInk;
                subSys.OnSecondary = Color.FromArgb(255, 250, 244, 232); // plugin-lint: allow-canvas-color
                subSys.CardSurface = recipe.PanelGround;
                subSys.MonoFamily = sys.MonoFamily;
                subSys.SerifFamily = sys.SerifFamily;

                SubBoxStoryItem flavorStory = new SubBoxStoryItem();
                flavorStory.Index = story.Index;
                flavorStory.NumberCode = story.NumberCode;
                flavorStory.ChineseNumeral = story.ChineseNumeral;
                flavorStory.Title = story.Title;
                flavorStory.Subtitle = story.Subtitle;
                flavorStory.MotifVariant = story.MotifVariant;
                flavorStory.InvertMedallion = true; // Rich jewel-toned flavor medallion on every sub-box!
                PackagingDesignSystems.DrawSubBoxEmblem(g, medStage, subSys, flavorStory);

                // 5. Bottom Flavor Name + Net Weight ("60 g · NO.01")
                float copyTop = medStage.Bottom + safe.Height * 0.035f;
                float copyH = Math.Max(16f, safe.Bottom - copyTop);
                float titleH = copyH * 0.58f;
                string titleTxt = !string.IsNullOrWhiteSpace(recipe.FlavorTag) && (string.IsNullOrWhiteSpace(story.Title) || story.Title.StartsWith("EDITION", StringComparison.OrdinalIgnoreCase))
                    ? recipe.FlavorTag
                    : PackagingDesignSystems.SanitizePackagingCopy(story.Title, sys.EnableTypography);
                string titleFam = sys.GetTitleFontFamily(titleTxt, 14f);
                float tPx = FitFontSize(g, titleTxt, titleFam, FontStyle.Bold, safe.Width * 0.96f, titleH,
                    ClampF(unit * 0.120f, Math.Max(9.5f, (float)(2.1 * pxPerMm)), 20.0f), 7.8f, true);
                using (Font tf = new Font(titleFam, tPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush tb = new SolidBrush(recipe.TitleInk))
                    DrawTrackedStringExact(g, titleTxt, tf, tb, new RectangleF(safe.X, copyTop, safe.Width, titleH),
                        0.4f, StringAlignment.Center, StringAlignment.Center, telemetry, "subtitle", zoneKey);

                string subTxt = PackagingDesignSystems.SanitizePackagingCopy(story.Subtitle, sys.EnableTypography);
                if (!string.IsNullOrWhiteSpace(subTxt))
                {
                    float subY = copyTop + titleH + 1f;
                    float subH = Math.Max(8f, safe.Bottom - subY);
                    float sPx = FitFontSize(g, subTxt, sys.MonoFamily, FontStyle.Bold, safe.Width * 0.94f, subH,
                        ClampF(unit * 0.062f, Math.Max(7.2f, (float)(1.45 * pxPerMm)), 10.5f), 6.8f, true);
                    using (Font sf = new Font(sys.MonoFamily, sPx, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush sb = new SolidBrush(recipe.FrameAccent))
                        DrawTrackedStringExact(g, subTxt, sf, sb, new RectangleF(safe.X, subY, safe.Width, subH),
                            0.3f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                }
            }
            finally
            {
                g.Restore(st);
                _activePanelBounds = prevBounds;
            }
        }

        /// <summary>N13 多子盒 24 片侧壁「一味一色」腰封彩带绘制。</summary>
        public static void PaintFlavorCodedSubBoxWall(
            Graphics g,
            RectangleF panel,
            DielinePanelZone zone,
            int subIndex1Based,
            ResolvedDesignSystem sys,
            DesignLogicPlan plan)
        {
            if (g == null || sys == null || panel.Width < 4f || panel.Height < 4f)
                return;

            GraphicsState st = g.Save();
            try
            {
                g.SetClip(panel, CombineMode.Intersect);
                SubBoxColorRecipe recipe = ResolveRecipeForSubIndex(plan, sys, subIndex1Based);

                // Tinted substrate fill
                using (SolidBrush bg = new SolidBrush(recipe.PanelGround))
                    g.FillRectangle(bg, panel);

                string key = (zone != null && zone.Key != null) ? zone.Key.ToLowerInvariant() : "";
                bool isHoriz = key.EndsWith("_top", StringComparison.Ordinal)
                    || key.EndsWith("_bottom", StringComparison.Ordinal)
                    || (panel.Width >= panel.Height);

                // Rich 44% Obi Waist-Band Sash in flavor's signature color + champagne-gold double pinstripe
                using (SolidBrush bandBr = new SolidBrush(recipe.WallBandColor))
                using (Pen goldLine = new Pen(sys.Accent, Math.Max(0.85f, Math.Min(panel.Width, panel.Height) * 0.03f)))
                {
                    if (isHoriz)
                    {
                        float bh = panel.Height * 0.46f;
                        float by = panel.Y + (panel.Height - bh) * 0.5f;
                        g.FillRectangle(bandBr, panel.X, by, panel.Width, bh);
                        g.DrawLine(goldLine, panel.X, by, panel.Right, by);
                        g.DrawLine(goldLine, panel.X, by + bh, panel.Right, by + bh);

                        if (panel.Width >= 26f && bh >= 9f)
                        {
                            string tag = "NO." + (subIndex1Based < 10 ? ("0" + subIndex1Based.ToString(CultureInfo.InvariantCulture)) : subIndex1Based.ToString(CultureInfo.InvariantCulture));
                            float fPx = ClampF(bh * 0.56f, 6.8f, 10.5f);
                            using (Font f = new Font(sys.MonoFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            using (SolidBrush fg = new SolidBrush(Color.FromArgb(255, 252, 247, 236))) // plugin-lint: allow-canvas-color
                            using (StringFormat csf = PackagingMotifArt.CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                                g.DrawString(tag, f, fg, new RectangleF(panel.X, by, panel.Width, bh), csf);
                        }
                    }
                    else
                    {
                        float bw = panel.Width * 0.46f;
                        float bx = panel.X + (panel.Width - bw) * 0.5f;
                        g.FillRectangle(bandBr, bx, panel.Y, bw, panel.Height);
                        g.DrawLine(goldLine, bx, panel.Y, bx, panel.Bottom);
                        g.DrawLine(goldLine, bx + bw, panel.Y, bx + bw, panel.Bottom);
                    }
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        // ==================== Internal Helpers ====================

        private static void DrawHeaderBrandMark(
            Graphics g, RectangleF box, string brand, Image logoImg,
            Color textCol, Color accentCol, ResolvedDesignSystem sys, bool centered,
            RenderTelemetry telemetry, string zoneKey)
        {
            if (logoImg != null)
            {
                RectangleF fit = ComputeAspectFitRect(logoImg.Width, logoImg.Height, box, centered);
                g.DrawImage(logoImg, fit);
                return;
            }
            if (string.IsNullOrWhiteSpace(brand))
                return;

            string txt = sys.EnableTypography ? brand.Trim().ToUpperInvariant() : brand.Trim();
            string fam = sys.GetTitleFontFamily(txt, 14f);
            double pxPerMm = GetPxPerMm(telemetry);
            float fPx = FitFontSize(g, txt, fam, FontStyle.Bold, box.Width * (centered ? 0.72f : 0.94f), box.Height * 0.85f,
                ClampF(box.Height * 0.58f, Math.Max(9.5f, (float)(2.0 * pxPerMm)), 18.5f), 8.0f, true);

            using (Font bf = new Font(fam, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(textCol))
            {
                float track = sys.EnableTypography ? Math.Max(1.4f, fPx * 0.20f) : 0f;
                RectangleF actual = DrawTrackedStringExact(g, txt, bf, br, box, track,
                    centered ? StringAlignment.Center : StringAlignment.Near, StringAlignment.Center, telemetry, "brand", zoneKey);

                if (centered && sys.EnableGraphicsIcons && actual.Width > 8f)
                {
                    float lineY = actual.Y + actual.Height * 0.52f;
                    float gap = 8f;
                    float leftEnd = actual.Left - gap;
                    float rightStart = actual.Right + gap;
                    float dashLen = Math.Min(box.Width * 0.14f, Math.Max(0f, leftEnd - box.Left));
                    if (dashLen >= 8f)
                    {
                        using (Pen flank = new Pen(Color.FromArgb(165, accentCol.R, accentCol.G, accentCol.B), 0.95f)) // plugin-lint: allow-canvas-color
                        {
                            g.DrawLine(flank, leftEnd - dashLen, lineY, leftEnd, lineY);
                            g.DrawLine(flank, rightStart, lineY, rightStart + dashLen, lineY);
                        }
                    }
                }
            }
        }

        private static void DrawCraftBrandStamp(
            Graphics g, RectangleF box, string brand, string model, Color inkForest,
            ResolvedDesignSystem sys, RenderTelemetry telemetry, string zoneKey)
        {
            string bTxt = string.IsNullOrWhiteSpace(brand) ? "CRAFT" : brand.Trim().ToUpperInvariant();
            float fPx = FitFontSize(g, bTxt, sys.DisplayFamily, FontStyle.Bold, box.Width * 0.58f, box.Height * 0.68f,
                ClampF(box.Height * 0.48f, 9.0f, 16.0f), 8.0f, true);
            using (Font bf = new Font(sys.DisplayFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(inkForest))
            using (Pen boxPen = new Pen(inkForest, 1.15f))
            {
                SizeF sz = g.MeasureString(bTxt, bf, 1000, StringFormat.GenericTypographic);
                float bw = Math.Min(box.Width * 0.62f, sz.Width + 14f);
                float bh = Math.Min(box.Height, sz.Height + 6f);
                RectangleF stamp = new RectangleF(box.X, box.Y + (box.Height - bh) * 0.5f, bw, bh);
                g.DrawRectangle(boxPen, stamp.X, stamp.Y, stamp.Width, stamp.Height);
                DrawTrackedStringExact(g, bTxt, bf, tb, stamp, 0.8f, StringAlignment.Center, StringAlignment.Center, telemetry, "brand", zoneKey);
            }
            if (!string.IsNullOrWhiteSpace(model))
            {
                float mPx = ClampF(box.Height * 0.36f, 7.8f, 11.5f);
                using (Font mf = new Font(sys.MonoFamily, mPx, FontStyle.Regular, GraphicsUnit.Pixel))
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(180, inkForest.R, inkForest.G, inkForest.B))) // plugin-lint: allow-canvas-color
                    DrawTrackedStringExact(g, model.ToUpperInvariant(), mf, mb,
                        new RectangleF(box.X + box.Width * 0.62f, box.Y, box.Width * 0.38f, box.Height),
                        0.5f, StringAlignment.Far, StringAlignment.Center, telemetry, "spec", zoneKey);
            }
        }

        private static void DrawCompactSpecBadges(
            Graphics g, RectangleF box, PackagingBrief brief, Color ink, Color accent,
            ResolvedDesignSystem sys, RenderTelemetry telemetry, string zoneKey)
        {
            if (box.Height < 12f || box.Width < 36f)
                return;

            List<string> lines = brief != null ? brief.GetSellingPointLines() : new List<string>();
            int count = Math.Min(3, lines.Count);
            if (count == 0)
                return;

            float gap = 5f;
            float cellW = (box.Width - gap * (count - 1)) / count;
            float fPx = ClampF(box.Height * 0.42f, 7.6f, 11.0f);
            using (Font f = new Font(sys.UiFamily, fPx, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(ink))
            using (Pen border = new Pen(Color.FromArgb(115, accent.R, accent.G, accent.B), 0.9f)) // plugin-lint: allow-canvas-color
            {
                for (int i = 0; i < count; i++)
                {
                    string txt = PackagingDesignSystems.SanitizePackagingCopy(lines[i], true);
                    if (txt.Length > 10) txt = txt.Substring(0, 10);
                    RectangleF cr = new RectangleF(box.X + i * (cellW + gap), box.Y, cellW, Math.Min(box.Height, 24f));
                    g.DrawRectangle(border, cr.X, cr.Y, cr.Width, cr.Height);
                    DrawTrackedStringExact(g, txt, f, br, cr, 0.2f, StringAlignment.Center, StringAlignment.Center, telemetry, "spec", zoneKey);
                }
            }
        }

        private static List<SubBoxColorRecipe> ResolveSubBoxRecipes(DesignLogicPlan plan, ResolvedDesignSystem sys, int count)
        {
            if (plan != null && plan.SubBoxRecipes != null && plan.SubBoxRecipes.Count >= count)
                return plan.SubBoxRecipes;

            // Default harmonized 6-flavor jewel palette (complements #F5EFE3 / #1B2A41 / #C9A227)
            Color[] grounds = new Color[]
            {
                Color.FromArgb(255, 250, 243, 224), // plugin-lint: allow-canvas-color (01 奶黄鎏金)
                Color.FromArgb(255, 249, 239, 234), // plugin-lint: allow-canvas-color (02 陈皮朱褐)
                Color.FromArgb(255, 239, 241, 246), // plugin-lint: allow-canvas-color (03 松露松烟靛)
                Color.FromArgb(255, 238, 244, 241), // plugin-lint: allow-canvas-color (04 白莲青瓷)
                Color.FromArgb(255, 249, 242, 228), // plugin-lint: allow-canvas-color (05 桂花琥珀)
                Color.FromArgb(255, 237, 243, 238)  // plugin-lint: allow-canvas-color (06 抹茶松翠)
            };
            Color[] accents = new Color[]
            {
                Color.FromArgb(255, 200, 155, 60),  // plugin-lint: allow-canvas-color
                Color.FromArgb(255, 154, 67, 53),   // plugin-lint: allow-canvas-color
                Color.FromArgb(255, 39, 52, 74),    // plugin-lint: allow-canvas-color
                Color.FromArgb(255, 79, 114, 104),  // plugin-lint: allow-canvas-color
                Color.FromArgb(255, 181, 122, 53),  // plugin-lint: allow-canvas-color
                Color.FromArgb(255, 54, 98, 75)     // plugin-lint: allow-canvas-color
            };
            string[] names = new string[] { "流心奶黄", "陈皮豆沙", "黑松露莲蓉", "低糖白莲", "桂花乌龙", "抹茶红豆" };

            List<SubBoxColorRecipe> list = new List<SubBoxColorRecipe>(count);
            for (int i = 0; i < count; i++)
            {
                int k = i % accents.Length;
                SubBoxColorRecipe r = new SubBoxColorRecipe();
                r.SubIndex1Based = i + 1;
                r.FlavorTag = names[k];
                r.PanelGround = grounds[k];
                r.FrameAccent = accents[k];
                r.MedallionFill = PackagingDesignSystems.AdjustBrightness(accents[k], 0.78f);
                r.TitleInk = Color.FromArgb(255, 24, 30, 42); // plugin-lint: allow-canvas-color
                r.WallBandColor = accents[k];
                list.Add(r);
            }
            return list;
        }

        private static SubBoxColorRecipe ResolveRecipeForSubIndex(DesignLogicPlan plan, ResolvedDesignSystem sys, int subIndex1Based)
        {
            List<SubBoxColorRecipe> list = ResolveSubBoxRecipes(plan, sys, Math.Max(6, subIndex1Based));
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].SubIndex1Based == subIndex1Based)
                    return list[i];
            }
            int idx = Math.Max(0, subIndex1Based - 1) % list.Count;
            return list[idx];
        }

        private static SubBoxStoryItem ResolveSubBoxStory(ResolvedDesignSystem sys, int index1Based)
        {
            if (sys != null && sys.SubBoxItems != null && sys.SubBoxItems.Count > 0)
            {
                if (index1Based >= 1 && index1Based <= sys.SubBoxItems.Count)
                    return sys.SubBoxItems[index1Based - 1];
                return sys.SubBoxItems[(Math.Max(1, index1Based) - 1) % sys.SubBoxItems.Count];
            }
            SubBoxStoryItem fb = new SubBoxStoryItem();
            fb.Index = Math.Max(1, index1Based);
            fb.NumberCode = fb.Index < 10 ? ("0" + fb.Index.ToString(CultureInfo.InvariantCulture)) : fb.Index.ToString(CultureInfo.InvariantCulture);
            fb.Title = "风味 " + fb.NumberCode;
            fb.Subtitle = "60 g · NO." + fb.NumberCode;
            return fb;
        }

        private static void RecordTextMetric(
            RenderTelemetry telemetry,
            string zoneKey,
            string roleTag,
            string text,
            float fontSizePx,
            RectangleF boundsPx)
        {
            if (telemetry == null || telemetry.RenderedTexts == null || string.IsNullOrWhiteSpace(text))
                return;

            RenderedTextMetric m = new RenderedTextMetric();
            m.ZoneKey = zoneKey ?? "";
            m.RoleTag = roleTag ?? "spec";
            m.Text = text;
            m.FontSizePx = fontSizePx;
            m.PhysicalHeightMm = fontSizePx / Math.Max(0.1, telemetry.PxPerMm);
            m.BoundsPx = boundsPx;
            m.PanelBoundsPx = (_activePanelBounds.Width > 1f && _activePanelBounds.Height > 1f)
                ? _activePanelBounds
                : boundsPx;
            telemetry.RenderedTexts.Add(m);
        }

        private static double GetPxPerMm(RenderTelemetry telemetry)
        {
            return (telemetry != null && telemetry.PxPerMm > 0.1) ? telemetry.PxPerMm : 8.0;
        }

        private static Color ResolveClinicalAccent(ResolvedDesignSystem sys)
        {
            if (sys != null && sys.Accent.B > sys.Accent.R + 25 && PackagingDesignSystems.ComputeLuminance(sys.Accent) < 0.48)
                return sys.Accent;
            if (sys != null && sys.Secondary.B > sys.Secondary.R + 25 && PackagingDesignSystems.ComputeLuminance(sys.Secondary) < 0.42)
                return sys.Secondary;
            return Color.FromArgb(255, 24, 72, 134); // plugin-lint: allow-canvas-color (clinical laboratory cobalt)
        }

        private static string ResolveClinicalKpi(PackagingBrief brief, DesignLogicPlan plan)
        {
            if (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                return plan.PrimaryKpiValue;
            string combined = BuildCombinedBriefText(brief);
            if (ContainsAny(combined, "b5", "泛醇"))
            {
                Match pm = Regex.Match(combined, "(\\d+(?:\\.\\d+)?%)");
                return pm.Success ? ("B5 " + pm.Groups[1].Value) : "B5 5%";
            }
            return ExtractFirstNumericKpi(combined, "5%");
        }

        private static List<KeyValuePair<string, float>> ExtractClinicalActives(PackagingBrief brief, DesignLogicPlan plan)
        {
            List<KeyValuePair<string, float>> list = new List<KeyValuePair<string, float>>();
            List<string> lines = brief != null ? brief.GetSellingPointLines() : new List<string>();
            float[] fills = new float[] { 0.88f, 0.72f, 0.62f };
            for (int i = 0; i < lines.Count && list.Count < 3; i++)
            {
                string clean = PackagingDesignSystems.SanitizePackagingCopy(lines[i], true);
                if (clean.Length > 16) clean = clean.Substring(0, 16);
                list.Add(new KeyValuePair<string, float>(clean, fills[list.Count]));
            }
            if (list.Count == 0)
            {
                list.Add(new KeyValuePair<string, float>("PANTHENOL B5 · 5%", 0.90f));
                list.Add(new KeyValuePair<string, float>("HYALURONIC ACID 2×", 0.76f));
                list.Add(new KeyValuePair<string, float>("BARRIER REPAIR pH 5.5", 0.64f));
            }
            return list;
        }

        private static List<KeyValuePair<string, string>> ExtractCompactSpecRows(PackagingBrief brief, int maxRows, bool clinicalFallback)
        {
            List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
            string raw = brief != null ? (brief.SpecSummary ?? "").Trim() : "";
            if (!string.IsNullOrWhiteSpace(raw))
            {
                string[] parts = raw.Split(new char[] { '|', '\r', '\n', '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length && rows.Count < maxRows; i++)
                {
                    string t = PackagingDesignSystems.SanitizePackagingCopy(parts[i], true);
                    int idx = t.IndexOfAny(new char[] { '：', ':' });
                    if (idx > 0 && idx < t.Length - 1)
                        rows.Add(new KeyValuePair<string, string>(t.Substring(0, idx).Trim(), t.Substring(idx + 1).Trim()));
                    else
                        rows.Add(new KeyValuePair<string, string>("SPEC 0" + (rows.Count + 1).ToString(CultureInfo.InvariantCulture), t));
                }
            }
            if (rows.Count < 2)
            {
                if (clinicalFallback)
                {
                    rows.Add(new KeyValuePair<string, string>("NET VOL.", "30 mL"));
                    rows.Add(new KeyValuePair<string, string>("pH LEVEL", "5.5 弱酸"));
                    rows.Add(new KeyValuePair<string, string>("FRAGRANCE", "0% 无香精"));
                    rows.Add(new KeyValuePair<string, string>("SKIN TYPE", "敏感肌适用"));
                }
                else
                {
                    rows.Add(new KeyValuePair<string, string>("净含量", "500 mL"));
                    rows.Add(new KeyValuePair<string, string>("工艺", "物理冷压"));
                    rows.Add(new KeyValuePair<string, string>("保质期", "18 个月"));
                    rows.Add(new KeyValuePair<string, string>("贮存", "阴凉避光保存"));
                }
            }
            return rows;
        }

        private static List<KeyValuePair<string, string>> ExtractThreeFeaturePillars(PackagingBrief brief, DesignLogicPlan plan)
        {
            List<KeyValuePair<string, string>> res = new List<KeyValuePair<string, string>>();
            List<string> lines = brief != null ? brief.GetSellingPointLines() : new List<string>();
            for (int i = 0; i < lines.Count && res.Count < 3; i++)
            {
                string clean = PackagingDesignSystems.SanitizePackagingCopy(lines[i], true);
                Match m = NumberUnitRegex.Match(clean);
                if (m.Success)
                {
                    string metric = m.Groups[1].Value + " " + m.Groups[2].Value;
                    string rest = clean.Replace(m.Value, "").Trim(' ', '·', '，', ',', '：', ':');
                    if (rest.Length > 10) rest = rest.Substring(0, 10);
                    res.Add(new KeyValuePair<string, string>(metric, string.IsNullOrWhiteSpace(rest) ? "核心工艺" : rest));
                }
                else
                {
                    int split = Math.Min(4, clean.Length);
                    string head = clean.Substring(0, split);
                    string tail = clean.Length > split ? clean.Substring(split).Trim() : "严选标准";
                    if (tail.Length > 10) tail = tail.Substring(0, 10);
                    res.Add(new KeyValuePair<string, string>(head, tail));
                }
            }
            while (res.Count < 3)
            {
                if (res.Count == 0) res.Add(new KeyValuePair<string, string>("古树甄选", "高山核心产区"));
                else if (res.Count == 1) res.Add(new KeyValuePair<string, string>("60 °C", "低温物理冷压"));
                else res.Add(new KeyValuePair<string, string>("83.2%", "天然油酸含量"));
            }
            return res;
        }

        private static List<KeyValuePair<string, string>> ExtractEsportsTelemetryCells(PackagingBrief brief, DesignLogicPlan plan)
        {
            List<KeyValuePair<string, string>> cells = new List<KeyValuePair<string, string>>();
            string combined = BuildCombinedBriefText(brief);

            Match sensorM = Regex.Match(combined, "(PAW\\s*\\d{4}|HERO\\s*\\d+[A-Z]?|30K\\s*DPI|30000\\s*DPI|26000\\s*DPI)", RegexOptions.IgnoreCase);
            if (sensorM.Success) cells.Add(new KeyValuePair<string, string>(sensorM.Value.ToUpperInvariant().Replace(" ", ""), "OPTICAL SENSOR"));

            Match hzM = Regex.Match(combined, "(\\d+(?:\\.\\d+)?\\s*(?:kHz|Hz|K))", RegexOptions.IgnoreCase);
            if (hzM.Success) cells.Add(new KeyValuePair<string, string>(PackagingDesignSystems.SanitizePackagingCopy(hzM.Value, true).ToUpperInvariant(), "POLLING RATE"));

            Match wtM = Regex.Match(combined, "(\\d+(?:\\.\\d+)?\\s*g)(?![A-Za-z])", RegexOptions.IgnoreCase);
            if (wtM.Success) cells.Add(new KeyValuePair<string, string>(PackagingDesignSystems.SanitizePackagingCopy(wtM.Value, true), "CARBON SHELL"));

            if (cells.Count < 3)
            {
                List<string> lines = brief != null ? brief.GetSellingPointLines() : new List<string>();
                for (int i = 0; i < lines.Count && cells.Count < 3; i++)
                {
                    Match m = NumberUnitRegex.Match(lines[i]);
                    string k = m.Success ? (m.Groups[1].Value + " " + m.Groups[2].Value) : ("0" + (cells.Count + 1).ToString(CultureInfo.InvariantCulture));
                    bool dup = false;
                    for (int j = 0; j < cells.Count; j++)
                        if (string.Equals(cells[j].Key, k, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    if (!dup) cells.Add(new KeyValuePair<string, string>(k, "PRO SPEC"));
                }
            }
            while (cells.Count < 3)
            {
                if (cells.Count == 0) cells.Add(new KeyValuePair<string, string>("PAW3950", "OPTICAL SENSOR"));
                else if (cells.Count == 1) cells.Add(new KeyValuePair<string, string>("8000 Hz", "HYPER POLLING"));
                else cells.Add(new KeyValuePair<string, string>("49 g", "CARBON CHASSIS"));
            }
            return cells;
        }

        private static void SplitHeroKpiParts(string raw, out string mainPart, out string unitPart)
        {
            string s = (raw ?? "").Trim().Replace('\u00A0', ' ');
            // Special case like "B5 5%" -> main "B5", unit "5%"
            int sp = s.IndexOf(' ');
            if (sp > 0 && sp < s.Length - 1)
            {
                mainPart = s.Substring(0, sp).Trim();
                unitPart = s.Substring(sp + 1).Trim();
                return;
            }
            Match m = KpiSplitRegex.Match(s);
            if (m.Success && !string.IsNullOrEmpty(m.Groups[1].Value))
            {
                mainPart = m.Groups[1].Value.Trim();
                unitPart = m.Groups[2].Value.Trim();
                return;
            }
            mainPart = s;
            unitPart = "";
        }

        private static string ExtractFirstNumericKpi(string text, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                Match m = NumberUnitRegex.Match(text);
                if (m.Success)
                    return m.Groups[1].Value + " " + m.Groups[2].Value;
            }
            return fallback;
        }

        private static int DetectCoffeeRoastLevel(string text)
        {
            if (ContainsAny(text, "浅中", "light-medium", "light medium")) return 2;
            if (ContainsAny(text, "中深", "medium-dark", "medium dark")) return 4;
            if (ContainsAny(text, "浅烘", "light roast", "日晒", "水洗", "耶加")) return 2;
            if (ContainsAny(text, "深烘", "dark roast", "意式", "曼特宁", "espresso")) return 5;
            return 3;
        }

        private static string FormatRoastLabel(int level)
        {
            if (level <= 1) return "浅烘 · LIGHT";
            if (level == 2) return "浅中烘 · LIGHT-MED";
            if (level == 3) return "中烘 · MEDIUM";
            if (level == 4) return "中深烘 · MED-DARK";
            return "深烘 · DARK";
        }

        private static void DetectFlavorProfile(string text, int roast, out float acidity, out float sweetness, out float body)
        {
            if (roast <= 2)
            {
                acidity = 4.4f;
                sweetness = 4.1f;
                body = 2.8f;
            }
            else if (roast == 3)
            {
                acidity = 3.4f;
                sweetness = 4.2f;
                body = 3.6f;
            }
            else
            {
                acidity = 2.1f;
                sweetness = 3.5f;
                body = 4.6f;
            }
            if (ContainsAny(text, "草莓", "莓果", "柑橘", "花香", "茉莉", "berry", "citrus", "floral"))
                acidity = Math.Min(4.8f, acidity + 0.3f);
            if (ContainsAny(text, "焦糖", "蜂蜜", "黑巧", "榛果", "caramel", "chocolate", "nutty"))
                body = Math.Min(4.8f, body + 0.4f);
        }

        private static List<string> ExtractCoffeeNotes(string text)
        {
            string[] candidates = new string[]
            {
                "草莓", "茉莉", "柑橘", "白桃", "佛手柑", "蓝莓", "蜂蜜", "焦糖", "黑巧", "榛果", "杏仁", "热带水果"
            };
            List<string> found = new List<string>();
            for (int i = 0; i < candidates.Length && found.Count < 3; i++)
            {
                if (!string.IsNullOrEmpty(text) && text.IndexOf(candidates[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    found.Add(candidates[i]);
            }
            if (found.Count == 0)
            {
                found.Add("草莓");
                found.Add("茉莉花");
                found.Add("柑橘");
            }
            return found;
        }

        private static string BuildJewelryHallmarkLine(PackagingBrief brief, DesignLogicPlan plan, string model, string tagline)
        {
            string combined = BuildCombinedBriefText(brief);
            string indId = (plan != null && !string.IsNullOrWhiteSpace(plan.IndustryId))
                ? plan.IndustryId.Trim().ToUpperInvariant()
                : "";

            // Wine / Champagne / Spirits hallmark (strictly guard jewelry/fragrance and NEVER match bare "香槟" from "香槟烫金"!)
            bool isProtectedJewelryOrFragrance = indId == "I20" || indId == "I07"
                || ContainsAny(combined, "铂金", "钻戒", "钻石", "珠宝", "首饰", "pt950", "au750", "18k", "jewelry", "diamond");
            bool isWineOrSpirits = !isProtectedJewelryOrFragrance && (
                indId == "I41" || indId == "I42" || indId == "I43"
                || ContainsAny(combined, "香槟礼盒", "香槟酒", "葡萄酒", "霞多丽", "干红", "干白", "起泡酒", "白中白", "威士忌", "白兰地", "champagne", "blanc de blancs", "% vol", "grand cru"));
            if (isWineOrSpirits)
            {
                List<string> wineTokens = new List<string>();
                Match yr = Regex.Match(combined, "\\b(19\\d{2}|20\\d{2})\\b");
                if (yr.Success) wineTokens.Add(yr.Groups[1].Value);
                Match abv = Regex.Match(combined, "(\\d+(?:\\.\\d+)?%\\s*vol)", RegexOptions.IgnoreCase);
                if (abv.Success) wineTokens.Add(abv.Groups[1].Value.ToUpperInvariant());
                Match vol = Regex.Match(combined, "(\\d{2,4}\\s*mL)", RegexOptions.IgnoreCase);
                if (vol.Success) wineTokens.Add(PackagingDesignSystems.SanitizePackagingCopy(vol.Groups[1].Value, true));
                if (wineTokens.Count >= 2)
                    return string.Join("  ·  ", wineTokens.ToArray());
                if (wineTokens.Count == 1)
                    return wineTokens[0] + "  ·  GRAND CRU";
                return "GRAND CRU  ·  750 mL";
            }

            // Fragrance / Perfume hallmark
            bool isFragrance = indId == "I07" || ContainsAny(combined, "香水", "香氛", "edp", "edt", "parfum", "eau de");
            if (isFragrance)
            {
                Match vol = Regex.Match(combined, "(\\d{2,3}\\s*mL)", RegexOptions.IgnoreCase);
                return (vol.Success ? PackagingDesignSystems.SanitizePackagingCopy(vol.Groups[1].Value, true) : "50 mL") + "  ·  EAU DE PARFUM";
            }

            List<string> tokens = new List<string>();
            Match pt = Regex.Match(combined, "(Pt950|Pt900|18K|Au750|S925)", RegexOptions.IgnoreCase);
            if (pt.Success) tokens.Add(pt.Value);
            Match ct = Regex.Match(combined, "(\\d+(?:\\.\\d+)?\\s*ct)", RegexOptions.IgnoreCase);
            if (ct.Success) tokens.Add(ct.Value);
            if (tokens.Count > 0)
            {
                if (!string.IsNullOrWhiteSpace(model)) tokens.Add(model.ToUpperInvariant());
                else tokens.Add("FINE JEWELRY");
                return string.Join("  ·  ", tokens.ToArray());
            }
            if (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                return plan.PrimaryKpiValue + "  ·  HAUTE JOAILLERIE";
            return !string.IsNullOrWhiteSpace(tagline) ? tagline : "Pt950  ·  HAUTE JOAILLERIE";
        }

        private static string BuildCraftKeyMetricBanner(PackagingBrief brief, DesignLogicPlan plan)
        {
            string combined = BuildCombinedBriefText(brief);
            List<string> bits = new List<string>();
            Match acid = Regex.Match(combined, "(\\d+(?:\\.\\d+)?%\\s*油酸)");
            if (acid.Success) bits.Add(acid.Value);
            Match temp = Regex.Match(combined, "(\\d+\\s*°C\\s*(?:低温)?(?:物理)?冷压)");
            if (temp.Success) bits.Add(temp.Value);
            Match vol = Regex.Match(combined, "(\\d+(?:\\.\\d+)?\\s*(?:mL|ml|L|g))");
            if (vol.Success) bits.Add(PackagingDesignSystems.SanitizePackagingCopy(vol.Value, true));
            if (bits.Count >= 2)
                return string.Join("  ·  ", bits.ToArray());
            if (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                return plan.PrimaryKpiValue + "  ·  " + (!string.IsNullOrWhiteSpace(plan.PrimaryKpiLabel) ? plan.PrimaryKpiLabel : "原产地古法冷压");
            return "物理冷压  ·  初榨原浆  ·  高山甄选";
        }

        private static string BuildConciseFooterSpec(PackagingBrief brief, string model, string tagline, string fallback)
        {
            string spec = brief != null ? (brief.SpecSummary ?? "").Trim() : "";
            if (!string.IsNullOrWhiteSpace(spec))
            {
                string[] parts = spec.Split(new char[] { '|', '；', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                    return PackagingDesignSystems.SanitizePackagingCopy(parts[0].Trim() + "  ·  " + parts[1].Trim(), true);
                if (parts.Length == 1)
                    return PackagingDesignSystems.SanitizePackagingCopy(parts[0].Trim(), true);
            }
            if (!string.IsNullOrWhiteSpace(model))
                return model.ToUpperInvariant() + "  ·  " + fallback;
            return fallback;
        }

        private static string ExtractVerticalTitleChars(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "明前龙井";
            StringBuilder cjk = new StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch >= 0x4E00 && ch <= 0x9FFF)
                    cjk.Append(ch);
            }
            if (cjk.Length >= 2)
                return cjk.Length > 10 ? cjk.ToString(0, 10) : cjk.ToString();
            string trimmed = raw.Trim();
            return trimmed.Length > 10 ? trimmed.Substring(0, 10) : trimmed;
        }

        private static string CleanVerticalSubline(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "高山云雾头采";
            // Prefer first complete clause before '·' / ',' / ' ' so Chinese phrases never cut mid-word
            string[] clauses = raw.Split(new char[] { '·', '，', ',', '|', '；', ';' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder();
            if (clauses.Length > 0)
            {
                for (int i = 0; i < clauses[0].Length && sb.Length < 10; i++)
                {
                    char ch = clauses[0][i];
                    if (ch >= 0x4E00 && ch <= 0x9FFF)
                        sb.Append(ch);
                }
            }
            if (sb.Length >= 4)
                return sb.ToString();
            sb.Length = 0;
            for (int i = 0; i < raw.Length && sb.Length < 10; i++)
            {
                char ch = raw[i];
                if ((ch >= 0x4E00 && ch <= 0x9FFF) || ch == '·')
                    sb.Append(ch);
            }
            string s = sb.ToString().Trim('·');
            return s.Length >= 2 ? s : "高山云雾头采";
        }

        private static string ExtractTwoCjkChars(string raw, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(raw))
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < raw.Length && sb.Length < 2; i++)
                {
                    if (raw[i] >= 0x4E00 && raw[i] <= 0x9FFF)
                        sb.Append(raw[i]);
                }
                if (sb.Length >= 2) return sb.ToString();
                if (sb.Length == 1) return sb.ToString();
            }
            return fallback;
        }

        private static string ExtractMonogramInitials(string brand, string prodName)
        {
            string src = !string.IsNullOrWhiteSpace(brand) ? brand.Trim() : (prodName ?? "").Trim();
            string[] words = src.Split(new char[] { ' ', '-', '_', '·' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < words.Length && sb.Length < 2; i++)
            {
                for (int c = 0; c < words[i].Length; c++)
                {
                    char ch = words[i][c];
                    if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
                    {
                        sb.Append(char.ToUpperInvariant(ch));
                        break;
                    }
                }
            }
            if (sb.Length >= 2) return sb.ToString();
            if (sb.Length == 1) return sb.ToString();
            return ExtractTwoCjkChars(src, "AV");
        }

        private static string ExtractShortToken(string raw, string fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string[] parts = raw.Trim().Split(new char[] { ' ', '-', '_', '·' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && parts[0].Length > 0)
            {
                string p = parts[0];
                return p.Length > 4 ? p.Substring(0, 4) : p;
            }
            return fallback;
        }

        private static string BuildCombinedBriefText(PackagingBrief brief)
        {
            if (brief == null) return "";
            return (brief.BrandName ?? "") + " " + (brief.ProductName ?? "") + " "
                + (brief.Tagline ?? "") + " " + (brief.SellingPoints ?? "") + " "
                + (brief.SpecSummary ?? "") + " " + (brief.CustomPrompt ?? "");
        }

        private static string ResolveBrand(PackagingBrief brief, ProductCategoryPreset cat, ResolvedDesignSystem sys)
        {
            string v = brief != null ? (brief.BrandName ?? "").Trim() : "";
            if (string.IsNullOrEmpty(v) && cat != null) v = (cat.DefaultBrandName ?? "").Trim();
            if (string.IsNullOrEmpty(v)) v = "STUDIO";
            return PackagingDesignSystems.SanitizePackagingCopy(v, sys == null || sys.EnableTypography);
        }

        private static string ResolveProductName(PackagingBrief brief, ProductCategoryPreset cat, ResolvedDesignSystem sys)
        {
            string v = brief != null ? (brief.ProductName ?? "").Trim() : "";
            if (string.IsNullOrEmpty(v) && cat != null) v = (cat.DefaultProductName ?? "").Trim();
            if (string.IsNullOrEmpty(v)) v = "Flagship Edition";
            return PackagingDesignSystems.SanitizePackagingCopy(v, sys == null || sys.EnableTypography);
        }

        private static string ResolveTagline(PackagingBrief brief, ProductCategoryPreset cat, ResolvedDesignSystem sys)
        {
            string v = brief != null ? (brief.Tagline ?? "").Trim() : "";
            if (string.IsNullOrEmpty(v) && cat != null) v = (cat.DefaultTagline ?? "").Trim();
            return PackagingDesignSystems.SanitizePackagingCopy(v, sys == null || sys.EnableTypography);
        }

        private static string ResolveModel(PackagingBrief brief, ProductCategoryPreset cat, ResolvedDesignSystem sys)
        {
            string v = brief != null ? (brief.ModelCode ?? "").Trim() : "";
            if (string.IsNullOrEmpty(v) && cat != null) v = (cat.DefaultModelCode ?? "").Trim();
            return PackagingDesignSystems.SanitizePackagingCopy(v, sys == null || sys.EnableTypography);
        }

        private static float FitFontSize(
            Graphics g, string text, string family, FontStyle style,
            float maxWidth, float maxHeight, float idealPx, float minPx, bool singleLine)
        {
            if (string.IsNullOrWhiteSpace(text) || maxWidth <= 4f || maxHeight <= 4f)
                return Math.Max(6.5f, minPx);

            float hi = Math.Max(minPx, idealPx);
            float safeW = Math.Max(4f, maxWidth - 3.0f);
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
                        if (m.Width <= safeW && m.Height <= maxHeight + 1.5f)
                            return sz;
                    }
                }
            }
            return Math.Max(6.5f, minPx);
        }

        private static GraphicsPath CreateArchPath(RectangleF r)
        {
            GraphicsPath gp = new GraphicsPath();
            float w = Math.Max(4f, r.Width);
            float h = Math.Max(4f, r.Height);
            float arcH = Math.Min(w, h * 0.80f);
            gp.AddArc(r.X, r.Y, w, arcH, 180f, 180f);
            gp.AddLine(r.Right, r.Y + arcH * 0.5f, r.Right, r.Bottom);
            gp.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            gp.CloseFigure();
            return gp;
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

        private static void DrawDiamond(Graphics g, Brush brush, float cx, float cy, float half)
        {
            PointF[] pts = new PointF[]
            {
                new PointF(cx, cy - half),
                new PointF(cx + half, cy),
                new PointF(cx, cy + half),
                new PointF(cx - half, cy)
            };
            g.FillPolygon(brush, pts);
        }

        private static float ResolveBottomThumbNotchClearance(RectangleF panel, DesignLogicPlan plan, double pxPerMm)
        {
            double px = Math.Max(2.0, pxPerMm);
            float defaultPad = Math.Max(panel.Height * 0.045f, (float)(3.0 * px));
            if (plan == null)
                return defaultPad;

            bool isTuck = plan.FormFactor == BoxFormFactorKind.StandardPortrait
                || plan.FormFactor == BoxFormFactorKind.TallSlender
                || plan.FormFactor == BoxFormFactorKind.FlatShallowTuck
                || plan.FormFactor == BoxFormFactorKind.WidePanoramic;
            if (!isTuck)
                return defaultPad;

            double heightMm = panel.Height / px;
            if (heightMm < 65.0)
                return Math.Max(panel.Height * 0.145f, (float)(7.2 * px));
            return Math.Max(panel.Height * 0.078f, (float)(10.2 * px));
        }

        private static string FormatSemanticCjkTwoLineTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return "";
            string t = title.Trim();
            if (t.IndexOf('\n') >= 0 || !ContainsCjk(t) || t.Length <= 6)
                return t;

            // Prefer splitting right before semantic compound nouns so phrases like "古树冷压初榨山茶油" NEVER tear "山茶油" in half!
            string[] splitBeforeTokens = new string[]
            {
                "初榨", "特级", "山茶油", "橄榄油", "核桃油", "原浆", "纯露",
                "礼盒", "月饼", "精华", "咖啡", "挂耳", "耳机", "鼠标", "盲盒",
                "香氛", "乌龙", "白茶", "普洱", "龙井", "花茶", "冻干", "蜂蜜"
            };
            int bestSplit = -1;
            int bestBalance = int.MaxValue;
            for (int i = 0; i < splitBeforeTokens.Length; i++)
            {
                int idx = t.IndexOf(splitBeforeTokens[i], StringComparison.Ordinal);
                if (idx >= 2 && idx <= t.Length - 2)
                {
                    int leftLen = idx;
                    int rightLen = t.Length - idx;
                    if (leftLen <= 6 && rightLen <= 6)
                    {
                        int balance = Math.Abs(leftLen - rightLen);
                        if (balance < bestBalance)
                        {
                            bestBalance = balance;
                            bestSplit = idx;
                        }
                    }
                }
            }

            if (bestSplit > 0)
                return t.Substring(0, bestSplit) + "\n" + t.Substring(bestSplit);

            if (t.Length >= 8)
            {
                int mid = t.Length / 2;
                return t.Substring(0, mid) + "\n" + t.Substring(mid);
            }
            return t;
        }

        private static string GetLongestLine(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string best = text;
            int maxLen = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length > maxLen)
                {
                    maxLen = lines[i].Length;
                    best = lines[i];
                }
            }
            return best;
        }

        private static string ResolveCompactBauhausBadge(PackagingBrief brief, DesignLogicPlan plan, string model)
        {
            string raw = (plan != null && !string.IsNullOrWhiteSpace(plan.PrimaryKpiValue))
                ? plan.PrimaryKpiValue.Trim()
                : (model ?? "").Trim();
            if (string.IsNullOrWhiteSpace(raw))
                return "01";

            if (raw.Length <= 4)
                return raw.ToUpperInvariant();

            // Prefer concise series suffix after hyphen (e.g. "PL-SR04" -> "SR04")
            int dash = raw.LastIndexOf('-');
            if (dash >= 0 && dash < raw.Length - 1)
            {
                string tail = raw.Substring(dash + 1).Trim().ToUpperInvariant();
                if (tail.Length >= 2 && tail.Length <= 5)
                    return tail;
            }

            // Preserve concise ratio like "1/144"
            if (raw.IndexOf('/') > 0 && raw.Length <= 6)
                return raw.ToUpperInvariant();

            string tok = ExtractShortToken(raw, "01");
            return tok.Length > 4 ? tok.Substring(0, 4) : tok;
        }

        private static bool ContainsCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
                if (text[i] >= 0x4E00 && text[i] <= 0x9FFF) return true;
            return false;
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack) || needles == null) return false;
            for (int i = 0; i < needles.Length; i++)
                if (!string.IsNullOrEmpty(needles[i]) && haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        private static Color BlendColor(Color a, Color b, float t)
        {
            return PackagingDesignSystems.BlendColors(a, b, t);
        }

        private static float NextUnit(ref int state)
        {
            state = unchecked(state * 1664525 + 1013904223);
            return (float)(((uint)state & 0x00FFFFFFu) / 16777216.0);
        }

        private static byte ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }

        private static float ClampF(float v, float lo, float hi)
        {
            if (hi < lo) return lo;
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
