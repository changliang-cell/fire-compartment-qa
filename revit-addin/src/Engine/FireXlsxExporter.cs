using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.Engine
{
    public static class FireXlsxExporter
    {
        private class SheetSpec
        {
            public string Name { get; set; } = "";
            public string SafeName { get; set; } = "";
            public List<ColumnSpec> Columns { get; set; } = new List<ColumnSpec>();
            public List<object[]> Rows { get; set; } = new List<object[]>();
            public int? RowSeverityColIndex { get; set; }
        }

        private class ColumnSpec
        {
            public string Header { get; set; }
            public int Width { get; set; }

            public ColumnSpec(string header, int width)
            {
                Header = header;
                Width = width;
            }
        }

        public static string SanitizeXmlText(object val)
        {
            if (val == null) return string.Empty;
            string s = Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\r') continue;
                if (ch < 0x20 && ch != '\n' && ch != '\t') continue;
                if (ch == '&') sb.Append("&amp;");
                else if (ch == '<') sb.Append("&lt;");
                else if (ch == '>') sb.Append("&gt;");
                else if (ch == '"') sb.Append("&quot;");
                else if (ch == '\'') sb.Append("&apos;");
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        private static string SanitizeSheetName(string name, HashSet<string> usedNames)
        {
            string raw = string.IsNullOrWhiteSpace(name) ? "Sheet" : name;
            StringBuilder sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                if (ch < 0x20 || ch == ':' || ch == '\\' || ch == '/' || ch == '?' || ch == '*' || ch == '[' || ch == ']')
                    sb.Append('_');
                else
                    sb.Append(ch);
            }
            string clean = sb.ToString().Trim();
            if (clean.Length == 0) clean = "Sheet";
            if (clean.Length > 31) clean = clean.Substring(0, 31);

            string candidate = clean;
            int idx = 1;
            while (usedNames.Contains(candidate))
            {
                string suffix = "_" + idx++;
                int maxPrefix = Math.Max(1, 31 - suffix.Length);
                candidate = (clean.Length > maxPrefix ? clean.Substring(0, maxPrefix) : clean) + suffix;
            }
            usedNames.Add(candidate);
            return candidate;
        }

        private static string ColLetter(int colIndexZeroBased)
        {
            int n = colIndexZeroBased + 1;
            string s = "";
            while (n > 0)
            {
                int rem = (n - 1) % 26;
                s = (char)('A' + rem) + s;
                n = (n - 1) / 26;
            }
            return s;
        }

        private static int ResolveSeverityStyle(object val)
        {
            if (val == null) return 0;
            string s = Convert.ToString(val, CultureInfo.InvariantCulture)?.Trim().ToUpperInvariant() ?? "";
            if (s == "BLOCKER" || s == "FAIL") return 2;
            if (s == "WARNING" || s == "WARN") return 3;
            if (s == "INFO") return 4;
            if (s == "PASS" || s == "OK") return 5;
            return 0;
        }

        private static bool TryGetNumeric(object val, out double num)
        {
            if (val is int i) { num = i; return true; }
            if (val is long l) { num = l; return true; }
            if (val is double d && !double.IsNaN(d) && !double.IsInfinity(d)) { num = d; return true; }
            if (val is float f && !float.IsNaN(f) && !float.IsInfinity(f)) { num = f; return true; }
            if (val is decimal dec) { num = (double)dec; return true; }
            num = 0;
            return false;
        }

        public static void Export(FireAuditResult result, string filePath)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));

            List<SheetSpec> sheets = BuildWorkbookSheets(result);
            WriteWorkbook(filePath, sheets);
        }

        private static List<SheetSpec> BuildWorkbookSheets(FireAuditResult result)
        {
            FireAuditMeta meta = result.Meta ?? new FireAuditMeta();
            FireAuditSummary summary = result.Summary ?? new FireAuditSummary();

            SheetSpec sheet0 = new SheetSpec
            {
                Name = "總覽摘要",
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("檢核指標", 28),
                    new ColumnSpec("數值 / 狀態", 32),
                    new ColumnSpec("說明", 52)
                },
                Rows = new List<object[]>
                {
                    new object[] { "專案名稱", meta.DocumentTitle, "目前開啟之 Revit 模型" },
                    new object[] { "法規規則檔", meta.ProfileName, "台灣《建築技術規則》§79 / §79-1 / §79-2 / §79-3 / §83 / §86" },
                    new object[] { "火區面積方案", meta.FireSchemeName, "標準 Area Scheme" },
                    new object[] { "執照參考面積方案", string.IsNullOrEmpty(meta.ReferenceSchemeName) ? "未指定" : meta.ReferenceSchemeName, "跨方案對帳基準" },
                    new object[] { "產出時間", meta.GeneratedAt, "耗時 " + meta.ElapsedMs + " ms（純唯讀、零模型修改）" },
                    new object[] { "有效火區總數", summary.TotalAreaCount, "有效封閉之 Areas" },
                    new object[] { "火區總面積 (m²)", summary.TotalFireAreaSqm, "A + B + C 三類面積合計" },
                    new object[] { "C 類最大單區 (m²)", summary.CMaxAreaSqm, "有效上限 " + summary.EffectiveCLimitSqm + " m²" },
                    new object[] { "B 類豎道最大累計 (m²)", summary.BMaxCumulativeSqm, "法規上限 < " + summary.VerticalShaftLimitSqm + " m²" },
                    new object[] { "BLOCKER (禁止出圖)", summary.BlockerCount, "須全數清零始得發圖" },
                    new object[] { "WARNING (須複核)", summary.WarningCount, "須設計工程師複核簽認" },
                    new object[] { "INFO (建議優化)", summary.InfoCount, "命名與製圖整潔建議" },
                    new object[] { "防火門窗盤點數", summary.FireDoorCheckedCount, "§76 / §79-2 / §242 Fire Rating 與遮煙檢核" },
                    new object[] { "幾何算式可拆解筆數", summary.FormulaDecomposedCount + " / " + summary.FormulaTotalCount, "矩形／三角形／梯形／正交分解／內環扣除" },
                    new object[] { "計算式對帳異常數", summary.FormulaMismatchCount, "算式面積與實測面積誤差超限筆數" }
                }
            };

            List<object[]> issueRows = new List<object[]>();
            foreach (FireIssueItem i in result.Issues)
            {
                issueRows.Add(new object[]
                {
                    i.Code, i.Group, i.Severity, i.CodeArticle, i.Building, i.Level,
                    i.TargetName, i.ElementIdText, i.MeasuredValue, i.LimitValue,
                    i.Message, i.Suggestion, "", "待處理", ""
                });
            }

            SheetSpec sheet1 = new SheetSpec
            {
                Name = "待修正簽核清單",
                RowSeverityColIndex = 2,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("規則碼", 18),
                    new ColumnSpec("群組", 10),
                    new ColumnSpec("等級", 12),
                    new ColumnSpec("法規依據", 24),
                    new ColumnSpec("棟別", 14),
                    new ColumnSpec("樓層", 12),
                    new ColumnSpec("目標對象", 20),
                    new ColumnSpec("ElementId", 18),
                    new ColumnSpec("實測值", 18),
                    new ColumnSpec("基準值", 20),
                    new ColumnSpec("問題說明", 46),
                    new ColumnSpec("建議處置", 42),
                    new ColumnSpec("責任人", 14),
                    new ColumnSpec("修正狀態", 14),
                    new ColumnSpec("覆核確認", 14)
                },
                Rows = issueRows
            };

            List<object[]> floorRows = new List<object[]>();
            foreach (FloorSummaryRow f in result.FloorSummaries)
            {
                floorRows.Add(new object[]
                {
                    f.Building, f.Level, f.CCount, f.CAreaSqm, f.CMaxAreaSqm,
                    f.ACount, f.AAreaSqm, f.BCount, f.BAreaSqm, f.TotalAreaSqm, f.Status, f.CalculationFormula
                });
            }

            SheetSpec sheet2 = new SheetSpec
            {
                Name = "分棟分層面積總表",
                RowSeverityColIndex = 10,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("棟別", 16),
                    new ColumnSpec("樓層", 12),
                    new ColumnSpec("C類區數", 10),
                    new ColumnSpec("C類面積(m²)", 14),
                    new ColumnSpec("C類最大(m²)", 14),
                    new ColumnSpec("A類區數", 10),
                    new ColumnSpec("A類面積(m²)", 14),
                    new ColumnSpec("B類區數", 10),
                    new ColumnSpec("B類面積(m²)", 14),
                    new ColumnSpec("合計面積(m²)", 14),
                    new ColumnSpec("狀態", 12),
                    new ColumnSpec("本層面積計算式", 48)
                },
                Rows = floorRows
            };

            List<object[]> shaftRows = new List<object[]>();
            foreach (ShaftSummaryRow s in result.ShaftSummaries)
            {
                shaftRows.Add(new object[]
                {
                    s.Building, s.ShaftGroup, s.LevelCount, s.LevelsText,
                    s.CumulativeAreaSqm, s.LimitSqm, s.UtilizationPct,
                    s.IsIsolatedSingleFloor ? "是" : "否", s.Status,
                    s.SpaceDescription, s.DetailedFormula
                });
            }

            SheetSpec sheet3 = new SheetSpec
            {
                Name = "垂直豎道跨層累計",
                RowSeverityColIndex = 8,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("棟別", 16),
                    new ColumnSpec("豎道群組編號", 18),
                    new ColumnSpec("貫穿層數", 10),
                    new ColumnSpec("涵蓋樓層", 26),
                    new ColumnSpec("累計面積(m²)", 15),
                    new ColumnSpec("法規上限(m²)", 15),
                    new ColumnSpec("使用率(%)", 12),
                    new ColumnSpec("單層孤立", 12),
                    new ColumnSpec("狀態", 12),
                    new ColumnSpec("空間說明", 24),
                    new ColumnSpec("逐層展開計算式(建照詳列)", 56)
                },
                Rows = shaftRows
            };

            List<object[]> formulaRows = new List<object[]>();
            foreach (AreaFormulaItem fi in (result.FormulaItems ?? new List<AreaFormulaItem>()))
            {
                formulaRows.Add(new object[]
                {
                    fi.Building, fi.Level, fi.Name, fi.ClassCode, fi.Comments,
                    fi.ShapeType, fi.GeometricFormula, fi.FormulaAreaSqm, fi.ModelAreaSqm,
                    fi.DeltaSqm, fi.SprinklerFormula, fi.RegulatoryFormula, fi.CodeArticle, fi.Status
                });
            }

            SheetSpec sheet4 = new SheetSpec
            {
                Name = "建照面積計算式清冊",
                RowSeverityColIndex = 13,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("棟別", 14),
                    new ColumnSpec("樓層", 12),
                    new ColumnSpec("區劃編碼", 14),
                    new ColumnSpec("分類", 8),
                    new ColumnSpec("空間用途(備註)", 24),
                    new ColumnSpec("形狀判別", 16),
                    new ColumnSpec("幾何詳列計算式(m)", 36),
                    new ColumnSpec("算式面積(m²)", 14),
                    new ColumnSpec("實測面積(m²)", 14),
                    new ColumnSpec("對帳差(m²)", 12),
                    new ColumnSpec("撒水折半計算式", 26),
                    new ColumnSpec("法規檢討計算式", 44),
                    new ColumnSpec("法規依據", 26),
                    new ColumnSpec("判定", 12)
                },
                Rows = formulaRows
            };

            List<object[]> reconRows = new List<object[]>();
            foreach (ReconciliationRow r in result.Reconciliations)
            {
                reconRows.Add(new object[]
                {
                    r.Level, r.FireAreaSqm, r.ReferenceAreaSqm, r.DiffSqm, r.DiffPercent, r.Status, r.Notes
                });
            }

            SheetSpec sheet5 = new SheetSpec
            {
                Name = "執照面積對帳表",
                RowSeverityColIndex = 5,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("樓層", 14),
                    new ColumnSpec("火區總面積(m²)", 16),
                    new ColumnSpec("執照參考面積(m²)", 18),
                    new ColumnSpec("面積差(m²)", 14),
                    new ColumnSpec("偏差率(%)", 12),
                    new ColumnSpec("狀態", 12),
                    new ColumnSpec("說明", 48)
                },
                Rows = reconRows
            };

            return new List<SheetSpec> { sheet0, sheet1, sheet2, sheet3, sheet4, sheet5 };
        }

        private static void WriteWorkbook(string filePath, List<SheetSpec> sheets)
        {
            HashSet<string> usedNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (SheetSpec sh in sheets)
            {
                sh.SafeName = SanitizeSheetName(sh.Name, usedNames);
            }

            List<string> sharedStrings = new List<string>();
            Dictionary<string, int> stringMap = new Dictionary<string, int>(StringComparer.Ordinal);

            int InternString(string str)
            {
                string clean = SanitizeXmlText(str);
                if (stringMap.TryGetValue(clean, out int existing)) return existing;
                int idx = sharedStrings.Count;
                sharedStrings.Add(clean);
                stringMap[clean] = idx;
                return idx;
            }

            List<KeyValuePair<string, string>> sheetFiles = new List<KeyValuePair<string, string>>();

            for (int sIdx = 0; sIdx < sheets.Count; sIdx++)
            {
                SheetSpec sh = sheets[sIdx];
                int colCount = Math.Max(sh.Columns.Count, 1);
                string lastCol = ColLetter(colCount - 1);
                int lastRow = sh.Rows.Count + 1;

                StringBuilder colsSb = new StringBuilder();
                if (sh.Columns.Count > 0)
                {
                    colsSb.Append("<cols>");
                    for (int idx = 0; idx < sh.Columns.Count; idx++)
                    {
                        int width = sh.Columns[idx].Width > 0 ? sh.Columns[idx].Width : 18;
                        colsSb.Append("<col min=\"").Append(idx + 1).Append("\" max=\"").Append(idx + 1)
                              .Append("\" width=\"").Append(width).Append("\" customWidth=\"1\"/>");
                    }
                    colsSb.Append("</cols>");
                }

                StringBuilder headerCellsSb = new StringBuilder();
                for (int cIdx = 0; cIdx < sh.Columns.Count; cIdx++)
                {
                    string refCell = ColLetter(cIdx) + "1";
                    int sId = InternString(sh.Columns[cIdx].Header ?? "");
                    headerCellsSb.Append("<c r=\"").Append(refCell).Append("\" t=\"s\" s=\"1\"><v>").Append(sId).Append("</v></c>");
                }
                string headerRowXml = "<row r=\"1\" ht=\"24\" customHeight=\"1\">" + headerCellsSb + "</row>";

                StringBuilder bodyRowsSb = new StringBuilder();
                for (int rIdx = 0; rIdx < sh.Rows.Count; rIdx++)
                {
                    object[] row = sh.Rows[rIdx];
                    int excelRow = rIdx + 2;
                    int sevStyle = (sh.RowSeverityColIndex.HasValue && sh.RowSeverityColIndex.Value < row.Length)
                        ? ResolveSeverityStyle(row[sh.RowSeverityColIndex.Value])
                        : 0;

                    bodyRowsSb.Append("<row r=\"").Append(excelRow).Append("\">");
                    for (int cIdx = 0; cIdx < sh.Columns.Count; cIdx++)
                    {
                        string refCell = ColLetter(cIdx) + excelRow;
                        object rawVal = cIdx < row.Length ? row[cIdx] : "";
                        int cellStyle = (sh.RowSeverityColIndex.HasValue && cIdx == sh.RowSeverityColIndex.Value && sevStyle != 0)
                            ? sevStyle
                            : 0;

                        if (TryGetNumeric(rawVal, out double num))
                        {
                            bodyRowsSb.Append("<c r=\"").Append(refCell).Append("\" s=\"").Append(cellStyle).Append("\"><v>")
                                      .Append(num.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        }
                        else
                        {
                            int sId = InternString(rawVal == null ? "" : Convert.ToString(rawVal, CultureInfo.InvariantCulture));
                            bodyRowsSb.Append("<c r=\"").Append(refCell).Append("\" t=\"s\" s=\"").Append(cellStyle).Append("\"><v>")
                                      .Append(sId).Append("</v></c>");
                        }
                    }
                    bodyRowsSb.Append("</row>");
                }

                string autoFilterXml = sh.Columns.Count > 0 ? "<autoFilter ref=\"A1:" + lastCol + lastRow + "\"/>" : "";
                string sheetXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
                    + "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/relationships\">\n"
                    + "  <sheetViews>\n"
                    + "    <sheetView workbookViewId=\"0\">\n"
                    + "      <pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/>\n"
                    + "    </sheetView>\n"
                    + "  </sheetViews>\n"
                    + "  <sheetFormatPr defaultRowHeight=\"20\"/>\n"
                    + "  " + colsSb + "\n"
                    + "  <sheetData>" + headerRowXml + bodyRowsSb + "</sheetData>\n"
                    + "  " + autoFilterXml + "\n"
                    + "</worksheet>";

                sheetFiles.Add(new KeyValuePair<string, string>("xl/worksheets/sheet" + (sIdx + 1) + ".xml", sheetXml));
            }

            StringBuilder sstSb = new StringBuilder();
            sstSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            sstSb.Append("<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"")
                 .Append(sharedStrings.Count).Append("\" uniqueCount=\"").Append(sharedStrings.Count).Append("\">\n");
            foreach (string s in sharedStrings)
            {
                sstSb.Append("  <si><t xml:space=\"preserve\">").Append(s).Append("</t></si>\n");
            }
            sstSb.Append("</sst>");

            const string stylesXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <fonts count=""6"">
    <font><sz val=""10""/><color rgb=""FF0F172A""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FFFFFFFF""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF991B1B""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF92400E""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF1E40AF""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF166534""/><name val=""Microsoft JhengHei""/></font>
  </fonts>
  <fills count=""7"">
    <fill><patternFill patternType=""none""/></fill>
    <fill><patternFill patternType=""gray125""/></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FF1E293B""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFFEE2E2""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFFEF3C7""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFDBEAFE""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFDCFCE7""/></patternFill></fill>
  </fills>
  <borders count=""2"">
    <border><left/><right/><top/><bottom/><diagonal/></border>
    <border>
      <left style=""thin""><color rgb=""FFE2E8F0""/></left>
      <right style=""thin""><color rgb=""FFE2E8F0""/></right>
      <top style=""thin""><color rgb=""FFE2E8F0""/></top>
      <bottom style=""thin""><color rgb=""FFE2E8F0""/></bottom>
      <diagonal/>
    </border>
  </borders>
  <cellStyleXfs count=""1"">
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/>
  </cellStyleXfs>
  <cellXfs count=""6"">
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyBorder=""1"" applyAlignment=""1""><alignment vertical=""top"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""1"" fillId=""2"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""2"" fillId=""3"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""3"" fillId=""4"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""4"" fillId=""5"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""5"" fillId=""6"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
  </cellXfs>
  <cellStyles count=""1"">
    <cellStyle name=""Normal"" xfId=""0"" builtinId=""0""/>
  </cellStyles>
</styleSheet>";

            StringBuilder wbSb = new StringBuilder();
            wbSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            wbSb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/relationships\">\n  <sheets>\n");
            for (int i = 0; i < sheets.Count; i++)
            {
                wbSb.Append("    <sheet name=\"").Append(SanitizeXmlText(sheets[i].SafeName)).Append("\" sheetId=\"")
                    .Append(i + 1).Append("\" r:id=\"rId").Append(i + 1).Append("\"/>\n");
            }
            wbSb.Append("  </sheets>\n</workbook>");

            StringBuilder wbRelsSb = new StringBuilder();
            wbRelsSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            wbRelsSb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n");
            for (int i = 0; i < sheets.Count; i++)
            {
                wbRelsSb.Append("  <Relationship Id=\"rId").Append(i + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/worksheet\" Target=\"worksheets/sheet")
                        .Append(i + 1).Append(".xml\"/>\n");
            }
            wbRelsSb.Append("  <Relationship Id=\"rId").Append(sheets.Count + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/styles\" Target=\"styles.xml\"/>\n");
            wbRelsSb.Append("  <Relationship Id=\"rId").Append(sheets.Count + 2).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/>\n");
            wbRelsSb.Append("</Relationships>");

            const string rootRelsXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/relationships/officeDocument"" Target=""xl/workbook.xml""/>
</Relationships>";

            StringBuilder ctSb = new StringBuilder();
            ctSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            ctSb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n");
            ctSb.Append("  <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n");
            ctSb.Append("  <Default Extension=\"xml\" ContentType=\"application/xml\"/>\n");
            ctSb.Append("  <Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>\n");
            ctSb.Append("  <Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>\n");
            ctSb.Append("  <Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\"/>\n");
            for (int i = 0; i < sheets.Count; i++)
            {
                ctSb.Append("  <Override PartName=\"/xl/worksheets/sheet").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>\n");
            }
            ctSb.Append("</Types>");

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(filePath)) File.Delete(filePath);

            Encoding utf8NoBom = new UTF8Encoding(false);
            using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false, utf8NoBom))
            {
                void AddTextEntry(string entryName, string text)
                {
                    ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                    using (Stream s = entry.Open())
                    using (StreamWriter sw = new StreamWriter(s, utf8NoBom))
                    {
                        sw.Write(text);
                    }
                }

                AddTextEntry("[Content_Types].xml", ctSb.ToString());
                AddTextEntry("_rels/.rels", rootRelsXml);
                AddTextEntry("xl/workbook.xml", wbSb.ToString());
                AddTextEntry("xl/_rels/workbook.xml.rels", wbRelsSb.ToString());
                AddTextEntry("xl/styles.xml", stylesXml);
                AddTextEntry("xl/sharedStrings.xml", sstSb.ToString());
                foreach (KeyValuePair<string, string> kv in sheetFiles)
                {
                    AddTextEntry(kv.Key, kv.Value);
                }
            }
        }
    }
}
