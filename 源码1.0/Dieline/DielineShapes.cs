using System;
using System.Globalization;
using System.Linq;
using System.Windows;

namespace Toolbox.Dieline
{
    public sealed partial class DielineNet
    {
        private readonly int id;

        // =====================================================================
        // Factory-Standard Corrugated Mailer Series (N15..N22, IDs 215..222)
        // SLQMF-caliber structural variables + real factory water-gaps & oblong slots:
        //   - SlotWidth (开槽), Gap/Slot (背脊/双折间距), FoldFlap (折边),
        //     TabH (凸A), TabW (凸B), SideEar (侧耳), LidEar (盖耳), Bevel (斜距),
        //     ReliefGap (水口), ReverseCrease (反压线)
        //   - Emits exact DielineAnnotation callouts & highlight paths for every feature!
        // =====================================================================
        private void FactoryMailer()
        {
            double minBridge = Math.Max(2.0, Math.Round(t * 1.5, 2));
            double rawBridge = DielineSpec.ResolveMailerBridgeInput(s.Slot, s.Gap, t, h);
            double bridge = Math.Max(rawBridge, minBridge);
            Check(rawBridge >= t && rawBridge > 0 && rawBridge < h * 0.45, "折边间距需大于 0、不小于纸厚且小于盒高的 45%");
            Check(w >= Math.Max(60, 6 * t + 20) && l >= Math.Max(80, 6 * t + 30), "厂用飞机盒需长 ≥ 80 mm、宽 ≥ 60 mm");
            Check(h >= 24, "厂用飞机盒高度需至少 24 mm");
            Check(s.Radius <= Math.Min(h * 0.65, w * 0.25), "圆角过大，请减小");

            // Validate SLQMF structural variables when explicitly specified
            Check(s.FoldFlap == 0 || (s.FoldFlap >= 10 && s.FoldFlap <= h * 1.5), "折边高度需在 10 mm 至盒高 150% 之间");
            Check(s.TabH == 0 || (s.TabH >= 1.0 && s.TabH <= 18.0), "凸A（锁扣凸出高）需在 1 至 18 mm 之间");
            Check(s.TabW == 0 || (s.TabW >= 12.0 && s.TabW <= w * 0.72), "凸B（锁扣凸出宽）需在 12 mm 至盒宽 72% 之间");
            Check(s.LidEar == 0 || (s.LidEar >= 10.0 && s.LidEar <= h * 1.5), "盖耳宽度需在 10 mm 至盒高 150% 之间");
            Check(s.Bevel == 0 || (s.Bevel >= 2.0 && s.Bevel <= w * 0.35), "斜距需在 2 mm 至盒宽 35% 之间");

            // Water-gap (水口) & true oblong lock slot width (开槽 / 实体锁槽)
            double wg = reliefGap > 0 ? Math.Min(Math.Max(reliefGap, 1.2), Math.Min(h * 0.14, w * 0.06)) : 0;
            double sw = Math.Min(Math.Max(slotWidth, Math.Max(1.8, t * 1.2 + 0.5)), Math.Min(h * 0.22, w * 0.08));
            double ear = s.SideEar > 0 ? s.SideEar : (s.Ear == 0 ? Math.Min(h * 0.85, w * 0.40) : s.Ear);
            Check(ear >= 10 && ear <= w * 0.46 && ear > bridge * 0.5, "侧耳须在 10 mm 至盒宽 46% 之间且大于折边间距一半");

            // Variant flags
            bool isN15FactoryStandard = (id == 215);
            bool isN16TripleHeavy = (id == 216);
            bool isN17TwinEarFrontLock = (id == 217);
            bool isN18NoTapeSelfLock = (id == 218);
            bool isN19HollowCushion = (id == 219);
            bool isN20CarryHandle = (id == 220);
            bool isN21AntiPopExterior = (id == 221);
            bool isN22EasyReturnZipper = (id == 222);

            bool hasFrontRollOver = isN15FactoryStandard || isN16TripleHeavy || isN18NoTapeSelfLock || isN20CarryHandle || isN22EasyReturnZipper;
            bool hasCenterFrontTab = isN15FactoryStandard || isN16TripleHeavy || isN18NoTapeSelfLock || isN22EasyReturnZipper;
            bool hasTwinFrontTabs = isN17TwinEarFrontLock || isN21AntiPopExterior;
            bool hasHollowSideWall = isN19HollowCushion;

            // SLQMF FoldFlap (折边), TabH (凸A), TabW (凸B), LidEar (盖耳), Bevel (斜距)
            double foldFlapH = s.FoldFlap > 0 ? s.FoldFlap : (h - Math.Max(t * 0.8, 0.8));
            double yFrontInnerTop = -h - bridge - (s.FoldFlap > 0 ? s.FoldFlap : (h - Math.Max(t, 1.0)));
            double yFrontBridge = -h - bridge;
            double yFrontTop = -h;
            double yBottomTop = 0;
            double yBottomBot = w;
            double yBackBot = w + h;
            double yLidBot = w + h + w;
            double yTuckBot = w + h + w + h;

            // Side-wall horizontal coordinates
            double sideWallW = h;
            double sideBridgeW = hasHollowSideWall ? Math.Max(12.0, Math.Min(l * 0.08, h * 0.45)) : bridge;
            double sideInnerW = foldFlapH;
            double sideExt = sideWallW + sideBridgeW + sideInnerW;
            double sideLip = s.TabH > 0 ? s.TabH : Math.Max(2.0, Math.Min(6.0, t * 1.8));
            double sideTaper = Math.Min(w * 0.08, Math.Max(2.5, h * 0.08));

            // Twin floor lock slot span along side walls (vertical oblong slots on bottom panel)
            double floorSlotLen = s.TabW > 0
                ? Math.Min(s.TabW, isN16TripleHeavy ? w * 0.30 : w * 0.68)
                : (isN16TripleHeavy ? w * 0.24 : w * 0.36);
            double floorSlotA = (w - floorSlotLen) * 0.5;
            double floorSlotB = w - floorSlotA;
            double floorSlotInset = Math.Max(sw * 0.65, 2.0);

            // Front roll-over & lock geometry
            double frontTaper = Math.Min(l * 0.04, Math.Max(3.0, h * 0.12));
            double frontLip = s.TabH > 0 ? Math.Min(s.TabH, 8.0) : Math.Max(1.8, Math.Min(4.5, t * 1.4));
            double frontSlotW = Math.Min(l * 0.15, Math.Max(14.0, l * 0.12));
            double frontSlotInsetX = l * 0.14;

            // Tuck flap bottom center lock tab
            double tuckTabW = Math.Min(l * 0.26, Math.Max(26.0, s.Tuck * 2.2));
            double tuckTabDepth = Math.Min(Math.Max(7.0, s.Tuck * 0.38), h * 0.42);
            double tuckTabRad = Math.Min(3.5, tuckTabDepth * 0.45);
            double tuckEarLen = Math.Min(h * 0.92, ear * 1.05);

            // Lid dust wings (盖耳 & 斜距)
            double wingWidth = s.LidEar > 0 ? s.LidEar : Math.Min(h * 0.95, Math.Max(h - Math.Max(t, 1.0), 16.0));
            double wingLeadIn = s.Bevel > 0 ? Math.Min(s.Bevel, w * 0.32) : Math.Min(w * 0.10, Math.Max(4.0, h * 0.16));
            double wingRad = Math.Min(Math.Max(s.Radius, 6.0), Math.Min(wingWidth * 0.42, Math.Max(2.0, (w - 2 * wingLeadIn) * 0.35)));

            string partName = Design != null ? Design.Name : "厂用飞机盒";
            DielinePart p = new DielinePart(partName, 0, 0, l, w);
            // Display windows on factory mailers belong on the top lid panel (avoiding front bottom lock tongue collisions)
            double lidWinInsetX = isN21AntiPopExterior ? (Math.Max(10.0, l * 0.06) + sw + 2.0) : 0.0;
            p.WindowFace = new Rect(lidWinInsetX, yBackBot, Math.Max(10.0, l - 2.0 * lidWinInsetX), w);

            // =================================================================
            // 1. TOP EDGE (Front Roll-Over Inner Wall OR Direct Front Wall Top)
            // =================================================================
            double frontSlotGap = Math.Max(wg, 1.5);
            if (hasFrontRollOver)
            {
                double xL1 = frontSlotInsetX;
                double xL2 = frontSlotInsetX + frontSlotW;
                double xR1 = l - frontSlotInsetX - frontSlotW;
                double xR2 = l - frontSlotInsetX;

                p.Edge.P(0, yFrontTop);
                p.Edge.P(frontSlotGap, yFrontTop);
                p.Edge.P(frontSlotGap, yFrontBridge);
                p.Edge.P(frontTaper, yFrontInnerTop);
                p.Edge.P(xL1, yFrontInnerTop);
                p.Edge.P(xL1 + 1.5, yFrontInnerTop - frontLip);
                p.Edge.P(xL2 - 1.5, yFrontInnerTop - frontLip);
                p.Edge.P(xL2, yFrontInnerTop);
                p.Edge.P(xR1, yFrontInnerTop);
                p.Edge.P(xR1 + 1.5, yFrontInnerTop - frontLip);
                p.Edge.P(xR2 - 1.5, yFrontInnerTop - frontLip);
                p.Edge.P(xR2, yFrontInnerTop);
                p.Edge.P(l - frontTaper, yFrontInnerTop);
                p.Edge.P(l - frontSlotGap, yFrontBridge);
                p.Edge.P(l - frontSlotGap, yFrontTop);
                p.Edge.P(l, yFrontTop);

                p.Fold(frontSlotGap, yFrontTop, l - frontSlotGap, yFrontTop);
                p.FoldOrReverse(reverseCrease, frontSlotGap, yFrontBridge, l - frontSlotGap, yFrontBridge);

                double hSlotY = -sw * 0.5;
                p.OblongSlot(xL1 - 1.0, hSlotY, frontSlotW + 2.0, sw);
                p.OblongSlot(xR1 - 1.0, hSlotY, frontSlotW + 2.0, sw);

                if (hasCenterFrontTab)
                {
                    double maxCenterW = Math.Max(10.0, (xR1 - xL2) - 8.0);
                    double cTabW = Math.Min(maxCenterW, Math.Min(l * 0.14, Math.Max(18.0, t * 12)));
                    double cTabH = Math.Min(h * 0.42, Math.Max(14.0, w * 0.11));
                    double cx1 = (l - cTabW) * 0.5;
                    double cx2 = (l + cTabW) * 0.5;
                    double uH = Math.Min(h * 0.28, Math.Max(9.0, cTabH * 0.55));
                    double uR = Math.Min(uH * 0.65, cTabW * 0.25);

                    double uTop = -uH - sw;
                    double uBot = -sw * 0.5;
                    if (uTop > yFrontTop + 4.0)
                    {
                        DielinePath uCut = new DielinePath();
                        uCut.P(cx1, uBot);
                        uCut.Arc(cx1 + uR, uTop + uR, uR, Pi, Pi * 1.5);
                        uCut.Arc(cx2 - uR, uTop + uR, uR, -Pi / 2, 0);
                        uCut.P(cx2, uBot);
                        p.Cuts.Add(uCut);
                    }

                    double tabBot = Math.Min(cTabH, w * 0.22);
                    DielinePath tongueCut = new DielinePath(false);
                    tongueCut.P(cx1, sw * 0.5);
                    tongueCut.P(cx1, tabBot);
                    tongueCut.P(cx2, tabBot);
                    tongueCut.P(cx2, sw * 0.5);
                    p.Cuts.Add(tongueCut);
                    p.Fold(cx1, sw * 0.5, cx2, sw * 0.5);

                    double flankW = Math.Min(l * 0.08, Math.Max(10.0, (cx1 - xL2) * 0.45));
                    if (flankW >= 6.0 && cx1 - flankW - 4.0 > xL2 + 3.0)
                    {
                        p.OblongSlot(cx1 - flankW - 3.0, hSlotY, flankW, sw);
                        p.OblongSlot(cx2 + 3.0, hSlotY, flankW, sw);
                        p.Fold(wg, 0, xL1 - 2.0, 0);
                        p.Fold(xL2 + 2.0, 0, cx1 - flankW - 4.0, 0);
                        p.Fold(cx2 + flankW + 4.0, 0, xR1 - 2.0, 0);
                        p.Fold(xR2 + 2.0, 0, l - wg, 0);
                    }
                    else
                    {
                        p.Fold(wg, 0, xL1 - 2.0, 0);
                        p.Fold(xL2 + 2.0, 0, cx1 - 2.0, 0);
                        p.Fold(cx2 + 2.0, 0, xR1 - 2.0, 0);
                        p.Fold(xR2 + 2.0, 0, l - wg, 0);
                    }
                }
                else
                {
                    p.Fold(wg, 0, xL1 - 2.0, 0);
                    p.Fold(xL2 + 2.0, 0, xR1 - 2.0, 0);
                    p.Fold(xR2 + 2.0, 0, l - wg, 0);
                }
            }
            else
            {
                p.Edge.P(0, yFrontTop);
                if (isN17TwinEarFrontLock || isN21AntiPopExterior)
                {
                    double eSlotW = Math.Min(l * 0.22, Math.Max(22.0, tuckTabW * 0.85));
                    double exL = l * 0.18;
                    double exR = l - exL - eSlotW;
                    p.Edge.P(l, yFrontTop);
                    p.OblongSlot(exL, -sw * 0.5, eSlotW, sw);
                    p.OblongSlot(exR, -sw * 0.5, eSlotW, sw);
                    p.Fold(wg, 0, exL - 1.5, 0);
                    p.Fold(exL + eSlotW + 1.5, 0, exR - 1.5, 0);
                    p.Fold(exR + eSlotW + 1.5, 0, l - wg, 0);
                }
                else
                {
                    double cSlotW = Math.Min(l * 0.34, tuckTabW + 2 * sw);
                    double sx = (l - cSlotW) * 0.5;
                    p.Edge.P(l, yFrontTop);
                    p.OblongSlot(sx, -sw * 0.5, cSlotW, sw);
                    p.Fold(wg, 0, sx - 1.5, 0);
                    p.Fold(sx + cSlotW + 1.5, 0, l - wg, 0);
                }
            }

            // =================================================================
            // 2. VARIANT-SPECIFIC FACE FEATURES
            // =================================================================
            if (isN20CarryHandle)
            {
                double handleW = Math.Min(l * 0.65, Math.Max(40.0, s.Hole > 0 ? s.Hole : 85.0));
                double handleH = Math.Min(h * 0.44, 22.0);
                Check(handleW < l * 0.72 && handleH >= 10.0, "手提飞机盒长/高需满足提手孔空间");
                p.Oval(l * 0.5, w + h * 0.5, handleW, handleH);
                p.AnnotateSpan("Hole", "提手孔宽", handleW, new Point(l * 0.5 - handleW * 0.5, w + h * 0.5), new Point(l * 0.5 + handleW * 0.5, w + h * 0.5), new Rect(l * 0.5 - handleW * 0.5, w + h * 0.5 - handleH * 0.5, handleW, handleH), 1);
            }

            if (isN22EasyReturnZipper)
            {
                Check(h >= 42 && l >= 90, "易撕双胶条电商飞机盒需高 ≥ 42、长 ≥ 90 mm");
                foreach (double ty in new[] { yLidBot + h * 0.42, yLidBot + h * 0.58 })
                {
                    DielinePath tearLine = new DielinePath(false);
                    tearLine.P(8, ty);
                    tearLine.P(l - 8, ty);
                    p.Tear.Add(tearLine);
                }
                foreach (double gy in new[] { yLidBot + h * 0.22, yLidBot + h * 0.78 })
                {
                    DielinePath guideLine = new DielinePath(false);
                    guideLine.P(10, gy);
                    guideLine.P(l - 10, gy);
                    p.Guide.Add(guideLine);
                }
            }

            if (isN21AntiPopExterior)
            {
                double lockSpan = Math.Min(w * 0.18, 24.0);
                double lockY = yLidBot - lockSpan - Math.Max(12.0, w * 0.10);
                p.OblongSlot(Math.Max(10.0, l * 0.06), lockY, sw, lockSpan);
                p.OblongSlot(l - Math.Max(10.0, l * 0.06) - sw, lockY, sw, lockSpan);
            }

            // =================================================================
            // 3. LEFT & RIGHT PROFILES
            // =================================================================
            DielinePath rightSide = BuildFactoryMailerSide(
                p, 1, l, w, h, bridge, sideWallW, sideBridgeW, sideInnerW, sideExt, sideLip, sideTaper,
                ear, wg, sw, wingWidth, wingLeadIn, wingRad, tuckEarLen,
                floorSlotA, floorSlotB, floorSlotLen, floorSlotInset,
                isN16TripleHeavy, isN18NoTapeSelfLock, isN19HollowCushion, isN21AntiPopExterior,
                yFrontTop, yBottomTop, yBottomBot, yBackBot, yLidBot, yTuckBot);

            p.Edge.Append(rightSide, l, 0, 1, 1, false);

            // =================================================================
            // 4. BOTTOM EDGE
            // =================================================================
            if (hasTwinFrontTabs)
            {
                double tabW = Math.Min(l * 0.20, Math.Max(20.0, tuckTabW * 0.78));
                double exL = l * 0.18 + (Math.Min(l * 0.22, Math.Max(22.0, tuckTabW * 0.85)) - tabW) * 0.5;
                double exR = l - exL - tabW;

                p.Edge.P(l, yTuckBot);
                p.Edge.Append(Tongue(tabW, tuckTabDepth, tuckTabRad), exR + tabW, yTuckBot, -1, -1, false);
                if (s.Finger > 0)
                {
                    double fDia = Math.Min(s.Finger, Math.Min((exR - (exL + tabW)) * 0.55, h * 0.45));
                    if (fDia >= 6.0)
                        p.Edge.Arc(l * 0.5, yTuckBot, fDia * 0.5, 0, -Pi);
                }
                p.Edge.Append(Tongue(tabW, tuckTabDepth, tuckTabRad), exL + tabW, yTuckBot, -1, -1, false);
                p.Edge.P(0, yTuckBot);

                p.Fold(exL, yTuckBot, exL + tabW, yTuckBot);
                p.Fold(exR, yTuckBot, exR + tabW, yTuckBot);
                p.AnnotateSpan("Tuck", "前锁舌", tuckTabDepth, new Point(exR + tabW * 0.5, yTuckBot), new Point(exR + tabW * 0.5, yTuckBot + tuckTabDepth), new Rect(exR, yTuckBot, tabW, tuckTabDepth), 1);
            }
            else
            {
                double tx1 = (l - tuckTabW) * 0.5;
                double tx2 = (l + tuckTabW) * 0.5;
                p.Edge.P(l, yTuckBot);
                p.Edge.P(tx2, yTuckBot);
                p.Edge.Append(Tongue(tuckTabW, tuckTabDepth, tuckTabRad), tx2, yTuckBot, -1, -1, false);
                p.Edge.P(tx1, yTuckBot);
                p.Edge.P(0, yTuckBot);

                double kSlotW = Math.Min(tuckTabW * 0.72, Math.Max(16.0, tuckTabW - 10.0));
                double kSlotH = Math.Min(sw, 3.0);
                double kBumpR = Math.Min(h * 0.14, Math.Max(3.5, kSlotH * 1.4));
                double kY = yTuckBot - Math.Max(kSlotH * 1.2, 3.0);
                if (kY - kBumpR > yLidBot + 5.0 && kSlotW > kBumpR * 3.0)
                {
                    DielinePath crescent = new DielinePath();
                    double kx1 = (l - kSlotW) * 0.5;
                    double kx2 = (l + kSlotW) * 0.5;
                    double kc = l * 0.5;
                    crescent.P(kx1, kY);
                    crescent.P(kc - kBumpR, kY);
                    crescent.Arc(kc, kY, kBumpR, Pi, Pi * 2);
                    crescent.P(kx2, kY);
                    crescent.P(kx2, kY + kSlotH);
                    crescent.P(kx1, kY + kSlotH);
                    p.Cuts.Add(crescent);
                }

                p.Fold(tx1 + 1.5, yTuckBot, tx2 - 1.5, yTuckBot);
                p.AnnotateSpan("Tuck", "前锁舌", tuckTabDepth, new Point(l * 0.5, yTuckBot), new Point(l * 0.5, yTuckBot + tuckTabDepth), new Rect(tx1, yTuckBot, tuckTabW, tuckTabDepth), 1);
            }

            DielinePath leftSide = BuildFactoryMailerSide(
                p, -1, l, w, h, bridge, sideWallW, sideBridgeW, sideInnerW, sideExt, sideLip, sideTaper,
                ear, wg, sw, wingWidth, wingLeadIn, wingRad, tuckEarLen,
                floorSlotA, floorSlotB, floorSlotLen, floorSlotInset,
                isN16TripleHeavy, isN18NoTapeSelfLock, isN19HollowCushion, isN21AntiPopExterior,
                yFrontTop, yBottomTop, yBottomBot, yBackBot, yLidBot, yTuckBot);

            p.Edge.Append(leftSide, 0, 0, -1, 1, true);

            // =================================================================
            // 5. HORIZONTAL MAIN CREASE LINES
            // =================================================================
            double hInset = wg > 0 ? wg : 0;
            p.Fold(hInset, yBottomBot, l - hInset, yBottomBot);
            p.Fold(hInset, yBackBot, l - hInset, yBackBot);
            p.Fold(hInset, yLidBot, l - hInset, yLidBot);

            // =================================================================
            // 6. SLQMF PART CALLOUT ANNOTATIONS (matching Photo 2!)
            // =================================================================
            p.AnnotateSpan("L", "长", l, new Point(0, w * 0.52), new Point(l, w * 0.52), new Rect(0, 0, l, w), 0);
            p.AnnotateSpan("W", "宽", w, new Point(l * 0.35, 0), new Point(l * 0.35, w), new Rect(0, 0, l, w), 0);
            p.AnnotateSpan("H", "高", h, new Point(l * 0.65, w), new Point(l * 0.65, yBackBot), new Rect(0, w, l, h), 0);
            p.AnnotateSpan("SlotWidth", "开槽", sw,
                new Point(l - sw * 0.5, w * 0.5), new Point(l + sw * 0.5, w * 0.5),
                new Rect(l - sw * 0.5, floorSlotA, sw, floorSlotLen), 1);
            p.AnnotateSpan("Gap", "背脊", sideBridgeW,
                new Point(l + sideWallW, w * 0.22), new Point(l + sideWallW + sideBridgeW, w * 0.22),
                new Rect(l + sideWallW, 0, sideBridgeW, w), 1);
            p.AnnotateSpan("FoldFlap", "折边", sideInnerW,
                new Point(l + sideWallW + sideBridgeW, w * 0.78), new Point(l + sideExt, w * 0.78),
                new Rect(l + sideWallW + sideBridgeW, 0, sideInnerW, w), 1);
            p.AnnotateSpan("TabH", "凸A", sideLip,
                new Point(l + sideExt, floorSlotA), new Point(l + sideExt + sideLip, floorSlotA),
                new Rect(l + sideExt, floorSlotA, sideLip, floorSlotLen), 1, 14, -8);
            p.AnnotateSpan("TabW", "凸B", floorSlotLen,
                new Point(l + sideExt + sideLip * 0.5, floorSlotA), new Point(l + sideExt + sideLip * 0.5, floorSlotB),
                new Rect(l + sideExt, floorSlotA, sideLip, floorSlotLen), 1, 16, 4);
            p.AnnotateSpan("SideEar", "侧耳", ear,
                new Point(l, yBottomBot + h * 0.5), new Point(l + ear, yBottomBot + h * 0.5),
                new Rect(l, yBottomBot, ear, h), 1);
            p.AnnotateSpan("LidEar", "盖耳", wingWidth,
                new Point(l, yBackBot + w * 0.5), new Point(l + wingWidth, yBackBot + w * 0.5),
                new Rect(l, yBackBot, wingWidth, w), 1);
            p.AnnotateSpan("Bevel", "斜距", wingLeadIn,
                new Point(l + wingWidth * 0.45, yBackBot), new Point(l + wingWidth * 0.45, yBackBot + wingLeadIn),
                new Rect(l, yBackBot, wingWidth, wingLeadIn), 1);
            if (wg > 0.05)
                p.AnnotateSpan("ReliefGap", "水口", wg,
                    new Point(l, yLidBot - wg * 1.1), new Point(l, yLidBot + wg * 1.3),
                    new Rect(l - wg, yLidBot - wg * 2, wg * 5, wg * 4), 2);

            Add(p);
        }

