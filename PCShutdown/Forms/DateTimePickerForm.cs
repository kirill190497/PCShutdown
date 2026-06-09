using System;
using System.Drawing;
using System.Windows.Forms;
using PCShutdown.Classes.DarkMode;

namespace PCShutdown.Forms
{
    public class DateTimePickerForm : Form
    {
        private readonly DateTimePicker _picker = new DateTimePicker();
        private readonly Button _ok = new Button();
        private readonly Button _cancel = new Button();

        public DateTime Value => _picker.Value;

        public DateTimePickerForm(DateTime initial)
        {
            Text = "Edit time";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(320, 120);

            _picker.Format = DateTimePickerFormat.Custom;
            _picker.CustomFormat = "yyyy-MM-dd HH:mm";
            _picker.ShowUpDown = true;
            _picker.Value = initial;
            _picker.Location = new Point(16, 16);
            _picker.Width = ClientSize.Width - 32;

            _ok.Text = "OK";
            _ok.DialogResult = DialogResult.OK;
            _ok.Location = new Point(ClientSize.Width - 180, 70);
            _ok.Width = 70;

            _cancel.Text = "Cancel";
            _cancel.DialogResult = DialogResult.Cancel;
            _cancel.Location = new Point(ClientSize.Width - 100, 70);
            _cancel.Width = 70;

            Controls.Add(_picker);
            Controls.Add(_ok);
            Controls.Add(_cancel);

            new DarkModeCS(this, true, false, PCShutdown.Program.Cfg.DarkMode);
        }
    }
}


