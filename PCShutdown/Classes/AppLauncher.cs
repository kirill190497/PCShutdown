using PCShutdown.Classes.TelegramBot;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

namespace PCShutdown.Classes
{
    /// <summary>
    /// Resolves configured applications and starts them without a command shell.
    /// All callers (HTTP, MQTT/HOMEd and Telegram) share this validation path.
    /// </summary>
    public static class AppLauncher
    {
        private static Strings S => ShutdownApp.Translation.Lang.Strings;

        public static IReadOnlyList<AppLaunchConfig> GetApplications()
        {
            return ShutdownApp.Cfg.Applications?.Where(app => app != null).ToList()
                ?? new List<AppLaunchConfig>();
        }

        public static bool TryFind(string identifier, out AppLaunchConfig application)
        {
            application = null;
            string key = (identifier ?? "").Trim();
            if (key.Length == 0)
                return false;

            IReadOnlyList<AppLaunchConfig> applications = GetApplications();
            application = applications.FirstOrDefault(app =>
                string.Equals(app.Id, key, StringComparison.OrdinalIgnoreCase));
            if (application == null)
            {
                application = applications.FirstOrDefault(app =>
                    string.Equals((app.Name ?? "").Trim(), key, StringComparison.OrdinalIgnoreCase));
            }
            return application != null;
        }

        public static bool TryGetById(string id, out AppLaunchConfig application)
        {
            application = null;
            string key = (id ?? "").Trim();
            if (key.Length == 0)
                return false;
            application = GetApplications().FirstOrDefault(app =>
                string.Equals(app.Id, key, StringComparison.OrdinalIgnoreCase));
            return application != null;
        }

        public static AppLaunchConfig FindTelegramShortcut(string text)
        {
            string name = (text ?? "").Trim();
            if (name.Length == 0)
                return null;
            return GetApplications().FirstOrDefault(app =>
                string.Equals((app.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase));
        }

        public static bool IsTelegramReservedName(string name, out string reservedFor)
        {
            reservedFor = null;
            string candidate = (name ?? "").Trim();
            if (candidate.Length == 0)
                return false;

            foreach (string command in ShutdownTelegramBot.SupportedCommands)
            {
                string translated = ShutdownTask.GetTranslatedTypeName(command);
                string enumName = command;
                if (string.Equals(candidate, translated, StringComparison.OrdinalIgnoreCase))
                {
                    reservedFor = translated;
                    return true;
                }
                if (string.Equals(candidate, enumName, StringComparison.OrdinalIgnoreCase))
                {
                    reservedFor = translated;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Returns a localized validation error, or null when the application can be saved.</summary>
        public static string ValidateForSave(AppLaunchConfig application, IReadOnlyList<AppLaunchConfig> allApplications)
        {
            if (application == null)
                return S.ApplicationNameRequired;

            string name = (application.Name ?? "").Trim();
            if (name.Length == 0)
                return S.ApplicationNameRequired;
            if (name.Length > 32)
                return S.ApplicationNameTooLong;
            if (name.StartsWith("/", StringComparison.Ordinal) || name.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0)
                return S.ApplicationNameInvalid;

            foreach (AppLaunchConfig other in allApplications ?? Array.Empty<AppLaunchConfig>())
            {
                if (other == null || ReferenceEquals(other, application))
                    continue;
                if (string.Equals((other.Name ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase))
                    return string.Format(S.ApplicationNameDuplicate, name);
            }

            string path = (application.Path ?? "").Trim();
            if (path.Length == 0)
                return S.ApplicationPathRequired;
            path = Environment.ExpandEnvironmentVariables(path);
            if (!System.IO.Path.IsPathFullyQualified(path))
                return S.ApplicationPathInvalid;
            if (!System.IO.File.Exists(path))
                return string.Format(S.ApplicationPathNotFound, path);

            string workingDirectory = (application.WorkingDirectory ?? "").Trim();
            if (workingDirectory.Length > 0)
            {
                workingDirectory = Environment.ExpandEnvironmentVariables(workingDirectory);
                if (!System.IO.Path.IsPathFullyQualified(workingDirectory))
                    return S.ApplicationWorkingDirectoryInvalid;
                if (!System.IO.Directory.Exists(workingDirectory))
                    return string.Format(S.ApplicationWorkingDirectoryNotFound, workingDirectory);
            }

            return null;
        }

        public static void Launch(string identifier)
        {
            if (!TryFind(identifier, out AppLaunchConfig application))
                throw new InvalidOperationException(S.AppNotFound);
            Launch(application);
        }

        public static void Launch(AppLaunchConfig application)
        {
            if (application == null)
                throw new InvalidOperationException(S.AppNotFound);

            string path = (application.Path ?? "").Trim();
            if (path.Length == 0)
                throw new InvalidOperationException(S.ApplicationPathRequired);
            path = Environment.ExpandEnvironmentVariables(path);
            if (!System.IO.Path.IsPathFullyQualified(path))
                throw new InvalidOperationException(S.ApplicationPathInvalid);
            if (!System.IO.File.Exists(path))
                throw new InvalidOperationException(string.Format(S.ApplicationPathNotFound, path));

            string workingDirectory = (application.WorkingDirectory ?? "").Trim();
            if (workingDirectory.Length > 0)
            {
                workingDirectory = Environment.ExpandEnvironmentVariables(workingDirectory);
                if (!System.IO.Path.IsPathFullyQualified(workingDirectory))
                    throw new InvalidOperationException(S.ApplicationWorkingDirectoryInvalid);
                if (!System.IO.Directory.Exists(workingDirectory))
                    throw new InvalidOperationException(string.Format(S.ApplicationWorkingDirectoryNotFound, workingDirectory));
            }
            else
            {
                workingDirectory = System.IO.Path.GetDirectoryName(path) ?? "";
            }

            ProcessStartInfo startInfo = new()
            {
                FileName = path,
                WorkingDirectory = workingDirectory,
                UseShellExecute = true
            };
            if (!string.IsNullOrWhiteSpace(application.Arguments))
                startInfo.Arguments = Environment.ExpandEnvironmentVariables(application.Arguments);
            if (application.RunAsAdmin)
                startInfo.Verb = "runas";

            try
            {
                using Process process = Process.Start(startInfo);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new InvalidOperationException(S.AppLaunchCanceled, ex);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(S.AppLaunchFailed + ": " + ex.Message, ex);
            }
        }
    }
}
