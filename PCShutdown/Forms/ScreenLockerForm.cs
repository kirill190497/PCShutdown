using PCShutdown.Classes;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PCShutdown.Forms
{
    internal static class LockUiPalette
    {
        public static readonly Color BackgroundTop = Color.FromArgb(255, 4, 9, 18);
        public static readonly Color BackgroundBottom = Color.FromArgb(255, 8, 18, 34);
        public static readonly Color Card = Color.FromArgb(255, 14, 25, 44);
        public static readonly Color CardBorder = Color.FromArgb(255, 38, 58, 88);
        public static readonly Color Field = Color.FromArgb(255, 21, 36, 61);
        public static readonly Color FieldDisabled = Color.FromArgb(255, 18, 31, 52);
        public static readonly Color FieldBorder = Color.FromArgb(255, 46, 68, 101);
        public static readonly Color FieldFocus = Color.FromArgb(255, 86, 159, 255);
        public static readonly Color FieldError = Color.FromArgb(255, 248, 113, 113);
        public static readonly Color TextPrimary = Color.FromArgb(255, 237, 244, 255);
        public static readonly Color TextSecondary = Color.FromArgb(255, 153, 171, 198);
        public static readonly Color TextMuted = Color.FromArgb(255, 112, 132, 163);
        public static readonly Color TextDisabled = Color.FromArgb(255, 88, 105, 131);
        public static readonly Color Error = Color.FromArgb(255, 252, 140, 140);
        public static readonly Color Info = Color.FromArgb(255, 147, 197, 253);
        public static readonly Color Accent = Color.FromArgb(255, 47, 128, 237);
    }

    internal static class LockUiDrawing
    {
        public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            float diameter = Math.Min(Math.Max(radius * 2f, 0.1f), Math.Min(bounds.Width, bounds.Height));
            if (diameter <= 0.2f)
            {
                path.AddRectangle(bounds);
                return path;
            }

            var arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);
            path.AddArc(arc, 180f, 90f);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270f, 90f);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0f, 90f);
            arc.X = bounds.X;
            path.AddArc(arc, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class LockCardPanel : Panel
    {
        private int _cornerRadius = 28;
        private float _uiScale = 1f;

        public int CornerRadius
        {
            get => _cornerRadius;
            set
            {
                if (value < 1 || _cornerRadius == value)
                    return;
                _cornerRadius = value;
                UpdateRegion();
                Invalidate();
            }
        }

        public float UiScale
        {
            get => _uiScale;
            set
            {
                _uiScale = Math.Max(0.1f, value);
                Invalidate();
            }
        }

        public LockCardPanel()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = LockUiPalette.Card;
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0)
                return;

            using (var path = LockUiDrawing.RoundedRectangle(
                new RectangleF(0, 0, Width, Height), _cornerRadius))
            {
                var previous = Region;
                Region = new Region(path);
                previous?.Dispose();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            var borderRect = new RectangleF(0.6f, 0.6f, Width - 1.2f, Height - 1.2f);
            using (var borderPath = LockUiDrawing.RoundedRectangle(borderRect, _cornerRadius))
            using (var borderPen = new Pen(LockUiPalette.CardBorder, 1.2f * _uiScale))
            {
                graphics.DrawPath(borderPen, borderPath);
            }

            float inset = Math.Max(8f * _uiScale, _cornerRadius * 0.9f);
            float lineY = 1.3f * _uiScale;
            var lineRect = new RectangleF(inset, lineY, Math.Max(1f, Width - inset * 2f), 2f * _uiScale);
            using (var highlight = new LinearGradientBrush(
                new PointF(lineRect.Left, lineRect.Top),
                new PointF(lineRect.Right, lineRect.Bottom),
                Color.FromArgb(0, 153, 210, 255), Color.FromArgb(0, 153, 210, 255)))
            {
                highlight.WrapMode = WrapMode.TileFlipX;
                highlight.InterpolationColors = new ColorBlend
                {
                    Colors = new[]
                    {
                        Color.FromArgb(0, 153, 210, 255),
                        Color.FromArgb(72, 153, 210, 255),
                        Color.FromArgb(0, 153, 210, 255)
                    },
                    Positions = new[] { 0f, 0.5f, 1f }
                };
                using (var pen = new Pen(highlight, 1.1f * _uiScale))
                {
                    graphics.DrawLine(pen, lineRect.Left, lineRect.Top, lineRect.Right, lineRect.Top);
                }
            }

            base.OnPaint(e);
        }
    }

    internal sealed class LockEmblem : Control
    {
        private float _uiScale = 1f;

        public float UiScale
        {
            get => _uiScale;
            set
            {
                _uiScale = Math.Max(0.1f, value);
                Invalidate();
            }
        }

        public LockEmblem()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = LockUiPalette.Card;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            if (Width <= 4 || Height <= 4)
                return;

            float s = _uiScale;
            float size = Math.Min(Width, Height) - 2f * s;
            var badge = new RectangleF(
                (Width - size) / 2f, (Height - size) / 2f, size, size);

            using (var badgePath = LockUiDrawing.RoundedRectangle(badge, 19f * s))
            using (var fill = new LinearGradientBrush(
                badge, Color.FromArgb(255, 37, 99, 235),
                Color.FromArgb(255, 14, 165, 233), 135f))
            {
                graphics.FillPath(fill, badgePath);

                using (var shine = new LinearGradientBrush(
                    new PointF(0, badge.Top), new PointF(0, badge.Bottom),
                    Color.FromArgb(42, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                using (var shinePath = LockUiDrawing.RoundedRectangle(
                    new RectangleF(badge.X + s, badge.Y + s, badge.Width - 2f * s, badge.Height * 0.46f),
                    18f * s))
                {
                    graphics.FillPath(shine, shinePath);
                }

                using (var badgeBorder = new Pen(Color.FromArgb(88, 255, 255, 255), 1f * s))
                {
                    graphics.DrawPath(badgeBorder, badgePath);
                }
            }

            float cx = Width / 2f;
            float cy = Height / 2f;
            var lockBody = new RectangleF(
                cx - 14f * s, cy - 2f * s, 28f * s, 21f * s);
            using (var lockPath = LockUiDrawing.RoundedRectangle(lockBody, 6f * s))
            using (var lockFill = new SolidBrush(Color.FromArgb(248, 250, 252)))
            {
                graphics.FillPath(lockFill, lockPath);
            }

            using (var shacklePath = new GraphicsPath())
            using (var shacklePen = new Pen(Color.FromArgb(248, 250, 252), 5f * s))
            {
                shacklePen.StartCap = LineCap.Round;
                shacklePen.EndCap = LineCap.Round;
                shacklePath.AddLine(cx - 9f * s, cy - 3f * s, cx - 9f * s, cy - 12f * s);
                shacklePath.AddArc(cx - 9f * s, cy - 21f * s, 18f * s, 18f * s, 180f, 180f);
                shacklePath.AddLine(cx + 9f * s, cy - 12f * s, cx + 9f * s, cy - 3f * s);
                graphics.DrawPath(shacklePen, shacklePath);
            }

            using (var keyBrush = new SolidBrush(Color.FromArgb(255, 27, 72, 142)))
            {
                graphics.FillEllipse(
                    keyBrush, cx - 2.9f * s, cy + 3.3f * s, 5.8f * s, 5.8f * s);
            }
            using (var keyStem = new Pen(Color.FromArgb(255, 27, 72, 142), 3.2f * s))
            {
                keyStem.StartCap = LineCap.Round;
                keyStem.EndCap = LineCap.Round;
                graphics.DrawLine(
                    keyStem, cx, cy + 7f * s, cx, cy + 12.2f * s);
            }
        }
    }

    internal sealed class EyeToggleButton : Control
    {
        private bool _revealed;
        private bool _hovered;
        private float _uiScale = 1f;

        public bool Revealed
        {
            get => _revealed;
            set
            {
                if (_revealed == value)
                    return;
                _revealed = value;
                Invalidate();
            }
        }

        public float UiScale
        {
            get => _uiScale;
            set
            {
                _uiScale = Math.Max(0.1f, value);
                Invalidate();
            }
        }

        public EyeToggleButton()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = LockUiPalette.Field;
            Cursor = Cursors.Hand;
            TabStop = false;
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (Width <= 4 || Height <= 4)
                return;

            float s = _uiScale;
            float cx = Width / 2f;
            float cy = Height / 2f;

            if (_hovered && Enabled)
            {
                var hoverRect = new RectangleF(cx - 19f * s, cy - 18f * s, 38f * s, 36f * s);
                using (var hoverPath = LockUiDrawing.RoundedRectangle(hoverRect, 11f * s))
                using (var hoverBrush = new SolidBrush(Color.FromArgb(255, 35, 57, 91)))
                {
                    graphics.FillPath(hoverBrush, hoverPath);
                }
            }

            Color glyphColor = !Enabled ? LockUiPalette.TextDisabled
                : _hovered ? Color.FromArgb(255, 170, 207, 255)
                : Color.FromArgb(255, 135, 154, 184);
            using (var pen = new Pen(glyphColor, 1.8f * s))
            using (var path = new GraphicsPath())
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float halfWidth = 12f * s;
                float halfHeight = 6.5f * s;
                path.AddBezier(
                    cx - halfWidth, cy,
                    cx - halfWidth * 0.55f, cy - halfHeight,
                    cx + halfWidth * 0.55f, cy - halfHeight,
                    cx + halfWidth, cy);
                path.AddBezier(
                    cx + halfWidth, cy,
                    cx + halfWidth * 0.55f, cy + halfHeight,
                    cx - halfWidth * 0.55f, cy + halfHeight,
                    cx - halfWidth, cy);
                graphics.DrawPath(pen, path);
            }

            using (var pupil = new SolidBrush(glyphColor))
            {
                graphics.FillEllipse(pupil, cx - 3.6f * s, cy - 3.6f * s, 7.2f * s, 7.2f * s);
            }

            if (_revealed)
            {
                using (var slash = new Pen(glyphColor, 1.9f * s))
                {
                    slash.StartCap = LineCap.Round;
                    slash.EndCap = LineCap.Round;
                    graphics.DrawLine(
                        slash, cx - 11f * s, cy + 10f * s, cx + 11f * s, cy - 10f * s);
                }
            }
        }
    }

    internal sealed class LockPinInput : Control
    {
        private readonly TextBox _box;
        private readonly Label _placeholder;
        private readonly EyeToggleButton _eye;
        private readonly ToolTip _toolTip;
        private float _uiScale = 1f;
        private int _cornerRadius = 16;
        private bool _invalid;
        private bool _revealed;
        private bool _sanitizing;
        private string _showPinText = "Show PIN";
        private string _hidePinText = "Hide PIN";

        public event EventHandler PinChanged;
        public event EventHandler UnlockRequested;

        public string Pin => _box.Text;

        public LockPinInput()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = LockUiPalette.Card;
            TabStop = false;

            _box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = LockUiPalette.Field,
                ForeColor = LockUiPalette.TextPrimary,
                MaxLength = ScreenLockPinPolicy.MaxLength,
                ShortcutsEnabled = false,
                UseSystemPasswordChar = true,
                ImeMode = ImeMode.Disable,
                TabIndex = 0
            };
            _box.KeyPress += BoxOnKeyPress;
            _box.TextChanged += BoxOnTextChanged;
            _box.KeyDown += BoxOnKeyDown;
            _box.Enter += (sender, args) => { UpdatePlaceholder(); Invalidate(); };
            _box.Leave += (sender, args) => { UpdatePlaceholder(); Invalidate(); };

            _placeholder = new Label
            {
                AutoSize = false,
                BackColor = LockUiPalette.Field,
                ForeColor = LockUiPalette.TextMuted,
                UseMnemonic = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                TabStop = false
            };
            _placeholder.Click += (sender, args) => _box.Focus();

            _eye = new EyeToggleButton
            {
                BackColor = LockUiPalette.Field
            };
            _eye.Click += (sender, args) => ToggleReveal();

            _toolTip = new ToolTip();
            Controls.Add(_box);
            Controls.Add(_placeholder);
            Controls.Add(_eye);
            _placeholder.BringToFront();
            _eye.BringToFront();
        }

        public void Configure(Font inputFont, Font placeholderFont, int cornerRadius, float uiScale)
        {
            _box.Font = inputFont;
            _placeholder.Font = placeholderFont;
            _cornerRadius = cornerRadius;
            _uiScale = Math.Max(0.1f, uiScale);
            _eye.UiScale = _uiScale;
            LayoutChildren();
            UpdatePlaceholder();
            Invalidate();
        }

        public void FocusInput()
        {
            if (Enabled)
                _box.Focus();
        }

        public void ClearPin()
        {
            if (_box.TextLength != 0)
                _box.Clear();
            _box.SelectionStart = _box.TextLength;
            UpdatePlaceholder();
        }

        public void SetInvalid(bool invalid)
        {
            if (_invalid == invalid)
                return;
            _invalid = invalid;
            Invalidate();
        }

        public void SetReveal(bool reveal)
        {
            _revealed = reveal;
            _box.UseSystemPasswordChar = !reveal;
            _eye.Revealed = reveal;
            string label = reveal ? _hidePinText : _showPinText;
            _eye.AccessibleName = label;
            _toolTip.SetToolTip(_eye, label);
            _box.SelectionStart = _box.TextLength;
        }

        public void SetPinVisibilityLabels(string showText, string hideText)
        {
            _showPinText = showText ?? "Show PIN";
            _hidePinText = hideText ?? "Hide PIN";
            SetReveal(_revealed);
        }

        public void SetPlaceholderText(string text)
        {
            _placeholder.Text = text ?? string.Empty;
            UpdatePlaceholder();
        }

        private void ToggleReveal()
        {
            if (!Enabled)
                return;
            SetReveal(!_revealed);
            _box.Focus();
        }

        private void BoxOnKeyPress(object sender, KeyPressEventArgs e)
        {
            bool isDigit = e.KeyChar >= '0' && e.KeyChar <= '9';
            if (!isDigit && !char.IsControl(e.KeyChar))
                e.Handled = true;
        }

        private void BoxOnTextChanged(object sender, EventArgs e)
        {
            if (_sanitizing)
                return;

            string original = _box.Text ?? string.Empty;
            var sanitized = new StringBuilder(original.Length);
            for (int i = 0; i < original.Length && sanitized.Length < ScreenLockPinPolicy.MaxLength; i++)
            {
                char ch = original[i];
                if (ch >= '0' && ch <= '9')
                    sanitized.Append(ch);
            }

            if (sanitized.ToString() != original)
            {
                _sanitizing = true;
                int caret = Math.Min(_box.SelectionStart, sanitized.Length);
                _box.Text = sanitized.ToString();
                _box.SelectionStart = caret;
                _sanitizing = false;
            }

            UpdatePlaceholder();
            PinChanged?.Invoke(this, EventArgs.Empty);
        }

        private void BoxOnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                UnlockRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _box.Enabled = Enabled;
            _eye.Enabled = Enabled;
            _box.ForeColor = Enabled ? LockUiPalette.TextPrimary : LockUiPalette.TextDisabled;
            _eye.BackColor = Enabled ? LockUiPalette.Field : LockUiPalette.FieldDisabled;
            _box.BackColor = Enabled ? LockUiPalette.Field : LockUiPalette.FieldDisabled;
            _placeholder.BackColor = _box.BackColor;
            UpdatePlaceholder();
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            FocusInput();
        }

        private void LayoutChildren()
        {
            if (_box == null || _placeholder == null || _eye == null || Width <= 0 || Height <= 0)
                return;

            float s = _uiScale;
            int left = (int)Math.Round(20f * s);
            int eyeWidth = (int)Math.Round(46f * s);
            int boxHeight = (int)Math.Round(34f * s);
            int boxWidth = Math.Max(8, Width - left - eyeWidth - (int)Math.Round(8f * s));
            int top = Math.Max(0, (Height - boxHeight) / 2);

            _box.SetBounds(left, top, boxWidth, boxHeight);
            _placeholder.SetBounds(left, top, boxWidth, boxHeight);
            _eye.SetBounds(Width - eyeWidth, 0, eyeWidth, Height);

            _eye.BackColor = Enabled ? LockUiPalette.Field : LockUiPalette.FieldDisabled;
            _box.BackColor = Enabled ? LockUiPalette.Field : LockUiPalette.FieldDisabled;
            _placeholder.BackColor = _box.BackColor;
        }

        private void UpdatePlaceholder()
        {
            if (_placeholder == null || _box == null)
                return;

            _placeholder.Visible = _box.TextLength == 0;
            _placeholder.ForeColor = Enabled
                ? LockUiPalette.TextMuted
                : LockUiPalette.TextDisabled;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            if (Width <= 4 || Height <= 4)
                return;

            float s = _uiScale;
            var borderRect = new RectangleF(0.7f * s, 0.7f * s, Width - 1.4f * s, Height - 1.4f * s);
            using (var path = LockUiDrawing.RoundedRectangle(borderRect, _cornerRadius))
            using (var fill = new SolidBrush(Enabled ? LockUiPalette.Field : LockUiPalette.FieldDisabled))
            {
                graphics.FillPath(fill, path);

                Color borderColor = !Enabled ? LockUiPalette.FieldBorder
                    : _invalid ? LockUiPalette.FieldError
                    : _box.Focused ? LockUiPalette.FieldFocus
                    : LockUiPalette.FieldBorder;
                float borderWidth = ((_box.Focused || _invalid) && Enabled ? 1.7f : 1.2f) * s;
                using (var borderPen = new Pen(borderColor, borderWidth))
                {
                    graphics.DrawPath(borderPen, path);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _toolTip?.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class LockActionButton : Button
    {
        private float _uiScale = 1f;
        private bool _hovered;
        private bool _pressed;

        public float UiScale
        {
            get => _uiScale;
            set
            {
                _uiScale = Math.Max(0.1f, value);
                Invalidate();
            }
        }

        public LockActionButton()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = LockUiPalette.Card;
            ForeColor = LockUiPalette.TextPrimary;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left)
                _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled)
                _pressed = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            AccessibleName = Text;
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var graphics = pevent.Graphics;
            graphics.Clear(BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            if (Width <= 4 || Height <= 4)
                return;

            float s = _uiScale;
            var rect = new RectangleF(0.6f * s, 0.6f * s, Width - 1.2f * s, Height - 1.2f * s);
            using (var path = LockUiDrawing.RoundedRectangle(rect, 16f * s))
            {
                Color start, end, textColor;
                if (!Enabled)
                {
                    start = Color.FromArgb(255, 31, 50, 80);
                    end = Color.FromArgb(255, 24, 40, 67);
                    textColor = Color.FromArgb(255, 116, 136, 165);
                }
                else if (_pressed)
                {
                    start = Color.FromArgb(255, 37, 99, 235);
                    end = Color.FromArgb(255, 29, 78, 216);
                    textColor = Color.White;
                }
                else if (_hovered)
                {
                    start = Color.FromArgb(255, 86, 156, 255);
                    end = Color.FromArgb(255, 47, 128, 237);
                    textColor = Color.White;
                }
                else
                {
                    start = Color.FromArgb(255, 47, 128, 237);
                    end = Color.FromArgb(255, 37, 99, 235);
                    textColor = Color.White;
                }

                using (var fill = new LinearGradientBrush(rect, start, end, 90f))
                {
                    graphics.FillPath(fill, path);
                }

                using (var border = new Pen(
                    Enabled ? Color.FromArgb(64, 255, 255, 255) : Color.FromArgb(24, 255, 255, 255),
                    1f * s))
                {
                    graphics.DrawPath(border, path);
                }

                if (Focused && ShowFocusCues && Enabled)
                {
                    var focusRect = new RectangleF(4f * s, 4f * s, Width - 8f * s, Height - 8f * s);
                    using (var focusPath = LockUiDrawing.RoundedRectangle(focusRect, 12f * s))
                    using (var focusPen = new Pen(Color.FromArgb(210, 255, 255, 255), 1.3f * s))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        graphics.DrawPath(focusPen, focusPath);
                    }
                }

                TextRenderer.DrawText(
                    graphics, Text, Font, ClientRectangle, textColor,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPadding |
                    TextFormatFlags.NoPrefix);
            }
        }
    }

    public partial class ScreenLockerForm : Form
    {
        private const int MaximumAttempts = 3;
        private const long LockoutDurationMs = 30000;

        private readonly Strings _s = ShutdownApp.Translation.Lang.Strings;
        private readonly ScreenLocker _locker;
        private readonly LowLevelKeyboardProc _hookProc;
        private readonly LockCardPanel _card;
        private readonly LockEmblem _emblem;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Label _footerLabel;
        private readonly Label _errorLabel;
        private readonly LockPinInput _pinInput;
        private readonly LockActionButton _unlockButton;
        private readonly Timer _guardTimer;

        private IntPtr _hookId;
        private float _uiScale = 1f;
        private float _fontScale = -1f;
        private Font _titleFont;
        private Font _subtitleFont;
        private Font _pinFont;
        private Font _placeholderFont;
        private Font _errorFont;
        private Font _buttonFont;
        private Font _footerFont;

        private int _statusColor = int.MinValue;
        private string _statusText = string.Empty;

        private volatile bool _remoteUnlockRequested;
        private volatile bool _closing;
        private bool _authorizedToClose;
        private int _failedAttempts;
        private long? _lockoutUntilMs;

        public ScreenLockerForm(string pin = "")
        {
            string effectivePin = pin;
            if (!ScreenLockPinPolicy.IsValidPin(effectivePin))
                effectivePin = ShutdownApp.Cfg?.UnlockPin;
            if (!ScreenLockPinPolicy.IsValidPin(effectivePin))
                throw new ArgumentException("A 4 to 12 digit PIN is required to lock the screen.", nameof(pin));

            _locker = new ScreenLocker(effectivePin);
            _hookProc = HookCallback;

            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = LockUiPalette.BackgroundTop;
            Cursor = Cursors.Default;
            Text = _s.LockedTitle;

            _card = new LockCardPanel
            {
                Name = "lockCard",
                TabStop = false
            };

            _emblem = new LockEmblem { Name = "lockEmblem" };
            _titleLabel = CreateLabel(
                _s.LockedTitle, LockUiPalette.TextPrimary, "lockTitle");
            _subtitleLabel = CreateLabel(
                _s.LockedSubtitle, LockUiPalette.TextSecondary, "lockSubtitle");
            _footerLabel = CreateLabel(
                _s.LockedWebHint, LockUiPalette.TextMuted, "lockWebHint");
            _errorLabel = CreateLabel(
                string.Empty, LockUiPalette.Error, "lockError");
            _errorLabel.Visible = false;

            _pinInput = new LockPinInput
            {
                Name = "lockPinInput"
            };
            _pinInput.SetPinVisibilityLabels(_s.ShowPin, _s.HidePin);
            _pinInput.SetPlaceholderText(_s.EnterPinLabel);

            _unlockButton = new LockActionButton
            {
                Name = "unlockButton",
                Text = _s.UnlockButton,
                TabIndex = 1
            };

            _card.Controls.Add(_emblem);
            _card.Controls.Add(_titleLabel);
            _card.Controls.Add(_subtitleLabel);
            _card.Controls.Add(_pinInput);
            _card.Controls.Add(_errorLabel);
            _card.Controls.Add(_unlockButton);
            _card.Controls.Add(_footerLabel);
            Controls.Add(_card);

            _pinInput.PinChanged += PinInputOnPinChanged;
            _pinInput.UnlockRequested += (sender, args) => AttemptUnlock();
            _unlockButton.Click += (sender, args) => AttemptUnlock();

            _guardTimer = new Timer { Interval = 250 };
            _guardTimer.Tick += GuardTimerOnTick;

            ApplyLayout(1f);
            ApplyScale(1f);

            Cursor.Show();
        }

        private static Label CreateLabel(string text, Color color, string name)
        {
            return new Label
            {
                Name = name,
                Text = text,
                ForeColor = color,
                BackColor = LockUiPalette.Card,
                AutoSize = false,
                UseMnemonic = false,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleCenter,
                TabStop = false
            };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            ApplyLayout(1f);
            if (_remoteUnlockRequested)
                BeginInvoke((Action)CompleteRemoteUnlock);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Install the hook as soon as the window exists on the UI thread,
            // before the overlay becomes interactive.
            InstallKeyboardHook();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = SystemInformation.VirtualScreen;
            InstallKeyboardHook();
            _guardTimer.Start();

            if (_remoteUnlockRequested)
            {
                BeginInvoke((Action)CompleteRemoteUnlock);
                return;
            }

            ApplyLayout(1f);
            _pinInput.FocusInput();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!_closing && IsHandleCreated && WindowState == FormWindowState.Normal)
                ApplyLayout(1f);
        }

        private void ApplyLayout(float ignored)
        {
            if (IsDisposed || _card == null)
                return;

            int width = ClientSize.Width;
            int height = ClientSize.Height;
            if (width <= 0 || height <= 0)
                return;

            float dpiScale = Math.Max(1f, DeviceDpi / 96f);
            float fitScale = Math.Min((width - 32f) / 500f, (height - 32f) / 504f);
            float scale = Math.Max(0.45f, Math.Min(dpiScale, fitScale));
            ApplyScale(scale);
        }

        private void ApplyScale(float scale)
        {
            _uiScale = scale;
            EnsureFonts(scale);

            _card.UiScale = scale;
            _card.CornerRadius = Px(28f);
            _emblem.UiScale = scale;
            _unlockButton.UiScale = scale;
            _pinInput.Configure(_pinFont, _placeholderFont, Px(16f), scale);

            int cardWidth = Px(500f);
            int cardHeight = Px(504f);
            int pad = Px(42f);
            int innerWidth = cardWidth - pad * 2;
            _card.SetBounds(
                (ClientSize.Width - cardWidth) / 2,
                (ClientSize.Height - cardHeight) / 2,
                cardWidth, cardHeight);

            int emblemSize = Px(68f);
            _emblem.SetBounds((cardWidth - emblemSize) / 2, Px(36f), emblemSize, emblemSize);
            _titleLabel.SetBounds(pad, Px(116f), innerWidth, Px(44f));
            _subtitleLabel.SetBounds(pad, Px(164f), innerWidth, Px(24f));
            _pinInput.SetBounds(pad, Px(224f), innerWidth, Px(60f));
            _errorLabel.SetBounds(pad, Px(292f), innerWidth, Px(28f));
            _unlockButton.SetBounds(pad, Px(330f), innerWidth, Px(58f));
            _footerLabel.SetBounds(pad, Px(420f), innerWidth, Px(40f));

            _titleLabel.TextAlign = ContentAlignment.MiddleCenter;
            _subtitleLabel.TextAlign = ContentAlignment.MiddleCenter;
            _footerLabel.TextAlign = ContentAlignment.MiddleCenter;
            _errorLabel.TextAlign = ContentAlignment.MiddleCenter;

            Invalidate();
        }

        private void EnsureFonts(float scale)
        {
            if (Math.Abs(scale - _fontScale) < 0.005f)
                return;

            Font title = new Font("Segoe UI", 33f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            Font subtitle = new Font("Segoe UI", 16.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            Font pin = new Font("Segoe UI", 18f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            Font placeholder = new Font("Segoe UI", 16f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            Font error = new Font("Segoe UI", 14f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            Font button = new Font("Segoe UI", 17f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            Font footer = new Font("Segoe UI", 13f * scale, FontStyle.Regular, GraphicsUnit.Pixel);

            _titleLabel.Font = title;
            _subtitleLabel.Font = subtitle;
            _errorLabel.Font = error;
            _footerLabel.Font = footer;
            _unlockButton.Font = button;
            _pinInput.Configure(pin, placeholder, Px(16f), scale);

            DisposeFont(_titleFont);
            DisposeFont(_subtitleFont);
            DisposeFont(_pinFont);
            DisposeFont(_placeholderFont);
            DisposeFont(_errorFont);
            DisposeFont(_buttonFont);
            DisposeFont(_footerFont);

            _titleFont = title;
            _subtitleFont = subtitle;
            _pinFont = pin;
            _placeholderFont = placeholder;
            _errorFont = error;
            _buttonFont = button;
            _footerFont = footer;
            _fontScale = scale;
        }

        private static void DisposeFont(Font font)
        {
            font?.Dispose();
        }

        private int Px(float pixels)
        {
            return Math.Max(1, (int)Math.Round(pixels * _uiScale));
        }

        private void PinInputOnPinChanged(object sender, EventArgs e)
        {
            if (_closing || _lockoutUntilMs.HasValue)
                return;
            _pinInput.SetInvalid(false);
            SetStatus(string.Empty, LockUiPalette.Info);
        }

        private void AttemptUnlock()
        {
            if (_closing || _lockoutUntilMs.HasValue || !_pinInput.Enabled)
                return;

            string pin = _pinInput.Pin;
            if (pin.Length == 0)
            {
                _pinInput.SetInvalid(true);
                SetStatus(_s.EnterPinLabel, LockUiPalette.Error);
                _pinInput.FocusInput();
                return;
            }

            if (_locker.TryUnlock(pin))
            {
                CompleteLocalUnlock();
                return;
            }

            _failedAttempts++;
            _pinInput.ClearPin();
            _pinInput.SetReveal(false);
            _pinInput.SetInvalid(true);

            if (_failedAttempts >= MaximumAttempts)
            {
                BeginLockout();
                return;
            }

            int left = MaximumAttempts - _failedAttempts;
            SetStatus(
                _s.WrongPin + "  ·  " + string.Format(_s.PinAttemptsLeft, left),
                LockUiPalette.Error);
            _pinInput.FocusInput();
        }

        private void BeginLockout()
        {
            _lockoutUntilMs = Environment.TickCount64 + LockoutDurationMs;
            _pinInput.ClearPin();
            _pinInput.SetReveal(false);
            _pinInput.SetInvalid(false);
            _pinInput.Enabled = false;
            _unlockButton.Enabled = false;
            UpdateLockoutStatus();
        }

        private void UpdateLockoutStatus()
        {
            if (!_lockoutUntilMs.HasValue)
                return;

            long remaining = _lockoutUntilMs.Value - Environment.TickCount64;
            if (remaining <= 0)
            {
                _lockoutUntilMs = null;
                _failedAttempts = 0;
                _pinInput.Enabled = true;
                _unlockButton.Enabled = true;
                _pinInput.SetInvalid(false);
                SetStatus(_s.PinLockedReady, LockUiPalette.Info);
                _pinInput.FocusInput();
                return;
            }

            int seconds = (int)Math.Ceiling(remaining / 1000d);
            SetStatus(string.Format(_s.PinLockedSeconds, seconds), LockUiPalette.Error);
        }

        private void SetStatus(string text, Color color)
        {
            text = text ?? string.Empty;
            if (_statusText == text && _statusColor == color.ToArgb())
                return;

            _statusText = text;
            _statusColor = color.ToArgb();
            _errorLabel.Text = text;
            _errorLabel.ForeColor = color;
            _errorLabel.Visible = !string.IsNullOrEmpty(text);
            _errorLabel.Invalidate();
        }

        private void CompleteLocalUnlock()
        {
            if (_closing)
                return;
            _authorizedToClose = true;
            _closing = true;
            StopProtection();
            Close();
        }

        /// <summary>
        /// Unlocks the screen through an authenticated web request. This is
        /// deliberately separate from the PIN check used by the lock form.
        /// </summary>
        public void UnlockFromWeb()
        {
            if (_closing || IsDisposed)
                return;

            _remoteUnlockRequested = true;
            if (!IsHandleCreated)
                return;

            try
            {
                BeginInvoke((Action)CompleteRemoteUnlock);
            }
            catch (InvalidOperationException)
            {
                // The form is already going away.
            }
        }

        private void CompleteRemoteUnlock()
        {
            if (_closing || IsDisposed)
                return;

            _authorizedToClose = true;
            _closing = true;
            StopProtection();
            Close();
        }

        private void StopProtection()
        {
            _guardTimer?.Stop();
            UninstallKeyboardHook();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_authorizedToClose)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_closing || IsDisposed)
                return;

            if (IsHandleCreated)
            {
                BeginInvoke((Action)(() =>
                {
                    if (_closing || IsDisposed || !Visible)
                        return;
                    ReassertForeground();
                }));
            }
        }

        private void GuardTimerOnTick(object sender, EventArgs e)
        {
            if (_closing || IsDisposed)
                return;

            Rectangle virtualScreen = SystemInformation.VirtualScreen;
            if (Bounds != virtualScreen)
            {
                Bounds = virtualScreen;
                ApplyLayout(1f);
            }

            if (WindowState != FormWindowState.Normal)
            {
                WindowState = FormWindowState.Normal;
                Bounds = virtualScreen;
            }

            if (!TopMost)
                TopMost = true;

            if (_lockoutUntilMs.HasValue)
                UpdateLockoutStatus();

            bool focusInside = _pinInput.ContainsFocus || _unlockButton.Focused;
            if (ActiveForm != this || !focusInside)
                ReassertForeground();
        }

        private void ReassertForeground()
        {
            if (_closing || IsDisposed || !Visible)
                return;

            TopMost = true;
            if (ActiveForm != this)
                Activate();
            BringToFront();

            if (!_pinInput.ContainsFocus && !_unlockButton.Focused)
            {
                if (_pinInput.Enabled)
                    _pinInput.FocusInput();
                else if (_unlockButton.Enabled)
                    _unlockButton.Focus();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // The complete background is painted by OnPaint for a flicker-free
            // full-screen canvas.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            var bounds = ClientRectangle;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            using (var background = new LinearGradientBrush(
                bounds, LockUiPalette.BackgroundTop,
                LockUiPalette.BackgroundBottom, 48f))
            {
                graphics.FillRectangle(background, bounds);
            }

            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;

            float w = bounds.Width;
            float h = bounds.Height;
            DrawGlow(graphics,
                new RectangleF(-w * 0.22f, -h * 0.35f, w * 0.78f, h * 0.95f),
                Color.FromArgb(44, 47, 128, 237));
            DrawGlow(graphics,
                new RectangleF(w * 0.54f, h * 0.34f, w * 0.70f, h * 0.95f),
                Color.FromArgb(40, 14, 165, 233));
            DrawGlow(graphics,
                new RectangleF(w * 0.30f, -h * 0.52f, w * 0.65f, h * 0.85f),
                Color.FromArgb(24, 99, 102, 241));

            if (_card != null && _card.Width > 0 && _card.Height > 0)
            {
                var cardRect = _card.Bounds;
                float radius = _uiScale * 28f;
                for (int layer = 6; layer >= 1; layer--)
                {
                    float spread = layer * 7f * _uiScale;
                    var shadowRect = new RectangleF(
                        cardRect.X - spread,
                        cardRect.Y - spread + 10f * _uiScale,
                        cardRect.Width + spread * 2f,
                        cardRect.Height + spread * 2f);
                    using (var shadowPath = LockUiDrawing.RoundedRectangle(shadowRect, radius + spread))
                    using (var shadow = new SolidBrush(Color.FromArgb(14 + (6 - layer) * 2, 0, 0, 0)))
                    {
                        graphics.FillPath(shadow, shadowPath);
                    }
                }
            }
        }

        private static void DrawGlow(Graphics graphics, RectangleF rect, Color centerColor)
        {
            if (rect.Width <= 1f || rect.Height <= 1f)
                return;

            using (var path = new GraphicsPath())
            {
                path.AddEllipse(rect);
                using (var glow = new PathGradientBrush(path))
                {
                    glow.CenterColor = centerColor;
                    glow.SurroundColors = new[]
                    {
                        Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B)
                    };
                    glow.CenterPoint = new PointF(
                        rect.X + rect.Width / 2f,
                        rect.Y + rect.Height / 2f);
                    glow.FocusScales = new PointF(0.18f, 0.18f);
                    graphics.FillPath(glow, path);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopProtection();
                _guardTimer?.Dispose();
                _locker?.Dispose();
            }

            base.Dispose(disposing);

            if (disposing)
            {
                DisposeFont(_titleFont);
                DisposeFont(_subtitleFont);
                DisposeFont(_pinFont);
                DisposeFont(_placeholderFont);
                DisposeFont(_errorFont);
                DisposeFont(_buttonFont);
                DisposeFont(_footerFont);
                _titleFont = null;
                _subtitleFont = null;
                _pinFont = null;
                _placeholderFont = null;
                _errorFont = null;
                _buttonFont = null;
                _footerFont = null;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Alt | Keys.Tab) ||
                keyData == (Keys.Alt | Keys.F4) ||
                keyData == (Keys.Control | Keys.Escape) ||
                keyData == (Keys.Control | Keys.Shift | Keys.Escape) ||
                keyData == (Keys.Alt | Keys.Escape) ||
                keyData == (Keys.Alt | Keys.Space) ||
                keyData == Keys.LWin ||
                keyData == Keys.RWin ||
                keyData == Keys.Apps)
            {
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_TOOLWINDOW = 0x00000080;
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        private void InstallKeyboardHook()
        {
            if (_hookId != IntPtr.Zero)
                return;
            _hookId = SetWindowsHookEx(
                WH_KEYBOARD_LL, _hookProc, GetModuleHandle(null), 0);
        }

        private void UninstallKeyboardHook()
        {
            if (_hookId == IntPtr.Zero)
                return;
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int message = wParam.ToInt32();
                bool keyDown = message == WM_KEYDOWN || message == WM_SYSKEYDOWN;
                bool keyUp = message == WM_KEYUP || message == WM_SYSKEYUP;
                if (keyDown || keyUp)
                {
                    var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    bool alt = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                    bool ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                    bool shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;

                    if (kb.vkCode == VK_LWIN || kb.vkCode == VK_RWIN ||
                        kb.vkCode == VK_APPS || kb.vkCode == VK_SNAPSHOT)
                    {
                        return (IntPtr)1;
                    }

                    if (keyDown)
                    {
                        if (alt && (kb.vkCode == VK_TAB || kb.vkCode == VK_ESCAPE ||
                                    kb.vkCode == VK_F4 || kb.vkCode == VK_SPACE))
                        {
                            return (IntPtr)1;
                        }

                        if (ctrl && kb.vkCode == VK_ESCAPE)
                            return (IntPtr)1;

                        if (ctrl && shift && kb.vkCode == VK_ESCAPE)
                            return (IntPtr)1;
                    }
                }
            }

            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;

        private const int VK_TAB = 0x09;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_SPACE = 0x20;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;
        private const int VK_SHIFT = 0x10;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;
        private const int VK_APPS = 0x5D;
        private const int VK_F4 = 0x73;
        private const int VK_SNAPSHOT = 0x2C;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public int vkCode;
            public int scanCode;
            public int flags;
            public int time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(
            int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(
            IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
    }
}
