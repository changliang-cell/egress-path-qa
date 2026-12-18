using System;
using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using EgressPathQA.UI;

namespace EgressPathQA.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenRulesFolderCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            string dir = EgressAuditWindow.GetRulesDirectory();
            if (!Directory.Exists(dir)) { TaskDialog.Show("EgressPathQA", "找不到規則資料夾：" + dir); return Result.Succeeded; }
            try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); }
            catch (Exception ex) { TaskDialog.Show("EgressPathQA", "無法開啟資料夾：" + ex.Message); }
            return Result.Succeeded;
        }
    }
}
