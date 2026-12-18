using System;
using System.Windows;
using System.Windows.Media;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.UI
{
    public partial class SetupWizardWindow : Window
    {
        private readonly Func<SetupExecutionOptions, SetupExecutionResult> _executeFunc;
        private readonly Func<SetupPreflightState> _refreshFunc;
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
            RenderState();
        }

        private void RenderState()
        {
            if (_state == null) return;
            TxtModelName.Text = "模型：" + _state.DocumentTitle;

            if (_state.FireSchemeExists)
            {
                TxtSchemeStatus.Text = "已就緒（" + _state.FireSchemeName + "，含 " + _state.FireAreaPlanViewCount + " 張平面視圖）";
                TxtSchemeStatus.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
                BoxMissingSchemeHint.Visibility = Visibility.Collapsed;
            }
            else
            {
                TxtSchemeStatus.Text = "尚未建立「防火區劃面積」AreaScheme（需先手動新增）";
                TxtSchemeStatus.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
                BoxMissingSchemeHint.Visibility = Visibility.Visible;
            }

            int boundCnt = (_state.TypeParamBound ? 1 : 0) + (_state.BuildingParamBound ? 1 : 0) + (_state.ShaftParamBound ? 1 : 0);
            TxtParamStatus.Text = boundCnt == 3
                ? "已全部綁定 (3/3)"
                : ("已綁定 " + boundCnt + "/3 項（點擊執行將自動補齊）");
            TxtParamStatus.Foreground = new SolidColorBrush(boundCnt == 3 ? Color.FromRgb(22, 101, 52) : Color.FromRgb(180, 83, 9));

            TxtScheduleStatus.Text = _state.ScheduleExists
                ? "已存在（" + _state.ExistingScheduleName + "）"
                : "待建置「防火區劃面積明細表」";
            TxtScheduleStatus.Foreground = new SolidColorBrush(_state.ScheduleExists ? Color.FromRgb(22, 101, 52) : Color.FromRgb(180, 83, 9));

            TxtColorStatus.Text = _state.ColorFillSchemeExists
                ? "已存在（" + _state.ExistingColorFillName + "）"
                : "待建置 3 類標準配色（鋼 / 交叉3mm / 單色）";
            TxtColorStatus.Foreground = new SolidColorBrush(_state.ColorFillSchemeExists ? Color.FromRgb(22, 101, 52) : Color.FromRgb(180, 83, 9));

            TxtSharedFileStatus.Text = _state.SharedParamsFileExists
                ? _state.SharedParamsFilePath
                : "找不到參數檔：" + _state.SharedParamsFilePath;
        }

        private void BtnExecuteSetup_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(
                this,
                "確認要在目前開啟的 Revit 模型中執行「防火區劃標準底盤建置」嗎？\n（將開啟一個 Transaction，完成後可隨時以 Ctrl+Z 復原）",
                "確認寫入模型",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            SetupExecutionOptions opts = new SetupExecutionOptions
            {
                BindSharedParameters = ChkBindParams.IsChecked == true,
                CreateSchedule = ChkCreateSchedule.IsChecked == true,
                ConfigureColorFill = ChkConfigureColor.IsChecked == true,
                ApplyColorFillToExistingViews = ChkApplyViews.IsChecked == true,
                SharedParamsFilePath = _state != null ? _state.SharedParamsFilePath : "",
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
                MessageBox.Show(this, "防火區劃標準底盤建置完成！請查看執行日誌確認明細。", "FireCompartmentQA", MessageBoxButton.OK, MessageBoxImage.Information);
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
