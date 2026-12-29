using Microsoft.Win32;
using PCShutdown.Classes;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace PCShutdown.Forms
{
    public partial class ConfigForm : Form
    {
        private readonly Strings S = ShutdownApp.Translation.Lang.Strings;
        private readonly Config Cfg = ShutdownApp.Cfg;
        private readonly List<ComboBoxItem> LoadedLanguages = new();
        private readonly Dictionary<string, Label> Labels = new(StringComparer.Ordinal);
        private readonly List<AppLaunchConfig> Applications = new();

        private const int NameColumn = 0;
        private const int PathColumn = 1;
        private const int ArgumentsColumn = 2;
        private const int WorkingDirectoryColumn = 3;
        private const int RunAsAdminColumn = 4;
        private const int IdColumn = 5;

        private TabControl tabs;
        private TabPage generalTab;
        private TabPage securityTab;
        private TabPage telegramTab;
        private TabPage mqttTab;
        private TabPage applicationsTab;

        private NumericUpDown delayInput;
        private NumericUpDown serverPortInput;
        private NumericUpDown mqttPortInput;
        private ComboBox languageBox;
        private CheckBox autorunCheck;
        private CheckBox darkThemeCheck;
        private CheckBox checkMacCheck;
        private TextBox workPathBox;
        private TextBox passwordBox;
        private CheckBox showPasswordCheck;
        private CheckBox passwordCheck;
        private TextBox pinBox;
        private CheckBox showPinCheck;
        private TextBox telegramTokenBox;
        private TextBox telegramAdminBox;
        private Button editTelegramMenuButton;
        private CheckBox mqttEnabledCheck;
        private TextBox mqttServerBox;
        private TextBox mqttUserBox;
        private TextBox mqttPasswordBox;
        private CheckBox showMqttPasswordCheck;
        private TextBox mqttBaseTopicBox;
        private CheckBox mqttUseTlsCheck;
        private CheckBox homedEnabledCheck;
        private TextBox homedInstanceBox;
        private TextBox homedPrefixBox;
        private Label applicationsDescriptionLabel;
        private DataGridView appsGrid;
        private Button saveButton;
        private Button closeButton;
        private Button browseWorkPathButton;
        private Button openWorkPathButton;
        private Button addAppButton;
        private Button removeAppButton;
        private Button testAppButton;
        private Button browseAppButton;
        private FolderBrowserDialog workPathDialog;
        private OpenFileDialog appFileDialog;

        public ConfigForm()
        {
            BuildUi();
            LoadValues();
            ApplyTranslation();
        }

        public ConfigForm(bool advancedSettings) : this()
        {
            // All settings are visible on tabs now. The overload is kept because
            // the tray menu and older callers still construct the form with it.
        }

        private Label AddLabel(Control parent, string key, int x, int y, int width = 0, int height = 22)
        {
            Label label = new()
            {
                Name = key,
                Text = key,
                Location = new Point(x, y),
                AutoSize = width == 0
            };
            if (width > 0)
            {
                label.AutoSize = false;
                label.Size = new Size(width, height);
            }
            parent.Controls.Add(label);
            Labels[key] = label;
            return label;
        }

        private static TextBox AddTextBox(Control parent, int x, int y, int width, int maxLength = 32767)
        {
            TextBox box = new()
            {
                Location = new Point(x, y),
                Size = new Size(width, 27),
                MaxLength = maxLength
            };
            parent.Controls.Add(box);
            return box;
        }

        private Button AddButton(Control parent, int x, int y, int width, int height, EventHandler click)
        {
            Button button = new()
            {
                Location = new Point(x, y),
                Size = new Size(width, height),
                UseVisualStyleBackColor = true
            };
            button.Click += click;
            parent.Controls.Add(button);
            return button;
        }

        private void BuildUi()
        {
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(960, 680);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Name = "ConfigForm";
            ShowInTaskbar = true;

            workPathDialog = new FolderBrowserDialog { ShowNewFolderButton = true };
            appFileDialog = new OpenFileDialog
            {
                CheckFileExists = true,
                Multiselect = false,
                Filter = "Executable files (*.exe;*.bat;*.cmd;*.lnk)|*.exe;*.bat;*.cmd;*.lnk|All files (*.*)|*.*"
            };

            tabs = new TabControl
            {
                Location = new Point(12, 12),
                Size = new Size(936, 606),
                Name = "tabs"
            };
            generalTab = new TabPage { Name = "generalTab" };
            securityTab = new TabPage { Name = "securityTab" };
            telegramTab = new TabPage { Name = "telegramTab" };
            mqttTab = new TabPage { Name = "mqttTab" };
            applicationsTab = new TabPage { Name = "applicationsTab" };
            tabs.TabPages.AddRange(new[] { generalTab, securityTab, telegramTab, mqttTab, applicationsTab });
            Controls.Add(tabs);

            BuildGeneralTab();
            BuildSecurityTab();
            BuildTelegramTab();
            BuildMqttTab();
            BuildApplicationsTab();

            saveButton = AddButton(this, 760, 634, 92, 32, Save_Click);
            closeButton = AddButton(this, 860, 634, 88, 32, (_, _) => Close());
            AcceptButton = saveButton;
            CancelButton = closeButton;
        }

        private void BuildGeneralTab()
        {
            AddLabel(generalTab, "DelayLabel", 18, 24);
            delayInput = new NumericUpDown
            {
                Location = new Point(200, 20),
                Size = new Size(110, 27),
                Minimum = 0,
                Maximum = 3600
            };
            generalTab.Controls.Add(delayInput);

            AddLabel(generalTab, "ServerPortLabel", 18, 62);
            serverPortInput = new NumericUpDown
            {
                Location = new Point(200, 58),
                Size = new Size(110, 27),
                Minimum = 1,
                Maximum = 65535
            };
            generalTab.Controls.Add(serverPortInput);

            AddLabel(generalTab, "LanguageLabel", 18, 100);
            languageBox = new ComboBox
            {
                Location = new Point(200, 96),
                Size = new Size(360, 27),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            generalTab.Controls.Add(languageBox);

            autorunCheck = new CheckBox { Location = new Point(18, 138), AutoSize = true };
            generalTab.Controls.Add(autorunCheck);
            darkThemeCheck = new CheckBox { Location = new Point(260, 138), AutoSize = true };
            generalTab.Controls.Add(darkThemeCheck);
            checkMacCheck = new CheckBox { Location = new Point(18, 174), AutoSize = true };
            generalTab.Controls.Add(checkMacCheck);

            AddLabel(generalTab, "WorkingPath", 18, 216);
            workPathBox = AddTextBox(generalTab, 200, 212, 516, 512);
            workPathBox.ReadOnly = true;
            browseWorkPathButton = AddButton(generalTab, 724, 211, 100, 29, (_, _) => BrowseWorkPath());
            openWorkPathButton = AddButton(generalTab, 832, 211, 86, 29, (_, _) => OpenWorkPath());

            AddLabel(generalTab, "RestartApp", 18, 258, 900, 48);
        }

        private void BuildSecurityTab()
        {
            AddLabel(securityTab, "PasswordLabel", 18, 32);
            passwordBox = AddTextBox(securityTab, 200, 28, 360, 128);
            passwordBox.UseSystemPasswordChar = true;
            showPasswordCheck = new CheckBox { Location = new Point(576, 30), AutoSize = true };
            securityTab.Controls.Add(showPasswordCheck);
            showPasswordCheck.CheckedChanged += (_, _) => passwordBox.UseSystemPasswordChar = !showPasswordCheck.Checked;

            passwordCheck = new CheckBox { Location = new Point(18, 70), AutoSize = true };
            securityTab.Controls.Add(passwordCheck);

            AddLabel(securityTab, "PinLabel", 18, 116);
            pinBox = AddTextBox(securityTab, 200, 112, 180, 12);
            pinBox.UseSystemPasswordChar = true;
            showPinCheck = new CheckBox { Location = new Point(396, 114), AutoSize = true };
            securityTab.Controls.Add(showPinCheck);
            showPinCheck.CheckedChanged += (_, _) => pinBox.UseSystemPasswordChar = !showPinCheck.Checked;
        }

        private void BuildTelegramTab()
        {
            AddLabel(telegramTab, "TelegramBotTokenLabel", 18, 30);
            telegramTokenBox = AddTextBox(telegramTab, 200, 26, 650, 512);

            AddLabel(telegramTab, "TelegramAdminLabel", 18, 68);
            telegramAdminBox = AddTextBox(telegramTab, 200, 64, 240, 24);
            telegramAdminBox.KeyPress += (_, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };

            editTelegramMenuButton = AddButton(telegramTab, 200, 102, 300, 34, (_, _) =>
                ShutdownApp.Forms.ShowForm(typeof(TelegramMenuForm)));

            AddLabel(telegramTab, "TelegramMenuHint", 18, 154, 900, 70);
        }

        private void BuildMqttTab()
        {
            mqttEnabledCheck = new CheckBox { Location = new Point(18, 22), AutoSize = true };
            mqttTab.Controls.Add(mqttEnabledCheck);
            mqttEnabledCheck.CheckedChanged += (_, _) => UpdateMqttControlState();

            AddLabel(mqttTab, "MQTTServer", 18, 64);
            mqttServerBox = AddTextBox(mqttTab, 200, 60, 300, 256);

            AddLabel(mqttTab, "MQTTPort", 530, 64);
            mqttPortInput = new NumericUpDown
            {
                Location = new Point(630, 60),
                Size = new Size(110, 27),
                Minimum = 1,
                Maximum = 65535
            };
            mqttTab.Controls.Add(mqttPortInput);

            AddLabel(mqttTab, "MQTTUsername", 18, 102);
            mqttUserBox = AddTextBox(mqttTab, 200, 98, 300, 256);

            AddLabel(mqttTab, "MQTTPassword", 18, 140);
            mqttPasswordBox = AddTextBox(mqttTab, 200, 136, 300, 256);
            mqttPasswordBox.UseSystemPasswordChar = true;
            showMqttPasswordCheck = new CheckBox { Location = new Point(514, 138), AutoSize = true };
            mqttTab.Controls.Add(showMqttPasswordCheck);
            showMqttPasswordCheck.CheckedChanged += (_, _) =>
                mqttPasswordBox.UseSystemPasswordChar = !showMqttPasswordCheck.Checked;

            AddLabel(mqttTab, "MQTTBaseTopic", 18, 178);
            mqttBaseTopicBox = AddTextBox(mqttTab, 200, 174, 300, 256);

            mqttUseTlsCheck = new CheckBox { Location = new Point(200, 212), AutoSize = true };
            mqttTab.Controls.Add(mqttUseTlsCheck);

            GroupBox homedGroup = new()
            {
                Location = new Point(16, 254),
                Size = new Size(900, 190),
                Text = "HOMEd"
            };
            mqttTab.Controls.Add(homedGroup);

            homedEnabledCheck = new CheckBox { Location = new Point(16, 28), AutoSize = true };
            homedGroup.Controls.Add(homedEnabledCheck);
            homedEnabledCheck.CheckedChanged += (_, _) => UpdateMqttControlState();

            AddLabel(homedGroup, "HOMEdInstance", 18, 70);
            homedInstanceBox = AddTextBox(homedGroup, 200, 66, 300, 256);

            AddLabel(homedGroup, "HOMEdPrefix", 18, 108);
            homedPrefixBox = AddTextBox(homedGroup, 200, 104, 220, 128);
        }

        private void BuildApplicationsTab()
        {
            applicationsDescriptionLabel = AddLabel(applicationsTab, "ApplicationsDescription", 18, 16, 900, 40);

            appsGrid = new DataGridView
            {
                Location = new Point(16, 62),
                Size = new Size(900, 380),
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.FixedSingle,
                ColumnHeadersHeight = 44,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                EditMode = DataGridViewEditMode.EditOnEnter,
                MultiSelect = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            appsGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "nameColumn",
                FillWeight = 105,
                MinimumWidth = 120,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            appsGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "pathColumn",
                FillWeight = 260,
                MinimumWidth = 220,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            appsGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "argumentsColumn",
                FillWeight = 110,
                MinimumWidth = 90,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            appsGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "workingDirectoryColumn",
                FillWeight = 150,
                MinimumWidth = 120,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            appsGrid.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "runAsAdminColumn",
                FillWeight = 20,
                MinimumWidth = 130,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            appsGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "idColumn",
                Visible = false
            });
            appsGrid.CellDoubleClick += AppsGrid_CellDoubleClick;
            appsGrid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (appsGrid.IsCurrentCellDirty)
                    appsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            applicationsTab.Controls.Add(appsGrid);

            addAppButton = AddButton(applicationsTab, 16, 456, 150, 32, (_, _) => AddApplicationRow());
            removeAppButton = AddButton(applicationsTab, 174, 456, 150, 32, (_, _) => RemoveApplicationRow());
            testAppButton = AddButton(applicationsTab, 332, 456, 190, 32, (_, _) => TestApplicationLaunch());
            browseAppButton = AddButton(applicationsTab, 530, 456, 150, 32, (_, _) => BrowseApplicationPath());
        }

        private void LoadValues()
        {
            workPathBox.Text = Cfg.WorkPath;
            delayInput.Value = Math.Clamp(Cfg.Delay, 0, 3600);
            darkThemeCheck.Checked = Cfg.DarkMode;
            autorunCheck.Checked = Cfg.Autorun;
            passwordCheck.Checked = Cfg.PasswordCheck;
            passwordBox.Text = Cfg.Password ?? "";
            checkMacCheck.Checked = Cfg.CheckMAC;
            pinBox.Text = Cfg.UnlockPin ?? "";
            serverPortInput.Value = Math.Clamp(Cfg.ServerPort, 1, 65535);
            telegramTokenBox.Text = Cfg.Telegram.BotToken ?? "";
            telegramAdminBox.Text = Cfg.Telegram.Admin.ToString();
            mqttEnabledCheck.Checked = Cfg.MQTT.Enabled;
            mqttServerBox.Text = Cfg.MQTT.Server ?? "";
            mqttPortInput.Value = Math.Clamp(Cfg.MQTT.Port, 1, 65535);
            mqttUserBox.Text = Cfg.MQTT.Username ?? "";
            mqttPasswordBox.Text = Cfg.MQTT.Password ?? "";
            mqttBaseTopicBox.Text = Cfg.MQTT.BaseTopic ?? "";
            mqttUseTlsCheck.Checked = Cfg.MQTT.UseTLS;
            homedEnabledCheck.Checked = Cfg.MQTT.HOMEd.Discovery;
            homedInstanceBox.Text = Cfg.MQTT.HOMEd.Instance ?? "";
            homedPrefixBox.Text = Cfg.MQTT.HOMEd.Prefix ?? "";

            LoadLanguages();
            if (languageBox.SelectedItem == null)
            {
                ComboBoxItem current = LoadedLanguages.FirstOrDefault(item => item.Value == Cfg.Language);
                if (current != null)
                    languageBox.SelectedItem = current;
                else if (languageBox.Items.Count > 0)
                    languageBox.SelectedIndex = 0;
            }

            Applications.Clear();
            foreach (AppLaunchConfig application in Cfg.Applications ?? new List<AppLaunchConfig>())
            {
                if (application == null)
                    continue;
                Applications.Add(CloneApplication(application));
            }
            PopulateApplicationsGrid();
            UpdateMqttControlState();
        }

        private void LoadLanguages()
        {
            string workPath = string.IsNullOrWhiteSpace(Cfg.WorkPath) ? AppContext.BaseDirectory : Cfg.WorkPath;
            string languageDirectory = Path.Combine(workPath, "Lang");
            if (!Directory.Exists(languageDirectory))
                return;

            foreach (string filePath in Directory.EnumerateFiles(languageDirectory, "*.json").OrderBy(path => path))
            {
                try
                {
                    JsonNode json = JsonNode.Parse(File.ReadAllText(filePath));
                    string text = (json["name"]?.ToString() ?? Path.GetFileNameWithoutExtension(filePath)) +
                        " - " + Path.GetFileName(filePath);
                    ComboBoxItem item = new(
                        text,
                        json["short"]?.ToString() ?? Path.GetFileNameWithoutExtension(filePath),
                        json["strings"]?["RestartApp"]?.ToString(),
                        json["strings"]?["RestartQuestion"]?.ToString());
                    LoadedLanguages.Add(item);
                    languageBox.Items.Add(item);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Could not load language file {filePath}: {ex.Message}");
                }
            }
        }

        private void ApplyTranslation()
        {
            Text = $"PCShutdown {Application.ProductVersion.Split("+")[0]} - {S.Settings}";
            generalTab.Text = S.GeneralTab;
            securityTab.Text = S.SecurityTab;
            telegramTab.Text = S.TelegramTab;
            mqttTab.Text = S.MqttTab;
            applicationsTab.Text = S.Applications;

            Labels["DelayLabel"].Text = S.DelayLabel;
            Labels["ServerPortLabel"].Text = S.ServerPortLabel;
            Labels["LanguageLabel"].Text = S.LanguageLabel;
            Labels["WorkingPath"].Text = S.WorkingPath;
            Labels["RestartApp"].Text = S.RestartApp;
            Labels["PasswordLabel"].Text = S.PasswordLabel;
            Labels["PinLabel"].Text = S.PinLabel;
            Labels["TelegramBotTokenLabel"].Text = S.TelegramBotTokenLabel;
            Labels["TelegramAdminLabel"].Text = S.TelegramAdminLabel;
            Labels["TelegramMenuHint"].Text = S.TelegramMenuHint;
            Labels["MQTTServer"].Text = S.MQTTServer;
            Labels["MQTTPort"].Text = S.MQTTPort;
            Labels["MQTTUsername"].Text = S.MQTTUsername;
            Labels["MQTTPassword"].Text = S.MQTTPassword;
            Labels["MQTTBaseTopic"].Text = S.MQTTBaseTopic;
            Labels["HOMEdInstance"].Text = S.HOMEdInstance;
            Labels["HOMEdPrefix"].Text = S.HOMEdPrefix;
            applicationsDescriptionLabel.Text = S.ApplicationsDescription;

            autorunCheck.Text = S.AutorunLabel;
            darkThemeCheck.Text = S.DarkTheme;
            checkMacCheck.Text = S.CheckMAC;
            showPasswordCheck.Text = S.ShowPassword;
            passwordCheck.Text = S.CheckPassword;
            showPinCheck.Text = S.ShowPin;
            mqttEnabledCheck.Text = S.MQTTEnabled;
            mqttUseTlsCheck.Text = S.MQTTUseTLS;
            showMqttPasswordCheck.Text = S.ShowPassword;
            homedEnabledCheck.Text = S.HOMEdDiscovery;

            editTelegramMenuButton.Text = S.EditTelegramMenu;
            browseWorkPathButton.Text = S.BrowseButton;
            openWorkPathButton.Text = S.OpenFolder;
            addAppButton.Text = S.AddApplication;
            removeAppButton.Text = S.RemoveApplication;
            testAppButton.Text = S.TestApplication;
            browseAppButton.Text = S.BrowseButton;
            saveButton.Text = S.SaveButton;
            closeButton.Text = S.Close;

            appsGrid.Columns[NameColumn].HeaderText = S.ApplicationName;
            appsGrid.Columns[PathColumn].HeaderText = S.ApplicationPath;
            appsGrid.Columns[ArgumentsColumn].HeaderText = S.ApplicationArguments;
            appsGrid.Columns[WorkingDirectoryColumn].HeaderText = S.ApplicationWorkingDirectory;
            appsGrid.Columns[RunAsAdminColumn].HeaderText = S.ApplicationRunAsAdmin;

            appFileDialog.Title = S.ApplicationPath;
            workPathDialog.Description = S.WorkingPath;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // DarkModeCS applies a large default height to grid headers. Keep the
            // application editor compact in both light and dark themes.
            appsGrid.ColumnHeadersHeight = 44;
            appsGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        }

        private void UpdateMqttControlState()
        {
            bool enabled = mqttEnabledCheck.Checked;
            mqttServerBox.Enabled = enabled;
            mqttPortInput.Enabled = enabled;
            mqttUserBox.Enabled = enabled;
            mqttPasswordBox.Enabled = enabled;
            showMqttPasswordCheck.Enabled = enabled;
            mqttBaseTopicBox.Enabled = enabled;
            mqttUseTlsCheck.Enabled = enabled;
            homedEnabledCheck.Enabled = enabled;
            homedInstanceBox.Enabled = enabled && homedEnabledCheck.Checked;
            homedPrefixBox.Enabled = enabled && homedEnabledCheck.Checked;
        }

        private static AppLaunchConfig CloneApplication(AppLaunchConfig application)
        {
            return new AppLaunchConfig
            {
                Id = application.Id,
                Name = application.Name ?? "",
                Path = application.Path ?? "",
                Arguments = application.Arguments ?? "",
                WorkingDirectory = application.WorkingDirectory ?? "",
                RunAsAdmin = application.RunAsAdmin
            };
        }

        private void PopulateApplicationsGrid()
        {
            appsGrid.Rows.Clear();
            foreach (AppLaunchConfig application in Applications)
            {
                appsGrid.Rows.Add(
                    application.Name,
                    application.Path,
                    application.Arguments,
                    application.WorkingDirectory,
                    application.RunAsAdmin,
                    application.Id);
            }
            if (appsGrid.Rows.Count > 0)
            {
                appsGrid.CurrentCell = appsGrid.Rows[0].Cells[NameColumn];
                appsGrid.Rows[0].Selected = true;
            }
        }

        private void AddApplicationRow()
        {
            int rowIndex = appsGrid.Rows.Add("", "", "", "", false, AppLaunchConfig.NewId());
            appsGrid.CurrentCell = appsGrid.Rows[rowIndex].Cells[NameColumn];
            appsGrid.BeginEdit(true);
        }

        private void RemoveApplicationRow()
        {
            DataGridViewRow row = appsGrid.CurrentRow;
            if (row == null)
            {
                MessageBox.Show(this, S.SelectApplication, S.Settings, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            appsGrid.EndEdit();
            string name = Convert.ToString(row.Cells[NameColumn].Value) ?? "";
            string displayName = string.IsNullOrWhiteSpace(name) ? Convert.ToString(row.Cells[IdColumn].Value) : name.Trim();
            DialogResult answer = MessageBox.Show(
                this,
                string.Format(S.ConfirmRemoveApplication, displayName),
                S.Settings,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (answer == DialogResult.Yes)
                appsGrid.Rows.Remove(row);
        }

        private void BrowseApplicationPath()
        {
            DataGridViewRow row = appsGrid.CurrentRow;
            if (row == null)
            {
                MessageBox.Show(this, S.SelectApplication, S.Settings, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string existingPath = Convert.ToString(row.Cells[PathColumn].Value) ?? "";
            if (!string.IsNullOrWhiteSpace(existingPath))
            {
                string directory = Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(existingPath));
                if (Directory.Exists(directory))
                    appFileDialog.InitialDirectory = directory;
            }
            if (appFileDialog.ShowDialog(this) == DialogResult.OK)
                row.Cells[PathColumn].Value = appFileDialog.FileName;
        }

        private void AppsGrid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == PathColumn)
                BrowseApplicationPath();
        }

        private void TestApplicationLaunch()
        {
            DataGridViewRow row = appsGrid.CurrentRow;
            if (row == null)
            {
                MessageBox.Show(this, S.SelectApplication, S.Settings, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            appsGrid.EndEdit();
            AppLaunchConfig application = ReadApplicationRow(row);
            string error = AppLauncher.ValidateForSave(application, new[] { application });
            if (error != null)
            {
                MessageBox.Show(this, error, S.ErrorOccurred, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                AppLauncher.Launch(application);
                ShutdownApp.ShowToast(S.AppLaunched + ": " + application.Name, S.Applications);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, S.ErrorOccurred, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static AppLaunchConfig ReadApplicationRow(DataGridViewRow row)
        {
            return new AppLaunchConfig
            {
                Id = (Convert.ToString(row.Cells[IdColumn].Value) ?? "").Trim(),
                Name = (Convert.ToString(row.Cells[NameColumn].Value) ?? "").Trim(),
                Path = (Convert.ToString(row.Cells[PathColumn].Value) ?? "").Trim(),
                Arguments = Convert.ToString(row.Cells[ArgumentsColumn].Value) ?? "",
                WorkingDirectory = (Convert.ToString(row.Cells[WorkingDirectoryColumn].Value) ?? "").Trim(),
                RunAsAdmin = row.Cells[RunAsAdminColumn].Value is bool enabled && enabled
            };
        }

        private void SyncApplicationsFromGrid()
        {
            appsGrid.EndEdit();
            Applications.Clear();
            foreach (DataGridViewRow row in appsGrid.Rows)
            {
                AppLaunchConfig application = ReadApplicationRow(row);
                if (string.IsNullOrWhiteSpace(application.Id))
                    application.Id = AppLaunchConfig.NewId();
                Applications.Add(application);
            }
        }

        private void BrowseWorkPath()
        {
            if (Directory.Exists(workPathBox.Text))
                workPathDialog.SelectedPath = workPathBox.Text;
            if (workPathDialog.ShowDialog(this) == DialogResult.OK)
                workPathBox.Text = workPathDialog.SelectedPath;
        }

        private void OpenWorkPath()
        {
            try
            {
                string directory = (workPathBox.Text ?? "").Trim();
                if (!Directory.Exists(directory))
                {
                    MessageBox.Show(this, S.InvalidWorkPath, S.ErrorOccurred, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, S.ErrorOccurred, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Save_Click(object sender, EventArgs e)
        {
            SaveSettings();
        }

        private void SaveSettings()
        {
            SyncApplicationsFromGrid();

            string workPath = (workPathBox.Text ?? "").Trim();
            if (!Path.IsPathFullyQualified(workPath) || !Directory.Exists(workPath))
            {
                ShowValidationError(S.InvalidWorkPath, generalTab, workPathBox);
                return;
            }

            string telegramAdminText = (telegramAdminBox.Text ?? "").Trim();
            if (telegramAdminText.Length == 0)
                telegramAdminText = "0";
            if (!int.TryParse(telegramAdminText, out int telegramAdmin))
            {
                ShowValidationError(S.InvalidTelegramAdmin, telegramTab, telegramAdminBox);
                return;
            }

            string pin = (pinBox.Text ?? "").Trim();
            if (!ScreenLockPinPolicy.IsValidPin(pin))
            {
                ShowValidationError(S.InvalidPin, securityTab, pinBox);
                return;
            }

            for (int i = 0; i < Applications.Count; i++)
            {
                AppLaunchConfig application = Applications[i];
                string validationError = AppLauncher.ValidateForSave(application, Applications);
                if (validationError != null)
                {
                    SelectApplicationRow(i);
                    MessageBox.Show(this, validationError, S.ErrorOccurred, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            foreach (string token in (Cfg.TelegramMenu ?? new List<List<string>>())
                .Where(row => row != null)
                .SelectMany(row => row)
                .Where(token => token != null && token.StartsWith("app:", StringComparison.OrdinalIgnoreCase)))
            {
                string id = token["app:".Length..].Trim();
                AppLaunchConfig application = Applications.FirstOrDefault(app =>
                    string.Equals(app.Id, id, StringComparison.OrdinalIgnoreCase));
                if (application == null)
                    continue;
                if (AppLauncher.IsTelegramReservedName(application.Name, out string reserved))
                {
                    SelectApplicationRow(Applications.IndexOf(application));
                    MessageBox.Show(
                        this,
                        string.Format(S.ApplicationNameReserved, reserved) + "\n" + S.TelegramMenuHint,
                        S.ErrorOccurred,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }

            ComboBoxItem selectedLanguage = languageBox.SelectedItem as ComboBoxItem;
            string newLanguage = selectedLanguage?.Value ?? Cfg.Language;
            int delay = Convert.ToInt32(delayInput.Value);
            int serverPort = Convert.ToInt32(serverPortInput.Value);
            int mqttPort = Convert.ToInt32(mqttPortInput.Value);
            string telegramToken = (telegramTokenBox.Text ?? "").Trim();
            string mqttServer = (mqttServerBox.Text ?? "").Trim();
            string mqttUsername = (mqttUserBox.Text ?? "").Trim();
            string mqttPassword = mqttPasswordBox.Text ?? "";
            string mqttBaseTopic = (mqttBaseTopicBox.Text ?? "").Trim();
            string homedInstance = (homedInstanceBox.Text ?? "").Trim();
            string homedPrefix = (homedPrefixBox.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(homedPrefix))
                homedPrefix = "homed";
            string password = passwordBox.Text ?? "";

            bool applicationsChanged = !ApplicationsMatch(Cfg.Applications, Applications);
            bool needRestart =
                Cfg.DarkMode != darkThemeCheck.Checked ||
                Cfg.Delay != delay ||
                Cfg.ServerPort != serverPort ||
                Cfg.WorkPath != workPath ||
                !string.Equals(Cfg.Language, newLanguage, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Cfg.Telegram.BotToken, telegramToken, StringComparison.Ordinal) ||
                Cfg.Telegram.Admin != telegramAdmin ||
                Cfg.MQTT.Enabled != mqttEnabledCheck.Checked ||
                !string.Equals(Cfg.MQTT.Server, mqttServer, StringComparison.Ordinal) ||
                Cfg.MQTT.Port != mqttPort ||
                !string.Equals(Cfg.MQTT.Username, mqttUsername, StringComparison.Ordinal) ||
                !string.Equals(Cfg.MQTT.Password, mqttPassword, StringComparison.Ordinal) ||
                !string.Equals(Cfg.MQTT.BaseTopic, mqttBaseTopic, StringComparison.Ordinal) ||
                Cfg.MQTT.UseTLS != mqttUseTlsCheck.Checked ||
                Cfg.MQTT.HOMEd.Discovery != homedEnabledCheck.Checked ||
                !string.Equals(Cfg.MQTT.HOMEd.Instance, homedInstance, StringComparison.Ordinal) ||
                !string.Equals(Cfg.MQTT.HOMEd.Prefix, homedPrefix, StringComparison.Ordinal) ||
                (applicationsChanged && mqttEnabledCheck.Checked && homedEnabledCheck.Checked);

            Cfg.Delay = delay;
            Cfg.Autorun = autorunCheck.Checked;
            Cfg.PasswordCheck = passwordCheck.Checked;
            Cfg.Password = password;
            Cfg.CheckMAC = checkMacCheck.Checked;
            Cfg.UnlockPin = pin;
            Cfg.ServerPort = serverPort;
            Cfg.DarkMode = darkThemeCheck.Checked;
            Cfg.WorkPath = workPath;
            Cfg.Language = newLanguage;
            Cfg.Telegram.BotToken = telegramToken;
            Cfg.Telegram.Admin = telegramAdmin;
            Cfg.MQTT.Enabled = mqttEnabledCheck.Checked;
            Cfg.MQTT.Server = mqttServer;
            Cfg.MQTT.Port = mqttPort;
            Cfg.MQTT.Username = mqttUsername;
            Cfg.MQTT.Password = mqttPassword;
            Cfg.MQTT.BaseTopic = mqttBaseTopic;
            Cfg.MQTT.UseTLS = mqttUseTlsCheck.Checked;
            Cfg.MQTT.HOMEd.Discovery = homedEnabledCheck.Checked;
            Cfg.MQTT.HOMEd.Instance = homedInstance;
            Cfg.MQTT.HOMEd.Prefix = homedPrefix;
            Cfg.Applications = Applications.Select(CloneApplication).ToList();
            PruneTelegramMenuApplications(Cfg.TelegramMenu, Applications);

            try
            {
                ApplyAutorun(workPath);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Autorun update failed: {ex.Message}");
            }

            Cfg.Save();
            string text = string.Format(
                "{0}: {1}\n{2}: {3}\n{4}: {5}\n{6}: {7}\n{8}: {9}",
                S.AutorunLabel, autorunCheck.Checked ? S.On : S.Off,
                S.CheckPassword, passwordCheck.Checked ? S.Yes : S.No,
                S.DelayLabel, delay,
                S.ServerPortLabel, serverPort,
                S.Applications, Applications.Count);
            ShutdownApp.ShowToast(text, S.SettingsSaved);

            if (needRestart)
            {
                string question = selectedLanguage?.Question ?? S.RestartApp;
                string title = selectedLanguage?.ShortQuestion ?? S.RestartQuestion;
                DialogResult answer = MessageBox.Show(this, question, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                needRestart = answer == DialogResult.Yes;
            }
            Hide();
            if (needRestart)
                Program.Restart();
        }

        private void SelectApplicationRow(int index)
        {
            tabs.SelectedTab = applicationsTab;
            if (index < 0 || index >= appsGrid.Rows.Count)
                return;
            appsGrid.CurrentCell = appsGrid.Rows[index].Cells[NameColumn];
            appsGrid.Rows[index].Selected = true;
            appsGrid.Focus();
        }

        private static bool ApplicationsMatch(IReadOnlyList<AppLaunchConfig> first, IReadOnlyList<AppLaunchConfig> second)
        {
            if ((first?.Count ?? 0) != (second?.Count ?? 0))
                return false;
            for (int i = 0; i < first.Count; i++)
            {
                AppLaunchConfig left = first[i];
                AppLaunchConfig right = second[i];
                if (left == null || right == null)
                {
                    if (!ReferenceEquals(left, right))
                        return false;
                    continue;
                }
                if (!string.Equals(left.Id, right.Id, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(left.Name, right.Name, StringComparison.Ordinal) ||
                    !string.Equals(left.Path, right.Path, StringComparison.Ordinal) ||
                    !string.Equals(left.Arguments, right.Arguments, StringComparison.Ordinal) ||
                    !string.Equals(left.WorkingDirectory, right.WorkingDirectory, StringComparison.Ordinal) ||
                    left.RunAsAdmin != right.RunAsAdmin)
                    return false;
            }
            return true;
        }

        private static void PruneTelegramMenuApplications(
            List<List<string>> menu,
            IReadOnlyList<AppLaunchConfig> applications)
        {
            if (menu == null)
                return;

            HashSet<string> ids = new(applications.Select(app => app.Id), StringComparer.OrdinalIgnoreCase);
            foreach (List<string> row in menu)
            {
                row.RemoveAll(token =>
                    token != null &&
                    token.StartsWith("app:", StringComparison.OrdinalIgnoreCase) &&
                    !ids.Contains(token["app:".Length..].Trim()));
            }
            menu.RemoveAll(row => row.Count == 0);
        }

        private void ShowValidationError(string message, TabPage tab, Control focus)
        {
            tabs.SelectedTab = tab;
            MessageBox.Show(this, message, S.ErrorOccurred, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            focus?.Focus();
        }

        private void ApplyAutorun(string workPath)
        {
#if !DEBUG
            using RegistryKey runKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            using RegistryKey pathsKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\PCShutdown.exe");
            if (autorunCheck.Checked)
            {
                string executablePath = Path.Combine(workPath, "PCShutdown.exe");
                runKey?.SetValue("PCShutdown", executablePath);
                pathsKey?.SetValue("", executablePath);
                pathsKey?.SetValue("Path", workPath);
            }
            else if (runKey?.GetValue("PCShutdown") != null)
            {
                runKey.DeleteValue("PCShutdown");
            }
#endif
        }
    }
}
