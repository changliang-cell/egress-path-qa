using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Analysis;
using Autodesk.Revit.DB.Architecture;
using EgressPathQA.Models;

namespace EgressPathQA.Engine
{
    public static class EgressAuditEngine
    {
        internal static bool IsParamBound(Document doc, string paramName, Category cat)
        {
            if (doc == null || cat == null || string.IsNullOrWhiteSpace(paramName)) return false;
            DefinitionBindingMapIterator it = doc.ParameterBindings.ForwardIterator();
            it.Reset();
            while (it.MoveNext())
            {
                Definition d = it.Key;
                if (d == null || !string.Equals(d.Name, paramName, StringComparison.OrdinalIgnoreCase)) continue;
                ElementBinding eb = it.Current as ElementBinding;
                if (eb != null && eb.Categories != null && eb.Categories.Contains(cat)) return true;
            }
            return false;
        }

        private static string CleanRoomOnlyName(Room r)
        {
            if (r == null) return "";
            string nm = r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString()?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(nm)) nm = (r.Name ?? "").Trim();
            string num = (r.Number ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(num) && nm.EndsWith(" " + num, StringComparison.OrdinalIgnoreCase))
            {
                string trimmed = nm.Substring(0, nm.Length - num.Length - 1).Trim();
                if (!string.IsNullOrWhiteSpace(trimmed)) nm = trimmed;
            }
            return nm;
        }

        private static double ResolveDoorWidthCm(FamilyInstance door)
        {
            Parameter p = door.get_Parameter(BuiltInParameter.DOOR_WIDTH) ?? door.Symbol?.get_Parameter(BuiltInParameter.DOOR_WIDTH);
            if (p != null && p.AsDouble() > 0.01) return Math.Round(RevitCompat.FeetToCm(p.AsDouble()), 1);
            foreach (string nm in new[] { "Width", "寬度", "門寬", "淨寬" })
            {
                Parameter lp = door.LookupParameter(nm) ?? door.Symbol?.LookupParameter(nm);
                if (lp != null && lp.StorageType == StorageType.Double && lp.AsDouble() > 0.01)
                {
                    return Math.Round(RevitCompat.FeetToCm(lp.AsDouble()), 1);
                }
            }
            return 90.0;
        }

        public static EgressModelSnapshot CollectSnapshot(Document doc, EgressRules rules)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new EgressRules();
            EgressKeywordsConfig kw = rules.Keywords ?? new EgressKeywordsConfig();
            string viewPrefix = rules.DrawingStandards?.EgressViewPrefix ?? "步行距離檢討 ";

            EgressModelSnapshot snap = new EgressModelSnapshot
            {
                DocumentTitle = doc.Title ?? "RevitProject"
            };

            Category potCat = Category.GetCategory(doc, BuiltInCategory.OST_PathOfTravelLines);
            foreach (string req in new[] { "步距檢討編號", "步距法定上限", "避難方向判定", "重複步行距離" })
            {
                if (!IsParamBound(doc, req, potCat)) snap.MissingSharedParams.Add(req);
            }

            List<Level> levels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();

