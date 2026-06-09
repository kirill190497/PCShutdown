
using PCShutdown.Classes;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;


namespace PCShutdown.Forms
{
    internal class TransparentPanel : Panel
    {
        public TransparentPanel()
        {
            this.SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            this.BackColor = Color.Transparent;
            this.DoubleBuffered = true;
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Do not paint default background to avoid opaque rectangle
        }
        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_TRANSPARENT = 0x20;
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }
    }
    public partial class ScreenLockerForm : Form
    {
        private bool Unlocked = false;
        private string Pin { get; set; }
        public ScreenLocker Locker { get; set; }
        private readonly Strings S = ShutdownApp.Translation.Lang.Strings;
        private int _failedAttempts = 0;
        private DateTime? _lockoutEnd = null;
        private Timer _lockoutTimer;
        private Label _statusLabel;
        public ScreenLockerForm(string pin = "")
        {
            InitializeComponent();

            Locker = new ScreenLocker(pin);
            Pin = pin;
            // Fullscreen setup across all monitors without transparency to avoid artifacts
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = SystemInformation.VirtualScreen;
            this.TopMost = true;
            this.ControlBox = false;
            this.ShowInTaskbar = false;
            this.WindowState = FormWindowState.Normal;
            this.BackColor = Color.Black;
            this.Opacity = 0.78; // semi-transparent overlay
            this.KeyPreview = true;
            this.AutoSize = false; // prevent scrollbars via autosize

            var bounds = this.Bounds;
            LockedLabel.AutoSize = true;
            panel1.AutoSize = true;
            unlockButton.AutoSize = true;
            LockedLabel.Text = S.ScreenLocked;
            LockedLabel.Font = new Font("Segoe UI", 48F, FontStyle.Italic, GraphicsUnit.Point);
            LockedLabel.ForeColor = Color.WhiteSmoke;
            pincode.PlaceholderText = S.EnterPinLabel;
            unlockButton.Text = S.UnlockButton;
            // Replace default panel with truly transparent panel to avoid lighter rectangle
            var tp = new TransparentPanel
            {
                Name = panel1.Name,
                Location = panel1.Location,
                Size = panel1.Size,
                Anchor = panel1.Anchor
            };
            tp.SuspendLayout();
            while (panel1.Controls.Count > 0)
            {
                var c = panel1.Controls[0];
                panel1.Controls.RemoveAt(0);
                tp.Controls.Add(c);
            }
            tp.ResumeLayout();
            this.Controls.Remove(panel1);
            panel1.Dispose();
            panel1 = tp;
            this.Controls.Add(panel1);
            panel1.BackColor = Color.Transparent;
            panel1.Anchor = AnchorStyles.None;
            panel1.Location = new Point(bounds.Left + bounds.Width / 2 - panel1.Width / 2, bounds.Top + bounds.Height / 2 - panel1.Height / 2);
            ErrorLabel.BackColor = Color.Transparent;
            LockedLabel.BackColor = Color.Transparent;
            LockedLabel.ForeColor = Color.White;
            ErrorLabel.Visible = false;
            pincode.UseSystemPasswordChar = false;
            pincode.PasswordChar = '●';
            // Unify palette and improve visibility over semi-transparent overlay
            pincode.BackColor = Color.FromArgb(72, 72, 72); // slightly lighter than button
            pincode.ForeColor = Color.Gainsboro;
            pincode.BorderStyle = BorderStyle.None;
            pincode.Margin = new Padding(0);
            pincode.AutoSize = false;
            pincode.Multiline = true; // to vertically center glyphs by height
            pincode.TextAlign = HorizontalAlignment.Left;
            pincode.Font = new Font("Segoe UI", 16F, FontStyle.Bold);
            LockedLabel.ForeColor = Color.White;
            ErrorLabel.ForeColor = Color.OrangeRed;
            ErrorLabel.Font = new Font("Segoe UI", 10F, FontStyle.Regular);
            unlockButton.FlatStyle = FlatStyle.Flat;
            unlockButton.BackColor = Color.FromArgb(64, 64, 64); // button a bit darker than input
            unlockButton.ForeColor = Color.White;
            unlockButton.FlatAppearance.BorderSize = 0;
            unlockButton.Font = new Font("Segoe UI", 10F, FontStyle.Regular);


            // Align input and button to equal height and seamless touch
            var commonHeight = 46;
            pincode.Size = new Size(Math.Max(180, LockedLabel.Width / 2), commonHeight);
            unlockButton.Size = new Size(Math.Max(120, LockedLabel.Width / 6), commonHeight);
            pincode.Location = new Point(LockedLabel.Location.X + (LockedLabel.Width / 4), LockedLabel.Location.Y + LockedLabel.Height + 4);
            unlockButton.Location = new Point(pincode.Right, pincode.Top);
            unlockButton.Cursor = Cursors.Hand;
            ApplyBootstrapStyleToInputAndButton();
            SetTextBoxMargins(pincode, 18, 12);

            Cursor.Show();
            // Status label under input (attempts / countdown)
            _statusLabel = new Label
            {
                AutoSize = true,
                BackColor = Color.Black, // avoid ghosting over transparent panel
                ForeColor = Color.Gainsboro,
                Text = string.Empty
            };
            _statusLabel.Font = new Font("Segoe UI", 10F, FontStyle.Regular);
            panel1.Controls.Add(_statusLabel);
            // remove length indicator; keep simple input
            pincode.TextChanged += (s, e) => { pincode.ForeColor = Color.Gainsboro; ErrorLabel.Visible = false; if(!_lockoutEnd.HasValue) SetStatus(string.Empty, false); };
            CenterContent();
            this.Resize += (s, e) => CenterContent();
            this.Shown += (s, e) => CenterContent();
            this.Resize += (s, e) => ApplyBootstrapStyleToInputAndButton();

            // Install global low-level keyboard hook to block system combos
            _hookId = SetHook(_proc);

        }




        private void ScreenLockerForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!Unlocked)
                e.Cancel = true;
        }

        public bool Unlock(string pin = "")
        {
            if (_lockoutEnd.HasValue)
            {
                var remaining = (int)Math.Ceiling((_lockoutEnd.Value - DateTime.Now).TotalSeconds);
                if (remaining > 0)
                {
                    SetStatus($"Повторите попытку через {remaining} сек.", true);
                    return false;
                }
                else
                {
                    // lockout expired
                    _lockoutEnd = null;
                    _failedAttempts = 0;
                    pincode.Enabled = true;
                    unlockButton.Enabled = true;
                    SetStatus("Можно попробовать снова", false);
                }
            }
            if (pin != "")
            {
                pincode.Text = pin;
            }
            Unlocked = Locker.TryUnlock(pincode.Text);
            if (Unlocked)
            {
                UnhookWindowsHookEx(_hookId);
                Close();
            }
            else
            {
                _failedAttempts++;
                var left = Math.Max(0, 3 - _failedAttempts);
                SetStatus($"{S.WrongPassword}  Осталось попыток: {left}", true);
                pincode.ForeColor = Color.Red;
                if (_failedAttempts >= 3)
                {
                    // start lockout
                    _lockoutEnd = DateTime.Now.AddSeconds(30);
                    pincode.Enabled = false;
                    unlockButton.Enabled = false;
                    if (_lockoutTimer == null)
                    {
                        _lockoutTimer = new Timer();
                        _lockoutTimer.Interval = 1000;
                        _lockoutTimer.Tick += (s, e2) =>
                        {
                            var remain = (int)Math.Ceiling((_lockoutEnd.Value - DateTime.Now).TotalSeconds);
                            if (remain <= 0)
                            {
                                _lockoutTimer.Stop();
                                _lockoutEnd = null;
                                _failedAttempts = 0;
                                pincode.Enabled = true;
                                unlockButton.Enabled = true;
                                SetStatus("Можно попробовать снова", false);
                                pincode.ForeColor = Color.Gainsboro;
                                pincode.Focus();
                            }
                            else
                            {
                                SetStatus($"Повторите попытку через {remain} сек.", true);
                            }
                        };
                    }
                    _lockoutTimer.Stop();
                    _lockoutTimer.Start();
                }
            }
            return Unlocked;
        }

        private void ShowMessage(string text, bool error = true)
        {
            ErrorLabel.Text = text;
            ErrorLabel.Visible = true;
        }



        private void button1_Click(object sender, EventArgs e)
        {
            Unlock();
        }

        private void ScreenLockerForm_KeyDown(object sender, KeyEventArgs e)
        {
            List<Keys> lockedKeys = new()
            {
                Keys.LWin, Keys.RWin, Keys.Space, Keys.Escape, Keys.End, Keys.PrintScreen, Keys.Tab, Keys.Menu, Keys.Shift, Keys.Control, Keys.Alt, Keys.ControlKey, Keys.LControlKey, Keys.RControlKey, Keys.F4
            };
            if (lockedKeys.Contains(e.KeyCode))
            {
                e.Handled = true;
            }
            if (e.KeyCode == Keys.Enter)
            {
                if (pincode.Focused)
                {
                    Unlock();
                }
            }
            else
            {
                if (!pincode.Focused)
                {

                    pincode.Focus();
                    pincode.Text += e.KeyCode;
                    pincode.SelectionStart = pincode.TextLength;

                }

            }
        }

        private void ScreenLockerForm_Paint(object sender, PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Black);

        }

        private void LockedLabel_Paint(object sender, PaintEventArgs e)
        {

        }


        private void pincode_TextChanged(object sender, EventArgs e)
        {
            pincode.ForeColor = Color.Gainsboro;
            ErrorLabel.Visible = false;
            var textBox = (TextBox)sender;
            string text = textBox.Text;
            for (int i = 0; i < text.Length; i++)
            {
                if (!char.IsDigit(text[i]))
                {
                    //MessageBox.Show(text[i].ToString());
                    text = text.Replace(text[i].ToString(), "");
                    pincode.Text = text;
                }

            }
        }

        private void pincode_KeyPress(object sender, KeyPressEventArgs e)
        {
            char number = e.KeyChar;

            if (!char.IsDigit(number) && number != 8) // цифры и клавиша BackSpace
            {
                e.Handled = true;
            }
        }

        private void panel1_Paint(object sender, PaintEventArgs e)
        {
            // keep transparent so center panel floats above overlay
        }

        private void ScreenLockerForm_Deactivate(object sender, EventArgs e)
        {
            // Keep focus and stay on top to reduce chances of interacting with desktop
            this.TopMost = true;
            this.BringToFront();
            this.Activate();
            if (this.InvokeRequired)
            {
                Invoke(() => { pincode.Focus(); });
            }
            else
                pincode.Focus();
        }

        private void CenterContent()
        {
            var bounds = this.Bounds;
            var size = panel1.PreferredSize;
            panel1.Size = size;
            panel1.Location = new Point(bounds.Left + bounds.Width / 2 - size.Width / 2, bounds.Top + bounds.Height / 2 - size.Height / 2);
            if (_statusLabel != null)
            {
                _statusLabel.Location = new Point(pincode.Left, pincode.Bottom + 8);
                // ensure panel is tall enough to fit status label
                if (_statusLabel.Bottom + 12 > panel1.Height)
                {
                    panel1.Height = _statusLabel.Bottom + 12;
                }
            }
        }

        private void ApplyBootstrapStyleToInputAndButton()
        {
            // Ensure same height and seamless layout
            var h = 46;
            pincode.Height = h;
            unlockButton.Height = h;
            unlockButton.Location = new Point(pincode.Right, pincode.Top);

            // Colors in Bootstrap style
            unlockButton.BackColor = Color.FromArgb(64, 64, 64); // neutral button style
            unlockButton.ForeColor = Color.White;
            unlockButton.FlatStyle = FlatStyle.Flat;
            unlockButton.FlatAppearance.BorderSize = 0;

            // Rounded corners: input left, button right
            if (InvokeRequired)
            {
                BeginInvoke(() => {
                    ApplyRoundedCorners(pincode, h / 2, roundLeft: true, roundRight: false);
                    ApplyRoundedCorners(unlockButton, h / 2, roundLeft: false, roundRight: true);
                });
                
            }
            else
            {
                ApplyRoundedCorners(pincode, h / 2, roundLeft: true, roundRight: false);
                ApplyRoundedCorners(unlockButton, h / 2, roundLeft: false, roundRight: true);
            }
            
        }

        private void ApplyRoundedCorners(Control control, int radius, bool roundLeft, bool roundRight)
        {
            var r = control.ClientRectangle;
            r.Width -= 1; r.Height -= 1;
            using (var path = new GraphicsPath())
            {
                int d = radius * 2;
                // Top-left
                if (roundLeft)
                    path.AddArc(r.X, r.Y, d, d, 180, 90);
                else
                    path.AddLine(r.X, r.Y, r.X, r.Y);
                // Top-right
                if (roundRight)
                    path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                else
                    path.AddLine(r.Right, r.Y, r.Right, r.Y);
                // Bottom-right
                if (roundRight)
                    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                else
                    path.AddLine(r.Right, r.Bottom, r.Right, r.Bottom);
                // Bottom-left
                if (roundLeft)
                    path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                else
                    path.AddLine(r.X, r.Bottom, r.X, r.Bottom);
                path.CloseFigure();

                if (InvokeRequired)
                {
                    BeginInvoke(() =>
                    {
                        control.Region = new Region(path);
                    });
                }
            }
        }

        // === TextBox left/right inner margins via WinAPI ===
        private const int EM_SETMARGINS = 0xD3;
        private const int EC_LEFTMARGIN = 0x1;
        private const int EC_RIGHTMARGIN = 0x2;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private void SetTextBoxMargins(TextBox textBox, int left, int right)
        {
            int wParam = EC_LEFTMARGIN | EC_RIGHTMARGIN;
            int lParam = (right << 16) | (left & 0xFFFF);
            SendMessage(textBox.Handle, EM_SETMARGINS, (IntPtr)wParam, (IntPtr)lParam);
        }

        private void SetStatus(string text, bool warn)
        {
            if (_statusLabel == null) return;
            _statusLabel.Text = text ?? string.Empty;
            _statusLabel.ForeColor = warn ? Color.OrangeRed : Color.Gainsboro;
            _statusLabel.Visible = !string.IsNullOrEmpty(_statusLabel.Text);
            _statusLabel.Refresh();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Swallow common system key combos (cannot block Ctrl+Alt+Del)
            if (keyData == (Keys.Alt | Keys.Tab) ||
                keyData == (Keys.Alt | Keys.F4) ||
                keyData == (Keys.Control | Keys.Escape) ||
                keyData == (Keys.LWin) ||
                keyData == (Keys.RWin) ||
                keyData == (Keys.Control | Keys.Shift | Keys.Escape) ||
                keyData == (Keys.Alt | Keys.Escape))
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
                cp.ExStyle |= WS_EX_TOOLWINDOW; // hide from Alt+Tab
                return cp;
            }
        }

        // ===== Keyboard low-level hook to block Win/Alt+Tab/Alt+Esc etc. =====
        private static IntPtr _hookId = IntPtr.Zero;
        private static LowLevelKeyboardProc _proc = HookCallback;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        private const int VK_TAB = 0x09;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_F4 = 0x73;
        private const int VK_LWIN = 0x5B;
        private const int VK_RWIN = 0x5C;
        private const int VK_APPS = 0x5D; // context menu key
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12; // Alt
        private const int VK_SHIFT = 0x10;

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
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private static IntPtr SetHook(LowLevelKeyboardProc proc)
        {
            using (var curProcess = System.Diagnostics.Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
            {
                return SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private static bool IsKeyDown(int vKey)
        {
            return (GetAsyncKeyState(vKey) & 0x8000) != 0;
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                bool alt = IsKeyDown(VK_MENU);
                bool ctrl = IsKeyDown(VK_CONTROL);
                bool shift = IsKeyDown(VK_SHIFT);

                // Block Win keys and context menu
                if (kb.vkCode == VK_LWIN || kb.vkCode == VK_RWIN || kb.vkCode == VK_APPS)
                    return (IntPtr)1;

                // Block Alt+Tab, Alt+Esc, Alt+F4
                if (alt && (kb.vkCode == VK_TAB || kb.vkCode == VK_ESCAPE || kb.vkCode == VK_F4))
                    return (IntPtr)1;

                // Block Ctrl+Esc
                if (ctrl && kb.vkCode == VK_ESCAPE)
                    return (IntPtr)1;

                // Block Ctrl+Shift+Esc (Task Manager)
                if (ctrl && shift && kb.vkCode == VK_ESCAPE)
                    return (IntPtr)1;
            }
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }
    }
}
