using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LibraryCsvExporter.GoogleDrive;
using Xunit;

namespace LibraryCsvExporter.Tests.GoogleDrive
{
    public class OAuthClientTests
    {
        /// <summary>Plays the browser: a stray favicon request, then Google's redirect to the loopback listener.</summary>
        internal static void SimulateBrowser(string authorizationUrl, string code, string stateOverride = null)
        {
            var query = OAuthClient.ParseQuery(new Uri(authorizationUrl).Query.TrimStart('?'));
            var redirect = query["redirect_uri"];
            var state = stateOverride ?? query["state"];
            Task.Run(async () =>
            {
                using (var browser = new HttpClient())
                {
                    (await browser.GetAsync(redirect + "favicon.ico")).Dispose();
                    var response = await browser.GetAsync(redirect + "?state=" + Uri.EscapeDataString(state)
                        + "&code=" + Uri.EscapeDataString(code) + "&scope=" + Uri.EscapeDataString(OAuthClient.Scope));
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                }
            });
        }

        [Fact]
        public void CodeChallenge_MatchesRfc7636Example()
        {
            Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
                OAuthClient.CreateCodeChallenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
        }

        [Fact]
        public void CodeVerifier_IsRandomBase64Url43Chars()
        {
            var a = OAuthClient.CreateCodeVerifier();
            var b = OAuthClient.CreateCodeVerifier();
            Assert.Equal(43, a.Length);
            Assert.NotEqual(a, b);
            Assert.Matches("^[A-Za-z0-9_-]+$", a);
        }

        [Fact]
        public void AuthorizationUrl_HasPkceOfflineAccessAndDriveFileScope()
        {
            var url = OAuthClient.BuildAuthorizationUrl("id.apps.googleusercontent.com", "http://127.0.0.1:5000/", "chal", "st");
            Assert.StartsWith(OAuthClient.AuthorizationEndpoint + "?", url);
            var query = OAuthClient.ParseQuery(new Uri(url).Query.TrimStart('?'));
            Assert.Equal("id.apps.googleusercontent.com", query["client_id"]);
            Assert.Equal("http://127.0.0.1:5000/", query["redirect_uri"]);
            Assert.Equal("code", query["response_type"]);
            Assert.Equal("https://www.googleapis.com/auth/drive.file", query["scope"]);
            Assert.Equal("chal", query["code_challenge"]);
            Assert.Equal("S256", query["code_challenge_method"]);
            Assert.Equal("st", query["state"]);
            Assert.Equal("offline", query["access_type"]);
            Assert.Equal("consent", query["prompt"]);
        }

        [Theory]
        [InlineData("GET /?state=s1&code=4%2F0Ab HTTP/1.1", true, "4/0Ab", null)]
        [InlineData("GET /?state=s1&error=access_denied HTTP/1.1", true, null, "access_denied")]
        [InlineData("GET /?state=s1 HTTP/1.1", true, null, "missing_code")]
        [InlineData("GET /?state=wrong&code=x HTTP/1.1", false, null, null)]
        [InlineData("GET /favicon.ico HTTP/1.1", false, null, null)]
        [InlineData("POST /?state=s1&code=x HTTP/1.1", false, null, null)]
        [InlineData("", false, null, null)]
        public void RedirectRequestLine_IsParsed(string line, bool isCallback, string code, string error)
        {
            var result = OAuthClient.ParseRedirectRequestLine(line, "s1");
            Assert.Equal(isCallback, result.IsCallback);
            Assert.Equal(code, result.Code);
            Assert.Equal(error, result.Error);
        }

        [Fact]
        public async Task Authorize_WrongStateIsIgnored_UntilCancelled()
        {
            var google = new FakeGoogle();
            var oauth = new OAuthClient(new HttpClient(google));
            var client = new OAuthClientCredentials("id.apps.googleusercontent.com", "secret", isCustom: false);
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    oauth.AuthorizeAsync(client, url => SimulateBrowser(url, "code", stateOverride: "forged"), cts.Token));
            }

            Assert.Equal(0, google.TokenRequests);
        }

        [Fact]
        public async Task Authorize_DeniedConsent_ThrowsOAuthError()
        {
            var google = new FakeGoogle();
            var oauth = new OAuthClient(new HttpClient(google));
            var client = new OAuthClientCredentials("id.apps.googleusercontent.com", "secret", isCustom: false);

            var e = await Assert.ThrowsAsync<OAuthException>(() => oauth.AuthorizeAsync(client, url =>
            {
                var query = OAuthClient.ParseQuery(new Uri(url).Query.TrimStart('?'));
                Task.Run(async () =>
                {
                    using (var browser = new HttpClient())
                    {
                        (await browser.GetAsync(query["redirect_uri"] + "?error=access_denied&state=" + query["state"])).Dispose();
                    }
                });
            }, CancellationToken.None));

            Assert.Equal("access_denied", e.Error);
            Assert.Equal(0, google.TokenRequests);
        }
    }
}
