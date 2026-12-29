using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PCShutdown.Classes.MQTT
{
    /// <summary>
    /// Builds the retained device description consumed by the HOMEd Custom service.
    /// See https://wiki.homed.dev/custom/mqtt/ for the discovery topic and payload format.
    /// </summary>
    internal static class HomedDiscovery
    {
        internal const string DefaultRootTopic = "homed";

        internal static string GetDeviceId(string machineName)
        {
            var safeName = new StringBuilder();
            foreach (char symbol in (machineName ?? string.Empty).Trim().ToLowerInvariant())
            {
                if ((symbol >= 'a' && symbol <= 'z') || (symbol >= '0' && symbol <= '9'))
                {
                    safeName.Append(symbol);
                }
                else if (safeName.Length > 0 && safeName[^1] != '_')
                {
                    safeName.Append('_');
                }
            }

            string machine = safeName.ToString().Trim('_');
            return $"pcshutdown_{(machine.Length > 0 ? machine : "pc")}_mqtt";
        }

        internal static string GetDeviceName(string machineName)
        {
            string machine = (machineName ?? string.Empty).Trim();
            return machine.Length > 0 ? $"PCShutdown ({machine})" : "PCShutdown";
        }

        internal static string GetDiscoveryTopic(HOMEdConfig config, string machineName)
        {
            string root = CleanTopicPart(config?.Prefix, DefaultRootTopic, allowSlashes: true);
            string instance = CleanTopicPart(config?.Instance, string.Empty, allowSlashes: false);
            string deviceId = GetDeviceId(machineName);

            return instance.Length > 0
                ? $"{root}/custom/{instance}/{deviceId}"
                : $"{root}/custom/{deviceId}";
        }

        internal static string BuildPayload(
            HOMEdConfig config,
            string machineName,
            string appBaseTopic,
            string version,
            string language,
            IEnumerable<AppLaunchConfig> applications = null)
        {
            bool russian = string.Equals(language, "ru", StringComparison.OrdinalIgnoreCase);
            string Localize(string english, string russianText) => russian ? russianText : english;

            string prefix = string.IsNullOrWhiteSpace(appBaseTopic)
                ? "pcshutdown/"
                : appBaseTopic.TrimEnd('/') + "/";

            var exposes = new JArray();
            var options = new JObject();
            var bindings = new JObject();

            void AddOption(string name, JObject option)
            {
                exposes.Add(name);
                options[name] = option;
            }

            void AddBinding(string name, string inTopic, string inPattern, string outTopic, string outPattern)
            {
                var binding = new JObject();
                if (!string.IsNullOrEmpty(inTopic))
                {
                    binding["inTopic"] = inTopic;
                    if (!string.IsNullOrEmpty(inPattern))
                        binding["inPattern"] = inPattern;
                }
                if (!string.IsNullOrEmpty(outTopic))
                {
                    binding["outTopic"] = outTopic;
                    if (!string.IsNullOrEmpty(outPattern))
                        binding["outPattern"] = outPattern;
                }
                bindings[name] = binding;
            }

            string actionTopic = $"{prefix}action";

            AddOption("volume", new JObject
            {
                ["type"] = "number",
                ["title"] = Localize("Volume", "Громкость"),
                ["icon"] = "mdi:volume-high",
                ["control"] = true,
                ["min"] = 0,
                ["max"] = 100,
                ["step"] = 1,
                ["unit"] = "%"
            });
            AddBinding("volume",
                $"{prefix}media/volume", null,
                $"{prefix}media/volume/set", null);

            AddOption("mute", new JObject
            {
                ["type"] = "toggle",
                ["title"] = Localize("Mute", "Без звука"),
                ["icon"] = "mdi:volume-mute",
                ["control"] = true
            });
            AddBinding("mute",
                $"{prefix}media/mute", null,
                $"{prefix}media/mute/set", null);

            AddOption("action", new JObject
            {
                ["type"] = "select",
                ["title"] = Localize("Action", "Действие"),
                ["icon"] = "mdi:remote",
                ["control"] = true,
                ["enum"] = new JArray(
                    "Shutdown", "Reboot", "Sleep", "Hibernate", "Cancel",
                    "Lock", "Unlock", "ScreenOff", "ScreenOn", "Screenshot",
                    "MediaPrev", "MediaPause", "MediaNext", "VolumeMute")
            });
            AddBinding("action", null, null, actionTopic, "{{value}}");

            AddOption("mediaControl", new JObject
            {
                ["type"] = "select",
                ["title"] = Localize("Media", "Медиа"),
                ["icon"] = "mdi:play-circle-outline",
                ["control"] = true,
                ["enum"] = new JArray("MediaPrev", "MediaPause", "MediaNext")
            });
            AddBinding("mediaControl", null, null, actionTopic, "{{value}}");

            string playbackTopic = $"{prefix}media/playback";
            AddOption("playbackTitle", new JObject
            {
                ["type"] = "sensor",
                ["title"] = Localize("Track", "Композиция"),
                ["icon"] = "mdi:music-note"
            });
            AddBinding("playbackTitle",
                playbackTopic, "{{ json.title if json.title is defined else _NULL_ }}",
                null, null);

            AddOption("playbackArtist", new JObject
            {
                ["type"] = "sensor",
                ["title"] = Localize("Artist", "Исполнитель"),
                ["icon"] = "mdi:account-music"
            });
            AddBinding("playbackArtist",
                playbackTopic, "{{ json.artist if json.artist is defined else _NULL_ }}",
                null, null);

            AddOption("playbackState", new JObject
            {
                ["type"] = "sensor",
                ["title"] = Localize("Playback state", "Состояние воспроизведения"),
                ["icon"] = "mdi:play-pause"
            });
            AddBinding("playbackState",
                playbackTopic, "{{ json.state if json.state is defined else _NULL_ }}",
                null, null);

            AddOption("ipAddress", new JObject
            {
                ["type"] = "sensor",
                ["title"] = Localize("IP address", "IP-адрес"),
                ["icon"] = "mdi:ip-network"
            });
            AddBinding("ipAddress",
                $"{prefix}system/info", "{{ json.ip }}",
                null, null);

            AddOption("shutdown", new JObject
            {
                ["type"] = "button",
                ["title"] = Localize("Shut down", "Выключить"),
                ["icon"] = "mdi:power",
                ["control"] = true
            });
            AddBinding("shutdown", null, null, actionTopic, "Shutdown");

            AddOption("reboot", new JObject
            {
                ["type"] = "button",
                ["title"] = Localize("Reboot", "Перезагрузить"),
                ["icon"] = "mdi:restart",
                ["control"] = true
            });
            AddBinding("reboot", null, null, actionTopic, "Reboot");

            AddOption("sleep", new JObject
            {
                ["type"] = "button",
                ["title"] = Localize("Sleep", "Спящий режим"),
                ["icon"] = "mdi:sleep",
                ["control"] = true
            });
            AddBinding("sleep", null, null, actionTopic, "Sleep");

            int applicationNumber = 1;
            foreach (AppLaunchConfig application in (applications ?? Array.Empty<AppLaunchConfig>())
                .Where(app => app != null &&
                    !string.IsNullOrWhiteSpace(app.Id) &&
                    !string.IsNullOrWhiteSpace(app.Name) &&
                    !string.IsNullOrWhiteSpace(app.Path)))
            {
                string optionName = $"app{applicationNumber++}";
                AddOption(optionName, new JObject
                {
                    ["type"] = "button",
                    ["title"] = application.Name.Trim(),
                    ["icon"] = "mdi:application",
                    ["control"] = true
                });
                AddBinding(optionName, null, null, actionTopic, $"RunApp:{application.Id}");
            }

            var payload = new JObject
            {
                ["name"] = GetDeviceName(machineName),
                ["note"] = $"Auto-discovered by PCShutdown {version}",
                ["active"] = true,
                ["real"] = true,
                // Keep HOMEd-only by default: forwarding to Home Assistant/cloud
                // can be enabled later for the device in the HOMEd Web UI.
                ["discovery"] = false,
                ["cloud"] = false,
                ["availabilityTopic"] = $"{prefix}status",
                ["exposes"] = exposes,
                ["options"] = options,
                ["bindings"] = bindings
            };

            return payload.ToString(Formatting.None);
        }

        private static string CleanTopicPart(string value, string fallback, bool allowSlashes)
        {
            if (string.IsNullOrWhiteSpace(value))
                return fallback;

            var result = new StringBuilder();
            foreach (char symbol in value.Trim())
            {
                if (symbol == '#' || symbol == '+' || (!allowSlashes && symbol == '/'))
                    continue;
                if (allowSlashes && symbol == '/' && (result.Length == 0 || result[^1] == '/'))
                    continue;
                result.Append(symbol);
            }

            string cleaned = result.ToString().Trim('/');
            return cleaned.Length > 0 ? cleaned : fallback;
        }
    }
}
