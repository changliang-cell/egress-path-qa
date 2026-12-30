using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EgressPathQA.Engine;
using EgressPathQA.Models;
using EgressPathQA.RevitBridge;
using Microsoft.Win32;

namespace EgressPathQA.UI
{
    public partial class EgressAuditWindow : Window
    {
        private class RuleItem { public string DisplayName { get; set; } public string FilePath { get; set; } }
        private readonly EgressExternalEventHandler _handler;
        private readonly List<RuleItem> _presets = new List<RuleItem>();
        private EgressAuditResult _current;

        public EgressAuditWindow(EgressExternalEventHandler handler)
        {
            InitializeComponent();
            _handler = handler;
            LoadPresets();
        }

        public static string GetRulesDirectory()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string d = Path.Combine(asmDir, "rules");
            return Directory.Exists(d) ? d : asmDir;
        }

        public static string GetSharedParamsFilePath()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string p = Path.Combine(asmDir, "templates", "EgressPath_SharedParams.txt");
            return File.Exists(p) ? p : Path.Combine(asmDir, "EgressPath_SharedParams.txt");
        }

        private void LoadPresets()
        {
            _presets.Clear();
            string dir = GetRulesDirectory();
            if (Directory.Exists(dir))
            {
                foreach (string f in Directory.GetFiles(dir, "*.json")
                    .OrderBy(x => x.EndsWith(".template.json", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenBy(x => x))
                {
                    string n = Path.GetFileName(f);
                    try { var r = EgressRules.LoadFromFile(f); if (!string.IsNullOrWhiteSpace(r.ProfileName)) n = r.ProfileName + " (" + Path.GetFileName(f) + ")"; } catch { }
                    _presets.Add(new RuleItem { DisplayName = n, FilePath = f });
                }
            }
            CboRules.ItemsSource = null; CboRules.ItemsSource = _presets;
            if (_presets.Count > 0) CboRules.SelectedItem = _presets.FirstOrDefault(x => x.FilePath.IndexOf("office-commercial", StringComparison.OrdinalIgnoreCase) >= 0) ?? _presets[0];
        }

        private void CboRules_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CboRules.SelectedItem is RuleItem item && File.Exists(item.FilePath))
            {
                try
                {
                    EgressRules r = EgressRules.LoadFromFile(item.FilePath);
                    TxtMaxWalkM.Text = r.Limits.MaxWalkingDistanceM.ToString("F1", CultureInfo.InvariantCulture);
                    ChkSprinkler.IsChecked = r.Limits.HasSprinklerSystem;
                }
                catch { }
            }
        }

        private void BtnBrowseRule_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog { Title = "選擇逃生動線規則 JSON", Filter = "JSON (*.json)|*.json", InitialDirectory = GetRulesDirectory() };
            if (dlg.ShowDialog(this) == true)
            {
                RuleItem ex = _presets.FirstOrDefault(p => string.Equals(p.FilePath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
                if (ex == null)
                {
                    ex = new RuleItem { DisplayName = "[自訂] " + Path.GetFileName(dlg.FileName), FilePath = dlg.FileName };
                    _presets.Add(ex);
                    CboRules.ItemsSource = null; CboRules.ItemsSource = _presets;
                }
                CboRules.SelectedItem = ex;
            }
        }

        private void BtnRunAudit_Click(object sender, RoutedEventArgs e)
        {
            RuleItem sel = CboRules.SelectedItem as RuleItem;
            double? walkOverride = double.TryParse(TxtMaxWalkM.Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double wv) ? wv : (double?)null;
            EgressAuditRunOptions opts = new EgressAuditRunOptions
            {
                RulesFilePath = sel?.FilePath ?? "",
                MaxWalkingDistanceOverrideM = walkOverride,
                HasSprinklerOverride = ChkSprinkler.IsChecked == true
            };

            BtnRunAudit.IsEnabled = false;
            TxtStatus.Text = "正在計算各居室最遠角隅點繞牆步行距離、§95 重複步距與安全梯門開向...";

            _handler.Enqueue(new EgressPendingRequest
            {
                Kind = EgressActionKind.RunAudit,
                RunOptions = opts,
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg,
                OnAuditDone = (res, err) =>
                {
                    BtnRunAudit.IsEnabled = true;
                    if (!string.IsNullOrEmpty(err) || res == null) { TxtStatus.Text = "失敗：" + err; return; }
                    Render(res);
                }
            });
        }

        private void Render(EgressAuditResult res)
        {
            _current = res;
            EgressAuditSummary s = res.Summary ?? new EgressAuditSummary();
            TxtProjectMeta.Text = $"專案：{res.Meta?.DocumentTitle} ｜ 規則：{res.Meta?.ProfileName} ｜ 耗時 {res.Meta?.ElapsedMs} ms";
            KpiWorstWalk.Text = s.WorstWalkingDistM.ToString("F2", CultureInfo.InvariantCulture) + " m";
            KpiWorstRoom.Text = s.WorstRoomLabel;
            KpiWorstCommon.Text = s.WorstCommonPathM.ToString("F2", CultureInfo.InvariantCulture) + " m";
            KpiPaths.Text = $"{s.RoomPathCount} 室 / {s.FloorCount} 層";
            KpiDoors.Text = s.ExitDoorCount + " 扇";
            KpiDoorSub.Text = "逆向異常 " + s.WrongSwingDoorCount + " 扇";
            KpiBw.Text = s.BlockerCount + " / " + s.WarningCount;
            KpiGate.Text = s.BlockerCount > 0 ? "不符法規 (有 BLOCKER)" : (s.WarningCount > 0 ? "須複核 (WARNING)" : "合規通過 (PASS)");

            GridPaths.ItemsSource = res.RoomPaths;
            GridFloors.ItemsSource = res.FloorSummaries;
            GridDoors.ItemsSource = res.DoorChecks;
            ApplyFilter();

            BtnExportHtml.IsEnabled = true;
            BtnExportXlsx.IsEnabled = true;
            PublishToSuiteBus(res);
            TxtStatus.Text = $"檢核完成：BLOCKER {s.BlockerCount} 筆、WARNING {s.WarningCount} 筆、INFO {s.InfoCount} 筆。";
        }

        private static void PublishToSuiteBus(EgressAuditResult res)
        {
            if (res == null) return;
            try
            {
                string proj = res.Meta?.DocumentTitle ?? "Untitled";
                string safe = System.Text.RegularExpressions.Regex.Replace(proj, @"[\\/:*?""<>|]+", "_");
                if (safe.Length > 60) safe = safe.Substring(0, 60);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArchQASuite", "runs", safe);
                Directory.CreateDirectory(dir);
                var payload = new
                {
                    moduleId = "egress-path",
                    moduleTitle = "逃生動線與步距 QA",
                    projectName = proj,
                    generatedAt = res.Meta?.GeneratedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    blockerCount = res.Summary?.BlockerCount ?? 0,
                    warningCount = res.Summary?.WarningCount ?? 0,
                    passSummary = string.Format("最不利步距 {0:F1} m｜重複步距 {1:F1} m｜共檢 {2} 室",
                        res.Summary?.WorstWalkingDistM ?? 0,
                        res.Summary?.WorstCommonPathM ?? 0,
                        res.Summary?.RoomPathCount ?? 0),
                    issues = (res.Issues ?? new List<EgressIssueItem>())
                        .Where(i => string.Equals(i.Severity, "BLOCKER", StringComparison.OrdinalIgnoreCase) || string.Equals(i.Severity, "WARNING", StringComparison.OrdinalIgnoreCase))
                        .Select(i => new
                        {
                            severity = (i.Severity ?? "WARNING").ToUpperInvariant(),
                            location = string.IsNullOrWhiteSpace(i.SpaceLocation) ? (i.Level ?? "") : i.SpaceLocation,
                            target = i.TargetName ?? i.ElementName ?? "",
                            summary = i.Message ?? "",
                            action = i.Suggestion ?? ""
                        }).ToList()
                };
                File.WriteAllText(Path.Combine(dir, "egress-path.summary.json"), Newtonsoft.Json.JsonConvert.SerializeObject(payload, Newtonsoft.Json.Formatting.Indented), System.Text.Encoding.UTF8);
            }
            catch { }
        }

        private void FilterIssues_Changed(object sender, EventArgs e) => ApplyFilter();

        private void ApplyFilter()
        {
            if (_current == null) return;
            string q = (TxtSearch.Text ?? "").Trim().ToLowerInvariant();
            string sv = (CboSeverity.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            List<EgressIssueItem> list = _current.Issues.Where(i =>
                (string.IsNullOrEmpty(sv) || string.Equals(i.Severity, sv, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrEmpty(q) || (i.Code + " " + i.Level + " " + i.SpaceLocation + " " + i.ElementName + " " + i.TargetName + " " + i.Message).ToLowerInvariant().Contains(q))).ToList();
            GridIssues.ItemsSource = list;
            TxtIssueCount.Text = $"顯示 {list.Count} / {_current.Issues.Count} 筆";
        }

        public void ClearOnDocumentClosed()
        {
            _current = null; GridIssues.ItemsSource = null; GridPaths.ItemsSource = null; GridFloors.ItemsSource = null; GridDoors.ItemsSource = null;
            BtnExportHtml.IsEnabled = false; BtnExportXlsx.IsEnabled = false; KpiGate.Text = "文件已關閉";
        }

        private void GridIssues_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (GridIssues.SelectedItem is EgressIssueItem item)
                _handler.Enqueue(new EgressPendingRequest { Kind = EgressActionKind.SelectAndZoom, ViewId = item.ViewId, ElementIds = item.ElementIds, UiDispatcher = Dispatcher, OnStatus = m => TxtStatus.Text = m });
        }

        private void GridPaths_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (GridPaths.SelectedItem is EgressRoomPathResult rp && rp.RoomId > 0)
                _handler.Enqueue(new EgressPendingRequest { Kind = EgressActionKind.SelectAndZoom, ViewId = rp.ViewId, ElementIds = new List<long> { rp.RoomId }, UiDispatcher = Dispatcher, OnStatus = m => TxtStatus.Text = m });
        }

        private void GridDoors_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (GridDoors.SelectedItem is EgressDoorCheckRow dr && dr.ElementId > 0)
                _handler.Enqueue(new EgressPendingRequest { Kind = EgressActionKind.SelectAndZoom, ViewId = dr.ViewId, ElementIds = new List<long> { dr.ElementId }, UiDispatcher = Dispatcher, OnStatus = m => TxtStatus.Text = m });
        }

        private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            SaveFileDialog dlg = new SaveFileDialog { Filter = "HTML (*.html)|*.html", FileName = "egress-qa-report.html" };
            if (dlg.ShowDialog(this) == true)
            {
                EgressHtmlExporter.Export(_current, dlg.FileName);
                App.LastExportedHtmlPath = dlg.FileName;
                Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
            }
        }

        private void BtnExportXlsx_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            SaveFileDialog dlg = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = "逃生動線與步行距離檢討表.xlsx" };
            if (dlg.ShowDialog(this) == true)
            {
                EgressXlsxExporter.Export(_current, dlg.FileName);
                Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
            }
        }
    }
}
