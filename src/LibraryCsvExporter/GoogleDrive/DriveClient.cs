using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LibraryCsvExporter.GoogleDrive
{
    internal interface IAccessTokenProvider
    {
        /// <summary>Returns a valid access token; <paramref name="forceRefresh"/> after the API answered 401.</summary>
        Task<string> GetAccessTokenAsync(bool forceRefresh, CancellationToken cancellationToken);
    }

    /// <summary>Non-success answer from the Drive API (after retries).</summary>
    internal sealed class DriveApiException : Exception
    {
        public DriveApiException(HttpStatusCode statusCode, string body)
            : base("Google Drive API returned " + (int)statusCode + " " + statusCode + ": " + Truncate(body))
        {
            StatusCode = statusCode;
        }

        public HttpStatusCode StatusCode { get; }

        private static string Truncate(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "(empty)";
            }

            text = text.Replace("\r", " ").Replace("\n", " ");
            return text.Length <= 300 ? text : text.Substring(0, 300) + "...";
        }
    }

    /// <summary>
    /// Minimal Google Drive REST v3 client (no Google client library: it depends on Newtonsoft.Json, which Playnite ships).
    /// https://developers.google.com/drive/api/reference/rest/v3/files
    /// </summary>
    internal sealed class DriveClient
    {
        public const string ApiBase = "https://www.googleapis.com/drive/v3/";
        public const string UploadBase = "https://www.googleapis.com/upload/drive/v3/";
        public const string FolderMimeType = "application/vnd.google-apps.folder";
        public const int MaxAttempts = 3;

        private readonly HttpClient http;
        private readonly IAccessTokenProvider tokens;
        private readonly Func<int, TimeSpan> retryDelay;

        public DriveClient(HttpClient http, IAccessTokenProvider tokens, Func<int, TimeSpan> retryDelay = null)
        {
            this.http = http ?? throw new ArgumentNullException(nameof(http));
            this.tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
            this.retryDelay = retryDelay ?? (attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)));
        }

        public async Task<string> GetUserEmailAsync(CancellationToken cancellationToken)
        {
            var body = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, ApiBase + "about?fields=user(emailAddress)"),
                cancellationToken).ConfigureAwait(false);
            return Json.Deserialize<DriveAbout>(body)?.User?.EmailAddress;
        }

        /// <summary>First non-trashed folder with this name in My Drive root that this app can see, or null.</summary>
        public Task<string> FindFolderAsync(string name, CancellationToken cancellationToken)
        {
            return FindAsync("name = '" + EscapeQuery(name) + "' and mimeType = '" + FolderMimeType + "' and trashed = false",
                cancellationToken);
        }

        /// <summary>First non-trashed file with this name directly in the folder that this app can see, or null.</summary>
        public Task<string> FindFileAsync(string folderId, string name, CancellationToken cancellationToken)
        {
            return FindAsync("name = '" + EscapeQuery(name) + "' and '" + EscapeQuery(folderId) + "' in parents and trashed = false",
                cancellationToken);
        }

        /// <summary>True if the file or folder exists and is not in the trash.</summary>
        public async Task<bool> ExistsAsync(string id, CancellationToken cancellationToken)
        {
            try
            {
                var body = await SendAsync(
                    () => new HttpRequestMessage(HttpMethod.Get, ApiBase + "files/" + Uri.EscapeDataString(id) + "?fields=id,trashed"),
                    cancellationToken).ConfigureAwait(false);
                var file = Json.Deserialize<DriveFile>(body);
                return file != null && !file.Trashed;
            }
            catch (DriveApiException e) when (e.StatusCode == HttpStatusCode.NotFound)
            {
                return false;
            }
        }

        public async Task<string> CreateFolderAsync(string name, CancellationToken cancellationToken)
        {
            var metadata = Json.Serialize(new DriveFileMetadata { Name = name, MimeType = FolderMimeType });
            var body = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, ApiBase + "files?fields=id")
            {
                Content = new StringContent(metadata, Encoding.UTF8, "application/json")
            }, cancellationToken).ConfigureAwait(false);
            return RequireId(body);
        }

        /// <summary>Creates a file with content in one multipart request (fine for files up to 5 MB).</summary>
        public async Task<string> CreateFileAsync(string folderId, string name, byte[] content, string mimeType, CancellationToken cancellationToken)
        {
            var metadata = Json.Serialize(new DriveFileMetadata { Name = name, MimeType = mimeType, Parents = new[] { folderId } });
            var body = await SendAsync(() =>
            {
                var multipart = new MultipartContent("related");
                multipart.Add(new StringContent(metadata, Encoding.UTF8, "application/json"));
                var media = new ByteArrayContent(content);
                media.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
                multipart.Add(media);
                return new HttpRequestMessage(HttpMethod.Post, UploadBase + "files?uploadType=multipart&fields=id") { Content = multipart };
            }, cancellationToken).ConfigureAwait(false);
            return RequireId(body);
        }

        /// <summary>Replaces the content of an existing file; its id, name and folder stay the same.</summary>
        public Task UpdateFileContentAsync(string fileId, byte[] content, string mimeType, CancellationToken cancellationToken)
        {
            return SendAsync(() =>
            {
                var media = new ByteArrayContent(content);
                media.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
                return new HttpRequestMessage(new HttpMethod("PATCH"),
                    UploadBase + "files/" + Uri.EscapeDataString(fileId) + "?uploadType=media&fields=id") { Content = media };
            }, cancellationToken);
        }

        private async Task<string> FindAsync(string query, CancellationToken cancellationToken)
        {
            var url = ApiBase + "files?spaces=drive&pageSize=10&fields=files(id,name,trashed)&q=" + Uri.EscapeDataString(query);
            var body = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, url), cancellationToken).ConfigureAwait(false);
            var list = Json.Deserialize<DriveFileList>(body);
            if (list?.Files == null)
            {
                return null;
            }

            foreach (var file in list.Files)
            {
                if (!file.Trashed && !string.IsNullOrEmpty(file.Id))
                {
                    return file.Id;
                }
            }

            return null;
        }

        /// <summary>
        /// Sends with a bearer token. 401: refresh the token once and retry. 429/5xx/network errors/timeouts:
        /// up to <see cref="MaxAttempts"/> attempts with backoff. Other errors throw <see cref="DriveApiException"/>.
        /// </summary>
        private async Task<string> SendAsync(Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
        {
            var refreshed = false;
            for (var attempt = 1; ; attempt++)
            {
                var token = await tokens.GetAccessTokenAsync(false, cancellationToken).ConfigureAwait(false);
                HttpResponseMessage response;
                try
                {
                    using (var request = createRequest())
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                        response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (Exception e) when (IsTransient(e, cancellationToken) && attempt < MaxAttempts)
                {
                    await Task.Delay(retryDelay(attempt), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                using (response)
                {
                    var body = response.Content == null ? "" : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        return body;
                    }

                    if (response.StatusCode == HttpStatusCode.Unauthorized && !refreshed)
                    {
                        refreshed = true;
                        await tokens.GetAccessTokenAsync(true, cancellationToken).ConfigureAwait(false);
                        attempt--;
                        continue;
                    }

                    var status = (int)response.StatusCode;
                    if ((status == 429 || status >= 500) && attempt < MaxAttempts)
                    {
                        await Task.Delay(retryDelay(attempt), cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    throw new DriveApiException(response.StatusCode, body);
                }
            }
        }

        private static bool IsTransient(Exception e, CancellationToken cancellationToken)
        {
            // TaskCanceledException without our token being cancelled is HttpClient's timeout.
            return e is HttpRequestException
                || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested);
        }

        private static string RequireId(string body)
        {
            var file = Json.Deserialize<DriveFile>(body);
            if (file == null || string.IsNullOrEmpty(file.Id))
            {
                throw new DriveApiException(HttpStatusCode.OK, "response without file id: " + body);
            }

            return file.Id;
        }

        internal static string EscapeQuery(string value)
        {
            return value.Replace("\\", "\\\\").Replace("'", "\\'");
        }
    }
}