        private DielinePath BuildFactoryMailerSide(
            DielinePart p, int dir, double L, double W, double H,
            double bridge, double sideWallW, double sideBridgeW, double sideInnerW, double sideExt,
            double sideLip, double sideTaper, double ear, double wg, double sw,
            double wingWidth, double wingLeadIn, double wingRad, double tuckEarLen,
            double floorSlotA, double floorSlotB, double floorSlotLen, double floorSlotInset,
            bool isTripleHeavy, bool isNoTape, bool isHollowCushion, bool isAntiPop,
            double yFrontTop, double yBottomTop, double yBottomBot, double yBackBot, double yLidBot, double yTuckBot)
        {
            double xBase = dir > 0 ? L : 0;
            DielinePath q = new DielinePath();

            // --- A. Front dust ear ---
            double earClear = Math.Max(wg, 1.5);
            double earTaper = Math.Min(H * 0.08, Math.Max(1.5, wg));
            q.P(0, yFrontTop);
            if (wg > 0.05) q.P(0, yFrontTop + earClear * 0.5);
            q.P(ear, yFrontTop + earTaper);
            q.P(ear, yBottomTop - earClear);
            if (wg > 0.05) q.P(0, yBottomTop - earClear);
            q.P(0, yBottomTop);

            p.Fold(xBase, yFrontTop + (wg > 0.05 ? earClear * 0.5 : 0), xBase, yBottomTop - (wg > 0.05 ? earClear : 0));

            // --- B. Double-fold roll-over side wall ---
            double sideGap = wg > 0.05 ? Math.Min(wg * 0.9, W * 0.04) : 0;
            double sTop = yBottomTop + sideGap;
            double sBot = yBottomBot - sideGap;

            if (sideGap > 0.05) q.P(0, sTop);
            q.P(sideWallW, sTop);
            q.P(sideWallW + sideBridgeW, sTop);
            q.P(sideExt, sTop + sideTaper);

            if (isTripleHeavy)
            {
                double seg = Math.Min(floorSlotLen, W * 0.26);
                double t1a = W * 0.16, t1b = t1a + seg;
                double t2b = W * 0.84, t2a = t2b - seg;
                double chamfer = Math.Min(3.0, seg * 0.12);
                q.P(sideExt, t1a); q.P(sideExt + sideLip, t1a + chamfer); q.P(sideExt + sideLip, t1b - chamfer); q.P(sideExt, t1b);
                q.P(sideExt, t2a); q.P(sideExt + sideLip, t2a + chamfer); q.P(sideExt + sideLip, t2b - chamfer); q.P(sideExt, t2b);

                double sx = dir > 0 ? (L - sw * 0.5) : (-sw * 0.5);
                p.OblongSlot(sx, t1a - 0.5, sw, seg + 1.0);
                p.OblongSlot(sx, t2a - 0.5, sw, seg + 1.0);

                p.Fold(xBase, sTop, xBase, t1a - 1.5);
                p.Fold(xBase, t1b + 1.5, xBase, t2a - 1.5);
                p.Fold(xBase, t2b + 1.5, xBase, sBot);
            }
            else
            {
                double chamfer = Math.Min(3.5, floorSlotLen * 0.12);
                q.P(sideExt, floorSlotA);
                q.P(sideExt + sideLip, floorSlotA + chamfer);
                q.P(sideExt + sideLip, floorSlotB - chamfer);
                q.P(sideExt, floorSlotB);

                double slotOffset = isHollowCushion ? sideBridgeW : 0;
                double sx = dir > 0 ? (L - slotOffset - sw * 0.5) : (slotOffset - sw * 0.5);
                p.OblongSlot(sx, floorSlotA - 0.5, sw, floorSlotLen + 1.0);

                if (isHollowCushion)
                {
                    p.Fold(xBase, sTop, xBase, sBot);
                    double innerX = xBase + dir * (sideWallW + sideBridgeW * 0.5);
                    p.FoldOrReverse(reverseCrease, innerX, sTop, innerX, sBot);
                }
                else
                {
                    p.Fold(xBase, sTop, xBase, floorSlotA - 1.5);
                    p.Fold(xBase, floorSlotB + 1.5, xBase, sBot);
                }
            }

            q.P(sideExt, sBot - sideTaper);
            q.P(sideWallW + sideBridgeW, sBot);
            q.P(sideWallW, sBot);
            if (sideGap > 0.05) q.P(0, sBot);
            q.P(0, yBottomBot);

            p.Fold(xBase + dir * sideWallW, sTop, xBase + dir * sideWallW, sBot);
            p.FoldOrReverse(reverseCrease, xBase + dir * (sideWallW + sideBridgeW), sTop, xBase + dir * (sideWallW + sideBridgeW), sBot);

            // --- C. Back dust ear ---
            if (wg > 0.05) q.P(0, yBottomBot + earClear);
            q.P(ear, yBottomBot + earClear);
            q.P(ear, yBackBot - earTaper);
            if (wg > 0.05) q.P(0, yBackBot - earClear * 0.5);
            q.P(0, yBackBot);

            p.Fold(xBase, yBottomBot + (wg > 0.05 ? earClear : 0), xBase, yBackBot - (wg > 0.05 ? earClear * 0.5 : 0));

            // --- D. Lid dust wing (盖耳 + 斜距 + wide V/U water-gap) ---
            double vNotchW = Math.Max(wg * 2.2, Math.Min(H * 0.22, 8.0));
            double vNotchH = Math.Max(wg * 2.4, Math.Min(W * 0.075, 10.0));
            double wTop = yBackBot + Math.Max(wingLeadIn, vNotchH * 0.85);
            double wBot = yLidBot - Math.Max(wingLeadIn, vNotchH);
            double rW = Math.Min(wingRad, Math.Max(0, (wBot - wTop) * 0.42));

            if (wg > 0.05) q.P(0, yBackBot + wg);
            q.P(wingWidth - rW, wTop);
            if (rW > 0.5)
            {
                q.Arc(wingWidth - rW, wTop + rW, rW, -Pi / 2, 0);
                q.Arc(wingWidth - rW, wBot - rW, rW, 0, Pi / 2);
            }
            else
            {
                q.P(wingWidth, wTop);
                q.P(wingWidth, wBot);
            }
            if (isNoTape || isAntiPop)
            {
                double maxHook = Math.Max(1.0, (yLidBot - (wg > 0.05 ? wg * 1.15 : 0.8) - wBot) * 0.65);
                double hookD = Math.Min(4.5, Math.Min(wingWidth * 0.14, maxHook));
                if (hookD >= 1.0)
                {
                    q.P(wingWidth * 0.48, wBot + hookD);
                    q.P(wingWidth * 0.35, wBot);
                }
            }
            if (wg > 0.05)
            {
                q.P(vNotchW, yLidBot - wg * 1.1);
                q.P(0, yLidBot - wg * 1.1);
            }
            q.P(0, yLidBot);

            p.Fold(xBase, yBackBot + (wg > 0.05 ? wg : 0), xBase, yLidBot - (wg > 0.05 ? wg * 1.1 : 0));

            // --- E. Front tuck flap rounded quarter-circle tuck ear ---
            double teTop = yLidBot + (wg > 0.05 ? wg * 1.3 : 0);
            double teH = yTuckBot - teTop;
            double teR = Math.Min(tuckEarLen, teH * 0.95);
            if (wg > 0.05) q.P(0, teTop);
            if (teR > 4.0)
            {
                double leadFlat = Math.Max(0, tuckEarLen - teR);
                if (leadFlat > 0.5) q.P(leadFlat, teTop);
                q.Arc(leadFlat, yTuckBot - teR, teR, 0, Pi / 2);
            }
            else
            {
                q.P(tuckEarLen, teTop + 2.0);
                q.P(tuckEarLen, yTuckBot - 2.0);
            }
            q.P(0, yTuckBot);

            p.Fold(xBase, teTop, xBase, yTuckBot);

            return q;
        }

