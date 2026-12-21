using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using EgressPathQA.Engine;
using EgressPathQA.Models;

namespace EgressPathQA.Tests
{
    internal static class Program
    {
        private static int _passed = 0;
        private static void AssertTrue(bool c, string m) { if (!c) throw new InvalidOperationException("FAILED: " + m); _passed++; }

        private static int Main(string[] args)
        {
            try
            {
                string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
                string rulesDir = Path.Combine(root, "skills", "egress-path-audit", "rules");

                EgressRules office = EgressRules.LoadFromFile(Path.Combine(rulesDir, "tw-egress-office-commercial.preset.json"));
                EgressRules h2 = EgressRules.LoadFromFile(Path.Combine(rulesDir, "tw-egress-residential-h2.preset.json"));
                EgressRules asm = EgressRules.LoadFromFile(Path.Combine(rulesDir, "tw-egress-assembly-highrise.preset.json"));
                AssertTrue(office.Limits.MaxWalkingDistanceM == 50.0, "Office limit 50m");
                AssertTrue(h2.Limits.HasSprinklerSystem, "H2 sprinkler true");
                AssertTrue(asm.Limits.MaxWalkingDistanceM == 30.0, "Assembly limit 30m");

                // Build a realistic 10F floor with walls forcing detour around corridor partition,
                // one room exceeding 50m, one shared common path exceeding 25m, one wrong-swing door, one small smoke lobby
                EgressFloorSnapshot fl = new EgressFloorSnapshot
                {
                    LevelId = 10,
                    LevelName = "10F",
                    ElevationM = 35.0,
                    Walls = new List<EgressWallSegment>
                    {
                        // Outer box 60m x 20m
                        new EgressWallSegment { StartMm = new[] { 0.0, 0.0 }, EndMm = new[] { 60000.0, 0.0 } },
                        new EgressWallSegment { StartMm = new[] { 60000.0, 0.0 }, EndMm = new[] { 60000.0, 20000.0 } },
                        new EgressWallSegment { StartMm = new[] { 60000.0, 20000.0 }, EndMm = new[] { 0.0, 20000.0 } },
                        new EgressWallSegment { StartMm = new[] { 0.0, 20000.0 }, EndMm = new[] { 0.0, 0.0 } },
                        // Inner corridor divider forcing detour around X = 28000 (door at X = 28000, Y = 5000)
                        new EgressWallSegment { StartMm = new[] { 28000.0, 0.0 }, EndMm = new[] { 28000.0, 18000.0 } },
                        // Dead-end room wall with door only at (42000, 10000)
                        new EgressWallSegment { StartMm = new[] { 42000.0, 0.0 }, EndMm = new[] { 42000.0, 20000.0 } }
                    },
                    Doors = new List<EgressDoorSnapshot>
                    {
                        new EgressDoorSnapshot { ElementId = 1, Name = "走廊門", CenterMm = new[] { 28000.0, 5000.0 }, WidthCm = 120.0, IsExitDoor = false },
                        new EgressDoorSnapshot { ElementId = 2, Name = "東側房門", CenterMm = new[] { 42000.0, 10000.0 }, WidthCm = 100.0, IsExitDoor = false },
                        // Stair A door at (2000, 15000) — swings WRONG way (+X away from stair at 1000, 15000)
                        new EgressDoorSnapshot
                        {
                            ElementId = 3, Name = "安全梯A門", Mark = "D-A", CenterMm = new[] { 2000.0, 15000.0 }, WidthCm = 80.0,
                            FacingUnitXY = new[] { 1.0, 0.0 }, EscapeVectorUnitXY = new[] { -1.0, 0.0 },
                            IsExitDoor = true, IsStairDoor = true, ExitGroupKey = "STAIR-A"
                        },
                        // Stair B door at (14000, 15000) — clustered too close to Stair A (< 0.5 * diagonal!)
                        new EgressDoorSnapshot
                        {
                            ElementId = 4, Name = "安全梯B門", Mark = "D-B", CenterMm = new[] { 14000.0, 15000.0 }, WidthCm = 100.0,
                            FacingUnitXY = new[] { 0.0, 1.0 }, EscapeVectorUnitXY = new[] { 0.0, 1.0 },
                            IsExitDoor = true, IsStairDoor = true, ExitGroupKey = "STAIR-B"
                        }
                    },
                    Rooms = new List<EgressRoomSnapshot>
                    {
                        new EgressRoomSnapshot
                        {
                            ElementId = 101, Name = "東側深處大辦公室", Number = "1001", AreaSqm = 360.0,
                            CentroidMm = new[] { 52000.0, 10000.0 },
                            BoundaryPointsMm = new List<double[]>
                            {
                                new[] { 42000.0, 0.0 }, new[] { 60000.0, 0.0 }, new[] { 60000.0, 20000.0 }, new[] { 42000.0, 20000.0 }
                            },
                            IsHabitable = true
                        },
                        new EgressRoomSnapshot
                        {
                            ElementId = 102, Name = "排煙室A", AreaSqm = 3.2,
                            CentroidMm = new[] { 1500.0, 16000.0 }, IsSmokeLobby = true
                        }
                    },
                    Exits = new List<EgressExitTarget>
                    {
                        new EgressExitTarget { ExitId = 3, GroupKey = "STAIR-A", Name = "安全梯A", PointMm = new[] { 2000.0, 15000.0 }, WidthCm = 80.0 },
                        new EgressExitTarget { ExitId = 4, GroupKey = "STAIR-B", Name = "安全梯B", PointMm = new[] { 14000.0, 15000.0 }, WidthCm = 100.0 }
                    }
                };

                EgressModelSnapshot snap = new EgressModelSnapshot
                {
                    DocumentTitle = "Egress<script>alert('xss')</script>Test",
                    Floors = new List<EgressFloorSnapshot> { fl }
                };

                EgressAuditResult res = EgressRuleEvaluator.Evaluate(snap, office);
                AssertTrue(res.RoomPaths.Count == 1 && res.RoomPaths[0].Reachable, "East office reachable via A* through corridor doors");
                // Straight line from (60000,20000) to (14000,15000) is ~46.3m, but detouring through door (42000,10000) & (28000,5000) must be > 50m!
                AssertTrue(res.RoomPaths[0].DistanceAM > 50.0, "A* detour around walls exceeds 50m (" + res.RoomPaths[0].DistanceAM + "m)");
                AssertTrue(res.RoomPaths[0].CommonPathM > 25.0, "Shared dead-end path exceeds 25m (" + res.RoomPaths[0].CommonPathM + "m)");

                HashSet<string> codes = new HashSet<string>(res.Issues.Select(i => i.Code));
                foreach (string c in new[]
                {
                    "EG-02-WALKING-EXCEEDED",
                    "EG-03-COMMON-PATH-EXCEEDED",
                    "EG-03-EXIT-SEPARATION",
                    "EG-04-DOOR-SWING-WRONG",
                    "EG-04-DOOR-WIDTH-SMALL",
                    "EG-05-SMOKELOBBY-SMALL",
                    "EG-06-MISSING-EGRESS-DRAWING"
                })
                {
                    AssertTrue(codes.Contains(c), "Issue detected: " + c);
                }
                AssertTrue(res.Issues.All(i => !string.IsNullOrWhiteSpace(i.SpaceLocation) && !string.IsNullOrWhiteSpace(i.ElementName)), "All issues have SpaceLocation & ElementName");

                string tmp = Path.Combine(Path.GetTempPath(), "egress-qa-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tmp);
                try
                {
                    string hp = Path.Combine(tmp, "report.html");
                    EgressHtmlExporter.Export(res, hp);
                    string html = File.ReadAllText(hp, Encoding.UTF8);
                    AssertTrue(!html.Contains("<script>alert('xss')</script>"), "HTML escapes XSS");
                    AssertTrue(!html.Contains("http://") && !html.Contains("https://"), "HTML 100% offline");

                    string xp = Path.Combine(tmp, "egress.xlsx");
                    EgressXlsxExporter.Export(res, xp);
                    using (ZipArchive zip = ZipFile.OpenRead(xp))
                    {
                        foreach (ZipArchiveEntry en in zip.Entries)
                        {
                            if (en.FullName.EndsWith(".xml") || en.FullName.EndsWith(".rels"))
                                using (Stream s = en.Open()) XDocument.Load(s);
                        }
                        using (StreamReader sr = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml").Open(), Encoding.UTF8))
                            AssertTrue(sr.ReadToEnd().Contains("<f>MAX('02_各居室步距清冊'!F2:F"), "Sheet1 live MAX formula");
                        using (StreamReader sr = new StreamReader(zip.GetEntry("xl/worksheets/sheet2.xml").Open(), Encoding.UTF8))
                            AssertTrue(sr.ReadToEnd().Contains("<f>IF(G2&gt;0,F2/G2,0)</f>"), "Sheet2 live utilization formula");
                    }
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }

                Console.WriteLine($"ALL {_passed} EGRESS DOTNET ASSERTIONS PASSED.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }
}
