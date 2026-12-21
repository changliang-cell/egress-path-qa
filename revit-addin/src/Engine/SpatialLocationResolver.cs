using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using EgressPathQA.Models;

namespace EgressPathQA.Engine
{
    public sealed class SpatialLocationResolver
    {
        private sealed class CachedRoom
        {
            public Room Room;
            public long LevelId;
            public string LevelName;
            public double ElevationFt;
            public string Label;
            public XYZ Center;
        }

        private sealed class CachedArea
        {
            public long LevelId;
            public string Label;
            public List<double[]> LoopFt;
        }

        private readonly Document _doc;
        private readonly List<Phase> _phases = new List<Phase>();
        private readonly List<CachedRoom> _rooms = new List<CachedRoom>();
        private readonly List<CachedArea> _areas = new List<CachedArea>();
        private readonly List<Level> _levels;
        private readonly Dictionary<long, string> _levelNames = new Dictionary<long, string>();
        private readonly Dictionary<long, string> _viewToSheet = new Dictionary<long, string>();

        public SpatialLocationResolver(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
            if (doc.Phases != null)
            {
                foreach (Phase p in doc.Phases) _phases.Add(p);
                _phases.Reverse();
            }

            _levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            foreach (Level lv in _levels) _levelNames[lv.Id.GetIdVal()] = lv.Name ?? "";

            foreach (ViewSheet sh in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
            {
                string shText = $"圖紙 {sh.SheetNumber} {sh.Name}".Trim();
                foreach (ElementId vpId in sh.GetAllViewports())
                {
                    if (doc.GetElement(vpId) is Viewport vp)
                    {
                        long vid = vp.ViewId.GetIdVal();
                        if (vid > 0 && !_viewToSheet.ContainsKey(vid)) _viewToSheet[vid] = shText;
                    }
                }
            }

            foreach (Room r in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>())
            {
                if (r.Location == null || r.Area <= 1e-4) continue;
                long lid = r.LevelId.GetIdVal();
                Level lv = r.Level;
                string lvName = lv != null ? (lv.Name ?? "") : GetLevelName(lid);
                XYZ pt = (r.Location as LocationPoint)?.Point ?? GetCenter(r);
                _rooms.Add(new CachedRoom
                {
                    Room = r,
                    LevelId = lid,
                    LevelName = lvName,
                    ElevationFt = lv != null ? lv.Elevation : (pt != null ? pt.Z : 0),
                    Label = FormatRoomLabel(r, lvName),
                    Center = pt
                });
            }

            var bOpts = new SpatialElementBoundaryOptions();
            foreach (Area a in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Areas).WhereElementIsNotElementType().OfType<Area>())
            {
                if (a.Location == null || a.Area <= 1e-4) continue;
                long lid = a.LevelId.GetIdVal();
                string lvName = GetLevelName(lid);
                List<double[]> loop = null;
                try
                {
                    IList<IList<BoundarySegment>> segs = a.GetBoundarySegments(bOpts);
                    if (segs != null && segs.Count > 0 && segs[0].Count >= 3)
                    {
                        loop = segs[0].Select(s => { XYZ ep = s.GetCurve()?.GetEndPoint(0); return ep == null ? null : new[] { ep.X, ep.Y }; }).Where(x => x != null).ToList();
                    }
                }
                catch { }
                _areas.Add(new CachedArea { LevelId = lid, Label = PrefixLevel(lvName, CleanAreaName(a)), LoopFt = loop });
            }
        }

        public string ResolveElementName(Element el)
        {
            if (el == null) return "";
            if (el is Room r) return $"房間「{CleanRoomName(r)}」";
            if (el is Area a) return $"面積「{CleanAreaName(a)}」";
            if (el is ViewSheet vs) return $"圖紙 {vs.SheetNumber} {vs.Name}".Trim();
            if (el is View v) return $"視圖「{v.Name}」";
            if (el is Stairs st)
            {
                string mk = st.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
                string tn = _doc.GetElement(st.GetTypeId())?.Name ?? st.Name ?? "樓梯";
                return !string.IsNullOrWhiteSpace(mk) ? $"樓梯 {mk} ({tn})" : $"樓梯 ({tn})";
            }

            string cat = el.Category?.Name ?? el.GetType().Name;
            string mark = el.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
            if (el is FamilyInstance fi)
            {
                string fam = fi.Symbol?.FamilyName ?? "";
                string typ = fi.Symbol?.Name ?? fi.Name ?? "";
                string ft = string.IsNullOrWhiteSpace(fam) ? typ : $"{fam} : {typ}";
                return string.IsNullOrWhiteSpace(mark) ? $"{cat} ({ft})" : $"{cat} {mark} ({ft})";
            }
            string typeName = _doc.GetElement(el.GetTypeId())?.Name ?? el.Name ?? "";
            if (!string.IsNullOrWhiteSpace(mark)) return $"{cat} {mark} ({typeName})";
            return !string.IsNullOrWhiteSpace(typeName) ? $"{cat} ({typeName})" : cat;
        }

