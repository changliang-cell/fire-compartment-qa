using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using FireCompartmentQA.Engine;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.Tests
{
    internal static class Program
    {
        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("ASSERTION FAILED: " + message);
        }

        private static string FindRepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8; i++)
            {
                if (Directory.Exists(Path.Combine(dir, "skills")) && Directory.Exists(Path.Combine(dir, "revit-addin")))
                {
                    return dir;
                }
                dir = Directory.GetParent(dir)?.FullName ?? "";
                if (string.IsNullOrEmpty(dir)) break;
            }
            throw new DirectoryNotFoundException("Cannot locate fire-compartment-qa repository root.");
        }

        private static int Main()
        {
            string root = FindRepoRoot();
            string distRulesDir = Path.Combine(root, "revit-addin", "dist", "rules");
            string skillRulesDir = Path.Combine(root, "skills", "fire-compartment-audit", "rules");

            // 1. Deserialize all presets
            string rulesDirToLoad = Directory.Exists(distRulesDir) && Directory.GetFiles(distRulesDir, "*.json").Length > 0
                ? distRulesDir
                : skillRulesDir;
            string[] jsonFiles = Directory.GetFiles(rulesDirToLoad, "*.json").OrderBy(f => f).ToArray();
            Assert(jsonFiles.Length >= 3, "Expected at least 3 Fire Compartmentation rule JSON files.");

            FireCompartmentRules strictRules = null;
            FireCompartmentRules sprinklerRules = null;
            foreach (string file in jsonFiles)
            {
                FireCompartmentRules r = FireCompartmentRules.LoadFromFile(file);
                Assert(!string.IsNullOrWhiteSpace(r.ProfileName), "ProfileName missing in " + file);
                if (file.IndexOf("strict-1500", StringComparison.OrdinalIgnoreCase) >= 0) strictRules = r;
                if (file.IndexOf("sprinkler-3000", StringComparison.OrdinalIgnoreCase) >= 0) sprinklerRules = r;
            }
            Assert(strictRules != null && Math.Abs(strictRules.GetEffectiveGeneralLimitSqm() - 1500.0) < 0.01, "Strict preset effective limit must be 1500.");
            Assert(sprinklerRules != null && Math.Abs(sprinklerRules.GetEffectiveGeneralLimitSqm() - 3000.0) < 0.01, "Sprinkler preset effective limit must be 3000.");

            // 2. Floor number parser checks
            Assert(FireRuleEvaluator.ParseFloorNumber("1F") == 1, "1F parse failed");
            Assert(FireRuleEvaluator.ParseFloorNumber("11F") == 11, "11F parse failed");
            Assert(FireRuleEvaluator.ParseFloorNumber("12FL") == 12, "12FL parse failed");
            Assert(FireRuleEvaluator.ParseFloorNumber("B2F") == -2, "B2F parse failed");
            Assert(FireRuleEvaluator.ParseFloorNumber("地下3層") == -3, "地下3層 parse failed");
            Assert(FireRuleEvaluator.ParseFloorNumber("地上15層") == 15, "地上15層 parse failed");
            Assert(FireRuleEvaluator.ParseFloorNumber("R1F") == null, "R1F must be null (roof)");
            Assert(FireRuleEvaluator.ParseFloorNumber("RF") == null, "RF must be null (roof)");

            // 3. Synthetic multi-building snapshot evaluation
            FireModelSnapshot snap = new FireModelSnapshot
            {
                DocumentTitle = "TestFireModel",
                FireSchemeFound = true,
                FireSchemeName = "防火區劃面積",
                ReferenceSchemeFound = true,
                ReferenceSchemeName = "建築樓地板面積",
                Areas = new List<FireAreaSnapshot>
                {
                    new FireAreaSnapshot { ElementId = 101, Name = "1C1", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 1650.0, IsPlaced = true, Comments = "大廳與走廊", ViewId = 10 },
                    new FireAreaSnapshot { ElementId = 102, Name = "2C1", Level = "2F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 1360.0, IsPlaced = true, Comments = "含高壓變電站之辦公區", ViewId = 11 },
                    new FireAreaSnapshot { ElementId = 103, Name = "11C1", Level = "11F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 580.0, IsPlaced = true, Comments = "高層辦公室", ViewId = 12 },
                    new FireAreaSnapshot { ElementId = 104, Name = "B2A", Level = "B2F", Building = "地下室", CompartmentType = "停車空間／大空間自成區劃", AreaSqm = 3800.0, IsPlaced = true, Comments = "停車場", ViewId = 13 },
                    new FireAreaSnapshot { ElementId = 105, Name = "1B1", Level = "1F", Building = "主棟", CompartmentType = "垂直豎道區劃", ShaftGroup = "B1", AreaSqm = 820.0, IsPlaced = true, ViewId = 10 },
                    new FireAreaSnapshot { ElementId = 106, Name = "2B1", Level = "2F", Building = "主棟", CompartmentType = "垂直豎道區劃", ShaftGroup = "B1", AreaSqm = 790.0, IsPlaced = true, ViewId = 11 },
                    new FireAreaSnapshot { ElementId = 107, Name = "3B9", Level = "3F", Building = "主棟", CompartmentType = "垂直豎道區劃", ShaftGroup = "B9", AreaSqm = 32.0, IsPlaced = true, ViewId = 14 },
                    new FireAreaSnapshot { ElementId = 108, Name = "4C1", Level = "4F", Building = "主棟", CompartmentType = "垂直束道區劃", AreaSqm = 18.0, IsPlaced = true, ViewId = 15 },
                    new FireAreaSnapshot { ElementId = 109, Name = "5C_BAD", Level = "5F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 0, IsPlaced = false, ViewId = 16 }
                },
                ReferenceFloorTotalsSqm = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                {
                    { "1F", 2470.0 },
                    { "2F", 2000.0 },
                    { "R1F", 300.0 }
                },
                TotalFireDoorCount = 12,
                FireDoorsMissingRating = new List<long> { 2001, 2002 },
                TextNotes = new List<FireTextNoteSnapshot>
                {
                    new FireTextNoteSnapshot { ElementId = 3001, Level = "1F", Text = "1F總面積 950.00 ㎡ < 1,500 ㎡ …OK! </script>", StatedAreaSqm = 950.0, ExpectedFloorAreaSqm = 2470.0, ViewId = 10 }
                },
                MissingPureLegendView = true,
                AreaPlanViews = new List<FireAreaPlanViewSnapshot>
                {
                    new FireAreaPlanViewSnapshot { ViewId = 10, ViewName = "1F 防火區劃平面圖", Level = "1F", HasViewTemplate = false, IsPlacedOnSheet = true, AreaBoundaryLinesVisible = true, HasColorFillScheme = false, UntaggedAreaCount = 1, OverlappingTagCount = 1 }
                }
            };

            FireAuditResult strictRes = FireRuleEvaluator.Evaluate(snap, strictRules, 15);
            HashSet<string> strictCodes = new HashSet<string>(strictRes.Issues.Select(i => i.Code));
            foreach (string code in new[]
            {
                "FC-01-TYPO", "FC-01-UNPLACED",
                "FC-02-OVER", "FC-02-WARN", "FC-02-HIGHRISE",
                "FC-03-SUM-OVER", "FC-03-ISOLATED",
                "FC-04-HIGH-FIRE-LOAD",
                "FC-06-MISSING-FLOOR", "FC-06-DRIFT",
                "FC-07-DOOR-RATING",
                "FC-08-TEXT-ELLIPSIS", "FC-08-TEXT-DRIFT", "FC-08-NO-LEGEND",
                "FC-08-VIEW-TEMPLATE", "FC-08-BOUNDARY-VIS", "FC-08-COLORFILL",
                "FC-08-UNTAGGED", "FC-08-TAG-OVERLAP"
            })
            {
                Assert(strictCodes.Contains(code), "Expected rule code missing: " + code);
            }

            FireAuditResult sprinklerRes = FireRuleEvaluator.Evaluate(snap, sprinklerRules, 10);
            HashSet<string> spCodes = new HashSet<string>(sprinklerRes.Issues.Select(i => i.Code));
            Assert(!spCodes.Contains("FC-02-OVER"), "Sprinkler 3000m² mode should not fail 1650m² area.");
            Assert(spCodes.Contains("FC-03-SUM-OVER"), "Shaft cumulative >= 1500m² must still trigger in sprinkler mode.");

            // 4. HTML & XLSX export checks
            string tmpDir = Path.Combine(Path.GetTempPath(), "fire_qa_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string htmlPath = Path.Combine(tmpDir, "test.html");
                string xlsxPath = Path.Combine(tmpDir, "test.xlsx");
                FireHtmlExporter.Export(strictRes, htmlPath);
                FireXlsxExporter.Export(strictRes, xlsxPath);

                string html = File.ReadAllText(htmlPath);
                Assert(!html.Contains("http://") && !html.Contains("https://"), "Offline HTML must not contain http:// or https://");
                Assert(!html.Contains("</script></script>") && html.Contains("<\\/script>"), "Embedded script close tags must be escaped.");

                using (ZipArchive zip = ZipFile.OpenRead(xlsxPath))
                {
                    Assert(zip.Entries.Count == 11, "Expected 11 entries in 5-sheet .xlsx, got " + zip.Entries.Count);
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                            entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                        {
                            using (Stream s = entry.Open())
                            {
                                XmlDocument doc = new XmlDocument();
                                doc.Load(s);
                            }
                        }
                    }
                }
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); }
                catch { }
            }

            Console.WriteLine("ALL_FIRE_COMPARTMENT_TESTS_PASSED");
            return 0;
        }
    }
}
