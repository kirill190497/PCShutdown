using MQTTnet;
using MQTTnet.Protocol;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static PCShutdown.Classes.Server;

namespace PCShutdown.Classes.MQTT
{
    public class MqttClient
    {
        private readonly object _lifecycleLock = new();
        private IMqttClient _mqttClient;
        private MqttClientOptions _options;
        private volatile bool _isConnected;
        private string _baseTopic;
        private string _homedDiscoveryTopic;
        private string _homedDiscoveryPayload;
        private CancellationTokenSource _lifetimeCts;
        private Task _connectionTask;
        private bool _started;
        private string _clientId;
        private int _connectionGeneration;
        private readonly SemaphoreSlim _connectionChanged = new(0);
        private readonly object _incomingPacketLock = new();
        private readonly Dictionary<ushort, long> _seenIncomingPacketIds = new();
        private const int IncomingDuplicateWindowMs = 120000;

        // Last successfully published value. A value is re-published after every reconnect.
        private readonly ConcurrentDictionary<string, string> _lastPublishedValues = new();

        private static readonly JsonSerializerSettings MediaSerializerSettings = new()
        {
            NullValueHandling = NullValueHandling.Ignore,
            ContractResolver = new DefaultContractResolver()
            {
                NamingStrategy = new SnakeCaseNamingStrategy()
                {
                    OverrideSpecifiedNames = true,
                    ProcessDictionaryKeys = true
                }
            },
            Formatting = Formatting.None
        };

        public event EventHandler<string> MessageReceived;

        public bool IsConnected => _isConnected && _mqttClient?.IsConnected == true;

        public Task StartAsync()
        {
            if (!ShutdownApp.Cfg.MQTT.Enabled)
                return Task.CompletedTask;

            lock (_lifecycleLock)
            {
                if (_started)
                    return Task.CompletedTask;

                try
                {
                    var mqttConfig = ShutdownApp.Cfg.MQTT;
                    mqttConfig.HOMEd ??= new HOMEdConfig();

                    _baseTopic = BuildBaseTopic(mqttConfig.BaseTopic, Environment.MachineName);
                    _clientId = $"PCShutdown_{Environment.MachineName}_{Environment.ProcessId}";

                    var factory = new MqttClientFactory();
                    _mqttClient = factory.CreateMqttClient();

                    var optionsBuilder = new MqttClientOptionsBuilder()
                        .WithTcpServer(mqttConfig.Server, mqttConfig.Port)
                        .WithCredentials(mqttConfig.Username, mqttConfig.Password)
                        .WithClientId(_clientId)
                        .WithCleanSession()
                        .WithWillTopic($"{_baseTopic}status")
                        .WithWillPayload("offline")
                        .WithWillRetain(true)
                        .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce);

                    if (mqttConfig.UseTLS)
                        optionsBuilder.WithTlsOptions(new MqttClientTlsOptions());

                    _options = optionsBuilder.Build();

                    string version = Application.ProductVersion.Split("+")[0];
                    _homedDiscoveryTopic = HomedDiscovery.GetDiscoveryTopic(mqttConfig.HOMEd, Environment.MachineName);
                    _homedDiscoveryPayload = HomedDiscovery.BuildPayload(
                        mqttConfig.HOMEd,
                        Environment.MachineName,
                        _baseTopic,
                        version,
                        ShutdownApp.Cfg.Language,
                        ShutdownApp.Cfg.Applications);

                    _mqttClient.ApplicationMessageReceivedAsync += OnMessageReceived;
                    _mqttClient.ConnectedAsync += OnConnected;
                    _mqttClient.DisconnectedAsync += OnDisconnected;

                    _lastPublishedValues.Clear();
                    _isConnected = false;
                    _lifetimeCts = new CancellationTokenSource();
                    _started = true;

                    // One supervisor owns all connect/reconnect attempts. This prevents the
                    // overlapping reconnect timers that the previous implementation created.
                    _connectionTask = Task.Run(() => ConnectionLoopAsync(_lifetimeCts.Token));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"MQTT Start Error: {ex}");
                    _started = false;
                    _isConnected = false;
                    _lifetimeCts?.Dispose();
                    _lifetimeCts = null;
                    _mqttClient?.Dispose();
                    _mqttClient = null;
                    _options = null;
                }
            }

