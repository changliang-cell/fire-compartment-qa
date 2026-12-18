using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FireCompartmentQA.Models;
using Microsoft.Win32;

namespace FireCompartmentQA.UI
{
    public partial class SetupWizardWindow : Window
    {
        private class SetupRuleItem
        {
            public string DisplayName { get; set; }
            public string FilePath { get; set; }
        }

        private readonly Func<SetupExecutionOptions, SetupExecutionResult> _executeFunc;
        private readonly Func<SetupPreflightState> _refreshFunc;
        private readonly List<SetupRuleItem> _ruleItems = new List<SetupRuleItem>();
        private SetupPreflightState _state;

        public SetupWizardWindow(
            SetupPreflightState initialState,
            Func<SetupExecutionOptions, SetupExecutionResult> executeFunc,
            Func<SetupPreflightState> refreshFunc)
        {
            InitializeComponent();
            _state = initialState;
            _executeFunc = executeFunc;
            _refreshFunc = refreshFunc;
            LoadRulePresets();
            RenderState();
        }

        private void LoadRulePresets()
        {
            _ruleItems.Clear();
            string rulesDir = FireAuditWindow.GetRulesDirectory();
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
                    catch { }
                    _ruleItems.Add(new SetupRuleItem { DisplayName = name, FilePath = file });
                }
            }

