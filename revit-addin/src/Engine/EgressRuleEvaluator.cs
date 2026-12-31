using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EgressPathQA.Models;

namespace EgressPathQA.Engine
{
    public static class EgressRuleEvaluator
    {
        public static EgressAuditResult Evaluate(
            EgressModelSnapshot snap,
            EgressRules rules,
            EgressAuditRunOptions options = null)
        {
            if (snap == null) throw new ArgumentNullException(nameof(snap));
            if (rules == null) rules = new EgressRules();

            EgressRules eff = rules.Clone();
            if (options != null)
            {
                if (options.MaxWalkingDistanceOverrideM.HasValue) eff.Limits.MaxWalkingDistanceM = options.MaxWalkingDistanceOverrideM.Value;
                if (options.HasSprinklerOverride.HasValue) eff.Limits.HasSprinklerSystem = options.HasSprinklerOverride.Value;
            }

            EgressLimitsConfig lim = eff.Limits ?? new EgressLimitsConfig();
            EgressAuditResult result = new EgressAuditResult
            {
                Meta = new EgressAuditMeta
                {
                    DocumentTitle = snap.DocumentTitle ?? "RevitProject",
                    ProfileName = eff.ProfileName ?? "台灣避難步距檢核",
                    GeneratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                }
            };

            void AddIssue(
                string code, string grp, string sev, string article,
                string lvl, string target, string measured, string limit,
                string msg, string sug, long viewId = -1, IEnumerable<long> ids = null,
                string spaceLocation = "", string elementName = "")
            {
                List<long> idList = ids != null ? ids.Where(x => x > 0).Distinct().ToList() : new List<long>();
                string resolvedSpace = !string.IsNullOrWhiteSpace(spaceLocation)
                    ? spaceLocation
                    : (!string.IsNullOrWhiteSpace(lvl) && lvl != "-" ? lvl : "全棟 / 專案模型");
                result.Issues.Add(new EgressIssueItem
                {
                    Code = code,
                    Group = grp,
                    Severity = sev,
                    Track = (code == "EG-06-MISSING-PARAMS" ? "模型整潔" : (grp == "EG-06" ? "製圖標註" : "法規檢討")),
                    CodeArticle = article,
                    Level = lvl ?? "",
                    TargetName = target ?? "",
                    SpaceLocation = resolvedSpace,
                    ElementName = !string.IsNullOrWhiteSpace(elementName) ? elementName : (target ?? ""),
                    ElementIdText = idList.Count > 0 ? string.Join(", ", idList.Take(5)) : "-",
                    MeasuredValue = measured ?? "",
                    LimitValue = limit ?? "",
                    Message = msg,
                    Suggestion = sug,
                    ViewId = viewId,
                    ElementIds = idList
                });
            }

            if (snap.MissingSharedParams != null && snap.MissingSharedParams.Count > 0)
            {
                AddIssue("EG-06-MISSING-PARAMS", "EG-06", "INFO", "共用參數規範",
                    "-", "步距參數", "缺 " + snap.MissingSharedParams.Count + " 項", "4 項標準參數",
                    "尚未綁定逃生步距共用參數：" + string.Join("、", snap.MissingSharedParams) + "。",
                    "執行「步距檢討圖 一鍵生成」即可自動綁定標準參數。");
            }

            List<EgressFloorSnapshot> targetFloors = (snap.Floors ?? new List<EgressFloorSnapshot>())
                .Where(f => options?.SelectedLevelId == null || options.SelectedLevelId <= 0 || f.LevelId == options.SelectedLevelId.Value)
                .OrderBy(f => f.ElevationM)
                .ToList();

            foreach (EgressFloorSnapshot floor in targetFloors)
            {
                string lvl = string.IsNullOrWhiteSpace(floor.LevelName) ? "未指定樓層" : floor.LevelName.Trim();
                long viewId = floor.EgressViewId;
                List<EgressRoomSnapshot> habitableRooms = (floor.Rooms ?? new List<EgressRoomSnapshot>()).Where(r => r.IsHabitable).ToList();
                List<EgressExitTarget> exits = floor.Exits ?? new List<EgressExitTarget>();

                if (habitableRooms.Count == 0 && exits.Count == 0) continue;

                // Smoke lobby check (EG-05)
                foreach (EgressRoomSnapshot lobby in (floor.Rooms ?? new List<EgressRoomSnapshot>()).Where(r => r.IsSmokeLobby))
                {
                    double reqSqm = lobby.IsCombinedSmokeLobby ? lim.MinCombinedSmokeLobbyAreaSqm : lim.MinSmokeLobbyAreaSqm;
                    if (lobby.AreaSqm < reqSqm - 0.01)
                    {
                        AddIssue("EG-05-SMOKELOBBY-SMALL", "EG-05", "BLOCKER", "建技規 §97・§107",
                            lvl, lobby.Name,
                            lobby.AreaSqm.ToString("F2", CultureInfo.InvariantCulture) + " m²",
                            ">= " + reqSqm.ToString("F1", CultureInfo.InvariantCulture) + " m²",
                            "排煙室「" + lobby.Name + "」面積不足法定最低面積（一般 4 m²／兼緊急昇降機 10 m²）。",
                            "請擴大排煙室淨空間至法定面積以上。", viewId, new[] { lobby.ElementId },
                            lvl + " " + lobby.Name, "排煙室「" + lobby.Name + "」");
                    }
                }

                // Door swing & width check (EG-04)
                foreach (EgressDoorSnapshot door in (floor.Doors ?? new List<EgressDoorSnapshot>()).Where(d => d.IsExitDoor))
                {
                    string dLabel = string.IsNullOrWhiteSpace(door.Mark) ? door.Name : (door.Mark + " " + door.Name);
                    string dSpace = BuildDoorSpaceText(lvl, door.FromRoomName, door.ToRoomName);
                    bool swingOk = true;
                    string swingTxt = "符合避難方向";

                    if (door.EscapeVectorUnitXY != null && door.EscapeVectorUnitXY.Length >= 2 &&
                        (Math.Abs(door.EscapeVectorUnitXY[0]) > 1e-4 || Math.Abs(door.EscapeVectorUnitXY[1]) > 1e-4) &&
                        door.FacingUnitXY != null && door.FacingUnitXY.Length >= 2)
                    {
                        double dot = door.FacingUnitXY[0] * door.EscapeVectorUnitXY[0] + door.FacingUnitXY[1] * door.EscapeVectorUnitXY[1];
                        if (dot < -0.15)
                        {
                            swingOk = false;
                            swingTxt = "疑逆避難方向開啟 (點積=" + dot.ToString("F2", CultureInfo.InvariantCulture) + ")";
                            AddIssue("EG-04-DOOR-SWING-WRONG", "EG-04", "BLOCKER", "建技規 §97・§90",
                                lvl, dLabel, "逆向開啟", "應朝避難方向外推開啟",
                                "避難／安全梯門「" + dLabel + "」開啟方向疑似逆向（未朝向樓梯間／排煙室／室外開啟）。",
                                "請選取該門按空白鍵或 Flip 翻轉朝向避難方向（若採自訂反向族群請人工複核開啟弧線）。", viewId, new[] { door.ElementId },
                                dSpace, "門 " + dLabel);
                        }
                    }
                    else
                    {
                        swingTxt = "無相鄰 Room 向量 (待人工確認)";
                    }

                    bool widthOk = door.WidthCm >= lim.MinExitDoorWidthCm - 0.1;
                    if (!widthOk)
                    {
                        string wSev = door.WidthCm < 75.0 ? "BLOCKER" : "WARNING";
                        AddIssue("EG-04-DOOR-WIDTH-SMALL", "EG-04", wSev, "建技規 §90・§167",
                            lvl, dLabel,
                            door.WidthCm.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                            ">= " + lim.MinExitDoorWidthCm.ToString("F0", CultureInfo.InvariantCulture) + " cm",
                            "避難出口／安全梯門「" + dLabel + "」寬度低於門檻。",
                            "建議加寬安全梯／出口門扇淨寬。", viewId, new[] { door.ElementId },
                            dSpace, "門 " + dLabel);
                    }

                    result.DoorChecks.Add(new EgressDoorCheckRow
                    {
                        ElementId = door.ElementId,
                        ViewId = viewId,
                        LevelName = lvl,
                        DoorLabel = dLabel,
                        SpaceLocation = dSpace,
                        Kind = door.IsExteriorDoor ? "避難層出口門" : (door.IsStairDoor ? "安全梯/排煙室門" : "避難門"),
                        WidthCm = Math.Round(door.WidthCm, 1),
                        MinWidthCm = lim.MinExitDoorWidthCm,
                        SwingDirectionOk = swingOk,
                        SwingText = swingTxt,
                        Status = !swingOk ? "BLOCKER" : (!widthOk ? "WARNING" : "PASS")
                    });
                }

                // Evacuation floor total exit width check (EG-05 / §90-1)
                double habAreaSum = habitableRooms.Sum(r => r.AreaSqm);
                if (eff.IsEvacuationFloor(lvl) && habAreaSum > 0.01)
                {
                    double totalExitWidthCm = (floor.Doors ?? new List<EgressDoorSnapshot>())
                        .Where(d => d.IsExteriorDoor || d.IsExitDoor)
                        .Sum(d => d.WidthCm);
                    double reqExitWidthCm = Math.Round((habAreaSum / 100.0) * lim.ExitWidthCmPer100Sqm, 1);
                    if (totalExitWidthCm > 0 && totalExitWidthCm < reqExitWidthCm)
                    {
                        AddIssue("EG-05-EVAC-FLOOR-EXIT-WIDTH", "EG-05", "WARNING", "建技規 §90-1",
                            lvl, lvl + " 避難層出口總寬",
                            totalExitWidthCm.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                            ">= " + reqExitWidthCm.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                            "避難層統計出口門總寬度低於居室面積推算需求（依 §90-1 基準檢討）。",
                            "請確認主要出入口大門皆已納入統計並滿足法定總寬度。", viewId);
                    }
                }

                // Floor diagonal & exit group separation (§95)
                List<double[]> allPts = new List<double[]>();
                foreach (EgressRoomSnapshot rm in (floor.Rooms ?? new List<EgressRoomSnapshot>()))
                {
                    if (rm.CentroidMm != null) allPts.Add(rm.CentroidMm);
                    if (rm.BoundaryPointsMm != null) allPts.AddRange(rm.BoundaryPointsMm);
                }
                foreach (EgressWallSegment w in (floor.Walls ?? new List<EgressWallSegment>()))
                {
                    if (w.StartMm != null) allPts.Add(w.StartMm);
                    if (w.EndMm != null) allPts.Add(w.EndMm);
                }
                double floorDiagM = 0.0;
                if (allPts.Count >= 2)
                {
                    double minX = allPts.Min(p => p[0]), maxX = allPts.Max(p => p[0]);
                    double minY = allPts.Min(p => p[1]), maxY = allPts.Max(p => p[1]);
                    floorDiagM = Math.Round(Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY)) / 1000.0, 2);
                }

