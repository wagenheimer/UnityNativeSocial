using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using UnityEditor;

using UnityEngine;

namespace Wagenheimer.NativeSocial.Editor
{
    /// <summary>
    /// "Sign in with browser" for AppDeployHub: no password is typed into Unity. The editor listens once on
    /// <c>http://127.0.0.1:&lt;free port&gt;/appdeployhub/callback</c>, opens AppDeployHub's <c>/connect/device-key</c> page in the
    /// default browser, the user signs in there (or already is) and clicks Allow, and the browser comes back to the
    /// editor with a one-time code. The code plus a PKCE verifier (never sent to the browser) is traded for the same
    /// device key the e-mail/password sign-in issues, stored with <see cref="AppDeployHubSettings.StoreToken"/>.
    /// The key is never logged. Results are delivered on the main thread.
    /// </summary>
    internal static class AppDeployHubBrowserSignIn
    {
        public const string AuthorizePath = "/connect/device-key";
        public const string CallbackPath = "/appdeployhub/callback";

        /// <summary>How long the editor waits for the browser to come back before giving up.</summary>
        public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

        private static CancellationTokenSource _cancel;

        /// <summary>True while waiting for the browser.</summary>
        public static bool IsRunning => _cancel != null;

        /// <summary>
        /// Starts the sign-in and opens the browser. <paramref name="onDone"/> runs on the main thread with
        /// (true, "Signed in as …") or (false, why). Returns false (and calls nothing) when one is already running.
        /// </summary>
        public static bool Start(Action<bool, string> onDone)
        {
            if (IsRunning) return false;

            var baseUrl = AppDeployHubSettings.BaseUrl;
            var urlError = AppDeployHubClient.ValidateBaseUrl(baseUrl);
            if (urlError != null) { onDone?.Invoke(false, urlError); return true; }

            TcpListener listener;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
            }
            catch (Exception ex)
            {
                onDone?.Invoke(false, $"Could not listen on this computer for the browser's answer: {ex.Message}");
                return true;
            }

            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var redirectUri = $"http://127.0.0.1:{port}{CallbackPath}";
            var verifier = Base64Url(RandomBytes(32));
            var challenge = Base64Url(Sha256(verifier));
            var state = Base64Url(RandomBytes(16));

            var url = baseUrl.TrimEnd('/') + AuthorizePath
                      + "?redirect_uri=" + Uri.EscapeDataString(redirectUri)
                      + "&state=" + Uri.EscapeDataString(state)
                      + "&code_challenge=" + Uri.EscapeDataString(challenge)
                      + "&code_challenge_method=S256"
                      + "&device_name=" + Uri.EscapeDataString(AppDeployHubClient.DeviceName);

            var cancel = new CancellationTokenSource(Timeout);
            _cancel = cancel;
            var task = RunAsync(listener, redirectUri, state, verifier, cancel.Token);

            AppDeployHubClient.RunThen(task, result =>
            {
                if (ReferenceEquals(_cancel, cancel)) _cancel = null;
                cancel.Dispose();

                if (result == null) { onDone?.Invoke(false, "Sign-in failed unexpectedly."); return; }
                if (result.Login == null) { onDone?.Invoke(false, result.Error); return; }

                AppDeployHubSettings.StoreToken(result.Login.token);
                if (!string.IsNullOrEmpty(result.Login.email)) AppDeployHubSettings.Email = result.Login.email;
                onDone?.Invoke(true, $"Signed in to {AppDeployHubSettings.BaseUrl}{(string.IsNullOrEmpty(result.Login.email) ? string.Empty : " as " + result.Login.email)}.");
            });

            Application.OpenURL(url);
            return true;
        }

        /// <summary>Stops waiting for the browser (the pending sign-in ends with "cancelled").</summary>
        public static void Cancel() => _cancel?.Cancel();

        private sealed class Outcome
        {
            public AppDeployHubClient.LoginResult Login;
            public string Error;
        }

