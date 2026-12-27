using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using PCShutdown.Classes.DarkMode;

namespace PCShutdown.Forms
{
    public class ToastForm : Form
    {
        private readonly Label _titleLabel = new Label();
        private readonly Label _textLabel = new Label();
        private readonly Label _appLabel = new Label();
        private readonly PictureBox _iconBox = new PictureBox();
        private readonly Button _closeButton = new Button();
        private readonly Timer _lifeTimer = new Timer();
        private readonly Timer _animTimer = new Timer();
        private int _targetTop;
        private int _state = 0; // 0: slide-in, 1: show, 2: slide-out
        
        public DateTime CreatedAt { get; } = DateTime.Now;
        public string NotificationTitle { get; }
        public string NotificationText { get; }
        public bool IsClosing => _state == 2;

        [DllImport("Gdi32.dll", EntryPoint = "CreateRoundRectRgn")]
        private static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        public ToastForm(string title, string text = "", Image icon = null, bool? forceDark = null)
        {
            NotificationTitle = title ?? string.Empty;
            NotificationText = text ?? string.Empty;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            Padding = new Padding(16);
            Width = Math.Min(Screen.PrimaryScreen.WorkingArea.Width, 420);
            Height = 500;
            var dark = forceDark ?? Program.Cfg.DarkMode;
            
            // FORCE DarkModeCS with app settings, NOT system theme
            var colors = DarkModeCS.GetSystemColors(null, dark);
            BackColor = colors.Surface;
            ForeColor = colors.TextActive;

            _appLabel.AutoSize = true;
            _appLabel.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 9f, FontStyle.Bold);
            _appLabel.Text = "PCShutdown";
            _appLabel.ForeColor = colors.TextActive;
            _appLabel.BackColor = BackColor;

            _titleLabel.AutoSize = true;
            _titleLabel.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 9.5f, FontStyle.Bold);
            _titleLabel.ForeColor = colors.TextActive;
            _titleLabel.BackColor = BackColor;
            _titleLabel.Text = NotificationTitle;
            _titleLabel.Visible = !string.IsNullOrWhiteSpace(NotificationTitle);

