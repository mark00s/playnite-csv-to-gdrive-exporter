using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace LibraryCsvExporter
{
    public partial class SettingsView : UserControl
    {
        private bool syncingSecret;

        public SettingsView()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        // PasswordBox.Password cannot be bound; keep it in sync with the view model by hand.
        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            var oldModel = e.OldValue as LibraryCsvExporterSettingsViewModel;
            if (oldModel != null)
            {
                oldModel.PropertyChanged -= OnModelPropertyChanged;
            }

            var model = e.NewValue as LibraryCsvExporterSettingsViewModel;
            if (model != null)
            {
                model.PropertyChanged += OnModelPropertyChanged;
                SetSecretFromModel(model);
            }
        }

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LibraryCsvExporterSettingsViewModel.CustomClientSecret))
            {
                SetSecretFromModel((LibraryCsvExporterSettingsViewModel)sender);
            }
        }

        private void SetSecretFromModel(LibraryCsvExporterSettingsViewModel model)
        {
            var value = model.CustomClientSecret ?? "";
            if (CustomSecretBox.Password == value)
            {
                return;
            }

            syncingSecret = true;
            CustomSecretBox.Password = value;
            syncingSecret = false;
        }

        private void CustomSecretBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            var model = DataContext as LibraryCsvExporterSettingsViewModel;
            if (model != null && !syncingSecret)
            {
                model.CustomClientSecret = CustomSecretBox.Password;
            }
        }
    }
}
