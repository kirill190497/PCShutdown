using Microsoft.VisualBasic.Devices;
using Newtonsoft.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCShutdown.Classes
{
    class Strings
    {
        // config form strings
        public string SaveButton { get; set; }
        public string GeneralTab { get; set; }
        public string SecurityTab { get; set; }
        public string TelegramTab { get; set; }
        public string MqttTab { get; set; }
        public string Applications { get; set; }
        public string ApplicationsDescription { get; set; }
        public string ApplicationName { get; set; }
        public string ApplicationPath { get; set; }
        public string ApplicationArguments { get; set; }
        public string ApplicationWorkingDirectory { get; set; }
        public string ApplicationRunAsAdmin { get; set; }
        public string AddApplication { get; set; }
        public string RemoveApplication { get; set; }
        public string TestApplication { get; set; }
        public string TelegramMenuHint { get; set; }
        public string AddMenuRow { get; set; }
        public string RemoveMenuRow { get; set; }
        public string MoveMenuRowUp { get; set; }
        public string MoveMenuRowDown { get; set; }
        public string ResetMenuDefault { get; set; }
        public string TelegramMenuPreview { get; set; }
        public string MenuColumn1 { get; set; }
        public string MenuColumn2 { get; set; }
        public string MenuColumn3 { get; set; }
        public string EmptyMenuItem { get; set; }
        public string AppMenuOption { get; set; }
        public string UnavailableMenuItem { get; set; }
        public string AddAppShortcut { get; set; }
        public string TelegramMenuRowsLimit { get; set; }
        public string SelectMenuItem { get; set; }
        public string TelegramMenuEmpty { get; set; }
        public string NoTelegramApplications { get; set; }
        public string HOMEdPrefix { get; set; }
        public string OpenFolder { get; set; }
        public string ServerPortLabel { get; set; }
        public string TelegramBotTokenLabel { get; set; }
        public string TelegramAdminLabel { get; set; }
        public string ApplicationNameRequired { get; set; }
        public string ApplicationNameTooLong { get; set; }
        public string ApplicationNameInvalid { get; set; }
        public string ApplicationNameDuplicate { get; set; }
        public string ApplicationNameReserved { get; set; }
        public string ApplicationPathRequired { get; set; }
        public string ApplicationPathInvalid { get; set; }
        public string ApplicationPathNotFound { get; set; }
        public string ApplicationWorkingDirectoryInvalid { get; set; }
        public string ApplicationWorkingDirectoryNotFound { get; set; }
        public string AppNotFound { get; set; }
        public string AppLaunchFailed { get; set; }
        public string AppLaunchCanceled { get; set; }
        public string AppLaunched { get; set; }
        public string NoApplications { get; set; }
        public string InvalidTelegramAdmin { get; set; }
        public string InvalidWorkPath { get; set; }
        public string SelectApplication { get; set; }
        public string ConfirmRemoveApplication { get; set; }
        public string DelayLabel { get; set; }
        public string PasswordLabel { get; set; }
        public string ShowPassword { get; set; }
        public string PinLabel { get; set; }
        public string ShowPin { get; set; }
        public string AutorunLabel { get; set; }
        public string CheckPassword { get; set; }
        public string CheckMAC { get; set; }
        public string LanguageLabel { get; set; }
        public string BrowseButton { get; set; }
        public string Settings { get; set; }

        // 
        public string AddingFirewallRules { get; set; }
        public string FirewallRulesAdded { get; set; }
        public string ErrorAddingFirewallRules { get; set; }
        public string ApplicationError { get; set; }

        public string RestartApp { get; set; }
        public string RestartQuestion { get; set; }
        public string NetworkInterfaces { get; set; }
        public string ShutdownPC { get; set; }
        public string RebootPC { get; set; }
        public string LockScreen { get; set; }
        public string UnlockScreen { get; set; }
        public string Hibernation { get; set; }
        public string Sleep { get; set; }
        public string Tasks { get; set; }
        public string Cancel { get; set; }
        public string CancelTasks { get; set; }
        public string ExitApp { get; set; }
        public string CopiedToClipboard { get; set; }
        public string Yes { get; set; }
        public string No { get; set; }
        public string On { get; set; }
        public string Off { get; set; }
        public string SettingsSaved { get; set; }
        public string WorkingPath { get; set; }
        public string Action { get; set; }
        public string Message { get; set; }
        public string ExecTime { get; set; }
        public string SendButton { get; set; }
        public string Notification { get; set; }
        public string ExceptionOccurred { get; set; }
        public string ErrorOccurred { get; set; }
        public string LaunchError { get; set; }
        public string Back { get; set; }
        public string CommandDone { get; set; }
        public string ActionNotSet { get; set; }
        public string Home { get; set; }
        public string WrongMac { get; set; }
        public string WrongPassword { get; set; }
        public string EnterPassword { get; set; }
        public string QueueCleared { get; set; }
        public string TasksCanceled { get; set; }
        public string WillRebooted { get; set; }
        public string WillShutdowned { get; set; }
        public string WrongCommand { get; set; }
        public string NoActiveInterface { get; set; }
        public string TaskType { get; set; }
        public string TaskTime { get; set; }
        public string TaskMessage { get; set; }
        public string TaskNotSelected { get; set; }
        public string TaskAdded { get; set; }
        public string AddTaskGroup { get; set; }
        public string DeleteTaskGroup { get; set; }
        public string AddInTimeButton { get; set; }
        public string AddByTimerButton { get; set; }
        public string RemoveAllButton { get; set; }
        public string RemoveSelectedButton { get; set; }
        public string NoteGroup { get; set; }
        public string NoteText { get; set; }
        public string UpdateListButton { get; set; }
        public string SelectedTasksRemoved { get; set; }
        public string TurnOffScreen { get; set; }
        public string TurnOnScreen { get; set; }
        public string Minutes { get; set; }
        public string Hours { get; set; }
        public string AfterLabel { get; set; }
        public string SmallIntervalError { get; set; }
        public string SetDifferentTime { get; set; }
        public string AdvancedSettings { get; set;}
        public string Shortcuts { get; set; }
        public string ScreenLocked { get ; set; }
        public string EnterPinLabel { get; set; }
        public string UnlockButton { get; set; }
        public string EditTelegramMenu { get; set; }
        public string DarkTheme { get; set; }
        public string Screenshot {  get; set; }
        public string VolumeMute { get; set; }
        public string VolumeUp { get; set; }
        public string VolumeDown { get; set; }
        public string Volume { get; set; }

        public string MediaPause { get; set; }
        public string MediaNext { get; set; }
        public string MediaPrev { get; set; }
        public string Lock { get; set; }
        public string Unlock { get; set; }
        public string NotImplemented { get; set; }
        public string ScreenOff { get; set; }
        public string ScreenOn { get; set; }
        public string YouSelected { get; set; }
        public string EnterLockPin { get; set; }
        public string EnterUnlockPin { get; set; }
        public string Delete {  get; set; }
        public string Media { get; set; }
        public string Muted { get; set; }
        public string Unmuted { get; set; }
        public string ToastPrev { get; set; }
        public string ToastNext { get; set; }
        public string ToastPlayPause { get; set; }
        // Web UI extra strings
        public string Previous { get; set; }
        public string Next { get; set; }
        public string PlayPause { get; set; }
        public string NothingPlaying { get; set; }
        public string CancelFailed { get; set; }
        public string MediaPauseFailed { get; set; }
        public string MediaNextFailed { get; set; }
        public string MediaPrevFailed { get; set; }
        public string MuteActionFailed { get; set; }
        public string ChangeVolumeFailed { get; set; }
        public string CommandSent { get; set; }
        public string CommandFailed { get; set; }
        public string AuthenticationSuccessful { get; set; }
        public string AuthenticationFailed { get; set; }
        public string PleaseEnterPassword { get; set; }
        public string MQTT { get; set; }
        public string MQTTEnabled { get; set; }
        public string MQTTServer { get; set; }
        public string MQTTPort { get; set; }
        public string MQTTUsername { get; set; }
        public string MQTTPassword { get; set; }
        public string MQTTBaseTopic { get; set; }
        public string MQTTUseTLS { get; set; }
        public string HOMEdDiscovery { get; set; }
        public string HOMEdInstance { get; set; }

        // Web dashboard
        public string LanguageCode { get; set; }
        public string ControlCenterSubtitle { get; set; }
        public string PowerManagement { get; set; }
        public string PowerDescription { get; set; }
        public string LockSection { get; set; }
        public string LockDescription { get; set; }
        public string LockPinLabel { get; set; }
        public string LockPinPlaceholder { get; set; }
        public string WebUnlockHint { get; set; }
        public string InvalidPin { get; set; }
        public string ScreenUnlocked { get; set; }
        public string WrongPin { get; set; }
        public string LockedTitle { get; set; }
        public string LockedSubtitle { get; set; }
        public string LockedWebHint { get; set; }
        public string PinAttemptsLeft { get; set; }
        public string PinLockedSeconds { get; set; }
        public string PinLockedReady { get; set; }
        public string DisplaySection { get; set; }
        public string DisplayDescription { get; set; }
        public string ScheduleTitle { get; set; }
        public string ScheduleHint { get; set; }
        public string RunNow { get; set; }
        public string In15Minutes { get; set; }
        public string In30Minutes { get; set; }
        public string In1Hour { get; set; }
        public string CustomTime { get; set; }
        public string RunNowHint { get; set; }
        public string WillRunAt { get; set; }
        public string ScheduleNote { get; set; }
        public string NotificationPlaceholder { get; set; }
        public string SendNotification { get; set; }
        public string NotificationEmpty { get; set; }
        public string ScreenshotLoading { get; set; }
        public string ScreenshotFailed { get; set; }
        public string Download { get; set; }
        public string Close { get; set; }
        public string Online { get; set; }
        public string Connecting { get; set; }
        public string Offline { get; set; }
        public string ActionFailed { get; set; }
        public string ServerUnavailable { get; set; }
        public string ConfirmAction { get; set; }
        public string ConfirmPowerMessage { get; set; }
        public string Confirm { get; set; }
        public string ToggleTheme { get; set; }
        public string AuthWelcome { get; set; }
        public string AuthDescription { get; set; }
        public string SignIn { get; set; }
        public string SigningIn { get; set; }
        public string HidePassword { get; set; }
        public string HidePin { get; set; }
        public string Playing { get; set; }
        public string Paused { get; set; }
        public string Stopped { get; set; }
        
    }
    class Lang
    {
        public string Name;
        public string Short;

        public Strings Strings;
        
    }
    

    internal class Translation
    {   
        public Lang Lang;
        public Translation(string lang) 
        {
            var path = Path.Combine(ShutdownApp.Cfg.WorkPath, @"Lang", lang + ".json");

            using (StreamReader file = File.OpenText(path))
            {
                JsonSerializer serializer = new JsonSerializer();
                Lang = (Lang)serializer.Deserialize(file, typeof(Lang));
            }
            GetNullValues(Lang.Strings);

        }



        private static void GetNullValues(object obj)
        {
            Type t = obj.GetType();
            //Console.WriteLine("Type is: {0}", t.Name);
            PropertyInfo[] props = t.GetProperties();
            //Console.WriteLine("Properties (N = {0}):", props.Length);
            List<string> err = new List<string>();
            foreach (var prop in props)
                //ShutdownApp.ShowToast(prop.Name);
                if (prop.GetValue(obj) == null) 
                {
                    prop.SetValue(obj, prop.Name);
                    // err.Add(prop.Name);
                }
                   

            //return err;
        }
    }


}
