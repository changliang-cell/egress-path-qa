using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EgressPathQA.Models;

namespace EgressPathQA.UI
{
    public partial class EgressSetupWizardWindow : Window
    {
        private class RuleItem { public string DisplayName { get; set; } public string FilePath { get; set; } }
        private readonly Func<EgressSetupExecutionOptions, EgressSetupExecutionResult> _exec;
        private readonly Func<EgressSetupPreflightState> _refresh;
        private readonly List<RuleItem> _rules = new List<RuleItem>();
        private EgressSetupPreflightState _state;

        public EgressSetupWizardWindow(
            EgressSetupPreflightState initialState,
            Func<EgressSetupExecutionOptions, EgressSetupExecutionResult> exec,
            Func<EgressSetupPreflightState> refresh)
        {
            InitializeComponent();
            _state = initialState;
            _exec = exec;
            _refresh = refresh;
            LoadRules();
            Render();
        }

        private void LoadRules()
        {
            _rules.Clear();
            string dir = EgressAuditWindow.GetRulesDirectory();
            if (Directory.Exists(dir))
            {
                foreach (string f in Directory.GetFiles(dir, "*.json").OrderBy(x => x))
                {
                    string n = Path.GetFileName(f);
                    try { var r = EgressRules.LoadFromFile(f); if (!string.IsNullOrWhiteSpace(r.ProfileName)) n = r.ProfileName; } catch { }
                    _rules.Add(new RuleItem { DisplayName = n, FilePath = f });
                }
            }
            CboSetupRules.ItemsSource = _rules;
            if (_rules.Count > 0) CboSetupRules.SelectedItem = _rules.FirstOrDefault(x => x.FilePath.IndexOf("office-commercial", StringComparison.OrdinalIgnoreCase) >= 0) ?? _rules[0];
        }

        private static SolidColorBrush Green() => new SolidColorBrush(Color.FromRgb(22, 101, 52));
        private static SolidColorBrush Amber() => new SolidColorBrush(Color.FromRgb(180, 83, 9));

        private void Render()
        {
            if (_state == null) return;
            TxtModelName.Text = "模型：" + _state.DocumentTitle;
            TxtParamStatus.Text = _state.SharedParamsAllBound ? "已綁定 (4/4)" : $"已綁定 {_state.BoundParamCount}/4 項（將自動補齊）";
            TxtParamStatus.Foreground = _state.SharedParamsAllBound ? Green() : Amber();
            TxtRoomStatus.Text = $"共 {_state.TotalAuditableRooms} 間居室 / {_state.AuditableLevels.Count} 樓層";
            TxtRoomStatus.Foreground = _state.TotalAuditableRooms > 0 ? Green() : Amber();
            TxtTagStatus.Text = _state.PathTagFamilyLoaded ? _state.PathTagFamilyName : "未載入（將改以 TextNote 標示）";
            TxtTagStatus.Foreground = _state.PathTagFamilyLoaded ? Green() : Amber();
            TxtSchedLegendStatus.Text = (_state.EgressScheduleExists ? "明細表✓" : "明細表待建") + " / " + (_state.PureLegendExists ? "圖例✓" : "圖例待建");
            TxtSchedLegendStatus.Foreground = (_state.EgressScheduleExists && _state.PureLegendExists) ? Green() : Amber();
            TxtSharedFileStatus.Text = _state.SharedParamsFileExists ? _state.SharedParamsFilePath : "找不到：" + _state.SharedParamsFilePath;
            ListLevels.ItemsSource = _state.AuditableLevels;
        }

        private void BtnAllLevels_Click(object sender, RoutedEventArgs e)
        {
            foreach (var lv in _state?.AuditableLevels ?? new List<EgressLevelChoice>()) lv.IsSelected = true;
            ListLevels.Items.Refresh();
        }

        private void BtnNoLevels_Click(object sender, RoutedEventArgs e)
        {
            foreach (var lv in _state?.AuditableLevels ?? new List<EgressLevelChoice>()) lv.IsSelected = false;
            ListLevels.Items.Refresh();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            _state = _refresh();
            Render();
            TxtLogs.Text = "已重新預檢模型狀態。";
        }

        private void BtnExecute_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "確認要在 Revit 模型中執行「步距檢討圖一鍵生成」嗎？\n（單一 Transaction，可隨時 Ctrl+Z 復原）", "確認寫入", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            int scale = 200;
            if (CboViewScale.SelectedItem is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int sc)) scale = sc;
            RuleItem selRule = CboSetupRules.SelectedItem as RuleItem;

            EgressSetupExecutionOptions opts = new EgressSetupExecutionOptions
            {
                RulesFilePath = selRule?.FilePath ?? "",
                SharedParamsFilePath = _state?.SharedParamsFilePath ?? EgressAuditWindow.GetSharedParamsFilePath(),
                BindSharedParameters = ChkBindParams.IsChecked == true,
                CreateEgressFloorPlans = ChkCreatePlans.IsChecked == true,
                ViewScale = scale,
                SelectedLevelIds = _state?.AuditableLevels.Where(l => l.IsSelected).Select(l => l.LevelId).ToList() ?? new List<long>(),
                CreatePathOfTravelLines = ChkCreatePaths.IsChecked == true,
                ClearPreviousEgressLinesInView = ChkClearOld.IsChecked == true,
                ColorizePathsByStatus = ChkColorize.IsChecked == true,
                DrawCommonPathOverlay = ChkCommonOverlay.IsChecked == true,
                PlacePathTagsOrNotes = ChkTagsOrNotes.IsChecked == true,
                WriteFloorSummaryNotes = ChkTagsOrNotes.IsChecked == true,
                CreateLegendAndSummaryView = ChkLegendSummary.IsChecked == true,
                CreateEgressSchedule = ChkSchedule.IsChecked == true
            };

            BtnExecute.IsEnabled = false;
            EgressSetupExecutionResult res = _exec(opts);
            BtnExecute.IsEnabled = true;

            if (res != null)
            {
                TxtLogs.Text = string.Join(Environment.NewLine, res.Logs ?? new List<string>());
                if (!res.Succeeded) MessageBox.Show(this, "生成失敗：" + res.ErrorMessage, "EgressPathQA", MessageBoxButton.OK, MessageBoxImage.Error);
                else { _state = _refresh(); Render(); MessageBox.Show(this, "步行距離檢討圖生成完成！", "EgressPathQA", MessageBoxButton.OK, MessageBoxImage.Information); }
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