                Dictionary<string, List<EgressExitTarget>> exitGroups = new Dictionary<string, List<EgressExitTarget>>(StringComparer.OrdinalIgnoreCase);
                foreach (EgressExitTarget ex in exits)
                {
                    string gk = string.IsNullOrWhiteSpace(ex.GroupKey) ? ex.Name : ex.GroupKey.Trim();
                    if (!exitGroups.TryGetValue(gk, out List<EgressExitTarget> lst))
                    {
                        lst = new List<EgressExitTarget>();
                        exitGroups[gk] = lst;
                    }
                    lst.Add(ex);
                }

                int distinctExitCount = exitGroups.Count;
                int? floorNum = EgressRules.ParseFloorNumber(lvl);
                bool needTwoExits = habitableRooms.Count > 0 &&
                                    (habAreaSum > lim.RequireTwoExitsAboveAreaSqm ||
                                     (floorNum.HasValue && floorNum.Value >= lim.RequireTwoExitsAboveFloor));

                if (habitableRooms.Count > 0 && distinctExitCount == 0)
                {
                    AddIssue("EG-01-NO-EXITS", "EG-01", "BLOCKER", "建技規 §93・§95",
                        lvl, lvl + " 直通梯/出口", "0 處", ">= 1 處",
                        "樓層「" + lvl + "」有居室但未偵測到任何安全梯／直通梯／避難出口目標，無法計算步距。",
                        "請檢查安全梯門命名或樓梯元件是否位於此樓層。", viewId);
                }
                else if (needTwoExits && distinctExitCount < 2)
                {
                    AddIssue("EG-01-NEED-TWO-EXITS", "EG-01", "BLOCKER", "建技規 §95",
                        lvl, lvl + " 直通樓梯數", distinctExitCount + " 座", ">= 2 座",
                        "樓層「" + lvl + "」居室面積合計 " + habAreaSum.ToString("F1", CultureInfo.InvariantCulture) + " m²（或樓層 >= " + lim.RequireTwoExitsAboveFloor + "F），依法應設 2 座以上直通樓梯。",
                        "請補設第二方向直通安全梯或確認樓梯出口識別關鍵字。", viewId);
                }

