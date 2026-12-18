using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace FireCompartmentQA.Models
{
    public class FireParameterAliases
    {
        [JsonProperty("compartmentType")]
        public List<string> CompartmentType { get; set; } = new List<string> { "防火區劃類型", "空間類型" };

        [JsonProperty("building")]
        public List<string> Building { get; set; } = new List<string> { "防火區劃棟別" };

        [JsonProperty("shaftGroup")]
        public List<string> ShaftGroup { get; set; } = new List<string> { "豎道群組編號" };
    }

    public class HighRiseRulesConfig
    {
        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonProperty("floorThreshold")]
        public int FloorThreshold { get; set; } = 11;

        [JsonProperty("occupancyGroup")]
        public string OccupancyGroup { get; set; } = "general";

        [JsonProperty("finishGrade")]
        public string FinishGrade { get; set; } = "nonCombustibleAll";

        [JsonProperty("limitUnfinishedSqm")]
        public double LimitUnfinishedSqm { get; set; } = 100.0;

        [JsonProperty("limitFlameRetardantSqm")]
        public double LimitFlameRetardantSqm { get; set; } = 200.0;

        [JsonProperty("limitNonCombustibleSqm")]
        public double LimitNonCombustibleSqm { get; set; } = 500.0;

        [JsonProperty("limitH2UnfinishedSqm")]
        public double LimitH2UnfinishedSqm { get; set; } = 200.0;

        [JsonProperty("limitH2FlameRetardantSqm")]
        public double LimitH2FlameRetardantSqm { get; set; } = 400.0;

        [JsonProperty("sprinklerDoubling")]
        public bool SprinklerDoubling { get; set; } = false;
    }

    public class ReconciliationConfig
    {
        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonProperty("maxAreaDiffSqm")]
        public double MaxAreaDiffSqm { get; set; } = 20.0;

        [JsonProperty("maxAreaDiffPercent")]
        public double MaxAreaDiffPercent { get; set; } = 2.0;

        [JsonProperty("checkMissingFloors")]
        public bool CheckMissingFloors { get; set; } = true;

        [JsonProperty("minRefFloorAreaSqm")]
        public double MinRefFloorAreaSqm { get; set; } = 10.0;
    }

    public class FireClassDefinition
    {
        [JsonProperty("canonicalName")]
        public string CanonicalName { get; set; } = "";

        [JsonProperty("aliases")]
        public List<string> Aliases { get; set; } = new List<string>();

        [JsonProperty("namingPattern")]
        public string NamingPattern { get; set; } = "";

        [JsonProperty("fillPatternNames")]
        public List<string> FillPatternNames { get; set; } = new List<string>();

        [JsonProperty("rgb")]
        public List<int> Rgb { get; set; } = new List<int> { 160, 160, 160 };

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";
    }

    public class FireDoorCheckConfig
    {
        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonProperty("fireNamePattern")]
        public string FireNamePattern { get; set; } = "(?i)(防火|60A|60B|F60|F30|遮煙|fire|smoke)";

        [JsonProperty("validRatingPattern")]
        public string ValidRatingPattern { get; set; } = "(?i)(60|1hr|1小時|F60|30|F30|90|120|2hr)";

        [JsonProperty("smokeCheckEnabled")]
        public bool SmokeCheckEnabled { get; set; } = true;

        [JsonProperty("smokeLocationPattern")]
        public string SmokeLocationPattern { get; set; } = "(?i)(昇降機|電梯|安全梯|排煙|管道間|檢修門|維修門|shaft|stair|elevator)";

        [JsonProperty("smokeRatingPattern")]
        public string SmokeRatingPattern { get; set; } = "(?i)(遮煙|smoke|60A|F60A|60B|F60B|(?<![A-Z])S(?![A-Z]))";
    }

    public class FormulaStandardsConfig
    {
        [JsonProperty("decimals")]
        public int Decimals { get; set; } = 2;

        [JsonProperty("angleToleranceDeg")]
        public double AngleToleranceDeg { get; set; } = 1.0;

        [JsonProperty("areaToleranceSqm")]
        public double AreaToleranceSqm { get; set; } = 0.05;

        [JsonProperty("areaUnitLabel")]
        public string AreaUnitLabel { get; set; } = "m²";

        [JsonProperty("enableOrthogonalDecomposition")]
        public bool EnableOrthogonalDecomposition { get; set; } = true;

        [JsonProperty("includeInnerLoopDeduction")]
        public bool IncludeInnerLoopDeduction { get; set; } = true;

        [JsonProperty("defaultFormulaStyle")]
        public string DefaultFormulaStyle { get; set; } = "permit_detailed";

        [JsonProperty("requireFormulaNoteInViews")]
        public bool RequireFormulaNoteInViews { get; set; } = true;
    }

    public class FireDrawingStandardsConfig
    {
        [JsonProperty("expectedViewTemplatePatterns")]
        public List<string> ExpectedViewTemplatePatterns { get; set; } = new List<string> { "防火區劃" };

        [JsonProperty("expectedLegendNamePatterns")]
        public List<string> ExpectedLegendNamePatterns { get; set; } = new List<string> { "防火區劃" };

        [JsonProperty("maxAreaNameLength")]
        public int MaxAreaNameLength { get; set; } = 14;

        [JsonProperty("tagOverlapThresholdSheetMm")]
        public double TagOverlapThresholdSheetMm { get; set; } = 3.5;

        [JsonProperty("forbidUnicodeEllipsis")]
        public bool ForbidUnicodeEllipsis { get; set; } = true;

        [JsonProperty("checkTextNoteAreaSync")]
        public bool CheckTextNoteAreaSync { get; set; } = true;

        [JsonProperty("textNoteSyncToleranceSqm")]
        public double TextNoteSyncToleranceSqm { get; set; } = 5.0;

        [JsonProperty("checkMicroFragmentation")]
        public bool CheckMicroFragmentation { get; set; } = true;

        [JsonProperty("microFragmentMinCount")]
        public int MicroFragmentMinCount { get; set; } = 6;

        [JsonProperty("microFragmentMaxAvgAreaSqm")]
        public double MicroFragmentMaxAvgAreaSqm { get; set; } = 150.0;

        [JsonProperty("highFireLoadContainerThresholdSqm")]
        public double HighFireLoadContainerThresholdSqm { get; set; } = 300.0;
    }

    public class FireCompartmentRules
    {
        [JsonProperty("schemaType")]
        public string SchemaType { get; set; } = "fire-compartment-qa";

        [JsonProperty("schemaVersion")]
        public string SchemaVersion { get; set; } = "1.0";

        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "台灣《建築技術規則》§79 嚴格基準（1,500 m²）";

        [JsonProperty("description")]
        public string Description { get; set; } = "";

        [JsonProperty("areaSchemeNamePatterns")]
        public List<string> AreaSchemeNamePatterns { get; set; } = new List<string> { "防火區劃面積", "防火區劃", "(?i)fire.?compartment" };

        [JsonProperty("referenceAreaSchemePatterns")]
        public List<string> ReferenceAreaSchemePatterns { get; set; } = new List<string> { "建築樓地板面積", "執照面積", "總樓地板面積", "容積樓地板面積", "(?i)gross.?building" };

        [JsonProperty("parameterAliases")]
        public FireParameterAliases ParameterAliases { get; set; } = new FireParameterAliases();

        [JsonProperty("generalLimitSqm")]
        public double GeneralLimitSqm { get; set; } = 1500.0;

        [JsonProperty("warnRatio")]
        public double WarnRatio { get; set; } = 0.90;

        [JsonProperty("sprinklerDoublingEnabled")]
        public bool SprinklerDoublingEnabled { get; set; } = false;

        [JsonProperty("sprinklerMultiplier")]
        public double SprinklerMultiplier { get; set; } = 2.0;

        [JsonProperty("highRiseRules")]
        public HighRiseRulesConfig HighRiseRules { get; set; } = new HighRiseRulesConfig();

        [JsonProperty("verticalShaftMaxCumulativeSqm")]
        public double VerticalShaftMaxCumulativeSqm { get; set; } = 1500.0;

        [JsonProperty("verticalShaftWarnRatio")]
        public double VerticalShaftWarnRatio { get; set; } = 0.90;

        [JsonProperty("flagSingleFloorIsolatedShaft")]
        public bool FlagSingleFloorIsolatedShaft { get; set; } = true;

        [JsonProperty("reconciliation")]
        public ReconciliationConfig Reconciliation { get; set; } = new ReconciliationConfig();

        [JsonProperty("classDefinitions")]
        public Dictionary<string, FireClassDefinition> ClassDefinitions { get; set; } = CreateDefaultClasses();

        [JsonProperty("typeTypoAlerts")]
        public List<string> TypeTypoAlerts { get; set; } = new List<string> { "垂直束道", "垂直數道", "垂直樹道" };

        [JsonProperty("highFireLoadKeywords")]
        public List<string> HighFireLoadKeywords { get; set; } = new List<string> { "變電", "受電", "高壓電", "發電機", "儲油", "油庫", "鍋爐", "中央廚房", "商用廚房", "垃圾", "資源回收" };

        [JsonProperty("kitchenKeywords")]
        public List<string> KitchenKeywords { get; set; } = new List<string> { "廚房", "商業廚房", "中央廚房", "營業廚房", "配膳廚房" };

        [JsonProperty("largeSpaceValidKeywords")]
        public List<string> LargeSpaceValidKeywords { get; set; } = new List<string> { "停車", "車道", "坡道", "廠房", "作業", "場館", "運動", "體育", "觀眾", "劇院", "集會", "大廳", "挑空", "中庭", "warehouse", "parking" };

        [JsonProperty("nonLargeSpaceSuspiciousKeywords")]
        public List<string> NonLargeSpaceSuspiciousKeywords { get; set; } = new List<string> { "辦公", "客房", "住宅", "臥室", "廁所", "浴室", "茶水間", "會議室" };

        [JsonProperty("fireDoorCheck")]
        public FireDoorCheckConfig FireDoorCheck { get; set; } = new FireDoorCheckConfig();

        [JsonProperty("drawingStandards")]
        public FireDrawingStandardsConfig DrawingStandards { get; set; } = new FireDrawingStandardsConfig();

        [JsonProperty("formulaStandards")]
        public FormulaStandardsConfig FormulaStandards { get; set; } = new FormulaStandardsConfig();

        private static Dictionary<string, FireClassDefinition> CreateDefaultClasses()
        {
            return new Dictionary<string, FireClassDefinition>(StringComparer.OrdinalIgnoreCase)
            {
                {
                    "C", new FireClassDefinition
                    {
                        CanonicalName = "一小時防火時效",
                        Aliases = new List<string> { "一小時防火時效", "1小時防火時效", "一般區劃", "C類" },
                        NamingPattern = "^[A-Za-z0-9]*C[0-9]+(_[0-9]+)?$",
                        FillPatternNames = new List<string> { "鋼", "Steel", "ANSI32" },
                        Rgb = new List<int> { 150, 150, 150 },
                        CodeArticle = "建築技術規則建築設計施工編 §79"
                    }
                },
                {
                    "A", new FireClassDefinition
                    {
                        CanonicalName = "停車空間／大空間自成區劃",
                        Aliases = new List<string> { "停車空間／大空間自成區劃", "停車空間及大空間自成區劃", "停車空間及作業廠房", "大空間自成區劃", "免區劃空間", "A類" },
                        NamingPattern = "^[A-Za-z0-9]*A([0-9]+(_[0-9]+)?)?$",
                        FillPatternNames = new List<string> { "對角交叉填充線 3mm", "對角交叉填充線", "Diagonal Crosshatch 3mm" },
                        Rgb = new List<int> { 180, 180, 180 },
                        CodeArticle = "建築技術規則建築設計施工編 §79-1"
                    }
                },
                {
                    "B", new FireClassDefinition
                    {
                        CanonicalName = "垂直豎道區劃",
                        Aliases = new List<string> { "垂直豎道區劃", "垂直管線豎道", "豎道區劃", "垂直區劃", "B類" },
                        NamingPattern = "^[A-Za-z0-9]*B[0-9]+([_\\-][0-9]+)?$",
                        FillPatternNames = new List<string> { "<單色填滿>", "<Solid fill>", "Solid fill", "單色填滿" },
                        Rgb = new List<int> { 160, 160, 160 },
                        CodeArticle = "建築技術規則建築設計施工編 §79-2"
                    }
                }
            };
        }

        public double GetEffectiveGeneralLimitSqm()
        {
            double baseLim = GeneralLimitSqm > 0 ? GeneralLimitSqm : 1500.0;
            double mult = SprinklerMultiplier > 0 ? SprinklerMultiplier : 2.0;
            return SprinklerDoublingEnabled ? baseLim * mult : baseLim;
        }

        public double GetEffectiveHighRiseLimitSqm(out string articleClause)
        {
            HighRiseRulesConfig hr = HighRiseRules ?? new HighRiseRulesConfig();
            bool isH2 = string.Equals((hr.OccupancyGroup ?? "").Trim(), "H-2", StringComparison.OrdinalIgnoreCase);
            string grade = (hr.FinishGrade ?? "nonCombustibleAll").Trim();

            double baseLim;
            if (string.Equals(grade, "general", StringComparison.OrdinalIgnoreCase))
            {
                baseLim = isH2
                    ? (hr.LimitH2UnfinishedSqm > 0 ? hr.LimitH2UnfinishedSqm : 200.0)
                    : (hr.LimitUnfinishedSqm > 0 ? hr.LimitUnfinishedSqm : 100.0);
                articleClause = isH2 ? "建築技術規則 §83第1款(H-2組)" : "建築技術規則 §83第1款";
            }
            else if (string.Equals(grade, "nonCombustibleAbove120cm", StringComparison.OrdinalIgnoreCase))
            {
                baseLim = isH2
                    ? (hr.LimitH2FlameRetardantSqm > 0 ? hr.LimitH2FlameRetardantSqm : 400.0)
                    : (hr.LimitFlameRetardantSqm > 0 ? hr.LimitFlameRetardantSqm : 200.0);
                articleClause = isH2 ? "建築技術規則 §83第2款(H-2組)" : "建築技術規則 §83第2款";
            }
            else
            {
                baseLim = hr.LimitNonCombustibleSqm > 0 ? hr.LimitNonCombustibleSqm : 500.0;
                articleClause = "建築技術規則 §83第3款";
            }

            double mult = SprinklerMultiplier > 0 ? SprinklerMultiplier : 2.0;
            if (hr.SprinklerDoubling)
            {
                articleClause += "＋自動滅火設備折半免計";
                return baseLim * mult;
            }
            return baseLim;
        }

        public double GetEffectiveHighRiseNonCombustibleLimitSqm()
        {
            return GetEffectiveHighRiseLimitSqm(out _);
        }

        public static Regex ToRegex(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return null;
            RegexOptions opts = RegexOptions.Compiled;
            string src = pattern.Trim();
            if (src.StartsWith("(?i)", StringComparison.Ordinal))
            {
                opts |= RegexOptions.IgnoreCase;
                src = src.Substring(4);
            }
            return new Regex(src, opts);
        }

        public static FireCompartmentRules LoadFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException("找不到防火區劃規則設定 JSON 檔。", filePath);
            }
            string raw = File.ReadAllText(filePath, Encoding.UTF8);
            if (raw.Length > 0 && raw[0] == '\uFEFF') raw = raw.Substring(1);
            FireCompartmentRules rules = JsonConvert.DeserializeObject<FireCompartmentRules>(raw);
            if (rules == null)
            {
                throw new InvalidDataException("規則檔 JSON 解析結果為空。");
            }
            if (rules.ParameterAliases == null) rules.ParameterAliases = new FireParameterAliases();
            if (rules.HighRiseRules == null) rules.HighRiseRules = new HighRiseRulesConfig();
            if (rules.Reconciliation == null) rules.Reconciliation = new ReconciliationConfig();
            if (rules.ClassDefinitions == null || rules.ClassDefinitions.Count == 0) rules.ClassDefinitions = CreateDefaultClasses();
            if (rules.KitchenKeywords == null || rules.KitchenKeywords.Count == 0) rules.KitchenKeywords = new List<string> { "廚房", "商業廚房", "中央廚房", "營業廚房", "配膳廚房" };
            if (rules.FireDoorCheck == null) rules.FireDoorCheck = new FireDoorCheckConfig();
            if (rules.DrawingStandards == null) rules.DrawingStandards = new FireDrawingStandardsConfig();
            if (rules.FormulaStandards == null) rules.FormulaStandards = new FormulaStandardsConfig();
            return rules;
        }
    }
}