            return Task.CompletedTask;
        }

        private static string BuildBaseTopic(string configuredBaseTopic, string machineName)
        {
            string root = (configuredBaseTopic ?? string.Empty).Trim().Trim('/');
            if (root.Length == 0)
                root = "pcshutdown";

            string machine = (machineName ?? "PC").Trim();
            foreach (char invalid in new[] { '#', '+', '/' })
                machine = machine.Replace(invalid, '_');
            if (machine.Length == 0)
                machine = "PC";

            return $"{root}/{machine}/";
        }

        private async Task ConnectionLoopAsync(CancellationToken cancellationToken)
        {
            bool firstAttempt = true;
            int failures = 0;

            while (!cancellationToken.IsCancellationRequested)
            {
                var client = _mqttClient;
                if (client == null)
                    break;

                if (client.IsConnected)
                {
                    failures = 0;
                    firstAttempt = true;
                    while (_connectionChanged.Wait(0))
                    {
                    }
                    if (!client.IsConnected)
                        continue;
                    try
                    {
                        // Wake as soon as the connection is lost instead of polling it.
                        await _connectionChanged.WaitAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    continue;
                }

                if (!firstAttempt)
                {
                    TimeSpan delay = GetReconnectDelay(++failures);
                    try
                    {
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }

                firstAttempt = false;
                if (cancellationToken.IsCancellationRequested)
                    break;

                try
                {
                    Debug.WriteLine("Attempting to connect to MQTT...");
                    await client.ConnectAsync(_options, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"MQTT Connection Error: {ex.Message}");
                }
            }
        }

        private static TimeSpan GetReconnectDelay(int failures)
        {
            int seconds = Math.Min(30, 1 << Math.Min(failures, 5));
            return TimeSpan.FromSeconds(seconds);
        }

        public async Task StopAsync()
        {
            IMqttClient client;
            Task connectionTask;
            CancellationTokenSource lifetimeCts;

            lock (_lifecycleLock)
            {
                if (!_started && _mqttClient == null)
                    return;

                _started = false;
                client = _mqttClient;
                connectionTask = _connectionTask;
                lifetimeCts = _lifetimeCts;
                _connectionTask = null;
                _lifetimeCts = null;
            }

            try
            {
                lifetimeCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            if (client != null && client.IsConnected)
            {
                try
                {
                    // A graceful MQTT DISCONNECT does not trigger the Last Will.
                    // Publish the retained offline state explicitly before disconnecting.
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await client.PublishAsync(new MqttApplicationMessageBuilder()
                        .WithTopic($"{_baseTopic}status")
                        .WithPayload("offline")
                        .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                        .WithRetainFlag()
                        .Build(), timeout.Token);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"MQTT offline publish error: {ex.Message}");
                }

                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await client.DisconnectAsync(new MqttClientDisconnectOptions(), timeout.Token);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"MQTT Disconnect Error: {ex.Message}");
                }
            }

            if (connectionTask != null)
            {
                try
                {
                    await Task.WhenAny(connectionTask, Task.Delay(TimeSpan.FromSeconds(3)));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"MQTT connection supervisor stop error: {ex.Message}");
                }
            }

            try
            {
                client?.Dispose();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT Dispose Error: {ex.Message}");
            }

            lock (_lifecycleLock)
            {
                if (ReferenceEquals(_mqttClient, client))
                {
                    _mqttClient = null;
                    _options = null;
                }
            }

            _isConnected = false;
            _lastPublishedValues.Clear();
            lifetimeCts?.Dispose();
        }

        private Task OnConnected(MqttClientConnectedEventArgs e)
        {
            Interlocked.Increment(ref _connectionGeneration);
            _isConnected = true;
            _lastPublishedValues.Clear();
            lock (_incomingPacketLock)
            {
                _seenIncomingPacketIds.Clear();
            }
            Debug.WriteLine("MQTT Connected");

            // Do not await broker work inside the MQTTnet event handler. A slow publish or
            // subscription must not block the client's receive loop.
            _ = InitializeAfterConnectAsync();
            return Task.CompletedTask;
        }

        private async Task InitializeAfterConnectAsync()
        {
            CancellationToken token = _lifetimeCts?.Token ?? CancellationToken.None;

            try
            {
                await SubscribeToTopics(token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT Subscribe Error: {ex.Message}");
            }

            try
            {
                await PublishSystemInfo().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT System Info Error: {ex.Message}");
            }

            try
            {
                await PublishHomedDiscoveryAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT HOMEd Discovery Error: {ex.Message}");
            }

            try
            {
                await PublishStatus("online").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT Status Error: {ex.Message}");
            }
        }

        private Task OnDisconnected(MqttClientDisconnectedEventArgs e)
        {
            Interlocked.Increment(ref _connectionGeneration);
            _isConnected = false;
            lock (_incomingPacketLock)
            {
                _seenIncomingPacketIds.Clear();
            }
            Debug.WriteLine($"MQTT Disconnected: {e.Reason}");
            _connectionChanged.Release();

            // The connection supervisor performs the reconnect with backoff.
            // Clear the cache so the next connection publishes fresh retained state.
            _lastPublishedValues.Clear();
            return Task.CompletedTask;
        }

        private async Task SubscribeToTopics(CancellationToken cancellationToken)
        {
            IMqttClient client = _mqttClient;
            if (client == null || !_isConnected)
                return;

            string[] topics =
            {
                $"{_baseTopic}action",
                $"{_baseTopic}lock",
                $"{_baseTopic}unlock",
                $"{_baseTopic}media/mute/set",
                $"{_baseTopic}media/volume/set",
                $"{_baseTopic}media/pause",
                $"{_baseTopic}media/next",
                $"{_baseTopic}media/prev"
            };

            var subscribeOptions = new MqttClientSubscribeOptionsBuilder();
            foreach (string topic in topics)
            {
                subscribeOptions.WithTopicFilter(filter => filter
                    .WithTopic(topic)
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce));
            }

            await client.SubscribeAsync(subscribeOptions.Build(), cancellationToken).ConfigureAwait(false);
        }

        private Task OnMessageReceived(MqttApplicationMessageReceivedEventArgs e)
        {
            try
            {
                var message = e.ApplicationMessage;
                var topic = message.Topic;

                // Command topics are one-shot actions, not state. A retained command
                // would otherwise be replayed on every reconnect (for example an old
                // "Shutdown" or "MediaNext" press). Live commands have Retain=false
                // even when their publisher sets the retain flag.
                if (message.Retain)
                {
                    Debug.WriteLine($"MQTT retained command ignored: {topic}");
                    return Task.CompletedTask;
                }

                if (IsDuplicateDelivery(e))
                {
                    Debug.WriteLine($"MQTT duplicate delivery ignored: packet={e.PacketIdentifier}");
                    return Task.CompletedTask;
                }

                RememberIncomingPacket(e);

                var payload = message.Payload.IsEmpty
                    ? string.Empty
                    : System.Text.Encoding.UTF8.GetString(message.Payload.ToArray());

                Debug.WriteLine($"MQTT Message received: {topic} - {payload}");

                var command = ParseCommandFromTopic(topic, payload);
                if (command != null)
                {
                    MessageReceived?.Invoke(this, command);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT Message Error: {ex.Message}");
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// QoS 1/2 guarantees at-least-once delivery, so a broker may resend a command
        /// with the DUP flag after a lost PUBACK. Execute it once, but still acknowledge
        /// the duplicate so the broker can discard it.
        /// </summary>
        private bool IsDuplicateDelivery(MqttApplicationMessageReceivedEventArgs e)
        {
            var message = e.ApplicationMessage;
            if (!message.Dup ||
                message.QualityOfServiceLevel == MqttQualityOfServiceLevel.AtMostOnce ||
                e.PacketIdentifier == 0)
                return false;

            long now = Environment.TickCount64;
            lock (_incomingPacketLock)
            {
                if (_seenIncomingPacketIds.TryGetValue(e.PacketIdentifier, out long seenAt))
                {
                    if (now - seenAt < IncomingDuplicateWindowMs)
                        return true;
                    _seenIncomingPacketIds.Remove(e.PacketIdentifier);
                }
            }

            return false;
        }

        private void RememberIncomingPacket(MqttApplicationMessageReceivedEventArgs e)
        {
            var message = e.ApplicationMessage;
            if (message.QualityOfServiceLevel == MqttQualityOfServiceLevel.AtMostOnce ||
                e.PacketIdentifier == 0)
                return;

            long now = Environment.TickCount64;
            lock (_incomingPacketLock)
            {
                _seenIncomingPacketIds[e.PacketIdentifier] = now;

                // Packet identifiers are 16-bit and get reused. Keep only a small,
                // recent history instead of letting the dictionary grow forever.
                if (_seenIncomingPacketIds.Count > 256)
                {
                    foreach (var entry in _seenIncomingPacketIds.ToArray())
                    {
                        if (now - entry.Value >= IncomingDuplicateWindowMs)
                            _seenIncomingPacketIds.Remove(entry.Key);
                    }
                }
            }
        }

        private string ParseCommandFromTopic(string topic, string payload)
        {
            if (string.IsNullOrEmpty(topic) || string.IsNullOrEmpty(_baseTopic) ||
                !topic.StartsWith(_baseTopic, StringComparison.Ordinal))
                return null;

            string relativeTopic = topic.Substring(_baseTopic.Length);
            string value = (payload ?? string.Empty).Trim();

            return relativeTopic switch
            {
                "lock" => $"Lock:{value}",
                "action" => value,
                "unlock" => "Unlock",
                "media/mute/set" => $"VolumeMute:{value}",
                "media/volume/set" => $"VolumeSet:{value}",
                "media/pause" => "MediaPause",
                "media/next" => "MediaNext",
                "media/prev" => "MediaPrev",
                _ => null
            };
        }

        /// <summary>
        /// Publishes retained state only when its value changed since the last successful publish.
        /// </summary>
        private async Task PublishIfChangedAsync(string topic, string payload)
        {
            IMqttClient client = _mqttClient;
            if (!_isConnected || client == null)
                return;

            if (_lastPublishedValues.TryGetValue(topic, out var lastValue) &&
                string.Equals(lastValue, payload, StringComparison.Ordinal))
                return;

            int generation = Volatile.Read(ref _connectionGeneration);
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var linked = _lifetimeCts != null
                    ? CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, _lifetimeCts.Token)
                    : null;

                var message = new MqttApplicationMessageBuilder()
                    .WithTopic(topic)
                    .WithPayload(payload)
                    .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithRetainFlag()
                    .Build();

                var result = await client.PublishAsync(message, linked?.Token ?? timeout.Token).ConfigureAwait(false);
                if (!result.IsSuccess)
                {
                    Debug.WriteLine($"MQTT Publish Error to {topic}: {result.ReasonCode} {result.ReasonString}");
                    return;
                }

                if (_isConnected &&
                    generation == Volatile.Read(ref _connectionGeneration) &&
                    ReferenceEquals(client, _mqttClient))
                    _lastPublishedValues[topic] = payload;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT Publish Error to {topic}: {ex.Message}");
            }
        }

        private async Task PublishHomedDiscoveryAsync()
        {
            if (string.IsNullOrEmpty(_homedDiscoveryTopic))
                return;

            bool enabled = ShutdownApp.Cfg.MQTT.HOMEd.Discovery;
            // Empty retained payload removes an auto-created HOMEd Custom device
            // when discovery is switched off in the settings.
            string payload = enabled ? _homedDiscoveryPayload : string.Empty;

            await PublishIfChangedAsync(_homedDiscoveryTopic, payload).ConfigureAwait(false);
            Debug.WriteLine($"MQTT HOMEd Custom discovery {(enabled ? "published" : "cleared")}: {_homedDiscoveryTopic}");
        }

        public Task PublishStatus(string status)
        {
            return PublishIfChangedAsync($"{_baseTopic}status", status);
        }

        public Task PublishSystemInfo()
        {
            var info = new
            {
                machine = Environment.MachineName,
                version = Application.ProductVersion.Split("+")[0],
                ip = Server.GetLocalIPv4()
            };

            return PublishIfChangedAsync($"{_baseTopic}system/info", JsonConvert.SerializeObject(info));
        }

        public async Task PublishMediaInfo(Multimedia media)
        {
            try
            {
                if (!IsConnected || media == null)
                    return;

                await PublishIfChangedAsync($"{_baseTopic}media/volume", media.Volume.ToString()).ConfigureAwait(false);
                await PublishIfChangedAsync($"{_baseTopic}media/mute", media.MuteState.ToString().ToLowerInvariant()).ConfigureAwait(false);

                var playbackPayload = JsonConvert.SerializeObject(media.PlaybackInfo, MediaSerializerSettings);
                await PublishIfChangedAsync($"{_baseTopic}media/playback", playbackPayload).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"MQTT Publish Media Info Error: {ex.Message}");
            }
        }
    }
}