            _textLabel.AutoSize = true;
            _textLabel.MaximumSize = new Size(Width - Padding.Left - Padding.Right, 0);
            _textLabel.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 9f, FontStyle.Regular);
            _textLabel.ForeColor = colors.TextInactive;
            _textLabel.BackColor = BackColor;
            _textLabel.Text = NotificationText;
            _textLabel.Visible = !string.IsNullOrWhiteSpace(NotificationText);

            _closeButton.Text = "×";
            _closeButton.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 12f, FontStyle.Bold);
            _closeButton.Size = new Size(24, 24);
            _closeButton.FlatStyle = FlatStyle.Flat;
            _closeButton.FlatAppearance.BorderSize = 0;
            _closeButton.BackColor = BackColor;
            _closeButton.ForeColor = colors.TextInactive;
            _closeButton.Cursor = Cursors.Hand;
            _closeButton.Click += (s, e) => BeginClose();

            _iconBox.SizeMode = PictureBoxSizeMode.StretchImage;
            _iconBox.Width = 28;
            _iconBox.Height = 28;
            _iconBox.BackColor = BackColor;
            if (icon != null)
            {
                _iconBox.Image = icon;
                _iconBox.Visible = true;
            }
            else
            {
                // Fallback to default icon
                try 
                { 
                    _iconBox.Image = Resource.icon?.ToBitmap(); 
                    _iconBox.Visible = true; 
                } 
                catch 
                { 
                    _iconBox.Visible = false; 
                }
            }

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 3,
                RowCount = 3,
                BackColor = BackColor,
                Padding = new Padding(0),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.Controls.Add(_iconBox, 0, 0);
            header.SetRowSpan(_iconBox, 2);
            //header.Controls.Add(_appLabel, 1, 0);
            header.Controls.Add(_titleLabel, 1, 0); //_titleLabel
            header.Controls.Add(_closeButton, 2, 0);
            // If no title was provided, remove the title label so the header
            // doesn't keep an empty row and push the body out of view.
            if (string.IsNullOrWhiteSpace(_titleLabel.Text))
            {
                header.Controls.Remove(_titleLabel);
                try { header.SetRowSpan(_iconBox, 1); } catch { }
            }
            //header.SetRowSpan(_closeButton, 2);
            AutoSize = true;
            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = BackColor,
                Padding = new Padding(3),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            content.Controls.Add(header, 0, 0);
            content.Controls.Add(_textLabel, 0, 1);
            Controls.Add(content);

            // Apply dark theme to all controls with FORCED app theme, NOT system
            try { new DarkModeCS(this, true, false, dark); } catch { }

            // Ensure labels have transparent/back color matching
            _appLabel.BackColor = BackColor;
            _titleLabel.BackColor = BackColor;
            _textLabel.BackColor = BackColor;
            _closeButton.BackColor = BackColor;
            header.BackColor = BackColor;
            content.BackColor = BackColor;
            this.BackColor = BackColor;

            // Fallback icon if missing
            if (_iconBox.Image == null)
            {
                try { _iconBox.Image = Resource.icon.ToBitmap(); _iconBox.Visible = true; } catch { }
            }

            _lifeTimer.Interval = 2500;
            _lifeTimer.Tick += (s, e) => BeginClose();

            _animTimer.Interval = 15;
            _animTimer.Tick += Animate;

            // Apply rounded corners immediately
            try { Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, Width, Height, 12, 12)); } catch { }
            
            Shown += (s, e) => BeginShow();
            SizeChanged += (s, e) => {
                try { Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, Width, Height, 12, 12)); } catch { }
            };
            Deactivate += (s, e) => { /* keep on top */ TopMost = true; Activate(); };
        }

        public bool Matches(string title, string text)
        {
            return string.Equals(NotificationTitle, title, StringComparison.Ordinal) &&
                   string.Equals(NotificationText, text, StringComparison.Ordinal);
        }

        public bool TryRefreshLifetime()
        {
            if (IsDisposed || _state == 2)
                return false;

            if (_state == 1)
            {
                _lifeTimer.Stop();
                _lifeTimer.Start();
            }
            return true;
        }

        public void SetTargetTop(int targetTop)
        {
            if (IsDisposed || _state == 2)
                return;

            _targetTop = targetTop;
            if (_state == 1 && !_animTimer.Enabled)
                _animTimer.Start();
        }

        private void BeginClose()
        {
            if (IsDisposed || _state == 2)
                return;

            _state = 2;
            _lifeTimer.Stop();
            if (!_animTimer.Enabled)
                _animTimer.Start();
        }

        private void BeginShow()
        {
            // Recalculate preferred size after layout to avoid zero heights
            try { PerformLayout(); } catch { }
            var pref = this.PreferredSize;
            Height = Math.Min(Math.Max(100, pref.Height + 8), 300);
            
            // Position will be set by ToastManager
            var area = Screen.PrimaryScreen.WorkingArea;
            Left = area.Right - Width - 16;
            _targetTop = area.Bottom - Height - 16;
            Top = area.Bottom + 10; // start below screen
            Opacity = 0;
            try { Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, Width, Height, 12, 12)); } catch {}
            _state = 0;
            _animTimer.Start();
        }

        private void Animate(object sender, EventArgs e)
        {
            if (_state == 0)
            {
                // Move towards the slot assigned by ToastManager. The target can change
                // while a new toast is being added or another toast is closing.
                int distance = _targetTop - Top;
                int step = Math.Max(1, Math.Abs(distance) / 5);
                if (Math.Abs(distance) <= step)
                    Top = _targetTop;
                else
                    Top += Math.Sign(distance) * step;

                Opacity = Math.Min(1, Opacity + 0.08);
                if (Top == _targetTop && Opacity >= 1)
                {
                    Top = _targetTop;
                    Opacity = 1;
                    _state = 1;
                    _lifeTimer.Start();
                    _animTimer.Stop();
                }
            }
            else if (_state == 1)
            {
                // The stack can shift down when an older toast closes. Move smoothly to
                // the new slot and stop the animation timer as soon as we have arrived.
                int distance = _targetTop - Top;
                if (distance == 0)
                {
                    Opacity = 1;
                    _animTimer.Stop();
                    return;
                }

                int step = Math.Max(1, Math.Abs(distance) / 5);
                if (Math.Abs(distance) <= step)
                    Top = _targetTop;
                else
                    Top += Math.Sign(distance) * step;

                if (Top == _targetTop)
                {
                    Opacity = 1;
                    _animTimer.Stop();
                }
            }
            else if (_state == 2)
            {
                // slide out
                Top += 12;
                Opacity = Math.Max(0, Opacity - 0.08);
                if (Opacity <= 0)
                {
                    _animTimer.Stop();
                    _lifeTimer.Stop();
                    Close();
                }
            }
        }
    }
}

