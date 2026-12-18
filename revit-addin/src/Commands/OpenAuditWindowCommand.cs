using System;
using System.Diagnostics;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using EgressPathQA.RevitBridge;
using EgressPathQA.UI;

namespace EgressPathQA.Commands
{
    internal static class EgressAuditWindowManager
    {
        private static EgressAuditWindow _window;
        private static EgressExternalEventHandler _handler;
        private static ExternalEvent _externalEvent;

        public static void ShowOrActivate()
        {
            if (_window != null && _window.IsLoaded)
            {
                if (_window.WindowState == System.Windows.WindowState.Minimized) _window.WindowState = System.Windows.WindowState.Normal;
                _window.Activate();
                return;
            }
            if (_handler == null)
            {
                _handler = new EgressExternalEventHandler();
                _externalEvent = ExternalEvent.Create(_handler);
                _handler.AttachEvent(_externalEvent);
            }
            _window = new EgressAuditWindow(_handler);
            IntPtr hwnd = Process.GetCurrentProcess().MainWindowHandle;
            if (hwnd != IntPtr.Zero) new WindowInteropHelper(_window).Owner = hwnd;
            _window.Closed += (s, e) => { _window = null; };
            _window.Show();
        }

        public static void ClearOnDocumentClosing()
        {
            if (_window != null && _window.IsLoaded)
            {
                _window.Dispatcher.BeginInvoke(new Action(() => _window?.ClearOnDocumentClosed()));
            }
        }

        public static void Shutdown()
        {
            if (_window != null) { try { _window.Close(); } catch { } _window = null; }
            if (_externalEvent != null) { try { _externalEvent.Dispose(); } catch { } _externalEvent = null; }
            _handler = null;
        }
    }

    [Transaction(TransactionMode.ReadOnly)]
    public class OpenAuditWindowCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            EgressAuditWindowManager.ShowOrActivate();
            return Result.Succeeded;
        }
    }
}
