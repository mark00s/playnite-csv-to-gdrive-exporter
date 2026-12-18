using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibraryCsvExporter.GoogleDrive;

namespace LibraryCsvExporter.Tests.GoogleDrive
{
    internal sealed class RecordedRequest
    {
        public string Method { get; set; }
        public string Url { get; set; }
        public string Authorization { get; set; }
        public string ContentType { get; set; }
        public string Body { get; set; }
    }

    internal sealed class FakeItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsFolder { get; set; }
        public string Parent { get; set; }
        public string Content { get; set; }
        public bool Trashed { get; set; }
    }

    /// <summary>In-memory stand-in for Google's token endpoint and the Drive v3 endpoints the plugin uses.</summary>
    internal sealed class FakeGoogle : HttpMessageHandler
    {
        private int nextId = 1;
        private int tokenCounter;

        public List<RecordedRequest> Requests { get; } = new List<RecordedRequest>();
        public Dictionary<string, FakeItem> Items { get; } = new Dictionary<string, FakeItem>();

        /// <summary>Queued status codes returned (before normal handling) for Drive API calls.</summary>
        public Queue<HttpStatusCode> DriveFailures { get; } = new Queue<HttpStatusCode>();

        /// <summary>When set, the token endpoint answers 400 with this OAuth error.</summary>
        public string TokenError { get; set; }

        public int TokenRequests
        {
            get { return Requests.Count(r => r.Url == OAuthClient.TokenEndpoint); }
        }

        public IEnumerable<RecordedRequest> DriveRequests
        {
            get { return Requests.Where(r => r.Url.StartsWith("https://www.googleapis.com/", StringComparison.Ordinal)); }
        }

        public FakeItem AddItem(string name, bool isFolder, string parent = null, string content = null)
        {
            var item = new FakeItem { Id = "id" + nextId++, Name = name, IsFolder = isFolder, Parent = parent, Content = content };
            Items[item.Id] = item;
            return item;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
            var url = request.RequestUri.ToString();
            Requests.Add(new RecordedRequest
            {
                Method = request.Method.Method,
                Url = url,
                Authorization = request.Headers.Authorization?.ToString(),
                ContentType = request.Content?.Headers.ContentType?.ToString(),
                Body = body
            });

            if (url == OAuthClient.TokenEndpoint)
            {
                if (TokenError != null)
                {
                    return Respond(HttpStatusCode.BadRequest, "{\"error\":\"" + TokenError + "\",\"error_description\":\"Bad\"}");
                }

                tokenCounter++;
                return Respond(HttpStatusCode.OK,
                    "{\"access_token\":\"at" + tokenCounter + "\",\"expires_in\":3599,\"refresh_token\":\"rt-new\",\"token_type\":\"Bearer\"}");
            }

            if (url == OAuthClient.RevokeEndpoint)
            {
                return Respond(HttpStatusCode.OK, "");
            }

            if (DriveFailures.Count > 0)
            {
                return Respond(DriveFailures.Dequeue(), "{\"error\":{\"message\":\"fake failure\"}}");
            }

            var path = request.RequestUri.AbsolutePath;
            var query = OAuthClient.ParseQuery(request.RequestUri.Query.TrimStart('?'));
            var method = request.Method.Method;

            if (method == "GET" && path == "/drive/v3/about")
            {
                return Respond(HttpStatusCode.OK, "{\"user\":{\"emailAddress\":\"player@example.com\"}}");
            }

            if (method == "GET" && path == "/drive/v3/files")
            {
                var q = query["q"];
                var wantsFolder = q.Contains("mimeType");
                var matches = Items.Values.Where(i => !i.Trashed && i.IsFolder == wantsFolder
                    && q.Contains("name = '" + i.Name + "'")
                    && (wantsFolder || q.Contains("'" + i.Parent + "' in parents")));
                return Respond(HttpStatusCode.OK, "{\"files\":[" + string.Join(",", matches.Select(Describe)) + "]}");
            }

            if (method == "GET" && path.StartsWith("/drive/v3/files/", StringComparison.Ordinal))
            {
                FakeItem item;
                return Items.TryGetValue(path.Substring("/drive/v3/files/".Length), out item)
                    ? Respond(HttpStatusCode.OK, Describe(item))
                    : Respond(HttpStatusCode.NotFound, "{\"error\":{\"code\":404}}");
            }

            if (method == "POST" && path == "/drive/v3/files")
            {
                var name = Between(body, "\"name\":\"", "\"");
                var item = AddItem(name, isFolder: true);
                return Respond(HttpStatusCode.OK, "{\"id\":\"" + item.Id + "\"}");
            }

            if (method == "POST" && path == "/upload/drive/v3/files")
            {
                var name = Between(body, "\"name\":\"", "\"");
                var parent = Between(body, "\"parents\":[\"", "\"");
                var item = AddItem(name, isFolder: false, parent: parent, content: body);
                return Respond(HttpStatusCode.OK, "{\"id\":\"" + item.Id + "\"}");
            }

            if (method == "PATCH" && path.StartsWith("/upload/drive/v3/files/", StringComparison.Ordinal))
            {
                FakeItem item;
                if (!Items.TryGetValue(path.Substring("/upload/drive/v3/files/".Length), out item))
                {
                    return Respond(HttpStatusCode.NotFound, "{}");
                }

                item.Content = body;
                return Respond(HttpStatusCode.OK, "{\"id\":\"" + item.Id + "\"}");
            }

            return Respond(HttpStatusCode.BadRequest, "unexpected request " + method + " " + url);
        }

        private static string Describe(FakeItem item)
        {
            return "{\"id\":\"" + item.Id + "\",\"name\":\"" + item.Name + "\",\"trashed\":" + (item.Trashed ? "true" : "false") + "}";
        }

        private static string Between(string text, string start, string end)
        {
            var i = text.IndexOf(start, StringComparison.Ordinal);
            if (i < 0)
            {
                return null;
            }

            i += start.Length;
            return text.Substring(i, text.IndexOf(end, i, StringComparison.Ordinal) - i);
        }

        private static HttpResponseMessage Respond(HttpStatusCode status, string json)
        {
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
