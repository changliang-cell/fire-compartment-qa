using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FireCompartmentQA.Engine;
using FireCompartmentQA.Models;

namespace FireCompartmentQA.RevitBridge
{
    public enum FireActionKind
    {
        InspectSchemes,
        RunAudit,
        SelectAndZoom
    }

    public class FirePendingRequest
    {
        public FireActionKind Kind { get; set; }
        public FireAuditRunOptions RunOptions { get; set; }
        public string RulesFilePath { get; set; } = "";
        public long SheetId { get; set; }
        public long ViewId { get; set; }
        public List<long> ElementIds { get; set; } = new List<long>();
        public Action<SchemeDiscoveryResult, string> OnSchemesDone { get; set; }
        public Action<FireAuditResult, string> OnAuditDone { get; set; }
        public Action<string> OnStatus { get; set; }
        public Dispatcher UiDispatcher { get; set; }
    }

    public class FireExternalEventHandler : IExternalEventHandler
    {
        private readonly object _gate = new object();
        private FirePendingRequest _pending;
        private ExternalEvent _externalEvent;

        public void AttachEvent(ExternalEvent externalEvent)
        {
            _externalEvent = externalEvent;
        }

        public void Enqueue(FirePendingRequest req)
        {
            if (req == null || _externalEvent == null) return;
            lock (_gate)
            {
                _pending = req;
            }
            _externalEvent.Raise();
        }

        public void Execute(UIApplication app)
        {
            FirePendingRequest req;
            lock (_gate)
            {
                req = _pending;
                _pending = null;
            }
            if (req == null) return;

            UIDocument uiDoc = app != null ? app.ActiveUIDocument : null;
            Document doc = uiDoc != null ? uiDoc.Document : null;

            if (doc == null)
            {
                const string noDoc = "目前沒有開啟中的 Revit 模型文件。";
                PostStatus(req, noDoc);
                if (req.Kind == FireActionKind.InspectSchemes && req.OnSchemesDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnSchemesDone(null, noDoc)));
                }
                else if (req.Kind == FireActionKind.RunAudit && req.OnAuditDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnAuditDone(null, noDoc)));
                }
                return;
            }

            try
            {
                switch (req.Kind)
                {
                    case FireActionKind.InspectSchemes:
                    {
                        FireCompartmentRules r = !string.IsNullOrEmpty(req.RulesFilePath)
                            ? FireCompartmentRules.LoadFromFile(req.RulesFilePath)
                            : new FireCompartmentRules();
                        SchemeDiscoveryResult sd = FireCompartmentAuditEngine.InspectAvailableAreaSchemes(doc, r);
                        if (req.OnSchemesDone != null && req.UiDispatcher != null)
                        {
                            req.UiDispatcher.BeginInvoke(new Action(() => req.OnSchemesDone(sd, null)));
                        }
                        break;
                    }
                    case FireActionKind.RunAudit:
                    {
                        FireCompartmentRules r = FireCompartmentRules.LoadFromFile(req.RunOptions.RulesFilePath);
                        FireAuditResult res = FireCompartmentAuditEngine.Run(doc, r, req.RunOptions);
                        if (req.OnAuditDone != null && req.UiDispatcher != null)
                        {
                            req.UiDispatcher.BeginInvoke(new Action(() => req.OnAuditDone(res, null)));
                        }
                        break;
                    }
                    case FireActionKind.SelectAndZoom:
                    {
                        ExecuteSelectAndZoom(uiDoc, doc, req);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                PostStatus(req, "執行失敗：" + ex.Message);
                if (req.Kind == FireActionKind.InspectSchemes && req.OnSchemesDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnSchemesDone(null, ex.Message)));
                }
                else if (req.Kind == FireActionKind.RunAudit && req.OnAuditDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnAuditDone(null, ex.Message)));
                }
            }
        }

        private static void ExecuteSelectAndZoom(UIDocument uiDoc, Document doc, FirePendingRequest req)
        {
            long switchViewId = req.ViewId > 0 ? req.ViewId : req.SheetId;
            if (switchViewId > 0)
            {
                View targetView = doc.GetElement(RevitCompat.ToElementId(switchViewId)) as View;
                if (targetView != null && !targetView.IsTemplate)
                {
                    try { uiDoc.ActiveView = targetView; }
                    catch { /* keep going to select elements */ }
                }
            }

            List<ElementId> validIds = new List<ElementId>();
            if (req.ElementIds != null)
            {
                foreach (long idVal in req.ElementIds.Distinct())
                {
                    if (idVal <= 0) continue;
                    Element el = doc.GetElement(RevitCompat.ToElementId(idVal));
                    if (el != null) validIds.Add(el.Id);
                }
            }

            if (validIds.Count > 0)
            {
                uiDoc.Selection.SetElementIds(validIds);
                try { uiDoc.ShowElements(validIds); }
                catch { /* elements without active view geometry may still remain selected */ }
                PostStatus(req, "已於 Revit 選取並定位 " + validIds.Count + " 個防火區劃元素（ID：" + string.Join(", ", validIds.Take(5).Select(x => x.GetIdVal())) + "）。");
            }
            else if (switchViewId > 0)
            {
                PostStatus(req, "已切換至目標防火區劃視圖／圖紙（ID：" + switchViewId + "）。");
            }
            else
            {
                PostStatus(req, "此檢核項目為總體檢查，未綁定特定可定位之元素。");
            }
        }

        private static void PostStatus(FirePendingRequest req, string msg)
        {
            if (req.OnStatus != null && req.UiDispatcher != null)
            {
                req.UiDispatcher.BeginInvoke(new Action(() => req.OnStatus(msg)));
            }
        }

        public string GetName()
        {
            return "FireCompartmentQA_ExternalEventHandler";
        }
    }
}
