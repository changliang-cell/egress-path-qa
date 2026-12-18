using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using EgressPathQA.Commands;
using EgressPathQA.UI;

namespace EgressPathQA
{
    public class App : IExternalApplication
    {
        public static string LastExportedHtmlPath { get; set; } = "";

        public Result OnStartup(UIControlledApplication application)
        {
            const string tabName = "逃生步距 QA";
            const string qaPanelName = "逃生動線檢核";
            const string genPanelName = "步距圖面生成";

            try { application.CreateRibbonTab(tabName); } catch { }

            RibbonPanel qaPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == qaPanelName)
                ?? application.CreateRibbonPanel(tabName, qaPanelName);
            RibbonPanel genPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == genPanelName)
                ?? application.CreateRibbonPanel(tabName, genPanelName);

            string asm = Assembly.GetExecutingAssembly().Location;

            qaPanel.AddItem(new PushButtonData("EgressQA_Audit", "逃生動線\n法規檢核", asm, "EgressPathQA.Commands.OpenAuditWindowCommand")
            {
                ToolTip = "開啟逃生動線與步行距離唯讀檢核儀表板（§90-1 / §93 / §95 / §97，零 Transaction）",
                LargeImage = IconFactory.CreateEgressAuditIcon(32),
                Image = IconFactory.CreateEgressAuditIcon(16)
            });

            qaPanel.AddItem(new PushButtonData("EgressQA_Rules", "規則檔\n資料夾", asm, "EgressPathQA.Commands.OpenRulesFolderCommand")
            {
                ToolTip = "開啟逃生步距 JSON 規則範本資料夾",
                LargeImage = IconFactory.CreateRulesFolderIcon(32),
                Image = IconFactory.CreateRulesFolderIcon(16)
            });

            qaPanel.AddItem(new PushButtonData("EgressQA_Report", "開啟上次\nHTML報告", asm, "EgressPathQA.Commands.OpenLastReportCommand")
            {
                ToolTip = "重開最新匯出之離線逃生步距檢核 HTML 儀表板",
                LargeImage = IconFactory.CreateReportIcon(32),
                Image = IconFactory.CreateReportIcon(16)
            });

            genPanel.AddItem(new PushButtonData("EgressQA_Setup", "步距檢討圖\n一鍵生成", asm, "EgressPathQA.Commands.OpenSetupWizardCommand")
            {
                ToolTip = "一鍵生成「步行距離檢討」平面圖、原生 PathOfTravel 著色路徑、§95 重複段虛線標示、圖例與明細表",
                LargeImage = IconFactory.CreateEgressGenIcon(32),
                Image = IconFactory.CreateEgressGenIcon(16)
            });

            application.ControlledApplication.DocumentClosing += OnDocumentClosing;
            return Result.Succeeded;
        }

        private void OnDocumentClosing(object sender, DocumentClosingEventArgs e)
        {
            EgressAuditWindowManager.ClearOnDocumentClosing();
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            application.ControlledApplication.DocumentClosing -= OnDocumentClosing;
            EgressAuditWindowManager.Shutdown();
            return Result.Succeeded;
        }
    }
}
