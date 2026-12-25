using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Toolbox.PackagingDesign
{
    /// <summary>
    /// High-craft procedural packaging artwork toolkit (pure C# 5 / GDI+):
    /// - Exact typographic StringFormat eliminating GDI+ 1/6em padding drift
    /// - Windows-native preferred CJK font family detection (zero PingFang SC)
    /// - Organic cross-fiber specialty paper texture with soft vignette & crease sheen
    /// - Gallery-grade hero motifs (CelestialMoon / InkMountain / BotanicalArch / BauhausBlocks / EditorialType)
    /// - Directional dual-layer studio contact shadow & environmental tint grounding
    /// </summary>
    public static class PackagingMotifArt
    {
        private static readonly object FontCacheLock = new object();
        private static bool _fontCacheReady;
        private static HashSet<string> _installedFonts;

        private static string _cachedSerifRegular;
        private static string _cachedSerifBold;
        private static string _cachedSansRegular;
        private static string _cachedSansBold;

        /// <summary>
        /// Creates a StringFormat based on GenericTypographic to eliminate GDI+ default 1/6em horizontal padding,
        /// ensuring mathematically accurate optical centering, right alignment, and tracking measurements.
        /// </summary>
        public static StringFormat CreateExactStringFormat(StringAlignment horizontal, StringAlignment vertical, bool noWrap)
        {
            StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.Alignment = horizontal;
            sf.LineAlignment = vertical;
            // Clear LineLimit (enabled by default in GenericTypographic) so tall CJK glyph line-heights
            // inside compact seal stamps / badges are NEVER silently dropped to 0 pixels by GDI+.
            sf.FormatFlags = (sf.FormatFlags & ~StringFormatFlags.LineLimit) | StringFormatFlags.MeasureTrailingSpaces;
            if (noWrap)
            {
                sf.FormatFlags = sf.FormatFlags | StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
            }
            else
            {
                sf.FormatFlags = sf.FormatFlags & ~StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisWord;
            }
            return sf;
        }

        /// <summary>
        /// Detects high-quality installed Windows CJK font families (Source Han Serif SC / Noto Serif SC /
        /// FZShuSong / STZhongsong / DengXian / HarmonyOS Sans SC) with Microsoft YaHei UI / NSimSun fallbacks.
        /// Strictly excludes PingFang SC.
        /// </summary>
        public static string ResolvePreferredCjkFontFamily(bool preferSerif, bool preferBold)
        {
            EnsureFontCache();
            if (preferSerif)
                return preferBold ? _cachedSerifBold : _cachedSerifRegular;
            return preferBold ? _cachedSansBold : _cachedSansRegular;
        }

        private static void EnsureFontCache()
        {
            if (_fontCacheReady)
                return;

            lock (FontCacheLock)
            {
                if (_fontCacheReady)
                    return;

                HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using (InstalledFontCollection ifc = new InstalledFontCollection())
                    {
                        FontFamily[] families = ifc.Families;
                        for (int i = 0; i < families.Length; i++)
                        {
                            string name = families[i].Name;
                            if (string.IsNullOrWhiteSpace(name))
                                continue;
                            // Strictly never select PingFang SC on Windows / WPF / GDI+
                            if (name.IndexOf("PingFang", StringComparison.OrdinalIgnoreCase) >= 0)
                                continue;
                            set.Add(name.Trim());
                        }
                    }
                }
                catch
                {
                }

                _installedFonts = set;

                string[] serifBoldOrder = new string[]
                {
                    "Source Han Serif SC",
                    "Noto Serif SC",
                    "Source Han Serif CN",
                    "Noto Serif CJK SC",
                    "FZShuSong-Z01S",
                    "FZShuSong-Z01",
                    "STZhongsong",
                    "STSong",
                    "FangSong",
                    "NSimSun",
                    "SimSun",
                    "Microsoft YaHei UI",
                    "Microsoft YaHei"
                };

                string[] serifRegOrder = new string[]
                {
                    "Source Han Serif SC",
                    "Noto Serif SC",
                    "Source Han Serif CN",
                    "Noto Serif CJK SC",
                    "FZShuSong-Z01S",
                    "FZShuSong-Z01",
                    "STZhongsong",
                    "STSong",
                    "NSimSun",
                    "SimSun",
                    "Microsoft YaHei UI",
                    "Microsoft YaHei"
                };

                string[] sansBoldOrder = new string[]
                {
                    "HarmonyOS Sans SC",
                    "MiSans",
                    "Source Han Sans SC",
                    "Noto Sans SC",
                    "Source Han Sans CN",
                    "Noto Sans CJK SC",
                    "Microsoft YaHei UI",
                    "Microsoft YaHei",
                    "DengXian"
                };

                string[] sansRegOrder = new string[]
                {
                    "HarmonyOS Sans SC",
                    "MiSans",
                    "Source Han Sans SC",
                    "Noto Sans SC",
                    "Source Han Sans CN",
                    "Noto Sans CJK SC",
                    "DengXian",
                    "Microsoft YaHei UI",
                    "Microsoft YaHei"
                };

                _cachedSerifBold = PickFirstInstalled(set, serifBoldOrder, "NSimSun");
                _cachedSerifRegular = PickFirstInstalled(set, serifRegOrder, "NSimSun");
                _cachedSansBold = PickFirstInstalled(set, sansBoldOrder, "Microsoft YaHei UI");
                _cachedSansRegular = PickFirstInstalled(set, sansRegOrder, "Microsoft YaHei UI");
                _fontCacheReady = true;
            }
        }

        private static string PickFirstInstalled(HashSet<string> installed, string[] candidates, string fallback)
        {
            if (installed != null && candidates != null)
            {
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (installed.Contains(candidates[i]))
                        return candidates[i];
                }
            }
            return fallback;
        }

        /// <summary>
        /// Paints a pure flat print-ready spot-color substrate ground, with ultra-subtle matte
        /// natural pulp fibers reserved strictly for light uncoated cotton/rice/kraft paper.
        /// Zero faux-3D softbox lighting, zero panel edge vignettes, and zero diagonal glare sheens.
        /// </summary>
        public static void PaintOrganicPaperTexture(
            Graphics g,
            RectangleF rect,
            Color baseColor,
            bool isDark,
            bool isKraftOrCotton,
            int seed)
        {
            if (g == null || rect.Width < 4f || rect.Height < 4f)
                return;

            // 1. 100% uniform pure flat spot-color print ground
            using (SolidBrush flat = new SolidBrush(baseColor))
                g.FillRectangle(flat, rect);

            // 2. Keep dark full-bleed spot inks and minimalist smooth white boards spotless;
            //    render restrained matte paper pulp texture ONLY on light cotton/rice/kraft substrates.
            if (!isKraftOrCotton || isDark)
                return;

            int rng = seed == 0 ? 7919 : (seed * 7919 + 104729);
            float area = rect.Width * rect.Height;

            // 3. Ultra-subtle matte cotton/rice-paper fibers (low-contrast warm umber & sand, never bright white glare)
            int fiberCount = Math.Min(150, Math.Max(40, (int)(area / 7200f)));
            Color fiberDark = Color.FromArgb(11, 108, 86, 62);   // plugin-lint: allow-canvas-color
            Color fiberWarm = Color.FromArgb(9, 148, 126, 98);   // plugin-lint: allow-canvas-color

            SmoothingMode oldSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                using (Pen pDark = new Pen(fiberDark, 0.72f))
                using (Pen pWarm = new Pen(fiberWarm, 0.65f))
                {
                    pDark.StartCap = LineCap.Round;
                    pDark.EndCap = LineCap.Round;
                    pWarm.StartCap = LineCap.Round;
                    pWarm.EndCap = LineCap.Round;

                    for (int i = 0; i < fiberCount; i++)
                    {
                        float x0 = rect.X + NextUnit(ref rng) * rect.Width;
                        float y0 = rect.Y + NextUnit(ref rng) * rect.Height;
                        double angle = (NextUnit(ref rng) * Math.PI);
                        float len = 12f + NextUnit(ref rng) * 32f;
                        float curve = (NextUnit(ref rng) - 0.5f) * len * 0.42f;
                        float dx = (float)Math.Cos(angle) * len;
                        float dy = (float)Math.Sin(angle) * len;
                        float nx = (float)(-Math.Sin(angle)) * curve;
                        float ny = (float)(Math.Cos(angle)) * curve;

                        g.DrawBezier(
                            (i & 1) == 0 ? pDark : pWarm,
                            x0, y0,
                            x0 + dx * 0.35f + nx, y0 + dy * 0.35f + ny,
                            x0 + dx * 0.70f - nx * 0.6f, y0 + dy * 0.70f - ny * 0.6f,
                            x0 + dx, y0 + dy);
                    }
                }

                // 4. Restrained uncoated paper micro-flecks
                int speckCount = Math.Min(320, Math.Max(90, (int)(area / 8400f)));
                Color speckDark = Color.FromArgb(13, 86, 68, 48);   // plugin-lint: allow-canvas-color
                Color speckWarm = Color.FromArgb(9, 142, 118, 90);  // plugin-lint: allow-canvas-color

                using (SolidBrush brDark = new SolidBrush(speckDark))
                using (SolidBrush brWarm = new SolidBrush(speckWarm))
                {
                    for (int i = 0; i < speckCount; i++)
                    {
                        float sx = rect.X + NextUnit(ref rng) * rect.Width;
                        float sy = rect.Y + NextUnit(ref rng) * rect.Height;
                        float sw = 0.75f + NextUnit(ref rng) * 1.05f;
                        float sh = sw * (0.50f + NextUnit(ref rng) * 0.55f);
                        g.FillEllipse((i % 3 == 0) ? brWarm : brDark, sx, sy, sw, sh);
                    }
                }
            }
            finally
            {
                g.SmoothingMode = oldSmooth;
            }
        }

        /// <summary>
        /// Draws gallery-grade upgraded hero motifs:
        /// CelestialMoon / InkMountain / BotanicalArch / BauhausBlocks / EditorialType.
        /// Returns false for motifs handled outside this module (e.g. ProductStage).
        /// </summary>
        public static bool TryDrawUpgradedHeroMotif(
            Graphics g,
            HeroMotifKind kind,
            RectangleF bounds,
            ResolvedDesignSystem sys,
            bool isWideCover)
        {
            if (g == null || sys == null || bounds.Width < 16f || bounds.Height < 16f)
                return false;

            switch (kind)
            {
                case HeroMotifKind.CelestialMoon:
                    DrawUpgradedCelestialMoon(g, bounds, sys, isWideCover);
                    return true;
                case HeroMotifKind.InkMountain:
                    DrawUpgradedInkMountain(g, bounds, sys, isWideCover);
                    return true;
                case HeroMotifKind.BotanicalArch:
                    DrawUpgradedBotanicalArch(g, bounds, sys, isWideCover);
                    return true;
                case HeroMotifKind.BauhausBlocks:
                    DrawUpgradedBauhausBlocks(g, bounds, sys, isWideCover);
                    return true;
                case HeroMotifKind.EditorialType:
                    DrawUpgradedEditorialCrest(g, bounds, sys, isWideCover);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Draws a directional dual-layer studio contact shadow aligned with upper-left key lighting,
        /// plus subtle ambient warmth tint so product cutouts sit naturally on any paper substrate.
        /// </summary>
        public static void DrawStudioContactShadow(
            Graphics g,
            RectangleF objectBounds,
            Color substrateColor,
            bool isDarkSubstrate)
        {
            if (g == null || objectBounds.Width < 8f || objectBounds.Height < 8f)
                return;

            float baseW = objectBounds.Width;
            float baseH = objectBounds.Height;
            float baseY = objectBounds.Bottom + Math.Max(1.2f, baseH * 0.012f);

            // Key light comes from upper-left ~35 deg -> shadow gently drifts toward lower-right
            float driftX = Math.Max(2.0f, baseW * 0.045f);
            float cx = objectBounds.X + baseW * 0.5f + driftX;

            // Blend neutral umber/slate shadow with substrate hue for believable ambient bounce
            Color shadowBase = isDarkSubstrate
                ? Color.FromArgb(255, 0, 0, 0)                                          // plugin-lint: allow-canvas-color
                : Blend(Color.FromArgb(255, 34, 30, 26), substrateColor, 0.22f);        // plugin-lint: allow-canvas-color

            // Layer 1: Broad diffused directional cast penumbra
            float castW = baseW * 0.94f;
            float castH = Math.Max(10f, baseH * 0.135f);
            DrawRadialEllipseShadow(
                g,
                cx + driftX * 0.45f,
                baseY + castH * 0.18f,
                castW,
                castH,
                shadowBase,
                isDarkSubstrate ? 84 : 36);

            // Layer 2: Tight crisp contact umbra directly beneath the resting base seam
            float coreW = baseW * 0.58f;
            float coreH = Math.Max(4.5f, baseH * 0.048f);
            DrawRadialEllipseShadow(
                g,
                objectBounds.X + baseW * 0.5f + driftX * 0.22f,
                baseY,
                coreW,
                coreH,
                shadowBase,
                isDarkSubstrate ? 136 : 68);

            // Subtle ambient bounce reflection sheen just beneath the object center
            float bounceW = baseW * 0.46f;
            float bounceH = Math.Max(3.5f, baseH * 0.030f);
            Color bounceTint = isDarkSubstrate
                ? Color.FromArgb(18, 220, 228, 244)                                     // plugin-lint: allow-canvas-color
                : Blend(Color.FromArgb(255, 255, 252, 245), substrateColor, 0.55f);     // plugin-lint: allow-canvas-color
            DrawRadialEllipseShadow(
                g,
                objectBounds.X + baseW * 0.5f,
                baseY - coreH * 0.20f,
                bounceW,
                bounceH,
                bounceTint,
                isDarkSubstrate ? 18 : 26);
        }

        // ==================== Upgraded Motif 1: CelestialMoon ====================

        private static void DrawUpgradedCelestialMoon(Graphics g, RectangleF stage, ResolvedDesignSystem sys, bool isWideCover)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.49f;
            float discD = Math.Min(stage.Width * (isWideCover ? 0.54f : 0.84f), stage.Height * 0.92f);
            float r = discD * 0.5f;
            if (r < 12f)
                return;

            // 1. Wide cover celestial horizon wings, delicate orbital arcs & flanking auspicious cloud curls
            if (isWideCover || stage.Width > discD * 1.24f)
            {
                float wingY = cy + r * 0.03f;
                float wingOuterL = stage.X + stage.Width * 0.035f;
                float wingOuterR = stage.Right - stage.Width * 0.035f;
                float starL = Math.Max(wingOuterL + 10f, cx - r * 1.56f);
                float starR = Math.Min(wingOuterR - 10f, cx + r * 1.56f);

                using (Pen wingMain = new Pen(Color.FromArgb(128, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, r * 0.012f)))   // plugin-lint: allow-canvas-color
                using (Pen wingFine = new Pen(Color.FromArgb(72, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.65f, r * 0.008f)))    // plugin-lint: allow-canvas-color
                using (Pen orbitWide = new Pen(Color.FromArgb(62, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.65f, r * 0.008f)))   // plugin-lint: allow-canvas-color
                using (SolidBrush dotBr = new SolidBrush(Color.FromArgb(176, sys.Accent.R, sys.Accent.G, sys.Accent.B)))                     // plugin-lint: allow-canvas-color
                {
                    orbitWide.DashPattern = new float[] { 4f, 4f };
                    float wideRx = Math.Min(stage.Width * 0.45f, r * 1.92f);
                    float wideRy = r * 0.62f;
                    g.DrawEllipse(orbitWide, cx - wideRx, cy - wideRy, wideRx * 2f, wideRy * 2f);

                    g.DrawLine(wingMain, wingOuterL, wingY, cx - r * 1.16f, wingY);
                    g.DrawLine(wingMain, cx + r * 1.16f, wingY, wingOuterR, wingY);

                    float offY = Math.Max(4.5f, r * 0.085f);
                    if (cx - r * 1.28f > wingOuterL + 16f)
                    {
                        g.DrawLine(wingFine, wingOuterL + stage.Width * 0.04f, wingY - offY, cx - r * 1.24f, wingY - offY);
                        g.DrawLine(wingFine, cx + r * 1.24f, wingY - offY, wingOuterR - stage.Width * 0.04f, wingY - offY);
                        g.DrawLine(wingFine, wingOuterL + stage.Width * 0.04f, wingY + offY, cx - r * 1.24f, wingY + offY);
                        g.DrawLine(wingFine, cx + r * 1.24f, wingY + offY, wingOuterR - stage.Width * 0.04f, wingY + offY);
                    }

                    float ds = Math.Max(2.4f, r * 0.040f);
                    g.FillEllipse(dotBr, wingOuterL - ds * 0.5f, wingY - ds * 0.5f, ds, ds);
                    g.FillEllipse(dotBr, wingOuterR - ds * 0.5f, wingY - ds * 0.5f, ds, ds);

                    // Flanking delicate golden cloud scrolls
                    DrawCloudScroll(g, starL, wingY - r * 0.22f, r * 0.46f, sys.Accent, 130, 1.0f);
                    DrawCloudScroll(g, starR, wingY + r * 0.20f, r * 0.46f, sys.Accent, 130, -1.0f);

                    DrawFourPointStar(g, starL + r * 0.14f, wingY + r * 0.26f, Math.Max(2.2f, r * 0.044f), sys.AccentHighlight);
                    DrawFourPointStar(g, starR - r * 0.14f, wingY - r * 0.28f, Math.Max(2.2f, r * 0.044f), sys.AccentHighlight);
                }
            }

            // 2. Concentric astronomical orbital rings + micro ticks + ecliptic bead accents
            float orbR1 = r * 1.14f;
            float orbR2 = r * 1.065f;
            using (Pen orbThin = new Pen(Color.FromArgb(118, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, r * 0.011f)))  // plugin-lint: allow-canvas-color
            using (Pen orbDash = new Pen(Color.FromArgb(88, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.7f, r * 0.009f)))   // plugin-lint: allow-canvas-color
            using (SolidBrush beadBr = new SolidBrush(sys.Accent))
            {
                orbDash.DashPattern = new float[] { 3.5f, 3.2f };
                g.DrawEllipse(orbThin, cx - orbR1, cy - orbR1, orbR1 * 2f, orbR1 * 2f);
                g.DrawArc(orbDash, cx - orbR2, cy - orbR2, orbR2 * 2f, orbR2 * 2f, -155f, 310f);

                float tk = Math.Max(3.2f, r * 0.058f);
                g.DrawLine(orbThin, cx, cy - orbR1 - tk, cx, cy - orbR1 + tk * 0.4f);
                g.DrawLine(orbThin, cx, cy + orbR1 - tk * 0.4f, cx, cy + orbR1 + tk);
                g.DrawLine(orbThin, cx - orbR1 - tk, cy, cx - orbR1 + tk * 0.4f, cy);
                g.DrawLine(orbThin, cx + orbR1 - tk * 0.4f, cy, cx + orbR1 + tk, cy);

                float bd = Math.Max(2.6f, r * 0.044f);
                double beadAng = -0.68;
                g.FillEllipse(beadBr, cx + (float)Math.Cos(beadAng) * orbR1 - bd * 0.5f, cy + (float)Math.Sin(beadAng) * orbR1 - bd * 0.5f, bd, bd);
                beadAng = 2.48;
                g.FillEllipse(beadBr, cx + (float)Math.Cos(beadAng) * orbR1 - bd * 0.5f, cy + (float)Math.Sin(beadAng) * orbR1 - bd * 0.5f, bd, bd);
            }

            // 3. Flat Spot-Color Deep Indigo Celestial Disc (zero faux-3D sphere shading)
            RectangleF discRect = new RectangleF(cx - r, cy - r, discD, discD);
            using (GraphicsPath discClip = new GraphicsPath())
            {
                discClip.AddEllipse(discRect);
                using (SolidBrush discFlat = new SolidBrush(sys.Secondary))
                    g.FillPath(discFlat, discClip);

                GraphicsState st = g.Save();
                g.SetClip(discClip, CombineMode.Intersect);

                // 3a. Flat Oriental matte gold-foil full moon + crisp concentric orbital hairlines (zero plastic specular glare)
                float moonR = r * 0.43f;
                float moonCx = cx;
                float moonCy = cy - r * 0.17f;

                using (Pen rip1 = new Pen(Color.FromArgb(105, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.75f, r * 0.010f))) // plugin-lint: allow-canvas-color
                using (Pen rip2 = new Pen(Color.FromArgb(52, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.65f, r * 0.008f)))  // plugin-lint: allow-canvas-color
                {
                    float rr1 = moonR * 1.24f;
                    float rr2 = moonR * 1.50f;
                    g.DrawEllipse(rip1, moonCx - rr1, moonCy - rr1, rr1 * 2f, rr1 * 2f);
                    g.DrawEllipse(rip2, moonCx - rr2, moonCy - rr2, rr2 * 2f, rr2 * 2f);
                }

                RectangleF moonRect = new RectangleF(moonCx - moonR, moonCy - moonR, moonR * 2f, moonR * 2f);
                Color flatMoonGold = Blend(sys.Accent, sys.AccentHighlight, 0.42f);
                using (SolidBrush moonFlat = new SolidBrush(flatMoonGold))
                    g.FillEllipse(moonFlat, moonRect);

                using (Pen moonRim = new Pen(sys.Accent, Math.Max(0.85f, r * 0.012f)))
                    g.DrawEllipse(moonRim, moonRect.X + 0.6f, moonRect.Y + 0.6f, moonRect.Width - 1.2f, moonRect.Height - 1.2f);

                // Subtle constellations
                DrawFourPointStar(g, cx - r * 0.56f, cy - r * 0.36f, Math.Max(2.2f, r * 0.048f), sys.AccentHighlight);
                DrawFourPointStar(g, cx + r * 0.58f, cy - r * 0.28f, Math.Max(1.9f, r * 0.038f), sys.AccentHighlight);
                using (Pen starLink = new Pen(Color.FromArgb(48, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B), Math.Max(0.6f, r * 0.007f))) // plugin-lint: allow-canvas-color
                using (SolidBrush starDot = new SolidBrush(Color.FromArgb(190, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B)))                 // plugin-lint: allow-canvas-color
                {
                    float s1x = cx - r * 0.42f, s1y = cy - r * 0.62f;
                    float s2x = cx + r * 0.44f, s2y = cy - r * 0.56f;
                    float s3x = cx - r * 0.66f, s3y = cy - r * 0.08f;
                    float s4x = cx + r * 0.68f, s4y = cy - r * 0.04f;
                    float sd = Math.Max(1.5f, r * 0.022f);
                    g.DrawLine(starLink, cx - r * 0.56f, cy - r * 0.36f, s1x, s1y);
                    g.DrawLine(starLink, cx + r * 0.58f, cy - r * 0.28f, s2x, s2y);
                    g.FillEllipse(starDot, s1x - sd * 0.5f, s1y - sd * 0.5f, sd, sd);
                    g.FillEllipse(starDot, s2x - sd * 0.55f, s2y - sd * 0.55f, sd * 1.1f, sd * 1.1f);
                    g.FillEllipse(starDot, s3x - sd * 0.45f, s3y - sd * 0.45f, sd * 0.9f, sd * 0.9f);
                    g.FillEllipse(starDot, s4x - sd * 0.45f, s4y - sd * 0.45f, sd * 0.9f, sd * 0.9f);
                }

                // 3b. 3 crisp flat layered Song ridges with fine gold-foil ridge lines
                Color ridgeFar = Blend(sys.Secondary, sys.AccentHighlight, 0.20f);
                Color ridgeMid = AdjustBrightness(sys.Secondary, 0.82f);
                Color ridgeNear = AdjustBrightness(sys.Secondary, 0.56f);

                DrawWaveMountain(g, cx, cy, r, 0.36f, 0.06f, 0.28f, 0.14f, Color.FromArgb(182, ridgeFar.R, ridgeFar.G, ridgeFar.B), Color.FromArgb(145, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, r * 0.012f)); // plugin-lint: allow-canvas-color
                DrawWaveMountain(g, cx, cy, r, 0.52f, 0.22f, 0.44f, 0.22f, Color.FromArgb(236, ridgeMid.R, ridgeMid.G, ridgeMid.B), Color.FromArgb(196, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(1.0f, r * 0.015f)); // plugin-lint: allow-canvas-color
                DrawWaveMountain(g, cx, cy, r, 0.68f, 0.46f, 0.66f, 0.58f, Color.FromArgb(248, ridgeNear.R, ridgeNear.G, ridgeNear.B), Color.Empty, 0f); // plugin-lint: allow-canvas-color

                // Delicate interior cloud ribbons
                using (Pen cloudPen = new Pen(Color.FromArgb(170, sys.AccentHighlight.R, sys.AccentHighlight.G, sys.AccentHighlight.B), Math.Max(0.95f, r * 0.014f))) // plugin-lint: allow-canvas-color
                {
                    cloudPen.StartCap = LineCap.Round;
                    cloudPen.EndCap = LineCap.Round;
                    g.DrawBezier(cloudPen, cx - r * 0.76f, cy + r * 0.65f, cx - r * 0.36f, cy + r * 0.52f, cx - r * 0.06f, cy + r * 0.72f, cx + r * 0.34f, cy + r * 0.61f);
                    g.DrawBezier(cloudPen, cx - r * 0.26f, cy + r * 0.79f, cx + r * 0.12f, cy + r * 0.68f, cx + r * 0.44f, cy + r * 0.81f, cx + r * 0.78f, cy + r * 0.70f);
                }

                g.Restore(st);
            }

            // 4. Clean uniform solid matte-gold foil outer & inner rings (zero blown-out white gradient)
            float rimW = Math.Max(1.8f, r * 0.030f);
            using (Pen outerFoil = new Pen(sys.Accent, rimW))
            using (Pen innerFoil = new Pen(Color.FromArgb(165, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, rimW * 0.44f))) // plugin-lint: allow-canvas-color
            {
                g.DrawEllipse(outerFoil, discRect);
                float ins = Math.Max(3.2f, r * 0.056f);
                g.DrawEllipse(innerFoil, discRect.X + ins, discRect.Y + ins, discRect.Width - ins * 2f, discRect.Height - ins * 2f);
            }

            // 6. Signature auspicious cloud breaking lower-left rim
            DrawCloudScroll(g, cx - r * 0.88f, cy + r * 0.34f, r * 0.64f, sys.Accent, 215, 1.0f);

            // 7. Vermilion Chinese seal stamp outside upper-right orbit
            if (!string.IsNullOrWhiteSpace(sys.HeroSealText))
            {
                float sealSide = ClampF(r * 0.30f, 13f, 32f);
                float sealX = Math.Min(stage.Right - sealSide - 4f, cx + r * 1.19f);
                float sealY = Math.Max(stage.Y + 2f, cy - r * 0.72f);
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(sealX, sealY, sealSide, sealSide), sys.HeroSealText, sys.SealColor, sys.SerifFamily);
            }
        }

        // ==================== Upgraded Motif 2: InkMountain (Song-Dynasty Gongbi Scroll Landscape) ====================

        /// <summary>
        /// Draws a museum-grade multi-layered Song-dynasty Gongbi silk landscape vignette
        /// (5 atmospheric mountain planes, luminous mist ribbons, gilded ridges, scholar pine &amp; crag,
        /// distant solitary pavilion, shimmering golden ripples &amp; moonlit halo).
        /// Used by both InkMountain circular windows and OrientalScrollPlaque framed scroll art.
        /// </summary>
        public static void DrawSongLandscapeVignette(
            Graphics g,
            RectangleF bounds,
            ResolvedDesignSystem sys,
            bool archedFrame)
        {
            if (g == null || sys == null || bounds.Width < 20f || bounds.Height < 20f)
                return;

            float x = bounds.X;
            float y = bounds.Y;
            float w = bounds.Width;
            float h = bounds.Height;
            float cx = x + w * 0.5f;
            float cy = y + h * 0.5f;
            float r = Math.Min(w, h) * 0.5f;

            // Rich Song mineral celadon & flat silk parchment tones regardless of outer box darkness
            Color silkTop = Color.FromArgb(255, 244, 239, 228);                                    // plugin-lint: allow-canvas-color
            Color mineralJade = Color.FromArgb(255, 42, 86, 74);                                   // plugin-lint: allow-canvas-color
            Color deepPine = Color.FromArgb(255, 22, 48, 42);                                      // plugin-lint: allow-canvas-color
            Color goldLine = sys.Accent;
            Color goldHi = sys.AccentHighlight;

            if (ComputeLuminanceLocal(sys.Secondary) < 0.32 && (sys.Secondary.G >= sys.Secondary.R || sys.Secondary.B >= sys.Secondary.R))
            {
                mineralJade = Blend(sys.Secondary, mineralJade, 0.45f);
                deepPine = AdjustBrightness(mineralJade, 0.58f);
            }

            using (GraphicsPath clipPath = archedFrame ? CreateArchPath(bounds) : new GraphicsPath())
            {
                if (!archedFrame)
                    clipPath.AddRectangle(bounds);

                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(clipPath, CombineMode.Intersect);

                    // 1. Pure flat Song silk-parchment ground (classic woodblock / Gongbi print flat register)
                    using (SolidBrush skyFlat = new SolidBrush(silkTop))
                        g.FillRectangle(skyFlat, bounds);

                    // 2. Flat gilded autumn sun/moon disc with crisp concentric gold hairline ring (zero airbrush glow)
                    float sunCx = x + w * 0.28f;
                    float sunCy = y + h * 0.22f;
                    float sunR = Math.Max(6f, r * 0.20f);
                    using (SolidBrush sunBr = new SolidBrush(goldLine))
                        g.FillEllipse(sunBr, sunCx - sunR, sunCy - sunR, sunR * 2f, sunR * 2f);
                    using (Pen sunHaloLine = new Pen(Color.FromArgb(115, goldLine.R, goldLine.G, goldLine.B), 0.75f)) // plugin-lint: allow-canvas-color
                        g.DrawEllipse(sunHaloLine, sunCx - sunR * 1.28f, sunCy - sunR * 1.28f, sunR * 2.56f, sunR * 2.56f);

                    // 3. Delicate distant wild geese triad
                    DrawWildGoose(g, x + w * 0.62f, y + h * 0.17f, Math.Max(4.2f, r * 0.088f), deepPine);
                    DrawWildGoose(g, x + w * 0.74f, y + h * 0.22f, Math.Max(3.4f, r * 0.068f), deepPine);
                    DrawWildGoose(g, x + w * 0.68f, y + h * 0.26f, Math.Max(2.8f, r * 0.056f), mineralJade);

                    // 4. Five atmospheric ink-wash mountain planes separated by luminous silk mist veils
                    Color plane1 = Blend(mineralJade, silkTop, 0.72f);
                    Color plane2 = Blend(mineralJade, silkTop, 0.50f);
                    Color plane3 = Blend(mineralJade, silkTop, 0.28f);
                    Color plane4 = mineralJade;
                    Color plane5 = deepPine;

                    DrawScrollRidge(g, bounds, 0.34f, 0.22f, 0.44f, 0.32f, 0.74f, 0.26f, plane1, Color.Empty, 0f);
                    DrawMistBand(g, x, y + h * 0.34f, w, h * 0.16f, Color.FromArgb(156, 250, 247, 238)); // plugin-lint: allow-canvas-color

                    DrawScrollRidge(g, bounds, 0.45f, 0.18f, 0.32f, 0.48f, 0.64f, 0.35f, plane2, Color.FromArgb(115, goldLine.R, goldLine.G, goldLine.B), Math.Max(0.8f, r * 0.012f)); // plugin-lint: allow-canvas-color
                    DrawMistBand(g, x, y + h * 0.46f, w, h * 0.15f, Color.FromArgb(148, 248, 245, 236)); // plugin-lint: allow-canvas-color

                    DrawScrollRidge(g, bounds, 0.56f, 0.30f, 0.40f, 0.68f, 0.78f, 0.46f, plane3, Color.FromArgb(172, goldHi.R, goldHi.G, goldHi.B), Math.Max(0.95f, r * 0.015f)); // plugin-lint: allow-canvas-color
                    DrawMistBand(g, x, y + h * 0.57f, w, h * 0.14f, Color.FromArgb(132, 246, 244, 234)); // plugin-lint: allow-canvas-color

                    DrawScrollRidge(g, bounds, 0.68f, 0.12f, 0.54f, 0.56f, 0.88f, 0.64f, plane4, Color.FromArgb(135, goldLine.R, goldLine.G, goldLine.B), Math.Max(0.85f, r * 0.013f)); // plugin-lint: allow-canvas-color

                    // 5. Solitary Song tea pavilion silhouette perched on mid-left promontory
                    DrawSongPavilionSilhouette(g, x + w * 0.27f, y + h * 0.59f, Math.Max(8f, r * 0.18f), deepPine, goldHi);

                    // 6. Foreground rocky promontory & gnarled ancient scholar pine entering from right edge
                    using (GraphicsPath crag = new GraphicsPath())
                    {
                        crag.AddBezier(
                            x + w * 0.54f, y + h * 1.02f,
                            x + w * 0.64f, y + h * 0.80f,
                            x + w * 0.82f, y + h * 0.72f,
                            x + w * 1.04f, y + h * 0.74f);
                        crag.AddLine(x + w * 1.04f, y + h * 1.04f, x + w * 0.54f, y + h * 1.04f);
                        crag.CloseFigure();
                        using (SolidBrush cragBr = new SolidBrush(plane5))
                            g.FillPath(cragBr, crag);
                        using (Pen cragGold = new Pen(Color.FromArgb(148, goldLine.R, goldLine.G, goldLine.B), Math.Max(0.85f, r * 0.013f))) // plugin-lint: allow-canvas-color
                            g.DrawPath(cragGold, crag);
                    }
                    DrawDelicatePineBranch(g, x + w * 0.98f, y + h * 0.52f, w * 0.44f, deepPine);
                    DrawDelicatePineBranch(g, x + w * 0.94f, y + h * 0.65f, w * 0.34f, Blend(deepPine, mineralJade, 0.35f));

                    // 7. Tranquil shimmering golden lake reflections & auspicious cloud ribbons
                    using (Pen waterGold = new Pen(Color.FromArgb(156, goldLine.R, goldLine.G, goldLine.B), Math.Max(0.9f, r * 0.014f))) // plugin-lint: allow-canvas-color
                    using (Pen waterSoft = new Pen(Color.FromArgb(92, mineralJade.R, mineralJade.G, mineralJade.B), Math.Max(0.75f, r * 0.011f))) // plugin-lint: allow-canvas-color
                    {
                        waterGold.StartCap = LineCap.Round;
                        waterGold.EndCap = LineCap.Round;
                        waterSoft.StartCap = LineCap.Round;
                        waterSoft.EndCap = LineCap.Round;
                        g.DrawBezier(waterGold, x + w * 0.06f, y + h * 0.82f, x + w * 0.24f, y + h * 0.78f, x + w * 0.42f, y + h * 0.85f, x + w * 0.62f, y + h * 0.81f);
                        g.DrawBezier(waterSoft, x + w * 0.12f, y + h * 0.88f, x + w * 0.28f, y + h * 0.85f, x + w * 0.46f, y + h * 0.91f, x + w * 0.66f, y + h * 0.87f);
                        g.DrawBezier(waterGold, x + w * 0.08f, y + h * 0.93f, x + w * 0.26f, y + h * 0.91f, x + w * 0.38f, y + h * 0.95f, x + w * 0.54f, y + h * 0.92f);
                    }
                    DrawCloudScroll(g, x + w * 0.30f, y + h * 0.45f, w * 0.36f, goldLine, 165, 1.0f);
                    DrawCloudScroll(g, x + w * 0.72f, y + h * 0.37f, w * 0.32f, goldHi, 150, -1.0f);
                }
                finally
                {
                    g.Restore(st);
                }

                // Crisp double hairline silk-scroll window frame
                using (Pen outerRim = new Pen(goldLine, Math.Max(1.25f, r * 0.020f)))
                using (Pen innerRim = new Pen(Color.FromArgb(120, deepPine.R, deepPine.G, deepPine.B), Math.Max(0.7f, r * 0.010f))) // plugin-lint: allow-canvas-color
                {
                    g.DrawPath(outerRim, clipPath);
                    float ins = Math.Max(2.8f, r * 0.042f);
                    RectangleF inR = new RectangleF(bounds.X + ins, bounds.Y + ins, Math.Max(4f, bounds.Width - ins * 2f), Math.Max(4f, bounds.Height - ins * 2f));
                    using (GraphicsPath inPath = archedFrame ? CreateArchPath(inR) : new GraphicsPath())
                    {
                        if (!archedFrame) inPath.AddRectangle(inR);
                        g.DrawPath(innerRim, inPath);
                    }
                }
            }
        }

        /// <summary>
        /// Draws a genuine heritage copperplate/woodcut botanical engraving of a wild highland Camellia oleifera
        /// (山茶油古树枝叶 + 盛开山茶花 + 油茶果 + 梯田远山 + 细密木刻阴线), completely replacing generic oval leaves.
        /// </summary>
        public static void DrawWoodcutCamelliaArtwork(
            Graphics g,
            RectangleF bounds,
            ResolvedDesignSystem sys)
        {
            if (g == null || sys == null || bounds.Width < 24f || bounds.Height < 24f)
                return;

            float x = bounds.X;
            float y = bounds.Y;
            float w = bounds.Width;
            float h = bounds.Height;
            float cx = x + w * 0.5f;
            float cy = y + h * 0.5f;
            float unit = Math.Min(w, h);

            Color paperLight = Color.FromArgb(255, 245, 239, 224);                             // plugin-lint: allow-canvas-color
            Color inkForest = Color.FromArgb(255, 28, 50, 34);                                 // plugin-lint: allow-canvas-color
            Color leafDeep = Color.FromArgb(255, 42, 74, 48);                                  // plugin-lint: allow-canvas-color
            Color leafMid = Color.FromArgb(255, 76, 110, 72);                                  // plugin-lint: allow-canvas-color
            Color goldOil = Color.FromArgb(255, 198, 152, 54);                                 // plugin-lint: allow-canvas-color
            Color terracotta = Color.FromArgb(255, 168, 66, 44);                               // plugin-lint: allow-canvas-color

            using (GraphicsPath framePath = CreateArchPath(bounds))
            {
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(framePath, CombineMode.Intersect);

                    // 1. Pure flat handmade cotton etching plate fill (zero diagonal shading)
                    using (SolidBrush bgFlat = new SolidBrush(paperLight))
                        g.FillRectangle(bgFlat, bounds);

                    // 2. Fine horizontal copperplate sky engraving hatching lines (top 38%)
                    float hatchStep = Math.Max(2.6f, unit * 0.022f);
                    using (Pen hatchPen = new Pen(Color.FromArgb(36, inkForest.R, inkForest.G, inkForest.B), 0.65f)) // plugin-lint: allow-canvas-color
                    {
                        for (float hy = y + hatchStep * 2f; hy < y + h * 0.42f; hy += hatchStep)
                        {
                            float progress = (hy - y) / (h * 0.42f);
                            float margin = w * (0.04f + progress * 0.10f);
                            g.DrawLine(hatchPen, x + margin, hy, x + w - margin, hy);
                        }
                    }

                    // 3. Engraved highland terraced tea-mountain horizon behind the branch
                    using (Pen hillPen = new Pen(Color.FromArgb(95, leafDeep.R, leafDeep.G, leafDeep.B), Math.Max(0.85f, unit * 0.008f))) // plugin-lint: allow-canvas-color
                    using (SolidBrush hillWash = new SolidBrush(Color.FromArgb(34, leafMid.R, leafMid.G, leafMid.B))) // plugin-lint: allow-canvas-color
                    {
                        using (GraphicsPath hp = new GraphicsPath())
                        {
                            hp.AddBezier(x - 4f, y + h * 0.78f, x + w * 0.26f, y + h * 0.60f, x + w * 0.56f, y + h * 0.72f, x + w + 4f, y + h * 0.64f);
                            hp.AddLine(x + w + 4f, y + h + 4f, x - 4f, y + h + 4f);
                            hp.CloseFigure();
                            g.FillPath(hillWash, hp);
                            g.DrawPath(hillPen, hp);
                        }
                        g.DrawBezier(hillPen, x + w * 0.04f, y + h * 0.85f, x + w * 0.34f, y + h * 0.76f, x + w * 0.64f, y + h * 0.84f, x + w * 0.96f, y + h * 0.78f);
                        g.DrawBezier(hillPen, x + w * 0.08f, y + h * 0.92f, x + w * 0.42f, y + h * 0.86f, x + w * 0.70f, y + h * 0.92f, x + w * 0.94f, y + h * 0.88f);
                    }

                    // 4. Gnarled ancient woodcut branch sweeping diagonally across center
                    using (Pen barkMain = new Pen(inkForest, Math.Max(2.2f, unit * 0.024f)))
                    using (Pen barkSub = new Pen(inkForest, Math.Max(1.3f, unit * 0.014f)))
                    using (Pen veinPen = new Pen(Color.FromArgb(160, paperLight.R, paperLight.G, paperLight.B), Math.Max(0.65f, unit * 0.006f))) // plugin-lint: allow-canvas-color
                    using (Pen outlinePen = new Pen(inkForest, Math.Max(1.0f, unit * 0.010f)))
                    using (SolidBrush leafDeepBr = new SolidBrush(leafDeep))
                    using (SolidBrush leafMidBr = new SolidBrush(leafMid))
                    {
                        barkMain.StartCap = LineCap.Round;
                        barkMain.EndCap = LineCap.Round;
                        barkSub.StartCap = LineCap.Round;
                        barkSub.EndCap = LineCap.Round;

                        g.DrawBezier(barkMain,
                            x + w * 0.06f, y + h * 0.88f,
                            x + w * 0.30f, y + h * 0.66f,
                            x + w * 0.56f, y + h * 0.52f,
                            x + w * 0.86f, y + h * 0.24f);
                        g.DrawBezier(barkSub,
                            x + w * 0.34f, y + h * 0.62f,
                            x + w * 0.26f, y + h * 0.44f,
                            x + w * 0.22f, y + h * 0.32f,
                            x + w * 0.26f, y + h * 0.20f);
                        g.DrawBezier(barkSub,
                            x + w * 0.54f, y + h * 0.50f,
                            x + w * 0.70f, y + h * 0.54f,
                            x + w * 0.80f, y + h * 0.58f,
                            x + w * 0.90f, y + h * 0.50f);

                        // 5. Rich cluster of woodcut camellia leaves with crisp engraved veins
                        DrawWoodcutCamelliaLeaf(g, x + w * 0.24f, y + h * 0.68f, -148f, unit * 0.24f, unit * 0.088f, leafDeepBr, outlinePen, veinPen);
                        DrawWoodcutCamelliaLeaf(g, x + w * 0.32f, y + h * 0.60f, 38f, unit * 0.26f, unit * 0.095f, leafMidBr, outlinePen, veinPen);
                        DrawWoodcutCamelliaLeaf(g, x + w * 0.26f, y + h * 0.44f, -130f, unit * 0.22f, unit * 0.082f, leafDeepBr, outlinePen, veinPen);
                        DrawWoodcutCamelliaLeaf(g, x + w * 0.26f, y + h * 0.22f, -72f, unit * 0.20f, unit * 0.075f, leafMidBr, outlinePen, veinPen);
                        DrawWoodcutCamelliaLeaf(g, x + w * 0.62f, y + h * 0.44f, -48f, unit * 0.24f, unit * 0.088f, leafDeepBr, outlinePen, veinPen);
                        DrawWoodcutCamelliaLeaf(g, x + w * 0.72f, y + h * 0.54f, 24f, unit * 0.22f, unit * 0.082f, leafMidBr, outlinePen, veinPen);
                        DrawWoodcutCamelliaLeaf(g, x + w * 0.82f, y + h * 0.28f, -26f, unit * 0.19f, unit * 0.070f, leafDeepBr, outlinePen, veinPen);

                        // 6. Three flat woodcut camellia seed pods (油茶果) in clean spot-color engraving
                        DrawCamelliaPod(g, x + w * 0.66f, y + h * 0.57f, unit * 0.092f, goldOil, inkForest);
                        DrawCamelliaPod(g, x + w * 0.78f, y + h * 0.47f, unit * 0.076f, terracotta, inkForest);
                        DrawCamelliaPod(g, x + w * 0.23f, y + h * 0.53f, unit * 0.068f, goldOil, inkForest);

                        // 7. Two layered blooming highland white-ivory & gold camellia blossoms (山茶花)
                        DrawWoodcutCamelliaBlossom(g, x + w * 0.46f, y + h * 0.40f, unit * 0.155f, paperLight, goldOil, inkForest);
                        DrawWoodcutCamelliaBlossom(g, x + w * 0.74f, y + h * 0.29f, unit * 0.102f, paperLight, goldOil, inkForest);
                    }
                }
                finally
                {
                    g.Restore(st);
                }

                // Double etched engraving frame
                using (Pen outer = new Pen(inkForest, Math.Max(1.4f, unit * 0.014f)))
                using (Pen inner = new Pen(goldOil, Math.Max(0.85f, unit * 0.008f)))
                {
                    g.DrawPath(outer, framePath);
                    float ins = Math.Max(3.2f, unit * 0.036f);
                    using (GraphicsPath inArch = CreateArchPath(new RectangleF(x + ins, y + ins, Math.Max(4f, w - ins * 2f), Math.Max(4f, h - ins * 2f))))
                        g.DrawPath(inner, inArch);
                }
            }
        }

        /// <summary>
        /// Draws a high-jewelry faceted 8-point brilliant-cut diamond star &amp; intertwined monogram seal
        /// with alternating light/shadow metallic bevel facets and milgrain beaded perimeter.
        /// </summary>
        public static void DrawFacetedEightPointStarCrest(
            Graphics g,
            RectangleF bounds,
            Color foilBase,
            Color darkInk,
            string monogramLetters,
            string serifFamily)
        {
            if (g == null || bounds.Width < 20f || bounds.Height < 20f)
                return;

            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            float r = Math.Min(bounds.Width, bounds.Height) * 0.46f;
            if (r < 8f)
                return;

            Color foilLight = Blend(foilBase, Color.FromArgb(255, 255, 252, 238), 0.30f); // plugin-lint: allow-canvas-color
            Color foilDark = AdjustBrightness(foilBase, 0.78f);

            // 1. Concentric guilloche outer circle + milgrain beaded ring
            using (Pen ringOut = new Pen(foilBase, Math.Max(1.25f, r * 0.032f)))
            using (Pen ringIn = new Pen(Color.FromArgb(148, foilBase.R, foilBase.G, foilBase.B), Math.Max(0.75f, r * 0.016f))) // plugin-lint: allow-canvas-color
            using (SolidBrush beadBr = new SolidBrush(foilLight))
            {
                g.DrawEllipse(ringOut, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawEllipse(ringIn, cx - r * 0.88f, cy - r * 0.88f, r * 1.76f, r * 1.76f);

                // 32 delicate milgrain beads between outer & inner rings
                float beadR = r * 0.94f;
                float beadD = Math.Max(1.4f, r * 0.036f);
                for (int i = 0; i < 32; i++)
                {
                    double ang = (i * Math.PI * 2.0) / 32.0;
                    float bx = cx + (float)Math.Cos(ang) * beadR - beadD * 0.5f;
                    float by = cy + (float)Math.Sin(ang) * beadR - beadD * 0.5f;
                    g.FillEllipse(beadBr, bx, by, beadD, beadD);
                }

                // 2. Stepped diamond lozenge frame inside medallion
                float loz = r * 0.78f;
                PointF[] lozPts = new PointF[]
                {
                    new PointF(cx, cy - loz),
                    new PointF(cx + loz, cy),
                    new PointF(cx, cy + loz),
                    new PointF(cx - loz, cy)
                };
                g.DrawPolygon(ringIn, lozPts);
            }

            // 3. Faceted 8-point brilliant-cut diamond star (4 major rays + 4 minor rays, each split into lit & shaded bevel half!)
            using (SolidBrush litBr = new SolidBrush(foilLight))
            using (SolidBrush midBr = new SolidBrush(foilBase))
            using (SolidBrush shdBr = new SolidBrush(foilDark))
            using (Pen edgePen = new Pen(Color.FromArgb(145, darkInk.R, darkInk.G, darkInk.B), Math.Max(0.6f, r * 0.012f))) // plugin-lint: allow-canvas-color
            {
                for (int i = 0; i < 8; i++)
                {
                    bool major = (i % 2) == 0;
                    double ang = (i * 45.0 - 90.0) * Math.PI / 180.0;
                    double leftAng = ang - (major ? 22.5 : 18.0) * Math.PI / 180.0;
                    double rightAng = ang + (major ? 22.5 : 18.0) * Math.PI / 180.0;

                    float tipR = major ? (r * 0.80f) : (r * 0.52f);
                    float waistR = major ? (r * 0.24f) : (r * 0.20f);

                    PointF cPt = new PointF(cx, cy);
                    PointF tip = new PointF(cx + (float)Math.Cos(ang) * tipR, cy + (float)Math.Sin(ang) * tipR);
                    PointF leftW = new PointF(cx + (float)Math.Cos(leftAng) * waistR, cy + (float)Math.Sin(leftAng) * waistR);
                    PointF rightW = new PointF(cx + (float)Math.Cos(rightAng) * waistR, cy + (float)Math.Sin(rightAng) * waistR);

                    g.FillPolygon(major ? litBr : midBr, new PointF[] { cPt, leftW, tip });
                    g.FillPolygon(shdBr, new PointF[] { cPt, tip, rightW });
                    g.DrawLine(edgePen, cPt, tip);
                }
            }

            // 4. Center octagonal monogram cartouche (when monogram letters supplied)
            string mono = (monogramLetters ?? "").Trim().ToUpperInvariant();
            if (mono.Length > 2) mono = mono.Substring(0, 2);
            if (mono.Length > 0)
            {
                float cr = r * 0.34f;
                RectangleF cart = new RectangleF(cx - cr, cy - cr, cr * 2f, cr * 2f);
                using (SolidBrush bg = new SolidBrush(darkInk))
                using (Pen rim = new Pen(foilLight, Math.Max(1.1f, r * 0.026f)))
                using (SolidBrush fg = new SolidBrush(foilLight))
                using (Font f = new Font(string.IsNullOrWhiteSpace(serifFamily) ? "Georgia" : serifFamily, Math.Max(8f, cr * 0.92f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (StringFormat csf = CreateExactStringFormat(StringAlignment.Center, StringAlignment.Center, true))
                {
                    g.FillEllipse(bg, cart);
                    g.DrawEllipse(rim, cart);
                    g.DrawString(mono, f, fg, cart, csf);
                }
            }
            else
            {
                using (SolidBrush gem = new SolidBrush(foilLight))
                    DrawDiamond(g, gem, cx, cy, r * 0.14f);
            }
        }

        private static void DrawUpgradedInkMountain(Graphics g, RectangleF stage, ResolvedDesignSystem sys, bool isWideCover)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.50f;
            float discD = Math.Min(stage.Width * (isWideCover ? 0.58f : 0.86f), stage.Height * 0.94f);
            float r = discD * 0.5f;
            if (r < 12f)
                return;

            // Delicate flanking silk horizon wings on wide tea/gift lids
            if (isWideCover || stage.Width > discD * 1.25f)
            {
                using (Pen wing = new Pen(Color.FromArgb(118, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.85f, r * 0.012f))) // plugin-lint: allow-canvas-color
                {
                    float y = cy + r * 0.08f;
                    g.DrawLine(wing, stage.X + stage.Width * 0.05f, y, cx - r * 1.18f, y);
                    g.DrawLine(wing, cx + r * 1.18f, y, stage.Right - stage.Width * 0.05f, y);
                }
            }

            RectangleF discRect = new RectangleF(cx - r, cy - r, discD, discD);
            using (GraphicsPath circleClip = new GraphicsPath())
            {
                circleClip.AddEllipse(discRect);
                GraphicsState st = g.Save();
                try
                {
                    g.SetClip(circleClip, CombineMode.Intersect);
                    DrawSongLandscapeVignette(g, discRect, sys, false);
                }
                finally
                {
                    g.Restore(st);
                }
            }

            // Clean uniform solid matte-gold moon-window double border
            using (Pen pOut = new Pen(sys.Accent, Math.Max(1.8f, r * 0.028f)))
            using (Pen pIn = new Pen(Color.FromArgb(135, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.8f, r * 0.011f))) // plugin-lint: allow-canvas-color
            {
                g.DrawEllipse(pOut, discRect);
                float o2 = r * 1.095f;
                g.DrawEllipse(pIn, cx - o2, cy - o2, o2 * 2f, o2 * 2f);
            }

            if (!string.IsNullOrWhiteSpace(sys.HeroSealText))
            {
                float sealSide = ClampF(r * 0.28f, 12f, 30f);
                float sealX = Math.Min(stage.Right - sealSide - 4f, cx + r * 1.15f);
                float sealY = Math.Max(stage.Y + 2f, cy - r * 0.72f);
                PackagingDesignSystems.DrawSealStamp(g, new RectangleF(sealX, sealY, sealSide, sealSide), sys.HeroSealText, sys.SealColor, sys.SerifFamily);
            }
        }

        // ==================== Upgraded Motif 3: BotanicalArch (Diptyque / 观夏 Etching) ====================

        private static void DrawUpgradedBotanicalArch(Graphics g, RectangleF stage, ResolvedDesignSystem sys, bool isWideCover)
        {
            float archH = stage.Height * 0.90f;
            float archW = Math.Min(stage.Width * (isWideCover ? 0.56f : 0.84f), archH * 0.86f);
            if (archW < 20f || archH < 24f)
                return;

            float ax = stage.X + (stage.Width - archW) * 0.5f;
            float ay = stage.Y + (stage.Height - archH) * 0.5f;
            RectangleF archRect = new RectangleF(ax, ay, archW, archH);

            // Soft gallery side wings on wide luxury fragrance/skincare covers
            if (isWideCover || stage.Width > archW * 1.38f)
            {
                float my = ay + archH * 0.56f;
                using (Pen wing = new Pen(Color.FromArgb(84, sys.Accent.R, sys.Accent.G, sys.Accent.B), 0.8f)) // plugin-lint: allow-canvas-color
                {
                    g.DrawLine(wing, stage.X + stage.Width * 0.06f, my, ax - 10f, my);
                    g.DrawLine(wing, archRect.Right + 10f, my, stage.Right - stage.Width * 0.06f, my);
                }
            }

            float ins = Math.Max(4f, archW * 0.052f);
            RectangleF innerArchRect = new RectangleF(ax + ins, ay + ins, archW - ins * 2f, archH - ins * 2f);

            using (GraphicsPath outerArch = CreateArchPath(archRect))
            using (GraphicsPath innerArch = CreateArchPath(innerArchRect))
            {
                Color archTint = sys.IsDarkGround
                    ? Color.FromArgb(14, 255, 255, 255)                                    // plugin-lint: allow-canvas-color
                    : Blend(sys.Ground, sys.BandSurface, 0.36f);

                using (SolidBrush archFill = new SolidBrush(archTint))
                    g.FillPath(archFill, outerArch);

                using (Pen pOut = new Pen(Color.FromArgb(156, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.85f, archW * 0.0058f))) // plugin-lint: allow-canvas-color
                using (Pen pIn = new Pen(Color.FromArgb(95, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.65f, archW * 0.0038f)))               // plugin-lint: allow-canvas-color
                {
                    g.DrawPath(pOut, outerArch);
                    g.DrawPath(pIn, innerArch);
                }

                // Concentric Diptyque-inspired oval medallion frame
                float cx = archRect.X + archRect.Width * 0.5f;
                float cy = archRect.Y + archRect.Height * 0.53f;
                float rx = archW * 0.34f;
                float ry = archH * 0.31f;

                using (Pen ovalOut = new Pen(Color.FromArgb(165, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.9f, archW * 0.0062f)))           // plugin-lint: allow-canvas-color
                using (Pen ovalIn = new Pen(Color.FromArgb(88, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.65f, archW * 0.0038f)))// plugin-lint: allow-canvas-color
                using (Pen stemPen = new Pen(Color.FromArgb(200, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.95f, archW * 0.0068f))) // plugin-lint: allow-canvas-color
                using (Pen veinPen = new Pen(Color.FromArgb(120, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.60f, archW * 0.0035f))) // plugin-lint: allow-canvas-color
                using (SolidBrush leafWash = new SolidBrush(Color.FromArgb(sys.IsDarkGround ? 38 : 34, sys.Accent.R, sys.Accent.G, sys.Accent.B)))      // plugin-lint: allow-canvas-color
                using (SolidBrush budGold = new SolidBrush(sys.Accent))
                {
                    stemPen.StartCap = LineCap.Round;
                    stemPen.EndCap = LineCap.Round;

                    g.DrawEllipse(ovalOut, cx - rx * 1.12f, cy - ry * 1.09f, rx * 2.24f, ry * 2.18f);
                    g.DrawEllipse(ovalIn, cx - rx * 0.99f, cy - ry * 0.96f, rx * 1.98f, ry * 1.92f);

                    // Cardinal diamond ticks on oval crest
                    float dm = Math.Max(1.8f, archW * 0.015f);
                    DrawDiamond(g, budGold, cx, cy - ry * 1.09f, dm);
                    DrawDiamond(g, budGold, cx, cy + ry * 1.09f, dm);

                    // Exquisite twin curved botanical etching branches inside oval
                    float stemBotY = cy + ry * 0.72f;
                    float stemTopY = cy - ry * 0.62f;

                    // Main graceful S-curve branch
                    g.DrawBezier(stemPen,
                        cx - rx * 0.06f, stemBotY,
                        cx + rx * 0.14f, cy + ry * 0.24f,
                        cx - rx * 0.18f, cy - ry * 0.22f,
                        cx + rx * 0.05f, stemTopY);

                    // Secondary delicate sweeping sprig arching to the right
                    g.DrawBezier(stemPen,
                        cx + rx * 0.02f, cy + ry * 0.36f,
                        cx + rx * 0.24f, cy + ry * 0.12f,
                        cx + rx * 0.38f, cy - ry * 0.16f,
                        cx + rx * 0.42f, cy - ry * 0.34f);

                    // Graduated etched botanical leaves along primary & secondary stems
                    DrawEtchedLeaf(g, cx + rx * 0.04f, cy + ry * 0.32f, -38f, rx * 0.42f, rx * 0.16f, leafWash, stemPen, veinPen);
                    DrawEtchedLeaf(g, cx - rx * 0.02f, cy + ry * 0.16f, -142f, rx * 0.46f, rx * 0.17f, leafWash, stemPen, veinPen);
                    DrawEtchedLeaf(g, cx - rx * 0.08f, cy - ry * 0.14f, -134f, rx * 0.40f, rx * 0.15f, leafWash, stemPen, veinPen);
                    DrawEtchedLeaf(g, cx + rx * 0.04f, cy - ry * 0.32f, -44f, rx * 0.36f, rx * 0.14f, leafWash, stemPen, veinPen);
                    DrawEtchedLeaf(g, cx + rx * 0.05f, stemTopY, -88f, rx * 0.30f, rx * 0.12f, leafWash, stemPen, veinPen);
                    DrawEtchedLeaf(g, cx + rx * 0.30f, cy - ry * 0.02f, -26f, rx * 0.30f, rx * 0.11f, leafWash, stemPen, veinPen);
                    DrawEtchedLeaf(g, cx + rx * 0.42f, cy - ry * 0.34f, -56f, rx * 0.24f, rx * 0.10f, leafWash, stemPen, veinPen);

                    // Small gold botanical berries / buds for refined luxury punctuation
                    float br = Math.Max(2.0f, archW * 0.018f);
                    g.FillEllipse(budGold, cx - rx * 0.28f - br * 0.5f, cy + ry * 0.04f - br * 0.5f, br, br);
                    g.FillEllipse(budGold, cx + rx * 0.24f - br * 0.5f, cy - ry * 0.42f - br * 0.5f, br * 0.9f, br * 0.9f);
                    g.FillEllipse(budGold, cx - rx * 0.16f - br * 0.4f, cy - ry * 0.48f - br * 0.4f, br * 0.8f, br * 0.8f);
                    g.FillEllipse(budGold, cx + rx * 0.50f - br * 0.4f, cy - ry * 0.16f - br * 0.4f, br * 0.78f, br * 0.78f);

                    // Base tie ribbon dot
                    g.DrawLine(veinPen, cx - rx * 0.24f, stemBotY + ry * 0.02f, cx + rx * 0.24f, stemBotY + ry * 0.02f);
                }
            }
        }

        // ==================== Upgraded Motif 4: BauhausBlocks (High-Fashion Overprint Poster) ====================

        private static void DrawUpgradedBauhausBlocks(Graphics g, RectangleF stage, ResolvedDesignSystem sys, bool isWideCover)
        {
            GraphicsState st = g.Save();
            g.SetClip(stage, CombineMode.Intersect);

            float x = stage.X;
            float y = stage.Y;
            float w = stage.Width;
            float h = stage.Height;

            float col1 = w * (isWideCover ? 0.56f : 0.62f);
            float row1 = h * 0.26f;

            // Layered architectural poster planes (60/30/10 tonal poise + overprint depth)
            using (SolidBrush bandBr = new SolidBrush(sys.BandSurface))
            using (SolidBrush secBr = new SolidBrush(Color.FromArgb(sys.IsDarkGround ? 200 : 210, sys.Secondary.R, sys.Secondary.G, sys.Secondary.B))) // plugin-lint: allow-canvas-color
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            using (SolidBrush overprintBr = new SolidBrush(Color.FromArgb(72, sys.Accent.R, sys.Accent.G, sys.Accent.B)))                                 // plugin-lint: allow-canvas-color
            using (SolidBrush inkBr = new SolidBrush(sys.InkPrimary))
            using (Pen hairPen = new Pen(sys.Hairline, 0.9f))
            using (Pen strongPen = new Pen(Color.FromArgb(165, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(1.0f, Math.Min(w, h) * 0.006f))) // plugin-lint: allow-canvas-color
            {
                // Base warm architectural field
                g.FillRectangle(bandBr, x, y, col1, h);

                // Right upper signal accent quadrant (LOT stamp host)
                g.FillRectangle(accBr, x + col1, y, w - col1, row1);

                // Counterweight dark ink bar bottom-right
                float footH = Math.Max(6f, h * 0.14f);
                g.FillRectangle(inkBr, x + col1, y + h - footH, w - col1, footH);

                // Overprint geometric half-disc anchored on left split
                float discD = Math.Min(col1 * 0.92f, h * 0.98f);
                g.FillPie(secBr, x + col1 * 0.10f, y + h - discD * 0.56f, discD, discD, 180f, 180f);

                // Translucent accent circle overlapping the vertical grid spine (true risograph overprint feel!)
                float ovD = Math.Min(w, h) * 0.44f;
                g.FillEllipse(overprintBr, x + col1 - ovD * 0.52f, y + h * 0.28f, ovD, ovD);

                // Crisp architectural arc & Swiss intersecting hairlines
                float arcD = Math.Min(w, h) * 1.18f;
                g.DrawEllipse(strongPen, x - arcD * 0.34f, y + h - arcD * 0.64f, arcD, arcD);

                // Modular Swiss micro-dot matrix on upper-left quadrant
                float dotAreaW = col1 * 0.34f;
                float dotAreaH = h * 0.32f;
                int cols = 5;
                int rows = 4;
                float dx = Math.Max(5f, dotAreaW / cols);
                float dy = Math.Max(5f, dotAreaH / rows);
                float dSz = Math.Max(1.6f, Math.Min(dx, dy) * 0.24f);
                using (SolidBrush dotBr = new SolidBrush(Color.FromArgb(120, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B))) // plugin-lint: allow-canvas-color
                {
                    for (int r = 0; r < rows; r++)
                    {
                        for (int c = 0; c < cols; c++)
                            g.FillEllipse(dotBr, x + 8f + c * dx, y + 8f + r * dy, dSz, dSz);
                    }
                }

                // Crisp diagonal tension rule + orthogonal framing grid
                g.DrawLine(hairPen, x, y + h, x + col1, y);
                g.DrawLine(strongPen, x + col1, y, x + col1, y + h);
                g.DrawLine(hairPen, x, y, x + w, y);
                g.DrawLine(hairPen, x, y + h - 0.5f, x + w, y + h - 0.5f);
                g.DrawLine(hairPen, x + col1, y + row1, x + w, y + row1);

                // Minimalist white crosshair inside bottom-right ink counterweight
                using (Pen invPen = new Pen(Color.FromArgb(190, sys.Ground.R, sys.Ground.G, sys.Ground.B), 1.0f)) // plugin-lint: allow-canvas-color
                {
                    float cx = x + col1 + (w - col1) * 0.5f;
                    float cy = y + h - footH * 0.5f;
                    float arm = Math.Min(6f, footH * 0.28f);
                    g.DrawLine(invPen, cx - arm, cy, cx + arm, cy);
                    g.DrawLine(invPen, cx, cy - arm, cx, cy + arm);
                }
            }

            g.Restore(st);
        }

        // ==================== Upgraded Motif 5: EditorialType (High-Jewelry Faceted Heraldic Crest) ====================

        private static void DrawUpgradedEditorialCrest(Graphics g, RectangleF stage, ResolvedDesignSystem sys, bool isWideCover)
        {
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.50f;
            float crestH = Math.Min(stage.Height * 0.88f, stage.Width * (isWideCover ? 0.58f : 0.82f));
            float crestW = Math.Min(stage.Width * (isWideCover ? 0.82f : 0.92f), crestH * (isWideCover ? 1.85f : 1.18f));
            if (crestW < 24f || crestH < 24f)
                return;

            RectangleF outer = new RectangleF(cx - crestW * 0.5f, cy - crestH * 0.5f, crestW, crestH);
            float step = Math.Max(4f, Math.Min(crestW, crestH) * 0.062f);
            RectangleF inner = new RectangleF(outer.X + step, outer.Y + step, outer.Width - step * 2f, outer.Height - step * 2f);
            float r = Math.Min(crestW, crestH) * 0.36f;

            using (Pen pAccent = new Pen(Color.FromArgb(208, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(1.2f, r * 0.025f)))           // plugin-lint: allow-canvas-color
            using (Pen pInk = new Pen(Color.FromArgb(148, sys.InkPrimary.R, sys.InkPrimary.G, sys.InkPrimary.B), Math.Max(0.8f, r * 0.014f)))    // plugin-lint: allow-canvas-color
            using (Pen pFine = new Pen(Color.FromArgb(88, sys.Accent.R, sys.Accent.G, sys.Accent.B), Math.Max(0.65f, r * 0.011f)))               // plugin-lint: allow-canvas-color
            using (SolidBrush accBr = new SolidBrush(sys.Accent))
            {
                g.DrawRectangle(pFine, inner.X, inner.Y, inner.Width, inner.Height);
                g.DrawRectangle(pAccent, outer.X, outer.Y, outer.Width, outer.Height);

                float dm = Math.Max(2.4f, step * 0.56f);
                DrawDiamond(g, accBr, outer.Left, outer.Top, dm);
                DrawDiamond(g, accBr, outer.Right, outer.Top, dm);
                DrawDiamond(g, accBr, outer.Left, outer.Bottom, dm);
                DrawDiamond(g, accBr, outer.Right, outer.Bottom, dm);

                float wingGap = r * 1.12f;
                if (outer.Right - (cx + wingGap) > 10f)
                {
                    g.DrawLine(pInk, inner.X + 4f, cy, cx - wingGap, cy);
                    g.DrawLine(pInk, cx + wingGap, cy, inner.Right - 4f, cy);
                    float arcR = r * 0.28f;
                    g.DrawArc(pAccent, cx - wingGap - arcR * 1.2f, cy - arcR, arcR * 2f, arcR * 2f, -60f, 120f);
                    g.DrawArc(pAccent, cx + wingGap - arcR * 0.8f, cy - arcR, arcR * 2f, arcR * 2f, 120f, 120f);
                }
            }

            RectangleF starBox = new RectangleF(cx - r * 1.05f, cy - r * 1.05f, r * 2.10f, r * 2.10f);
            Color darkCartouche = sys.IsDarkGround ? sys.Ground : sys.InkPrimary;
            DrawFacetedEightPointStarCrest(g, starBox, sys.Accent, darkCartouche, "", sys.LatinSerifFamily);
        }

        // ==================== Internal Vector Helpers ====================

        private static void DrawRadialEllipseShadow(Graphics g, float cx, float cy, float w, float h, Color tint, int centerAlpha)
        {
            if (w < 4f || h < 2f || centerAlpha <= 0)
                return;

            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - w * 0.5f, cy - h * 0.5f, w, h);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(Math.Max(0, Math.Min(255, centerAlpha)), tint.R, tint.G, tint.B); // plugin-lint: allow-canvas-color
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, tint.R, tint.G, tint.B) };                   // plugin-lint: allow-canvas-color
                    g.FillPath(pgb, gp);
                }
            }
        }

        private static void DrawMistBand(Graphics g, float x, float y, float w, float h, Color mistCenter)
        {
            if (w < 4f || h < 2f)
                return;

            RectangleF rect = new RectangleF(x, y, w, h);
            Color clear = Color.FromArgb(0, mistCenter.R, mistCenter.G, mistCenter.B); // plugin-lint: allow-canvas-color
            using (LinearGradientBrush br = new LinearGradientBrush(rect, clear, clear, 90f))
            {
                ColorBlend cb = new ColorBlend(3);
                cb.Colors = new Color[] { clear, mistCenter, clear };
                cb.Positions = new float[] { 0f, 0.52f, 1f };
                br.InterpolationColors = cb;
                g.FillRectangle(br, rect);
            }
        }

        private static void DrawWaveMountain(
            Graphics g, float cx, float cy, float r,
            float leftY, float peak1Y, float peak2Y, float rightY,
            Color fillCol, Color rimCol, float rimWidth)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddBezier(
                    cx - r * 1.06f, cy + r * leftY,
                    cx - r * 0.54f, cy + r * peak1Y,
                    cx - r * 0.14f, cy + r * (peak2Y + 0.14f),
                    cx + r * 0.24f, cy + r * peak2Y);
                gp.AddBezier(
                    cx + r * 0.24f, cy + r * peak2Y,
                    cx + r * 0.56f, cy + r * (peak1Y - 0.02f),
                    cx + r * 0.80f, cy + r * (rightY - 0.10f),
                    cx + r * 1.08f, cy + r * rightY);
                gp.AddLine(cx + r * 1.08f, cy + r * 1.08f, cx - r * 1.06f, cy + r * 1.08f);
                gp.CloseFigure();

                using (SolidBrush br = new SolidBrush(fillCol))
                    g.FillPath(br, gp);
                if (!rimCol.IsEmpty && rimWidth > 0.1f)
                {
                    using (Pen rp = new Pen(rimCol, rimWidth))
                        g.DrawPath(rp, gp);
                }
            }
        }

        private static void DrawInkPeak(
            Graphics g, float cx, float cy, float r,
            float baseOffset, float peak1X, float peak2X,
            Color fillCol, Color rimCol, float rimWidth)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddBezier(
                    cx - r * 1.10f, cy + r * (baseOffset + 0.30f),
                    cx + r * (peak1X - 0.16f), cy + r * (baseOffset - 0.28f),
                    cx + r * (peak1X + 0.20f), cy + r * (baseOffset + 0.16f),
                    cx + r * peak2X, cy + r * (baseOffset - 0.14f));
                gp.AddBezier(
                    cx + r * peak2X, cy + r * (baseOffset - 0.14f),
                    cx + r * (peak2X + 0.28f), cy + r * (baseOffset - 0.26f),
                    cx + r * 0.72f, cy + r * (baseOffset + 0.14f),
                    cx + r * 1.10f, cy + r * (baseOffset + 0.26f));
                gp.AddLine(cx + r * 1.10f, cy + r * 1.10f, cx - r * 1.10f, cy + r * 1.10f);
                gp.CloseFigure();

                using (SolidBrush br = new SolidBrush(fillCol))
                    g.FillPath(br, gp);
                if (!rimCol.IsEmpty && rimWidth > 0.1f)
                {
                    using (Pen rp = new Pen(rimCol, rimWidth))
                        g.DrawPath(rp, gp);
                }
            }
        }

        private static void DrawCloudScroll(Graphics g, float cx, float cy, float width, Color col, int alpha, float dir)
        {
            if (width < 8f)
                return;

            float hw = width * 0.5f;
            float h = width * 0.18f;
            using (Pen cp = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), col.R, col.G, col.B), Math.Max(0.95f, width * 0.028f))) // plugin-lint: allow-canvas-color
            {
                cp.StartCap = LineCap.Round;
                cp.EndCap = LineCap.Round;
                g.DrawBezier(
                    cp,
                    cx - hw * dir, cy + h * 0.15f,
                    cx - hw * 0.42f * dir, cy - h * 1.15f,
                    cx + hw * 0.16f * dir, cy + h * 0.90f,
                    cx + hw * dir, cy - h * 0.08f);
                // Delicate inner spiral hook
                g.DrawArc(
                    cp,
                    cx - hw * 0.34f - h * 0.65f,
                    cy - h * 0.85f,
                    h * 1.3f,
                    h * 1.1f,
                    dir > 0 ? 150f : 30f,
                    dir > 0 ? 210f : -210f);
            }
        }

        private static void DrawWildGoose(Graphics g, float x, float y, float span, Color ink)
        {
            using (Pen p = new Pen(Color.FromArgb(190, ink.R, ink.G, ink.B), Math.Max(0.85f, span * 0.11f))) // plugin-lint: allow-canvas-color
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawBezier(p, x - span, y - span * 0.15f, x - span * 0.45f, y - span * 0.55f, x - span * 0.15f, y - span * 0.12f, x, y + span * 0.16f);
                g.DrawBezier(p, x, y + span * 0.16f, x + span * 0.15f, y - span * 0.12f, x + span * 0.45f, y - span * 0.55f, x + span, y - span * 0.15f);
            }
        }

        private static void DrawDelicatePineBranch(Graphics g, float ox, float oy, float len, Color ink)
        {
            using (Pen stem = new Pen(Color.FromArgb(205, ink.R, ink.G, ink.B), Math.Max(1.1f, len * 0.032f)))   // plugin-lint: allow-canvas-color
            using (Pen needle = new Pen(Color.FromArgb(170, ink.R, ink.G, ink.B), Math.Max(0.7f, len * 0.015f))) // plugin-lint: allow-canvas-color
            {
                stem.StartCap = LineCap.Round;
                stem.EndCap = LineCap.Round;
                needle.StartCap = LineCap.Round;
                needle.EndCap = LineCap.Round;

                float tipX = ox - len * 0.78f;
                float tipY = oy + len * 0.28f;
                g.DrawBezier(stem, ox, oy, ox - len * 0.28f, oy + len * 0.22f, ox - len * 0.52f, oy + len * 0.10f, tipX, tipY);

                // Minimalist fan-shaped pine needle tufts
                DrawPineTuft(g, needle, ox - len * 0.34f, oy + len * 0.14f, len * 0.16f, -110f);
                DrawPineTuft(g, needle, ox - len * 0.56f, oy + len * 0.16f, len * 0.15f, -75f);
                DrawPineTuft(g, needle, tipX, tipY, len * 0.14f, -135f);
            }
        }

        private static void DrawPineTuft(Graphics g, Pen pen, float x, float y, float radius, float baseAngleDeg)
        {
            for (int i = -2; i <= 2; i++)
            {
                double rad = (baseAngleDeg + i * 16.0) * Math.PI / 180.0;
                g.DrawLine(pen, x, y, x + (float)Math.Cos(rad) * radius, y + (float)Math.Sin(rad) * radius);
            }
        }

        private static void DrawEtchedLeaf(
            Graphics g, float x, float y, float angleDeg, float len, float halfW,
            Brush wash, Pen outline, Pen vein)
        {
            GraphicsState st = g.Save();
            try
            {
                g.TranslateTransform(x, y);
                g.RotateTransform(angleDeg);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddBezier(0f, 0f, len * 0.26f, -halfW * 1.15f, len * 0.72f, -halfW * 0.85f, len, 0f);
                    gp.AddBezier(len, 0f, len * 0.72f, halfW * 0.85f, len * 0.26f, halfW * 1.15f, 0f, 0f);
                    gp.CloseFigure();
                    g.FillPath(wash, gp);
                    g.DrawPath(outline, gp);
                }
                g.DrawLine(vein, 0f, 0f, len * 0.82f, 0f);
                g.DrawLine(vein, len * 0.28f, 0f, len * 0.44f, -halfW * 0.42f);
                g.DrawLine(vein, len * 0.48f, 0f, len * 0.64f, halfW * 0.38f);
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static void DrawFourPointStar(Graphics g, float cx, float cy, float arm, Color col)
        {
            if (arm < 1.0f)
                return;
            float waist = arm * 0.26f;
            PointF[] pts = new PointF[]
            {
                new PointF(cx, cy - arm),
                new PointF(cx + waist, cy - waist),
                new PointF(cx + arm, cy),
                new PointF(cx + waist, cy + waist),
                new PointF(cx, cy + arm),
                new PointF(cx - waist, cy + waist),
                new PointF(cx - arm, cy),
                new PointF(cx - waist, cy - waist)
            };
            using (SolidBrush br = new SolidBrush(Color.FromArgb(228, col.R, col.G, col.B))) // plugin-lint: allow-canvas-color
                g.FillPolygon(br, pts);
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

        private static GraphicsPath CreateArchPath(RectangleF r)
        {
            GraphicsPath gp = new GraphicsPath();
            float w = Math.Max(4f, r.Width);
            float h = Math.Max(4f, r.Height);
            float arcH = Math.Min(w, h * 0.85f);
            gp.AddArc(r.X, r.Y, w, arcH, 180f, 180f);
            gp.AddLine(r.Right, r.Y + arcH * 0.5f, r.Right, r.Bottom);
            gp.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            gp.CloseFigure();
            return gp;
        }

        private static void DrawScrollRidge(
            Graphics g, RectangleF b,
            float leftY, float p1X, float p1Y, float midX, float p2X, float p2Y,
            Color fillCol, Color rimCol, float rimWidth)
        {
            using (GraphicsPath gp = new GraphicsPath())
            {
                float x = b.X, y = b.Y, w = b.Width, h = b.Height;
                gp.AddBezier(
                    x - 4f, y + h * (leftY + 0.14f),
                    x + w * (p1X - 0.08f), y + h * p1Y,
                    x + w * (p1X + 0.12f), y + h * (p1Y + 0.08f),
                    x + w * midX, y + h * ((p1Y + p2Y) * 0.5f + 0.08f));
                gp.AddBezier(
                    x + w * midX, y + h * ((p1Y + p2Y) * 0.5f + 0.08f),
                    x + w * (p2X - 0.10f), y + h * p2Y,
                    x + w * (p2X + 0.12f), y + h * (p2Y + 0.06f),
                    x + w + 4f, y + h * (leftY + 0.12f));
                gp.AddLine(x + w + 4f, y + h + 4f, x - 4f, y + h + 4f);
                gp.CloseFigure();

                using (SolidBrush br = new SolidBrush(fillCol))
                    g.FillPath(br, gp);
                if (!rimCol.IsEmpty && rimWidth > 0.1f)
                {
                    using (Pen rp = new Pen(rimCol, rimWidth))
                        g.DrawPath(rp, gp);
                }
            }
        }

        private static void DrawSongPavilionSilhouette(Graphics g, float cx, float baseY, float size, Color ink, Color roofGold)
        {
            if (size < 6f) return;
            using (SolidBrush br = new SolidBrush(ink))
            using (Pen gold = new Pen(Color.FromArgb(165, roofGold.R, roofGold.G, roofGold.B), Math.Max(0.7f, size * 0.055f))) // plugin-lint: allow-canvas-color
            {
                // Subtle tiered upturned Chinese eaves
                PointF[] topRoof = new PointF[]
                {
                    new PointF(cx, baseY - size * 0.98f),
                    new PointF(cx + size * 0.56f, baseY - size * 0.62f),
                    new PointF(cx + size * 0.42f, baseY - size * 0.56f),
                    new PointF(cx - size * 0.42f, baseY - size * 0.56f),
                    new PointF(cx - size * 0.56f, baseY - size * 0.62f)
                };
                PointF[] lowRoof = new PointF[]
                {
                    new PointF(cx - size * 0.40f, baseY - size * 0.46f),
                    new PointF(cx + size * 0.40f, baseY - size * 0.46f),
                    new PointF(cx + size * 0.68f, baseY - size * 0.28f),
                    new PointF(cx - size * 0.68f, baseY - size * 0.28f)
                };
                g.FillPolygon(br, topRoof);
                g.FillPolygon(br, lowRoof);
                g.DrawLine(gold, cx - size * 0.54f, baseY - size * 0.62f, cx, baseY - size * 0.98f);
                g.DrawLine(gold, cx, baseY - size * 0.98f, cx + size * 0.54f, baseY - size * 0.62f);

                // Twin slender pillars + terrace base
                float pw = Math.Max(1.0f, size * 0.08f);
                g.FillRectangle(br, cx - size * 0.30f, baseY - size * 0.30f, pw, size * 0.30f);
                g.FillRectangle(br, cx + size * 0.30f - pw, baseY - size * 0.30f, pw, size * 0.30f);
                g.FillRectangle(br, cx - size * 0.44f, baseY - size * 0.04f, size * 0.88f, Math.Max(1.2f, size * 0.09f));
            }
        }

        private static void DrawWoodcutCamelliaLeaf(
            Graphics g, float x, float y, float angleDeg, float len, float halfW,
            Brush fill, Pen outline, Pen vein)
        {
            GraphicsState st = g.Save();
            try
            {
                g.TranslateTransform(x, y);
                g.RotateTransform(angleDeg);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddBezier(0f, 0f, len * 0.24f, -halfW * 1.18f, len * 0.72f, -halfW * 0.92f, len, 0f);
                    gp.AddBezier(len, 0f, len * 0.72f, halfW * 0.92f, len * 0.24f, halfW * 1.18f, 0f, 0f);
                    gp.CloseFigure();
                    g.FillPath(fill, gp);
                    g.DrawPath(outline, gp);
                }
                g.DrawLine(vein, len * 0.04f, 0f, len * 0.88f, 0f);
                g.DrawLine(vein, len * 0.22f, 0f, len * 0.38f, -halfW * 0.54f);
                g.DrawLine(vein, len * 0.44f, 0f, len * 0.62f, -halfW * 0.48f);
                g.DrawLine(vein, len * 0.30f, 0f, len * 0.48f, halfW * 0.52f);
                g.DrawLine(vein, len * 0.54f, 0f, len * 0.72f, halfW * 0.42f);
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static void DrawCamelliaPod(Graphics g, float cx, float cy, float r, Color bodyCol, Color inkCol)
        {
            RectangleF podR = new RectangleF(cx - r, cy - r * 0.92f, r * 2f, r * 1.84f);
            using (SolidBrush br = new SolidBrush(bodyCol))
            using (Pen rim = new Pen(inkCol, Math.Max(0.95f, r * 0.09f)))
            using (SolidBrush speck = new SolidBrush(Color.FromArgb(140, inkCol.R, inkCol.G, inkCol.B))) // plugin-lint: allow-canvas-color
            {
                g.FillEllipse(br, podR);
                g.DrawEllipse(rim, podR);
                // Woodcut tri-carpellate crease lines on tea-oil nut
                g.DrawArc(rim, cx - r * 0.45f, cy - r * 0.84f, r * 0.90f, r * 1.68f, -72f, 144f);
                float d = Math.Max(1.0f, r * 0.14f);
                g.FillEllipse(speck, cx + r * 0.28f, cy + r * 0.24f, d, d);
                g.FillEllipse(speck, cx + r * 0.42f, cy - r * 0.08f, d * 0.85f, d * 0.85f);
            }
        }

        private static void DrawWoodcutCamelliaBlossom(Graphics g, float cx, float cy, float r, Color petalCol, Color stamenGold, Color inkCol)
        {
            Color petalShade = Blend(petalCol, stamenGold, 0.20f);
            using (Pen outPen = new Pen(inkCol, Math.Max(0.95f, r * 0.055f)))
            using (Pen finePen = new Pen(Color.FromArgb(125, inkCol.R, inkCol.G, inkCol.B), Math.Max(0.65f, r * 0.032f))) // plugin-lint: allow-canvas-color
            using (SolidBrush pOuter = new SolidBrush(petalShade))
            using (SolidBrush pInner = new SolidBrush(petalCol))
            using (SolidBrush goldBr = new SolidBrush(stamenGold))
            {
                // Outer ring of 6 sculpted camellia petals
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * 60f - 18f;
                    DrawBlossomPetal(g, cx, cy, ang, r * 0.98f, r * 0.48f, pOuter, outPen);
                }
                // Inner ring of 5 staggered bright ivory petals
                for (int i = 0; i < 5; i++)
                {
                    float ang = i * 72f + 14f;
                    DrawBlossomPetal(g, cx, cy, ang, r * 0.66f, r * 0.34f, pInner, finePen);
                }
                // Radiant golden stamen crown
                float coreR = r * 0.28f;
                g.FillEllipse(goldBr, cx - coreR, cy - coreR, coreR * 2f, coreR * 2f);
                g.DrawEllipse(finePen, cx - coreR, cy - coreR, coreR * 2f, coreR * 2f);
                using (Pen rayPen = new Pen(stamenGold, Math.Max(0.8f, r * 0.045f)))
                {
                    for (int i = 0; i < 10; i++)
                    {
                        double a = i * Math.PI * 2.0 / 10.0;
                        float x1 = cx + (float)Math.Cos(a) * coreR * 0.72f;
                        float y1 = cy + (float)Math.Sin(a) * coreR * 0.72f;
                        float x2 = cx + (float)Math.Cos(a) * coreR * 1.48f;
                        float y2 = cy + (float)Math.Sin(a) * coreR * 1.48f;
                        g.DrawLine(rayPen, x1, y1, x2, y2);
                        g.FillEllipse(goldBr, x2 - 1.2f, y2 - 1.2f, 2.4f, 2.4f);
                    }
                }
            }
        }

        private static void DrawBlossomPetal(Graphics g, float cx, float cy, float angleDeg, float len, float width, Brush fill, Pen stroke)
        {
            GraphicsState st = g.Save();
            try
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(angleDeg);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddBezier(0f, 0f, len * 0.25f, -width * 0.70f, len * 0.84f, -width * 0.62f, len, 0f);
                    gp.AddBezier(len, 0f, len * 0.84f, width * 0.62f, len * 0.25f, width * 0.70f, 0f, 0f);
                    gp.CloseFigure();
                    g.FillPath(fill, gp);
                    g.DrawPath(stroke, gp);
                }
            }
            finally
            {
                g.Restore(st);
            }
        }

        private static double ComputeLuminanceLocal(Color c)
        {
            return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        }

        private static float NextUnit(ref int state)
        {
            state = unchecked(state * 1664525 + 1013904223);
            return (float)(((uint)state & 0x00FFFFFFu) / 16777216.0);
        }

        private static Color Blend(Color a, Color b, float t)
        {
            float k = ClampF(t, 0f, 1f);
            int r = Math.Max(0, Math.Min(255, (int)Math.Round(a.R + (b.R - a.R) * k)));
            int g = Math.Max(0, Math.Min(255, (int)Math.Round(a.G + (b.G - a.G) * k)));
            int bl = Math.Max(0, Math.Min(255, (int)Math.Round(a.B + (b.B - a.B) * k)));
            return Color.FromArgb(255, r, g, bl); // plugin-lint: allow-canvas-color
        }

        private static Color AdjustBrightness(Color c, float factor)
        {
            int r = Math.Max(0, Math.Min(255, (int)Math.Round(c.R * factor)));
            int g = Math.Max(0, Math.Min(255, (int)Math.Round(c.G * factor)));
            int b = Math.Max(0, Math.Min(255, (int)Math.Round(c.B * factor)));
            return Color.FromArgb(c.A, r, g, b); // plugin-lint: allow-canvas-color
        }

        private static float ClampF(float v, float lo, float hi)
        {
            if (hi < lo) return lo;
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
