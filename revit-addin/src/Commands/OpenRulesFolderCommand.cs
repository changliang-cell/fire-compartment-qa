using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FireCompartmentQA.UI;

namespace FireCompartmentQA.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenRulesFolderCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            string dir = FireAuditWindow.GetRulesDirectory();
            if (!Directory.Exists(dir))
            {
                TaskDialog.Show("FireCompartmentQA", "找不到規則資料夾：\n" + dir);
                return Result.Failed;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
            return Result.Succeeded;
        }
    }
}
