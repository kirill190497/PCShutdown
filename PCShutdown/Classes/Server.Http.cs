using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PCShutdown.Classes
{
    public partial class Server
    {
        private const int MaxConcurrentRequests = 32;
        private static readonly SemaphoreSlim RequestGate = new(MaxConcurrentRequests);
        private static readonly JsonSerializerSettings ResponseJsonSettings = new()
        {
            NullValueHandling = NullValueHandling.Ignore,
            ContractResolver = new DefaultContractResolver
            {
                NamingStrategy = new SnakeCaseNamingStrategy { OverrideSpecifiedNames = true, ProcessDictionaryKeys = true }
            },
            Formatting = Formatting.Indented
        };
        private static readonly Dictionary<string, string> StaticContentTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            [".css"] = "text/css; charset=utf-8",
            [".js"] = "text/javascript; charset=utf-8",
            [".woff2"] = "font/woff2",
            [".woff"] = "font/woff",
            [".ttf"] = "font/ttf",
            [".svg"] = "image/svg+xml",
            [".png"] = "image/png",
            [".ico"] = "image/x-icon"
        };

        private static async Task ListenAsync(HttpListener listener, CancellationToken cancellationToken)
        {
            while (Running && !cancellationToken.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (HttpListenerException ex)
                {
                    if (!Running || cancellationToken.IsCancellationRequested)
                        break;
                    Debug.WriteLine($"ListenAsync - HttpListenerException: {ex.Message}");
                    continue;
                }

                // Requests are independent. Handling them concurrently keeps a slow
                // media/thumbnail query from blocking the dashboard or another client.
                _ = ProcessContextAsync(context, cancellationToken);
            }
        }

        private static async Task ProcessContextAsync(HttpListenerContext context, CancellationToken cancellationToken)
        {
            bool entered = false;
            try
            {
                await RequestGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                entered = true;
                await HandleContextAsync(context, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"HTTP request failed: {ex}");
                await TryWriteFailureAsync(context, ex).ConfigureAwait(false);
            }
            finally
            {
                if (entered)
                    RequestGate.Release();
                try { context.Response.Close(); }
                catch (ObjectDisposedException) { }
                catch (HttpListenerException) { }
            }
        }

        private static async Task TryWriteFailureAsync(HttpListenerContext context, Exception exception)
        {
            try
            {
                string mode = NormalizeResponseMode(context.Request.QueryString["response"]);
                if (mode == "json")
                {
                    string json = JsonConvert.SerializeObject(new Args
                    {
                        Success = false,
                        Text = Localized.ExceptionOccurred + ": " + exception.Message,
                        Alert_Type = "danger",
                        HttpCode = HttpStatusCode.InternalServerError
                    }, ResponseJsonSettings);
                    await WriteTextAsync(
                        context.Response,
                        json,
                        "application/json; charset=utf-8",
                        HttpStatusCode.InternalServerError,
                        CancellationToken.None).ConfigureAwait(false);
                }
                else
                {
                    await WriteTextAsync(
                        context.Response,
                        "<!DOCTYPE html><html><body><h1>" + WebUtility.HtmlEncode(Localized.ExceptionOccurred) + "</h1><p>" +
                            WebUtility.HtmlEncode(exception.Message) + "</p></body></html>",
                        "text/html; charset=utf-8",
                        HttpStatusCode.InternalServerError,
                        CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch
            {
                // The client may have disconnected or headers may already be sent.
            }
        }

        private static async Task HandleContextAsync(HttpListenerContext context, CancellationToken cancellationToken)
        {
            HttpListenerRequest request = context.Request;
            HttpListenerResponse response = context.Response;
            if (!string.Equals(request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase))
            {
                response.Headers["Allow"] = "GET";
                string json = JsonConvert.SerializeObject(new Args
                {
                    Success = false,
                    Text = "Method not allowed",
                    Alert_Type = "danger",
                    HttpCode = HttpStatusCode.MethodNotAllowed
                }, ResponseJsonSettings);
                await WriteTextAsync(
                    response,
                    json,
                    "application/json; charset=utf-8",
                    HttpStatusCode.MethodNotAllowed,
                    cancellationToken).ConfigureAwait(false);
                return;
            }

            if (await TryServeStaticAssetAsync(request, response, cancellationToken).ConfigureAwait(false))
                return;

            await HandleGetAsync(request, response, cancellationToken).ConfigureAwait(false);
        }

        private static async Task HandleGetAsync(
            HttpListenerRequest request,
            HttpListenerResponse response,
            CancellationToken cancellationToken)
        {
            var query = request.QueryString;
            string action = query["action"];
            string message = query["message"];
            string value = query["value"];
            string password = query["password"];
            string hardwareAddress = query["hwid"];
            string responseMode = NormalizeResponseMode(query["response"]);

            CommandPlan plan;
            if (action == null)
            {
                plan = await CreateDashboardPlanAsync(password, responseMode).ConfigureAwait(false);
            }
            else if (!IsAuthenticated(password))
            {
                plan = FailurePlan(Localized.WrongPassword, HttpStatusCode.Unauthorized, responseMode);
                string remoteAddress = request.RemoteEndPoint?.Address?.ToString() ?? "unknown";
                _ = TelegramBot.ShutdownTelegramBot.SendMessageAsync(
                    $"Login attempt from IP: {remoteAddress}\nAction: {action}\nDate: {DateTime.Now}");
            }
            else if (ShutdownApp.Cfg.CheckMAC && !IsHardwareAddressAllowed(hardwareAddress))
            {
                plan = FailurePlan(
                    Localized.WrongMac,
                    HttpStatusCode.Forbidden,
                    responseMode,
                    password,
                    homeButton: true);
            }
            else
            {
                if (!TryParseRequestTime(query["time"], out DateTime due))
                {
                    plan = FailurePlan(
                        Localized.SetDifferentTime,
                        HttpStatusCode.BadRequest,
                        responseMode,
                        password,
                        homeButton: true);
                }
                else
                {
                    plan = CreateCommandPlan(action, value, message, password, responseMode);
                    if (plan.TaskType != ShutdownTask.TaskType.None)
                        AddTask(plan.TaskType, due, message);
                }
            }

            plan.Args.ScreenLocked = ShutdownApp.Forms.IsFormOpen(typeof(Forms.ScreenLockerForm));
            await WriteCommandResponseAsync(response, plan, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<CommandPlan> CreateDashboardPlanAsync(string password, string responseMode)
        {
            Multimedia media;
            try
            {
                media = await ReadMediaInfoAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Dashboard media query failed: {ex.Message}");
                media = new Multimedia
                {
                    PlaybackInfo = new Multimedia.Playback()
                };
            }

            return new CommandPlan
            {
                Args = new Args
                {
                    Text = Localized.ActionNotSet,
                    Password = password ?? "",
                    TemplateName = "main",
                    Value = media,
                    Success = true
                },
                ResponseMode = responseMode
            };
        }

        private static bool TryParseRequestTime(string raw, out DateTime due)
        {
            due = DateTime.Now;
            if (string.IsNullOrWhiteSpace(raw))
                return true;

            if (!long.TryParse(raw, out long milliseconds) || milliseconds < 0)
                return false;
            if (milliseconds == 0)
                return true;

            try
            {
                due = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).ToLocalTime().DateTime;
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private static string NormalizeResponseMode(string mode)
        {
            if (string.Equals(mode, "json", StringComparison.OrdinalIgnoreCase))
                return "json";
            if (string.Equals(mode, "text", StringComparison.OrdinalIgnoreCase))
                return "text";
            if (string.Equals(mode, "image_png", StringComparison.OrdinalIgnoreCase))
                return "image_png";
            return "html";
        }

        private static bool IsAuthenticated(string password)
        {
            if (!ShutdownApp.Cfg.PasswordCheck)
                return true;
            return password != null &&
                string.Equals(password, ShutdownApp.Cfg.Password ?? "", StringComparison.Ordinal);
        }

        private static bool IsHardwareAddressAllowed(string hardwareAddress)
        {
            if (string.IsNullOrWhiteSpace(hardwareAddress))
                return false;
            string expected = hardwareAddress.Trim();
            foreach (ServerNetworkInterface item in GetNetworkInterfaces())
            {
                if (string.Equals(item.HardwareAddress.ToString(), expected, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static async Task WriteCommandResponseAsync(
            HttpListenerResponse response,
            CommandPlan plan,
            CancellationToken cancellationToken)
        {
            Args args = plan.Args;
            if (plan.Screenshot)
            {
                try
                {
                    string screenshotPath = Screenshot.Save();
                    byte[] png = await File.ReadAllBytesAsync(screenshotPath, cancellationToken).ConfigureAwait(false);
                    await WriteBytesAsync(response, png, "image/png", HttpStatusCode.OK, cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    Debug.WriteLine($"Screenshot failed: {ex.Message}");
                    plan = FailurePlan(
                        Localized.ScreenshotFailed + ": " + ex.Message,
                        HttpStatusCode.InternalServerError,
                        "json");
                    plan.Args.ScreenLocked = args.ScreenLocked;
                    args = plan.Args;
                }
            }

            HttpStatusCode status = args.HttpCode;
            if (string.Equals(plan.ResponseMode, "json", StringComparison.OrdinalIgnoreCase))
            {
                string json = JsonConvert.SerializeObject(args, ResponseJsonSettings);
                await WriteTextAsync(response, json, "application/json; charset=utf-8", status, cancellationToken).ConfigureAwait(false);
                return;
            }
            if (string.Equals(plan.ResponseMode, "text", StringComparison.OrdinalIgnoreCase))
            {
                await WriteTextAsync(response, args.Text ?? "", "text/plain; charset=utf-8", status, cancellationToken).ConfigureAwait(false);
                return;
            }

            string html = RenderTemplate(args, plan.ResponseMode);
            await WriteTextAsync(response, html, "text/html; charset=utf-8", status, cancellationToken).ConfigureAwait(false);
        }

        private static async Task WriteTextAsync(
            HttpListenerResponse response,
            string text,
            string contentType,
            HttpStatusCode status,
            CancellationToken cancellationToken)
        {
            byte[] buffer = Encoding.UTF8.GetBytes(text ?? "");
            response.StatusCode = (int)status;
            response.ContentType = contentType;
            response.Headers["Cache-Control"] = "no-store";
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
        }

        private static async Task WriteBytesAsync(
            HttpListenerResponse response,
            byte[] buffer,
            string contentType,
            HttpStatusCode status,
            CancellationToken cancellationToken)
        {
            response.StatusCode = (int)status;
            response.ContentType = contentType;
            response.Headers["Cache-Control"] = "no-store";
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<bool> TryServeStaticAssetAsync(
            HttpListenerRequest request,
            HttpListenerResponse response,
            CancellationToken cancellationToken)
        {
            if (request.Url == null)
                return false;

            string absolutePath = request.Url.AbsolutePath;
            string uiRoot = Path.GetFullPath(Path.Combine(ShutdownApp.Cfg.WorkPath, "UI"));
            string relativePath;
            string allowedRoot;

            if (absolutePath.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))
            {
                relativePath = Path.Combine("assets", absolutePath["/assets/".Length..].Replace('/', Path.DirectorySeparatorChar));
                allowedRoot = Path.GetFullPath(Path.Combine(uiRoot, "assets"));
            }
            else if (absolutePath.StartsWith("/images/", StringComparison.OrdinalIgnoreCase))
            {
                relativePath = Path.Combine("images", absolutePath["/images/".Length..].Replace('/', Path.DirectorySeparatorChar));
                allowedRoot = Path.GetFullPath(Path.Combine(uiRoot, "images"));
            }
            else if (absolutePath.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase))
            {
                relativePath = Path.Combine("images", "favicon.ico");
                allowedRoot = Path.GetFullPath(Path.Combine(uiRoot, "images"));
            }
            else
            {
                return false;
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(Path.Combine(uiRoot, relativePath));
            }
            catch
            {
                fullPath = string.Empty;
            }

            string allowedPrefix = Path.TrimEndingDirectorySeparator(allowedRoot) + Path.DirectorySeparatorChar;
            bool insideAllowedRoot = !string.IsNullOrEmpty(fullPath) &&
                fullPath.StartsWith(allowedPrefix, StringComparison.OrdinalIgnoreCase);
            if (!insideAllowedRoot ||
                !StaticContentTypes.TryGetValue(Path.GetExtension(fullPath), out string contentType) ||
                !File.Exists(fullPath))
            {
                response.StatusCode = (int)HttpStatusCode.NotFound;
                response.ContentLength64 = 0;
                return true;
            }

            try
            {
                FileInfo file = new(fullPath);
                response.StatusCode = (int)HttpStatusCode.OK;
                response.ContentType = contentType;
                response.Headers["X-Content-Type-Options"] = "nosniff";
                response.Headers["Cache-Control"] = "no-cache";
                response.ContentLength64 = file.Length;
                await using FileStream stream = new(
                    fullPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    81920,
                    useAsync: true);
                await stream.CopyToAsync(response.OutputStream, 81920, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The server is stopping.
            }
            catch (HttpListenerException)
            {
                // The browser closed the connection while downloading an asset.
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"Static asset read failed: {ex.Message}");
            }

            return true;
        }
    }
}
