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
        public string Category { get; set; }
        public string ParamName { get; set; }
        public string CurrentValue { get; set; }
        public object SuggestedValue { get; set; }
        public string SuggestedDisplay { get; set; }
        public string Rationale { get; set; }
        public bool AutoFixable { get; set; }

        public DielineIssue()
        {
            Code = "";
            PartName = "";
            Message = "";
            Category = "Craft";
            ParamName = "";
            CurrentValue = "";
            SuggestedDisplay = "";
            Rationale = "";
        }

        public DielineIssue(DielineIssueSeverity severity, string code, string partName, string message)
            : this()
        {
            Severity = severity;
            Code = code ?? "";
            PartName = partName ?? "";
            Message = message ?? "";
        }

        public DielineIssue(
            DielineIssueSeverity severity,
            string code,
            string partName,
            string message,
            string category,
            string paramName,
            string currentValue,
            object suggestedValue,
            string suggestedDisplay,
            string rationale,
            bool autoFixable)
            : this(severity, code, partName, message)
        {
            Category = category ?? "Craft";
            ParamName = paramName ?? "";
            CurrentValue = currentValue ?? "";
            SuggestedValue = suggestedValue;
            SuggestedDisplay = suggestedDisplay ?? "";
            Rationale = rationale ?? "";
            AutoFixable = autoFixable;
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["code"] = Code ?? "";
            d["severity"] = Severity.ToString().ToLowerInvariant();
            d["category"] = Category ?? "Craft";
            d["partName"] = PartName ?? "";
            d["message"] = Message ?? "";
            d["paramName"] = ParamName ?? "";
            d["currentValue"] = CurrentValue ?? "";
            if (SuggestedValue != null)
                d["suggestedValue"] = SuggestedValue;
            else
                d["suggestedValue"] = "";
            d["suggestedDisplay"] = SuggestedDisplay ?? "";
            d["rationale"] = Rationale ?? "";
            d["autoFixable"] = AutoFixable;
            return d;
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

        public List<DielineIssue> GetAutoFixableIssues()
        {
            return Issues
                .Where(i => i.Severity == DielineIssueSeverity.Warning && i.AutoFixable && !string.IsNullOrEmpty(i.ParamName) && i.SuggestedValue != null)
                .ToList();
        }

        public Dictionary<string, object> BuildAutoFixArgs()
        {
            return BuildAutoFixArgs(false, false);
        }

        public Dictionary<string, object> BuildAutoFixArgs(bool includeMaterial, bool includeOrientation)
        {
            Dictionary<string, object> patch = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Issues.Count; i++)
            {
                DielineIssue iss = Issues[i];
                if (iss.Severity != DielineIssueSeverity.Warning || string.IsNullOrEmpty(iss.ParamName) || iss.SuggestedValue == null)
                    continue;
                bool isMat = string.Equals(iss.Category, "Material", StringComparison.OrdinalIgnoreCase);
                bool isOrient = string.Equals(iss.Category, "Orientation", StringComparison.OrdinalIgnoreCase);
                if (iss.AutoFixable || (includeMaterial && isMat) || (includeOrientation && isOrient))
                {
                    if (!patch.ContainsKey(iss.ParamName))
                        patch[iss.ParamName] = iss.SuggestedValue;
                }
            }
            return patch;
        }

        public List<Dictionary<string, object>> ToIssueDictionaries(bool includeInfo = false)
        {
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            for (int i = 0; i < Issues.Count; i++)
            {
                DielineIssue iss = Issues[i];
                if (!includeInfo && iss.Severity == DielineIssueSeverity.Info)
                    continue;
                if (string.Equals(iss.Code, "SAMPLING_NOTICE", StringComparison.Ordinal))
                    continue;
                list.Add(iss.ToDictionary());
            }
            return list;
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
            DielineBoxProfile profile = design != null ? design.Profile : null;
            bool isMailer = fam == DielineStyleId.Mailer || fam == DielineStyleId.MailerLock || fam == DielineStyleId.Return;
            bool isCartonOrLock = fam == DielineStyleId.Reverse || fam == DielineStyleId.Straight || fam == DielineStyleId.Lock || fam == DielineStyleId.Hanger || fam == DielineStyleId.Handle || fam == DielineStyleId.Tissue;
            bool hasDoubleWall = design != null ? design.HasDoubleWallRollOver : isMailer;

            // 1. Production craft checks: water-gap (水口), lock slot width (实体锁槽), double-wall bridge
            if (!spec.EnableRelief && (isMailer || isCartonOrLock))
            {
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Warning, "RELIEF_DISABLED", "",
                    "已关闭折耳避位水口，厚纸/瓦楞折盒时侧耳与盖壁可能相互顶死，建议开启水口。",
                    "Craft", "enableRelief", "false", true, "开启水口（自动计算）",
                    "避位水口可释放折耳与折痕交汇处的纸厚堆叠，避免瓦楞或厚卡顶死爆角", true));
            }
            else if (spec.EnableRelief && (isMailer || isCartonOrLock) && spec.Board > 0 && spec.EffectiveReliefGap < spec.Board)
            {
                double recRelief = DielineSpec.ComputeAutoReliefGap(spec.Board);
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Warning, "RELIEF_TOO_NARROW", "",
                    "避位水口宽度（" + DielineNet.FormatMm(spec.EffectiveReliefGap) + " mm）小于纸厚（" + DielineNet.FormatMm(spec.Board) + " mm），作业折盒易卡边，建议设为 ≥ " + DielineNet.FormatMm(recRelief) + " mm。",
                    "Craft", "reliefGap", DielineNet.FormatMm(spec.EffectiveReliefGap) + " mm", recRelief, DielineNet.FormatMm(recRelief) + " mm（自动）",
                    "水口需 ≥ 纸厚（建议 1.5 倍纸厚）才能为折叠侧翼让位", true));
            }

            if (isMailer && hasDoubleWall && spec.Board > 0 && spec.EffectiveSlotWidth < spec.Board * 1.15)
            {
                double recSlotW = DielineSpec.ComputeAutoSlotWidth(spec.Board);
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Warning, "SLOT_TOO_NARROW", "",
                    "实体锁槽宽度（" + DielineNet.FormatMm(spec.EffectiveSlotWidth) + " mm）小于 1.15 倍纸厚，插耳插入困难或易撕裂，建议留 0 自动计算或加宽至 " + DielineNet.FormatMm(recSlotW) + " mm。",
                    "Craft", "slotWidth", DielineNet.FormatMm(spec.EffectiveSlotWidth) + " mm", recSlotW, DielineNet.FormatMm(recSlotW) + " mm",
                    "瓦楞实体锁槽宽需至少为 1.15×纸厚（建议 1.4×纸厚+0.6mm）以防插脚撑裂", true));
            }

            if (isMailer && hasDoubleWall && spec.Board > 0)
            {
                double delta = spec.Basis == 1 ? spec.Board : (spec.Basis == 2 ? -spec.Board : 0.0);
                double effH = Math.Max(10.0, spec.H + delta);
                double bridgeIn = DielineSpec.ResolveMailerBridgeInput(spec.Slot, spec.Gap, spec.Board, effH);
                double minRecBridge = Math.Max(2.0, Math.Round(spec.Board * 1.5, 1));
                if (bridgeIn < Math.Max(2.0, spec.Board * 1.35))
                {
                    double safeBridge = Math.Min(Math.Round(effH * 0.40, 1), minRecBridge);
                    if (safeBridge >= spec.Board)
                    {
                        report.Issues.Add(new DielineIssue(
                            DielineIssueSeverity.Warning, "BRIDGE_TIGHT", "",
                            "双壁折边间距（" + DielineNet.FormatMm(bridgeIn) + " mm）偏紧，瓦楞回折易爆线，建议设为 ≥ " + DielineNet.FormatMm(safeBridge) + " mm。",
                            "Craft", "slot", DielineNet.FormatMm(bridgeIn) + " mm", safeBridge, DielineNet.FormatMm(safeBridge) + " mm",
                            "双折背脊宽度需预留 ≥ 1.5 倍纸厚，否则瓦楞 180° 回折外层易爆裂", true));
                    }
                }
            }

            // 2. Tubular & lock-bottom orientation + double-lock checks
            if (design != null && design.IsTubularCarton && spec.W > spec.H + 0.01)
            {
                double recL, recW, recH;
                DielineSpec.ComputeTubularOrientation(spec.L, spec.W, spec.H, 0, out recL, out recW, out recH);
                double landL, landW, landH;
                DielineSpec.ComputeTubularOrientation(spec.L, spec.W, spec.H, 1, out landL, out landW, out landH);

                if (design.IsLockBottomBox)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "FLAT_LOCK_BOTTOM_ORIENTATION", "",
                        "当前以宽大面（" + DielineNet.FormatMm(spec.L) + "×" + DielineNet.FormatMm(spec.W) + " mm）做锁底面、盒高仅 "
                        + DielineNet.FormatMm(spec.H) + " mm（宽 > 高），底片与上盖高于盒身且显著费纸。常规锁底盒建议切换为小面做底（"
                        + DielineNet.FormatMm(recL) + "×" + DielineNet.FormatMm(recW) + " 做底，高 " + DielineNet.FormatMm(recH) + "）或窄面做底（"
                        + DielineNet.FormatMm(landL) + "×" + DielineNet.FormatMm(landW) + " 做底，高 " + DielineNet.FormatMm(landH) + "）；若需大面开盖，建议改用飞机盒或天地盒。",
                        "Orientation", "bottomOrientation", "flat (" + DielineNet.FormatMm(spec.L) + "×" + DielineNet.FormatMm(spec.W) + " 做底)",
                        "standing", "小面做底（" + DielineNet.FormatMm(recL) + "×" + DielineNet.FormatMm(recW) + "×" + DielineNet.FormatMm(recH) + " mm）",
                        "锁底面过宽会导致底片高出盒身且展开大幅费纸，改小面立式锁底更省纸更稳", false));
                }
                else
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "FLAT_LOCK_BOTTOM_ORIENTATION", "",
                        "当前开口面宽 W（" + DielineNet.FormatMm(spec.W) + " mm）大于盒高 H（" + DielineNet.FormatMm(spec.H)
                        + " mm），属于非常规扁管盒；常规折叠彩盒建议切为小面开口（" + DielineNet.FormatMm(recL) + "×" + DielineNet.FormatMm(recW)
                        + "，高 " + DielineNet.FormatMm(recH) + " mm）。",
                        "Orientation", "bottomOrientation", "flat",
                        "standing", "小面开口（" + DielineNet.FormatMm(recL) + "×" + DielineNet.FormatMm(recW) + "×" + DielineNet.FormatMm(recH) + " mm）",
                        "管式折叠彩盒通常取较小面开口以节省上下摇盖用纸", false));
                }
            }

            if (design != null && design.IsSnapLockBottom && !spec.EffectiveUseDoubleLock && spec.L > spec.W * 3.5)
            {
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Warning, "WIDE_LOCK_BOTTOM_RATIO", "",
                    "当前锁底面长宽比偏大（" + DielineNet.FormatMm(spec.L) + "×" + DielineNet.FormatMm(spec.W)
                    + " mm，长/宽 > 3.5），手工插扣长舌易偏折，建议将「底部双插」设为「是」。",
                    "Structure", "bottomDoubleLock", spec.BottomDoubleLock.ToString(), 1, "开启底部双插（bottomDoubleLock=1）",
                    "窄长锁底面单长舌易弯折卡顿，双插脚分别咬合两侧卡翼更稳固", true));
            }

            if (design != null && design.IsSnapLockBottom && spec.FootW > 0)
            {
                double sideDepth = DielineSpec.ComputeSnapLockSideDepth(spec.L, spec.W);
                if (spec.FootW < Math.Max(6.0, sideDepth * 0.25))
                {
                    double recFootW = DielineSpec.ComputeAutoFootW(spec.L, spec.W);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "SNAP_LOCK_WEAK_ENGAGEMENT", "",
                        "锁底插脚宽（" + DielineNet.FormatMm(spec.FootW) + " mm）咬合量偏小，承重时易滑脱，建议增至 " + DielineNet.FormatMm(recFootW) + " mm。",
                        "Structure", "footW", DielineNet.FormatMm(spec.FootW) + " mm", recFootW, DielineNet.FormatMm(recFootW) + " mm",
                        "1-2-3 锁底插脚需充分咬合在两侧卡翼后方，过窄易受重力弹开", true));
                }
            }

            // 3. Mailer flap physical closure interference checks
            if (isMailer)
            {
                if (spec.FoldFlap > 0 && spec.FoldFlap > spec.H + 0.5)
                {
                    double recFold = Math.Round(Math.Max(12.0, spec.H - Math.Max(spec.Board, 0.8)), 1);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "MAILER_FLAP_INTERFERENCE", "",
                        "飞机盒折边高度（" + DielineNet.FormatMm(spec.FoldFlap) + " mm）大于盒高（" + DielineNet.FormatMm(spec.H) + " mm），回折内侧壁会顶住盒底无法平整合拢，建议调至 " + DielineNet.FormatMm(recFold) + " mm。",
                        "Structure", "foldFlap", DielineNet.FormatMm(spec.FoldFlap) + " mm", recFold, DielineNet.FormatMm(recFold) + " mm",
                        "回折内侧壁高度应略小于盒高（约 H - 纸厚）才能落入底锁槽", true));
                }
                if (spec.LidEar > 0 && spec.LidEar > spec.H + 0.5)
                {
                    double recLidEar = Math.Round(Math.Max(12.0, spec.H - Math.Max(spec.Board, 1.0)), 1);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "MAILER_FLAP_INTERFERENCE", "",
                        "飞机盒盖耳宽度（" + DielineNet.FormatMm(spec.LidEar) + " mm）超过盒高（" + DielineNet.FormatMm(spec.H) + " mm），合盖时会顶底拱起，建议调至 " + DielineNet.FormatMm(recLidEar) + " mm。",
                        "Structure", "lidEar", DielineNet.FormatMm(spec.LidEar) + " mm", recLidEar, DielineNet.FormatMm(recLidEar) + " mm",
                        "盖耳需插入侧壁内侧，宽度不能超过内盒高度", true));
                }
            }

            // 4. Folding carton tuck proportion checks
            bool isTuckCarton = design != null && (fam == DielineStyleId.Reverse || fam == DielineStyleId.Straight || fam == DielineStyleId.Lock || fam == DielineStyleId.Hanger)
                && design.Id != 71 && design.Id != 72;
            if (isTuckCarton && spec.H >= 40 && spec.W >= 25)
            {
                if (spec.Tuck < 10.0)
                {
                    double recTuck = Math.Round(Math.Min(Math.Max(12.0, spec.W * 0.28), spec.H * 0.35), 1);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "TUCK_PROPORTION_RISK", "",
                        "插舌深度（" + DielineNet.FormatMm(spec.Tuck) + " mm）偏短，合盖后易松脱弹开，建议设为 " + DielineNet.FormatMm(recTuck) + " mm。",
                        "Structure", "tuck", DielineNet.FormatMm(spec.Tuck) + " mm", recTuck, DielineNet.FormatMm(recTuck) + " mm",
                        "常规彩盒插舌深度建议 12–22 mm，保证足够摩擦阻尼", true));
                }
                else if (spec.Tuck > Math.Min(spec.W * 0.85, spec.H * 0.45))
                {
                    double recTuck = Math.Round(Math.Max(10.0, Math.Min(spec.W * 0.55, spec.H * 0.35)), 1);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "TUCK_PROPORTION_RISK", "",
                        "插舌深度（" + DielineNet.FormatMm(spec.Tuck) + " mm）相对盒宽/盒高偏长，手工插盖困难且可能顶住内物，建议调至 " + DielineNet.FormatMm(recTuck) + " mm。",
                        "Structure", "tuck", DielineNet.FormatMm(spec.Tuck) + " mm", recTuck, DielineNet.FormatMm(recTuck) + " mm",
                        "插舌过深会增加插入阻力并占用盒内有效空间", true));
                }
            }

            // 5. Material / Board thickness vs Box Family & Size checks
            double minDim = Math.Min(spec.L, Math.Min(spec.W, (design != null && design.SupportsHeight) ? spec.H : spec.W));
            double maxDim = Math.Max(spec.L, Math.Max(spec.W, (design != null && design.SupportsHeight) ? spec.H : spec.W));
            if (design != null && profile != null)
            {
                if ((isMailer || fam == DielineStyleId.Case || fam == DielineStyleId.HalfCase) && spec.Board <= 0.55)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "MATERIAL_BOX_MISMATCH", "",
                        design.Name + "属于瓦楞抗压结构，当前纸厚仅 " + DielineNet.FormatMm(spec.Board) + " mm（薄卡），抗压与锁槽强度不足，建议换用 " + profile.RecommendedMaterialName + "（" + DielineNet.FormatMm(profile.DefaultBoardMm) + " mm）。",
                        "Material", "thickness", DielineNet.FormatMm(spec.Board) + " mm", profile.DefaultBoardMm, profile.RecommendedMaterialName + " (" + DielineNet.FormatMm(profile.DefaultBoardMm) + " mm)",
                        "飞机盒与外箱依赖瓦楞挺度形成双壁锁合，薄卡纸难以卡牢且易压扁", false));
                }
                else if (profile.IsRigidGift && (design.Id == 37 || design.Id == 38 || design.Id == 39) && spec.Board < 1.0)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "MATERIAL_BOX_MISMATCH", "",
                        design.Name + "通常使用 1.5–2.5 mm 灰板成型，当前纸厚 " + DielineNet.FormatMm(spec.Board) + " mm 偏薄，建议调至 2.0 mm（灰板）。",
                        "Material", "thickness", DielineNet.FormatMm(spec.Board) + " mm", 2.0, "灰板 2.0 mm",
                        "天地盖/书型硬盒需依靠灰板厚度保持挺度与配盖手感", false));
                }
                else if ((design.Id >= 1 && design.Id <= 3 || fam == DielineStyleId.Bag) && spec.Board >= 1.5)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "MATERIAL_BOX_MISMATCH", "",
                        design.Name + "为薄卡折叠结构，使用 " + DielineNet.FormatMm(spec.Board) + " mm 瓦楞/厚板折弯易爆线；建议换用 0.5 mm 厚卡或改选厚卡/瓦楞盒型（如 HX4、HX7 或 N15）。",
                        "Material", "thickness", DielineNet.FormatMm(spec.Board) + " mm", 0.5, "厚卡 0.5 mm",
                        "薄卡结构压痕补偿与折耳退让面向 0.3–0.6 mm 卡纸，厚瓦楞易开裂", false));
                }
                else if (minDim < 45 && spec.Board >= 1.5)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "MATERIAL_BOX_MISMATCH", "",
                        "盒体最小边仅 " + DielineNet.FormatMm(minDim) + " mm 却搭配 " + DielineNet.FormatMm(spec.Board) + " mm 厚纸板，小跨度折弯易爆裂且内空缩水严重，建议改用 0.35–0.5 mm 白卡/厚卡。",
                        "Material", "thickness", DielineNet.FormatMm(spec.Board) + " mm", 0.5, "厚卡 0.5 mm",
                        "小尺寸盒体纸厚占比过高会影响折弯成型精度与可用内空", false));
                }
            }

            if (spec.Board <= 0.35 && maxDim >= 350)
            {
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Warning, "THIN_BOARD_LARGE_BOX", "",
                    "大尺寸盒型（最大边 " + DielineNet.FormatMm(maxDim) + " mm）使用薄卡纸（≤ 0.35 mm），挺度与承重偏弱，建议升级至 ≥ 0.5 mm 厚卡或 1.5 mm E瓦。",
                    "Material", "thickness", DielineNet.FormatMm(spec.Board) + " mm", 1.2, "350对裱 1.2 mm（或 E瓦 1.5 mm）",
                    "大跨度薄卡纸表面易塌陷变形，需打样测试承重与挺度", false));
            }

            // 6. Rigid LidBase / Drawer / Book clearance & lid depth checks
            if (design != null && (design.Id == 39 || design.Id == 213 || design.Id == 37 || design.Id == 38 || design.Id == 202))
            {
                if (spec.Gap < 0.3 || spec.Gap > 3.0)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "LID_GAP_RISK", "",
                        "单边配合间隙（" + DielineNet.FormatMm(spec.Gap) + " mm）" + (spec.Gap < 0.3 ? "过紧，裱纸后上盖/抽屉可能套不进" : "过松，上盖/抽屉易滑脱晃动") + "，常规建议 0.6–1.2 mm。",
                        "Structure", "gap", DielineNet.FormatMm(spec.Gap) + " mm", 0.8, "0.8 mm",
                        "裱糊面纸厚度与灰板公差通常需要 0.6–1.2 mm 单边阻尼间隙", true));
                }
                if ((design.Id == 39 || design.Id == 213) && spec.Lid > 0 && spec.Lid < Math.Max(12.0, spec.H * 0.25))
                {
                    double recLid = Math.Round(spec.H * 0.6, 1);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "LID_TOO_SHALLOW", "",
                        "天地盒盖深（" + DielineNet.FormatMm(spec.Lid) + " mm）相对盒高偏浅，易歪斜脱落，建议设为 " + DielineNet.FormatMm(recLid) + " mm（盒高 60%）。",
                        "Structure", "lid", DielineNet.FormatMm(spec.Lid) + " mm", recLid, DielineNet.FormatMm(recLid) + " mm",
                        "浅盖缺乏侧壁导向阻尼，搬运时容易松盖", true));
                }
            }

            // 7. Handle tear-resistance & ergonomics
            if (design != null && (fam == DielineStyleId.Handle || design.Id == 220))
            {
                if (spec.Hole > 0 && spec.Hole < 55.0 && spec.L >= 100)
                {
                    double recHole = Math.Round(Math.Min(spec.L * 0.55, 80.0), 1);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "HANDLE_TEAR_RISK", "",
                        "提手孔宽（" + DielineNet.FormatMm(spec.Hole) + " mm）偏窄，成人四指伸入不便，建议设至 70–90 mm（推荐 " + DielineNet.FormatMm(recHole) + " mm）。",
                        "Structure", "hole", DielineNet.FormatMm(spec.Hole) + " mm", recHole, DielineNet.FormatMm(recHole) + " mm",
                        "人机工学四指提手孔宽通常需 70–90 mm，避免勒手与受力集中", true));
                }
                if (spec.Board < 0.45)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "HANDLE_TEAR_RISK", "",
                        "手提盒使用薄卡（" + DielineNet.FormatMm(spec.Board) + " mm）承重时提手孔处易撕裂，建议至少使用 0.5 mm 厚卡或 1.2–1.5 mm 对裱/E瓦。",
                        "Material", "thickness", DielineNet.FormatMm(spec.Board) + " mm", 1.2, "350对裱 1.2 mm",
                        "提手孔边缘承受全部产品重力，纸板抗撕裂强度要求高", false));
                }
            }

            // 8. Half-piece, Glue flap, Large sheet, Window margin & duplicate window checks
            if (design != null && design.IsHalfPiece)
            {
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Warning, "HALF_PIECE", "",
                    "半片结构，每盒需制作两片并组合粘合。",
                    "Structure", "", "", null, "", "大尺寸拼片工艺提醒", false));
            }

            if (design != null && design.HasGlueFlap && spec.Glue > 0 && spec.Glue < 8 && design.Id != 76)
            {
                double recGlue = Math.Round(Math.Min(12.0, Math.Max(8.0, Math.Min(spec.L, spec.W) * 0.35)), 1);
                if (recGlue >= 8.0 && recGlue < Math.Min(spec.L, spec.W))
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "NARROW_GLUE", "",
                        "糊口宽度较窄（" + DielineNet.FormatMm(spec.Glue) + " mm < 8 mm），请核对粘盒机或手工上胶工艺要求，建议增至 ≥ " + DielineNet.FormatMm(recGlue) + " mm。",
                        "Craft", "glue", DielineNet.FormatMm(spec.Glue) + " mm", recGlue, DielineNet.FormatMm(recGlue) + " mm",
                        "糊口窄于 8 mm 易造成脱胶或胶水溢入盒内", true));
                }
                else
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "NARROW_GLUE", "",
                        "糊口宽度较窄（< 8 mm），请核对粘盒机或手工上胶工艺要求。",
                        "Craft", "glue", DielineNet.FormatMm(spec.Glue) + " mm", null, "",
                        "小盒受面宽限制糊口较窄，建议选用快干强力胶", false));
                }
            }

            if (net.Width > 1200 || net.Height > 1000)
            {
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Warning, "LARGE_SHEET", "",
                    "展开幅面较大（" + DielineNet.FormatMm(net.Width) + " × " + DielineNet.FormatMm(net.Height) + " mm），请核对印刷及模切机台最大幅面（超全开机台可考虑半片拼合款如 HX32）。",
                    "Sheet", "", DielineNet.FormatMm(net.Width) + "×" + DielineNet.FormatMm(net.Height) + " mm", null, "",
                    "常规全开模切机幅面约 1050–1200 mm，超宽需分片或更换大机台", false));
            }

            if (spec.WinW > 0 && spec.WinH > 0)
            {
                DielinePart p0 = net.Parts[0];
                Rect wf = (!p0.WindowFace.IsEmpty && p0.WindowFace.Width > 0 && p0.WindowFace.Height > 0) ? p0.WindowFace : p0.Face;
                double reqMargin = Math.Max(8.0, Math.Round(spec.Board * 3.0 + 6.0, 1));
                double marginX = (wf.Width - spec.WinW) / 2.0 - Math.Abs(spec.OffsetX);
                double marginY = (wf.Height - spec.WinH) / 2.0 - Math.Abs(spec.OffsetY);
                if (Math.Min(marginX, marginY) < reqMargin)
                {
                    bool fixX = marginX <= marginY;
                    string fixParam = fixX ? "winW" : "winH";
                    double safeVal = fixX
                        ? Math.Round(Math.Max(10.0, wf.Width - 2.0 * (reqMargin + Math.Abs(spec.OffsetX))), 1)
                        : Math.Round(Math.Max(10.0, wf.Height - 2.0 * (reqMargin + Math.Abs(spec.OffsetY))), 1);
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "WINDOW_MARGIN_TIGHT", p0.Name,
                        "开窗距压痕边余量仅 " + DielineNet.FormatMm(Math.Min(marginX, marginY)) + " mm（小于安全边框 " + DielineNet.FormatMm(reqMargin) + " mm），贴窗或模切时易爆边，建议将" + (fixX ? "窗宽" : "窗高") + "缩至 ≤ " + DielineNet.FormatMm(safeVal) + " mm。",
                        "Window", fixParam, DielineNet.FormatMm(fixX ? spec.WinW : spec.WinH) + " mm",
                        safeVal, (fixX ? "窗宽 " : "窗高 ") + DielineNet.FormatMm(safeVal) + " mm",
                        "贴透明 PET 窗膜需留足边框承托与上胶位，过窄易断边", safeVal >= 10.0));
                }

                if (design != null && design.HasBuiltInWindow)
                {
                    report.Issues.Add(new DielineIssue(
                        DielineIssueSeverity.Warning, "WINDOW_DUPLICATE_CONFLICT", p0.Name,
                        design.Name + "已自带固定视窗，同时开启自定义矩形开窗会产生重复开孔，建议关闭自定义开窗（window=false）或改选通用盒型开窗。",
                        "Window", "window", "true", false, "关闭自定义开窗",
                        "避免双窗叠加削弱盒面结构强度", false));
                }
            }

            // 9. Informative engineering advisories (Info severity — never inflates WarningCount)
            if (spec.Board >= 1.5 && spec.Basis == 0)
            {
                double inL, inW, inH, cL, cW, cH, outL, outW, outH;
                spec.ComputeDimensionEnvelope(out inL, out inW, out inH, out cL, out cW, out cH, out outL, out outW, out outH);
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Info, "CENTERLINE_THICK_BOARD_INFO", "",
                    "当前按压线中心尺寸建图，厚板（" + DielineNet.FormatMm(spec.Board) + " mm）实际可用内空约 "
                    + DielineNet.FormatMm(inL) + "×" + DielineNet.FormatMm(inW) + "×" + DielineNet.FormatMm(inH)
                    + " mm，外径约 " + DielineNet.FormatMm(outL) + "×" + DielineNet.FormatMm(outW) + "×" + DielineNet.FormatMm(outH)
                    + " mm；如按实物精确装箱，建议切换「内尺寸（basis=1）」。",
                    "Geometry", "basis", "0（压线中心）", 1, "内尺寸（basis=1）",
                    "瓦楞/灰板厚度会占用内空，按产品尺寸建模推荐用内尺寸基准", false));
            }

            if (hasDoubleWall && spec.Board >= 1.5 && !spec.EnableReverseCrease)
            {
                report.Issues.Add(new DielineIssue(
                    DielineIssueSeverity.Info, "REVERSE_CREASE_ADVISORY", "",
                    "厚瓦楞双壁回折结构建议按需开启「反压线（enableReverseCrease=true）」以减轻内折边爆线。",
                    "Craft", "enableReverseCrease", "false", true, "开启紫色反压线图层",
                    "双壁回折处为 180° 反向弯折，工厂常配反压线刀模", false));
            }

            report.Issues.Add(new DielineIssue(DielineIssueSeverity.Info, "SAMPLING_NOTICE", "", DielineCatalog.SamplingDisclaimer));
            return report;
        }
    }
}
