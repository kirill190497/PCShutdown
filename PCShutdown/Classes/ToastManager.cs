using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using PCShutdown.Forms;

namespace PCShutdown.Classes
{
    public static class ToastManager
    {
        private static readonly List<ToastForm> _activeToasts = new();
        private static readonly object _lockObject = new();
        private const int ToastSpacing = 10;
        private const int ScreenEdgeMargin = 16;

        public static void ShowToast(string title, string text = "", Image icon = null, bool? forceDark = null)
        {
            title ??= string.Empty;
            text ??= string.Empty;
            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(text))
                return;

            lock (_lockObject)
            {
                try
                {
                    // Rapid repeats of the same action (or a broker retry) refresh the
                    // visible toast instead of stacking identical copies over each other.
                    var existing = _activeToasts.FirstOrDefault(t =>
                        !t.IsDisposed && t.Matches(title, text));
                    if (existing != null && existing.TryRefreshLifetime())
                        return;

                    var toast = new ToastForm(title, text, icon, forceDark);
                    toast.FormClosed += OnToastClosed;
                    toast.Shown += (s, e) => PositionToasts();
                    
                    _activeToasts.Add(toast);
                    toast.Show();
                    PositionToasts();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to show toast: {ex.Message}");
                }
            }
        }

        private static void OnToastClosed(object sender, EventArgs e)
        {
            lock (_lockObject)
            {
                if (sender is ToastForm toast)
                {
                    _activeToasts.Remove(toast);
                    PositionToasts();
                }
            }
        }

        private static void PositionToasts()
        {
            int bottomEdge = Screen.PrimaryScreen.WorkingArea.Bottom - ScreenEdgeMargin;

            // _activeToasts is in creation order: the oldest toast occupies the bottom
            // slot and each newer toast gets a slot above it. Every form receives its
            // own target Top; the form animation moves towards that target instead of
            // always returning to the bottom of the screen.
            foreach (var toast in _activeToasts.ToArray())
            {
                if (toast.IsDisposed || toast.IsClosing)
                    continue;

                int targetTop = bottomEdge - toast.Height;
                toast.SetTargetTop(targetTop);
                bottomEdge = targetTop - ToastSpacing;
            }
        }

        public static void CloseAllToasts()
        {
            lock (_lockObject)
            {
                var toastsToClose = _activeToasts.ToList();
                foreach (var toast in toastsToClose)
                {
                    if (!toast.IsDisposed)
                    {
                        toast.Close();
                    }
                }
                _activeToasts.Clear();
            }
        }

        public static int ActiveToastCount => _activeToasts.Count;
    }
}
