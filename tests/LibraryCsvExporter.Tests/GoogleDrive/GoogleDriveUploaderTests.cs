using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LibraryCsvExporter.GoogleDrive;
using Xunit;

namespace LibraryCsvExporter.Tests.GoogleDrive
{
    public class GoogleDriveUploaderTests : IDisposable
    {
        private const string ClientId = "test-client.apps.googleusercontent.com";

        private readonly string tempDir;
        private readonly string workingCopy;
        private readonly DriveStateStore store;
        private readonly FakeGoogle google = new FakeGoogle();
        private OAuthClientCredentials client = new OAuthClientCredentials(ClientId, "test-secret", isCustom: false);
        private readonly GoogleDriveUploader uploader;

        public GoogleDriveUploaderTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "LibraryCsvExporterDriveTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            workingCopy = Path.Combine(tempDir, Exporter.FileName);
            store = new DriveStateStore(tempDir);
            uploader = new GoogleDriveUploader(store, () => client, null, google, _ => TimeSpan.Zero);
        }

        public void Dispose()
        {
            uploader.Dispose();
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }

        private void Connect()
        {
            store.SaveRefreshToken("rt-1");
            store.SaveState(new DriveState { ClientId = ClientId });
        }

        private void WriteCopy(string text)
        {
            File.WriteAllText(workingCopy, text, Encoding.UTF8);
        }

        private UploadOutcome Upload()
        {
            return uploader.UploadIfChangedAsync(workingCopy, CancellationToken.None).GetAwaiter().GetResult();
        }

        [Fact]
        public void NotConnected_WithoutToken_OrForAnotherClient()
        {
            Assert.False(uploader.IsConnected);

            Connect();
            Assert.True(uploader.IsConnected);

            client = new OAuthClientCredentials("other.apps.googleusercontent.com", "s", isCustom: true);
            Assert.False(uploader.IsConnected);

            client = null;
            Assert.False(uploader.IsConnected);
            Assert.Empty(google.Requests);
        }

        [Fact]
        public void FirstUpload_CreatesFolderAndFile()
        {
            Connect();
            WriteCopy("Name\r\nGame A\r\n");

            Assert.Equal(UploadOutcome.Uploaded, Upload());

            var folder = Assert.Single(google.Items.Values, i => i.IsFolder);
            Assert.Equal(".playnite", folder.Name);
            var file = Assert.Single(google.Items.Values, i => !i.IsFolder);
            Assert.Equal("playnite-library.csv", file.Name);
            Assert.Equal(folder.Id, file.Parent);
            Assert.Contains("Game A", file.Content);

            var state = store.LoadState();
            Assert.Equal(folder.Id, state.FolderId);
            Assert.Equal(file.Id, state.FileId);
            Assert.Equal(GoogleDriveUploader.ComputeSha256(workingCopy), state.LastUploadedSha256);
            Assert.NotNull(state.LastUploadUtc);
            Assert.Null(state.LastError);

            Assert.All(google.DriveRequests, r => Assert.Equal("Bearer at1", r.Authorization));
            var create = google.DriveRequests.Single(r => r.Method == "POST" && r.Url.Contains("/upload/"));
            Assert.StartsWith("multipart/related", create.ContentType);
            Assert.Contains("uploadType=multipart", create.Url);
        }

        [Fact]
        public void SameContent_IsNotUploadedAgain()
        {
            Connect();
            WriteCopy("Name\r\nGame A\r\n");
            Upload();
            var count = google.Requests.Count;

            Assert.Equal(UploadOutcome.Unchanged, Upload());
            Assert.Equal(count, google.Requests.Count);
            Assert.False(uploader.HasPendingUpload(workingCopy));
        }

        [Fact]
        public void ChangedContent_UpdatesTheSameFileId()
        {
            Connect();
            WriteCopy("Name\r\nGame A\r\n");
            Upload();
            var fileId = store.LoadState().FileId;

            WriteCopy("Name\r\nGame B\r\n");
            Assert.True(uploader.HasPendingUpload(workingCopy));
            Assert.Equal(UploadOutcome.Uploaded, Upload());

            Assert.Single(google.Items.Values, i => !i.IsFolder);
            Assert.Equal(fileId, store.LoadState().FileId);
            Assert.Contains("Game B", google.Items[fileId].Content);
            var patch = google.DriveRequests.Single(r => r.Method == "PATCH");
            Assert.Contains("uploadType=media", patch.Url);
            Assert.Equal("text/csv", patch.ContentType);
        }

