using System.Windows;
using System.Windows.Media;
using YD.Backup.Services.Helpers;
using YD.Backup.Services.Models;
using YD.Backup.Services.Services;

namespace YD.Backup
{
    public partial class BackupDirectoryNameWindow : Window
    {
        public event Action<string>? OnSave;
        public event Action? OnClosingDelegate;

        public BackupDirectoryNameWindow(PathRecord? backupFolderContent,  string folderName)
        {
            var isAppRecordWithSameServerPathExists = () => SettingsService.AppSettings.FoldersToBackup?.Any(x => x.NameOnServer == FolderNameTextBox.Text) is true;
            var isFolderWithSameNameExistsOnServer = () => backupFolderContent is not null &&
                backupFolderContent.InternalItems is not null &&
                backupFolderContent.InternalItems.Any(x => x.Name == FolderNameTextBox.Text);

            InitializeComponent();

            SaveButton.Click += SaveButton_Click;
            CancelButton.Click += CancelButton_Click;
            Closing += BackupDirectoryNameWindow_Closing;
            FolderNameTextBox.TextChanged += (s, e) =>
            {
                SaveButton.IsEnabled = FolderNameTextBox.Text.IsNotEmpty();

                if (isAppRecordWithSameServerPathExists() || isFolderWithSameNameExistsOnServer())
                {
                    FolderNameTextBox.Foreground = Brushes.Red;
                }
                else
                {
                    FolderNameTextBox.Foreground = Brushes.Black;
                }
            };

            FolderNameTextBox.Text = folderName;

            Show();
        }

        private void BackupDirectoryNameWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            OnClosingDelegate?.Invoke();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (FolderNameTextBox.Foreground == Brushes.Red)
            {
                if (SettingsService.AppSettings.FoldersToBackup?.Any(x => x.NameOnServer == FolderNameTextBox.Text) is true)
                {
                    MessageBox.Show("Запись с таким целевым именем уже заведена в приложении", "Имя уже занято");

                    return;
                }
                else
                {
                    var result = MessageBox.Show("Папка с таким именем уже существует на сервере.\nЕсли вы продолжите, её содержимое может быть утеряно.\nПродолжить?", "Папка уже существует", MessageBoxButton.YesNo);

                    if (result == MessageBoxResult.No)
                        return;
                }
            }

            OnSave?.Invoke(FolderNameTextBox.Text);

            Close();
        }
    }
}
