using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PCShutdown.Classes
{
    public class TelegramConfig
    {
        public string BotToken { get; set; } = "";
        public int Admin { get; set; }
    }

    public class HOMEdConfig
    {
        public string Prefix { get; set; } = "homed";
        public string Instance { get; set; } = "";
        public bool Discovery { get; set; }
    }

    public class MQTTConfig
    {
        public bool Enabled { get; set; }
        public string Server { get; set; } = "localhost";
        public int Port { get; set; } = 1883;
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public string BaseTopic { get; set; } = "pcshutdown";
        public bool UseTLS { get; set; }
        public HOMEdConfig HOMEd { get; set; } = new();
    }

    public class AppLaunchConfig
    {
        public string Id { get; set; } = NewId();
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public string Arguments { get; set; } = "";
        public string WorkingDirectory { get; set; } = "";
        public bool RunAsAdmin { get; set; }

        public static string NewId() => Guid.NewGuid().ToString("N")[..12];
    }

    public class Config
    {
        public int Delay { get; set; } = 15;
        public bool Autorun { get; set; }
        public string Password { get; set; } = "password";
        public bool UrlAcl { get; set; }
        public bool PasswordCheck { get; set; } = true;
        public string WorkPath { get; set; } = "";
        public string UnlockPin { get; set; } = "0000";
        public bool CheckMAC { get; set; }
        public string Language { get; set; } = "en";
        public TelegramConfig Telegram { get; set; } = new();
        public MQTTConfig MQTT { get; set; } = new();
        public int ServerPort { get; set; } = 8888;
        public List<AppLaunchConfig> Applications { get; set; } = new();
        public List<List<string>> TelegramMenu { get; set; }
        public bool AdvancedSettings { get; set; }
        public bool DarkMode { get; set; } = true;

        private static readonly object SaveLock = new();
        private static readonly string ConfigPath =
            System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath) ?? AppContext.BaseDirectory, "config.json");

        public static List<List<string>> CreateDefaultTelegramMenu()
        {
            return new List<List<string>>
            {
                new() { "MediaPause", "VolumeMute", "Screenshot" },
                new() { "Lock", "Unlock" },
                new() { "ShutdownPC", "RebootPC", "Sleep" },
                new() { "ScreenOff", "ScreenOn" }
            };
        }

        public static Config LoadConfig()
        {
            if (!File.Exists(ConfigPath))
            {
                Config config = new();
                config.Normalize();
                config.Save();
                return config;
            }

            return CheckConfig();
        }

        public static Config CheckConfig()
        {
            try
            {
                JObject root = JObject.Parse(File.ReadAllText(ConfigPath));
                bool migrated = false;

                // Very old versions stored these values at the root.
                if (root["Telegram"] == null &&
                    (root["TelegramBotToken"] != null || root["TelegramAdmin"] != null))
                {
                    root["Telegram"] = new JObject
                    {
                        ["BotToken"] = root.Value<string>("TelegramBotToken") ?? "",
                        ["Admin"] = root.Value<int?>("TelegramAdmin") ?? 0
                    };
                    migrated = true;
                }
                migrated |= root.Remove("TelegramBotToken");
                migrated |= root.Remove("TelegramAdmin");
                migrated |= root.Remove("AlexStarTVInputs");
                List<string> legacyTelegramApplicationIds =
                    ExtractLegacyTelegramApplicationIds(root, ref migrated);

                List<AppLaunchConfig> legacyApplications = new();
                if (root["AlexStar"] is JObject legacyAlice)
                {
                    legacyApplications = ExtractLegacyApplications(legacyAlice);
                    root.Remove("AlexStar");
                    migrated = true;
                }

                Config config = root.ToObject<Config>() ?? new Config();
                config.Normalize();

                foreach (AppLaunchConfig legacy in legacyApplications)
                {
                    bool alreadyPresent = config.Applications.Any(app =>
                        string.Equals(app.Path, legacy.Path, StringComparison.OrdinalIgnoreCase));
                    if (!alreadyPresent)
                    {
                        config.Applications.Add(legacy);
                        migrated = true;
                    }
                }

                // Version 1.2.0 had a separate "ShowInTelegram" flag. The
                // redesigned Telegram menu stores shortcuts as app:<id> tokens,
                // so preserve those selections by converting them to menu rows.
                foreach (string legacyId in legacyTelegramApplicationIds)
                {
                    AppLaunchConfig application = config.Applications.FirstOrDefault(app =>
                        string.Equals(app.Id, legacyId, StringComparison.OrdinalIgnoreCase));
                    if (application == null)
                        continue;
                    string token = "app:" + application.Id;
                    bool alreadyPresent = config.TelegramMenu.Any(row =>
                        row.Any(item => string.Equals(item, token, StringComparison.OrdinalIgnoreCase)));
                    if (!alreadyPresent)
                    {
                        AddTelegramMenuToken(config.TelegramMenu, token);
                        migrated = true;
                    }
                }

                if (migrated)
                {
                    TryBackupLegacyConfig();
                    config.Save();
                }

                return config;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Could not read config.json:\n" + ex.Message,
                    "PCShutdown: Config error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Environment.Exit(1);
                return new Config();
            }
        }

        private static List<AppLaunchConfig> ExtractLegacyApplications(JObject legacyAlice)
        {
            List<AppLaunchConfig> applications = new();
            if (legacyAlice["Channels"] is not JObject channels)
                return applications;

            foreach (JProperty channel in channels.Properties())
            {
                if (channel.Value is not JObject settings)
                    continue;

                string run = settings.Value<string>("run");
                if (string.IsNullOrWhiteSpace(run))
                    continue;

                string path = Environment.ExpandEnvironmentVariables(run.Trim().Trim('"'));
                // The Wargaming client's executable was renamed from
                // WorldOfTanks.exe to Tanki.exe. Keep old Alice channel entries
                // usable when the legacy file no longer exists.
                if (!File.Exists(path) &&
                    string.Equals(System.IO.Path.GetFileName(path), "WorldOfTanks.exe", StringComparison.OrdinalIgnoreCase))
                {
                    string renamedPath = System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(path) ?? "",
                        "Tanki.exe");
                    if (File.Exists(renamedPath))
                        path = renamedPath;
                }
                if (applications.Any(app => string.Equals(app.Path, path, StringComparison.OrdinalIgnoreCase)))
                    continue;

                string name = System.IO.Path.GetFileNameWithoutExtension(path.TrimEnd('\\', '/'));
                if (string.IsNullOrWhiteSpace(name))
                    name = "Application";
                name = name.Length > 32 ? name[..32] : name;

                applications.Add(new AppLaunchConfig
                {
                    Id = AppLaunchConfig.NewId(),
                    Name = MakeUniqueLegacyName(name, applications),
                    Path = path
                });
            }

            return applications;
        }

        private static List<string> ExtractLegacyTelegramApplicationIds(JObject root, ref bool migrated)
        {
            List<string> ids = new();
            if (root["Applications"] is not JArray applications)
                return ids;

            foreach (JObject application in applications.OfType<JObject>())
            {
                JProperty flag = application.Properties().FirstOrDefault(property =>
                    string.Equals(property.Name, "ShowInTelegram", StringComparison.OrdinalIgnoreCase));
                if (flag == null)
                    continue;

                if (flag.Value.Type == JTokenType.Boolean && flag.Value.Value<bool>())
                {
                    JProperty idProperty = application.Properties().FirstOrDefault(property =>
                        string.Equals(property.Name, "Id", StringComparison.OrdinalIgnoreCase));
                    string id = idProperty?.Value?.ToString();
                    if (!string.IsNullOrWhiteSpace(id))
                        ids.Add(id.Trim());
                }
                flag.Remove();
                migrated = true;
            }

            return ids;
        }

        private static void AddTelegramMenuToken(List<List<string>> menu, string token)
        {
            if (menu.Any(row => row.Any(item => string.Equals(item, token, StringComparison.OrdinalIgnoreCase))))
                return;

            List<string> lastRow = menu.LastOrDefault();
            if (lastRow != null && lastRow.Count < 3)
                lastRow.Add(token);
            else
                menu.Add(new List<string> { token });
        }

        private static string MakeUniqueLegacyName(string baseName, List<AppLaunchConfig> applications)
        {
            string name = baseName;
            int suffix = 2;
            while (applications.Any(app => string.Equals(app.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                string addition = " " + suffix;
                int length = Math.Min(baseName.Length, 32 - addition.Length);
                name = baseName[..Math.Max(0, length)] + addition;
                suffix++;
            }
            return name;
        }

        private static void TryBackupLegacyConfig()
        {
            try
            {
                string backupPath = ConfigPath + ".legacy.bak";
                if (!File.Exists(backupPath))
                    File.Copy(ConfigPath, backupPath);
            }
            catch
            {
                // A failed backup must not prevent the migration itself.
            }
        }

        private void Normalize()
        {
            if (Delay < 0)
                Delay = 15;
            if (ServerPort is < 1 or > 65535)
                ServerPort = 8888;
            if (string.IsNullOrWhiteSpace(Language))
                Language = "en";
            if (string.IsNullOrWhiteSpace(UnlockPin))
                UnlockPin = "0000";
            if (string.IsNullOrWhiteSpace(WorkPath))
                WorkPath = System.IO.Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            Password ??= "";
            WorkPath = WorkPath.Trim();
            UnlockPin = UnlockPin.Trim();
            Telegram ??= new TelegramConfig();
            Telegram.BotToken ??= "";
            MQTT ??= new MQTTConfig();
            MQTT.Server ??= "localhost";
            MQTT.Username ??= "";
            MQTT.Password ??= "";
            MQTT.BaseTopic ??= "pcshutdown";
            MQTT.HOMEd ??= new HOMEdConfig();
            MQTT.HOMEd.Prefix ??= "homed";
            MQTT.HOMEd.Instance ??= "";
            if (string.IsNullOrWhiteSpace(MQTT.HOMEd.Prefix))
                MQTT.HOMEd.Prefix = "homed";
            TelegramMenu ??= CreateDefaultTelegramMenu();
            TelegramMenu = TelegramMenu
                .Where(row => row != null)
                .Select(row => row.Where(item => !string.IsNullOrWhiteSpace(item)).Take(3).ToList())
                .Where(row => row.Count > 0)
                .ToList();

            Applications ??= new List<AppLaunchConfig>();
            HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
            for (int i = Applications.Count - 1; i >= 0; i--)
            {
                AppLaunchConfig application = Applications[i];
                if (application == null)
                {
                    Applications.RemoveAt(i);
                    continue;
                }

                application.Id = string.IsNullOrWhiteSpace(application.Id) || ids.Contains(application.Id)
                    ? AppLaunchConfig.NewId()
                    : application.Id.Trim();
                while (ids.Contains(application.Id))
                    application.Id = AppLaunchConfig.NewId();
                ids.Add(application.Id);

                application.Name = (application.Name ?? "").Trim();
                application.Path = (application.Path ?? "").Trim();
                application.Arguments ??= "";
                application.WorkingDirectory = (application.WorkingDirectory ?? "").Trim();
            }
        }

        public void Save()
        {
            lock (SaveLock)
            {
                string directory = System.IO.Path.GetDirectoryName(ConfigPath) ?? AppContext.BaseDirectory;
                Directory.CreateDirectory(directory);
                string temporaryPath = ConfigPath + ".tmp";
                string json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(temporaryPath, json, new UTF8Encoding(false));
                File.Move(temporaryPath, ConfigPath, true);
            }
        }
    }
}
