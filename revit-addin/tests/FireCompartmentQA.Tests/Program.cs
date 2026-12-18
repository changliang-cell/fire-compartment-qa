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
                    new FireAreaSnapshot { ElementId = 109, Name = "5C_BAD", Level = "5F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 0, IsPlaced = false, ViewId = 16 },
                    new FireAreaSnapshot { ElementId = 110, Name = "1C9", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 250.0, IsPlaced = true, Comments = "商業廚房與餐廳座位區", ViewId = 10 },
                    new FireAreaSnapshot
                    {
                        ElementId = 111, Name = "2C9", Level = "2F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 80.50, IsPlaced = true, ViewId = 11,
                        BoundaryLoops = new List<AreaBoundaryLoopSnapshot>
                        {
                            new AreaBoundaryLoopSnapshot
                            {
                                PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 10000.0, 0.0 }, new[] { 10000.0, 8000.0 }, new[] { 0.0, 8000.0 } }
                            }
                        }
                    }
                },
                ReferenceFloorTotalsSqm = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                {
                    { "1F", 2470.0 },
                    { "2F", 2000.0 },
                    { "R1F", 300.0 }
                },
                TotalFireDoorCount = 12,
                FireDoorsMissingRating = new List<long> { 2001, 2002 },
                SmokeDoorsCheckedCount = 4,
                SmokeDoorsMissingMarking = new List<long> { 2101 },
                TextNotes = new List<FireTextNoteSnapshot>
                {
                    new FireTextNoteSnapshot { ElementId = 3001, Level = "1F", Text = "1F總面積 950.00 ㎡ < 1,500 ㎡ …OK! </script>", StatedAreaSqm = 950.0, ExpectedFloorAreaSqm = 2470.0, ViewId = 10 }
                },
                MissingPureLegendView = true,
                HasRegulationFormulaLegendView = false,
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
                "FC-04-KITCHEN", "FC-04-HIGH-FIRE-LOAD",
                "FC-06-MISSING-FLOOR", "FC-06-DRIFT",
                "FC-07-DOOR-RATING", "FC-07-SMOKE-DOOR",
                "FC-08-FORMULA-MISMATCH", "FC-08-TEXT-ELLIPSIS", "FC-08-TEXT-DRIFT", "FC-08-NO-LEGEND",
                "FC-08-NO-FORMULA", "FC-08-VIEW-TEMPLATE", "FC-08-BOUNDARY-VIS", "FC-08-COLORFILL",
                "FC-08-UNTAGGED", "FC-08-TAG-OVERLAP"
            })
            {
                Assert(strictCodes.Contains(code), "Expected rule code missing: " + code);
            }

            FireIssueItem hrIssue = strictRes.Issues.FirstOrDefault(i => i.Code == "FC-02-HIGHRISE");
            Assert(hrIssue != null && hrIssue.CodeArticle.Contains("§83") && !hrIssue.CodeArticle.Contains("§79 第 2 項"),
                "FC-02-HIGHRISE must cite §83 instead of §79 第 2 項.");

            FireAuditResult sprinklerRes = FireRuleEvaluator.Evaluate(snap, sprinklerRules, 10);
            HashSet<string> spCodes = new HashSet<string>(sprinklerRes.Issues.Select(i => i.Code));
            Assert(!spCodes.Contains("FC-02-OVER"), "Sprinkler 3000m² mode should not fail 1650m² area.");
            Assert(spCodes.Contains("FC-03-SUM-OVER"), "Shaft cumulative >= 1500m² must still trigger in sprinkler mode.");

            // 3b. FireAreaFormulaEngine geometric decomposition & §79 / §83 / §79-2 formula unit checks
            AreaFormulaItem rectItem = FireAreaFormulaEngine.BuildAreaFormulaItem(new FireAreaSnapshot
            {
                ElementId = 501, Name = "1C_RECT", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 85.68, IsPlaced = true,
                BoundaryLoops = new List<AreaBoundaryLoopSnapshot>
                {
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]>
                        {
                            new[] { 0.0, 0.0 }, new[] { 5000.0, 0.0 }, new[] { 10200.0, 0.0 },
                            new[] { 10200.0, 8400.0 }, new[] { 4000.0, 8400.0 }, new[] { 0.0, 8400.0 }
                        }
                    }
                }
            }, "C", 1, strictRules);
            Assert(rectItem.IsDecomposed && rectItem.WithinTolerance && rectItem.ShapeType == "矩形", "6-vertex collinear rectangle failed: " + rectItem.ShapeType);
            Assert(Math.Abs(rectItem.FormulaAreaSqm - 85.68) < 0.001, "Expected 85.68 for rectangle, got " + rectItem.FormulaAreaSqm);

            AreaFormulaItem triItem = FireAreaFormulaEngine.BuildAreaFormulaItem(new FireAreaSnapshot
            {
                ElementId = 502, Name = "1C_TRI", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 9.0, IsPlaced = true,
                BoundaryLoops = new List<AreaBoundaryLoopSnapshot>
                {
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 6000.0, 0.0 }, new[] { 0.0, 3000.0 } }
                    }
                }
            }, "C", 1, strictRules);
            Assert(triItem.IsDecomposed && triItem.WithinTolerance && triItem.GeometricFormula.Contains("÷2"), "Triangle formula failed: " + triItem.GeometricFormula);
            Assert(Math.Abs(triItem.FormulaAreaSqm - 9.0) < 0.001, "Expected 9.0 for triangle.");

            AreaFormulaItem trapItem = FireAreaFormulaEngine.BuildAreaFormulaItem(new FireAreaSnapshot
            {
                ElementId = 503, Name = "1C_TRAP", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 30.0, IsPlaced = true,
                BoundaryLoops = new List<AreaBoundaryLoopSnapshot>
                {
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 8000.0, 0.0 }, new[] { 6000.0, 5000.0 }, new[] { 2000.0, 5000.0 } }
                    }
                }
            }, "C", 1, strictRules);
            Assert(trapItem.IsDecomposed && trapItem.WithinTolerance && trapItem.ShapeType == "梯形", "Trapezoid decomposition failed: " + trapItem.ShapeType);
            Assert(Math.Abs(trapItem.FormulaAreaSqm - 30.0) < 0.001, "Expected 30.0 for trapezoid.");

            AreaFormulaItem lItem = FireAreaFormulaEngine.BuildAreaFormulaItem(new FireAreaSnapshot
            {
                ElementId = 504, Name = "1C_L", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 88.0, IsPlaced = true,
                BoundaryLoops = new List<AreaBoundaryLoopSnapshot>
                {
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]>
                        {
                            new[] { 0.0, 0.0 }, new[] { 10000.0, 0.0 }, new[] { 10000.0, 6000.0 },
                            new[] { 4000.0, 6000.0 }, new[] { 4000.0, 13000.0 }, new[] { 0.0, 13000.0 }
                        }
                    }
                }
            }, "C", 1, strictRules);
            Assert(lItem.IsDecomposed && lItem.WithinTolerance && lItem.ShapeType == "正交分解矩形", "Orthogonal L-shape failed: " + lItem.ShapeType);
            Assert(Math.Abs(lItem.FormulaAreaSqm - 88.0) < 0.001, "Expected 88.0 for L-shape, got " + lItem.FormulaAreaSqm);

            AreaFormulaItem innerCutoutItem = FireAreaFormulaEngine.BuildAreaFormulaItem(new FireAreaSnapshot
            {
                ElementId = 505, Name = "1C_HOLE", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 288.0, IsPlaced = true,
                BoundaryLoops = new List<AreaBoundaryLoopSnapshot>
                {
                    // Inner loop intentionally placed at index 0 to test SelectOuterLoopIndex
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]> { new[] { 2000.0, 2000.0 }, new[] { 6000.0, 2000.0 }, new[] { 6000.0, 5000.0 }, new[] { 2000.0, 5000.0 } }
                    },
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 20000.0, 0.0 }, new[] { 20000.0, 15000.0 }, new[] { 0.0, 15000.0 } }
                    }
                }
            }, "C", 1, strictRules);
            Assert(innerCutoutItem.IsDecomposed && innerCutoutItem.WithinTolerance && innerCutoutItem.ShapeType == "含內環扣除", "Inner loop cutout failed: " + innerCutoutItem.ShapeType);
            Assert(innerCutoutItem.GeometricFormula.Contains(" - ") && Math.Abs(innerCutoutItem.FormulaAreaSqm - 288.0) < 0.001, "Expected 288.0 cutout formula, got " + innerCutoutItem.GeometricFormula);

            AreaFormulaItem arcItem = FireAreaFormulaEngine.BuildAreaFormulaItem(new FireAreaSnapshot
            {
                ElementId = 506, Name = "1C_ARC", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 125.4, IsPlaced = true,
                BoundaryLoops = new List<AreaBoundaryLoopSnapshot>
                {
                    new AreaBoundaryLoopSnapshot { HasNonLinearEdge = true, PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 10000.0, 0.0 }, new[] { 10000.0, 12540.0 } } }
                }
            }, "C", 1, strictRules);
            Assert(!arcItem.IsDecomposed && arcItem.ShapeType == "含弧邊實測" && Math.Abs(arcItem.FormulaAreaSqm - 125.4) < 0.001, "Non-linear fallback failed.");

            AreaFormulaItem spItem = FireAreaFormulaEngine.BuildAreaFormulaItem(new FireAreaSnapshot
            {
                ElementId = 507, Name = "3C1", Level = "3F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 2400.0, IsPlaced = true
            }, "C", 3, sprinklerRules);
            Assert(spItem.SprinklerFormula.Contains("× (1 - 1/2)") && spItem.RegulatoryFormula.Contains("1,200.00") && spItem.RegulatoryFormula.Contains("......OK!"),
                "Sprinkler discount formula check failed: " + spItem.RegulatoryFormula);

            FireCompartmentRules h2Rules = new FireCompartmentRules
            {
                HighRiseRules = new HighRiseRulesConfig { Enabled = true, FloorThreshold = 11, OccupancyGroup = "H-2", FinishGrade = "general", LimitH2UnfinishedSqm = 200, LimitH2FlameRetardantSqm = 400, LimitNonCombustibleSqm = 500 }
            };
            Assert(Math.Abs(h2Rules.GetEffectiveHighRiseLimitSqm(out string h2Clause) - 200.0) < 0.01 && h2Clause.Contains("§83") && h2Clause.Contains("H-2"), "H-2 general limit check failed.");
            h2Rules.HighRiseRules.FinishGrade = "nonCombustibleAbove120cm";
            Assert(Math.Abs(h2Rules.GetEffectiveHighRiseLimitSqm(out _) - 400.0) < 0.01, "H-2 400m² limit check failed.");
            h2Rules.HighRiseRules.OccupancyGroup = "general";
            h2Rules.HighRiseRules.FinishGrade = "general";
            Assert(Math.Abs(h2Rules.GetEffectiveHighRiseLimitSqm(out _) - 100.0) < 0.01, "General 100m² §83 limit check failed.");

            FireAreaFormulaEngine.BuildShaftFormulas("B1", "昇降機間", new List<FireAreaSnapshot>
            {
                new FireAreaSnapshot { Name = "1B1", AreaSqm = 12.5 },
                new FireAreaSnapshot { Name = "2B1", AreaSqm = 12.5 }
            }, 25.0, 1500.0, 2, "m²", out string cShaft, out string dShaft);
            Assert(cShaft.Contains("1B1+2B1 = 25.00") && dShaft.Contains("1B1(12.50)+2B1(12.50) = 25.00") && dShaft.Contains("......OK!") && !dShaft.Contains('\u2026'),
                "Shaft formula check failed: " + dShaft);

            List<AreaFormulaItem> floorNotesSample = new List<AreaFormulaItem> { rectItem, spItem };
            string detailedNote = FireAreaFormulaEngine.BuildFloorTextNote("主棟", "1F", floorNotesSample, strictRules, "permit_detailed");
            string compactNote = FireAreaFormulaEngine.BuildFloorTextNote("主棟", "1F", floorNotesSample, strictRules, "a008_compact");
            Assert(detailedNote.Contains('\r') && !detailedNote.Contains('\u2026') && detailedNote.Contains("......OK!"), "Detailed TextNote format failed.");
            Assert(compactNote.Contains('\r') && !compactNote.Contains('\u2026') && compactNote.Contains("A("), "Compact TextNote format failed.");

            List<string> regBlocks = FireAreaFormulaEngine.BuildRegulationAndFormulaViewBlocks(strictRes, strictRules, "permit_detailed");
            Assert(regBlocks.Count >= 3 && regBlocks[0].Contains("第83條") && regBlocks.All(b => !b.Contains('\u2026')), "Regulation/formula blocks check failed.");

            // 3c. In-area formula annotation, parameter formatting, interior anchor & FC-08-NO-FORMULA clearance
            string compactRectParam = FireAreaFormulaEngine.BuildCompactAreaFormulaParameterText(rectItem, strictRules);
            Assert(compactRectParam == "10.20×8.40 = 85.68 m²", "Unexpected compact rect param text: " + compactRectParam);
            string compactArcParam = FireAreaFormulaEngine.BuildCompactAreaFormulaParameterText(arcItem, strictRules);
            Assert(compactArcParam == "實測 = 125.40 m²", "Unexpected compact fallback param text: " + compactArcParam);

            string inAreaRectWithReg = FireAreaFormulaEngine.BuildInAreaCenterAnnotationText(rectItem, strictRules, true);
            Assert(inAreaRectWithReg.Contains("1C_RECT") && inAreaRectWithReg.Contains("10.20×8.40 = 85.68 m²") &&
                   inAreaRectWithReg.Contains("<= 1,500 m² OK!") && inAreaRectWithReg.Contains('\r') && !inAreaRectWithReg.Contains('\u2026'),
                "In-area rect note with reg failed: " + inAreaRectWithReg);

            string inAreaSpWithReg = FireAreaFormulaEngine.BuildInAreaCenterAnnotationText(spItem, sprinklerRules, true);
            string inAreaSpNoReg = FireAreaFormulaEngine.BuildInAreaCenterAnnotationText(spItem, sprinklerRules, false);
            Assert(inAreaSpWithReg.Contains("×(1-1/2)=1200.00 <= 1,500 OK!"), "In-area sprinkler reg line failed: " + inAreaSpWithReg);
            Assert(!inAreaSpNoReg.Contains("×(1-1/2)") && inAreaSpNoReg.Contains("實測 = 2400.00 m²"), "In-area without reg line failed: " + inAreaSpNoReg);

            AreaFormulaItem longMultiTerm = new AreaFormulaItem
            {
                Name = "1C_LONG",
                ClassCode = "C",
                IsDecomposed = true,
                GeometricFormula = "25.50×18.40 + 6.00×4.20 + 5.10×3.20 - 3.00×2.00 = 504.72",
                ModelAreaSqm = 504.72,
                FormulaAreaSqm = 504.72
            };
            string wrappedNote = FireAreaFormulaEngine.BuildInAreaCenterAnnotationText(longMultiTerm, strictRules, false);
            string[] wrappedLines = wrappedNote.Split('\r');
            Assert(wrappedLines.Length >= 3 && wrappedLines[0] == "1C_LONG" && wrappedLines.Skip(1).All(ln => !ln.Contains('\u2026')),
                "Long formula wrapping failed: " + wrappedNote);

            double[] rectCenter = FireAreaFormulaEngine.ComputeBestInteriorAnchorMm(
                new List<AreaBoundaryLoopSnapshot>
                {
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 10200.0, 0.0 }, new[] { 10200.0, 8400.0 }, new[] { 0.0, 8400.0 } }
                    }
                }, 100.0, 100.0);
            Assert(Math.Abs(rectCenter[0] - 5100.0) < 1.0 && Math.Abs(rectCenter[1] - 4200.0) < 1.0,
                "Rectangle interior anchor expected (5100,4200), got (" + rectCenter[0] + "," + rectCenter[1] + ")");

            double[] courtyardFallback = FireAreaFormulaEngine.ComputeBestInteriorAnchorMm(
                new List<AreaBoundaryLoopSnapshot>
                {
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 20000.0, 0.0 }, new[] { 20000.0, 15000.0 }, new[] { 0.0, 15000.0 } }
                    },
                    new AreaBoundaryLoopSnapshot
                    {
                        PointsMm = new List<double[]> { new[] { 6000.0, 4000.0 }, new[] { 14000.0, 4000.0 }, new[] { 14000.0, 11000.0 }, new[] { 6000.0, 11000.0 } }
                    }
                }, 2500.0, 2500.0);
            Assert(Math.Abs(courtyardFallback[0] - 2500.0) < 1.0 && Math.Abs(courtyardFallback[1] - 2500.0) < 1.0,
                "Courtyard hole anchor should fall back to LocationPoint (2500,2500).");

            FireModelSnapshot inAreaFormulaSnap = new FireModelSnapshot
            {
                DocumentTitle = "InAreaFormulaTest",
                FireSchemeFound = true,
                FireSchemeName = "防火區劃面積",
                Areas = new List<FireAreaSnapshot>
                {
                    new FireAreaSnapshot { ElementId = 601, Name = "1C_RECT", Level = "1F", Building = "主棟", CompartmentType = "一小時防火時效", AreaSqm = 85.68, IsPlaced = true, ViewId = 10 }
                },
                TextNotes = new List<FireTextNoteSnapshot>
                {
                    new FireTextNoteSnapshot { ElementId = 7001, Level = "1F", Text = inAreaRectWithReg, ViewId = 10 }
                },
                HasRegulationFormulaLegendView = false
            };
            FireAuditResult inAreaEval = FireRuleEvaluator.Evaluate(inAreaFormulaSnap, strictRules, 1);
            Assert(!inAreaEval.Issues.Any(i => i.Code == "FC-08-NO-FORMULA"),
                "In-area formula TextNote with × and = must satisfy FC-08-NO-FORMULA.");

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
                Assert(html.Contains("建照面積計算式清冊"), "Offline HTML must include 建照面積計算式清冊 tab.");

                using (ZipArchive zip = ZipFile.OpenRead(xlsxPath))
                {
                    Assert(zip.Entries.Count == 12, "Expected 12 entries in 6-sheet .xlsx, got " + zip.Entries.Count);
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
