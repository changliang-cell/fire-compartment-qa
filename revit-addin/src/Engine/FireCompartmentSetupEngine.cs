using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.Engine
{
    public static class FireCompartmentSetupEngine
    {
        private static readonly Guid GuidType = new Guid("f1a2c3d4-1001-4a11-8b22-000000000001");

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
                if (rules.AreaSchemeNamePatterns != null && rules.AreaSchemeNamePatterns.Any(p =>
                {
                    try
                    {
                        var rx = FireCompartmentRules.ToRegex(p);
                        return rx != null && rx.IsMatch(sc.Name ?? "");
                    }
                    catch
                    {
                        return (sc.Name ?? "").IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }))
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

            SetupPreflightState state = new SetupPreflightState
            {
                DocumentTitle = doc.Title ?? "RevitProject",
                FireSchemeExists = fireScheme != null,
                FireSchemeId = fireScheme != null ? fireScheme.Id.GetIdVal() : -1,
                FireSchemeName = fireScheme != null ? fireScheme.Name : "",
                TypeParamBound = IsParamBoundToCategory(doc, "防火區劃類型", areasCat, out _, out _),
                BuildingParamBound = IsParamBoundToCategory(doc, "防火區劃棟別", areasCat, out _, out _),
                ShaftParamBound = IsParamBoundToCategory(doc, "豎道群組編號", areasCat, out _, out _),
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

                state.FireAreaPlanViewCount = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewPlan))
                    .Cast<ViewPlan>()
                    .Count(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == fireScheme.Id);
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
            if (rules == null) rules = new FireCompartmentRules();
            if (opts == null) opts = new SetupExecutionOptions();

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            if (areasCat == null)
            {
                res.ErrorMessage = "無法取得模型之 Areas (OST_Areas) 類別。";
                return res;
            }

            AreaScheme fireScheme = FindFireScheme(doc, rules, opts.TargetAreaSchemeId);

            using (Transaction tx = new Transaction(doc, "防火區劃標準底盤建置"))
            {
                try
                {
                    tx.Start();

                    if (opts.BindSharedParameters)
                    {
                        BindSharedParametersStep(doc, areasCat, opts.SharedParamsFilePath, res.Logs);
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

                    if (opts.ConfigureColorFill)
                    {
                        if (fireScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚未建立「防火區劃面積」Area Scheme，無法設定 3 類標準配色方案。");
                        }
                        else
                        {
                            ConfigureColorFillStep(doc, areasCat, fireScheme, rules, opts.ApplyColorFillToExistingViews, res.Logs);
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
                    logs.Add("[INFO] 3 項標準共用參數皆已就緒。");
                }
            }
            finally
            {
                app.SharedParametersFilename = originalFile ?? "";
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
            TryAddField("name", false, "名稱", "Name");
            TryAddField("area", true, "面積", "Area");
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

        private static FillPatternElement EnsureDraftingPattern(Document doc, string preferredName, string kind, List<string> logs)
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

            if (kind == "SOLID")
            {
                FillPatternElement solid = draftingPatterns.FirstOrDefault(fpe => fpe.GetFillPattern().IsSolidFill);
                if (solid != null) return solid;
                FillPattern solidFp = new FillPattern("單色填滿", FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
                FillGrid fg = new FillGrid();
                solidFp.SetFillGrids(new List<FillGrid> { fg });
                return FillPatternElement.Create(doc, solidFp);
            }

            if (kind == "CROSS3")
            {
                FillPatternElement existing = draftingPatterns.FirstOrDefault(fpe =>
                    string.Equals(fpe.Name, preferredName, StringComparison.OrdinalIgnoreCase) ||
                    fpe.Name.IndexOf("對角交叉填充線 3mm", StringComparison.OrdinalIgnoreCase) >= 0);
                if (existing != null) return existing;

                double step = RevitCompat.MmToFeet(3.0);
                FillPattern fp = new FillPattern(preferredName, FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
                FillGrid g1 = new FillGrid(Math.PI / 4.0, step);
                FillGrid g2 = new FillGrid(-Math.PI / 4.0, step);
                fp.SetFillGrids(new List<FillGrid> { g1, g2 });
                FillPatternElement created = FillPatternElement.Create(doc, fp);
                logs.Add("[CREATE] 已建立製圖填滿樣式「" + created.Name + "」。");
                return created;
            }

            // STEEL
            FillPatternElement steel = draftingPatterns.FirstOrDefault(fpe =>
                string.Equals(fpe.Name, preferredName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fpe.Name, "Steel", StringComparison.OrdinalIgnoreCase) ||
                fpe.Name.IndexOf("鋼", StringComparison.OrdinalIgnoreCase) >= 0);
            if (steel != null) return steel;

            double mainStep = RevitCompat.MmToFeet(3.0);
            FillPattern steelFp = new FillPattern(preferredName, FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
            FillGrid s1 = new FillGrid(Math.PI / 4.0, mainStep);
            FillGrid s2 = new FillGrid(Math.PI / 4.0, mainStep) { Origin = new UV(RevitCompat.MmToFeet(0.6), 0.0) };
            steelFp.SetFillGrids(new List<FillGrid> { s1, s2 });
            FillPatternElement createdSteel = FillPatternElement.Create(doc, steelFp);
            logs.Add("[CREATE] 已建立製圖填滿樣式「" + createdSteel.Name + "」。");
            return createdSteel;
        }

        private static void ConfigureColorFillStep(
            Document doc, Category areasCat, AreaScheme fireScheme, FireCompartmentRules rules,
            bool applyToViews, List<string> logs)
        {
            FillPatternElement steelPat = EnsureDraftingPattern(doc, "鋼", "STEEL", logs);
            FillPatternElement cross3Pat = EnsureDraftingPattern(doc, "對角交叉填充線 3mm", "CROSS3", logs);
            FillPatternElement solidPat = EnsureDraftingPattern(doc, "<單色填滿>", "SOLID", logs);

            List<ColorFillScheme> schemeCandidates = new FilteredElementCollector(doc)
                .OfClass(typeof(ColorFillScheme))
                .Cast<ColorFillScheme>()
                .Where(cf => cf.AreaSchemeId == fireScheme.Id)
                .ToList();

            if (schemeCandidates.Count == 0)
            {
                logs.Add("[WARN] 找不到可複製之基底面積配色方案，請先建立至少一張「防火區劃面積」平面視圖後再試。");
                return;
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

            if (targetScheme == null) return;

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
                return;
            }

            if (targetScheme.ParameterDefinition != typeParamId)
            {
                targetScheme.ParameterDefinition = typeParamId;
                logs.Add("[UPDATE] 已將配色方案分色參數設定為「防火區劃類型」。");
            }

            var specs = new[]
            {
                new { Name = "一小時防火時效", R = (byte)150, G = (byte)150, B = (byte)150, PatId = steelPat.Id },
                new { Name = "停車空間／大空間自成區劃", R = (byte)180, G = (byte)180, B = (byte)180, PatId = cross3Pat.Id },
                new { Name = "垂直豎道區劃", R = (byte)160, G = (byte)160, B = (byte)160, PatId = solidPat.Id }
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
                    existingEntry.Color = new Color(sp.R, sp.G, sp.B);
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
                    entry.Color = new Color(sp.R, sp.G, sp.B);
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
                        // View template may lock Color Scheme; skip gracefully
                    }
                }
                logs.Add("[OK] 已將「" + stdTitle + "」套用至 " + applied + " / " + firePlans.Count + " 張防火區劃平面視圖。");
            }
        }
    }
}
