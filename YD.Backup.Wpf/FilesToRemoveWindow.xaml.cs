using System.Windows;

namespace YD.Backup
{
    public partial class FilesToRemoveWindow : Window
    {
        private bool _isManualAction = true;
        public event Action? OnCancelAction;
        public event Func<Task>? OnRemoveAction;

        public FilesToRemoveWindow(List<string> filesToRemove, bool showWatchPeriod = true)
        {
            InitializeComponent();

            RemoveButton.Click += RemoveButton_Click;
            CancelButton.Click += CancelButton_Click;
            Closing += BackupDirectoryNameWindow_Closing;
            FilesToRemoveList.ItemsSource = filesToRemove;

            if (!showWatchPeriod)
                FilesWasWatchedLabel.Visibility = Visibility.Hidden;
        }


        private void BackupDirectoryNameWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isManualAction)
                OnCancelAction?.Invoke();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            OnCancelAction?.Invoke();

            Close();
        }

        private void RemoveButton_Click(object sender, RoutedEventArgs e)
        {
            OnRemoveAction?.Invoke();
            _isManualAction = false;

            Close();
        }
    }
}
