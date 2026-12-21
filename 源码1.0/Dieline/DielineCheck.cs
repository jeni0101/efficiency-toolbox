using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Toolbox.Dieline
{
    public enum DielineIssueSeverity
    {
        Info = 0,
        Warning = 1,
        Error = 2
    }

    public sealed class DielineIssue
    {
        public DielineIssueSeverity Severity { get; set; }
        public string Code { get; set; }
        public string PartName { get; set; }
        public string Message { get; set; }

        public DielineIssue()
        {
            Code = "";
            PartName = "";
            Message = "";
        }

        public DielineIssue(DielineIssueSeverity severity, string code, string partName, string message)
        {
            Severity = severity;
            Code = code ?? "";
            PartName = partName ?? "";
            Message = message ?? "";
        }
    }

    public sealed class DielineCheckReport
    {
        public List<DielineIssue> Issues { get; private set; }

        public DielineCheckReport()
        {
            Issues = new List<DielineIssue>();
        }

        public bool IsValid
        {
            get { return !Issues.Any(i => i.Severity == DielineIssueSeverity.Error); }
        }

        public bool HasWarnings
        {
            get { return Issues.Any(i => i.Severity == DielineIssueSeverity.Warning); }
        }

        public int ErrorCount
        {
            get { return Issues.Count(i => i.Severity == DielineIssueSeverity.Error); }
        }

        public int WarningCount
        {
            get { return Issues.Count(i => i.Severity == DielineIssueSeverity.Warning); }
        }

        public string Disclaimer
        {
            get { return DielineCatalog.SamplingDisclaimer; }
        }

        public string Summary
        {
            get
            {
                if (!IsValid)
                {
                    DielineIssue err = Issues.First(i => i.Severity == DielineIssueSeverity.Error);
                    return err.Message;
                }
                if (HasWarnings)
                    return "检查通过（" + WarningCount + " 项工艺提醒）";
                return "几何与工艺检查通过";
            }
        }
    }

    // Work in model space so the same checks run for presets, previews and writes.
    public static class DielineCheck
    {
        private static bool Inside(DielinePath ring, Point p)
        {
            bool hit = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                Point a = ring[j], b = ring[i];
                Vector d = b - a;
                if (Math.Abs(Vector.CrossProduct(d, p - a)) < 1e-6 && Vector.Multiply(p - a, p - b) < 1e-6) return true;
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < a.X + (p.Y - a.Y) * d.X / d.Y) hit = !hit;
            }
            return hit;
        }

        public static void ValidatePart(DielinePart p)
        {
            List<Tuple<Point, Point, DielinePath>> lines = new List<Tuple<Point, Point, DielinePath>>();
            foreach (DielinePath a in p.AllPaths())
            {
                if (a.Count < 2 || a.LengthMm <= 0) throw new ArgumentException("存在空路径");
                for (int i = 1; i < a.Count + (a.Closed ? 1 : 0); i++)
                {
                    Point u = a[i - 1], v = a[i % a.Count];
                    Vector d = v - u;
                    if (d.Length < 0.0001) throw new ArgumentException("存在过短线段，请调整尺寸");
                    if (a != p.Edge && (!Inside(p.Edge, u) || !Inside(p.Edge, v) || !Inside(p.Edge, u + d * 0.5)))
                        throw new ArgumentException(p.Name + " 有线段超出轮廓，请检查尺寸和开孔");
                    foreach (Tuple<Point, Point, DielinePath> line in lines)
                    {
                        Point x = line.Item1, y = line.Item2;
                        if (Math.Max(u.X, v.X) < Math.Min(x.X, y.X) - 0.00001 || Math.Max(u.Y, v.Y) < Math.Min(x.Y, y.Y) - 0.00001 ||
                            Math.Max(x.X, y.X) < Math.Min(u.X, v.X) - 0.00001 || Math.Max(x.Y, y.Y) < Math.Min(u.Y, v.Y) - 0.00001) continue;
                        Vector e = y - x;
                        double det = Vector.CrossProduct(d, e);
                        if (Math.Abs(det) < 1e-7)
                        {
                            if (Math.Abs(Vector.CrossProduct(d, x - u)) > 1e-6) continue;
                            double a1 = Vector.Multiply(d, x - u) / d.LengthSquared, a2 = Vector.Multiply(d, y - u) / d.LengthSquared;
                            if (Math.Min(1, Math.Max(a1, a2)) - Math.Max(0, Math.Min(a1, a2)) > 0.000001)
                                throw new ArgumentException(p.Name + " 线段重叠，请检查尺寸或自定义路径");
                        }
                        else if (a.Closed || line.Item3.Closed)
                        {
                            double m = Vector.CrossProduct(x - u, e) / det, n = Vector.CrossProduct(x - u, d) / det;
                            if (m > 1e-6 && m < 1 - 1e-6 && n > 1e-6 && n < 1 - 1e-6)
                                throw new ArgumentException(p.Name + " 刀线交叉，请调整开孔或折边");
                        }
                    }
                    lines.Add(Tuple.Create(u, v, a));
                }
            }
        }

        public static DielineCheckReport Inspect(DielineSpec spec, DielineNet builtNet = null)
        {
            DielineCheckReport report = new DielineCheckReport();
            if (spec == null)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Error, "NULL_SPEC", "", "盒型参数为空"));
                return report;
            }

            DielineNet net = builtNet;
            if (net == null)
            {
                string err;
                if (!DielineNet.TryBuild(spec, out net, out err))
                {
                    report.Issues.Add(new DielineIssue(DielineIssueSeverity.Error, "GEOMETRY_INVALID", "", err ?? "刀线生成失败"));
                    return report;
                }
            }

            DielineDesign design = net.Design;
            DielineStyleId fam = design != null ? design.Family : spec.Style;
            bool isMailer = fam == DielineStyleId.Mailer || fam == DielineStyleId.MailerLock || fam == DielineStyleId.Return;
            bool isCartonOrLock = fam == DielineStyleId.Reverse || fam == DielineStyleId.Straight || fam == DielineStyleId.Lock || fam == DielineStyleId.Hanger || fam == DielineStyleId.Handle || fam == DielineStyleId.Tissue;

            // Production craft checks: water-gap (水口), lock slot width (实体锁槽), double-wall bridge
            if (!spec.EnableRelief && (isMailer || isCartonOrLock))
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "RELIEF_DISABLED", "", "已关闭折耳避位水口，厚纸/瓦楞折盒时侧耳与盖壁可能相互顶死，建议开启水口。"));
            }
            else if (spec.EnableRelief && (isMailer || isCartonOrLock) && spec.Board > 0 && spec.EffectiveReliefGap < spec.Board)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "RELIEF_TOO_NARROW", "",
                    "避位水口宽度（" + DielineNet.FormatMm(spec.EffectiveReliefGap) + " mm）小于纸厚（" + DielineNet.FormatMm(spec.Board) + " mm），作业折盒易卡边，建议设为 ≥ " + DielineNet.FormatMm(Math.Round(spec.Board * 1.5, 1)) + " mm。"));
            }

            if (isMailer && spec.Board > 0 && spec.EffectiveSlotWidth < spec.Board * 1.15)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "SLOT_TOO_NARROW", "",
                    "实体锁槽宽度（" + DielineNet.FormatMm(spec.EffectiveSlotWidth) + " mm）小于 1.15 倍纸厚，插耳插入困难或易撕裂，建议留 0 自动计算或加宽。"));
            }

            if (isMailer && spec.Board > 0 && spec.Slot < Math.Max(2.0, spec.Board * 1.35))
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "BRIDGE_TIGHT", "",
                    "双壁折边间距（" + DielineNet.FormatMm(spec.Slot) + " mm）偏紧，瓦楞回折易爆线，建议设为 ≥ " + DielineNet.FormatMm(Math.Max(2.0, Math.Round(spec.Board * 1.5, 1))) + " mm。"));
            }

            if (design != null && design.IsTubularCarton && spec.W > spec.H + 0.01)
            {
                double recL, recW, recH;
                DielineSpec.ComputeTubularOrientation(spec.L, spec.W, spec.H, 0, out recL, out recW, out recH);
                double landL, landW, landH;
                DielineSpec.ComputeTubularOrientation(spec.L, spec.W, spec.H, 1, out landL, out landW, out landH);

                if (design.IsLockBottomBox)
                {
                    report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "FLAT_LOCK_BOTTOM_ORIENTATION", "",
                        "当前以宽大面（" + DielineNet.FormatMm(spec.L) + "×" + DielineNet.FormatMm(spec.W) + " mm）做锁底面、盒高仅 "
                        + DielineNet.FormatMm(spec.H) + " mm（宽 > 高），底片与上盖高于盒身且显著费纸。常规锁底盒建议切换为小面做底（"
                        + DielineNet.FormatMm(recL) + "×" + DielineNet.FormatMm(recW) + " 做底，高 " + DielineNet.FormatMm(recH) + "）或窄面做底（"
                        + DielineNet.FormatMm(landL) + "×" + DielineNet.FormatMm(landW) + " 做底，高 " + DielineNet.FormatMm(landH) + "）；若需大面开盖，建议改用飞机盒或天地盒。"));
                }
                else
                {
                    report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "FLAT_LOCK_BOTTOM_ORIENTATION", "",
                        "当前开口面宽 W（" + DielineNet.FormatMm(spec.W) + " mm）大于盒高 H（" + DielineNet.FormatMm(spec.H)
                        + " mm），属于非常规扁管盒；常规折叠彩盒建议切为小面开口（" + DielineNet.FormatMm(recL) + "×" + DielineNet.FormatMm(recW)
                        + "，高 " + DielineNet.FormatMm(recH) + " mm）。"));
                }
            }

            if (design != null && design.IsSnapLockBottom && !spec.EffectiveUseDoubleLock && spec.L > spec.W * 3.5)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "WIDE_LOCK_BOTTOM_RATIO", "",
                    "当前锁底面长宽比偏大（" + DielineNet.FormatMm(spec.L) + "×" + DielineNet.FormatMm(spec.W)
                    + " mm，长/宽 > 3.5），手工插扣长舌易偏折，建议将「底部双插」设为「是」。"));
            }

            if (design != null && design.IsHalfPiece)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "HALF_PIECE", "", "半片结构，每盒需制作两片并组合粘合。"));
            }

            if (spec.Board <= 0.35 && Math.Max(spec.L, Math.Max(spec.W, spec.H)) >= 350)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "THIN_BOARD_LARGE_BOX", "", "大尺寸盒型使用薄卡纸（≤ 0.35 mm），建议打样测试承重与挺度。"));
            }

            if (spec.Glue > 0 && spec.Glue < 8 && design != null && design.Id != 76)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "NARROW_GLUE", "", "糊口宽度较窄（< 8 mm），请核对粘盒机或手工上胶工艺要求。"));
            }

            if (net.Width > 1200 || net.Height > 1000)
            {
                report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "LARGE_SHEET", "", "展开幅面较大（" + DielineNet.FormatMm(net.Width) + " × " + DielineNet.FormatMm(net.Height) + " mm），请核对印刷及模切机台最大幅面。"));
            }

            if (spec.WinW > 0 && spec.WinH > 0)
            {
                DielinePart p0 = net.Parts[0];
                double marginX = (p0.Face.Width - spec.WinW) / 2.0 - Math.Abs(spec.OffsetX);
                double marginY = (p0.Face.Height - spec.WinH) / 2.0 - Math.Abs(spec.OffsetY);
                if (Math.Min(marginX, marginY) < 8)
                {
                    report.Issues.Add(new DielineIssue(DielineIssueSeverity.Warning, "WINDOW_MARGIN_TIGHT", p0.Name, "开窗距压痕边余量小于 8 mm，贴窗或模切时易爆边，建议留足边框。"));
                }
            }

            report.Issues.Add(new DielineIssue(DielineIssueSeverity.Info, "SAMPLING_NOTICE", "", DielineCatalog.SamplingDisclaimer));
            return report;
        }
    }
}
