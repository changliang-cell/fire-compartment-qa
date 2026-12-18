using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace FireCompartmentQA.Models
{
    public class FireAuditRunOptions
    {
        public string RulesFilePath { get; set; } = "";
        public long SelectedFireSchemeId { get; set; } = -1;
        public long SelectedReferenceSchemeId { get; set; } = -1;
        public bool CheckDoors { get; set; } = true;
        public bool CheckDrawingStandards { get; set; } = true;
        public bool CheckReconciliation { get; set; } = true;
    }

    public class AreaSchemeChoice
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public int AreaCount { get; set; }

        public string DisplayText
        {
            get { return Name + " (" + AreaCount + " 區)"; }
        }
    }

    public class SchemeDiscoveryResult
    {
        public string DocumentTitle { get; set; } = "";
        public List<AreaSchemeChoice> Schemes { get; set; } = new List<AreaSchemeChoice>();
        public long SuggestedFireSchemeId { get; set; } = -1;
        public long SuggestedReferenceSchemeId { get; set; } = -1;
        public string ParameterSummary { get; set; } = "";
    }

    public class AreaBoundaryLoopSnapshot
    {
        public List<double[]> PointsMm { get; set; } = new List<double[]>();
        public bool HasNonLinearEdge { get; set; }
    }

    public class FireAreaSnapshot
    {
        public long ElementId { get; set; }
        public string Name { get; set; } = "";
        public string Level { get; set; } = "";
        public string Building { get; set; } = "";
        public string CompartmentType { get; set; } = "";
        public string ShaftGroup { get; set; } = "";
        public string Comments { get; set; } = "";
        public double AreaSqm { get; set; }
        public bool IsPlaced { get; set; }
        public long ViewId { get; set; }
        public List<AreaBoundaryLoopSnapshot> BoundaryLoops { get; set; } = new List<AreaBoundaryLoopSnapshot>();
    }

    public class FireTextNoteSnapshot
    {
        public long ElementId { get; set; }
        public string Level { get; set; } = "";
        public string Text { get; set; } = "";
        public double StatedAreaSqm { get; set; }
        public double ExpectedFloorAreaSqm { get; set; }
        public long ViewId { get; set; }
    }

    public class FireAreaPlanViewSnapshot
    {
        public long ViewId { get; set; }
        public string ViewName { get; set; } = "";
        public string Level { get; set; } = "";
        public bool HasViewTemplate { get; set; }
        public string ViewTemplateName { get; set; } = "";
        public bool IsPlacedOnSheet { get; set; }
        public long SheetId { get; set; }
        public bool AreaBoundaryLinesVisible { get; set; }
        public bool HasColorFillScheme { get; set; }
        public string ColorFillParamName { get; set; } = "";
        public bool HasColorFillPatternIssue { get; set; }
        public string ColorFillNote { get; set; } = "";
        public int UntaggedAreaCount { get; set; }
        public int OverlappingTagCount { get; set; }
    }

    public class FireModelSnapshot
    {
        public string DocumentTitle { get; set; } = "RevitProject";
        public bool FireSchemeFound { get; set; }
        public string FireSchemeName { get; set; } = "";
        public bool ReferenceSchemeFound { get; set; }
        public string ReferenceSchemeName { get; set; } = "";
        public List<string> MissingSharedParams { get; set; } = new List<string>();
        public bool UsedLegacyTypeAlias { get; set; }
        public List<FireAreaSnapshot> Areas { get; set; } = new List<FireAreaSnapshot>();
        public Dictionary<string, double> ReferenceFloorTotalsSqm { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public int TotalFireDoorCount { get; set; }
        public List<long> FireDoorsMissingRating { get; set; } = new List<long>();
        public int SmokeDoorsCheckedCount { get; set; }
        public List<long> SmokeDoorsMissingMarking { get; set; } = new List<long>();
        public List<FireTextNoteSnapshot> TextNotes { get; set; } = new List<FireTextNoteSnapshot>();
        public bool MissingPureLegendView { get; set; }
        public bool HasRegulationFormulaLegendView { get; set; }
        public List<FireAreaPlanViewSnapshot> AreaPlanViews { get; set; } = new List<FireAreaPlanViewSnapshot>();
        public bool RunDoorCheck { get; set; } = true;
        public bool RunDrawingCheck { get; set; } = true;
        public bool RunReconciliationCheck { get; set; } = true;
    }

    public class FireAuditMeta
    {
        [JsonProperty("documentTitle")]
        public string DocumentTitle { get; set; } = "";

        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "";

        [JsonProperty("fireSchemeName")]
        public string FireSchemeName { get; set; } = "";

        [JsonProperty("referenceSchemeName")]
        public string ReferenceSchemeName { get; set; } = "";

        [JsonProperty("generatedAt")]
        public string GeneratedAt { get; set; } = "";

        [JsonProperty("elapsedMs")]
        public long ElapsedMs { get; set; }
    }

    public class FireAuditSummary
    {
        [JsonProperty("totalAreaCount")]
        public int TotalAreaCount { get; set; }

        [JsonProperty("totalFireAreaSqm")]
        public double TotalFireAreaSqm { get; set; }

        [JsonProperty("cMaxAreaSqm")]
        public double CMaxAreaSqm { get; set; }

        [JsonProperty("effectiveCLimitSqm")]
        public double EffectiveCLimitSqm { get; set; }

        [JsonProperty("bMaxCumulativeSqm")]
        public double BMaxCumulativeSqm { get; set; }

        [JsonProperty("verticalShaftLimitSqm")]
        public double VerticalShaftLimitSqm { get; set; }

        [JsonProperty("blockerCount")]
        public int BlockerCount { get; set; }

        [JsonProperty("warningCount")]
        public int WarningCount { get; set; }

        [JsonProperty("infoCount")]
        public int InfoCount { get; set; }

        [JsonProperty("fireDoorCheckedCount")]
        public int FireDoorCheckedCount { get; set; }

        [JsonProperty("formulaDecomposedCount")]
        public int FormulaDecomposedCount { get; set; }

        [JsonProperty("formulaTotalCount")]
        public int FormulaTotalCount { get; set; }

        [JsonProperty("formulaMismatchCount")]
        public int FormulaMismatchCount { get; set; }
    }

    public class AreaFormulaItem
    {
        [JsonProperty("elementId")]
        public long ElementId { get; set; }

        [JsonProperty("building")]
        public string Building { get; set; } = "";

        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("classCode")]
        public string ClassCode { get; set; } = "";

        [JsonProperty("compartmentType")]
        public string CompartmentType { get; set; } = "";

        [JsonProperty("comments")]
        public string Comments { get; set; } = "";

        [JsonProperty("shapeType")]
        public string ShapeType { get; set; } = "";

        [JsonProperty("geometricFormula")]
        public string GeometricFormula { get; set; } = "";

        [JsonProperty("formulaAreaSqm")]
        public double FormulaAreaSqm { get; set; }

        [JsonProperty("modelAreaSqm")]
        public double ModelAreaSqm { get; set; }

        [JsonProperty("deltaSqm")]
        public double DeltaSqm { get; set; }

        [JsonProperty("isDecomposed")]
        public bool IsDecomposed { get; set; }

        [JsonProperty("withinTolerance")]
        public bool WithinTolerance { get; set; } = true;

        [JsonProperty("undecomposedReason")]
        public string UndecomposedReason { get; set; } = "";

        [JsonProperty("sprinklerFormula")]
        public string SprinklerFormula { get; set; } = "";

        [JsonProperty("regulatoryFormula")]
        public string RegulatoryFormula { get; set; } = "";

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("viewId")]
        public long ViewId { get; set; }
    }

    public class FireIssueItem
    {
        [JsonProperty("code")]
        public string Code { get; set; } = "";

        [JsonProperty("group")]
        public string Group { get; set; } = "";

        [JsonProperty("severity")]
        public string Severity { get; set; } = "INFO";

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("building")]
        public string Building { get; set; } = "-";

        [JsonProperty("level")]
        public string Level { get; set; } = "-";

        [JsonProperty("targetName")]
        public string TargetName { get; set; } = "";

        [JsonProperty("message")]
        public string Message { get; set; } = "";

        [JsonProperty("measuredValue")]
        public string MeasuredValue { get; set; } = "";

        [JsonProperty("limitValue")]
        public string LimitValue { get; set; } = "";

        [JsonProperty("suggestion")]
        public string Suggestion { get; set; } = "";

        [JsonProperty("elementIds")]
        public List<long> ElementIds { get; set; } = new List<long>();

        [JsonProperty("viewId")]
        public long ViewId { get; set; }

        [JsonProperty("sheetId")]
        public long SheetId { get; set; }

        [JsonIgnore]
        public string ElementIdText
        {
            get
            {
                if (ElementIds == null || ElementIds.Count == 0) return "";
                int take = Math.Min(6, ElementIds.Count);
                List<string> parts = new List<string>(take);
                for (int i = 0; i < take; i++) parts.Add(ElementIds[i].ToString());
                return string.Join(", ", parts) + (ElementIds.Count > 6 ? " ..." : "");
            }
        }
    }

    public class FloorSummaryRow
    {
        [JsonProperty("building")]
        public string Building { get; set; } = "";

        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("floorNumber")]
        public int? FloorNumber { get; set; }

        [JsonProperty("cCount")]
        public int CCount { get; set; }

        [JsonProperty("cAreaSqm")]
        public double CAreaSqm { get; set; }

        [JsonProperty("cMaxAreaSqm")]
        public double CMaxAreaSqm { get; set; }

        [JsonProperty("aCount")]
        public int ACount { get; set; }

        [JsonProperty("aAreaSqm")]
        public double AAreaSqm { get; set; }

        [JsonProperty("bCount")]
        public int BCount { get; set; }

        [JsonProperty("bAreaSqm")]
        public double BAreaSqm { get; set; }

        [JsonProperty("totalAreaSqm")]
        public double TotalAreaSqm { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("calculationFormula")]
        public string CalculationFormula { get; set; } = "";

        [JsonProperty("areaListFormula")]
        public string AreaListFormula { get; set; } = "";

        [JsonIgnore]
        public string CDisplay
        {
            get { return CCount + " 區 / " + CAreaSqm.ToString("N2"); }
        }

        [JsonIgnore]
        public string ADisplay
        {
            get { return ACount + " 區 / " + AAreaSqm.ToString("N2"); }
        }

        [JsonIgnore]
        public string BDisplay
        {
            get { return BCount + " 區 / " + BAreaSqm.ToString("N2"); }
        }
    }

    public class ShaftSummaryRow
    {
        [JsonProperty("building")]
        public string Building { get; set; } = "";

        [JsonProperty("shaftGroup")]
        public string ShaftGroup { get; set; } = "";

        [JsonProperty("levelCount")]
        public int LevelCount { get; set; }

        [JsonProperty("levelsText")]
        public string LevelsText { get; set; } = "";

        [JsonProperty("cumulativeAreaSqm")]
        public double CumulativeAreaSqm { get; set; }

        [JsonProperty("limitSqm")]
        public double LimitSqm { get; set; }

        [JsonProperty("utilizationPct")]
        public double UtilizationPct { get; set; }

        [JsonProperty("isIsolatedSingleFloor")]
        public bool IsIsolatedSingleFloor { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("spaceDescription")]
        public string SpaceDescription { get; set; } = "";

        [JsonProperty("compactFormula")]
        public string CompactFormula { get; set; } = "";

        [JsonProperty("detailedFormula")]
        public string DetailedFormula { get; set; } = "";

        [JsonProperty("elementIds")]
        public List<long> ElementIds { get; set; } = new List<long>();

        [JsonProperty("sampleViewId")]
        public long SampleViewId { get; set; }

        [JsonIgnore]
        public string IsolatedDisplay
        {
            get { return IsIsolatedSingleFloor ? "是 (待查)" : "否"; }
        }
    }

    public class ReconciliationRow
    {
        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("fireAreaSqm")]
        public double FireAreaSqm { get; set; }

        [JsonProperty("referenceAreaSqm")]
        public double ReferenceAreaSqm { get; set; }

        [JsonProperty("diffSqm")]
        public double DiffSqm { get; set; }

        [JsonProperty("diffPercent")]
        public double DiffPercent { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("notes")]
        public string Notes { get; set; } = "";
    }

    public class FireAuditResult
    {
        [JsonProperty("meta")]
        public FireAuditMeta Meta { get; set; } = new FireAuditMeta();

        [JsonProperty("summary")]
        public FireAuditSummary Summary { get; set; } = new FireAuditSummary();

        [JsonProperty("issues")]
        public List<FireIssueItem> Issues { get; set; } = new List<FireIssueItem>();

        [JsonProperty("floorSummaries")]
        public List<FloorSummaryRow> FloorSummaries { get; set; } = new List<FloorSummaryRow>();

        [JsonProperty("shaftSummaries")]
        public List<ShaftSummaryRow> ShaftSummaries { get; set; } = new List<ShaftSummaryRow>();

        [JsonProperty("reconciliations")]
        public List<ReconciliationRow> Reconciliations { get; set; } = new List<ReconciliationRow>();

        [JsonProperty("formulaItems")]
        public List<AreaFormulaItem> FormulaItems { get; set; } = new List<AreaFormulaItem>();

        [JsonProperty("permitFormulaReportText")]
        public string PermitFormulaReportText { get; set; } = "";
    }
}
