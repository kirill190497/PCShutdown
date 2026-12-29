using PCShutdown.Classes;
using PCShutdown.Classes.TelegramBot;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PCShutdown.Forms
{
    public partial class TelegramMenuForm : Form
    {
        private readonly Strings S = ShutdownApp.Translation.Lang.Strings;
        private readonly Config Cfg = ShutdownApp.Cfg;
        private readonly List<MenuOption> MenuOptions = new();
        private readonly Dictionary<string, MenuOption> OptionsByToken = new(StringComparer.OrdinalIgnoreCase);

        private const int MaxRows = 10;
        private const int MaxColumns = 3;

        private Label hintLabel;
        private DataGridView menuGrid;
        private GroupBox previewGroup;
        private Label previewLabel;
        private Button addRowButton;
        private Button addAppButton;
        private Button removeRowButton;
        private Button moveUpButton;
        private Button moveDownButton;
        private Button resetButton;
        private Button saveButton;
        private Button cancelButton;
        private ContextMenuStrip appMenu;

        private sealed class MenuOption
        {
            public string TypeValue { get; set; }
            public string DisplayText { get; set; }
            public string ButtonLabel { get; set; }
            public bool IsAvailable { get; set; }

            public override string ToString() => DisplayText;
        }

        public TelegramMenuForm()
        {
            BuildUi();
            ApplyTranslation();
            LoadOptions();
            LoadMenu();
        }

        private Button AddButton(int x, int y, int width, int height, EventHandler click)
        {
            Button button = new()
            {
                Location = new Point(x, y),
                Size = new Size(width, height),
                UseVisualStyleBackColor = true
            };
            button.Click += click;
            Controls.Add(button);
            return button;
        }

        private void BuildUi()
        {
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(900, 620);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Name = "TelegramMenuForm";
            ShowInTaskbar = true;

            hintLabel = new Label
            {
                Location = new Point(16, 14),
                Size = new Size(868, 42),
                AutoSize = false
            };
            Controls.Add(hintLabel);

            addRowButton = AddButton(16, 64, 140, 32, (_, _) => AddRow(null));
            addAppButton = AddButton(164, 64, 190, 32, AddApplicationShortcut);
            removeRowButton = AddButton(362, 64, 140, 32, (_, _) => RemoveSelectedRow());
            moveUpButton = AddButton(510, 64, 80, 32, (_, _) => MoveSelectedRow(-1));
            moveDownButton = AddButton(598, 64, 80, 32, (_, _) => MoveSelectedRow(1));
            resetButton = AddButton(686, 64, 198, 32, (_, _) => ResetToDefault());

            menuGrid = new DataGridView
            {
                Location = new Point(16, 108),
                Size = new Size(868, 320),
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.FixedSingle,
                ColumnHeadersHeight = 40,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                EditMode = DataGridViewEditMode.EditOnEnter,
                MultiSelect = false,
                RowHeadersVisible = true,
                RowHeadersWidth = 40,
                RowTemplate = { Height = 36 },
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            for (int i = 1; i <= MaxColumns; i++)
            {
                menuGrid.Columns.Add(new DataGridViewComboBoxColumn
                {
                    Name = "button" + i,
                    FlatStyle = FlatStyle.Flat,
                    DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                    DisplayStyleForCurrentCellOnly = false,
                    ValueType = typeof(string),
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    FillWeight = 100,
                    SortMode = DataGridViewColumnSortMode.NotSortable
                });
            }
            menuGrid.CellValueChanged += (_, _) => UpdatePreview();
            menuGrid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (menuGrid.IsCurrentCellDirty)
                    menuGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            menuGrid.DataError += (_, e) => e.ThrowException = false;
            Controls.Add(menuGrid);

            previewGroup = new GroupBox
            {
                Location = new Point(16, 440),
                Size = new Size(868, 116)
            };
            Controls.Add(previewGroup);
            previewLabel = new Label
            {
                Location = new Point(14, 24),
                Size = new Size(840, 80),
                AutoSize = false,
                UseMnemonic = false
            };
            previewGroup.Controls.Add(previewLabel);

            saveButton = AddButton(708, 574, 84, 32, (_, _) => SaveMenu());
            cancelButton = AddButton(800, 574, 84, 32, (_, _) => Close());
            CancelButton = cancelButton;
        }

        private void ApplyTranslation()
        {
            Text = S.Settings + " - " + S.EditTelegramMenu;
            hintLabel.Text = S.TelegramMenuHint;
            addRowButton.Text = S.AddMenuRow;
            addAppButton.Text = S.AddAppShortcut;
            removeRowButton.Text = S.RemoveMenuRow;
            moveUpButton.Text = S.MoveMenuRowUp;
            moveDownButton.Text = S.MoveMenuRowDown;
            resetButton.Text = S.ResetMenuDefault;
            saveButton.Text = S.SaveButton;
            cancelButton.Text = S.Cancel;
            previewGroup.Text = S.TelegramMenuPreview;
            menuGrid.Columns[0].HeaderText = S.MenuColumn1;
            menuGrid.Columns[1].HeaderText = S.MenuColumn2;
            menuGrid.Columns[2].HeaderText = S.MenuColumn3;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // DarkModeCS applies a large default height to grid headers.
            menuGrid.ColumnHeadersHeight = 40;
            menuGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            appMenu?.Dispose();
            base.OnFormClosed(e);
        }

        private void AddOption(MenuOption option)
        {
            if (OptionsByToken.ContainsKey(option.TypeValue))
                return;
            OptionsByToken[option.TypeValue] = option;
            MenuOptions.Add(option);
        }

        private void LoadOptions()
        {
            MenuOptions.Clear();
            OptionsByToken.Clear();

            AddOption(new MenuOption
            {
                TypeValue = "",
                DisplayText = S.EmptyMenuItem,
                ButtonLabel = "",
                IsAvailable = true
            });

            foreach (string command in ShutdownTelegramBot.SupportedCommands)
            {
                string label = ShutdownTask.GetTranslatedTypeName(command);
                AddOption(new MenuOption
                {
                    TypeValue = command,
                    DisplayText = label,
                    ButtonLabel = label,
                    IsAvailable = true
                });
            }

            foreach (AppLaunchConfig application in GetAvailableApplications())
            {
                string token = "app:" + application.Id;
                AddOption(new MenuOption
                {
                    TypeValue = token,
                    DisplayText = string.Format(S.AppMenuOption, application.Name.Trim()),
                    ButtonLabel = application.Name.Trim(),
                    IsAvailable = true
                });
            }

            // Keep unknown legacy tokens visible so the user can replace or
            // remove them. They are not saved as available entries.
            IEnumerable<string> configuredTokens = (Cfg.TelegramMenu ?? new List<List<string>>())
                .Where(row => row != null)
                .SelectMany(row => row)
                .Where(token => !string.IsNullOrWhiteSpace(token));
            foreach (string token in configuredTokens)
            {
                if (!OptionsByToken.ContainsKey(token))
                {
                    AddOption(new MenuOption
                    {
                        TypeValue = token,
                        DisplayText = string.Format(S.UnavailableMenuItem, token),
                        ButtonLabel = token,
                        IsAvailable = false
                    });
                }
            }

            foreach (DataGridViewComboBoxColumn column in menuGrid.Columns.OfType<DataGridViewComboBoxColumn>())
            {
                column.DataSource = new BindingSource { DataSource = MenuOptions };
                column.DisplayMember = "DisplayText";
                column.ValueMember = "TypeValue";
            }
        }

        private static List<AppLaunchConfig> GetAvailableApplications()
        {
            return (ShutdownApp.Cfg.Applications ?? new List<AppLaunchConfig>())
                .Where(app => app != null &&
                    !string.IsNullOrWhiteSpace(app.Id) &&
                    !string.IsNullOrWhiteSpace(app.Name) &&
                    !AppLauncher.IsTelegramReservedName(app.Name, out _))
                .ToList();
        }

        private void LoadMenu()
        {
            menuGrid.Rows.Clear();
            foreach (List<string> row in Cfg.TelegramMenu ?? new List<List<string>>())
            {
                if (row == null)
                    continue;
                List<string> tokens = row
                    .Where(token => !string.IsNullOrWhiteSpace(token))
                    .ToList();
                for (int index = 0; index < tokens.Count; index += MaxColumns)
                {
                    string[] cells = { "", "", "" };
                    for (int column = 0; column < MaxColumns && index + column < tokens.Count; column++)
                        cells[column] = tokens[index + column];
                    menuGrid.Rows.Add(cells[0], cells[1], cells[2]);
                }
            }

            RenumberRows();
            if (menuGrid.Rows.Count > 0)
                menuGrid.CurrentCell = menuGrid.Rows[0].Cells[0];
            UpdatePreview();
        }

        private void RenumberRows()
        {
            for (int index = 0; index < menuGrid.Rows.Count; index++)
                menuGrid.Rows[index].HeaderCell.Value = (index + 1).ToString();
        }

        private void UpdatePreview()
        {
            if (previewLabel == null)
                return;

            List<string> lines = new();
            foreach (DataGridViewRow row in menuGrid.Rows)
            {
                List<string> labels = new();
                for (int column = 0; column < MaxColumns; column++)
                {
                    string token = Convert.ToString(row.Cells[column].Value) ?? "";
                    if (token.Length == 0 ||
                        !OptionsByToken.TryGetValue(token, out MenuOption option) ||
                        !option.IsAvailable ||
                        string.IsNullOrWhiteSpace(option.ButtonLabel))
                        continue;
                    labels.Add(option.ButtonLabel);
                }
                if (labels.Count > 0)
                    lines.Add(string.Join("  |  ", labels));
            }

            previewLabel.Text = lines.Count > 0
                ? string.Join(Environment.NewLine, lines)
                : S.TelegramMenuEmpty;
        }

        private void AddRow(string firstToken)
        {
            if (menuGrid.Rows.Count >= MaxRows)
            {
                MessageBox.Show(
                    this,
                    string.Format(S.TelegramMenuRowsLimit, MaxRows),
                    S.EditTelegramMenu,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            int rowIndex = menuGrid.Rows.Add("", "", "");
            bool hasToken = !string.IsNullOrWhiteSpace(firstToken);
            if (hasToken)
                menuGrid.Rows[rowIndex].Cells[0].Value = firstToken;

            RenumberRows();
            menuGrid.CurrentCell = menuGrid.Rows[rowIndex].Cells[hasToken ? 1 : 0];
            menuGrid.Rows[rowIndex].Selected = true;
            if (!hasToken)
                menuGrid.BeginEdit(true);
            UpdatePreview();
        }

        private void AddApplicationShortcut(object sender, EventArgs e)
        {
            List<AppLaunchConfig> applications = GetAvailableApplications();
            if (applications.Count == 0)
            {
                MessageBox.Show(
                    this,
                    S.NoTelegramApplications,
                    S.EditTelegramMenu,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            appMenu?.Dispose();
            appMenu = new ContextMenuStrip();
            foreach (AppLaunchConfig application in applications)
            {
                string token = "app:" + application.Id;
                string name = application.Name.Trim();
                ToolStripMenuItem item = new(name);
                item.Click += (_, _) => AddRow(token);
                appMenu.Items.Add(item);
            }
            appMenu.Show(addAppButton, new Point(0, addAppButton.Height));
        }

        private void RemoveSelectedRow()
        {
            DataGridViewRow row = menuGrid.CurrentRow;
            if (row == null)
            {
                MessageBox.Show(this, S.SelectMenuItem, S.EditTelegramMenu, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int removedIndex = row.Index;
            menuGrid.Rows.Remove(row);
            RenumberRows();
            if (menuGrid.Rows.Count > 0)
            {
                int index = Math.Min(removedIndex, menuGrid.Rows.Count - 1);
                menuGrid.CurrentCell = menuGrid.Rows[index].Cells[0];
                menuGrid.Rows[index].Selected = true;
            }
            UpdatePreview();
        }

        private void MoveSelectedRow(int offset)
        {
            DataGridViewRow row = menuGrid.CurrentRow;
            if (row == null)
            {
                MessageBox.Show(this, S.SelectMenuItem, S.EditTelegramMenu, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int source = row.Index;
            int target = source + offset;
            if (target < 0 || target >= menuGrid.Rows.Count)
                return;

            DataGridViewRow other = menuGrid.Rows[target];
            for (int column = 0; column < MaxColumns; column++)
            {
                object value = row.Cells[column].Value;
                row.Cells[column].Value = other.Cells[column].Value;
                other.Cells[column].Value = value;
            }
            RenumberRows();
            menuGrid.CurrentCell = other.Cells[0];
            other.Selected = true;
            UpdatePreview();
        }

        private void ResetToDefault()
        {
            menuGrid.Rows.Clear();
            foreach (List<string> row in Config.CreateDefaultTelegramMenu())
            {
                string[] cells = { "", "", "" };
                for (int column = 0; column < MaxColumns && column < row.Count; column++)
                    cells[column] = row[column];
                menuGrid.Rows.Add(cells[0], cells[1], cells[2]);
            }
            RenumberRows();
            if (menuGrid.Rows.Count > 0)
                menuGrid.CurrentCell = menuGrid.Rows[0].Cells[0];
            UpdatePreview();
        }

        private void SaveMenu()
        {
            menuGrid.EndEdit();
            List<List<string>> rows = new();

            foreach (DataGridViewRow gridRow in menuGrid.Rows)
            {
                List<string> row = new();
                for (int column = 0; column < MaxColumns; column++)
                {
                    string token = Convert.ToString(gridRow.Cells[column].Value) ?? "";
                    if (token.Length == 0 ||
                        !OptionsByToken.TryGetValue(token, out MenuOption option) ||
                        !option.IsAvailable)
                        continue;
                    row.Add(token);
                }
                if (row.Count > 0)
                    rows.Add(row);
            }

            Cfg.TelegramMenu = rows;
            Cfg.Save();
            Close();
        }
    }
}
