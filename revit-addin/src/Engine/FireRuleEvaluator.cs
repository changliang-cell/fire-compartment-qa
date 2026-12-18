using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.Engine
{
    public static class FireRuleEvaluator
    {
        private static bool ContainsIgnoreCase(string source, string value)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(value)) return false;
            return source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsAny(string source, IEnumerable<string> keywords)
        {
            if (string.IsNullOrEmpty(source) || keywords == null) return false;
            foreach (string kw in keywords)
            {
                if (!string.IsNullOrEmpty(kw) && ContainsIgnoreCase(source, kw)) return true;
            }
            return false;
        }

        private static string FirstHit(string source, IEnumerable<string> keywords)
        {
            if (string.IsNullOrEmpty(source) || keywords == null) return null;
            foreach (string kw in keywords)
            {
                if (!string.IsNullOrEmpty(kw) && ContainsIgnoreCase(source, kw)) return kw;
            }
            return null;
        }

        public static int? ParseFloorNumber(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return null;
            string s = levelName.Trim().ToUpperInvariant();
            if (Regex.IsMatch(s, @"^(R\d*F?|RF|PH\d*|ROOF|屋突|屋頂)") || s.IndexOf("屋突", StringComparison.Ordinal) >= 0 || s.IndexOf("屋頂", StringComparison.Ordinal) >= 0)
            {
                return null;
            }

            Match m = Regex.Match(s, @"B(\d+)");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int bNum)) return -bNum;

            m = Regex.Match(s, @"地下(\d+)");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int dNum)) return -dNum;

            m = Regex.Match(s, @"^(\d+)F");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int fNum)) return fNum;

            m = Regex.Match(s, @"(\d+)FL?");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int flNum)) return flNum;

            m = Regex.Match(s, @"地上(\d+)層?");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int upNum)) return upNum;

            m = Regex.Match(s, @"^(\d+)層");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int chNum)) return chNum;

            return null;
        }

        private static int FloorSortRank(string levelName, int? floorNumber)
        {
            if (floorNumber.HasValue) return floorNumber.Value;
            string s = (levelName ?? "").Trim().ToUpperInvariant();
            if (s.IndexOf("R", StringComparison.Ordinal) == 0 || s.IndexOf("屋", StringComparison.Ordinal) >= 0 || s.IndexOf("PH", StringComparison.Ordinal) == 0)
            {
                return 9000;
            }
            return 8000;
        }

        private static string ClassifyType(string rawType, FireCompartmentRules rules, out bool isTypo)
        {
            isTypo = false;
            string s = (rawType ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return "UNKNOWN";

            if (rules.TypeTypoAlerts != null && ContainsAny(s, rules.TypeTypoAlerts))
            {
                isTypo = true;
                return "TYPO";
            }

            if (rules.ClassDefinitions != null)
            {
                foreach (string kind in new[] { "C", "A", "B" })
                {
                    if (!rules.ClassDefinitions.TryGetValue(kind, out FireClassDefinition def) || def == null) continue;
                    if (string.Equals(s, def.CanonicalName, StringComparison.OrdinalIgnoreCase)) return kind;
                    if (def.Aliases != null && def.Aliases.Any(a => string.Equals(s, a, StringComparison.OrdinalIgnoreCase))) return kind;
                }
            }

            if (ContainsIgnoreCase(s, "一小時") || ContainsIgnoreCase(s, "1小時")) return "C";
            if (ContainsIgnoreCase(s, "大空間") || ContainsIgnoreCase(s, "停車")) return "A";
            if (ContainsIgnoreCase(s, "垂直") || ContainsIgnoreCase(s, "豎道")) return "B";
            return "UNKNOWN";
        }

        private static string InferShaftFallback(string areaName)
        {
            string s = (areaName ?? "").Trim();
            Match m = Regex.Match(s, @"B[0-9]+([_\-][0-9]+)?", RegexOptions.IgnoreCase);
            return m.Success ? m.Value.ToUpperInvariant() : s;
        }

        private sealed class FloorBucket
        {
            public string Building;
            public string Level;
            public int? FloorNumber;
            public int CCount;
            public double CAreaSqm;
            public double CMaxAreaSqm;
            public int ACount;
            public double AAreaSqm;
            public int BCount;
            public double BAreaSqm;
            public double TotalAreaSqm;
            public bool HasBlocker;
            public bool HasWarning;
        }

        private sealed class ShaftBucket
        {
            public string Building;
            public string ShaftGroup;
            public HashSet<string> Levels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public List<FireAreaSnapshot> Areas = new List<FireAreaSnapshot>();
            public double CumulativeSqm;
            public List<long> ElementIds = new List<long>();
            public long SampleViewId;
        }

        private static string NaturalKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s, @"\d+", m => m.Value.PadLeft(6, '0'));
        }

        private sealed class MicroBucket
        {
            public string Building;
            public string Level;
            public int Count;
            public double TotalSqm;
            public List<long> ElementIds = new List<long>();
            public long ViewId;
        }

        public static FireAuditResult Evaluate(FireModelSnapshot snapshot, FireCompartmentRules rules, long elapsedMsOverride = -1)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (rules == null) throw new ArgumentNullException(nameof(rules));

            Stopwatch sw = Stopwatch.StartNew();
            List<FireIssueItem> issues = new List<FireIssueItem>();

            void AddIssue(
                string code, string group, string severity, string codeArticle,
                string building, string level, string targetName,
                string message, string measuredValue, string limitValue, string suggestion,
                IEnumerable<long> elementIds = null, long viewId = 0, long sheetId = 0)
            {
                List<long> ids = elementIds != null
                    ? elementIds.Where(x => x > 0).Distinct().ToList()
                    : new List<long>();
                issues.Add(new FireIssueItem
                {
                    Code = code ?? "",
                    Group = group ?? "",
                    Severity = (severity ?? "INFO").ToUpperInvariant(),
                    CodeArticle = codeArticle ?? "-",
                    Building = string.IsNullOrWhiteSpace(building) ? "-" : building,
                    Level = string.IsNullOrWhiteSpace(level) ? "-" : level,
                    TargetName = string.IsNullOrWhiteSpace(targetName) ? "-" : targetName,
                    Message = message ?? "",
                    MeasuredValue = measuredValue ?? "-",
                    LimitValue = limitValue ?? "-",
                    Suggestion = suggestion ?? "",
                    ElementIds = ids,
                    ViewId = viewId,
                    SheetId = sheetId
                });
            }

            double effCLimit = rules.GetEffectiveGeneralLimitSqm();
            double warnRatio = rules.WarnRatio > 0 && rules.WarnRatio <= 1 ? rules.WarnRatio : 0.90;
            double cWarnThreshold = effCLimit * warnRatio;
            HighRiseRulesConfig hrCfg = rules.HighRiseRules ?? new HighRiseRulesConfig();
            double effHighRiseLimit = rules.GetEffectiveHighRiseLimitSqm(out string hrArticleClause);
            double shaftLimit = rules.VerticalShaftMaxCumulativeSqm > 0 ? rules.VerticalShaftMaxCumulativeSqm : 1500.0;
            double shaftWarnRatio = rules.VerticalShaftWarnRatio > 0 && rules.VerticalShaftWarnRatio <= 1 ? rules.VerticalShaftWarnRatio : 0.90;
            double shaftWarn = shaftLimit * shaftWarnRatio;
            FireDrawingStandardsConfig ds = rules.DrawingStandards ?? new FireDrawingStandardsConfig();
            FormulaStandardsConfig formulaCfg = rules.FormulaStandards ?? new FormulaStandardsConfig();
            int formulaDecimals = Math.Max(0, Math.Min(6, formulaCfg.Decimals));
            string formulaUnit = string.IsNullOrWhiteSpace(formulaCfg.AreaUnitLabel) ? "m²" : formulaCfg.AreaUnitLabel;

            // FC-01: Foundation & Shared Params
            if (!snapshot.FireSchemeFound)
            {
                AddIssue(
                    "FC-01-SCHEME", "FC-01", "BLOCKER", "Revit 標準底盤",
                    "-", "-", "AreaScheme",
                    "模型中找不到符合命名規則之「防火區劃面積」Area Scheme。",
                    "0 個", "1 個方案",
                    "請於 Revit「面積與體積計算 → 面積配置」建立「防火區劃面積」。");
            }

            if (snapshot.MissingSharedParams != null && snapshot.MissingSharedParams.Count > 0)
            {
                AddIssue(
                    "FC-01-PARAM", "FC-01", "WARNING", "Revit 標準底盤",
                    "-", "-", string.Join(", ", snapshot.MissingSharedParams),
                    "Areas 類別尚未綁定標準共用參數：" + string.Join("、", snapshot.MissingSharedParams) + "。",
                    "缺 " + snapshot.MissingSharedParams.Count + " 項", "3 項共用參數",
                    "請點選功能區「防火區劃 底盤建置」一鍵綁定標準共用參數檔。");
            }

            if (snapshot.UsedLegacyTypeAlias)
            {
                AddIssue(
                    "FC-01-ALIAS", "FC-01", "INFO", "參數標準化",
                    "-", "-", "空間類型",
                    "偵測到舊案參數「空間類型」，建議逐步遷移為標準共用參數「防火區劃類型」。",
                    "舊案別名", "防火區劃類型",
                    "可透過「防火區劃 底盤建置」綁定標準參數後於明細表統一整併。");
            }

            List<FireAreaSnapshot> validAreas = new List<FireAreaSnapshot>();
            List<string> validKinds = new List<string>();
            List<AreaFormulaItem> formulaItems = new List<AreaFormulaItem>();
            Dictionary<string, FloorBucket> floorBuckets = new Dictionary<string, FloorBucket>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<FireAreaSnapshot>> dupNameCounter = new Dictionary<string, List<FireAreaSnapshot>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, MicroBucket> microBuckets = new Dictionary<string, MicroBucket>(StringComparer.OrdinalIgnoreCase);
            double cMaxAreaSqm = 0;

            Regex cNaming = null, aNaming = null, bNaming = null;
            if (rules.ClassDefinitions != null)
            {
                if (rules.ClassDefinitions.TryGetValue("C", out FireClassDefinition cd)) cNaming = FireCompartmentRules.ToRegex(cd.NamingPattern);
                if (rules.ClassDefinitions.TryGetValue("A", out FireClassDefinition ad)) aNaming = FireCompartmentRules.ToRegex(ad.NamingPattern);
                if (rules.ClassDefinitions.TryGetValue("B", out FireClassDefinition bd)) bNaming = FireCompartmentRules.ToRegex(bd.NamingPattern);
            }

            foreach (FireAreaSnapshot a in (snapshot.Areas ?? new List<FireAreaSnapshot>()))
            {
                string building = string.IsNullOrWhiteSpace(a.Building) ? "未分棟" : a.Building.Trim();
                string level = string.IsNullOrWhiteSpace(a.Level) ? "未指定樓層" : a.Level.Trim();
                double areaSqm = a.AreaSqm;
                long[] eIds = a.ElementId > 0 ? new[] { a.ElementId } : Array.Empty<long>();

                if (!a.IsPlaced || areaSqm <= 0.001)
                {
                    AddIssue(
                        "FC-01-UNPLACED", "FC-01", "BLOCKER", "Revit 幾何健康",
                        building, level, string.IsNullOrWhiteSpace(a.Name) ? "(未命名)" : a.Name,
                        "防火區劃 Area 未放置、未封閉或面積 <= 0 m²。",
                        areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²", "> 0 m²",
                        "檢查 <區域邊界> 是否閉合，並清理多餘冗餘 Area（修改邊界記得先建新線再刪舊線）。",
                        eIds, a.ViewId);
                    continue;
                }

                string kind = ClassifyType(a.CompartmentType, rules, out bool isTypo);
                if (isTypo)
                {
                    AddIssue(
                        "FC-01-TYPO", "FC-01", "BLOCKER", "§79-2 / 分類規範",
                        building, level, string.IsNullOrWhiteSpace(a.Name) ? "(未命名)" : a.Name,
                        "防火區劃類型「" + a.CompartmentType + "」含常見錯字（如「垂直束道」）。",
                        a.CompartmentType, "垂直豎道區劃",
                        "更正為標準名詞「垂直豎道區劃」，否則明細表與圖例配色將遺漏。",
                        eIds, a.ViewId);
                }
                else if (kind == "UNKNOWN")
                {
                    AddIssue(
                        "FC-01-UNKNOWN-TYPE", "FC-01", "BLOCKER", "§79 分類規範",
                        building, level, string.IsNullOrWhiteSpace(a.Name) ? "(未命名)" : a.Name,
                        "防火區劃類型空白或非標準值：「" + (string.IsNullOrWhiteSpace(a.CompartmentType) ? "(空白)" : a.CompartmentType) + "」。",
                        string.IsNullOrWhiteSpace(a.CompartmentType) ? "(空白)" : a.CompartmentType,
                        "C / A / B 三類標準值",
                        "填入「一小時防火時效」、「停車空間／大空間自成區劃」或「垂直豎道區劃」。",
                        eIds, a.ViewId);
                }

                validAreas.Add(a);
                validKinds.Add(kind);

                int? parsedFloor = ParseFloorNumber(level);
                AreaFormulaItem fItem = FireAreaFormulaEngine.BuildAreaFormulaItem(a, kind, parsedFloor, rules);
                formulaItems.Add(fItem);
                if (fItem.IsDecomposed && !fItem.WithinTolerance)
                {
                    AddIssue(
                        "FC-08-FORMULA-MISMATCH", "FC-08", "WARNING", "建照面積計算式對帳",
                        building, level, fItem.Name,
                        "面積計算式乘積 (" + fItem.FormulaAreaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²) 與模型實測面積 (" + fItem.ModelAreaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²) 誤差達 " + fItem.DeltaSqm.ToString("F3", CultureInfo.InvariantCulture) + " m²。",
                        fItem.GeometricFormula, "誤差 <= " + formulaCfg.AreaToleranceSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                        "確認區劃邊界是否為真矩形／三角形或正交折線，或微調對齊邊界。",
                        eIds, a.ViewId);
                }

                string fKey = building + "::" + level;
                if (!floorBuckets.TryGetValue(fKey, out FloorBucket fb))
                {
                    fb = new FloorBucket
                    {
                        Building = building,
                        Level = level,
                        FloorNumber = ParseFloorNumber(level)
                    };
                    floorBuckets[fKey] = fb;
                }
                fb.TotalAreaSqm += areaSqm;

                string trimmedName = (a.Name ?? "").Trim();
                if (!string.IsNullOrEmpty(trimmedName))
                {
                    string nameKey = fKey + "::" + trimmedName;
                    if (!dupNameCounter.TryGetValue(nameKey, out List<FireAreaSnapshot> nameList))
                    {
                        nameList = new List<FireAreaSnapshot>();
                        dupNameCounter[nameKey] = nameList;
                    }
                    nameList.Add(a);
                }

                int maxLen = ds.MaxAreaNameLength > 0 ? ds.MaxAreaNameLength : 14;
                if ((a.Name ?? "").Length > maxLen)
                {
                    AddIssue(
                        "FC-05-VERBOSE-NAME", "FC-05", "INFO", "製圖整潔規範",
                        building, level, a.Name,
                        "區劃名稱長度 (" + a.Name.Length + " 字) 超過 " + maxLen + " 字，易導致平面標籤重疊。",
                        a.Name.Length + " 字", "<= " + maxLen + " 字",
                        "簡碼保留於 Name（例如 1C1），空間用途移入 Comments（備註）。",
                        eIds, a.ViewId);
                }

                if (kind == "C")
                {
                    fb.CCount++;
                    fb.CAreaSqm += areaSqm;
                    if (areaSqm > fb.CMaxAreaSqm) fb.CMaxAreaSqm = areaSqm;
                    if (areaSqm > cMaxAreaSqm) cMaxAreaSqm = areaSqm;

                    if (areaSqm > effCLimit)
                    {
                        fb.HasBlocker = true;
                        AddIssue(
                            "FC-02-OVER", "FC-02", "BLOCKER", "建築技術規則 §79",
                            building, level, a.Name,
                            "C 類一般防火區劃面積 " + areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m² 超過上限 " + effCLimit.ToString("F0", CultureInfo.InvariantCulture) + " m²。",
                            areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                            "<= " + effCLimit.ToString("F0", CultureInfo.InvariantCulture) + " m²",
                            "沿實際 1hr 防火牆及 60A/60B 防火門或防火捲門切割為兩個以上 C 類區劃。",
                            eIds, a.ViewId);
                    }
                    else if (areaSqm >= cWarnThreshold)
                    {
                        fb.HasWarning = true;
                        AddIssue(
                            "FC-02-WARN", "FC-02", "WARNING", "建築技術規則 §79",
                            building, level, a.Name,
                            "C 類面積 " + areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m² 已達上限 90%（" + cWarnThreshold.ToString("F0", CultureInfo.InvariantCulture) + " m²）預警線。",
                            areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                            "< " + cWarnThreshold.ToString("F0", CultureInfo.InvariantCulture) + " m² (90%)",
                            "複核後續設計變更是否可能突破 " + effCLimit.ToString("F0", CultureInfo.InvariantCulture) + " m² 上限。",
                            eIds, a.ViewId);
                    }

                    if (hrCfg.Enabled && fb.FloorNumber.HasValue && fb.FloorNumber.Value >= hrCfg.FloorThreshold && areaSqm > effHighRiseLimit)
                    {
                        fb.HasWarning = true;
                        AddIssue(
                            "FC-02-HIGHRISE", "FC-02", "WARNING", hrArticleClause + " / §242",
                            building, level, a.Name,
                            level + " 為 " + hrCfg.FloorThreshold + "F 以上樓層，單區面積 " + areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m² 超過 " + hrArticleClause + " 門檻 " + effHighRiseLimit.ToString("F0", CultureInfo.InvariantCulture) + " m²。",
                            areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                            "<= " + effHighRiseLimit.ToString("F0", CultureInfo.InvariantCulture) + " m² (11F+)",
                            "依 §83 確認本層用途類組（一般／H-2）、室內裝修耐燃一級範圍及自動滅火折半條件。",
                            eIds, a.ViewId);
                    }

                    if (!microBuckets.TryGetValue(fKey, out MicroBucket mb))
                    {
                        mb = new MicroBucket { Building = building, Level = level, ViewId = a.ViewId };
                        microBuckets[fKey] = mb;
                    }
                    mb.Count++;
                    mb.TotalSqm += areaSqm;
                    if (a.ElementId > 0) mb.ElementIds.Add(a.ElementId);

                    string cHay = (a.Name ?? "") + " " + (a.Comments ?? "");
                    string hitKitchen = FirstHit(cHay, rules.KitchenKeywords);
                    if (!string.IsNullOrEmpty(hitKitchen))
                    {
                        bool mixedWithNonKitchen = ContainsAny(cHay, new[] { "大廳", "商場", "餐廳", "辦公", "走廊", "座位", "一般", "販賣", "飲食" });
                        if (areaSqm > 200.0 || (areaSqm > 100.0 && mixedWithNonKitchen))
                        {
                            fb.HasWarning = true;
                            AddIssue(
                                "FC-04-KITCHEN", "FC-04", "WARNING", "建築技術規則 §86第2款",
                                building, level, a.Name,
                                "C 類區劃（" + areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²）含商業／餐飲廚房關鍵字「" + hitKitchen + "」，且疑似未與用餐區或鄰接空間獨立分隔。",
                                areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                                "§86 廚房應獨立 1hr 區劃",
                                "依建技規 §86 第 2 款，B-3 組廚房須以具 1 小時防火時效牆壁及防火門窗獨立區劃，並採耐燃一級材料裝修。",
                                eIds, a.ViewId);
                        }
                    }

                    double fireLoadThresh = ds.HighFireLoadContainerThresholdSqm > 0 ? ds.HighFireLoadContainerThresholdSqm : 300.0;
                    if (areaSqm > fireLoadThresh)
                    {
                        string hay = (a.Name ?? "") + " " + (a.Comments ?? "");
                        string hitKw = FirstHit(hay, rules.HighFireLoadKeywords);
                        if (!string.IsNullOrEmpty(hitKw))
                        {
                            fb.HasWarning = true;
                            AddIssue(
                                "FC-04-HIGH-FIRE-LOAD", "FC-04", "WARNING", "建築技術規則 §79 / §79-3",
                                building, level, a.Name,
                                "大面積 C 類區劃（" + areaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²）備註包含高火災負荷關鍵字「" + hitKw + "」。",
                                hitKw, "高火載機房宜獨立區劃",
                                "確認變電、發電機、儲油、廚房或垃圾室是否已以 1hr 防火牆及 60A/60B 防火門獨立分區。",
                                eIds, a.ViewId);
                        }
                    }

                    if (cNaming != null && !string.IsNullOrEmpty(trimmedName) && !cNaming.IsMatch(trimmedName))
                    {
                        AddIssue(
                            "FC-05-NAMING", "FC-05", "WARNING", "製圖編碼標準",
                            building, level, a.Name,
                            "C 類區劃名稱「" + a.Name + "」不符標準編碼樣式。",
                            a.Name, rules.ClassDefinitions["C"].NamingPattern,
                            "建議採用標準簡碼（例：1C1、A2C1）。",
                            eIds, a.ViewId);
                    }
                }
                else if (kind == "A")
                {
                    fb.ACount++;
                    fb.AAreaSqm += areaSqm;

                    string hay = (a.Name ?? "") + " " + (a.Comments ?? "");
                    bool hasValid = ContainsAny(hay, rules.LargeSpaceValidKeywords);
                    bool hasSuspicious = ContainsAny(hay, rules.NonLargeSpaceSuspiciousKeywords);
                    if (hasSuspicious && !hasValid)
                    {
                        fb.HasWarning = true;
                        AddIssue(
                            "FC-04-A-MISMATCH", "FC-04", "WARNING", "建築技術規則 §79-1",
                            building, level, a.Name,
                            "歸類為 A 類（§79-1 免面積限制大空間），但描述「" + (string.IsNullOrWhiteSpace(a.Comments) ? a.Name : a.Comments) + "」疑似一般居室用途。",
                            string.IsNullOrWhiteSpace(a.Comments) ? a.Name : a.Comments, "停車／廠房／場館／大空間",
                            "一般辦公／客房／走廊不適用 §79-1，請確認是否應改列 C 類。",
                            eIds, a.ViewId);
                    }

                    if (aNaming != null && !string.IsNullOrEmpty(trimmedName) && !aNaming.IsMatch(trimmedName))
                    {
                        AddIssue(
                            "FC-05-NAMING", "FC-05", "WARNING", "製圖編碼標準",
                            building, level, a.Name,
                            "A 類區劃名稱「" + a.Name + "」不符標準編碼樣式。",
                            a.Name, rules.ClassDefinitions["A"].NamingPattern,
                            "建議採用標準簡碼（例：B2A、B1A1）。",
                            eIds, a.ViewId);
                    }
                }
                else if (kind == "B")
                {
                    fb.BCount++;
                    fb.BAreaSqm += areaSqm;

                    if (string.IsNullOrWhiteSpace(a.ShaftGroup))
                    {
                        fb.HasWarning = true;
                        AddIssue(
                            "FC-03-NO-GROUP", "FC-03", "WARNING", "建築技術規則 §79-2",
                            building, level, a.Name,
                            "B 類垂直豎道未填寫「豎道群組編號」，系統改依名稱推論跨層分組。",
                            "(空白)", "必填豎道群組編號",
                            "請於各層同支豎道填入相同「豎道群組編號」（連通雙梯井填如 B22_23）。",
                            eIds, a.ViewId);
                    }

                    if (bNaming != null && !string.IsNullOrEmpty(trimmedName) && !bNaming.IsMatch(trimmedName))
                    {
                        AddIssue(
                            "FC-05-NAMING", "FC-05", "WARNING", "製圖編碼標準",
                            building, level, a.Name,
                            "B 類區劃名稱「" + a.Name + "」不符標準編碼樣式。",
                            a.Name, rules.ClassDefinitions["B"].NamingPattern,
                            "建議採用標準簡碼（例：3B1、4B22_23）。",
                            eIds, a.ViewId);
                    }
                }
            }

            foreach (KeyValuePair<string, List<FireAreaSnapshot>> kv in dupNameCounter)
            {
                if (kv.Value.Count > 1)
                {
                    FireAreaSnapshot first = kv.Value[0];
                    string b = string.IsNullOrWhiteSpace(first.Building) ? "未分棟" : first.Building;
                    string l = string.IsNullOrWhiteSpace(first.Level) ? "-" : first.Level;
                    if (floorBuckets.TryGetValue(b + "::" + l, out FloorBucket fb)) fb.HasBlocker = true;
                    AddIssue(
                        "FC-05-DUP-NAME", "FC-05", "BLOCKER", "製圖編碼標準",
                        b, l, first.Name,
                        "同棟同層出現 " + kv.Value.Count + " 個重複名稱「" + first.Name + "」之防火區劃 Area。",
                        kv.Value.Count + " 筆重複", "唯一名稱",
                        "依順序重新編號並核對明細表。",
                        kv.Value.Select(x => x.ElementId), first.ViewId);
                }
            }

            if (ds.CheckMicroFragmentation)
            {
                int minCnt = ds.MicroFragmentMinCount > 0 ? ds.MicroFragmentMinCount : 6;
                double maxAvg = ds.MicroFragmentMaxAvgAreaSqm > 0 ? ds.MicroFragmentMaxAvgAreaSqm : 150.0;
                foreach (MicroBucket mb in microBuckets.Values)
                {
                    double avg = mb.Count > 0 ? mb.TotalSqm / mb.Count : 0;
                    if (mb.Count >= minCnt && avg < maxAvg)
                    {
                        AddIssue(
                            "FC-02-MICRO", "FC-02", "INFO", "製圖整併原則",
                            mb.Building, mb.Level, mb.Level + " C類共 " + mb.Count + " 區",
                            "同層切分多達 " + mb.Count + " 個小型 C 類（平均 " + avg.ToString("F1", CultureInfo.InvariantCulture) + " m²），請確認是否誤把房間表直接當防火區劃。",
                            "均 " + avg.ToString("F1", CultureInfo.InvariantCulture) + " m²", "無實體防火牆應整併",
                            "相鄰空間無 1hr 防火牆＋60A/60B 門或防火捲門阻隔者，請合併為單一 C 類區劃。",
                            mb.ElementIds, mb.ViewId);
                    }
                }
            }

            // FC-03: B-class cumulative summation
            Dictionary<string, ShaftBucket> shaftBuckets = new Dictionary<string, ShaftBucket>(StringComparer.OrdinalIgnoreCase);
            for (int idx = 0; idx < validAreas.Count; idx++)
            {
                if (validKinds[idx] != "B") continue;
                FireAreaSnapshot a = validAreas[idx];
                string building = string.IsNullOrWhiteSpace(a.Building) ? "未分棟" : a.Building.Trim();
                string grp = string.IsNullOrWhiteSpace(a.ShaftGroup) ? InferShaftFallback(a.Name) : a.ShaftGroup.Trim();
                string level = string.IsNullOrWhiteSpace(a.Level) ? "未指定樓層" : a.Level.Trim();
                string key = building + "::" + grp;
                if (!shaftBuckets.TryGetValue(key, out ShaftBucket sb))
                {
                    sb = new ShaftBucket { Building = building, ShaftGroup = grp, SampleViewId = a.ViewId };
                    shaftBuckets[key] = sb;
                }
                sb.Levels.Add(level);
                sb.Areas.Add(a);
                sb.CumulativeSqm += a.AreaSqm;
                if (a.ElementId > 0) sb.ElementIds.Add(a.ElementId);
            }

            List<ShaftSummaryRow> shaftSummaries = new List<ShaftSummaryRow>();
            double bMaxCumulativeSqm = 0;
            foreach (ShaftBucket sb in shaftBuckets.Values)
            {
                List<string> orderedLevels = sb.Levels
                    .OrderBy(lv => FloorSortRank(lv, ParseFloorNumber(lv)))
                    .ThenBy(lv => lv, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                string levelsText = string.Join(", ", orderedLevels);
                int levelCount = orderedLevels.Count;
                bool isIso = rules.FlagSingleFloorIsolatedShaft && levelCount == 1;
                string status = "PASS";

                List<FireAreaSnapshot> orderedAreas = sb.Areas
                    .OrderBy(x => FloorSortRank(x.Level, ParseFloorNumber(x.Level)))
                    .ThenBy(x => NaturalKey(x.Name), StringComparer.OrdinalIgnoreCase)
                    .ToList();
                List<string> descList = orderedAreas
                    .Select(x => (x.Comments ?? "").Trim())
                    .Where(c => !string.IsNullOrEmpty(c))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                string spaceDesc = descList.Count > 0 ? string.Join(" / ", descList.Take(3)) : "";

                FireAreaFormulaEngine.BuildShaftFormulas(
                    sb.ShaftGroup,
                    spaceDesc,
                    orderedAreas,
                    sb.CumulativeSqm,
                    shaftLimit,
                    formulaDecimals,
                    formulaUnit,
                    out string compactFormula,
                    out string detailedFormula);

                if (sb.CumulativeSqm >= shaftLimit)
                {
                    status = "BLOCKER";
                    AddIssue(
                        "FC-03-SUM-OVER", "FC-03", "BLOCKER", "建築技術規則 §79-2",
                        sb.Building, levelsText, sb.ShaftGroup,
                        "垂直豎道群組「" + sb.ShaftGroup + "」跨 " + levelCount + " 層累計面積 " + sb.CumulativeSqm.ToString("F2", CultureInfo.InvariantCulture) + " m² 違反 < " + shaftLimit.ToString("F0", CultureInfo.InvariantCulture) + " m² 上限。",
                        sb.CumulativeSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                        "< " + shaftLimit.ToString("F0", CultureInfo.InvariantCulture) + " m²",
                        "依 §79-2 檢討分段防火樓板區劃或確認井道面積界線。",
                        sb.ElementIds, sb.SampleViewId);
                }
                else if (sb.CumulativeSqm >= shaftWarn)
                {
                    status = "WARNING";
                    AddIssue(
                        "FC-03-SUM-WARN", "FC-03", "WARNING", "建築技術規則 §79-2",
                        sb.Building, levelsText, sb.ShaftGroup,
                        "垂直豎道群組「" + sb.ShaftGroup + "」累計 " + sb.CumulativeSqm.ToString("F2", CultureInfo.InvariantCulture) + " m² 已達 90% 預警。",
                        sb.CumulativeSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                        "< " + shaftLimit.ToString("F0", CultureInfo.InvariantCulture) + " m²",
                        "確認同組所有貫穿樓層與連通井道是否均已計入。",
                        sb.ElementIds, sb.SampleViewId);
                }

                if (isIso)
                {
                    if (status == "PASS") status = "WARNING";
                    AddIssue(
                        "FC-03-ISOLATED", "FC-03", "WARNING", "建築技術規則 §79-2",
                        sb.Building, levelsText, sb.ShaftGroup,
                        "B 類豎道「" + sb.ShaftGroup + "」僅存在於單一樓層（" + levelsText + "），疑似單層獨立空間誤分類。",
                        "1 層", ">= 2 層貫穿豎道",
                        "若未垂直貫穿多層（如屋頂局部前室），應改列 C 類「一小時防火時效」。",
                        sb.ElementIds, sb.SampleViewId);
                }

                if (sb.CumulativeSqm > bMaxCumulativeSqm) bMaxCumulativeSqm = sb.CumulativeSqm;
                shaftSummaries.Add(new ShaftSummaryRow
                {
                    Building = sb.Building,
                    ShaftGroup = sb.ShaftGroup,
                    LevelCount = levelCount,
                    LevelsText = levelsText,
                    CumulativeAreaSqm = Math.Round(sb.CumulativeSqm, 2),
                    LimitSqm = shaftLimit,
                    UtilizationPct = Math.Round((sb.CumulativeSqm / shaftLimit) * 100.0, 1),
                    IsIsolatedSingleFloor = isIso,
                    Status = status,
                    SpaceDescription = spaceDesc,
                    CompactFormula = compactFormula,
                    DetailedFormula = detailedFormula,
                    ElementIds = sb.ElementIds,
                    SampleViewId = sb.SampleViewId
                });
            }

            // FC-06: Reconciliation against reference AreaScheme
            List<ReconciliationRow> reconciliations = new List<ReconciliationRow>();
            ReconciliationConfig recCfg = rules.Reconciliation ?? new ReconciliationConfig();
            if (snapshot.RunReconciliationCheck && recCfg.Enabled && snapshot.ReferenceSchemeFound)
            {
                Dictionary<string, double> fireByLevel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (FireAreaSnapshot a in validAreas)
                {
                    string lvl = string.IsNullOrWhiteSpace(a.Level) ? "未指定樓層" : a.Level.Trim();
                    fireByLevel[lvl] = (fireByLevel.TryGetValue(lvl, out double cur) ? cur : 0.0) + a.AreaSqm;
                }

                HashSet<string> allLevels = new HashSet<string>(fireByLevel.Keys, StringComparer.OrdinalIgnoreCase);
                if (snapshot.ReferenceFloorTotalsSqm != null)
                {
                    foreach (string k in snapshot.ReferenceFloorTotalsSqm.Keys) allLevels.Add(k);
                }

                foreach (string lvl in allLevels.OrderBy(x => FloorSortRank(x, ParseFloorNumber(x))).ThenBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    double fSqm = fireByLevel.TryGetValue(lvl, out double fv) ? fv : 0.0;
                    double rSqm = (snapshot.ReferenceFloorTotalsSqm != null && snapshot.ReferenceFloorTotalsSqm.TryGetValue(lvl, out double rv)) ? rv : 0.0;
                    double diff = fSqm - rSqm;
                    double absDiff = Math.Abs(diff);
                    double pct = rSqm > 0.01 ? (absDiff / rSqm) * 100.0 : (fSqm > 0.01 ? 100.0 : 0.0);
                    string status = "PASS";
                    string notes = "面積與執照參考方案吻合";

                    if (recCfg.CheckMissingFloors && rSqm > recCfg.MinRefFloorAreaSqm && fSqm <= 0.01)
                    {
                        status = "BLOCKER";
                        notes = "執照參考方案有面積，但防火區劃方案漏繪該樓層（常見於屋突／頂層）";
                        AddIssue(
                            "FC-06-MISSING-FLOOR", "FC-06", "BLOCKER", "跨方案完整度",
                            "-", lvl, lvl,
                            "樓層「" + lvl + "」於參考面積方案共有 " + rSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²，但防火區劃方案面積為 0 m²（漏層）。",
                            "0 m²", "約 " + rSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                            "補建 " + lvl + " 防火區劃平面視圖與 Area（勿漏屋突／頂層）。");
                    }
                    else if (absDiff > recCfg.MaxAreaDiffSqm && pct > recCfg.MaxAreaDiffPercent)
                    {
                        status = "WARNING";
                        notes = "差異大於容許值，請確認底圖版次更新或陽台／戶外梯／挑空扣除差異";
                        AddIssue(
                            "FC-06-DRIFT", "FC-06", "WARNING", "跨方案面積對帳",
                            "-", lvl, lvl,
                            "樓層「" + lvl + "」火區總面積 (" + fSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²) 與參考方案 (" + rSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²) 差 " + diff.ToString("F2", CultureInfo.InvariantCulture) + " m² (" + pct.ToString("F1", CultureInfo.InvariantCulture) + "%)。",
                            fSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                            rSqm.ToString("F2", CultureInfo.InvariantCulture) + " m² (±" + recCfg.MaxAreaDiffSqm.ToString("F0", CultureInfo.InvariantCulture) + " m² / ±" + recCfg.MaxAreaDiffPercent.ToString("F1", CultureInfo.InvariantCulture) + "%)",
                            "逐區比對最新建照底圖與外牆外皮／陽台／戶外梯扣除邊界。");
                    }

                    reconciliations.Add(new ReconciliationRow
                    {
                        Level = lvl,
                        FireAreaSqm = Math.Round(fSqm, 2),
                        ReferenceAreaSqm = Math.Round(rSqm, 2),
                        DiffSqm = Math.Round(diff, 2),
                        DiffPercent = Math.Round(pct, 2),
                        Status = status,
                        Notes = notes
                    });
                }
            }

            // FC-07: Fire Door Ratings & Smoke Performance
            if (snapshot.RunDoorCheck && rules.FireDoorCheck != null && rules.FireDoorCheck.Enabled)
            {
                if (snapshot.FireDoorsMissingRating != null && snapshot.FireDoorsMissingRating.Count > 0)
                {
                    int cnt = snapshot.FireDoorsMissingRating.Count;
                    AddIssue(
                        "FC-07-DOOR-RATING", "FC-07", "WARNING", "建築技術規則 §76",
                        "-", "-", "防火門窗共 " + cnt + " 樘",
                        "偵測到 " + cnt + " 樘類型名稱含防火／60A／60B／遮煙字樣之門窗，其「Fire Rating」參數空白。",
                        cnt + " 樘缺值", "Fire Rating 必填",
                        "補齊門窗類型之防火時效參數（如 F60A / F60B）。",
                        snapshot.FireDoorsMissingRating.Take(30));
                }

                if (rules.FireDoorCheck.SmokeCheckEnabled && snapshot.SmokeDoorsMissingMarking != null && snapshot.SmokeDoorsMissingMarking.Count > 0)
                {
                    int cnt = snapshot.SmokeDoorsMissingMarking.Count;
                    AddIssue(
                        "FC-07-SMOKE-DOOR", "FC-07", "WARNING", "建築技術規則 §79-2 / §242",
                        "-", "-", "豎道／梯間門共 " + cnt + " 樘",
                        "偵測到 " + cnt + " 樘位於昇降機／安全梯／排煙室／管道間之門或維修門，類型名稱與 Fire Rating 均未明確標示「遮煙」或 F60A/F60B。",
                        cnt + " 樘未標遮煙", "應具 1hr 防火＋遮煙性能",
                        "依 §79-2 及 §242 規定，安全梯門、昇降機道出入口及管道間維修門應明確標註 1 小時防火時效及遮煙性能。",
                        snapshot.SmokeDoorsMissingMarking.Take(30));
                }
            }

            // FC-08: Drawing Standards, TextNote, ColorFill, Tags, Legend
            if (snapshot.RunDrawingCheck)
            {
                foreach (FireTextNoteSnapshot tn in (snapshot.TextNotes ?? new List<FireTextNoteSnapshot>()))
                {
                    string txt = tn.Text ?? "";
                    if (ds.ForbidUnicodeEllipsis && txt.IndexOf('\u2026') >= 0)
                    {
                        AddIssue(
                            "FC-08-TEXT-ELLIPSIS", "FC-08", "WARNING", "字型相容規範",
                            "-", tn.Level, "TextNote",
                            "平面文字註解包含全形刪節號「…」，於部分 CAD／Revit 字型會列印為「?」亂碼。",
                            txt.Length > 40 ? txt.Substring(0, 40) : txt, "半形 ......OK!",
                            "替換為半形點號「......OK!」。",
                            tn.ElementId > 0 ? new[] { tn.ElementId } : null, tn.ViewId);
                    }
                    if (ds.CheckTextNoteAreaSync && tn.StatedAreaSqm > 0 && tn.ExpectedFloorAreaSqm > 0)
                    {
                        double diff = Math.Abs(tn.StatedAreaSqm - tn.ExpectedFloorAreaSqm);
                        if (diff > ds.TextNoteSyncToleranceSqm)
                        {
                            AddIssue(
                                "FC-08-TEXT-DRIFT", "FC-08", "WARNING", "圖表一致性",
                                "-", tn.Level, "手打面積註解",
                                "手打文字面積 (" + tn.StatedAreaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²) 與模型明細表總面積 (" + tn.ExpectedFloorAreaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²) 誤差達 " + diff.ToString("F2", CultureInfo.InvariantCulture) + " m²。",
                                tn.StatedAreaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                                tn.ExpectedFloorAreaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                                "更新文字註解與最新面積明細表同步，避免設計圖數字互相矛盾。",
                                tn.ElementId > 0 ? new[] { tn.ElementId } : null, tn.ViewId);
                        }
                    }
                }

                if (snapshot.MissingPureLegendView)
                {
                    AddIssue(
                        "FC-08-NO-LEGEND", "FC-08", "INFO", "圖面圖例規範",
                        "-", "-", "防火區劃圖 標示",
                        "模型尚未建立名稱含「防火區劃」之純 Revit 圖例（Legend）視圖。",
                        "0 個 Legend", "1 個純 Legend 視圖",
                        "建立含 3 類 2:1 矩形色塊之 Legend 視圖，勿以裁切平面視圖替代。");
                }

                if (formulaCfg.RequireFormulaNoteInViews && validAreas.Count > 0)
                {
                    bool hasFormulaText = (snapshot.TextNotes ?? new List<FireTextNoteSnapshot>()).Any(tn =>
                    {
                        string t = tn.Text ?? "";
                        return t.IndexOf("計算式", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               (t.IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0 && t.IndexOf("=", StringComparison.Ordinal) >= 0) ||
                               ((t.IndexOf('×') >= 0 || t.IndexOf('÷') >= 0) && t.IndexOf('=') >= 0);
                    });
                    if (!hasFormulaText && !snapshot.HasRegulationFormulaLegendView)
                    {
                        AddIssue(
                            "FC-08-NO-FORMULA", "FC-08", "INFO", "建照面積計算式完整度",
                            "-", "-", "防火區劃計算式與法規檢討",
                            "目前防火區劃視圖與圖例尚未放置「各層面積計算式」及「法規／垂直豎道檢討說明」。",
                            "0 處算式", "每層平面＋總檢討視圖",
                            "建議透過「防火區劃 底盤建置」精靈一鍵自動產生各層計算式與法規檢討總表。");
                    }
                }

                foreach (FireAreaPlanViewSnapshot vp in (snapshot.AreaPlanViews ?? new List<FireAreaPlanViewSnapshot>()))
                {
                    if (!vp.HasViewTemplate)
                    {
                        AddIssue(
                            "FC-08-VIEW-TEMPLATE", "FC-08", "WARNING", "視圖樣板規範",
                            "-", vp.Level, vp.ViewName,
                            "防火區劃平面視圖「" + vp.ViewName + "」未套用視圖樣板。",
                            "無樣板", "防火區劃面積圖",
                            "套用標準視圖樣板（隱藏線 HLR、粗略、出圖隱藏區域邊界）。",
                            null, vp.ViewId, vp.SheetId);
                    }
                    if (vp.IsPlacedOnSheet && vp.AreaBoundaryLinesVisible)
                    {
                        AddIssue(
                            "FC-08-BOUNDARY-VIS", "FC-08", "WARNING", "出圖整潔規範",
                            "-", vp.Level, vp.ViewName,
                            "已配置於圖紙之正式火區平面視圖「" + vp.ViewName + "」仍顯示 <區域邊界> 線。",
                            "邊界線可見", "正式圖紙隱藏邊界線",
                            "於視圖樣板隱藏 <區域邊界>（OST_AreaSchemeLines），保留乾淨灰階色塊輪廓。",
                            null, vp.ViewId, vp.SheetId);
                    }
                    if (!vp.HasColorFillScheme || vp.HasColorFillPatternIssue)
                    {
                        AddIssue(
                            "FC-08-COLORFILL", "FC-08", "WARNING", "標準填滿與配色規範",
                            "-", vp.Level, vp.ViewName,
                            string.IsNullOrWhiteSpace(vp.ColorFillNote) ? "防火區劃視圖未設定標準 ColorFillScheme。" : vp.ColorFillNote,
                            string.IsNullOrWhiteSpace(vp.ColorFillParamName) ? "無配色" : vp.ColorFillParamName,
                            "防火區劃類型 (C鋼 / A交叉3mm / B單色)",
                            "請點選「防火區劃 底盤建置」統一設定 3 類標準配色方案。",
                            null, vp.ViewId, vp.SheetId);
                    }
                    if (vp.UntaggedAreaCount > 0)
                    {
                        AddIssue(
                            "FC-08-UNTAGGED", "FC-08", "WARNING", "標籤完整度",
                            "-", vp.Level, vp.ViewName,
                            "視圖「" + vp.ViewName + "」尚有 " + vp.UntaggedAreaCount + " 個有效防火區劃未放置 AreaTag 標籤。",
                            "漏標 " + vp.UntaggedAreaCount + " 區", "全區皆須標記",
                            "補放置僅顯示 Name 之防火區劃標籤。",
                            null, vp.ViewId, vp.SheetId);
                    }
                    if (vp.OverlappingTagCount > 0)
                    {
                        AddIssue(
                            "FC-08-TAG-OVERLAP", "FC-08", "WARNING", "圖面可讀性",
                            "-", vp.Level, vp.ViewName,
                            "視圖「" + vp.ViewName + "」偵測到 " + vp.OverlappingTagCount + " 組核心區 AreaTag 座標過近相互重疊。",
                            vp.OverlappingTagCount + " 組重疊", "0 組重疊",
                            "於梯間／電梯核心區拉開重疊標籤或僅保留精簡 Name。",
                            null, vp.ViewId, vp.SheetId);
                    }
                }
            }

            formulaItems = formulaItems
                .OrderBy(fi => fi.Building, StringComparer.OrdinalIgnoreCase)
                .ThenBy(fi => FloorSortRank(fi.Level, ParseFloorNumber(fi.Level)))
                .ThenBy(fi => fi.ClassCode == "A" ? 0 : (fi.ClassCode == "C" ? 1 : (fi.ClassCode == "B" ? 2 : 3)))
                .ThenBy(fi => NaturalKey(fi.Name), StringComparer.OrdinalIgnoreCase)
                .ToList();

            string numFmt = "N" + formulaDecimals.ToString(CultureInfo.InvariantCulture);
            List<FloorSummaryRow> floorSummaries = floorBuckets.Values
                .OrderBy(fb => fb.Building, StringComparer.OrdinalIgnoreCase)
                .ThenBy(fb => FloorSortRank(fb.Level, fb.FloorNumber))
                .ThenBy(fb => fb.Level, StringComparer.OrdinalIgnoreCase)
                .Select(fb =>
                {
                    double aR = FireAreaFormulaEngine.RoundHalfUp(fb.AAreaSqm, formulaDecimals);
                    double cR = FireAreaFormulaEngine.RoundHalfUp(fb.CAreaSqm, formulaDecimals);
                    double bR = FireAreaFormulaEngine.RoundHalfUp(fb.BAreaSqm, formulaDecimals);
                    double tR = FireAreaFormulaEngine.RoundHalfUp(fb.TotalAreaSqm, formulaDecimals);
                    string calcFormula = "A(" + aR.ToString(numFmt, CultureInfo.InvariantCulture) + ") + C(" +
                                         cR.ToString(numFmt, CultureInfo.InvariantCulture) + ") + B(" +
                                         bR.ToString(numFmt, CultureInfo.InvariantCulture) + ") = " +
                                         tR.ToString(numFmt, CultureInfo.InvariantCulture) + " " + formulaUnit;
                    List<AreaFormulaItem> flItems = formulaItems
                        .Where(x => string.Equals(x.Building, fb.Building, StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(x.Level, fb.Level, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    string areaList = string.Join(" + ", flItems.Select(x => x.Name + "(" + x.ModelAreaSqm.ToString("F" + formulaDecimals, CultureInfo.InvariantCulture) + ")"));
                    if (!string.IsNullOrEmpty(areaList))
                    {
                        areaList += " = " + tR.ToString(numFmt, CultureInfo.InvariantCulture) + " " + formulaUnit;
                    }
                    return new FloorSummaryRow
                    {
                        Building = fb.Building,
                        Level = fb.Level,
                        FloorNumber = fb.FloorNumber,
                        CCount = fb.CCount,
                        CAreaSqm = Math.Round(fb.CAreaSqm, 2),
                        CMaxAreaSqm = Math.Round(fb.CMaxAreaSqm, 2),
                        ACount = fb.ACount,
                        AAreaSqm = Math.Round(fb.AAreaSqm, 2),
                        BCount = fb.BCount,
                        BAreaSqm = Math.Round(fb.BAreaSqm, 2),
                        TotalAreaSqm = Math.Round(fb.TotalAreaSqm, 2),
                        Status = fb.HasBlocker ? "BLOCKER" : (fb.HasWarning ? "WARNING" : "PASS"),
                        CalculationFormula = calcFormula,
                        AreaListFormula = areaList
                    };
                })
                .ToList();

            shaftSummaries = shaftSummaries
                .OrderBy(s => s.Building, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => NaturalKey(s.ShaftGroup), StringComparer.OrdinalIgnoreCase)
                .ToList();

            issues = issues
                .OrderBy(i => i.Severity == "BLOCKER" ? 0 : (i.Severity == "WARNING" ? 1 : 2))
                .ThenBy(i => i.Group, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            sw.Stop();
            long elapsed = elapsedMsOverride >= 0 ? elapsedMsOverride : sw.ElapsedMilliseconds;

            FireAuditResult auditRes = new FireAuditResult
            {
                Meta = new FireAuditMeta
                {
                    DocumentTitle = snapshot.DocumentTitle ?? "RevitProject",
                    ProfileName = rules.ProfileName ?? "-",
                    FireSchemeName = snapshot.FireSchemeName ?? "-",
                    ReferenceSchemeName = snapshot.ReferenceSchemeName ?? "",
                    GeneratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    ElapsedMs = elapsed
                },
                Summary = new FireAuditSummary
                {
                    TotalAreaCount = validAreas.Count,
                    TotalFireAreaSqm = Math.Round(validAreas.Sum(a => a.AreaSqm), 2),
                    CMaxAreaSqm = Math.Round(cMaxAreaSqm, 2),
                    EffectiveCLimitSqm = effCLimit,
                    BMaxCumulativeSqm = Math.Round(bMaxCumulativeSqm, 2),
                    VerticalShaftLimitSqm = shaftLimit,
                    BlockerCount = issues.Count(i => i.Severity == "BLOCKER"),
                    WarningCount = issues.Count(i => i.Severity == "WARNING"),
                    InfoCount = issues.Count(i => i.Severity == "INFO"),
                    FireDoorCheckedCount = snapshot.TotalFireDoorCount,
                    FormulaTotalCount = formulaItems.Count,
                    FormulaDecomposedCount = formulaItems.Count(f => f.IsDecomposed),
                    FormulaMismatchCount = formulaItems.Count(f => f.IsDecomposed && !f.WithinTolerance)
                },
                Issues = issues,
                FloorSummaries = floorSummaries,
                ShaftSummaries = shaftSummaries,
                Reconciliations = reconciliations,
                FormulaItems = formulaItems
            };
            auditRes.PermitFormulaReportText = FireAreaFormulaEngine.BuildFullPermitClipboardReport(auditRes, rules);
            return auditRes;
        }
    }
}