            List<ViewPlan> floorPlans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.FloorPlan)
                .ToList();

            Dictionary<long, int> potCountByView = new Dictionary<long, int>();
            foreach (PathOfTravel pot in new FilteredElementCollector(doc).OfClass(typeof(PathOfTravel)).Cast<PathOfTravel>())
            {
                long vid = pot.OwnerViewId.GetIdVal();
                potCountByView[vid] = (potCountByView.TryGetValue(vid, out int c) ? c : 0) + 1;
            }

            List<Wall> allWalls = new FilteredElementCollector(doc)
                .OfClass(typeof(Wall))
                .WhereElementIsNotElementType()
                .Cast<Wall>()
                .ToList();

            List<FamilyInstance> allDoors = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Doors)
                .WhereElementIsNotElementType()
                .OfType<FamilyInstance>()
                .ToList();

            List<Room> allRooms = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Rooms)
                .WhereElementIsNotElementType()
                .OfType<Room>()
                .Where(r => r.Location != null && r.Area > 0.0)
                .ToList();

            List<Stairs> allStairs = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Stairs)
                .WhereElementIsNotElementType()
                .OfType<Stairs>()
                .ToList();

            SpatialElementBoundaryOptions bOpts = new SpatialElementBoundaryOptions
            {
                SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish
            };

            foreach (Level lv in levels)
            {
                long lid = lv.Id.GetIdVal();
                ViewPlan dedicatedView = floorPlans.FirstOrDefault(vp =>
                    vp.GenLevel != null && vp.GenLevel.Id.GetIdVal() == lid &&
                    (vp.Name ?? "").IndexOf(viewPrefix.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
                ViewPlan fallbackView = floorPlans.FirstOrDefault(vp => vp.GenLevel != null && vp.GenLevel.Id.GetIdVal() == lid);
                ViewPlan useView = dedicatedView ?? fallbackView;

                EgressFloorSnapshot fl = new EgressFloorSnapshot
                {
                    LevelId = lid,
                    LevelName = lv.Name ?? ("Level " + lid),
                    ElevationM = Math.Round(RevitCompat.FeetToMm(lv.Elevation) / 1000.0, 2),
                    HasDedicatedEgressView = dedicatedView != null,
                    EgressViewId = useView != null ? useView.Id.GetIdVal() : -1,
                    ExistingPathOfTravelCount = dedicatedView != null && potCountByView.TryGetValue(dedicatedView.Id.GetIdVal(), out int pc) ? pc : 0
                };

                // Walls on level
                foreach (Wall w in allWalls)
                {
                    if (w.LevelId == null || w.LevelId.GetIdVal() != lid) continue;
                    LocationCurve lc = w.Location as LocationCurve;
                    if (lc?.Curve == null) continue;
                    XYZ p0 = lc.Curve.GetEndPoint(0);
                    XYZ p1 = lc.Curve.GetEndPoint(1);
                    fl.Walls.Add(new EgressWallSegment
                    {
                        StartMm = new[] { RevitCompat.FeetToMm(p0.X), RevitCompat.FeetToMm(p0.Y) },
                        EndMm = new[] { RevitCompat.FeetToMm(p1.X), RevitCompat.FeetToMm(p1.Y) }
                    });
                }

                // Rooms on level
                Dictionary<long, double[]> roomCentroidById = new Dictionary<long, double[]>();
                List<EgressRoomSnapshot> stairOrLobbyRooms = new List<EgressRoomSnapshot>();

                foreach (Room r in allRooms)
                {
                    if (r.LevelId == null || r.LevelId.GetIdVal() != lid) continue;
                    string rName = CleanRoomOnlyName(r);
                    string rNum = r.Number ?? "";
                    double areaSqm = Math.Round(RevitCompat.SqFtToSqm(r.Area), 2);
                    LocationPoint lp = r.Location as LocationPoint;
                    double[] centroidMm = lp != null
                        ? new[] { RevitCompat.FeetToMm(lp.Point.X), RevitCompat.FeetToMm(lp.Point.Y) }
                        : new[] { 0.0, 0.0 };

                    List<double[]> bPts = new List<double[]>();
                    try
                    {
                        IList<IList<BoundarySegment>> loops = r.GetBoundarySegments(bOpts);
                        if (loops != null && loops.Count > 0)
                        {
                            foreach (BoundarySegment seg in loops[0])
                            {
                                XYZ ep = seg.GetCurve()?.GetEndPoint(0);
                                if (ep != null) bPts.Add(new[] { RevitCompat.FeetToMm(ep.X), RevitCompat.FeetToMm(ep.Y) });
                            }
                        }
                    }
                    catch { }

                    bool isSmoke = rules.ContainsKeyword(rName, kw.SmokeLobbyKeywords);
                    bool isComb = isSmoke && rules.ContainsKeyword(rName, kw.CombinedSmokeLobbyKeywords);
                    bool isStairRm = rules.ContainsKeyword(rName, kw.StairExitKeywords);
                    bool isExcluded = isSmoke || isStairRm || rules.ContainsKeyword(rName, kw.NonHabitableExcludeKeywords);
                    bool isHabitable = !isExcluded && (rules.ContainsKeyword(rName, kw.HabitableRoomKeywords) || areaSqm >= 4.0);

                    EgressRoomSnapshot rs = new EgressRoomSnapshot
                    {
                        ElementId = r.Id.GetIdVal(),
                        Name = rName,
                        Number = rNum,
                        AreaSqm = areaSqm,
                        CentroidMm = centroidMm,
                        BoundaryPointsMm = bPts,
                        IsHabitable = isHabitable,
                        IsSmokeLobby = isSmoke,
                        IsCombinedSmokeLobby = isComb,
                        IsStairwell = isStairRm
                    };
                    fl.Rooms.Add(rs);
                    roomCentroidById[rs.ElementId] = centroidMm;
                    if (isStairRm || isSmoke) stairOrLobbyRooms.Add(rs);
                }

                // Building centroid for exterior door outward direction fallback
                double bldgCx = fl.Rooms.Count > 0 ? fl.Rooms.Average(x => x.CentroidMm[0]) : 0.0;
                double bldgCy = fl.Rooms.Count > 0 ? fl.Rooms.Average(x => x.CentroidMm[1]) : 0.0;

                // Doors on level
                foreach (FamilyInstance door in allDoors)
                {
                    if (door.LevelId == null || door.LevelId.GetIdVal() != lid) continue;
                    LocationPoint dlp = door.Location as LocationPoint;
                    if (dlp == null) continue;
                    double[] dCenter = { RevitCompat.FeetToMm(dlp.Point.X), RevitCompat.FeetToMm(dlp.Point.Y) };
                    double wCm = ResolveDoorWidthCm(door);

                    Room fromR = null, toR = null;
                    try { fromR = door.FromRoom; toR = door.ToRoom; } catch { }
                    string fromNm = CleanRoomOnlyName(fromR);
                    string toNm = CleanRoomOnlyName(toR);

                    bool fromIsStairOrLobby = rules.ContainsKeyword(fromNm, kw.StairExitKeywords) || rules.ContainsKeyword(fromNm, kw.SmokeLobbyKeywords);
                    bool toIsStairOrLobby = rules.ContainsKeyword(toNm, kw.StairExitKeywords) || rules.ContainsKeyword(toNm, kw.SmokeLobbyKeywords);
                    bool isExterior = rules.ContainsKeyword((door.Name ?? "") + " " + (door.Symbol?.FamilyName ?? ""), kw.ExteriorExitKeywords) ||
                                      (rules.IsEvacuationFloor(fl.LevelName) && ((fromR != null && toR == null) || (toR != null && fromR == null)));
                    bool isStairDoor = fromIsStairOrLobby || toIsStairOrLobby ||
                                       rules.ContainsKeyword((door.Name ?? "") + " " + (door.Symbol?.FamilyName ?? ""), kw.StairExitKeywords);
                    bool isExitDoor = isStairDoor || isExterior;

                    double[] escVec = { 0.0, 0.0 };
                    if (toIsStairOrLobby && !fromIsStairOrLobby && toR != null && roomCentroidById.TryGetValue(toR.Id.GetIdVal(), out double[] tc))
                    {
                        escVec = Normalize(tc[0] - dCenter[0], tc[1] - dCenter[1]);
                    }
                    else if (fromIsStairOrLobby && !toIsStairOrLobby && fromR != null && roomCentroidById.TryGetValue(fromR.Id.GetIdVal(), out double[] fc))
                    {
                        escVec = Normalize(fc[0] - dCenter[0], fc[1] - dCenter[1]);
                    }
                    else if (isExterior)
                    {
                        escVec = Normalize(dCenter[0] - bldgCx, dCenter[1] - bldgCy);
                    }

                    XYZ fOri = door.FacingOrientation ?? XYZ.BasisY;
                    double[] facingXY = Normalize(fOri.X, fOri.Y);
                    string mark = door.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";

                    string grpKey = isExterior
                        ? ("EXT-" + door.Id.GetIdVal())
                        : (toIsStairOrLobby ? ("STAIR-" + toNm) : (fromIsStairOrLobby ? ("STAIR-" + fromNm) : ("DOOR-" + door.Id.GetIdVal())));

                    fl.Doors.Add(new EgressDoorSnapshot
                    {
                        ElementId = door.Id.GetIdVal(),
                        Name = (door.Symbol?.FamilyName ?? "") + " " + (door.Name ?? ""),
                        Mark = mark,
                        CenterMm = dCenter,
                        WidthCm = wCm,
                        FacingUnitXY = facingXY,
                        EscapeVectorUnitXY = escVec,
                        IsExitDoor = isExitDoor,
                        IsStairDoor = isStairDoor,
                        IsExteriorDoor = isExterior,
                        FromRoomName = fromNm,
                        ToRoomName = toNm,
                        ExitGroupKey = grpKey
                    });

                    if (isExitDoor)
                    {
                        fl.Exits.Add(new EgressExitTarget
                        {
                            ExitId = door.Id.GetIdVal(),
                            GroupKey = grpKey,
                            Name = isExterior ? ("逃生出口 " + mark).Trim() : ((toIsStairOrLobby ? toNm : fromNm) + " 門" + mark).Trim(),
                            PointMm = dCenter,
                            WidthCm = wCm,
                            Kind = isExterior ? "EXTERIOR" : "STAIR"
                        });
                    }
                }

                // Fallback exits from Stairs elements if no stair doors detected on this level
                if (fl.Exits.Count == 0)
                {
                    foreach (Stairs st in allStairs)
                    {
                        BoundingBoxXYZ bb = st.get_BoundingBox(null);
                        if (bb == null) continue;
                        if (bb.Min.Z - 2.0 <= lv.Elevation && bb.Max.Z + 2.0 >= lv.Elevation)
                        {
                            XYZ mid = (bb.Min + bb.Max) * 0.5;
                            fl.Exits.Add(new EgressExitTarget
                            {
                                ExitId = st.Id.GetIdVal(),
                                GroupKey = "STAIR-EL-" + st.Id.GetIdVal(),
                                Name = "直通樓梯 #" + st.Id.GetIdVal(),
                                PointMm = new[] { RevitCompat.FeetToMm(mid.X), RevitCompat.FeetToMm(mid.Y) },
                                WidthCm = 120.0,
                                Kind = "STAIR"
                            });
                        }
                    }
                }

                snap.Floors.Add(fl);
            }

            return snap;
        }

        private static double[] Normalize(double x, double y)
        {
            double len = Math.Sqrt(x * x + y * y);
            return len > 1e-6 ? new[] { x / len, y / len } : new[] { 0.0, 0.0 };
        }

        public static EgressAuditResult Run(Document doc, EgressRules rules, EgressAuditRunOptions options)
        {
            Stopwatch sw = Stopwatch.StartNew();
            EgressModelSnapshot snap = CollectSnapshot(doc, rules);
            EgressAuditResult res = EgressRuleEvaluator.Evaluate(snap, rules, options);
            new SpatialLocationResolver(doc).EnrichResult(res);
            sw.Stop();
            res.Meta.ElapsedMs = sw.ElapsedMilliseconds;
            return res;
        }
    }
}
