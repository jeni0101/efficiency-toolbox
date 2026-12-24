using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Gdi = System.Drawing;
using Gdi2D = System.Drawing.Drawing2D;
using Wpf = System.Windows;
using WpfControls = System.Windows.Controls;
using WpfMedia = System.Windows.Media;
using WpfShapes = System.Windows.Shapes;

namespace Toolbox.PackagingDesign
{
    public sealed class CertificationIconInfo
    {
        public string Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Region { get; set; }
        public string Description { get; set; }
        public string PromptTerm { get; set; }

        public CertificationIconInfo()
        {
            Id = "";
            Code = "";
            Name = "";
            Category = "合规认证";
            Region = "全球";
            Description = "";
            PromptTerm = "";
        }
    }

    public sealed class CertificationPreset
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string[] IconIds { get; set; }

        public CertificationPreset()
        {
            Key = "";
            Name = "";
            IconIds = new string[0];
        }
    }

    /// <summary>
    /// 16 项工业级真实矢量认证与包装合规标识图库。
    /// 同一套 100x100 精确几何矢量定义同时驱动 GDI+ 高清渲染、WPF 主题自适配选择器预览与 1:1 mm 印刷级 SVG 导出。
    /// </summary>
    public static class PackagingCertIcons
    {
        private enum VecKind
        {
            Line = 0,
            Circle = 1,
            Ellipse = 2,
            RoundRect = 3,
            Arc = 4,
            Polyline = 5,
            Polygon = 6,
            CubicPath = 7
        }

        private sealed class CubicSegment
        {
            public bool IsMove;
            public bool IsLine;
            public bool IsClose;
            public double X1;
            public double Y1;
            public double X2;
            public double Y2;
            public double X;
            public double Y;
        }

        private sealed class VecShape
        {
            public VecKind Kind;
            public double X1;
            public double Y1;
            public double X2;
            public double Y2;
            public double Rx;
            public double Ry;
            public double StartDeg;
            public double SweepDeg;
            public double StrokeWidth;
            public bool Filled;
            public bool RoundCap;
            public bool RoundJoin;
            public double[] Points; // x0, y0, x1, y1, ...
            public List<CubicSegment> Segments;
        }

        public static readonly string[] Categories = new string[]
        {
            "合规认证",
            "无线接口",
            "环保物流"
        };

        public static readonly CertificationIconInfo[] AllIcons = new CertificationIconInfo[]
        {
            new CertificationIconInfo
            {
                Id = "ce",
                Code = "CE",
                Name = "CE 欧盟认证",
                Category = "合规认证",
                Region = "欧盟",
                Description = "欧盟强制性安全合格标志（Conformité Européenne 双圆几何标准）",
                PromptTerm = "authentic EU CE conformity mark"
            },
            new CertificationIconInfo
            {
                Id = "fcc",
                Code = "FCC",
                Name = "FCC 美国无线",
                Category = "合规认证",
                Region = "美国",
                Description = "美国联邦通信委员会电子及无线射频合规认证标志",
                PromptTerm = "authentic US FCC compliance logo"
            },
            new CertificationIconInfo
            {
                Id = "rohs",
                Code = "RoHS",
                Name = "RoHS 无铅环保",
                Category = "合规认证",
                Region = "全球 / 欧盟",
                Description = "限制电子电气设备有害物质指令环保合格标识",
                PromptTerm = "clean RoHS compliant emblem"
            },
            new CertificationIconInfo
            {
                Id = "ccc",
                Code = "CCC",
                Name = "CCC 中国 3C",
                Category = "合规认证",
                Region = "中国",
                Description = "中国强制性产品认证标志（China Compulsory Certification 椭圆 3C）",
                PromptTerm = "China CCC (3C) Compulsory Certification oval mark"
            },
            new CertificationIconInfo
            {
                Id = "ukca",
                Code = "UKCA",
                Name = "UKCA 英国认证",
                Category = "合规认证",
                Region = "英国",
                Description = "英国合格评定标准堆叠标识（UK Conformity Assessed）",
                PromptTerm = "UKCA stacked conformity mark"
            },
            new CertificationIconInfo
            {
                Id = "weee",
                Code = "WEEE",
                Name = "WEEE 环保禁弃",
                Category = "环保物流",
                Region = "欧盟 / 全球",
                Description = "EN 50419 废弃电子电气设备分类回收标志（带底杠打叉垃圾桶）",
                PromptTerm = "WEEE crossed-out wheeled trash bin symbol with solid bottom bar"
            },
            new CertificationIconInfo
            {
                Id = "bluetooth",
                Code = "BT",
                Name = "Bluetooth 蓝牙",
                Category = "无线接口",
                Region = "全球",
                Description = "Bluetooth SIG 无线蓝牙连接标准卢恩符号",
                PromptTerm = "Bluetooth rune wireless symbol"
            },
            new CertificationIconInfo
            {
                Id = "usbc",
                Code = "USB-C",
                Name = "USB-C 接口",
                Category = "无线接口",
                Region = "全球",
                Description = "USB Type-C 通用正反插数据与快充接口标识",
                PromptTerm = "USB-C / Type-C connector emblem"
            },
            new CertificationIconInfo
            {
                Id = "hires",
                Code = "Hi-Res",
                Name = "Hi-Res 音频",
                Category = "无线接口",
                Region = "全球 / 日本",
                Description = "高解析度无损音频认证徽章（Hi-Res Audio）",
                PromptTerm = "Hi-Res Audio studio square badge"
            },
            new CertificationIconInfo
            {
                Id = "recycle",
                Code = "回收",
                Name = "可回收循环",
                Category = "环保物流",
                Region = "全球",
                Description = "ISO 7000 通用三箭头莫比乌斯循环可回收包装标志",
                PromptTerm = "universal 3-arrow Mobius recycling symbol"
            },
            new CertificationIconInfo
            {
                Id = "keep_dry",
                Code = "防潮",
                Name = "怕雨防潮",
                Category = "环保物流",
                Region = "全球 (ISO 780)",
                Description = "ISO 780 储运包装防雨防潮图示标志（雨伞与雨滴）",
                PromptTerm = "ISO 780 Keep Dry umbrella with raindrops symbol"
            },
            new CertificationIconInfo
            {
                Id = "fragile",
                Code = "易碎",
                Name = "易碎轻放",
                Category = "环保物流",
                Region = "全球 (ISO 780)",
                Description = "ISO 780 储运包装易碎物品小心轻放图示标志（裂纹高脚杯）",
                PromptTerm = "ISO 780 Fragile cracked wine glass symbol"
            },
            new CertificationIconInfo
            {
                Id = "this_side_up",
                Code = "向上",
                Name = "此面向上",
                Category = "环保物流",
                Region = "全球 (ISO 780)",
                Description = "ISO 780 储运包装保持竖直向上图示标志（双向上箭头与基线）",
                PromptTerm = "ISO 780 This Side Up twin upward arrows symbol"
            },
            new CertificationIconInfo
            {
                Id = "pse",
                Code = "PSE",
                Name = "PSE 日本认证",
                Category = "合规认证",
                Region = "日本",
                Description = "日本电气用品安全法圆形 PSE 合格标志",
                PromptTerm = "Japan PSE circular safety mark"
            },
            new CertificationIconInfo
            {
                Id = "kc",
                Code = "KC",
                Name = "KC 韩国认证",
                Category = "合规认证",
                Region = "韩国",
                Description = "韩国国家统一安全认证标志（Korea Certification）",
                PromptTerm = "Korea KC certification emblem"
            },
            new CertificationIconInfo
            {
                Id = "fsc",
                Code = "FSC",
                Name = "FSC 环保纸材",
                Category = "环保物流",
                Region = "全球",
                Description = "可持续森林管理环保纸材认证标志（FSC 森林对勾树）",
                PromptTerm = "FSC eco-forestry sustainable paperboard mark"
            }
        };

        /// <summary>
        /// 兼容别名：返回全部 16 项认证与包装标识元数据。
        /// </summary>
        public static CertificationIconInfo[] All
        {
            get { return AllIcons; }
        }

        public static readonly CertificationPreset[] Presets = new CertificationPreset[]
        {
            new CertificationPreset
            {
                Key = "cn_digital",
                Name = "国内数码标配",
                IconIds = new string[] { "ccc", "bluetooth", "usbc", "recycle", "keep_dry" }
            },
            new CertificationPreset
            {
                Key = "eu_us_export",
                Name = "欧美出海标配",
                IconIds = new string[] { "ce", "fcc", "rohs", "ukca", "weee", "bluetooth", "recycle" }
            },
            new CertificationPreset
            {
                Key = "jp_kr_export",
                Name = "日韩出海标配",
                IconIds = new string[] { "pse", "kc", "ce", "rohs", "weee", "recycle" }
            },
            new CertificationPreset
            {
                Key = "logistics_basic",
                Name = "通用物流防护",
                IconIds = new string[] { "fragile", "keep_dry", "this_side_up", "recycle" }
            },
            new CertificationPreset
            {
                Key = "audio_flagship",
                Name = "旗舰音频标配",
                IconIds = new string[] { "ce", "fcc", "ccc", "rohs", "weee", "bluetooth", "hires", "usbc" }
            }
        };

        private static readonly Dictionary<string, VecShape[]> _shapeLibrary = BuildAllShapes();

        // ==================== Lookup & Normalization ====================

        public static CertificationIconInfo FindById(string idOrCode)
        {
            if (string.IsNullOrWhiteSpace(idOrCode))
                return null;
            string norm = CanonicalizeAlias(idOrCode);
            for (int i = 0; i < AllIcons.Length; i++)
            {
                CertificationIconInfo item = AllIcons[i];
                if (string.Equals(item.Id, norm, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Code, idOrCode.Trim(), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Name, idOrCode.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return item;
                }
            }
            return null;
        }

        public static CertificationIconInfo GetById(string idOrCode)
        {
            return FindById(idOrCode);
        }

        public static CertificationPreset FindPreset(string presetKey)
        {
            if (string.IsNullOrWhiteSpace(presetKey))
                return null;
            string q = presetKey.Trim();
            for (int i = 0; i < Presets.Length; i++)
            {
                if (string.Equals(Presets[i].Key, q, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Presets[i].Name, q, StringComparison.OrdinalIgnoreCase))
                {
                    return Presets[i];
                }
            }
            return null;
        }

        public static List<string> NormalizeIds(IEnumerable<string> rawIds)
        {
            List<string> result = new List<string>();
            if (rawIds == null)
                return result;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in rawIds)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                CertificationIconInfo info = FindById(raw);
                if (info != null && seen.Add(info.Id))
                    result.Add(info.Id);
            }
            return result;
        }

        public static List<string> ParseIdsFromCsv(string csv)
        {
            if (string.IsNullOrWhiteSpace(csv))
                return new List<string>();
            string[] parts = csv.Split(new char[] { ',', ';', '；', '、', '|', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return NormalizeIds(parts);
        }

        public static List<string> GetDefaultIdsForCategory(string categoryKey)
        {
            string key = (categoryKey ?? "").Trim().ToLowerInvariant();
            if (key == "earbuds")
                return new List<string> { "ce", "fcc", "rohs", "weee", "bluetooth", "hires" };
            if (key == "mouse" || key == "keyboard")
                return new List<string> { "ce", "fcc", "rohs", "weee", "bluetooth", "usbc" };
            if (key == "powerbank")
                return new List<string> { "ccc", "ce", "fcc", "rohs", "weee", "usbc" };
            if (key == "wearable")
                return new List<string> { "ce", "fcc", "rohs", "weee", "bluetooth" };
            if (key == "beauty")
                return new List<string> { "recycle", "fsc" };
            if (key == "food")
                return new List<string> { "recycle", "keep_dry", "fsc" };
            return new List<string> { "ce", "fcc", "rohs", "recycle" };
        }

        public static string FormatPromptSummary(IEnumerable<string> iconIds)
        {
            List<string> ids = NormalizeIds(iconIds);
            if (ids.Count == 0)
                return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                CertificationIconInfo info = FindById(ids[i]);
                if (info == null) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(info.PromptTerm);
            }
            return sb.ToString();
        }

        public static string FormatShortCodes(IEnumerable<string> iconIds)
        {
            List<string> ids = NormalizeIds(iconIds);
            if (ids.Count == 0)
                return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                CertificationIconInfo info = FindById(ids[i]);
                if (info == null) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(info.Code);
            }
            return sb.ToString();
        }

        private static string CanonicalizeAlias(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
            if (s == "3c" || s == "china_3c") return "ccc";
            if (s == "bt" || s == "ble") return "bluetooth";
            if (s == "usb_c" || s == "typec" || s == "type_c") return "usbc";
            if (s == "hi_res" || s == "hires_audio" || s == "hi_res_audio") return "hires";
            if (s == "recycling" || s == "mobius" || s == "回收") return "recycle";
            if (s == "keepdry" || s == "umbrella" || s == "dry" || s == "防潮") return "keep_dry";
            if (s == "glass" || s == "易碎") return "fragile";
            if (s == "thissideup" || s == "up" || s == "arrows_up" || s == "向上") return "this_side_up";
            if (s == "bin" || s == "trash" || s == "no_trash") return "weee";
            return s;
        }

        private static VecShape[] ResolveShapes(string iconId)
        {
            CertificationIconInfo info = FindById(iconId);
            string key = info != null ? info.Id : CanonicalizeAlias(iconId);
            VecShape[] shapes;
            if (_shapeLibrary.TryGetValue(key, out shapes))
                return shapes;
            return _shapeLibrary["ce"];
        }

        // ==================== Renderer 1: High-DPI GDI+ Vector ====================

        public static void DrawIconGdi(Gdi.Graphics g, string iconId, Gdi.RectangleF bounds, Gdi.Color strokeFill)
        {
            if (g == null || bounds.Width <= 0.5f || bounds.Height <= 0.5f)
                return;

            VecShape[] shapes = ResolveShapes(iconId);
            if (shapes == null || shapes.Length == 0)
                return;

            float side = Math.Min(bounds.Width, bounds.Height);
            float scale = side / 100.0f;
            float ox = bounds.X + (bounds.Width - side) * 0.5f;
            float oy = bounds.Y + (bounds.Height - side) * 0.5f;

            Gdi2D.GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = Gdi2D.SmoothingMode.HighQuality;
                g.PixelOffsetMode = Gdi2D.PixelOffsetMode.HighQuality;
                g.TranslateTransform(ox, oy);
                g.ScaleTransform(scale, scale);

                using (Gdi.SolidBrush fillBrush = new Gdi.SolidBrush(strokeFill))
                {
                    for (int i = 0; i < shapes.Length; i++)
                    {
                        DrawShapeGdi(g, shapes[i], strokeFill, fillBrush);
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static void DrawShapeGdi(Gdi.Graphics g, VecShape s, Gdi.Color color, Gdi.Brush fillBrush)
        {
            Gdi.Pen pen = null;
            if (!s.Filled && s.StrokeWidth > 0.0)
            {
                pen = new Gdi.Pen(color, (float)s.StrokeWidth);
                pen.StartCap = s.RoundCap ? Gdi2D.LineCap.Round : Gdi2D.LineCap.Flat;
                pen.EndCap = s.RoundCap ? Gdi2D.LineCap.Round : Gdi2D.LineCap.Flat;
                pen.LineJoin = s.RoundJoin ? Gdi2D.LineJoin.Round : Gdi2D.LineJoin.Miter;
                pen.MiterLimit = 4.0f;
            }

            try
            {
                switch (s.Kind)
                {
                    case VecKind.Line:
                        if (pen != null)
                            g.DrawLine(pen, (float)s.X1, (float)s.Y1, (float)s.X2, (float)s.Y2);
                        break;

                    case VecKind.Circle:
                        {
                            float d = (float)(s.Rx * 2.0);
                            Gdi.RectangleF r = new Gdi.RectangleF((float)(s.X1 - s.Rx), (float)(s.Y1 - s.Rx), d, d);
                            if (s.Filled) g.FillEllipse(fillBrush, r);
                            else if (pen != null) g.DrawEllipse(pen, r);
                        }
                        break;

                    case VecKind.Ellipse:
                        {
                            Gdi.RectangleF r = new Gdi.RectangleF(
                                (float)(s.X1 - s.Rx), (float)(s.Y1 - s.Ry),
                                (float)(s.Rx * 2.0), (float)(s.Ry * 2.0));
                            if (s.Filled) g.FillEllipse(fillBrush, r);
                            else if (pen != null) g.DrawEllipse(pen, r);
                        }
                        break;

                    case VecKind.RoundRect:
                        {
                            using (Gdi2D.GraphicsPath gp = BuildGdiRoundRect((float)s.X1, (float)s.Y1, (float)s.X2, (float)s.Y2, (float)s.Rx))
                            {
                                if (s.Filled) g.FillPath(fillBrush, gp);
                                else if (pen != null) g.DrawPath(pen, gp);
                            }
                        }
                        break;

                    case VecKind.Arc:
                        if (pen != null && s.Rx > 0.01 && s.Ry > 0.01)
                        {
                            g.DrawArc(pen,
                                (float)(s.X1 - s.Rx), (float)(s.Y1 - s.Ry),
                                (float)(s.Rx * 2.0), (float)(s.Ry * 2.0),
                                (float)s.StartDeg, (float)s.SweepDeg);
                        }
                        break;

                    case VecKind.Polyline:
                    case VecKind.Polygon:
                        if (s.Points != null && s.Points.Length >= 4)
                        {
                            int n = s.Points.Length / 2;
                            Gdi.PointF[] pts = new Gdi.PointF[n];
                            for (int p = 0; p < n; p++)
                                pts[p] = new Gdi.PointF((float)s.Points[p * 2], (float)s.Points[p * 2 + 1]);
                            if (s.Kind == VecKind.Polygon)
                            {
                                if (s.Filled) g.FillPolygon(fillBrush, pts);
                                else if (pen != null) g.DrawPolygon(pen, pts);
                            }
                            else if (pen != null)
                            {
                                g.DrawLines(pen, pts);
                            }
                        }
                        break;

                    case VecKind.CubicPath:
                        if (s.Segments != null && s.Segments.Count > 0)
                        {
                            using (Gdi2D.GraphicsPath gp = BuildGdiCubicPath(s.Segments))
                            {
                                if (s.Filled) g.FillPath(fillBrush, gp);
                                else if (pen != null) g.DrawPath(pen, gp);
                            }
                        }
                        break;
                }
            }
            finally
            {
                if (pen != null)
                    pen.Dispose();
            }
        }

        private static Gdi2D.GraphicsPath BuildGdiRoundRect(float x, float y, float w, float h, float rx)
        {
            Gdi2D.GraphicsPath gp = new Gdi2D.GraphicsPath();
            float r = Math.Max(0f, Math.Min(rx, Math.Min(w, h) * 0.5f));
            if (r <= 0.1f)
            {
                gp.AddRectangle(new Gdi.RectangleF(x, y, w, h));
                return gp;
            }
            float d = r * 2f;
            gp.AddArc(x, y, d, d, 180f, 90f);
            gp.AddArc(x + w - d, y, d, d, 270f, 90f);
            gp.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
            gp.AddArc(x, y + h - d, d, d, 90f, 90f);
            gp.CloseFigure();
            return gp;
        }

        private static Gdi2D.GraphicsPath BuildGdiCubicPath(List<CubicSegment> segs)
        {
            Gdi2D.GraphicsPath gp = new Gdi2D.GraphicsPath();
            float curX = 0f, curY = 0f;
            bool figureOpen = false;
            for (int i = 0; i < segs.Count; i++)
            {
                CubicSegment c = segs[i];
                if (c.IsMove)
                {
                    if (figureOpen)
                        gp.StartFigure();
                    curX = (float)c.X;
                    curY = (float)c.Y;
                    figureOpen = true;
                }
                else if (c.IsLine)
                {
                    gp.AddLine(curX, curY, (float)c.X, (float)c.Y);
                    curX = (float)c.X;
                    curY = (float)c.Y;
                }
                else if (c.IsClose)
                {
                    gp.CloseFigure();
                }
                else
                {
                    gp.AddBezier(curX, curY, (float)c.X1, (float)c.Y1, (float)c.X2, (float)c.Y2, (float)c.X, (float)c.Y);
                    curX = (float)c.X;
                    curY = (float)c.Y;
                }
            }
            return gp;
        }

        // ==================== Renderer 2: Theme-Aware WPF Vector Preview ====================

        public static Wpf.FrameworkElement CreateWpfPreviewElement(string iconId, WpfMedia.Brush brush, double size = 24.0)
        {
            VecShape[] shapes = ResolveShapes(iconId);
            double clamped = Math.Max(10.0, size);

            WpfControls.Canvas canvas = new WpfControls.Canvas();
            canvas.Width = 100.0;
            canvas.Height = 100.0;
            canvas.IsHitTestVisible = false;

            if (shapes != null)
            {
                for (int i = 0; i < shapes.Length; i++)
                {
                    WpfShapes.Shape el = BuildWpfShape(shapes[i], brush);
                    if (el != null)
                        canvas.Children.Add(el);
                }
            }

            WpfControls.Viewbox vb = new WpfControls.Viewbox();
            vb.Width = clamped;
            vb.Height = clamped;
            vb.Stretch = WpfMedia.Stretch.Uniform;
            vb.IsHitTestVisible = false;
            vb.Child = canvas;
            return vb;
        }

        private static WpfShapes.Shape BuildWpfShape(VecShape s, WpfMedia.Brush brush)
        {
            WpfShapes.Shape result = null;
            switch (s.Kind)
            {
                case VecKind.Line:
                    {
                        WpfShapes.Line ln = new WpfShapes.Line();
                        ln.X1 = s.X1;
                        ln.Y1 = s.Y1;
                        ln.X2 = s.X2;
                        ln.Y2 = s.Y2;
                        result = ln;
                    }
                    break;

                case VecKind.Circle:
                    {
                        WpfShapes.Ellipse el = new WpfShapes.Ellipse();
                        el.Width = s.Rx * 2.0;
                        el.Height = s.Rx * 2.0;
                        WpfControls.Canvas.SetLeft(el, s.X1 - s.Rx);
                        WpfControls.Canvas.SetTop(el, s.Y1 - s.Rx);
                        result = el;
                    }
                    break;

                case VecKind.Ellipse:
                    {
                        WpfShapes.Ellipse el = new WpfShapes.Ellipse();
                        el.Width = s.Rx * 2.0;
                        el.Height = s.Ry * 2.0;
                        WpfControls.Canvas.SetLeft(el, s.X1 - s.Rx);
                        WpfControls.Canvas.SetTop(el, s.Y1 - s.Ry);
                        result = el;
                    }
                    break;

                case VecKind.RoundRect:
                    {
                        WpfShapes.Rectangle rect = new WpfShapes.Rectangle();
                        rect.Width = s.X2;
                        rect.Height = s.Y2;
                        rect.RadiusX = s.Rx;
                        rect.RadiusY = s.Rx;
                        WpfControls.Canvas.SetLeft(rect, s.X1);
                        WpfControls.Canvas.SetTop(rect, s.Y1);
                        result = rect;
                    }
                    break;

                case VecKind.Arc:
                    {
                        double rad1 = s.StartDeg * Math.PI / 180.0;
                        double rad2 = (s.StartDeg + s.SweepDeg) * Math.PI / 180.0;
                        Wpf.Point pStart = new Wpf.Point(s.X1 + s.Rx * Math.Cos(rad1), s.Y1 + s.Ry * Math.Sin(rad1));
                        Wpf.Point pEnd = new Wpf.Point(s.X1 + s.Rx * Math.Cos(rad2), s.Y1 + s.Ry * Math.Sin(rad2));

                        WpfMedia.PathFigure fig = new WpfMedia.PathFigure();
                        fig.StartPoint = pStart;
                        fig.IsClosed = false;
                        fig.Segments.Add(new WpfMedia.ArcSegment(
                            pEnd,
                            new Wpf.Size(s.Rx, s.Ry),
                            0.0,
                            Math.Abs(s.SweepDeg) > 180.0,
                            s.SweepDeg >= 0.0 ? WpfMedia.SweepDirection.Clockwise : WpfMedia.SweepDirection.Counterclockwise,
                            true));

                        WpfMedia.PathGeometry geo = new WpfMedia.PathGeometry();
                        geo.Figures.Add(fig);
                        WpfShapes.Path path = new WpfShapes.Path();
                        path.Data = geo;
                        result = path;
                    }
                    break;

                case VecKind.Polyline:
                case VecKind.Polygon:
                    if (s.Points != null && s.Points.Length >= 4)
                    {
                        WpfMedia.PointCollection pc = new WpfMedia.PointCollection();
                        for (int i = 0; i < s.Points.Length; i += 2)
                            pc.Add(new Wpf.Point(s.Points[i], s.Points[i + 1]));
                        if (s.Kind == VecKind.Polygon)
                        {
                            WpfShapes.Polygon pg = new WpfShapes.Polygon();
                            pg.Points = pc;
                            result = pg;
                        }
                        else
                        {
                            WpfShapes.Polyline pl = new WpfShapes.Polyline();
                            pl.Points = pc;
                            result = pl;
                        }
                    }
                    break;

                case VecKind.CubicPath:
                    if (s.Segments != null && s.Segments.Count > 0)
                    {
                        WpfMedia.PathGeometry geo = new WpfMedia.PathGeometry();
                        WpfMedia.PathFigure cur = null;
                        for (int i = 0; i < s.Segments.Count; i++)
                        {
                            CubicSegment c = s.Segments[i];
                            if (c.IsMove)
                            {
                                cur = new WpfMedia.PathFigure();
                                cur.StartPoint = new Wpf.Point(c.X, c.Y);
                                cur.IsClosed = false;
                                geo.Figures.Add(cur);
                            }
                            else if (cur != null)
                            {
                                if (c.IsLine)
                                {
                                    cur.Segments.Add(new WpfMedia.LineSegment(new Wpf.Point(c.X, c.Y), true));
                                }
                                else if (c.IsClose)
                                {
                                    cur.IsClosed = true;
                                }
                                else
                                {
                                    cur.Segments.Add(new WpfMedia.BezierSegment(
                                        new Wpf.Point(c.X1, c.Y1),
                                        new Wpf.Point(c.X2, c.Y2),
                                        new Wpf.Point(c.X, c.Y),
                                        true));
                                }
                            }
                        }
                        WpfShapes.Path path = new WpfShapes.Path();
                        path.Data = geo;
                        result = path;
                    }
                    break;
            }

            if (result == null)
                return null;

            if (s.Filled)
            {
                if (brush != null)
                    result.Fill = brush;
                else
                    result.SetResourceReference(WpfShapes.Shape.FillProperty, "IconPrimaryBrush");
                result.Stroke = null;
            }
            else
            {
                result.Fill = null;
                if (brush != null)
                    result.Stroke = brush;
                else
                    result.SetResourceReference(WpfShapes.Shape.StrokeProperty, "IconPrimaryBrush");
                result.StrokeThickness = s.StrokeWidth;
                result.StrokeStartLineCap = s.RoundCap ? WpfMedia.PenLineCap.Round : WpfMedia.PenLineCap.Flat;
                result.StrokeEndLineCap = s.RoundCap ? WpfMedia.PenLineCap.Round : WpfMedia.PenLineCap.Flat;
                result.StrokeLineJoin = s.RoundJoin ? WpfMedia.PenLineJoin.Round : WpfMedia.PenLineJoin.Miter;
                result.StrokeMiterLimit = 4.0;
            }

            return result;
        }

        // ==================== Renderer 3: 1:1 mm Scalable Print SVG ====================

        public static string BuildSvgIconGroup(string iconId, double xMm, double yMm, double wMm, double hMm, string hexColor)
        {
            CertificationIconInfo info = FindById(iconId);
            string id = info != null ? info.Id : CanonicalizeAlias(iconId);
            VecShape[] shapes = ResolveShapes(id);
            if (shapes == null || shapes.Length == 0 || wMm <= 0.05 || hMm <= 0.05)
                return "";

            string color = string.IsNullOrWhiteSpace(hexColor) ? "#1F2937" : hexColor.Trim();
            double side = Math.Min(wMm, hMm);
            double scale = side / 100.0;
            double ox = xMm + (wMm - side) * 0.5;
            double oy = yMm + (hMm - side) * 0.5;

            StringBuilder sb = new StringBuilder();
            sb.Append("    <g id=\"cert_").Append(id).Append("\" data-cert-id=\"").Append(id)
              .Append("\" transform=\"translate(").Append(Fmt(ox)).Append(",").Append(Fmt(oy))
              .Append(") scale(").Append(Fmt(scale)).Append(")\">").AppendLine();

            for (int i = 0; i < shapes.Length; i++)
            {
                AppendSvgShape(sb, shapes[i], color);
            }

            sb.Append("    </g>");
            return sb.ToString();
        }

        private static void AppendSvgShape(StringBuilder sb, VecShape s, string color)
        {
            string styleAttrs;
            if (s.Filled)
            {
                styleAttrs = " fill=\"" + color + "\" stroke=\"none\"";
            }
            else
            {
                styleAttrs = " fill=\"none\" stroke=\"" + color + "\" stroke-width=\"" + Fmt(s.StrokeWidth)
                    + "\" stroke-linecap=\"" + (s.RoundCap ? "round" : "butt")
                    + "\" stroke-linejoin=\"" + (s.RoundJoin ? "round" : "miter") + "\"";
            }

            switch (s.Kind)
            {
                case VecKind.Line:
                    sb.Append("      <line x1=\"").Append(Fmt(s.X1)).Append("\" y1=\"").Append(Fmt(s.Y1))
                      .Append("\" x2=\"").Append(Fmt(s.X2)).Append("\" y2=\"").Append(Fmt(s.Y2))
                      .Append("\"").Append(styleAttrs).AppendLine(" />");
                    break;

                case VecKind.Circle:
                    sb.Append("      <circle cx=\"").Append(Fmt(s.X1)).Append("\" cy=\"").Append(Fmt(s.Y1))
                      .Append("\" r=\"").Append(Fmt(s.Rx)).Append("\"").Append(styleAttrs).AppendLine(" />");
                    break;

                case VecKind.Ellipse:
                    sb.Append("      <ellipse cx=\"").Append(Fmt(s.X1)).Append("\" cy=\"").Append(Fmt(s.Y1))
                      .Append("\" rx=\"").Append(Fmt(s.Rx)).Append("\" ry=\"").Append(Fmt(s.Ry))
                      .Append("\"").Append(styleAttrs).AppendLine(" />");
                    break;

                case VecKind.RoundRect:
                    sb.Append("      <rect x=\"").Append(Fmt(s.X1)).Append("\" y=\"").Append(Fmt(s.Y1))
                      .Append("\" width=\"").Append(Fmt(s.X2)).Append("\" height=\"").Append(Fmt(s.Y2));
                    if (s.Rx > 0.05)
                        sb.Append("\" rx=\"").Append(Fmt(s.Rx)).Append("\" ry=\"").Append(Fmt(s.Rx));
                    sb.Append("\"").Append(styleAttrs).AppendLine(" />");
                    break;

                case VecKind.Arc:
                    {
                        double rad1 = s.StartDeg * Math.PI / 180.0;
                        double rad2 = (s.StartDeg + s.SweepDeg) * Math.PI / 180.0;
                        double sx = s.X1 + s.Rx * Math.Cos(rad1);
                        double sy = s.Y1 + s.Ry * Math.Sin(rad1);
                        double ex = s.X1 + s.Rx * Math.Cos(rad2);
                        double ey = s.Y1 + s.Ry * Math.Sin(rad2);
                        int largeArc = Math.Abs(s.SweepDeg) > 180.0 ? 1 : 0;
                        int sweep = s.SweepDeg >= 0.0 ? 1 : 0;
                        sb.Append("      <path d=\"M ").Append(Fmt(sx)).Append(" ").Append(Fmt(sy))
                          .Append(" A ").Append(Fmt(s.Rx)).Append(" ").Append(Fmt(s.Ry))
                          .Append(" 0 ").Append(largeArc).Append(" ").Append(sweep)
                          .Append(" ").Append(Fmt(ex)).Append(" ").Append(Fmt(ey))
                          .Append("\"").Append(styleAttrs).AppendLine(" />");
                    }
                    break;

                case VecKind.Polyline:
                case VecKind.Polygon:
                    if (s.Points != null && s.Points.Length >= 4)
                    {
                        string tag = s.Kind == VecKind.Polygon ? "polygon" : "polyline";
                        sb.Append("      <").Append(tag).Append(" points=\"");
                        for (int i = 0; i < s.Points.Length; i += 2)
                        {
                            if (i > 0) sb.Append(" ");
                            sb.Append(Fmt(s.Points[i])).Append(",").Append(Fmt(s.Points[i + 1]));
                        }
                        sb.Append("\"").Append(styleAttrs).AppendLine(" />");
                    }
                    break;

                case VecKind.CubicPath:
                    if (s.Segments != null && s.Segments.Count > 0)
                    {
                        sb.Append("      <path d=\"");
                        for (int i = 0; i < s.Segments.Count; i++)
                        {
                            CubicSegment c = s.Segments[i];
                            if (i > 0) sb.Append(" ");
                            if (c.IsMove)
                                sb.Append("M ").Append(Fmt(c.X)).Append(" ").Append(Fmt(c.Y));
                            else if (c.IsLine)
                                sb.Append("L ").Append(Fmt(c.X)).Append(" ").Append(Fmt(c.Y));
                            else if (c.IsClose)
                                sb.Append("Z");
                            else
                                sb.Append("C ").Append(Fmt(c.X1)).Append(" ").Append(Fmt(c.Y1))
                                  .Append(" ").Append(Fmt(c.X2)).Append(" ").Append(Fmt(c.Y2))
                                  .Append(" ").Append(Fmt(c.X)).Append(" ").Append(Fmt(c.Y));
                        }
                        sb.Append("\"").Append(styleAttrs).AppendLine(" />");
                    }
                    break;
            }
        }

        // ==================== Authentic 16-Symbol Geometry Definitions (100x100) ====================

        private static Dictionary<string, VecShape[]> BuildAllShapes()
        {
            Dictionary<string, VecShape[]> map = new Dictionary<string, VecShape[]>(StringComparer.OrdinalIgnoreCase);
            map["ce"] = BuildCe();
            map["fcc"] = BuildFcc();
            map["rohs"] = BuildRohs();
            map["ccc"] = BuildCcc();
            map["ukca"] = BuildUkca();
            map["weee"] = BuildWeee();
            map["bluetooth"] = BuildBluetooth();
            map["usbc"] = BuildUsbC();
            map["hires"] = BuildHiRes();
            map["recycle"] = BuildRecycle();
            map["keep_dry"] = BuildKeepDry();
            map["fragile"] = BuildFragile();
            map["this_side_up"] = BuildThisSideUp();
            map["pse"] = BuildPse();
            map["kc"] = BuildKc();
            map["fsc"] = BuildFsc();
            return map;
        }

        // 1. CE: Exact official EU twin-circle proportion (R_outer = 30, stroke = 9, r_center = 25.5, center distance = 39)
        private static VecShape[] BuildCe()
        {
            List<VecShape> s = new List<VecShape>();
            s.Add(Arc(44.5, 50.0, 25.5, 25.5, 90.0, 180.0, 9.0, false));
            s.Add(Arc(83.5, 50.0, 25.5, 25.5, 90.0, 180.0, 9.0, false));
            s.Add(Line(58.0, 50.0, 77.5, 50.0, 9.0, false));
            return s.ToArray();
        }

        // 2. FCC: Authentic interlocking F + nested concentric double-C
        private static VecShape[] BuildFcc()
        {
            List<VecShape> s = new List<VecShape>();
            // Left F with rounded top-left bend
            List<CubicSegment> fSegs = new List<CubicSegment>();
            fSegs.Add(MoveTo(15.5, 79.0));
            fSegs.Add(LineTo(15.5, 34.0));
            fSegs.Add(CubicTo(15.5, 26.5, 19.5, 24.5, 27.0, 24.5));
            fSegs.Add(LineTo(40.0, 24.5));
            s.Add(CubicPath(fSegs, false, 8.2, false, true));
            // F middle horizontal bar
            s.Add(Line(15.5, 51.0, 32.0, 51.0, 8.0, false));
            // Outer interlocking C
            s.Add(Arc(64.5, 51.5, 25.5, 26.0, 44.0, 272.0, 8.2, false));
            // Inner concentric C
            s.Add(Arc(65.5, 51.5, 11.8, 12.2, 46.0, 268.0, 7.2, false));
            return s.ToArray();
        }

        // 3. RoHS: Crisp framed badge with top-right check/leaf notch + crisp geometric RoHS
        private static VecShape[] BuildRohs()
        {
            List<VecShape> s = new List<VecShape>();
            // Open-corner badge frame leaving clean gap at upper-right for compliance checkmark
            List<CubicSegment> frame = new List<CubicSegment>();
            frame.Add(MoveTo(70.0, 22.0));
            frame.Add(LineTo(15.0, 22.0));
            frame.Add(CubicTo(8.5, 22.0, 5.0, 25.5, 5.0, 32.0));
            frame.Add(LineTo(5.0, 68.0));
            frame.Add(CubicTo(5.0, 74.5, 8.5, 78.0, 15.0, 78.0));
            frame.Add(LineTo(85.0, 78.0));
            frame.Add(CubicTo(91.5, 78.0, 95.0, 74.5, 95.0, 68.0));
            frame.Add(LineTo(95.0, 36.0));
            s.Add(CubicPath(frame, false, 4.4, true, true));

            // Bold checkmark rising cleanly out of top-right corner
            s.Add(Polyline(new double[] { 73.0, 21.0, 81.5, 29.5, 95.5, 12.0 }, 5.0, true, true));

            // Crisp geometric R - o - H - S inside (y = 37..64)
            AddLetterR(s, 14.0, 37.0, 14.0, 27.0, 4.8);
            s.Add(Ellipse(39.0, 54.5, 6.2, 8.8, false, 4.6));
            AddLetterH(s, 52.0, 37.0, 15.0, 27.0, 4.8);
            AddLetterS(s, 73.5, 37.0, 13.5, 27.0, 4.6);
            return s.ToArray();
        }

        // 4. CCC: Official China Compulsory Certification horizontal oval + 3 geometric C's
        private static VecShape[] BuildCcc()
        {
            List<VecShape> s = new List<VecShape>();
            s.Add(Ellipse(50.0, 50.0, 44.0, 28.0, false, 5.4));
            s.Add(Arc(26.5, 50.0, 8.6, 12.2, 46.0, 268.0, 5.0, false));
            s.Add(Arc(51.0, 50.0, 9.6, 14.8, 46.0, 268.0, 5.4, false));
            s.Add(Arc(75.5, 50.0, 8.6, 12.2, 46.0, 268.0, 5.0, false));
            return s.ToArray();
        }

        // 5. UKCA: Official stacked bold architectural UK / CA block mark
        private static VecShape[] BuildUkca()
        {
            List<VecShape> s = new List<VecShape>();
            double sw = 7.6;
            // Top-left U
            s.Add(Line(16.0, 11.0, 16.0, 32.0, sw, false));
            s.Add(Arc(28.5, 32.0, 12.5, 12.5, 0.0, 180.0, sw, false));
            s.Add(Line(41.0, 32.0, 41.0, 11.0, sw, false));
            // Top-right K
            s.Add(Line(57.5, 11.0, 57.5, 45.0, sw, false));
            s.Add(Line(83.0, 12.0, 60.0, 29.0, sw, false));
            s.Add(Line(66.5, 24.5, 84.5, 44.5, sw, false));
            // Bottom-left C
            s.Add(Arc(30.0, 72.0, 14.0, 16.2, 42.0, 276.0, sw, false));
            // Bottom-right A
            s.Add(Polyline(new double[] { 56.0, 88.5, 71.0, 56.0, 86.0, 88.5 }, sw, false, false));
            s.Add(Line(61.5, 78.0, 80.5, 78.0, sw * 0.85, false));
            return s.ToArray();
        }

        // 6. WEEE: Authentic EN 50419 crossed-out wheeled trash bin + solid bottom bar
        private static VecShape[] BuildWeee()
        {
            List<VecShape> s = new List<VecShape>();
            // Lid + top handle
            s.Add(Line(27.0, 22.0, 73.0, 22.0, 4.4, true));
            s.Add(Line(43.0, 15.0, 57.0, 15.0, 4.0, true));
            s.Add(Line(43.0, 15.0, 43.0, 21.0, 3.6, false));
            s.Add(Line(57.0, 15.0, 57.0, 21.0, 3.6, false));
            // Tapered bin body
            s.Add(Polygon(new double[] { 31.0, 25.0, 69.0, 25.0, 64.0, 71.0, 36.0, 71.0 }, false, 4.2, false));
            // Wheel at lower right
            s.Add(Circle(64.5, 69.5, 6.2, false, 3.8));
            s.Add(Circle(64.5, 69.5, 2.2, true, 0.0));
            // Bold X crossing bin
            s.Add(Line(18.0, 20.0, 82.0, 76.0, 5.4, true));
            s.Add(Line(82.0, 20.0, 18.0, 76.0, 5.4, true));
            // Solid post-2005 EN 50419 bottom bar
            s.Add(RoundRect(22.0, 83.0, 56.0, 9.0, 1.5, true, 0.0));
            return s.ToArray();
        }

        // 7. Bluetooth: Authentic crisp Nordic bind-rune symbol
        private static VecShape[] BuildBluetooth()
        {
            List<VecShape> s = new List<VecShape>();
            s.Add(Polyline(new double[]
            {
                28.0, 31.0,
                73.0, 69.0,
                50.0, 89.0,
                50.0, 11.0,
                73.0, 31.0,
                28.0, 69.0
            }, 6.4, true, false));
            return s.ToArray();
        }

        // 8. USB-C: Authentic USB trident above + unmistakable symmetrical Type-C oval capsule below
        private static VecShape[] BuildUsbC()
        {
            List<VecShape> s = new List<VecShape>();
            // USB Trident (upper zone y = 12..44)
            s.Add(Line(17.0, 29.0, 80.0, 29.0, 4.4, false));
            s.Add(Circle(16.0, 29.0, 5.8, true, 0.0));
            // Arrowhead at right tip
            s.Add(Polygon(new double[] { 89.0, 29.0, 77.0, 22.0, 77.0, 36.0 }, true, 0.0, false));
            // Upper branch to circle
            s.Add(Polyline(new double[] { 34.0, 29.0, 44.0, 16.0, 59.0, 16.0 }, 3.8, true, true));
            s.Add(Circle(62.0, 16.0, 4.4, true, 0.0));
            // Lower branch to square
            s.Add(Polyline(new double[] { 46.0, 29.0, 55.0, 41.0, 68.0, 41.0 }, 3.8, true, true));
            s.Add(RoundRect(66.0, 37.0, 8.2, 8.2, 1.0, true, 0.0));

            // Symmetrical USB-C receptacle capsule (lower zone y = 55..85)
            s.Add(RoundRect(16.0, 56.0, 68.0, 28.0, 14.0, false, 5.2));
            s.Add(RoundRect(30.0, 67.2, 40.0, 5.6, 2.8, true, 0.0));
            return s.ToArray();
        }

        // 9. Hi-Res Audio: Sleek studio square badge with Hi + acoustic arcs, RES, divider, and AUDIO
        private static VecShape[] BuildHiRes()
        {
            List<VecShape> s = new List<VecShape>();
            // Outer architectural square frame
            s.Add(RoundRect(10.0, 10.0, 80.0, 80.0, 4.0, false, 4.6));
            // Horizontal band divider
            s.Add(Line(10.0, 66.0, 90.0, 66.0, 4.0, false));

            // Upper row: bold Hi + soundwave arcs
            AddLetterH(s, 20.0, 19.0, 16.0, 20.0, 4.6);
            s.Add(Line(44.5, 26.0, 44.5, 39.0, 4.6, false));
            s.Add(Circle(44.5, 20.0, 2.8, true, 0.0));
            // Twin acoustic arcs on right
            s.Add(Arc(54.0, 29.0, 10.0, 10.0, -52.0, 104.0, 3.8, true));
            s.Add(Arc(55.0, 29.0, 18.0, 18.0, -54.0, 108.0, 3.8, true));

            // Middle row: RES (y = 45..60)
            AddLetterR(s, 20.0, 45.0, 13.0, 15.0, 3.8);
            AddLetterE(s, 42.0, 45.0, 12.0, 15.0, 3.8);
            AddLetterS(s, 63.0, 45.0, 12.5, 15.0, 3.8);

            // Lower studio band: A U D I O (y = 72..83)
            double by = 72.0, bh = 11.0, bsw = 2.8;
            // A
            s.Add(Polyline(new double[] { 18.5, by + bh, 23.0, by, 27.5, by + bh }, bsw, false, false));
            s.Add(Line(20.2, by + bh * 0.68, 25.8, by + bh * 0.68, bsw * 0.85, false));
            // U
            s.Add(Line(33.5, by, 33.5, by + bh * 0.62, bsw, false));
            s.Add(Arc(37.5, by + bh * 0.62, 4.0, 4.0, 0.0, 180.0, bsw, false));
            s.Add(Line(41.5, by + bh * 0.62, 41.5, by, bsw, false));
            // D
            s.Add(Line(48.0, by, 48.0, by + bh, bsw, false));
            s.Add(Arc(49.5, by + bh * 0.5, 6.2, bh * 0.5, -90.0, 180.0, bsw, false));
            // I
            s.Add(Line(62.5, by, 62.5, by + bh, bsw, false));
            // O
            s.Add(Ellipse(74.0, by + bh * 0.5, 5.2, bh * 0.5, false, bsw));
            return s.ToArray();
        }

        // 10. Recycle: Authentic 120-degree symmetric 3-arrow Mobius triangle loop
        private static VecShape[] BuildRecycle()
        {
            List<VecShape> s = new List<VecShape>();
            // Single sleek folded arrow ribbon on bottom side (local coords around origin, pointing LEFT)
            double[] basePts = new double[]
            {
                -13.5, 20.5,   // sharp arrow tip
                 -2.5, 11.5,   // upper wing
                 -2.5, 16.2,   // shaft inner start
                 16.5, 16.2,   // inner bend corner
                 21.2,  8.5,   // folded tail inner tip
                 28.8, 13.0,   // folded tail outer tip
                 22.2, 24.8,   // outer bend corner
                 -2.5, 24.8,   // shaft outer end
                 -2.5, 29.5    // lower wing
            };

            double cx = 50.0, cy = 53.5, scale = 1.12;
            for (int k = 0; k < 3; k++)
            {
                double rad = (k * 120.0) * Math.PI / 180.0;
                double cos = Math.Cos(rad);
                double sin = Math.Sin(rad);
                double[] rotated = new double[basePts.Length];
                for (int i = 0; i < basePts.Length; i += 2)
                {
                    double lx = basePts[i] * scale;
                    double ly = basePts[i + 1] * scale;
                    rotated[i] = cx + lx * cos - ly * sin;
                    rotated[i + 1] = cy + lx * sin + ly * cos;
                }
                s.Add(Polygon(rotated, true, 0.0, true));
            }
            return s.ToArray();
        }

        // 11. Keep Dry: ISO 780 Umbrella + Scalloped Rim + J-Hook + 5 Raindrops
        private static VecShape[] BuildKeepDry()
        {
            List<VecShape> s = new List<VecShape>();
            // Top finial tip
            s.Add(Line(50.0, 24.0, 50.0, 31.0, 4.4, true));
            // Solid filled scalloped canopy built via smooth cubic dome + 3 scalloped inner arches
            List<CubicSegment> dome = new List<CubicSegment>();
            dome.Add(MoveTo(14.0, 57.0));
            dome.Add(CubicTo(14.0, 35.0, 30.0, 29.0, 50.0, 29.0));
            dome.Add(CubicTo(70.0, 29.0, 86.0, 35.0, 86.0, 57.0));
            // 3 crisp scallops along bottom rim (86 -> 62 -> 38 -> 14)
            dome.Add(CubicTo(80.0, 51.0, 68.0, 51.0, 62.0, 57.0));
            dome.Add(CubicTo(56.0, 51.0, 44.0, 51.0, 38.0, 57.0));
            dome.Add(CubicTo(32.0, 51.0, 20.0, 51.0, 14.0, 57.0));
            dome.Add(ClosePath());
            s.Add(CubicPath(dome, true, 0.0, true, true));

            // Shaft + J-hook handle
            s.Add(Line(50.0, 53.0, 50.0, 80.5, 5.2, false));
            s.Add(Arc(43.0, 80.5, 7.0, 7.0, 0.0, 180.0, 5.2, true));

            // 5 ISO teardrop raindrops above canopy
            double[,] drops = new double[,]
            {
                { 24.0, 22.0 },
                { 37.0, 15.0 },
                { 50.0, 12.0 },
                { 63.0, 15.0 },
                { 76.0, 22.0 }
            };
            for (int i = 0; i < 5; i++)
            {
                double dx = drops[i, 0];
                double dy = drops[i, 1];
                s.Add(Polygon(new double[]
                {
                    dx, dy - 4.2,
                    dx + 3.0, dy + 2.2,
                    dx, dy + 4.4,
                    dx - 3.0, dy + 2.2
                }, true, 0.0, true));
            }
            return s.ToArray();
        }

        // 12. Fragile: ISO 780 Cracked Wine Glass
        private static VecShape[] BuildFragile()
        {
            List<VecShape> s = new List<VecShape>();
            // Wine glass chalice outline
            List<CubicSegment> bowl = new List<CubicSegment>();
            bowl.Add(MoveTo(30.0, 12.0));
            bowl.Add(LineTo(27.0, 30.0));
            bowl.Add(CubicTo(26.0, 46.0, 36.0, 56.0, 50.0, 56.0));
            bowl.Add(CubicTo(64.0, 56.0, 74.0, 46.0, 73.0, 30.0));
            bowl.Add(LineTo(70.0, 12.0));
            bowl.Add(ClosePath());
            s.Add(CubicPath(bowl, false, 5.0, false, true));

            // Jagged ISO fracture crack running down from top rim
            s.Add(Polyline(new double[] { 53.0, 12.0, 45.0, 24.5, 54.5, 31.5, 45.5, 44.0 }, 4.2, true, false));

            // Stem + solid horizontal foot base
            s.Add(Line(50.0, 56.0, 50.0, 85.0, 5.6, false));
            s.Add(Line(29.0, 86.0, 71.0, 86.0, 6.4, true));
            return s.ToArray();
        }

        // 13. This Side Up: ISO 780 Twin Solid Upward Arrows + Heavy Base Bar
        private static VecShape[] BuildThisSideUp()
        {
            List<VecShape> s = new List<VecShape>();
            // Left arrow (centered at x = 31)
            s.Add(Polygon(new double[]
            {
                31.0, 12.0,
                47.0, 35.0,
                37.5, 35.0,
                37.5, 72.0,
                24.5, 72.0,
                24.5, 35.0,
                15.0, 35.0
            }, true, 0.0, false));
            // Right arrow (centered at x = 69)
            s.Add(Polygon(new double[]
            {
                69.0, 12.0,
                85.0, 35.0,
                75.5, 35.0,
                75.5, 72.0,
                62.5, 72.0,
                62.5, 35.0,
                53.0, 35.0
            }, true, 0.0, false));
            // Solid ISO base bar
            s.Add(RoundRect(14.0, 80.0, 72.0, 8.5, 1.5, true, 0.0));
            return s.ToArray();
        }

        // 14. PSE: Authentic Japanese Circular PSE Safety Emblem
        private static VecShape[] BuildPse()
        {
            List<VecShape> s = new List<VecShape>();
            s.Add(Circle(50.0, 50.0, 42.5, false, 5.2));
            // P (x = 20..35, y = 34..66)
            s.Add(Line(21.5, 34.0, 21.5, 66.0, 5.0, false));
            s.Add(Line(21.5, 36.2, 28.5, 36.2, 4.8, false));
            s.Add(Line(21.5, 51.0, 28.5, 51.0, 4.8, false));
            s.Add(Arc(28.5, 43.6, 7.2, 7.4, -90.0, 180.0, 4.8, false));
            // S (x = 42..58, y = 34..66)
            AddLetterS(s, 42.0, 34.0, 16.0, 32.0, 4.8);
            // E (x = 65..80, y = 34..66)
            AddLetterE(s, 65.5, 34.0, 14.0, 32.0, 4.8);
            return s.ToArray();
        }

        // 15. KC: Authentic Korean Certification Interlocking K-C Arc Emblem
        private static VecShape[] BuildKc()
        {
            List<VecShape> s = new List<VecShape>();
            double sw = 8.4;
            // Stylized curved outer-left spine of K (authentic KC shield curve)
            List<CubicSegment> kStem = new List<CubicSegment>();
            kStem.Add(MoveTo(26.0, 18.0));
            kStem.Add(CubicTo(16.0, 34.0, 16.0, 66.0, 26.0, 82.0));
            s.Add(CubicPath(kStem, false, sw, true, true));
            // Upper & lower K arms sweeping toward C
            s.Add(Line(50.0, 18.0, 24.5, 50.0, sw, true));
            s.Add(Line(31.5, 44.0, 52.0, 82.0, sw, true));
            // Interlocking bold C on right
            s.Add(Arc(69.0, 50.0, 19.5, 30.5, 44.0, 272.0, sw, true));
            return s.ToArray();
        }

        // 16. FSC: Crisp Portrait Eco-Forestry Frame + Checkmark-Tree + FSC
        private static VecShape[] BuildFsc()
        {
            List<VecShape> s = new List<VecShape>();
            // Outer portrait frame
            s.Add(RoundRect(16.0, 7.0, 68.0, 86.0, 6.0, false, 4.2));
            // Sweeping checkmark-into-pine-tree mark
            s.Add(Polyline(new double[] { 27.0, 42.0, 37.5, 52.5, 48.0, 32.0 }, 5.0, true, true));
            s.Add(Polygon(new double[]
            {
                55.0, 16.0,
                71.0, 37.0,
                61.5, 37.0,
                73.0, 53.0,
                43.0, 53.0,
                51.0, 37.0,
                45.0, 37.0
            }, true, 0.0, true));
            s.Add(Line(56.5, 52.0, 56.5, 60.5, 4.8, false));

            // Divider line
            s.Add(Line(22.0, 65.0, 78.0, 65.0, 3.0, false));

            // Crisp F S C letters (y = 71..84)
            double fy = 71.0, fh = 13.5, fsw = 3.4;
            // F
            s.Add(Line(28.0, fy, 28.0, fy + fh, fsw, false));
            s.Add(Line(28.0, fy + 1.4, 38.5, fy + 1.4, fsw, false));
            s.Add(Line(28.0, fy + fh * 0.52, 36.5, fy + fh * 0.52, fsw * 0.9, false));
            // S
            AddLetterS(s, 44.5, fy, 11.5, fh, fsw);
            // C
            s.Add(Arc(68.5, fy + fh * 0.5, 6.2, fh * 0.5, 45.0, 270.0, fsw, false));
            return s.ToArray();
        }

        // ==================== Reusable Geometric Letter & Shape Builders ====================

        private static void AddLetterR(List<VecShape> s, double x, double y, double w, double h, double sw)
        {
            double midY = y + h * 0.52;
            double topR = (midY - y) * 0.5;
            s.Add(Line(x, y, x, y + h, sw, false));
            s.Add(Line(x, y + sw * 0.35, x + w * 0.52, y + sw * 0.35, sw * 0.92, false));
            s.Add(Line(x, midY, x + w * 0.52, midY, sw * 0.92, false));
            s.Add(Arc(x + w * 0.52, y + topR + sw * 0.18, w * 0.44, topR - sw * 0.18, -90.0, 180.0, sw * 0.92, false));
            s.Add(Line(x + w * 0.48, midY, x + w * 0.95, y + h, sw, false));
        }

        private static void AddLetterH(List<VecShape> s, double x, double y, double w, double h, double sw)
        {
            s.Add(Line(x, y, x, y + h, sw, false));
            s.Add(Line(x + w, y, x + w, y + h, sw, false));
            s.Add(Line(x, y + h * 0.5, x + w, y + h * 0.5, sw * 0.92, false));
        }

        private static void AddLetterE(List<VecShape> s, double x, double y, double w, double h, double sw)
        {
            s.Add(Line(x, y, x, y + h, sw, false));
            s.Add(Line(x, y + sw * 0.35, x + w, y + sw * 0.35, sw * 0.92, false));
            s.Add(Line(x, y + h * 0.5, x + w * 0.84, y + h * 0.5, sw * 0.92, false));
            s.Add(Line(x, y + h - sw * 0.35, x + w, y + h - sw * 0.35, sw * 0.92, false));
        }

        private static void AddLetterS(List<VecShape> s, double x, double y, double w, double h, double sw)
        {
            List<CubicSegment> segs = new List<CubicSegment>();
            segs.Add(MoveTo(x + w * 0.88, y + h * 0.18));
            segs.Add(CubicTo(x + w * 0.72, y - h * 0.02, x + w * 0.12, y - h * 0.02, x + w * 0.12, y + h * 0.24));
            segs.Add(CubicTo(x + w * 0.12, y + h * 0.48, x + w * 0.88, y + h * 0.48, x + w * 0.88, y + h * 0.75));
            segs.Add(CubicTo(x + w * 0.88, y + h * 1.02, x + w * 0.22, y + h * 1.02, x + w * 0.10, y + h * 0.82));
            s.Add(CubicPath(segs, false, sw, true, true));
        }

        private static VecShape Line(double x1, double y1, double x2, double y2, double sw, bool roundCap)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.Line;
            v.X1 = x1; v.Y1 = y1; v.X2 = x2; v.Y2 = y2;
            v.StrokeWidth = sw;
            v.RoundCap = roundCap;
            return v;
        }

        private static VecShape Circle(double cx, double cy, double r, bool filled, double sw)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.Circle;
            v.X1 = cx; v.Y1 = cy; v.Rx = r; v.Ry = r;
            v.Filled = filled;
            v.StrokeWidth = sw;
            return v;
        }

        private static VecShape Ellipse(double cx, double cy, double rx, double ry, bool filled, double sw)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.Ellipse;
            v.X1 = cx; v.Y1 = cy; v.Rx = rx; v.Ry = ry;
            v.Filled = filled;
            v.StrokeWidth = sw;
            return v;
        }

        private static VecShape RoundRect(double x, double y, double w, double h, double rx, bool filled, double sw)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.RoundRect;
            v.X1 = x; v.Y1 = y; v.X2 = w; v.Y2 = h; v.Rx = rx;
            v.Filled = filled;
            v.StrokeWidth = sw;
            return v;
        }

        private static VecShape Arc(double cx, double cy, double rx, double ry, double startDeg, double sweepDeg, double sw, bool roundCap)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.Arc;
            v.X1 = cx; v.Y1 = cy; v.Rx = rx; v.Ry = ry;
            v.StartDeg = startDeg; v.SweepDeg = sweepDeg;
            v.StrokeWidth = sw;
            v.RoundCap = roundCap;
            return v;
        }

        private static VecShape Polyline(double[] pts, double sw, bool roundCap, bool roundJoin)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.Polyline;
            v.Points = pts;
            v.StrokeWidth = sw;
            v.RoundCap = roundCap;
            v.RoundJoin = roundJoin;
            return v;
        }

        private static VecShape Polygon(double[] pts, bool filled, double sw, bool roundJoin)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.Polygon;
            v.Points = pts;
            v.Filled = filled;
            v.StrokeWidth = sw;
            v.RoundJoin = roundJoin;
            return v;
        }

        private static VecShape CubicPath(List<CubicSegment> segs, bool filled, double sw, bool roundCap, bool roundJoin)
        {
            VecShape v = new VecShape();
            v.Kind = VecKind.CubicPath;
            v.Segments = segs;
            v.Filled = filled;
            v.StrokeWidth = sw;
            v.RoundCap = roundCap;
            v.RoundJoin = roundJoin;
            return v;
        }

        private static CubicSegment MoveTo(double x, double y)
        {
            CubicSegment c = new CubicSegment();
            c.IsMove = true; c.X = x; c.Y = y;
            return c;
        }

        private static CubicSegment LineTo(double x, double y)
        {
            CubicSegment c = new CubicSegment();
            c.IsLine = true; c.X = x; c.Y = y;
            return c;
        }

        private static CubicSegment CubicTo(double x1, double y1, double x2, double y2, double x, double y)
        {
            CubicSegment c = new CubicSegment();
            c.X1 = x1; c.Y1 = y1; c.X2 = x2; c.Y2 = y2; c.X = x; c.Y = y;
            return c;
        }

        private static CubicSegment ClosePath()
        {
            CubicSegment c = new CubicSegment();
            c.IsClose = true;
            return c;
        }

        private static string Fmt(double v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