        private void Calendar()
        {
            double a = (l - 2 * t) / s.Cols - s.Gap, b = (w - 2 * t) / s.Rows - s.Gap, c = h - t - s.Gap;
            Check(a > Math.Max(16, 2 * g) && b > 16 && c > 10 && s.Rows * s.Cols <= 36, "小盒需大于 16 × 16 × 10 mm，最多 36 格");
            for (int i = 0; i < s.Rows * s.Cols; i++)
            {
                DielinePart p = Tray("小盒 " + (i + 1), a, b, c, 0);
                Add(p);
            }
        }

        private static bool Coordinate(string token, double extent, out double result)
        {
            bool percent = token.EndsWith("%");
            bool ok = double.TryParse(percent ? token.Substring(0, token.Length - 1) : token, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
            if (percent) result = extent * (result / 100);
            return ok;
        }

        private void Extras()
        {
            DielinePart p = Parts[0];
            Rect f = (!p.WindowFace.IsEmpty && p.WindowFace.Width > 0 && p.WindowFace.Height > 0) ? p.WindowFace : p.Face;
            if (s.WinW != 0 || s.WinH != 0)
            {
                double x = f.X + (f.Width - s.WinW) / 2 + s.OffsetX, y = f.Y + (f.Height - s.WinH) / 2 + s.OffsetY;
                Check(s.WinW > 0 && s.WinH > 0 && x > f.Left && y > f.Top && x + s.WinW < f.Right && y + s.WinH < f.Bottom, "开窗需完整位于主展示面内，两项填 0 关闭");
                p.Slot(x, y, s.WinW, s.WinH);
                p.AnnotateSpan("WinW", "窗宽", s.WinW, new Point(x, y + s.WinH * 0.5), new Point(x + s.WinW, y + s.WinH * 0.5), new Rect(x, y, s.WinW, s.WinH), 1);
                p.AnnotateSpan("WinH", "窗高", s.WinH, new Point(x + s.WinW * 0.5, y), new Point(x + s.WinW * 0.5, y + s.WinH), new Rect(x, y, s.WinW, s.WinH), 1);
            }
            if (string.IsNullOrWhiteSpace(s.Custom)) return;
            Check(s.Custom.Length <= 16000, "自定义线段过多");
            bool hasOutline = false;
            foreach (string raw in s.Custom.Split('\n'))
            {
                string line = raw.Trim();
                if (line == "") continue;
                string[] a = line.Replace('，', ',').Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                Check(a.Length >= 3 && (new[] { "刀", "折", "撕", "反" }.Contains(a[0]) || (id == 209 && a[0] == "外")), "自定义格式示例：折 10,0 10,30");
                DielinePath path = new DielinePath(false);
                foreach (string xy in a.Skip(1))
                {
                    string[] z = xy.Split(',');
                    double x = 0, y = 0;
                    Check(z.Length == 2 && Coordinate(z[0], p.Bounds.Width, out x) && Coordinate(z[1], p.Bounds.Height, out y)
                        && x >= 0 && y >= 0 && x <= p.Bounds.Width && y <= p.Bounds.Height, "坐标应在首件外框内，原点在左上");
                    path.P(x, y);
                }
                Check(path.Count >= 2, "线段至少需要两个不同点");
                if (path.Count > 3 && (path[0] - path.Last()).Length < 0.0001) { path.Closed = true; path.RemoveAt(path.Count - 1); }
                if (a[0] == "外")
                {
                    Check(path.Count >= 3 && !hasOutline, "开放画板仅可设置一个外轮廓，至少三个点");
                    hasOutline = true;
                    Check(path.Min(z => z.X) == 0 && path.Min(z => z.Y) == 0 && Math.Abs(path.Max(z => z.X) - l) < 0.0001 && Math.Abs(path.Max(z => z.Y) - w) < 0.0001, "外轮廓范围须与画板长宽相同");
                    p.Edge.Clear();
                    p.Edge.AddRange(path);
                    continue;
                }
                (a[0] == "刀" ? p.Cuts : a[0] == "折" ? p.Folds : a[0] == "反" ? p.ReverseFolds : p.Tear).Add(path);
            }
        }

        private static DielinePart Rectangle(string name, double L, double W)
        {
            DielinePart p = new DielinePart(name, 0, 0, L, W);
            p.Edge.P(0, 0); p.Edge.P(L, 0); p.Edge.P(L, W); p.Edge.P(0, W);
            return p;
        }

        private void Sleeve()
        {
            double a = l + 2 * (t + s.Gap), b = h + 2 * t + s.Gap, c = w;
            Check(g < b, "套盒糊口必须小于套高");
            DielinePart p = new DielinePart("外套", 0, 0, a, c);
            p.Edge.Append(Notch(a, Math.Min(s.Finger, Math.Min(c, a) * 0.6)), 0, 0, 1, 1);
            p.Edge.P(2 * (a + b), 0); p.Edge.P(2 * (a + b), c); p.Edge.P(0, c); p.Edge.P(-g, c * 0.95); p.Edge.P(-g, c * 0.05);
            foreach (double x in new[] { 0, a, a + b, 2 * a + b }) p.Fold(x, 0, x, c);
            p.AnnotateSpan("Glue", "糊口", g, new Point(-g, c * 0.5), new Point(0, c * 0.5), new Rect(-g, 0, g, c), 1);
            Add(p);
        }

        private void Dividers()
        {
            Check(s.Slot >= t && s.Slot > 0 && s.Slot < Math.Min(l / s.Cols, w / s.Rows) * 0.6, "隔槽需不小于纸厚且小于格距的 60%");
            Check(s.Cols + s.Rows > 2, "至少分两格");
            for (int k = 0; k < 2; k++)
            {
                double len = (k == 0 ? l : w) - (id == 206 ? 2 * t : 0), depth = id == 206 ? h - t : h;
                int n = k == 0 ? s.Cols : s.Rows;
                for (int j = 1; j < (k == 0 ? s.Rows : s.Cols); j++)
                {
                    DielinePart p = new DielinePart((k == 0 ? "横隔" : "纵隔") + j, 0, 0, len, depth);
                    DielinePath a = p.Edge;
                    a.P(0, 0);
                    for (int i = 1; i < n; i++)
                    {
                        double x = len * i / n;
                        a.P(x - s.Slot / 2, 0); a.P(x - s.Slot / 2, depth / 2); a.P(x + s.Slot / 2, depth / 2); a.P(x + s.Slot / 2, 0);
                    }
                    a.P(len, 0); a.P(len, depth); a.P(0, depth);
                    if (k == 1) for (int i = 0; i < a.Count; i++) a[i] = new Point(a[i].X, depth - a[i].Y);
                    Add(p);
                }
            }
        }

        private void FoldTray()
        {
            if (id <= 56)
            {
                DielinePart p = Tray("天地盖", l, w, h, 0);
                double d = Math.Min(g, h) * 0.37;
                if (id == 50)
                {
                    for (int i = p.Edge.Count - 1; i >= 0; i--)
                    {
                        Point u = p.Edge[i], a = p.Edge[(i + p.Edge.Count - 1) % p.Edge.Count], b = p.Edge[(i + 1) % p.Edge.Count];
                        if (u.Y == 0 || u.Y == w) continue;
                        DielinePath r = new DielinePath();
                        double k = 0.18;
                        for (int j = 0; j <= 12; j++)
                        {
                            double v = j / 12.0;
                            Point pt = u + (a - u) * (k * (1 - v) * (1 - v)) + (b - u) * (k * v * v);
                            r.P(pt.X, pt.Y);
                        }
                        p.Edge.RemoveAt(i);
                        p.Edge.InsertRange(i, r);
                    }
                }
                if (id >= 51)
                    foreach (int i in new[] { 0, 1 })
                        foreach (int j in new[] { 0, 1 })
                        {
                            double x = i * l, y = j * w, dx = 2 * i - 1, dy = 2 * j - 1;
                            double r = id == 53 ? d : id == 54 ? h * 0.88 : h * 0.56;
                            p.Fold(x, y, x + dx * r, y + dy * (id == 52 ? g * 0.35 : g * 0.8));
                            if (id == 51 || id == 56) p.Fold(x + dx * h, y, x + dx * h * 0.56, y + dy * g * 0.8);
                            if (id == 55 || id == 56) p.Fold(x + dx * h * 0.5, y, x + dx * h * 0.5, y + dy * g * 0.9);
                        }
                Add(p);
                return;
            }
            double depth = id == 130 ? h * 0.32 : h, gap = Math.Max(0.5, t * 1.5), lip = Math.Max(2, t * 1.5);
            DielinePart box = new DielinePart("折边托", 0, 0, l, w);
            for (int i = 0; i < 4; i++)
            {
                int sideIndex = i;
                double len = sideIndex % 2 == 0 ? l : w;
                double second = id == 60 ? depth * 0.48 : depth - Math.Max(0.5, t);
                double y = -depth - gap - second, m = Math.Min(len * 0.1, depth * 0.2);
                Func<double, double, Point> map = (x, v) => sideIndex == 0 ? new Point(x, v) : sideIndex == 1 ? new Point(l - v, x) : sideIndex == 2 ? new Point(l - x, w - v) : new Point(v, w - x);
                Action<double, double> P = (x, v) => { Point pt = map(x, v); box.Edge.P(pt.X, pt.Y); };
                Action<double, double, double> score = (a, b, v) => { Point x = map(a, v); Point z = map(b, v); box.Fold(x.X, x.Y, z.X, z.Y); };
                Action<double, double, double> revScore = (a, b, v) => { Point x = map(a, v); Point z = map(b, v); box.FoldOrReverse(reverseCrease, x.X, x.Y, z.X, z.Y); };
                P(0, 0); P(m, -depth); P(m, -depth - gap); P(id == 62 ? 2 * m : m, y);
                if (id != 60 && id != 130)
                {
                    int n = id == 59 ? 3 : id == 63 ? 2 : 1;
                    double prev = 0;
                    for (int j = 0; j < n; j++)
                    {
                        double mid = len * (j + 1) / (n + 1), a = mid - len * 0.105 / n, b = mid + len * 0.105 / n;
                        P(a, y); P(a + (id == 62 ? m * 0.35 : 0), y - lip); P(b + (id == 63 ? m * 0.35 : 0), y - lip); P(b, y);
                        score(prev, a - 0.5, 0); prev = b + 0.5;
                        Point q = map(a - 0.5, -gap / 2); Point r = map(b + 0.5, gap / 2);
                        box.OblongSlot(Math.Min(q.X, r.X), Math.Min(q.Y, r.Y), Math.Abs(q.X - r.X), Math.Abs(q.Y - r.Y));
                    }
                    score(prev, len, 0);
                }
                else score(0, len, 0);
                P(len - m, y); P(len - m, -depth - gap); P(len - m, -depth); P(len, 0);
                score(m, len - m, -depth); revScore(m, len - m, -depth - gap);
                if (id == 64 && sideIndex == 0) box.Oval(l / 2, -depth / 2, l * 0.24, Math.Min(depth * 0.35, l * 0.1));
                if (id == 61) score(m, len - m, -depth - gap - second * 0.6);
            }
            box.AnnotateSpan("L", "长", l, new Point(0, w * 0.5), new Point(l, w * 0.5), new Rect(0, 0, l, w), 0);
            box.AnnotateSpan("W", "宽", w, new Point(l * 0.35, 0), new Point(l * 0.35, w), new Rect(0, 0, l, w), 0);
            box.AnnotateSpan("H", "高", depth, new Point(l * 0.5, -depth), new Point(l * 0.5, 0), new Rect(0, -depth, l, depth), 0);
            Add(box);
        }

        private void Bag()
        {
            bool half = id == 10, tab = id == 11 || id == 132, cap = id > 130;
            double b = half ? l + w : 2 * (l + w), r = s.Wrap;
            Check(g >= 2 && g < w && r >= 4 && r < h * 0.48 && l >= w, "手提袋需长 ≥ 宽，糊口 2 至袋宽，折边 4 至袋高的 48%");
            DielinePart p = new DielinePart("袋身" + (half ? " × 2" : ""), 0, 0, l, h);
            DielinePath a = p.Edge;
            a.P(-g, 0); a.P(0, 0); a.P(0, -r);
            if (cap) { a.P(l * 0.12, -r - w * 0.62); a.P(l * 0.88, -r - w * 0.62); a.P(l, -r); }
            a.P(b, -r); a.P(b, h);
            p.Fold(0, 0, b, 0); p.Fold(0, h, b, h);
            if (cap) p.Fold(0, -r, l, -r);
            for (int i = (half ? 0 : 1); i >= 0; i--)
            {
                double x = i * (l + w), y = h + w * 0.5;
                foreach (double z in new[] { x, x + l }) p.Fold(z, z == 0 ? 0 : -r, z, h);
                p.FoldOrReverse(reverseCrease, x + l + w / 2, -r, x + l + w / 2, h);
                foreach (double z in new[] { x + l * 0.27, x + l * 0.73 })
                {
                    double dia = Math.Min(5, r * 0.5);
                    p.Oval(z, r * 0.5, dia, dia);
                    p.Oval(z, -r * 0.5, dia, dia);
                }
                if (tab)
                {
                    a.P(x + l + w * 0.85, y); a.P(x + l + w * 0.25, y); a.P(x + l, h); a.P(x + l, y + r * 0.45);
                    a.P(x + l * 0.7, y + r * 0.45); a.P(x + l * 0.65, y); a.P(x + l * 0.35, y); a.P(x + l * 0.3, y + r * 0.45);
                    a.P(x, y + r * 0.45); a.P(x, h);
                }
                else
                {
                    a.P(x + l + w, y); a.P(x + l, y); a.P(x + l - w * 0.5, y); a.P(x, y);
                    p.Fold(x + l, h, x + l + w / 2, y);
                    p.Fold(x + l + w, h, x + l + w / 2, y);
                }
            }
            a.P(-g, h);
            p.AnnotateSpan("L", "长", l, new Point(0, h * 0.5), new Point(l, h * 0.5), new Rect(0, 0, l, h), 0);
            p.AnnotateSpan("W", "宽", w, new Point(l, h * 0.5), new Point(l + w, h * 0.5), new Rect(l, 0, w, h), 0);
            p.AnnotateSpan("H", "高", h, new Point(l * 0.65, 0), new Point(l * 0.65, h), new Rect(0, 0, l, h), 0);
            p.AnnotateSpan("Glue", "糊口", g, new Point(-g, h * 0.5), new Point(0, h * 0.5), new Rect(-g, 0, g, h), 1);
            p.AnnotateSpan("Wrap", "包边", r, new Point(l * 0.5, -r), new Point(l * 0.5, 0), new Rect(0, -r, l, r), 1);
            Add(p);
        }

        private void Display()
        {
            double front = id == 203 ? h * 0.28 : id == 121 ? h * 0.4 : h * 0.65;
            double back = id == 203 ? h : id == 124 ? h * 2.2 : id == 125 ? h * 1.2 : 2 * h;
            Check(g >= 2 && g < l * 0.45, "糊耳需至少 2 mm 且小于长的 45%");
            DielinePart p = new DielinePart("展示托", 0, 0, l, w);
            DielinePath a = p.Edge;
            a.P(0, 0); a.P(0, -back);
            if (id == 122 || id == 123) { a.P(l * 0.14, -back); a.P(l * 0.14, -back - h * 0.3); a.P(l * 0.86, -back - h * 0.3); a.P(l * 0.86, -back); }
            if (id == 124) a.Append(Notch(l, Math.Min(h, l * 0.78)), 0, -back, 1, 1);
            a.P(l, -back); a.P(l, 0); a.P(l + back, 0); a.P(l + front, w); a.P(l, w);
            a.P(l + g, w + front * 0.12); a.P(l + g, w + front * 0.9); a.P(l, w + front);

            if (id == 128) a.Append(Notch(l, Math.Min(front, l * 0.85)), l, w + front, -1, -1);
            a.P(0, w + front); a.P(-g, w + front * 0.9); a.P(-g, w + front * 0.12); a.P(0, w); a.P(-front, w); a.P(-back, 0);
            p.Fold(0, 0, l, 0); p.Fold(0, w, l, w); p.Fold(0, 0, 0, w + front); p.Fold(l, 0, l, w + front);
            if (id == 123 || id == 125) { p.OblongSlot(l * 0.35, w * 0.1, l * 0.3, Math.Min(w * 0.1, Math.Max(slotWidth, Math.Max(t, 1)))); p.Fold(0, -h * 0.6, l, -h * 0.6); }
            p.AnnotateSpan("L", "长", l, new Point(0, w * 0.5), new Point(l, w * 0.5), new Rect(0, 0, l, w), 0);
            p.AnnotateSpan("W", "宽", w, new Point(l * 0.35, 0), new Point(l * 0.35, w), new Rect(0, 0, l, w), 0);
            p.AnnotateSpan("H", "高", back, new Point(l * 0.65, -back), new Point(l * 0.65, 0), new Rect(0, -back, l, back), 0);
            p.AnnotateSpan("Glue", "糊耳", g, new Point(l, w + front * 0.5), new Point(l + g, w + front * 0.5), new Rect(l, w, g, front), 1);
            Add(p);
        }

        private void Flat()
        {
            if (id == 114) { Dividers(); return; }
            if (id == 34) { Check(g > 0 && g < l / 2, "请减小糊口"); Add(Tray("卡衬", l, w, h, 0)); return; }
            if (id == 33 || id == 115 || id == 109 || id == 133)
            {
                double side = id == 109 ? g : h, dep = id == 115 ? g : id == 109 ? w * 0.44 : h;
                DielinePart p = new DielinePart("展开片", 0, 0, l, w);
                DielinePath a = p.Edge;
                a.P(-side, 0); a.P(0, 0); a.P(0, -dep); a.P(l, -dep); a.P(l, 0); a.P(l + side, 0); a.P(l + side, w); a.P(l, w);
                a.P(l, w + dep); a.P(0, w + dep); a.P(0, w); a.P(-side, w);
                if (id != 33) { p.Fold(0, 0, 0, w); p.Fold(l, 0, l, w); p.Fold(0, 0, l, 0); p.Fold(0, w, l, w); }
                if (id == 133) p.OblongSlot(l + side * 0.6, w * 0.3, Math.Min(2, side * 0.12), w * 0.4);
                Add(p);
                return;
            }
            if (id == 76)
            {
                Check(l > w + 1 && g >= 1 && g < w, "纸杯的长、宽分别为上、下口直径，上口须更大，糊口小于下口直径");
                double slope = Math.Sqrt(h * h + (l - w) * (l - w) / 4), R = slope * l / (l - w), r = R - slope, theta = Pi * l / R;
                DielinePart p = new DielinePart("杯身", 0, 0, l, h);
                DielinePath a = p.Edge;
                double start = -Pi / 2 - theta / 2, stop = start + theta;
                a.Arc(0, 0, R, start, stop);
                a.P(R * Math.Cos(stop) - g * Math.Sin(stop), R * Math.Sin(stop) + g * Math.Cos(stop));
                a.P(r * Math.Cos(stop) - g * Math.Sin(stop), r * Math.Sin(stop) + g * Math.Cos(stop));
                a.Arc(0, 0, r, stop, start);
                p.Fold(r * Math.Cos(stop), r * Math.Sin(stop), R * Math.Cos(stop), R * Math.Sin(stop));
                Add(p);
                DielinePart baseP = new DielinePart("底片", 0, 0, w, w);
                baseP.Edge.Arc(0, 0, w / 2, 0, 2 * Pi);
                Add(baseP);
                return;
            }
            if (id == 77 || id == 79)
            {
                double rad = Math.Min(s.Radius, Math.Min(l, w) / 3);
                DielinePart p = new DielinePart("吊牌", 0, 0, l, w);
                p.Edge.Append(Tongue(l, w / 2, rad), 0, w / 2, 1, 1);
                p.Edge.Append(Tongue(l, w / 2, rad), l, w / 2, -1, -1);
                double hole = Math.Min(l * 0.35, s.Hole);
                Check(hole > 0, "孔宽必须大于 0");
                p.Oval(l * 0.5, w * 0.18, hole, Math.Min(hole, w * 0.12));
                Add(p);
                if (id == 79)
                    for (int i = 0; i < 3; i++)
                    {
                        p = new DielinePart("卡条" + (i + 1), 0, 0, l, w * 0.25);
                        p.Edge.Append(Notch(l, i * w * 0.08), 0, 0, 1, 1);
                        p.Edge.P(l, w * 0.25); p.Edge.P(0, w * 0.25);
                        Add(p);
                    }
                return;
            }
            if (id == 117)
            {
                DielinePart p = new DielinePart("心形", 0, 0, l, w);
                for (int i = 0; i < 240; i++)
                {
                    double v = i * Pi / 120;
                    p.Edge.P(l * 0.5 * (1 + Math.Pow(Math.Sin(v), 3)), w * (12 - 13 * Math.Cos(v) + 5 * Math.Cos(2 * v) + 2 * Math.Cos(3 * v) + Math.Cos(4 * v)) / 29);
                }
                Rect r = Rect.Empty;
                foreach (Point pt in p.Edge) r.Union(pt);
                for (int i = 0; i < p.Edge.Count; i++) p.Edge[i] = new Point(p.Edge[i].X, (p.Edge[i].Y - r.Top) * w / r.Height);
                Add(p);
                return;
            }
            if (id == 116)
            {
                double d = Math.Min(w * 0.24, h * 0.35);
                Check(g > 0 && g < l, "糊口需小于长");
                DielinePart p = new DielinePart("枕盒", 0, 0, l, w);
                for (int j = 0; j < 2; j++)
                {
                    DielinePath q = new DielinePath();
                    for (int k = 0; k < 2; k++)
                    {
                        DielinePath fold = new DielinePath(false);
                        for (int n = 0; n <= 80; n++)
                        {
                            double v = n / 80.0, bulge = 4 * v * (1 - v) * d;
                            q.P((k + v) * l, -bulge);
                            fold.P((k + v) * l, j == 0 ? bulge : w - bulge);
                        }
                        p.Folds.Add(fold);
                    }
                    p.Edge.Append(q, j * 2 * l, j * w, 1 - 2 * j, 1 - 2 * j);
                }
                p.Edge.P(-g, w * 0.95); p.Edge.P(-g, w * 0.05); p.Fold(l, 0, l, w); p.Fold(0, 0, 0, w);
                Add(p);
                return;
            }
            if (id == 78)
            {
                Add(Rectangle("底", l, w));
                for (int i = 0; i < 4; i++) Add(Rectangle("边" + (i + 1), i % 2 == 0 ? l : w, h));
                return;
            }
            if (id == 35)
            {
                for (int i = 0; i < 2; i++)
                {
                    DielinePart p = Rectangle("包条" + (i + 1), i == 0 ? l : w, h);
                    for (int j = 1; j < 4; j++)
                    {
                        double x = p.Face.Width * j / 4;
                        DielinePath q = new DielinePath(false);
                        q.P(x, 0); q.P(x, h * 0.22);
                        p.Cuts.Add(q);
                    }
                    Add(p);
                }
                return;
            }
            if (id == 36)
            {
                DielinePart p = Rectangle("包衬", l, w + h * 2);
                p.Fold(0, h, l, h); p.Fold(0, h + w, l, h + w);
                Add(p);
                return;
            }
            if (id == 118)
            {
                for (int i = 0; i < s.Cols; i++)
                {
                    DielinePart p = Rectangle("联排盒" + (i + 1), 2 * (l + w) + g, h + w);
                    foreach (double x in new[] { g, g + l, g + l + w, g + 2 * l + w })
                    {
                        p.Fold(x, w / 2, x, h + w / 2);
                        foreach (double y in new[] { 0, h + w / 2 })
                        {
                            DielinePath q = new DielinePath(false);
                            q.P(x, y); q.P(x, y + w / 2);
                            p.Cuts.Add(q);
                        }
                    }
                    p.Fold(0, w / 2, p.Face.Width, w / 2);
                    p.Fold(0, h + w / 2, p.Face.Width, h + w / 2);
                    Add(p);
                }
                return;
            }
            if (id == 119 || id == 137 || id == 138)
            {
                int n = id == 119 ? 6 : 4;
                DielinePart p = new DielinePart("异形折片", 0, 0, l, h);
                DielinePath a = p.Edge;
                a.P(-g, h); a.P(-g, 0);
                for (int i = 0; i < n; i++)
                {
                    double x = l * i;
                    p.Fold(x, 0, x, h); a.P(x, 0);
                    if (id == 119) { a.P(x + l * 0.08, -w * 0.42); a.P(x + l * 0.92, -w * 0.42); }
                    else
                    {
                        a.P(x + l * 0.06, i % 2 == 0 ? -w : -w * 0.2);
                        a.P(x + l * 0.94, i % 2 == 0 ? -w * 0.2 : -w);
                        if (id == 138) p.Fold(x, 0, x + l * 0.94, i % 2 == 0 ? -w * 0.2 : -w);
                    }
                    a.P(x + l, 0); p.Fold(x, 0, x + l, 0);
                }
                a.P(l * n, h);
                for (int i = n; i > 0; i--)
                {
                    a.P(l * (i - 0.5), h + w * 0.45);
                    a.P(l * (i - 1), h);
                    p.Fold(l * i, h, l * (i - 1), h);
                }
                Add(p);
                return;
            }
            if (id == 205 || id == 214)
            {
                Check(g > 0 && g < w, "糊口必须小于三角边长");
                DielinePart p = Rectangle("三角套", 3 * w + g, l);
                for (int i = 1; i <= 3; i++) p.Fold(w * i, 0, w * i, l);
                if (id == 214)
                    foreach (int i in new[] { 0, 1 })
                    {
                        DielinePath q = new DielinePath();
                        double x = i * w;
                        q.P(x + w * 0.16, l * 0.24); q.P(x + w * 0.84, l * 0.24); q.P(x + w * 0.5, l * 0.79);
                        p.Cuts.Add(q);
                    }
                Add(p);
                return;
            }
            Check(id == 209, "未定义的展开结构");
            Add(Rectangle("画板", l, w));
        }
    }
}