        [Fact]
        public void DeletedFolder_IsCreatedAgain()
        {
            Connect();
            WriteCopy("v1");
            Upload();
            var oldFolder = store.LoadState().FolderId;
            google.Items.Clear();

            WriteCopy("v2");
            Upload();

            var state = store.LoadState();
            Assert.NotEqual(oldFolder, state.FolderId);
            Assert.True(google.Items[state.FolderId].IsFolder);
            Assert.Equal(state.FolderId, google.Items[state.FileId].Parent);
        }

        [Fact]
        public void TrashedFile_IsCreatedAgainInTheSameFolder()
        {
            Connect();
            WriteCopy("v1");
            Upload();
            var state = store.LoadState();
            google.Items[state.FileId].Trashed = true;

            WriteCopy("v2");
            Upload();

            var after = store.LoadState();
            Assert.Equal(state.FolderId, after.FolderId);
            Assert.NotEqual(state.FileId, after.FileId);
        }

        [Fact]
        public void AfterReinstall_ExistingFolderAndFileAreFoundNotDuplicated()
        {
            var folder = google.AddItem(".playnite", isFolder: true);
            var file = google.AddItem("playnite-library.csv", isFolder: false, parent: folder.Id, content: "old");
            Connect();
            WriteCopy("new");

            Upload();

            Assert.Equal(2, google.Items.Count);
            Assert.Equal(file.Id, store.LoadState().FileId);
            Assert.Equal("new", google.Items[file.Id].Content.Trim('﻿'));
        }

        [Fact]
        public void TransientErrors_AreRetried()
        {
            Connect();
            WriteCopy("v1");
            google.DriveFailures.Enqueue(HttpStatusCode.ServiceUnavailable);
            google.DriveFailures.Enqueue((HttpStatusCode)429);

            Assert.Equal(UploadOutcome.Uploaded, Upload());
        }

        [Fact]
        public void PersistentServerError_FailsAndKeepsUploadPending()
        {
            Connect();
            WriteCopy("v1");
            for (var i = 0; i < DriveClient.MaxAttempts; i++)
            {
                google.DriveFailures.Enqueue(HttpStatusCode.InternalServerError);
            }

            Assert.Throws<DriveApiException>(() => Upload());
            Assert.True(uploader.HasPendingUpload(workingCopy));
            Assert.NotNull(store.LoadState().LastError);
        }

        [Fact]
        public void Unauthorized_RefreshesTokenOnceAndRetries()
        {
            Connect();
            WriteCopy("v1");
            google.DriveFailures.Enqueue(HttpStatusCode.Unauthorized);

            Assert.Equal(UploadOutcome.Uploaded, Upload());
            Assert.Equal(2, google.TokenRequests);
            Assert.Equal("Bearer at2", google.DriveRequests.Last().Authorization);
        }

        [Fact]
        public void InvalidGrant_RequiresReconnectAndIsReportedOnce()
        {
            Connect();
            WriteCopy("v1");
            google.TokenError = "invalid_grant";

            var first = Assert.Throws<ReconnectRequiredException>(() => Upload());
            Assert.True(first.IsNew);
            Assert.True(store.LoadState().NeedsReconnect);
            Assert.False(uploader.IsConnected);
            Assert.False(uploader.HasPendingUpload(workingCopy));
            Assert.Throws<InvalidOperationException>(() => Upload());
        }

        [Fact]
        public async Task Disconnect_RevokesAndForgetsTheAccount()
        {
            Connect();
            await uploader.DisconnectAsync(CancellationToken.None);

            Assert.False(uploader.IsConnected);
            Assert.Null(store.LoadRefreshToken());
            var revoke = Assert.Single(google.Requests, r => r.Url == OAuthClient.RevokeEndpoint);
            Assert.Equal("token=rt-1", revoke.Body);
        }

        [Fact]
        public async Task Connect_ThroughLoopbackRedirect_StoresTokenAndEmail()
        {
            await uploader.ConnectAsync(url => OAuthClientTests.SimulateBrowser(url, "the-code"), CancellationToken.None);

            Assert.True(uploader.IsConnected);
            Assert.Equal("rt-new", store.LoadRefreshToken());
            var state = store.LoadState();
            Assert.Equal(ClientId, state.ClientId);
            Assert.Equal("player@example.com", state.AccountEmail);
            var exchange = google.Requests.First(r => r.Url == OAuthClient.TokenEndpoint);
            Assert.Contains("code=the-code", exchange.Body);
            Assert.Contains("grant_type=authorization_code", exchange.Body);
            Assert.Contains("code_verifier=", exchange.Body);
        }
    }
}
