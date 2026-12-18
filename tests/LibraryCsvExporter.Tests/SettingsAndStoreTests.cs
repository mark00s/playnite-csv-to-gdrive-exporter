using System;
using System.IO;
using System.Linq;
using System.Text;
using LibraryCsvExporter.GoogleDrive;
using Xunit;

namespace LibraryCsvExporter.Tests
{
    public class SettingsAndStoreTests : IDisposable
    {
        private const string ValidId = "123-abc.apps.googleusercontent.com";
        private readonly string tempDir;

        public SettingsAndStoreTests()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "LibraryCsvExporterSettingsTests_" + Guid.NewGuid().ToString("N"));
        }

        public void Dispose()
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void Defaults_KeepV01Behavior()
        {
            // A v0.1 config.json has none of the new properties, so the field initializers apply.
            var settings = new LibraryCsvExporterSettings();
            Assert.True(settings.CopyToFolder);
            Assert.False(settings.UploadToGoogleDrive);
            Assert.False(settings.UseCustomOAuthClient);
            Assert.True(settings.ExportOnLibraryUpdate);
            Assert.True(settings.ExportOnStartupIfStale);
        }

        [Fact]
        public void Clone_CopiesEveryPersistedProperty()
        {
            var settings = new LibraryCsvExporterSettings
            {
                OutputFolder = @"X:\out",
                CopyToFolder = false,
                UploadToGoogleDrive = true,
                UseCustomOAuthClient = true,
                CustomOAuthClientId = ValidId,
                ExportOnLibraryUpdate = false,
                ExportOnStartupIfStale = false
            };

            var clone = settings.Clone();
            foreach (var property in typeof(LibraryCsvExporterSettings).GetProperties().Where(p => p.CanRead && p.CanWrite))
            {
                Assert.Equal(property.GetValue(settings), property.GetValue(clone));
            }
        }

        [Fact]
        public void PersistedSettings_HaveNoSecrets()
        {
            // Playnite serializes every public property into config.json.
            var names = typeof(LibraryCsvExporterSettings).GetProperties().Select(p => p.Name).ToList();
            Assert.DoesNotContain(names, n => n.IndexOf("Secret", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.DoesNotContain(names, n => n.IndexOf("Token", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [Fact]
        public void Validate_CustomClient()
        {
            var settings = new LibraryCsvExporterSettings { UseCustomOAuthClient = true, CustomOAuthClientId = "not-an-id" };
            Assert.Equal(2, LibraryCsvExporterSettings.Validate(settings, "", hasBuiltInClient: true).Count);

            settings.CustomOAuthClientId = ValidId;
            Assert.Empty(LibraryCsvExporterSettings.Validate(settings, "secret", hasBuiltInClient: false));
        }

        [Fact]
        public void Validate_UploadWithoutAnyClient_IsAnError()
        {
            var settings = new LibraryCsvExporterSettings { UploadToGoogleDrive = true };
            Assert.Single(LibraryCsvExporterSettings.Validate(settings, null, hasBuiltInClient: false));
            Assert.Empty(LibraryCsvExporterSettings.Validate(settings, null, hasBuiltInClient: true));
        }

        [Fact]
        public void Validate_RelativeOutputFolder_IsAnError()
        {
            var settings = new LibraryCsvExporterSettings { OutputFolder = "relative" };
            Assert.Single(LibraryCsvExporterSettings.Validate(settings, null, hasBuiltInClient: true));
        }

        [Fact]
        public void ResolveClient_PrefersCustomOnlyWhenEnabled()
        {
            var builtIn = OAuthClientConfig.Resolve(false, ValidId, "custom", "builtin.apps.googleusercontent.com", "b-secret");
            Assert.Equal("builtin.apps.googleusercontent.com", builtIn.ClientId);
            Assert.False(builtIn.IsCustom);

            var custom = OAuthClientConfig.Resolve(true, " " + ValidId + " ", " custom ", "builtin.apps.googleusercontent.com", "b-secret");
            Assert.Equal(ValidId, custom.ClientId);
            Assert.Equal("custom", custom.ClientSecret);
            Assert.True(custom.IsCustom);

            Assert.Null(OAuthClientConfig.Resolve(false, ValidId, "custom", "", ""));
            Assert.Null(OAuthClientConfig.Resolve(true, ValidId, "", "builtin.apps.googleusercontent.com", "b-secret"));
            Assert.Null(OAuthClientConfig.Resolve(true, "bad", "custom", "builtin.apps.googleusercontent.com", "b-secret"));
        }

        [Fact]
        public void Store_EncryptsTokenAndSecret_AndClearConnectionKeepsSecret()
        {
            var store = new DriveStateStore(tempDir);
            store.SaveRefreshToken("refresh-123");
            store.SaveCustomClientSecret("secret-456");
            store.SaveState(new DriveState { ClientId = ValidId, FileId = "f1" });

            Assert.Equal("refresh-123", store.LoadRefreshToken());
            Assert.Equal("secret-456", store.LoadCustomClientSecret());
            Assert.Equal("f1", store.LoadState().FileId);
            var tokenBytes = File.ReadAllBytes(Path.Combine(tempDir, DriveStateStore.TokenFileName));
            Assert.DoesNotContain("refresh-123", Encoding.UTF8.GetString(tokenBytes));
            Assert.DoesNotContain("refresh-123", File.ReadAllText(Path.Combine(tempDir, DriveStateStore.StateFileName)));

            store.ClearConnection();
            Assert.Null(store.LoadRefreshToken());
            Assert.Null(store.LoadState().FileId);
            Assert.Equal("secret-456", store.LoadCustomClientSecret());

            store.SaveCustomClientSecret(null);
            Assert.Null(store.LoadCustomClientSecret());
        }

        [Fact]
        public void CopyToFolder_CopiesBytesAndKeepsBackup()
        {
            var work = Path.Combine(tempDir, "work");
            var target = Path.Combine(tempDir, "target");
            Directory.CreateDirectory(work);
            var source = Path.Combine(work, Exporter.FileName);

            File.WriteAllBytes(source, new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a', 13, 10 });
            var copied = Exporter.CopyToFolder(source, target);
            Assert.Equal(Path.Combine(target, Exporter.FileName), copied);
            Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(copied));

            File.WriteAllBytes(source, new byte[] { (byte)'b' });
            Exporter.CopyToFolder(source, target);
            Assert.Equal(new[] { (byte)'b' }, File.ReadAllBytes(copied));
            Assert.Equal((byte)'a', File.ReadAllBytes(Path.Combine(target, Exporter.BackupFileName))[3]);
            Assert.Equal(
                new[] { Exporter.FileName, Exporter.BackupFileName }.OrderBy(x => x),
                Directory.GetFiles(target).Select(Path.GetFileName).OrderBy(x => x));
        }

        [Fact]
        public void CopyToFolder_SameFolderAsWorkingCopy_IsNoOp()
        {
            Directory.CreateDirectory(tempDir);
            var source = Path.Combine(tempDir, Exporter.FileName);
            File.WriteAllText(source, "x");

            Assert.Equal(source, Exporter.CopyToFolder(source, tempDir));
            Assert.Equal("x", File.ReadAllText(source));
            Assert.False(File.Exists(Path.Combine(tempDir, Exporter.BackupFileName)));
        }
    }
}
