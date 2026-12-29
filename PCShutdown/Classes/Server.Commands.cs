using Newtonsoft.Json;
using System;
using System.Globalization;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace PCShutdown.Classes
{
    public partial class Server
    {
        private sealed class CommandPlan
        {
            public Args Args { get; init; } = new();
            public ShutdownTask.TaskType TaskType { get; init; } = ShutdownTask.TaskType.None;
            public string ResponseMode { get; init; } = "html";
            public bool Screenshot { get; init; }
        }

        private static Strings Localized => ShutdownApp.Translation.Lang.Strings;

        private static CommandPlan CreateCommandPlan(
            string action,
            string value,
            string message,
            string password,
            string responseMode)
        {
            switch ((action ?? "").ToLowerInvariant())
            {
                case "monitor":
                    return new CommandPlan
                    {
                        Args = new Args
                        {
                            Success = true,
                            Alert_Type = "success",
                            TemplateName = "alert",
                            Value = ServerHelpers.GetMonitorState()
                        },
                        ResponseMode = responseMode
                    };

                case "handshake":
                    return new CommandPlan
                    {
                        Args = new Args
                        {
                            Text = Localized.CommandDone,
                            Success = true,
                            Value = true,
                            Alert_Type = "success",
                            TemplateName = "alert"
                        },
                        ResponseMode = "json"
                    };

                case "volume_set":
                case "alexstar_volume":
                    return CreateVolumePlan(value, responseMode);

                case "mute_set":
                case "alexstar_mute":
                    return CreateMutePlan(value, responseMode);

                case "launch_app":
                    return CreateLaunchPlan(value ?? message, password, responseMode);

                case "lock":
                    if (!ScreenLockPinPolicy.IsValidPin(message))
                        return FailurePlan(Localized.InvalidPin, HttpStatusCode.BadRequest, responseMode);
                    return TaskPlan(
                        ShutdownTask.TaskType.Lock,
                        Localized.LockScreen,
                        RedirectButton(Localized.Back, HomeUrl(password)),
                        password,
                        responseMode);

                case "unlock":
                    return TaskPlan(
                        ShutdownTask.TaskType.Unlock,
                        Localized.UnlockScreen,
                        RedirectButton(Localized.Back, HomeUrl(password)),
                        password,
                        responseMode);

                case "reboot":
                    return TaskPlan(
                        ShutdownTask.TaskType.RebootPC,
                        Localized.RebootPC,
                        RedirectButton(Localized.CancelTasks, ActionUrl("cancel", password)),
                        password,
                        responseMode);

                case "shutdown":
                    return TaskPlan(
                        ShutdownTask.TaskType.ShutdownPC,
                        Localized.ShutdownPC,
                        RedirectButton(Localized.CancelTasks, ActionUrl("cancel", password)),
                        password,
                        responseMode);

                case "sleep":
                    return TaskPlan(
                        ShutdownTask.TaskType.Sleep,
                        Localized.Sleep,
                        null,
                        password,
                        responseMode);

                case "hibernate":
                    return TaskPlan(
                        ShutdownTask.TaskType.Hibernaiton,
                        Localized.Hibernation,
                        null,
                        password,
                        responseMode);

                case "cancel":
                    return TaskPlan(
                        ShutdownTask.TaskType.Cancel,
                        Localized.CancelTasks,
                        null,
                        password,
                        responseMode,
                        "redirect");

                case "notification":
                    return TaskPlan(
                        ShutdownTask.TaskType.Notification,
                        Localized.Notification,
                        null,
                        password,
                        responseMode,
                        "redirect");

                case "screenoff":
                    return TaskPlan(
                        ShutdownTask.TaskType.ScreenOff,
                        Localized.CommandDone,
                        null,
                        password,
                        responseMode);

                case "screenon":
                    return TaskPlan(
                        ShutdownTask.TaskType.ScreenOn,
                        Localized.CommandDone,
                        null,
                        password,
                        responseMode);

                case "screenshot":
                    return new CommandPlan
                    {
                        Args = new Args
                        {
                            Text = Localized.CommandDone,
                            Alert_Type = "success",
                            Success = true,
                            TemplateName = "alert"
                        },
                        ResponseMode = "image_png",
                        Screenshot = true
                    };

                case "media_pause":
                    return CreateMediaTaskPlan(ShutdownTask.TaskType.MediaPause, password, responseMode);
                case "media_next":
                    return CreateMediaTaskPlan(ShutdownTask.TaskType.MediaNext, password, responseMode);
                case "media_prev":
                    return CreateMediaTaskPlan(ShutdownTask.TaskType.MediaPrev, password, responseMode);
                case "media_volume_mute":
                    return CreateMediaTaskPlan(ShutdownTask.TaskType.VolumeMute, password, responseMode);
                case "media_volume_up":
                    return CreateMediaTaskPlan(ShutdownTask.TaskType.VolumeUp, password, responseMode);
                case "media_volume_down":
                    return CreateMediaTaskPlan(ShutdownTask.TaskType.VolumeDown, password, responseMode);

                default:
                    return FailurePlan(
                        Localized.ActionNotSet,
                        HttpStatusCode.NotFound,
                        responseMode,
                        password,
                        homeButton: true);
            }
        }

        private static CommandPlan CreateMediaTaskPlan(
            ShutdownTask.TaskType taskType,
            string password,
            string responseMode)
        {
            StringBuilder title = new(256);
            _ = ServerHelpers.GetWindowText(ServerHelpers.GetForegroundWindow(), title, title.Capacity);
            return TaskPlan(taskType, title.ToString(), null, password, responseMode, "redirect");
        }

        private static CommandPlan CreateVolumePlan(string value, string responseMode)
        {
            if (!string.IsNullOrWhiteSpace(value) && !string.Equals(value, "{value}", StringComparison.Ordinal))
            {
                if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float volume) ||
                    float.IsNaN(volume) || float.IsInfinity(volume))
                {
                    return FailurePlan(
                        Localized.ChangeVolumeFailed,
                        HttpStatusCode.BadRequest,
                        responseMode,
                        homeButton: true);
                }
                AudioManager.SetMasterVolume(Math.Clamp(volume, 0f, 100f));
            }

            int current = Convert.ToInt32(Math.Clamp(AudioManager.GetMasterVolume(), 0d, 100d));
            return new CommandPlan
            {
                Args = new Args
                {
                    Success = true,
                    Alert_Type = "success",
                    TemplateName = "alert",
                    Value = current,
                    Text = Localized.Volume + ": " + current + "%"
                },
                ResponseMode = responseMode
            };
        }

        private static CommandPlan CreateMutePlan(string value, string responseMode)
        {
            if (!string.IsNullOrWhiteSpace(value) && !string.Equals(value, "{value}", StringComparison.Ordinal))
            {
                bool? requested = null;
                if (bool.TryParse(value, out bool parsed))
                    requested = parsed;
                else if (value == "1")
                    requested = true;
                else if (value == "0")
                    requested = false;

                if (!requested.HasValue)
                {
                    return FailurePlan(
                        Localized.MuteActionFailed,
                        HttpStatusCode.BadRequest,
                        responseMode,
                        homeButton: true);
                }
                AudioManager.SetMasterVolumeMute(requested.Value);
            }

            bool muted = AudioManager.GetMasterVolumeMute();
            return new CommandPlan
            {
                Args = new Args
                {
                    Success = true,
                    Alert_Type = "success",
                    TemplateName = "alert",
                    Value = muted,
                    Text = muted ? Localized.Muted : Localized.Unmuted
                },
                ResponseMode = responseMode
            };
        }

        private static CommandPlan CreateLaunchPlan(string identifier, string password, string responseMode)
        {
            if (!AppLauncher.TryFind(identifier, out AppLaunchConfig application))
            {
                return FailurePlan(
                    Localized.AppNotFound,
                    HttpStatusCode.NotFound,
                    responseMode,
                    password,
                    homeButton: true);
            }

            try
            {
                AppLauncher.Launch(application);
                return new CommandPlan
                {
                    Args = new Args
                    {
                        Text = Localized.AppLaunched + ": " + application.Name,
                        Success = true,
                        Alert_Type = "success",
                        TemplateName = "alert"
                    },
                    ResponseMode = responseMode
                };
            }
            catch (InvalidOperationException ex)
            {
                return FailurePlan(
                    ex.Message,
                    HttpStatusCode.InternalServerError,
                    responseMode,
                    password,
                    homeButton: true);
            }
        }

        private static CommandPlan TaskPlan(
            ShutdownTask.TaskType taskType,
            string text,
            string button,
            string password,
            string responseMode,
            string templateName = "alert")
        {
            return new CommandPlan
            {
                TaskType = taskType,
                Args = new Args
                {
                    Text = text,
                    Success = true,
                    Alert_Type = "success",
                    Button = button,
                    TemplateName = templateName,
                    Password = Uri.EscapeDataString(password ?? "")
                },
                ResponseMode = responseMode
            };
        }

        private static CommandPlan FailurePlan(
            string text,
            HttpStatusCode code,
            string responseMode,
            string password = null,
            bool homeButton = false)
        {
            Args args = new()
            {
                Text = text,
                Success = false,
                Alert_Type = "danger",
                TemplateName = "alert",
                HttpCode = code
            };
            if (homeButton)
                args.Button = RedirectButton(Localized.Home, HomeUrl(password));
            return new CommandPlan { Args = args, ResponseMode = responseMode };
        }

        private static string HomeUrl(string password)
        {
            return "/?password=" + Uri.EscapeDataString(password ?? "");
        }

        private static string ActionUrl(string action, string password)
        {
            return "/?action=" + Uri.EscapeDataString(action) + "&password=" + Uri.EscapeDataString(password ?? "");
        }

        private static string RedirectButton(string label, string url)
        {
            string script = "window.location.replace(" + JsonConvert.SerializeObject(url) + ")";
            return "<button type='button' class='btn btn-primary' onclick='" +
                script.Replace("'", "&#39;") + "'>" + WebUtility.HtmlEncode(label) + "</button>";
        }
    }
}
