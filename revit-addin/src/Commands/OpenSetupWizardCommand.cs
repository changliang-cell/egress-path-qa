using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using EgressPathQA.Engine;
using EgressPathQA.Models;
using EgressPathQA.UI;

namespace EgressPathQA.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenSetupWizardCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            Document doc = commandData?.Application?.ActiveUIDocument?.Document;
            if (doc == null) { TaskDialog.Show("EgressPathQA", "請先開啟 Revit 專案模型。"); return Result.Succeeded; }
            if (doc.IsFamilyDocument) { TaskDialog.Show("EgressPathQA", "僅適用於專案檔 (.rvt)。"); return Result.Succeeded; }

            EgressRules rules = new EgressRules();
            string rulesDir = EgressAuditWindow.GetRulesDirectory();
            if (Directory.Exists(rulesDir))
            {
                string def = Directory.GetFiles(rulesDir, "*.json").FirstOrDefault(f => f.IndexOf("office-commercial", StringComparison.OrdinalIgnoreCase) >= 0)
                             ?? Directory.GetFiles(rulesDir, "*.json").FirstOrDefault();
                if (!string.IsNullOrEmpty(def)) { try { rules = EgressRules.LoadFromFile(def); } catch { } }
            }

            string sharedPath = EgressAuditWindow.GetSharedParamsFilePath();
            EgressSetupPreflightState pre = EgressDrawingSetupEngine.InspectPreflight(doc, rules, sharedPath);

            EgressSetupWizardWindow dlg = new EgressSetupWizardWindow(
                pre,
                opts => EgressDrawingSetupEngine.ExecuteSetup(doc, rules, opts),
                () => EgressDrawingSetupEngine.InspectPreflight(doc, rules, sharedPath));

            IntPtr hwnd = Process.GetCurrentProcess().MainWindowHandle;
            if (hwnd != IntPtr.Zero) new WindowInteropHelper(dlg).Owner = hwnd;
            dlg.ShowDialog();
            return Result.Succeeded;
        }
    }
}
