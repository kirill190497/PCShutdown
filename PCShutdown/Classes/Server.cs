using AudioSwitcher.AudioApi;
using AudioSwitcher.AudioApi.CoreAudio;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mime;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.AccessControl;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Media.Control;
using Windows.Networking.BackgroundTransfer;
using Windows.Storage.Streams;
using static PCShutdown.Classes.Server.Multimedia;

namespace PCShutdown.Classes
{
    public partial class Server
    {
        public class Multimedia
        {
            public int Volume { get; set; }
            public bool MuteState { get; set; }
            
            public string PlaybackState { get; set; }

            public class Playback
            {
                public string Artist { get; set; }
                public string Title { get; set; }
                public string Cover { get; set; }
                public string State { get; set; }
            }

            public Playback PlaybackInfo { get; set; }
        }

        private class Args
        {
            public string Text { get; set; }
            public bool Success { get; set; }
            public string Password { get; set; }
            //public string Mode { get; set; }
            public string Alert_Type { get; set; }
            public string Button { get; set; }
            public string Script { get; set; }
            public string TemplateName { get; set; }
            public string Volume_Level {  get; set; }
            public object Value { get; set; }
            public HttpStatusCode HttpCode { get; set; } = HttpStatusCode.OK;

        }

        public static int localPort = ShutdownApp.Cfg.ServerPort;
        private static bool Running = false;

        public static List<ShutdownTask> TaskList = new();
        private static readonly object TaskListLock = new();
        private static readonly SemaphoreSlim TaskSignal = new(0);
        private const int MqttMediaPollIntervalMs = 2000;

        private static CancellationTokenSource _cts;
        private static Task _listenTask;
        private static Task _watchdogTask;
        private static HttpListener _listener;

        private static Task _watchdogMqtt;


        private static string _baseTemplateCache;
        private static readonly ConcurrentDictionary<string, string> _templateCache = new();
        private static readonly object _templateLock = new();

        public static void Start()
        {
            try
            {
                Debug.WriteLine("Server.Start() - Setting Running = true");
                Running = true;
                Debug.WriteLine("Server.Start() - Creating CancellationTokenSource");
                _cts = new CancellationTokenSource();
                Debug.WriteLine("Server.Start() - Creating HttpListener");
                _listener = new HttpListener();
                Debug.WriteLine($"Server.Start() - Adding prefix: http://+:{localPort}/");
                _listener.Prefixes.Add("http://+:" + localPort + "/");

                Debug.WriteLine("Server.Start() - Starting ListenAsync task");
                _listenTask = ListenAsync(_cts.Token);
                Debug.WriteLine("Server.Start() - Starting TaskWatchdogAsync task");
                _watchdogTask = TaskWatchdogAsync(_cts.Token);

                if (ShutdownApp.Cfg.MQTT.Enabled)
                {
                    Debug.WriteLine("Server.Start() -  Starting MqttWatchdogAsync task");

                    _watchdogMqtt = MqttWatchdogAsync(_cts.Token);
                }

                Debug.WriteLine("Server.Start() - Completed successfully");

            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Server.Start() - Exception: {ex.Message}");
                ShutdownApp.ShowToast(ShutdownApp.Translation.Lang.Strings.ExceptionOccurred + ": " + ex.ToString() + "\n  " + ex.Message);
            }
        }

        public static void Stop()
        {
            Running = false;
            try
            {
                _cts?.Cancel();
                if (_listener != null)
                {
                    if (_listener.IsListening)
                    {
                        _listener.Stop();
                    }
                    _listener.Close();
                }
            }
            catch { }

        }


        private static void SignalTasksChanged()
        {
            TaskSignal.Release();
        }

        public static void AddTask(ShutdownTask.TaskType type, DateTime date, string comment = "")
        {
            lock (TaskListLock)
            {
                int id = 0;
                if (TaskList.Count > 0)
                {
                    id = TaskList[^1].ID + 1;
                }
                TaskList.Add(new ShutdownTask(id, type, date, comment));
            }
            SignalTasksChanged();
        }

        public static void RemoveTaskByID(int id)
        {
            bool removed;
            lock (TaskListLock)
            {
                removed = TaskList.Remove(TaskList.Find(x => x.ID == id));
            }
            if (removed)
                SignalTasksChanged();
        }

        public static void RemoveAllTasks()
        {
            bool hadTasks;
            lock (TaskListLock)
            {
                hadTasks = TaskList.Count > 0;
                TaskList.Clear();
            }
            if (hadTasks)
                SignalTasksChanged();
        }

        public static List<ShutdownTask> GetTasksList()
        {
            lock (TaskListLock)
            {
                return TaskList.ToList();
            }
        }

        public static void UpdateTaskTime(int id, DateTime newDate)
        {
            bool updated = false;
            lock (TaskListLock)
            {
                var t = TaskList.Find(x => x.ID == id);
                if (t != null)
                {
                    t.Date = newDate;
                    updated = true;
                }
            }
            if (updated)
                SignalTasksChanged();
        }