                // Exit separation distance between distinct exit groups
                double maxExitSepM = 0.0;
                double sepRatio = lim.HasSprinklerSystem ? lim.ExitSeparationRatioSprinkler : lim.ExitSeparationRatioNoSprinkler;
                double reqSepM = Math.Round(floorDiagM * sepRatio, 2);
                if (distinctExitCount >= 2)
                {
                    List<double[]> groupCenters = exitGroups.Values
                        .Select(g => new[] { g.Average(x => x.PointMm[0]), g.Average(x => x.PointMm[1]) })
                        .ToList();
                    for (int i = 0; i < groupCenters.Count; i++)
                    {
                        for (int j = i + 1; j < groupCenters.Count; j++)
                        {
                            double d = Math.Sqrt(Math.Pow(groupCenters[i][0] - groupCenters[j][0], 2) + Math.Pow(groupCenters[i][1] - groupCenters[j][1], 2)) / 1000.0;
                            if (d > maxExitSepM) maxExitSepM = d;
                        }
                    }
                    maxExitSepM = Math.Round(maxExitSepM, 2);

                    if (reqSepM > 0.5 && maxExitSepM < reqSepM - 0.05)
                    {
                        AddIssue("EG-03-EXIT-SEPARATION", "EG-03", "WARNING", "建技規 §95",
                            lvl, lvl + " 雙安全梯分離距",
                            maxExitSepM.ToString("F2", CultureInfo.InvariantCulture) + " m",
                            ">= " + reqSepM.ToString("F2", CultureInfo.InvariantCulture) + " m (" + (lim.HasSprinklerSystem ? "撒水 1/3" : "對角 1/2") + ")",
                            "兩座直通梯水平分離距離僅 " + maxExitSepM.ToString("F2", CultureInfo.InvariantCulture) + " m，低於樓層最大對角線比例門檻。",
                            "請檢討將兩座安全梯對向分散配置或確認自動撒水系統 1/3 適用條件。", viewId);
                    }
                }

