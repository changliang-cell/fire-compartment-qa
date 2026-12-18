using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace FireCompartmentQA.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenLastReportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            string htmlPath = App.LastExportedHtmlPath;
            if (string.IsNullOrWhiteSpace(htmlPath) || !File.Exists(htmlPath))
            {
                TaskDialog.Show(
                    "FireCompartmentQA",
                    "尚未在本次 Revit 工作階段匯出防火區劃 HTML 報告。\n請先點選「防火區劃 法規檢核」，執行檢核後按「匯出 HTML」。");
                return Result.Succeeded;
            }
            Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true });
            return Result.Succeeded;
        }
    }
}
