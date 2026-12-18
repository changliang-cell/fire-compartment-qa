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
    public partial class WriteFormulasWindow : Window
    {
        private class RuleChoiceItem
        {
            public string DisplayName { get; set; }
            public string FilePath { get; set; }
        }

        private readonly Func<SetupExecutionOptions, SetupExecutionResult> _executeFunc;
        private readonly Func<SetupPreflightState> _refreshFunc;
        private readonly List<RuleChoiceItem> _ruleItems = new List<RuleChoiceItem>();
        private SetupPreflightState _state;

        public WriteFormulasWindow(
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
                    _ruleItems.Add(new RuleChoiceItem { DisplayName = name, FilePath = file });
                }
            }

            CboRules.ItemsSource = null;
            CboRules.ItemsSource = _ruleItems;
            if (_ruleItems.Count > 0)
            {
                RuleChoiceItem prefer = _ruleItems.FirstOrDefault(p => p.FilePath.IndexOf("strict-1500", StringComparison.OrdinalIgnoreCase) >= 0) ?? _ruleItems[0];
                CboRules.SelectedItem = prefer;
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
                RuleChoiceItem existing = _ruleItems.FirstOrDefault(p => string.Equals(p.FilePath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    existing = new RuleChoiceItem
                    {
                        DisplayName = "[自訂] " + Path.GetFileName(dlg.FileName),
                        FilePath = dlg.FileName
                    };
                    _ruleItems.Add(existing);
                    CboRules.ItemsSource = null;
                    CboRules.ItemsSource = _ruleItems;
                }
                CboRules.SelectedItem = existing;
            }
        }

        private static SolidColorBrush GreenBrush() => new SolidColorBrush(Color.FromRgb(22, 101, 52));
        private static SolidColorBrush AmberBrush() => new SolidColorBrush(Color.FromRgb(180, 83, 9));

        private void RenderState()
        {
            if (_state == null) return;
            TxtModelInfo.Text = "模型：" + _state.DocumentTitle;

            if (_state.FireSchemeExists)
            {
                string paramState = _state.FormulaParamBound ? "參數「防火區劃計算式」已就緒" : "將自動補綁「防火區劃計算式」";
                TxtSchemeSummary.Text = "方案「" + _state.FireSchemeName + "」｜共 " + _state.FireAreaPlanViewCount + " 張平面視圖｜已有 " + _state.PlacedFireAreaCount + " 處已放置火區｜" + paramState;
                TxtSchemeSummary.Foreground = _state.PlacedFireAreaCount > 0 ? GreenBrush() : AmberBrush();
                BoxNoScheme.Visibility = Visibility.Collapsed;
                BtnExecute.IsEnabled = true;
            }
            else
            {
                TxtSchemeSummary.Text = "尚未偵測到「防火區劃面積」AreaScheme";
                TxtSchemeSummary.Foreground = AmberBrush();
                BoxNoScheme.Visibility = Visibility.Visible;
                BtnExecute.IsEnabled = false;
            }

            RadioScopeAll.Content = "所有防火區劃平面視圖（共 " + _state.FireAreaPlanViewCount + " 張）";
            if (_state.ActiveFirePlanViewId > 0)
            {
                RadioScopeActive.IsEnabled = true;
                RadioScopeActive.Content = "僅目前視圖（" + _state.ActiveFirePlanViewName + "）";
            }
            else
            {
                RadioScopeActive.IsEnabled = false;
                RadioScopeActive.Content = "僅目前視圖（請先切入防火區劃平面視圖）";
                RadioScopeAll.IsChecked = true;
            }
        }

        private void BtnExecute_Click(object sender, RoutedEventArgs e)
        {
            if (ChkInAreaNotes.IsChecked != true && ChkWriteAreaParam.IsChecked != true &&
                ChkFloorNotes.IsChecked != true && ChkRegView.IsChecked != true)
            {
                MessageBox.Show(this, "請至少勾選一項要寫入的計算式項目。", "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(
                this,
                "確認要將防火區劃面積計算式寫入目前 Revit 圖面與模型嗎？\n（集中於單一 Transaction，不會改動視圖樣板與填滿配色，可 Ctrl+Z 復原）",
                "確認寫入計算式",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            string formulaStyle = "permit_detailed";
            if (CboStyle.SelectedItem is ComboBoxItem fci && fci.Tag != null)
            {
                formulaStyle = fci.Tag.ToString();
            }

            RuleChoiceItem selRule = CboRules.SelectedItem as RuleChoiceItem;
            long targetViewId = (RadioScopeActive.IsChecked == true && _state != null && _state.ActiveFirePlanViewId > 0)
                ? _state.ActiveFirePlanViewId
                : -1;

            SetupExecutionOptions opts = new SetupExecutionOptions
            {
                BindSharedParameters = false,
                CreateMissingAreaPlans = false,
                CreateCompactAreaTag = false,
                CreateSchedule = false,
                ConfigureColorFill = false,
                ApplyColorFillToExistingViews = false,
                CreateOrUpdateViewTemplate = false,
                ApplyTemplateToFireViews = false,
                CreatePureLegendView = false,
                OverwriteLegendContent = false,
                PlaceInAreaFormulaNotes = ChkInAreaNotes.IsChecked == true,
                IncludeRegulatoryInAreaNote = ChkIncludeRegLine.IsChecked == true,
                WriteAreaFormulaParameter = ChkWriteAreaParam.IsChecked == true,
                WriteFloorFormulaTextNotes = ChkFloorNotes.IsChecked == true,
                CreateRegulationFormulaView = ChkRegView.IsChecked == true,
                TargetViewId = targetViewId,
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
                MessageBox.Show(this, "圖面面積計算式寫入完成！請查看執行日誌確認新增／更新筆數。", "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(this, "寫入失敗並已安全回滾：\n" + res.ErrorMessage, "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
