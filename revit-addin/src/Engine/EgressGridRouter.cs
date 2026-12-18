using System;
using System.Collections.Generic;
using System.Linq;
using EgressPathQA.Models;

namespace EgressPathQA.Engine
{
    public sealed class OccupancyGrid2D
    {
        public double MinXMm { get; }
        public double MinYMm { get; }
        public double CellMm { get; }
        public int Cols { get; }
        public int Rows { get; }
        public bool[] Blocked { get; }

        public OccupancyGrid2D(double minXMm, double minYMm, double cellMm, int cols, int rows)
        {
            MinXMm = minXMm;
            MinYMm = minYMm;
            CellMm = cellMm;
            Cols = cols;
            Rows = rows;
            Blocked = new bool[cols * rows];
        }

        public int ToCol(double xMm) => Math.Max(0, Math.Min(Cols - 1, (int)Math.Floor((xMm - MinXMm) / CellMm)));
        public int ToRow(double yMm) => Math.Max(0, Math.Min(Rows - 1, (int)Math.Floor((yMm - MinYMm) / CellMm)));

        public double[] CellCenterMm(int col, int row) => new[]
        {
            MinXMm + (col + 0.5) * CellMm,
            MinYMm + (row + 0.5) * CellMm
        };

        public bool IsBlocked(int c, int r)
        {
            if (c < 0 || c >= Cols || r < 0 || r >= Rows) return true;
            return Blocked[r * Cols + c];
        }

        public void SetBlocked(int c, int r, bool blocked)
        {
            if (c < 0 || c >= Cols || r < 0 || r >= Rows) return;
            Blocked[r * Cols + c] = blocked;
        }
    }

    public sealed class RouteQueryResult
    {
        public bool Reachable { get; set; }
        public double DistanceM { get; set; }
        public List<double[]> WaypointsMm { get; set; } = new List<double[]>();
    }

    public static class EgressGridRouter
    {
        private sealed class MinHeap
        {
            private readonly List<(int node, double priority)> _items = new List<(int, double)>();
            public int Count => _items.Count;

            public void Push(int node, double priority)
            {
                _items.Add((node, priority));
                int i = _items.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_items[p].priority <= _items[i].priority) break;
                    var tmp = _items[p];
                    _items[p] = _items[i];
                    _items[i] = tmp;
                    i = p;
                }
            }

