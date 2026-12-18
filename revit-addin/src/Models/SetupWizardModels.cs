using System.Collections.Generic;

namespace FireCompartmentQA.Models
{
    public class MissingLevelItem
    {
        public long LevelId { get; set; }
        public string LevelName { get; set; } = "";
        public double ElevationM { get; set; }
        public bool IsSelected { get; set; } = true;

        public string DisplayText
        {
            get { return LevelName + " (" + ElevationM.ToString("F2") + " m)"; }
        }
    }

    public class SetupPreflightState
    {
        public string DocumentTitle { get; set; } = "";
        public bool FireSchemeExists { get; set; }
        public long FireSchemeId { get; set; } = -1;
        public string FireSchemeName { get; set; } = "";

        public bool TypeParamBound { get; set; }
        public bool BuildingParamBound { get; set; }
        public bool ShaftParamBound { get; set; }
        public bool FormulaParamBound { get; set; }

        public bool ScheduleExists { get; set; }
        public string ExistingScheduleName { get; set; } = "";

        public bool ColorFillSchemeExists { get; set; }
        public string ExistingColorFillName { get; set; } = "";

        public bool ViewTemplateExists { get; set; }
        public string ExistingViewTemplateName { get; set; } = "";

        public bool CompactAreaTagExists { get; set; }
        public string ExistingAreaTagName { get; set; } = "";

        public bool PureLegendViewExists { get; set; }
        public string ExistingPureLegendName { get; set; } = "";
        public bool HasAnyBaseLegendInModel { get; set; }

        public bool RegulationLegendViewExists { get; set; }
        public string ExistingRegulationLegendName { get; set; } = "";

        public int FireAreaPlanViewCount { get; set; }
        public int TotalModelLevelCount { get; set; }
        public int PlacedFireAreaCount { get; set; }
        public long ActiveFirePlanViewId { get; set; } = -1;
        public string ActiveFirePlanViewName { get; set; } = "";
        public List<MissingLevelItem> MissingAreaPlanLevels { get; set; } = new List<MissingLevelItem>();

        public string SharedParamsFilePath { get; set; } = "";
        public bool SharedParamsFileExists { get; set; }
        public List<string> AvailableSchemes { get; set; } = new List<string>();
    }

    public class SetupExecutionOptions
    {
        public bool BindSharedParameters { get; set; } = true;
        public bool CreateMissingAreaPlans { get; set; } = true;
        public List<long> SelectedMissingLevelIds { get; set; } = new List<long>();
        public int DefaultViewScale { get; set; } = 300;

        public bool CreateOrUpdateViewTemplate { get; set; } = true;
        public bool HideBoundaryLinesInTemplate { get; set; } = true;
        public bool ApplyTemplateToFireViews { get; set; } = true;
        public bool CreateCompactAreaTag { get; set; } = true;

        public bool CreateSchedule { get; set; } = true;
        public bool ConfigureColorFill { get; set; } = true;
        public bool ApplyColorFillToExistingViews { get; set; } = true;

        public bool CreatePureLegendView { get; set; } = true;
        public bool OverwriteLegendContent { get; set; } = false;
        public bool CreateRegulationFormulaView { get; set; } = true;
        public bool WriteFloorFormulaTextNotes { get; set; } = true;
        public bool WriteAreaFormulaParameter { get; set; } = true;
        public bool PlaceInAreaFormulaNotes { get; set; } = true;
        public bool IncludeRegulatoryInAreaNote { get; set; } = true;
        public long TargetViewId { get; set; } = -1;
        public string FormulaStyle { get; set; } = "permit_detailed";

        public string SharedParamsFilePath { get; set; } = "";
        public string RulesFilePath { get; set; } = "";
        public long TargetAreaSchemeId { get; set; } = -1;
    }

    public class SetupExecutionResult
    {
        public bool Succeeded { get; set; }
        public List<string> Logs { get; set; } = new List<string>();
        public string ErrorMessage { get; set; } = "";
    }
}
