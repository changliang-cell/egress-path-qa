using System.Collections.Generic;

namespace EgressPathQA.Models
{
    public class EgressSetupPreflightState
    {
        public string DocumentTitle { get; set; } = "";
        public bool SharedParamsAllBound { get; set; }
        public int BoundParamCount { get; set; }
        public string SharedParamsFilePath { get; set; } = "";
        public bool SharedParamsFileExists { get; set; }

        public bool PathTagFamilyLoaded { get; set; }
        public string PathTagFamilyName { get; set; } = "";
        public bool EgressScheduleExists { get; set; }
        public string ExistingScheduleName { get; set; } = "";
        public bool PureLegendExists { get; set; }
        public bool HasAnyBaseLegend { get; set; }
        public bool SummaryViewExists { get; set; }

        public int TotalAuditableRooms { get; set; }
        public List<EgressLevelChoice> AuditableLevels { get; set; } = new List<EgressLevelChoice>();
    }

    public class EgressSetupExecutionOptions
    {
        public string RulesFilePath { get; set; } = "";
        public string SharedParamsFilePath { get; set; } = "";
        public double? MaxWalkingDistanceOverrideM { get; set; }
        public bool? HasSprinklerOverride { get; set; }

        public bool BindSharedParameters { get; set; } = true;
        public bool CreateEgressFloorPlans { get; set; } = true;
        public int ViewScale { get; set; } = 200;
        public List<long> SelectedLevelIds { get; set; } = new List<long>();

        public bool CreatePathOfTravelLines { get; set; } = true;
        public bool ClearPreviousEgressLinesInView { get; set; } = true;
        public bool ColorizePathsByStatus { get; set; } = true;
        public bool DrawCommonPathOverlay { get; set; } = true;
        public bool DrawExitSeparationLine { get; set; } = true;
        public bool PlacePathTagsOrNotes { get; set; } = true;
        public bool WriteFloorSummaryNotes { get; set; } = true;
        public bool CreateLegendAndSummaryView { get; set; } = true;
        public bool CreateEgressSchedule { get; set; } = true;
    }

    public class EgressSetupExecutionResult
    {
        public bool Succeeded { get; set; }
        public string ErrorMessage { get; set; } = "";
        public List<string> Logs { get; set; } = new List<string>();
    }
}
