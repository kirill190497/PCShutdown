using PCShutdown.Classes.DarkMode;
using PCShutdown.Forms;
using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PCShutdown.Classes
{
    internal class FormsManager
    {

        public class Form
        {
            public string Name { get; private set; }
            public System.Windows.Forms.Form Instance { get; private set; }

            public Form(string name, System.Windows.Forms.Form instance)
            {
                Name = name;
                Instance = instance;
            }

            public void UpdateInstance(System.Windows.Forms.Form instance)
            {
                Instance = instance;
            }
        }



        private List<Form> Forms { get; set; }

        public FormsManager()
        {
            Forms = new List<Form>();
        }



        public List<Form> GetForms()
        {
            return Forms;
        }

        public List<string> GetFormsNames()
        {
            List<string> names = new();

            foreach (Form form in Forms) 
            {
                names.Add(form.Name);
            }

            return names;
        }

        public bool IsFormOpen(Type formType)
        {
            Form find = Forms.Find(x => x.Name == formType.Name);
            if (find == null || find.Instance == null)
                return false;

            try
            {
                return !find.Instance.IsDisposed && find.Instance.Visible;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }


        public void ShowForm(Type FormType, params object[] args)
        {
            // Forms must be constructed on the UI thread. The lock screen in
            // particular installs a keyboard hook and a guard timer tied to the
            // window's message loop, so creating it on the watchdog thread would
            // leave the guard inactive.
            Action show = () =>
            {
                Form find = Forms.Find(x => x.Name == FormType.Name);
                if (args.Length != 0 && find != null)
                {
                    if (!find.Instance.IsDisposed)
                        find.Instance.Dispose();
                    Forms.Remove(find);
                    find = null;
                }

                System.Windows.Forms.Form instance;
                if (find != null)
                {
                    if (find.Instance.IsDisposed)
                    {
                        var replacement = CreateInstance(FormType);
                        find.UpdateInstance(replacement);
                    }
                    instance = find.Instance;
                }
                else
                {
                    instance = args.Length > 0
                        ? CreateInstance(FormType, args)
                        : CreateInstance(FormType);
                    Forms.Add(new Form(FormType.Name, instance));
                }

                bool isLockScreen = instance is ScreenLockerForm;
                if (!isLockScreen)
                {
                    instance.StartPosition = FormStartPosition.CenterScreen;
                    _ = new DarkModeCS(instance, true, false, Program.Cfg.DarkMode);
                }

                if (!instance.Visible)
                    instance.Show();
                instance.Activate();
            };

            if (ShutdownApp.GlobalForm.InvokeRequired)
                ShutdownApp.GlobalForm.Invoke((MethodInvoker)(() => show()));
            else
                show();
        }

        private static System.Windows.Forms.Form CreateInstance(Type FormType, object[] args = null)
        {
            return args != null && args.Length > 0
                ? (System.Windows.Forms.Form)Activator.CreateInstance(FormType, args)
                : (System.Windows.Forms.Form)Activator.CreateInstance(FormType);
        }

        public void CloseForm(Type FormType, params object[] args)
        {
            Form find = Forms.Find(x => x.Name == FormType.Name);
            if (find == null || find.Instance == null || find.Instance.IsDisposed)
                return;

            Action close = () =>
            {
                if (find.Instance.IsDisposed)
                    return;

                if (find.Instance is ScreenLockerForm locker)
                {
                    // A request from the authenticated web API is allowed to
                    // unlock without the desktop PIN.
                    locker.UnlockFromWeb();
                    return;
                }

                find.Instance.Close();
            };

            if (ShutdownApp.GlobalForm.InvokeRequired)
                ShutdownApp.GlobalForm.Invoke((MethodInvoker)(() => close()));
            else
                close();
        }
    }
}
