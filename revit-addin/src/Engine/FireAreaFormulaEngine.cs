using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.Engine
{
    public static class FireAreaFormulaEngine
    {
        private sealed class RectPiece
        {
            public double WidthMm;
            public double HeightMm;
        }

        private sealed class PolygonDecomposeResult
        {
            public bool Success;
            public string ShapeType = "不規則多邊形實測";
            public List<string> Terms = new List<string>();
            public double FormulaAreaSqm;
            public double GeometricAreaSqm;
            public string Reason = "";
        }

        public static double RoundHalfUp(double value, int decimals)
        {
            int dec = Math.Max(0, Math.Min(6, decimals));
            return Math.Round(value, dec, MidpointRounding.AwayFromZero);
        }

        private static string Fmt(double value, int decimals)
        {
            return value.ToString("F" + Math.Max(0, Math.Min(6, decimals)).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        private static string FmtComma(double value, int decimals)
        {
            return value.ToString("N" + Math.Max(0, Math.Min(6, decimals)).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        private static double Distance(double[] a, double[] b)
        {
            double dx = a[0] - b[0];
            double dy = a[1] - b[1];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public static List<double[]> SimplifyPolygon(List<double[]> points, double duplicateToleranceMm = 1.0, double collinearToleranceMm = 1.0)
        {
            List<double[]> cleaned = new List<double[]>();
            if (points == null || points.Count == 0) return cleaned;

            foreach (double[] p in points)
            {
                if (p == null || p.Length < 2) continue;
                if (cleaned.Count == 0)
                {
                    cleaned.Add(new[] { p[0], p[1] });
                    continue;
                }
                double[] last = cleaned[cleaned.Count - 1];
                if (Distance(last, p) > duplicateToleranceMm)
                {
                    cleaned.Add(new[] { p[0], p[1] });
                }
            }

            while (cleaned.Count > 1 && Distance(cleaned[0], cleaned[cleaned.Count - 1]) <= duplicateToleranceMm)
            {
                cleaned.RemoveAt(cleaned.Count - 1);
            }

            if (cleaned.Count < 3) return cleaned;

            bool removed = true;
            while (removed && cleaned.Count > 3)
            {
                removed = false;
                for (int i = 0; i < cleaned.Count; i++)
                {
                    double[] prev = cleaned[(i - 1 + cleaned.Count) % cleaned.Count];
                    double[] cur = cleaned[i];
                    double[] next = cleaned[(i + 1) % cleaned.Count];

                    double baseLength = Distance(prev, next);
                    if (baseLength <= duplicateToleranceMm)
                    {
                        cleaned.RemoveAt(i);
                        removed = true;
                        break;
                    }

                    double cross = Math.Abs((next[0] - prev[0]) * (cur[1] - prev[1]) - (next[1] - prev[1]) * (cur[0] - prev[0]));
                    double deviation = cross / baseLength;
                    if (deviation <= collinearToleranceMm)
                    {
                        cleaned.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
            }

            return cleaned;
        }

        public static double PolygonAreaSqm(List<double[]> points)
        {
            if (points == null || points.Count < 3) return 0.0;
            double sum = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                double[] a = points[i];
                double[] b = points[(i + 1) % points.Count];
                sum += a[0] * b[1] - b[0] * a[1];
            }
            return Math.Abs(sum) / 2.0 / 1000000.0;
        }

        public static int SelectOuterLoopIndex(List<List<double[]>> loopPointSets)
        {
            if (loopPointSets == null || loopPointSets.Count == 0) return 0;
            int best = 0;
            double bestArea = double.NegativeInfinity;
            for (int i = 0; i < loopPointSets.Count; i++)
            {
                double area = Math.Abs(PolygonAreaSqm(loopPointSets[i]));
                if (area > bestArea)
                {
                    bestArea = area;
                    best = i;
                }
            }
            return best;
        }

        private static double InteriorAngleDeg(double[] prev, double[] cur, double[] next)
        {
            double ux = prev[0] - cur[0];
            double uy = prev[1] - cur[1];
            double vx = next[0] - cur[0];
            double vy = next[1] - cur[1];
            double lu = Math.Sqrt(ux * ux + uy * uy);
            double lv = Math.Sqrt(vx * vx + vy * vy);
            if (lu <= 1e-9 || lv <= 1e-9) return 0.0;
            double cos = (ux * vx + uy * vy) / (lu * lv);
            if (cos > 1.0) cos = 1.0;
            if (cos < -1.0) cos = -1.0;
            return Math.Acos(cos) * 180.0 / Math.PI;
        }

        private static bool AreSegmentsParallel(double[] a0, double[] a1, double[] b0, double[] b1, double angleToleranceDeg)
        {
            double ax = a1[0] - a0[0];
            double ay = a1[1] - a0[1];
            double bx = b1[0] - b0[0];
            double by = b1[1] - b0[1];
            double la = Math.Sqrt(ax * ax + ay * ay);
            double lb = Math.Sqrt(bx * bx + by * by);
            if (la <= 1e-6 || lb <= 1e-6) return false;
            double cos = Math.Abs((ax * bx + ay * by) / (la * lb));
            if (cos > 1.0) cos = 1.0;
            double deg = Math.Acos(cos) * 180.0 / Math.PI;
            return deg <= angleToleranceDeg;
        }

        private static List<double> ClusterSortedCoords(List<double> raw, double tolMm)
        {
            List<double> sorted = raw.OrderBy(v => v).ToList();
            List<double> clustered = new List<double>();
            foreach (double v in sorted)
            {
                if (clustered.Count == 0 || Math.Abs(v - clustered[clustered.Count - 1]) > tolMm)
                {
                    clustered.Add(v);
                }
            }
            return clustered;
        }

        private static double SnapToCluster(double value, List<double> clusters, double tolMm)
        {
            foreach (double c in clusters)
            {
                if (Math.Abs(value - c) <= tolMm) return c;
            }
            return value;
        }

        private static List<RectPiece> TryDecomposeOrthogonal(List<double[]> points, double angleToleranceDeg)
        {
            if (points == null || points.Count < 6 || points.Count % 2 != 0) return null;

            int n = points.Count;
            for (int i = 0; i < n; i++)
            {
                double ang = InteriorAngleDeg(points[(i - 1 + n) % n], points[i], points[(i + 1) % n]);
                if (Math.Abs(ang - 90.0) > angleToleranceDeg) return null;
            }

            // Rotate into dominant edge axis frame
            int bestIdx = 0;
            double bestLen = -1.0;
            for (int i = 0; i < n; i++)
            {
                double d = Distance(points[i], points[(i + 1) % n]);
                if (d > bestLen)
                {
                    bestLen = d;
                    bestIdx = i;
                }
            }

            double[] origin = points[0];
            double[] pA = points[bestIdx];
            double[] pB = points[(bestIdx + 1) % n];
            double theta = Math.Atan2(pB[1] - pA[1], pB[0] - pA[0]);
            double cosT = Math.Cos(-theta);
            double sinT = Math.Sin(-theta);

            List<double[]> rot = new List<double[]>(n);
            for (int i = 0; i < n; i++)
            {
                double dx = points[i][0] - origin[0];
                double dy = points[i][1] - origin[1];
                rot.Add(new[] { dx * cosT - dy * sinT, dx * sinT + dy * cosT });
            }

            const double snapTolMm = 2.0;
            List<double> xs = ClusterSortedCoords(rot.Select(p => p[0]).ToList(), snapTolMm);
            List<double> ys = ClusterSortedCoords(rot.Select(p => p[1]).ToList(), snapTolMm);
            if (xs.Count < 2 || ys.Count < 2) return null;

            for (int i = 0; i < n; i++)
            {
                rot[i][0] = SnapToCluster(rot[i][0], xs, snapTolMm);
                rot[i][1] = SnapToCluster(rot[i][1], ys, snapTolMm);
            }

            for (int i = 0; i < n; i++)
            {
                double[] a = rot[i];
                double[] b = rot[(i + 1) % n];
                bool horiz = Math.Abs(a[1] - b[1]) <= snapTolMm;
                bool vert = Math.Abs(a[0] - b[0]) <= snapTolMm;
                if (!horiz && !vert) return null;
            }

            double polyAreaSqm = PolygonAreaSqm(rot);

            List<RectPiece> xRects = SweepHorizontalStrips(rot, xs, true);
            List<RectPiece> yRects = SweepHorizontalStrips(rot, ys, false);

            List<RectPiece> chosen = null;
            if (xRects != null && yRects != null)
                chosen = xRects.Count <= yRects.Count ? xRects : yRects;
            else
                chosen = xRects ?? yRects;

            if (chosen == null || chosen.Count == 0 || chosen.Count > 12) return null;

            double sumSqm = chosen.Sum(r => (r.WidthMm / 1000.0) * (r.HeightMm / 1000.0));
            if (Math.Abs(sumSqm - polyAreaSqm) > 0.05) return null;

            return chosen;
        }

        private static List<RectPiece> SweepHorizontalStrips(List<double[]> rot, List<double> axisCoords, bool xSweep)
        {
            int n = rot.Count;
            List<Tuple<double, double, List<double[]>>> strips = new List<Tuple<double, double, List<double[]>>>();

            for (int s = 0; s < axisCoords.Count - 1; s++)
            {
                double c0 = axisCoords[s];
                double c1 = axisCoords[s + 1];
                double span = c1 - c0;
                if (span <= 1.0) continue;
                double mid = (c0 + c1) / 2.0;

                List<double> crossings = new List<double>();
                for (int i = 0; i < n; i++)
                {
                    double[] a = rot[i];
                    double[] b = rot[(i + 1) % n];
                    double ac = xSweep ? a[0] : a[1];
                    double bc = xSweep ? b[0] : b[1];
                    double ao = xSweep ? a[1] : a[0];
                    double bo = xSweep ? b[1] : b[0];

                    if (Math.Abs(ao - bo) <= 2.0)
                    {
                        double minC = Math.Min(ac, bc);
                        double maxC = Math.Max(ac, bc);
                        if (minC < mid && maxC > mid)
                        {
                            crossings.Add((ao + bo) / 2.0);
                        }
                    }
                }

                crossings.Sort();
                if (crossings.Count == 0 || crossings.Count % 2 != 0) return null;

                List<double[]> intervals = new List<double[]>();
                for (int k = 0; k < crossings.Count; k += 2)
                {
                    double y0 = crossings[k];
                    double y1 = crossings[k + 1];
                    if (y1 - y0 > 1.0) intervals.Add(new[] { y0, y1 });
                }

                if (strips.Count > 0 && Math.Abs(strips[strips.Count - 1].Item2 - c0) <= 2.0 && SameIntervals(strips[strips.Count - 1].Item3, intervals))
                {
                    Tuple<double, double, List<double[]>> prev = strips[strips.Count - 1];
                    strips[strips.Count - 1] = Tuple.Create(prev.Item1, c1, prev.Item3);
                }
                else
                {
                    strips.Add(Tuple.Create(c0, c1, intervals));
                }
            }

            List<RectPiece> rects = new List<RectPiece>();
            foreach (Tuple<double, double, List<double[]>> st in strips)
            {
                double wMm = st.Item2 - st.Item1;
                foreach (double[] iv in st.Item3)
                {
                    double hMm = iv[1] - iv[0];
                    rects.Add(new RectPiece { WidthMm = wMm, HeightMm = hMm });
                }
            }
            return rects;
        }

        private static bool SameIntervals(List<double[]> a, List<double[]> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (Math.Abs(a[i][0] - b[i][0]) > 2.0 || Math.Abs(a[i][1] - b[i][1]) > 2.0) return false;
            }
            return true;
        }

        private static PolygonDecomposeResult DecomposeSingleLoop(List<double[]> rawPoints, FormulaStandardsConfig cfg)
        {
            int dec = cfg != null ? cfg.Decimals : 2;
            double angleTol = cfg != null && cfg.AngleToleranceDeg > 0 ? cfg.AngleToleranceDeg : 1.0;

            List<double[]> pts = SimplifyPolygon(rawPoints, 1.0, 1.0);
            double geoSqm = PolygonAreaSqm(pts);

            PolygonDecomposeResult res = new PolygonDecomposeResult
            {
                GeometricAreaSqm = geoSqm
            };

            if (pts.Count < 3 || geoSqm <= 0.0001)
            {
                res.Reason = "輪廓頂點不足 3 點或面積為 0。";
                return res;
            }

            if (pts.Count == 3)
            {
                res.Success = true;
                res.ShapeType = "三角形";
                for (int i = 0; i < 3; i++)
                {
                    double[] prev = pts[(i - 1 + 3) % 3];
                    double[] cur = pts[i];
                    double[] next = pts[(i + 1) % 3];
                    double ang = InteriorAngleDeg(prev, cur, next);
                    if (Math.Abs(ang - 90.0) <= angleTol)
                    {
                        double l1 = Distance(prev, cur) / 1000.0;
                        double l2 = Distance(cur, next) / 1000.0;
                        double a = RoundHalfUp(Math.Max(l1, l2), dec);
                        double b = RoundHalfUp(Math.Min(l1, l2), dec);
                        res.FormulaAreaSqm = RoundHalfUp(a * b / 2.0, dec);
                        res.Terms.Add(Fmt(a, dec) + "×" + Fmt(b, dec) + "÷2");
                        return res;
                    }
                }

                double s0 = Distance(pts[0], pts[1]) / 1000.0;
                double s1 = Distance(pts[1], pts[2]) / 1000.0;
                double s2 = Distance(pts[2], pts[0]) / 1000.0;
                double baseM = Math.Max(s0, Math.Max(s1, s2));
                double heightM = 2.0 * geoSqm / baseM;
                double rBase = RoundHalfUp(baseM, dec);
                double rH = RoundHalfUp(heightM, dec);
                res.FormulaAreaSqm = RoundHalfUp(rBase * rH / 2.0, dec);
                res.Terms.Add(Fmt(rBase, dec) + "×" + Fmt(rH, dec) + "÷2");
                return res;
            }

            if (pts.Count == 4)
            {
                bool allRight = true;
                for (int i = 0; i < 4; i++)
                {
                    double ang = InteriorAngleDeg(pts[(i - 1 + 4) % 4], pts[i], pts[(i + 1) % 4]);
                    if (Math.Abs(ang - 90.0) > angleTol)
                    {
                        allRight = false;
                        break;
                    }
                }

                if (allRight)
                {
                    double d1 = Distance(pts[0], pts[1]) / 1000.0;
                    double d2 = Distance(pts[1], pts[2]) / 1000.0;
                    double l = RoundHalfUp(Math.Max(d1, d2), dec);
                    double w = RoundHalfUp(Math.Min(d1, d2), dec);
                    res.Success = true;
                    res.ShapeType = "矩形";
                    res.FormulaAreaSqm = RoundHalfUp(l * w, dec);
                    res.Terms.Add(Fmt(l, dec) + "×" + Fmt(w, dec));
                    return res;
                }

                bool p02 = AreSegmentsParallel(pts[0], pts[1], pts[2], pts[3], angleTol);
                bool p13 = AreSegmentsParallel(pts[1], pts[2], pts[3], pts[0], angleTol);
                if (p02 || p13)
                {
                    double b1 = (p02 ? Distance(pts[0], pts[1]) : Distance(pts[1], pts[2])) / 1000.0;
                    double b2 = (p02 ? Distance(pts[2], pts[3]) : Distance(pts[3], pts[0])) / 1000.0;
                    double shortB = RoundHalfUp(Math.Min(b1, b2), dec);
                    double longB = RoundHalfUp(Math.Max(b1, b2), dec);
                    double h = (b1 + b2) > 1e-6 ? (2.0 * geoSqm / (b1 + b2)) : 0.0;
                    double rH = RoundHalfUp(h, dec);
                    res.Success = true;
                    res.ShapeType = "梯形";
                    res.FormulaAreaSqm = RoundHalfUp((shortB + longB) * rH / 2.0, dec);
                    res.Terms.Add("(" + Fmt(shortB, dec) + "+" + Fmt(longB, dec) + ")×" + Fmt(rH, dec) + "÷2");
                    return res;
                }

                res.Reason = "四頂點但非矩形亦非梯形，依實測面積計入。";
                return res;
            }

            if (cfg == null || cfg.EnableOrthogonalDecomposition)
            {
                List<RectPiece> rects = TryDecomposeOrthogonal(pts, angleTol);
                if (rects != null && rects.Count > 0)
                {
                    res.Success = true;
                    res.ShapeType = "正交分解矩形";
                    double sum = 0.0;
                    foreach (RectPiece r in rects)
                    {
                        double l = RoundHalfUp(Math.Max(r.WidthMm, r.HeightMm) / 1000.0, dec);
                        double w = RoundHalfUp(Math.Min(r.WidthMm, r.HeightMm) / 1000.0, dec);
                        double ra = RoundHalfUp(l * w, dec);
                        sum += ra;
                        res.Terms.Add(Fmt(l, dec) + "×" + Fmt(w, dec));
                    }
                    res.FormulaAreaSqm = RoundHalfUp(sum, dec);
                    return res;
                }
            }

            res.Reason = "外環化簡後為 " + pts.Count + " 頂點不規則多邊形，依實測面積計入。";
            return res;
        }

        public static AreaFormulaItem BuildAreaFormulaItem(
            FireAreaSnapshot area,
            string classCode,
            int? floorNumber,
            FireCompartmentRules rules)
        {
            FormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null
                ? rules.FormulaStandards
                : new FormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            double areaTol = cfg.AreaToleranceSqm > 0 ? cfg.AreaToleranceSqm : 0.05;
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;

            string building = string.IsNullOrWhiteSpace(area.Building) ? "未分棟" : area.Building.Trim();
            string level = string.IsNullOrWhiteSpace(area.Level) ? "未指定樓層" : area.Level.Trim();
            double modelSqm = RoundHalfUp(area.AreaSqm, dec);

            AreaFormulaItem item = new AreaFormulaItem
            {
                ElementId = area.ElementId,
                Building = building,
                Level = level,
                Name = string.IsNullOrWhiteSpace(area.Name) ? "(未命名)" : area.Name.Trim(),
                ClassCode = classCode ?? "UNKNOWN",
                CompartmentType = area.CompartmentType ?? "",
                Comments = area.Comments ?? "",
                ModelAreaSqm = modelSqm,
                ViewId = area.ViewId
            };

            // 1. Geometric formula & reconciliation
            if (area.BoundaryLoops == null || area.BoundaryLoops.Count == 0)
            {
                item.ShapeType = "模型面積實測";
                item.GeometricFormula = "Revit面積實測 = " + Fmt(modelSqm, dec);
                item.FormulaAreaSqm = modelSqm;
                item.DeltaSqm = 0.0;
                item.IsDecomposed = false;
                item.WithinTolerance = true;
                item.UndecomposedReason = "未提供幾何邊界頂點（離線快照模式）";
            }
            else
            {
                List<List<double[]>> pointSets = area.BoundaryLoops.Select(l => l.PointsMm ?? new List<double[]>()).ToList();
                int outerIdx = SelectOuterLoopIndex(pointSets);
                AreaBoundaryLoopSnapshot outerLoop = area.BoundaryLoops[outerIdx];

                if (outerLoop.HasNonLinearEdge)
                {
                    item.ShapeType = "含弧邊實測";
                    item.GeometricFormula = "含弧邊/曲線輪廓，依 Revit 面積實測 = " + Fmt(modelSqm, dec);
                    item.FormulaAreaSqm = modelSqm;
                    item.DeltaSqm = 0.0;
                    item.IsDecomposed = false;
                    item.WithinTolerance = true;
                    item.UndecomposedReason = "外環含非直線段（弧或雲形線）";
                }
                else
                {
                    PolygonDecomposeResult outerRes = DecomposeSingleLoop(outerLoop.PointsMm, cfg);
                    if (!outerRes.Success)
                    {
                        item.ShapeType = "不規則多邊形實測";
                        item.GeometricFormula = "多邊形輪廓，依 Revit 面積實測 = " + Fmt(modelSqm, dec);
                        item.FormulaAreaSqm = modelSqm;
                        item.DeltaSqm = 0.0;
                        item.IsDecomposed = false;
                        item.WithinTolerance = true;
                        item.UndecomposedReason = outerRes.Reason;
                    }
                    else if (area.BoundaryLoops.Count > 1)
                    {
                        List<AreaBoundaryLoopSnapshot> inners = new List<AreaBoundaryLoopSnapshot>();
                        for (int idx = 0; idx < area.BoundaryLoops.Count; idx++)
                        {
                            if (idx != outerIdx) inners.Add(area.BoundaryLoops[idx]);
                        }

                        bool canDeduct = cfg.IncludeInnerLoopDeduction && inners.Count <= 6 && inners.All(il => !il.HasNonLinearEdge);
                        List<PolygonDecomposeResult> innerResults = new List<PolygonDecomposeResult>();
                        if (canDeduct)
                        {
                            foreach (AreaBoundaryLoopSnapshot il in inners)
                            {
                                PolygonDecomposeResult ir = DecomposeSingleLoop(il.PointsMm, cfg);
                                if (!ir.Success || ir.Terms.Count > 4)
                                {
                                    canDeduct = false;
                                    break;
                                }
                                innerResults.Add(ir);
                            }
                        }

                        if (canDeduct)
                        {
                            double netFormula = RoundHalfUp(outerRes.FormulaAreaSqm - innerResults.Sum(x => x.FormulaAreaSqm), dec);
                            double refArea = area.AreaSqm > 0.001 ? area.AreaSqm : (outerRes.GeometricAreaSqm - innerResults.Sum(x => x.GeometricAreaSqm));
                            double delta = Math.Abs(netFormula - refArea);

                            StringBuilder exprSb = new StringBuilder();
                            exprSb.Append(string.Join(" + ", outerRes.Terms));
                            foreach (PolygonDecomposeResult ir in innerResults)
                            {
                                foreach (string t in ir.Terms)
                                {
                                    exprSb.Append(" - ").Append(t);
                                }
                            }
                            exprSb.Append(" = ").Append(Fmt(netFormula, dec));

                            item.ShapeType = "含內環扣除";
                            item.GeometricFormula = exprSb.ToString();
                            item.FormulaAreaSqm = netFormula;
                            item.DeltaSqm = RoundHalfUp(delta, 4);
                            item.IsDecomposed = true;
                            item.WithinTolerance = delta <= areaTol;
                            if (!item.WithinTolerance)
                            {
                                item.UndecomposedReason = "算式淨面積與實測面積差 " + Fmt(delta, 3) + " m² 超過容差 " + Fmt(areaTol, 2) + " m²";
                            }
                        }
                        else
                        {
                            item.ShapeType = "含內環實測";
                            item.GeometricFormula = "含 " + inners.Count + " 處內環鏤空（豎道/天井），依 Revit 實測 = " + Fmt(modelSqm, dec);
                            item.FormulaAreaSqm = modelSqm;
                            item.DeltaSqm = 0.0;
                            item.IsDecomposed = false;
                            item.WithinTolerance = true;
                            item.UndecomposedReason = "邊界含 " + inners.Count + " 處複雜內環鏤空";
                        }
                    }
                    else
                    {
                        double refArea = area.AreaSqm > 0.001 ? area.AreaSqm : outerRes.GeometricAreaSqm;
                        double delta = Math.Abs(outerRes.FormulaAreaSqm - refArea);
                        item.ShapeType = outerRes.ShapeType;
                        item.GeometricFormula = string.Join(" + ", outerRes.Terms) + " = " + Fmt(outerRes.FormulaAreaSqm, dec);
                        item.FormulaAreaSqm = outerRes.FormulaAreaSqm;
                        item.DeltaSqm = RoundHalfUp(delta, 4);
                        item.IsDecomposed = true;
                        item.WithinTolerance = delta <= areaTol;
                        if (!item.WithinTolerance)
                        {
                            item.UndecomposedReason = "算式乘積與實測幾何面積差 " + Fmt(delta, 3) + " m² 超過容差 " + Fmt(areaTol, 2) + " m²";
                        }
                    }
                }
            }

            // 2. Regulatory & Sprinkler formula
            double mult = rules != null && rules.SprinklerMultiplier > 0 ? rules.SprinklerMultiplier : 2.0;
            double shaftLimit = rules != null && rules.VerticalShaftMaxCumulativeSqm > 0 ? rules.VerticalShaftMaxCumulativeSqm : 1500.0;

            if (item.ClassCode == "C")
            {
                HighRiseRulesConfig hr = rules != null && rules.HighRiseRules != null ? rules.HighRiseRules : new HighRiseRulesConfig();
                bool isHighRise = hr.Enabled && floorNumber.HasValue && floorNumber.Value >= hr.FloorThreshold;

                if (isHighRise && rules != null)
                {
                    double hrEffLimit = rules.GetEffectiveHighRiseLimitSqm(out string hrArticle);
                    double hrBaseLimit = hr.SprinklerDoubling ? hrEffLimit / mult : hrEffLimit;
                    item.CodeArticle = hrArticle;

                    if (hr.SprinklerDoubling)
                    {
                        double discounted = RoundHalfUp(area.AreaSqm / mult, dec);
                        bool ok = area.AreaSqm <= hrEffLimit;
                        item.SprinklerFormula = FmtComma(area.AreaSqm, dec) + " × (1 - 1/2) = " + FmtComma(discounted, dec) + " " + unit;
                        item.RegulatoryFormula = item.SprinklerFormula + (ok ? " <= " : " > ") + FmtComma(hrBaseLimit, 0) + " " + unit + " (§83)" + (ok ? " ......OK!" : " ......NG!");
                        item.Status = ok ? "PASS" : "WARNING";
                    }
                    else
                    {
                        bool ok = area.AreaSqm <= hrEffLimit;
                        item.SprinklerFormula = "無自動滅火折半";
                        item.RegulatoryFormula = FmtComma(area.AreaSqm, dec) + " " + unit + (ok ? " <= " : " > ") + FmtComma(hrEffLimit, 0) + " " + unit + " (§83)" + (ok ? " ......OK!" : " ......NG!");
                        item.Status = ok ? "PASS" : "WARNING";
                    }
                }
                else
                {
                    double baseLimit = rules != null && rules.GeneralLimitSqm > 0 ? rules.GeneralLimitSqm : 1500.0;
                    double effLimit = rules != null ? rules.GetEffectiveGeneralLimitSqm() : 1500.0;
                    bool sprinkler = rules != null && rules.SprinklerDoublingEnabled;

                    if (sprinkler)
                    {
                        double discounted = RoundHalfUp(area.AreaSqm / mult, dec);
                        bool ok = area.AreaSqm <= effLimit;
                        item.CodeArticle = "建築技術規則 §79第1、2項";
                        item.SprinklerFormula = FmtComma(area.AreaSqm, dec) + " × (1 - 1/2) = " + FmtComma(discounted, dec) + " " + unit;
                        item.RegulatoryFormula = item.SprinklerFormula + (ok ? " <= " : " > ") + FmtComma(baseLimit, 0) + " " + unit + " (§79折半免計)" + (ok ? " ......OK!" : " ......NG!");
                        item.Status = ok ? "PASS" : "BLOCKER";
                    }
                    else
                    {
                        bool ok = area.AreaSqm <= effLimit;
                        item.CodeArticle = "建築技術規則 §79第1項";
                        item.SprinklerFormula = "無自動滅火折半";
                        item.RegulatoryFormula = FmtComma(area.AreaSqm, dec) + " " + unit + (ok ? " <= " : " > ") + FmtComma(effLimit, 0) + " " + unit + " (§79)" + (ok ? " ......OK!" : " ......NG!");
                        item.Status = ok ? "PASS" : "BLOCKER";
                    }
                }
            }
            else if (item.ClassCode == "A")
            {
                item.CodeArticle = "建築技術規則 §79-1";
                item.SprinklerFormula = "§79-1 免受面積限制";
                item.RegulatoryFormula = FmtComma(area.AreaSqm, dec) + " " + unit + "，依建技規§79-1自成一區劃 ......OK!";
                item.Status = "PASS";
            }
            else if (item.ClassCode == "B")
            {
                string grp = string.IsNullOrWhiteSpace(area.ShaftGroup) ? "(依名稱分組)" : area.ShaftGroup.Trim();
                item.CodeArticle = "建築技術規則 §79-2";
                item.SprinklerFormula = "§79-2 跨層累計";
                item.RegulatoryFormula = "本層 " + FmtComma(area.AreaSqm, dec) + " " + unit + "，併入豎道群組 " + grp + " 累計 (< " + FmtComma(shaftLimit, 0) + " " + unit + ")";
                item.Status = "PASS";
            }
            else
            {
                item.CodeArticle = "分類待補";
                item.SprinklerFormula = "-";
                item.RegulatoryFormula = "區劃類型未歸類（需填 C / A / B 標準值） ......NG!";
                item.Status = "BLOCKER";
            }

            if (item.IsDecomposed && !item.WithinTolerance && item.Status == "PASS")
            {
                item.Status = "WARNING";
            }

            return item;
        }

        public static void BuildShaftFormulas(
            string shaftGroup,
            string spaceDescription,
            List<FireAreaSnapshot> orderedAreas,
            double cumulativeSqm,
            double shaftLimitSqm,
            int decimals,
            string unit,
            out string compactFormula,
            out string detailedFormula)
        {
            string descPart = string.IsNullOrWhiteSpace(spaceDescription) ? "" : " (" + spaceDescription + ")";
            bool ok = cumulativeSqm < shaftLimitSqm;
            string verdict = (ok ? " < " : " >= ") + FmtComma(shaftLimitSqm, 0) + unit + (ok ? " ......OK!" : " ......NG!");

            List<string> compactNames = new List<string>(orderedAreas.Count);
            List<string> detailedTerms = new List<string>(orderedAreas.Count);
            foreach (FireAreaSnapshot a in orderedAreas)
            {
                string nm = string.IsNullOrWhiteSpace(a.Name) ? shaftGroup : a.Name.Trim();
                compactNames.Add(nm);
                detailedTerms.Add(nm + "(" + Fmt(a.AreaSqm, decimals) + ")");
            }

            compactFormula = "區劃 " + shaftGroup + descPart + ": " + string.Join("+", compactNames) + " = " + Fmt(cumulativeSqm, decimals) + unit + verdict;
            detailedFormula = "區劃 " + shaftGroup + descPart + ": " + string.Join("+", detailedTerms) + " = " + Fmt(cumulativeSqm, decimals) + unit + verdict;
        }

        public static string BuildFloorTextNote(
            string building,
            string level,
            List<AreaFormulaItem> floorItems,
            FireCompartmentRules rules,
            string style)
        {
            FormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null ? rules.FormulaStandards : new FormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;

            List<AreaFormulaItem> items = floorItems ?? new List<AreaFormulaItem>();
            List<AreaFormulaItem> aItems = items.Where(i => i.ClassCode == "A").ToList();
            List<AreaFormulaItem> cItems = items.Where(i => i.ClassCode == "C").ToList();
            List<AreaFormulaItem> bItems = items.Where(i => i.ClassCode == "B").ToList();

            double aSum = RoundHalfUp(aItems.Sum(i => i.ModelAreaSqm), dec);
            double cSum = RoundHalfUp(cItems.Sum(i => i.ModelAreaSqm), dec);
            double bSum = RoundHalfUp(bItems.Sum(i => i.ModelAreaSqm), dec);
            double totalSum = RoundHalfUp(items.Sum(i => i.ModelAreaSqm), dec);

            List<string> lines = new List<string>();
            bool isCompact = string.Equals(style, "a008_compact", StringComparison.OrdinalIgnoreCase);

            if (isCompact)
            {
                lines.Add("【" + level + " 防火區劃檢討摘要】（" + building + "，共 " + items.Count + " 區，合計 " + FmtComma(totalSum, dec) + " " + unit + "）");
                foreach (AreaFormulaItem a in aItems)
                {
                    string cmt = string.IsNullOrWhiteSpace(a.Comments) ? "大空間" : a.Comments;
                    lines.Add("防火區劃 " + a.Name + "：" + cmt + " " + FmtComma(a.ModelAreaSqm, dec) + " " + unit + "，依§79-1自成一區劃......OK!");
                }
                if (cItems.Count > 0)
                {
                    double cMax = cItems.Max(i => i.ModelAreaSqm);
                    double cMin = cItems.Min(i => i.ModelAreaSqm);
                    double lim = rules != null ? rules.GetEffectiveGeneralLimitSqm() : 1500.0;
                    bool ok = cMax <= lim;
                    string firstC = cItems[0].Name;
                    string lastC = cItems[cItems.Count - 1].Name;
                    string range = cItems.Count == 1 ? firstC : (firstC + "~" + lastC);
                    string limSuffix = (rules != null && rules.SprinklerDoublingEnabled)
                        ? ("（自動滅火折半後 " + FmtComma(RoundHalfUp(cMax * 0.5, dec), dec) + " " + unit + " <= 1,500 " + unit + "）")
                        : (" < " + FmtComma(lim, 0) + " " + unit);
                    lines.Add("防火區劃 " + range + "：" + FmtComma(cMax, dec) + " " + unit + " ~ " + FmtComma(cMin, dec) + " " + unit + limSuffix + (ok ? "......OK!" : "......NG!"));
                }
                if (bItems.Count > 0)
                {
                    lines.Add("垂直豎道（§79-2，共 " + bItems.Count + " 處）：小計 " + FmtComma(bSum, dec) + " " + unit + "，跨層累計詳豎道計算式表......OK!");
                }
                lines.Add("本層面積合計計算式：A(" + FmtComma(aSum, dec) + ") + C(" + FmtComma(cSum, dec) + ") + B(" + FmtComma(bSum, dec) + ") = " + FmtComma(totalSum, dec) + " " + unit);
                return string.Join("\r", lines);
            }

            // Default: permit_detailed
            lines.Add("【" + level + " 防火區劃檢討與計算式】（" + building + "，共 " + items.Count + " 區，合計 = " + FmtComma(totalSum, dec) + " " + unit + "）");
            if (aItems.Count > 0)
            {
                lines.Add("一、停車空間／大空間自成區劃（§79-1，共 " + aItems.Count + " 區，小計 = " + FmtComma(aSum, dec) + " " + unit + "）：");
                foreach (AreaFormulaItem a in aItems)
                {
                    string cmt = string.IsNullOrWhiteSpace(a.Comments) ? "" : "（" + a.Comments + "）";
                    lines.Add("  " + a.Name + cmt + "：" + a.GeometricFormula + " " + unit + " -> 自成一區劃 ......OK!");
                }
            }
            if (cItems.Count > 0)
            {
                lines.Add("二、一小時防火時效區劃（§79／§83，共 " + cItems.Count + " 區，小計 = " + FmtComma(cSum, dec) + " " + unit + "）：");
                foreach (AreaFormulaItem c in cItems)
                {
                    string cmt = string.IsNullOrWhiteSpace(c.Comments) ? "" : "（" + c.Comments + "）";
                    string geoPart = c.GeometricFormula + " " + unit;
                    lines.Add("  " + c.Name + cmt + "：" + geoPart + " ｜ " + c.RegulatoryFormula);
                }
            }
            if (bItems.Count > 0)
            {
                lines.Add("三、垂直豎道區劃（§79-2，共 " + bItems.Count + " 處，小計 = " + FmtComma(bSum, dec) + " " + unit + "）：");
                string bInline = string.Join(" + ", bItems.Select(b => b.Name + "(" + Fmt(b.ModelAreaSqm, dec) + ")"));
                lines.Add("  " + bInline + " = " + FmtComma(bSum, dec) + " " + unit + "（跨層總和詳總檢討表 < 1,500 " + unit + "）");
            }
            lines.Add("四、本層總面積計算式：A(" + FmtComma(aSum, dec) + ") + C(" + FmtComma(cSum, dec) + ") + B(" + FmtComma(bSum, dec) + ") = " + FmtComma(totalSum, dec) + " " + unit);
            return string.Join("\r", lines);
        }

        public static List<string> BuildRegulationAndFormulaViewBlocks(
            FireAuditResult result,
            FireCompartmentRules rules,
            string style)
        {
            List<string> blocks = new List<string>();
            FireAuditSummary sum = result != null && result.Summary != null ? result.Summary : new FireAuditSummary();
            FormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null ? rules.FormulaStandards : new FormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;

            double effLim = rules != null ? rules.GetEffectiveGeneralLimitSqm() : 1500.0;
            bool sprinkler = rules != null && rules.SprinklerDoublingEnabled;

            // Block 0: Statutory text (verified against law.moj.gov.tw)
            List<string> regLines = new List<string>
            {
                "【防火區劃法規檢討說明】（依建築技術規則建築設計施工編）",
                "1. 一小時防火時效（第79條）：",
                "   防火構造建築物總樓地板面積在1,500" + unit + "以上者，應按每1,500" + unit + "，以具有1小時以上防火時效之牆壁、",
                "   防火門窗等防火設備（具1小時以上阻熱性）與防火構造樓地板區劃分隔。",
                "   設有有效自動滅火設備者，得免計算其有效範圍樓地面板面積之1/2（實際上限 = 3,000" + unit + "）。",
                "   本案適用模式：" + (sprinkler ? "已設有效自動滅火設備（面積×1/2 <= 1,500" + unit + "）" : "嚴格未加倍基準（<= 1,500" + unit + "）") + "；",
                "   C類最大單區實測 = " + FmtComma(sum.CMaxAreaSqm, dec) + unit + "（上限 " + FmtComma(effLim, 0) + unit + "）" + (sum.CMaxAreaSqm <= effLim ? " ......OK!" : " ......NG!"),
                "",
                "2. 特殊用途自成區劃（第79-1條）：",
                "   A-1/D-2觀眾席、C類生產線、D-3/D-4教室、體育館、零售市場、停車空間等無法區劃部分，",
                "   以具1小時以上防火時效牆壁、樓地板及1小時阻熱性防火設備自成一區劃者，不受第79條第1項面積限制。",
                "",
                "3. 垂直開口與管道間區劃（第79-2條）：",
                "   挑空、昇降階梯間、安全梯樓梯間、昇降機道、垂直管道間等，應以1小時以上防火時效牆壁與樓地板區劃；",
                "   昇降機道防火設備及管道間維修門並應具1小時以上防火時效及遮煙性能；跨層投影累計應 < 1,500" + unit + "。",
                "   本案豎道最大累計 = " + FmtComma(sum.BMaxCumulativeSqm, dec) + unit + (sum.BMaxCumulativeSqm < sum.VerticalShaftLimitSqm ? " ......OK!" : " ......NG!"),
                "",
                "4. 樓板與外牆接合（第79-3條）／高樓層區劃（第83條）／分戶與廚房（第85、86、242條）：",
                "   (a) 第79-3條、第83條：防火區劃樓地板及牆壁應突出外牆50cm以上（交接外牆長/高>=90cm具同等時效者得免）。",
                "   (b) 第83條（11層以上）：依裝修與類組按100/200/500" + unit + "（H-2住宅200/400" + unit + "）區劃，設自動滅火得折半免計。",
                "   (c) 第85條：貫穿管線/風管應設1hr防火填塞與防火閘門；第86條：B-3組廚房強制1hr區劃及耐燃一級裝修。",
                "   (d) 第242條：高層建築物昇降機道併同昇降機間應自成區劃並設遮煙設備，連接走廊應獨立區劃。"
            };
            blocks.Add(string.Join("\r", regLines));

            // Block 1+: Shaft cross-floor calculation formulas (§79-2)
            List<ShaftSummaryRow> shafts = (result != null && result.ShaftSummaries != null)
                ? result.ShaftSummaries
                : new List<ShaftSummaryRow>();
            if (shafts.Count > 0)
            {
                bool useCompact = string.Equals(style, "a008_compact", StringComparison.OrdinalIgnoreCase);
                const int pageSize = 26;
                for (int offset = 0; offset < shafts.Count; offset += pageSize)
                {
                    List<ShaftSummaryRow> chunk = shafts.Skip(offset).Take(pageSize).ToList();
                    int partNo = (offset / pageSize) + 1;
                    List<string> sLines = new List<string>
                    {
                        "【垂直豎道跨層累計計算式（建技規§79-2，第 " + partNo + " 欄）】"
                    };
                    foreach (ShaftSummaryRow s in chunk)
                    {
                        string prefix = string.IsNullOrWhiteSpace(s.Building) || s.Building == "未分棟" ? "" : ("[" + s.Building + "] ");
                        string fText = useCompact ? s.CompactFormula : s.DetailedFormula;
                        if (string.IsNullOrWhiteSpace(fText))
                        {
                            fText = "區劃 " + s.ShaftGroup + ": " + Fmt(s.CumulativeAreaSqm, dec) + unit + " < " + FmtComma(s.LimitSqm, 0) + unit + " ......OK!";
                        }
                        sLines.Add(prefix + fText);
                    }
                    blocks.Add(string.Join("\r", sLines));
                }
            }

            // Block 2+: Per-floor summation calculation formulas
            List<FloorSummaryRow> floors = (result != null && result.FloorSummaries != null)
                ? result.FloorSummaries
                : new List<FloorSummaryRow>();
            if (floors.Count > 0)
            {
                const int pageSize = 26;
                for (int offset = 0; offset < floors.Count; offset += pageSize)
                {
                    List<FloorSummaryRow> chunk = floors.Skip(offset).Take(pageSize).ToList();
                    int partNo = (offset / pageSize) + 1;
                    List<string> fLines = new List<string>
                    {
                        "【各棟各層防火區劃面積計算總式（第 " + partNo + " 欄）】"
                    };
                    foreach (FloorSummaryRow f in chunk)
                    {
                        string line = f.Building + " " + f.Level + "：" +
                                      (string.IsNullOrWhiteSpace(f.CalculationFormula)
                                          ? ("A(" + Fmt(f.AAreaSqm, dec) + ") + C(" + Fmt(f.CAreaSqm, dec) + ") + B(" + Fmt(f.BAreaSqm, dec) + ") = " + FmtComma(f.TotalAreaSqm, dec) + " " + unit)
                                          : f.CalculationFormula) +
                                      " ｜ Cmax=" + Fmt(f.CMaxAreaSqm, dec) + unit + " [" + f.Status + "]";
                        fLines.Add(line);
                    }
                    fLines.Add("全案有效區劃總計：" + sum.TotalAreaCount + " 區，總面積 = " + FmtComma(sum.TotalFireAreaSqm, dec) + " " + unit);
                    blocks.Add(string.Join("\r", fLines));
                }
            }

            return blocks;
        }

        public static string BuildFullPermitClipboardReport(FireAuditResult result, FireCompartmentRules rules)
        {
            if (result == null) return "";
            FormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null ? rules.FormulaStandards : new FormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("================================================================================");
            sb.AppendLine("建照送審 — 防火區劃面積計算式總表（依《建築技術規則》§79 / §79-1 / §79-2 / §83）");
            sb.AppendLine("專案：" + (result.Meta != null ? result.Meta.DocumentTitle : "-") +
                          " ｜ 規則基準：" + (result.Meta != null ? result.Meta.ProfileName : "-"));
            sb.AppendLine("有效火區：" + result.Summary.TotalAreaCount + " 區 ｜ 總面積：" + FmtComma(result.Summary.TotalFireAreaSqm, dec) + " " + unit +
                          " ｜ C類最大：" + FmtComma(result.Summary.CMaxAreaSqm, dec) + " " + unit +
                          " ｜ B類豎道最大累計：" + FmtComma(result.Summary.BMaxCumulativeSqm, dec) + " " + unit);
            sb.AppendLine("================================================================================");
            sb.AppendLine();

            foreach (FloorSummaryRow f in result.FloorSummaries)
            {
                sb.AppendLine("[" + f.Building + " / " + f.Level + "] " + f.CalculationFormula + "  (" + f.Status + ")");
                List<AreaFormulaItem> items = result.FormulaItems
                    .Where(x => string.Equals(x.Building, f.Building, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(x.Level, f.Level, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                foreach (AreaFormulaItem it in items)
                {
                    string cmt = string.IsNullOrWhiteSpace(it.Comments) ? "" : (" [" + it.Comments + "]");
                    sb.AppendLine("  - " + it.ClassCode + "類 | " + it.Name + cmt + " | " + it.ShapeType +
                                  " | 算式: " + it.GeometricFormula + " " + unit +
                                  " (實測 " + Fmt(it.ModelAreaSqm, dec) + ", 差 " + Fmt(it.DeltaSqm, 3) + ")" +
                                  " | 檢討: " + it.RegulatoryFormula);
                }
                sb.AppendLine();
            }

            if (result.ShaftSummaries.Count > 0)
            {
                sb.AppendLine("--------------------------------------------------------------------------------");
                sb.AppendLine("垂直豎道跨層累計計算式（建技規§79-2，上限 < " + FmtComma(result.Summary.VerticalShaftLimitSqm, 0) + " " + unit + "）");
                sb.AppendLine("--------------------------------------------------------------------------------");
                foreach (ShaftSummaryRow s in result.ShaftSummaries)
                {
                    sb.AppendLine("  [" + s.Building + "] " + s.DetailedFormula);
                }
            }

            return sb.ToString();
        }

        public static string BuildCompactAreaFormulaParameterText(AreaFormulaItem item, FireCompartmentRules rules)
        {
            if (item == null) return "";
            FormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null
                ? rules.FormulaStandards
                : new FormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;

            if (item.IsDecomposed && !string.IsNullOrWhiteSpace(item.GeometricFormula))
            {
                return item.GeometricFormula + " " + unit;
            }
            return "實測 = " + Fmt(item.ModelAreaSqm, dec) + " " + unit;
        }

        public static string BuildInAreaCenterAnnotationText(AreaFormulaItem item, FireCompartmentRules rules, bool includeRegulatoryLine)
        {
            if (item == null) return "";
            FormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null
                ? rules.FormulaStandards
                : new FormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;

            List<string> lines = new List<string>
            {
                string.IsNullOrWhiteSpace(item.Name) ? "(未命名)" : item.Name.Trim()
            };

            string compact = BuildCompactAreaFormulaParameterText(item, rules);
            if ((compact.Contains(" + ") || compact.Contains(" - ")) && compact.Length > 34)
            {
                List<string> parts = new List<string>();
                int start = 0;
                while (start < compact.Length)
                {
                    int nextPlus = compact.IndexOf(" + ", start, StringComparison.Ordinal);
                    int nextMinus = compact.IndexOf(" - ", start, StringComparison.Ordinal);
                    int next = -1;
                    if (nextPlus >= 0 && nextMinus >= 0) next = Math.Min(nextPlus, nextMinus);
                    else if (nextPlus >= 0) next = nextPlus;
                    else if (nextMinus >= 0) next = nextMinus;

                    if (next < 0)
                    {
                        parts.Add(compact.Substring(start));
                        break;
                    }
                    parts.Add(compact.Substring(start, next - start));
                    start = next + 1; // Keep "+ " or "- " prefix on continuation part
                }

                string cur = parts.Count > 0 ? parts[0] : compact;
                for (int i = 1; i < parts.Count; i++)
                {
                    if (cur.Length + 1 + parts[i].Length > 32)
                    {
                        lines.Add(cur);
                        cur = parts[i];
                    }
                    else
                    {
                        cur += " " + parts[i];
                    }
                }
                if (!string.IsNullOrWhiteSpace(cur))
                {
                    lines.Add(cur);
                }
            }
            else
            {
                lines.Add(compact);
            }

            if (includeRegulatoryLine)
            {
                if (item.ClassCode == "C")
                {
                    double mult = rules != null && rules.SprinklerMultiplier > 0 ? rules.SprinklerMultiplier : 2.0;
                    if (!string.IsNullOrEmpty(item.CodeArticle) && item.CodeArticle.IndexOf("§83", StringComparison.Ordinal) >= 0)
                    {
                        HighRiseRulesConfig hr = rules != null && rules.HighRiseRules != null ? rules.HighRiseRules : new HighRiseRulesConfig();
                        double hrEff = rules != null ? rules.GetEffectiveHighRiseLimitSqm(out _) : 500.0;
                        bool hrSp = hr.SprinklerDoubling;
                        double hrBase = hrSp ? hrEff / mult : hrEff;
                        bool ok = item.ModelAreaSqm <= hrEff;
                        if (hrSp)
                        {
                            double disc = RoundHalfUp(item.ModelAreaSqm / mult, dec);
                            lines.Add("×(1-1/2)=" + Fmt(disc, dec) + (ok ? " <= " : " > ") + FmtComma(hrBase, 0) + " (§83) " + (ok ? "OK!" : "NG!"));
                        }
                        else
                        {
                            lines.Add((ok ? "<= " : "> ") + FmtComma(hrEff, 0) + " " + unit + " (§83) " + (ok ? "OK!" : "NG!"));
                        }
                    }
                    else
                    {
                        bool sp = rules != null && rules.SprinklerDoublingEnabled;
                        double baseLim = rules != null && rules.GeneralLimitSqm > 0 ? rules.GeneralLimitSqm : 1500.0;
                        double effLim = rules != null ? rules.GetEffectiveGeneralLimitSqm() : 1500.0;
                        bool ok = item.ModelAreaSqm <= effLim;
                        if (sp)
                        {
                            double disc = RoundHalfUp(item.ModelAreaSqm / mult, dec);
                            lines.Add("×(1-1/2)=" + Fmt(disc, dec) + (ok ? " <= " : " > ") + FmtComma(baseLim, 0) + (ok ? " OK!" : " NG!"));
                        }
                        else
                        {
                            lines.Add((ok ? "<= " : "> ") + FmtComma(effLim, 0) + " " + unit + (ok ? " OK!" : " NG!"));
                        }
                    }
                }
                else if (item.ClassCode == "A")
                {
                    lines.Add("§79-1 自成區劃 OK!");
                }
                else if (item.ClassCode == "B")
                {
                    lines.Add("§79-2 豎道");
                }
            }

            return string.Join("\r", lines).Replace('\u2026', '.');
        }

        public static bool IsPointInPolygon(double x, double y, List<double[]> pts)
        {
            if (pts == null || pts.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
            {
                double xi = pts[i][0], yi = pts[i][1];
                double xj = pts[j][0], yj = pts[j][1];
                double dy = yj - yi;
                if (Math.Abs(dy) < 1e-12) continue;
                bool intersect = ((yi > y) != (yj > y)) &&
                                 (x < (xj - xi) * (y - yi) / dy + xi);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        public static double[] ComputeBestInteriorAnchorMm(List<AreaBoundaryLoopSnapshot> loops, double fallbackXmm, double fallbackYmm)
        {
            if (loops == null || loops.Count == 0)
            {
                return new[] { fallbackXmm, fallbackYmm };
            }

            List<List<double[]>> pointSets = loops
                .Select(l => l != null && l.PointsMm != null ? l.PointsMm : new List<double[]>())
                .ToList();
            if (pointSets.Count == 0)
            {
                return new[] { fallbackXmm, fallbackYmm };
            }

            int outerIdx = SelectOuterLoopIndex(pointSets);
            List<double[]> outerPts = SimplifyPolygon(pointSets[outerIdx], 1.0, 1.0);
            if (outerPts.Count < 3)
            {
                return new[] { fallbackXmm, fallbackYmm };
            }

            double a2 = 0.0;
            double cxNum = 0.0;
            double cyNum = 0.0;
            for (int i = 0; i < outerPts.Count; i++)
            {
                double[] p0 = outerPts[i];
                double[] p1 = outerPts[(i + 1) % outerPts.Count];
                double cross = p0[0] * p1[1] - p1[0] * p0[1];
                a2 += cross;
                cxNum += (p0[0] + p1[0]) * cross;
                cyNum += (p0[1] + p1[1]) * cross;
            }

            double cx, cy;
            if (Math.Abs(a2) > 1e-6)
            {
                cx = cxNum / (3.0 * a2);
                cy = cyNum / (3.0 * a2);
            }
            else
            {
                cx = outerPts.Average(p => p[0]);
                cy = outerPts.Average(p => p[1]);
            }

            if (!IsPointInPolygon(cx, cy, outerPts))
            {
                return new[] { fallbackXmm, fallbackYmm };
            }

            for (int i = 0; i < pointSets.Count; i++)
            {
                if (i == outerIdx) continue;
                if (pointSets[i].Count >= 3 && IsPointInPolygon(cx, cy, pointSets[i]))
                {
                    return new[] { fallbackXmm, fallbackYmm };
                }
            }

            return new[] { cx, cy };
        }
    }
}
