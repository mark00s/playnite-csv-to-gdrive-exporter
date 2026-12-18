using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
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

        private readonly object exportLock = new object();
        private readonly object scheduleLock = new object();
        private readonly LibraryCsvExporterSettingsViewModel settingsViewModel;

        private DateTime lastAutoExportUtc = DateTime.MinValue;
        private Timer pendingAutoExport;

        public override Guid Id { get; } = Guid.Parse("1371fea5-0bda-415b-b732-1135fe11875c");

        public LibraryCsvExporterPlugin(IPlayniteAPI api) : base(api)
        {
            settingsViewModel = new LibraryCsvExporterSettingsViewModel(this);
            Properties = new GenericPluginProperties { HasSettings = true };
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
            try
            {
                if (!Settings.ExportOnStartupIfStale)
                {
                    return;
                }

                var target = Path.Combine(Settings.GetEffectiveOutputFolder(), Exporter.FileName);
                var isStale = !File.Exists(target)
                    || DateTime.UtcNow - File.GetLastWriteTimeUtc(target) > StartupStaleAfter;
                if (isStale)
                {
                    RequestAutoExport("startup, last export older than 24 hours or missing");
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Library CSV export: startup check failed.");
            }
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
                    var result = RunExport();
                    var message = "Library CSV export: " + result.RowCount + " games written to " + result.FilePath;
                    if (result.SkippedCount > 0)
                    {
                        message += " (" + result.SkippedCount + " skipped, see Playnite log)";
                    }

                    Notify(message, NotificationType.Info);
                }
                catch (Exception e)
                {
                    logger.Error(e, "Library CSV export (manual) failed.");
                    Notify("Library CSV export failed: " + e.Message, NotificationType.Error);
                }
            });
        }

        private ExportResult RunExport()
        {
            // Serialize exports: a manual and an automatic export must not write concurrently.
            lock (exportLock)
            {
                var folder = Settings.GetEffectiveOutputFolder();
                logger.Info("Library CSV export started, target folder: " + folder);
                var result = Exporter.Export(PlayniteApi.Database, folder, logger);
                logger.Info("Library CSV export finished: " + result.RowCount + " games, "
                    + result.SkippedCount + " skipped, file: " + result.FilePath);
                return result;
            }
        }

        private void Notify(string text, NotificationType type)
        {
            try
            {
                var id = "LibraryCsvExporter_" + Guid.NewGuid().ToString("N");
                PlayniteApi.Notifications.Add(new NotificationMessage(id, text, type));
            }
            catch (Exception e)
            {
                logger.Error(e, "Library CSV export: failed to show notification.");
            }
        }
    }
}