            public int Pop()
            {
                int top = _items[0].node;
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = (i << 1) + 1;
                    if (l >= _items.Count) break;
                    int r = l + 1;
                    int best = (r < _items.Count && _items[r].priority < _items[l].priority) ? r : l;
                    if (_items[i].priority <= _items[best].priority) break;
                    var tmp = _items[i];
                    _items[i] = _items[best];
                    _items[best] = tmp;
                    i = best;
                }
                return top;
            }
        }

        public static OccupancyGrid2D BuildGrid(EgressFloorSnapshot floor)
        {
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;

            void Expand(double[] p)
            {
                if (p == null || p.Length < 2) return;
                if (p[0] < minX) minX = p[0];
                if (p[1] < minY) minY = p[1];
                if (p[0] > maxX) maxX = p[0];
                if (p[1] > maxY) maxY = p[1];
            }

            if (floor.Walls != null)
            {
                foreach (EgressWallSegment w in floor.Walls)
                {
                    Expand(w.StartMm);
                    Expand(w.EndMm);
                }
            }
            if (floor.Rooms != null)
            {
                foreach (EgressRoomSnapshot rm in floor.Rooms)
                {
                    Expand(rm.CentroidMm);
                    if (rm.BoundaryPointsMm != null)
                    {
                        foreach (double[] bp in rm.BoundaryPointsMm) Expand(bp);
                    }
                }
            }
            if (floor.Exits != null)
            {
                foreach (EgressExitTarget ex in floor.Exits) Expand(ex.PointMm);
            }

            if (minX == double.MaxValue)
            {
                minX = -5000; minY = -5000; maxX = 5000; maxY = 5000;
            }

            const double padMm = 2000.0;
            minX -= padMm; minY -= padMm; maxX += padMm; maxY += padMm;
            double span = Math.Max(maxX - minX, maxY - minY);
            double cellMm = span > 100000.0 ? 500.0 : 250.0;

            int cols = Math.Max(10, Math.Min(650, (int)Math.Ceiling((maxX - minX) / cellMm)));
            int rows = Math.Max(10, Math.Min(650, (int)Math.Ceiling((maxY - minY) / cellMm)));
            if ((maxX - minX) / cols > cellMm) cellMm = Math.Max(cellMm, (maxX - minX) / cols);
            if ((maxY - minY) / rows > cellMm) cellMm = Math.Max(cellMm, (maxY - minY) / rows);

            OccupancyGrid2D grid = new OccupancyGrid2D(minX, minY, cellMm, cols, rows);

            // Rasterize walls as blocked cells
            if (floor.Walls != null)
            {
                foreach (EgressWallSegment w in floor.Walls)
                {
                    if (w.StartMm == null || w.EndMm == null) continue;
                    double dx = w.EndMm[0] - w.StartMm[0];
                    double dy = w.EndMm[1] - w.StartMm[1];
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    int steps = Math.Max(1, (int)Math.Ceiling(len / (cellMm * 0.35)));
                    for (int s = 0; s <= steps; s++)
                    {
                        double t = (double)s / steps;
                        double x = w.StartMm[0] + dx * t;
                        double y = w.StartMm[1] + dy * t;
                        grid.SetBlocked(grid.ToCol(x), grid.ToRow(y), true);
                    }
                }
            }

            // Carve door openings back to passable
            if (floor.Doors != null)
            {
                foreach (EgressDoorSnapshot d in floor.Doors)
                {
                    if (d.CenterMm == null || d.CenterMm.Length < 2) continue;
                    double halfClearMm = Math.Max((d.WidthCm * 10.0) / 2.0 + 120.0, cellMm * 1.35);
                    int rCells = (int)Math.Ceiling(halfClearMm / cellMm);
                    int cc = grid.ToCol(d.CenterMm[0]);
                    int cr = grid.ToRow(d.CenterMm[1]);
                    for (int dy = -rCells; dy <= rCells; dy++)
                    {
                        for (int dx = -rCells; dx <= rCells; dx++)
                        {
                            double[] pt = grid.CellCenterMm(cc + dx, cr + dy);
                            if (MathCompat.hypotOrDist(pt[0] - d.CenterMm[0], pt[1] - d.CenterMm[1]) <= halfClearMm)
                            {
                                grid.SetBlocked(cc + dx, cr + dy, false);
                            }
                        }
                    }
                }
            }

            return grid;
        }

        private static (int c, int r) FindNearestWalkable(OccupancyGrid2D grid, double[] ptMm)
        {
            int c0 = grid.ToCol(ptMm[0]);
            int r0 = grid.ToRow(ptMm[1]);
            if (!grid.IsBlocked(c0, r0)) return (c0, r0);

            for (int rad = 1; rad <= 4; rad++)
            {
                for (int dy = -rad; dy <= rad; dy++)
                {
                    for (int dx = -rad; dx <= rad; dx++)
                    {
                        if (!grid.IsBlocked(c0 + dx, r0 + dy))
                        {
                            return (c0 + dx, r0 + dy);
                        }
                    }
                }
            }
            return (c0, r0);
        }

        private static bool HasLineOfSight(OccupancyGrid2D grid, double[] aMm, double[] bMm)
        {
            double dx = bMm[0] - aMm[0];
            double dy = bMm[1] - aMm[1];
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len <= 1.0) return true;
            int steps = Math.Max(2, (int)Math.Ceiling(len / (grid.CellMm * 0.25)));
            for (int s = 1; s < steps; s++)
            {
                double t = (double)s / steps;
                double x = aMm[0] + dx * t;
                double y = aMm[1] + dy * t;
                if (grid.IsBlocked(grid.ToCol(x), grid.ToRow(y))) return false;
            }
            return true;
        }

        private static List<double[]> StringPull(OccupancyGrid2D grid, List<double[]> rawPath)
        {
            if (rawPath == null || rawPath.Count <= 2) return rawPath ?? new List<double[]>();
            List<double[]> pulled = new List<double[]> { rawPath[0] };
            int anchor = 0;
            while (anchor < rawPath.Count - 1)
            {
                int furthest = rawPath.Count - 1;
                while (furthest > anchor + 1)
                {
                    if (HasLineOfSight(grid, rawPath[anchor], rawPath[furthest])) break;
                    furthest--;
                }
                pulled.Add(rawPath[furthest]);
                anchor = furthest;
            }
            return pulled;
        }

        private static double PolylineLengthM(List<double[]> pts)
        {
            if (pts == null || pts.Count < 2) return 0.0;
            double totalMm = 0.0;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                double dx = pts[i + 1][0] - pts[i][0];
                double dy = pts[i + 1][1] - pts[i][1];
                totalMm += Math.Sqrt(dx * dx + dy * dy);
            }
            return Math.Round(totalMm / 1000.0, 2, MidpointRounding.AwayFromZero);
        }

        public static RouteQueryResult FindShortestPath(OccupancyGrid2D grid, double[] startMm, double[] goalMm)
        {
            if (grid == null || startMm == null || goalMm == null)
            {
                return new RouteQueryResult { Reachable = false };
            }

            (int sc, int sr) = FindNearestWalkable(grid, startMm);
            (int gc, int gr) = FindNearestWalkable(grid, goalMm);

            if (grid.IsBlocked(sc, sr) || grid.IsBlocked(gc, gr))
            {
                return new RouteQueryResult { Reachable = false };
            }

            int total = grid.Cols * grid.Rows;
            int startIdx = sr * grid.Cols + sc;
            int goalIdx = gr * grid.Cols + gc;

            double[] gScore = new double[total];
            int[] cameFrom = new int[total];
            bool[] closed = new bool[total];
            for (int i = 0; i < total; i++)
            {
                gScore[i] = double.PositiveInfinity;
                cameFrom[i] = -1;
            }

            double Octile(int c, int r)
            {
                int dx = Math.Abs(c - gc);
                int dy = Math.Abs(r - gr);
                return (Math.Max(dx, dy) + (1.41421356 - 1.0) * Math.Min(dx, dy)) * grid.CellMm;
            }

            gScore[startIdx] = 0.0;
            MinHeap open = new MinHeap();
            open.Push(startIdx, Octile(sc, sr));

            int[] dCol = { 1, -1, 0, 0, 1, 1, -1, -1 };
            int[] dRow = { 0, 0, 1, -1, 1, -1, 1, -1 };
            double[] stepCost = { grid.CellMm, grid.CellMm, grid.CellMm, grid.CellMm,
                grid.CellMm * 1.41421356, grid.CellMm * 1.41421356, grid.CellMm * 1.41421356, grid.CellMm * 1.41421356 };

            bool found = false;
            while (open.Count > 0)
            {
                int cur = open.Pop();
                if (cur == goalIdx) { found = true; break; }
                if (closed[cur]) continue;
                closed[cur] = true;

                int c = cur % grid.Cols;
                int r = cur / grid.Cols;

                for (int k = 0; k < 8; k++)
                {
                    int nc = c + dCol[k];
                    int nr = r + dRow[k];
                    if (grid.IsBlocked(nc, nr)) continue;

                    // Prevent diagonal corner cutting through two perpendicular walls
                    if (k >= 4 && (grid.IsBlocked(c + dCol[k], r) || grid.IsBlocked(c, r + dRow[k]))) continue;

                    int nIdx = nr * grid.Cols + nc;
                    if (closed[nIdx]) continue;

                    double tentative = gScore[cur] + stepCost[k];
                    if (tentative < gScore[nIdx])
                    {
                        cameFrom[nIdx] = cur;
                        gScore[nIdx] = tentative;
                        open.Push(nIdx, tentative + Octile(nc, nr));
                    }
                }
            }

            if (!found)
            {
                return new RouteQueryResult { Reachable = false };
            }

            List<double[]> raw = new List<double[]>();
            int trace = goalIdx;
            while (trace != -1)
            {
                int tc = trace % grid.Cols;
                int tr = trace / grid.Cols;
                raw.Add(grid.CellCenterMm(tc, tr));
                trace = cameFrom[trace];
            }
            raw.Reverse();

            // Snap endpoints to exact coordinates if clear
            if (raw.Count >= 2)
            {
                if (!grid.IsBlocked(grid.ToCol(startMm[0]), grid.ToRow(startMm[1])))
                    raw[0] = new[] { startMm[0], startMm[1] };
                if (!grid.IsBlocked(grid.ToCol(goalMm[0]), grid.ToRow(goalMm[1])))
                    raw[raw.Count - 1] = new[] { goalMm[0], goalMm[1] };
            }

            List<double[]> simplified = StringPull(grid, raw);
            return new RouteQueryResult
            {
                Reachable = true,
                WaypointsMm = simplified,
                DistanceM = PolylineLengthM(simplified)
            };
        }

        public static double[] SelectWorstCaseRoomStart(OccupancyGrid2D grid, EgressRoomSnapshot room, List<EgressExitTarget> exits)
        {
            double[] fallback = room.CentroidMm ?? new[] { 0.0, 0.0 };
            if (room.BoundaryPointsMm == null || room.BoundaryPointsMm.Count < 3 || exits == null || exits.Count == 0)
            {
                return fallback;
            }

            List<double[]> candidates = new List<double[]> { fallback };
            foreach (double[] bp in room.BoundaryPointsMm)
            {
                if (bp == null || bp.Length < 2) continue;
                double dx = fallback[0] - bp[0];
                double dy = fallback[1] - bp[1];
                double len = Math.Sqrt(dx * dx + dy * dy);
                double inset = len > 600.0 ? 350.0 / len : 0.25;
                candidates.Add(new[] { bp[0] + dx * inset, bp[1] + dy * inset });
            }

            // Deduplicate nearby vertices
            List<double[]> distinct = new List<double[]>();
            foreach (double[] c in candidates)
            {
                if (distinct.All(d => Math.Sqrt((d[0] - c[0]) * (d[0] - c[0]) + (d[1] - c[1]) * (d[1] - c[1])) > 600.0))
                {
                    distinct.Add(c);
                }
            }
            if (distinct.Count > 10) distinct = distinct.Take(10).ToList();

            double[] bestStart = fallback;
            double maxNearestDist = -1.0;

            foreach (double[] cand in distinct)
            {
                if (grid.IsBlocked(grid.ToCol(cand[0]), grid.ToRow(cand[1]))) continue;
                double minToAnyExit = double.MaxValue;
                bool anyReachable = false;
                foreach (EgressExitTarget ex in exits)
                {
                    RouteQueryResult rq = FindShortestPath(grid, cand, ex.PointMm);
                    if (rq.Reachable)
                    {
                        anyReachable = true;
                        if (rq.DistanceM < minToAnyExit) minToAnyExit = rq.DistanceM;
                    }
                }
                if (anyReachable && minToAnyExit > maxNearestDist)
                {
                    maxNearestDist = minToAnyExit;
                    bestStart = cand;
                }
            }

            return bestStart;
        }

        private static List<double[]> ResamplePolyline(List<double[]> pts, double stepMm)
        {
            List<double[]> outPts = new List<double[]>();
            if (pts == null || pts.Count == 0) return outPts;
            outPts.Add(pts[0]);
            for (int i = 0; i < pts.Count - 1; i++)
            {
                double dx = pts[i + 1][0] - pts[i][0];
                double dy = pts[i + 1][1] - pts[i][1];
                double len = Math.Sqrt(dx * dx + dy * dy);
                int n = Math.Max(1, (int)Math.Ceiling(len / stepMm));
                for (int s = 1; s <= n; s++)
                {
                    double t = (double)s / n;
                    outPts.Add(new[] { pts[i][0] + dx * t, pts[i][1] + dy * t });
                }
            }
            return outPts;
        }

        public static (double commonPathM, List<double[]> commonPolylineMm) ComputeCommonPath(
            List<double[]> pathA,
            List<double[]> pathB,
            double divergenceToleranceMm = 1200.0)
        {
            if (pathA == null || pathB == null || pathA.Count < 2 || pathB.Count < 2)
            {
                return (0.0, new List<double[]>());
            }

            List<double[]> sa = ResamplePolyline(pathA, 400.0);
            List<double[]> sb = ResamplePolyline(pathB, 400.0);
            int limit = Math.Min(sa.Count, sb.Count);
            List<double[]> shared = new List<double[]>();

            for (int i = 0; i < limit; i++)
            {
                double dx = sa[i][0] - sb[i][0];
                double dy = sa[i][1] - sb[i][1];
                if (Math.Sqrt(dx * dx + dy * dy) <= divergenceToleranceMm)
                {
                    shared.Add(sa[i]);
                }
                else
                {
                    break;
                }
            }

            if (shared.Count < 2) return (0.0, new List<double[]>());
            return (PolylineLengthM(shared), shared);
        }
    }

    internal static class MathCompat
    {
        public static double hypotOrDist(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);
    }
}
