using Microsoft.Toolkit.Uwp.Notifications;

using PCShutdown.Forms;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using PCShutdown.Classes.TelegramBot;
using PCShutdown.Classes.MQTT;
using System.Collections.Generic;
using PCShutdown.Classes.DarkMode;

namespace PCShutdown.Classes
{

    internal class ShutdownApp
    {
        
        public static Config Cfg = Program.Cfg;
        static NotifyIcon tray = new();
        ContextMenuStrip menu = new();
        public static Translation Translation = new(Cfg.Language);
        public static FormsManager Forms = new();
        public static Form GlobalForm;
        public static MqttClient MqttClient = new();
        
        int delay = Cfg.Delay;
        public void Start()
        {

           

            Debug.WriteLine("Creating GlobalForm...");
            GlobalForm = new()
            {
                WindowState = FormWindowState.Minimized
            };
            Debug.WriteLine("Applying DarkMode to GlobalForm...");
            var d = new DarkModeCS(GlobalForm, true, false, Cfg.DarkMode);
            Debug.WriteLine("Applying DarkMode for menu");
            d.ThemeControl(menu); 
            
            Debug.WriteLine("Showing and hiding GlobalForm...");
            GlobalForm.Show();
            GlobalForm.Hide();
            Debug.WriteLine("Clearing toast history...");
            ToastNotificationManagerCompat.History.Clear();
            if (Cfg.Telegram.BotToken != "" & Cfg.Telegram.Admin != 0) 
            {
                Debug.WriteLine("Starting Telegram bot...");
                 ShutdownTelegramBot.Run();
            }
            
            if (Cfg.MQTT.Enabled)
            {
                Debug.WriteLine("Starting MQTT client...");
                MqttClient.MessageReceived += OnMqttMessageReceived;
                _ = Task.Run(async () => await MqttClient.StartAsync());
            }

            Debug.WriteLine("Adding Donate menu item...");
            try { menu.Items.Add("Donate", Resource.donation, OnDonate); } catch { menu.Items.Add("Donate", null, OnDonate); }

            Debug.WriteLine("Adding Network Interfaces menu...");
            ToolStripItem interfaces;
            try { interfaces = menu.Items.Add(Translation.Lang.Strings.NetworkInterfaces, Resource.ipaddress2); } catch { interfaces = menu.Items.Add(Translation.Lang.Strings.NetworkInterfaces); }

            Debug.WriteLine("Getting network interfaces...");
            var networkInterfaces = Server.GetNetworkInterfaces();
            Debug.WriteLine($"Found {networkInterfaces.Count} network interfaces");
            foreach (var item in networkInterfaces)
            {
                try 
                { 
                    ToolStripItem netif = (interfaces as ToolStripMenuItem).DropDownItems.Add(item.Name + "\n" + item.Description, Resource.networkcard);
                    try { (netif as ToolStripMenuItem).DropDownItems.Add(item.IPv4.ToString(), Resource.ipaddress, OpenIP_Link); } catch { (netif as ToolStripMenuItem).DropDownItems.Add(item.IPv4.ToString(), null, OpenIP_Link); }
                    try { (netif as ToolStripMenuItem).DropDownItems.Add(item.HardwareAddress.ToString(), Resource.processor, CopyHWID); } catch { (netif as ToolStripMenuItem).DropDownItems.Add(item.HardwareAddress.ToString(), null, CopyHWID); }
                    try { (netif as ToolStripMenuItem).DropDownItems.Add(item.Description, Resource.comment); } catch { (netif as ToolStripMenuItem).DropDownItems.Add(item.Description); }
                } 
                catch (Exception ex) 
                { 
                    Debug.WriteLine($"Failed to add network interface menu: {ex.Message}");
                    // Add without icons
                    ToolStripItem netif = (interfaces as ToolStripMenuItem).DropDownItems.Add(item.Name + "\n" + item.Description);
                    (netif as ToolStripMenuItem).DropDownItems.Add(item.IPv4.ToString(), null, OpenIP_Link);
                    (netif as ToolStripMenuItem).DropDownItems.Add(item.HardwareAddress.ToString(), null, CopyHWID);
                    (netif as ToolStripMenuItem).DropDownItems.Add(item.Description);
                }
            }

            
            Debug.WriteLine("Adding battery status...");
            PowerStatus pwr = SystemInformation.PowerStatus;
            if (pwr.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery && pwr.BatteryChargeStatus != BatteryChargeStatus.Unknown)
            {
                string strBatteryChargingStatus = (pwr.BatteryLifePercent * 100) + "% " + pwr.BatteryChargeStatus.ToString();
                try { menu.Items.Add(strBatteryChargingStatus, Resource.battery); } catch { menu.Items.Add(strBatteryChargingStatus); }
            }
            
            
            Debug.WriteLine("Adding separators and main actions...");
            menu.Items.Add(new ToolStripSeparator());

            try { menu.Items.Add(Translation.Lang.Strings.ShutdownPC, Resource.power, OnShutdown); } catch { menu.Items.Add(Translation.Lang.Strings.ShutdownPC, null, OnShutdown); }
            try { menu.Items.Add(Translation.Lang.Strings.RebootPC, Resource.reboot, OnReboot); } catch { menu.Items.Add(Translation.Lang.Strings.RebootPC, null, OnReboot); }
            try { menu.Items.Add(Translation.Lang.Strings.LockScreen, Resource.padlock, OnLock); } catch { menu.Items.Add(Translation.Lang.Strings.LockScreen, null, OnLock); }
            try { menu.Items.Add(Translation.Lang.Strings.Hibernation, Resource.hibernate, OnHibernate); } catch { menu.Items.Add(Translation.Lang.Strings.Hibernation, null, OnHibernate); }
            try { menu.Items.Add(Translation.Lang.Strings.Sleep, Resource.sleep, OnSleep); } catch { menu.Items.Add(Translation.Lang.Strings.Sleep, null, OnSleep); }

            Debug.WriteLine("Adding Tasks and Shortcuts menus...");
            menu.Items.Add(new ToolStripSeparator());
            try { ToolStripItem tasks = menu.Items.Add(Translation.Lang.Strings.Tasks, Resource.tasks, OnTasks); } catch { ToolStripItem tasks = menu.Items.Add(Translation.Lang.Strings.Tasks, null, OnTasks); }
            ToolStripItem links;
            try { links = menu.Items.Add(Translation.Lang.Strings.Shortcuts, Resource.shortcuts); } catch { links = menu.Items.Add(Translation.Lang.Strings.Shortcuts); }
            
            Debug.WriteLine("Adding shortcut submenu items...");
            try { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.Sleep, Resource.sleep, CreateShortcut); } catch { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.Sleep, null, CreateShortcut); }
            try { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.ShutdownPC, Resource.power, CreateShortcut); } catch { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.ShutdownPC, null, CreateShortcut); }
            try { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.Hibernation, Resource.hibernate, CreateShortcut); } catch { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.Hibernation, null, CreateShortcut); }
            try { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.LockScreen, Resource.padlock, CreateShortcut); } catch { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.LockScreen, null, CreateShortcut); }
            try { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.RebootPC, Resource.reboot, CreateShortcut); } catch { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.RebootPC, null, CreateShortcut); }
            try { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.CancelTasks, Resource.cancel, CreateShortcut); } catch { (links as ToolStripMenuItem).DropDownItems.Add(Translation.Lang.Strings.CancelTasks, null, CreateShortcut); }

            Debug.WriteLine("Adding final menu items...");
            try { menu.Items.Add(Translation.Lang.Strings.Settings, Resource.settings, OnSettings); } catch { menu.Items.Add(Translation.Lang.Strings.Settings, null, OnSettings); }
            try { menu.Items.Add(Translation.Lang.Strings.CancelTasks, Resource.save, OnCancel); } catch { menu.Items.Add(Translation.Lang.Strings.CancelTasks, null, OnCancel); }
            try { menu.Items.Add(Translation.Lang.Strings.ExitApp, Resource.close, OnExit); } catch { menu.Items.Add(Translation.Lang.Strings.ExitApp, null, OnExit); }

            


            Debug.WriteLine("Setting up tray icon...");
            try 
            { 
                tray.Icon = new Icon(Resource.icon, 40, 40); 
            } 
            catch (Exception ex) 
            { 
                Debug.WriteLine($"Failed to load main icon: {ex.Message}");
                // Fallback to default system icon
                tray.Icon = SystemIcons.Application;
            }