                // Route A* paths from each habitable room's worst-case corner
                OccupancyGrid2D grid = EgressGridRouter.BuildGrid(floor);
                bool strictLimit = EgressRules.IsBasementLevel(lvl) || floor.IsWindowless;
                double limitM = strictLimit ? lim.WindowlessOrBasementLimitM : lim.MaxWalkingDistanceM;
                double commonLimitM = Math.Round(limitM * lim.CommonPathRatio, 2);

                double floorMaxWalk = 0.0;
                double floorMaxCommon = 0.0;
                int roomSeq = 0;

                foreach (EgressRoomSnapshot room in habitableRooms)
                {
                    roomSeq++;
                    string rLabel = string.IsNullOrWhiteSpace(room.Number) ? room.Name : (room.Number + " " + room.Name);
                    string pathCode = "E-" + AreaToken(lvl) + "-" + roomSeq.ToString("D2", CultureInfo.InvariantCulture);

                    if (exits.Count == 0)
                    {
                        result.RoomPaths.Add(new EgressRoomPathResult
                        {
                            LevelName = lvl, LevelId = floor.LevelId, ViewId = viewId, RoomId = room.ElementId,
                            RoomLabel = rLabel, RoomAreaSqm = Math.Round(room.AreaSqm, 2), PathCode = pathCode,
                            StartPointMm = room.CentroidMm, LimitM = limitM, CommonLimitM = commonLimitM,
                            Reachable = false, Status = "BLOCKER"
                        });
                        continue;
                    }

                    double[] startMm = EgressGridRouter.SelectWorstCaseRoomStart(grid, room, exits);

                    // Best route per distinct exit group
                    List<(string groupKey, EgressExitTarget exit, RouteQueryResult route)> groupRoutes = new List<(string, EgressExitTarget, RouteQueryResult)>();
                    foreach (KeyValuePair<string, List<EgressExitTarget>> kv in exitGroups)
                    {
                        EgressExitTarget bestEx = null;
                        RouteQueryResult bestRoute = null;
                        foreach (EgressExitTarget ex in kv.Value)
                        {
                            RouteQueryResult rq = EgressGridRouter.FindShortestPath(grid, startMm, ex.PointMm);
                            if (rq.Reachable && (bestRoute == null || rq.DistanceM < bestRoute.DistanceM))
                            {
                                bestRoute = rq;
                                bestEx = ex;
                            }
                        }
                        if (bestRoute != null && bestEx != null)
                        {
                            groupRoutes.Add((kv.Key, bestEx, bestRoute));
                        }
                    }

                    groupRoutes = groupRoutes.OrderBy(x => x.route.DistanceM).ToList();

                    if (groupRoutes.Count == 0)
                    {
                        AddIssue("EG-01-ROOM-UNREACHABLE", "EG-01", "BLOCKER", "動線連通檢查",
                            lvl, rLabel, "無法抵達任何出口", "須可通達直通梯",
                            "居室「" + rLabel + "」無法在樓層平面找到可通達任何安全梯／出口之開門路徑（可能門被封閉或未開門）。",
                            "請檢查該房間及其沿線隔間牆是否確實放置門扇元件。", viewId, new[] { room.ElementId },
                            lvl + " " + rLabel, "房間「" + rLabel + "」");

                        result.RoomPaths.Add(new EgressRoomPathResult
                        {
                            LevelName = lvl, LevelId = floor.LevelId, ViewId = viewId, RoomId = room.ElementId,
                            RoomLabel = rLabel, RoomAreaSqm = Math.Round(room.AreaSqm, 2), PathCode = pathCode,
                            StartPointMm = startMm, LimitM = limitM, CommonLimitM = commonLimitM,
                            Reachable = false, Status = "BLOCKER"
                        });
                        continue;
                    }

                    var first = groupRoutes[0];
                    var second = groupRoutes.Count > 1 ? groupRoutes[1] : (groupKey: "", exit: null, route: null);
                    double distA = first.route.DistanceM;
                    double distB = second.route != null ? second.route.DistanceM : 0.0;
                    double utilPct = limitM > 0 ? Math.Round(distA / limitM * 100.0, 1) : 0.0;

                    double commonM = 0.0;
                    List<double[]> commonPts = new List<double[]>();
                    if (second.route != null)
                    {
                        var cp = EgressGridRouter.ComputeCommonPath(first.route.WaypointsMm, second.route.WaypointsMm);
                        commonM = cp.commonPathM;
                        commonPts = cp.commonPolylineMm;
                    }
                    else if (needTwoExits && distinctExitCount >= 2)
                    {
                        // Only 1 exit reachable even though 2 exits exist -> dead-end corridor beyond limit!
                        commonM = distA;
                        commonPts = first.route.WaypointsMm;
                    }

                    if (distA > floorMaxWalk) floorMaxWalk = distA;
                    if (commonM > floorMaxCommon) floorMaxCommon = commonM;

                    string rStatus = "PASS";
                    if (distA > limitM + 0.01)
                    {
                        rStatus = "BLOCKER";
                        AddIssue("EG-02-WALKING-EXCEEDED", "EG-02", "BLOCKER", "建技規 §93",
                            lvl, pathCode + " " + rLabel,
                            distA.ToString("F2", CultureInfo.InvariantCulture) + " m (" + utilPct.ToString("F0", CultureInfo.InvariantCulture) + "%)",
                            "<= " + limitM.ToString("F1", CultureInfo.InvariantCulture) + " m",
                            "居室「" + rLabel + "」最遠點至最近出口（" + first.exit.Name + "）步行距離 " + distA.ToString("F2", CultureInfo.InvariantCulture) + " m 超過法定上限！",
                            "請增設直通安全梯、調整門位或縮短走廊死端距離。", viewId, new[] { room.ElementId, first.exit.ExitId },
                            lvl + " " + rLabel, "房間「" + rLabel + "」→ 出口「" + first.exit.Name + "」");
                    }
                    else if (utilPct >= lim.WarningUtilizationPct)
                    {
                        rStatus = "WARNING";
                        AddIssue("EG-02-WALKING-NEAR-LIMIT", "EG-02", "WARNING", "建技規 §93",
                            lvl, pathCode + " " + rLabel,
                            distA.ToString("F2", CultureInfo.InvariantCulture) + " m (" + utilPct.ToString("F0", CultureInfo.InvariantCulture) + "%)",
                            "<= " + limitM.ToString("F1", CultureInfo.InvariantCulture) + " m",
                            "居室「" + rLabel + "」步行距離已達法定上限之 " + utilPct.ToString("F1", CultureInfo.InvariantCulture) + "%。",
                            "建議預留室內隔間調整或家具繞行餘裕。", viewId, new[] { room.ElementId },
                            lvl + " " + rLabel, "房間「" + rLabel + "」");
                    }

                    if (needTwoExits && commonM > commonLimitM + 0.01)
                    {
                        rStatus = "BLOCKER";
                        AddIssue("EG-03-COMMON-PATH-EXCEEDED", "EG-03", "BLOCKER", "建技規 §95",
                            lvl, pathCode + " " + rLabel,
                            commonM.ToString("F2", CultureInfo.InvariantCulture) + " m",
                            "<= " + commonLimitM.ToString("F1", CultureInfo.InvariantCulture) + " m (1/2)",
                            "居室「" + rLabel + "」二方向避難重複步行距離（" + commonM.ToString("F2", CultureInfo.InvariantCulture) + " m）超過法定步距上限之 1/2！",
                            "請於重複段末端前開設第二方向逃生門或調整梯廳位置。", viewId, new[] { room.ElementId },
                            lvl + " " + rLabel, "房間「" + rLabel + "」");
                    }

                    result.RoomPaths.Add(new EgressRoomPathResult
                    {
                        LevelName = lvl,
                        LevelId = floor.LevelId,
                        ViewId = viewId,
                        RoomId = room.ElementId,
                        RoomLabel = rLabel,
                        RoomAreaSqm = Math.Round(room.AreaSqm, 2),
                        PathCode = pathCode,
                        StartPointMm = startMm,
                        NearestExitName = first.exit.Name,
                        NearestExitPointMm = first.exit.PointMm,
                        DistanceAM = distA,
                        WaypointsAMm = first.route.WaypointsMm,
                        SecondExitName = second.exit != null ? second.exit.Name : "-",
                        DistanceBM = distB,
                        WaypointsBMm = second.route != null ? second.route.WaypointsMm : new List<double[]>(),
                        CommonPathM = commonM,
                        CommonPathWaypointsMm = commonPts,
                        LimitM = limitM,
                        CommonLimitM = commonLimitM,
                        UtilizationPct = utilPct,
                        Reachable = true,
                        Status = rStatus
                    });
                }