        private static async Task<Outcome> RunAsync(TcpListener listener, string redirectUri, string state, string verifier, CancellationToken cancel)
        {
            Dictionary<string, string> query;
            try
            {
                using (cancel.Register(listener.Stop))
                    query = await WaitForCallbackAsync(listener, cancel);
            }
            catch (Exception) when (cancel.IsCancellationRequested)
            {
                return new Outcome { Error = "Sign-in cancelled or timed out (nothing came back from the browser in 5 minutes)." };
            }
            catch (Exception ex)
            {
                return new Outcome { Error = $"Sign-in failed while waiting for the browser: {ex.Message}" };
            }
            finally
            {
                try { listener.Stop(); } catch { /* already stopped */ }
            }

            query.TryGetValue("state", out var returnedState);
            if (!string.Equals(returnedState, state, StringComparison.Ordinal))
                return new Outcome { Error = "The browser answered with a different sign-in request. Try again." };
            if (query.TryGetValue("error", out var error))
                return new Outcome { Error = error == "access_denied" ? "Sign-in was denied in the browser." : $"Sign-in failed: {error}." };
            if (!query.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
                return new Outcome { Error = "The browser came back without a sign-in code. Try again." };

            var response = await AppDeployHubClient.RedeemBrowserCodeAsync(code, verifier, redirectUri);
            if (!response.Ok) return new Outcome { Error = response.Error ?? "Could not finish signing in." };

            var login = AppDeployHubClient.ParseLogin(response.Body);
            return string.IsNullOrEmpty(login?.token)
                ? new Outcome { Error = "AppDeployHub answered without a key." }
                : new Outcome { Login = login };
        }

        /// <summary>Accepts connections until one asks for the callback path; answers each with a small page.</summary>
        private static async Task<Dictionary<string, string>> WaitForCallbackAsync(TcpListener listener, CancellationToken cancel)
        {
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                using var client = await listener.AcceptTcpClientAsync();
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 10000;
                using var stream = client.GetStream();

                var target = await ReadRequestTargetAsync(stream);
                var isCallback = target != null && target.StartsWith(CallbackPath, StringComparison.Ordinal)
                                 && (target.Length == CallbackPath.Length || target[CallbackPath.Length] == '?');
                if (!isCallback)
                {
                    await WriteAsync(stream, "404 Not Found", "Not found.");
                    continue;
                }

                var query = ParseQuery(target.Length > CallbackPath.Length ? target.Substring(CallbackPath.Length + 1) : string.Empty);
                var ok = query.ContainsKey("code");
                await WriteAsync(stream, "200 OK", ok
                    ? "<h2>Signed in to AppDeployHub</h2><p>You can close this tab and go back to Unity.</p>"
                    : "<h2>Sign-in not completed</h2><p>You can close this tab. Unity shows what happened.</p>");
                return query;
            }
        }

        /// <summary>Reads the request head and returns the target of a GET ("/path?query"), or null.</summary>
        private static async Task<string> ReadRequestTargetAsync(NetworkStream stream)
        {
            var buffer = new byte[8192];
            var total = 0;
            while (total < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer, total, buffer.Length - total);
                if (read <= 0) break;
                total += read;
                if (Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n")) break;
            }

            var head = Encoding.ASCII.GetString(buffer, 0, total);
            var lineEnd = head.IndexOf("\r\n", StringComparison.Ordinal);
            var parts = (lineEnd < 0 ? head : head.Substring(0, lineEnd)).Split(' ');
            return parts.Length >= 2 && parts[0] == "GET" ? parts[1] : null;
        }

        private static async Task WriteAsync(NetworkStream stream, string status, string bodyHtml)
        {
            var html = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>AppDeployHub</title></head>"
                       + "<body style=\"font-family:system-ui,sans-serif;text-align:center;margin-top:15vh\">" + bodyHtml + "</body></html>";
            var body = Encoding.UTF8.GetBytes(html);
            var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(head, 0, head.Length);
            await stream.WriteAsync(body, 0, body.Length);
            await stream.FlushAsync();
        }

        internal static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in (query ?? string.Empty).Split('&'))
            {
                if (pair.Length == 0) continue;
                var eq = pair.IndexOf('=');
                var key = Uri.UnescapeDataString((eq < 0 ? pair : pair.Substring(0, eq)).Replace('+', ' '));
                var value = eq < 0 ? string.Empty : Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                if (!result.ContainsKey(key)) result[key] = value;
            }
            return result;
        }

        private static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return bytes;
        }

        private static byte[] Sha256(string text)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(Encoding.ASCII.GetBytes(text));
        }

        internal static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
