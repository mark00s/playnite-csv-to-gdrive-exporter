using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using LibraryCsvExporter.GoogleDrive;
using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Plugins;

namespace LibraryCsvExporter
{
    public class LibraryCsvExporterPlugin : GenericPlugin
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        internal static readonly TimeSpan AutoExportMinInterval = TimeSpan.FromMinutes(5);
        internal static readonly TimeSpan StartupStaleAfter = TimeSpan.FromHours(24);
        internal const string CustomClientHelpUrl =
            "https://github.com/mark00s/playnite-csv-to-gdrive-exporter#use-your-own-google-oauth-client";
        private const string ReconnectNotificationId = "LibraryCsvExporter_GoogleDriveReconnect";

        private readonly object exportLock = new object();
        private readonly object scheduleLock = new object();
        private readonly LibraryCsvExporterSettingsViewModel settingsViewModel;

        private DateTime lastAutoExportUtc = DateTime.MinValue;
        private Timer pendingAutoExport;

        public override Guid Id { get; } = Guid.Parse("1371fea5-0bda-415b-b732-1135fe11875c");

        public LibraryCsvExporterPlugin(IPlayniteAPI api) : base(api)
        {
            // .NET Framework 4.6.2 may not offer TLS 1.2 by default; Google APIs require it. Additive only.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            WorkingFolder = GetPluginUserDataPath();
            DriveStore = new DriveStateStore(WorkingFolder);
            Uploader = new GoogleDriveUploader(DriveStore, ResolveOAuthClient, logger);
            settingsViewModel = new LibraryCsvExporterSettingsViewModel(this);
            Properties = new GenericPluginProperties { HasSettings = true };
        }

        /// <summary>Plugin data folder holding the working copy, its backup and the Google Drive state.</summary>
        internal string WorkingFolder { get; }

        internal DriveStateStore DriveStore { get; }

        internal GoogleDriveUploader Uploader { get; }

        private string WorkingCopyPath
        {
            get { return Path.Combine(WorkingFolder, Exporter.FileName); }
        }

        /// <summary>OAuth client for the saved settings (built-in or the user's own), or null if none is available.</summary>
        internal OAuthClientCredentials ResolveOAuthClient()
        {
            var settings = settingsViewModel?.Settings;
            if (settings == null)
            {
                return null;
            }

            return OAuthClientConfig.Resolve(
                settings.UseCustomOAuthClient,
                settings.CustomOAuthClientId,
                settings.UseCustomOAuthClient ? DriveStore.LoadCustomClientSecret() : null);
        }

        private LibraryCsvExporterSettings Settings
        {
            get { return settingsViewModel.Settings; }
        }

        public override ISettings GetSettings(bool firstRunSettings)
        {
            return settingsViewModel;
        }

        public override UserControl GetSettingsView(bool firstRunSettings)
        {
            return new SettingsView { DataContext = settingsViewModel };
        }

        public override IEnumerable<MainMenuItem> GetMainMenuItems(GetMainMenuItemsArgs args)
        {
            yield return new MainMenuItem
            {
                Description = "Export library to CSV",
                MenuSection = "@Library CSV Exporter",
                Action = _ => ExportManually()
            };
        }

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            if (!Settings.ExportOnLibraryUpdate)
            {
                return;
            }

