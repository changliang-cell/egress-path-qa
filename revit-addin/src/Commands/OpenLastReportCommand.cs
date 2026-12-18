using System;
using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace EgressPathQA.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenLastReportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            string p = App.LastExportedHtmlPath;
            if (string.IsNullOrWhiteSpace(p) || !File.Exists(p))
            {
                TaskDialog.Show("EgressPathQA", "尚未匯出 HTML 儀表板報告。");
                return Result.Succeeded;
            }
            try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); }
            catch (Exception ex) { TaskDialog.Show("EgressPathQA", "無法開啟報告：" + ex.Message); }
            return Result.Succeeded;
        }
    }
}