                // Missing dedicated egress drawing check (EG-06)
                if (habitableRooms.Count > 0 && (!floor.HasDedicatedEgressView || floor.ExistingPathOfTravelCount == 0))
                {
                    AddIssue("EG-06-MISSING-EGRESS-DRAWING", "EG-06", "INFO", "步距檢討圖面",
                        lvl, lvl + " 步行距離檢討平面",
                        floor.HasDedicatedEgressView ? "尚無 PathOfTravel 線" : "尚未建圖", "應含步行距離路徑與標記",
                        "樓層「" + lvl + "」尚未產出正式「步行距離檢討」平面與路徑線。",
                        "可使用「步距檢討圖 一鍵生成」精靈直接建立檢討平面與原生 PathOfTravel。", viewId);
                }

                string floorStat = result.RoomPaths.Any(rp => rp.LevelId == floor.LevelId && rp.Status == "BLOCKER") ||
                                   (needTwoExits && distinctExitCount < 2)
                    ? "BLOCKER"
                    : (result.RoomPaths.Any(rp => rp.LevelId == floor.LevelId && rp.Status == "WARNING") ? "WARNING" : "PASS");

                result.FloorSummaries.Add(new EgressFloorSummaryRow
                {
                    LevelName = lvl,
                    HabitableRoomCount = habitableRooms.Count,
                    HabitableAreaSqm = Math.Round(habAreaSum, 2),
                    ExitCount = distinctExitCount,
                    RequireTwoExits = needTwoExits,
                    FloorDiagonalM = floorDiagM,
                    MaxExitSeparationM = maxExitSepM,
                    RequiredSeparationM = reqSepM,
                    MaxWalkingDistM = floorMaxWalk,
                    LimitM = limitM,
                    MaxCommonPathM = floorMaxCommon,
                    CommonLimitM = commonLimitM,
                    Status = floorStat
                });
            }