            RequestAutoExport("library update");
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            Task.Run(() =>
            {
                try
                {
                    // The working copy is the source of truth, whatever destinations are enabled.
                    var target = WorkingCopyPath;
                    var isStale = !File.Exists(target)
                        || DateTime.UtcNow - File.GetLastWriteTimeUtc(target) > StartupStaleAfter;
                    if (Settings.ExportOnStartupIfStale && isStale)
                    {
                        RequestAutoExport("startup, last export older than 24 hours or missing");
                        return;
                    }

                    if (Settings.UploadToGoogleDrive && Uploader.HasPendingUpload(target))
                    {
                        RequestDriveUpload("startup, previous upload did not finish");
                    }
                }
                catch (Exception e)
                {
                    logger.Error(e, "Library CSV export: startup check failed.");
                }
            });
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            lock (scheduleLock)
            {
                pendingAutoExport?.Dispose();
                pendingAutoExport = null;
            }
        }

        /// <summary>
        /// Debounced automatic export: at most once per <see cref="AutoExportMinInterval"/>.
        /// A request inside the window is not dropped; it is coalesced into one trailing export
        /// at the end of the window, so the file always ends up reflecting the latest library.
        /// </summary>
        private void RequestAutoExport(string reason)
        {
            lock (scheduleLock)
            {
                var sinceLast = DateTime.UtcNow - lastAutoExportUtc;
                if (sinceLast >= AutoExportMinInterval)
                {
                    lastAutoExportUtc = DateTime.UtcNow;
                    logger.Info("Library CSV export triggered by " + reason + ".");
                    Task.Run(() => RunAutoExport());
                    return;
                }

                if (pendingAutoExport != null)
                {
                    logger.Debug("Library CSV export already scheduled; coalescing request (" + reason + ").");
                    return;
                }

                var delay = AutoExportMinInterval - sinceLast;
                logger.Info("Library CSV export debounced (" + reason + "); scheduled in " + (int)delay.TotalSeconds + " s.");
                pendingAutoExport = new Timer(_ =>
                {
                    lock (scheduleLock)
                    {
                        pendingAutoExport?.Dispose();
                        pendingAutoExport = null;
                        lastAutoExportUtc = DateTime.UtcNow;
                    }

                    RunAutoExport();
                }, null, delay, Timeout.InfiniteTimeSpan);
            }
        }

        private void RunAutoExport()
        {
            try
            {
                RunExport();
            }
            catch (Exception e)
            {
                // Automatic exports fail silently (log only); never crash Playnite.
                logger.Error(e, "Library CSV export (automatic) failed.");
            }
        }

        private void ExportManually()
        {
            Task.Run(() =>
            {
                try
                {
                    var summary = RunExport();
                    var result = summary.Export;
                    var message = "Library CSV export: " + result.RowCount + " games exported";
                    if (result.SkippedCount > 0)
                    {
                        message += " (" + result.SkippedCount + " skipped, see Playnite log)";
                    }

                    message += ".";
                    if (summary.FolderResult != null)
                    {
                        message += " Folder: " + summary.FolderResult + ".";
                    }

                    if (summary.DriveResult != null)
                    {
                        message += " Google Drive: " + summary.DriveResult + ".";
                    }

                    if (summary.FolderResult == null && summary.DriveResult == null)
                    {
                        message += " Working copy: " + result.FilePath + ".";
                    }

                    Notify(message, summary.HasFailure ? NotificationType.Error : NotificationType.Info);
                }
                catch (Exception e)
                {
                    logger.Error(e, "Library CSV export (manual) failed.");
                    Notify("Library CSV export failed: " + e.Message, NotificationType.Error);
                }
            });
        }

        /// <summary>
        /// Writes the working copy, then publishes it to each enabled destination. Destinations are independent:
        /// a failure in one is logged and reported and does not stop the other. The working copy must succeed.
        /// </summary>
        private ExportSummary RunExport()
        {
            // Serialize exports: a manual and an automatic export must not write concurrently.
            lock (exportLock)
            {
                logger.Info("Library CSV export started, working folder: " + WorkingFolder);
                var result = Exporter.Export(PlayniteApi.Database, WorkingFolder, logger);
                logger.Info("Library CSV export finished: " + result.RowCount + " games, "
                    + result.SkippedCount + " skipped, file: " + result.FilePath);

                var summary = new ExportSummary { Export = result };
                if (Settings.CopyToFolder)
                {
                    var folder = Settings.GetEffectiveOutputFolder();
                    try
                    {
                        var copied = Exporter.CopyToFolder(result.FilePath, folder);
                        logger.Info("Library CSV export copied to " + copied);
                        summary.FolderResult = "OK (" + copied + ")";
                    }
                    catch (Exception e)
                    {
                        logger.Error(e, "Library CSV export: copy to folder " + folder + " failed.");
                        summary.FolderResult = "failed: " + e.Message;
                        summary.HasFailure = true;
                    }
                }

                if (Settings.UploadToGoogleDrive)
                {
                    bool failed;
                    summary.DriveResult = UploadToDrive(result.FilePath, out failed);
                    summary.HasFailure |= failed;
                }

                return summary;
            }
        }

        /// <summary>Uploads the working copy (if Google Drive is enabled and connected) without exporting again.</summary>
        internal void RequestDriveUpload(string reason)
        {
            Task.Run(() =>
            {
                try
                {
                    lock (exportLock)
                    {
                        if (!Settings.UploadToGoogleDrive || !File.Exists(WorkingCopyPath))
                        {
                            return;
                        }

                        logger.Info("Google Drive upload triggered by " + reason + ".");
                        bool failed;
                        UploadToDrive(WorkingCopyPath, out failed);
                    }
                }
                catch (Exception e)
                {
                    logger.Error(e, "Google Drive upload failed.");
                }
            });
        }

        /// <summary>Returns a short status for notifications. Never throws; never calls the network unless connected.</summary>
        private string UploadToDrive(string workingCopy, out bool failed)
        {
            failed = true;
            if (ResolveOAuthClient() == null)
            {
                logger.Warn("Google Drive upload skipped: no OAuth client configured.");
                return "skipped, no OAuth client configured";
            }

            if (!Uploader.IsConnected)
            {
                var needsReconnect = Uploader.GetState().NeedsReconnect;
                logger.Warn("Google Drive upload skipped: " + (needsReconnect ? "reconnect needed." : "not connected."));
                return needsReconnect ? "reconnect needed (plugin settings)" : "not connected (plugin settings)";
            }

            try
            {
                var outcome = Uploader.UploadIfChangedAsync(workingCopy, CancellationToken.None).GetAwaiter().GetResult();
                failed = false;
                logger.Info("Google Drive upload: " + outcome + ".");
                return outcome == UploadOutcome.Uploaded ? "uploaded" : "unchanged, not uploaded";
            }
            catch (ReconnectRequiredException e)
            {
                logger.Error(e, "Google Drive upload: reconnect required.");
                if (e.IsNew)
                {
                    Notify("Library CSV Exporter: Google Drive access was revoked or expired. Reconnect in the plugin settings.",
                        NotificationType.Error, ReconnectNotificationId);
                }

                return "reconnect needed (plugin settings)";
            }
            catch (Exception e)
            {
                logger.Error(e, "Google Drive upload failed; it will be retried on the next export or Playnite start.");
                return "failed (" + e.Message + "), will retry";
            }
        }

        private sealed class ExportSummary
        {
            public ExportResult Export { get; set; }
            public string FolderResult { get; set; }
            public string DriveResult { get; set; }
            public bool HasFailure { get; set; }
        }

        private void Notify(string text, NotificationType type, string fixedId = null)
        {
            try
            {
                var id = fixedId ?? "LibraryCsvExporter_" + Guid.NewGuid().ToString("N");
                PlayniteApi.Notifications.Add(new NotificationMessage(id, text, type));
            }
            catch (Exception e)
            {
                logger.Error(e, "Library CSV export: failed to show notification.");
            }
        }
    }
}
