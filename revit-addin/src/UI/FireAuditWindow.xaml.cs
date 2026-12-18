using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FireCompartmentQA.Engine;
using FireCompartmentQA.Models;
using FireCompartmentQA.RevitBridge;
using Microsoft.Win32;

namespace FireCompartmentQA.UI
{
    public partial class FireAuditWindow : Window
    {
        private class RulePresetItem
        {
            public string DisplayName { get; set; }
            public string FilePath { get; set; }
        }

        private readonly FireExternalEventHandler _eventHandler;
        private readonly List<RulePresetItem> _presets = new List<RulePresetItem>();
        private FireAuditResult _currentResult;

        public FireAuditWindow(FireExternalEventHandler eventHandler)
        {
            InitializeComponent();
            _eventHandler = eventHandler;
            LoadDefaultRulePresets();
        }

        public static string GetRulesDirectory()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string direct = Path.Combine(asmDir, "rules");
            if (Directory.Exists(direct)) return direct;
            return asmDir;
        }

        public static string GetSharedParamsFilePath()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string inTemplates = Path.Combine(asmDir, "templates", "FireCompartment_SharedParams.txt");
            if (File.Exists(inTemplates)) return inTemplates;
            return Path.Combine(asmDir, "FireCompartment_SharedParams.txt");
        }

        private void LoadDefaultRulePresets()
        {
            _presets.Clear();
            string rulesDir = GetRulesDirectory();
            if (Directory.Exists(rulesDir))
            {
                foreach (string file in Directory.GetFiles(rulesDir, "*.json").OrderBy(f => f))
                {
                    string name = Path.GetFileName(file);
                    try
                    {
                        FireCompartmentRules parsed = FireCompartmentRules.LoadFromFile(file);
                        if (!string.IsNullOrWhiteSpace(parsed.ProfileName))
                        {
                            name = parsed.ProfileName + " (" + Path.GetFileName(file) + ")";
                        }
                    }
                    catch
                    {
                        // keep filename
                    }
                    _presets.Add(new RulePresetItem { DisplayName = name, FilePath = file });
                }
            }

            CboRules.ItemsSource = null;
            CboRules.ItemsSource = _presets;
            if (_presets.Count > 0)
            {
                RulePresetItem prefer = _presets.FirstOrDefault(p => p.FilePath.IndexOf("strict-1500", StringComparison.OrdinalIgnoreCase) >= 0) ?? _presets[0];
                CboRules.SelectedItem = prefer;
            }
        }

        public void RefreshModelSchemes()
        {
            RulePresetItem selected = CboRules.SelectedItem as RulePresetItem;
            _eventHandler.Enqueue(new FirePendingRequest
            {
                Kind = FireActionKind.InspectSchemes,
                RulesFilePath = selected != null ? selected.FilePath : "",
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg,
                OnSchemesDone = (sd, err) =>
                {
                    if (!string.IsNullOrEmpty(err) || sd == null) return;

                    List<AreaSchemeChoice> fireChoices = new List<AreaSchemeChoice>();
                    fireChoices.Add(new AreaSchemeChoice { Id = -1, Name = "自動偵測（依規則檔）", AreaCount = sd.Schemes.Sum(x => x.AreaCount) });
                    fireChoices.AddRange(sd.Schemes);
                    CboFireScheme.ItemsSource = fireChoices;
                    if (sd.SuggestedFireSchemeId > 0)
                    {
                        CboFireScheme.SelectedValue = sd.SuggestedFireSchemeId;
                    }
                    else
                    {
                        CboFireScheme.SelectedIndex = 0;
                    }

                    List<AreaSchemeChoice> refChoices = new List<AreaSchemeChoice>();
                    refChoices.Add(new AreaSchemeChoice { Id = -1, Name = "自動偵測執照／樓地板方案", AreaCount = 0 });
                    refChoices.AddRange(sd.Schemes);
                    CboRefScheme.ItemsSource = refChoices;
                    if (sd.SuggestedReferenceSchemeId > 0)
                    {
                        CboRefScheme.SelectedValue = sd.SuggestedReferenceSchemeId;
                    }
                    else
                    {
                        CboRefScheme.SelectedIndex = 0;
                    }

                    TxtStatus.Text = "已讀取模型「" + sd.DocumentTitle + "」共有 " + sd.Schemes.Count + " 個面積配置方案。";
                }
            });
        }

        public void ClearOnDocumentClosed()
        {
            _currentResult = null;
            GridIssues.ItemsSource = null;
            GridFloors.ItemsSource = null;
            GridShafts.ItemsSource = null;
            GridReconciliations.ItemsSource = null;
            GridFormulas.ItemsSource = null;
            CboFormulaFloorFilter.Items.Clear();
            TxtFormulaCount.Text = "顯示 0 筆";
            BtnExportHtml.IsEnabled = false;
            BtnExportXlsx.IsEnabled = false;
            KpiAreaCount.Text = "-";
            KpiTotalArea.Text = "-";
            KpiCMax.Text = "-";
            KpiBMax.Text = "-";
            KpiBlocker.Text = "0";
            KpiWarnInfo.Text = "0 / 0";
            KpiGate.Text = "文件已關閉";
            TxtProjectMeta.Text = "原模型文件已關閉 — 請於新模型重新執行唯讀檢核";
            TxtStatus.Text = "已清除上一份模型之檢核結果。";
        }

        private void BtnRefreshSchemes_Click(object sender, RoutedEventArgs e)
        {
            RefreshModelSchemes();
        }

        private void BtnBrowseRule_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "選擇防火區劃規則 JSON 檔",
                Filter = "規則設定檔 (*.json)|*.json|所有檔案 (*.*)|*.*",
                InitialDirectory = GetRulesDirectory()
            };
            if (dlg.ShowDialog(this) == true)
            {
                RulePresetItem existing = _presets.FirstOrDefault(p => string.Equals(p.FilePath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    existing = new RulePresetItem
                    {
                        DisplayName = "[自訂] " + Path.GetFileName(dlg.FileName),
                        FilePath = dlg.FileName
                    };
                    _presets.Add(existing);
                    CboRules.ItemsSource = null;
                    CboRules.ItemsSource = _presets;
                }
                CboRules.SelectedItem = existing;
                TxtStatus.Text = "已載入規則檔：" + dlg.FileName;
            }
        }

        private void BtnRunAudit_Click(object sender, RoutedEventArgs e)
        {
            RulePresetItem selected = CboRules.SelectedItem as RulePresetItem;
            if (selected == null || !File.Exists(selected.FilePath))
            {
                MessageBox.Show(this, "找不到有效的規則設定 JSON 檔，請點擊「瀏覽 JSON...」指定檔案。", "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            long fireSchemeId = CboFireScheme.SelectedValue is long fl ? fl : -1;
            long refSchemeId = CboRefScheme.SelectedValue is long rl ? rl : -1;

            BtnRunAudit.IsEnabled = false;
            TxtStatus.Text = "正在執行防火區劃 FC-01 ~ FC-08 唯讀檢核，請稍候...";

            FireAuditRunOptions opts = new FireAuditRunOptions
            {
                RulesFilePath = selected.FilePath,
                SelectedFireSchemeId = fireSchemeId,
                SelectedReferenceSchemeId = refSchemeId,
                CheckDoors = ChkDoors.IsChecked == true,
                CheckDrawingStandards = ChkDrawing.IsChecked == true,
                CheckReconciliation = ChkRecon.IsChecked == true
            };

            _eventHandler.Enqueue(new FirePendingRequest
            {
                Kind = FireActionKind.RunAudit,
                RunOptions = opts,
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg,
                OnAuditDone = (res, err) =>
                {
                    BtnRunAudit.IsEnabled = true;
                    if (!string.IsNullOrEmpty(err) || res == null)
                    {
                        TxtStatus.Text = "檢核失敗：" + (err ?? "未知錯誤");
                        MessageBox.Show(this, "檢核失敗：\n" + (err ?? "未知錯誤"), "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    BindAuditResult(res);
                }
            });
        }

        private void BindAuditResult(FireAuditResult res)
        {
            _currentResult = res;
            BtnExportHtml.IsEnabled = true;
            BtnExportXlsx.IsEnabled = true;

            TxtProjectMeta.Text = string.Format(
                "專案：{0} ｜ 規則：{1} ｜ 火區方案：{2} ｜ 執照方案：{3} ｜ 產出：{4}（{5} ms）",
                res.Meta.DocumentTitle,
                res.Meta.ProfileName,
                string.IsNullOrEmpty(res.Meta.FireSchemeName) ? "未找到" : res.Meta.FireSchemeName,
                string.IsNullOrEmpty(res.Meta.ReferenceSchemeName) ? "未指定" : res.Meta.ReferenceSchemeName,
                res.Meta.GeneratedAt,
                res.Meta.ElapsedMs);

            KpiAreaCount.Text = res.Summary.TotalAreaCount.ToString();
            KpiGate.Text = res.Summary.BlockerCount > 0
                ? "禁止出圖 (含 BLOCKER)"
                : (res.Summary.WarningCount > 0 ? "須設計複核" : "合規通過 (PASS)");
            KpiTotalArea.Text = res.Summary.TotalFireAreaSqm.ToString("N1") + " m²";
            KpiCMax.Text = res.Summary.CMaxAreaSqm.ToString("N1") + " m²";
            KpiCLimitSub.Text = "§79 上限 " + res.Summary.EffectiveCLimitSqm.ToString("N0") + " m²";
            KpiBMax.Text = res.Summary.BMaxCumulativeSqm.ToString("N1") + " m²";
            KpiBLimitSub.Text = "§79-2 上限 < " + res.Summary.VerticalShaftLimitSqm.ToString("N0") + " m²";
            KpiBlocker.Text = res.Summary.BlockerCount.ToString();
            KpiWarnInfo.Text = res.Summary.WarningCount + " / " + res.Summary.InfoCount;

            CboGroupFilter.SelectionChanged -= IssueFilterChanged;
            CboGroupFilter.Items.Clear();
            CboGroupFilter.Items.Add("全部檢核群組");
            foreach (string g in res.Issues.Select(i => i.Group).Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x))
            {
                CboGroupFilter.Items.Add(g);
            }
            CboGroupFilter.SelectedIndex = 0;
            CboGroupFilter.SelectionChanged += IssueFilterChanged;

            ApplyIssueFilter();
            GridFloors.ItemsSource = res.FloorSummaries;
            GridShafts.ItemsSource = res.ShaftSummaries;
            GridReconciliations.ItemsSource = res.Reconciliations;

            CboFormulaFloorFilter.SelectionChanged -= FormulaFilterChanged;
            CboFormulaFloorFilter.Items.Clear();
            CboFormulaFloorFilter.Items.Add("全部樓層");
            foreach (string lv in (res.FormulaItems ?? new List<AreaFormulaItem>()).Select(f => f.Level).Where(x => !string.IsNullOrEmpty(x)).Distinct())
            {
                CboFormulaFloorFilter.Items.Add(lv);
            }
            CboFormulaFloorFilter.SelectedIndex = 0;
            CboFormulaFloorFilter.SelectionChanged += FormulaFilterChanged;
            ApplyFormulaFilter();

            TxtStatus.Text = string.Format(
                "檢核完成（{0} ms）：有效區劃 {1} 個，BLOCKER={2}，WARNING={3}，INFO={4}。",
                res.Meta.ElapsedMs, res.Summary.TotalAreaCount, res.Summary.BlockerCount, res.Summary.WarningCount, res.Summary.InfoCount);
        }

        private void IssueFilterChanged(object sender, EventArgs e)
        {
            ApplyIssueFilter();
        }

        private void ApplyIssueFilter()
        {
            if (_currentResult == null) return;
            string q = (TxtIssueSearch.Text ?? "").Trim();
            bool incB = ChkSevBlocker.IsChecked == true;
            bool incW = ChkSevWarning.IsChecked == true;
            bool incI = ChkSevInfo.IsChecked == true;
            string grpFilter = CboGroupFilter.SelectedItem as string;
            if (grpFilter == "全部檢核群組") grpFilter = null;

            List<FireIssueItem> filtered = _currentResult.Issues.Where(it =>
            {
                if (it.Severity == "BLOCKER" && !incB) return false;
                if (it.Severity == "WARNING" && !incW) return false;
                if (it.Severity == "INFO" && !incI) return false;
                if (!string.IsNullOrEmpty(grpFilter) && it.Group != grpFilter) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    bool hit = (it.Code ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.Building ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.Level ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.TargetName ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.CodeArticle ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.Message ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.ElementIdText ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit) return false;
                }
                return true;
            }).ToList();

            GridIssues.ItemsSource = filtered;
            TxtFilteredCount.Text = "顯示 " + filtered.Count + " / " + _currentResult.Issues.Count + " 筆";
        }

        private void LocateSelectedIssue()
        {
            FireIssueItem issue = GridIssues.SelectedItem as FireIssueItem;
            if (issue == null)
            {
                TxtStatus.Text = "請先於「待修正清單」選取一筆項目。";
                return;
            }
            _eventHandler.Enqueue(new FirePendingRequest
            {
                Kind = FireActionKind.SelectAndZoom,
                SheetId = issue.SheetId,
                ViewId = issue.ViewId,
                ElementIds = issue.ElementIds ?? new List<long>(),
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg
            });
        }

        private void BtnLocateElement_Click(object sender, RoutedEventArgs e) => LocateSelectedIssue();
        private void GridIssues_MouseDoubleClick(object sender, MouseButtonEventArgs e) => LocateSelectedIssue();

        private void GridShafts_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ShaftSummaryRow row = GridShafts.SelectedItem as ShaftSummaryRow;
            if (row == null) return;
            _eventHandler.Enqueue(new FirePendingRequest
            {
                Kind = FireActionKind.SelectAndZoom,
                ViewId = row.SampleViewId,
                ElementIds = row.ElementIds ?? new List<long>(),
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg
            });
        }

        private void BtnCopyId_Click(object sender, RoutedEventArgs e)
        {
            FireIssueItem issue = GridIssues.SelectedItem as FireIssueItem;
            if (issue == null || string.IsNullOrWhiteSpace(issue.ElementIdText))
            {
                TxtStatus.Text = "選取列沒有可複製之 ElementId。";
                return;
            }
            Clipboard.SetText(issue.ElementIdText);
            TxtStatus.Text = "已複製至剪貼簿：" + issue.ElementIdText;
        }

        private void FormulaFilterChanged(object sender, EventArgs e)
        {
            ApplyFormulaFilter();
        }

        private void ApplyFormulaFilter()
        {
            if (_currentResult == null || _currentResult.FormulaItems == null) return;
            string q = (TxtFormulaSearch.Text ?? "").Trim();
            string floorFilter = CboFormulaFloorFilter.SelectedItem as string;
            if (floorFilter == "全部樓層") floorFilter = null;
            string classFilter = null;
            if (CboFormulaClassFilter.SelectedItem is ComboBoxItem cbi && cbi.Tag != null)
            {
                classFilter = cbi.Tag.ToString();
            }

            List<AreaFormulaItem> filtered = _currentResult.FormulaItems.Where(it =>
            {
                if (!string.IsNullOrEmpty(floorFilter) && !string.Equals(it.Level, floorFilter, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrEmpty(classFilter) && !string.Equals(it.ClassCode, classFilter, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    bool hit = (it.Building ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.Level ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.Name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.Comments ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.ShapeType ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.GeometricFormula ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (it.RegulatoryFormula ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit) return false;
                }
                return true;
            }).ToList();

            GridFormulas.ItemsSource = filtered;
            TxtFormulaCount.Text = "顯示 " + filtered.Count + " / " + _currentResult.FormulaItems.Count + " 筆（可拆解：" + _currentResult.Summary.FormulaDecomposedCount + "）";
        }

        private void LocateSelectedFormula()
        {
            AreaFormulaItem item = GridFormulas.SelectedItem as AreaFormulaItem;
            if (item == null)
            {
                TxtStatus.Text = "請先於「建照面積計算式」選取一筆項目。";
                return;
            }
            _eventHandler.Enqueue(new FirePendingRequest
            {
                Kind = FireActionKind.SelectAndZoom,
                ViewId = item.ViewId,
                ElementIds = item.ElementId > 0 ? new List<long> { item.ElementId } : new List<long>(),
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg
            });
        }

        private void BtnLocateFormula_Click(object sender, RoutedEventArgs e) => LocateSelectedFormula();
        private void GridFormulas_MouseDoubleClick(object sender, MouseButtonEventArgs e) => LocateSelectedFormula();

        private void BtnCopyFullFormula_Click(object sender, RoutedEventArgs e)
        {
            if (_currentResult == null || string.IsNullOrWhiteSpace(_currentResult.PermitFormulaReportText))
            {
                TxtStatus.Text = "目前尚無可複製的建照面積計算式。";
                return;
            }
            Clipboard.SetText(_currentResult.PermitFormulaReportText);
            TxtStatus.Text = "已複製全案建照面積計算式總表（共 " + _currentResult.FormulaItems.Count + " 筆）至剪貼簿。";
        }

        private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
        {
            if (_currentResult == null) return;
            string safeDoc = SanitizeFilePart(_currentResult.Meta.DocumentTitle);
            SaveFileDialog dlg = new SaveFileDialog
            {
                Title = "匯出防火區劃離線互動式 HTML 儀表板",
                Filter = "HTML 儀表板 (*.html)|*.html",
                FileName = safeDoc + "_fire-qa-report.html"
            };
            if (dlg.ShowDialog(this) != true) return;

            FireHtmlExporter.Export(_currentResult, dlg.FileName);
            App.LastExportedHtmlPath = dlg.FileName;
            TxtStatus.Text = "已匯出 HTML 報告：" + dlg.FileName;

            if (MessageBox.Show(this, "已成功匯出離線 HTML 儀表板：\n" + dlg.FileName + "\n\n是否立即以瀏覽器開啟？",
                "FireCompartmentQA", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
            }
        }

        private void BtnExportXlsx_Click(object sender, RoutedEventArgs e)
        {
            if (_currentResult == null) return;
            string safeDoc = SanitizeFilePart(_currentResult.Meta.DocumentTitle);
            SaveFileDialog dlg = new SaveFileDialog
            {
                Title = "匯出防火區劃五工作表 Excel 簽核追蹤簿",
                Filter = "Excel 活頁簿 (*.xlsx)|*.xlsx",
                FileName = safeDoc + "_fire-qa-signoff.xlsx"
            };
            if (dlg.ShowDialog(this) != true) return;

            FireXlsxExporter.Export(_currentResult, dlg.FileName);
            TxtStatus.Text = "已匯出 Excel 簽核表：" + dlg.FileName;

            if (MessageBox.Show(this, "已成功匯出 Excel 簽核表：\n" + dlg.FileName + "\n\n是否立即開啟？",
                "FireCompartmentQA", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
            }
        }

        private static string SanitizeFilePart(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "RevitProject";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                s = s.Replace(c, '_');
            }
            return s.Trim();
        }
    }
}
