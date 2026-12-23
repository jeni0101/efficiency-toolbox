using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Toolbox.Dieline
{
    public sealed class DielineFieldSpec
    {
        public string Key { get; private set; }
        public string Label { get; private set; }
        public string Section { get; private set; }
        public bool IsInteger { get; private set; }
        public bool IsAdvanced { get; private set; }

        public DielineFieldSpec(string key, string label, string section, bool isInteger = false, bool isAdvanced = false)
        {
            Key = key;
            Label = label;
            Section = section;
            IsInteger = isInteger;
            IsAdvanced = isAdvanced;
        }
    }

    public sealed class DielineBoxProfile
    {
        public string Summary { get; set; }
        public string Pros { get; set; }
        public string Cons { get; set; }
        public string MaterialClass { get; set; }
        public double RecommendedMinBoardMm { get; set; }
        public double RecommendedMaxBoardMm { get; set; }
        public double DefaultBoardMm { get; set; }
        public string RecommendedMaterialName { get; set; }
        public int LoadRating { get; set; }
        public bool HasBuiltInWindow { get; set; }
        public bool HasHandle { get; set; }
        public bool HasHanger { get; set; }
        public bool HasTearZipper { get; set; }
        public bool IsDoubleWall { get; set; }
        public bool IsGlueFree { get; set; }
        public bool IsRigidGift { get; set; }
        public bool IsDisplay { get; set; }
        public bool IsDividerOrInsert { get; set; }
        public bool IsTuckBox { get; set; }
        public string[] Scenarios { get; set; }
        public string[] StructuralTags { get; set; }

        public DielineBoxProfile()
        {
            Summary = "";
            Pros = "";
            Cons = "";
            MaterialClass = "Card";
            RecommendedMinBoardMm = 0.35;
            RecommendedMaxBoardMm = 1.5;
            DefaultBoardMm = 0.5;
            RecommendedMaterialName = "厚卡";
            LoadRating = 2;
            Scenarios = new string[0];
            StructuralTags = new string[0];
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["summary"] = Summary ?? "";
            d["pros"] = Pros ?? "";
            d["cons"] = Cons ?? "";
            d["materialClass"] = MaterialClass ?? "Card";
            d["recommendedMinBoardMm"] = RecommendedMinBoardMm;
            d["recommendedMaxBoardMm"] = RecommendedMaxBoardMm;
            d["defaultBoardMm"] = DefaultBoardMm;
            d["recommendedMaterial"] = RecommendedMaterialName ?? "";
            d["loadRating"] = LoadRating;
            d["hasBuiltInWindow"] = HasBuiltInWindow;
            d["hasHandle"] = HasHandle;
            d["hasHanger"] = HasHanger;
            d["hasTearZipper"] = HasTearZipper;
            d["isDoubleWall"] = IsDoubleWall;
            d["isGlueFree"] = IsGlueFree;
            d["isRigidGift"] = IsRigidGift;
            d["isDisplay"] = IsDisplay;
            d["isDividerOrInsert"] = IsDividerOrInsert;
            d["isTuckBox"] = IsTuckBox;
            d["scenarios"] = Scenarios != null ? new List<string>(Scenarios) : new List<string>();
            d["structuralTags"] = StructuralTags != null ? new List<string>(StructuralTags) : new List<string>();
            return d;
        }
    }

    public sealed class DielineRecommendationQuery
    {
        public string Query { get; set; }
        public string ProductName { get; set; }
        public string Scenario { get; set; }
        public string LoadLevel { get; set; }
        public double? LengthMm { get; set; }
        public double? WidthMm { get; set; }
        public double? HeightMm { get; set; }
        public bool? RequireWindow { get; set; }
        public bool? RequireHandle { get; set; }
        public bool? RequireHanger { get; set; }
        public bool? RequireGlueFree { get; set; }
        public bool? RequireDoubleWall { get; set; }
        public bool? RequireTearStrip { get; set; }
        public bool? PreferRigidGift { get; set; }
        public List<string> ExcludedKeywords { get; set; }
        public int Limit { get; set; }

        public DielineRecommendationQuery()
        {
            Query = "";
            ProductName = "";
            Scenario = "";
            LoadLevel = "";
            ExcludedKeywords = new List<string>();
            Limit = 5;
        }
    }

    public sealed class DielineRecommendation
    {
        public DielineDesign Design { get; set; }
        public DielineBoxProfile Profile { get; set; }
        public int Score { get; set; }
        public List<string> MatchedReasons { get; set; }
        public List<string> TradeOffs { get; set; }
        public string RecommendedMaterial { get; set; }
        public double RecommendedBoardMm { get; set; }
        public string RecommendedOrientation { get; set; }
        public double SuggestedL { get; set; }
        public double SuggestedW { get; set; }
        public double SuggestedH { get; set; }

        public DielineRecommendation()
        {
            MatchedReasons = new List<string>();
            TradeOffs = new List<string>();
            RecommendedMaterial = "";
            RecommendedOrientation = "";
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            if (Design != null)
            {
                d["id"] = Design.Id;
                d["code"] = Design.Code;
                d["name"] = Design.Name;
                d["group"] = Design.Group;
                d["family"] = Design.Family.ToString();
                d["supportsWindow"] = Design.SupportsWindow;
                d["isLockBottom"] = Design.IsLockBottomBox;
                d["isFactoryMailer"] = Design.IsFactoryMailer;
            }
            d["score"] = Score;
            d["reasons"] = new List<string>(MatchedReasons);
            d["tradeOffs"] = new List<string>(TradeOffs);
            d["recommendedMaterial"] = RecommendedMaterial ?? "";
            d["recommendedBoardMm"] = RecommendedBoardMm;
            d["recommendedOrientation"] = RecommendedOrientation ?? "";
            if (SuggestedL > 0 && SuggestedW > 0)
            {
                d["suggestedL"] = SuggestedL;
                d["suggestedW"] = SuggestedW;
                if (SuggestedH > 0) d["suggestedH"] = SuggestedH;
            }
            if (Profile != null)
            {
                d["summary"] = Profile.Summary ?? "";
                d["pros"] = Profile.Pros ?? "";
                d["cons"] = Profile.Cons ?? "";
                d["loadRating"] = Profile.LoadRating;
                d["materialClass"] = Profile.MaterialClass ?? "";
            }
            return d;
        }
    }

    public sealed class DielineDesign
    {
        private static readonly int[] NoHeightIds = new int[] { 77, 79, 109, 115, 117, 205, 209, 214 };
        private static readonly int[] FlatGlueIds = new int[] { 34, 76, 109, 115, 116, 118, 119, 137, 138, 205, 214 };
        private static readonly int[] LatchIds = new int[] { 22, 23, 24, 57, 67, 69, 210, 215, 216, 217, 218, 219, 220, 221, 222 };

        public int Id { get; set; }
        public DielineStyleId Family { get; set; }
        public string Group { get; set; }
        public string Name { get; set; }
        public string[] Aliases { get; set; }

        public string Code
        {
            get { return Id >= 200 ? "N" + (Id - 200).ToString("00") : "HX" + Id; }
        }

        public string Title
        {
            get { return Name + "  ·  " + Code; }
        }

        public bool SupportsHeight
        {
            get { return Array.IndexOf(NoHeightIds, Id) < 0; }
        }

        public bool IsOpenCanvas
        {
            get { return Id == 209; }
        }

        public bool SupportsWindow
        {
            get { return Id != 209; }
        }

        public bool IsHalfPiece
        {
            get { return Id == 10 || Id == 32; }
        }

        public bool IsFactoryMailer
        {
            get { return Id >= 215 && Id <= 222; }
        }

        public bool IsSnapLockBottom
        {
            get
            {
                int series = (Id >= 41 && Id <= 48) ? Id - 40 : (Id >= 81 && Id <= 88) ? Id - 80 : Id;
                bool auto = series == 8 || Id == 66 || Id == 112 || Id == 127;
                bool bottom = Family == DielineStyleId.Lock || Family == DielineStyleId.Handle || series == 7 || auto || Id == 126;
                return bottom && !auto;
            }
        }

        public bool IsLockBottomBox
        {
            get
            {
                int series = (Id >= 41 && Id <= 48) ? Id - 40 : (Id >= 81 && Id <= 88) ? Id - 80 : Id;
                return Family == DielineStyleId.Lock
                    || Family == DielineStyleId.Handle
                    || series == 7
                    || series == 8
                    || Id == 66
                    || Id == 112
                    || Id == 126
                    || Id == 127;
            }
        }

        public bool IsTubularCarton
        {
            get
            {
                return Family == DielineStyleId.Lock
                    || Family == DielineStyleId.Reverse
                    || Family == DielineStyleId.Straight
                    || Family == DielineStyleId.Hanger
                    || Family == DielineStyleId.Handle
                    || Family == DielineStyleId.Bag
                    || Family == DielineStyleId.Tissue
                    || Id == 126
                    || Id == 127;
            }
        }

        public bool RequiresLengthGeWidth
        {
            get
            {
                return IsLockBottomBox
                    || Family == DielineStyleId.Case
                    || Family == DielineStyleId.HalfCase
                    || Family == DielineStyleId.Bag;
            }
        }

        public bool SupportsPanelPositions
        {
            get
            {
                return Family == DielineStyleId.Reverse
                    || Family == DielineStyleId.Straight
                    || Family == DielineStyleId.Lock
                    || Family == DielineStyleId.Hanger
                    || Family == DielineStyleId.Tissue;
            }
        }

        public DielineBoxProfile Profile
        {
            get { return DielineCatalog.GetProfile(Id); }
        }

        public bool HasGlueFlap
        {
            get
            {
                DielineStyleId f = Family;
                bool mail = f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return;
                return (!mail && f != DielineStyleId.Flat && (f != DielineStyleId.Tray || Id < 58 || Id == 206))
                    || Array.IndexOf(FlatGlueIds, Id) >= 0;
            }
        }

        public bool HasDoubleWallRollOver
        {
            get
            {
                if (IsFactoryMailer) return true;
                bool mail = Family == DielineStyleId.Mailer || Family == DielineStyleId.MailerLock || Family == DielineStyleId.Return;
                if (mail && Id != 19 && Id != 57) return true;
                if (Family == DielineStyleId.Tray && Id >= 58 && Id <= 64) return true;
                return false;
            }
        }

        public bool HasBuiltInWindow
        {
            get
            {
                return Id == 25 || Id == 129 || Id == 204 || Id == 210 || Id == 211 || Id == 214;
            }
        }

        public bool WindowOnTopLid
        {
            get
            {
                return Family == DielineStyleId.Mailer
                    || Family == DielineStyleId.MailerLock
                    || Family == DielineStyleId.Return
                    || Family == DielineStyleId.Tray
                    || Family == DielineStyleId.LidBase
                    || Family == DielineStyleId.Book
                    || Family == DielineStyleId.Drawer
                    || Family == DielineStyleId.Display;
            }
        }

        public string[] GetApplicableParamKeys()
        {
            List<string> keys = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> addKey = delegate(string k)
            {
                if (!string.IsNullOrWhiteSpace(k) && seen.Add(k))
                    keys.Add(k);
            };

            DielineFieldSpec[] visible = GetVisibleFields();
            for (int i = 0; i < visible.Length; i++)
                addKey(visible[i].Key);

            addKey("Basis");

            DielineStyleId f = Family;
            bool isMailer = f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return;
            bool isCartonOrLock = f == DielineStyleId.Reverse || f == DielineStyleId.Straight || f == DielineStyleId.Lock || f == DielineStyleId.Hanger || f == DielineStyleId.Handle || f == DielineStyleId.Tissue;

            if (isMailer)
            {
                addKey("Gap"); // Mailer bridge alias (背脊)
                addKey("Ear"); // Alias for SideEar
            }
            if (isCartonOrLock && Id != 71 && Id != 72 && f != DielineStyleId.Handle)
            {
                addKey("Lock"); // Alias for LockSlit
            }
            if (isMailer || isCartonOrLock || f == DielineStyleId.Case || f == DielineStyleId.HalfCase || f == DielineStyleId.Tray || f == DielineStyleId.LidBase || f == DielineStyleId.Book || f == DielineStyleId.Drawer)
            {
                addKey("EnableRelief");
                addKey("ReliefGap");
            }
            if (HasDoubleWallRollOver || Id == 16 || Id == 30 || Id == 67 || Id == 123 || Id == 125)
            {
                addKey("SlotWidth");
            }
            if (HasDoubleWallRollOver || f == DielineStyleId.Bag || (IsLockBottomBox && !IsSnapLockBottom))
            {
                addKey("EnableReverseCrease");
            }
            if (SupportsPanelPositions && Id != 71 && Id != 72)
            {
                addKey("TopPanelPos");
            }
            if (IsSnapLockBottom)
            {
                addKey("BottomMainPos");
                addKey("BottomDoubleLock");
            }
            if (IsTubularCarton && SupportsHeight)
            {
                addKey("BottomOrientation");
            }
            addKey("Custom");
            return keys.ToArray();
        }

        public bool IsParamApplicable(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;
            string canonical = NormalizeParamKeyForApplicability(key);
            if (string.IsNullOrEmpty(canonical))
                return true; // Non-structural / UI / session control keys are always allowed
            string[] allowed = GetApplicableParamKeys();
            for (int i = 0; i < allowed.Length; i++)
            {
                if (string.Equals(allowed[i], canonical, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string NormalizeParamKeyForApplicability(string key)
        {
            string k = key.Trim().ToLowerInvariant();
            if (k == "l" || k == "length") return "L";
            if (k == "w" || k == "width") return "W";
            if (k == "h" || k == "height") return "H";
            if (k == "board" || k == "thickness" || k == "material" || k == "stock" || k == "paper") return "Board";
            if (k == "basis" || k == "dimensionbasis") return "Basis";
            if (k == "glue") return "Glue";
            if (k == "tuck") return "Tuck";
            if (k == "ear") return "Ear";
            if (k == "radius") return "Radius";
            if (k == "finger") return "Finger";
            if (k == "gap") return "Gap";
            if (k == "lid") return "Lid";
            if (k == "slot") return "Slot";
            if (k == "wrap") return "Wrap";
            if (k == "hole") return "Hole";
            if (k == "lock") return "Lock";
            if (k == "lockslit" || k == "锁口") return "LockSlit";
            if (k == "rows") return "Rows";
            if (k == "cols") return "Cols";
            if (k == "enablerelief" || k == "relief" || k == "watergapenabled") return "EnableRelief";
            if (k == "reliefgap" || k == "watergap") return "ReliefGap";
            if (k == "slotwidth" || k == "lockslotwidth") return "SlotWidth";
            if (k == "enablereversecrease" || k == "reversecrease") return "EnableReverseCrease";
            if (k == "foldflap" || k == "折边") return "FoldFlap";
            if (k == "tabh" || k == "凸a") return "TabH";
            if (k == "tabw" || k == "凸b") return "TabW";
            if (k == "sideear" || k == "侧耳") return "SideEar";
            if (k == "lidear" || k == "盖耳") return "LidEar";
            if (k == "bevel" || k == "斜距") return "Bevel";
            if (k == "toppanelpos" || k == "盖子位置") return "TopPanelPos";
            if (k == "bottommainpos" || k == "底部大片位置" || k == "flipbottomlock") return "BottomMainPos";
            if (k == "bottomdoublelock" || k == "底部双插") return "BottomDoubleLock";
            if (k == "footh" || k == "插脚高") return "FootH";
            if (k == "footw" || k == "插脚宽") return "FootW";
            if (k == "bottomorientation" || k == "orientation" || k == "lockbottomorientation" || k == "锁底面朝向") return "BottomOrientation";
            if (k == "winw" || k == "windowwidth" || k == "window" || k == "haswindow") return "WinW";
            if (k == "winh" || k == "windowheight") return "WinH";
            if (k == "offsetx" || k == "windowoffsetx") return "OffsetX";
            if (k == "offsety" || k == "windowoffsety") return "OffsetY";
            if (k == "custom" || k == "customlines") return "Custom";
            return "";
        }

        public string HintText
        {
            get
            {
                if (Id == 7) return "上翻盖下扣底（1-2-3 互锁锁底）：L×W 为锁底与顶盖面，H 为盒高；底部大片先折入、两侧卡翼居中限位、插脚片最后卡入锁紧";
                if (Id == 8) return "上翻盖自动扣底：L×W 为锁底与顶盖面，H 为盒高；出厂预粘 45° 斜折翼，撑开盒身即自动锁底";
                if (Id == 215) return "厂用双壁前扣结构：双竖向底锁槽 + 前壁防脱中扣/U形指孔 + 宽水口清角 + 圆弧插耳";
                if (Id == 216) return "三面双壁重型结构：左右双锁片与双底槽，高抗压承重，适合重货/五金/3C";
                if (Id == 217) return "双插耳前锁电商结构：前壁双实体锁槽 + 宽V形避位水口，手工折盒快速顺滑";
                if (Id == 218) return "无胶自锁结构：盖翼带防脱勾耳与前壁中扣自锁，免胶带封箱";
                if (Id == 219) return "中空护边防撞结构：两侧加宽中空缓冲边壁，保护键盘/3C/易碎品";
                if (Id == 220) return "手提重型飞机盒：自带背壁手提孔 + 双壁侧锁，适合礼盒/外带包装";
                if (Id == 221) return "外插耳防盗锁结构：双插耳前锁 + 盖面防弹开锁槽，防运输松脱";
                if (Id == 222) return "易撕双胶条电商飞机盒：集成易撕拉链线、双贴胶定位与双壁水口";
                if (Id == 201) return "易撕线与两道贴胶定位分层输出";
                if (Id == 209) return "用「外」定义闭合外形，坐标需覆盖画板长宽。删去该行即恢复矩形。";
                if (Id == 10 || Id == 32) return "半片结构，每盒需制作两片";
                if (Id == 37) return "底托、面板、书脊、背板及外包纸分件预览";
                if (Id == 39) return "自动配盖，间隙按单边计算";
                if (Id == 114 || Id == 206) return "横纵隔板插槽反向，按设定行列拆件";
                if (Id == 205 || Id == 214) return "长为筒长，宽为三角形边长";
                DielineBoxProfile prof = DielineCatalog.GetProfile(Id);
                if (prof != null && !string.IsNullOrEmpty(prof.Summary))
                    return prof.Summary;
                if (Id <= 160) return "参考结构重建 · 含避位水口与实体锁槽，请先试切折样";
                return "扩展模板 · 请先试切折样";
            }
        }

        public string CustomLinesHint
        {
            get
            {
                return Id == 209
                    ? "每行以外、刀、折、撕、反开头。左上角为原点，坐标支持毫米或百分比，空格分隔。"
                    : "开窗相对首件主面中心偏移，向右向下为正。自定义线段以首件外框左上角为原点，如 折 10,0 10,20。";
            }
        }

        public override string ToString()
        {
            return Title;
        }

        public DielineSpec CreateSample()
        {
            DielineSpec s = DielineSpec.CreateExample(Family);
            s.Id = Id;
            if (Family == DielineStyleId.Tray || Family == DielineStyleId.Drawer || Family == DielineStyleId.Book || Family == DielineStyleId.LidBase || Family == DielineStyleId.Display)
            {
                s.L = 160; s.W = 100; s.H = 40; s.Glue = 15; s.Board = 1.5;
            }
            if (Family == DielineStyleId.Bag)
            {
                s.L = 210; s.W = 90; s.H = 260; s.Board = 0.3;
            }
            if (Family == DielineStyleId.Return)
            {
                s.L = 300; s.W = 200; s.H = 75; s.Board = 1.5; s.Slot = 4;
            }
            if ((Id >= 4 && Id <= 6) || (Id >= 44 && Id <= 46) || (Id >= 84 && Id <= 86))
                s.Board = 1.5;
            if (Id == 76)
            {
                s.L = 90; s.W = 65; s.H = 110; s.Glue = 7;
            }
            if (Id == 114 || Id == 206)
            {
                s.L = 200; s.W = 150; s.H = 50; s.Slot = 2;
            }
            if (Id == 212)
            {
                s.Hole = 110; s.Wrap = 65;
            }
            if (Id == 213)
            {
                s.L = 210; s.W = 140; s.H = 40; s.Board = 0.6; s.Glue = 10;
            }
            if (Id == 204)
            {
                s.WinW = 70; s.WinH = 75;
            }
            if (Id == 209)
            {
                s.L = 200; s.W = 140; s.H = 30;
                s.Custom = "外 0,0 90%,0 100%,15% 100%,100% 0,100%\n折 10%,0 10%,100%\n刀 25%,30% 45%,30% 45%,60% 25%,60% 25%,30%";
            }
            if (Id >= 215 && Id <= 222)
            {
                s.L = 300; s.W = 180; s.H = 55; s.Board = 1.5; s.Slot = 4; s.Tuck = 22; s.Radius = 8; s.Finger = 16;
                s.EnableRelief = true;
                s.ReliefGap = 0;
                s.SlotWidth = 0;
                if (Id == 216) { s.L = 320; s.W = 220; s.H = 70; s.Board = 2.0; s.Slot = 4.5; }
                if (Id == 219) { s.L = 340; s.W = 190; s.H = 55; s.Board = 1.5; s.Slot = 4; }
                if (Id == 220) { s.L = 310; s.W = 200; s.H = 75; s.Board = 2.0; s.Hole = 85; s.Slot = 4.5; }
                if (Id == 222) { s.L = 300; s.W = 200; s.H = 70; s.Board = 1.5; s.Slot = 4; }
            }
            return s;
        }

        public DielineFieldSpec[] GetVisibleFields()
        {
            List<DielineFieldSpec> list = new List<DielineFieldSpec>();
            DielineStyleId f = Family;
            int id = Id;

            list.Add(new DielineFieldSpec("L", id == 76 ? "上口直径" : "长 L", "Size"));
            list.Add(new DielineFieldSpec("W", id == 76 ? "下口直径" : "宽 W", "Size"));
            if (SupportsHeight)
                list.Add(new DielineFieldSpec("H", "高 H", "Size"));

            list.Add(new DielineFieldSpec("Board", "纸厚", "Details"));

            bool mail = f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return;
            bool strip = f == DielineStyleId.Reverse || f == DielineStyleId.Straight || f == DielineStyleId.Hanger || f == DielineStyleId.Lock || f == DielineStyleId.Tissue;
            if ((!mail && f != DielineStyleId.Flat && (f != DielineStyleId.Tray || id < 58 || id == 206)) || Array.IndexOf(FlatGlueIds, id) >= 0)
                list.Add(new DielineFieldSpec("Glue", (f == DielineStyleId.Display || f == DielineStyleId.Tray) ? "糊耳" : "糊口", "Details"));
            if (mail || f == DielineStyleId.Case || f == DielineStyleId.HalfCase || id == 114 || id == 206)
                list.Add(new DielineFieldSpec("Slot", mail ? "背脊 / 双折" : "槽宽", "Details"));

            bool latch = Array.IndexOf(LatchIds, id) >= 0;
            if (id == 71 || id == 72) strip = false;

            if (strip || latch)
                list.Add(new DielineFieldSpec("Tuck", strip ? "插口" : "插舌深度", "Details"));
            if (strip)
            {
                list.Add(new DielineFieldSpec("LockSlit", "锁口 · 0 自动", "Details"));
                list.Add(new DielineFieldSpec("Ear", "耳朵 · 0 自动", "Details"));
            }
            if (IsSnapLockBottom)
            {
                list.Add(new DielineFieldSpec("FootH", "插脚高 · 0 自动", "Details"));
                list.Add(new DielineFieldSpec("FootW", "插脚宽 · 0 自动", "Details"));
            }
            if (mail)
            {
                list.Add(new DielineFieldSpec("FoldFlap", "折边 · 0 自动", "Details"));
                list.Add(new DielineFieldSpec("SideEar", "侧耳 · 0 自动", "Details"));
                list.Add(new DielineFieldSpec("LidEar", "盖耳 · 0 自动", "Details"));
                list.Add(new DielineFieldSpec("Bevel", "斜距 · 0 自动", "Details", false, true));
                list.Add(new DielineFieldSpec("TabH", "凸A · 0 自动", "Details", false, true));
                list.Add(new DielineFieldSpec("TabW", "凸B · 0 自动", "Details", false, true));
            }
            if (id == 212)
            {
                list.Add(new DielineFieldSpec("Hole", "插页宽度", "Details"));
                list.Add(new DielineFieldSpec("Wrap", "插页高度", "Details"));
            }
            if (strip || (mail && id != 20 && id != 21 && id != 67 && id != 69) || id == 77 || id == 79)
                list.Add(new DielineFieldSpec("Radius", "圆角半径", "Details", false, true));
            if ((strip && f != DielineStyleId.Hanger && !(id >= 94 && id <= 95) && f != DielineStyleId.Lock) || latch || id == 39 || id == 213 || id == 110 || id == 202 || id == 38)
                list.Add(new DielineFieldSpec("Finger", "指扣直径 · 0 关闭", "Details", false, true));
            if (f == DielineStyleId.Hanger || f == DielineStyleId.Handle || id == 77 || id == 79 || (id >= 92 && id <= 95) || id == 220)
                list.Add(new DielineFieldSpec("Hole", id == 220 ? "提手孔宽" : "孔宽", "Details"));
            if (id == 39 || id == 213 || id == 37 || id == 38 || id == 202)
                list.Add(new DielineFieldSpec("Gap", "配合间隙", "Details"));
            if (id == 39 || id == 213)
                list.Add(new DielineFieldSpec("Lid", "盖深 · 0 自动", "Details"));
            if (id == 37 || id == 38 || f == DielineStyleId.Bag)
                list.Add(new DielineFieldSpec("Wrap", "包边", "Details"));
            if (id == 114 || id == 206 || id == 213)
                list.Add(new DielineFieldSpec("Rows", "行数", "Details", true));
            if (id == 114 || id == 206 || id == 118 || id == 213)
                list.Add(new DielineFieldSpec("Cols", "列数", "Details", true));

            if (SupportsWindow)
            {
                list.Add(new DielineFieldSpec("WinW", "窗宽", "Windows"));
                list.Add(new DielineFieldSpec("WinH", "窗高", "Windows"));
                list.Add(new DielineFieldSpec("OffsetX", "水平偏移", "Windows"));
                list.Add(new DielineFieldSpec("OffsetY", "垂直偏移", "Windows"));
            }

            return list.ToArray();
        }
    }

    public static class DielineCatalog
    {
        public const string SamplingDisclaimer = "参考结构仅供打样验证，大货生产前请实物折样核对";

        private static readonly List<DielineDesign> _all = CreateAll();
        private static readonly Dictionary<int, DielineDesign> _byId = _all.ToDictionary(d => d.Id);
        private static readonly Dictionary<string, DielineDesign> _byCode = CreateCodeMap(_all);
        private static readonly Dictionary<string, int> _canonicalAliases = CreateCanonicalAliases();
        private static readonly Dictionary<int, DielineBoxProfile> _profiles = CreateProfiles(_all);

        public static readonly ReadOnlyCollection<DielineDesign> All = new ReadOnlyCollection<DielineDesign>(_all);
        public static readonly string[] Categories = _all.Select(z => z.Group).Distinct().ToArray();

        public static int Count { get { return _all.Count; } }

        private static Dictionary<string, DielineDesign> CreateCodeMap(List<DielineDesign> list)
        {
            Dictionary<string, DielineDesign> map = new Dictionary<string, DielineDesign>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Count; i++)
                map[list[i].Code] = list[i];
            return map;
        }

        private static List<DielineDesign> CreateAll()
        {
            List<DielineDesign> list = new List<DielineDesign>(148);
            Action<int, DielineStyleId, string, string> add = (id, f, g, n) =>
                list.Add(new DielineDesign { Id = id, Family = f, Name = n, Group = g, Aliases = BuildAliases(id, f, g, n) });
            string a = "折叠彩盒", b = "袋与手提", c = "飞机盒", d = "礼盒与托盘", e = "纸箱与内衬", k = "异形与展示", m = "新款与开放";
            Action<int, DielineStyleId, string, string> range = (id, f, g, names) =>
            {
                foreach (string n in names.Split('|')) add(id++, f, g, n);
            };

            range(1, DielineStyleId.Reverse, a, "薄卡反插|薄卡同向插|薄卡反向同插|厚卡反插|厚卡同向插|厚卡反向同插");
            range(7, DielineStyleId.Lock, a, "下扣底盒|自动底盒");
            range(9, DielineStyleId.Bag, b, "整片手提袋|半片手提袋|插底手提袋");
            range(12, DielineStyleId.Handle, b, "双提手盒|翻盖手提盒|对插盖盒|宝塔盖盒|扣孔宝塔盒");
            range(17, DielineStyleId.Mailer, c, "飞机盒 · 侧翼|飞机盒 · 提孔|飞机盒 · 单舌|飞机盒 · 回折|飞机盒 · 简翼|飞机盒 · 双扣|飞机盒 · 双翼锁|飞机盒 · 前锁");
            add(25, DielineStyleId.Tissue, a, "纸抽盒");
            add(26, DielineStyleId.Case, e, "底盒围框");
            add(27, DielineStyleId.Case, e, "上盖围框");
            range(28, DielineStyleId.Handle, b, "沉头礼盒|沉头礼盒 · 宽耳|沉头礼盒 · 扣耳");
            range(31, DielineStyleId.Case, e, "整片外箱|半片外箱");
            range(33, DielineStyleId.Flat, e, "卡纸|卡衬|包条|包衬");
            add(37, DielineStyleId.Book, d, "书型盒");
            add(38, DielineStyleId.Book, d, "书型套");
            add(39, DielineStyleId.LidBase, d, "天地盒");
            Action<int, string> series = (start, prefix) =>
            {
                range(start, DielineStyleId.Hanger, a, prefix + "反插|" + prefix + "同向插|" + prefix + "反向同插|" + prefix + "厚卡反插|" + prefix + "厚卡同插|" + prefix + "厚卡反同插|" + prefix + "扣底|" + prefix + "自动底");
            };
            series(41, "挂耳");
            range(49, DielineStyleId.Tray, d, "天地盖 · 直角|天地盖 · 圆角|天地盖 · 双斜角|天地盖 · 内斜角|天地盖 · 短斜角|天地盖 · 长斜角|天地盖 · 折角|天地盖 · 双折角");
            add(57, DielineStyleId.Mailer, c, "飞机盒 · 单扣");
            range(58, DielineStyleId.Tray, d, "双折内托|双折卡扣托|直边托盘|内扣托盘|斜扣托盘|钩扣托盘|插舌顶盖");
            add(65, DielineStyleId.Case, e, "搭口纸箱");
            add(66, DielineStyleId.Lock, a, "单边自动底");
            range(67, DielineStyleId.Mailer, c, "翻盖盒 · 内扣|翻盖盒 · 回折|翻盖盒 · 斜翼");
            add(70, DielineStyleId.Hanger, a, "双挂孔盒");
            add(71, DielineStyleId.Lock, a, "开口扣底盒");
            add(72, DielineStyleId.Lock, a, "平盖扣底盒");
            range(74, DielineStyleId.Hanger, a, "单吊耳盒|双吊耳盒");
            range(76, DielineStyleId.Flat, k, "锥形纸杯|圆角吊牌|矩形拼片|异形吊卡组");
            series(81, "圆耳");
            range(89, DielineStyleId.Reverse, a, "折耳反插|折耳同插|折耳反向同插|锁片插盒|反向锁片盒|双锁片盒|反向双锁片盒");
            add(96, DielineStyleId.Case, e, "双侧扣箱");
            range(97, DielineStyleId.Hanger, a, "双孔挂盒|双孔同向盒|双孔反插盒|双孔反同插盒");
            range(105, DielineStyleId.Reverse, a, "圆舌窄盒|圆舌扣孔盒|圆舌斜肩盒|圆舌斜肩扣孔盒");
            add(109, DielineStyleId.Flat, k, "信封");
            add(110, DielineStyleId.Sleeve, a, "袖套盒");
            add(111, DielineStyleId.Lock, a, "扣底组合");
            add(112, DielineStyleId.Lock, a, "自动底组合");
            add(114, DielineStyleId.Flat, e, "井字隔板");
            range(115, DielineStyleId.Flat, k, "四翼封套|枕形盒|心形卡|联排小盒|多棱折盒");
            range(121, DielineStyleId.Display, k, "斜口展示盒|背卡展示盒|锁口展示盒|弧口展示盒|梯形展示托|V 口扣底展示盒|V 口自动底展示盒|前开口展示盒");
            add(129, DielineStyleId.Reverse, a, "弧窗折盒");
            add(130, DielineStyleId.Tray, d, "折边浅托");
            add(131, DielineStyleId.Bag, b, "翻盖手提袋");
            add(132, DielineStyleId.Bag, b, "翻盖扣底袋");
            add(133, DielineStyleId.Flat, k, "插片夹盒");
            range(137, DielineStyleId.Flat, k, "斜肩梯形盒|双斜梯形盒");
            add(201, DielineStyleId.Return, m, "双封易撕电商盒");
            add(202, DielineStyleId.Drawer, m, "抽屉盒 · 套与托");
            add(203, DielineStyleId.Display, m, "开放式陈列托");
            add(204, DielineStyleId.Sleeve, m, "开窗纸套");
            add(205, DielineStyleId.Flat, m, "三角套筒");
            add(206, DielineStyleId.Tray, m, "分格礼盒内托");
            add(207, DielineStyleId.Band, m, "腰封");
            add(208, DielineStyleId.HalfCase, m, "半开槽箱");
            add(209, DielineStyleId.Flat, m, "开放画板");
            add(210, DielineStyleId.MailerLock, m, "开窗锁扣飞机盒");
            add(211, DielineStyleId.Straight, m, "双窗同向插盒");
            add(212, DielineStyleId.Mailer, m, "内盖插页盒");
            add(213, DielineStyleId.LidBase, m, "多格日历礼盒");
            add(214, DielineStyleId.Flat, m, "三角开窗套");

            // Factory-Standard Corrugated Mailer Series (N15..N22, Group = "飞机盒")
            add(215, DielineStyleId.MailerLock, c, "厂用双壁前扣飞机盒");
            add(216, DielineStyleId.MailerLock, c, "三面双壁重型飞机盒");
            add(217, DielineStyleId.MailerLock, c, "双插耳前锁飞机盒");
            add(218, DielineStyleId.MailerLock, c, "无胶自锁电商飞机盒");
            add(219, DielineStyleId.MailerLock, c, "中空护边防撞飞机盒");
            add(220, DielineStyleId.MailerLock, c, "手提重型飞机盒");
            add(221, DielineStyleId.MailerLock, c, "外插耳防盗锁飞机盒");
            add(222, DielineStyleId.Return, c, "易撕双胶条电商飞机盒");
            return list;
        }

        private static string[] BuildAliases(int id, DielineStyleId f, string group, string name)
        {
            List<string> a = new List<string>();
            if (f == DielineStyleId.Reverse || f == DielineStyleId.Straight)
            {
                a.Add("双插盒"); a.Add("插口盒"); a.Add("插舌盒"); a.Add("彩盒"); a.Add("折盒"); a.Add("卡盒"); a.Add("tuck");
            }
            if (id == 1 || id == 4 || id == 89 || id == 92 || id == 94 || id == 99 || id == 105 || id == 107)
            {
                a.Add("反插盒"); a.Add("反向插盒"); a.Add("对插盒"); a.Add("reverse");
            }
            if (id == 2 || id == 3 || id == 5 || id == 6 || id == 90 || id == 91 || id == 98 || id == 100 || id == 211)
            {
                a.Add("正插盒"); a.Add("同向插盒"); a.Add("直插盒"); a.Add("straight");
            }
            if (f == DielineStyleId.Lock)
            {
                a.Add("扣底盒"); a.Add("插底盒"); a.Add("锁底盒"); a.Add("lock");
            }
            if (id == 8 || id == 48 || id == 66 || id == 88 || id == 112 || id == 127)
            {
                a.Add("自动底盒"); a.Add("自动扣底盒"); a.Add("auto");
            }
            if (f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return)
            {
                a.Add("飞机盒"); a.Add("快递盒"); a.Add("电商盒"); a.Add("瓦楞盒"); a.Add("水口飞机盒"); a.Add("mailer");
            }
            if (id == 215)
            {
                a.Add("厂用飞机盒"); a.Add("标准飞机盒"); a.Add("双壁飞机盒"); a.Add("前扣飞机盒"); a.Add("前锁双壁飞机盒"); a.Add("水口飞机盒"); a.Add("三面折边飞机盒");
            }
            if (id == 216)
            {
                a.Add("三面双壁飞机盒"); a.Add("重型飞机盒"); a.Add("加厚双壁飞机盒"); a.Add("厂用重型飞机盒");
            }
            if (id == 217)
            {
                a.Add("双插耳飞机盒"); a.Add("前锁飞机盒"); a.Add("双耳飞机盒"); a.Add("电商标准飞机盒");
            }
            if (id == 218)
            {
                a.Add("自锁飞机盒"); a.Add("无胶飞机盒"); a.Add("免胶带飞机盒"); a.Add("自锁电商盒");
            }
            if (id == 219)
            {
                a.Add("防撞飞机盒"); a.Add("中空飞机盒"); a.Add("护边飞机盒"); a.Add("中空护边飞机盒"); a.Add("缓冲飞机盒"); a.Add("键盘盒"); a.Add("3C飞机盒");
            }
            if (id == 220)
            {
                a.Add("手提飞机盒"); a.Add("提手飞机盒"); a.Add("手拎飞机盒"); a.Add("礼盒飞机盒");
            }
            if (id == 221)
            {
                a.Add("防盗飞机盒"); a.Add("外插耳飞机盒"); a.Add("防弹开飞机盒"); a.Add("安全锁飞机盒");
            }
            if (id == 222)
            {
                a.Add("易撕飞机盒"); a.Add("拉链飞机盒"); a.Add("双胶条飞机盒"); a.Add("退货飞机盒"); a.Add("易撕电商飞机盒");
            }
            if (id == 201)
            {
                a.Add("易撕盒"); a.Add("双封盒"); a.Add("拉链盒"); a.Add("退货盒"); a.Add("电商飞机盒");
            }
            if (f == DielineStyleId.LidBase || (f == DielineStyleId.Tray && id >= 49 && id <= 56))
            {
                a.Add("天地盒"); a.Add("天地盖"); a.Add("天地盖盒"); a.Add("礼盒"); a.Add("硬盒"); a.Add("精品盒");
            }
            if (f == DielineStyleId.Book)
            {
                a.Add("书型盒"); a.Add("翻盖礼盒"); a.Add("磁吸盒"); a.Add("礼盒"); a.Add("book");
            }
            if (f == DielineStyleId.Drawer)
            {
                a.Add("抽屉盒"); a.Add("抽拉盒"); a.Add("火柴盒"); a.Add("礼盒"); a.Add("drawer");
            }
            if (f == DielineStyleId.Bag)
            {
                a.Add("手提袋"); a.Add("纸袋"); a.Add("礼品袋"); a.Add("拎袋"); a.Add("bag");
            }
            if (f == DielineStyleId.Handle)
            {
                a.Add("手提盒"); a.Add("提手盒"); a.Add("手拎盒"); a.Add("礼盒"); a.Add("handle");
            }
            if (f == DielineStyleId.Hanger)
            {
                a.Add("挂耳盒"); a.Add("挂孔盒"); a.Add("吊耳盒"); a.Add("挂钩盒"); a.Add("hanger");
            }
            if (f == DielineStyleId.Case || f == DielineStyleId.HalfCase)
            {
                a.Add("纸箱"); a.Add("外箱"); a.Add("瓦楞箱"); a.Add("平口箱"); a.Add("对口箱"); a.Add("运输箱"); a.Add("rsc"); a.Add("carton");
            }
            if (f == DielineStyleId.Display)
            {
                a.Add("展示盒"); a.Add("陈列盒"); a.Add("陈列托"); a.Add("pdq"); a.Add("display");
            }
            if (f == DielineStyleId.Tray)
            {
                a.Add("托盘"); a.Add("内托"); a.Add("tray");
            }
            if (f == DielineStyleId.Sleeve || f == DielineStyleId.Band)
            {
                a.Add("纸套"); a.Add("袖套"); a.Add("腰封"); a.Add("套筒"); a.Add("sleeve"); a.Add("band");
            }
            if (id == 129 || id == 204 || id == 210 || id == 211 || id == 214)
            {
                a.Add("开窗盒"); a.Add("开窗包装盒"); a.Add("透明窗盒"); a.Add("带窗"); a.Add("window");
            }
            if (id == 209)
            {
                a.Add("开放画板"); a.Add("自定义画板"); a.Add("自由画板"); a.Add("自定义刀线"); a.Add("canvas");
            }
            if (id == 25) { a.Add("抽纸盒"); a.Add("面巾纸盒"); a.Add("tissue"); }
            if (id == 76) { a.Add("纸杯"); a.Add("杯子"); a.Add("cup"); }
            if (id == 77 || id == 79) { a.Add("吊牌"); a.Add("挂牌"); a.Add("吊卡"); a.Add("tag"); }
            if (id == 109 || id == 115) { a.Add("信封"); a.Add("封套"); a.Add("envelope"); }
            if (id == 114 || id == 206) { a.Add("隔板"); a.Add("格挡"); a.Add("分格"); a.Add("内衬"); a.Add("divider"); }
            if (id == 116) { a.Add("枕头盒"); a.Add("糖果盒"); a.Add("pillow"); }
            if (id == 117) { a.Add("爱心卡"); a.Add("心形"); a.Add("heart"); }
            if (id == 212) { a.Add("插页盒"); a.Add("说明书插页盒"); }
            if (id == 213) { a.Add("日历盒"); a.Add("盲盒"); a.Add("倒数日历盒"); a.Add("多格礼盒"); }
            if (id >= 67 && id <= 69) { a.Add("翻盖盒"); }
            return a.Distinct().ToArray();
        }

        private static Dictionary<string, int> CreateCanonicalAliases()
        {
            Dictionary<string, int> m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            m["双插盒"] = 1;
            m["双插"] = 1;
            m["反插盒"] = 1;
            m["反插"] = 1;
            m["薄卡反插"] = 1;
            m["彩盒"] = 1;
            m["插口盒"] = 1;
            m["插舌盒"] = 1;
            m["包装盒"] = 1;
            m["折叠彩盒"] = 1;
            m["正插盒"] = 2;
            m["正插"] = 2;
            m["同向插盒"] = 2;
            m["同向插"] = 2;
            m["直插盒"] = 2;
            m["厚卡反插"] = 4;
            m["厚卡双插盒"] = 4;
            m["扣底盒"] = 7;
            m["下扣底盒"] = 7;
            m["插底盒"] = 7;
            m["锁底盒"] = 7;
            m["自动底盒"] = 8;
            m["自动底"] = 8;
            m["自动扣底盒"] = 8;
            m["手提袋"] = 9;
            m["纸袋"] = 9;
            m["礼品袋"] = 9;
            m["手提盒"] = 12;
            m["提手盒"] = 12;

            // Mailers: keep "飞机盒" -> HX24 (preserving existing AI & regression expectations),
            // and map factory-specific queries directly to N15..N22!
            m["飞机盒"] = 24;
            m["瓦楞飞机盒"] = 24;
            m["快递盒"] = 24;
            m["厂用飞机盒"] = 215;
            m["标准飞机盒"] = 215;
            m["双壁飞机盒"] = 215;
            m["双壁前扣飞机盒"] = 215;
            m["水口飞机盒"] = 215;
            m["三面双壁飞机盒"] = 216;
            m["重型飞机盒"] = 216;
            m["双插耳飞机盒"] = 217;
            m["自锁飞机盒"] = 218;
            m["无胶飞机盒"] = 218;
            m["防撞飞机盒"] = 219;
            m["中空飞机盒"] = 219;
            m["护边飞机盒"] = 219;
            m["手提飞机盒"] = 220;
            m["防盗飞机盒"] = 221;
            m["外插耳飞机盒"] = 221;
            m["易撕飞机盒"] = 222;
            m["双胶条飞机盒"] = 222;

            m["纸抽盒"] = 25;
            m["抽纸盒"] = 25;
            m["外箱"] = 31;
            m["纸箱"] = 31;
            m["瓦楞箱"] = 31;
            m["平口箱"] = 31;
            m["对口箱"] = 31;
            m["书型盒"] = 37;
            m["磁吸盒"] = 37;
            m["天地盒"] = 39;
            m["天地盖"] = 39;
            m["天地盖盒"] = 39;
            m["礼盒"] = 39;
            m["精品礼盒"] = 39;
            m["挂耳盒"] = 41;
            m["托盘"] = 60;
            m["内托"] = 58;
            m["翻盖盒"] = 67;
            m["纸杯"] = 76;
            m["吊牌"] = 77;
            m["信封"] = 109;
            m["袖套盒"] = 110;
            m["袖套"] = 110;
            m["井字隔板"] = 114;
            m["隔板"] = 114;
            m["枕形盒"] = 116;
            m["枕头盒"] = 116;
            m["心形卡"] = 117;
            m["展示盒"] = 121;
            m["陈列盒"] = 121;
            m["电商盒"] = 201;
            m["易撕盒"] = 201;
            m["双封电商盒"] = 201;
            m["抽屉盒"] = 202;
            m["抽拉盒"] = 202;
            m["火柴盒"] = 202;
            m["陈列托"] = 203;
            m["开窗纸套"] = 204;
            m["三角套筒"] = 205;
            m["分格内托"] = 206;
            m["腰封"] = 207;
            m["半开槽箱"] = 208;
            m["开放画板"] = 209;
            m["画板"] = 209;
            m["开窗飞机盒"] = 210;
            m["开窗盒"] = 210;
            m["开窗包装盒"] = 210;
            m["带开窗的包装盒"] = 210;
            m["双窗盒"] = 211;
            m["插页盒"] = 212;
            m["日历礼盒"] = 213;
            m["盲盒"] = 213;
            m["三角开窗套"] = 214;
            return m;
        }

        public static DielineDesign Get(int id)
        {
            DielineDesign d;
            if (!_byId.TryGetValue(id, out d))
                throw new ArgumentException("未知盒型编号：" + id);
            return d;
        }

        public static DielineDesign TryGet(int id)
        {
            DielineDesign d;
            return _byId.TryGetValue(id, out d) ? d : null;
        }

        public static DielineDesign TryGetByCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return null;
            string norm = code.Trim().ToUpperInvariant().Replace(" ", "");
            DielineDesign d;
            if (_byCode.TryGetValue(norm, out d))
                return d;

            if (norm.StartsWith("HX"))
            {
                int n;
                if (int.TryParse(norm.Substring(2), out n))
                    return TryGet(n);
            }
            else if (norm.StartsWith("N"))
            {
                int n;
                if (int.TryParse(norm.Substring(1), out n))
                    return TryGet(200 + n);
            }
            else
            {
                int n;
                if (int.TryParse(norm, out n))
                    return TryGet(n);
            }
            return null;
        }

        public static List<DielineDesign> GetByCategory(string category)
        {
            if (string.IsNullOrWhiteSpace(category) || string.Equals(category, "全部分类", StringComparison.Ordinal))
                return new List<DielineDesign>(_all);
            return _all.Where(d => string.Equals(d.Group, category.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public static List<DielineDesign> Search(string query, string category = null)
        {
            IEnumerable<DielineDesign> pool = _all;
            if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category.Trim(), "全部分类", StringComparison.Ordinal))
            {
                string cat = category.Trim();
                pool = pool.Where(d => string.Equals(d.Group, cat, StringComparison.OrdinalIgnoreCase));
            }
            if (string.IsNullOrWhiteSpace(query))
                return pool.ToList();

            string raw = query.Trim();
            string q = NormalizeQuery(raw);
            if (q.Length == 0)
                return pool.ToList();

            string[] tokens = raw.Split(new[] { ' ', '\t', '·', '-', '_', '/', '、', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(NormalizeQuery)
                .Where(t => t.Length > 0)
                .Distinct()
                .ToArray();

            List<Tuple<int, DielineDesign>> scored = new List<Tuple<int, DielineDesign>>();
            foreach (DielineDesign d in pool)
            {
                int score = ScoreMatch(d, q, tokens);
                if (score > 0)
                    scored.Add(Tuple.Create(score, d));
            }

            return scored
                .OrderByDescending(x => x.Item1)
                .ThenBy(x => x.Item2.Id)
                .Select(x => x.Item2)
                .ToList();
        }

        public static DielineDesign ResolveBestMatch(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return null;

            DielineDesign byCode = TryGetByCode(query);
            if (byCode != null)
                return byCode;

            string trimmed = query.Trim();
            int canonicalId;
            if (_canonicalAliases.TryGetValue(trimmed, out canonicalId))
                return TryGet(canonicalId);

            string norm = NormalizeQuery(trimmed);
            if (_canonicalAliases.TryGetValue(norm, out canonicalId))
                return TryGet(canonicalId);

            for (int i = 0; i < _all.Count; i++)
            {
                if (string.Equals(NormalizeQuery(_all[i].Name), norm, StringComparison.OrdinalIgnoreCase))
                    return _all[i];
            }

            int bestLen = 0;
            int bestId = -1;
            foreach (KeyValuePair<string, int> kv in _canonicalAliases)
            {
                string keyNorm = NormalizeQuery(kv.Key);
                if (keyNorm.Length > bestLen && norm.IndexOf(keyNorm, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bestLen = keyNorm.Length;
                    bestId = kv.Value;
                }
            }
            if (bestId > 0)
            {
                List<DielineDesign> hits = Search(trimmed);
                if (hits.Count > 0 && hits[0].Id != bestId)
                {
                    string topNameNorm = NormalizeQuery(hits[0].Name);
                    if (norm.IndexOf(topNameNorm, StringComparison.OrdinalIgnoreCase) >= 0 || topNameNorm.IndexOf(norm, StringComparison.OrdinalIgnoreCase) >= 0)
                        return hits[0];
                }
                return TryGet(bestId);
            }

            List<DielineDesign> results = Search(trimmed);
            return results.Count > 0 ? results[0] : null;
        }

        private static string NormalizeQuery(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Trim().ToLowerInvariant().Replace(" ", "").Replace("·", "");
        }

        private static int ScoreMatch(DielineDesign d, string q, string[] tokens)
        {
            string codeNorm = NormalizeQuery(d.Code);
            string nameNorm = NormalizeQuery(d.Name);
            string groupNorm = NormalizeQuery(d.Group);
            string combined = codeNorm + "|" + nameNorm + "|" + groupNorm;

            if (string.Equals(codeNorm, q, StringComparison.Ordinal)) return 1000;
            if (string.Equals(nameNorm, q, StringComparison.Ordinal)) return 900;

            int score = 0;
            if (codeNorm.IndexOf(q, StringComparison.Ordinal) >= 0) score = Math.Max(score, 800);
            if (nameNorm.IndexOf(q, StringComparison.Ordinal) >= 0) score = Math.Max(score, 700 - (nameNorm.Length - q.Length));
            if (groupNorm.IndexOf(q, StringComparison.Ordinal) >= 0) score = Math.Max(score, 520);

            DielineBoxProfile prof = GetProfile(d.Id);
            List<string> extraTokens = new List<string>();
            if (d.Aliases != null)
            {
                for (int i = 0; i < d.Aliases.Length; i++)
                {
                    string aliasNorm = NormalizeQuery(d.Aliases[i]);
                    if (aliasNorm.Length == 0) continue;
                    extraTokens.Add(aliasNorm);
                    if (string.Equals(aliasNorm, q, StringComparison.Ordinal))
                        score = Math.Max(score, 620);
                    else if (aliasNorm.IndexOf(q, StringComparison.Ordinal) >= 0 || (aliasNorm.Length >= 2 && q.IndexOf(aliasNorm, StringComparison.Ordinal) >= 0))
                        score = Math.Max(score, 480);
                }
            }
            if (prof != null)
            {
                if (prof.StructuralTags != null)
                {
                    for (int i = 0; i < prof.StructuralTags.Length; i++)
                    {
                        string t = NormalizeQuery(prof.StructuralTags[i]);
                        if (t.Length > 0) extraTokens.Add(t);
                    }
                }
                if (prof.Scenarios != null)
                {
                    for (int i = 0; i < prof.Scenarios.Length; i++)
                    {
                        string sc = NormalizeQuery(prof.Scenarios[i]);
                        if (sc.Length > 0) extraTokens.Add(sc);
                    }
                }
            }

            string searchable = combined + (extraTokens.Count > 0 ? ("|" + string.Join("|", extraTokens.ToArray())) : "");

            // Evaluate multi-token matches additively even when one token already matched an alias
            if (tokens.Length > 1)
            {
                int matchedCount = 0;
                int nameHits = 0;
                for (int i = 0; i < tokens.Length; i++)
                {
                    string tok = tokens[i];
                    if (searchable.IndexOf(tok, StringComparison.Ordinal) >= 0)
                    {
                        matchedCount++;
                        if (nameNorm.IndexOf(tok, StringComparison.Ordinal) >= 0)
                            nameHits++;
                    }
                }
                if (matchedCount == tokens.Length)
                {
                    score = Math.Max(score, 640) + matchedCount * 35 + nameHits * 25;
                }
                else if (matchedCount > 0)
                {
                    score = Math.Max(score, 320 + matchedCount * 55 + nameHits * 20);
                }
            }
            else if (score == 0 && q.Length >= 2)
            {
                // Single Chinese phrase without spaces: match against profile tags/scenarios
                int tagHits = 0;
                for (int i = 0; i < extraTokens.Count; i++)
                {
                    string et = extraTokens[i];
                    if (et.Length >= 2 && (et.IndexOf(q, StringComparison.Ordinal) >= 0 || q.IndexOf(et, StringComparison.Ordinal) >= 0))
                        tagHits++;
                }
                if (tagHits > 0)
                    score = 420 + Math.Min(160, tagHits * 40);
            }

            // Rank HX24 and N15 right at the top when searching "飞机盒"
            if (score > 0 && string.Equals(q, "飞机盒", StringComparison.Ordinal))
            {
                if (d.Id == 215) score += 135;
                else if (d.Id == 24) score += 140;
                else if (d.Id >= 216 && d.Id <= 222) score += 90;
            }

            int canonicalId;
            if (score > 0 && _canonicalAliases.TryGetValue(q, out canonicalId) && canonicalId == d.Id)
                score += 120;

            return score;
        }

        public static DielineBoxProfile GetProfile(int id)
        {
            DielineBoxProfile p;
            if (_profiles.TryGetValue(id, out p))
                return p;
            return new DielineBoxProfile();
        }

        private static Dictionary<int, DielineBoxProfile> CreateProfiles(List<DielineDesign> all)
        {
            Dictionary<int, DielineBoxProfile> map = new Dictionary<int, DielineBoxProfile>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                map[all[i].Id] = BuildProfile(all[i]);
            }
            return map;
        }

        private static DielineBoxProfile BuildProfile(DielineDesign d)
        {
            DielineBoxProfile p = new DielineBoxProfile();
            DielineStyleId f = d.Family;
            int id = d.Id;
            List<string> scenarios = new List<string>();
            List<string> tags = new List<string>();

            p.HasBuiltInWindow = d.HasBuiltInWindow;
            p.HasHandle = f == DielineStyleId.Handle || f == DielineStyleId.Bag || id == 220;
            p.HasHanger = f == DielineStyleId.Hanger || id == 77 || id == 79;
            p.HasTearZipper = id == 201 || id == 222;
            p.IsDoubleWall = d.HasDoubleWallRollOver;
            p.IsGlueFree = f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return || (f == DielineStyleId.Tray && id >= 58 && id <= 64);
            p.IsRigidGift = f == DielineStyleId.LidBase || f == DielineStyleId.Book || f == DielineStyleId.Drawer || (f == DielineStyleId.Tray && id >= 49 && id <= 56);
            p.IsDisplay = f == DielineStyleId.Display;
            p.IsDividerOrInsert = id == 114 || id == 206 || id == 34 || id == 35 || id == 36 || id == 58 || id == 59;
            p.IsTuckBox = f == DielineStyleId.Reverse || f == DielineStyleId.Straight;

            if (f == DielineStyleId.Reverse || f == DielineStyleId.Straight)
            {
                bool isThick = (id >= 4 && id <= 6) || (id >= 44 && id <= 46) || (id >= 84 && id <= 86);
                p.MaterialClass = isThick ? "Hybrid" : "Card";
                p.RecommendedMinBoardMm = isThick ? 0.5 : 0.3;
                p.RecommendedMaxBoardMm = isThick ? 1.5 : 0.8;
                p.DefaultBoardMm = isThick ? 1.5 : 0.5;
                p.RecommendedMaterialName = isThick ? "三层E瓦" : "白卡 / 厚卡";
                p.LoadRating = isThick ? 2 : 1;
                p.Summary = isThick
                    ? "厚卡/微瓦双插折叠盒，省料易排版，适合中等重量零售彩盒与日化包装"
                    : "经典上下双插折叠彩盒，成本低、自动糊盒效率高，适合轻质化妆品/药品/小件日用品";
                p.Pros = "省纸省模切成本、单边糊口、可平放运输、自动装盒机友好";
                p.Cons = "底部无互锁承重，装重物或玻璃瓶易从底部顶开";
                scenarios.AddRange(new string[] { "口红", "护肤品", "化妆品", "药品", "保健品", "小家电配件", "轻质零售", "彩盒" });
                tags.AddRange(new string[] { "双插", "插口", "彩盒", "管式", isThick ? "厚卡" : "薄卡" });
                if (id == 2 || id == 3 || id == 5 || id == 6 || id == 211) tags.Add("正插");
                else tags.Add("反插");
                if (id == 129 || id == 211) { scenarios.Add("开窗展示"); tags.Add("开窗"); }
            }
            else if (f == DielineStyleId.Lock)
            {
                bool isAuto = id == 8 || id == 66 || id == 112;
                p.MaterialClass = "Hybrid";
                p.RecommendedMinBoardMm = 0.35;
                p.RecommendedMaxBoardMm = 1.8;
                p.DefaultBoardMm = 0.5;
                p.RecommendedMaterialName = "厚卡 / 350对裱 / 三层E瓦";
                p.LoadRating = 3;
                p.Summary = isAuto
                    ? "预粘自动扣底彩盒，一压成型快速装盒，底部承重强，适合批量装瓶装精华/保健品/中等重物"
                    : "上翻盖下1-2-3互锁扣底盒，无需底胶即可承载较重瓶罐与五金，兼顾成本与防塌底安全";
                p.Pros = isAuto ? "一撑成型人工最省、底部承重好、防脱底" : "免粘底成本低、1-2-3互锁承重稳、适合瓶装与中等重物";
                p.Cons = isAuto ? "需勾底糊盒机预粘、单价略高于双插盒" : "手工折底需 3 步扣合；扁平大面做底时较费纸";
                scenarios.AddRange(new string[] { "精华液", "玻璃瓶", "蜂蜜", "护肤品", "保健品", "饮料瓶", "重物", "五金", "食品", "日化" });
                tags.AddRange(new string[] { "扣底", "锁底", "承重", "管式", isAuto ? "自动底" : "123扣底" });
            }
            else if (f == DielineStyleId.Mailer || f == DielineStyleId.MailerLock || f == DielineStyleId.Return)
            {
                p.MaterialClass = "Corrugated";
                p.RecommendedMinBoardMm = 1.0;
                p.RecommendedMaxBoardMm = 3.5;
                p.DefaultBoardMm = (id == 216 || id == 220) ? 2.0 : 1.5;
                p.RecommendedMaterialName = (id == 216 || id == 220) ? "三层B瓦 (2.0mm)" : "三层E瓦 (1.5mm)";
                p.LoadRating = (id == 216 || id == 219 || id == 220) ? 4 : 3;
                p.Summary = "一体成型瓦楞飞机盒，免糊口、抗压防压扁，适合电商直发与扁平产品保护";
                p.Pros = "无需糊盒、一体模切、侧壁双折抗压、适合电商直寄";
                p.Cons = "小尺寸（<80×60mm）不适用；纯手工折叠耗时略高于自动底盒";
                scenarios.AddRange(new string[] { "电商快递", "邮寄", "顺丰", "服装", "3C", "数码", "礼盒外寄", "扁平产品" });
                tags.AddRange(new string[] { "飞机盒", "瓦楞", "免糊", "抗压", "电商" });
                if (d.HasDoubleWallRollOver) tags.Add("双壁");
                if (id == 215)
                {
                    p.Summary = "厂用标准双壁前扣飞机盒：双侧回折双壁 + 前壁中扣与U形指孔，抗压与开合手感均衡";
                    p.Pros = "标准工厂级结构、抗压稳、带水口清角与实体锁槽、通用性强";
                    scenarios.AddRange(new string[] { "通用电商", "礼盒邮寄", "电子配件", "美妆套盒" });
                    tags.AddRange(new string[] { "厂用", "标准", "前扣", "双壁" });
                }
                else if (id == 216)
                {
                    p.LoadRating = 4;
                    p.Summary = "三面双壁重型飞机盒：左右双锁片+双底槽强化抗压，专为重货、五金工具与高值3C打造";
                    p.Pros = "三面双壁超高抗压、双锁脚防弹开、重物运输不变形";
                    p.Cons = "展开面积较大、用纸略多于普通飞机盒";
                    scenarios.AddRange(new string[] { "重物", "五金", "工具", "电机", "陶瓷", "玻璃", "重型3C" });
                    tags.AddRange(new string[] { "重型", "三面双壁", "高抗压", "承重" });
                }
                else if (id == 217)
                {
                    p.Summary = "双插耳前锁电商飞机盒：前壁双实体锁槽配合宽V形水口，打包速度快且锁合顺滑";
                    p.Pros = "无前卷边省料、手工折盒最快、前锁稳固";
                    scenarios.AddRange(new string[] { "批量电商", "服饰", "配件", "图书" });
                    tags.AddRange(new string[] { "双插耳", "前锁", "快装" });
                }
                else if (id == 218)
                {
                    p.Summary = "无胶自锁电商飞机盒：盖翼防脱勾耳 + 前壁自锁中扣，真正免胶带封箱";
                    p.Pros = "免胶带封箱环保省料、拆箱体验好、防意外弹开";
                    scenarios.AddRange(new string[] { "免胶带", "环保电商", "自锁", "无胶" });
                    tags.AddRange(new string[] { "无胶", "免胶带", "自锁" });
                }
                else if (id == 219)
                {
                    p.LoadRating = 4;
                    p.Summary = "中空护边防撞飞机盒：左右两侧加宽中空缓冲腔，吸收侧向跌落冲击，保护键盘/3C/易碎品";
                    p.Pros = "自带中空防撞护边，减少泡沫内衬成本，特别适合长条3C与易碎件";
                    p.Cons = "中空护边增加展开宽度，内空需预留侧壁厚度";
                    scenarios.AddRange(new string[] { "键盘", "机械键盘", "3C", "鼠标", "主板", "易碎品", "电子产品", "防撞", "防摔" });
                    tags.AddRange(new string[] { "中空", "护边", "防撞", "缓冲", "防摔" });
                }
                else if (id == 220)
                {
                    p.LoadRating = 4;
                    p.Summary = "手提重型飞机盒：背壁一体模切提手孔 + 双壁侧锁，兼具礼盒外带与电商承重";
                    p.Pros = "无需额外塑料提手或外袋、承重好、手拎方便";
                    scenarios.AddRange(new string[] { "手提", "伴手礼", "外带", "农产品礼盒", "特产", "重型手提" });
                    tags.AddRange(new string[] { "手提", "提手", "重型", "双壁" });
                }
                else if (id == 221)
                {
                    p.Summary = "外插耳防盗锁飞机盒：前壁双插耳 + 盖面防弹开锁槽，防中途私拆与运输松脱";
                    p.Pros = "双重防弹开锁扣、运输防拆防盗安全性高";
                    scenarios.AddRange(new string[] { "防盗", "高价值商品", "贵重数码", "防私拆" });
                    tags.AddRange(new string[] { "防盗", "防弹开", "外插耳", "安全锁" });
                }
                else if (id == 222 || id == 201)
                {
                    p.Summary = id == 222
                        ? "易撕双胶条电商飞机盒：自带易撕拉链线 + 双贴胶定位（首寄+退货二次封箱）+ 双壁水口"
                        : "双封易撕电商盒：分层输出易撕拉链线与双道贴胶定位，开箱即撕、支持退换货二次封箱";
                    p.Pros = "一撕即开零胶带残留、支持电商退货二次封箱、用户拆箱体验极佳";
                    scenarios.AddRange(new string[] { "电商退货", "鞋服", "美妆电商", "拉链开箱", "易撕", "免胶带" });
                    tags.AddRange(new string[] { "易撕", "拉链", "双胶条", "退货", "电商" });
                }
                else if (id == 210)
                {
                    p.Summary = "开窗锁扣飞机盒：盖面自带椭圆形展示窗 + 前锁舌结构，直邮与产品展示兼得";
                    p.Pros = "自带居中展示视窗，兼顾瓦楞保护与开窗直视";
                    scenarios.AddRange(new string[] { "开窗展示", "礼盒", "文创", "烘焙", "玩具" });
                    tags.AddRange(new string[] { "开窗", "展示", "锁扣" });
                }
            }
            else if (f == DielineStyleId.LidBase || f == DielineStyleId.Book || f == DielineStyleId.Drawer)
            {
                p.MaterialClass = "RigidBoard";
                p.RecommendedMinBoardMm = 1.2;
                p.RecommendedMaxBoardMm = 3.0;
                p.DefaultBoardMm = 2.0;
                p.RecommendedMaterialName = "灰板 (2.0mm)";
                p.LoadRating = 3;
                if (f == DielineStyleId.LidBase)
                {
                    p.Summary = id == 213
                        ? "多格日历/盲盒礼盒：天地外盒 + 行列独立小内盒，适合倒数日历、盲盒与组合装礼盒"
                        : "经典天地盖硬质礼盒（底托+上盖分件）：挺度高、仪式感强，自动按纸厚与间隙配盖";
                    p.Pros = "高级感强、展示面完整、配合间隙可调、适合精品礼盒";
                    p.Cons = "多件成型与裱糊成本高于折叠彩盒，运输占体积";
                    scenarios.AddRange(id == 213
                        ? new string[] { "盲盒", "日历礼盒", "倒数日历", "组合套装", "多格礼盒" }
                        : new string[] { "送礼", "精品礼盒", "茶叶", "月饼", "香水", "手表", "首饰", "高端数码", "手机盒" });
                    tags.AddRange(new string[] { "天地盖", "礼盒", "灰板", "硬盒", "高端" });
                }
                else if (f == DielineStyleId.Book)
                {
                    p.Summary = "翻盖书型精品礼盒：含底托、面板、书脊、背板与外包纸，适合磁吸开合的高端礼盒";
                    p.Pros = "翻开展示仪式感最佳、可配磁铁/丝带与 EVA 内托";
                    p.Cons = "结构件多、打样与手工裱装工序复杂";
                    scenarios.AddRange(new string[] { "高端礼盒", "磁吸盒", "茶叶", "美妆礼盒", "收藏品", "酒水配件", "送礼" });
                    tags.AddRange(new string[] { "书型盒", "磁吸", "翻盖礼盒", "灰板", "高端" });
                }
                else
                {
                    p.Summary = "抽屉式礼盒（内托+外套双件）：带指扣推拉结构，开合顺滑且极具精致感";
                    p.Pros = "抽拉体验精致、双层侧壁抗压好、适合小巧精致礼品";
                    p.Cons = "配合间隙需打样微调，过紧难拉、过松易滑出";
                    scenarios.AddRange(new string[] { "抽屉礼盒", "首饰", "茶包", "巧克力", "香水", "小礼品", "文创" });
                    tags.AddRange(new string[] { "抽屉盒", "抽拉", "礼盒", "双件" });
                }
            }
            else if (f == DielineStyleId.Hanger)
            {
                bool isLock = d.IsLockBottomBox;
                p.MaterialClass = "Card";
                p.RecommendedMinBoardMm = 0.35;
                p.RecommendedMaxBoardMm = 1.2;
                p.DefaultBoardMm = 0.5;
                p.RecommendedMaterialName = "厚卡 (0.5mm)";
                p.LoadRating = isLock ? 3 : 2;
                p.Summary = isLock
                    ? "带挂钩孔的扣底彩盒：顶部一体吊耳可挂零售货架，底部互锁承重，支持主面自定义开窗"
                    : "带顶部挂钩/飞机孔的折叠彩盒：专为商超与3C配件挂架陈列设计，支持主面开窗";
                p.Pros = "一体挂耳省额外挂钩贴、货架展示醒目、支持主面开窗";
                p.Cons = "挂耳高度增加排版用纸；重物需选厚卡+扣底款（HX47/HX48）";
                scenarios.AddRange(new string[] { "货架挂钩", "数据线", "手机壳", "耳机", "商超零售", "五金挂件", "文具", "开窗挂盒" });
                tags.AddRange(new string[] { "挂耳", "挂钩", "挂孔", "货架", isLock ? "扣底" : "双插" });
            }
            else if (f == DielineStyleId.Handle)
            {
                p.MaterialClass = "Hybrid";
                p.RecommendedMinBoardMm = 0.5;
                p.RecommendedMaxBoardMm = 2.0;
                p.DefaultBoardMm = 1.0;
                p.RecommendedMaterialName = "350对裱 / 微瓦 / 三层E瓦";
                p.LoadRating = 3;
                p.Summary = "一体手提扣底盒：顶部模切手提结构 + 底部锁底承重，免配手提袋，适合伴手礼与外带";
                p.Pros = "自带手提无需外袋、底部锁底承重稳、外带便捷";
                p.Cons = "提手孔受力集中，重物需用 1.0-1.5mm 对裱卡或E瓦防撕裂";
                scenarios.AddRange(new string[] { "手提礼盒", "伴手礼", "外带", "奶箱", "特产", "糕点", "饮品提盒" });
                tags.AddRange(new string[] { "手提", "提手", "扣底", "外带" });
            }
            else if (f == DielineStyleId.Bag)
            {
                p.MaterialClass = "Card";
                p.RecommendedMinBoardMm = 0.25;
                p.RecommendedMaxBoardMm = 0.5;
                p.DefaultBoardMm = 0.35;
                p.RecommendedMaterialName = "白卡 / 牛皮纸 (0.3-0.35mm)";
                p.LoadRating = 2;
                p.Summary = d.IsHalfPiece
                    ? "半片拼合手提纸袋（每袋需两片）：适合大尺寸礼品袋避开大版幅限制"
                    : "一体手提纸袋：顶部内折加固包边 + 穿绳孔，适合服饰、礼品与门店打包";
                p.Pros = "轻便美观、可折叠平放、品牌展示面大";
                p.Cons = "抗压性弱，不适合快递直发";
                scenarios.AddRange(new string[] { "手提袋", "礼品袋", "门店打包", "服装袋", "伴手礼" });
                tags.AddRange(new string[] { "手提袋", "纸袋", "手拎" });
            }
            else if (f == DielineStyleId.Case || f == DielineStyleId.HalfCase)
            {
                p.MaterialClass = "Corrugated";
                p.RecommendedMinBoardMm = 2.5;
                p.RecommendedMaxBoardMm = 5.0;
                p.DefaultBoardMm = 3.0;
                p.RecommendedMaterialName = "B瓦 / 五层瓦 (3.0-4.0mm)";
                p.LoadRating = 4;
                p.Summary = f == DielineStyleId.HalfCase
                    ? "半开槽瓦楞外箱（顶部开放）：适合套盖周转、托盘堆码或内衬组合"
                    : "标准开槽对口瓦楞运输外箱（RSC）：上下摇盖封箱，适合大宗物流周转与重货装箱";
                p.Pros = "材料利用率最高、抗堆码承重强、规格通用";
                p.Cons = "需胶带或钉箱封口，外观偏物流工业风";
                scenarios.AddRange(new string[] { "外箱", "物流箱", "大纸箱", "周转箱", "批量装箱", "重物运输" });
                tags.AddRange(new string[] { "纸箱", "外箱", "瓦楞", "重型", "运输" });
            }
            else if (f == DielineStyleId.Display)
            {
                p.MaterialClass = "Hybrid";
                p.RecommendedMinBoardMm = 0.5;
                p.RecommendedMaxBoardMm = 2.0;
                p.DefaultBoardMm = 1.5;
                p.RecommendedMaterialName = "三层E瓦 / 厚卡";
                p.LoadRating = 2;
                p.Summary = "货架/柜台 PDQ 展示盒：低前口 + 高背板广告位，开箱即陈列";
                p.Pros = "商超货架即拆即陈列、正面视觉展示面积大";
                p.Cons = "开放结构无顶防尘，运输需配外箱";
                scenarios.AddRange(new string[] { "货架展示", "门店陈列", "柜台展示", "PDQ", "盲盒陈列", "零食展示" });
                tags.AddRange(new string[] { "展示", "陈列", "PDQ", "开放" });
            }
            else if (f == DielineStyleId.Tray)
            {
                p.MaterialClass = "Hybrid";
                p.RecommendedMinBoardMm = 1.0;
                p.RecommendedMaxBoardMm = 2.5;
                p.DefaultBoardMm = 1.5;
                p.RecommendedMaterialName = "三层E瓦 / 灰板";
                p.LoadRating = 2;
                p.Summary = id == 206
                    ? "分格礼盒内托：底托 + 横纵插槽隔板一体拆件，防碰撞分隔瓶罐与礼盒内件"
                    : "折边/天地盖托盘结构：用作礼盒内托、烘焙浅托或单盖/底托件";
                p.Pros = "承托稳固、结构简洁、适合组合搭配";
                p.Cons = "单托无盖，常需与上盖、袖套或外盒配合";
                scenarios.AddRange(id == 206
                    ? new string[] { "分格内托", "防撞隔板", "月饼", "礼盒内衬", "瓶罐分隔" }
                    : new string[] { "内托", "托盘", "礼盒底托", "烘焙托" });
                tags.AddRange(new string[] { "托盘", "内托", id == 206 ? "分格" : "折边" });
            }
            else if (f == DielineStyleId.Sleeve || f == DielineStyleId.Band)
            {
                p.MaterialClass = "Card";
                p.RecommendedMinBoardMm = 0.35;
                p.RecommendedMaxBoardMm = 0.8;
                p.DefaultBoardMm = 0.5;
                p.RecommendedMaterialName = "白卡 / 厚卡";
                p.LoadRating = 1;
                p.Summary = id == 204
                    ? "开窗纸套/袖套：自带主面开窗，套于内托或产品外提升品牌视觉"
                    : (f == DielineStyleId.Band ? "环绕式腰封：低成本快速提升礼盒/餐盒档次与防拆标识" : "筒式袖套外封：搭配底托形成抽拉礼盒或产品外套");
                p.Pros = "用纸省、印刷表现好、换款成本极低";
                p.Cons = "两端开放，不能单独封闭小件散货";
                scenarios.AddRange(new string[] { "腰封", "外套", "袖套", "礼盒装饰", "烘焙封套" });
                tags.AddRange(new string[] { f == DielineStyleId.Band ? "腰封" : "袖套", "纸套" });
            }
            else if (f == DielineStyleId.Tissue)
            {
                p.MaterialClass = "Card";
                p.RecommendedMinBoardMm = 0.35;
                p.RecommendedMaxBoardMm = 0.6;
                p.DefaultBoardMm = 0.5;
                p.RecommendedMaterialName = "白卡 / 厚卡";
                p.LoadRating = 1;
                p.Summary = "纸抽盒：顶部自带椭圆抽取口，适配抽纸/洗脸巾/一次性手套盒";
                p.Pros = "自带椭圆抽口、标准折叠成型";
                p.Cons = "专用结构，顶部不可再叠加主面开窗";
                scenarios.AddRange(new string[] { "抽纸", "面巾纸", "洗脸巾", "湿巾" });
                tags.AddRange(new string[] { "纸抽", "抽口" });
            }
            else
            {
                p.MaterialClass = (id == 114) ? "Corrugated" : "Card";
                p.RecommendedMinBoardMm = (id == 114) ? 1.0 : 0.3;
                p.RecommendedMaxBoardMm = (id == 114) ? 3.0 : 1.5;
                p.DefaultBoardMm = (id == 114) ? 1.5 : 0.5;
                p.RecommendedMaterialName = (id == 114) ? "三层E瓦 (1.5mm)" : "白卡 / 厚卡";
                p.LoadRating = 2;
                p.Summary = id == 114
                    ? "横纵插槽井字隔板：按行列自动拆件，为纸箱/礼盒提供多格防撞分隔"
                    : (id == 116 ? "枕形糖果/礼品盒：两侧弧形压痕对折闭合，造型柔美免胶封口" : "特种/异形包装结构模板，适合定制封套、吊牌、隔板或自由画板");
                p.Pros = "针对细分包装用途定制成型";
                p.Cons = "非通用方形盒体，大货前请先试切折样";
                if (id == 114) { scenarios.AddRange(new string[] { "隔板", "分格", "瓶罐防撞", "内衬" }); tags.AddRange(new string[] { "隔板", "分格", "内衬" }); }
                else if (id == 116) { scenarios.AddRange(new string[] { "糖果", "喜糖", "小饰品", "礼品" }); tags.AddRange(new string[] { "枕形", "免胶" }); }
                else if (id == 109 || id == 115) { scenarios.AddRange(new string[] { "文件", "贺卡", "照片", "信封" }); tags.Add("信封"); }
                else if (id == 77 || id == 79) { scenarios.AddRange(new string[] { "服装吊牌", "吊卡", "挂牌" }); tags.Add("吊牌"); }
                else if (id == 209) { scenarios.AddRange(new string[] { "自定义刀线", "异形画板" }); tags.Add("画板"); }
            }

            p.Scenarios = scenarios.Distinct().ToArray();
            p.StructuralTags = tags.Distinct().ToArray();
            return p;
        }

        public static List<DielineRecommendation> RecommendFromText(
            string query,
            double? lengthMm = null,
            double? widthMm = null,
            double? heightMm = null,
            int limit = 5)
        {
            DielineRecommendationQuery q = new DielineRecommendationQuery();
            q.Query = query ?? "";
            q.LengthMm = lengthMm;
            q.WidthMm = widthMm;
            q.HeightMm = heightMm;
            q.Limit = limit > 0 ? limit : 5;
            return Recommend(q);
        }

        public static List<DielineRecommendation> Recommend(DielineRecommendationQuery query)
        {
            DielineRecommendationQuery q = query ?? new DielineRecommendationQuery();
            int limit = q.Limit > 0 ? Math.Min(20, q.Limit) : 5;

            string combinedRaw = ((q.Query ?? "") + " " + (q.ProductName ?? "") + " " + (q.Scenario ?? "") + " " + (q.LoadLevel ?? "")).Trim();
            string lower = combinedRaw.ToLowerInvariant();
            string norm = NormalizeQuery(combinedRaw);

            // Collect explicit + inline negated/excluded terms
            List<string> excluded = new List<string>();
            if (q.ExcludedKeywords != null)
            {
                for (int i = 0; i < q.ExcludedKeywords.Count; i++)
                {
                    string ex = NormalizeQuery(q.ExcludedKeywords[i]);
                    if (ex.Length > 0 && !excluded.Contains(ex)) excluded.Add(ex);
                }
            }
            ExtractInlineExclusions(norm, excluded);

            // Detect positive domain intent signals from structured flags + text
            bool heavyCue = string.Equals(q.LoadLevel, "heavy", StringComparison.OrdinalIgnoreCase)
                || string.Equals(q.LoadLevel, "extra_heavy", StringComparison.OrdinalIgnoreCase)
                || ContainsAnyText(lower, "重物", "五金", "重型", "承重", "结实", "抗压", "2kg", "3kg", "5kg", "公斤", "千克", "玻璃", "陶瓷", "蜂蜜", "酒", "工具", "电机", "怕压", "不塌底");
            bool antiCrushCue = string.Equals(q.LoadLevel, "extra_heavy", StringComparison.OrdinalIgnoreCase)
                || ContainsAnyText(lower, "防撞", "缓冲", "中空", "护边", "防摔", "易碎", "键盘", "机械键盘", "鼠标", "3c", "主板", "电子", "数码");
            bool cosmeticBottleCue = ContainsAnyText(lower, "精华", "护肤", "口红", "香水", "瓶", "化妆品", "滴管", "面霜", "乳液", "药瓶", "保健品", "小瓶");
            bool ecomCue = ContainsAnyText(lower, "电商", "快递", "顺丰", "邮寄", "寄件", "发货", "物流", "直发", "飞机盒");
            bool tearCue = (q.RequireTearStrip.HasValue && q.RequireTearStrip.Value)
                || ContainsAnyText(lower, "易撕", "拉链", "双胶条", "退货", "二次封", "撕拉");
            bool glueFreeCue = (q.RequireGlueFree.HasValue && q.RequireGlueFree.Value)
                || ContainsAnyText(lower, "无胶", "免胶", "不用胶", "免胶带", "自锁", "不用粘");
            bool antiTheftCue = ContainsAnyText(lower, "防盗", "防弹开", "防拆", "外插耳", "安全锁");
            bool handleCue = (q.RequireHandle.HasValue && q.RequireHandle.Value)
                || ContainsAnyText(lower, "手提", "提手", "手拎", "拎", "外带", "伴手礼");
            bool bagCue = ContainsAnyText(lower, "手提袋", "纸袋", "礼品袋", "拎袋");
            bool hangerCue = (q.RequireHanger.HasValue && q.RequireHanger.Value)
                || ContainsAnyText(lower, "挂耳", "挂钩", "挂孔", "吊耳", "货架挂", "数据线", "手机壳", "耳机线");
            bool windowCue = (q.RequireWindow.HasValue && q.RequireWindow.Value)
                || (!ContainsAnyText(lower, "不要开窗", "不开窗", "无开窗", "去掉开窗")
                    && ContainsAnyText(lower, "开窗", "透明窗", "带窗", "视窗", "透视", "展示内部", "看到产品", "可见"));
            bool displayCue = ContainsAnyText(lower, "展示盒", "陈列", "pdq", "柜台", "桌面展示", "开放展示");
            bool giftCue = (q.PreferRigidGift.HasValue && q.PreferRigidGift.Value)
                || ContainsAnyText(lower, "礼盒", "送礼", "高端", "精品", "茶叶", "月饼", "首饰", "手表", "天地盖", "天地盒", "书型", "磁吸", "抽屉", "高档");
            bool drawerCue = ContainsAnyText(lower, "抽屉", "抽拉", "火柴盒");
            bool bookCue = ContainsAnyText(lower, "书型", "磁吸", "翻盖礼盒");
            bool dividerCue = ContainsAnyText(lower, "分格", "隔板", "格挡", "井字", "内衬", "多格", "盲盒", "日历");
            bool outerCaseCue = ContainsAnyText(lower, "外箱", "大纸箱", "纸箱", "平口箱", "对口箱", "运输箱", "周转箱", "装整箱");
            bool doubleWallCue = (q.RequireDoubleWall.HasValue && q.RequireDoubleWall.Value)
                || ContainsAnyText(lower, "双壁", "三面双壁", "双折边", "厂用");
            bool lockBottomCue = ContainsAnyText(lower, "扣底", "锁底", "插底", "别底", "自动底", "自动扣底");
            bool autoBottomCue = ContainsAnyText(lower, "自动底", "自动扣底", "快速装盒", "批量装盒", "一压成型");
            bool tuckCue = !excluded.Contains("双插") && ContainsAnyText(lower, "双插", "反插", "正插", "同向插", "折盒", "彩盒", "便宜", "低成本", "省料");

            bool hasDims = q.LengthMm.HasValue && q.WidthMm.HasValue && q.LengthMm.Value > 0 && q.WidthMm.Value > 0;
            double dMin = 0, dMid = 0, dMax = 0;
            bool has3D = hasDims && q.HeightMm.HasValue && q.HeightMm.Value > 0;
            if (has3D)
            {
                double[] arr = new double[] { q.LengthMm.Value, q.WidthMm.Value, q.HeightMm.Value };
                Array.Sort(arr);
                dMin = arr[0]; dMid = arr[1]; dMax = arr[2];
            }
            else if (hasDims)
            {
                dMax = Math.Max(q.LengthMm.Value, q.WidthMm.Value);
                dMid = Math.Min(q.LengthMm.Value, q.WidthMm.Value);
                dMin = dMid;
            }
            bool isFlatShape = has3D && (dMin < dMid * 0.65 || dMax >= dMin * 3.0);
            bool isTallSlimShape = has3D && (dMax >= dMid * 1.45 && dMin >= dMid * 0.55);

            List<DielineRecommendation> ranked = new List<DielineRecommendation>();

            for (int i = 0; i < _all.Count; i++)
            {
                DielineDesign d = _all[i];
                if (d.IsOpenCanvas && !ContainsAnyText(lower, "开放画板", "自定义画板", "自由画板", "自定义刀线"))
                    continue;

                DielineBoxProfile prof = GetProfile(d.Id);
                if (IsExcludedDesign(d, prof, excluded))
                    continue;

                if (q.RequireWindow.HasValue && q.RequireWindow.Value && !d.SupportsWindow)
                    continue;

                int score = 10;
                List<string> reasons = new List<string>();
                List<string> tradeOffs = new List<string>();

                // Direct code / name / alias match
                string nameNorm = NormalizeQuery(d.Name);
                string codeNorm = NormalizeQuery(d.Code);
                if (norm.Length > 0 && (string.Equals(norm, codeNorm, StringComparison.Ordinal) || norm.IndexOf(codeNorm, StringComparison.Ordinal) >= 0 && codeNorm.Length >= 3))
                {
                    score += 55;
                    reasons.Add("直接匹配盒型编号 " + d.Code);
                }
                else if (nameNorm.Length >= 2 && norm.IndexOf(nameNorm, StringComparison.Ordinal) >= 0)
                {
                    score += 45;
                    reasons.Add("直接匹配盒型名称「" + d.Name + "」");
                }

                // Semantic scenario & trait scoring
                if (antiCrushCue)
                {
                    if (d.Id == 219) { score += 48; reasons.Add("两侧加宽中空护边防撞腔，专防键盘/3C/易碎品侧向跌落"); }
                    else if (d.Id == 216) { score += 26; reasons.Add("三面双壁重型结构，抗压抗摔能力突出"); }
                    else if (d.Id == 215) { score += 20; reasons.Add("双壁前扣结构提供良好抗压缓冲"); }
                    else if (prof.IsDoubleWall) { score += 14; reasons.Add("双壁折边增强防撞保护"); }
                    else if (d.IsLockBottomBox) { score += 8; }
                    else if (prof.IsTuckBox && prof.LoadRating <= 1) { score -= 22; tradeOffs.Add("单层薄卡抗压防撞能力有限"); }
                }

                if (heavyCue)
                {
                    if (prof.LoadRating >= 4) { score += 32; reasons.Add("高抗压重型结构，适合重物/五金承重"); }
                    else if (prof.LoadRating == 3) { score += 24; reasons.Add(d.IsLockBottomBox ? "互锁扣底承重稳固，不易塌底" : "承重可靠，适合中等偏重产品"); }
                    else if (prof.LoadRating <= 1) { score -= 35; tradeOffs.Add("薄卡/双插底承重弱，装重物易脱底"); }

                    if (d.Id == 216) { score += 16; reasons.Add("三面双壁+双底槽承重最强"); }
                    else if (d.Id == 7 || d.Id == 8) { score += 10; }
                    else if (d.Id == 31) { score += 10; }
                }

                if (cosmeticBottleCue)
                {
                    if (d.Id == 7) { score += 28; reasons.Add("上翻盖下1-2-3扣底适合瓶装精华/护肤品，防重瓶坠底"); }
                    else if (d.Id == 8) { score += 24; reasons.Add("自动扣底装瓶快、底稳防脱"); }
                    else if (d.Id == 1) { score += heavyCue ? 4 : 20; reasons.Add("经典折叠彩盒，适配轻质口红/小支护肤品且成本低"); }
                    else if (d.Id == 4) { score += 14; reasons.Add("厚卡双插彩盒，挺度更好"); }
                    else if (d.Family == DielineStyleId.Hanger && hangerCue) { score += 12; }
                }

                if (tearCue)
                {
                    if (d.Id == 222) { score += 52; reasons.Add("自带易撕拉链线 + 双胶条（支持电商退货二次封箱）+ 厂用双壁水口"); }
                    else if (d.Id == 201) { score += 44; reasons.Add("集成易撕拉链线与双道贴胶定位，开箱与退货方便"); }
                    else { score -= 10; }
                }

                if (ecomCue)
                {
                    if (d.IsFactoryMailer) { score += 28; reasons.Add("厂用瓦楞飞机盒结构，含水口清角与实体锁槽，适合电商直寄"); }
                    else if (d.Family == DielineStyleId.Mailer || d.Family == DielineStyleId.MailerLock || d.Family == DielineStyleId.Return) { score += 20; reasons.Add("瓦楞飞机盒免糊抗压，适合快递邮寄"); }
                    else if (d.Family == DielineStyleId.Case) { score += 12; }
                }

                if (glueFreeCue)
                {
                    if (d.Id == 218) { score += 46; reasons.Add("盖翼防脱勾耳 + 前壁中扣自锁，真正免胶带封箱"); }
                    else if (prof.IsGlueFree) { score += 22; reasons.Add("一体折合免糊盒"); }
                    else { score -= 12; }
                }

                if (antiTheftCue)
                {
                    if (d.Id == 221) { score += 50; reasons.Add("外插耳前锁 + 盖面防弹开锁槽，运输防拆防松脱"); }
                    else if (d.Id == 218) { score += 16; }
                }

                if (handleCue)
                {
                    if (bagCue && d.Family == DielineStyleId.Bag) { score += 46; reasons.Add("标准手提纸袋，自带包边穿绳孔"); }
                    else if (d.Id == 220) { score += (ecomCue || heavyCue || isFlatShape) ? 48 : 34; reasons.Add("背壁一体提手孔 + 双壁重型飞机盒，兼顾外带与承重"); }
                    else if (d.Family == DielineStyleId.Handle) { score += 40; reasons.Add("一体手提扣底结构，免外袋且承重稳"); }
                    else if (d.Family == DielineStyleId.Bag) { score += 26; reasons.Add("轻便手提纸袋"); }
                    else { score -= 15; }
                }

                if (hangerCue)
                {
                    if (d.Family == DielineStyleId.Hanger)
                    {
                        score += 46;
                        reasons.Add("自带顶部货架挂耳/挂孔，适于商超与3C配件挂架陈列");
                        if (d.Id == 41 || d.Id == 47 || d.Id == 48 || d.Id == 70) score += 8;
                        if (heavyCue && d.IsLockBottomBox) { score += 10; reasons.Add("搭配扣底承重不脱底"); }
                    }
                    else { score -= 15; }
                }

                if (windowCue)
                {
                    if (prof.HasBuiltInWindow)
                    {
                        score += hangerCue ? 12 : 34;
                        reasons.Add("盒型自带开窗视窗结构，直观展示内部产品");
                    }
                    else if (d.SupportsWindow)
                    {
                        score += hangerCue ? 14 : 10;
                        reasons.Add("支持在主展示面按需自定义矩形开窗");
                    }
                }

                if (displayCue)
                {
                    if (prof.IsDisplay) { score += 44; reasons.Add("专为门店/柜台开放式陈列展示设计"); }
                    else if (windowCue && d.SupportsWindow) { score += 6; }
                }

                if (giftCue)
                {
                    if (drawerCue && d.Family == DielineStyleId.Drawer) { score += 48; reasons.Add("抽屉式双件礼盒，推拉质感精致"); }
                    else if (bookCue && d.Family == DielineStyleId.Book) { score += 48; reasons.Add("翻盖书型精品礼盒，支持磁吸与高级展示"); }
                    else if (prof.IsRigidGift) { score += 34; reasons.Add("硬质精品礼盒结构，挺度与送礼档次高"); }
                    if (d.Id == 39 && !drawerCue && !bookCue) { score += 12; reasons.Add("经典天地盖自动配盖，通用礼盒首选"); }
                }

                if (dividerCue)
                {
                    if (d.Id == 206) { score += 46; reasons.Add("底托+横纵分格隔板一体拆件，适合礼盒多件防撞分隔"); }
                    else if (d.Id == 114) { score += 42; reasons.Add("标准井字插槽隔板，灵活自定义行列分格"); }
                    else if (d.Id == 213) { score += 44; reasons.Add("天地外盒 + 多格独立小内盒，适合盲盒/日历礼盒"); }
                }

                if (outerCaseCue)
                {
                    if (d.Family == DielineStyleId.Case || d.Family == DielineStyleId.HalfCase)
                    {
                        score += 44;
                        reasons.Add("标准瓦楞外箱结构，抗堆码承重强");
                        if (d.Id == 31) score += 8;
                    }
                }

                if (doubleWallCue)
                {
                    if (prof.IsDoubleWall) { score += 24; reasons.Add("双壁回折侧壁，抗压强度显著高于单壁"); }
                    else { score -= 12; }
                }

                if (lockBottomCue)
                {
                    if (d.IsLockBottomBox)
                    {
                        score += 34;
                        reasons.Add(d.IsSnapLockBottom ? "1-2-3 互锁扣底，免粘底且防重物脱底" : "自动扣底结构，撑开即锁底效率高");
                        if (autoBottomCue && !d.IsSnapLockBottom) score += 16;
                        else if (!autoBottomCue && d.Id == 7) score += 10;
                    }
                }

                if (tuckCue && prof.IsTuckBox)
                {
                    score += 24;
                    reasons.Add("标准双插折叠彩盒，用料省、模切成本低");
                    if (d.Id == 1 || d.Id == 2 || d.Id == 4) score += 6;
                }

                // Profile scenario keyword hits
                if (prof.Scenarios != null && norm.Length > 0)
                {
                    int scHits = 0;
                    for (int sIdx = 0; sIdx < prof.Scenarios.Length; sIdx++)
                    {
                        string sc = NormalizeQuery(prof.Scenarios[sIdx]);
                        if (sc.Length >= 2 && norm.IndexOf(sc, StringComparison.Ordinal) >= 0)
                            scHits++;
                    }
                    if (scHits > 0)
                        score += Math.Min(24, scHits * 10);
                }

                // Dimension & aspect ratio feasibility
                string recOrient = "";
                double sugL = 0, sugW = 0, sugH = 0;
                if (has3D)
                {
                    if (d.IsFactoryMailer)
                    {
                        if (dMax < 80 || dMid < 60 || dMin < 24)
                        {
                            score -= 50;
                            tradeOffs.Add("尺寸小于厂用飞机盒最小模切要求（长≥80、宽≥60、高≥24 mm）");
                        }
                        else if (isFlatShape)
                        {
                            score += 14;
                            reasons.Add("扁平外形高度适配飞机盒平放开盖结构");
                        }
                        else if (isTallSlimShape && !ecomCue)
                        {
                            score -= 18;
                            tradeOffs.Add("细长立式比例用飞机盒开合较深，通常更适合管式锁底盒");
                        }
                        sugL = dMax; sugW = dMid; sugH = dMin;
                        recOrient = "flat";
                    }
                    else if (d.Family == DielineStyleId.Mailer || d.Family == DielineStyleId.MailerLock || d.Family == DielineStyleId.Return)
                    {
                        if (dMin < 18 || dMid < 30) { score -= 35; tradeOffs.Add("尺寸偏小，瓦楞锁槽空间不足"); }
                        else if (isFlatShape) { score += 12; reasons.Add("扁平尺寸适配飞机盒结构"); }
                        else if (isTallSlimShape && !ecomCue) { score -= 15; }
                        sugL = dMax; sugW = dMid; sugH = dMin;
                        recOrient = "flat";
                    }
                    else if (d.IsTubularCarton && d.SupportsHeight)
                    {
                        double oL, oW, oH;
                        DielineSpec.ComputeTubularOrientation(dMax, dMid, dMin, 0, out oL, out oW, out oH);
                        sugL = oL; sugW = oW; sugH = oH;
                        recOrient = "standing";
                        if (isTallSlimShape)
                        {
                            score += 18;
                            reasons.Add("立式筒身贴合竖向外形（推荐 " + DielineNet.FormatMm(oL) + "×" + DielineNet.FormatMm(oW) + " 做底，高 " + DielineNet.FormatMm(oH) + " mm）");
                        }
                        else if (dMax > dMin * 4.5)
                        {
                            score -= 22;
                            tradeOffs.Add("长薄扁平产品立装在管式盒内抽取不便且易倾倒");
                        }
                    }
                    else if (prof.IsRigidGift || d.Family == DielineStyleId.Tray || d.Family == DielineStyleId.Display)
                    {
                        sugL = dMax; sugW = dMid; sugH = dMin;
                        recOrient = "flat";
                        if (isFlatShape) { score += 10; reasons.Add("扁平比例适合平开天地盖/托盘结构"); }
                        if (dMax < 50 && prof.IsRigidGift) { score -= 18; tradeOffs.Add("尺寸偏小，灰板硬盒包边与配盖余量较紧"); }
                    }
                    else if (d.Family == DielineStyleId.Case || d.Family == DielineStyleId.HalfCase)
                    {
                        sugL = dMax; sugW = dMid; sugH = dMin;
                        if (dMax < 120) { score -= 25; tradeOffs.Add("小件物品不建议使用大型运输外箱"); }
                    }
                    else
                    {
                        sugL = dMax; sugW = dMid; sugH = dMin;
                    }
                }

                // Prefer flagship factory-ready designs on close ties
                if (IsFlagshipDesign(d.Id))
                    score += 6;

                if (reasons.Count == 0)
                    reasons.Add(prof.Summary);
                if (!string.IsNullOrEmpty(prof.Cons) && tradeOffs.Count == 0)
                    tradeOffs.Add(prof.Cons);

                // Adaptive material recommendation based on load/size
                double recBoard = prof.DefaultBoardMm;
                string recMat = prof.RecommendedMaterialName;
                if (has3D && dMin < 45 && prof.MaterialClass == "Card")
                {
                    recBoard = 0.35;
                    recMat = "白卡 (0.35mm)";
                }
                else if (heavyCue && d.IsLockBottomBox)
                {
                    recBoard = Math.Max(recBoard, has3D && dMin >= 50 ? 1.2 : 0.5);
                    recMat = recBoard >= 1.2 ? "350对裱 (1.2mm)" : "厚卡 (0.5mm)";
                }

                DielineRecommendation rec = new DielineRecommendation();
                rec.Design = d;
                rec.Profile = prof;
                rec.Score = score;
                rec.MatchedReasons = reasons;
                rec.TradeOffs = tradeOffs;
                rec.RecommendedMaterial = recMat;
                rec.RecommendedBoardMm = recBoard;
                rec.RecommendedOrientation = recOrient;
                rec.SuggestedL = sugL;
                rec.SuggestedW = sugW;
                rec.SuggestedH = sugH;
                ranked.Add(rec);
            }

            return ranked
                .OrderByDescending(r => r.Score)
                .ThenBy(r => r.Design.Id)
                .Take(limit)
                .ToList();
        }

        private static bool IsFlagshipDesign(int id)
        {
            return id == 1 || id == 2 || id == 4 || id == 7 || id == 8 || id == 9 || id == 12
                || id == 24 || id == 31 || id == 37 || id == 39 || id == 41 || id == 47 || id == 48
                || id == 114 || id == 121 || id == 201 || id == 202 || id == 203 || id == 206
                || id == 210 || id == 213 || (id >= 215 && id <= 222);
        }

        private static void ExtractInlineExclusions(string normText, List<string> excluded)
        {
            if (string.IsNullOrEmpty(normText)) return;
            string[] negPrefixes = new string[] { "不要", "别用", "不用", "别选", "不选", "排除", "非", "别做" };
            string[] targets = new string[] { "双插", "反插", "正插", "扣底", "锁底", "自动底", "飞机盒", "天地盖", "天地盒", "抽屉盒", "书型盒", "手提袋", "手提盒", "薄卡", "纸箱", "开窗" };
            for (int i = 0; i < negPrefixes.Length; i++)
            {
                for (int j = 0; j < targets.Length; j++)
                {
                    if (normText.IndexOf(negPrefixes[i] + targets[j], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (!excluded.Contains(targets[j]))
                            excluded.Add(targets[j]);
                    }
                }
            }
        }

        private static bool IsExcludedDesign(DielineDesign d, DielineBoxProfile prof, List<string> excluded)
        {
            if (excluded == null || excluded.Count == 0) return false;
            string nameNorm = NormalizeQuery(d.Name);
            string groupNorm = NormalizeQuery(d.Group);
            string codeNorm = NormalizeQuery(d.Code);
            for (int i = 0; i < excluded.Count; i++)
            {
                string ex = excluded[i];
                if (string.IsNullOrEmpty(ex)) continue;
                if (ex == "双插" && prof.IsTuckBox) return true;
                if ((ex == "扣底" || ex == "锁底") && d.IsLockBottomBox) return true;
                if (ex == "自动底" && (d.IsLockBottomBox && !d.IsSnapLockBottom)) return true;
                if (ex == "飞机盒" && (d.Family == DielineStyleId.Mailer || d.Family == DielineStyleId.MailerLock || d.Family == DielineStyleId.Return)) return true;
                if ((ex == "天地盖" || ex == "天地盒") && (d.Family == DielineStyleId.LidBase || (d.Family == DielineStyleId.Tray && d.Id >= 49 && d.Id <= 56))) return true;
                if (ex == "薄卡" && d.Id >= 1 && d.Id <= 3) return true;
                if (ex == "开窗" && prof.HasBuiltInWindow) return true;
                if (codeNorm == ex || nameNorm.IndexOf(ex, StringComparison.OrdinalIgnoreCase) >= 0 || groupNorm.IndexOf(ex, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static bool ContainsAnyText(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack) || needles == null) return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (!string.IsNullOrEmpty(needles[i]) && haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
