using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Playnite.SDK;

namespace LibraryCsvExporter.GoogleDrive
{
    internal enum UploadOutcome
    {
        Uploaded,
        Unchanged
    }

    /// <summary>The stored account cannot be used any more (token revoked or expired); shown once, then status only.</summary>
    internal sealed class ReconnectRequiredException : Exception
    {
        public ReconnectRequiredException(string message, bool isNew, Exception inner) : base(message, inner)
        {
            IsNew = isNew;
        }

        /// <summary>True the first time this condition is detected (notify the user once).</summary>
        public bool IsNew { get; }
    }

    /// <summary>
    /// Google Drive destination: uploads the working copy to <c>My Drive/.playnite/playnite-library.csv</c>,
    /// keeping one file id across exports. Makes network calls only when connected (refresh token for the current client).
    /// </summary>
    internal sealed class GoogleDriveUploader : IDisposable
    {
        public const string FolderName = ".playnite";
        public const string CsvMimeType = "text/csv";

        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

        private readonly DriveStateStore store;
        private readonly Func<OAuthClientCredentials> credentials;
        private readonly ILogger logger;
        private readonly HttpClient http;
        private readonly OAuthClient oauth;
        private readonly Func<int, TimeSpan> retryDelay;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

        private string cachedAccessToken;
        private DateTime cachedAccessTokenExpiresUtc;
        private string cachedForClientId;

        /// <param name="credentials">Current OAuth client (from settings), or null when none is available.</param>
        /// <param name="handler">HTTP handler; tests pass a fake.</param>
        public GoogleDriveUploader(DriveStateStore store, Func<OAuthClientCredentials> credentials, ILogger logger,
            HttpMessageHandler handler = null, Func<int, TimeSpan> retryDelay = null)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            this.credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
            this.logger = logger;
            this.retryDelay = retryDelay;
            http = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            http.Timeout = RequestTimeout;
            oauth = new OAuthClient(http);
        }

        public DriveStateStore Store
        {
            get { return store; }
        }

        /// <summary>A refresh token exists for the current OAuth client and Google has not rejected it.</summary>
        public bool IsConnected
        {
            get
            {
                var client = credentials();
                if (client == null || store.LoadRefreshToken() == null)
                {
                    return false;
                }

                var state = store.LoadState();
                return state.ClientId == client.ClientId && !state.NeedsReconnect;
            }
        }

        public DriveState GetState()
        {
            return store.LoadState();
        }

