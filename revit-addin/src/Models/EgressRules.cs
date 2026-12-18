using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace EgressPathQA.Models
{
    public class EgressLimitsConfig
    {
        [JsonProperty("maxWalkingDistanceM")]
        public double MaxWalkingDistanceM { get; set; } = 50.0;

        [JsonProperty("windowlessOrBasementLimitM")]
        public double WindowlessOrBasementLimitM { get; set; } = 30.0;

        [JsonProperty("warningUtilizationPct")]
        public double WarningUtilizationPct { get; set; } = 90.0;

        [JsonProperty("commonPathRatio")]
        public double CommonPathRatio { get; set; } = 0.5;

        [JsonProperty("requireTwoExitsAboveAreaSqm")]
        public double RequireTwoExitsAboveAreaSqm { get; set; } = 200.0;

        [JsonProperty("requireTwoExitsAboveFloor")]
        public int RequireTwoExitsAboveFloor { get; set; } = 6;

        [JsonProperty("hasSprinklerSystem")]
        public bool HasSprinklerSystem { get; set; } = false;

        [JsonProperty("exitSeparationRatioNoSprinkler")]
        public double ExitSeparationRatioNoSprinkler { get; set; } = 0.5;

        [JsonProperty("exitSeparationRatioSprinkler")]
        public double ExitSeparationRatioSprinkler { get; set; } = 0.3333;

        [JsonProperty("minExitDoorWidthCm")]
        public double MinExitDoorWidthCm { get; set; } = 90.0;

        [JsonProperty("minSmokeLobbyAreaSqm")]
        public double MinSmokeLobbyAreaSqm { get; set; } = 4.0;

        [JsonProperty("minCombinedSmokeLobbyAreaSqm")]
        public double MinCombinedSmokeLobbyAreaSqm { get; set; } = 10.0;

        [JsonProperty("exitWidthCmPer100Sqm")]
        public double ExitWidthCmPer100Sqm { get; set; } = 60.0;

        [JsonProperty("evacuationFloorKeywordPattern")]
        public string EvacuationFloorKeywordPattern { get; set; } = @"(?i)(?:^|\b)1\s*F(?:L)?(?:\b|$)|一樓|避難層";
    }

    public class EgressKeywordsConfig
    {
        [JsonProperty("habitableRoomKeywords")]
        public List<string> HabitableRoomKeywords { get; set; } = new List<string> { "辦公", "會議", "教室", "客廳", "臥", "餐廳", "商業", "商場", "Office", "Meeting", "Classroom" };

        [JsonProperty("nonHabitableExcludeKeywords")]
        public List<string> NonHabitableExcludeKeywords { get; set; } = new List<string> { "梯", "Stair", "排煙室", "前室", "梯廳", "管道", "Shaft", "廁", "浴", "衛", "WC", "陽台", "走廊", "Corridor", "玄關", "儲藏", "停車", "車道" };

        [JsonProperty("stairExitKeywords")]
        public List<string> StairExitKeywords { get; set; } = new List<string> { "安全梯", "特別安全梯", "直通梯", "樓梯", "梯間", "Stair" };

        [JsonProperty("smokeLobbyKeywords")]
        public List<string> SmokeLobbyKeywords { get; set; } = new List<string> { "排煙室", "前室", "Smoke Lobby", "Vestibule" };

        [JsonProperty("combinedSmokeLobbyKeywords")]
        public List<string> CombinedSmokeLobbyKeywords { get; set; } = new List<string> { "緊急昇降機", "共同排煙", "兼作", "Combined" };

        [JsonProperty("exteriorExitKeywords")]
        public List<string> ExteriorExitKeywords { get; set; } = new List<string> { "避難層出入口", "逃生出口", "安全出口", "主入口", "大門", "外門", "Exit", "Egress" };
    }

    public class EgressDrawingStandardsConfig
    {
        [JsonProperty("egressViewPrefix")]
        public string EgressViewPrefix { get; set; } = "步行距離檢討 ";

        [JsonProperty("defaultViewScale")]
        public int DefaultViewScale { get; set; } = 200;
    }

    public class EgressRules
    {
        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "台灣建技規避難檢核標準版";

        [JsonProperty("description")]
        public string Description { get; set; } = "";

        [JsonProperty("limits")]
        public EgressLimitsConfig Limits { get; set; } = new EgressLimitsConfig();

        [JsonProperty("keywords")]
        public EgressKeywordsConfig Keywords { get; set; } = new EgressKeywordsConfig();

        [JsonProperty("drawingStandards")]
        public EgressDrawingStandardsConfig DrawingStandards { get; set; } = new EgressDrawingStandardsConfig();

        public static EgressRules LoadFromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                throw new FileNotFoundException("找不到逃生動線規則 JSON 檔案。", path);
            }
            string raw = File.ReadAllText(path, Encoding.UTF8);
            EgressRules rules = JsonConvert.DeserializeObject<EgressRules>(raw) ?? new EgressRules();
            if (rules.Limits == null) rules.Limits = new EgressLimitsConfig();
            if (rules.Keywords == null) rules.Keywords = new EgressKeywordsConfig();
            if (rules.DrawingStandards == null) rules.DrawingStandards = new EgressDrawingStandardsConfig();
            return rules;
        }

        public EgressRules Clone()
        {
            string json = JsonConvert.SerializeObject(this);
            return JsonConvert.DeserializeObject<EgressRules>(json) ?? new EgressRules();
        }

        public static Regex ToRegex(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return null;
            RegexOptions opts = RegexOptions.Compiled;
            string body = pattern;
            if (body.StartsWith("(?i)", StringComparison.Ordinal))
            {
                opts |= RegexOptions.IgnoreCase;
                body = body.Substring(4);
            }
            return new Regex(body, opts);
        }

        public bool ContainsKeyword(string text, IEnumerable<string> keywords)
        {
            if (string.IsNullOrWhiteSpace(text) || keywords == null) return false;
            foreach (string kw in keywords)
            {
                if (!string.IsNullOrWhiteSpace(kw) && text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsBasementLevel(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return false;
            return Regex.IsMatch(levelName, @"(?i)(?:^|\b)B\s*\d+|地下\s*\d*");
        }

        public bool IsEvacuationFloor(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return false;
            try
            {
                Regex rx = ToRegex(Limits?.EvacuationFloorKeywordPattern);
                if (rx != null) return rx.IsMatch(levelName);
            }
            catch { }
            return Regex.IsMatch(levelName, @"(?i)(?:^|\b)1\s*F(?:L)?(?:\b|$)|一樓|避難層");
        }

        public static int? ParseFloorNumber(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return null;
            Match bm = Regex.Match(levelName, @"(?i)(?:B|地下)\s*(\d+)");
            if (bm.Success && int.TryParse(bm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bn))
            {
                return -bn;
            }
            Match fm = Regex.Match(levelName, @"(?i)(\d+)\s*F");
            if (fm.Success && int.TryParse(fm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fn))
            {
                return fn;
            }
            return null;
        }
    }
}
