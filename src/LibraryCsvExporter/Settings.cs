using System;
using System.Collections.Generic;
using System.IO;
using Playnite.SDK;

namespace LibraryCsvExporter
{
    /// <summary>Persisted settings (serialized to the plugin's config.json by Playnite).</summary>
    public class LibraryCsvExporterSettings : ObservableObject
    {
        private string outputFolder = DefaultOutputFolder;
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
    }

    /// <summary>View model bound by <see cref="SettingsView"/>; implements Playnite's edit lifecycle.</summary>
    public class LibraryCsvExporterSettingsViewModel : ObservableObject, ISettings
    {
        private readonly LibraryCsvExporterPlugin plugin;
        private LibraryCsvExporterSettings editingClone;
        private LibraryCsvExporterSettings settings;

        public LibraryCsvExporterSettings Settings
        {
            get { return settings; }
            set { SetValue(ref settings, value); }
        }

        public RelayCommand BrowseCommand { get; }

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
        }

        public void BeginEdit()
        {
            editingClone = Settings.Clone();
        }

        public void CancelEdit()
        {
            if (editingClone != null)
            {
                Settings = editingClone;
            }
        }

        public void EndEdit()
        {
            plugin.SavePluginSettings(Settings);
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            var folder = Settings.OutputFolder;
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

            return errors.Count == 0;
        }
    }
}
