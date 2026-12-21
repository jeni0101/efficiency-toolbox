using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

namespace Toolbox.Dieline
{
    public enum DielineExportMode
    {
        All = 0,
        SvgOnly = 1,
        DxfOnly = 2,
        PdfOnly = 3
    }

    public sealed class DielineExportOptions
    {
        public bool ExportSvg { get; set; }
        public bool ExportDxf { get; set; }
        public bool ExportPdf { get; set; }
        public bool ExportCheckSvg { get; set; }
        public bool ExportWorkOrder { get; set; }
        public bool ExportSpecJson { get; set; }
        public string ConflictPolicy { get; set; }

        public DielineExportOptions()
        {
            ExportSvg = true;
            ExportDxf = true;
            ExportPdf = true;
            ExportCheckSvg = true;
            ExportWorkOrder = true;
            ExportSpecJson = true;
            ConflictPolicy = "AutoSuffix";
        }

        public static DielineExportOptions FromMode(DielineExportMode mode)
        {
            return FromMode((int)mode);
        }

        public static DielineExportOptions FromMode(int mode)
        {
            DielineExportOptions opt = new DielineExportOptions();
            opt.ExportSvg = (mode == 0 || mode == 1);
            opt.ExportDxf = (mode == 0 || mode == 2);
            opt.ExportPdf = (mode == 0 || mode == 3);
            opt.ExportCheckSvg = true;
            opt.ExportWorkOrder = true;
            opt.ExportSpecJson = true;
            return opt;
        }
    }

    public sealed class DielineExportResult
    {
        public string OutputDirectory { get; set; }
        public List<string> WrittenFiles { get; private set; }
        public string SvgPath { get; set; }
        public string DxfPath { get; set; }
        public string PdfPath { get; set; }
        public string CheckSvgPath { get; set; }
        public string WorkOrderPath { get; set; }
        public string JsonPath { get; set; }
        public string Summary { get; set; }

        public DielineExportResult()
        {
            OutputDirectory = "";
            WrittenFiles = new List<string>();
            Summary = "";
        }
    }

    public static class DielineExporter
    {
        public const int LayerCount = 5;
        public static readonly string[] LayerNames = new string[] { "CutContour", "Crease", "Perf", "GlueGuide", "ReverseCrease" };
        public static readonly string[] LayerDisplayNames = new string[] { "刀线", "压痕", "易撕", "贴胶", "反压线" };
        public static readonly string[] LayerColors = new string[] { "#D72B58", "#146AC7", "#008467", "#AA6400", "#9333EA" };

        public static List<DielinePath> GetLayerPaths(DielinePart p, int i)
        {
            return p.GetPaths(i);
        }

        private static string N(double v) { return DielineNet.FormatCoord(v); }
        private static string D(double v) { return DielineNet.FormatMm(v); }
        private static string XY(double x, double y) { return N(x) + " " + N(y); }

        public static string SerializeSpecJson(DielineSpec s)
        {
            if (s == null) throw new ArgumentNullException("s");
            return new JavaScriptSerializer().Serialize(s);
        }

        public static DielineSpec DeserializeSpecJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("参数为空");
            if (json.Length > 100000) throw new ArgumentException("参数文件过大");
            DielineSpec s = new JavaScriptSerializer().Deserialize<DielineSpec>(json);
            if (s == null) throw new ArgumentException("参数为空");
            new DielineNet(s);
            return s;
        }

