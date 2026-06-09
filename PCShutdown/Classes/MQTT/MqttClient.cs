using MQTTnet;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Concurrent; // Добавлено для ConcurrentDictionary
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static PCShutdown.Classes.Server;

namespace PCShutdown.Classes.MQTT
{
    public class MqttClient
    {
        private IMqttClient _mqttClient;
        private MqttClientOptions _options;
        private bool _isConnected = false;
        private string _baseTopic;
        private System.Threading.Timer _reconnectTimer;
        private string _clientId;

        // Словарь для хранения последних отправленных значений по каждому топику
        private readonly ConcurrentDictionary<string, string> _lastPublishedValues = new ConcurrentDictionary<string, string>();

        public event EventHandler<string> MessageReceived;

        public bool IsConnected => _isConnected;

        public async Task StartAsync()
        {
            if (!ShutdownApp.Cfg.MQTT.Enabled)
                return;

            try
            {
                _clientId = $"PCShutdown_{Environment.MachineName}";
                var factory = new MqttClientFactory();
                _mqttClient = factory.CreateMqttClient();

                _baseTopic = ShutdownApp.Cfg.MQTT.BaseTopic;
                if (!_baseTopic.EndsWith("/"))
                    _baseTopic += "/";

                _baseTopic += $"{Environment.MachineName}/";

                MqttClientTlsOptions tlsOptions = new MqttClientTlsOptions();
                var optionsBuilder = new MqttClientOptionsBuilder()
                    .WithTcpServer(ShutdownApp.Cfg.MQTT.Server, ShutdownApp.Cfg.MQTT.Port)
                    .WithCredentials(ShutdownApp.Cfg.MQTT.Username, ShutdownApp.Cfg.MQTT.Password)
                    .WithClientId(_clientId)
                    .WithCleanSession()
                    .WithWillTopic($"{_baseTopic}status")
                    .WithWillPayload("offline");

                if (ShutdownApp.Cfg.MQTT.UseTLS)
                {
                    optionsBuilder.WithTlsOptions(tlsOptions);
                }

                if (ShutdownApp.Cfg.MQTT.HOMEd.Discovery)
                {

                }

                _options = optionsBuilder.Build();

                _mqttClient.ApplicationMessageReceivedAsync += OnMessageReceived;
                _mqttClient.ConnectedAsync += OnConnected;
                _mqttClient.DisconnectedAsync += OnDisconnected;

                await ConnectAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MQTT Start Error: {ex.Message}");
            }
        }

        private async Task ConnectAsync()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("Attempting to connect to MQTT...");
                await _mqttClient.ConnectAsync(_options, CancellationToken.None);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MQTT Connection Error: {ex.Message}");
                _reconnectTimer = new System.Threading.Timer(async _ => await ConnectAsync(), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
            }
        }

        public async Task StopAsync()
        {
            if (_mqttClient != null)
            {
                _reconnectTimer?.Dispose();
                if (_isConnected)
                {
                    await _mqttClient.DisconnectAsync();
                }
                _mqttClient.Dispose();
                _mqttClient = null;
                _isConnected = false;
                _lastPublishedValues.Clear();
            }
        }

        private async Task OnConnected(MqttClientConnectedEventArgs e)
        {
            _isConnected = true;
            _reconnectTimer?.Dispose();
            System.Diagnostics.Debug.WriteLine("MQTT Connected");

            await SubscribeToTopics();
            await PublishSystemInfo();
            await PublishStatus("online");
        }

