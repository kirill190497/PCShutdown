using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Updater
{
    internal static class Program
    {
        private const string LatestReleaseUrl = "https://api.github.com/repos/kirill190497/PCShutdown/releases/latest";
        private const string PackageName = "PCShutdown.zip";
        private const string AppFileName = "PCShutdown.exe";
        private const string UpdaterFileName = "Updater.exe";
        private const string AppProcessName = "PCShutdown";
        private const string WorkDirectoryName = ".update";

        // Releases made by the rewritten updater contain this version (or newer)
        // of Updater.exe. Older archives must not replace the self-update helper.
        private static readonly Version SelfUpdateProtocolVersion = new(1, 2, 0);
        private static readonly object LogLock = new();

        private static string? _installDirectory;
        private static string? _logPath;
        private static bool _launchApplication = true;
        private static int? _requestedApplicationPid;
        private static FileStream? _updateLock;

        private sealed record UpdaterOptions(string InstallDirectory, int? ProcessId, bool LaunchAfterUpdate);
        private sealed record ReleaseInfo(string Tag, string Name, long Size, string DownloadUrl, string? Digest);

        private static async Task<int> Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
                // Console output encoding is not important for the update itself.
            }

            try
            {
                if (args.Any(x => string.Equals(x, "--help", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(x, "-h", StringComparison.OrdinalIgnoreCase)))
                {
                    PrintUsage();
                    return 0;
                }

                if (args.Length > 0 && string.Equals(args[0], "--finish", StringComparison.OrdinalIgnoreCase))
                    return await FinishUpdateAsync(args).ConfigureAwait(false);

                UpdaterOptions options = ParseOptions(args);
                _launchApplication = options.LaunchAfterUpdate;
                _requestedApplicationPid = options.ProcessId;
                Initialize(options.InstallDirectory);
                Log($"PCShutdown Updater {GetCurrentVersion()} started. Target: {options.InstallDirectory}");
                return await UpdateAsync(options).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogError(ex.ToString());
                RecoverApplication();
                return 1;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("PCShutdown Updater");
            Console.WriteLine("Downloads the latest published PCShutdown release from GitHub and installs it.");
            Console.WriteLine();
            Console.WriteLine("Usage:");
            Console.WriteLine("  Updater.exe [directory] [--force]");
            Console.WriteLine("  Updater.exe --directory <directory> [--pid <process-id>]");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  --directory <path>  Installation folder (default: folder containing Updater.exe).");
            Console.WriteLine("  --pid <id>          PCShutdown process that is exiting before the update.");
            Console.WriteLine("  --no-launch         Install the update but do not start PCShutdown automatically.");
            Console.WriteLine("  --force             Accepted for compatibility; the latest release is always downloaded.");
            Console.WriteLine("  --help              Show this help.");
        }

        private static UpdaterOptions ParseOptions(string[] args)
        {
            string? directory = null;
            int? processId = null;
            bool launchAfterUpdate = true;

            for (int i = 0; i < args.Length; i++)
            {
                string argument = args[i];
                switch (argument.ToLowerInvariant())
                {
                    case "--directory":
                    case "-d":
                        directory = RequireValue(args, ref i, argument);
                        break;

                    case "--pid":
                        string pidText = RequireValue(args, ref i, argument);
                        if (!int.TryParse(pidText, out int pid) || pid <= 0)
                            throw new ArgumentException($"Invalid process id: {pidText}");
                        processId = pid;
                        break;

                    case "--force":
                        // Kept for compatibility with older PCShutdown builds.
                        break;

                    case "--no-launch":
                        launchAfterUpdate = false;
                        break;

                    default:
                        if (argument.StartsWith('-'))
                            throw new ArgumentException($"Unknown option: {argument}");
                        if (directory != null)
                            throw new ArgumentException($"Unexpected argument: {argument}");
                        directory = argument;
                        break;
                }
            }

            directory ??= AppContext.BaseDirectory;
            string installDirectory = NormalizeDirectory(directory);
            if (!Directory.Exists(installDirectory))
                throw new DirectoryNotFoundException($"Installation folder not found: {installDirectory}");
            if (!File.Exists(Path.Combine(installDirectory, AppFileName)))
                throw new FileNotFoundException($"PCShutdown.exe was not found in {installDirectory}");

            return new UpdaterOptions(installDirectory, processId, launchAfterUpdate);
        }

        private static string RequireValue(string[] args, ref int index, string option)
        {
            if (index + 1 >= args.Length)
                throw new ArgumentException($"Missing value for {option}");
            return args[++index];
        }

        private static void Initialize(string installDirectory)
        {
            _installDirectory = NormalizeDirectory(installDirectory);
            _logPath = Path.Combine(_installDirectory, "updater.log");
        }

        private static async Task<int> UpdateAsync(UpdaterOptions options)
        {
            string installDirectory = options.InstallDirectory;
            string workDirectory = Path.Combine(installDirectory, WorkDirectoryName);
            Directory.CreateDirectory(workDirectory);
            if (!TryAcquireUpdateLock(workDirectory, TimeSpan.Zero))
            {
                LogError("Another Updater instance is already updating this installation.");
                return 1;
            }
            CleanupOldTempFiles(workDirectory);

            string sessionDirectory = Path.Combine(workDirectory, $"session-{Guid.NewGuid():N}");
            string downloadDirectory = Path.Combine(sessionDirectory, "download");
            string stagingDirectory = Path.Combine(sessionDirectory, "extract");
            string archivePath = Path.Combine(downloadDirectory, PackageName);
            bool handedOffToFinisher = false;

            try
            {
                Directory.CreateDirectory(downloadDirectory);

                ReleaseInfo release = await GetLatestReleaseAsync().ConfigureAwait(false);
                Log($"Latest published release: {release.Tag} ({release.Name}, {release.Size} bytes)");

                await DownloadWithRetriesAsync(release, archivePath).ConfigureAwait(false);
                ExtractAndValidate(archivePath, stagingDirectory);
                Log("Update package verified and extracted.");

                StopRunningApplication(installDirectory, options.ProcessId);
                if (HasRunningApplicationIn(installDirectory))
                    throw new IOException(
                        "PCShutdown is still running from the installation folder or its process could not be inspected. " +
                        "Close it and run the update again.");
                Log("PCShutdown stopped.");

                string backupDirectory = Path.Combine(installDirectory, "old");
                ResetBackupDirectory(backupDirectory);
                ApplyFiles(stagingDirectory, installDirectory, backupDirectory, includeUpdater: false);
                Log("Application files updated. config.json and user files were preserved.");

                string stagedUpdater = Path.Combine(stagingDirectory, UpdaterFileName);
                if (CanReplaceRunningUpdater(stagedUpdater))
                {
                    handedOffToFinisher = TryStartFinisher(installDirectory, sessionDirectory, options.LaunchAfterUpdate);
                    if (!handedOffToFinisher)
                        Log("Could not start the updater replacement helper. The installed Updater.exe is kept as is.");
                }
                else
                {
                    Log("Updater.exe was kept unchanged (archive updater is older than 1.2.0 or this is not a single-file build).");
                }

                if (!handedOffToFinisher)
                {
                    TryDeleteDirectory(sessionDirectory);
                    if (options.LaunchAfterUpdate)
                        LaunchApplication(installDirectory);
                    else
                        Log("Update installed; application launch skipped (--no-launch).");
                }

                return 0;
            }
            catch (Exception ex)
            {
                LogError(ex.ToString());
                if (!handedOffToFinisher)
                {
                    TryDeleteDirectory(sessionDirectory);
                    RecoverApplication();
                }
                return 1;
            }
        }

        private static async Task<ReleaseInfo> GetLatestReleaseAsync()
        {
            Exception? lastError = null;

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    using HttpClient client = CreateHttpClient(TimeSpan.FromSeconds(30));
                    using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
                    request.Headers.Accept.ParseAdd("application/vnd.github+json");
                    request.Headers.UserAgent.ParseAdd($"PCShutdown-Updater/{GetCurrentVersion()}");
                    request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

                    using HttpResponseMessage response = await client
                        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
                        .ConfigureAwait(false);
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                    if (!response.IsSuccessStatusCode)
                    {
                        string details = body.Length > 300 ? body[..300] : body;
                        throw new HttpRequestException(
                            $"GitHub API returned {(int)response.StatusCode} {response.ReasonPhrase}. {details}",
                            null,
                            response.StatusCode);
                    }

                    return ParseRelease(body);
                }
                catch (Exception ex) when (attempt < 3 && IsTransientNetworkError(ex))
                {
                    lastError = ex;
                    Log($"Release lookup attempt {attempt} failed: {ex.Message}. Retrying...");
                    await Task.Delay(TimeSpan.FromSeconds(attempt)).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"Could not get the latest release information: {ex.Message}", ex);
                }
            }

            throw new InvalidOperationException("Could not get the latest release information.", lastError);
        }

        private static bool IsTransientNetworkError(Exception ex)
        {
            if (ex is TaskCanceledException or TimeoutException or IOException)
                return true;
            if (ex is HttpRequestException http)
                return http.StatusCode == null || (int)http.StatusCode >= 500 || http.StatusCode == HttpStatusCode.TooManyRequests;
            return false;
        }

        private static ReleaseInfo ParseRelease(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("GitHub returned an unexpected release description.");

            string tag = root.TryGetProperty("tag_name", out JsonElement tagElement)
                ? tagElement.GetString() ?? string.Empty
                : string.Empty;
            if (tag.Length == 0)
                throw new InvalidDataException("The latest GitHub release has no tag name.");

            if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"The latest release ({tag}) has no downloadable assets.");

            JsonElement? package = null;
            foreach (JsonElement asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out JsonElement nameElement)
                    ? nameElement.GetString()
                    : null;
                if (string.Equals(name, PackageName, StringComparison.OrdinalIgnoreCase))
                {
                    package = asset;
                    break;
                }
            }

            if (package is null)
                throw new InvalidDataException($"The latest release ({tag}) does not contain {PackageName}.");

            JsonElement selected = package.Value;
            string downloadUrl = selected.TryGetProperty("browser_download_url", out JsonElement urlElement)
                ? urlElement.GetString() ?? string.Empty
                : string.Empty;
            if (downloadUrl.Length == 0)
                throw new InvalidDataException($"The {PackageName} asset has no download URL.");

            long size = selected.TryGetProperty("size", out JsonElement sizeElement) && sizeElement.TryGetInt64(out long length)
                ? length
                : 0;
            if (size <= 0)
                throw new InvalidDataException($"GitHub reports an invalid size for {PackageName}.");
            string? digest = selected.TryGetProperty("digest", out JsonElement digestElement) &&
                             digestElement.ValueKind == JsonValueKind.String
                ? digestElement.GetString()
                : null;
            if (!TryGetSha256(digest, out _))
                throw new InvalidDataException(
                    $"The latest release ({tag}) does not provide a valid SHA-256 digest for {PackageName}.");

            string nameValue = selected.TryGetProperty("name", out JsonElement assetName)
                ? assetName.GetString() ?? PackageName
                : PackageName;

            return new ReleaseInfo(tag, nameValue, size, downloadUrl, digest);
        }

        private static HttpClient CreateHttpClient(TimeSpan timeout)
        {
            var handler = new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 10
            };
            var client = new HttpClient(handler)
            {
                Timeout = timeout
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"PCShutdown-Updater/{GetCurrentVersion()}");
            return client;
        }

        private static async Task DownloadWithRetriesAsync(ReleaseInfo release, string destination)
        {
            Exception? lastError = null;

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    await DownloadAsync(release, destination).ConfigureAwait(false);
                    return;
                }
                catch (Exception ex) when (attempt < 3 && ex is not UnauthorizedAccessException)
                {
                    lastError = ex;
                    Log($"Download attempt {attempt} failed: {ex.Message}. Retrying...");
                    TryDeleteFile(destination);
                    await Task.Delay(TimeSpan.FromSeconds(attempt)).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"Could not download {PackageName}: {ex.Message}", ex);
                }
            }

            throw new InvalidOperationException($"Could not download {PackageName}.", lastError);
        }

        private static async Task DownloadAsync(ReleaseInfo release, string destination)
        {
            using HttpClient client = CreateHttpClient(TimeSpan.FromMinutes(10));
            using HttpResponseMessage response = await client
                .GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"GitHub returned {(int)response.StatusCode} {response.ReasonPhrase} for {PackageName}.",
                    null,
                    response.StatusCode);

            long total = 0;
            await using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            await using (var output = new FileStream(
                destination, FileMode.Create, FileAccess.Write, FileShare.None,
                bufferSize: 81920, useAsync: true))
            {
                byte[] buffer = new byte[81920];
                int lastReportedPercent = 0;
                int read;
                while ((read = await input.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
                    total += read;

                    if (release.Size > 0)
                    {
                        int percent = (int)Math.Min(100, total * 100 / release.Size);
                        if (percent >= lastReportedPercent + 10 || percent == 100)
                        {
                            Log($"Downloading {PackageName}: {percent}% ({total}/{release.Size} bytes)");
                            lastReportedPercent = percent;
                        }
                    }
                }

                await output.FlushAsync().ConfigureAwait(false);
            }

            if (release.Size > 0 && total != release.Size)
                throw new InvalidDataException(
                    $"Downloaded {total} bytes, but GitHub reports {release.Size} bytes for {PackageName}.");

            await VerifyDigestAsync(destination, release.Digest).ConfigureAwait(false);
            Log($"Downloaded {PackageName}: {total} bytes.");
        }

        private static async Task VerifyDigestAsync(string filePath, string? digest)
        {
            if (!TryGetSha256(digest, out string expected))
                throw new InvalidDataException("The release asset has no valid SHA-256 digest.");

            await using FileStream stream = File.OpenRead(filePath);
            byte[] hash = await SHA256.HashDataAsync(stream).ConfigureAwait(false);
            string actual = Convert.ToHexString(hash).ToLowerInvariant();
            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.ASCII.GetBytes(actual),
                    Encoding.ASCII.GetBytes(expected)))
            {
                throw new InvalidDataException("SHA-256 checksum of the downloaded release does not match GitHub.");
            }

            Log("SHA-256 checksum verified.");
        }

        private static bool TryGetSha256(string? digest, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(digest))
                return false;

            string value = digest.Trim();
            if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                value = value["sha256:".Length..];
            if (value.Length != 64 || value.Any(symbol => !Uri.IsHexDigit(symbol)))
                return false;

            normalized = value.ToLowerInvariant();
            return true;
        }

        private static void ExtractAndValidate(string archivePath, string stagingDirectory)
        {
            try
            {
                Directory.CreateDirectory(stagingDirectory);
                using (ZipArchive archive = ZipFile.OpenRead(archivePath))
                {
                    if (archive.Entries.Count == 0)
                        throw new InvalidDataException("The update archive is empty.");

                    foreach (ZipArchiveEntry entry in archive.Entries)
                        ValidateEntryName(entry.FullName);
                }

                ZipFile.ExtractToDirectory(archivePath, stagingDirectory, overwriteFiles: true);

                string stagedApp = Path.Combine(stagingDirectory, AppFileName);
                var appInfo = new FileInfo(stagedApp);
                if (!appInfo.Exists || appInfo.Length < 1024)
                    throw new InvalidDataException($"The update archive does not contain a valid {AppFileName}.");

                using FileStream appStream = File.OpenRead(stagedApp);
                if (appStream.ReadByte() != 'M' || appStream.ReadByte() != 'Z')
                    throw new InvalidDataException($"{AppFileName} in the update archive is not a Windows executable.");
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (IOException ex)
            {
                throw new InvalidDataException($"Could not extract the update archive: {ex.Message}", ex);
            }
        }

        private static void ValidateEntryName(string entryName)
        {
            if (string.IsNullOrEmpty(entryName))
                return;

            string normalized = entryName.Replace('\\', '/');
            if (normalized.StartsWith('/') || normalized.Contains(':'))
                throw new InvalidDataException($"The update archive contains an unsafe path: {entryName}");

            foreach (string part in normalized.Split('/'))
            {
                if (part == "..")
                    throw new InvalidDataException($"The update archive contains an unsafe path: {entryName}");
            }
        }

        private static bool CanReplaceRunningUpdater(string stagedUpdaterPath)
        {
            if (!File.Exists(stagedUpdaterPath) || !IsSingleFileExecutable())
                return false;

            Version? stagedVersion = GetFileVersion(stagedUpdaterPath);
            return stagedVersion != null && stagedVersion >= SelfUpdateProtocolVersion;
        }

        private static bool IsSingleFileExecutable()
        {
            string? processPath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(processPath))
                return false;

            string runtimeConfig = Path.ChangeExtension(processPath, ".runtimeconfig.json");
            return !File.Exists(runtimeConfig);
        }

        private static Version? GetFileVersion(string path)
        {
            try
            {
                string? text = FileVersionInfo.GetVersionInfo(path).FileVersion;
                return Version.TryParse(text, out Version? version) ? version : null;
            }
            catch
            {
                return null;
            }
        }

        private static string GetCurrentVersion()
        {
            Version? version = typeof(Program).Assembly.GetName().Version;
            return version == null ? "unknown" : $"{version.Major}.{version.Minor}.{version.Build}";
        }

        private static void StopRunningApplication(string installDirectory, int? requestedPid)
        {
            var targets = new HashSet<int>();

            if (requestedPid.HasValue)
            {
                try
                {
                    using Process requested = Process.GetProcessById(requestedPid.Value);
                    if (!requested.HasExited &&
                        string.Equals(requested.ProcessName, AppProcessName, StringComparison.OrdinalIgnoreCase))
                    {
                        string? executable = TryGetExecutablePath(requested);
                        if (executable != null &&
                            DirectoryEquals(Path.GetDirectoryName(executable), installDirectory))
                        {
                            targets.Add(requested.Id);
                        }
                        else
                        {
                            Log($"PID {requested.Id} does not belong to {installDirectory}; it will not be stopped.");
                        }
                    }
                }
                catch (ArgumentException)
                {
                    // The application already exited before the updater was ready.
                }
                catch (InvalidOperationException)
                {
                }
            }

            foreach (Process process in Process.GetProcessesByName(AppProcessName))
            {
                try
                {
                    if (process.HasExited)
                        continue;

                    string? executable = TryGetExecutablePath(process);
                    if (executable == null)
                    {
                        Log($"Skipping PCShutdown PID {process.Id}: executable path is unavailable.");
                        continue;
                    }

                    if (DirectoryEquals(Path.GetDirectoryName(executable), installDirectory))
                        targets.Add(process.Id);
                }
                finally
                {
                    process.Dispose();
                }
            }

            foreach (int processId in targets)
            {
                Process? process = null;
                try
                {
                    process = Process.GetProcessById(processId);
                    if (process.HasExited)
                        continue;

                    Log($"Stopping PCShutdown (PID {processId})...");
                    bool exited = false;
                    try
                    {
                        if (process.CloseMainWindow())
                            exited = process.WaitForExit(3000);
                    }
                    catch (InvalidOperationException)
                    {
                        exited = true;
                    }

                    if (!exited)
                    {
                        try
                        {
                            process.Refresh();
                            if (!process.HasExited)
                                process.Kill();
                        }
                        catch (InvalidOperationException)
                        {
                            exited = true;
                        }

                        if (!exited && !process.WaitForExit(10000))
                            throw new IOException($"PCShutdown (PID {processId}) did not exit.");
                    }

                    Log($"PCShutdown (PID {processId}) stopped.");
                }
                catch (ArgumentException)
                {
                    // Exited between enumeration and processing.
                }
                finally
                {
                    process?.Dispose();
                }
            }
        }

        private static string? TryGetExecutablePath(Process process)
        {
            try
            {
                return process.MainModule?.FileName;
            }
            catch
            {
                return null;
            }
        }

        private static void ResetBackupDirectory(string backupDirectory)
        {
            if (Directory.Exists(backupDirectory))
                Directory.Delete(backupDirectory, recursive: true);
            Directory.CreateDirectory(backupDirectory);
        }

        private static void ApplyFiles(
            string stagingDirectory,
            string installDirectory,
            string backupDirectory,
            bool includeUpdater)
        {
            var files = Directory
                .EnumerateFiles(stagingDirectory, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(stagingDirectory, path))
                .Where(relative => includeUpdater || !RelativeEquals(relative, UpdaterFileName))
                .Where(relative => !IsProtectedUserPath(relative))
                .OrderBy(relative => RelativeEquals(relative, UpdaterFileName) ? 2 : RelativeEquals(relative, AppFileName) ? 1 : 0)
                .ThenBy(relative => relative, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (files.Count == 0)
                throw new InvalidDataException("The update archive does not contain any installable files.");

            // Back up every file before changing anything. Existing backups are kept,
            // which is important when the updater finishes itself in a second process.
            foreach (string relative in files)
            {
                string target = Path.Combine(installDirectory, relative);
                BackupFileIfNeeded(target, relative, backupDirectory);
            }

            var replaced = new List<(string Target, string Backup, bool HadOriginal)>();
            try
            {
                foreach (string relative in files)
                {
                    string source = Path.Combine(stagingDirectory, relative);
                    string target = Path.Combine(installDirectory, relative);
                    string? parent = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);

                    bool existed = File.Exists(target);
                    string backup = Path.Combine(backupDirectory, relative);
                    ReplaceFileWithRetry(source, target);
                    replaced.Add((target, backup, existed));
                    Log($"Installed {relative}");
                }
            }
            catch (Exception ex)
            {
                bool rollbackOk = true;
                for (int i = replaced.Count - 1; i >= 0; i--)
                {
                    var item = replaced[i];
                    try
                    {
                        if (item.HadOriginal)
                            ReplaceFileWithRetry(item.Backup, item.Target);
                        else if (File.Exists(item.Target))
                            File.Delete(item.Target);
                    }
                    catch (Exception rollbackError)
                    {
                        rollbackOk = false;
                        LogError($"Rollback failed for {item.Target}: {rollbackError.Message}");
                    }
                }

                string suffix = rollbackOk
                    ? " All changed files were restored from old."
                    : " Rollback was incomplete; original files are in the old folder.";
                throw new IOException($"Could not install update: {ex.Message}{suffix}", ex);
            }
        }

        private static bool IsProtectedUserPath(string relative)
        {
            string normalized = relative.Replace('\\', '/');
            return string.Equals(normalized, "config.json", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(normalized, "updater.log", StringComparison.OrdinalIgnoreCase) ||
                   normalized.StartsWith("screenshots/", StringComparison.OrdinalIgnoreCase) ||
                   normalized.StartsWith(WorkDirectoryName + "/", StringComparison.OrdinalIgnoreCase) ||
                   normalized.StartsWith("old/", StringComparison.OrdinalIgnoreCase);
        }

        private static void BackupFileIfNeeded(
            string target,
            string relative,
            string backupDirectory)
        {
            if (!File.Exists(target))
                return;

            string backup = Path.Combine(backupDirectory, relative);
            if (File.Exists(backup))
                return;

            string? backupParent = Path.GetDirectoryName(backup);
            if (!string.IsNullOrEmpty(backupParent))
                Directory.CreateDirectory(backupParent);

            File.Copy(target, backup, overwrite: false);
        }

        private static void ReplaceFileWithRetry(string source, string destination)
        {
            const int attempts = 6;
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                try
                {
                    ReplaceFileAtomically(source, destination);
                    return;
                }
                catch (Exception ex) when (attempt < attempts && (ex is IOException || ex is UnauthorizedAccessException))
                {
                    Thread.Sleep(250 * attempt);
                }
            }
        }

        private static void ReplaceFileAtomically(string source, string destination)
        {
            string? directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string temporary = Path.Combine(
                directory ?? AppContext.BaseDirectory,
                $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
            try
            {
                // Copy to a temporary file in the destination directory first. Rename
                // within one volume is atomic, so an I/O error or forced termination
                // cannot leave a half-written PCShutdown.exe/Updater.exe in place.
                File.Copy(source, temporary, overwrite: true);
                File.Move(temporary, destination, overwrite: true);
            }
            finally
            {
                TryDeleteFile(temporary);
            }
        }

        private static bool RelativeEquals(string relative, string fileName)
        {
            return string.Equals(relative, fileName, StringComparison.OrdinalIgnoreCase);
        }

        private static bool DirectoryEquals(string? left, string? right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
                return false;

            return string.Equals(
                NormalizeDirectory(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                NormalizeDirectory(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeDirectory(string path)
        {
            return new DirectoryInfo(Path.GetFullPath(path)).FullName;
        }

        private static bool TryStartFinisher(string installDirectory, string sessionDirectory, bool launchAfterUpdate)
        {
            try
            {
                string? currentExecutable = Environment.ProcessPath;
                if (string.IsNullOrEmpty(currentExecutable) || !File.Exists(currentExecutable))
                    return false;

                string workDirectory = Path.Combine(installDirectory, WorkDirectoryName);
                Directory.CreateDirectory(workDirectory);
                string finisherPath = Path.Combine(workDirectory, $"finisher-{Guid.NewGuid():N}.exe");
                File.Copy(currentExecutable, finisherPath, overwrite: true);

                var startInfo = new ProcessStartInfo
                {
                    FileName = finisherPath,
                    WorkingDirectory = installDirectory,
                    UseShellExecute = false
                };
                startInfo.ArgumentList.Add("--finish");
                startInfo.ArgumentList.Add(installDirectory);
                startInfo.ArgumentList.Add(sessionDirectory);
                startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
                if (!launchAfterUpdate)
                    startInfo.ArgumentList.Add("--no-launch");

                Process? finisher = Process.Start(startInfo);
                if (finisher == null)
                    return false;

                Log($"Updater replacement helper started (PID {finisher.Id}).");
                finisher.Dispose();
                return true;
            }
            catch (Exception ex)
            {
                LogError($"Could not start updater replacement helper: {ex.Message}");
                return false;
            }
        }

        private static async Task<int> FinishUpdateAsync(string[] args)
        {
            if (args.Length is not (4 or 5))
                throw new ArgumentException("Invalid internal --finish invocation.");

            string installDirectory = NormalizeDirectory(args[1]);
            string sessionDirectory = Path.GetFullPath(args[2]);
            if (!int.TryParse(args[3], out int parentPid) || parentPid <= 0)
                throw new ArgumentException("Invalid updater process id.");
            bool launchAfterUpdate = !(args.Length == 5 &&
                string.Equals(args[4], "--no-launch", StringComparison.OrdinalIgnoreCase));

            _launchApplication = launchAfterUpdate;
            Initialize(installDirectory);
            Log($"Finishing self-update of Updater.exe in {installDirectory}...");

            string workDirectory = Path.Combine(installDirectory, WorkDirectoryName);
            if (!TryAcquireUpdateLock(workDirectory, TimeSpan.FromSeconds(35)))
            {
                LogError("Timed out waiting for another Updater to release the update lock.");
                return 1;
            }

            string stagingDirectory = Path.Combine(sessionDirectory, "extract");
            try
            {
                await WaitForProcessExitAsync(parentPid, TimeSpan.FromSeconds(30)).ConfigureAwait(false);

                string stagedUpdater = Path.Combine(stagingDirectory, UpdaterFileName);
                string targetUpdater = Path.Combine(installDirectory, UpdaterFileName);
                string backupDirectory = Path.Combine(installDirectory, "old");

                try
                {
                    if (!File.Exists(stagedUpdater))
                        throw new FileNotFoundException("The staged Updater.exe is missing.", stagedUpdater);

                    BackupFileIfNeeded(targetUpdater, UpdaterFileName, backupDirectory);
                    ReplaceFileWithRetry(stagedUpdater, targetUpdater);
                    Log("Updater.exe updated.");
                }
                catch (Exception ex)
                {
                    // The application itself was already updated by the parent process.
                    // Keep the current (running version 1.2.0+) updater if replacing it fails.
                    LogError($"Updater.exe replacement failed; keeping the installed updater: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                LogError($"Self-update finalization error: {ex}");
            }
            finally
            {
                TryDeleteDirectory(sessionDirectory);
            }

            if (launchAfterUpdate)
                LaunchApplication(installDirectory);
            else
                Log("Updater replacement finished; application launch skipped (--no-launch).");
            return 0;
        }

        private static async Task WaitForProcessExitAsync(int processId, TimeSpan timeout)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                Task exitTask = process.WaitForExitAsync();
                Task completed = await Task.WhenAny(exitTask, Task.Delay(timeout)).ConfigureAwait(false);
                if (completed != exitTask)
                    Log($"Timed out waiting for updater process {processId} to exit.");
            }
            catch (ArgumentException)
            {
                // Already exited.
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static void LaunchApplication(string installDirectory)
        {
            string executable = Path.Combine(installDirectory, AppFileName);
            if (!File.Exists(executable))
                throw new FileNotFoundException($"{AppFileName} was not found after the update.", executable);

            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = installDirectory,
                UseShellExecute = true
            };
            Process? app = Process.Start(startInfo);
            if (app != null)
            {
                Log($"Started PCShutdown (PID {app.Id}).");
                app.Dispose();
            }
        }

        private static void RecoverApplication()
        {
            if (_installDirectory == null || !_launchApplication)
                return;

            try
            {
                if (!File.Exists(Path.Combine(_installDirectory, AppFileName)))
                    return;

                if (_requestedApplicationPid is int requestedPid)
                    WaitForProcessExit(requestedPid, TimeSpan.FromSeconds(5));

                if (HasRunningApplicationIn(_installDirectory))
                    return;

                Log("Starting the installed PCShutdown after the failed update...");
                LaunchApplication(_installDirectory);
            }
            catch (Exception ex)
            {
                LogError($"Could not restart PCShutdown: {ex.Message}");
            }
        }

        private static void WaitForProcessExit(int processId, TimeSpan timeout)
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                if (!process.HasExited &&
                    string.Equals(process.ProcessName, AppProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    process.WaitForExit((int)timeout.TotalMilliseconds);
                }
            }
            catch (ArgumentException)
            {
                // Already exited.
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static bool HasRunningApplicationIn(string installDirectory)
        {
            foreach (Process process in Process.GetProcessesByName(AppProcessName))
            {
                try
                {
                    if (process.HasExited)
                        continue;

                    string? executable = TryGetExecutablePath(process);
                    if (executable == null ||
                        DirectoryEquals(Path.GetDirectoryName(executable), installDirectory))
                    {
                        // If another process's path cannot be read, conservatively assume
                        // it may be the target application and do not start a duplicate.
                        return true;
                    }
                }
                catch (InvalidOperationException)
                {
                }
                finally
                {
                    process.Dispose();
                }
            }

            return false;
        }

        private static bool TryAcquireUpdateLock(string workDirectory, TimeSpan timeout)
        {
            string lockPath = Path.Combine(workDirectory, "update.lock");
            DateTime deadline = DateTime.UtcNow + timeout;

            while (true)
            {
                try
                {
                    // The handle is deliberately kept for the lifetime of this process.
                    // Windows releases it when the parent updater exits, allowing the
                    // finisher process to take over.
                    _updateLock = new FileStream(
                        lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                    return true;
                }
                catch (IOException) when (DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(200);
                }
                catch (IOException)
                {
                    return false;
                }
            }
        }

        private static void CleanupOldTempFiles(string workDirectory)
        {
            try
            {
                if (!Directory.Exists(workDirectory))
                    return;

                DateTime cutoff = DateTime.UtcNow.AddDays(-1);
                foreach (string file in Directory.EnumerateFiles(workDirectory, "finisher-*.exe"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < cutoff)
                            File.Delete(file);
                    }
                    catch
                    {
                    }
                }

                foreach (string directory in Directory.EnumerateDirectories(workDirectory, "session-*"))
                {
                    try
                    {
                        if (Directory.GetLastWriteTimeUtc(directory) < cutoff)
                            Directory.Delete(directory, recursive: true);
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
                // Old temporary files must never prevent an update.
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch
            {
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }

        private static void Log(string message)
        {
            lock (LogLock)
            {
                try
                {
                    Console.WriteLine(message);
                }
                catch
                {
                }

                AppendLog($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}");
            }
        }

        private static void LogError(string message)
        {
            lock (LogLock)
            {
                try
                {
                    int lineBreak = message.IndexOfAny(new[] { '\r', '\n' });
                    string firstLine = lineBreak >= 0 ? message[..lineBreak] : message;
                    Console.Error.WriteLine("ERROR: " + firstLine);
                }
                catch
                {
                }

                AppendLog($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ERROR: {message}");
            }
        }

        private static void AppendLog(string line)
        {
            if (_logPath == null)
                return;

            try
            {
                File.AppendAllText(_logPath, line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch
            {
                // Logging must not break an update.
            }
        }
    }
}
