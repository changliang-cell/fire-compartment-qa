using System;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using FireCompartmentQA.Commands;
using FireCompartmentQA.UI;

namespace FireCompartmentQA
{
    public class App : IExternalApplication
    {
        public static string LastExportedHtmlPath { get; set; } = "";

        public Result OnStartup(UIControlledApplication application)
        {
            const string tabName = "防火區劃 QA";
            const string qaPanelName = "法規與圖面檢核";
            const string setupPanelName = "標準底盤建置";

            try
            {
                application.CreateRibbonTab(tabName);
            }
            catch
            {
                // Tab may already exist if shared or reloaded
            }

            RibbonPanel qaPanel = application.GetRibbonPanels(tabName)
                .FirstOrDefault(p => p.Name == qaPanelName)
                ?? application.CreateRibbonPanel(tabName, qaPanelName);

            RibbonPanel setupPanel = application.GetRibbonPanels(tabName)
                .FirstOrDefault(p => p.Name == setupPanelName)
                ?? application.CreateRibbonPanel(tabName, setupPanelName);

            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            PushButtonData auditBtnData = new PushButtonData(
                "FireCompartmentQA_OpenDashboard",
                "防火區劃\n法規檢核",
                assemblyPath,
                "FireCompartmentQA.Commands.OpenAuditWindowCommand")
            {
                ToolTip = "開啟跨電腦通用防火區劃唯讀檢核儀表板（免 AI／免 MCP／零模型修改）",
                LongDescription = "依據台灣《建築技術規則》§79、§79-1、§79-2、§79-3、§76、§242 與標準 Area Scheme 製圖規範執行 FC-01 ~ FC-08 八組檢核，包含 1,500 / 3,000 m² 上限、11F+ 高層檢討、B 類垂直豎道跨層累計與執照面積對帳，並可雙擊定位與匯出離線 HTML / Excel 簽核表。",
                LargeImage = IconFactory.CreateFireAuditIcon(32),
                Image = IconFactory.CreateFireAuditIcon(16)
            };
            qaPanel.AddItem(auditBtnData);

            PushButtonData rulesBtnData = new PushButtonData(
                "FireCompartmentQA_OpenRules",
                "規則檔\n資料夾",
                assemblyPath,
                "FireCompartmentQA.Commands.OpenRulesFolderCommand")
            {
                ToolTip = "開啟防火區劃 JSON 規則範本所在資料夾（支援 1,500 m² 嚴格版與 3,000 m² 撒水版切換或客製）",
                LargeImage = IconFactory.CreateRulesFolderIcon(32),
                Image = IconFactory.CreateRulesFolderIcon(16)
            };
            qaPanel.AddItem(rulesBtnData);

            PushButtonData reportBtnData = new PushButtonData(
                "FireCompartmentQA_OpenReport",
                "開啟上次\nHTML報告",
                assemblyPath,
                "FireCompartmentQA.Commands.OpenLastReportCommand")
            {
                ToolTip = "以預設瀏覽器開啟本次工作階段最新匯出的防火區劃離線互動式 HTML 儀表板",
                LargeImage = IconFactory.CreateReportIcon(32),
                Image = IconFactory.CreateReportIcon(16)
            };
            qaPanel.AddItem(reportBtnData);

            PushButtonData setupBtnData = new PushButtonData(
                "FireCompartmentQA_OpenSetupWizard",
                "防火區劃\n底盤建置",
                assemblyPath,
                "FireCompartmentQA.Commands.OpenSetupWizardCommand")
            {
                ToolTip = "開啟標準防火區劃底盤建置精靈（獨立確認後寫入模型：綁定 3 項共用參數、建 4 層面積明細表與 3 類標準配色方案）",
                LongDescription = "先唯讀偵測模型現況（AreaScheme、共用參數、明細表與 ColorFillScheme），僅於您勾選並按下「確認並執行底盤建置」後，於單一 Revit Transaction 內安全寫入模型。",
                LargeImage = IconFactory.CreateSetupWizardIcon(32),
                Image = IconFactory.CreateSetupWizardIcon(16)
            };
            setupPanel.AddItem(setupBtnData);

            application.ControlledApplication.DocumentClosing += OnDocumentClosing;
            return Result.Succeeded;
        }

        private void OnDocumentClosing(object sender, DocumentClosingEventArgs e)
        {
            FireAuditWindowManager.ClearOnDocumentClosing();
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            application.ControlledApplication.DocumentClosing -= OnDocumentClosing;
            FireAuditWindowManager.Shutdown();
            return Result.Succeeded;
        }
    }
}
