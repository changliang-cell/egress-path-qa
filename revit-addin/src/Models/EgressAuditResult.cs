using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EgressPathQA.Models
{
    public class EgressWallSegment
    {
        [JsonProperty("startMm")]
        public double[] StartMm { get; set; } = new[] { 0.0, 0.0 };

        [JsonProperty("endMm")]
        public double[] EndMm { get; set; } = new[] { 0.0, 0.0 };
    }

    public class EgressDoorSnapshot
    {
        [JsonProperty("elementId")]
        public long ElementId { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("mark")]
        public string Mark { get; set; } = "";

        [JsonProperty("centerMm")]
        public double[] CenterMm { get; set; } = new[] { 0.0, 0.0 };

        [JsonProperty("widthCm")]
        public double WidthCm { get; set; }

        [JsonProperty("facingUnitXY")]
        public double[] FacingUnitXY { get; set; } = new[] { 0.0, 1.0 };

        [JsonProperty("escapeVectorUnitXY")]
        public double[] EscapeVectorUnitXY { get; set; } = new[] { 0.0, 0.0 };

        [JsonProperty("isExitDoor")]
        public bool IsExitDoor { get; set; }

        [JsonProperty("isStairDoor")]
        public bool IsStairDoor { get; set; }

        [JsonProperty("isExteriorDoor")]
        public bool IsExteriorDoor { get; set; }

        [JsonProperty("fromRoomName")]
        public string FromRoomName { get; set; } = "";

        [JsonProperty("toRoomName")]
        public string ToRoomName { get; set; } = "";

        [JsonProperty("exitGroupKey")]
        public string ExitGroupKey { get; set; } = "";
    }

    public class EgressRoomSnapshot
    {
        [JsonProperty("elementId")]
        public long ElementId { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("number")]
        public string Number { get; set; } = "";

        [JsonProperty("areaSqm")]
        public double AreaSqm { get; set; }

        [JsonProperty("centroidMm")]
        public double[] CentroidMm { get; set; } = new[] { 0.0, 0.0 };

        [JsonProperty("boundaryPointsMm")]
        public List<double[]> BoundaryPointsMm { get; set; } = new List<double[]>();

        [JsonProperty("isHabitable")]
        public bool IsHabitable { get; set; }

        [JsonProperty("isSmokeLobby")]
        public bool IsSmokeLobby { get; set; }

        [JsonProperty("isCombinedSmokeLobby")]
        public bool IsCombinedSmokeLobby { get; set; }

        [JsonProperty("isStairwell")]
        public bool IsStairwell { get; set; }
    }

    public class EgressExitTarget
    {
        [JsonProperty("exitId")]
        public long ExitId { get; set; }

        [JsonProperty("groupKey")]
        public string GroupKey { get; set; } = "";

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("pointMm")]
        public double[] PointMm { get; set; } = new[] { 0.0, 0.0 };

        [JsonProperty("widthCm")]
        public double WidthCm { get; set; }

        [JsonProperty("kind")]
        public string Kind { get; set; } = "STAIR"; // STAIR | EXTERIOR
    }

    public class EgressFloorSnapshot
    {
        [JsonProperty("levelId")]
        public long LevelId { get; set; }

        [JsonProperty("levelName")]
        public string LevelName { get; set; } = "";

        [JsonProperty("elevationM")]
        public double ElevationM { get; set; }

        [JsonProperty("isWindowless")]
        public bool IsWindowless { get; set; }

        [JsonProperty("hasDedicatedEgressView")]
        public bool HasDedicatedEgressView { get; set; }

        [JsonProperty("egressViewId")]
        public long EgressViewId { get; set; } = -1;

        [JsonProperty("existingPathOfTravelCount")]
        public int ExistingPathOfTravelCount { get; set; }

        [JsonProperty("walls")]
        public List<EgressWallSegment> Walls { get; set; } = new List<EgressWallSegment>();

        [JsonProperty("doors")]
        public List<EgressDoorSnapshot> Doors { get; set; } = new List<EgressDoorSnapshot>();

        [JsonProperty("rooms")]
        public List<EgressRoomSnapshot> Rooms { get; set; } = new List<EgressRoomSnapshot>();

        [JsonProperty("exits")]
        public List<EgressExitTarget> Exits { get; set; } = new List<EgressExitTarget>();
    }

    public class EgressModelSnapshot
    {
        [JsonProperty("documentTitle")]
        public string DocumentTitle { get; set; } = "";

        [JsonProperty("missingSharedParams")]
        public List<string> MissingSharedParams { get; set; } = new List<string>();

        [JsonProperty("floors")]
        public List<EgressFloorSnapshot> Floors { get; set; } = new List<EgressFloorSnapshot>();
    }

    public class EgressAuditRunOptions
    {
        public string RulesFilePath { get; set; } = "";
        public double? MaxWalkingDistanceOverrideM { get; set; }
        public bool? HasSprinklerOverride { get; set; }
        public long? SelectedLevelId { get; set; }
    }

    public class EgressRoomPathResult
    {
        [JsonProperty("levelName")]
        public string LevelName { get; set; } = "";

        [JsonProperty("levelId")]
        public long LevelId { get; set; }

        [JsonProperty("viewId")]
        public long ViewId { get; set; } = -1;

        [JsonProperty("roomId")]
        public long RoomId { get; set; }

        [JsonProperty("roomLabel")]
        public string RoomLabel { get; set; } = "";

        [JsonProperty("roomAreaSqm")]
        public double RoomAreaSqm { get; set; }

        [JsonProperty("pathCode")]
        public string PathCode { get; set; } = "";

        [JsonProperty("startPointMm")]
        public double[] StartPointMm { get; set; } = new[] { 0.0, 0.0 };

        [JsonProperty("nearestExitName")]
        public string NearestExitName { get; set; } = "";

        [JsonProperty("nearestExitPointMm")]
        public double[] NearestExitPointMm { get; set; } = new[] { 0.0, 0.0 };

        [JsonProperty("distanceAM")]
        public double DistanceAM { get; set; }

        [JsonProperty("waypointsAMm")]
        public List<double[]> WaypointsAMm { get; set; } = new List<double[]>();

        [JsonProperty("secondExitName")]
        public string SecondExitName { get; set; } = "-";

        [JsonProperty("distanceBM")]
        public double DistanceBM { get; set; }

        [JsonProperty("waypointsBMm")]
        public List<double[]> WaypointsBMm { get; set; } = new List<double[]>();

        [JsonProperty("commonPathM")]
        public double CommonPathM { get; set; }

        [JsonProperty("commonPathWaypointsMm")]
        public List<double[]> CommonPathWaypointsMm { get; set; } = new List<double[]>();

        [JsonProperty("limitM")]
        public double LimitM { get; set; }

        [JsonProperty("commonLimitM")]
        public double CommonLimitM { get; set; }

        [JsonProperty("utilizationPct")]
        public double UtilizationPct { get; set; }

        [JsonProperty("reachable")]
        public bool Reachable { get; set; } = true;

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";
    }

    public class EgressFloorSummaryRow
    {
        [JsonProperty("levelName")]
        public string LevelName { get; set; } = "";

        [JsonProperty("habitableRoomCount")]
        public int HabitableRoomCount { get; set; }

        [JsonProperty("habitableAreaSqm")]
        public double HabitableAreaSqm { get; set; }

        [JsonProperty("exitCount")]
        public int ExitCount { get; set; }

        [JsonProperty("requireTwoExits")]
        public bool RequireTwoExits { get; set; }

        [JsonProperty("floorDiagonalM")]
        public double FloorDiagonalM { get; set; }

        [JsonProperty("maxExitSeparationM")]
        public double MaxExitSeparationM { get; set; }

        [JsonProperty("requiredSeparationM")]
        public double RequiredSeparationM { get; set; }

        [JsonProperty("maxWalkingDistM")]
        public double MaxWalkingDistM { get; set; }

        [JsonProperty("limitM")]
        public double LimitM { get; set; }

        [JsonProperty("maxCommonPathM")]
        public double MaxCommonPathM { get; set; }

        [JsonProperty("commonLimitM")]
        public double CommonLimitM { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";
    }

    public class EgressDoorCheckRow
    {
        [JsonProperty("elementId")]
        public long ElementId { get; set; }

        [JsonProperty("viewId")]
        public long ViewId { get; set; } = -1;

        [JsonProperty("levelName")]
        public string LevelName { get; set; } = "";

        [JsonProperty("doorLabel")]
        public string DoorLabel { get; set; } = "";

        [JsonProperty("spaceLocation")]
        public string SpaceLocation { get; set; } = "";

        [JsonProperty("kind")]
        public string Kind { get; set; } = "";

        [JsonProperty("widthCm")]
        public double WidthCm { get; set; }

        [JsonProperty("minWidthCm")]
        public double MinWidthCm { get; set; }

        [JsonProperty("swingDirectionOk")]
        public bool SwingDirectionOk { get; set; }

        [JsonProperty("swingText")]
        public string SwingText { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";
    }

    public class EgressIssueItem
    {
        [JsonProperty("code")]
        public string Code { get; set; } = "";

        [JsonProperty("group")]
        public string Group { get; set; } = "";

        [JsonProperty("severity")]
        public string Severity { get; set; } = "INFO";

        [JsonProperty("track")]
        public string Track { get; set; } = "法規檢討";

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("targetName")]
        public string TargetName { get; set; } = "";

        [JsonProperty("spaceLocation")]
        public string SpaceLocation { get; set; } = "";

        [JsonProperty("elementName")]
        public string ElementName { get; set; } = "";

        [JsonProperty("elementIdText")]
        public string ElementIdText { get; set; } = "";

        [JsonProperty("measuredValue")]
        public string MeasuredValue { get; set; } = "";

        [JsonProperty("limitValue")]
        public string LimitValue { get; set; } = "";

        [JsonProperty("message")]
        public string Message { get; set; } = "";

        [JsonProperty("suggestion")]
        public string Suggestion { get; set; } = "";

        [JsonProperty("viewId")]
        public long ViewId { get; set; } = -1;

        [JsonProperty("elementIds")]
        public List<long> ElementIds { get; set; } = new List<long>();
    }

    public class EgressAuditMeta
    {
        [JsonProperty("documentTitle")]
        public string DocumentTitle { get; set; } = "";

        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "";

        [JsonProperty("generatedAt")]
        public string GeneratedAt { get; set; } = "";

        [JsonProperty("elapsedMs")]
        public long ElapsedMs { get; set; }
    }

    public class EgressAuditSummary
    {
        [JsonProperty("floorCount")]
        public int FloorCount { get; set; }

        [JsonProperty("roomPathCount")]
        public int RoomPathCount { get; set; }

        [JsonProperty("worstWalkingDistM")]
        public double WorstWalkingDistM { get; set; }

        [JsonProperty("worstRoomLabel")]
        public string WorstRoomLabel { get; set; } = "-";

        [JsonProperty("worstCommonPathM")]
        public double WorstCommonPathM { get; set; }

        [JsonProperty("exitDoorCount")]
        public int ExitDoorCount { get; set; }

        [JsonProperty("wrongSwingDoorCount")]
        public int WrongSwingDoorCount { get; set; }

        [JsonProperty("blockerCount")]
        public int BlockerCount { get; set; }

        [JsonProperty("warningCount")]
        public int WarningCount { get; set; }

        [JsonProperty("infoCount")]
        public int InfoCount { get; set; }
    }

    public class EgressAuditResult
    {
        [JsonProperty("meta")]
        public EgressAuditMeta Meta { get; set; } = new EgressAuditMeta();

        [JsonProperty("summary")]
        public EgressAuditSummary Summary { get; set; } = new EgressAuditSummary();

        [JsonProperty("issues")]
        public List<EgressIssueItem> Issues { get; set; } = new List<EgressIssueItem>();

        [JsonProperty("roomPaths")]
        public List<EgressRoomPathResult> RoomPaths { get; set; } = new List<EgressRoomPathResult>();

        [JsonProperty("floorSummaries")]
        public List<EgressFloorSummaryRow> FloorSummaries { get; set; } = new List<EgressFloorSummaryRow>();

        [JsonProperty("doorChecks")]
        public List<EgressDoorCheckRow> DoorChecks { get; set; } = new List<EgressDoorCheckRow>();
    }

    public class EgressLevelChoice
    {
        public long LevelId { get; set; }
        public string LevelName { get; set; } = "";
        public int HabitableRoomCount { get; set; }
        public int ExitCount { get; set; }
        public bool HasEgressView { get; set; }
        public bool IsSelected { get; set; } = true;

        public string DisplayText => $"{LevelName} ({HabitableRoomCount}居室/{ExitCount}出口)";
    }
}
