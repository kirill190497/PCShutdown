using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Media.Control;
using Windows.Storage.Streams;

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
            [Newtonsoft.Json.JsonIgnore]
            public string Password { get; set; }
            public string Alert_Type { get; set; }
            [Newtonsoft.Json.JsonIgnore]
            public string Button { get; set; }
            [Newtonsoft.Json.JsonIgnore]
            public string Script { get; set; }
            [Newtonsoft.Json.JsonIgnore]
            public string TemplateName { get; set; }
            public string Volume_Level { get; set; }
            public object Value { get; set; }
            public bool ScreenLocked { get; set; }
            [Newtonsoft.Json.JsonIgnore]
            public HttpStatusCode HttpCode { get; set; } = HttpStatusCode.OK;
        }

        public static readonly int localPort = ShutdownApp.Cfg.ServerPort;
        private static volatile bool Running;
        private static readonly object LifecycleLock = new();

        private static readonly List<ShutdownTask> Tasks = new();
        private static readonly object TaskListLock = new();
        private static readonly SemaphoreSlim TaskSignal = new(0);
        private const int MqttMediaPollIntervalMs = 2000;

        private static CancellationTokenSource _cts;
        private static HttpListener _listener;
        private static Task _listenTask;
        private static Task _watchdogTask;
        private static Task _watchdogMqtt;

        public static void Start()
        {
            lock (LifecycleLock)
            {
                if (Running)
                    return;

                try
                {
                    _cts = new CancellationTokenSource();
                    _listener = new HttpListener();
                    _listener.Prefixes.Add("http://+:" + localPort + "/");
                    _listener.Start();
                    Running = true;

                    HttpListener listener = _listener;
                    CancellationToken token = _cts.Token;
                    _listenTask = Task.Run(() => ListenAsync(listener, token));
                    _watchdogTask = Task.Run(() => TaskWatchdogAsync(token));

                    if (ShutdownApp.Cfg.MQTT.Enabled)
                        _watchdogMqtt = Task.Run(() => MqttWatchdogAsync(token));
                }
                catch (HttpListenerException ex)
                {
                    Running = false;
                    _listener?.Close();
                    _listener = null;
                    Debug.WriteLine($"Server.Start - HttpListenerException: {ex.Message}");
                    ShutdownApp.ShowToast(
                        ShutdownApp.Translation.Lang.Strings.LaunchError + " \n" + ex.Message,
                        ShutdownApp.Translation.Lang.Strings.ErrorOccurred);
                    Application.Exit();
                }
                catch (Exception ex)
                {
                    Running = false;
                    _listener?.Close();
                    _listener = null;
                    Debug.WriteLine($"Server.Start - Exception: {ex}");
                    ShutdownApp.ShowToast(
                        ShutdownApp.Translation.Lang.Strings.ExceptionOccurred + ": " + ex.Message);
                }
            }
        }

        public static void Stop()
        {
            lock (LifecycleLock)
            {
                if (!Running && _listener == null)
                    return;

                Running = false;
                CancellationTokenSource cts = _cts;
                _cts = null;
                HttpListener listener = _listener;
                _listener = null;
                _listenTask = null;
                _watchdogTask = null;
                _watchdogMqtt = null;

                try { cts?.Cancel(); } catch (ObjectDisposedException) { }
                try
                {
                    if (listener != null)
                    {
                        if (listener.IsListening)
                            listener.Stop();
                        listener.Close();
                    }
                }
                catch (ObjectDisposedException) { }
                catch (HttpListenerException) { }
            }
        }

        private static void SignalTasksChanged()
        {
            TaskSignal.Release();
        }

        public static void AddTask(ShutdownTask.TaskType type, DateTime date, string comment = "")
        {
            if (type == ShutdownTask.TaskType.None)
                return;

            lock (TaskListLock)
            {
                int id = Tasks.Count > 0 ? Tasks[^1].ID + 1 : 0;
                Tasks.Add(new ShutdownTask(id, type, date, comment));
            }
            SignalTasksChanged();
        }

        public static void RemoveTaskByID(int id)
        {
            bool removed;
            lock (TaskListLock)
            {
                removed = Tasks.Remove(Tasks.Find(x => x.ID == id));
            }
            if (removed)
                SignalTasksChanged();
        }

        public static void RemoveAllTasks()
        {
            bool hadTasks;
            lock (TaskListLock)
            {
                hadTasks = Tasks.Count > 0;
                Tasks.Clear();
            }
            if (hadTasks)
                SignalTasksChanged();
        }

        public static List<ShutdownTask> GetTasksList()
        {
            lock (TaskListLock)
            {
                return Tasks.ToList();
            }
        }

        public static void UpdateTaskTime(int id, DateTime newDate)
        {
            bool updated = false;
            lock (TaskListLock)
            {
                ShutdownTask task = Tasks.Find(x => x.ID == id);
                if (task != null)
                {
                    task.Date = newDate;
                    updated = true;
                }
            }
            if (updated)
                SignalTasksChanged();
        }

        private static async Task MqttWatchdogAsync(CancellationToken cancellationToken)
        {
            Debug.WriteLine("MqttWatchdogAsync - Starting watchdog loop");

            while (Running && !cancellationToken.IsCancellationRequested)
            {
                try
                {
                    // Do not query Windows media APIs while MQTT is offline. On a
                    // reconnect the watchdog publishes the current state immediately.
                    if (ShutdownApp.MqttClient.IsConnected)
                    {
                        Multimedia media = await ReadMediaInfoAsync(useCoverCache: true).ConfigureAwait(false);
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
                List<ShutdownTask> due = new();
                DateTime? nextDue = null;
                lock (TaskListLock)
                {
                    DateTime now = DateTime.Now;
                    foreach (ShutdownTask task in Tasks)
                    {
                        if (task.Date <= now)
                            due.Add(task);
                        else if (!nextDue.HasValue || task.Date < nextDue.Value)
                            nextDue = task.Date;
                    }
                }

                if (due.Count > 0)
                {
                    foreach (ShutdownTask task in due)
                    {
                        try
                        {
                            Debug.WriteLine($"TaskWatchdogAsync - Executing task {task.Type}");
                            ExecCommand(task.Type, 30, task.Comment);
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"TaskWatchdogAsync - Error executing task: {ex.Message}");
                        }
                        finally
                        {
                            RemoveTaskByID(task.ID);
                        }
                    }
                    continue;
                }

                TimeSpan wait = Timeout.InfiniteTimeSpan;
                if (nextDue.HasValue)
                {
                    TimeSpan span = nextDue.Value - DateTime.Now;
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
                return Convert.ToBase64String(Array.Empty<byte>());

            try
            {
                using IRandomAccessStreamWithContentType stream = await thumbnail.OpenReadAsync();
                using MemoryStream memory = new();
                await stream.AsStreamForRead().CopyToAsync(memory).ConfigureAwait(false);
                return Convert.ToBase64String(memory.ToArray());
            }
            catch
            {
                return Convert.ToBase64String(Array.Empty<byte>());
            }
        }

        private static async Task<Multimedia> ReadMediaInfoAsync(bool useCoverCache = false)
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

                if (useCoverCache)
                    cover = await GetCachedCoverAsync(session.SourceAppUserModelId, title, artist, mediaProperties.Thumbnail).ConfigureAwait(false);
                else
                    cover = await ConvertThumbnailToBase64(mediaProperties.Thumbnail).ConfigureAwait(false);
            }

            return new Multimedia
            {
                Volume = Convert.ToInt32(Math.Clamp(AudioManager.GetMasterVolume(), 0, 100)),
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
        }

        private static string _cachedCoverKey;
        private static string _cachedCover = string.Empty;
        private static readonly object CoverCacheLock = new();

        private static async Task<string> GetCachedCoverAsync(
            string sourceAppId,
            string title,
            string artist,
            IRandomAccessStreamReference thumbnail)
        {
            string key = $"{sourceAppId}\u001f{title}\u001f{artist}";
            lock (CoverCacheLock)
            {
                if (string.Equals(key, _cachedCoverKey, StringComparison.Ordinal))
                    return _cachedCover;
            }

            string cover = await ConvertThumbnailToBase64(thumbnail).ConfigureAwait(false);
            lock (CoverCacheLock)
            {
                _cachedCoverKey = key;
                _cachedCover = cover;
            }
            return cover;
        }

        public static void ExecCommand(ShutdownTask.TaskType command, int delay = 0, string message = "")
        {
            DateTime ago = DateTime.Now.AddSeconds(delay);
            string args = default;
            string baloon_text = default;
            string attrib_text = default;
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
                    // The PIN chosen when locking is kept until the lock screen
                    // appears. The tray menu and legacy integrations fall back
                    // to the PIN from the settings.
                    string pin = message;
                    if (!ScreenLockPinPolicy.IsValidPin(pin))
                        pin = ShutdownApp.Cfg.UnlockPin;
                    if (!ScreenLockPinPolicy.IsValidPin(pin))
                    {
                        ShutdownApp.ShowToast(
                            ShutdownApp.Translation.Lang.Strings.InvalidPin,
                            ShutdownApp.Translation.Lang.Strings.LockScreen);
                        break;
                    }
                    ShutdownApp.Forms.ShowForm(typeof(Forms.ScreenLockerForm), pin);
                    break;
                case ShutdownTask.TaskType.Unlock:
                    attrib_text = ShutdownApp.Translation.Lang.Strings.UnlockScreen;
                    // Unlocking from the authenticated web interface does not
                    // use the desktop PIN. The lock form has a dedicated
                    // privileged unlock path for this command.
                    ShutdownApp.Forms.CloseForm(typeof(Forms.ScreenLockerForm));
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
                    break;
            }

            // A title-only toast is valid, but a notification whose title and body are
            // both empty is not. ShowToast applies the same guard as a final safety net.
            if (!string.IsNullOrWhiteSpace(baloon_text) || !string.IsNullOrWhiteSpace(attrib_text))
                ShutdownApp.ShowToast(baloon_text, attrib_text);
            if (args != default)
            {
                try
                {
                    ProcessStartInfo startInfo = new()
                    {
                        FileName = "shutdown",
                        Arguments = args,
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true
                    };
                    using Process process = Process.Start(startInfo);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"ExecCommand - shutdown launch failed: {ex.Message}");
                    ShutdownApp.ShowToast(
                        ShutdownApp.Translation.Lang.Strings.LaunchError + ": " + ex.Message,
                        ShutdownApp.Translation.Lang.Strings.ErrorOccurred);
                }
            }
        }

        public static List<ServerNetworkInterface> GetNetworkInterfaces()
        {
            List<ServerNetworkInterface> output = new();
            foreach (NetworkInterface item in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (item.OperationalStatus != OperationalStatus.Up ||
                    (item.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                     item.NetworkInterfaceType != NetworkInterfaceType.Wireless80211))
                    continue;

                PhysicalAddress mac = item.GetPhysicalAddress();
                foreach (UnicastIPAddressInformation ip in item.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                        output.Add(new ServerNetworkInterface(item.Name, ip.Address, mac, item.Description));
                }
            }
            return output;
        }

        public static ServerNetworkInterface GetInterfaceByIP(string ip)
        {
            return GetNetworkInterfaces().Find(x => x.IPv4.ToString() == ip);
        }

        public static List<string> GetLocalIPv4()
        {
            List<string> output = new();
            foreach (NetworkInterface item in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (item.OperationalStatus != OperationalStatus.Up ||
                    item.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    item.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;

                string description = (item.Description ?? "").ToLowerInvariant();
                string name = (item.Name ?? "").ToLowerInvariant();
                if (description.Contains("virtualbox") || name.Contains("virtualbox") ||
                    description.Contains("vmware") || name.Contains("vmware") ||
                    description.Contains("wsl") || name.Contains("wsl") ||
                    description.Contains("tun") || name.Contains("tun") ||
                    description.Contains("vpn") || name.Contains("vpn") ||
                    description.Contains("radmin") || name.Contains("radmin") ||
                    description.Contains("vethernet") || name.Contains("vethernet") ||
                    description.Contains("pseudo") || description.Contains("virtual"))
                    continue;

                foreach (UnicastIPAddressInformation ip in item.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                        output.Add(ip.Address.ToString());
                }
            }

            if (output.Count == 0)
                output.Add(ShutdownApp.Translation.Lang.Strings.NoActiveInterface);
            return output;
        }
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