        private async Task OnDisconnected(MqttClientDisconnectedEventArgs e)
        {
            _isConnected = false;
            System.Diagnostics.Debug.WriteLine($"MQTT Disconnected: {e.Reason}");

            // Очищаем кэш при отключении, чтобы после реконнекта актуальные данные отправились снова
            _lastPublishedValues.Clear();

            _reconnectTimer = new System.Threading.Timer(async _ => await ConnectAsync(), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        }

        private async Task SubscribeToTopics()
        {
            if (_mqttClient == null || !_isConnected) return;

            var topics = new[]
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

            foreach (var topic in topics)
            {
                var subscribeOptions = new MqttTopicFilterBuilder()
                    .WithTopic(topic)
                    .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build();

                await _mqttClient.SubscribeAsync(subscribeOptions);
            }
        }

        private async Task OnMessageReceived(MqttApplicationMessageReceivedEventArgs e)
        {
            try
            {
                var topic = e.ApplicationMessage.Topic;
                var payload = Encoding.UTF8.GetString(e.ApplicationMessage.Payload);

                System.Diagnostics.Debug.WriteLine($"MQTT Message received: {topic} - {payload}");

                var command = ParseCommandFromTopic(topic, payload);
                if (command != null)
                {
                    MessageReceived?.Invoke(this, command);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MQTT Message Error: {ex.Message}");
            }
        }

        private string ParseCommandFromTopic(string topic, string payload)
        {
            var relativeTopic = topic.Replace(_baseTopic, "");

            return relativeTopic switch
            {
                "lock" => $"Lock:{payload}",
                "action" => payload,
                "unlock" => "Unlock",
                "media/mute/set" => $"VolumeMute:{payload}",
                "media/volume/set" => $"VolumeSet:{payload}",
                "media/pause" => "MediaPause",
                "media/next" => "MediaNext",
                "media/prev" => "MediaPrev",
                _ => null
            };
        }

        /// <summary>
        /// Вспомогательный метод для отправки данных только при их изменении.
        /// </summary>
        private async Task PublishIfChangedAsync(string topic, string payload)
        {
            if (!_isConnected || _mqttClient == null) return;

            // Проверяем, отправляли ли мы уже такое значение в этот топик
            if (_lastPublishedValues.TryGetValue(topic, out var lastValue) && lastValue == payload)
            {
                // Значение не изменилось, пропускаем отправку
                return;
            }

            try
            {
                var message = new MqttApplicationMessageBuilder()
                    .WithTopic(topic)
                    .WithPayload(payload)
                    .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
                    .WithRetainFlag()
                    .Build();

                await _mqttClient.PublishAsync(message);

                // Обновляем значение в кэше только после успешной отправки
                _lastPublishedValues[topic] = payload;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MQTT Publish Error to {topic}: {ex.Message}");
            }
        }

        public async Task PublishStatus(string status)
        {
            await PublishIfChangedAsync($"{_baseTopic}status", status);
        }

        public async Task PublishSystemInfo()
        {
            var info = new
            {
                machine = Environment.MachineName,
                version = Application.ProductVersion.Split("+")[0],
                ip = Server.GetLocalIPv4()
            };

            var payload = JsonConvert.SerializeObject(info);
            await PublishIfChangedAsync($"{_baseTopic}system/info", payload);
        }

        public async Task PublishMediaInfo(Multimedia media)
        {
            try
            {
                var serializerSettings = new JsonSerializerSettings
                {
                    NullValueHandling = NullValueHandling.Ignore,
                    ContractResolver = new DefaultContractResolver()
                    {
                        NamingStrategy = new SnakeCaseNamingStrategy() { OverrideSpecifiedNames = true, ProcessDictionaryKeys = true }
                    },
                    Formatting = Formatting.Indented
                };

                // Отдельно проверяем и пушим громкость
                await PublishIfChangedAsync($"{_baseTopic}media/volume", media.Volume.ToString());

                // Отдельно проверяем и пушим статус Mute
                await PublishIfChangedAsync($"{_baseTopic}media/mute", media.MuteState.ToString().ToLower());

                // Отдельно проверяем и пушим информацию о треке
                var playbackPayload = JsonConvert.SerializeObject(media.PlaybackInfo, serializerSettings);
                await PublishIfChangedAsync($"{_baseTopic}media/playback", playbackPayload);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MQTT Publish Media Info Error: {ex.Message}");
            }
        }
    }
}