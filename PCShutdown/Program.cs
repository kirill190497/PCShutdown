using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PCShutdown.Classes;
using PCShutdown.Classes.DarkMode;
using PCShutdown.Properties;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WindowsFirewallHelper;
using WinHttpServerApi;
using static System.Net.WebRequestMethods;

namespace PCShutdown
{
    static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        /// 

        public static Config Cfg = Config.LoadConfig();


        static void CheckFirewallRules()
        {
            var permissions = new UrlPermissions(WellKnownSidType.AuthenticatedUserSid);
            bool http_success = false;
            bool firewall_success = false;
            try
            {
                
                using (var api = new UrlAclManager())
                {
                    var lst = api.QueryUrls();
                    var c = lst.Find((x) => x.Url == "http://+:" + Server.localPort.ToString() + "/");
                    if (c != null) {
                        //MessageBox.Show(c.Url);
                        http_success = true;
                    }
                    else
                    {

                        api.AddUrl("http://+:" + Server.localPort.ToString() + "/", permissions, false);
                        http_success = true;

                    }

                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == (int)WinHttpServerApi.Win32ErrorCode.ERROR_ACCESS_DENIED)
            {
                
                DialogResult restart = MessageBox.Show("First, you need to run the program with administrator privileges to add firewall exceptions.", "",MessageBoxButtons.YesNo);
                if (restart == DialogResult.Yes)
                {
                    Restart(true);
                }
                else if (restart == DialogResult.No) Environment.Exit(0);
                //Restart(true);
            }
            catch (Win32Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
            var rules = FirewallManager.Instance.Rules.ToList().FindAll((x) => x.Name == "PCShutdown");
            if (rules.Count > 0)
            {
                firewall_success = true;
            }
            else
            {
                try
                {


                    var profiles = FirewallProfiles.Domain | FirewallProfiles.Private | FirewallProfiles.Public;
                    var rule = FirewallManager.Instance.CreateApplicationRule(profiles, "PCShutdown", FirewallAction.Allow, "System", FirewallProtocol.TCP);
                    rule.LocalPorts = new ushort[] { (ushort)Server.localPort };
                    rule.Direction = FirewallDirection.Inbound;
                    FirewallManager.Instance.Rules.Add(rule);

                    firewall_success = true;
                }
                catch (UnauthorizedAccessException)
                {
                    DialogResult restart = MessageBox.Show("First, you need to run the program with administrator privileges to add firewall exceptions.", "", MessageBoxButtons.YesNo);
                    if (restart == DialogResult.Yes)
                    {
                        Restart(true);
                    }
                    else if (restart == DialogResult.No) Environment.Exit(0);
                }
            }
            
            Cfg.UrlAcl = (http_success && firewall_success);
            Cfg.Save();
        }


        static void CheckUpdates()
        {
            var url = @"https://api.github.com/repos/kirill190497/PCShutdown/releases/latest";
            try
            {
                if (!TryParseVersion(Application.ProductVersion, out Version localVersion))
                    return;

                JObject remote = Request.GetJSON(url);
                if (remote["draft"]?.Value<bool>() == true || remote["prerelease"]?.Value<bool>() == true)
                    return;
                if (!TryParseVersion(remote["tag_name"]?.ToString(), out Version remoteVersion) ||
                    localVersion.CompareTo(remoteVersion) >= 0)
                    return;

                JArray assets = remote["assets"] as JArray;
                bool hasUpdatePackage = assets?.Any(a =>
                    string.Equals(a["name"]?.ToString(), "PCShutdown.zip", StringComparison.OrdinalIgnoreCase)) == true;
                if (!hasUpdatePackage)
                {
                    Debug.WriteLine($"Update {remoteVersion} has no PCShutdown.zip asset.");
                    return;
                }

                string changelog = remote["body"]?.ToString() ?? string.Empty;
                string message = "New update available! Download now?\nChangelog:\n" + changelog;
                DialogResult res = Cfg.DarkMode
                    ? Messenger.MessageBox(message, "PCShutdown: Update available", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                    : MessageBox.Show(message, "PCShutdown: Update available", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                if (res != DialogResult.Yes)
                    return;

                string installDir = Path.GetFullPath(Path.GetDirectoryName(Application.ExecutablePath) ?? AppContext.BaseDirectory);
                string updater = Path.Combine(installDir, "Updater.exe");
                if (!System.IO.File.Exists(updater))
                {
                    MessageBox.Show("Updater.exe was not found in the application folder.", "PCShutdown: Update error",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                try
                {
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = updater,
                        WorkingDirectory = installDir,
                        UseShellExecute = false
                    };
                    // The directory is intentionally the first argument: Updater 1.0.1
                    // only understands "<directory> --force", so a partial manual update
                    // (new PCShutdown.exe + old Updater.exe) still works.
                    startInfo.ArgumentList.Add(installDir);
                    startInfo.ArgumentList.Add("--force");
                    startInfo.ArgumentList.Add("--pid");
                    startInfo.ArgumentList.Add(Environment.ProcessId.ToString());

                    Process updaterProcess = Process.Start(startInfo);
                    if (updaterProcess == null)
                        throw new InvalidOperationException("The updater process was not started.");
                    updaterProcess.Dispose();

                    // The updater waits for this process before replacing PCShutdown.exe.
                    Environment.Exit(0);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not start Updater.exe:\n" + ex.Message, "PCShutdown: Update error",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                // An unavailable GitHub API, rate limit or offline PC must not prevent startup.
                Debug.WriteLine($"Update check failed: {ex.Message}");
            }
        }

        private static bool TryParseVersion(string value, out Version version)
        {
            version = new Version(0, 0, 0, 0);
            if (string.IsNullOrWhiteSpace(value))
                return false;

            string normalized = value.Trim();
            if (normalized.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                normalized = normalized[1..];
            int metadata = normalized.IndexOf('+');
            if (metadata >= 0)
                normalized = normalized[..metadata];

            return Version.TryParse(normalized, out version);
        }

        public static void Restart(bool asAdmin = false)
        {
            ProcessStartInfo startInfo = default;
            startInfo = new(Application.ExecutablePath)
            {
                UseShellExecute = true,
                FileName = Application.ExecutablePath,
            };
            if (asAdmin)
            {
                startInfo.Verb = "runas";
            }
            //MessageBox.Show(startInfo.Verb);
            Process.Start(startInfo);
            Environment.Exit(0);
        }

        [STAThread]
        static void Main(string[] args)
        {
                       
            CheckUpdates();
#if !DEBUG
            UrlProtocol.Register();
            if (args.Length != 0)
            {
                UrlProtocol.ParseUrl(args[0]);
            }
#endif
            Application.ThreadException +=
                new ThreadExceptionEventHandler(Application_ThreadException);
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            //Application.SetCompatibleTextRenderingDefault(true);
            CheckFirewallRules();
            
            if (Cfg.UrlAcl)
            {


                ShutdownApp app = new();
                app.Start();
               
                Application.Run();

                // Publish the retained offline status and close the MQTT connection
                // cleanly. A graceful disconnect does not cause the broker to send LWT.
                try
                {
                    Task.Run(() => ShutdownApp.StopMqttAsync()).Wait(TimeSpan.FromSeconds(8));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"MQTT shutdown error: {ex.Message}");
                }
            }
        }

        static void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
        {
            Exception exception = e.Exception;
            

            //string body = message + "\n" + stacktrace + "\n" + source;

            var json = JsonConvert.SerializeObject(exception, Formatting.Indented);
            Messenger.MessageBox(json);
            System.IO.File.WriteAllText(Path.Combine(Application.ExecutablePath, "error.log"), json);

            //File.AppendAllText(Path.Combine(Cfg.WorkPath, @"crash.log"), json + Environment.NewLine);



        }

    }

}
