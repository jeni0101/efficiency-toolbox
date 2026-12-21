using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Xml;
using Toolbox.Dieline;

public static class DielineTest
{
    private static int _passed = 0;

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception("Assertion failed: " + message);
        _passed++;
    }

    private static void AuditPart(DielinePart p)
    {
        List<Tuple<Point, Point, bool>> lines = new List<Tuple<Point, Point, bool>>();
        foreach (DielinePath a in p.AllPaths())
        {
            Assert(a.Count >= 2 && a.LengthMm > 0, "empty path in " + p.Name);
            foreach (Point pt in a)
            {
                Assert(
                    pt.X >= p.Bounds.X - 0.001 &&
                    pt.Y >= p.Bounds.Y - 0.001 &&
                    pt.X <= p.Bounds.Right + 0.001 &&
                    pt.Y <= p.Bounds.Bottom + 0.001,
                    "point outside bounds in " + p.Name + ": " + pt);
            }
            for (int i = 1; i < a.Count + (a.Closed ? 1 : 0); i++)
            {
                Point u = a[i - 1];
                Point v = a[i % a.Count];
                Vector d = v - u;
                Assert(d.Length > 0.0001, "zero-length segment in " + p.Name + ": " + u);
                foreach (Tuple<Point, Point, bool> line in lines)
                {
                    Point x = line.Item1;
                    Point y = line.Item2;
                    Vector e = y - x;
                    double det = Vector.CrossProduct(d, e);
                    if (Math.Abs(det) < 1e-7)
                    {
                        if (Math.Abs(Vector.CrossProduct(d, x - u)) > 1e-6) continue;
                        double a1 = Vector.Multiply(d, x - u) / d.LengthSquared;
                        double a2 = Vector.Multiply(d, y - u) / d.LengthSquared;
                        Assert(Math.Min(1, Math.Max(a1, a2)) - Math.Max(0, Math.Min(a1, a2)) < 0.000001,
                            "segment overlap in " + p.Name + ": " + u + "->" + v + " vs " + x + "->" + y);
                    }
                    else
                    {
                        double m = Vector.CrossProduct(x - u, e) / det;
                        double n = Vector.CrossProduct(x - u, d) / det;
                        if ((a == p.Edge || line.Item3) && m > 1e-6 && m < 1 - 1e-6 && n > 1e-6 && n < 1 - 1e-6)
                            throw new Exception("segment cross in " + p.Name + ": " + u + "->" + v + " vs " + x + "->" + y);
                    }
                }
                lines.Add(Tuple.Create(u, v, a == p.Edge));
            }
        }
    }

    private static void TestCatalogAndSearch()
    {
        Console.WriteLine("[1/7] Testing 148-box catalog, factory mailer aliases, and paper presets...");
        Assert(DielineCatalog.Count == 148, "Catalog count must be 148, got " + DielineCatalog.Count);
        Assert(DielineCatalog.All.Count == 148, "Catalog.All count must be 148");
        Assert(DielineCatalog.All.Select(d => d.Id).Distinct().Count() == 148, "All 148 box IDs must be unique");
        Assert(DielineCatalog.All.Select(d => d.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 148, "All 148 box codes must be unique");
        Assert(DielineCatalog.All.Count(d => d.Code.StartsWith("HX")) == 126, "Must have 126 HX box types");
        Assert(DielineCatalog.All.Count(d => d.Code.StartsWith("N")) == 22, "Must have 22 N01..N22 box types");
        Assert(DielineCatalog.Categories.Length == 7, "Must have 7 categories");

        // Code lookup
        Assert(DielineCatalog.TryGetByCode("HX1") != null && DielineCatalog.TryGetByCode("HX1").Id == 1, "HX1 lookup");
        Assert(DielineCatalog.TryGetByCode("hx24") != null && DielineCatalog.TryGetByCode("hx24").Id == 24, "hx24 case-insensitive lookup");
        Assert(DielineCatalog.TryGetByCode("N01") != null && DielineCatalog.TryGetByCode("N01").Id == 201, "N01 lookup");
        Assert(DielineCatalog.TryGetByCode("n9") != null && DielineCatalog.TryGetByCode("n9").Id == 209, "n9 shorthand lookup");
        Assert(DielineCatalog.TryGetByCode("N15") != null && DielineCatalog.TryGetByCode("N15").Id == 215 && DielineCatalog.TryGetByCode("N15").Group == "飞机盒", "N15 factory mailer lookup");
        Assert(DielineCatalog.TryGetByCode("N22") != null && DielineCatalog.TryGetByCode("N22").Id == 222 && DielineCatalog.TryGetByCode("N22").Group == "飞机盒", "N22 factory mailer lookup");

        // Alias / NL resolution
        Assert(DielineCatalog.ResolveBestMatch("飞机盒").Code == "HX24", "飞机盒 -> HX24");
        Assert(DielineCatalog.ResolveBestMatch("厂用飞机盒").Code == "N15", "厂用飞机盒 -> N15");
        Assert(DielineCatalog.ResolveBestMatch("双壁飞机盒").Code == "N15", "双壁飞机盒 -> N15");
        Assert(DielineCatalog.ResolveBestMatch("三面双壁飞机盒").Code == "N16", "三面双壁飞机盒 -> N16");
        Assert(DielineCatalog.ResolveBestMatch("双插耳飞机盒").Code == "N17", "双插耳飞机盒 -> N17");
        Assert(DielineCatalog.ResolveBestMatch("无胶飞机盒").Code == "N18", "无胶飞机盒 -> N18");
        Assert(DielineCatalog.ResolveBestMatch("防撞飞机盒").Code == "N19", "防撞飞机盒 -> N19");
        Assert(DielineCatalog.ResolveBestMatch("中空飞机盒").Code == "N19", "中空飞机盒 -> N19");
        Assert(DielineCatalog.ResolveBestMatch("手提飞机盒").Code == "N20", "手提飞机盒 -> N20");
        Assert(DielineCatalog.ResolveBestMatch("防盗飞机盒").Code == "N21", "防盗飞机盒 -> N21");
        Assert(DielineCatalog.ResolveBestMatch("易撕飞机盒").Code == "N22", "易撕飞机盒 -> N22");
        Assert(DielineCatalog.ResolveBestMatch("双插盒").Code == "HX1", "双插盒 -> HX1");
        Assert(DielineCatalog.ResolveBestMatch("反插盒").Code == "HX1", "反插盒 -> HX1");
        Assert(DielineCatalog.ResolveBestMatch("正插盒").Code == "HX2", "正插盒 -> HX2");
        Assert(DielineCatalog.ResolveBestMatch("天地盒").Code == "HX39", "天地盒 -> HX39");
        Assert(DielineCatalog.ResolveBestMatch("扣底盒").Code == "HX7", "扣底盒 -> HX7");
        Assert(DielineCatalog.ResolveBestMatch("自动底盒").Code == "HX8", "自动底盒 -> HX8");
        Assert(DielineCatalog.ResolveBestMatch("抽屉盒").Code == "N02", "抽屉盒 -> N02");
        Assert(DielineCatalog.ResolveBestMatch("电商盒").Code == "N01", "电商盒 -> N01");
        Assert(DielineCatalog.ResolveBestMatch("开放画板").Code == "N09", "开放画板 -> N09");
        Assert(DielineCatalog.ResolveBestMatch("带开窗的包装盒").Code == "N10", "带开窗的包装盒 -> N10");
        Assert(DielineCatalog.ResolveBestMatch("手提盒").Code == "HX12", "手提盒 -> HX12");
        Assert(DielineCatalog.ResolveBestMatch("手提袋").Code == "HX9", "手提袋 -> HX9");

        // Search ranking: "飞机盒" includes all N15..N22 + HX17..HX24 etc., with HX24 and N15 at top
        List<DielineDesign> mailers = DielineCatalog.Search("飞机盒");
        Assert(mailers.Count >= 20, "Search('飞机盒') should return >= 20 variants, got " + mailers.Count);
        Assert(mailers[0].Code == "HX24" && mailers[1].Code == "N15", "Search('飞机盒') should rank HX24 & N15 top-2, got " + mailers[0].Code + "," + mailers[1].Code);
        Assert(DielineCatalog.Search("N01").Count == 1 && DielineCatalog.Search("N01")[0].Id == 201, "Search('N01') exact");
        Assert(DielineCatalog.Search("", "新款与开放").Count == 14, "Category filter 新款与开放 = 14");
        Assert(DielineCatalog.Search("", "飞机盒").Count == 20, "Category filter 飞机盒 = 20 (12 original + 8 factory N15..N22)");

        // Visible field metadata
        DielineFieldSpec[] hx1Fields = DielineCatalog.Get(1).GetVisibleFields();
        Assert(hx1Fields.Any(f => f.Key == "L") && hx1Fields.Any(f => f.Key == "W") && hx1Fields.Any(f => f.Key == "H"), "HX1 L/W/H fields");
        Assert(hx1Fields.Any(f => f.Key == "Tuck") && hx1Fields.Any(f => f.Key == "Glue"), "HX1 Tuck/Glue fields");
        DielineFieldSpec[] n09Fields = DielineCatalog.Get(209).GetVisibleFields();
        Assert(!n09Fields.Any(f => f.Key == "H") && !n09Fields.Any(f => f.Key == "WinW"), "N09 hides H and Window fields");

        // Paper presets (including SLQMF factory corrugated presets)
        PaperPreset preset;
        Assert(PaperPreset.TryResolve("灰板", out preset) && Math.Abs(preset.ThicknessMm - 2.0) < 0.001, "灰板 = 2.0mm");
        Assert(PaperPreset.TryResolve("三层E瓦", out preset) && Math.Abs(preset.ThicknessMm - 1.5) < 0.001, "三层E瓦 = 1.5mm");
        Assert(PaperPreset.TryResolve("350对裱", out preset) && Math.Abs(preset.ThicknessMm - 1.2) < 0.001, "350对裱 = 1.2mm");
        Assert(PaperPreset.TryResolve("五层瓦2.5", out preset) && Math.Abs(preset.ThicknessMm - 2.5) < 0.001, "五层瓦2.5 = 2.5mm");
        Assert(PaperPreset.TryResolve("五层瓦3.5", out preset) && Math.Abs(preset.ThicknessMm - 3.5) < 0.001, "五层瓦3.5 = 3.5mm");
        Assert(PaperPreset.TryResolve("白卡", out preset) && Math.Abs(preset.ThicknessMm - 0.35) < 0.001, "白卡 = 0.35mm");
        Assert(PaperPreset.FindIndexByThickness(2.0) > 0, "FindIndexByThickness(2.0) > 0");
        Assert(PaperPreset.FindIndexByThickness(1.2) > 0, "FindIndexByThickness(1.2) > 0");

        // Clean max-2-decimal FormatMm vs full-precision FormatCoord
        Assert(DielineNet.FormatMm(208.3424) == "208.34", "FormatMm rounds to max 2 decimals");
        Assert(DielineNet.FormatMm(208.001) == "208", "FormatMm strips trailing zeros");
        Assert(DielineNet.FormatCoord(208.3424) == "208.3424", "FormatCoord preserves 4-decimal vector precision");
    }

    private static void TestAll296GeometryCases()
    {
        Console.WriteLine("[2/7] Running 296 geometry tests (148 default + 148 resized)...");
        int defaultOk = 0;
        int resizedOk = 0;

        foreach (DielineDesign d in DielineCatalog.All)
        {
            // Default sample test (production water-gaps enabled by default!)
            DielineSpec s = d.CreateSample();
            DielineNet n = new DielineNet(s);
            Assert(n.Width > 0 && n.Height > 0, d.Code + " default bounds > 0");
            Assert(n.Parts.Count >= 1, d.Code + " default parts >= 1");
            Assert(n.CutLength > 0, d.Code + " default cut length > 0");
            foreach (DielinePart p in n.Parts) AuditPart(p);
            defaultOk++;

            // Resized (+10% L/W/H) test
            DielineSpec alt = d.CreateSample();
            alt.L *= 1.1;
            alt.W *= 1.1;
            alt.H *= 1.1;
            DielineNet m = new DielineNet(alt);
            Assert(m.Width > 0 && m.Height > 0, d.Code + " resized bounds > 0");
            foreach (DielinePart p in m.Parts) AuditPart(p);
            resizedOk++;
        }

        Assert(defaultOk == 148, "All 148 default cases passed");
        Assert(resizedOk == 148, "All 148 resized cases passed");

        // Exact precision regression checks
        DielineSpec tuck = DielineCatalog.Get(1).CreateSample();
        tuck.L = 80; tuck.W = 45; tuck.H = 140;
        DielineNet box = new DielineNet(tuck);
        Assert(Math.Abs(box.Width - 265.0) < 0.0001 && Math.Abs(box.Height - 262.0) < 0.0001,
            "HX1 exact dimensions expected 265x262, got " + box.Width + "x" + box.Height);

        DielineSpec canvas = DielineCatalog.Get(209).CreateSample();
        canvas.L = 170; canvas.W = 95;
        DielineNet canvasNet = new DielineNet(canvas);
        Assert(Math.Abs(canvasNet.Width - 170.0) < 0.0001 && Math.Abs(canvasNet.Height - 95.0) < 0.0001,
            "N09 percent contour scaling expected 170x95");

        // Dimension basis (Centerline / Inner / Outer) compensation check
        DielineSpec sCenter = DielineCatalog.Get(1).CreateSample();
        sCenter.L = 100; sCenter.W = 50; sCenter.H = 150; sCenter.Board = 1.0; sCenter.Basis = 0;
        DielineSpec sInner = sCenter.Clone(); sInner.Basis = 1;
        DielineSpec sOuter = sCenter.Clone(); sOuter.Basis = 2;
        DielineNet nCenter = new DielineNet(sCenter);
        DielineNet nInner = new DielineNet(sInner);
        DielineNet nOuter = new DielineNet(sOuter);
        Assert(nInner.Width > nCenter.Width && nCenter.Width > nOuter.Width, "Inner > Centerline > Outer unfolded width");
        Assert(Math.Abs((nInner.Width - nCenter.Width) - 4.0) < 0.001, "4 panels * +1mm thickness = +4mm width");
        Assert(Math.Abs((nCenter.Width - nOuter.Width) - 4.0) < 0.001, "4 panels * -1mm thickness = -4mm width");
    }

    private static void TestProductionCraftAndFactoryMailers()
    {
        Console.WriteLine("[3/7] Testing production water-gaps (水口), oblong slots, reverse crease, and N15..N22...");

        // 1. Auto calculation helpers
        Assert(Math.Abs(DielineSpec.ComputeAutoReliefGap(0.5) - 0.8) < 0.001, "Auto relief 0.5mm board = 0.8mm");
        Assert(Math.Abs(DielineSpec.ComputeAutoReliefGap(1.5) - 2.2) < 0.11, "Auto relief 1.5mm board ~ 2.2/2.3mm");
        Assert(Math.Abs(DielineSpec.ComputeAutoReliefGap(3.0) - 4.5) < 0.001, "Auto relief 3.0mm board = 4.5mm");
        Assert(Math.Abs(DielineSpec.ComputeAutoSlotWidth(1.5) - 2.7) < 0.001, "Auto slot width 1.5mm board = 2.7mm");

        // 2. Water-gap actually changes perimeter geometry on HX1 & HX24 & N15
        DielineSpec hx1Relief = DielineCatalog.Get(1).CreateSample();
        hx1Relief.EnableRelief = true;
        hx1Relief.ReliefGap = 2.0;
        DielineSpec hx1NoRelief = hx1Relief.Clone();
        hx1NoRelief.EnableRelief = false;
        DielineNet netHx1With = new DielineNet(hx1Relief);
        DielineNet netHx1Without = new DielineNet(hx1NoRelief);
        Assert(netHx1With.Parts[0].Edge.Count > netHx1Without.Parts[0].Edge.Count,
            "HX1 with water-gap must have extra notch vertices (" + netHx1With.Parts[0].Edge.Count + " vs " + netHx1Without.Parts[0].Edge.Count + ")");
        Assert(netHx1With.FoldLength < netHx1Without.FoldLength,
            "HX1 fold lines must be cleanly inset from water-gap notches");

        // 3. True oblong lock slots on HX24 and N15 (closed multi-vertex rounded slots, NOT 2-point slits)
        DielineSpec n15Spec = DielineCatalog.Get(215).CreateSample();
        n15Spec.EnableRelief = true;
        n15Spec.ReliefGap = 2.5;
        n15Spec.SlotWidth = 3.0;
        n15Spec.EnableReverseCrease = true;
        DielineNet n15 = new DielineNet(n15Spec);
        DielinePart n15Part = n15.Parts[0];
        AuditPart(n15Part);
        // N15 must have: outer perimeter + 2 vertical floor slots + 2 front-bottom horizontal slots + 2 flank slots + U-hole + center tongue cut + bottom crescent slot!
        Assert(n15Part.Cuts.Count >= 9, "N15 must contain full factory lock cutouts (slots, U-finger, tongue, crescent), got " + n15Part.Cuts.Count);
        Assert(n15Part.ReverseFolds.Count >= 3, "N15 with EnableReverseCrease must emit front + left/right roll-over reverse creases, got " + n15Part.ReverseFolds.Count);
        Assert(n15.ReverseFoldLength > 100, "N15 reverse fold length > 100mm");

        // Verify N15..N22 with both EnableRelief=true/false and EnableReverseCrease=true/false
        for (int boxId = 215; boxId <= 222; boxId++)
        {
            DielineSpec baseSpec = DielineCatalog.Get(boxId).CreateSample();
            foreach (bool relief in new[] { true, false })
            {
                foreach (bool rev in new[] { false, true })
                {
                    DielineSpec testSpec = baseSpec.Clone();
                    testSpec.EnableRelief = relief;
                    testSpec.EnableReverseCrease = rev;
                    DielineNet built = new DielineNet(testSpec);
                    foreach (DielinePart part in built.Parts) AuditPart(part);
                    if (rev)
                        Assert(built.ReverseFoldLength > 0, DielineCatalog.Get(boxId).Code + " reverse crease enabled must emit ReverseFolds");
                    else
                        Assert(built.ReverseFoldLength == 0, DielineCatalog.Get(boxId).Code + " reverse crease disabled must have 0 ReverseFolds");
                }
            }
        }

        // N22 must include both tear lines and glue guide strips
        DielineNet n22 = new DielineNet(DielineCatalog.Get(222).CreateSample());
        Assert(n22.TearLength > 100 && n22.GuideLength > 100, "N22 must emit zipper tear lines and dual glue guide strips");

        // ReverseCrease layer export check (SVG / DXF / PDF / WorkOrder)
        string n15Svg = DielineExporter.BuildSvg(n15, false);
        Assert(n15Svg.Contains("id='ReverseCrease'") && n15Svg.Contains("#9333EA"), "SVG contains ReverseCrease purple layer");
        string n15CheckSvg = DielineExporter.BuildSvg(n15, true);
        Assert(n15CheckSvg.Contains("水口") && n15CheckSvg.Contains("反压线"), "Check SVG annotates craft parameters");
        string n15Dxf = DielineExporter.BuildDxf(n15);
        Assert(n15Dxf.Contains("ReverseCrease"), "DXF contains ReverseCrease layer");
        string n15Pdf = Encoding.ASCII.GetString(DielineExporter.BuildPdf(n15));
        Assert(n15Pdf.Contains("/Separation /ReverseCrease"), "PDF contains /Separation /ReverseCrease spot color");
        string n15Wo = DielineExporter.BuildWorkOrderText(n15, n15Spec, n15.Design);
        Assert(n15Wo.Contains("水口/避位槽") && n15Wo.Contains("实体锁槽宽") && n15Wo.Contains("反压线 开启"), "Work order lists production craft specs");

        // 4. SLQMF HX7 Interlocking Snap-Lock Bottom (上翻盖下别底) & Annotations
        DielineSpec hx7 = DielineCatalog.Get(7).CreateSample();
        hx7.L = 300; hx7.W = 200; hx7.H = 80; hx7.Board = 0.42; hx7.Basis = 1;
        hx7.Glue = 20; hx7.Tuck = 20; hx7.LockSlit = 8; hx7.Ear = 50;
        hx7.FootH = 20; hx7.FootW = 35;
        foreach (int topPos in new[] { 0, 1 })
        {
            foreach (int botPos in new[] { 0, 1 })
            {
                foreach (int dbl in new[] { 0, 1, 2 })
                {
                    DielineSpec variant = hx7.Clone();
                    variant.TopPanelPos = topPos;
                    variant.BottomMainPos = botPos;
                    variant.BottomDoubleLock = dbl;
                    DielineNet built = new DielineNet(variant);
                    foreach (DielinePart part in built.Parts) AuditPart(part);
                    // Verify key SLQMF annotations exist with valid mm bounds
                    List<DielineAnnotation> anns = built.Parts[0].Annotations;
                    Assert(anns.Any(a => a.ParamKey == "L") && anns.Any(a => a.ParamKey == "W") && anns.Any(a => a.ParamKey == "H"), "HX7 L/W/H annotations");
                    Assert(anns.Any(a => a.ParamKey == "Glue") && anns.Any(a => a.ParamKey == "Tuck") && anns.Any(a => a.ParamKey == "LockSlit") && anns.Any(a => a.ParamKey == "Ear"), "HX7 Glue/Tuck/LockSlit/Ear annotations");
                    Assert(anns.Any(a => a.ParamKey == "FootW") && anns.Any(a => a.ParamKey == "FootH") && anns.Any(a => a.ParamKey == "BottomMainPos"), "HX7 FootW/FootH/BottomMainPos annotations");
                    foreach (DielineAnnotation ann in anns)
                    {
                        Assert(!double.IsNaN(ann.P1.X) && !double.IsNaN(ann.P2.Y) && !double.IsNaN(ann.LabelAnchor.X), "Annotation coordinates valid");
                        if (!ann.HighlightBounds.IsEmpty)
                        {
                            Assert(ann.HighlightBounds.Left >= -25 && ann.HighlightBounds.Top >= -25
                                && ann.HighlightBounds.Right <= built.Width + 25 && ann.HighlightBounds.Bottom <= built.Height + 25,
                                "HighlightBounds must be properly offset into sheet space: " + ann.ParamKey + " " + ann.HighlightBounds);
                        }
                    }
                }
            }
        }

        // Verify HX7 BottomMainPos 0 ("下一") vs 1 ("下三") semantics & 3D interlocking geometry!
        // BottomMainPos=0: Panel 1 (left) is 底部大片, Panel 3 (right) is 锁底插片 (FootW/FootH).
        // BottomMainPos=1: Panel 3 (right) is 底部大片, Panel 1 (left) is 锁底插片 (FootW/FootH).
        DielineNet hx7Pos0 = new DielineNet(hx7);
        DielineSpec hx7Pos1Spec = hx7.Clone(); hx7Pos1Spec.BottomMainPos = 1;
        DielineNet hx7Pos1 = new DielineNet(hx7Pos1Spec);
        Assert(hx7Pos0.Parts[0].Annotations.First(a => a.ParamKey == "BottomMainPos").HighlightBounds.Left
             < hx7Pos1.Parts[0].Annotations.First(a => a.ParamKey == "BottomMainPos").HighlightBounds.Left,
            "BottomMainPos 0 (下一) places 底部大片 on Panel 1, and 1 (下三) places 底部大片 on Panel 3");
        Assert(hx7Pos0.Parts[0].Annotations.First(a => a.ParamKey == "FootW").HighlightBounds.Left
             > hx7Pos1.Parts[0].Annotations.First(a => a.ParamKey == "FootW").HighlightBounds.Left,
            "Switching BottomMainPos 0->1 mirrors 锁底插片 (FootW) from Panel 3 to Panel 1");

        // Verify 3D interlocking invariants & tubular orientation logic across key 135x80x40 + square + tiny lock-bottom cases
        double oL, oW, oH;
        DielineSpec.ComputeTubularOrientation(135, 80, 40, 0, out oL, out oW, out oH);
        Assert(oL == 80 && oW == 40 && oH == 135, "135x80x40 standing lock-bottom orientation = 80x40 bottom, H=135");
        Assert(DielineSpec.DetectTubularOrientationMode(80, 40, 135) == 0, "Detect standing mode");
        DielineSpec.ComputeTubularOrientation(135, 80, 40, 1, out oL, out oW, out oH);
        Assert(oL == 135 && oW == 40 && oH == 80, "135x80x40 landscape lock-bottom orientation = 135x40 bottom, H=80");
        Assert(DielineSpec.DetectTubularOrientationMode(135, 40, 80) == 1, "Detect landscape mode");
        DielineSpec.ComputeTubularOrientation(135, 80, 40, 2, out oL, out oW, out oH);
        Assert(oL == 135 && oW == 80 && oH == 40, "135x80x40 flat lock-bottom orientation = 135x80 bottom, H=40");
        Assert(DielineSpec.DetectTubularOrientationMode(135, 80, 40) == 2, "Detect flat mode");

        double[,] snapCases = new double[,]
        {
            { 80, 40, 135 },
            { 135, 40, 80 },
            { 135, 80, 40 },
            { 80, 80, 120 },
            { 30, 20, 50 }
        };
        for (int ci = 0; ci < snapCases.GetLength(0); ci++)
        {
            double cL = snapCases[ci, 0], cW = snapCases[ci, 1], cH = snapCases[ci, 2];
            // Side flaps must NEVER collide in center of box (2 * sideDepth < L), even on square L==W
            double sd = DielineSpec.ComputeSnapLockSideDepth(cL, cW);
            Assert(sd * 2.0 < cL - 0.1, "Snap-lock side flaps never collide for " + cL + "x" + cW + " (2*sideDepth=" + (sd * 2) + ")");
            double fw = DielineSpec.ComputeAutoFootW(cL, cW);
            Assert(fw > 0 && fw < sd, "Auto FootW strictly engages behind side wing for " + cL + "x" + cW);

            foreach (int pos in new[] { 0, 1 })
            {
                foreach (int dbl in new[] { 0, 1, 2 })
                {
                    DielineSpec sc = DielineCatalog.Get(7).CreateSample();
                    sc.L = cL; sc.W = cW; sc.H = cH;
                    sc.Tuck = Math.Min(sc.Tuck, cH * 0.35);
                    sc.Glue = Math.Min(sc.Glue, cW * 0.45);
                    sc.BottomMainPos = pos;
                    sc.BottomDoubleLock = dbl;
                    DielineNet sn = new DielineNet(sc);
                    foreach (DielinePart part in sn.Parts) AuditPart(part);
                    // Water-gap on 0.5mm card must stay proportional (~0.8mm), NOT inflated to ~4mm
                    DielineAnnotation wgAnn = sn.Parts[0].Annotations.FirstOrDefault(a => a.ParamKey == "ReliefGap");
                    Assert(wgAnn != null && wgAnn.ValueMm <= 1.2, "Auto water-gap on 0.5mm card stays <= 1.2mm, got " + (wgAnn != null ? wgAnn.ValueMm : -1));
                }
            }
        }

        // Flat lock-bottom orientation warning check (135x80x40 warns; 80x40x135 & 135x40x80 clean!)
        DielineSpec flatLock = DielineCatalog.Get(7).CreateSample();
        flatLock.L = 135; flatLock.W = 80; flatLock.H = 40;
        DielineCheckReport flatRep = DielineCheck.Inspect(flatLock);
        Assert(flatRep.IsValid && flatRep.Issues.Any(i => i.Code == "FLAT_LOCK_BOTTOM_ORIENTATION"),
            "Flat 135x80x40 lock-bottom triggers FLAT_LOCK_BOTTOM_ORIENTATION warning");

        DielineSpec standingLock = flatLock.Clone();
        standingLock.L = 80; standingLock.W = 40; standingLock.H = 135;
        DielineCheckReport standRep = DielineCheck.Inspect(standingLock);
        Assert(standRep.IsValid && !standRep.Issues.Any(i => i.Code == "FLAT_LOCK_BOTTOM_ORIENTATION"),
            "Standing 80x40x135 lock-bottom has ZERO orientation warning");

        // 5. SLQMF Mailer Variables (飞机盒12) on N15 & HX24 + Annotations
        DielineSpec n15Slq = DielineCatalog.Get(215).CreateSample();
        n15Slq.L = 455; n15Slq.W = 135; n15Slq.H = 35; n15Slq.Board = 1.5;
        n15Slq.SlotWidth = 3; n15Slq.Gap = 5; n15Slq.Slot = 5;
        n15Slq.FoldFlap = 34; n15Slq.TabH = 3; n15Slq.TabW = 60;
        n15Slq.SideEar = 45; n15Slq.LidEar = 30; n15Slq.Bevel = 25;
        DielineNet n15SlqNet = new DielineNet(n15Slq);
        foreach (DielinePart part in n15SlqNet.Parts) AuditPart(part);
        string[] mailerKeys = new string[] { "L", "W", "H", "SlotWidth", "Gap", "FoldFlap", "TabH", "TabW", "SideEar", "LidEar", "Bevel", "ReliefGap" };
        foreach (string mk in mailerKeys)
            Assert(n15SlqNet.Parts[0].Annotations.Any(a => a.ParamKey == mk), "N15 annotation missing: " + mk);

        // Classic HX24 with SLQMF mailer variables
        DielineSpec hx24Slq = DielineCatalog.Get(24).CreateSample();
        hx24Slq.FoldFlap = 50; hx24Slq.TabH = 4; hx24Slq.TabW = 55; hx24Slq.SideEar = 42; hx24Slq.LidEar = 48; hx24Slq.Bevel = 18;
        DielineNet hx24SlqNet = new DielineNet(hx24Slq);
        foreach (DielinePart part in hx24SlqNet.Parts) AuditPart(part);
        foreach (string mk in mailerKeys)
            Assert(hx24SlqNet.Parts[0].Annotations.Any(a => a.ParamKey == mk), "HX24 annotation missing: " + mk);

        // Every single one of the 148 boxes must emit non-empty baseline annotations
        foreach (DielineDesign d in DielineCatalog.All)
        {
            DielineNet built = new DielineNet(d.CreateSample());
            Assert(built.Parts[0].Annotations.Count >= 2, d.Code + " must emit baseline annotations");
        }
    }

    private static void TestCheckerAndValidation()
    {
        Console.WriteLine("[4/7] Testing parameter/geometry conflict checks and craft warnings...");
        DielineSpec badCustom = DielineCatalog.Get(1).CreateSample();
        badCustom.Custom = "折 0,0 9000,9000";
        DielineNet failedNet;
        string err;
        Assert(!DielineNet.TryBuild(badCustom, out failedNet, out err) && !string.IsNullOrEmpty(err), "Out-of-bounds custom line rejected");

        DielineCheckReport badReport = DielineCheck.Inspect(badCustom);
        Assert(!badReport.IsValid && badReport.ErrorCount == 1, "Inspect reports error on invalid custom line");
        Assert(badReport.Disclaimer == DielineCatalog.SamplingDisclaimer, "Disclaimer text preserved");

        // Disabled relief warning
        DielineSpec noRelief = DielineCatalog.Get(215).CreateSample();
        noRelief.EnableRelief = false;
        DielineCheckReport noReliefRep = DielineCheck.Inspect(noRelief);
        Assert(noReliefRep.IsValid && noReliefRep.Issues.Any(i => i.Code == "RELIEF_DISABLED"), "Disabled relief triggers RELIEF_DISABLED warning");

        // Narrow relief & narrow slot warnings
        DielineSpec tightCraft = DielineCatalog.Get(215).CreateSample();
        tightCraft.Board = 2.0;
        tightCraft.ReliefGap = 1.0; // < Board
        tightCraft.SlotWidth = 1.5; // < 1.15 * Board
        tightCraft.Slot = 2.2;      // < 1.35 * Board
        DielineCheckReport tightRep = DielineCheck.Inspect(tightCraft);
        Assert(tightRep.IsValid, "Tight craft still valid geometry");
        Assert(tightRep.Issues.Any(i => i.Code == "RELIEF_TOO_NARROW"), "RELIEF_TOO_NARROW warning");
        Assert(tightRep.Issues.Any(i => i.Code == "SLOT_TOO_NARROW"), "SLOT_TOO_NARROW warning");
        Assert(tightRep.Issues.Any(i => i.Code == "BRIDGE_TIGHT"), "BRIDGE_TIGHT warning");

        DielineSpec halfBox = DielineCatalog.Get(32).CreateSample();
        DielineCheckReport halfReport = DielineCheck.Inspect(halfBox);
        Assert(halfReport.IsValid && halfReport.HasWarnings, "Half-piece HX32 triggers warning");
        Assert(halfReport.Issues.Any(i => i.Code == "HALF_PIECE"), "HALF_PIECE issue present");

        // Tight window margin warning
        DielineSpec tightWin = DielineCatalog.Get(1).CreateSample();
        tightWin.WinW = tightWin.L - 6;
        tightWin.WinH = 40;
        DielineCheckReport winReport = DielineCheck.Inspect(tightWin);
        Assert(winReport.IsValid && winReport.Issues.Any(i => i.Code == "WINDOW_MARGIN_TIGHT"), "Tight window margin warning");

        // Window outside face rejected
        DielineSpec badWin = DielineCatalog.Get(1).CreateSample();
        badWin.WinW = badWin.L + 10;
        badWin.WinH = 40;
        Assert(!DielineNet.TryBuild(badWin, out failedNet, out err), "Oversized window rejected");
    }

    private static void TestJsonRoundTrip()
    {
        Console.WriteLine("[5/7] Testing JSON save/restore round-trip (all 148 boxes + custom/craft features)...");
        foreach (DielineDesign d in DielineCatalog.All)
        {
            DielineSpec orig = d.CreateSample();
            string json = DielineExporter.SerializeSpecJson(orig);
            DielineSpec restored = DielineExporter.DeserializeSpecJson(json);
            Assert(restored.Id == orig.Id && Math.Abs(restored.L - orig.L) < 0.0001 && Math.Abs(restored.W - orig.W) < 0.0001 && Math.Abs(restored.H - orig.H) < 0.0001 && restored.EnableRelief == orig.EnableRelief,
                d.Code + " JSON round-trip mismatch");
        }

        // Custom craft + window + lines round-trip
        DielineSpec customBox = DielineCatalog.Get(215).CreateSample();
        customBox.ReliefGap = 3.0;
        customBox.SlotWidth = 3.2;
        customBox.EnableReverseCrease = true;
        customBox.WinW = 80;
        customBox.WinH = 50;
        customBox.OffsetX = 10;
        customBox.OffsetY = -5;
        string customJson = DielineExporter.SerializeSpecJson(customBox);
        DielineSpec customRestored = DielineExporter.DeserializeSpecJson(customJson);
        Assert(Math.Abs(customRestored.ReliefGap - 3.0) < 0.001 && Math.Abs(customRestored.SlotWidth - 3.2) < 0.001 && customRestored.EnableReverseCrease,
            "Craft fields JSON round-trip");

        // Open canvas custom outer contour round-trip
        DielineSpec open = DielineCatalog.Get(209).CreateSample();
        string openJson = DielineExporter.SerializeSpecJson(open);
        DielineSpec openRestored = DielineExporter.DeserializeSpecJson(openJson);
        Assert(openRestored.Id == 209 && openRestored.Custom.Contains("外 "), "Open canvas contour JSON round-trip");

        // Legacy standalone JSON backward compatibility (without new craft fields -> EnableRelief stays default true)
        string standaloneJson = "{\"Style\":4,\"Id\":24,\"WinW\":0,\"WinH\":0,\"OffsetX\":0,\"OffsetY\":0,\"Rows\":2,\"Cols\":3,\"Custom\":null,\"L\":300,\"W\":200,\"H\":60,\"Board\":1.5,\"Basis\":0,\"Glue\":15,\"Tuck\":22,\"Ear\":0,\"Radius\":8,\"Finger\":16,\"Gap\":0.8,\"Slot\":4,\"Wrap\":16,\"Hole\":28,\"Lock\":6}";
        DielineSpec legacy = DielineExporter.DeserializeSpecJson(standaloneJson);
        Assert(legacy.Id == 24 && Math.Abs(legacy.L - 300) < 0.001 && legacy.EnableRelief == true && legacy.ReliefGap == 0, "Legacy JSON backward compatibility");
    }

    private static void TestExports(string tempRoot)
    {
        Console.WriteLine("[6/7] Testing SVG, DXF, PDF spot-color, work-order, and check-SVG export (all 148 boxes)...");

        foreach (DielineDesign d in DielineCatalog.All)
        {
            DielineSpec s = d.CreateSample();
            DielineNet n = new DielineNet(s);

            string svg = DielineExporter.BuildSvg(n, false);
            XmlDocument xml = new XmlDocument();
            xml.LoadXml(svg);
            Assert(xml.DocumentElement.GetAttribute("width") == DielineNet.FormatCoord(n.Width + 4) + "mm", d.Code + " SVG width");
            Assert(svg.Contains("id='CutContour'"), d.Code + " SVG CutContour layer");

            string checkSvg = DielineExporter.BuildSvg(n, true);
            XmlDocument checkXml = new XmlDocument();
            checkXml.LoadXml(checkSvg);
            Assert(checkSvg.Contains("id='Dimensions'"), d.Code + " Check SVG Dimensions layer");

            string dxf = DielineExporter.BuildDxf(n);
            Assert(dxf.Contains("AC1015") && dxf.Contains("$INSUNITS") && dxf.Contains("LWPOLYLINE") && dxf.Contains("EOF"), d.Code + " DXF structure");

            byte[] pdfBytes = DielineExporter.BuildPdf(n);
            string pdfText = Encoding.ASCII.GetString(pdfBytes);
            Assert(pdfText.StartsWith("%PDF-1.4") && pdfText.Contains("/Separation /CutContour") && pdfText.Contains("/Separation /Crease") && pdfText.Contains("/Separation /Perf") && pdfText.Contains("/Separation /GlueGuide") && pdfText.Contains("%%EOF"),
                d.Code + " PDF spot colors");

            string workOrder = DielineExporter.BuildWorkOrderText(n, s, d);
            Assert(workOrder.Contains(DielineCatalog.SamplingDisclaimer), d.Code + " work order disclaimer");
        }

        string exportDir = Path.Combine(tempRoot, "exports");
        int[] diskIds = new int[] { 1, 10, 24, 32, 37, 39, 76, 111, 201, 202, 206, 209, 210, 213, 215, 216, 217, 218, 219, 220, 221, 222 };
        foreach (int boxId in diskIds)
        {
            DielineDesign d = DielineCatalog.Get(boxId);
            DielineSpec s = d.CreateSample();
            if (boxId == 215) s.EnableReverseCrease = true;
            DielineExportResult res = DielineExporter.ExportDetailed(exportDir, s, DielineExportOptions.FromMode(DielineExportMode.All));
            Assert(Directory.Exists(res.OutputDirectory), d.Code + " export dir created");
            Assert(File.Exists(res.SvgPath), d.Code + " SVG file written");
            Assert(File.Exists(res.DxfPath), d.Code + " DXF file written");
            Assert(File.Exists(res.PdfPath), d.Code + " PDF file written");
            Assert(File.Exists(res.CheckSvgPath), d.Code + " Check SVG file written");
            Assert(File.Exists(res.WorkOrderPath), d.Code + " Work order file written");
            Assert(File.Exists(res.JsonPath), d.Code + " JSON file written");
            Assert(res.WrittenFiles.Count == 6, d.Code + " wrote 6 files");

            if (boxId == 201 || boxId == 222)
            {
                string svgText = File.ReadAllText(res.SvgPath, Encoding.UTF8);
                Assert(svgText.Contains("id='Perf'") && svgText.Contains("id='GlueGuide'"), d.Code + " has Perf and GlueGuide layers");
            }
            if (boxId == 32 || boxId == 10)
            {
                string wo = File.ReadAllText(res.WorkOrderPath, Encoding.UTF8);
                Assert(wo.Contains("半片结构"), d.Code + " work order has half-piece reminder");
            }
        }

        DielineSpec s24 = DielineCatalog.Get(24).CreateSample();
        DielineExportOptions dxfOnly = DielineExportOptions.FromMode(DielineExportMode.DxfOnly);
        DielineExportResult res2 = DielineExporter.ExportDetailed(exportDir, s24, dxfOnly);
        Assert(res2.OutputDirectory.EndsWith("_2"), "AutoSuffix appended _2 on collision");
        Assert(res2.DxfPath != null && File.Exists(res2.DxfPath), "DXF-only mode wrote DXF");
        Assert(res2.SvgPath == null && res2.PdfPath == null, "DXF-only mode skipped SVG and PDF");
        Assert(File.Exists(res2.CheckSvgPath) && File.Exists(res2.WorkOrderPath) && File.Exists(res2.JsonPath), "DXF-only still writes check SVG, work order, JSON");
    }

    private static void TestUserLibrary(string tempRoot)
    {
        Console.WriteLine("[7/7] Testing DielineUserLibrary persistence (favorites, recents, custom templates)...");
        string libPath = Path.Combine(tempRoot, "dieline_library_test.json");
        if (File.Exists(libPath)) File.Delete(libPath);

        DielineUserLibrary lib = new DielineUserLibrary(libPath);
        Assert(lib.GetFavorites().Count == 0 && lib.GetRecentBoxes().Count == 0 && lib.GetTemplates().Count == 0, "Fresh library starts empty");

        Assert(lib.ToggleFavorite("N15") == true, "Favorite N15 on");
        Assert(lib.ToggleFavorite(39) == true, "Favorite HX39 by ID on");
        Assert(lib.IsFavorite("n15") && lib.IsFavorite(39), "IsFavorite case-insensitive & ID");
        Assert(lib.ToggleFavorite("N15") == false && !lib.IsFavorite("N15"), "ToggleFavorite N15 off");
        Assert(lib.ToggleFavorite("N01") == true, "Favorite N01 on");

        for (int i = 1; i <= 20; i++) lib.RecordRecentBox(i);
        lib.RecordRecentBox("N15");
        List<string> recents = lib.GetRecentBoxes();
        Assert(recents.Count == DielineUserLibrary.MaxRecentBoxes, "Recents capped at " + DielineUserLibrary.MaxRecentBoxes);
        Assert(recents[0] == "N15" && recents[1] == "HX20", "MRU ordering preserved");

        DielineSpec tplSpec = DielineCatalog.Get(215).CreateSample();
        tplSpec.L = 280; tplSpec.W = 190; tplSpec.H = 55; tplSpec.ReliefGap = 2.5; tplSpec.EnableReverseCrease = true;
        DielineTemplate t1 = lib.SaveTemplate("厂用标准双壁飞机盒", tplSpec);
        Assert(!string.IsNullOrEmpty(t1.Id) && t1.BoxCode == "N15" && t1.Name == "厂用标准双壁飞机盒", "Template created");

        DielineSpec tplSpec2 = DielineCatalog.Get(39).CreateSample();
        tplSpec2.L = 180; tplSpec2.W = 120; tplSpec2.H = 45; tplSpec2.Board = 2.0;
        DielineTemplate t2 = lib.SaveTemplate("礼盒天地盖", tplSpec2);
        Assert(lib.GetTemplates().Count == 2, "2 templates saved");

        Assert(lib.RenameTemplate(t1.Id, "厂用主力飞机盒"), "Rename template");
        tplSpec.L = 310;
        DielineTemplate t1Updated = lib.SaveTemplate("厂用主力飞机盒", tplSpec, t1.Id);
        Assert(t1Updated.Id == t1.Id && t1Updated.SizeSummary.StartsWith("310"), "Template updated in place");

        DielineUserLibrary lib2 = new DielineUserLibrary(libPath);
        Assert(lib2.IsFavorite("HX39") && lib2.IsFavorite("N01") && !lib2.IsFavorite("N15"), "Favorites persisted");
        Assert(lib2.GetRecentBoxes().Count == 16 && lib2.GetRecentBoxes()[0] == "N15", "Recents persisted");
        Assert(lib2.GetTemplates().Count == 2, "Templates persisted");
        DielineTemplate loadedT1 = lib2.GetTemplate(t1.Id);
        Assert(loadedT1 != null && loadedT1.Name == "厂用主力飞机盒", "Renamed template persisted");
        DielineSpec loadedSpec = loadedT1.ToSpec();
        Assert(loadedSpec.Id == 215 && Math.Abs(loadedSpec.L - 310) < 0.001 && Math.Abs(loadedSpec.ReliefGap - 2.5) < 0.001 && loadedSpec.EnableReverseCrease, "Template ToSpec round-trip with craft params");

        Assert(lib2.DeleteTemplate(t2.Id) && lib2.GetTemplates().Count == 1, "Delete template");
        DielineUserLibrary lib3 = new DielineUserLibrary(libPath);
        Assert(lib3.GetTemplates().Count == 1 && lib3.GetTemplate(t2.Id) == null, "Delete persisted");

        string corruptPath = Path.Combine(tempRoot, "corrupt_library.json");
        File.WriteAllText(corruptPath, "{not valid json!!!", Encoding.UTF8);
        DielineUserLibrary corruptLib = new DielineUserLibrary(corruptPath);
        Assert(corruptLib.GetFavorites().Count == 0 && corruptLib.GetTemplates().Count == 0, "Corrupted JSON recovers cleanly");

        Task[] tasks = new Task[6];
        for (int idx = 0; idx < tasks.Length; idx++)
        {
            int workerId = idx + 1;
            tasks[idx] = Task.Run(() =>
            {
                lib3.RecordRecentBox(workerId);
                lib3.ToggleFavorite(workerId);
            });
        }
        Task.WaitAll(tasks);
        Assert(File.Exists(libPath), "Concurrent library access succeeded");
    }

    public static int Main(string[] args)
    {
        string tempRoot = (args != null && args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
            ? args[0]
            : Path.Combine(Path.GetTempPath(), "Toolbox10_DielineTest_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            TestCatalogAndSearch();
            TestAll296GeometryCases();
            TestProductionCraftAndFactoryMailers();
            TestCheckerAndValidation();
            TestJsonRoundTrip();
            TestExports(tempRoot);
            TestUserLibrary(tempRoot);
            Console.WriteLine("[PASS] DielineTest: 148 boxes x 2 (296 geometry cases), factory mailers N15..N22, water-gaps/slots/reverse-crease, 148 vector/JSON exports & library verified (" + _passed + " assertions).");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[FAIL] " + ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            return 1;
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, true);
            }
            catch { }
        }
    }
}
