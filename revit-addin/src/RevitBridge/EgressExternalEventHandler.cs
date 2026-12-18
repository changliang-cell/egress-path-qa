using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using EgressPathQA.Engine;
using EgressPathQA.Models;

namespace EgressPathQA.RevitBridge
{
    public enum EgressActionKind
    {
        RunAudit,
        SelectAndZoom
    }

    public class EgressPendingRequest
    {
        public EgressActionKind Kind { get; set; }
        public EgressAuditRunOptions RunOptions { get; set; }
        public long ViewId { get; set; }
        public List<long> ElementIds { get; set; } = new List<long>();
        public Action<EgressAuditResult, string> OnAuditDone { get; set; }
        public Action<string> OnStatus { get; set; }
        public Dispatcher UiDispatcher { get; set; }
    }

    public class EgressExternalEventHandler : IExternalEventHandler
    {
        private readonly object _gate = new object();
        private EgressPendingRequest _pending;
        private ExternalEvent _externalEvent;

        public void AttachEvent(ExternalEvent ev) { _externalEvent = ev; }

        public void Enqueue(EgressPendingRequest req)
        {
            if (req == null || _externalEvent == null) return;
            lock (_gate) { _pending = req; }
            _externalEvent.Raise();
        }

        public void Execute(UIApplication app)
        {
            EgressPendingRequest req;
            lock (_gate) { req = _pending; _pending = null; }
            if (req == null) return;

            UIDocument uiDoc = app?.ActiveUIDocument;
            Document doc = uiDoc?.Document;
            if (doc == null)
            {
                const string noDoc = "目前沒有開啟中的 Revit 模型文件。";
                PostStatus(req, noDoc);
                if (req.OnAuditDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnAuditDone(null, noDoc)));
                }
                return;
            }

            try
            {
                if (req.Kind == EgressActionKind.RunAudit)
                {
                    EgressRules r = !string.IsNullOrEmpty(req.RunOptions?.RulesFilePath)
                        ? EgressRules.LoadFromFile(req.RunOptions.RulesFilePath)
                        : new EgressRules();
                    EgressAuditResult res = EgressAuditEngine.Run(doc, r, req.RunOptions);
                    req.UiDispatcher?.BeginInvoke(new Action(() => req.OnAuditDone?.Invoke(res, null)));
                }
                else if (req.Kind == EgressActionKind.SelectAndZoom)
                {
                    if (req.ViewId > 0)
                    {
                        View tv = doc.GetElement(RevitCompat.ToElementId(req.ViewId)) as View;
                        if (tv != null && !tv.IsTemplate) { try { uiDoc.ActiveView = tv; } catch { } }
                    }
                    List<ElementId> valid = new List<ElementId>();
                    foreach (long idv in (req.ElementIds ?? new List<long>()).Distinct())
                    {
                        if (idv <= 0) continue;
                        Element el = doc.GetElement(RevitCompat.ToElementId(idv));
                        if (el != null) valid.Add(el.Id);
                    }
                    if (valid.Count > 0)
                    {
                        uiDoc.Selection.SetElementIds(valid);
                        try { uiDoc.ShowElements(valid); } catch { }
                        PostStatus(req, "已於 Revit 選取並定位 " + valid.Count + " 個避難元素。");
                    }
                    else if (req.ViewId > 0)
                    {
                        PostStatus(req, "已切換至樓層檢討視圖（ID：" + req.ViewId + "）。");
                    }
                    else
                    {
                        PostStatus(req, "此檢核為樓層／全案彙總項目，未綁定單一元素。");
                    }
                }
            }
            catch (Exception ex)
            {
                PostStatus(req, "執行失敗：" + ex.Message);
                req.UiDispatcher?.BeginInvoke(new Action(() => req.OnAuditDone?.Invoke(null, ex.Message)));
            }
        }

        private static void PostStatus(EgressPendingRequest req, string msg)
        {
            req.UiDispatcher?.BeginInvoke(new Action(() => req.OnStatus?.Invoke(msg)));
        }

        public string GetName() => "EgressPathQA_ExternalEventHandler";
    }
}