            CboSetupRules.ItemsSource = null;
            CboSetupRules.ItemsSource = _ruleItems;
            if (_ruleItems.Count > 0)
            {
                SetupRuleItem prefer = _ruleItems.FirstOrDefault(p => p.FilePath.IndexOf("strict-1500", StringComparison.OrdinalIgnoreCase) >= 0) ?? _ruleItems[0];
                CboSetupRules.SelectedItem = prefer;
            }
        }

        private void BtnBrowseRule_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "選擇防火區劃法規規則 JSON 檔",
                Filter = "規則設定檔 (*.json)|*.json|所有檔案 (*.*)|*.*",
                InitialDirectory = FireAuditWindow.GetRulesDirectory()
            };
            if (dlg.ShowDialog(this) == true)
            {
                SetupRuleItem existing = _ruleItems.FirstOrDefault(p => string.Equals(p.FilePath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    existing = new SetupRuleItem
                    {
                        DisplayName = "[自訂] " + Path.GetFileName(dlg.FileName),
                        FilePath = dlg.FileName
                    };
                    _ruleItems.Add(existing);
                    CboSetupRules.ItemsSource = null;
                    CboSetupRules.ItemsSource = _ruleItems;
                }
                CboSetupRules.SelectedItem = existing;
            }
        }

        private static SolidColorBrush GreenBrush() => new SolidColorBrush(Color.FromRgb(22, 101, 52));
        private static SolidColorBrush AmberBrush() => new SolidColorBrush(Color.FromRgb(180, 83, 9));

        private void RenderState()
        {
            if (_state == null) return;
            TxtModelName.Text = "模型：" + _state.DocumentTitle;

            if (_state.FireSchemeExists)
            {
                TxtSchemeStatus.Text = "已就緒（" + _state.FireSchemeName + "）";
                TxtSchemeStatus.Foreground = GreenBrush();
                BoxMissingSchemeHint.Visibility = Visibility.Collapsed;
            }
            else
            {
                TxtSchemeStatus.Text = "尚未建立「防火區劃面積」AreaScheme";
                TxtSchemeStatus.Foreground = AmberBrush();
                BoxMissingSchemeHint.Visibility = Visibility.Visible;
            }

            int boundCnt = (_state.TypeParamBound ? 1 : 0) + (_state.BuildingParamBound ? 1 : 0) + (_state.ShaftParamBound ? 1 : 0) + (_state.FormulaParamBound ? 1 : 0);
            TxtParamStatus.Text = boundCnt == 4
                ? "已全部綁定 (4/4)"
                : ("已綁定 " + boundCnt + "/4 項（將自動補齊）");
            TxtParamStatus.Foreground = boundCnt == 4 ? GreenBrush() : AmberBrush();

            TxtScheduleStatus.Text = _state.ScheduleExists
                ? "已存在（" + _state.ExistingScheduleName + "）"
                : "待建置「防火區劃面積明細表」";
            TxtScheduleStatus.Foreground = _state.ScheduleExists ? GreenBrush() : AmberBrush();

            TxtColorStatus.Text = _state.ColorFillSchemeExists
                ? "已存在（" + _state.ExistingColorFillName + "）"
                : "待建置 3 類標準配色";
            TxtColorStatus.Foreground = _state.ColorFillSchemeExists ? GreenBrush() : AmberBrush();

            int missingCnt = _state.MissingAreaPlanLevels != null ? _state.MissingAreaPlanLevels.Count : 0;
            TxtAreaPlansStatus.Text = "已有 " + _state.FireAreaPlanViewCount + " 張 / 共 " + _state.TotalModelLevelCount + " 層（缺 " + missingCnt + " 層）";
            TxtAreaPlansStatus.Foreground = (missingCnt == 0 && _state.FireAreaPlanViewCount > 0) ? GreenBrush() : AmberBrush();

            ListMissingLevels.ItemsSource = _state.MissingAreaPlanLevels;
            BoxMissingLevels.Visibility = missingCnt > 0 ? Visibility.Visible : Visibility.Collapsed;

            string tmplTxt = _state.ViewTemplateExists ? "樣板✓" : "樣板待建";
            string tagTxt = _state.CompactAreaTagExists ? "標籤✓" : "標籤待建";
            TxtTemplateTagStatus.Text = tmplTxt + " / " + tagTxt;
            TxtTemplateTagStatus.Foreground = (_state.ViewTemplateExists && _state.CompactAreaTagExists) ? GreenBrush() : AmberBrush();

            TxtLegendStatus.Text = _state.PureLegendViewExists
                ? "已存在（" + _state.ExistingPureLegendName + "）"
                : (_state.HasAnyBaseLegendInModel ? "待建純 Legend 圖例" : "待建（模型無既有 Legend，將改建製圖視圖）");
            TxtLegendStatus.Foreground = _state.PureLegendViewExists ? GreenBrush() : AmberBrush();

            TxtRegulationViewStatus.Text = (_state.RegulationLegendViewExists ? "已存在（" + _state.ExistingRegulationLegendName + "）" : "待建法規與計算式總表") +
                                           "｜已有 " + _state.PlacedFireAreaCount + " 區";
            TxtRegulationViewStatus.Foreground = (_state.RegulationLegendViewExists && _state.PlacedFireAreaCount > 0) ? GreenBrush() : AmberBrush();

            TxtSharedFileStatus.Text = _state.SharedParamsFileExists
                ? _state.SharedParamsFilePath
                : "找不到參數檔：" + _state.SharedParamsFilePath;
        }

        private void BtnSelectAllLevels_Click(object sender, RoutedEventArgs e)
        {
            if (_state?.MissingAreaPlanLevels == null) return;
            foreach (MissingLevelItem lv in _state.MissingAreaPlanLevels) lv.IsSelected = true;
            ListMissingLevels.Items.Refresh();
        }

        private void BtnClearLevels_Click(object sender, RoutedEventArgs e)
        {
            if (_state?.MissingAreaPlanLevels == null) return;
            foreach (MissingLevelItem lv in _state.MissingAreaPlanLevels) lv.IsSelected = false;
            ListMissingLevels.Items.Refresh();
        }

        private void BtnExecuteSetup_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(
                this,
                "確認要在目前開啟的 Revit 模型中執行「防火區劃標準底盤與建照計算式建置」嗎？\n（將開啟單一 Transaction，完成後可隨時以 Ctrl+Z 復原）",
                "確認寫入模型",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            int scale = 300;
            if (CboViewScale.SelectedItem is ComboBoxItem sci && sci.Tag != null && int.TryParse(sci.Tag.ToString(), out int parsedScale))
            {
                scale = parsedScale;
            }

            string formulaStyle = "permit_detailed";
            if (CboFormulaStyle.SelectedItem is ComboBoxItem fci && fci.Tag != null)
            {
                formulaStyle = fci.Tag.ToString();
            }

            SetupRuleItem selRule = CboSetupRules.SelectedItem as SetupRuleItem;
            List<long> selLevelIds = (_state?.MissingAreaPlanLevels ?? new List<MissingLevelItem>())
                .Where(lv => lv.IsSelected)
                .Select(lv => lv.LevelId)
                .ToList();

            SetupExecutionOptions opts = new SetupExecutionOptions
            {
                BindSharedParameters = ChkBindParams.IsChecked == true,
                CreateMissingAreaPlans = ChkCreateAreaPlans.IsChecked == true,
                SelectedMissingLevelIds = selLevelIds,
                DefaultViewScale = scale,
                CreateCompactAreaTag = ChkCreateCompactTag.IsChecked == true,
                CreateSchedule = ChkCreateSchedule.IsChecked == true,
                ConfigureColorFill = ChkConfigureColor.IsChecked == true,
                ApplyColorFillToExistingViews = ChkApplyViews.IsChecked == true,
                CreateOrUpdateViewTemplate = ChkCreateViewTemplate.IsChecked == true,
                HideBoundaryLinesInTemplate = true,
                ApplyTemplateToFireViews = ChkApplyTemplate.IsChecked == true,
                CreatePureLegendView = ChkCreatePureLegend.IsChecked == true,
                OverwriteLegendContent = ChkOverwriteLegend.IsChecked == true,
                CreateRegulationFormulaView = ChkCreateRegulationView.IsChecked == true,
                WriteFloorFormulaTextNotes = ChkWriteFloorFormulas.IsChecked == true,
                WriteAreaFormulaParameter = ChkWriteAreaParam.IsChecked == true,
                PlaceInAreaFormulaNotes = ChkPlaceInAreaNotes.IsChecked == true,
                IncludeRegulatoryInAreaNote = ChkIncludeRegInArea.IsChecked == true,
                FormulaStyle = formulaStyle,
                SharedParamsFilePath = _state != null ? _state.SharedParamsFilePath : "",
                RulesFilePath = selRule != null ? selRule.FilePath : "",
                TargetAreaSchemeId = _state != null ? _state.FireSchemeId : -1
            };

            SetupExecutionResult res = _executeFunc(opts);
            TxtLogs.Text = string.Join(Environment.NewLine, res.Logs);

            if (_refreshFunc != null)
            {
                _state = _refreshFunc();
                RenderState();
            }

            if (res.Succeeded)
            {
                MessageBox.Show(this, "防火區劃標準底盤與建照計算式建置完成！請查看執行日誌確認明細。", "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(this, "底盤建置失敗並已安全回滾：\n" + res.ErrorMessage, "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
