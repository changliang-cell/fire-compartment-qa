using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.Engine
{
    public static class FireCompartmentAuditEngine
    {
        private static bool MatchesAnyPattern(string name, IEnumerable<string> patterns)
        {
            if (string.IsNullOrWhiteSpace(name) || patterns == null) return false;
            foreach (string pat in patterns)
            {
                if (string.IsNullOrWhiteSpace(pat)) continue;
                try
                {
                    Regex rx = FireCompartmentRules.ToRegex(pat);
                    if (rx != null && rx.IsMatch(name)) return true;
                }
                catch
                {
                    if (name.IndexOf(pat, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            return false;
        }

        private static string ReadFirstParamString(Element el, IEnumerable<string> candidateNames, out string matchedName)
        {
            matchedName = null;
            if (el == null || candidateNames == null) return "";
            foreach (string paramName in candidateNames)
            {
                if (string.IsNullOrWhiteSpace(paramName)) continue;
                Parameter p = el.LookupParameter(paramName);
                if (p != null)
                {
                    matchedName = paramName;
                    string v = p.AsString();
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                    v = p.AsValueString();
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                }
            }
            return "";
        }

        private static bool IsParamBoundToAreas(Document doc, string paramName, Category areasCategory)
        {
            if (doc == null || areasCategory == null || string.IsNullOrWhiteSpace(paramName)) return false;
            BindingMap map = doc.ParameterBindings;
            DefinitionBindingMapIterator it = map.ForwardIterator();
            it.Reset();
            while (it.MoveNext())
            {
                Definition def = it.Key;
                if (def == null || !string.Equals(def.Name, paramName, StringComparison.OrdinalIgnoreCase)) continue;
                ElementBinding eb = it.Current as ElementBinding;
                if (eb != null && eb.Categories != null && eb.Categories.Contains(areasCategory))
                {
                    return true;
                }
            }
            return false;
        }

        public static SchemeDiscoveryResult InspectAvailableAreaSchemes(Document doc, FireCompartmentRules rules)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new FireCompartmentRules();

            List<AreaScheme> schemes = new FilteredElementCollector(doc)
                .OfClass(typeof(AreaScheme))
                .Cast<AreaScheme>()
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<Area> allAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .ToList();

            Dictionary<long, int> countByScheme = new Dictionary<long, int>();
            foreach (Area a in allAreas)
            {
                long sid = a.AreaScheme != null ? a.AreaScheme.Id.GetIdVal() : -1;
                countByScheme[sid] = (countByScheme.TryGetValue(sid, out int c) ? c : 0) + 1;
            }

            SchemeDiscoveryResult res = new SchemeDiscoveryResult
            {
                DocumentTitle = doc.Title ?? "RevitProject"
            };

            long suggestedFire = -1;
            long suggestedRef = -1;

            foreach (AreaScheme sc in schemes)
            {
                long idVal = sc.Id.GetIdVal();
                res.Schemes.Add(new AreaSchemeChoice
                {
                    Id = idVal,
                    Name = sc.Name ?? "",
                    AreaCount = countByScheme.TryGetValue(idVal, out int cnt) ? cnt : 0
                });

                if (suggestedFire < 0 && MatchesAnyPattern(sc.Name, rules.AreaSchemeNamePatterns))
                {
                    suggestedFire = idVal;
                }
                else if (suggestedRef < 0 && MatchesAnyPattern(sc.Name, rules.ReferenceAreaSchemePatterns))
                {
                    suggestedRef = idVal;
                }
                else if (suggestedRef < 0 && sc.IsGrossBuildingArea && idVal != suggestedFire)
                {
                    suggestedRef = idVal;
                }
            }

            res.SuggestedFireSchemeId = suggestedFire;
            res.SuggestedReferenceSchemeId = suggestedRef;

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("模型：" + doc.Title);
            sb.AppendLine("面積配置（Area Schemes）：" + (schemes.Count == 0 ? "無" : string.Join(", ", schemes.Select(s => s.Name))));
            if (areasCat != null)
            {
                sb.AppendLine("共用參數「防火區劃類型」：" + (IsParamBoundToAreas(doc, "防火區劃類型", areasCat) ? "已綁定" : "未綁定"));
                sb.AppendLine("共用參數「防火區劃棟別」：" + (IsParamBoundToAreas(doc, "防火區劃棟別", areasCat) ? "已綁定" : "未綁定"));
                sb.AppendLine("共用參數「豎道群組編號」：" + (IsParamBoundToAreas(doc, "豎道群組編號", areasCat) ? "已綁定" : "未綁定"));
            }
            res.ParameterSummary = sb.ToString();
            return res;
        }

        public static FireAuditResult Run(Document doc, FireCompartmentRules rules, FireAuditRunOptions options)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (options == null) options = new FireAuditRunOptions();

            Stopwatch sw = Stopwatch.StartNew();

            List<AreaScheme> schemes = new FilteredElementCollector(doc)
                .OfClass(typeof(AreaScheme))
                .Cast<AreaScheme>()
                .ToList();

            AreaScheme fireScheme = null;
            if (options.SelectedFireSchemeId > 0)
            {
                fireScheme = schemes.FirstOrDefault(s => s.Id.GetIdVal() == options.SelectedFireSchemeId);
            }
            if (fireScheme == null)
            {
                fireScheme = schemes.FirstOrDefault(s => MatchesAnyPattern(s.Name, rules.AreaSchemeNamePatterns));
            }

            AreaScheme refScheme = null;
            if (options.CheckReconciliation)
            {
                if (options.SelectedReferenceSchemeId > 0)
                {
                    refScheme = schemes.FirstOrDefault(s => s.Id.GetIdVal() == options.SelectedReferenceSchemeId);
                }
                if (refScheme == null)
                {
                    refScheme = schemes.FirstOrDefault(s => (fireScheme == null || s.Id != fireScheme.Id) && MatchesAnyPattern(s.Name, rules.ReferenceAreaSchemePatterns))
                             ?? schemes.FirstOrDefault(s => (fireScheme == null || s.Id != fireScheme.Id) && s.IsGrossBuildingArea);
                }
            }

            FireModelSnapshot snap = new FireModelSnapshot
            {
                DocumentTitle = doc.Title ?? "RevitProject",
                FireSchemeFound = fireScheme != null,
                FireSchemeName = fireScheme != null ? fireScheme.Name : "",
                ReferenceSchemeFound = refScheme != null,
                ReferenceSchemeName = refScheme != null ? refScheme.Name : "",
                RunDoorCheck = options.CheckDoors,
                RunDrawingCheck = options.CheckDrawingStandards,
                RunReconciliationCheck = options.CheckReconciliation
            };

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            if (areasCat != null)
            {
                foreach (string reqParam in new[] { "防火區劃類型", "防火區劃棟別", "豎道群組編號" })
                {
                    if (!IsParamBoundToAreas(doc, reqParam, areasCat))
                    {
                        snap.MissingSharedParams.Add(reqParam);
                    }
                }
            }

            List<ViewPlan> allAreaPlans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(v => !v.IsTemplate && v.ViewType == ViewType.AreaPlan)
                .ToList();

            Dictionary<string, long> viewIdByLevel = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            List<ViewPlan> fireViews = new List<ViewPlan>();
            if (fireScheme != null)
            {
                foreach (ViewPlan vp in allAreaPlans)
                {
                    if (vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id)
                    {
                        fireViews.Add(vp);
                        string lvName = vp.GenLevel != null ? vp.GenLevel.Name : "";
                        if (!string.IsNullOrEmpty(lvName) && !viewIdByLevel.ContainsKey(lvName))
                        {
                            viewIdByLevel[lvName] = vp.Id.GetIdVal();
                        }
                    }
                }
            }

            List<Area> allAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .ToList();

            FireParameterAliases aliases = rules.ParameterAliases ?? new FireParameterAliases();
            Dictionary<string, double> fireTotalsByLevel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<long, List<Area>> placedAreasByLevelId = new Dictionary<long, List<Area>>();
            SpatialElementBoundaryOptions centerBoundaryOpts = new SpatialElementBoundaryOptions
            {
                SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Center
            };

            foreach (Area a in allAreas)
            {
                if (fireScheme != null && a.AreaScheme != null && a.AreaScheme.Id == fireScheme.Id)
                {
                    string levelName = a.Level != null ? a.Level.Name : "未指定樓層";
                    string typeVal = ReadFirstParamString(a, aliases.CompartmentType, out string matchedTypeParam);
                    if (string.Equals(matchedTypeParam, "空間類型", StringComparison.OrdinalIgnoreCase))
                    {
                        snap.UsedLegacyTypeAlias = true;
                    }
                    string buildingVal = ReadFirstParamString(a, aliases.Building, out _);
                    string shaftVal = ReadFirstParamString(a, aliases.ShaftGroup, out _);

                    Parameter cmtParam = a.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                    string commentsVal = cmtParam != null ? (cmtParam.AsString() ?? "") : "";

                    bool placed = a.Location != null && a.Area > 0.0;
                    double sqm = placed ? RevitCompat.SqFtToSqm(a.Area) : 0.0;
                    long vid = viewIdByLevel.TryGetValue(levelName, out long mappedVid) ? mappedVid : 0;

                    List<AreaBoundaryLoopSnapshot> loops = placed
                        ? ExtractAreaBoundaryLoops(a, centerBoundaryOpts)
                        : new List<AreaBoundaryLoopSnapshot>();

                    snap.Areas.Add(new FireAreaSnapshot
                    {
                        ElementId = a.Id.GetIdVal(),
                        Name = a.Name ?? "",
                        Level = levelName,
                        Building = buildingVal,
                        CompartmentType = typeVal,
                        ShaftGroup = shaftVal,
                        Comments = commentsVal,
                        AreaSqm = sqm,
                        IsPlaced = placed,
                        ViewId = vid,
                        BoundaryLoops = loops
                    });

                    if (placed)
                    {
                        fireTotalsByLevel[levelName] = (fireTotalsByLevel.TryGetValue(levelName, out double cur) ? cur : 0.0) + sqm;
                        long lid = a.LevelId.GetIdVal();
                        if (!placedAreasByLevelId.TryGetValue(lid, out List<Area> lvlList))
                        {
                            lvlList = new List<Area>();
                            placedAreasByLevelId[lid] = lvlList;
                        }
                        lvlList.Add(a);
                    }
                }
                else if (refScheme != null && a.AreaScheme != null && a.AreaScheme.Id == refScheme.Id)
                {
                    if (a.Location != null && a.Area > 0.0)
                    {
                        string levelName = a.Level != null ? a.Level.Name : "未指定樓層";
                        double sqm = RevitCompat.SqFtToSqm(a.Area);
                        snap.ReferenceFloorTotalsSqm[levelName] = (snap.ReferenceFloorTotalsSqm.TryGetValue(levelName, out double cur) ? cur : 0.0) + sqm;
                    }
                }
            }

            // FC-07: Fire Door / Window Fire Rating & Smoke completeness
            if (options.CheckDoors && rules.FireDoorCheck != null && rules.FireDoorCheck.Enabled)
            {
                Regex fireNameRx = FireCompartmentRules.ToRegex(rules.FireDoorCheck.FireNamePattern);
                bool smokeEnabled = rules.FireDoorCheck.SmokeCheckEnabled;
                Regex smokeLocRx = smokeEnabled ? FireCompartmentRules.ToRegex(rules.FireDoorCheck.SmokeLocationPattern) : null;
                Regex smokeRateRx = smokeEnabled ? FireCompartmentRules.ToRegex(rules.FireDoorCheck.SmokeRatingPattern) : null;

                List<Element> openings = new FilteredElementCollector(doc)
                    .WherePasses(new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows }))
                    .WhereElementIsNotElementType()
                    .ToList();

                foreach (Element op in openings)
                {
                    FamilyInstance fi = op as FamilyInstance;
                    Element typeEl = doc.GetElement(op.GetTypeId());
                    string typeName = typeEl != null ? typeEl.Name : op.Name;
                    string famName = (fi != null && fi.Symbol != null && fi.Symbol.Family != null) ? fi.Symbol.Family.Name : "";
                    string fullName = famName + " " + typeName;

                    bool isFireNamed = fireNameRx != null && fireNameRx.IsMatch(fullName);
                    bool isSmokeLoc = smokeEnabled && smokeLocRx != null && smokeLocRx.IsMatch(fullName);
                    if (!isFireNamed && !isSmokeLoc) continue;

                    string rating = ReadDoorFireRating(op, typeEl);
                    if (isFireNamed)
                    {
                        snap.TotalFireDoorCount++;
                        if (string.IsNullOrWhiteSpace(rating))
                        {
                            snap.FireDoorsMissingRating.Add(op.Id.GetIdVal());
                        }
                    }

                    if (isSmokeLoc)
                    {
                        snap.SmokeDoorsCheckedCount++;
                        string combined = fullName + " " + (rating ?? "");
                        if (smokeRateRx != null && !smokeRateRx.IsMatch(combined))
                        {
                            snap.SmokeDoorsMissingMarking.Add(op.Id.GetIdVal());
                        }
                    }
                }
            }

            // FC-08: Drawing standards, ColorFill, Tags, Legend & TextNote checks
            if (options.CheckDrawingStandards && fireScheme != null)
            {
                List<View> legendViews = new FilteredElementCollector(doc)
                    .OfClass(typeof(View))
                    .Cast<View>()
                    .Where(v => !v.IsTemplate && (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView))
                    .ToList();
                FireDrawingStandardsConfig ds = rules.DrawingStandards ?? new FireDrawingStandardsConfig();
                snap.MissingPureLegendView = !legendViews.Any(lv => lv.ViewType == ViewType.Legend && MatchesAnyPattern(lv.Name, ds.ExpectedLegendNamePatterns));
                snap.HasRegulationFormulaLegendView = legendViews.Any(lv =>
                    (lv.Name ?? "").IndexOf("法規", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (lv.Name ?? "").IndexOf("計算式", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (lv.Name ?? "").IndexOf("豎道", StringComparison.OrdinalIgnoreCase) >= 0);

                Dictionary<long, long> sheetByViewId = new Dictionary<long, long>();
                foreach (Viewport vp in new FilteredElementCollector(doc).OfClass(typeof(Viewport)).Cast<Viewport>())
                {
                    long vId = vp.ViewId.GetIdVal();
                    if (!sheetByViewId.ContainsKey(vId))
                    {
                        sheetByViewId[vId] = vp.SheetId.GetIdVal();
                    }
                }

                Dictionary<long, List<AreaTag>> tagsByViewId = new Dictionary<long, List<AreaTag>>();
                foreach (AreaTag tag in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_AreaTags).WhereElementIsNotElementType().OfType<AreaTag>())
                {
                    long ovId = tag.OwnerViewId.GetIdVal();
                    if (!tagsByViewId.TryGetValue(ovId, out List<AreaTag> tList))
                    {
                        tList = new List<AreaTag>();
                        tagsByViewId[ovId] = tList;
                    }
                    tList.Add(tag);
                }

                Category areaLinesCat = null;
                try { areaLinesCat = doc.Settings.Categories.get_Item(BuiltInCategory.OST_AreaSchemeLines); }
                catch { areaLinesCat = null; }

                ElementId areasCatId = new ElementId(BuiltInCategory.OST_Areas);
                double overlapSheetMm = ds.TagOverlapThresholdSheetMm > 0 ? ds.TagOverlapThresholdSheetMm : 3.5;

                foreach (ViewPlan vp in fireViews)
                {
                    long vid = vp.Id.GetIdVal();
                    bool onSheet = sheetByViewId.TryGetValue(vid, out long sheetId);
                    bool linesVisible = false;
                    if (areaLinesCat != null)
                    {
                        try { linesVisible = !vp.GetCategoryHidden(areaLinesCat.Id); }
                        catch { linesVisible = false; }
                    }

                    bool hasCf = false;
                    string cfParamName = "";
                    bool cfPatternIssue = false;
                    string cfNote = "";

                    try
                    {
                        ElementId cfId = vp.GetColorFillSchemeId(areasCatId);
                        if (cfId != null && cfId != ElementId.InvalidElementId)
                        {
                            ColorFillScheme cf = doc.GetElement(cfId) as ColorFillScheme;
                            if (cf != null)
                            {
                                hasCf = true;
                                Element pEl = cf.ParameterDefinition != null && cf.ParameterDefinition != ElementId.InvalidElementId
                                    ? doc.GetElement(cf.ParameterDefinition)
                                    : null;
                                cfParamName = pEl != null ? pEl.Name : cf.Title;
                                cfPatternIssue = InspectColorFillIssues(doc, cf, rules, out cfNote);
                            }
                        }
                    }
                    catch
                    {
                        hasCf = false;
                    }

                    if (!hasCf)
                    {
                        cfNote = "防火區劃視圖「" + vp.Name + "」未套用 ColorFillScheme 配色方案。";
                    }

                    long levelId = vp.GenLevel != null ? vp.GenLevel.Id.GetIdVal() : -1;
                    int placedCount = placedAreasByLevelId.TryGetValue(levelId, out List<Area> lvlAreas) ? lvlAreas.Count : 0;
                    List<AreaTag> vTags = tagsByViewId.TryGetValue(vid, out List<AreaTag> tl) ? tl : new List<AreaTag>();
                    HashSet<long> taggedAreaIds = new HashSet<long>();
                    foreach (AreaTag tg in vTags)
                    {
                        if (tg.Area != null) taggedAreaIds.Add(tg.Area.Id.GetIdVal());
                    }
                    int untagged = Math.Max(0, placedCount - taggedAreaIds.Count);

                    int overlappingPairs = 0;
                    int scale = Math.Max(1, vp.Scale);
                    for (int i = 0; i < vTags.Count; i++)
                    {
                        XYZ p1 = vTags[i].TagHeadPosition;
                        if (p1 == null) continue;
                        for (int j = i + 1; j < vTags.Count; j++)
                        {
                            XYZ p2 = vTags[j].TagHeadPosition;
                            if (p2 == null) continue;
                            double distFeet = Math.Sqrt(Math.Pow(p1.X - p2.X, 2) + Math.Pow(p1.Y - p2.Y, 2));
                            double sheetDistMm = RevitCompat.FeetToMm(distFeet) / scale;
                            if (sheetDistMm < overlapSheetMm) overlappingPairs++;
                        }
                    }

                    snap.AreaPlanViews.Add(new FireAreaPlanViewSnapshot
                    {
                        ViewId = vid,
                        ViewName = vp.Name ?? "",
                        Level = vp.GenLevel != null ? vp.GenLevel.Name : "-",
                        HasViewTemplate = vp.ViewTemplateId != null && vp.ViewTemplateId != ElementId.InvalidElementId,
                        ViewTemplateName = (vp.ViewTemplateId != null && vp.ViewTemplateId != ElementId.InvalidElementId)
                            ? (doc.GetElement(vp.ViewTemplateId)?.Name ?? "")
                            : "",
                        IsPlacedOnSheet = onSheet,
                        SheetId = onSheet ? sheetId : 0,
                        AreaBoundaryLinesVisible = linesVisible,
                        HasColorFillScheme = hasCf,
                        ColorFillParamName = cfParamName ?? "",
                        HasColorFillPatternIssue = cfPatternIssue,
                        ColorFillNote = cfNote,
                        UntaggedAreaCount = untagged,
                        OverlappingTagCount = overlappingPairs
                    });
                }

                // TextNotes in fire views
                HashSet<long> fireViewIds = new HashSet<long>(fireViews.Select(v => v.Id.GetIdVal()));
                Dictionary<long, ViewPlan> fireViewLookup = fireViews.ToDictionary(v => v.Id.GetIdVal(), v => v);
                foreach (TextNote tn in new FilteredElementCollector(doc).OfClass(typeof(TextNote)).Cast<TextNote>())
                {
                    long ovId = tn.OwnerViewId.GetIdVal();
                    if (!fireViewIds.Contains(ovId)) continue;
                    string txt = tn.Text ?? "";
                    string lvName = fireViewLookup.TryGetValue(ovId, out ViewPlan ownerVp) && ownerVp.GenLevel != null
                        ? ownerVp.GenLevel.Name
                        : "-";

                    double stated = 0.0;
                    double expected = fireTotalsByLevel.TryGetValue(lvName, out double expVal) ? expVal : 0.0;
                    Match m = Regex.Match(txt, @"(?:總面積|面積合計|合計\s*=|合計)\s*[:：=]?\s*([0-9][0-9,]*\.?[0-9]*)\s*(?:㎡|m²|m2)", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        string numStr = m.Groups[1].Value.Replace(",", "");
                        double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out stated);
                    }

                    snap.TextNotes.Add(new FireTextNoteSnapshot
                    {
                        ElementId = tn.Id.GetIdVal(),
                        Level = lvName,
                        Text = txt,
                        StatedAreaSqm = stated,
                        ExpectedFloorAreaSqm = expected,
                        ViewId = ovId
                    });
                }
            }

            sw.Stop();
            return FireRuleEvaluator.Evaluate(snap, rules, sw.ElapsedMilliseconds);
        }

        private static bool InspectColorFillIssues(Document doc, ColorFillScheme cf, FireCompartmentRules rules, out string note)
        {
            note = "";
            if (cf == null) return false;

            IList<ColorFillSchemeEntry> entries = cf.GetEntries();
            if (entries == null || entries.Count == 0)
            {
                note = "配色方案「" + cf.Title + "」沒有任何色塊定義項目。";
                return true;
            }

            Dictionary<string, string> colorSet = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ColorFillSchemeEntry e in entries)
            {
                if (!e.IsVisible || e.Color == null) continue;
                string val = e.StorageType == StorageType.String ? (e.GetStringValue() ?? "") : (e.Caption ?? "");
                if (string.IsNullOrWhiteSpace(val)) continue;
                string key = e.Color.Red + "," + e.Color.Green + "," + e.Color.Blue + ":" + e.FillPatternId.GetIdVal();
                if (colorSet.TryGetValue(key, out string prevVal) && !string.Equals(prevVal, val, StringComparison.OrdinalIgnoreCase))
                {
                    note = "配色方案「" + cf.Title + "」中「" + prevVal + "」與「" + val + "」使用完全相同之 RGB 與填滿樣式，圖面將無法區分。";
                    return true;
                }
                colorSet[key] = val;
            }

            if (rules.ClassDefinitions != null)
            {
                foreach (string cls in new[] { "C", "A", "B" })
                {
                    if (!rules.ClassDefinitions.TryGetValue(cls, out FireClassDefinition def) || def == null) continue;
                    ColorFillSchemeEntry hit = entries.FirstOrDefault(e =>
                        e.StorageType == StorageType.String &&
                        string.Equals(e.GetStringValue(), def.CanonicalName, StringComparison.OrdinalIgnoreCase));
                    if (hit == null)
                    {
                        note = "配色方案「" + cf.Title + "」缺少標準類別項目「" + def.CanonicalName + "」。";
                        return true;
                    }
                    if (hit.FillPatternId != null && hit.FillPatternId != ElementId.InvalidElementId)
                    {
                        FillPatternElement fpe = doc.GetElement(hit.FillPatternId) as FillPatternElement;
                        string patName = fpe != null ? fpe.Name : "";
                        bool patMatch = def.FillPatternNames != null && def.FillPatternNames.Any(n =>
                            !string.IsNullOrEmpty(patName) && patName.IndexOf(n.Replace("<", "").Replace(">", ""), StringComparison.OrdinalIgnoreCase) >= 0);
                        if (!patMatch && fpe != null && fpe.GetFillPattern().IsSolidFill && cls == "B") patMatch = true;
                        if (!patMatch)
                        {
                            note = "配色方案「" + cf.Title + "」項目「" + def.CanonicalName + "」填滿樣式為「" + patName + "」，建議改為標準「" + string.Join(" / ", def.FillPatternNames ?? new List<string>()) + "」。";
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        internal static List<AreaBoundaryLoopSnapshot> ExtractAreaBoundaryLoops(Area area, SpatialElementBoundaryOptions opts)
        {
            List<AreaBoundaryLoopSnapshot> result = new List<AreaBoundaryLoopSnapshot>();
            if (area == null) return result;
            try
            {
                IList<IList<BoundarySegment>> loops = area.GetBoundarySegments(opts);
                if (loops == null || loops.Count == 0) return result;

                foreach (IList<BoundarySegment> loop in loops)
                {
                    if (loop == null || loop.Count == 0) continue;
                    AreaBoundaryLoopSnapshot ls = new AreaBoundaryLoopSnapshot();
                    foreach (BoundarySegment seg in loop)
                    {
                        Curve curve = seg.GetCurve();
                        if (curve == null) continue;
                        if (curve is Line)
                        {
                            XYZ p0 = curve.GetEndPoint(0);
                            ls.PointsMm.Add(new[] { RevitCompat.FeetToMm(p0.X), RevitCompat.FeetToMm(p0.Y) });
                        }
                        else
                        {
                            ls.HasNonLinearEdge = true;
                            IList<XYZ> tess = curve.Tessellate();
                            if (tess != null && tess.Count > 0)
                            {
                                int take = tess.Count > 1 ? tess.Count - 1 : tess.Count;
                                for (int i = 0; i < take; i++)
                                {
                                    ls.PointsMm.Add(new[] { RevitCompat.FeetToMm(tess[i].X), RevitCompat.FeetToMm(tess[i].Y) });
                                }
                            }
                        }
                    }
                    if (ls.PointsMm.Count >= 3)
                    {
                        result.Add(ls);
                    }
                }
            }
            catch
            {
                // Ignore transient invalid geometry loops cleanly
            }
            return result;
        }

        private static string ReadDoorFireRating(Element instance, Element typeEl)
        {
            foreach (Element target in new[] { instance, typeEl })
            {
                if (target == null) continue;
                Parameter bp = target.get_Parameter(BuiltInParameter.DOOR_FIRE_RATING);
                if (bp != null)
                {
                    string v = bp.AsString() ?? bp.AsValueString();
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                }
                foreach (string name in new[] { "Fire Rating", "防火時效", "防火等級", "FIRE RATING" })
                {
                    Parameter lp = target.LookupParameter(name);
                    if (lp != null)
                    {
                        string v = lp.AsString() ?? lp.AsValueString();
                        if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                    }
                }
            }
            return "";
        }
    }
}
