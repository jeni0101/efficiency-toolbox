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
                if (Id == 220) { s.L = 310; s.W = 200; s.H = 75; s.Board = 2.0; s.Hole = 40; s.Slot = 4.5; }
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

            if (d.Aliases != null)
            {
                for (int i = 0; i < d.Aliases.Length; i++)
                {
                    string aliasNorm = NormalizeQuery(d.Aliases[i]);
                    if (string.Equals(aliasNorm, q, StringComparison.Ordinal))
                        score = Math.Max(score, 620);
                    else if (aliasNorm.IndexOf(q, StringComparison.Ordinal) >= 0 || (aliasNorm.Length >= 2 && q.IndexOf(aliasNorm, StringComparison.Ordinal) >= 0))
                        score = Math.Max(score, 480);
                }
            }

            if (score == 0 && tokens.Length > 1)
            {
                bool allMatch = true;
                string aliasBlob = d.Aliases != null ? string.Join("|", d.Aliases.Select(NormalizeQuery).ToArray()) : "";
                string searchable = combined + "|" + aliasBlob;
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (searchable.IndexOf(tokens[i], StringComparison.Ordinal) < 0)
                    {
                        allMatch = false;
                        break;
                    }
                }
                if (allMatch) score = 580;
            }

            // Rank N15 and HX24 right at the top when searching "飞机盒"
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
    }
}
