using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LibraryCsvExporter.GoogleDrive
{
    /// <summary>Raised for OAuth errors returned by Google (e.g. invalid_grant) or by the sign-in redirect.</summary>
    internal sealed class OAuthException : Exception
    {
        public OAuthException(string error, string description)
            : base(string.IsNullOrEmpty(description) ? error : error + ": " + description)
        {
            Error = error;
        }

        public string Error { get; }

        /// <summary>The refresh token was revoked or expired: the user must connect again.</summary>
        public bool RequiresReconnect
        {
            get { return Error == "invalid_grant" || Error == "unauthorized_client" || Error == "invalid_client"; }
        }
    }

    /// <summary>Result of parsing one HTTP request received on the loopback redirect listener.</summary>
    internal sealed class RedirectResult
    {
        public bool IsCallback { get; set; }
        public string Code { get; set; }
        public string Error { get; set; }
    }

    /// <summary>
    /// OAuth 2.0 for installed apps: system browser, loopback redirect on 127.0.0.1, PKCE (S256).
    /// https://developers.google.com/identity/protocols/oauth2/native-app
    /// </summary>
    internal sealed class OAuthClient
    {
        public const string AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        public const string TokenEndpoint = "https://oauth2.googleapis.com/token";
        public const string RevokeEndpoint = "https://oauth2.googleapis.com/revoke";
        public const string Scope = "https://www.googleapis.com/auth/drive.file";

        public static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan RequestReadTimeout = TimeSpan.FromSeconds(5);

        private const string SuccessPage =
            "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Library CSV Exporter</title></head>"
            + "<body style=\"font-family:sans-serif;margin:3em\"><h2>Signed in</h2>"
            + "<p>Library CSV Exporter is connected to Google Drive. You can close this tab and return to Playnite.</p></body></html>";

        private const string FailurePage =
            "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Library CSV Exporter</title></head>"
            + "<body style=\"font-family:sans-serif;margin:3em\"><h2>Sign-in was not completed</h2>"
            + "<p>Return to Playnite and try again.</p></body></html>";

        private readonly HttpClient http;

        public OAuthClient(HttpClient http)
        {
            this.http = http ?? throw new ArgumentNullException(nameof(http));
        }

        /// <summary>
        /// Opens the browser at Google's consent page, waits for the redirect on a loopback port and exchanges the code.
        /// </summary>
        public async Task<TokenResponse> AuthorizeAsync(
            OAuthClientCredentials client, Action<string> openBrowser, CancellationToken cancellationToken)
        {
            var verifier = CreateCodeVerifier();
            var state = CreateRandomString(16);
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var redirectUri = "http://127.0.0.1:" + port + "/";
                openBrowser(BuildAuthorizationUrl(client.ClientId, redirectUri, CreateCodeChallenge(verifier), state));

                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(SignInTimeout);
                    var result = await WaitForRedirectAsync(listener, state, timeout.Token).ConfigureAwait(false);
                    if (result.Error != null)
                    {
                        throw new OAuthException(result.Error, "sign-in was not completed in the browser");
                    }

                    return await ExchangeCodeAsync(client, result.Code, verifier, redirectUri, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
            finally
            {
                listener.Stop();
            }
        }

        public Task<TokenResponse> ExchangeCodeAsync(
            OAuthClientCredentials client, string code, string verifier, string redirectUri, CancellationToken cancellationToken)
        {
            return PostTokenAsync(new Dictionary<string, string>
            {
                { "code", code },
                { "client_id", client.ClientId },
                { "client_secret", client.ClientSecret },
                { "redirect_uri", redirectUri },
                { "grant_type", "authorization_code" },
                { "code_verifier", verifier }
            }, cancellationToken);
        }

        public Task<TokenResponse> RefreshAsync(OAuthClientCredentials client, string refreshToken, CancellationToken cancellationToken)
        {
            return PostTokenAsync(new Dictionary<string, string>
            {
                { "client_id", client.ClientId },
                { "client_secret", client.ClientSecret },
                { "refresh_token", refreshToken },
                { "grant_type", "refresh_token" }
            }, cancellationToken);
        }

        /// <summary>Revokes a refresh or access token. Returns false if Google did not accept it (already revoked, offline).</summary>
        public async Task<bool> RevokeAsync(string token, CancellationToken cancellationToken)
        {
            var content = new FormUrlEncodedContent(new Dictionary<string, string> { { "token", token } });
            using (var response = await http.PostAsync(RevokeEndpoint, content, cancellationToken).ConfigureAwait(false))
            {
                return response.IsSuccessStatusCode;
            }
        }

        private async Task<TokenResponse> PostTokenAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
        {
            using (var response = await http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(form), cancellationToken)
                .ConfigureAwait(false))
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    var error = Json.Deserialize<OAuthErrorResponse>(body);
                    throw new OAuthException(
                        error?.Error ?? "http_" + (int)response.StatusCode,
                        error?.ErrorDescription ?? response.ReasonPhrase);
                }

                var token = Json.Deserialize<TokenResponse>(body);
                if (token == null || string.IsNullOrEmpty(token.AccessToken))
                {
                    throw new OAuthException("invalid_response", "token endpoint returned no access token");
                }

                return token;
            }
        }

        private static async Task<RedirectResult> WaitForRedirectAsync(TcpListener listener, string expectedState, CancellationToken cancellationToken)
        {
            using (cancellationToken.Register(listener.Stop))
            {
                while (true)
                {
                    TcpClient client;
                    try
                    {
                        client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is ObjectDisposedException || e is SocketException || e is InvalidOperationException)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        throw;
                    }

                    using (client)
                    {
                        var stream = client.GetStream();
                        var readTask = ReadRequestLineAsync(stream);
                        var finished = await Task.WhenAny(readTask, Task.Delay(RequestReadTimeout, cancellationToken)).ConfigureAwait(false);
                        if (finished != readTask)
                        {
                            // Speculative browser connection that sends nothing; or cancelled.
                            cancellationToken.ThrowIfCancellationRequested();
                            continue;
                        }

                        var result = ParseRedirectRequestLine(await readTask.ConfigureAwait(false), expectedState);
                        if (!result.IsCallback)
                        {
                            await WriteResponseAsync(stream, "404 Not Found", "").ConfigureAwait(false);
                            continue;
                        }

                        await WriteResponseAsync(stream, "200 OK", result.Error == null ? SuccessPage : FailurePage).ConfigureAwait(false);
                        return result;
                    }
                }
            }
        }

        private static async Task<string> ReadRequestLineAsync(NetworkStream stream)
        {
            var buffer = new byte[8192];
            var total = 0;
            while (total < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer, total, buffer.Length - total).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                total += read;
                var text = Encoding.ASCII.GetString(buffer, 0, total);
                var end = text.IndexOf("\r\n", StringComparison.Ordinal);
                if (end >= 0)
                {
                    return text.Substring(0, end);
                }
            }

            return Encoding.ASCII.GetString(buffer, 0, total);
        }

        private static async Task WriteResponseAsync(NetworkStream stream, string status, string html)
        {
            var body = Encoding.UTF8.GetBytes(html);
            var head = Encoding.ASCII.GetBytes(
                "HTTP/1.1 " + status + "\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + body.Length
                + "\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n");
            try
            {
                await stream.WriteAsync(head, 0, head.Length).ConfigureAwait(false);
                await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is System.IO.IOException || e is ObjectDisposedException)
            {
                // Browser closed the connection; the result is already known.
            }
        }

        /// <summary>
        /// Parses a request line such as <c>GET /?state=..&amp;code=.. HTTP/1.1</c>. Requests for other paths (favicon)
        /// or with a wrong state are not callbacks.
        /// </summary>
        internal static RedirectResult ParseRedirectRequestLine(string requestLine, string expectedState)
        {
            var notCallback = new RedirectResult { IsCallback = false };
            if (string.IsNullOrEmpty(requestLine))
            {
                return notCallback;
            }

            var parts = requestLine.Split(' ');
            if (parts.Length < 2 || parts[0] != "GET" || !parts[1].StartsWith("/?", StringComparison.Ordinal))
            {
                return notCallback;
            }

            var query = ParseQuery(parts[1].Substring(2));
            string state;
            if (!query.TryGetValue("state", out state) || state != expectedState)
            {
                return notCallback;
            }

            string error;
            if (query.TryGetValue("error", out error))
            {
                return new RedirectResult { IsCallback = true, Error = error };
            }

            string code;
            if (query.TryGetValue("code", out code) && !string.IsNullOrEmpty(code))
            {
                return new RedirectResult { IsCallback = true, Code = code };
            }

            return new RedirectResult { IsCallback = true, Error = "missing_code" };
        }

        internal static string BuildAuthorizationUrl(string clientId, string redirectUri, string codeChallenge, string state)
        {
            var parameters = new[]
            {
                "client_id=" + Uri.EscapeDataString(clientId),
                "redirect_uri=" + Uri.EscapeDataString(redirectUri),
                "response_type=code",
                "scope=" + Uri.EscapeDataString(Scope),
                "code_challenge=" + Uri.EscapeDataString(codeChallenge),
                "code_challenge_method=S256",
                "state=" + Uri.EscapeDataString(state),
                "access_type=offline",
                "prompt=consent"
            };
            return AuthorizationEndpoint + "?" + string.Join("&", parameters);
        }

        /// <summary>43-character base64url verifier from 32 random bytes (RFC 7636).</summary>
        internal static string CreateCodeVerifier()
        {
            return CreateRandomString(32);
        }

        internal static string CreateCodeChallenge(string verifier)
        {
            using (var sha = SHA256.Create())
            {
                return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
            }
        }

        internal static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in query.Split('&'))
            {
                if (pair.Length == 0)
                {
                    continue;
                }

                var eq = pair.IndexOf('=');
                var key = eq < 0 ? pair : pair.Substring(0, eq);
                var value = eq < 0 ? "" : pair.Substring(eq + 1);
                result[Decode(key)] = Decode(value);
            }

            return result;
        }

        private static string Decode(string value)
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }

        private static string CreateRandomString(int byteCount)
        {
            var bytes = new byte[byteCount];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            return Base64Url(bytes);
        }

        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
