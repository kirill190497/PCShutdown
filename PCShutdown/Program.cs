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
            var remote = JObject.Parse("{}");
            var remoteVersion = new Version();
            try
            {
                remote = Request.GetJSON(url);
                if (remote["tag_name"] != null)
                {
                    remoteVersion = new Version(remote["tag_name"].ToString());

                }
            }
           
            catch 
            {
                remoteVersion = new Version(Application.ProductVersion.Split("+")[0]);
            }

            var localVersion = new Version(Application.ProductVersion.Split("+")[0]);
           
           

            // {major}.{minor}.{patch}
            // 1.1.0 - 1.0.2

            


            if (localVersion.CompareTo(remoteVersion) < 0)
            {
                DialogResult res;
                if (Cfg.DarkMode)
                {
                    res = Messenger.MessageBox("New update available! Download now?\nChangelog:\n" + remote["body"], "PCShutdown: Update available", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                }
                else
                {
                    res = MessageBox.Show("New update available! Download now?\nChangelog:\n" + remote["body"], "PCShutdown: Update available", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                }
                 
                if (res == DialogResult.Yes)
                {
                    
                    Process.Start(Path.Combine(Cfg.WorkPath, "Updater.exe"), Cfg.WorkPath + " --force");
                }
            }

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