        public string ResolveSpaceLocation(Element el, string fallbackLevel = "")
        {
            if (el == null) return !string.IsNullOrWhiteSpace(fallbackLevel) ? fallbackLevel : "全棟 / 專案模型";
            if (el is Room r) return FormatRoomLabel(r, r.Level?.Name ?? GetLevelName(r.LevelId.GetIdVal()));
            if (el is Area a) return PrefixLevel(GetLevelName(a.LevelId.GetIdVal()), CleanAreaName(a));
            if (el is ViewSheet vs) return $"圖紙 {vs.SheetNumber} {vs.Name}".Trim();
            if (el is View v)
            {
                string sh = _viewToSheet.TryGetValue(v.Id.GetIdVal(), out string sn) ? $" / {sn}" : "";
                string lv = v.GenLevel != null ? $"{v.GenLevel.Name} " : "";
                return $"{lv}（視圖：{v.Name}{sh}）".Trim();
            }
            if (el is FamilyInstance fi)
            {
                string lv = GetLevelName(fi.LevelId.GetIdVal());
                if (string.IsNullOrWhiteSpace(lv)) lv = fallbackLevel;
                foreach (Phase ph in _phases)
                {
                    try
                    {
                        Room fr = fi.get_FromRoom(ph);
                        Room tr = fi.get_ToRoom(ph);
                        if (fr != null && tr != null && fr.Id != tr.Id) return PrefixLevel(lv, $"{CleanRoomName(fr)} ↔ {CleanRoomName(tr)}");
                        if (fr != null) return FormatRoomLabel(fr, lv);
                        if (tr != null) return FormatRoomLabel(tr, lv);
                        Room rm = fi.get_Room(ph);
                        if (rm != null) return FormatRoomLabel(rm, lv);
                    }
                    catch { }
                }
            }
            if (el.OwnerViewId != null && el.OwnerViewId != ElementId.InvalidElementId && _doc.GetElement(el.OwnerViewId) is View ov)
            {
                string sh = _viewToSheet.TryGetValue(ov.Id.GetIdVal(), out string sn) ? $" / {sn}" : "";
                string lv = ov.GenLevel != null ? $"{ov.GenLevel.Name} " : "";
                return $"{lv}（視圖：{ov.Name}{sh}）".Trim();
            }

            XYZ pt = GetCenter(el);
            long lid = el.LevelId.GetIdVal();
            string lvLabel = lid > 0 ? GetLevelName(lid) : fallbackLevel;
            if (pt != null) return ProbePointSpace(pt, lid, lvLabel, el is Wall || el is Stairs);
            return !string.IsNullOrWhiteSpace(lvLabel) ? $"{lvLabel}（未配置房間區）" : "全棟 / 專案模型";
        }

        public void EnrichResult(EgressAuditResult res)
        {
            if (res == null) return;
            if (res.DoorChecks != null)
            {
                foreach (EgressDoorCheckRow d in res.DoorChecks)
                {
                    Element el = _doc.GetElement(RevitCompat.ToElementId(d.ElementId));
                    if (el != null)
                    {
                        string sp = ResolveSpaceLocation(el, d.LevelName);
                        if (!string.IsNullOrWhiteSpace(sp) && sp.IndexOf("未配置房間區", StringComparison.OrdinalIgnoreCase) < 0)
                            d.SpaceLocation = sp;
                        d.DoorLabel = ResolveElementName(el);
                    }
                }
            }
            if (res.Issues != null)
            {
                foreach (EgressIssueItem iss in res.Issues)
                {
                    var spaces = new List<string>();
                    var names = new List<string>();
                    if (iss.ElementIds != null)
                    {
                        foreach (long id in iss.ElementIds.Take(6))
                        {
                            Element el = _doc.GetElement(RevitCompat.ToElementId(id));
                            if (el == null) continue;
                            string sp = ResolveSpaceLocation(el, iss.Level);
                            string nm = ResolveElementName(el);
                            if (!string.IsNullOrWhiteSpace(sp) && !spaces.Contains(sp)) spaces.Add(sp);
                            if (!string.IsNullOrWhiteSpace(nm) && !names.Contains(nm)) names.Add(nm);
                        }
                    }
                    if (spaces.Count > 0) iss.SpaceLocation = JoinLimited(spaces);
                    else if (string.IsNullOrWhiteSpace(iss.SpaceLocation))
                        iss.SpaceLocation = !string.IsNullOrWhiteSpace(iss.Level) && iss.Level != "-" ? iss.Level : "全棟 / 專案模型";

                    if (names.Count > 0) iss.ElementName = JoinLimited(names);
                    else if (string.IsNullOrWhiteSpace(iss.ElementName))
                        iss.ElementName = !string.IsNullOrWhiteSpace(iss.TargetName) ? iss.TargetName : "樓層避難配置";
                }
            }
        }