        public static string BuildSvg(DielineNet n, bool withDimensions)
        {
            double unit = Math.Max(n.Width, n.Height) / 95.0;
            double margin = withDimensions ? unit * 4 : 2;
            double w = n.Width + 2 * margin, h = n.Height + 2 * margin;
            bool hasReverse = n.Parts.Any(part => part.ReverseFolds.Count > 0);
            int layersToEmit = hasReverse ? 5 : 4;

            StringBuilder b = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' xmlns:inkscape='http://www.inkscape.org/namespaces/inkscape' width='" + N(w) + "mm' height='" + N(h) + "mm' viewBox='" + XY(-margin, -margin) + " " + XY(w, h) + "'>\n");
            for (int i = 0; i < layersToEmit; i++)
            {
                string dash = "";
                if (i == 2) dash = " stroke-dasharray='2 1'";
                else if (i == 4) dash = withDimensions ? " stroke-dasharray='" + XY(unit * 0.7, unit * 0.25) + " " + XY(unit * 0.18, unit * 0.25) + "'" : " stroke-dasharray='3 1.5 1 1.5'";
                else if (withDimensions && i == 1) dash = " stroke-dasharray='" + XY(unit * 0.55, unit * 0.3) + "'";

                b.AppendLine("<g id='" + LayerNames[i] + "' inkscape:groupmode='layer' inkscape:label='" + LayerNames[i] + "' stroke='" + LayerColors[i] + "' fill='none' stroke-width='" + N(withDimensions ? unit * 0.13 : 0.1) + "'" + dash + ">");
                foreach (DielinePart p in n.Parts)
                {
                    b.AppendLine("<g><title>" + SecurityElement.Escape(p.Name) + "</title>");
                    foreach (DielinePath path in GetLayerPaths(p, i))
                        b.AppendLine("<path d='M" + string.Join(" L", path.Select(v => XY(v.X, v.Y))) + (path.Closed ? " Z" : "") + "'/>");
                    b.AppendLine("</g>");
                }
                b.AppendLine("</g>");
            }
            if (withDimensions)
            {
                b.AppendLine("<g id='Dimensions' font-size='" + N(unit * 1.35) + "' fill='#354556' text-anchor='middle'>");
                string craftTag = "";
                if (n.Spec != null)
                {
                    craftTag = "  |  水口 " + (n.Spec.EnableRelief ? D(n.Spec.EffectiveReliefGap) + "mm" : "关")
                        + " · 开槽 " + D(n.Spec.EffectiveSlotWidth) + "mm"
                        + (n.Spec.EnableReverseCrease ? " · 反压线" : "");
                }
                b.AppendLine("<text x='" + N(n.Width / 2) + "' y='" + N(-2 * unit) + "'>" + D(n.Width) + " × " + D(n.Height) + " mm" + SecurityElement.Escape(craftTag) + "</text>");
                foreach (DielinePart p in n.Parts)
                {
                    Rect r = p.Bounds;
                    double size = Math.Min(unit * 1.1, r.Width / 21);
                    b.AppendLine("<text font-size='" + N(size) + "' x='" + N(r.X + r.Width / 2) + "' y='" + N(r.Bottom + unit * 2) + "'>" + SecurityElement.Escape(p.Name) + " · " + D(r.Width) + " × " + D(r.Height) + "</text>");
                }
                b.AppendLine("</g>");
            }
            return b.Append("</svg>").ToString();
        }

        public static string BuildDxf(DielineNet n)
        {
            StringBuilder b = new StringBuilder();
            Action<int, object> put = (k, o) => b.Append(k).Append("\r\n").Append(o).Append("\r\n");
            bool hasReverse = n.Parts.Any(part => part.ReverseFolds.Count > 0);
            int layersToEmit = hasReverse ? 5 : 4;
            string[] activeLayers = LayerNames.Take(layersToEmit).ToArray();

            put(0, "SECTION"); put(2, "HEADER"); put(9, "$ACADVER"); put(1, "AC1015"); put(9, "$INSUNITS"); put(70, 4); put(0, "ENDSEC");
            put(0, "SECTION"); put(2, "TABLES"); put(0, "TABLE"); put(2, "LAYER"); put(70, activeLayers.Length + 1);
            // AutoCAD ACI color codes: 0->7(White), Cut->1(Red), Crease->5(Blue), Perf->3(Green), Guide->30(Orange), ReverseCrease->6(Magenta)
            int[] colorMap = new int[] { 7, 1, 5, 3, 30, 6 };
            foreach (string layer in activeLayers.Concat(new[] { "0" }))
            {
                int idx = Array.IndexOf(LayerNames, layer);
                put(0, "LAYER"); put(100, "AcDbSymbolTableRecord"); put(100, "AcDbLayerTableRecord");
                put(2, layer); put(70, 0); put(62, colorMap[1 + idx]); put(6, "CONTINUOUS");
            }
            put(0, "ENDTAB"); put(0, "ENDSEC"); put(0, "SECTION"); put(2, "ENTITIES");
            for (int i = 0; i < layersToEmit; i++)
                foreach (DielinePart p in n.Parts)
                    foreach (DielinePath path in GetLayerPaths(p, i))
                    {
                        put(0, "LWPOLYLINE"); put(100, "AcDbEntity"); put(8, LayerNames[i]); put(100, "AcDbPolyline");
                        put(90, path.Count); put(70, path.Closed ? 1 : 0);
                        foreach (Point pt in path) { put(10, N(pt.X)); put(20, N(n.Height - pt.Y)); }
                    }
            put(0, "ENDSEC"); put(0, "EOF");
            return b.ToString();
        }

