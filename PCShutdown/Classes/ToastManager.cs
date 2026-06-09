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
        private static readonly List<ToastForm> _activeToasts = new List<ToastForm>();
        private static readonly object _lockObject = new object();
        private const int ToastSpacing = 10; // Отступ между тостами

        public static void ShowToast(string title, string text = "", Image icon = null, bool? forceDark = null)
        {
            lock (_lockObject)
            {
                try
                {
                    var toast = new ToastForm(title, text, icon, forceDark);
                    toast.FormClosed += OnToastClosed;
                    
                    _activeToasts.Add(toast);
                    toast.Show();
                    
                    // Позиционируем после показа, чтобы анимация работала правильно
                    System.Threading.Tasks.Task.Delay(50).ContinueWith(_ => {
                        lock (_lockObject)
                        {
                            PositionToasts();
                        }
                    });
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
            if (_activeToasts.Count == 0) return;

            var screen = Screen.PrimaryScreen.WorkingArea;
            var rightEdge = screen.Right - 16;
            var bottomEdge = screen.Bottom - 16;

            // Сортируем тосты по времени создания (новые сверху)
            var sortedToasts = _activeToasts.OrderBy(t => t.CreatedAt).ToList();

            for (int i = 0; i < sortedToasts.Count; i++)
            {
                var toast = sortedToasts[i];
                if (toast.IsDisposed) continue;
                if (toast.InvokeRequired)
                {
                    toast.BeginInvoke(() =>
                    {
                        toast.Left = rightEdge - toast.Width;
                        toast.Top = bottomEdge - toast.Height - (i * (toast.Height + ToastSpacing));
                    });
                }
                else
                {
                    toast.Left = rightEdge - toast.Width;
                    toast.Top = bottomEdge - toast.Height - (i * (toast.Height + ToastSpacing));
                }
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
