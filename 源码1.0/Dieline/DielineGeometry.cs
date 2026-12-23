using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows;

namespace Toolbox.Dieline
{
    public enum DielineStyleId
    {
        Reverse,
        Straight,
        Lock,
        Hanger,
        Mailer,
        MailerLock,
        Tray,
        LidBase,
        Book,
        Sleeve,
        Case,
        Handle,
        HalfCase,
        Band,
        Flat,
        Bag,
        Tissue,
        Display,
        Return,
        Drawer
    }

    public enum DimensionBasis
    {
        Centerline = 0,
        Inner = 1,
        Outer = 2
    }

    public enum DielineLayer
    {
        Cut = 0,
        Crease = 1,
        Tear = 2,
        Guide = 3,
        ReverseCrease = 4
    }

    public sealed class PaperPreset
    {
        public string Name { get; private set; }
        public double ThicknessMm { get; private set; }
        public string DisplayLabel { get; private set; }
        public string Category { get; private set; }
        public string[] Aliases { get; private set; }

        public PaperPreset(string name, double thicknessMm, string displayLabel, params string[] aliases)
            : this(name, thicknessMm, displayLabel, InferCategory(thicknessMm, name), aliases)
        {
        }

        public PaperPreset(string name, double thicknessMm, string displayLabel, string category, params string[] aliases)
        {
            Name = name ?? "";
            ThicknessMm = thicknessMm;
            DisplayLabel = displayLabel ?? name ?? "";
            Category = string.IsNullOrEmpty(category) ? InferCategory(thicknessMm, name) : category;
            Aliases = aliases ?? new string[0];
        }

        private static string InferCategory(double thicknessMm, string name)
        {
            if (thicknessMm <= 0.001) return "Custom";
            if (!string.IsNullOrEmpty(name) && name.IndexOf("灰板", StringComparison.OrdinalIgnoreCase) >= 0) return "RigidBoard";
            if (thicknessMm <= 0.65 || (!string.IsNullOrEmpty(name) && name.IndexOf("对裱", StringComparison.OrdinalIgnoreCase) >= 0)) return "Card";
            return "Corrugated";
        }

        public static readonly PaperPreset[] All = new PaperPreset[]
        {
            new PaperPreset("自定义", 0.0, "自定义纸厚", "Custom", "自定义", "custom"),
            new PaperPreset("白卡", 0.35, "白卡 · 0.35 mm", "Card", "白卡", "白卡纸", "白卡纸通用", "铜版纸", "薄卡", "250g", "300g", "350g", "单铜", "单铜纸", "白板纸", "灰底白", "灰底白板"),
            new PaperPreset("厚卡", 0.5, "厚卡 · 0.5 mm", "Card", "厚卡", "厚白卡", "加厚白卡", "400g", "450g", "500g", "金银卡", "牛卡", "牛卡纸", "牛皮纸", "黑卡", "特种纸"),
            new PaperPreset("微瓦", 1.0, "微瓦 · 1.0 mm", "Corrugated", "微瓦", "F瓦", "F 瓦", "F坑", "F楞", "G瓦", "G坑", "细瓦", "超薄瓦楞"),
            new PaperPreset("350对裱", 1.2, "350对裱 · 1.2 mm", "Card", "350对裱", "对裱", "对裱卡", "双铜对裱", "卡纸对裱", "双层对裱"),
            new PaperPreset("三层E瓦", 1.5, "三层E瓦 · 1.5 mm", "Corrugated", "E瓦", "E 瓦", "e瓦", "E坑", "E楞", "三层E瓦", "3层E瓦", "三层瓦", "3层瓦", "单瓦", "细瓦楞", "瓦楞", "瓦楞纸"),
            new PaperPreset("三层B瓦", 2.0, "三层B瓦 / 灰板 · 2.0 mm", "RigidBoard", "三层B瓦", "灰板", "灰板纸", "双灰板", "双灰", "1200g灰板", "1000g灰板", "工业灰板", "精装灰板", "密度板", "硬纸板", "礼盒灰板"),
            new PaperPreset("五层瓦2.5", 2.5, "五层瓦 · 2.5 mm", "Corrugated", "五层瓦2.5", "五层*瓦2.5", "五层瓦", "5层瓦", "双瓦", "BE瓦2.5", "BE坑", "BE楞", "2.5瓦"),
            new PaperPreset("B瓦/五层3.0", 3.0, "B瓦 / 五层瓦 · 3.0 mm", "Corrugated", "B瓦", "B 瓦", "b瓦", "B坑", "B楞", "三层瓦楞", "三层厚瓦", "五层瓦3.0", "五层*瓦3.0"),
            new PaperPreset("五层瓦3.5", 3.5, "五层瓦 · 3.5 mm", "Corrugated", "五层瓦3.5", "五层*瓦3.5", "3.5瓦", "五层中瓦"),
            new PaperPreset("C瓦/五层4.0", 4.0, "C瓦 / 五层瓦 · 4.0 mm", "Corrugated", "C瓦", "C 瓦", "c瓦", "C坑", "C楞", "A瓦", "A坑", "A楞", "五层瓦4.0", "五层*瓦4.0"),
            new PaperPreset("厚瓦", 5.0, "厚瓦 · 5.0 mm", "Corrugated", "厚瓦", "AB瓦", "AB坑", "AB楞", "BC瓦", "BC坑", "BC楞", "BE瓦", "五层瓦楞", "五层加厚", "重型瓦楞")
        };

        public static int FindIndexByThickness(double thicknessMm)
        {
            for (int i = 1; i < All.Length; i++)
            {
                if (Math.Abs(All[i].ThicknessMm - thicknessMm) < 0.0001)
                    return i;
            }
            return 0;
        }

        public static PaperPreset FindNearestPreset(double thicknessMm)
        {
            PaperPreset best = All[1];
            double bestDiff = Math.Abs(best.ThicknessMm - thicknessMm);
            for (int i = 2; i < All.Length; i++)
            {
                double diff = Math.Abs(All[i].ThicknessMm - thicknessMm);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = All[i];
                }
            }
            return best;
        }

        public static PaperPreset StepThicker(double currentMm)
        {
            for (int i = 1; i < All.Length; i++)
            {
                if (All[i].ThicknessMm > currentMm + 0.02)
                    return All[i];
            }
            return All[All.Length - 1];
        }

        public static PaperPreset StepThinner(double currentMm)
        {
            for (int i = All.Length - 1; i >= 1; i--)
            {
                if (All[i].ThicknessMm < currentMm - 0.02)
                    return All[i];
            }
            return All[1];
        }