#if DEBUG
            try 
            { 
                tray.Icon = new Icon(Resource.icon_debug, 40, 40); 
            } 
            catch (Exception ex) 
            { 
                Debug.WriteLine($"Failed to load debug icon: {ex.Message}");
                // Keep main icon if debug icon fails
            }
#endif
            tray.Text = "PCShutdown";
            tray.DoubleClick += Tray_Click;

            Debug.WriteLine("Making tray visible and setting context menu...");
            tray.Visible = true;
            tray.ContextMenuStrip = menu;

            Debug.WriteLine("Starting server...");
            Server.Start();
            Debug.WriteLine("Tray menu setup completed successfully!");
        }

        /// <summary>
        /// Shows one in-app notification. The first argument is the message body and the
        /// second (optional) argument is its title.
        /// </summary>
        public static void ShowToast(string text, string title = "")
        {
            string message = text ?? string.Empty;
            string heading = title ?? string.Empty;

            // Commands without user-facing text (for example an empty notification or a
            // media command from HOMEd) must not create an empty toast.
            if (string.IsNullOrWhiteSpace(message) && string.IsNullOrWhiteSpace(heading))
                return;

            try
            {
                if (GlobalForm != null && !GlobalForm.IsDisposed && GlobalForm.IsHandleCreated)
                {
                    void ShowOnUiThread()
                    {
                        if (GlobalForm == null || GlobalForm.IsDisposed)
                            return;

                        try
                        {
                            Image icon = ResolveToastIcon(heading, message);
                            Debug.WriteLine($"ShowToast -> title:'{heading}' body:'{message}'");
                            ToastManager.ShowToast(heading, message, icon, Program.Cfg.DarkMode);
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Failed to show custom toast: {ex.Message}");
                        }
                    }

                    // Resolve the icon and create the form on the UI thread. MQTT callbacks
                    // and the task watchdog call ShowToast from worker threads.
                    if (GlobalForm.InvokeRequired)
                        GlobalForm.BeginInvoke((Action)ShowOnUiThread);
                    else
                        ShowOnUiThread();
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to dispatch custom toast: {ex.Message}");
            }

            // Fallback to an OS toast only when the application window cannot accept the
            // notification. The custom toast path never falls through to this branch, so
            // one notification can never be shown by both implementations.
            try
            {
                var toast = new ToastContentBuilder();
                toast.AddText("PCShutdown");
                if (!string.IsNullOrWhiteSpace(heading)) toast.AddText(heading);
                if (!string.IsNullOrWhiteSpace(message)) toast.AddText(message);
                toast.SetToastDuration(ToastDuration.Short);
                toast.Show();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to show OS toast: {ex.Message}");
            }
        }

        private static Image ResolveToastIcon(string attrib, string text)
        {
            try
            {
                // Prefer action by attribution line - use PNG resources
                if (!string.IsNullOrWhiteSpace(attrib))
                {
                    if (attrib == Translation.Lang.Strings.RebootPC) return Resource.reboot;
                    if (attrib == Translation.Lang.Strings.ShutdownPC) return Resource.power;
                    if (attrib == Translation.Lang.Strings.Sleep) return Resource.sleep;
                    if (attrib == Translation.Lang.Strings.Hibernation) return Resource.hibernate;
                    if (attrib == Translation.Lang.Strings.LockScreen || attrib == Translation.Lang.Strings.UnlockScreen) return Resource.padlock;
                    if (attrib == Translation.Lang.Strings.Notification) return Resource.shortcuts;
                    if (attrib == Translation.Lang.Strings.Tasks || attrib == Translation.Lang.Strings.TasksCanceled) return Resource.tasks;
                    if (attrib == Translation.Lang.Strings.Settings) return Resource.settings;
                }
                // Fallback heuristics from text
                var t = (text ?? string.Empty).ToLowerInvariant();
                if (t.Contains("reboot") || t.Contains("перезаг")) return Resource.reboot;
                if (t.Contains("shutdown") || t.Contains("выключ")) return Resource.power;
                if (t.Contains("sleep") || t.Contains("спящ")) return Resource.sleep;
                if (t.Contains("hibernate") || t.Contains("гибер")) return Resource.hibernate;
                if (t.Contains("lock") || t.Contains("блок")) return Resource.padlock;
                if (t.Contains("volume") || t.Contains("громк") || t.Contains("mute") || t.Contains("звук")) return Resource.settings;
            }
            catch (Exception ex) 
            { 
                Debug.WriteLine($"Error resolving toast icon: {ex.Message}"); 
            }
            // Default fallback to main app icon
            try { return Resource.icon?.ToBitmap(); } catch (Exception ex) { Debug.WriteLine($"Error getting default icon: {ex.Message}"); return null; }
        }

        private void CopyHWID(object sender, EventArgs e)
        {
            Clipboard.SetText(sender.ToString());
            ShowToast(string.Format("MAC {0}", sender), Translation.Lang.Strings.CopiedToClipboard);
        }

        public static void UpdateTasksListForm()
        {
            Forms.ShowForm(typeof(TasksForm));
        }

        private void OpenIP_Link(object sender, EventArgs e)
        {
            var net_if = Server.GetInterfaceByIP(sender.ToString());

            string url = "http://" + net_if.IPv4 + ":" + Server.localPort + "/?password=" + ShutdownApp.Cfg.Password + "&hwid=" + net_if.HardwareAddress;

            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        private void OnExit(object sender, EventArgs e)
        {
            Server.Stop();
            Application.Exit();
        }

        private void OnDonate (object sender, EventArgs e)
        {
            Forms.ShowForm(typeof(DonateForm));
        }


        private void CreateShortcut(object sender, EventArgs e)
        {
            Shortcut.Action action;
            var name = sender.ToString();
            if (name == Translation.Lang.Strings.RebootPC)
            {
                action = Shortcut.Action.Reboot;
            }
            else if (name == Translation.Lang.Strings.ShutdownPC)
            {
                action = Shortcut.Action.Shutdown;
            }
            else if (name == Translation.Lang.Strings.Sleep)
            {
                action = Shortcut.Action.Sleep;
            }
            else if (name == Translation.Lang.Strings.Hibernation)
            {
                action = Shortcut.Action.Hibernate;
            }
            else if (name == Translation.Lang.Strings.LockScreen)
            {
                action = Shortcut.Action.Lock;
            }
            else if (name == Translation.Lang.Strings.CancelTasks)
            {
                action = Shortcut.Action.Cancel;
            }
            else
                action = Shortcut.Action.None;
            Shortcut.Create(name, action);
        }
        private void OnTasks(object sender, EventArgs e)
        {
            Forms.ShowForm(typeof(TasksForm));
        }



        private void OnLock(object sender, EventArgs e)
        {
            Server.ExecCommand(ShutdownTask.TaskType.Lock);      
        }

        private void OnSettings(object sender, EventArgs e)
        {
            if (Control.ModifierKeys.Equals(Keys.Shift))
                Forms.ShowForm(typeof(ConfigForm), true );
            else
                Forms.ShowForm(typeof(ConfigForm));
        }

        private void OnShutdown(object sender, EventArgs e)
        {
            Server.ExecCommand(ShutdownTask.TaskType.ShutdownPC, delay);

        }
        private void OnReboot(object sender, EventArgs e)
        {

            Server.ExecCommand(ShutdownTask.TaskType.RebootPC, delay);

        }

        private void OnHibernate(object sender, EventArgs e)
        {
            Server.ExecCommand(ShutdownTask.TaskType.Hibernaiton);
        }

        private void OnSleep(object sender, EventArgs e)
        {
            Server.ExecCommand(ShutdownTask.TaskType.Sleep);
        }

        private void OnCancel(object sender, EventArgs e)
        {
            Server.ExecCommand(ShutdownTask.TaskType.Cancel, delay);
        }

        private void Tray_Click(object sender, EventArgs e)
        {
           Forms.ShowForm(typeof(ConfigForm));
        }

        private void OnMqttMessageReceived(object sender, string command)
        {
            try
            {
                Debug.WriteLine($"MQTT Command received: {command}");
                
                if (string.IsNullOrEmpty(command))
                    return;

                if (command.StartsWith("RunApp:", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        AppLauncher.Launch(command["RunApp:".Length..]);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"MQTT App Launch Error: {ex.Message}");
                    }
                    return;
                }

                // Parse volume commands
                if (command.StartsWith("VolumeSet:"))
                {
                    var volumeStr = command["VolumeSet:".Length..];
                    if (int.TryParse(volumeStr, out int volume))
                    {
                        AudioManager.SetMasterVolume(Math.Clamp(volume, 0, 100));
                        //ShowToast($"Volume set to {volume}%", "Volume");
                    }
                    return;
                }

                if (command.StartsWith("VolumeMute:"))
                {
                    var muteStr = command["VolumeMute:".Length..];
                    if (bool.TryParse(muteStr, out bool mute))
                    {
                        AudioManager.SetMasterVolumeMute(mute);
                        //ShowToast($"Mete", "Volume");
                    }
                    return;
                }
                if (command.StartsWith("Lock:"))
                {
                    var pinStr = command["Lock:".Length..].Trim();
                    Server.AddTask(
                        ShutdownTask.TaskType.Lock,
                        DateTime.Now,
                        ScreenLockPinPolicy.IsValidPin(pinStr) ? pinStr : Cfg.UnlockPin);
                    return;
                }
                // Parse other commands
                    var taskType = command switch
                {
                    "Shutdown" => ShutdownTask.TaskType.ShutdownPC,
                    "ShutdownPC" => ShutdownTask.TaskType.ShutdownPC,
                    "Reboot" => ShutdownTask.TaskType.RebootPC,
                    "RebootPC" => ShutdownTask.TaskType.RebootPC,
                    "Sleep" => ShutdownTask.TaskType.Sleep,
                    "Hibernate" or "Hibernaiton" => ShutdownTask.TaskType.Hibernaiton,
                    "Lock" => ShutdownTask.TaskType.Lock,
                    "Unlock" => ShutdownTask.TaskType.Unlock,
                    "Notification" => ShutdownTask.TaskType.Notification,
                    "VolumeMute" => ShutdownTask.TaskType.VolumeMute,
                    "VolumeUp" => ShutdownTask.TaskType.VolumeUp,
                    "VolumeDown" => ShutdownTask.TaskType.VolumeDown,
                    "MediaPause" => ShutdownTask.TaskType.MediaPause,
                    "MediaNext" => ShutdownTask.TaskType.MediaNext,
                    "MediaPrev" => ShutdownTask.TaskType.MediaPrev,
                    "ScreenOff" => ShutdownTask.TaskType.ScreenOff,
                    "ScreenOn" => ShutdownTask.TaskType.ScreenOn,
                    "Screenshot" => ShutdownTask.TaskType.Screenshot,
                    "Cancel" => ShutdownTask.TaskType.Cancel,
                    _ => ShutdownTask.TaskType.None
                };

                if (taskType != ShutdownTask.TaskType.None)
                {
                    // ExecCommand shows the single result notification. Showing an
                    // additional acknowledgement here produced two overlapping toasts
                    // for every HOMEd action (and an empty one for media actions).
                    Server.AddTask(taskType, DateTime.Now);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT Command Error: {ex.Message}");
            }
        }

        public static async Task StopMqttAsync()
        {
            if (MqttClient != null)
            {
                await MqttClient.StopAsync();
            }
        }
        
    }
}