        private static async Task MqttWatchdogAsync(CancellationToken cancellationToken)
        {
            Debug.WriteLine("MqttWatchdogAsync - Starting watchdog loop");
            string cachedCoverKey = null;
            string cachedCover = string.Empty;

            while (Running && !cancellationToken.IsCancellationRequested)
            {
                try
                {
                    // Do not query Windows media APIs while MQTT is offline. On a
                    // reconnect the watchdog publishes the current state immediately.
                    if (ShutdownApp.MqttClient.IsConnected)
                    {
                        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                        var session = manager.GetCurrentSession();
                        string artist = null;
                        string title = null;
                        string cover = null;
                        string playback = null;

                        if (session != null)
                        {
                            var mediaProperties = await session.TryGetMediaPropertiesAsync();
                            playback = session.GetPlaybackInfo().PlaybackStatus.ToString();
                            artist = mediaProperties.Artist;
                            title = mediaProperties.Title;

                            // Opening and base64-encoding album art is much more expensive
                            // than reading text metadata. Reuse it until the track changes.
                            string coverKey = $"{session.SourceAppUserModelId}\u001f{title}\u001f{artist}";
                            if (!string.Equals(coverKey, cachedCoverKey, StringComparison.Ordinal))
                            {
                                cachedCover = await ConvertThumbnailToBase64(mediaProperties.Thumbnail);
                                cachedCoverKey = coverKey;
                            }
                            cover = cachedCover;
                        }
                        else
                        {
                            cachedCoverKey = null;
                            cachedCover = string.Empty;
                        }

                        int volume = Convert.ToInt32(Math.Clamp(AudioManager.GetMasterVolume(), 0, 100));
                        Multimedia media = new()
                        {
                            Volume = volume,
                            MuteState = AudioManager.GetMasterVolumeMute(),
                            PlaybackState = playback,
                            PlaybackInfo = new Multimedia.Playback
                            {
                                Artist = artist,
                                Title = title,
                                State = playback,
                                Cover = cover
                            }
                        };
                        await ShutdownApp.MqttClient.PublishMediaInfo(media);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // A media session can disappear at any time. A failed poll must never
                    // terminate the whole MQTT publisher.
                    Debug.WriteLine($"MqttWatchdogAsync - Poll error: {ex.Message}");
                }

                try
                {
                    await Task.Delay(MqttMediaPollIntervalMs, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Debug.WriteLine("MqttWatchdogAsync - Cancellation requested");
                    break;
                }
            }
            Debug.WriteLine("MqttWatchdogAsync - Exiting watchdog loop");
        }

        private static async Task TaskWatchdogAsync(CancellationToken cancellationToken)
        {
            Debug.WriteLine("TaskWatchdogAsync - Starting watchdog loop");
            while (Running && !cancellationToken.IsCancellationRequested)
            {
                //Debug.WriteLine("TaskWatchdogAsync - Checking for due tasks");
                List<ShutdownTask> due = new List<ShutdownTask>();
                DateTime? nextDue = null;
                lock (TaskListLock)
                {
                    var now = DateTime.Now;
                    foreach (var t in TaskList)
                    {
                        if (t.Date <= now) due.Add(t);
                        else if (!nextDue.HasValue || t.Date < nextDue.Value) nextDue = t.Date;
                    }
                }

                if (due.Count > 0)
                {
                    Debug.WriteLine($"TaskWatchdogAsync - Found {due.Count} due tasks");
                    foreach (var t in due)
                    {
                        try
                        {
                            Debug.WriteLine($"TaskWatchdogAsync - Executing task {t.Type}");
                            ExecCommand(t.Type, 30, t.Comment);
                        }
                        catch (Exception ex) 
                        { 
                            Debug.WriteLine($"TaskWatchdogAsync - Error executing task: {ex.Message}");
                        }
                        finally
                        {
                            RemoveTaskByID(t.ID);
                        }
                    }
                    // loop again immediately after executing
                    continue;
                }

                TimeSpan wait = Timeout.InfiniteTimeSpan;
                if (nextDue.HasValue)
                {
                    var span = nextDue.Value - DateTime.Now;
                    if (span <= TimeSpan.Zero)
                        continue;

                    // Re-evaluate at least once a day so wall-clock/sleep adjustments
                    // cannot postpone a task indefinitely.
                    wait = span > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : span;
                }

                try
                {
                    // Wake immediately when the task list changes. With no tasks this
                    // waits indefinitely instead of polling once per second/minute.
                    await TaskSignal.WaitAsync(wait, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Debug.WriteLine("TaskWatchdogAsync - Cancellation requested");
                    break;
                }
            }
            Debug.WriteLine("TaskWatchdogAsync - Exiting watchdog loop");
        }

     
        private static async Task<string> ConvertThumbnailToBase64(IRandomAccessStreamReference thumbnail)
        {
            if (thumbnail == null)
            {
                return Convert.ToBase64String(Array.Empty<byte>());
            }

            try
            {
                using (IRandomAccessStreamWithContentType stream = await thumbnail.OpenReadAsync())
                using (var ms = new MemoryStream())
                {
                    await stream.AsStreamForRead().CopyToAsync(ms).ConfigureAwait(false);
                    return Convert.ToBase64String(ms.ToArray());
                }
            }
            catch
            {
                return Convert.ToBase64String(Array.Empty<byte>());
            }
        }


        private static async Task ListenAsync(CancellationToken cancellationToken)
        {
            try
            {
                Debug.WriteLine("ListenAsync - Starting HttpListener");
                _listener.Start();
                Debug.WriteLine("ListenAsync - HttpListener started successfully");
            }
            catch (HttpListenerException e)
            {
                Debug.WriteLine($"ListenAsync - HttpListenerException: {e.Message}");
                ShutdownApp.ShowToast(ShutdownApp.Translation.Lang.Strings.LaunchError + " \n" + e.Message, ShutdownApp.Translation.Lang.Strings.ErrorOccurred);
                Running = false;
                Application.Exit();
                return;
            }

            Debug.WriteLine("ListenAsync - Entering main listening loop");
            while (Running && !cancellationToken.IsCancellationRequested)
            {
                HttpListenerContext context = default;
                try
                {
                    Debug.WriteLine("ListenAsync - Waiting for context...");
                    context = await _listener.GetContextAsync();
                    Debug.WriteLine("ListenAsync - Context received");
                }
                catch (ObjectDisposedException)
                {
                    Debug.WriteLine("ListenAsync - ObjectDisposedException, breaking");
                    break;
                }
                catch (HttpListenerException)
                {
                    Debug.WriteLine("ListenAsync - HttpListenerException, continuing");
                    if (!Running) break;
                    continue;
                }
                HttpListenerRequest request = context.Request;
                HttpListenerResponse response = context.Response;
                string password;
                string action;
                string answer;
                string message;
                long time;
                string responseMode;
                string hardwareAddress;
                int delay = ShutdownApp.Cfg.Delay;



                if (request.HttpMethod == "GET")
                {
                    password = request.QueryString.Get("password");
                    action = request.QueryString.Get("action");
                    message = request.QueryString.Get("message");
                    responseMode = request.QueryString.Get("response");
                    hardwareAddress = request.QueryString.Get("hwid");
                    time = request.QueryString.Get("time") == null ? 0 : long.Parse(request.QueryString.Get("time"));
                    string password_arg = password != null ? "?password=" + password : "";
                    ShutdownTask.TaskType actionType;
                    StringBuilder ss = new(256);
                    //List<Tuple<string, object>> args = new();
                    Args args;

                    // Check authentication first
                    bool isAuthenticated = password == ShutdownApp.Cfg.Password || !ShutdownApp.Cfg.PasswordCheck; //|| action == "handshake"

                    if (action == null)
                    {
                        // Always return main template for action == null, modal will handle auth
                        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                        var sesion = manager.GetCurrentSession();
                        string artist = null; string title = null; string cover = null; string playback = null;
                        if (sesion != null)
                        {

                            var mediaProperties = await sesion.TryGetMediaPropertiesAsync();
                            playback = sesion.GetPlaybackInfo().PlaybackStatus.ToString();
                            
                            artist = mediaProperties.Artist;
                            title = mediaProperties.Title;
                            cover = await ConvertThumbnailToBase64(mediaProperties.Thumbnail);
                        }
                        
                        Multimedia media = new()
                        {
                            Volume = Convert.ToInt32(AudioManager.GetMasterVolume()),
                            MuteState = AudioManager.GetMasterVolumeMute(),
                            PlaybackInfo = new Multimedia.Playback
                            {
                                Artist = artist,
                                Title = title,
                                State = playback,
                                Cover = cover
                            }
                            
                        };
                        args = new()
                        {
                            Text = ShutdownApp.Translation.Lang.Strings.ActionNotSet,
                            Password = password ?? "", // Use provided password or empty to trigger modal
                            TemplateName = "main",
                            Value = media
                        };
                    }
                    else if (isAuthenticated)
                    {
                        if (!ShutdownApp.Cfg.CheckMAC || GetHardwareAddress().Contains(hardwareAddress))
                        {

                            //_ = request.QueryString.Get("delay") == null ? delay : Convert.ToInt32(request.QueryString.Get("delay"));
                            //if (action.StartsWith("alexstar")) responseMode = "json";
                            switch (action)
                            {
                                case "monitor":
                                    args = new()
                                    {
                                        Success = true,
                                        Alert_Type = "success",
                                        TemplateName = "alert",
                                        Value = ServerHelpers.GetMonitorState()
                                    };
                                    actionType = ShutdownTask.TaskType.None;
                                    break;
                                case "alexstar_input":
                                    /*string sr = "";
                                    foreach (var s in request.QueryString.AllKeys)
                                    {
                                       sr += s + " - " + request.QueryString.Get(s) + "\n";
                                    }
                                    message = sr;*/
                                    //MessageBox.Show(sr);
                                    args = new()
                                    {
                                        Success = true,
                                        Alert_Type = "success",
                                        TemplateName = "alert",
                                        Value =  request.QueryString.Get("value") == "{value}" ? AlexstarHook.GetCurentInput() : request.QueryString.Get("value")

                                    };

                                    actionType = AlexstarHook.GetCommandByInput(request.QueryString.Get("value"));
                                   
                                    break;
                                case "alexstar_mute":
                                    /*string sr = "";
                                    foreach (var s in request.QueryString.AllKeys)
                                    {
                                        sr += s + " - " + request.QueryString.Get(s) + "\n";
                                    }
                                    message = sr;*/
                                    //MessageBox.Show(sr);
                                    args = new()
                                    {
                                        Success = true,
                                        Alert_Type = "success",
                                        TemplateName = "alert",
                                        //Value = AudioManager.GetMasterVolumeMute()

                                    };
                                    try
                                    {
                                        var mute = request.QueryString.Get("value");
                                    if (mute != null && mute != "{value}")
                                    {
                                        
                                        AudioManager.SetMasterVolumeMute(Convert.ToBoolean(Convert.ToInt32(mute)));
                                    }
                                    
                                    }
                                    catch (Exception)
                                    {
                                        args.Success = false;
                                        args.Alert_Type = "danger";
                                        args.Text = "Invalid argument.";
                                        args.HttpCode = HttpStatusCode.BadRequest;
                                    }
                                    actionType = ShutdownTask.TaskType.None;
                                    args.Value = AudioManager.GetMasterVolumeMute();
                                    break;
                                case "alexstar_volume":
                                    /*string sr = "";
                                    foreach (var s in request.QueryString.AllKeys)
                                    {
                                        sr += s + " - " + request.QueryString.Get(s) + "\n";
                                    }
                                    message = sr;*/
                                    //MessageBox.Show(sr);
                                    args = new()
                                    {
                                        Success = true,
                                        Alert_Type = "success",
                                        TemplateName = "alert",

                                        //Value = Convert.ToInt32(AudioManager.GetMasterVolume())

                                    };
                                    try
                                    {
                                        var vol = request.QueryString.Get("value");
                                        if (vol != null && vol != "{value}" && vol != "")
                                        {
                                            //MessageBox.Show(vol);
                                            AudioManager.SetMasterVolume(Convert.ToSingle(vol));
                                        }

                                    }
                                    catch (Exception)
                                    {
                                        args.Success = false;
                                        args.Alert_Type = "danger";
                                        args.Text = "Error change volume. Invalid argument. ";
                                        args.HttpCode = HttpStatusCode.BadRequest;
                                    }

                                    args.Value = Convert.ToInt32(AudioManager.GetMasterVolume());
                                    args.Text += "Current volume: " + AudioManager.GetMasterVolume();



                                    actionType = ShutdownTask.TaskType.None;
                                    break;
                                case "alexstar_channel":
                                    /*string sr = "";
                                    foreach (var s in request.QueryString.AllKeys)
                                    {
                                        sr += s + " - " + request.QueryString.Get(s) + "\n";
                                    }
                                    message = sr;*/
                                    //MessageBox.Show(sr);
                                    args = new()
                                    {
                                        Success = true,
                                        Alert_Type = "success",
                                        TemplateName = "alert",
                                        Value = AlexstarHook.GetCurrentChannel()

                                    };

                                    var channel = request.QueryString.Get("value");
                                    if (channel != null && channel != "{value}")
                                    {
                                        var k = ShutdownApp.Cfg.AlexStar.Channels[channel].Keys;
                                        foreach (var r in k)
                                        {
                                            //MessageBox.Show(r + " " + ShutdownApp.Cfg.AlexStar.Channels[channel][r]);
                                            if (r == "run")
                                            {
                                                Process.Start(ShutdownApp.Cfg.AlexStar.Channels[channel][r]);
                                            }
                                        }
                                        
                                        //AlexstarHook.SetCurrentChannel(channel);                                                                                
                                    }
                                    actionType = ShutdownTask.TaskType.None;
                                    break;
                                case "lock":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.LockScreen,
                                        Button = "<button type='button' class='btn btn-primary'onclick='window.location.replace(`/" + password_arg + "`)'>" + ShutdownApp.Translation.Lang.Strings.Back + "</button>",
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.Lock;
                                    break;
                                case "unlock":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.UnlockScreen,
                                        Button = "<button type='button' class='btn btn-primary'onclick='window.location.replace(`/" + password_arg + "`)'>" + ShutdownApp.Translation.Lang.Strings.Back + "</button>",
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.Unlock;
                                    break;
                                case "reboot":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.RebootPC,
                                        Button = "<button type='button' class='btn btn-primary'onclick='shutdown_action(`cancel`, `" + password + "`)'>" + ShutdownApp.Translation.Lang.Strings.CancelTasks + "</button>",
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.RebootPC;
                                    break;
                                case "shutdown":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.ShutdownPC,
                                        Button = "<button type='button' class='btn btn-primary'onclick='shutdown_action(`cancel`, `" + password + "`)'>" + ShutdownApp.Translation.Lang.Strings.CancelTasks + "</button>",
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.ShutdownPC;
                                    break;
                                case "sleep":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.Sleep,
                                        Button = "<!--<button type='button' class='btn btn-primary'onclick='shutdown_action(`cancel`, `" + password + "`)'>" + ShutdownApp.Translation.Lang.Strings.CancelTasks + "</button>",
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.Sleep;
                                    break;
                                case "hibernate":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.Hibernation,
                                        Button = "<!--<button type='button' class='btn btn-primary'onclick='shutdown_action(`cancel`, `" + password + "`)'>" + ShutdownApp.Translation.Lang.Strings.CancelTasks + "</button>-->",
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.Hibernaiton;
                                    break;
                                case "cancel":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.CancelTasks,
                                        Password = password_arg,
                                        Success = true,
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.Cancel;
                                    break;
                                case "notification":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.Notification,
                                        Password = password_arg,
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.Notification;
                                    break;
                                case "screenoff":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.CommandDone,
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.ScreenOff;
                                    break;
                                case "screenshot":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.CommandDone,
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.Screenshot;
                                    responseMode = "image_png";
                                    break;
                                case "screenon":
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.CommandDone,
                                        Alert_Type = "success",
                                        Success = true,
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.ScreenOn;
                                    break;
                               
                                case "media_pause":
                                    ss = new(256);
                                    _ = ServerHelpers.GetWindowText(ServerHelpers.GetForegroundWindow(), ss, 256);
                                    args = new()
                                    {
                                        Success = true,
                                        Text = ss.ToString(),
                                        Password = password_arg,
                                        Alert_Type = "success",
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.MediaPause;
                                    break;
                                case "media_next":
                                    ss = new(256);
                                    _ = ServerHelpers.GetWindowText(ServerHelpers.GetForegroundWindow(), ss, 256);
                                    args = new()
                                    {
                                        Success = true,
                                        Text = ss.ToString(),
                                        Password = password_arg,
                                        Alert_Type = "success",
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.MediaNext;
                                    break;
                                case "media_prev":
                                    ss = new(256);
                                    _ = ServerHelpers.GetWindowText(ServerHelpers.GetForegroundWindow(), ss, 256);
                                    args = new()
                                    {
                                        Success = true,
                                        Text = ss.ToString(),
                                        Password = password_arg,
                                        Alert_Type = "success",
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.MediaPrev;
                                    break;
                                case "media_volume_mute":
                                    ss = new(256);
                                    _ = ServerHelpers.GetWindowText(ServerHelpers.GetForegroundWindow(), ss, 256);
                                    args = new()
                                    {
                                        Success = true,
                                        Text = ss.ToString(),
                                        Password = password_arg,
                                        Alert_Type = "success",
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.VolumeMute;
                                    break;
                                case "media_volume_up":
                                    ss = new(256);
                                    _ = ServerHelpers.GetWindowText(ServerHelpers.GetForegroundWindow(), ss, 256);
                                    args = new()
                                    {
                                        Success = true,
                                        Text = ss.ToString(),
                                        Password = password_arg,
                                        Alert_Type = "success",
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.VolumeUp;
                                    break;
                                case "media_volume_down":
                                    ss = new(256);
                                    _ = ServerHelpers.GetWindowText(ServerHelpers.GetForegroundWindow(), ss, 256);
                                    args = new()
                                    {
                                        Success = true,
                                        Text = ss.ToString(),
                                        Password = password_arg,
                                        Alert_Type = "success",
                                        TemplateName = "redirect"
                                    };
                                    actionType = ShutdownTask.TaskType.VolumeDown;
                                    break;
                                case "handshake":
                                    // Check if password is correct for handshake
                                    bool passwordCorrect = password == ShutdownApp.Cfg.Password || !ShutdownApp.Cfg.PasswordCheck;
                                    args = new()
                                    {
                                        Text = passwordCorrect ? ShutdownApp.Translation.Lang.Strings.CommandDone : ShutdownApp.Translation.Lang.Strings.WrongPassword,
                                        Success = passwordCorrect,
                                        Value = passwordCorrect,
                                        Alert_Type = passwordCorrect ? "success" : "danger",
                                        TemplateName = "alert"
                                    };
                                    responseMode = "json";
                                    actionType = ShutdownTask.TaskType.None;
                                    break;


                                default:
                                    args = new()
                                    {
                                        Text = ShutdownApp.Translation.Lang.Strings.ActionNotSet,
                                        Password = password_arg,
                                        Success = false,
                                        Button = "<button type='button' class='btn btn-primary'onclick='window.location.replace(`/" + password_arg + "`)'>" + ShutdownApp.Translation.Lang.Strings.Home + "</button>",
                                        Alert_Type = "danger",
                                        TemplateName = "alert"
                                    };
                                    actionType = ShutdownTask.TaskType.None;
                                    break;
                            }
                            if (actionType != ShutdownTask.TaskType.None)
                            {
                                DateTimeOffset dateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(time).ToLocalTime();
                                AddTask(actionType, dateTimeOffset.DateTime, message);
                            }


                        }
                        else
                        {
                            args = new()
                            {
                                Text = ShutdownApp.Translation.Lang.Strings.WrongMac,
                                Password = password_arg,
                                Success = false,
                                Button = "<button type='button' class='btn btn-primary'onclick='window.location.replace(`/" + password_arg + "`)'>" + ShutdownApp.Translation.Lang.Strings.Home + "</button>",
                                Alert_Type = "danger",
                                TemplateName = "alert"
                            };
                        }


                    }
                    else
                    {
                        // Return JSON response for modal authentication
                        args = new()
                        {
                            Text = ShutdownApp.Translation.Lang.Strings.WrongPassword,
                            Success = false,
                            Alert_Type = "danger",
                            TemplateName = "alert",
                            Value = request.RemoteEndPoint.Address.ToString(),
                            HttpCode = HttpStatusCode.Unauthorized
                        };
                        string attempt_message = $"Login attempt from IP: {request.RemoteEndPoint.Address}\nHost addr: {request.Headers["Host"]}\nWith password: {password}\nRequest string: {request.RawUrl}\nDate: {DateTime.Now}";
                        TelegramBot.ShutdownTelegramBot.SendMessage(attempt_message);
                        responseMode = "json";
                    }



                    answer = ParseTemplate(args, responseMode);
                    string responseString = answer;
                    byte[] buffer = Encoding.UTF8.GetBytes(responseString);
                    response.ContentType = "text/html; charset=utf-8";
                    if (request.RawUrl.EndsWith(".ico") || request.RawUrl.EndsWith(".png"))
                    {
                        string workpath = ShutdownApp.Cfg.WorkPath;
                        buffer = await File.ReadAllBytesAsync(Path.Combine(workpath, @"UI/images" + request.RawUrl)).ConfigureAwait(false);
                        response.ContentType = "image/" + request.RawUrl.Split('.')[^1];
                    }
                    if (responseMode == "image_png")
                    {
                        buffer = await File.ReadAllBytesAsync(Screenshot.Save()).ConfigureAwait(false);
                        response.ContentType = "image/png";
                    }

                    
                    response.ContentLength64 = buffer.Length;
                    try 
                    {
                        await response.OutputStream.WriteAsync(buffer, 0, buffer.Length, cancellationToken);
                        
                    } 
                    catch (Exception)
                    {  
                        
                    }
                    finally
                    {
                        response.Close();
                    }
                   




                }



            }
        }

        private static string ParseErrorTemplate(HttpStatusCode code, string message, string source, string trace="")
        {
            string starcktrace = "";
            string html = "<!DOCTYPE html>\r\n<html>\r\n    <head>\r\n        <meta http-equiv = 'Content-Type' content = 'text/html; charset=utf-8'> \r\n        <link href='https://cdn.jsdelivr.net/npm/bootstrap@5.2.0-beta1/dist/css/bootstrap.min.css' rel='stylesheet' integrity='sha384-0evHe/X+R7YkIZDRvuzKMRqM+OrBnVFBL6DOitfPri4tjfHxaWutUpFmBp4vmVor' crossorigin='anonymous'>\r\n        <title> PCShutdown</title>\r\n    </head>\r\n    <body>\r\n    <div class=\"container\">\r\n        {{body}}\r\n    </div>\r\n\r\n    <script src='https://cdn.jsdelivr.net/npm/bootstrap@5.2.0-beta1/dist/js/bootstrap.bundle.min.js' integrity='sha384-pprn3073KE6tl6bjs2QrFaJGz5/SUsLqktiwsUTF55Jfv3qYSDhgCecCxMW52nD2' crossorigin='anonymous'></script>\r\n    </body>\r\n    </html> ";
            if (trace != "")
            {
                starcktrace = "<p>\r\n  <a class=\"btn btn-primary\" data-bs-toggle=\"collapse\" href=\"#stacktrace\" role=\"button\" aria-expanded=\"false\" aria-controls=\"stacktrace\">\r\n    Show StackTrace &raquo;\r\n  </a>\r\n  \r\n</p>\r\n<div class=\"collapse\" id=\"stacktrace\">\r\n  <div class=\"card card-body\">\r\n  " + trace + " \r\n <div class=\"alert alert-primary d-flex align-items-center\" role=\"alert\">\r\n  <div>\r\n    <h4 class=\"alert-heading\">Source:</h4><p>  " + source + "\r\n  </p></div>\r\n</div> </div>\r\n</div>";

            }
            
            string parsed = string.Format("<h1 class=\"display-4\">Error {0} {1}</h1><hr><div class=\"alert alert-danger\" role=\"alert\">\r\n {1}\r\n</div>{2}", (int)code, code, message, starcktrace);



            html = html.Replace("{{body}}", parsed);
            return html;
        }

        public static IDictionary<string, object> GetValues(object obj)
        {
            return obj
                    .GetType()
                    .GetProperties()
                    .ToDictionary(p => p.Name.ToLower(), p => p.GetValue(obj)) ;
        }

        private static string ParseTemplate(Args args, string mode = default)
        {
            try
            {
                string workpath = ShutdownApp.Cfg.WorkPath;

                if (_baseTemplateCache == null)
                {
                    _baseTemplateCache = File.ReadAllText(Path.Combine(workpath, @"UI/base.template"));
                }
                // Work on a local copy so we don't mutate the cached base template for other threads
                var baseTemplate = _baseTemplateCache;

                string template;
                if (args.TemplateName != null)
                {
                    if (!_templateCache.TryGetValue(args.TemplateName, out template))
                    {
                        template = File.ReadAllText(Path.Combine(workpath, @"UI/" + args.TemplateName + ".template"));
                        _templateCache[args.TemplateName] = template;
                    }
                }
                else
                {
                    template = string.Empty;
                }
               

                var kvp = GetValues(args);
                foreach ( var arg in kvp) {
                    if (arg.Value != null)
                    {
                        template = template.Replace("{{" + arg.Key.ToLower() + "}}", arg.Value.ToString());
                    }
                    
                }

              
                System.Type t = ShutdownApp.Translation.Lang.Strings.GetType();
                PropertyInfo[] props = t.GetProperties();
                foreach (var prop in props)
                {
                    baseTemplate = baseTemplate.Replace("{{strings." + prop.Name + "}}", prop.GetValue(ShutdownApp.Translation.Lang.Strings).ToString());
                    template = template.Replace("{{strings."+prop.Name+"}}", prop.GetValue(ShutdownApp.Translation.Lang.Strings).ToString());
                }



                //Regex rg = new Regex("/{/{/w+/}/}");
                template = TemplaterRegex().Replace(template, "");
                Console.Write(mode);
                var serialier_settings = new JsonSerializerSettings
                {
                    NullValueHandling = NullValueHandling.Ignore,
                    ContractResolver = new DefaultContractResolver() { NamingStrategy = new SnakeCaseNamingStrategy() { OverrideSpecifiedNames = true, ProcessDictionaryKeys = true} },
                    Formatting = Formatting.Indented

                };
                if (mode == "json")
                {
                    args.Button = null;
                    args.Script = null;
                    args.TemplateName = null;
                }

                var rendered_template = baseTemplate.Replace("{{body}}", template);
                if (args.HttpCode != HttpStatusCode.OK)
                {
                    return ParseErrorTemplate(HttpStatusCode.Unauthorized, args.Text, args.Value.ToString());

                }
                return mode switch
                {
                    "text" => args.Text,
                    "json" => JsonConvert.SerializeObject(args, serialier_settings),//"{\"" + args[1].Item1 + "\":\"" + args[1].Item2 + "\"}",
                    _ => rendered_template,
                };
                
            }
            catch (Exception exception)
            {
                return ParseErrorTemplate(HttpStatusCode.NotFound, exception.Message, exception.StackTrace, exception.Source); 
            }

        }

        public static void ExecCommand(ShutdownTask.TaskType command, int delay = 0, string message = "")
        {
            var ago = DateTime.Now.AddSeconds(delay); 
            string args = default;
            string baloon_text = default;
            string attrib_text = default;
            string pin;
            switch (command)
            {

                case ShutdownTask.TaskType.Cancel:
                    baloon_text = ShutdownApp.Translation.Lang.Strings.QueueCleared;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.TasksCanceled;
                    RemoveAllTasks();
                    args = "-a";
                    break;
                case ShutdownTask.TaskType.RebootPC:
                    baloon_text = ShutdownApp.Translation.Lang.Strings.WillRebooted + " " + ago;
                    args = "-r -t " + delay + " -c \"PCShutdown: " + ShutdownApp.Translation.Lang.Strings.WillRebooted + " " + ago + "\"";
                    break;
                case ShutdownTask.TaskType.Lock:
                    //baloon_text =  message;
                    pin = ShutdownApp.Cfg.UnlockPin.ToString();
                    if (message != "")
                        pin = message;
                    ShutdownApp.Forms.ShowForm(typeof(Forms.ScreenLockerForm), pin);
                    break;
                case ShutdownTask.TaskType.Unlock:
                    baloon_text = message;
                    pin = ShutdownApp.Cfg.UnlockPin.ToString();

                    if (message != "" && message != null)
                        pin = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.UnlockScreen;
                    
                    ShutdownApp.Forms.CloseForm(typeof(Forms.ScreenLockerForm), pin);
                    break;
                case ShutdownTask.TaskType.Sleep:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.Sleep;
                    ServerHelpers.SetSuspendState(false);
                    break;
                case ShutdownTask.TaskType.Hibernaiton:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.Hibernation;
                    ServerHelpers.SetSuspendState(true);
                    break;
                case ShutdownTask.TaskType.ShutdownPC:
                    baloon_text = ShutdownApp.Translation.Lang.Strings.WillShutdowned + " " + ago;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.ShutdownPC;
                    args = " -s -t " + delay + " -c \"PCShutdown: " + ShutdownApp.Translation.Lang.Strings.WillShutdowned + " " + ago + " \"";
                    break;
                case ShutdownTask.TaskType.Notification:
                    // There is nothing useful to show when no notification text was
                    // supplied. A non-empty notification still gets its title and body.
                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        baloon_text = message;
                        attrib_text = ShutdownApp.Translation.Lang.Strings.Notification;
                    }
                    break;
                case ShutdownTask.TaskType.ScreenOff:
                    attrib_text = ShutdownApp.Translation.Lang.Strings.ScreenOff;
                    ServerHelpers.TurnOffDisplay();
                    break;
                case ShutdownTask.TaskType.ScreenOn:
                    attrib_text = ShutdownApp.Translation.Lang.Strings.ScreenOn;
                    ServerHelpers.TurnOnDisplay();
                    break;
                case ShutdownTask.TaskType.MediaPause:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.ToastPlayPause;

                    ServerHelpers.MediaKeyEmulate(Keys.MediaPlayPause);
                    break;
                case ShutdownTask.TaskType.MediaNext:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.ToastNext;

                    ServerHelpers.MediaKeyEmulate(Keys.MediaNextTrack);
                    break;
                case ShutdownTask.TaskType.MediaPrev:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.ToastPrev;

                    ServerHelpers.MediaKeyEmulate(Keys.MediaPreviousTrack);
                    break;
                case ShutdownTask.TaskType.VolumeMute:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.VolumeMute;

                    ServerHelpers.MediaKeyEmulate(Keys.VolumeMute);
                    break;
                case ShutdownTask.TaskType.VolumeUp:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.VolumeUp;

                    ServerHelpers.MediaKeyEmulate(Keys.VolumeUp);
                    break;
                case ShutdownTask.TaskType.VolumeDown:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.VolumeDown;

                    ServerHelpers.MediaKeyEmulate(Keys.VolumeDown);
                    break;
                case ShutdownTask.TaskType.Screenshot:
                    baloon_text = message;
                    attrib_text = ShutdownApp.Translation.Lang.Strings.Screenshot;
                    
                    break;
                default:
                    baloon_text = ShutdownApp.Translation.Lang.Strings.WrongCommand;
                    args = default;
                    break;
            }
            // A title-only toast is valid, but a notification whose title and body are
            // both empty is not. ShowToast applies the same guard as a final safety net.
            if (!string.IsNullOrWhiteSpace(baloon_text) || !string.IsNullOrWhiteSpace(attrib_text))
                ShutdownApp.ShowToast(baloon_text, attrib_text);
            if (args != default)
            {
                ProcessStartInfo startInfo = new("netsh")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                    FileName = "shutdown",
                    Arguments = args,
                    CreateNoWindow = true
                };
                Process.Start(startInfo);
            }
        }


        public static List<ServerNetworkInterface> GetNetworkInterfaces()
        {

            List<ServerNetworkInterface> output = new();

            foreach (NetworkInterface item in NetworkInterface.GetAllNetworkInterfaces())
            {
                PhysicalAddress if_mac;
                string if_name;
                string if_desc;

                if (item.OperationalStatus == OperationalStatus.Up && (item.NetworkInterfaceType == NetworkInterfaceType.Ethernet || item.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                {
                    if_name = item.Name;
                    if_mac = item.GetPhysicalAddress();
                    if_desc = item.Description;
                    foreach (UnicastIPAddressInformation ip in item.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                        {
                            output.Add(new ServerNetworkInterface(if_name, ip.Address, if_mac, if_desc));
                        }
                    }
                }
            }
            return output;
        }


        public static List<string> GetHardwareAddress()
        {
            List<string> output = new();
            foreach (ServerNetworkInterface item in GetNetworkInterfaces())
            {
                output.Add(item.HardwareAddress.ToString());
            }
            if (output.Count != 0) { return output; }
            else
            {
                output.Add(ShutdownApp.Translation.Lang.Strings.NoActiveInterface);
                return output;
            }
        }

        public static ServerNetworkInterface GetInterfaceByIP(string ip)
        {

            return GetNetworkInterfaces().Find(x => x.IPv4.ToString() == ip);
        }
        public static List<string> GetLocalIPv4Olda()
        {
            List<string> output = new();
            foreach (ServerNetworkInterface item in GetNetworkInterfaces())
            {
                output.Add(item.IPv4.ToString());
            }
            if (output.Count != 0) { return output; }
            else
            {
                output.Add(ShutdownApp.Translation.Lang.Strings.NoActiveInterface);
                return output;
            }
        }

        public static List<string> GetLocalIPv4()
        {
            List<string> output = new();

            // Если вы используете стандартный класс, то перебор выглядит так:
            foreach (NetworkInterface item in NetworkInterface.GetAllNetworkInterfaces())
            {
                // 1. Проверяем, что интерфейс включен (работает)
                if (item.OperationalStatus != OperationalStatus.Up)
                    continue;

                // 2. Исключаем Loopback (127.0.0.1) и туннели
                if (item.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    item.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;

                string description = item.Description.ToLower();
                string name = item.Name.ToLower();

                // 3. Фильтруем по ключевым словам в названии/описании (VirtualBox, VMware, WSL, Hyper-V)
                if (description.Contains("virtualbox") || name.Contains("virtualbox") ||
                    description.Contains("vmware") || name.Contains("vmware") ||
                    description.Contains("wsl") || name.Contains("wsl") ||
                    description.Contains("tun") || name.Contains("tun") ||
                    description.Contains("vpn") || name.Contains("vpn") ||
                    description.Contains("radmin") || name.Contains("radmin") ||
                    description.Contains("vethernet") || name.Contains("vethernet") || // Гипервизор Hyper-V / WSL2
                    description.Contains("pseudo") || description.Contains("virtual"))
                    continue;

                //MessageBox.Show(description + " - " + name);
                // 4. Получаем только IPv4 адреса для оставшихся физических адаптеров
                var ipProps = item.GetIPProperties();
                foreach (var ip in ipProps.UnicastAddresses)
                {
                    if (ip.Address.AddressFamily == AddressFamily.InterNetwork) // Только IPv4
                    {
                        output.Add(ip.Address.ToString());
                    }
                }
            }

            if (output.Count != 0)
            {
                return output;
            }
            else
            {
                output.Add(ShutdownApp.Translation.Lang.Strings.NoActiveInterface);
                return output;
            }
        }

        [GeneratedRegex("\\{\\{(\\w+)\\}\\}")]
        private static partial Regex TemplaterRegex();
    }

    public class ServerNetworkInterface
    {
        public string Name { get; set; }
        public IPAddress IPv4 { get; set; }
        public PhysicalAddress HardwareAddress { get; set; }
        public string Description { get; set; }
        public ServerNetworkInterface(string name, IPAddress ipv4, PhysicalAddress macAddress, string description)
        {
            Name = name;
            IPv4 = ipv4;
            HardwareAddress = macAddress;
            Description = description;
        }

    }
}