            EgressRoomPathResult worstPath = result.RoomPaths.Where(r => r.Reachable).OrderByDescending(r => r.DistanceAM).FirstOrDefault();
            result.Summary = new EgressAuditSummary
            {
                FloorCount = result.FloorSummaries.Count,
                RoomPathCount = result.RoomPaths.Count,
                WorstWalkingDistM = worstPath != null ? worstPath.DistanceAM : 0.0,
                WorstRoomLabel = worstPath != null ? (worstPath.LevelName + " " + worstPath.RoomLabel) : "-",
                WorstCommonPathM = result.RoomPaths.Count > 0 ? result.RoomPaths.Max(r => r.CommonPathM) : 0.0,
                ExitDoorCount = result.DoorChecks.Count,
                WrongSwingDoorCount = result.DoorChecks.Count(d => !d.SwingDirectionOk),
                BlockerCount = result.Issues.Count(i => i.Severity == "BLOCKER"),
                WarningCount = result.Issues.Count(i => i.Severity == "WARNING"),
                InfoCount = result.Issues.Count(i => i.Severity == "INFO")
            };

            return result;
        }

        private static string AreaToken(string levelName)
        {
            return levelName.Replace(" ", "");
        }

        private static string BuildDoorSpaceText(string lvl, string fromRoom, string toRoom)
        {
            string f = (fromRoom ?? "").Trim();
            string t = (toRoom ?? "").Trim();
            if (!string.IsNullOrEmpty(f) && !string.IsNullOrEmpty(t) && !string.Equals(f, t, StringComparison.OrdinalIgnoreCase))
                return $"{lvl} {f} ↔ {t}".Trim();
            if (!string.IsNullOrEmpty(f)) return $"{lvl} {f}".Trim();
            if (!string.IsNullOrEmpty(t)) return $"{lvl} {t}".Trim();
            return $"{lvl}（待確認相鄰房間）".Trim();
        }
    }
}
