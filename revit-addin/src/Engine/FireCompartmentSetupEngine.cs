using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.Engine
{
    public static class FireCompartmentSetupEngine
    {
        private static readonly Guid GuidType = new Guid("f1a2c3d4-1001-4a11-8b22-000000000001");

        private static bool MatchesAnyPattern(string name, IEnumerable<string> patterns)
        {
            if (string.IsNullOrWhiteSpace(name) || patterns == null) return false;
            foreach (string p in patterns)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                try
                {
                    var rx = FireCompartmentRules.ToRegex(p);
                    if (rx != null && rx.IsMatch(name)) return true;
                }
                catch
                {
                    if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            return false;
        }

        private static bool IsParamBoundToCategory(Document doc, string paramName, Category cat, out Definition foundDef, out ElementBinding foundBinding)
        {
            foundDef = null;
            foundBinding = null;
            if (doc == null || cat == null || string.IsNullOrWhiteSpace(paramName)) return false;

            DefinitionBindingMapIterator it = doc.ParameterBindings.ForwardIterator();
            it.Reset();
            while (it.MoveNext())
            {
                Definition d = it.Key;
                if (d == null || !string.Equals(d.Name, paramName, StringComparison.OrdinalIgnoreCase)) continue;
                foundDef = d;
                foundBinding = it.Current as ElementBinding;
                if (foundBinding != null && foundBinding.Categories != null && foundBinding.Categories.Contains(cat))
                {
                    return true;
                }
                return false;
            }
            return false;
        }

        private static AreaScheme FindFireScheme(Document doc, FireCompartmentRules rules, long preferredId = -1)
        {
            List<AreaScheme> schemes = new FilteredElementCollector(doc)
                .OfClass(typeof(AreaScheme))
                .Cast<AreaScheme>()
                .ToList();

            if (preferredId > 0)
            {
                AreaScheme hit = schemes.FirstOrDefault(s => s.Id.GetIdVal() == preferredId);
                if (hit != null) return hit;
            }

            foreach (AreaScheme sc in schemes)
            {
                if (MatchesAnyPattern(sc.Name, rules.AreaSchemeNamePatterns))
                {
                    return sc;
                }
            }
            return null;
        }

        public static SetupPreflightState InspectPreflight(Document doc, FireCompartmentRules rules, string sharedParamsFilePath)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new FireCompartmentRules();

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            AreaScheme fireScheme = FindFireScheme(doc, rules);

            List<AreaScheme> allSchemes = new FilteredElementCollector(doc)
                .OfClass(typeof(AreaScheme))
                .Cast<AreaScheme>()
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<Level> allLevels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();

            List<View> allViews = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .ToList();

            ViewPlan existingTemplate = allViews
                .OfType<ViewPlan>()
                .FirstOrDefault(vp => vp.IsTemplate && vp.ViewType == ViewType.AreaPlan &&
                                      (vp.Name ?? "").IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0);

            FamilySymbol compactTag = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_AreaTags)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .FirstOrDefault(fs => (fs.Name ?? "").IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0);

            View baseLegend = allViews.FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.Legend);
            View pureLegend = allViews.FirstOrDefault(v =>
                !v.IsTemplate &&
                (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView) &&
                string.Equals(v.Name, "防火區劃圖 標示", StringComparison.OrdinalIgnoreCase))
                ?? allViews.FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.Legend && (v.Name ?? "").IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0);

            View regView = allViews.FirstOrDefault(v =>
                !v.IsTemplate &&
                (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView) &&
                ((v.Name ?? "").IndexOf("法規", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (v.Name ?? "").IndexOf("計算式", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (v.Name ?? "").IndexOf("豎道", StringComparison.OrdinalIgnoreCase) >= 0));

            SetupPreflightState state = new SetupPreflightState
            {
                DocumentTitle = doc.Title ?? "RevitProject",
                FireSchemeExists = fireScheme != null,
                FireSchemeId = fireScheme != null ? fireScheme.Id.GetIdVal() : -1,
                FireSchemeName = fireScheme != null ? fireScheme.Name : "",
                TypeParamBound = IsParamBoundToCategory(doc, "防火區劃類型", areasCat, out _, out _),
                BuildingParamBound = IsParamBoundToCategory(doc, "防火區劃棟別", areasCat, out _, out _),
                ShaftParamBound = IsParamBoundToCategory(doc, "豎道群組編號", areasCat, out _, out _),
                FormulaParamBound = IsParamBoundToCategory(doc, "防火區劃計算式", areasCat, out _, out _),
                ViewTemplateExists = existingTemplate != null,
                ExistingViewTemplateName = existingTemplate != null ? existingTemplate.Name : "",
                CompactAreaTagExists = compactTag != null,
                ExistingAreaTagName = compactTag != null ? compactTag.Name : "",
                PureLegendViewExists = pureLegend != null,
                ExistingPureLegendName = pureLegend != null ? pureLegend.Name : "",
                HasAnyBaseLegendInModel = baseLegend != null,
                RegulationLegendViewExists = regView != null,
                ExistingRegulationLegendName = regView != null ? regView.Name : "",
                TotalModelLevelCount = allLevels.Count,
                SharedParamsFilePath = sharedParamsFilePath ?? "",
                SharedParamsFileExists = !string.IsNullOrWhiteSpace(sharedParamsFilePath) && File.Exists(sharedParamsFilePath),
                AvailableSchemes = allSchemes.Select(s => s.Name ?? "").ToList()
            };

            if (fireScheme != null)
            {
                ViewSchedule existingSched = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSchedule))
                    .Cast<ViewSchedule>()
                    .FirstOrDefault(vs => vs.Definition != null && vs.Definition.AreaSchemeId == fireScheme.Id);
                if (existingSched != null)
                {
                    state.ScheduleExists = true;
                    state.ExistingScheduleName = existingSched.Name;
                }

                ColorFillScheme existingCf = new FilteredElementCollector(doc)
                    .OfClass(typeof(ColorFillScheme))
                    .Cast<ColorFillScheme>()
                    .FirstOrDefault(cf => cf.AreaSchemeId == fireScheme.Id &&
                                          ((cf.Title ?? "").IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                           (cf.Name ?? "").IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0));
                if (existingCf != null)
                {
                    state.ColorFillSchemeExists = true;
                    state.ExistingColorFillName = existingCf.Title ?? existingCf.Name;
                }

                List<ViewPlan> fireViews = allViews
                    .OfType<ViewPlan>()
                    .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id)
                    .ToList();
                state.FireAreaPlanViewCount = fireViews.Count;

                HashSet<long> coveredLevelIds = new HashSet<long>(
                    fireViews.Where(vp => vp.GenLevel != null).Select(vp => vp.GenLevel.Id.GetIdVal()));

                foreach (Level lv in allLevels)
                {
                    if (!coveredLevelIds.Contains(lv.Id.GetIdVal()))
                    {
                        state.MissingAreaPlanLevels.Add(new MissingLevelItem
                        {
                            LevelId = lv.Id.GetIdVal(),
                            LevelName = lv.Name ?? ("Level " + lv.Id.GetIdVal()),
                            ElevationM = Math.Round(RevitCompat.FeetToMm(lv.Elevation) / 1000.0, 2),
                            IsSelected = true
                        });
                    }
                }

                state.PlacedFireAreaCount = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_Areas)
                    .WhereElementIsNotElementType()
                    .OfType<Area>()
                    .Count(a => a.AreaScheme != null && a.AreaScheme.Id == fireScheme.Id && a.Location != null && a.Area > 0.0);

                if (doc.ActiveView is ViewPlan activeVp && !activeVp.IsTemplate && activeVp.ViewType == ViewType.AreaPlan &&
                    activeVp.AreaScheme != null && activeVp.AreaScheme.Id == fireScheme.Id)
                {
                    state.ActiveFirePlanViewId = activeVp.Id.GetIdVal();
                    state.ActiveFirePlanViewName = activeVp.Name ?? "";
                }
            }
            else
            {
                foreach (Level lv in allLevels)
                {
                    state.MissingAreaPlanLevels.Add(new MissingLevelItem
                    {
                        LevelId = lv.Id.GetIdVal(),
                        LevelName = lv.Name ?? ("Level " + lv.Id.GetIdVal()),
                        ElevationM = Math.Round(RevitCompat.FeetToMm(lv.Elevation) / 1000.0, 2),
                        IsSelected = true
                    });
                }
            }

            return state;
        }

        public static SetupExecutionResult ExecuteSetup(Document doc, FireCompartmentRules rules, SetupExecutionOptions opts)
        {
            SetupExecutionResult res = new SetupExecutionResult();
            if (doc == null)
            {
                res.ErrorMessage = "目前沒有開啟中的 Revit 模型文件。";
                return res;
            }
            if (opts == null) opts = new SetupExecutionOptions();
            if (!string.IsNullOrWhiteSpace(opts.RulesFilePath) && File.Exists(opts.RulesFilePath))
            {
                try { rules = FireCompartmentRules.LoadFromFile(opts.RulesFilePath); }
                catch { }
            }
            if (rules == null) rules = new FireCompartmentRules();

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            if (areasCat == null)
            {
                res.ErrorMessage = "無法取得模型之 Areas (OST_Areas) 類別。";
                return res;
            }

            AreaScheme fireScheme = FindFireScheme(doc, rules, opts.TargetAreaSchemeId);

            using (Transaction tx = new Transaction(doc, "防火區劃標準底盤與建照計算式建置"))
            {
                try
                {
                    tx.Start();

                    if (opts.BindSharedParameters)
                    {
                        BindSharedParametersStep(doc, areasCat, opts.SharedParamsFilePath, res.Logs);
                        doc.Regenerate();
                    }
                    else if (opts.WriteAreaFormulaParameter &&
                             !IsParamBoundToCategory(doc, "防火區劃計算式", areasCat, out _, out _) &&
                             !string.IsNullOrWhiteSpace(opts.SharedParamsFilePath) &&
                             File.Exists(opts.SharedParamsFilePath))
                    {
                        BindSharedParametersStep(doc, areasCat, opts.SharedParamsFilePath, res.Logs);
                        doc.Regenerate();
                    }

                    if (opts.CreateMissingAreaPlans)
                    {
                        if (fireScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚未建立「防火區劃面積」Area Scheme，無法自動建立面積平面視圖。");
                        }
                        else
                        {
                            CreateMissingAreaPlansStep(doc, fireScheme, opts, res.Logs);
                            doc.Regenerate();
                        }
                    }

                    if (opts.CreateCompactAreaTag)
                    {
                        CreateCompactAreaTagStep(doc, res.Logs);
                    }

                    if (opts.CreateSchedule)
                    {
                        if (fireScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚未建立「防火區劃面積」Area Scheme，無法建立對應面積明細表。");
                        }
                        else
                        {
                            CreateAreaScheduleStep(doc, areasCat, fireScheme, res.Logs);
                        }
                    }

                    ColorFillScheme configuredColorScheme = null;
                    if (opts.ConfigureColorFill)
                    {
                        if (fireScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚未建立「防火區劃面積」Area Scheme，無法設定 3 類標準配色方案。");
                        }
                        else
                        {
                            configuredColorScheme = ConfigureColorFillStep(doc, areasCat, fireScheme, rules, opts.ApplyColorFillToExistingViews, res.Logs);
                        }
                    }

                    if (opts.CreateOrUpdateViewTemplate)
                    {
                        if (fireScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚未建立「防火區劃面積」Area Scheme，無法建置標準視圖樣板。");
                        }
                        else
                        {
                            CreateOrUpdateViewTemplateStep(doc, areasCat, fireScheme, configuredColorScheme, opts, res.Logs);
                            doc.Regenerate();
                        }
                    }

                    if (opts.CreatePureLegendView)
                    {
                        CreatePureLegendViewStep(doc, rules, opts.OverwriteLegendContent, res.Logs);
                    }

                    if (opts.CreateRegulationFormulaView || opts.WriteFloorFormulaTextNotes || opts.WriteAreaFormulaParameter || opts.PlaceInAreaFormulaNotes)
                    {
                        if (fireScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚未建立「防火區劃面積」Area Scheme，無法產生建照計算式與法規檢討視圖。");
                        }
                        else
                        {
                            FireAuditResult liveAudit = FireCompartmentAuditEngine.Run(doc, rules, new FireAuditRunOptions
                            {
                                SelectedFireSchemeId = fireScheme.Id.GetIdVal(),
                                CheckDoors = false,
                                CheckDrawingStandards = false,
                                CheckReconciliation = false
                            });

                            string style = string.IsNullOrWhiteSpace(opts.FormulaStyle)
                                ? (rules.FormulaStandards != null ? rules.FormulaStandards.DefaultFormulaStyle : "permit_detailed")
                                : opts.FormulaStyle;

                            if (opts.CreateRegulationFormulaView)
                            {
                                CreateRegulationFormulaViewStep(doc, liveAudit, rules, style, res.Logs);
                            }

                            if (opts.WriteAreaFormulaParameter)
                            {
                                WriteAreaFormulaParameterStep(doc, fireScheme, liveAudit, rules, res.Logs);
                            }

                            if (opts.PlaceInAreaFormulaNotes)
                            {
                                PlaceInAreaFormulaNotesStep(doc, fireScheme, liveAudit, rules, opts, res.Logs);
                            }

                            if (opts.WriteFloorFormulaTextNotes)
                            {
                                WriteFloorFormulaTextNotesStep(doc, fireScheme, liveAudit, rules, style, opts.TargetViewId, res.Logs);
                            }
                        }
                    }

                    tx.Commit();
                    res.Succeeded = true;
                }
                catch (Exception ex)
                {
                    if (tx.HasStarted() && !tx.HasEnded()) tx.RollBack();
                    res.Succeeded = false;
                    res.ErrorMessage = ex.Message;
                    res.Logs.Add("[ERR] 建置已安全回滾（Rollback）：" + ex.Message);
                }
            }

            return res;
        }

        private static void BindSharedParametersStep(Document doc, Category areasCat, string sharedParamsFilePath, List<string> logs)
        {
            if (string.IsNullOrWhiteSpace(sharedParamsFilePath) || !File.Exists(sharedParamsFilePath))
            {
                throw new FileNotFoundException("找不到標準共用參數檔 FireCompartment_SharedParams.txt。", sharedParamsFilePath);
            }

            Application app = doc.Application;
            string originalFile = app.SharedParametersFilename;
            try
            {
                app.SharedParametersFilename = sharedParamsFilePath;
                DefinitionFile defFile = app.OpenSharedParameterFile();
                if (defFile == null)
                {
                    throw new InvalidOperationException("無法開啟共用參數檔：" + sharedParamsFilePath);
                }

                int boundCount = 0;
                foreach (DefinitionGroup grp in defFile.Groups)
                {
                    foreach (Definition def in grp.Definitions)
                    {
                        ExternalDefinition extDef = def as ExternalDefinition;
                        if (extDef == null) continue;

                        if (IsParamBoundToCategory(doc, extDef.Name, areasCat, out Definition docDef, out ElementBinding existingBinding))
                        {
                            logs.Add("[OK] 共用參數「" + extDef.Name + "」已綁定至 Areas，略過。");
                            continue;
                        }

                        if (docDef != null && existingBinding != null)
                        {
                            CategorySet updatedCats = app.Create.NewCategorySet();
                            if (existingBinding.Categories != null)
                            {
                                foreach (Category c in existingBinding.Categories) updatedCats.Insert(c);
                            }
                            updatedCats.Insert(areasCat);
                            ElementBinding newBinding = existingBinding is TypeBinding
                                ? (ElementBinding)app.Create.NewTypeBinding(updatedCats)
                                : (ElementBinding)app.Create.NewInstanceBinding(updatedCats);

                            if (!doc.ParameterBindings.ReInsert(docDef, newBinding, GroupTypeId.IdentityData))
                            {
                                doc.ParameterBindings.ReInsert(docDef, newBinding);
                            }
                            logs.Add("[UPDATE] 已將既有共用參數「" + extDef.Name + "」增補綁定至 Areas。");
                            boundCount++;
                        }
                        else
                        {
                            CategorySet cats = app.Create.NewCategorySet();
                            cats.Insert(areasCat);
                            InstanceBinding ib = app.Create.NewInstanceBinding(cats);
                            if (!doc.ParameterBindings.Insert(extDef, ib, GroupTypeId.IdentityData))
                            {
                                if (!doc.ParameterBindings.Insert(extDef, ib))
                                {
                                    throw new InvalidOperationException("無法將共用參數「" + extDef.Name + "」綁定至 Areas。");
                                }
                            }
                            logs.Add("[CREATE] 已綁定共用參數「" + extDef.Name + "」（識別資料群組 → Areas）。");
                            boundCount++;
                        }
                    }
                }

                if (boundCount == 0)
                {
                    logs.Add("[INFO] 4 項標準共用參數皆已就緒。");
                }
            }
            finally
            {
                app.SharedParametersFilename = originalFile ?? "";
            }
        }

        private static string EnsureUniqueViewName(Document doc, ViewType viewType, string desiredName)
        {
            HashSet<string> used = new HashSet<string>(
                new FilteredElementCollector(doc)
                    .OfClass(typeof(View))
                    .Cast<View>()
                    .Where(v => !v.IsTemplate && v.ViewType == viewType)
                    .Select(v => v.Name ?? ""),
                StringComparer.OrdinalIgnoreCase);

            if (!used.Contains(desiredName)) return desiredName;
            for (int i = 2; i < 100; i++)
            {
                string cand = desiredName + " (" + i + ")";
                if (!used.Contains(cand)) return cand;
            }
            return desiredName + "_" + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        private static void CreateMissingAreaPlansStep(Document doc, AreaScheme fireScheme, SetupExecutionOptions opts, List<string> logs)
        {
            List<ViewPlan> existingViews = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id)
                .ToList();

            HashSet<long> coveredLevelIds = new HashSet<long>(
                existingViews.Where(vp => vp.GenLevel != null).Select(vp => vp.GenLevel.Id.GetIdVal()));

            HashSet<long> selectedSet = (opts.SelectedMissingLevelIds != null && opts.SelectedMissingLevelIds.Count > 0)
                ? new HashSet<long>(opts.SelectedMissingLevelIds)
                : null;

            List<Level> targetLevels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .Where(lv => !coveredLevelIds.Contains(lv.Id.GetIdVal()) &&
                             (selectedSet == null || selectedSet.Contains(lv.Id.GetIdVal())))
                .OrderBy(lv => lv.Elevation)
                .ToList();

            if (targetLevels.Count == 0)
            {
                logs.Add("[OK] 所有指定樓層皆已有防火區劃平面視圖，無須補建。");
                return;
            }

            int scale = opts.DefaultViewScale > 0 ? opts.DefaultViewScale : 300;
            int created = 0;
            foreach (Level lv in targetLevels)
            {
                ViewPlan vp = ViewPlan.CreateAreaPlan(doc, fireScheme.Id, lv.Id);
                if (vp == null) continue;
                string safeName = EnsureUniqueViewName(doc, ViewType.AreaPlan, (lv.Name ?? "Level") + " 防火區劃圖");
                try { vp.Name = safeName; } catch { }
                try { vp.Scale = scale; } catch { }
                created++;
            }
            logs.Add("[CREATE] 已批次建立 " + created + " 張「" + fireScheme.Name + "」平面視圖（比例 1:" + scale + "）。");
        }

        private static void CreateCompactAreaTagStep(Document doc, List<string> logs)
        {
            List<FamilySymbol> tagSymbols = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_AreaTags)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .ToList();

            if (tagSymbols.Count == 0)
            {
                logs.Add("[WARN] 模型尚未載入任何「區域標籤 (OST_AreaTags)」族群，無法自動建立「防火區劃標籤」。");
                return;
            }

            FamilySymbol existing = tagSymbols.FirstOrDefault(fs =>
                string.Equals(fs.Name, "防火區劃標籤", StringComparison.OrdinalIgnoreCase) ||
                (fs.Name ?? "").IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0);

            if (existing != null)
            {
                logs.Add("[OK] 精簡區域標籤「" + existing.FamilyName + ": " + existing.Name + "」已存在，略過。");
                return;
            }

            FamilySymbol baseSym = tagSymbols[0];
            ElementType dupEl = baseSym.Duplicate("防火區劃標籤");
            FamilySymbol newSym = dupEl as FamilySymbol;
            if (newSym != null)
            {
                if (!newSym.IsActive) newSym.Activate();
                foreach (string hideParam in new[] { "Area", "面積", "Show Area", "Number", "編號", "空間類型名稱" })
                {
                    Parameter p = newSym.LookupParameter(hideParam);
                    if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Integer)
                    {
                        try { p.Set(0); } catch { }
                    }
                }
                foreach (string showParam in new[] { "Name", "名稱", "Show Name" })
                {
                    Parameter p = newSym.LookupParameter(showParam);
                    if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Integer)
                    {
                        try { p.Set(1); } catch { }
                    }
                }
                logs.Add("[CREATE] 已自「" + baseSym.FamilyName + ": " + baseSym.Name + "」複製建立精簡標籤「防火區劃標籤」。");
            }
        }

        private static void CreateAreaScheduleStep(Document doc, Category areasCat, AreaScheme fireScheme, List<string> logs)
        {
            const string targetName = "防火區劃面積明細表";
            ViewSchedule existing = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .FirstOrDefault(vs => string.Equals(vs.Name, targetName, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                logs.Add("[OK] 明細表「" + existing.Name + "」已存在，略過重複建立。");
                return;
            }

            ViewSchedule sched = ViewSchedule.CreateSchedule(doc, areasCat.Id, fireScheme.Id);
            sched.Name = targetName;
            ScheduleDefinition sd = sched.Definition;
            sd.IsItemized = true;
            sd.ShowGrandTotal = true;
            sd.ShowGrandTotalTitle = true;
            sd.ShowGrandTotalCount = true;
            sd.GrandTotalTitle = "防火區劃總計";

            IList<SchedulableField> avail = sd.GetSchedulableFields();
            SchedulableField FindField(params string[] names)
            {
                foreach (string n in names)
                {
                    SchedulableField hit = avail.FirstOrDefault(f => string.Equals(f.GetName(doc), n, StringComparison.OrdinalIgnoreCase));
                    if (hit != null) return hit;
                }
                return null;
            }

            Dictionary<string, ScheduleField> addedByTag = new Dictionary<string, ScheduleField>(StringComparer.OrdinalIgnoreCase);

            void TryAddField(string tag, bool isTotals, params string[] names)
            {
                SchedulableField sf = FindField(names);
                if (sf == null)
                {
                    logs.Add("[WARN] 明細表找不到可排程欄位：" + string.Join("/", names));
                    return;
                }
                ScheduleField added = sd.AddField(sf);
                if (isTotals) added.DisplayType = ScheduleFieldDisplayType.Totals;
                addedByTag[tag] = added;
            }

            TryAddField("building", false, "防火區劃棟別");
            TryAddField("level", false, "樓層", "Level");
            TryAddField("type", false, "防火區劃類型", "空間類型");
            TryAddField("number", false, "編號", "Number");
            TryAddField("name", false, "名稱", "Name");
            TryAddField("area", true, "面積", "Area");
            TryAddField("formula", false, "防火區劃計算式");
            TryAddField("shaft", false, "豎道群組編號");
            TryAddField("comments", false, "備註", "Comments");

            foreach (string sortKey in new[] { "building", "level", "type", "name" })
            {
                if (!addedByTag.TryGetValue(sortKey, out ScheduleField sf)) continue;
                if (!sd.CanSortByField(sf.FieldId)) continue;
                ScheduleSortGroupField sfg = new ScheduleSortGroupField(sf.FieldId, ScheduleSortOrder.Ascending);
                if (sortKey == "building" || sortKey == "level")
                {
                    sfg.ShowHeader = true;
                    sfg.ShowFooter = true;
                    sfg.ShowFooterTitle = true;
                    sfg.ShowFooterCount = true;
                }
                sd.AddSortGroupField(sfg);
            }

            logs.Add("[CREATE] 已建立 4 層排序明細表「" + sched.Name + "」（棟別 → 樓層 → 類型 → 名稱）。");
        }

        private static FillPatternElement EnsureDraftingPattern(Document doc, IEnumerable<string> preferredNames, string fallbackKind, List<string> logs)
        {
            List<FillPatternElement> draftingPatterns = new FilteredElementCollector(doc)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .Where(fpe =>
                {
                    FillPattern fp = fpe.GetFillPattern();
                    return fp != null && fp.Target == FillPatternTarget.Drafting;
                })
                .ToList();

            if (fallbackKind == "SOLID")
            {
                FillPatternElement solid = draftingPatterns.FirstOrDefault(fpe => fpe.GetFillPattern().IsSolidFill);
                if (solid != null) return solid;
                FillPattern solidFp = new FillPattern("單色填滿", FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
                FillGrid fg = new FillGrid();
                solidFp.SetFillGrids(new List<FillGrid> { fg });
                return FillPatternElement.Create(doc, solidFp);
            }

            if (preferredNames != null)
            {
                foreach (string pn in preferredNames)
                {
                    if (string.IsNullOrWhiteSpace(pn)) continue;
                    string cleanPn = pn.Replace("<", "").Replace(">", "").Trim();
                    FillPatternElement hit = draftingPatterns.FirstOrDefault(fpe =>
                        string.Equals(fpe.Name, pn, StringComparison.OrdinalIgnoreCase) ||
                        (fpe.Name ?? "").IndexOf(cleanPn, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (hit != null) return hit;
                }
            }

            if (fallbackKind == "CROSS3")
            {
                FillPatternElement existing = draftingPatterns.FirstOrDefault(fpe =>
                    (fpe.Name ?? "").IndexOf("對角交叉填充線 3mm", StringComparison.OrdinalIgnoreCase) >= 0);
                if (existing != null) return existing;

                double step = RevitCompat.MmToFeet(3.0);
                FillPattern fp = new FillPattern("對角交叉填充線 3mm", FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
                FillGrid g1 = new FillGrid(Math.PI / 4.0, step);
                FillGrid g2 = new FillGrid(-Math.PI / 4.0, step);
                fp.SetFillGrids(new List<FillGrid> { g1, g2 });
                FillPatternElement created = FillPatternElement.Create(doc, fp);
                logs.Add("[CREATE] 已建立製圖填滿樣式「" + created.Name + "」。");
                return created;
            }

            // STEEL
            FillPatternElement steel = draftingPatterns.FirstOrDefault(fpe =>
                string.Equals(fpe.Name, "鋼", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fpe.Name, "Steel", StringComparison.OrdinalIgnoreCase) ||
                (fpe.Name ?? "").IndexOf("鋼", StringComparison.OrdinalIgnoreCase) >= 0);
            if (steel != null) return steel;

            double mainStep = RevitCompat.MmToFeet(3.0);
            FillPattern steelFp = new FillPattern("鋼", FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
            FillGrid s1 = new FillGrid(Math.PI / 4.0, mainStep);
            FillGrid s2 = new FillGrid(Math.PI / 4.0, mainStep) { Origin = new UV(RevitCompat.MmToFeet(0.6), 0.0) };
            steelFp.SetFillGrids(new List<FillGrid> { s1, s2 });
            FillPatternElement createdSteel = FillPatternElement.Create(doc, steelFp);
            logs.Add("[CREATE] 已建立製圖填滿樣式「" + createdSteel.Name + "」。");
            return createdSteel;
        }

        private static Color GetClassColor(FireCompartmentRules rules, string clsKey, byte defR, byte defG, byte defB)
        {
            if (rules != null && rules.ClassDefinitions != null &&
                rules.ClassDefinitions.TryGetValue(clsKey, out FireClassDefinition def) &&
                def != null && def.Rgb != null && def.Rgb.Count == 3)
            {
                byte r = (byte)Math.Max(0, Math.Min(255, def.Rgb[0]));
                byte g = (byte)Math.Max(0, Math.Min(255, def.Rgb[1]));
                byte b = (byte)Math.Max(0, Math.Min(255, def.Rgb[2]));
                return new Color(r, g, b);
            }
            return new Color(defR, defG, defB);
        }

        private static string GetClassName(FireCompartmentRules rules, string clsKey, string fallback)
        {
            if (rules != null && rules.ClassDefinitions != null &&
                rules.ClassDefinitions.TryGetValue(clsKey, out FireClassDefinition def) &&
                def != null && !string.IsNullOrWhiteSpace(def.CanonicalName))
            {
                return def.CanonicalName.Trim();
            }
            return fallback;
        }

        private static IEnumerable<string> GetClassPatterns(FireCompartmentRules rules, string clsKey)
        {
            if (rules != null && rules.ClassDefinitions != null &&
                rules.ClassDefinitions.TryGetValue(clsKey, out FireClassDefinition def) &&
                def != null && def.FillPatternNames != null)
            {
                return def.FillPatternNames;
            }
            return null;
        }

        private static ColorFillScheme ConfigureColorFillStep(
            Document doc, Category areasCat, AreaScheme fireScheme, FireCompartmentRules rules,
            bool applyToViews, List<string> logs)
        {
            FillPatternElement steelPat = EnsureDraftingPattern(doc, GetClassPatterns(rules, "C"), "STEEL", logs);
            FillPatternElement cross3Pat = EnsureDraftingPattern(doc, GetClassPatterns(rules, "A"), "CROSS3", logs);
            FillPatternElement solidPat = EnsureDraftingPattern(doc, GetClassPatterns(rules, "B"), "SOLID", logs);

            List<ColorFillScheme> schemeCandidates = new FilteredElementCollector(doc)
                .OfClass(typeof(ColorFillScheme))
                .Cast<ColorFillScheme>()
                .Where(cf => cf.AreaSchemeId == fireScheme.Id)
                .ToList();

            if (schemeCandidates.Count == 0)
            {
                logs.Add("[WARN] 找不到可複製之基底面積配色方案，請先建立至少一張「防火區劃面積」平面視圖後再試。");
                return null;
            }

            const string stdTitle = "防火區劃標準配色";
            ColorFillScheme targetScheme = schemeCandidates.FirstOrDefault(cf =>
                string.Equals(cf.Title, stdTitle, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cf.Name, stdTitle, StringComparison.OrdinalIgnoreCase));

            if (targetScheme == null)
            {
                ColorFillScheme baseScheme = schemeCandidates[0];
                ElementId dupId = baseScheme.Duplicate(stdTitle);
                targetScheme = doc.GetElement(dupId) as ColorFillScheme;
                if (targetScheme != null)
                {
                    targetScheme.Title = stdTitle;
                    logs.Add("[CREATE] 已建立配色方案「" + stdTitle + "」。");
                }
            }

            if (targetScheme == null) return null;

            ElementId typeParamId = SharedParameterElement.Lookup(doc, GuidType)?.Id;
            if (typeParamId == null || !targetScheme.IsValidParameterDefinitionId(typeParamId))
            {
                foreach (ElementId pid in targetScheme.GetSupportedParameterIds())
                {
                    Element pe = doc.GetElement(pid);
                    if (pe != null && string.Equals(pe.Name, "防火區劃類型", StringComparison.OrdinalIgnoreCase))
                    {
                        typeParamId = pid;
                        break;
                    }
                }
            }

            if (typeParamId == null || !targetScheme.IsValidParameterDefinitionId(typeParamId))
            {
                logs.Add("[WARN] 配色方案無法切換至「防火區劃類型」參數，請先確認參數已綁定至 Areas。");
                return targetScheme;
            }

            if (targetScheme.ParameterDefinition != typeParamId)
            {
                targetScheme.ParameterDefinition = typeParamId;
                logs.Add("[UPDATE] 已將配色方案分色參數設定為「防火區劃類型」。");
            }

            var specs = new[]
            {
                new { Name = GetClassName(rules, "C", "一小時防火時效"), Col = GetClassColor(rules, "C", 150, 150, 150), PatId = steelPat.Id },
                new { Name = GetClassName(rules, "A", "停車空間／大空間自成區劃"), Col = GetClassColor(rules, "A", 180, 180, 180), PatId = cross3Pat.Id },
                new { Name = GetClassName(rules, "B", "垂直豎道區劃"), Col = GetClassColor(rules, "B", 160, 160, 160), PatId = solidPat.Id }
            };

            IList<ColorFillSchemeEntry> currentEntries = targetScheme.GetEntries();
            foreach (var sp in specs)
            {
                ColorFillSchemeEntry existingEntry = currentEntries.FirstOrDefault(e =>
                    e.StorageType == StorageType.String &&
                    string.Equals(e.GetStringValue(), sp.Name, StringComparison.OrdinalIgnoreCase));

                if (existingEntry != null)
                {
                    existingEntry.Caption = sp.Name;
                    existingEntry.Color = sp.Col;
                    existingEntry.FillPatternId = sp.PatId;
                    existingEntry.IsVisible = true;
                    if (targetScheme.CanUpdateEntry(existingEntry))
                    {
                        targetScheme.UpdateEntry(existingEntry);
                        logs.Add("[UPDATE] 已更新配色項目「" + sp.Name + "」。");
                    }
                }
                else
                {
                    ColorFillSchemeEntry entry = new ColorFillSchemeEntry(StorageType.String);
                    entry.SetStringValue(sp.Name);
                    entry.Caption = sp.Name;
                    entry.Color = sp.Col;
                    entry.FillPatternId = sp.PatId;
                    entry.IsVisible = true;
                    if (targetScheme.IsEntryConsistentWithScheme(entry) == EntryAndSchemeConsistency.Consistent)
                    {
                        targetScheme.AddEntry(entry);
                        logs.Add("[CREATE] 已新增配色項目「" + sp.Name + "」。");
                    }
                }
            }

            if (applyToViews)
            {
                List<ViewPlan> firePlans = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewPlan))
                    .Cast<ViewPlan>()
                    .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id)
                    .ToList();

                int applied = 0;
                foreach (ViewPlan vp in firePlans)
                {
                    try
                    {
                        if (vp.CanApplyColorFillScheme(areasCat.Id, targetScheme.Id))
                        {
                            vp.SetColorFillSchemeId(areasCat.Id, targetScheme.Id);
                            applied++;
                        }
                    }
                    catch
                    {
                        // View template may lock Color Scheme; handled gracefully
                    }
                }
                logs.Add("[OK] 已將「" + stdTitle + "」套用至 " + applied + " / " + firePlans.Count + " 張防火區劃平面視圖。");
            }

            return targetScheme;
        }

        private static void CreateOrUpdateViewTemplateStep(
            Document doc,
            Category areasCat,
            AreaScheme fireScheme,
            ColorFillScheme configuredColorScheme,
            SetupExecutionOptions opts,
            List<string> logs)
        {
            List<ViewPlan> allAreaPlans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => vp.ViewType == ViewType.AreaPlan)
                .ToList();

            ViewPlan tmpl = allAreaPlans.FirstOrDefault(vp =>
                vp.IsTemplate &&
                (vp.Name ?? "").IndexOf("防火區劃", StringComparison.OrdinalIgnoreCase) >= 0);

            List<ViewPlan> fireViews = allAreaPlans
                .Where(vp => !vp.IsTemplate && vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id)
                .ToList();

            if (tmpl == null)
            {
                ViewPlan seedView = fireViews.FirstOrDefault();
                if (seedView == null)
                {
                    logs.Add("[SKIP] 模型尚無任何「防火區劃面積」平面視圖，無法衍生視圖樣板。");
                    return;
                }
                tmpl = seedView.CreateViewTemplate() as ViewPlan;
                if (tmpl == null)
                {
                    logs.Add("[WARN] 無法由面積平面視圖建立視圖樣板。");
                    return;
                }
                try { tmpl.Name = "防火區劃面積圖"; } catch { }
                logs.Add("[CREATE] 已建立標準視圖樣板「" + tmpl.Name + "」。");
            }
            else
            {
                logs.Add("[UPDATE] 已更新既有視圖樣板「" + tmpl.Name + "」。");
            }

            try { tmpl.DisplayStyle = DisplayStyle.HLR; } catch { }
            try { tmpl.DetailLevel = ViewDetailLevel.Coarse; } catch { }

            if (opts.HideBoundaryLinesInTemplate)
            {
                try
                {
                    Category areaLinesCat = doc.Settings.Categories.get_Item(BuiltInCategory.OST_AreaSchemeLines);
                    if (areaLinesCat != null && tmpl.CanCategoryBeHidden(areaLinesCat.Id))
                    {
                        tmpl.SetCategoryHidden(areaLinesCat.Id, true);
                        logs.Add("[OK] 視圖樣板已設定隱藏 <區域邊界>（OST_AreaSchemeLines），確保正式出圖整潔。");
                    }
                }
                catch { }
            }

            if (configuredColorScheme != null)
            {
                try
                {
                    if (tmpl.CanApplyColorFillScheme(areasCat.Id, configuredColorScheme.Id))
                    {
                        tmpl.SetColorFillSchemeId(areasCat.Id, configuredColorScheme.Id);
                    }
                }
                catch { }
            }

            // Unlock Scale, Orientation, Scope Box (and Color Fill if per-view override desired) for multi-building flexibility
            try
            {
                ICollection<ElementId> allParamIds = tmpl.GetTemplateParameterIds();
                List<ElementId> nonControlled = new List<ElementId>(tmpl.GetNonControlledTemplateParameterIds() ?? new List<ElementId>());
                BuiltInParameter[] unlockBips = new[]
                {
                    BuiltInParameter.VIEW_SCALE_PULLDOWN_METRIC,
                    BuiltInParameter.VIEW_SCALE,
                    BuiltInParameter.PLAN_VIEW_NORTH,
                    BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP
                };
                foreach (BuiltInParameter bip in unlockBips)
                {
                    ElementId pid = RevitCompat.ToElementId((int)bip);
                    if (allParamIds.Contains(pid) && !nonControlled.Contains(pid))
                    {
                        nonControlled.Add(pid);
                    }
                }
                tmpl.SetNonControlledTemplateParameterIds(nonControlled);
                logs.Add("[OK] 已解除視圖樣板「比例」「方位」「範圍框 (Scope Box)」控制鎖定（支援多棟分區）。");
            }
            catch { }

            if (opts.ApplyTemplateToFireViews && fireViews.Count > 0)
            {
                int assigned = 0;
                foreach (ViewPlan vp in fireViews)
                {
                    if (vp.ViewTemplateId == null || vp.ViewTemplateId == ElementId.InvalidElementId)
                    {
                        try
                        {
                            vp.ViewTemplateId = tmpl.Id;
                            assigned++;
                        }
                        catch { }
                    }
                }
                if (assigned > 0)
                {
                    logs.Add("[OK] 已將樣板「" + tmpl.Name + "」套用至 " + assigned + " 張尚未指定樣板之防火區劃視圖。");
                }
            }
        }

        private static TextNoteType ResolvePreferredTextNoteType(Document doc, double targetPaperMm)
        {
            List<TextNoteType> types = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .ToList();
            if (types.Count == 0) return null;

            TextNoteType best = types[0];
            double bestDiff = double.MaxValue;
            foreach (TextNoteType t in types)
            {
                Parameter p = t.get_Parameter(BuiltInParameter.TEXT_SIZE);
                if (p == null) continue;
                double mm = RevitCompat.FeetToMm(p.AsDouble());
                double diff = Math.Abs(mm - targetPaperMm);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = t;
                }
            }
            return best;
        }

        private static View GetOrCreateLegendOrDraftingView(Document doc, string viewName, bool clearExistingContent, out bool isPureLegend, out bool skippedExisting, List<string> logs)
        {
            List<View> views = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate && (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView))
                .ToList();

            View existing = views.FirstOrDefault(v => string.Equals(v.Name, viewName, StringComparison.OrdinalIgnoreCase));
            skippedExisting = false;

            if (existing != null)
            {
                isPureLegend = existing.ViewType == ViewType.Legend;
                if (!clearExistingContent)
                {
                    skippedExisting = true;
                    return existing;
                }
                ClearSafeViewAnnotations(doc, existing);
                return existing;
            }

            View baseLegend = views.FirstOrDefault(v => v.ViewType == ViewType.Legend);
            if (baseLegend != null)
            {
                ElementId dupId = baseLegend.Duplicate(ViewDuplicateOption.Duplicate);
                View createdLegend = doc.GetElement(dupId) as View;
                if (createdLegend != null)
                {
                    createdLegend.Name = viewName;
                    ClearSafeViewAnnotations(doc, createdLegend);
                    isPureLegend = true;
                    logs.Add("[CREATE] 已建立純 Revit 圖例視圖（Legend）：「" + viewName + "」（可重複配置於多張出圖圖紙）。");
                    return createdLegend;
                }
            }

            ViewFamilyType draftingVft = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.Drafting);
            if (draftingVft == null)
            {
                throw new InvalidOperationException("找不到可供建立視圖之圖例 (Legend) 或製圖視圖 (DraftingView) 類型。");
            }

            ViewDrafting dv = ViewDrafting.Create(doc, draftingVft.Id);
            dv.Name = viewName;
            isPureLegend = false;
            logs.Add("[INFO] 模型中尚無既有 Legend 可供複製（Revit API 限制），已建立製圖視圖「" + viewName + "」。");
            return dv;
        }

        private static void ClearSafeViewAnnotations(Document doc, View view)
        {
            if (doc == null || view == null) return;
            List<ElementId> toDelete = new List<ElementId>();
            foreach (Element el in new FilteredElementCollector(doc, view.Id).WhereElementIsNotElementType())
            {
                if (el is TextNote || el is FilledRegion || el is CurveElement || el is Dimension || el is FamilyInstance)
                {
                    toDelete.Add(el.Id);
                }
            }
            if (toDelete.Count > 0)
            {
                try { doc.Delete(toDelete); } catch { }
            }
        }

        private static FilledRegionType EnsureLegendFilledRegionType(Document doc, string typeName, FillPatternElement pattern, Color color)
        {
            List<FilledRegionType> allTypes = new FilteredElementCollector(doc)
                .OfClass(typeof(FilledRegionType))
                .Cast<FilledRegionType>()
                .ToList();

            FilledRegionType frType = allTypes.FirstOrDefault(t => string.Equals(t.Name, typeName, StringComparison.OrdinalIgnoreCase));
            if (frType == null && allTypes.Count > 0)
            {
                frType = allTypes[0].Duplicate(typeName) as FilledRegionType;
            }
            if (frType == null) return null;

            if (pattern != null)
            {
                frType.ForegroundPatternId = pattern.Id;
            }
            if (color != null)
            {
                frType.ForegroundPatternColor = color;
            }
            try { frType.IsMasking = false; } catch { }
            return frType;
        }

        private static void CreatePureLegendViewStep(Document doc, FireCompartmentRules rules, bool overwriteContent, List<string> logs)
        {
            const string legendName = "防火區劃圖 標示";
            View targetView = GetOrCreateLegendOrDraftingView(doc, legendName, overwriteContent, out _, out bool skipped, logs);
            if (targetView == null) return;
            if (skipped)
            {
                logs.Add("[OK] 圖例視圖「" + legendName + "」已存在，略過覆寫。");
                return;
            }

            try { targetView.Scale = 100; } catch { }

            FillPatternElement steelPat = EnsureDraftingPattern(doc, GetClassPatterns(rules, "C"), "STEEL", logs);
            FillPatternElement cross3Pat = EnsureDraftingPattern(doc, GetClassPatterns(rules, "A"), "CROSS3", logs);
            FillPatternElement solidPat = EnsureDraftingPattern(doc, GetClassPatterns(rules, "B"), "SOLID", logs);

            var swatchSpecs = new[]
            {
                new { TypeName = "防火區劃圖例_C", Label = "1. " + GetClassName(rules, "C", "一小時防火時效") + "（建技規§79／§83）", Pat = steelPat, Col = GetClassColor(rules, "C", 150, 150, 150) },
                new { TypeName = "防火區劃圖例_A", Label = "2. " + GetClassName(rules, "A", "停車空間／大空間自成區劃") + "（建技規§79-1）", Pat = cross3Pat, Col = GetClassColor(rules, "A", 180, 180, 180) },
                new { TypeName = "防火區劃圖例_B", Label = "3. " + GetClassName(rules, "B", "垂直豎道區劃") + "（建技規§79-2）", Pat = solidPat, Col = GetClassColor(rules, "B", 160, 160, 160) }
            };

            TextNoteType txtType = ResolvePreferredTextNoteType(doc, 2.5);
            double wFeet = RevitCompat.MmToFeet(2000.0);
            double hFeet = RevitCompat.MmToFeet(1000.0);
            double stepY = RevitCompat.MmToFeet(1600.0);
            double textX = RevitCompat.MmToFeet(2500.0);

            for (int i = 0; i < swatchSpecs.Length; i++)
            {
                var sp = swatchSpecs[i];
                double yTop = -i * stepY;
                double yBot = yTop - hFeet;

                FilledRegionType frType = EnsureLegendFilledRegionType(doc, sp.TypeName, sp.Pat, sp.Col);
                if (frType != null)
                {
                    XYZ p0 = new XYZ(0, yBot, 0);
                    XYZ p1 = new XYZ(wFeet, yBot, 0);
                    XYZ p2 = new XYZ(wFeet, yTop, 0);
                    XYZ p3 = new XYZ(0, yTop, 0);

                    CurveLoop loop = new CurveLoop();
                    loop.Append(Line.CreateBound(p0, p1));
                    loop.Append(Line.CreateBound(p1, p2));
                    loop.Append(Line.CreateBound(p2, p3));
                    loop.Append(Line.CreateBound(p3, p0));

                    FilledRegion.Create(doc, frType.Id, targetView.Id, new List<CurveLoop> { loop });
                }

                if (txtType != null)
                {
                    TextNoteOptions tnOpts = new TextNoteOptions
                    {
                        TypeId = txtType.Id,
                        HorizontalAlignment = HorizontalTextAlignment.Left
                    };
                    TextNote.Create(doc, targetView.Id, new XYZ(textX, yTop - RevitCompat.MmToFeet(250.0), 0), sp.Label, tnOpts);
                }
            }

            logs.Add("[OK] 已繪製「" + legendName + "」標準 3 類 2:1 圖例色塊與法條標示。");
        }

        private static void CreateRegulationFormulaViewStep(
            Document doc,
            FireAuditResult liveAudit,
            FireCompartmentRules rules,
            string style,
            List<string> logs)
        {
            const string viewName = "防火區劃法規與計算式檢討";
            View targetView = GetOrCreateLegendOrDraftingView(doc, viewName, true, out _, out _, logs);
            if (targetView == null) return;

            try { targetView.Scale = 100; } catch { }

            TextNoteType txtType = ResolvePreferredTextNoteType(doc, 2.5);
            if (txtType == null)
            {
                logs.Add("[WARN] 找不到可用 TextNoteType，無法於「" + viewName + "」寫入法規與計算式文字。");
                return;
            }

            List<string> blocks = FireAreaFormulaEngine.BuildRegulationAndFormulaViewBlocks(liveAudit, rules, style);
            double colStepFeet = RevitCompat.MmToFeet(19500.0);
            double paperWidthFeet = RevitCompat.MmToFeet(180.0);

            TextNoteOptions tnOpts = new TextNoteOptions
            {
                TypeId = txtType.Id,
                HorizontalAlignment = HorizontalTextAlignment.Left
            };

            for (int i = 0; i < blocks.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(blocks[i])) continue;
                XYZ pos = new XYZ(i * colStepFeet, 0, 0);
                TextNote.Create(doc, targetView.Id, pos, paperWidthFeet, blocks[i], tnOpts);
            }

            logs.Add("[CREATE] 已於「" + viewName + "」寫入 " + blocks.Count + " 欄法規檢討（§79/§79-1/§79-2/§79-3/§83/§85/§86/§242）與詳列計算式。");
        }

        private static void WriteAreaFormulaParameterStep(
            Document doc,
            AreaScheme fireScheme,
            FireAuditResult liveAudit,
            FireCompartmentRules rules,
            List<string> logs)
        {
            if (liveAudit == null || liveAudit.FormulaItems == null || liveAudit.FormulaItems.Count == 0)
            {
                logs.Add("[INFO] 目前尚無已封閉之防火區劃 Area，略過寫入「防火區劃計算式」參數。");
                return;
            }

            Dictionary<long, AreaFormulaItem> formulaById = new Dictionary<long, AreaFormulaItem>();
            foreach (AreaFormulaItem fi in liveAudit.FormulaItems)
            {
                if (fi.ElementId > 0) formulaById[fi.ElementId] = fi;
            }

            List<Area> placedAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .Where(a => a.AreaScheme != null && a.AreaScheme.Id == fireScheme.Id && a.Location != null && a.Area > 0.0)
                .ToList();

            int updated = 0;
            int unchanged = 0;
            int missingParam = 0;

            foreach (Area a in placedAreas)
            {
                if (!formulaById.TryGetValue(a.Id.GetIdVal(), out AreaFormulaItem fi)) continue;
                Parameter p = a.LookupParameter("防火區劃計算式");
                if (p == null)
                {
                    missingParam++;
                    continue;
                }
                if (p.IsReadOnly || p.StorageType != StorageType.String) continue;

                string nextVal = FireAreaFormulaEngine.BuildCompactAreaFormulaParameterText(fi, rules);
                string curVal = p.AsString() ?? "";
                if (string.Equals(curVal, nextVal, StringComparison.Ordinal))
                {
                    unchanged++;
                }
                else
                {
                    p.Set(nextVal);
                    updated++;
                }
            }

            if (missingParam > 0 && updated == 0 && unchanged == 0)
            {
                logs.Add("[WARN] " + missingParam + " 筆 Area 找不到共用參數「防火區劃計算式」，請先執行共用參數綁定。");
            }
            else
            {
                logs.Add("[OK] 已同步寫入 Area 共用參數「防火區劃計算式」：更新 " + updated + " 區、已最新 " + unchanged + " 區" +
                         (missingParam > 0 ? ("（另有 " + missingParam + " 區缺參數）") : "") + "。");
            }
        }

        private static void PlaceInAreaFormulaNotesStep(
            Document doc,
            AreaScheme fireScheme,
            FireAuditResult liveAudit,
            FireCompartmentRules rules,
            SetupExecutionOptions opts,
            List<string> logs)
        {
            if (liveAudit == null || liveAudit.FormulaItems == null || liveAudit.FormulaItems.Count == 0)
            {
                logs.Add("[INFO] 目前尚無已封閉之防火區劃 Area，略過各火區區塊內計算式標註。");
                return;
            }

            TextNoteType txtType = ResolvePreferredTextNoteType(doc, 2.0);
            if (txtType == null)
            {
                logs.Add("[WARN] 找不到可用 TextNoteType，無法於各火區內部寫入計算式文字。");
                return;
            }

            List<ViewPlan> fireViews = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id)
                .ToList();

            if (opts != null && opts.TargetViewId > 0)
            {
                fireViews = fireViews.Where(vp => vp.Id.GetIdVal() == opts.TargetViewId).ToList();
                if (fireViews.Count == 0)
                {
                    logs.Add("[WARN] 指定視圖 (ID=" + opts.TargetViewId + ") 非目前「防火區劃面積」平面視圖，未寫入單區計算式。");
                    return;
                }
            }

            List<Area> placedAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .Where(a => a.AreaScheme != null && a.AreaScheme.Id == fireScheme.Id && a.Location != null && a.Area > 0.0)
                .ToList();

            Dictionary<long, AreaFormulaItem> formulaById = new Dictionary<long, AreaFormulaItem>();
            foreach (AreaFormulaItem fi in liveAudit.FormulaItems)
            {
                if (fi.ElementId > 0) formulaById[fi.ElementId] = fi;
            }

            SpatialElementBoundaryOptions centerBoundaryOpts = new SpatialElementBoundaryOptions
            {
                SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Center
            };
            Dictionary<long, List<AreaBoundaryLoopSnapshot>> loopsCache = new Dictionary<long, List<AreaBoundaryLoopSnapshot>>();
            List<AreaBoundaryLoopSnapshot> GetLoopsForArea(Area a)
            {
                long aid = a.Id.GetIdVal();
                if (!loopsCache.TryGetValue(aid, out List<AreaBoundaryLoopSnapshot> cached))
                {
                    cached = FireCompartmentAuditEngine.ExtractAreaBoundaryLoops(a, centerBoundaryOpts);
                    loopsCache[aid] = cached;
                }
                return cached;
            }

            bool includeReg = opts == null || opts.IncludeRegulatoryInAreaNote;
            int createdCount = 0;
            int updatedCount = 0;
            int touchedViews = 0;

            foreach (ViewPlan vp in fireViews)
            {
                if (vp.GenLevel == null) continue;
                long lvlId = vp.GenLevel.Id.GetIdVal();
                List<Area> levelAreas = placedAreas.Where(a => a.LevelId.GetIdVal() == lvlId).ToList();
                if (levelAreas.Count == 0) continue;

                List<Area> viewAreas = levelAreas;
                if (vp.CropBoxActive && vp.CropBox != null)
                {
                    BoundingBoxXYZ cb = vp.CropBox;
                    List<Area> cropped = levelAreas.Where(a =>
                    {
                        LocationPoint lpArea = a.Location as LocationPoint;
                        if (lpArea == null) return false;
                        return lpArea.Point.X >= cb.Min.X && lpArea.Point.X <= cb.Max.X &&
                               lpArea.Point.Y >= cb.Min.Y && lpArea.Point.Y <= cb.Max.Y;
                    }).ToList();
                    if (cropped.Count > 0) viewAreas = cropped;
                }

                List<TextNote> viewNotes = new FilteredElementCollector(doc, vp.Id)
                    .OfClass(typeof(TextNote))
                    .Cast<TextNote>()
                    .ToList();
                List<AreaTag> viewTags = new FilteredElementCollector(doc, vp.Id)
                    .OfCategory(BuiltInCategory.OST_AreaTags)
                    .WhereElementIsNotElementType()
                    .OfType<AreaTag>()
                    .ToList();

                HashSet<long> claimedNoteIds = new HashSet<long>();
                bool viewTouched = false;
                int scale = Math.Max(100, vp.Scale);

                foreach (Area va in viewAreas)
                {
                    if (!formulaById.TryGetValue(va.Id.GetIdVal(), out AreaFormulaItem fi)) continue;
                    viewTouched = true;

                    LocationPoint lp = va.Location as LocationPoint;
                    BoundingBoxXYZ bb = lp == null ? (va.get_BoundingBox(vp) ?? va.get_BoundingBox(null)) : null;
                    XYZ fallbackPt = lp != null
                        ? lp.Point
                        : (bb != null ? new XYZ(0.5 * (bb.Min.X + bb.Max.X), 0.5 * (bb.Min.Y + bb.Max.Y), 0) : XYZ.Zero);
                    double fallbackXmm = RevitCompat.FeetToMm(fallbackPt.X);
                    double fallbackYmm = RevitCompat.FeetToMm(fallbackPt.Y);

                    List<AreaBoundaryLoopSnapshot> loops = GetLoopsForArea(va);
                    double[] anchorMm = FireAreaFormulaEngine.ComputeBestInteriorAnchorMm(loops, fallbackXmm, fallbackYmm);
                    double anchorXmm = anchorMm[0];
                    double anchorYmm = anchorMm[1];
                    double anchorXf = RevitCompat.MmToFeet(anchorXmm);
                    double anchorYf = RevitCompat.MmToFeet(anchorYmm);

                    string noteText = FireAreaFormulaEngine.BuildInAreaCenterAnnotationText(fi, rules, includeReg);

                    TextNote bestMatch = null;
                    double bestDistSq = double.MaxValue;
                    foreach (TextNote tn in viewNotes)
                    {
                        long tid = tn.Id.GetIdVal();
                        if (claimedNoteIds.Contains(tid)) continue;
                        string rawTxt = tn.Text ?? "";
                        if (rawTxt.TrimStart().StartsWith("【", StringComparison.Ordinal)) continue;
                        if (rawTxt.IndexOf('=') < 0) continue;
                        string[] tnLines = rawTxt.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        string firstLine = tnLines.Length > 0 ? tnLines[0].Trim() : "";
                        if (!string.Equals(firstLine, fi.Name, StringComparison.OrdinalIgnoreCase)) continue;

                        XYZ coord = tn.Coord ?? XYZ.Zero;
                        double dSq = Math.Pow(coord.X - anchorXf, 2) + Math.Pow(coord.Y - anchorYf, 2);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestMatch = tn;
                        }
                    }

                    if (bestMatch != null)
                    {
                        claimedNoteIds.Add(bestMatch.Id.GetIdVal());
                        if (!string.Equals(bestMatch.Text ?? "", noteText, StringComparison.Ordinal))
                        {
                            bestMatch.Text = noteText;
                        }
                        updatedCount++;
                        continue;
                    }

                    bool nearTag = false;
                    foreach (AreaTag tg in viewTags)
                    {
                        XYZ tp = tg.TagHeadPosition;
                        if (tp == null) continue;
                        double distMm = Math.Sqrt(Math.Pow(RevitCompat.FeetToMm(tp.X) - anchorXmm, 2) + Math.Pow(RevitCompat.FeetToMm(tp.Y) - anchorYmm, 2));
                        if (distMm < scale * 3.0)
                        {
                            nearTag = true;
                            break;
                        }
                    }

                    if (nearTag)
                    {
                        double shiftedYmm = anchorYmm - scale * 3.8;
                        if (loops == null || loops.Count == 0)
                        {
                            anchorYmm = shiftedYmm;
                        }
                        else
                        {
                            List<List<double[]>> ptsList = loops.Select(l => l.PointsMm ?? new List<double[]>()).ToList();
                            int outerIdx = FireAreaFormulaEngine.SelectOuterLoopIndex(ptsList);
                            bool inOuter = FireAreaFormulaEngine.IsPointInPolygon(anchorXmm, shiftedYmm, ptsList[outerIdx]);
                            bool inHole = false;
                            for (int li = 0; li < ptsList.Count; li++)
                            {
                                if (li == outerIdx) continue;
                                if (ptsList[li].Count >= 3 && FireAreaFormulaEngine.IsPointInPolygon(anchorXmm, shiftedYmm, ptsList[li]))
                                {
                                    inHole = true;
                                    break;
                                }
                            }
                            if (inOuter && !inHole)
                            {
                                anchorYmm = shiftedYmm;
                            }
                        }
                    }

                    XYZ pos = new XYZ(RevitCompat.MmToFeet(anchorXmm), RevitCompat.MmToFeet(anchorYmm), 0);
                    TextNoteOptions tnOpts = new TextNoteOptions
                    {
                        TypeId = txtType.Id,
                        HorizontalAlignment = HorizontalTextAlignment.Center
                    };
                    TextNote.Create(doc, vp.Id, pos, noteText, tnOpts);
                    createdCount++;
                }

                if (viewTouched) touchedViews++;
            }

            logs.Add("[OK] 各火區區塊內單區計算式已同步（涵蓋 " + touchedViews + " 張平面視圖）：新增 " + createdCount + " 處、原地更新 " + updatedCount + " 處。");
        }

        private static void WriteFloorFormulaTextNotesStep(
            Document doc,
            AreaScheme fireScheme,
            FireAuditResult liveAudit,
            FireCompartmentRules rules,
            string style,
            long targetViewId,
            List<string> logs)
        {
            if (liveAudit == null || liveAudit.FormulaItems == null || liveAudit.FormulaItems.Count == 0)
            {
                logs.Add("[INFO] 目前尚無已封閉之防火區劃 Area，略過各層平面計算式註解寫入。");
                return;
            }

            TextNoteType txtType = ResolvePreferredTextNoteType(doc, 2.5);
            if (txtType == null)
            {
                logs.Add("[WARN] 找不到可用 TextNoteType，無法於平面視圖寫入計算式文字。");
                return;
            }

            List<ViewPlan> fireViews = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id)
                .ToList();

            if (targetViewId > 0)
            {
                fireViews = fireViews.Where(vp => vp.Id.GetIdVal() == targetViewId).ToList();
            }

            List<Area> placedAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .Where(a => a.AreaScheme != null && a.AreaScheme.Id == fireScheme.Id && a.Location != null && a.Area > 0.0)
                .ToList();

            Dictionary<long, AreaFormulaItem> formulaById = new Dictionary<long, AreaFormulaItem>();
            foreach (AreaFormulaItem fi in liveAudit.FormulaItems)
            {
                if (fi.ElementId > 0) formulaById[fi.ElementId] = fi;
            }

            List<TextNote> allFireNotes = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNote))
                .Cast<TextNote>()
                .ToList();

            int createdCount = 0;
            int updatedCount = 0;

            foreach (ViewPlan vp in fireViews)
            {
                if (vp.GenLevel == null) continue;
                long lvlId = vp.GenLevel.Id.GetIdVal();
                List<Area> levelAreas = placedAreas.Where(a => a.LevelId.GetIdVal() == lvlId).ToList();
                if (levelAreas.Count == 0) continue;

                // Narrow down to active crop/scope box if applicable (handles multi-tower same-elevation floors)
                List<Area> viewAreas = levelAreas;
                if (vp.CropBoxActive && vp.CropBox != null)
                {
                    BoundingBoxXYZ cb = vp.CropBox;
                    List<Area> cropped = levelAreas.Where(a =>
                    {
                        LocationPoint lp = a.Location as LocationPoint;
                        if (lp == null) return false;
                        return lp.Point.X >= cb.Min.X && lp.Point.X <= cb.Max.X &&
                               lp.Point.Y >= cb.Min.Y && lp.Point.Y <= cb.Max.Y;
                    }).ToList();
                    if (cropped.Count > 0) viewAreas = cropped;
                }

                List<AreaFormulaItem> viewItems = new List<AreaFormulaItem>();
                foreach (Area va in viewAreas)
                {
                    if (formulaById.TryGetValue(va.Id.GetIdVal(), out AreaFormulaItem fi))
                    {
                        viewItems.Add(fi);
                    }
                }
                if (viewItems.Count == 0) continue;

                // Order items neatly
                viewItems = viewItems
                    .OrderBy(i => i.ClassCode == "A" ? 0 : (i.ClassCode == "C" ? 1 : (i.ClassCode == "B" ? 2 : 3)))
                    .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                string buildingLabel = viewItems.Select(i => i.Building).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b)) ?? "未分棟";
                string noteText = FireAreaFormulaEngine.BuildFloorTextNote(buildingLabel, vp.GenLevel.Name ?? "-", viewItems, rules, style);

                long vid = vp.Id.GetIdVal();
                TextNote existingNote = allFireNotes.FirstOrDefault(tn =>
                    tn.OwnerViewId.GetIdVal() == vid &&
                    (tn.Text ?? "").TrimStart().StartsWith("【", StringComparison.Ordinal) &&
                    (tn.Text ?? "").IndexOf("防火區劃檢討", StringComparison.OrdinalIgnoreCase) >= 0);

                if (existingNote != null)
                {
                    existingNote.Text = noteText;
                    updatedCount++;
                }
                else
                {
                    double minX = double.MaxValue;
                    double minY = double.MaxValue;
                    foreach (Area va in viewAreas)
                    {
                        BoundingBoxXYZ bb = va.get_BoundingBox(vp) ?? va.get_BoundingBox(null);
                        if (bb != null)
                        {
                            if (bb.Min.X < minX) minX = bb.Min.X;
                            if (bb.Min.Y < minY) minY = bb.Min.Y;
                        }
                    }
                    if (minX == double.MaxValue)
                    {
                        minX = 0.0;
                        minY = 0.0;
                    }
                    double offsetFeet = RevitCompat.MmToFeet(Math.Max(100, vp.Scale) * 8.0);
                    XYZ pos = new XYZ(minX, minY - offsetFeet, 0);

                    TextNoteOptions tnOpts = new TextNoteOptions
                    {
                        TypeId = txtType.Id,
                        HorizontalAlignment = HorizontalTextAlignment.Left
                    };
                    TextNote.Create(doc, vp.Id, pos, noteText, tnOpts);
                    createdCount++;
                }
            }

            logs.Add("[OK] 各層防火區劃面積計算式文字已同步：新增 " + createdCount + " 張、原地更新 " + updatedCount + " 張視圖。");
        }
    }
}