        public static byte[] BuildPdf(DielineNet n)
        {
            const double scale = 72.0 / 25.4;
            StringBuilder ops = new StringBuilder("q\n0.28346 w 1 j\n");
            StringBuilder spaces = new StringBuilder();
            bool hasReverse = n.Parts.Any(part => part.ReverseFolds.Count > 0);
            int layersToEmit = hasReverse ? 5 : 4;

            // Separation CMYK preview colors for CutContour, Crease, Perf, GlueGuide, ReverseCrease
            string[] cmyk = new string[] { "0 0.9 0.5 0.1", "0.9 0.45 0 0.1", "1 0 0.45 0.3", "0 0.45 1 0.3", "0.45 0.85 0 0" };
            for (int i = 0; i < layersToEmit; i++)
            {
                spaces.Append("/C" + i + " [/Separation /" + LayerNames[i] + " /DeviceCMYK << /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [" + cmyk[i] + "] /N 1 >>] ");
                string dashOp = i == 2 ? "[5.669 2.835]" : (i == 4 ? "[8.504 2.835 2.835 2.835]" : "[]");
                ops.Append("/C" + i + " CS 1 SCN " + dashOp + " 0 d\n");
                foreach (DielinePart p in n.Parts)
                    foreach (DielinePath path in GetLayerPaths(p, i))
                    {
                        bool first = true;
                        foreach (Point pt in path)
                        {
                            ops.Append(XY((pt.X + 2) * scale, (n.Height + 2 - pt.Y) * scale) + (first ? " m\n" : " l\n"));
                            first = false;
                        }
                        ops.Append(path.Closed ? "h S\n" : "S\n");
                    }
            }
            ops.Append("Q\n");
            string[] objects = new string[]
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Count 1 /Kids [3 0 R] >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + XY((n.Width + 4) * scale, (n.Height + 4) * scale) + "] /Resources << /ColorSpace << " + spaces + ">> >> /Contents 4 0 R >>",
                "<< /Length " + ops.Length + " >>\nstream\n" + ops + "endstream"
            };
            StringBuilder b = new StringBuilder("%PDF-1.4\n");
            List<int> off = new List<int>();
            foreach (string obj in objects)
            {
                off.Add(b.Length);
                b.Append(off.Count + " 0 obj\n" + obj + "\nendobj\n");
            }
            int pos = b.Length;
            b.Append("xref\n0 5\n0000000000 65535 f \n");
            foreach (int v in off) b.Append(v.ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
            b.Append("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + pos + "\n%%EOF\n");
            return Encoding.ASCII.GetBytes(b.ToString());
        }

        public static string BuildWorkOrderText(DielineNet n, DielineSpec s, DielineDesign d)
        {
            StringBuilder note = new StringBuilder(d.Title + "  " + s.SizeText + " mm   " + DielineSpec.GetBasisDisplayName(s.Basis) + "   纸厚 " + D(s.Board) + " mm\r\n");
            note.AppendLine("整图 " + D(n.Width) + " × " + D(n.Height) + " mm   刀线 " + D(n.CutLength) + " mm   压痕 " + D(n.FoldLength) + " mm"
                + (n.ReverseFoldLength > 0 ? "   反压线 " + D(n.ReverseFoldLength) + " mm" : ""));
            note.AppendLine("工艺参数：水口/避位槽 " + (s.EnableRelief ? D(s.EffectiveReliefGap) + " mm" + (s.ReliefGap == 0 ? "（自动）" : "") : "关闭")
                + "   实体锁槽宽 " + D(s.EffectiveSlotWidth) + " mm" + (s.SlotWidth == 0 ? "（自动）" : "")
                + "   反压线 " + (s.EnableReverseCrease ? "开启" : "关闭"));
            foreach (DielinePart p in n.Parts)
                note.AppendLine(p.Name + "  " + D(p.Bounds.Width) + " × " + D(p.Bounds.Height) + " mm");
            note.AppendLine("按 100% 原尺寸核样，PDF/SVG 四周各留 2 mm。CutContour 切割，Crease 正压痕，Perf 易撕，GlueGuide 贴胶定位（不切割）"
                + (n.ReverseFoldLength > 0 ? "，ReverseCrease 反压线。" : "。") + "DXF 单位 mm。");
            note.AppendLine("核尺寸图只供查看。" + DielineCatalog.SamplingDisclaimer + "。内外尺寸按一层纸厚估算，请核对材料、糊位、水口、锁槽及重线。");
            if (d.IsHalfPiece) note.AppendLine("半片结构，每盒需制作两片。");
            return note.ToString();
        }

        public static string Export(string dir, DielineSpec s, int mode)
        {
            DielineExportResult res = ExportDetailed(dir, s, DielineExportOptions.FromMode(mode));
            return res.OutputDirectory;
        }

        public static DielineExportResult ExportDetailed(string dir, DielineSpec s, DielineExportOptions options)
        {
            if (string.IsNullOrWhiteSpace(dir)) throw new ArgumentException("输出目录不能为空");
            DielineExportOptions opt = options ?? new DielineExportOptions();
            if (!opt.ExportSvg && !opt.ExportDxf && !opt.ExportPdf && !opt.ExportCheckSvg && !opt.ExportWorkOrder && !opt.ExportSpecJson)
                throw new ArgumentException("请至少选择一种导出文件类型");

            DielineNet n = new DielineNet(s);
            DielineDesign d = DielineCatalog.Get(s.Id);
            string stem = SanitizeFileStem(d.Code + "_" + d.Name + "_" + s.SizeText.Replace(" × ", "x"));
            Directory.CreateDirectory(dir);

            string root = Path.Combine(dir, stem);
            bool overwrite = string.Equals(opt.ConflictPolicy, "Overwrite", StringComparison.OrdinalIgnoreCase);
            bool skip = string.Equals(opt.ConflictPolicy, "Skip", StringComparison.OrdinalIgnoreCase);
            if (!overwrite && !skip)
            {
                int v = 1;
                while (Directory.Exists(root) || File.Exists(root))
                    root = Path.Combine(dir, stem + "_" + (++v));
            }
            Directory.CreateDirectory(root);

            string basePath = Path.Combine(root, d.Code);
            DielineExportResult result = new DielineExportResult { OutputDirectory = root };
            UTF8Encoding utf8NoBom = new UTF8Encoding(false);

            if (opt.ExportSvg)
            {
                string file = basePath + ".svg";
                if (!skip || !File.Exists(file)) File.WriteAllText(file, BuildSvg(n, false), utf8NoBom);
                result.SvgPath = file;
                result.WrittenFiles.Add(file);
            }
            if (opt.ExportDxf)
            {
                string file = basePath + ".dxf";
                if (!skip || !File.Exists(file)) File.WriteAllText(file, BuildDxf(n), Encoding.ASCII);
                result.DxfPath = file;
                result.WrittenFiles.Add(file);
            }
            if (opt.ExportPdf)
            {
                string file = basePath + ".pdf";
                if (!skip || !File.Exists(file)) File.WriteAllBytes(file, BuildPdf(n));
                result.PdfPath = file;
                result.WrittenFiles.Add(file);
            }
            if (opt.ExportCheckSvg)
            {
                string file = basePath + "_核尺寸.svg";
                if (!skip || !File.Exists(file)) File.WriteAllText(file, BuildSvg(n, true), utf8NoBom);
                result.CheckSvgPath = file;
                result.WrittenFiles.Add(file);
            }
            if (opt.ExportSpecJson)
            {
                string file = basePath + ".json";
                if (!skip || !File.Exists(file)) File.WriteAllText(file, SerializeSpecJson(s), Encoding.UTF8);
                result.JsonPath = file;
                result.WrittenFiles.Add(file);
            }
            if (opt.ExportWorkOrder)
            {
                string file = basePath + "_工单.txt";
                if (!skip || !File.Exists(file)) File.WriteAllText(file, BuildWorkOrderText(n, s, d), Encoding.UTF8);
                result.WorkOrderPath = file;
                result.WrittenFiles.Add(file);
            }

            result.Summary = d.Title + "（" + s.SizeText + " mm）已导出 " + result.WrittenFiles.Count + " 个文件至 " + root;
            return result;
        }

        private static string SanitizeFileStem(string raw)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (Array.IndexOf(invalid, ch) >= 0) sb.Append('_');
                else sb.Append(ch);
            }
            string s = sb.ToString().Trim();
            return s.Length == 0 ? "dieline" : s;
        }
    }
}
