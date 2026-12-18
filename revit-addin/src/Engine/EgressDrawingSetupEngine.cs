using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Analysis;
using EgressPathQA.Models;

namespace EgressPathQA.Engine
{
    public static class EgressDrawingSetupEngine
    {
        public static EgressSetupPreflightState InspectPreflight(Document doc, EgressRules rules, string sharedParamsPath)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new EgressRules();

            EgressModelSnapshot snap = EgressAuditEngine.CollectSnapshot(doc, rules);
            Category potCat = Category.GetCategory(doc, BuiltInCategory.OST_PathOfTravelLines);

            int boundCnt = 0;
            foreach (string p in new[] { "步距檢討編號", "步距法定上限", "避難方向判定", "重複步行距離" })
            {
                if (EgressAuditEngine.IsParamBound(doc, p, potCat)) boundCnt++;
            }

            FamilySymbol potTag = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PathOfTravelTags)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .FirstOrDefault();

            ViewSchedule sched = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .FirstOrDefault(vs => string.Equals(vs.Name, "步行距離檢討明細表", StringComparison.OrdinalIgnoreCase));

            List<View> allViews = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => !v.IsTemplate).ToList();
            View baseLegend = allViews.FirstOrDefault(v => v.ViewType == ViewType.Legend);
            View pureLegend = allViews.FirstOrDefault(v => string.Equals(v.Name, "步行距離檢討圖例 標示", StringComparison.OrdinalIgnoreCase));
            View sumView = allViews.FirstOrDefault(v => string.Equals(v.Name, "逃生動線與步行距離法規檢討總表", StringComparison.OrdinalIgnoreCase));

            EgressSetupPreflightState state = new EgressSetupPreflightState
            {
                DocumentTitle = doc.Title ?? "RevitProject",
                SharedParamsAllBound = boundCnt == 4,
                BoundParamCount = boundCnt,
                SharedParamsFilePath = sharedParamsPath ?? "",
                SharedParamsFileExists = !string.IsNullOrWhiteSpace(sharedParamsPath) && File.Exists(sharedParamsPath),
                PathTagFamilyLoaded = potTag != null,
                PathTagFamilyName = potTag != null ? (potTag.FamilyName + ": " + potTag.Name) : "",
                EgressScheduleExists = sched != null,
                ExistingScheduleName = sched != null ? sched.Name : "",
                PureLegendExists = pureLegend != null,
                HasAnyBaseLegend = baseLegend != null,
                SummaryViewExists = sumView != null
            };

            foreach (EgressFloorSnapshot fl in snap.Floors)
            {
                int habCnt = fl.Rooms.Count(r => r.IsHabitable);
                if (habCnt == 0 && fl.Exits.Count == 0) continue;
                state.TotalAuditableRooms += habCnt;
                state.AuditableLevels.Add(new EgressLevelChoice
                {
                    LevelId = fl.LevelId,
                    LevelName = fl.LevelName,
                    HabitableRoomCount = habCnt,
                    ExitCount = fl.Exits.Select(x => x.GroupKey).Distinct().Count(),
                    HasEgressView = fl.HasDedicatedEgressView,
                    IsSelected = habCnt > 0
                });
            }

            return state;
        }

        public static EgressSetupExecutionResult ExecuteSetup(Document doc, EgressRules rules, EgressSetupExecutionOptions opts)
        {
            EgressSetupExecutionResult res = new EgressSetupExecutionResult();
            if (doc == null) { res.ErrorMessage = "目前沒有開啟中的 Revit 模型。"; return res; }
            if (opts == null) opts = new EgressSetupExecutionOptions();
            if (!string.IsNullOrWhiteSpace(opts.RulesFilePath) && File.Exists(opts.RulesFilePath))
            {
                try { rules = EgressRules.LoadFromFile(opts.RulesFilePath); } catch { }
            }
            if (rules == null) rules = new EgressRules();

            using (Transaction tx = new Transaction(doc, "逃生動線與步行距離檢討圖建置"))
            {
                try
                {
                    tx.Start();

                    if (opts.BindSharedParameters)
                    {
                        BindSharedParametersStep(doc, opts.SharedParamsFilePath, res.Logs);
                        doc.Regenerate();
                    }

                    EgressAuditResult liveAudit = EgressAuditEngine.Run(doc, rules, new EgressAuditRunOptions
                    {
                        MaxWalkingDistanceOverrideM = opts.MaxWalkingDistanceOverrideM,
                        HasSprinklerOverride = opts.HasSprinklerOverride
                    });

                    HashSet<long> selectedLevels = (opts.SelectedLevelIds != null && opts.SelectedLevelIds.Count > 0)
                        ? new HashSet<long>(opts.SelectedLevelIds)
                        : null;

                    Dictionary<long, ViewPlan> egressViewsByLevel = EnsureEgressFloorPlansStep(doc, rules, opts, selectedLevels, res.Logs);
                    doc.Regenerate();

                    if (opts.CreatePathOfTravelLines)
                    {
                        GeneratePathsAndOverlaysStep(doc, liveAudit, egressViewsByLevel, opts, res.Logs);
                    }

                    if (opts.WriteFloorSummaryNotes)
                    {
                        WriteFloorSummaryNotesStep(doc, liveAudit, egressViewsByLevel, res.Logs);
                    }

                    if (opts.CreateLegendAndSummaryView)
                    {
                        CreateLegendAndSummaryStep(doc, liveAudit, res.Logs);
                    }

                    if (opts.CreateEgressSchedule)
                    {
                        CreateEgressScheduleStep(doc, res.Logs);
                    }

                    tx.Commit();
                    res.Succeeded = true;
                }
                catch (Exception ex)
                {
                    if (tx.HasStarted() && !tx.HasEnded()) tx.RollBack();
                    res.Succeeded = false;
                    res.ErrorMessage = ex.Message;
                    res.Logs.Add("[ERR] 已安全回滾（Rollback）：" + ex.Message);
                }
            }

            return res;
        }

        private static void BindSharedParametersStep(Document doc, string sharedParamsPath, List<string> logs)
        {
            if (string.IsNullOrWhiteSpace(sharedParamsPath) || !File.Exists(sharedParamsPath))
            {
                throw new FileNotFoundException("找不到共用參數檔 EgressPath_SharedParams.txt。", sharedParamsPath);
            }

            Category potCat = Category.GetCategory(doc, BuiltInCategory.OST_PathOfTravelLines);
            if (potCat == null || !potCat.AllowsBoundParameters)
            {
                logs.Add("[WARN] 目前模型之 PathOfTravelLines 類別不支援綁定共用參數，略過參數綁定。");
                return;
            }

            Application app = doc.Application;
            string orig = app.SharedParametersFilename;
            try
            {
                app.SharedParametersFilename = sharedParamsPath;
                DefinitionFile df = app.OpenSharedParameterFile();
                int cnt = 0;
                foreach (DefinitionGroup grp in df.Groups)
                {
                    foreach (Definition def in grp.Definitions)
                    {
                        ExternalDefinition ext = def as ExternalDefinition;
                        if (ext == null) continue;
                        if (EgressAuditEngine.IsParamBound(doc, ext.Name, potCat)) continue;

                        CategorySet cats = app.Create.NewCategorySet();
                        cats.Insert(potCat);
                        InstanceBinding ib = app.Create.NewInstanceBinding(cats);
                        if (!doc.ParameterBindings.Insert(ext, ib, GroupTypeId.IdentityData))
                        {
                            doc.ParameterBindings.Insert(ext, ib);
                        }
                        cnt++;
                    }
                }
                logs.Add(cnt > 0 ? ("[CREATE] 已綁定 " + cnt + " 項步距檢討共用參數至 PathOfTravelLines。") : "[OK] 4 項步距檢討共用參數已就緒。");
            }
            finally
            {
                app.SharedParametersFilename = orig ?? "";
            }
        }

        private static Dictionary<long, ViewPlan> EnsureEgressFloorPlansStep(
            Document doc,
            EgressRules rules,
            EgressSetupExecutionOptions opts,
            HashSet<long> selectedLevels,
            List<string> logs)
        {
            string prefix = rules.DrawingStandards?.EgressViewPrefix ?? "步行距離檢討 ";
            int scale = opts.ViewScale > 0 ? opts.ViewScale : 200;

            List<ViewPlan> allPlans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.FloorPlan)
                .ToList();

            ViewFamilyType floorVft = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(v => v.ViewFamily == ViewFamily.FloorPlan);

            Dictionary<long, ViewPlan> result = new Dictionary<long, ViewPlan>();
            int created = 0;

            foreach (Level lv in new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation))
            {
                long lid = lv.Id.GetIdVal();
                if (selectedLevels != null && !selectedLevels.Contains(lid)) continue;

                string desiredName = prefix + (lv.Name ?? ("L" + lid));
                ViewPlan existing = allPlans.FirstOrDefault(vp =>
                    vp.GenLevel != null && vp.GenLevel.Id.GetIdVal() == lid &&
                    string.Equals(vp.Name, desiredName, StringComparison.OrdinalIgnoreCase));

                if (existing != null)
                {
                    result[lid] = existing;
                    continue;
                }

                if (!opts.CreateEgressFloorPlans)
                {
                    ViewPlan anyPlan = allPlans.FirstOrDefault(vp => vp.GenLevel != null && vp.GenLevel.Id.GetIdVal() == lid);
                    if (anyPlan != null) result[lid] = anyPlan;
                    continue;
                }

                ViewPlan seed = allPlans.FirstOrDefault(vp => vp.GenLevel != null && vp.GenLevel.Id.GetIdVal() == lid);
                ViewPlan createdPlan = null;
                if (seed != null)
                {
                    ElementId dupId = seed.Duplicate(ViewDuplicateOption.Duplicate);
                    createdPlan = doc.GetElement(dupId) as ViewPlan;
                }
                else if (floorVft != null)
                {
                    createdPlan = ViewPlan.Create(doc, floorVft.Id, lv.Id);
                }

                if (createdPlan != null)
                {
                    try { createdPlan.Name = desiredName; } catch { }
                    try { createdPlan.Scale = scale; } catch { }
                    result[lid] = createdPlan;
                    created++;
                }
            }

            if (created > 0) logs.Add("[CREATE] 已建立 " + created + " 張「步行距離檢討」平面視圖（比例 1:" + scale + "）。");
            else logs.Add("[OK] 目標樓層之步距檢討平面視圖已就緒（共 " + result.Count + " 張）。");

            return result;
        }

        private static TextNoteType ResolveTextNoteType(Document doc, double paperMm)
        {
            List<TextNoteType> types = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().ToList();
            if (types.Count == 0) return null;
            return types.OrderBy(t =>
            {
                Parameter p = t.get_Parameter(BuiltInParameter.TEXT_SIZE);
                return p != null ? Math.Abs(RevitCompat.FeetToMm(p.AsDouble()) - paperMm) : 999.0;
            }).First();
        }

        private static void GeneratePathsAndOverlaysStep(
            Document doc,
            EgressAuditResult liveAudit,
            Dictionary<long, ViewPlan> viewsByLevel,
            EgressSetupExecutionOptions opts,
            List<string> logs)
        {
            TextNoteType txtType = ResolveTextNoteType(doc, 2.2);
            FamilySymbol potTagSym = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PathOfTravelTags)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .FirstOrDefault();

            GraphicsStyle dashedGs = new FilteredElementCollector(doc)
                .OfClass(typeof(GraphicsStyle))
                .Cast<GraphicsStyle>()
                .FirstOrDefault(gs =>
                    (gs.Name ?? "").IndexOf("虛線", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (gs.Name ?? "").IndexOf("Dash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (gs.Name ?? "").IndexOf("Hidden", StringComparison.OrdinalIgnoreCase) >= 0);

            int nativePotCreated = 0;
            int fallbackCurvesCreated = 0;
            int tagsOrNotesCreated = 0;

            foreach (KeyValuePair<long, ViewPlan> kv in viewsByLevel)
            {
                long lid = kv.Key;
                ViewPlan vp = kv.Value;
                if (vp == null) continue;

                if (opts.ClearPreviousEgressLinesInView)
                {
                    List<ElementId> toDelete = new List<ElementId>();
                    foreach (Element el in new FilteredElementCollector(doc, vp.Id).WhereElementIsNotElementType())
                    {
                        if (el is PathOfTravel) toDelete.Add(el.Id);
                        else if (el is TextNote tn && (tn.Text ?? "").StartsWith("E-", StringComparison.OrdinalIgnoreCase)) toDelete.Add(el.Id);
                    }
                    if (toDelete.Count > 0) { try { doc.Delete(toDelete); } catch { } }
                }

                double zFeet = vp.GenLevel != null ? vp.GenLevel.Elevation : 0.0;
                List<EgressRoomPathResult> floorPaths = (liveAudit.RoomPaths ?? new List<EgressRoomPathResult>())
                    .Where(rp => rp.LevelId == lid && rp.Reachable)
                    .ToList();

                foreach (EgressRoomPathResult rp in floorPaths)
                {
                    Color statusCol = rp.Status == "BLOCKER"
                        ? new Color(220, 38, 38)
                        : (rp.Status == "WARNING" ? new Color(217, 119, 6) : new Color(5, 150, 105));

                    XYZ startPt = new XYZ(RevitCompat.MmToFeet(rp.StartPointMm[0]), RevitCompat.MmToFeet(rp.StartPointMm[1]), zFeet);
                    XYZ endPt = new XYZ(RevitCompat.MmToFeet(rp.NearestExitPointMm[0]), RevitCompat.MmToFeet(rp.NearestExitPointMm[1]), zFeet);

                    PathOfTravel pot = null;
                    try
                    {
                        pot = PathOfTravel.Create(vp, startPt, endPt);
                    }
                    catch
                    {
                        pot = null;
                    }

                    if (pot != null)
                    {
                        nativePotCreated++;
                        SetParam(pot, "步距檢討編號", rp.PathCode);
                        SetParam(pot, "步距法定上限", rp.LimitM.ToString("F1", CultureInfo.InvariantCulture) + " m");
                        SetParam(pot, "避難方向判定", rp.Status);
                        SetParam(pot, "重複步行距離", rp.CommonPathM.ToString("F2", CultureInfo.InvariantCulture) + " m <= " + rp.CommonLimitM.ToString("F1", CultureInfo.InvariantCulture) + " m");

                        if (opts.ColorizePathsByStatus)
                        {
                            try
                            {
                                OverrideGraphicSettings ogs = new OverrideGraphicSettings();
                                ogs.SetProjectionLineColor(statusCol);
                                ogs.SetProjectionLineWeight(5);
                                vp.SetElementOverrides(pot.Id, ogs);
                            }
                            catch { }
                        }

                        if (opts.PlacePathTagsOrNotes)
                        {
                            XYZ mid = pot.PathMidpoint ?? (startPt + endPt) * 0.5;
                            bool tagged = false;
                            if (potTagSym != null)
                            {
                                try
                                {
                                    IndependentTag.Create(doc, potTagSym.Id, vp.Id, new Reference(pot), false, TagOrientation.Horizontal, mid);
                                    tagsOrNotesCreated++;
                                    tagged = true;
                                }
                                catch { }
                            }
                            if (!tagged && txtType != null)
                            {
                                string lbl = rp.PathCode + ": " + rp.DistanceAM.ToString("F1", CultureInfo.InvariantCulture) + "m / " + rp.LimitM.ToString("F0", CultureInfo.InvariantCulture) + "m " + (rp.Status == "PASS" ? "OK" : rp.Status);
                                TextNote.Create(doc, vp.Id, mid, lbl, new TextNoteOptions { TypeId = txtType.Id });
                                tagsOrNotesCreated++;
                            }
                        }
                    }
                    else if (rp.WaypointsAMm != null && rp.WaypointsAMm.Count >= 2)
                    {
                        // A* DetailCurve polyline fallback when Revit native RouteAnalysis returns null
                        for (int i = 0; i < rp.WaypointsAMm.Count - 1; i++)
                        {
                            XYZ p0 = new XYZ(RevitCompat.MmToFeet(rp.WaypointsAMm[i][0]), RevitCompat.MmToFeet(rp.WaypointsAMm[i][1]), zFeet);
                            XYZ p1 = new XYZ(RevitCompat.MmToFeet(rp.WaypointsAMm[i + 1][0]), RevitCompat.MmToFeet(rp.WaypointsAMm[i + 1][1]), zFeet);
                            if (p0.DistanceTo(p1) < 0.01) continue;
                            try
                            {
                                DetailCurve dc = doc.Create.NewDetailCurve(vp, Line.CreateBound(p0, p1));
                                if (dc != null && opts.ColorizePathsByStatus)
                                {
                                    OverrideGraphicSettings ogs = new OverrideGraphicSettings();
                                    ogs.SetProjectionLineColor(statusCol);
                                    ogs.SetProjectionLineWeight(5);
                                    vp.SetElementOverrides(dc.Id, ogs);
                                }
                            }
                            catch { }
                        }
                        fallbackCurvesCreated++;
                        if (opts.PlacePathTagsOrNotes && txtType != null)
                        {
                            double[] mp = rp.WaypointsAMm[rp.WaypointsAMm.Count / 2];
                            XYZ mid = new XYZ(RevitCompat.MmToFeet(mp[0]), RevitCompat.MmToFeet(mp[1]), zFeet);
                            string lbl = rp.PathCode + ": " + rp.DistanceAM.ToString("F1", CultureInfo.InvariantCulture) + "m (A*)";
                            TextNote.Create(doc, vp.Id, mid, lbl, new TextNoteOptions { TypeId = txtType.Id });
                            tagsOrNotesCreated++;
                        }
                    }

                    // Common Path (§95) dashed overlay
                    if (opts.DrawCommonPathOverlay && rp.CommonPathM > 0.5 && rp.CommonPathWaypointsMm != null && rp.CommonPathWaypointsMm.Count >= 2)
                    {
                        for (int i = 0; i < rp.CommonPathWaypointsMm.Count - 1; i++)
                        {
                            XYZ p0 = new XYZ(RevitCompat.MmToFeet(rp.CommonPathWaypointsMm[i][0]), RevitCompat.MmToFeet(rp.CommonPathWaypointsMm[i][1]), zFeet);
                            XYZ p1 = new XYZ(RevitCompat.MmToFeet(rp.CommonPathWaypointsMm[i + 1][0]), RevitCompat.MmToFeet(rp.CommonPathWaypointsMm[i + 1][1]), zFeet);
                            if (p0.DistanceTo(p1) < 0.01) continue;
                            try
                            {
                                DetailCurve dc = doc.Create.NewDetailCurve(vp, Line.CreateBound(p0, p1));
                                if (dc != null)
                                {
                                    if (dashedGs != null) dc.LineStyle = dashedGs;
                                    OverrideGraphicSettings ogs = new OverrideGraphicSettings();
                                    ogs.SetProjectionLineColor(new Color(147, 51, 234));
                                    ogs.SetProjectionLineWeight(6);
                                    vp.SetElementOverrides(dc.Id, ogs);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }

            logs.Add($"[CREATE] 已生成原生 PathOfTravel 路徑 {nativePotCreated} 條（A* 備援詳圖線 {fallbackCurvesCreated} 條），並置入 {tagsOrNotesCreated} 筆步距標記／註解。");
        }

        private static void SetParam(Element el, string name, string value)
        {
            Parameter p = el?.LookupParameter(name);
            if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String)
            {
                try { p.Set(value ?? ""); } catch { }
            }
        }

        private static void WriteFloorSummaryNotesStep(
            Document doc,
            EgressAuditResult liveAudit,
            Dictionary<long, ViewPlan> viewsByLevel,
            List<string> logs)
        {
            TextNoteType txtType = ResolveTextNoteType(doc, 2.5);
            if (txtType == null) return;

            List<TextNote> existingNotes = new FilteredElementCollector(doc).OfClass(typeof(TextNote)).Cast<TextNote>().ToList();
            int synced = 0;

            foreach (KeyValuePair<long, ViewPlan> kv in viewsByLevel)
            {
                ViewPlan vp = kv.Value;
                if (vp?.GenLevel == null) continue;
                string lvlName = vp.GenLevel.Name ?? "-";
                EgressFloorSummaryRow flRow = liveAudit.FloorSummaries?.FirstOrDefault(f => string.Equals(f.LevelName, lvlName, StringComparison.OrdinalIgnoreCase));
                if (flRow == null) continue;

                List<string> lines = new List<string>
                {
                    $"【{lvlName} 步行距離檢討摘要】（建技規 §93 / §95）",
                    $"1. 可居室數：{flRow.HabitableRoomCount} 室（合計 {flRow.HabitableAreaSqm:F2} m²）｜直通梯／出口群組：{flRow.ExitCount} 處",
                    $"2. 最大步行距離：{flRow.MaxWalkingDistM:F2} m <= 法定 {flRow.LimitM:F1} m {(flRow.MaxWalkingDistM <= flRow.LimitM ? "......OK!" : "......NG!")}",
                    $"3. 最大重複步距：{flRow.MaxCommonPathM:F2} m <= 法定 {flRow.CommonLimitM:F1} m {(flRow.MaxCommonPathM <= flRow.CommonLimitM ? "......OK!" : "......NG!")}",
                    $"4. 雙梯分離檢討：實測 {flRow.MaxExitSeparationM:F2} m / 要求 >= {flRow.RequiredSeparationM:F2} m（對角 {flRow.FloorDiagonalM:F1} m）"
                };
                string text = string.Join("\r", lines);

                long vid = vp.Id.GetIdVal();
                TextNote hit = existingNotes.FirstOrDefault(tn =>
                    tn.OwnerViewId.GetIdVal() == vid &&
                    (tn.Text ?? "").IndexOf("步行距離檢討摘要", StringComparison.OrdinalIgnoreCase) >= 0);

                if (hit != null)
                {
                    hit.Text = text;
                }
                else
                {
                    BoundingBoxXYZ cb = vp.CropBox;
                    XYZ pos = cb != null ? new XYZ(cb.Min.X, cb.Min.Y - RevitCompat.MmToFeet(1500), 0) : XYZ.Zero;
                    TextNote.Create(doc, vp.Id, pos, text, new TextNoteOptions { TypeId = txtType.Id });
                }
                synced++;
            }

            logs.Add("[OK] 已同步 " + synced + " 張步距檢討樓層摘要 TextNote。");
        }

        private static void CreateLegendAndSummaryStep(Document doc, EgressAuditResult liveAudit, List<string> logs)
        {
            List<View> views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => !v.IsTemplate).ToList();
            View baseLegend = views.FirstOrDefault(v => v.ViewType == ViewType.Legend);
            ViewFamilyType draftVft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(v => v.ViewFamily == ViewFamily.Drafting);
            TextNoteType txtType = ResolveTextNoteType(doc, 2.5);

            View GetOrCreate(string name)
            {
                View ex = views.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
                if (ex != null) return ex;
                if (baseLegend != null)
                {
                    ElementId id = baseLegend.Duplicate(ViewDuplicateOption.Duplicate);
                    View v = doc.GetElement(id) as View;
                    if (v != null) { v.Name = name; return v; }
                }
                if (draftVft != null)
                {
                    ViewDrafting dv = ViewDrafting.Create(doc, draftVft.Id);
                    dv.Name = name;
                    return dv;
                }
                return null;
            }

            View legend = GetOrCreate("步行距離檢討圖例 標示");
            if (legend != null && txtType != null)
            {
                try { legend.Scale = 100; } catch { }
                string[] items =
                {
                    "1. 綠色實線：步行距離合規 PASS（< 90% 上限）",
                    "2. 橘色實線：步行距離預警 WARNING（90% ~ 100% 上限）",
                    "3. 紅色實線：步行距離超標 BLOCKER（> §93 法定上限）",
                    "4. 紫色虛線：§95 二方向避難重複步行距離段（<= 1/2 上限）"
                };
                for (int i = 0; i < items.Length; i++)
                {
                    TextNote.Create(doc, legend.Id, new XYZ(0, -i * RevitCompat.MmToFeet(1200), 0), items[i], new TextNoteOptions { TypeId = txtType.Id });
                }
            }

            View sumView = GetOrCreate("逃生動線與步行距離法規檢討總表");
            if (sumView != null && txtType != null)
            {
                try { sumView.Scale = 100; } catch { }
                List<string> rows = new List<string>
                {
                    "【逃生動線與步行距離法規檢討總表】",
                    "專案：" + (liveAudit.Meta?.DocumentTitle ?? ""),
                    "規則：" + (liveAudit.Meta?.ProfileName ?? ""),
                    $"最不利步行距離：{liveAudit.Summary?.WorstWalkingDistM:F2} m（{liveAudit.Summary?.WorstRoomLabel}）",
                    $"最大重複步行距離：{liveAudit.Summary?.WorstCommonPathM:F2} m"
                };
                foreach (EgressFloorSummaryRow fl in (liveAudit.FloorSummaries ?? new List<EgressFloorSummaryRow>()))
                {
                    rows.Add($"• {fl.LevelName}：最大步距 {fl.MaxWalkingDistM:F2}m / {fl.LimitM:F0}m｜重複 {fl.MaxCommonPathM:F2}m｜分離 {fl.MaxExitSeparationM:F1}m / {fl.RequiredSeparationM:F1}m [{fl.Status}]");
                }
                TextNote.Create(doc, sumView.Id, XYZ.Zero, RevitCompat.MmToFeet(180), string.Join("\r", rows), new TextNoteOptions { TypeId = txtType.Id });
            }

            logs.Add("[OK] 已建置步距檢討圖例「步行距離檢討圖例 標示」與總表視圖。");
        }

        private static void CreateEgressScheduleStep(Document doc, List<string> logs)
        {
            const string schedName = "步行距離檢討明細表";
            ViewSchedule existing = new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>()
                .FirstOrDefault(vs => string.Equals(vs.Name, schedName, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                logs.Add("[OK] 明細表「" + schedName + "」已存在，略過。");
                return;
            }

            Category potCat = Category.GetCategory(doc, BuiltInCategory.OST_PathOfTravelLines);
            if (potCat == null || !ViewSchedule.IsValidCategoryForSchedule(potCat.Id))
            {
                logs.Add("[WARN] PathOfTravelLines 不支援建立明細表，略過。");
                return;
            }

            ViewSchedule sched = ViewSchedule.CreateSchedule(doc, potCat.Id);
            sched.Name = schedName;
            ScheduleDefinition sd = sched.Definition;
            IList<SchedulableField> avail = sd.GetSchedulableFields();

            foreach (string candidate in new[] { "步距檢討編號", "From Room", "起點房間", "To Room", "終點房間", "Length", "長度", "步距法定上限", "重複步行距離", "避難方向判定" })
            {
                SchedulableField sf = avail.FirstOrDefault(f => string.Equals(f.GetName(doc), candidate, StringComparison.OrdinalIgnoreCase));
                if (sf != null)
                {
                    try { sd.AddField(sf); } catch { }
                }
            }
            logs.Add("[CREATE] 已建立「" + schedName + "」。");
        }
    }
}
