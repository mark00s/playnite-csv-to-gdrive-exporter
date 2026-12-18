using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using LibraryCsvExporter.GoogleDrive;
using Playnite.SDK;

namespace LibraryCsvExporter
{
    /// <summary>Persisted settings (serialized to the plugin's config.json by Playnite).</summary>
    /// <remarks>Every public property is serialized: never add secrets or runtime status here.</remarks>
    public class LibraryCsvExporterSettings : ObservableObject
    {
        private string outputFolder = DefaultOutputFolder;
        private bool copyToFolder = true;
        private bool uploadToGoogleDrive;
        private bool useCustomOAuthClient;
        private string customOAuthClientId = "";
        private bool exportOnLibraryUpdate = true;
        private bool exportOnStartupIfStale = true;

        public static string DefaultOutputFolder
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "PlayniteExport");
            }
        }

        public string OutputFolder
        {
            get { return outputFolder; }
            set { SetValue(ref outputFolder, value); }
        }

        /// <summary>Copy the working copy into <see cref="OutputFolder"/> (v0.1 behavior; default on).</summary>
        public bool CopyToFolder
        {
            get { return copyToFolder; }
            set { SetValue(ref copyToFolder, value); }
        }

        /// <summary>Upload the working copy to My Drive/.playnite (default off).</summary>
        public bool UploadToGoogleDrive
        {
            get { return uploadToGoogleDrive; }
            set { SetValue(ref uploadToGoogleDrive, value); }
        }

        public bool UseCustomOAuthClient
        {
            get { return useCustomOAuthClient; }
            set { SetValue(ref useCustomOAuthClient, value); }
        }

        /// <summary>The custom client's secret is stored DPAPI-encrypted in plugin data, not here.</summary>
        public string CustomOAuthClientId
        {
            get { return customOAuthClientId; }
            set { SetValue(ref customOAuthClientId, value); }
        }

        public bool ExportOnLibraryUpdate
        {
            get { return exportOnLibraryUpdate; }
            set { SetValue(ref exportOnLibraryUpdate, value); }
        }

        public bool ExportOnStartupIfStale
        {
            get { return exportOnStartupIfStale; }
            set { SetValue(ref exportOnStartupIfStale, value); }
        }

        public LibraryCsvExporterSettings Clone()
        {
            return new LibraryCsvExporterSettings
            {
                OutputFolder = OutputFolder,
                CopyToFolder = CopyToFolder,
                UploadToGoogleDrive = UploadToGoogleDrive,
                UseCustomOAuthClient = UseCustomOAuthClient,
                CustomOAuthClientId = CustomOAuthClientId,
                ExportOnLibraryUpdate = ExportOnLibraryUpdate,
                ExportOnStartupIfStale = ExportOnStartupIfStale
            };
        }

        /// <summary>Folder actually used for export: the configured one, or the default if empty.</summary>
        /// <remarks>A method, not a property, so it is not serialized into the settings file.</remarks>
        public string GetEffectiveOutputFolder()
        {
            return string.IsNullOrWhiteSpace(OutputFolder) ? DefaultOutputFolder : OutputFolder.Trim();
        }

        /// <summary>Validation shared by the settings dialog and tests.</summary>
        internal static List<string> Validate(LibraryCsvExporterSettings settings, string customClientSecret, bool hasBuiltInClient)
        {
            var errors = new List<string>();
            var folder = settings.OutputFolder;
            if (!string.IsNullOrWhiteSpace(folder))
            {
                try
                {
                    if (!Path.IsPathRooted(folder.Trim()))
                    {
                        errors.Add("Output folder must be an absolute path.");
                    }
                }
                catch (ArgumentException)
                {
                    errors.Add("Output folder contains invalid characters.");
                }
            }

            if (settings.UseCustomOAuthClient)
            {
                if (!OAuthClientConfig.IsValidClientId(settings.CustomOAuthClientId))
                {
                    errors.Add("Custom OAuth client ID must end with " + OAuthClientConfig.ClientIdSuffix + ".");
                }

                if (string.IsNullOrWhiteSpace(customClientSecret))
                {
                    errors.Add("Custom OAuth client secret is empty.");
                }
            }
            else if (settings.UploadToGoogleDrive && !hasBuiltInClient)
            {
                errors.Add("This build has no built-in Google OAuth client. Enable \"Use my own OAuth client\" to upload to Google Drive.");
            }

            return errors;
        }
    }

    /// <summary>View model bound by <see cref="SettingsView"/>; implements Playnite's edit lifecycle.</summary>
    public class LibraryCsvExporterSettingsViewModel : ObservableObject, ISettings
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private readonly LibraryCsvExporterPlugin plugin;
        private LibraryCsvExporterSettings editingClone;
        private LibraryCsvExporterSettings settings;
        private string customClientSecret;
        private string driveStatus;
        private bool isDriveBusy;
        private CancellationTokenSource connectCancellation;
        private LibraryCsvExporterSettings connectedClientSettings;
        private bool connectAttempted;
        private string originalClientSecret;

        public LibraryCsvExporterSettings Settings
        {
            get { return settings; }
            set { SetValue(ref settings, value); }
        }

        /// <summary>Custom OAuth client secret being edited; saved encrypted on Save, never in config.json.</summary>
        public string CustomClientSecret
        {
            get { return customClientSecret; }
            set { SetValue(ref customClientSecret, value); }
        }

        public string WorkingFolder
        {
            get { return plugin.WorkingFolder; }
        }

        public bool HasBuiltInClient
        {
            get { return OAuthClientConfig.HasBuiltInClient; }
        }

        public string DriveStatus
        {
            get { return driveStatus; }
            private set { SetValue(ref driveStatus, value); }
        }

        public bool IsDriveBusy
        {
            get { return isDriveBusy; }
            private set
            {
                SetValue(ref isDriveBusy, value);
                OnPropertyChanged(nameof(IsDriveIdle));
            }
        }

        public bool IsDriveIdle
        {
            get { return !isDriveBusy; }
        }

        public RelayCommand BrowseCommand { get; }
        public RelayCommand OpenWorkingFolderCommand { get; }
        public RelayCommand ConnectCommand { get; }
        public RelayCommand CancelConnectCommand { get; }
        public RelayCommand DisconnectCommand { get; }
        public RelayCommand OpenCustomClientHelpCommand { get; }

        public LibraryCsvExporterSettingsViewModel(LibraryCsvExporterPlugin plugin)
        {
            this.plugin = plugin;
            Settings = plugin.LoadPluginSettings<LibraryCsvExporterSettings>() ?? new LibraryCsvExporterSettings();
            BrowseCommand = new RelayCommand(() =>
            {
                var folder = plugin.PlayniteApi.Dialogs.SelectFolder();
                if (!string.IsNullOrEmpty(folder))
                {
                    Settings.OutputFolder = folder;
                }
            });
            OpenWorkingFolderCommand = new RelayCommand(() =>
            {
                Directory.CreateDirectory(plugin.WorkingFolder);
                StartProcess(plugin.WorkingFolder);
            });
            ConnectCommand = new RelayCommand(Connect);
            CancelConnectCommand = new RelayCommand(() => connectCancellation?.Cancel());
            DisconnectCommand = new RelayCommand(Disconnect);
            OpenCustomClientHelpCommand = new RelayCommand(() => StartProcess(LibraryCsvExporterPlugin.CustomClientHelpUrl));
        }

        public void BeginEdit()
        {
            editingClone = Settings.Clone();
            connectedClientSettings = null;
            connectAttempted = false;
            originalClientSecret = plugin.DriveStore.LoadCustomClientSecret();
            CustomClientSecret = originalClientSecret ?? "";
            RefreshDriveStatus();
        }

        public void CancelEdit()
        {
            connectCancellation?.Cancel();
            if (editingClone != null)
            {
                Settings = editingClone;
            }

            if (connectedClientSettings != null)
            {
                // Connect is not undone by Cancel: keep the OAuth client the account was connected with.
                Settings.UseCustomOAuthClient = connectedClientSettings.UseCustomOAuthClient;
                Settings.CustomOAuthClientId = connectedClientSettings.CustomOAuthClientId;
                plugin.SavePluginSettings(Settings);
                connectedClientSettings = null;
            }
            else if (connectAttempted)
            {
                // Connect persisted the edited values but did not succeed: restore what was there before.
                plugin.DriveStore.SaveCustomClientSecret(originalClientSecret);
                plugin.SavePluginSettings(Settings);
            }

            connectAttempted = false;
        }

        public void EndEdit()
        {
            connectCancellation?.Cancel();
            connectedClientSettings = null;
            var state = plugin.Uploader.GetState();
            var hasToken = plugin.DriveStore.LoadRefreshToken() != null;

            plugin.DriveStore.SaveCustomClientSecret(Settings.UseCustomOAuthClient ? CustomClientSecret?.Trim() : null);
            plugin.SavePluginSettings(Settings);

            var newClient = plugin.ResolveOAuthClient();
            if (hasToken && state.ClientId != null && (newClient == null || newClient.ClientId != state.ClientId))
            {
                // Tokens belong to one OAuth client; with drive.file the new client cannot see the old folder either.
                plugin.Uploader.ForgetConnection();
                plugin.PlayniteApi.Dialogs.ShowMessage(
                    "The OAuth client changed, so the Google account was disconnected. Connect again in the plugin settings. "
                    + "The next upload creates a new \".playnite\" folder; you can delete the old one in Google Drive.",
                    "Library CSV Exporter");
            }
            else if (Settings.UploadToGoogleDrive && !plugin.Uploader.IsConnected)
            {
                plugin.PlayniteApi.Dialogs.ShowMessage(
                    "Upload to Google Drive is enabled, but no Google account is connected. Use \"Connect...\" in the plugin settings.",
                    "Library CSV Exporter");
            }
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = LibraryCsvExporterSettings.Validate(Settings, CustomClientSecret, OAuthClientConfig.HasBuiltInClient);
            return errors.Count == 0;
        }

        private void Connect()
        {
            var client = OAuthClientConfig.Resolve(Settings.UseCustomOAuthClient, Settings.CustomOAuthClientId, CustomClientSecret);
            if (client == null)
            {
                DriveStatus = Settings.UseCustomOAuthClient
                    ? "Enter a valid custom OAuth client ID and secret first."
                    : "This build has no built-in OAuth client. Use your own OAuth client.";
                return;
            }

            // Connect acts immediately with the values being edited: persist the custom client now, so the stored
            // token matches the client used for uploads even before the dialog is saved.
            connectAttempted = true;
            plugin.DriveStore.SaveCustomClientSecret(client.IsCustom ? client.ClientSecret : null);
            plugin.SavePluginSettings(Settings);

            IsDriveBusy = true;
            DriveStatus = "Waiting for sign-in in the browser (up to 5 minutes)...";
            connectCancellation = new CancellationTokenSource();
            var token = connectCancellation.Token;
            Task.Run(() => plugin.Uploader.ConnectAsync(StartProcess, token)).ContinueWith(t =>
            {
                string message = null;
                if (t.IsCanceled || t.Exception?.GetBaseException() is OperationCanceledException)
                {
                    message = "Sign-in cancelled or timed out.";
                }
                else if (t.IsFaulted)
                {
                    var e = t.Exception.GetBaseException();
                    logger.Error(e, "Google Drive: connect failed.");
                    message = "Sign-in failed: " + e.Message;
                }

                OnUiThread(() =>
                {
                    IsDriveBusy = false;
                    RefreshDriveStatus(message);
                    if (message == null)
                    {
                        connectedClientSettings = Settings.Clone();
                        plugin.RequestDriveUpload("connected");
                    }
                });
            });
        }

        private void Disconnect()
        {
            IsDriveBusy = true;
            DriveStatus = "Disconnecting...";
            Task.Run(() => plugin.Uploader.DisconnectAsync(CancellationToken.None)).ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    logger.Error(t.Exception.GetBaseException(), "Google Drive: disconnect failed.");
                }

                OnUiThread(() =>
                {
                    IsDriveBusy = false;
                    RefreshDriveStatus(t.IsFaulted ? "Disconnect failed: " + t.Exception.GetBaseException().Message : null);
                });
            });
        }

        private void RefreshDriveStatus(string prefix = null)
        {
            string status;
            try
            {
                var state = plugin.Uploader.GetState();
                if (plugin.Uploader.IsConnected)
                {
                    status = "Connected" + (string.IsNullOrEmpty(state.AccountEmail) ? "" : " as " + state.AccountEmail);
                    status += state.LastUploadUtc == null ? ", nothing uploaded yet." : ", last upload " + FormatUtc(state.LastUploadUtc) + ".";
                    if (!string.IsNullOrEmpty(state.LastError))
                    {
                        status += " Last error: " + state.LastError;
                    }
                }
                else if (state.NeedsReconnect)
                {
                    status = "Reconnect needed: " + state.LastError;
                }
                else
                {
                    status = "Not connected.";
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Google Drive: failed to read status.");
                status = "Status unavailable: " + e.Message;
            }

            DriveStatus = prefix == null ? status : prefix + " " + status;
        }

        private static string FormatUtc(string isoUtc)
        {
            DateTime value;
            return DateTime.TryParse(isoUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out value)
                ? value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : isoUtc;
        }

        private static void StartProcess(string target)
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }

        private static void OnUiThread(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                dispatcher.Invoke(action);
            }
        }
    }
}
