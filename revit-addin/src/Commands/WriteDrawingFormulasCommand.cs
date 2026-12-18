using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FireCompartmentQA.Engine;
using FireCompartmentQA.Models;
using FireCompartmentQA.UI;

namespace FireCompartmentQA.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class WriteDrawingFormulasCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uiDoc = commandData != null && commandData.Application != null ? commandData.Application.ActiveUIDocument : null;
            Document doc = uiDoc != null ? uiDoc.Document : null;

            if (doc == null)
            {
                TaskDialog.Show("FireCompartmentQA", "請先開啟一份 Revit 專案模型後，再執行圖面寫入面積計算式。");
                return Result.Succeeded;
            }

            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show("FireCompartmentQA", "圖面寫入面積計算式僅適用專案檔 (.rvt)，不適用於族群文件 (.rfa)。");
                return Result.Succeeded;
            }

            FireCompartmentRules rules = new FireCompartmentRules();
            string rulesDir = FireAuditWindow.GetRulesDirectory();
            if (Directory.Exists(rulesDir))
            {
                string defaultRule = Directory.GetFiles(rulesDir, "*.json")
                    .FirstOrDefault(f => f.IndexOf("strict-1500", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? Directory.GetFiles(rulesDir, "*.json").FirstOrDefault();
                if (!string.IsNullOrEmpty(defaultRule))
                {
                    try { rules = FireCompartmentRules.LoadFromFile(defaultRule); }
                    catch { }
                }
            }

            string sharedParamsPath = FireAuditWindow.GetSharedParamsFilePath();
            SetupPreflightState preflight = FireCompartmentSetupEngine.InspectPreflight(doc, rules, sharedParamsPath);

            WriteFormulasWindow dlg = new WriteFormulasWindow(
                preflight,
                opts => FireCompartmentSetupEngine.ExecuteSetup(doc, rules, opts),
                () => FireCompartmentSetupEngine.InspectPreflight(doc, rules, sharedParamsPath));

            IntPtr revitHwnd = Process.GetCurrentProcess().MainWindowHandle;
            if (revitHwnd != IntPtr.Zero)
            {
                new WindowInteropHelper(dlg).Owner = revitHwnd;
            }

            dlg.ShowDialog();
            return Result.Succeeded;
        }
    }
}