        public static bool TryResolve(string query, out PaperPreset preset)
        {
            preset = null;
            if (string.IsNullOrWhiteSpace(query))
                return false;
            string q = query.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("·", "");
            for (int i = 1; i < All.Length; i++)
            {
                PaperPreset p = All[i];
                if (string.Equals(p.Name.ToLowerInvariant().Replace(" ", ""), q, StringComparison.Ordinal))
                {
                    preset = p;
                    return true;
                }
                for (int j = 0; j < p.Aliases.Length; j++)
                {
                    string a = p.Aliases[j].ToLowerInvariant().Replace(" ", "").Replace("-", "");
                    if (string.Equals(a, q, StringComparison.Ordinal))
                    {
                        preset = p;
                        return true;
                    }
                }
            }
            // Fallback substring match (longest alias first so e.g. "五层瓦3.5" beats "五层瓦")
            PaperPreset best = null;
            int bestLen = 0;
            for (int i = 1; i < All.Length; i++)
            {
                PaperPreset p = All[i];
                for (int j = 0; j < p.Aliases.Length; j++)
                {
                    string a = p.Aliases[j].ToLowerInvariant().Replace(" ", "").Replace("-", "");
                    if (a.Length > bestLen && q.Contains(a))
                    {
                        best = p;
                        bestLen = a.Length;
                    }
                }
            }
            if (best != null)
            {
                preset = best;
                return true;
            }
            return false;
        }
    }

    public sealed class DielineAnnotation
    {
        public string ParamKey { get; set; }
        public string Label { get; set; }
        public double ValueMm { get; set; }
        public Point P1 { get; set; }
        public Point P2 { get; set; }
        public Point LabelAnchor { get; set; }
        public Rect HighlightBounds { get; set; }
        public List<DielinePath> HighlightPaths { get; private set; }
        public int Priority { get; set; }

        public DielineAnnotation()
        {
            ParamKey = "";
            Label = "";
            HighlightPaths = new List<DielinePath>();
            HighlightBounds = Rect.Empty;
        }

        public DielineAnnotation(string paramKey, string label, double valueMm, Point p1, Point p2, Point labelAnchor, Rect highlightBounds, int priority)
        {
            ParamKey = paramKey ?? "";
            Label = label ?? "";
            ValueMm = valueMm;
            P1 = p1;
            P2 = p2;
            LabelAnchor = labelAnchor;
            HighlightBounds = highlightBounds;
            HighlightPaths = new List<DielinePath>();
            Priority = priority;
        }

        public void AddHighlightSegment(Point a, Point b)
        {
            DielinePath seg = new DielinePath(false);
            seg.P(a.X, a.Y);
            seg.P(b.X, b.Y);
            if (seg.Count >= 2) HighlightPaths.Add(seg);
        }

        public void AddHighlightRect(Rect r)
        {
            if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) return;
            DielinePath box = new DielinePath(true);
            box.P(r.Left, r.Top);
            box.P(r.Right, r.Top);
            box.P(r.Right, r.Bottom);
            box.P(r.Left, r.Bottom);
            HighlightPaths.Add(box);
        }

        public void Offset(Vector v)
        {
            P1 += v;
            P2 += v;
            LabelAnchor += v;
            if (!HighlightBounds.IsEmpty)
            {
                Rect hb = HighlightBounds;
                hb.Offset(v);
                HighlightBounds = hb;
            }
            for (int i = 0; i < HighlightPaths.Count; i++)
            {
                DielinePath path = HighlightPaths[i];
                for (int j = 0; j < path.Count; j++) path[j] += v;
            }
        }
    }

    public sealed class DielineSpec
    {
        public DielineStyleId Style { get; set; }
        public int Id { get; set; }
        public double WinW { get; set; }
        public double WinH { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public int Rows { get; set; }
        public int Cols { get; set; }
        public string Custom { get; set; }
        public double L { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public double Board { get; set; }
        public int Basis { get; set; }
        public double Glue { get; set; }
        public double Tuck { get; set; }
        public double Ear { get; set; }
        public double Radius { get; set; }
        public double Finger { get; set; }
        public double Gap { get; set; }
        public double Lid { get; set; }
        public double Slot { get; set; }
        public double Wrap { get; set; }
        public double Hole { get; set; }
        public double Lock { get; set; }

        // Production craft fields (v2, backward-compatible defaults for legacy JSON)
        public bool EnableRelief { get; set; }
        public double ReliefGap { get; set; }
        public double SlotWidth { get; set; }
        public bool EnableReverseCrease { get; set; }

        // SLQMF-caliber structural variables (v3, 0 = auto for backward compatibility)
        // Mailer variables (飞机盒12)
        public double FoldFlap { get; set; }      // 折边 / 回折内侧壁高度 (0 = auto)
        public double TabH { get; set; }          // 凸A / 锁扣凸出高度 (0 = auto)
        public double TabW { get; set; }          // 凸B / 锁扣凸出宽度 (0 = auto)
        public double SideEar { get; set; }       // 侧耳长度 (0 = auto)
        public double LidEar { get; set; }        // 盖耳宽度 (0 = auto)
        public double Bevel { get; set; }         // 斜距 / 盖耳斜边退让 (0 = auto)

        // Folding carton / snap-lock bottom variables (上翻盖下别底)
        public int TopPanelPos { get; set; }      // 盖子位置: 0 = 上一 (panel 1), 1 = 上三 (panel 3)
        public int BottomMainPos { get; set; }    // 底部大片位置: 0 = 下一 (panel 1), 1 = 下三 (panel 3)
        public int BottomDoubleLock { get; set; } // 底部是否做双插: 0 = 自动判断, 1 = 是, 2 = 否
        public double LockSlit { get; set; }      // 锁口宽度 (0 = auto)
        public double FootH { get; set; }         // 插脚高 (0 = auto)
        public double FootW { get; set; }         // 插脚宽 <= W/2 (0 = auto)

        public DielineSpec()
        {
            Id = 1;
            Rows = 2;
            Cols = 3;
            L = 120;
            W = 60;
            H = 160;
            Board = 0.5;
            Glue = 15;
            Tuck = 16;
            Radius = 5;
            Finger = 16;
            Gap = 0.8;
            Slot = 2;
            Wrap = 16;
            Hole = 28;
            Lock = 6;
            Custom = "";
            EnableRelief = true;
            ReliefGap = 0;
            SlotWidth = 0;
            EnableReverseCrease = false;

            FoldFlap = 0;
            TabH = 0;
            TabW = 0;
            SideEar = 0;
            LidEar = 0;
            Bevel = 0;

            TopPanelPos = 0;
            BottomMainPos = 0;
            BottomDoubleLock = 0;
            LockSlit = 0;
            FootH = 0;
            FootW = 0;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (hi < lo) return lo;
            return v < lo ? lo : (v > hi ? hi : v);
        }

        [ScriptIgnore]
        public double EffectiveReliefGap
        {
            get
            {
                if (!EnableRelief) return 0;
                if (ReliefGap > 0) return ReliefGap;
                return ComputeAutoReliefGap(Board);
            }
        }

        [ScriptIgnore]
        public double EffectiveSlotWidth
        {
            get
            {
                if (SlotWidth > 0) return SlotWidth;
                return ComputeAutoSlotWidth(Board);
            }
        }

        [ScriptIgnore]
        public double EffectiveFoldFlap
        {
            get
            {
                if (FoldFlap > 0) return FoldFlap;
                return Math.Round(Math.Max(14.0, H - Math.Max(Board, 0.8)), 2);
            }
        }

        [ScriptIgnore]
        public double EffectiveTabH
        {
            get
            {
                if (TabH > 0) return TabH;
                return Math.Round(Math.Max(2.5, Math.Min(8.0, Board * 1.8)), 2);
            }
        }

        [ScriptIgnore]
        public double EffectiveTabW
        {
            get
            {
                if (TabW > 0) return TabW;
                return Math.Round(Clamp(W * 0.34, 22.0, Math.Min(72.0, W * 0.65)), 2);
            }
        }

        [ScriptIgnore]
        public double EffectiveSideEar
        {
            get
            {
                if (SideEar > 0) return SideEar;
                if (Ear > 0) return Ear;
                return Math.Round(Math.Min(H * 0.85, W * 0.40), 2);
            }
        }

        [ScriptIgnore]
        public double EffectiveLidEar
        {
            get
            {
                if (LidEar > 0) return LidEar;
                return Math.Round(Math.Min(H * 0.95, Math.Max(H - Math.Max(Board, 1.0), 16.0)), 2);
            }
        }

        [ScriptIgnore]
        public double EffectiveBevel
        {
            get
            {
                if (Bevel > 0) return Bevel;
                return Math.Round(Clamp(Math.Min(W * 0.12, H * 0.45), 4.0, Math.Max(4.0, W * 0.25)), 2);
            }
        }

        [ScriptIgnore]
        public double EffectiveLockSlit
        {
            get
            {
                if (LockSlit > 0) return LockSlit;
                if (Lock > 0) return Lock;
                return Math.Round(Clamp(W * 0.12, 6.0, 12.0), 2);
            }
        }

        public static double ComputeSnapLockSideDepth(double l, double w)
        {
            // Side flap retaining wing depth along L:
            // Strictly <= 0.42*L so opposing left/right side flaps NEVER collide even on square boxes (L==W),
            // and bounded to <= 0.85*W so narrow-bottom wide cartons stay structurally balanced.
            double ideal = Math.Max(w * 0.58, l * 0.24);
            double capped = Math.Min(l * 0.42, Math.Min(w * 0.85, ideal));
            return Math.Round(Math.Max(8.0, capped), 2);
        }

        public static double ComputeAutoFootH(double l, double w)
        {
            // Locking tongue protrusion beyond centerline W/2 (safely clears opposite wall W)
            return Math.Round(Clamp(Math.Min(w * 0.24, l * 0.16), 6.0, Math.Max(6.0, w * 0.32)), 2);
        }

        public static double ComputeAutoFootW(double l, double w)
        {
            // Locking engagement bite width behind each side flap (<= W/2 and < sideDepth)
            double sideD = ComputeSnapLockSideDepth(l, w);
            return Math.Round(Clamp(sideD * 0.50, 6.0, Math.Max(6.0, Math.Min(w * 0.45, l * 0.30))), 2);
        }

        /// <summary>
        /// Computes canonical (L, W, H) for a tubular box given three edge lengths and an orientation mode:
        ///   0 = Standing / Small-face bottom (L=mid, W=min, H=max) -- normal lock-bottom logic (saves material, rigid lock)
        ///   1 = Landscape / Narrow-face bottom (L=max, W=min, H=mid) -- wide front face, narrow lock bottom
        ///   2 = Flat / Large-face bottom (L=max, W=mid, H=min) -- shallow flat box (usually better suited for mailer/lid-base)
        /// Always guarantees L >= W.
        /// </summary>
        public static void ComputeTubularOrientation(double a, double b, double c, int mode, out double outL, out double outW, out double outH)
        {
            double[] vals = new double[] { a, b, c };
            Array.Sort(vals); // vals[0] <= vals[1] <= vals[2]
            double dMin = vals[0], dMid = vals[1], dMax = vals[2];
            if (mode == 1)
            {
                outL = dMax; outW = dMin; outH = dMid;
            }
            else if (mode == 2)
            {
                outL = dMax; outW = dMid; outH = dMin;
            }
            else
            {
                outL = dMid; outW = dMin; outH = dMax;
            }
        }

        /// <summary>
        /// Classifies current (L, W, H) of a tubular box into:
        ///   0 = Standing (small face bottom, H is largest)
        ///   1 = Landscape (narrow face bottom, W is smallest and H is middle)
        ///   2 = Flat (large face bottom, H is smallest &lt; W)
        /// </summary>
        public static int DetectTubularOrientationMode(double l, double w, double h)
        {
            const double eps = 0.01;
            double dMax = Math.Max(l, Math.Max(w, h));
            double dMin = Math.Min(l, Math.Min(w, h));
            if (h >= dMax - eps) return 0;
            if (h <= dMin + eps && w > h + eps) return 2;
            return 1;
        }

        public static string GetTubularOrientationLabel(int mode)
        {
            if (mode == 0) return "小面做底（立式常规）";
            if (mode == 1) return "窄面做底（横式）";
            return "大面做底（扁盒）";
        }

        [ScriptIgnore]
        public double EffectiveFootH
        {
            get
            {
                if (FootH > 0) return FootH;
                return ComputeAutoFootH(L, W);
            }
        }

        [ScriptIgnore]
        public double EffectiveFootW
        {
            get
            {
                if (FootW > 0) return FootW;
                return ComputeAutoFootW(L, W);
            }
        }

        [ScriptIgnore]
        public bool EffectiveUseDoubleLock
        {
            get
            {
                if (BottomDoubleLock == 1) return true;
                if (BottomDoubleLock == 2) return false;
                // Auto: standard boxes use sturdy continuous single center locking tongue;
                // only extra-wide narrow-bottom cartons (L >= 2.2 * W and L >= 160) auto-enable twin plug feet.
                return L >= W * 2.2 && L >= 160.0;
            }
        }

        public static double ComputeAutoReliefGap(double boardMm)
        {
            double b = Math.Max(0, boardMm);
            return b >= 1.0
                ? Math.Max(2.0, Math.Round(b * 1.5, 1))
                : Math.Max(0.8, Math.Round(b * 1.6, 1));
        }

        public static double ComputeAutoSlotWidth(double boardMm)
        {
            double b = Math.Max(0, boardMm);
            return Math.Max(1.8, Math.Round(b * 1.4 + 0.6, 1));
        }

        public static DielineSpec CreateExample(DielineStyleId id)
        {
            DielineSpec s = new DielineSpec { Style = id };
            if (id == DielineStyleId.Mailer || id == DielineStyleId.MailerLock)
            {
                s.L = 300; s.W = 200; s.H = 60; s.Board = 1.5; s.Slot = 4; s.Tuck = 22; s.Radius = 8;
            }
            if (id == DielineStyleId.Tray || id == DielineStyleId.LidBase || id == DielineStyleId.Book)
            {
                s.L = 160; s.W = 100; s.H = 40; s.Board = 2;
            }
            if (id == DielineStyleId.Case || id == DielineStyleId.HalfCase)
            {
                s.L = 320; s.W = 220; s.H = 180; s.Board = 3; s.Glue = 34; s.Slot = 6;
            }
            if (id == DielineStyleId.Handle)
            {
                s.L = 200; s.W = 90; s.H = 220; s.Hole = 78; s.Glue = 20;
            }
            if (id == DielineStyleId.Band)
            {
                s.H = 45;
            }
            return s;
        }

        public DielineSpec Clone()
        {
            return new DielineSpec
            {
                Style = Style,
                Id = Id,
                WinW = WinW,
                WinH = WinH,
                OffsetX = OffsetX,
                OffsetY = OffsetY,
                Rows = Rows,
                Cols = Cols,
                Custom = Custom,
                L = L,
                W = W,
                H = H,
                Board = Board,
                Basis = Basis,
                Glue = Glue,
                Tuck = Tuck,
                Ear = Ear,
                Radius = Radius,
                Finger = Finger,
                Gap = Gap,
                Lid = Lid,
                Slot = Slot,
                Wrap = Wrap,
                Hole = Hole,
                Lock = Lock,
                EnableRelief = EnableRelief,
                ReliefGap = ReliefGap,
                SlotWidth = SlotWidth,
                EnableReverseCrease = EnableReverseCrease,
                FoldFlap = FoldFlap,
                TabH = TabH,
                TabW = TabW,
                SideEar = SideEar,
                LidEar = LidEar,
                Bevel = Bevel,
                TopPanelPos = TopPanelPos,
                BottomMainPos = BottomMainPos,
                BottomDoubleLock = BottomDoubleLock,
                LockSlit = LockSlit,
                FootH = FootH,
                FootW = FootW
            };
        }

        [ScriptIgnore]
        public string SizeText
        {
            get { return DielineNet.FormatMm(L) + " × " + DielineNet.FormatMm(W) + " × " + DielineNet.FormatMm(H); }
        }

        [ScriptIgnore]
        public DimensionBasis BasisMode
        {
            get
            {
                if (Basis == 1) return DimensionBasis.Inner;
                if (Basis == 2) return DimensionBasis.Outer;
                return DimensionBasis.Centerline;
            }
            set { Basis = (int)value; }
        }

        public static string GetBasisDisplayName(int basis)
        {
            if (basis == 1) return "内尺寸";
            if (basis == 2) return "外尺寸";
            return "压线中心";
        }

        public void ComputeDimensionEnvelope(
            out double innerL, out double innerW, out double innerH,
            out double centerL, out double centerW, out double centerH,
            out double outerL, out double outerW, out double outerH)
        {
            double t = Math.Max(0.0, Board);
            double delta = Basis == 1 ? t : (Basis == 2 ? -t : 0.0);
            centerL = Math.Round(Math.Max(0.0, L + delta), 2);
            centerW = Math.Round(Math.Max(0.0, W + delta), 2);
            centerH = Math.Round(Math.Max(0.0, H + delta), 2);
            innerL = Math.Round(Math.Max(0.0, centerL - t), 2);
            innerW = Math.Round(Math.Max(0.0, centerW - t), 2);
            innerH = Math.Round(Math.Max(0.0, centerH - t), 2);
            outerL = Math.Round(centerL + t, 2);
            outerW = Math.Round(centerW + t, 2);
            outerH = Math.Round(centerH + t, 2);
        }

        public static void ComputeProductBoxDimensions(
            double prodL, double prodW, double prodH,
            double clearancePerSideMm,
            out double boxInnerL, out double boxInnerW, out double boxInnerH)
        {
            double pad = Math.Max(0.0, clearancePerSideMm) * 2.0;
            boxInnerL = Math.Round(Math.Max(10.0, prodL + pad), 2);
            boxInnerW = Math.Round(Math.Max(10.0, prodW + pad), 2);
            boxInnerH = Math.Round(Math.Max(10.0, prodH + pad), 2);
        }

        public static double ResolveMailerBridgeInput(double slotVal, double gapVal, double boardMm, double effH)
        {
            bool hasExplicitGap = gapVal > 0 && Math.Abs(gapVal - 0.8) > 0.001;
            if (hasExplicitGap && gapVal >= boardMm && gapVal < effH * 0.45)
                return gapVal;
            if (slotVal >= boardMm && slotVal > 0 && slotVal < effH * 0.45)
                return slotVal;
            if (hasExplicitGap)
                return gapVal;
            return slotVal;
        }
    }

    // Every path is in millimetres, y down. A part owns one closed perimeter, cutouts and open scores.
    public sealed class DielinePath : List<Point>
    {
        public bool Closed;

        public DielinePath(bool closed = true)
        {
            Closed = closed;
        }

        public void P(double x, double y)
        {
            Point pt = new Point(x, y);
            if (Count == 0 || (this[Count - 1] - pt).Length > 0.000001)
                Add(pt);
        }

        public void Arc(double x, double y, double r, double a, double b)
        {
            if (r <= 0.0001)
            {
                P(x, y);
                return;
            }
            // Circular arcs are tessellated to <= 0.01 mm sagitta, using identical vertices in all formats.
            int n = Math.Max(4, (int)Math.Ceiling(Math.Abs(b - a) * Math.Sqrt(r / 0.08)));
            for (int i = 0; i <= n; i++)
            {
                double theta = a + (b - a) * i / n;
                P(x + r * Math.Cos(theta), y + r * Math.Sin(theta));
            }
        }

        public void Append(DielinePath src, double x, double y, double dx, double dy, bool reverse = false)
        {
            for (int i = 0; i < src.Count; i++)
            {
                Point p = src[reverse ? src.Count - 1 - i : i];
                P(x + dx * p.X, y + dy * p.Y);
            }
        }

        public double LengthMm
        {
            get
            {
                if (Count < 2) return 0;
                double sum = 0;
                for (int i = 1; i < Count; i++)
                    sum += (this[i] - this[i - 1]).Length;
                return sum + (Closed ? (this[Count - 1] - this[0]).Length : 0);
            }
        }
    }

    public sealed class DielinePart
    {
        public string Name;
        public DielinePath Edge = new DielinePath();
        public List<DielinePath> Cuts = new List<DielinePath>();
        public List<DielinePath> Folds = new List<DielinePath>();
        public List<DielinePath> Tear = new List<DielinePath>();
        public List<DielinePath> Guide = new List<DielinePath>();
        public List<DielinePath> ReverseFolds = new List<DielinePath>();
        public List<DielineAnnotation> Annotations = new List<DielineAnnotation>();
        public Rect Bounds;
        public Rect Face;
        public Rect WindowFace;

        public DielinePart(string name, double x, double y, double w, double h)
        {
            Name = name;
            Face = new Rect(x, y, w, h);
            WindowFace = Face;
            Cuts.Add(Edge);
        }

        public List<DielinePath> GetPaths(DielineLayer layer)
        {
            return GetPaths((int)layer);
        }

        public List<DielinePath> GetPaths(int layerIndex)
        {
            if (layerIndex == 0) return Cuts;
            if (layerIndex == 1) return Folds;
            if (layerIndex == 2) return Tear;
            if (layerIndex == 3) return Guide;
            return ReverseFolds;
        }

        public IEnumerable<DielinePath> AllPaths()
        {
            return Cuts.Concat(Folds).Concat(Tear).Concat(Guide).Concat(ReverseFolds);
        }

        public DielineAnnotation Annotate(string paramKey, string label, double valueMm, Point p1, Point p2, Point anchor, Rect highlightBounds, int priority = 1)
        {
            DielineAnnotation ann = new DielineAnnotation(paramKey, label, valueMm, p1, p2, anchor, highlightBounds, priority);
            Annotations.Add(ann);
            return ann;
        }

        public DielineAnnotation AnnotateSpan(string paramKey, string label, double valueMm, Point p1, Point p2, Rect highlightBounds, int priority = 1, double anchorOffsetX = 0, double anchorOffsetY = 0)
        {
            Point mid = new Point((p1.X + p2.X) * 0.5 + anchorOffsetX, (p1.Y + p2.Y) * 0.5 + anchorOffsetY);
            DielineAnnotation ann = new DielineAnnotation(paramKey, label, valueMm, p1, p2, mid, highlightBounds, priority);
            ann.AddHighlightSegment(p1, p2);
            if (!highlightBounds.IsEmpty && highlightBounds.Width > 0 && highlightBounds.Height > 0)
                ann.AddHighlightRect(highlightBounds);
            Annotations.Add(ann);
            return ann;
        }

        public double CutLengthMm { get { return Cuts.Sum(c => c.LengthMm); } }
        public double FoldLengthMm { get { return Folds.Sum(c => c.LengthMm); } }
        public double TearLengthMm { get { return Tear.Sum(c => c.LengthMm); } }
        public double GuideLengthMm { get { return Guide.Sum(c => c.LengthMm); } }
        public double ReverseFoldLengthMm { get { return ReverseFolds.Sum(c => c.LengthMm); } }

        public void Fold(double x, double y, double X, double Y)
        {
            DielinePath p = new DielinePath(false);
            p.P(x, y);
            p.P(X, Y);
            if (p.Count > 1) Folds.Add(p);
        }

        public void ReverseFold(double x, double y, double X, double Y)
        {
            DielinePath p = new DielinePath(false);
            p.P(x, y);
            p.P(X, Y);
            if (p.Count > 1) ReverseFolds.Add(p);
        }

        public void FoldOrReverse(bool reverse, double x, double y, double X, double Y)
        {
            if (reverse) ReverseFold(x, y, X, Y);
            else Fold(x, y, X, Y);
        }

        public void Slot(double x, double y, double w, double h)
        {
            DielinePath p = new DielinePath();
            p.P(x, y);
            p.P(x + w, y);
            p.P(x + w, y + h);
            p.P(x, y + h);
            Cuts.Add(p);
        }

        public void OblongSlot(double x, double y, double w, double h)
        {
            if (w <= 0.001 || h <= 0.001) return;
            DielinePath p = new DielinePath();
            if (w >= h)
            {
                double r = h * 0.5;
                double cxL = x + r;
                double cxR = x + w - r;
                double cy = y + r;
                if (cxR - cxL < 0.05)
                {
                    p.Arc((x + x + w) * 0.5, cy, r, 0, Math.PI * 2);
                }
                else
                {
                    p.Arc(cxR, cy, r, -Math.PI / 2, Math.PI / 2);
                    p.Arc(cxL, cy, r, Math.PI / 2, 1.5 * Math.PI);
                }
            }
            else
            {
                double r = w * 0.5;
                double cx = x + r;
                double cyT = y + r;
                double cyB = y + h - r;
                if (cyB - cyT < 0.05)
                {
                    p.Arc(cx, (y + y + h) * 0.5, r, 0, Math.PI * 2);
                }
                else
                {
                    p.Arc(cx, cyT, r, Math.PI, Math.PI * 2);
                    p.Arc(cx, cyB, r, 0, Math.PI);
                }
            }
            if (p.Count > 1 && (p.Last() - p[0]).Length < 0.000001) p.RemoveAt(p.Count - 1);
            Cuts.Add(p);
        }

        public void Oval(double cx, double cy, double w, double h)
        {
            DielinePath p = new DielinePath();
            double r = h / 2, d = (w - h) / 2;
            if (d < 0)
            {
                OblongSlot(cx - w / 2, cy - h / 2, w, h);
                return;
            }
            p.Arc(cx + d, cy, r, -Math.PI / 2, Math.PI / 2);
            p.Arc(cx - d, cy, r, Math.PI / 2, 1.5 * Math.PI);
            if ((p.Last() - p[0]).Length < 0.000001) p.RemoveAt(p.Count - 1);
            Cuts.Add(p);
        }

        public void Place(double x, double y)
        {
            if ((Edge[0] - Edge.Last()).Length < 0.000001) Edge.RemoveAt(Edge.Count - 1);
            Rect r = Rect.Empty;
            foreach (Point p in Edge) r.Union(p);
            Vector v = new Vector(x - r.X, y - r.Y);
            foreach (DielinePath path in AllPaths())
                for (int i = 0; i < path.Count; i++) path[i] += v;
            for (int i = 0; i < Annotations.Count; i++)
                Annotations[i].Offset(v);
            Face.Offset(v);
            if (!WindowFace.IsEmpty)
                WindowFace.Offset(v);
            r.Offset(v);
            Bounds = r;
        }
    }

    public sealed partial class DielineNet
    {
        // Clean human-readable mm formatting (max 2 decimals, e.g. 208.34 instead of 208.3424)
        public static string FormatMm(double n)
        {
            double rounded = Math.Round(n, 2);
            if (Math.Abs(rounded) < 0.005) rounded = 0;
            return rounded.ToString("0.##", CultureInfo.InvariantCulture);
        }

        // High-precision vector coordinate formatting for SVG / DXF / PDF output (preserves exact geometry)
        public static string FormatCoord(double n)
        {
            return n.ToString("0.####", CultureInfo.InvariantCulture);
        }

        public readonly List<DielinePart> Parts = new List<DielinePart>();
        public double Width;
        public double Height;
        public DielineSpec Spec { get; private set; }
        public DielineDesign Design { get; private set; }

        public double CutLength { get { return Parts.Sum(p => p.CutLengthMm); } }
        public double FoldLength { get { return Parts.Sum(p => p.FoldLengthMm); } }
        public double TearLength { get { return Parts.Sum(p => p.TearLengthMm); } }
        public double GuideLength { get { return Parts.Sum(p => p.GuideLengthMm); } }
        public double ReverseFoldLength { get { return Parts.Sum(p => p.ReverseFoldLengthMm); } }

        private readonly DielineSpec s;
        private readonly double l, w, h, t, g;
        private readonly double reliefGap;
        private readonly double slotWidth;
        private readonly bool reverseCrease;
        private const double Pi = Math.PI;

        private static void Check(bool ok, string why)
        {
            if (!ok) throw new ArgumentException(why);
        }

        public static DielineNet Build(DielineSpec spec)
        {
            return new DielineNet(spec);
        }

        public static bool TryBuild(DielineSpec spec, out DielineNet net, out string error)
        {
            net = null;
            error = null;
            if (spec == null)
            {
                error = "参数不能为空";
                return false;
            }
            try
            {
                net = new DielineNet(spec);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public DielineNet(DielineSpec data)
        {
            Check(data != null, "参数不能为空");
            s = data;
            id = s.Id;
            Design = DielineCatalog.Get(id);
            s.Style = Design.Family;
            t = s.Board;
            g = s.Glue;
            Check(Enum.IsDefined(typeof(DielineStyleId), s.Style) && s.Basis >= 0 && s.Basis <= 2, "盒型或尺寸基准无效");
            Check(s.TopPanelPos >= 0 && s.TopPanelPos <= 1, "盖子位置请选 0（上一）或 1（上三）");
            Check(s.BottomMainPos >= 0 && s.BottomMainPos <= 1, "底部大片位置请选 0（下一）或 1（下三）");
            Check(s.BottomDoubleLock >= 0 && s.BottomDoubleLock <= 2, "底部双插请选 0（自动）、1（是）或 2（否）");
            foreach (PropertyInfo f in typeof(DielineSpec).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(double)))
            {
                double v = (double)f.GetValue(s, null);
                Check(!double.IsNaN(v) && !double.IsInfinity(v) && v >= (f.Name.StartsWith("Offset") ? -3000 : 0) && v <= 3000, "尺寸请填写 0 至 3000 mm 的数字");
            }
            Check(t <= 10, "纸厚请控制在 0 至 10 mm");
            Check(s.ReliefGap == 0 || (s.ReliefGap >= 0.5 && s.ReliefGap <= 8.0), "水口宽度请设为 0（自动）或 0.5 至 8 mm");
            Check(s.SlotWidth == 0 || (s.SlotWidth >= 0.8 && s.SlotWidth <= 12.0), "开槽宽度请设为 0（自动）或 0.8 至 12 mm");

            reliefGap = s.EffectiveReliefGap;
            slotWidth = s.EffectiveSlotWidth;
            reverseCrease = s.EnableReverseCrease;

            double delta = s.Basis == 1 ? t : s.Basis == 2 ? -t : 0;
            l = s.L + delta;
            w = s.W + delta;
            h = s.H + delta;
            Check(Math.Min(l, Math.Min(w, h)) >= 10, "补偿后的长、宽、高均需至少 10 mm");
            Check(Math.Min(l, Math.Min(w, h)) > 3 * t, "纸厚过大，请检查尺寸");
            Check(s.Rows >= 1 && s.Rows <= 20 && s.Cols >= 1 && s.Cols <= 20, "行列数范围 1 至 20");
            switch (s.Style)
            {
                case DielineStyleId.Flat:
                    Flat();
                    break;
                case DielineStyleId.Bag:
                    Bag();
                    break;
                case DielineStyleId.Display:
                    if (id == 126 || id == 127) Strip();
                    else Display();
                    break;
                case DielineStyleId.Return:
                case DielineStyleId.Mailer:
                case DielineStyleId.MailerLock:
                    if (id >= 215 && id <= 222) FactoryMailer();
                    else Mailer();
                    break;
                case DielineStyleId.Drawer:
                case DielineStyleId.Tray:
                case DielineStyleId.LidBase:
                case DielineStyleId.Book:
                    if (id < 58 || id == 206 || id >= 200 || s.Style != DielineStyleId.Tray)
                        Check(g >= 2 && g < l / 2, "糊耳应至少 2 mm 且小于长度的一半");
                    if (s.Style == DielineStyleId.Tray && id != 206) FoldTray();
                    else Add(Tray("底托", l, w, h, 0));
                    if (id == 206) Dividers();
                    if (s.Style == DielineStyleId.Drawer || id == 38) Sleeve();
                    if (s.Style == DielineStyleId.LidBase)
                    {
                        double d = 2 * (t + s.Gap), lid = s.Lid == 0 ? h * 0.6 : s.Lid;
                        Check(lid >= 5 && lid <= h, "盖深请设为 5 mm 至盒高，或填 0 自动计算");
                        Check(s.Finger < Math.Min(l * 0.8, lid * 1.6), "指扣直径过大，请减小或填 0");
                        DielinePart lidPart = Tray("上盖", l + d, w + d, lid, s.Finger);
                        lidPart.AnnotateSpan("Lid", "盖深", lid, new Point(0, -lid), new Point(0, 0), new Rect(0, -lid, l + d, lid), 1);
                        Add(lidPart);
                        if (id == 213) Calendar();
                    }
                    if (id == 37 || id == 38) Book();
                    break;
                default:
                    Strip();
                    break;
            }
            Extras();
            EnsureBaselineAnnotations();
            foreach (DielinePart part in Parts) DielineCheck.ValidatePart(part);
            Check(Width <= 5000 && Height <= 5000, "展开图超过 5 米，请缩小尺寸");
            Spec = s.Clone();
        }

        private void EnsureBaselineAnnotations()
        {
            if (Parts.Count == 0) return;
            DielinePart p = Parts[0];
            if (!p.Annotations.Any(a => a.ParamKey == "L"))
            {
                Rect f = p.Face;
                p.AnnotateSpan("L", id == 76 ? "上口直径" : "长", l,
                    new Point(f.Left, f.Top + f.Height * 0.52),
                    new Point(f.Right, f.Top + f.Height * 0.52), f, 0);
            }
            if (!p.Annotations.Any(a => a.ParamKey == "W"))
            {
                Rect f = p.Face;
                p.AnnotateSpan("W", id == 76 ? "下口直径" : "宽", w,
                    new Point(f.Left + f.Width * 0.35, f.Top),
                    new Point(f.Left + f.Width * 0.35, f.Bottom), f, 0);
            }
            if (Design != null && Design.SupportsHeight && !p.Annotations.Any(a => a.ParamKey == "H"))
            {
                Rect f = p.Face;
                p.AnnotateSpan("H", "高", h,
                    new Point(f.Left + f.Width * 0.65, f.Top),
                    new Point(f.Left + f.Width * 0.65, f.Bottom), f, 0);
            }
        }

        private void Add(DielinePart p)
        {
            double X = Parts.Count == 0 ? 0 : Width + 12, Y = 0;
            if (id == 213 && Parts.Count >= 2)
            {
                int idx = Parts.Count - 2;
                X = idx % s.Cols == 0 ? 0 : Parts.Last().Bounds.Right + 12;
                Y = idx < s.Cols ? Math.Max(Parts[0].Bounds.Height, Parts[1].Bounds.Height) + 12 : Parts[Parts.Count - s.Cols].Bounds.Bottom + 12;
            }
            p.Place(X, Y);
            Parts.Add(p);
            Width = Math.Max(Width, p.Bounds.Right);
            Height = Math.Max(Height, p.Bounds.Bottom);
        }

        private static DielinePath Notch(double span, double diameter)
        {
            DielinePath a = new DielinePath();
            a.P(0, 0);
            if (diameter > 0) a.Arc(span / 2, 0, diameter / 2, Pi, 0);
            a.P(span, 0);
            return a;
        }

        private static DielinePath Tongue(double width, double depth, double radius)
        {
            DielinePath a = new DielinePath();
            a.P(0, 0);
            double r = Math.Min(radius, Math.Min(depth * 0.98, width * 0.48));
            if (r > 0.05)
            {
                a.Arc(r, -depth + r, r, Pi, Pi * 1.5);
                a.Arc(width - r, -depth + r, r, -Pi / 2, 0);
            }
            else
            {
                a.P(0, -depth);
                a.P(width, -depth);
            }
            a.P(width, 0);
            return a;
        }

        private void Strip()
        {
            DielineStyleId type = s.Style;
            int series = (id >= 41 && id <= 48) ? id - 40 : (id >= 81 && id <= 88) ? id - 80 : id;
            bool auto = series == 8 || id == 66 || id == 112 || id == 127;
            bool same = series == 2 || series == 5 || id == 90 || id == 98 || id == 106 || type == DielineStyleId.Straight;
            bool swap = series == 3 || series == 6 || id == 91 || id == 93 || id == 95 || id == 99 || id == 100 || id == 108;
            bool second = same || (swap && id != 99);
            bool hanging = type == DielineStyleId.Hanger;
            bool carton = type == DielineStyleId.Case || type == DielineStyleId.HalfCase;
            bool band = type == DielineStyleId.Band || type == DielineStyleId.Sleeve;
            bool handle = type == DielineStyleId.Handle;
            bool bottom = type == DielineStyleId.Lock || handle || series == 7 || auto || id == 126;
            bool shortCase = id == 32;
            bool thick = series >= 4 && series <= 6;
            bool curved = (id >= 81 && id <= 88) || (id >= 105 && id <= 108);

            // Top lid panel index (0 = panel 1 "上一", 2 = panel 3 "上三")
            int defaultTopPanel = swap ? 2 : 0;
            bool allowPosToggle = !carton && !band && !handle && id != 126 && id != 127 && id != 71 && id != 72;
            int topLidPanel = (allowPosToggle && s.TopPanelPos == 1) ? (defaultTopPanel == 0 ? 2 : 0) : defaultTopPanel;

            // Snap-lock bottom (1-2-3 扣底 / 别底) configuration (HX7, HX47, HX71, HX72, HX87, HX111, HX126, Handle)
            bool snapLockBottom = bottom && !auto;
            // BottomMainPos:
            //   0 ("下一"): Panel 0 (第1面板, x=0..l) is 底部大片 (folded 1st, innermost trapezoid);
            //               Panel 2 (第3面板, x=l+w..2l+w) is 锁底插片 (folded 3rd, snaps behind side wings).
            //   1 ("下三"): Panel 2 (第3面板) is 底部大片; Panel 0 (第1面板) is 锁底插片.
            int lockMainPanel = (s.BottomMainPos == 1) ? 2 : 0;
            int lockFootPanel = (lockMainPanel == 0) ? 2 : 0;
            bool doublePlug = s.EffectiveUseDoubleLock;

            double effLockSlit = s.LockSlit > 0 ? s.LockSlit : s.Lock;
            double effFootH = s.FootH > 0 ? s.FootH : DielineSpec.ComputeAutoFootH(l, w);
            double effFootW = s.FootW > 0 ? s.FootW : DielineSpec.ComputeAutoFootW(l, w);

            Check(g >= 2 && g < Math.Min(l, w), "糊口需至少 2 mm 且小于较短面宽");
            if (carton) Check(l >= w && s.Slot > 0 && s.Slot < w / 3, "外箱需长 ≥ 宽，且槽宽大于 0、小于箱宽的 1/3");
            if (!carton && !band && !handle && id != 126 && id != 127 && id != 71 && id != 72)
            {
                Check(s.Tuck >= 2 && s.Tuck < (bottom ? h : h / 2), "插舌太短或可能在盒内重叠");
                Check(s.Radius <= Math.Min(s.Tuck, l / 4), "圆角不能大于插舌深度或盒长的 1/4");
                Check(s.Finger < Math.Min(l * 0.75, h * 0.8), "指扣过大，请减小或填 0");
                Check(effLockSlit < l / 3, "锁口应小于盒长的 1/3");
                Check(s.Ear <= l / 2, "耳朵长不能超过盒长的一半");
            }
            if (bottom) Check(l >= w, "插底结构需长 ≥ 宽");
            if (snapLockBottom)
            {
                Check(s.FootW == 0 || (s.FootW >= 4 && s.FootW <= w * 0.5 + 0.001 && s.FootW < l * 0.42), "插脚宽须大于等于 4 mm 且不超过宽度的 1/2");
                Check(s.FootH == 0 || (s.FootH >= 4 && s.FootH <= w * 0.45), "插脚高须在 4 mm 至盒宽 45% 之间");
            }

            DielinePart p = new DielinePart("盒身", 0, 0, l, h);
            DielinePath edge = p.Edge;

            double[] X = { 0, l, l + w, 2 * l + w, 2 * (l + w) };
            int count = shortCase ? 2 : 4;
            for (int i = 0; i < count; i++) p.Fold(X[i], 0, X[i], h);

            // Core body L / W / H annotations
            p.AnnotateSpan("L", "长", l, new Point(0, h * 0.50), new Point(l, h * 0.50), new Rect(0, 0, l, h), 0);
            p.AnnotateSpan("W", "宽", w, new Point(l, h * 0.50), new Point(l + w, h * 0.50), new Rect(l, 0, w, h), 0);
            p.AnnotateSpan("H", "高", h, new Point(l * 0.72, 0), new Point(l * 0.72, h), new Rect(0, 0, l, h), 0);

            // Production fold-junction relief (water-gap) sizing for folding cartons
            double rg = reliefGap > 0 ? Math.Min(reliefGap, Math.Min(w * 0.14, l * 0.06)) : 0;

            bool annotatedEar = false;
            bool annotatedRelief = false;
            bool annotatedSnapFoot = false;
            bool annotatedSnapMain = false;
            bool annotatedSnapWing = false;
            bool annotatedAutoMain = false;
            bool annotatedAutoWing = false;

            for (int k = 0; k < 2; k++)
            {
                bool top = k == 0;
                double y = top ? 0 : h, sign = top ? 1 : -1;
                for (int j = 0; j < count; j++)
                {
                    int i = top ? j : count - 1 - j;
                    double x = X[i], b = X[i + 1] - x;
                    DielinePath a = new DielinePath();
                    a.P(0, 0);
                    bool fold = true;
                    double foldLeftInset = 0;
                    double foldRightInset = 0;
                    if (band || (top && (type == DielineStyleId.HalfCase || id == 71)))
                    {
                        fold = false;
                        if (id == 110 && i == 0) a = Notch(b, Math.Min(s.Finger, Math.Min(h, b) * 0.55));
                    }
                    else if (top && (id == 126 || id == 127))
                    {
                        fold = false;
                        if (i == 0) { a.P(l * 0.36, h * 0.32); a.P(l * 0.36, h * 0.81); a.P(l * 0.64, h * 0.81); a.P(l * 0.64, h * 0.32); }
                        else if (i == 2) { a.P(l * 0.06, -w * 0.26); a.P(l * 0.94, -w * 0.26); fold = true; }
                    }
                    else if (top && id == 72)
                    {
                        double inset = rg > 0 ? Math.Max(b * 0.05, rg) : b * 0.05;
                        a.P(inset, 0); a.P(inset, -w * 0.42); a.P(b - inset, -w * 0.42); a.P(b - inset, 0);
                        foldLeftInset = inset; foldRightInset = inset;
                    }
                    else if (carton)
                    {
                        double m = Math.Max(s.Slot / 2, rg * 0.5);
                        m = Math.Min(m, b * 0.15);
                        double depth = id == 65 ? w * 0.78 : id == 26 ? (top ? w * 0.17 : w * 0.56) : id == 27 ? (top ? w * 0.58 : w * 0.15) : w / 2;
                        a.P(m, 0); a.P(m, -depth); a.P(b - m, -depth); a.P(b - m, 0);
                        foldLeftInset = m; foldRightInset = m;
                        if (id == 96 && i % 2 == 1) p.Oval(x + b / 2, y - sign * depth * 0.48, b * 0.4, Math.Min(b * 0.18, depth * 0.35));
                    }
                    else if (!top && bottom)
                    {
                        double d = w * 0.5;
                        double maxLip = Math.Max(4.0, w - d - Math.Max(3.0, 2.0 * t + 1.5));
                        double lip = Math.Min(effFootH, Math.Min(w * 0.36, maxLip));
                        double gapL = rg > 0 ? Math.Min(rg, b * 0.06) : 0;

                        // Coupled 3D-verified 1-2-3 snap-lock bottom parameters (all 4 flaps share exact mating coords!)
                        double sideDepth = DielineSpec.ComputeSnapLockSideDepth(l, w);
                        double minShoulder = Math.Max(gapL + 3.0, Math.Min(sideDepth * 0.24, 10.0));
                        double maxEngage = Math.Max(4.0, sideDepth - minShoulder);
                        double engageW = Math.Min(effFootW, maxEngage);
                        double shoulderX = sideDepth - engageW;
                        double hookClear = Math.Min(1.2, Math.Max(0.5, shoulderX * 0.12));
                        double hookDepth = Math.Max(2.5, shoulderX - hookClear);

                        if (auto && !(id == 66 && i >= 2))
                        {
                            if (i % 2 == 0)
                            {
                                a.P(d, -d); a.P(b - lip, -d - lip); a.P(b - Math.Max(Math.Min(1, lip * 0.2), gapL), -d);
                                if (gapL > 0.1) { a.P(b - gapL, 0); foldRightInset = gapL; }
                                if (!annotatedAutoMain && i == 0)
                                {
                                    annotatedAutoMain = true;
                                    p.AnnotateSpan("BottomMainPos", "自动锁底主片", d + lip,
                                        new Point(x + b * 0.55, h), new Point(x + b * 0.55, h + d + lip * 0.6),
                                        new Rect(x, h, b, d + lip), 2);
                                }
                            }
                            else
                            {
                                double eStart = Math.Max(Math.Min(1, lip * 0.2), gapL);
                                if (gapL > 0.1) { a.P(eStart, 0); foldLeftInset = eStart; }
                                a.P(eStart, -d); a.P(d, -d); a.P(b - Math.Max(Math.Min(1, lip * 0.2), gapL * 0.5), -lip);
                                if (gapL > 0.1) { a.P(b - gapL * 0.5, 0); foldRightInset = gapL * 0.5; }
                                p.FoldOrReverse(reverseCrease, x + eStart, y, x + d, y + d);
                                if (!annotatedAutoWing && i == 1)
                                {
                                    annotatedAutoWing = true;
                                    p.AnnotateSpan("AutoWing", "自动底副翼", d,
                                        new Point(x + b * 0.5, h), new Point(x + b * 0.5, h + d),
                                        new Rect(x, h, b, d), 2);
                                }
                            }
                        }
                        else if (i == lockMainPanel)
                        {
                            // STEP 1 (Folded 1st, innermost z=0): 底部大片 (Large Trapezoidal Main Base Flap)
                            // Covers 65%-80% of bottom width W with smooth side tapers & rounded lead-in corners,
                            // directly carrying product weight and resting inside both side wings + locking tongue.
                            double inL = gapL;
                            double mainDepth = Math.Min(w - Math.Max(3.0, 2.0 * t + 1.5), d + lip + Math.Max(1.5, t));
                            double slopeX = Math.Min(l * 0.16, mainDepth * 0.35);
                            double leadY = Math.Min(mainDepth * 0.10, 3.0);
                            double cR = Math.Min(3.5, Math.Min(lip * 0.35, Math.Max(1.0, (l - 2 * inL - 2 * slopeX) * 0.12)));

                            if (inL > 0.1) { a.P(inL, 0); foldLeftInset = inL; foldRightInset = inL; }
                            if (leadY > 0.5) a.P(inL, -leadY);
                            a.P(inL + slopeX, -mainDepth + cR);
                            a.P(inL + slopeX + cR, -mainDepth);
                            a.P(l - inL - slopeX - cR, -mainDepth);
                            a.P(l - inL - slopeX, -mainDepth + cR);
                            if (leadY > 0.5) a.P(l - inL, -leadY);
                            if (inL > 0.1) a.P(l - inL, 0);

                            if (!annotatedSnapMain)
                            {
                                annotatedSnapMain = true;
                                string mainLabel = lockMainPanel == 0 ? "底部大片 · 下一" : "底部大片 · 下三";
                                p.AnnotateSpan("BottomMainPos", mainLabel, mainDepth,
                                    new Point(x + l * 0.5, h), new Point(x + l * 0.5, h + mainDepth),
                                    new Rect(x + inL, h, l - 2 * inL, mainDepth), 1);
                            }
                        }
                        else if (i == lockFootPanel)
                        {
                            // STEP 3 (Folded 3rd, outer body z=+2 + tucked locking tongue z=+0.5): 锁底插片 (1-2-3 Locking Flap)
                            // - Outer body (depth = W/2 = d, width = L) lies OUTSIDE both side flaps' Half-B ramps, trapping them inward.
                            // - Center locking tongue (or twin inner locking feet in double-lock mode) extends past W/2 by lip (FootH)
                            //   and dives BEHIND both side flaps' Half-A retaining wings with guaranteed overlap engageW (= sideDepth - shoulderX > 0)!
                            double inL = gapL;
                            double footDrop = d + lip;
                            double shoulderR = Math.Min(2.0, Math.Min(d * 0.18, Math.Max(0.5, (shoulderX - inL) * 0.35)));
                            double spanInner = l - 2 * shoulderX;
                            bool useDouble = doublePlug && spanInner >= 2 * engageW + 12.0;

                            if (inL > 0.1) { a.P(inL, 0); foldLeftInset = inL; foldRightInset = inL; }
                            a.P(inL, -d + shoulderR);
                            a.P(inL + shoulderR, -d);

                            if (useDouble)
                            {
                                // Double-lock (底部双插): twin symmetric inner locking feet straddling each side flap's catch edge
                                double maxPlugW = (spanInner - 8.0) * 0.46;
                                double plugW = Math.Min(maxPlugW, Math.Max(engageW + 4.0, Math.Min(l * 0.24, engageW * 1.45)));
                                double tipChamfer = Math.Min(lip * 0.42, Math.Min(plugW * 0.22, 5.0));
                                double innerBevel = Math.Min(2.5, Math.Min(lip * 0.25, (spanInner - 2 * plugW) * 0.22));

                                // Left locking foot [shoulderX .. shoulderX + plugW]
                                a.P(shoulderX, -d);
                                a.P(shoulderX, -footDrop + tipChamfer);
                                a.P(shoulderX + tipChamfer, -footDrop);
                                a.P(shoulderX + plugW - tipChamfer, -footDrop);
                                a.P(shoulderX + plugW, -footDrop + tipChamfer);
                                a.P(shoulderX + plugW + innerBevel, -d);

                                // Center flush bridge at -d (easy thumb push-in) -> Right locking foot [l - shoulderX - plugW .. l - shoulderX]
                                a.P(l - shoulderX - plugW - innerBevel, -d);
                                a.P(l - shoulderX - plugW, -footDrop + tipChamfer);
                                a.P(l - shoulderX - plugW + tipChamfer, -footDrop);
                                a.P(l - shoulderX - tipChamfer, -footDrop);
                                a.P(l - shoulderX, -footDrop + tipChamfer);
                                a.P(l - shoulderX, -d);

                                if (!annotatedSnapFoot)
                                {
                                    annotatedSnapFoot = true;
                                    p.AnnotateSpan("FootW", "插脚宽", engageW,
                                        new Point(x + shoulderX, h + d + lip * 0.5),
                                        new Point(x + shoulderX + engageW, h + d + lip * 0.5),
                                        new Rect(x + shoulderX, h + d, plugW, lip), 1);
                                    p.AnnotateSpan("FootH", "插脚高", lip,
                                        new Point(x + l - shoulderX - plugW * 0.5, h + d),
                                        new Point(x + l - shoulderX - plugW * 0.5, h + footDrop),
                                        new Rect(x + l - shoulderX - plugW, h + d, plugW, lip), 1);
                                    p.AnnotateSpan("BottomDoubleLock", "锁底插片 · 双插", footDrop,
                                        new Point(x + l * 0.5, h), new Point(x + l * 0.5, h + d),
                                        new Rect(x + inL, h, l - 2 * inL, footDrop), 2);
                                }
                            }
                            else
                            {
                                // Standard Single-Lock (经典 1-2-3 居中单插舌): continuous locking tongue catching both side wings
                                double tipChamfer = Math.Min(lip * 0.45, Math.Min(spanInner * 0.16, 6.0));
                                a.P(shoulderX, -d);
                                a.P(shoulderX, -footDrop + tipChamfer);
                                a.P(shoulderX + tipChamfer, -footDrop);
                                a.P(l - shoulderX - tipChamfer, -footDrop);
                                a.P(l - shoulderX, -footDrop + tipChamfer);
                                a.P(l - shoulderX, -d);

                                if (!annotatedSnapFoot)
                                {
                                    annotatedSnapFoot = true;
                                    // Highlight left locking bite [shoulderX .. sideDepth] (width = engageW) & protrusion height lip
                                    p.AnnotateSpan("FootW", "插脚宽", engageW,
                                        new Point(x + shoulderX, h + d + lip * 0.5),
                                        new Point(x + shoulderX + engageW, h + d + lip * 0.5),
                                        new Rect(x + shoulderX, h + d, engageW, lip), 1);
                                    p.AnnotateSpan("FootH", "插脚高", lip,
                                        new Point(x + l - shoulderX - engageW * 0.5, h + d),
                                        new Point(x + l - shoulderX - engageW * 0.5, h + footDrop),
                                        new Rect(x + l - shoulderX - engageW, h + d, engageW, lip), 1);
                                    p.AnnotateSpan("BottomDoubleLock", "锁底插片", footDrop,
                                        new Point(x + l * 0.5, h), new Point(x + l * 0.5, h + d),
                                        new Rect(x + inL, h, l - 2 * inL, footDrop), 2);
                                }
                            }

                            a.P(l - inL - shoulderR, -d);
                            a.P(l - inL, -d + shoulderR);
                            if (inL > 0.1) a.P(l - inL, 0);
                        }
                        else
                        {
                            // STEP 2 (Folded 2nd, middle layer z=+1): 两侧对称锁底卡翼 (Side Interlocking Wings)
                            // Half A (adjacent to lockMainPanel / 底部大片, width 0..W/2):
                            //   Full retaining wing of depth sideDepth — supports 底部大片 from outside & catches 锁底插片!
                            // Step at W/2 (locking catch shoulder):
                            //   Sharp inward step from sideDepth down to hookDepth with slight anti-slip undercut!
                            // Half B (adjacent to lockFootPanel / 锁底插片, width W/2..W):
                            //   Diagonal support ramp from hookDepth back to corner — trapped INSIDE 锁底插片's outer body!
                            bool mainIsOnLeftEdge = (i == 1 && lockMainPanel == 0) || (i == 3 && lockMainPanel == 2);
                            double inW = rg > 0 ? Math.Min(rg, w * 0.08) : 0;
                            double halfW = w * 0.5;
                            double stepClear = Math.Min(w * 0.03, Math.Max(0.4, t * 0.6));
                            double leadC = Math.Min(w * 0.08, Math.Min(sideDepth * 0.16, 4.0));
                            double yLead = Math.Min(sideDepth * 0.15, 3.0);
                            double undercut = Math.Min(1.4, Math.Max(0.0, (halfW - stepClear - inW - leadC) * 0.12));
                            double baseDrop = Math.Min(hookDepth * 0.25, 2.5);

                            if (inW > 0.1) { a.P(inW, 0); foldLeftInset = inW; foldRightInset = inW; }

                            if (mainIsOnLeftEdge)
                            {
                                // Left side touches 底部大片 (Half A retaining wing); Right side touches 锁底插片 (Half B ramp)
                                if (yLead > 0.5) a.P(inW, -yLead);
                                a.P(inW + leadC, -sideDepth);
                                a.P(halfW - stepClear, -sideDepth);
                                a.P(halfW - stepClear - undercut, -hookDepth);
                                a.P(w - inW, -baseDrop);
                            }
                            else
                            {
                                // Mirror image: Left side touches 锁底插片 (Half B ramp); Right side touches 底部大片 (Half A retaining wing)
                                a.P(inW, -baseDrop);
                                a.P(halfW + stepClear + undercut, -hookDepth);
                                a.P(halfW + stepClear, -sideDepth);
                                a.P(w - inW - leadC, -sideDepth);
                                if (yLead > 0.5) a.P(w - inW, -yLead);
                            }

                            if (inW > 0.1) a.P(w - inW, 0);

                            if (!annotatedSnapWing && i == 1)
                            {
                                annotatedSnapWing = true;
                                double wingMidX = mainIsOnLeftEdge ? (x + halfW * 0.5) : (x + halfW * 1.5);
                                p.AnnotateSpan("SnapWing", "锁底卡翼", sideDepth,
                                    new Point(wingMidX, h), new Point(wingMidX, h + sideDepth),
                                    new Rect(x + inW, h, w - 2 * inW, sideDepth), 2);
                            }
                        }
                    }
                    else if (handle)
                    {
                        double rise = Math.Max(28, w * 0.45), r = Math.Min(8, b * 0.12);
                        if (id >= 28 && id <= 30) rise = 18 + 6 * (id - 28);
                        Check(s.Hole >= 16 && s.Hole < l * 0.8, "提手孔宽需至少 16 mm 且小于盒长的 80%");
                        if (i % 2 == 0)
                        {
                            a.P(0, -w / 2);
                            double side = id == 12 ? 0 : id == 14 ? l * 0.04 : id == 15 ? l * 0.14 : id >= 28 ? l * 0.12 : l * 0.2;
                            if (id == 13 && i == 2) side = l * 0.05;
                            a.P(side, -w / 2); a.Append(Tongue(l - 2 * side, rise, r), side, -w / 2, 1, 1); a.P(l, -w / 2);
                            if (side > 0) { a.RemoveAt(2); a.RemoveAt(a.Count - 2); }
                            if (id == 16 || id == 30)
                            {
                                double sw = Math.Min(w * 0.08, Math.Max(slotWidth, 2.0));
                                p.OblongSlot(x + l * 0.46, -w * 0.32, l * 0.08, sw);
                            }
                            p.Fold(x, -w / 2, x + l, -w / 2);
                            double hw = Math.Min(l - 2 * side - 4, s.Hole);
                            p.Oval(x + l / 2, -w / 2 - rise / 2, hw, Math.Min(hw, Math.Min(22, rise * 0.52)));
                            if (i == 0)
                                p.AnnotateSpan("Hole", "孔宽", hw, new Point(x + l / 2 - hw / 2, -w / 2 - rise / 2), new Point(x + l / 2 + hw / 2, -w / 2 - rise / 2), new Rect(x + l / 2 - hw / 2, -w / 2 - rise * 0.75, hw, rise * 0.5), 1);
                        }
                        else
                        {
                            double inW = rg > 0 ? Math.Min(rg, b * 0.1) : 0;
                            if (inW > 0.1) { a.P(inW, 0); foldLeftInset = inW; foldRightInset = inW; }
                            a.P(b * 0.12, -Math.Min(l * 0.4, w * 0.45));
                            a.P(b * 0.88, -Math.Min(l * 0.4, w * 0.45));
                            if (inW > 0.1) a.P(b - inW, 0);
                        }
                    }
                    else if (i % 2 == 1)
                    {
                        // Side dust flaps (耳朵 / 防尘耳): true production water-gap (避位清角槽) + lead-in taper!
                        double d = s.Ear == 0 ? Math.Min(l * 0.46, w * 0.78) : s.Ear;
                        double m = Math.Min(d * 0.22, b * 0.11);
                        double wg = rg > 0 ? Math.Min(rg, b * 0.12) : 0;
                        double drop = wg > 0 ? Math.Min(Math.Max(m * 0.65, wg * 1.25), d * 0.30) : m;
                        double shoulder = Math.Min(b * 0.32, Math.Max(wg + m * 0.6, (id >= 105 && id <= 108 || thick ? 2.8 : 2.0) * m));
                        double farSide = Math.Max(wg, m);
                        if (wg > 0.05)
                        {
                            a.P(wg, 0);
                            a.P(wg, -drop);
                            a.P(shoulder, -d);
                            a.P(b - farSide, -d);
                            a.P(b - wg, -drop);
                            a.P(b - wg, 0);
                            foldLeftInset = wg;
                            foldRightInset = wg;
                            if (id >= 89 && id <= 91) p.Fold(x + wg, y - drop * sign, x + b - wg, y - drop * sign);
                            if (!annotatedRelief && top)
                            {
                                annotatedRelief = true;
                                p.AnnotateSpan("ReliefGap", "水口", wg,
                                    new Point(x, y), new Point(x + wg, y),
                                    new Rect(x - wg, y - drop * sign, wg * 2, drop), 2, 0, -drop * 0.5);
                            }
                        }
                        else
                        {
                            a.P(m, -m); a.P((id >= 105 && id <= 108 || thick ? 2.8 : 2) * m, -d); a.P(b - m, -d); a.P(b - m, -m);
                            if (id >= 89 && id <= 91) p.Fold(x + m, y - m * sign, x + b - m, y - m * sign);
                        }
                        if (!annotatedEar && top)
                        {
                            annotatedEar = true;
                            p.AnnotateSpan("Ear", "耳朵", d,
                                new Point(x + b * 0.5, y), new Point(x + b * 0.5, y - d),
                                new Rect(x, y - d, b, d), 1);
                        }
                    }
                    else if (i == (top ? topLidPanel : (second ? topLidPanel : (id == 99 ? 0 : (topLidPanel == 0 ? 2 : 0)))))
                    {
                        // Top/bottom tuck lid + tuck flap with production corner relief (水口), lock slit (锁口), & lead-in chamfer
                        double m = Math.Min(l * 0.055, Math.Max(0.5, t * (thick ? 2 : 1)));
                        double wg = rg > 0 ? Math.Min(rg * 0.5, Math.Min(l * 0.04, w * 0.08)) : 0;
                        double lockIn = Math.Max(effLockSlit, Math.Max(m, wg));
                        double depth = w - (thick ? t * 0.5 : 0);
                        double effRadius = curved
                            ? Math.Min(s.Tuck, (l - 2 * m) / 2)
                            : Math.Max(s.Radius, rg > 0 ? Math.Min(2.0, Math.Min(s.Tuck * 0.35, l * 0.06)) : 0);

                        if (wg > 0.05)
                        {
                            double notchH = Math.Min(wg * 1.2, depth * 0.14);
                            a.P(wg, 0);
                            a.P(wg, -notchH);
                            if (id == 107 || id == 108) { a.P(Math.Max(m, wg), -depth * 0.85); a.P(Math.Max(m * 0.5, wg * 0.5), -depth); }
                            else a.P(0, -depth);
                            a.Append(Tongue(l - 2 * m, s.Tuck, effRadius), m, -depth, 1, 1);
                            a.P(l, -depth);
                            a.P(l - wg, -notchH);
                            a.P(l - wg, 0);
                            foldLeftInset = wg;
                            foldRightInset = wg;
                        }
                        else
                        {
                            if (id == 107 || id == 108) { a.P(m, -depth * 0.85); a.P(m * 0.5, -depth); }
                            else a.P(0, -depth);
                            a.Append(Tongue(l - 2 * m, s.Tuck, effRadius), m, -depth, 1, 1);
                            a.P(l, -depth);
                        }

                        if (hanging || (id >= 92 && id <= 95) || id == 106 || id == 108)
                            p.Oval(x + l / 2, y - sign * depth * 0.7, l * 0.34, Math.Min(l * 0.12, depth * 0.12));
                        p.Fold(x + lockIn, y - sign * depth, x + l - lockIn, y - sign * depth);
                        if (lockIn > m)
                            foreach (double pos in new[] { m, l - lockIn })
                            {
                                DielinePath slit = new DielinePath(false);
                                slit.P(x + pos, y - sign * depth);
                                slit.P(x + pos + lockIn - m, y - sign * depth);
                                p.Cuts.Add(slit);
                            }

                        if (top)
                        {
                            // Exact SLQMF Photo 3 annotations: 插口 (Tuck), 锁口 (LockSlit / Lock), 盖子位置 (TopPanelPos)
                            double yTuckRoot = y - depth;
                            double yTuckTip = y - depth - s.Tuck;
                            p.AnnotateSpan("Tuck", "插口", s.Tuck,
                                new Point(x + l * 0.5, yTuckRoot), new Point(x + l * 0.5, yTuckTip),
                                new Rect(x + m, yTuckTip, l - 2 * m, s.Tuck), 1);
                            if (lockIn > m)
                            {
                                Rect slitRect = new Rect(x + l - lockIn, yTuckRoot - 3, lockIn - m + 2, 6);
                                p.AnnotateSpan("LockSlit", "锁口", effLockSlit,
                                    new Point(x + l - lockIn, yTuckRoot), new Point(x + l - m, yTuckRoot),
                                    slitRect, 1, 8, -4);
                            }
                            p.AnnotateSpan("TopPanelPos", topLidPanel == 0 ? "盖子 · 上一" : "盖子 · 上三", depth,
                                new Point(x + l * 0.5, y), new Point(x + l * 0.5, yTuckRoot),
                                new Rect(x, yTuckTip, l, depth + s.Tuck), 2);
                        }
                    }
                    else if ((hanging && (top || id == 70 || id == 75 || (id >= 81 && id <= 88))) || (id >= 92 && id <= 95 && (!top || id >= 94)))
                    {
                        Check(s.Hole >= 8 && s.Hole < l * 0.8, "挂孔宽度需至少 8 mm 且小于盒长的 80%");
                        double rise = Math.Max(25, s.Tuck + 10);
                        double side = id == 70 ? l * 0.12 : id == 74 || id == 75 ? l * 0.23 : 0;
                        Check(s.Hole < l - 2 * side - 2, "挂孔超出吊耳");
                        a = new DielinePath();
                        a.P(0, 0);
                        if (side > 0) { p.Fold(x + side, y, x + l - side, y); fold = false; }
                        a.Append(Tongue(l - 2 * side, rise, curved ? Math.Min(rise * 0.8, l * 0.24) : s.Radius), side, 0, 1, 1);
                        if (id >= 97 && id <= 100)
                            foreach (int z in new[] { -1, 1 }) p.Oval(x + l / 2, y - sign * (rise / 2 + z * rise * 0.2), s.Hole, 5);
                        else
                            p.Oval(x + l / 2, y - sign * rise / 2, s.Hole, 7);
                        if (top)
                            p.AnnotateSpan("Hole", "孔宽", s.Hole, new Point(x + l / 2 - s.Hole / 2, y - rise / 2), new Point(x + l / 2 + s.Hole / 2, y - rise / 2), new Rect(x + l / 2 - s.Hole / 2, y - rise / 2 - 4, s.Hole, 8), 1);
                    }
                    else
                    {
                        fold = false;
                        a = Notch(b, s.Finger);
                        if (top && s.Finger > 0)
                            p.AnnotateSpan("Finger", "指扣", s.Finger, new Point(x + b / 2 - s.Finger / 2, y), new Point(x + b / 2 + s.Finger / 2, y), new Rect(x + b / 2 - s.Finger / 2, y, s.Finger, s.Finger / 2), 2);
                    }
                    a.P(b, 0);
                    edge.Append(a, x, y, 1, sign, !top);
                    if (fold) p.Fold(x + foldLeftInset, y, x + b - foldRightInset, y);
                }
            }
            if (id == 211) foreach (double pos in new[] { l * 0.25, l * 0.75 }) p.Oval(pos, h * 0.5, l * 0.25, Math.Min(h * 0.32, l * 0.21));
            if (id == 25) p.Oval(l / 2, h / 2, l * 0.72, Math.Min(h * 0.31, l * 0.35));
            if (id == 129) p.Oval(l / 2, h / 2, l * 0.8, Math.Min(h * 0.76, l * 0.65));
            if (id == 111 || id == 112)
            {
                DielinePart copy = new DielinePart("第二片", 0, 0, l, h);
                double bevel2 = Math.Min(g * 0.4, h * 0.15);
                edge.P(-g, h - bevel2);
                edge.P(-g, bevel2);
                p.AnnotateSpan("Glue", "糊口", g, new Point(-g, h * 0.42), new Point(0, h * 0.42), new Rect(-g, 0, g, h), 1);
                foreach (DielinePath path in p.Cuts.Concat(p.Folds).Concat(p.ReverseFolds))
                {
                    DielinePath dest = path == edge ? copy.Edge : new DielinePath(path.Closed);
                    dest.Append(path, 0, 0, -1, 1);
                    if (path != edge)
                    {
                        if (p.ReverseFolds.Contains(path)) copy.ReverseFolds.Add(dest);
                        else if (path.Closed) copy.Cuts.Add(dest);
                        else copy.Folds.Add(dest);
                    }
                }
                Add(p);
                Add(copy);
                return;
            }
            // Angled glue-flap lead-in chamfer (20°-30°) + corner relief
            double bevel = Math.Min(Math.Max(g * 0.38, rg), h * 0.18);
            edge.P(-g, h - bevel);
            edge.P(-g, bevel);
            p.AnnotateSpan("Glue", "糊口", g, new Point(-g, h * 0.45), new Point(0, h * 0.45), new Rect(-g, 0, g, h), 1);
            Add(p);
        }

        private DielinePart Tray(string name, double L, double W, double H, double finger)
        {
            DielinePart p = new DielinePart(name, 0, 0, L, W);
            DielinePath a = p.Edge;
            double ear = g;
            double m = Math.Max(Math.Min(ear * 0.25, H * 0.14), reliefGap > 0 ? Math.Min(reliefGap * 0.6, Math.Min(ear * 0.3, H * 0.18)) : 0);
            Action<bool> half = delegate(bool upper)
            {
                double x = upper ? 0 : L, y = upper ? 0 : W, d = upper ? 1 : -1;
                DielinePath q = new DielinePath();
                q.P(-H, 0); q.P(-H + m, -ear); q.P(-m, -ear); q.P(0, 0);
                q.P(m, -H); q.Append(Notch(L - 2 * m, finger), m, -H, 1, 1); q.P(L, 0);
                q.P(L + m, -ear); q.P(L + H - m, -ear); q.P(L + H, 0);
                a.Append(q, x, y, d, d);
                p.Fold(-H, y, L + H, y);
            };
            half(true);
            half(false);
            p.Fold(0, 0, 0, W);
            p.Fold(L, 0, L, W);
            p.AnnotateSpan("L", "长", L, new Point(0, W * 0.5), new Point(L, W * 0.5), new Rect(0, 0, L, W), 0);
            p.AnnotateSpan("W", "宽", W, new Point(L * 0.35, 0), new Point(L * 0.35, W), new Rect(0, 0, L, W), 0);
            p.AnnotateSpan("H", "高", H, new Point(-H, W * 0.5), new Point(0, W * 0.5), new Rect(-H, 0, H, W), 0);
            p.AnnotateSpan("Glue", "糊耳", ear, new Point(-H * 0.5, -ear), new Point(-H * 0.5, 0), new Rect(-H, -ear, H, ear), 1);
            return p;
        }

        private void Book()
        {
            double margin = s.Gap + t, hinge = 2 * t + s.Gap, cover = l + 2 * margin, deep = w + 2 * margin, spine = h + 2 * t;
            Check(s.Wrap >= 3 && s.Wrap < Math.Min(cover, deep) / 2, "包边请设为 3 mm 至短边的一半以内");
            string[] names = new string[] { "面板", "书脊", "背板" };
            for (int i = 0; i < 3; i++)
            {
                double b = i == 1 ? spine : cover;
                DielinePart panel = new DielinePart(names[i], 0, 0, b, deep);
                panel.Edge.P(0, 0); panel.Edge.P(b, 0); panel.Edge.P(b, deep); panel.Edge.P(0, deep);
                Add(panel);
            }
            double B = cover * 2 + spine + 2 * hinge, r = s.Wrap, c = r * 0.85;
            DielinePart p = new DielinePart("外包纸", 0, 0, B, deep);
            DielinePath a = p.Edge;
            a.P(-r, -r + c); a.P(-r + c, -r); a.P(B + r - c, -r); a.P(B + r, -r + c);
            a.P(B + r, deep + r - c); a.P(B + r - c, deep + r); a.P(-r + c, deep + r); a.P(-r, deep + r - c);
            foreach (double x in new[] { 0, cover, cover + hinge, B - cover - hinge, B - cover, B }) p.Fold(x, 0, x, deep);
            p.Fold(0, 0, B, 0);
            p.Fold(0, deep, B, deep);
            p.AnnotateSpan("Wrap", "包边", r, new Point(-r, deep * 0.5), new Point(0, deep * 0.5), new Rect(-r, -r, r, deep + 2 * r), 1);
            Add(p);
        }

        private void Mailer()
        {
            bool lockTab = s.Style == DielineStyleId.MailerLock || id == 22 || id == 23 || id == 24 || id == 57 || id == 67 || id == 69;
            bool easy = id == 201;

            // SLQMF mailer variable bindings (0 = auto preserves exact default geometry)
            double bridgeInput = DielineSpec.ResolveMailerBridgeInput(s.Slot, s.Gap, t, h);
            double gap = Math.Max(bridgeInput, reliefGap > 0 ? Math.Min(Math.Max(2.0, t * 1.5), h * 0.4) : bridgeInput);
            double foldFlapH = s.FoldFlap > 0 ? s.FoldFlap : (h - Math.Max(t, 0.5));
            double lip = s.TabH > 0 ? s.TabH : Math.Max(1.5, t * 1.5);
            double inset = s.Bevel > 0 ? Math.Min(s.Bevel * 0.35, Math.Min(w * 0.14, h * 0.25)) : Math.Min(w * 0.09, Math.Max(h * 0.12, 2.0));
            double b = h + gap;
            double ext = b + foldFlapH;
            double tongue = s.TabW > 0 ? s.TabW : w * 0.27;

            Check(bridgeInput >= t && bridgeInput > 0 && bridgeInput < h * 0.45, "折边间距需大于 0、不小于纸厚且小于盒高的 45%");
            Check(s.FoldFlap == 0 || (s.FoldFlap >= 8 && s.FoldFlap <= h * 1.5), "折边高度需在 8 mm 至盒高 150% 之间");
            Check(s.TabH == 0 || (s.TabH >= 1.0 && s.TabH <= 18.0), "凸A（锁扣凸出高）需在 1 至 18 mm 之间");
            Check(s.TabW == 0 || (s.TabW >= 10.0 && s.TabW <= w * 0.72), "凸B（锁扣凸出宽）需在 10 mm 至盒宽 72% 之间");
            Check(w > 6 * t + 10 && l > 6 * t + 15, "长宽过小，无法容纳锁槽");
            Check(s.Radius <= Math.Min(h * 0.6, w * 0.25), "圆角过大，请减小");

            double y = -h - w, top = y - h;
            double ear = s.SideEar > 0 ? s.SideEar : (s.Ear == 0 ? Math.Min(h * 0.8, w * 0.38) : s.Ear);
            Check(ear <= w * 0.44 && ear > bridgeInput / 2, "侧耳须大于折边间距的一半且不超过盒宽的 44%");
            double lidEarW = s.LidEar > 0 ? Math.Min(s.LidEar, Math.Max(h * 1.35, 20)) : h;
            Check(s.LidEar == 0 || (s.LidEar >= 10 && s.LidEar <= h * 1.5), "盖耳宽度需在 10 mm 至盒高 150% 之间");
            Check(s.Bevel == 0 || (s.Bevel >= 2 && s.Bevel <= w * 0.35), "斜距需在 2 mm 至盒宽 35% 之间");

            double slit = Math.Min(Math.Max(slotWidth, Math.Max(1.0, t + 0.4)), Math.Min(h * 0.25, w * 0.12));
            double wg = reliefGap > 0 ? Math.Min(reliefGap, Math.Min(h * 0.14, w * 0.06)) : 0;
            double tab = l * 0.44, recvWidth = tab + 2 * slit;
            DielinePart p = new DielinePart("飞机盒", 0, 0, l, w);
            if (id != 210 && id != 67 && id != 212)
                p.WindowFace = new Rect(0, y, l, w);
            if (id == 210) { p.Oval(l / 2, y + w * 0.47, l * 0.46, Math.Min(w * 0.25, l * 0.19)); }
            if (easy)
            {
                Check(h >= 42 && l >= 50, "双封易撕结构需高 ≥ 42、长 ≥ 50 mm");
                foreach (double Y in new[] { top + h * 0.43, top + h * 0.57 }) { DielinePath q = new DielinePath(false); q.P(0, Y); q.P(l, Y); p.Tear.Add(q); }
                foreach (double Y in new[] { top + h * 0.2, top + h * 0.8 }) { DielinePath q = new DielinePath(false); q.P(5, Y); q.P(l - 5, Y); p.Guide.Add(q); }
            }
            if (id == 67) p.OblongSlot(l * 0.35, y + w * 0.12, l * 0.30, Math.Min(h * 0.14, slit));
            if (id == 212)
            {
                Check(s.Hole > 15 && s.Hole < l - 6 && s.Wrap > 15 && s.Wrap < w - 6, "插页尺寸需小于盖面并留出 6 mm 余量");
                double dx = (l - s.Hole) / 2, dy = (w - s.Wrap) / 2;
                foreach (int side in new[] { 0, 1 })
                {
                    DielinePath line = new DielinePath(false);
                    line.P(dx + side * (s.Hole - 12) + 6, y + dy - 2 + side * (s.Wrap + 4));
                    line.P(dx + side * (s.Hole + 4) - 2, y + dy + 6 + side * (s.Wrap - 12));
                    p.Cuts.Add(line);
                }
            }
            if (id == 18) p.Oval(l / 2, y - h * 0.5, l * 0.34, Math.Min(l * 0.13, h * 0.3));
            if (lockTab)
            {
                Check(s.Tuck > 0 && s.Tuck < w * 0.45 && s.Radius <= s.Tuck, "检查插舌深度与圆角，插舌应小于盒宽的 45%");
                Check(s.Finger < tab * 0.8 && s.Finger / 2 + 2 * slit < h * 0.95, "指扣直径过大");
                double tRadius = Math.Max(s.Radius, wg > 0 ? Math.Min(3.0, s.Tuck * 0.4) : 0);
                p.Edge.P(0, top); p.Edge.Append(Tongue(tab, s.Tuck, tRadius), (l - tab) / 2, top, 1, 1); p.Edge.P(l, top);
                p.Fold((l - tab) / 2, top, (l + tab) / 2, top);
                DielinePath slot = new DielinePath();
                double sx = (l - recvWidth) / 2;
                slot.P(sx, top + slit); slot.Append(Notch(recvWidth, s.Finger), sx, top + 2 * slit, 1, 1);
                slot.P(sx + recvWidth, top + slit); p.Cuts.Add(slot);
                p.OblongSlot(sx, w - slit / 2, recvWidth, slit);
                p.Fold(0, w, sx - 0.5, w); p.Fold(l - sx + 0.5, w, l, w);
                p.AnnotateSpan("Tuck", "插舌", s.Tuck, new Point(l * 0.5, top), new Point(l * 0.5, top - s.Tuck), new Rect((l - tab) / 2, top - s.Tuck, tab, s.Tuck), 1);
            }
            else
            {
                p.Edge.P(0, top); p.Edge.P(l, top); p.Fold(0, w, l, w);
            }
            p.Fold(0, y, l, y); p.Fold(0, -h, l, -h);

            double wingBevel = s.Bevel > 0 ? Math.Min(s.Bevel, w * 0.3) : Math.Max(Math.Min(h * 0.12, w * 0.06), wg);
            double aTongue = (w - tongue) / 2, zTongue = w - aTongue;

            for (int k = 0; k < 2; k++)
            {
                double x = k == 0 ? l : 0, d = k == 0 ? 1 : -1;
                DielinePath q = new DielinePath();
                q.P(0, top);
                if (id == 19 || id == 21 || id == 22 || id == 57) { q.P(0, y); }
                else if (id == 20 || id == 23 || id == 68)
                {
                    if (wg > 0.05) { q.P(0, top + wg); q.P(ear, top + Math.Max(inset, wg)); q.P(ear, y - Math.Max(inset, wg)); q.P(0, y - wg); }
                    else { q.P(ear, top + inset); q.P(ear, y - inset); q.P(0, y); }
                }
                else
                {
                    double arcR = Math.Max(4, h * 0.9 - wg);
                    if (wg > 0.05) q.P(0, top + wg);
                    q.Arc(0, top + wg + arcR, arcR, -Pi / 2, 0);
                }
                q.P(0, y);
                double r = id == 21 || id == 20 || id == 22 ? 0 : s.Radius;
                double m = Math.Max(wingBevel, wg);
                if (id == 69 || id == 67)
                {
                    if (wg > 0.05) q.P(0, y + wg);
                    q.P(lidEarW * 0.6, y + m); q.P(lidEarW - Math.Min(m, lidEarW * 0.25), -h - m);
                    if (wg > 0.05) q.P(0, -h - wg);
                }
                else
                {
                    if (wg > 0.05) q.P(0, y + wg);
                    double wingR = Math.Min(r, Math.Max(0, (w - 2 * m) * 0.42));
                    double outerX = Math.Max(wingR + 2, lidEarW - Math.Min(m * 0.4, lidEarW * 0.15));
                    q.P(outerX - wingR, y + m);
                    q.Arc(outerX - wingR, y + m + wingR, wingR, -Pi / 2, 0);
                    q.Arc(outerX - wingR, -h - m - wingR, wingR, 0, Pi / 2);
                    if (wg > 0.05) q.P(0, -h - wg);
                }
                q.P(0, -h);
                double earGap = Math.Max(Math.Min(h * 0.12, w * 0.06), wg);
                if (wg > 0.05) q.P(0, -h + wg);
                q.P(ear, -h + earGap); q.P(ear, -earGap);
                if (wg > 0.05) q.P(0, -wg);
                q.P(0, 0);

                double sideGap = wg > 0.05 ? Math.Min(wg * 0.8, w * 0.04) : 0;
                if (sideGap > 0.05) q.P(0, sideGap);
                q.P(h, sideGap); q.P(b, sideGap); q.P(ext, Math.Max(inset, sideGap + 1.0));
                q.P(ext, aTongue); q.P(ext + lip, aTongue + earGap * 0.4); q.P(ext + lip, zTongue - earGap * 0.4); q.P(ext, zTongue);
                q.P(ext, w - Math.Max(inset, sideGap + 1.0)); q.P(b, w - sideGap); q.P(h, w - sideGap);
                if (sideGap > 0.05) q.P(0, w - sideGap);
                q.P(0, w);

                if (wg > 0.05) q.P(0, w + wg);
                q.P(ear, w + earGap); q.P(ear, w + h - earGap);
                if (wg > 0.05) q.P(0, w + h - wg);
                q.P(0, w + h);

                if (id == 57 || id == 19)
                {
                    int i0 = q.FindIndex(pt => pt.X == 0 && Math.Abs(pt.Y - 0) < 0.0001);
                    int j0 = q.FindIndex(pt => pt.X == 0 && Math.Abs(pt.Y - w) < 0.0001);
                    if (i0 >= 0 && j0 > i0)
                    {
                        q.RemoveRange(i0 + 1, j0 - i0 - 1);
                        q.Insert(i0 + 1, new Point(0, sideGap));
                        q.Insert(i0 + 2, new Point(h, sideGap));
                        q.Insert(i0 + 3, new Point(h, w - sideGap));
                        q.Insert(i0 + 4, new Point(0, w - sideGap));
                    }
                }
                p.Edge.Append(q, x, 0, d, 1, k == 1);
                if (id != 19 && id != 21 && id != 22 && id != 57) p.Fold(x, top + wg, x, y - wg);
                p.Fold(x, y + wg, x, -h - wg);
                p.Fold(x, -h + wg, x, -wg);
                if (id == 57 || id == 19)
                {
                    p.Fold(x, sideGap, x, w - sideGap);
                    p.Fold(x, w + wg, x, w + h - wg);
                    continue;
                }
                p.Fold(x, sideGap, x, aTongue - 0.5);
                p.Fold(x, zTongue + 0.5, x, w - sideGap);
                p.Fold(x, w + wg, x, w + h - wg);
                p.Fold(x + d * h, sideGap, x + d * h, w - sideGap);
                p.FoldOrReverse(reverseCrease, x + d * b, sideGap, x + d * b, w - sideGap);
                p.OblongSlot(x - slit / 2, aTongue - 0.5, slit, tongue + 1);
            }

            // SLQMF structural part annotations on classic Mailer boxes
            p.AnnotateSpan("L", "长", l, new Point(0, w * 0.5), new Point(l, w * 0.5), new Rect(0, 0, l, w), 0);
            p.AnnotateSpan("W", "宽", w, new Point(l * 0.35, 0), new Point(l * 0.35, w), new Rect(0, 0, l, w), 0);
            p.AnnotateSpan("H", "高", h, new Point(l * 0.65, -h), new Point(l * 0.65, 0), new Rect(0, -h, l, h), 0);
            p.AnnotateSpan("SideEar", "侧耳", ear, new Point(l, -h * 0.5), new Point(l + ear, -h * 0.5), new Rect(l, -h, ear, h), 1);
            p.AnnotateSpan("LidEar", "盖耳", lidEarW, new Point(l, y + w * 0.5), new Point(l + lidEarW, y + w * 0.5), new Rect(l, y, lidEarW, w), 1);
            p.AnnotateSpan("Bevel", "斜距", wingBevel, new Point(l + lidEarW * 0.45, y), new Point(l + lidEarW * 0.45, y + wingBevel), new Rect(l, y, lidEarW, wingBevel), 2);
            if (id != 57 && id != 19)
            {
                p.AnnotateSpan("Gap", "背脊", gap, new Point(l + h, w * 0.2), new Point(l + b, w * 0.2), new Rect(l + h, 0, gap, w), 1);
                p.AnnotateSpan("FoldFlap", "折边", foldFlapH, new Point(l + b, w * 0.78), new Point(l + ext, w * 0.78), new Rect(l + b, 0, foldFlapH, w), 1);
                p.AnnotateSpan("TabH", "凸A", lip,
                    new Point(l + ext, aTongue), new Point(l + ext + lip, aTongue),
                    new Rect(l + ext, aTongue, lip, tongue), 1, 14, -8);
                p.AnnotateSpan("TabW", "凸B", tongue,
                    new Point(l + ext + lip * 0.5, aTongue), new Point(l + ext + lip * 0.5, zTongue),
                    new Rect(l + ext, aTongue, lip, tongue), 1, 16, 4);
                p.AnnotateSpan("SlotWidth", "开槽", slit, new Point(l - slit / 2, aTongue + tongue * 0.5), new Point(l + slit / 2, aTongue + tongue * 0.5), new Rect(l - slit / 2, aTongue, slit, tongue), 1);
            }
            if (wg > 0.05)
                p.AnnotateSpan("ReliefGap", "水口", wg, new Point(l, -wg), new Point(l, wg), new Rect(l - wg, -wg, wg * 2, wg * 2), 2);

            Add(p);
        }
    }
}