        private string ProbePointSpace(XYZ pt, long levelId, string levelLabel, bool checkNeighbors)
        {
            List<CachedRoom> candidates = levelId > 0 && _rooms.Any(r => r.LevelId == levelId)
                ? _rooms.Where(r => r.LevelId == levelId).ToList()
                : _rooms.Where(r => pt.Z >= r.ElevationFt - 2.0 && pt.Z <= r.ElevationFt + 18.0).ToList();
            if (string.IsNullOrWhiteSpace(levelLabel)) levelLabel = candidates.Count > 0 ? candidates[0].LevelName : InferLevelName(pt.Z);

            var hits = new List<string>();
            foreach (CachedRoom cr in candidates)
            {
                if (IsInsideRoom(cr, pt) && !hits.Contains(cr.Label)) hits.Add(cr.Label);
            }
            if (hits.Count == 0 && checkNeighbors)
            {
                double off = RevitCompat.MmToFeet(600.0);
                foreach (XYZ pr in new[] { pt + new XYZ(off, 0, 0), pt - new XYZ(off, 0, 0), pt + new XYZ(0, off, 0), pt - new XYZ(0, off, 0) })
                {
                    foreach (CachedRoom cr in candidates)
                    {
                        if (IsInsideRoom(cr, pr) && !hits.Contains(cr.Label)) hits.Add(cr.Label);
                    }
                }
            }
            if (hits.Count >= 2) return $"{hits[0]} ↔ {hits[1]}";
            if (hits.Count == 1) return hits[0];
            foreach (CachedArea ca in _areas)
            {
                if (levelId > 0 && ca.LevelId != levelId) continue;
                if (ca.LoopFt != null && PointInPoly(pt.X, pt.Y, ca.LoopFt)) return ca.Label;
            }
            CachedRoom nearest = null;
            double best = 49.2;
            foreach (CachedRoom cr in candidates)
            {
                if (cr.Center == null) continue;
                double d = Math.Sqrt(Math.Pow(pt.X - cr.Center.X, 2) + Math.Pow(pt.Y - cr.Center.Y, 2));
                if (d < best) { best = d; nearest = cr; }
            }
            if (nearest != null) return $"{levelLabel} 鄰近：{nearest.Label}".Trim();
            return !string.IsNullOrWhiteSpace(levelLabel) ? $"{levelLabel}（未配置房間區）" : "全棟 / 專案模型";
        }

        private static bool IsInsideRoom(CachedRoom cr, XYZ pt)
        {
            try
            {
                return cr.Room.IsPointInRoom(pt) || cr.Room.IsPointInRoom(new XYZ(pt.X, pt.Y, cr.ElevationFt + 3.28));
            }
            catch { return false; }
        }

        private string GetLevelName(long lid) => lid > 0 && _levelNames.TryGetValue(lid, out string n) ? n : "";
        private string InferLevelName(double zFt)
        {
            Level best = _levels.OrderBy(l => Math.Abs(zFt - l.Elevation)).FirstOrDefault();
            return best != null ? (best.Name ?? "") : "";
        }

        private static XYZ GetCenter(Element el)
        {
            if (el.Location is LocationPoint lp) return lp.Point;
            if (el.Location is LocationCurve lc && lc.Curve != null) return lc.Curve.Evaluate(0.5, true);
            try { BoundingBoxXYZ bb = el.get_BoundingBox(null); if (bb != null) return (bb.Min + bb.Max) * 0.5; } catch { }
            return null;
        }

        private static string CleanRoomName(Room r)
        {
            string nm = r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? r.Name ?? "";
            string num = r.Number ?? "";
            return string.IsNullOrWhiteSpace(num) ? nm.Trim() : $"{nm.Trim()} ({num.Trim()})";
        }

        private static string CleanAreaName(Area a) => (a.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? a.Name ?? "").Trim();
        private static string FormatRoomLabel(Room r, string lv) => PrefixLevel(lv, CleanRoomName(r));
        private static string PrefixLevel(string lv, string nm)
        {
            if (string.IsNullOrWhiteSpace(lv)) return nm;
            if (string.IsNullOrWhiteSpace(nm)) return lv;
            return nm.IndexOf(lv, StringComparison.OrdinalIgnoreCase) >= 0 ? nm : $"{lv} {nm}";
        }

        private static string JoinLimited(List<string> list) => list.Count <= 3 ? string.Join("、", list) : $"{string.Join("、", list.Take(3))} 等 {list.Count} 處";

        private static bool PointInPoly(double x, double y, List<double[]> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                double xi = poly[i][0], yi = poly[i][1], xj = poly[j][0], yj = poly[j][1];
                if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / ((yj - yi) == 0 ? 1e-9 : (yj - yi)) + xi)) inside = !inside;
            }
            return inside;
        }
    }
}
