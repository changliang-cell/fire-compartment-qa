using System.Collections.Generic;

namespace FireCompartmentQA.Models
{
    public class SetupPreflightState
    {
        public string DocumentTitle { get; set; } = "";
        public bool FireSchemeExists { get; set; }
        public long FireSchemeId { get; set; } = -1;
        public string FireSchemeName { get; set; } = "";

        public bool TypeParamBound { get; set; }
        public bool BuildingParamBound { get; set; }
        public bool ShaftParamBound { get; set; }

        public bool ScheduleExists { get; set; }
        public string ExistingScheduleName { get; set; } = "";

        public bool ColorFillSchemeExists { get; set; }
        public string ExistingColorFillName { get; set; } = "";

        public int FireAreaPlanViewCount { get; set; }
        public string SharedParamsFilePath { get; set; } = "";
        public bool SharedParamsFileExists { get; set; }
        public List<string> AvailableSchemes { get; set; } = new List<string>();
    }

    public class SetupExecutionOptions
    {
        public bool BindSharedParameters { get; set; } = true;
        public bool CreateSchedule { get; set; } = true;
        public bool ConfigureColorFill { get; set; } = true;
        public bool ApplyColorFillToExistingViews { get; set; } = true;
        public string SharedParamsFilePath { get; set; } = "";
        public long TargetAreaSchemeId { get; set; } = -1;
    }

    public class SetupExecutionResult
    {
        public bool Succeeded { get; set; }
        public List<string> Logs { get; set; } = new List<string>();
        public string ErrorMessage { get; set; } = "";
    }
}