        /// <summary>Signs in through the system browser and stores the refresh token. Previous connection is replaced.</summary>
        public async Task ConnectAsync(Action<string> openBrowser, CancellationToken cancellationToken)
        {
            var client = credentials() ?? throw new InvalidOperationException("No OAuth client is configured.");
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var token = await oauth.AuthorizeAsync(client, openBrowser, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(token.RefreshToken))
                {
                    throw new OAuthException("no_refresh_token", "Google did not return a refresh token");
                }

                store.ClearConnection();
                store.SaveRefreshToken(token.RefreshToken);
                CacheAccessToken(client, token);
                var state = new DriveState { ClientId = client.ClientId };
                store.SaveState(state);

                try
                {
                    state.AccountEmail = await CreateDriveClient(client).GetUserEmailAsync(cancellationToken).ConfigureAwait(false);
                    store.SaveState(state);
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    // The label is cosmetic; the connection works without it.
                    logger?.Warn(e, "Google Drive: could not read the account e-mail.");
                }
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>Revokes the token (best effort) and forgets the connection. Files in Drive are kept.</summary>
        public async Task DisconnectAsync(CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var refreshToken = store.LoadRefreshToken();
                if (refreshToken != null)
                {
                    try
                    {
                        if (!await oauth.RevokeAsync(refreshToken, cancellationToken).ConfigureAwait(false))
                        {
                            logger?.Warn("Google Drive: token revoke was not accepted (already revoked?).");
                        }
                    }
                    catch (Exception e) when (!(e is OperationCanceledException))
                    {
                        logger?.Warn(e, "Google Drive: token revoke failed; forgetting the token locally anyway.");
                    }
                }

                ForgetConnection();
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>Forgets the connection without network calls (e.g. after switching OAuth client).</summary>
        public void ForgetConnection()
        {
            store.ClearConnection();
            cachedAccessToken = null;
            cachedForClientId = null;
        }

        /// <summary>True when connected and the working copy differs from the last uploaded content.</summary>
        public bool HasPendingUpload(string workingCopyPath)
        {
            return IsConnected && File.Exists(workingCopyPath)
                && !string.Equals(ComputeSha256(workingCopyPath), store.LoadState().LastUploadedSha256, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Uploads the working copy unless its content equals the last upload. Creates <see cref="FolderName"/> and the file
        /// when they are missing (first upload, deleted by the user, or reinstall).
        /// </summary>
        public async Task<UploadOutcome> UploadIfChangedAsync(string workingCopyPath, CancellationToken cancellationToken)
        {
            var client = credentials() ?? throw new InvalidOperationException("No OAuth client is configured.");
            if (!IsConnected)
            {
                throw new InvalidOperationException("Google Drive is not connected.");
            }

            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var content = File.ReadAllBytes(workingCopyPath);
                var hash = ComputeSha256(content);
                var state = store.LoadState();
                if (string.Equals(hash, state.LastUploadedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return UploadOutcome.Unchanged;
                }

                try
                {
                    var drive = CreateDriveClient(client);
                    var fileName = Path.GetFileName(Exporter.FileName);

                    if (string.IsNullOrEmpty(state.FolderId) || !await drive.ExistsAsync(state.FolderId, cancellationToken).ConfigureAwait(false))
                    {
                        state.FileId = null;
                        state.FolderId = await drive.FindFolderAsync(FolderName, cancellationToken).ConfigureAwait(false)
                            ?? await drive.CreateFolderAsync(FolderName, cancellationToken).ConfigureAwait(false);
                        store.SaveState(state);
                    }

                    if (!string.IsNullOrEmpty(state.FileId) && !await drive.ExistsAsync(state.FileId, cancellationToken).ConfigureAwait(false))
                    {
                        state.FileId = null;
                    }

                    if (string.IsNullOrEmpty(state.FileId))
                    {
                        state.FileId = await drive.FindFileAsync(state.FolderId, fileName, cancellationToken).ConfigureAwait(false);
                    }

                    if (string.IsNullOrEmpty(state.FileId))
                    {
                        state.FileId = await drive.CreateFileAsync(state.FolderId, fileName, content, CsvMimeType, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        await drive.UpdateFileContentAsync(state.FileId, content, CsvMimeType, cancellationToken).ConfigureAwait(false);
                    }

                    state.LastUploadedSha256 = hash;
                    state.LastUploadUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                    state.LastError = null;
                    store.SaveState(state);
                    return UploadOutcome.Uploaded;
                }
                catch (OAuthException e) when (e.RequiresReconnect)
                {
                    var isNew = !state.NeedsReconnect;
                    state.NeedsReconnect = true;
                    state.LastError = "Google rejected the sign-in (" + e.Error + "). Reconnect in the plugin settings.";
                    store.SaveState(state);
                    cachedAccessToken = null;
                    throw new ReconnectRequiredException(state.LastError, isNew, e);
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    state.LastError = e.Message;
                    store.SaveState(state);
                    throw;
                }
            }
            finally
            {
                gate.Release();
            }
        }

        public void Dispose()
        {
            http.Dispose();
            gate.Dispose();
        }

        private DriveClient CreateDriveClient(OAuthClientCredentials client)
        {
            return new DriveClient(http, new TokenProvider(this, client), retryDelay);
        }

        private async Task<string> GetAccessTokenAsync(OAuthClientCredentials client, bool forceRefresh, CancellationToken cancellationToken)
        {
            if (!forceRefresh && cachedAccessToken != null && cachedForClientId == client.ClientId
                && DateTime.UtcNow < cachedAccessTokenExpiresUtc)
            {
                return cachedAccessToken;
            }

            var refreshToken = store.LoadRefreshToken() ?? throw new OAuthException("invalid_grant", "no stored refresh token");
            var token = await oauth.RefreshAsync(client, refreshToken, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(token.RefreshToken) && token.RefreshToken != refreshToken)
            {
                store.SaveRefreshToken(token.RefreshToken);
            }

            CacheAccessToken(client, token);
            return cachedAccessToken;
        }

        private void CacheAccessToken(OAuthClientCredentials client, TokenResponse token)
        {
            cachedAccessToken = token.AccessToken;
            cachedForClientId = client.ClientId;
            // Refresh a minute early; Google's access tokens live about an hour.
            var lifetime = token.ExpiresIn > 120 ? token.ExpiresIn - 60 : 60;
            cachedAccessTokenExpiresUtc = DateTime.UtcNow.AddSeconds(lifetime);
        }

        internal static string ComputeSha256(string path)
        {
            return ComputeSha256(File.ReadAllBytes(path));
        }

        internal static string ComputeSha256(byte[] content)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(content)).Replace("-", "").ToLowerInvariant();
            }
        }

        private sealed class TokenProvider : IAccessTokenProvider
        {
            private readonly GoogleDriveUploader owner;
            private readonly OAuthClientCredentials client;

            public TokenProvider(GoogleDriveUploader owner, OAuthClientCredentials client)
            {
                this.owner = owner;
                this.client = client;
            }

            public Task<string> GetAccessTokenAsync(bool forceRefresh, CancellationToken cancellationToken)
            {
                return owner.GetAccessTokenAsync(client, forceRefresh, cancellationToken);
            }
        }
    }
}
