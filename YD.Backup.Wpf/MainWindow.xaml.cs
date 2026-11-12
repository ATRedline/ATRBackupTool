using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Microsoft.WindowsAPICodePack.ApplicationServices;
using Microsoft.WindowsAPICodePack.Dialogs;
using ModernWpf;
using Newtonsoft.Json;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using YAuthorization;
using YD.Backup;
using YD.Backup.Services.Enums;
using YD.Backup.Services.Helpers;
using YD.Backup.Services.Models;
using YD.Backup.Services.Services;
using YD.Backup.Wpf;
using YD.Backup.Wpf.Enums;
using YD.Backup.Wpf.FrontModels;
using YD.Backup.Wpf.Helpers;

namespace BackupTool
{

    /// <summary>
    /// Основное окно программы. Содержит набор компонентов основного окна, функции обработки взаимодействия с ними, и логику фронтовой обработки ошибок
    /// </summary>
    public partial class MainWindow : Window
    {
        private static readonly Mutex mutex = new(true, "ATRBackupTool");

        private const string _appNameForRegistry = "ATRBackupTool";
        private const string _deviceNameDecsrition = "Имя устройства";
        private const string _foldersToBackupDescription = "Каталоги подлежащие клонированию";
        private const string _clientIdDecsrition = "ClientId (Яндекс) для получения OAuth-ключа";

        private readonly BackupService _backupService;
        private readonly BackupToolStatesManager _backupServiceStatesManager;
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

        private FilesToRemoveWindow? _filesToRemoveWindow = null;
        private CancellationTokenSource? _getDirectoriesProcessCancellationTokenSource = null;

        private Guid? _refreshOperationGuid = null;
        private bool _isAddBackupFolderButtonBlockedByAdding = false;

        public MainWindow()
        {
            _backupService = new();
            _backupServiceStatesManager = new(_backupService, HandleException, PreventFallToSleep, UnlockFallToSleep);

            InitializeComponent();

            #region Проверки на наличие запущенного экземпляра и наличие фреймворка WebView2 в системе

            if (!mutex.WaitOne(TimeSpan.Zero, true))
            {
                Close();

                return;
            }

            if (!CheckWebView2FrameworkInstalled())
            {
                MessageBox.Show("Для продолжения работы скачайте и установите фреймворк WebView2 (Microsoft Edge WebView2).", "Установите компонент", MessageBoxButton.OK, MessageBoxImage.Exclamation);

                Close();

                return;
            }

            #endregion

            var appSettings = SettingsService.AppSettings;

            SpeedIndicator.Visibility = Visibility.Collapsed;
            ExecuteWithWindows_Checkbox.IsChecked = GetAutoStartValue();
            ClientId_TextBox.Text = appSettings.ClientId ?? string.Empty;
            DirectoriesToBackup.ItemsSource = appSettings.FoldersToBackup!;
            DeviceName_TextBox.Text = appSettings.DeviceName ?? string.Empty;
            DirectoriesOrFilesToExclude.ItemsSource = appSettings.FoldersAndFilesToExclude!;
            BackupEveryDay_Checkbox.IsChecked = !SettingsService.AppSettings.IsBackupWeekly;
            BackupEveryWeek_Checkbox.IsChecked = SettingsService.AppSettings.IsBackupWeekly;
            UseMd5ToCompareFiles_Checkbox.IsChecked = SettingsService.AppSettings.UseMd5ToCompare;
            TryTrackFileRelocation_Checkbox.IsChecked = SettingsService.AppSettings.TryTrackFileRelocation;
            UseMd5ToCompareFiles_Checkbox.IsEnabled = SettingsService.AppSettings.TryTrackFileRelocation is true;

            SetThemeSelectorValues();

            Activated += MainWindow_Activated;

            Closing += OnClosing;
            MainGrid.Loaded += MainGrid_Loaded;
            Deactivated += MainWindow_Deactivated;
            BackupEveryDay_Checkbox.Click += BackupDaily_Checkbox_Click;
            ClientId_TextBox.TextChanged += ClientId_TextBox_TextChanged;
            BackupEveryWeek_Checkbox.Click += BackupWeekly_Checkbox_Click;
            DeviceName_TextBox.TextChanged += DeviceName_TextBox_TextChanged;
            ExecuteWithWindows_Checkbox.Click += ExecuteWithWindows_Checkbox_Click;
            UseMd5ToCompareFiles_Checkbox.Click += UseMd5ToCompareFiles_Checkbox_Click;
            ClientId_TextBox.LostFocus += (s, e) => SaveSettingsWithButtonsStateUpdate();
            DeviceName_TextBox.LostFocus += (s, e) => SaveSettingsWithButtonsStateUpdate();
            TryTrackFileRelocation_Checkbox.Click += TryTrackFileRelocation_Checkbox_Click;
            ThemeSelector_Combobox.SelectionChanged += ThemeSelector_Combobox_SelectionChanged;

            SpeedIndicator.IsEnabled = false;
            TrayTaskBar.IsVisibleChanged += TrayIcon_IsVisibleChanged;

            _backupService.OnFoundedFilesToRemove += OnFoundedFilesToRemove;

            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            Application.Current.DispatcherUnhandledException += App_DispatcherUnhandledException;

            if (SettingsService.AppSettings.LastBackupDate.HasValue)
                LastBackupDateTrayLabel.Header = $"Дата последнего бэкапа: {SettingsService.AppSettings.LastBackupDate.Value}";

            if (SettingsService.IsCompleted)
            {
                Hide();
            }
            else
            {
                _backupServiceStatesManager.FrozeService();

                SetExecuteAndStopBackupProcessButtonsState();
            }

            Task.Run(async () =>  await _backupServiceStatesManager.ExecuteBackgroundWorker());
        }

        #region Обработка состояния окна

        /// <summary>
        /// Конфигурирует состояние элементов управления (кнопок) окна настроек
        /// </summary>
        public void SetExecuteAndStopBackupProcessButtonsState()
        {
            if (SettingsService.IsCredentialsCompleted)
            {
                AddDirectoryToExcludeButton.IsEnabled = true;
                AddDirectoryToBackupButton.IsEnabled = !_isAddBackupFolderButtonBlockedByAdding;
            }
            else
            {
                AddDirectoryToBackupButton.IsEnabled = false;
                AddDirectoryToExcludeButton.IsEnabled = false;
            }

            if (!SettingsService.IsCompleted)
            {
                ExecuteBackupProcessButton.IsEnabled = false;

                ClientIdDescriptionLabel.Content = $"Шаг 1 👉 {_clientIdDecsrition}";
                DeviceNameDescriptionLabel.Content = $"Шаг 2 👉 {_deviceNameDecsrition}";
                FoldersToBackupDescriptionLabel.Content = $"Шаг 3 👉 {_foldersToBackupDescription}";
            }
            else if (_backupService.IsProcessInProgress)
            {
                ExecuteBackupProcessButton.IsEnabled = false;
            }
            else
            {
                ExecuteBackupProcessButton.IsEnabled = true;
                ClientIdDescriptionLabel.Content = _clientIdDecsrition;
                DeviceNameDescriptionLabel.Content = _deviceNameDecsrition;
                FoldersToBackupDescriptionLabel.Content = _foldersToBackupDescription;
            }

            DirectoriesToBackup.Items.Refresh();
            DirectoriesOrFilesToExclude.Items.Refresh();
        }

        /// <summary>
        /// Конфигурирует содержимое меню трея, запускается в отдельной таске при открытии меню
        /// </summary>
        private async Task TrayItemsStateObserver(Guid guid)
        {
            while (TrayTaskBar.IsVisible && guid == _refreshOperationGuid)
            {
                _dispatcher.Invoke(() =>
                {
                    if (_backupService.IsUploadProcessInProgress)
                    {
                        StopBackupProcessTrayButton.IsEnabled = true;
                        SpeedIndicator.Visibility = Visibility.Visible;
                        ExecuteBackupProcessTrayButton.IsEnabled = false;
                        ExecuteRemoveProcessProcessTrayButton.IsEnabled = false;
                        SpeedIndicator.Header = _backupService.TryGetUploadSpeedString();
                    }
                    else if (!_backupService.IsUploadProcessInProgress)
                    {
                        SpeedIndicator.Header = "Процесс приостановлен";
                        SpeedIndicator.Visibility = Visibility.Collapsed;
                        LastBackupDateTrayLabel.Header = $"Дата последнего бэкапа: {SettingsService.AppSettings.LastBackupDate!.Value}";

                        if (_backupService.IsProcessInProgress)
                        {
                            StopBackupProcessTrayButton.IsEnabled = true;
                            ExecuteBackupProcessTrayButton.IsEnabled = false;
                            ExecuteRemoveProcessProcessTrayButton.IsEnabled = false;
                        }
                        else
                        {
                            StopBackupProcessTrayButton.IsEnabled = false;
                            ExecuteBackupProcessTrayButton.IsEnabled = true;
                            ExecuteRemoveProcessProcessTrayButton.IsEnabled = true;
                        }
                    }
                });

                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }

        #endregion

        #region События


        /// <summary>
        /// Кнопка запуска процесса клонирования в трее/окне настроек
        /// </summary>
        private async void Button_ExecuteBackupProcess(object sender, RoutedEventArgs e)
        {
            if (SettingsService.IsCompleted)
            {
                Hide();

                await ExecuteBackupProcess();
            }
            else
            {
                MessageBox.Show("Не заполнен авторизационный токен, или не выбраны папки для Бэкапа", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// Кнопка ручного запуска процесса удаления лишних файлов
        /// </summary>
        private async void Button_ExecuteRemoveFilesProcess(object sender, RoutedEventArgs e)
        {
            Hide();

            try
            {
                var result = await _backupServiceStatesManager.ExecuteFilesToRemoveSearchProcess();

                if (result.IsFail)
                    ShowMessageBoxSafe(result, result.EventType is EventTypeEnum.Message ? "Уведомление" : "Внимание", MessageBoxButton.OK);
            }
            catch (Exception exception)
            {
                HandleException(exception);
            }
        }

        /// <summary>
        /// Кнопка открытия меню трея
        /// </summary>
        private async void Tray_Open_Click(object sender, RoutedEventArgs e)
        {
            await FrozeServiceWithSplashscreen("Остановка процесса");

            SetExecuteAndStopBackupProcessButtonsState();

            ShowWindow();
        }

        /// <summary>
        /// Кнопка остановки процесса клонирования/удаления
        /// </summary>
        private async void Tray_StopExecutedProcess(object sender, RoutedEventArgs e)
        {
            await AbortExecutedProcessWithSplashscreen("Остановка процесса клонирования");
        }


        /// <summary>
        /// Кнопка завершения работы приложения
        /// </summary>
        private void Tray_Exit_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.SaveSettings();
            Application.Current.Shutdown();
        }

        /// <summary>
        /// Кнопка добавления дирректории для бекапа в список
        /// </summary>
        private async void AddBackupDirectory_ButtonClick(object sender, RoutedEventArgs e)
        {
            var button = (sender as Button)!;

            using (var getDirectoriesProcessCancellationTokenSource = new CancellationTokenSource())
            {
                _getDirectoriesProcessCancellationTokenSource = getDirectoriesProcessCancellationTokenSource;

                var backupDirectoryItemsResult = SettingsService.IsCredentialsCompleted
                    ? Task.Run(() => _backupService.GetBackupDirectoryOnServerContent(_getDirectoriesProcessCancellationTokenSource.Token))
                    : Task.FromResult(null as PathRecord);

                var dialog = new CommonOpenFileDialog
                {
                    IsFolderPicker = true,
                    Title = "Выберите каталог для бэкапа"
                };

                _isAddBackupFolderButtonBlockedByAdding = true;

                button.IsEnabled = false;

                if (dialog.ShowDialog() == CommonFileDialogResult.Ok)
                {
                    try
                    {
                        var splashWindow = new SplashWindow("Получение структуры диска");

                        splashWindow.Show();

                        if (backupDirectoryItemsResult.Status is TaskStatus.Running)
                            await backupDirectoryItemsResult;

                        splashWindow.Close();

                        var folderPath = dialog.FileName;
                        var folderName = folderPath.Split('\\').Last();

                        if (SettingsService.AppSettings.FoldersToBackup!.Any(x => x.LocalPath == folderPath))
                        {
                            ShowMessageBoxSafe("Запись для данной папки уже заведена", "Папка уже дублируется на сервер", MessageBoxButton.OK, MessageBoxImage.Error);

                            UnlockButton();

                            return;
                        }

                        var folderNameInputWindow = new BackupDirectoryNameWindow(backupDirectoryItemsResult.Result, folderName);

                        folderNameInputWindow.OnClosingDelegate += UnlockButton;
                        folderNameInputWindow.OnSave += (folderOnServerName) =>
                        {
                            SettingsService.AppSettings.FoldersToBackup!.Add(new BackupDirectoryRecord { LocalPath = folderPath, NameOnServer = folderOnServerName });

                            SaveSettingsWithButtonsStateUpdate();

                            DirectoriesToBackup.Items.Refresh();
                        };
                    }
                    catch
                    {
                        UnlockButton();
                    }
                }
                else
                {
                    _getDirectoriesProcessCancellationTokenSource.Cancel();

                    UnlockButton();
                }
            }

            #region Локальные функции

            void UnlockButton()
            {
                _isAddBackupFolderButtonBlockedByAdding = false;
                _dispatcher.Invoke(() => button.IsEnabled = true);
            }

            #endregion;
        }

        /// <summary>
        /// Кнопка удаления дирректории для бекапа из списка
        /// </summary>
        private void RemoveBackupDirectory_ButtonClick(object sender, RoutedEventArgs e)
        {
            var currentItems = DirectoriesToBackup.SelectedItems;

            if (currentItems.Count is 0)
            {
                MessageBox.Show("Выберите каталог для удаления из списка", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                foreach (var currentItem in currentItems)
                {
                    SettingsService.AppSettings.FoldersToBackup!.Remove((currentItem as BackupDirectoryRecord)!);
                }

                SaveSettingsWithButtonsStateUpdate();

                DirectoriesToBackup.Items.Refresh();
            }
        }

        /// <summary>
        /// Кнопка добавления дирректории-исключения или файла-исключения в список
        /// </summary>
        private void AddBackupExclusionFilesOrDirectory_ButtonCLick(object sender, RoutedEventArgs e)
        {
            var button = (sender as Button)!;

            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.Placement = PlacementMode.Bottom;
            button.ContextMenu.IsOpen = true;
            e.Handled = true;
        }

        /// <summary>
        /// Кнопка добавления файлов-исключений в список
        /// </summary>
        private void AddBackupExclusionFiles_ButtonCLick(object sender, RoutedEventArgs e)
        {
            AddBackupExclusionFilesOrDirectoryInternal(isForFolder: false);
        }

        /// <summary>
        /// Кнопка добавления дирректории-исключения в список
        /// </summary>
        private void AddBackupExclusionDirectory_ButtonCLick(object sender, RoutedEventArgs e)
        {
            AddBackupExclusionFilesOrDirectoryInternal(isForFolder: true);
        }

        /// <summary>
        /// Кнопка удаления дирректории-исключения или файла-исключения из списка
        /// </summary>
        private void RemoveBackupExclusionDirectoryOrFile_ButtonCLick(object sender, RoutedEventArgs e)
        {
            var currentItems = DirectoriesOrFilesToExclude.SelectedItems;

            if (currentItems.Count is 0)
            {
                MessageBox.Show("Выберите каталог или файл для удаления из списка", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                foreach (var currentItem in currentItems)
                {
                    SettingsService.AppSettings.FoldersAndFilesToExclude!.Remove(currentItem.ToString()!);
                }

                SaveSettingsWithButtonsStateUpdate();

                DirectoriesOrFilesToExclude.Items.Refresh();
            }
        }

        /// <summary>
        /// Кнопка получения Oauth-ключа
        /// </summary>
        private void GetOAuthTokenButtonClick(object sender, RoutedEventArgs e)
        {
            ShowAuthenticationWindow(withBackupInitialization: false);
        }

        /// <summary>
        /// Кнопка получения client-id
        /// </summary>
        private void GetClientIdButtonClick(object sender, RoutedEventArgs e)
        {
            string url = "https://oauth.yandex.ru/";

            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }

        /// <summary>
        /// Чекбокс использования Md-5 хеша файлов для сравнения
        /// </summary>
        private void UseMd5ToCompareFiles_Checkbox_Click(object sender, RoutedEventArgs e)
        {
            var isUseMd5ToCompare = UseMd5ToCompareFiles_Checkbox.IsChecked is true;

            SettingsService.AppSettings.UseMd5ToCompare = isUseMd5ToCompare;
            SettingsService.SaveSettings();
        }

        /// <summary>
        /// Чекбокс оптимизации: попытка отслеживать перемещения файлов
        /// </summary>
        private void TryTrackFileRelocation_Checkbox_Click(object sender, RoutedEventArgs e)
        {
            var tryTrackFileRelocation = TryTrackFileRelocation_Checkbox.IsChecked is true;

            UseMd5ToCompareFiles_Checkbox.IsEnabled = tryTrackFileRelocation;
            UseMd5ToCompareFiles_Checkbox.IsChecked = tryTrackFileRelocation && SettingsService.AppSettings.UseMd5ToCompare;

            SettingsService.AppSettings.UseMd5ToCompare = tryTrackFileRelocation && SettingsService.AppSettings.UseMd5ToCompare;
            SettingsService.AppSettings.TryTrackFileRelocation = tryTrackFileRelocation;
            SettingsService.SaveSettings();
        }

        /// <summary>
        /// Чекбокс "Запускать вместе с Windows"
        /// </summary>
        private void ExecuteWithWindows_Checkbox_Click(object sender, RoutedEventArgs e)
        {
            var needEnable = ExecuteWithWindows_Checkbox.IsChecked ?? false;
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);

            if (needEnable)
            {
                string exePath = Environment.ProcessPath!;

                key!.SetValue(_appNameForRegistry, $"\"{exePath}\"");
            }
            else
            {
                key!.DeleteValue(_appNameForRegistry, false);
            }
        }

        /// <summary>
        /// Чекбокс "Бекап каждый день"
        /// </summary>
        private void BackupDaily_Checkbox_Click(object sender, RoutedEventArgs e)
        {
            var isBackupWeekly = !BackupEveryDay_Checkbox.IsChecked.HasValue || BackupEveryDay_Checkbox.IsChecked is false;

            SetBackupPeriodInternal(isBackupWeekly);
        }

        /// <summary>
        /// Чекбокс "Бекап раз в неделю"
        /// </summary>
        private void BackupWeekly_Checkbox_Click(object sender, RoutedEventArgs e)
        {
            var isBackupWeekly = BackupEveryWeek_Checkbox.IsChecked ?? false;

            SetBackupPeriodInternal(isBackupWeekly);
        }

        /// <summary>
        /// Событие изменения текста ClientId
        /// </summary>
        private void ClientId_TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            var text = (sender as TextBox)!.Text;

            SettingsService.AppSettings.ClientId = text;

            GetOauthTokenButton.IsEnabled = text.IsNotEmpty();

            SetExecuteAndStopBackupProcessButtonsState();
        }

        /// <summary>
        /// Событие изменения текста DeviceName
        /// </summary>
        private void DeviceName_TextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            SettingsService.AppSettings.DeviceName = (sender as TextBox)!.Text;

            SetExecuteAndStopBackupProcessButtonsState();
        }

        /// <summary>
        /// Событие потери фокуса окном настроек
        /// </summary>
        private void MainWindow_Deactivated(object? sender, EventArgs e)
        {
            SettingsService.SaveSettings();
        }

        /// <summary>
        /// Событие получения фокуса окном настроек
        /// </summary>
        private void MainWindow_Activated(object? sender, EventArgs e)
        {
            SetExecuteAndStopBackupProcessButtonsState();
        }

        /// <summary>
        /// Событие при закрытии окна настроек
        /// </summary>
        private async void OnClosing(object? sender, CancelEventArgs e)
        {
            e.Cancel = true;

            Hide();

            await _backupServiceStatesManager.UnfrozeService();
        }

        /// <summary>
        /// Событие загрузки основного грида
        /// </summary>
        private void MainGrid_Loaded(object sender, RoutedEventArgs e)
        {
            MainGrid.SizeChanged += MainGrid_SizeChanged;
            ClipGeometry.Rect = new Rect(0, 0, MainGrid.ActualWidth, MainGrid.ActualHeight);
        }

        /// <summary>
        /// Событие изменение размеров основного грида
        /// </summary>
        private void MainGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ClipGeometry.Rect = new Rect(0, 0, MainGrid.ActualWidth, MainGrid.ActualHeight);
        }

        /// <summary>
        /// Переключение комбобокса изменения цветовой схемы
        /// </summary>
        private void ThemeSelector_Combobox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var record = ThemeSelector_Combobox.SelectedItem as ThemeRecord;

            ThemeManager.Current.ApplicationTheme = record!.ThemeValue;
            SettingsService.AppSettings.FrontSpecificJson = JsonConvert.SerializeObject(record);
            SettingsService.SaveSettings();
        }

        /// <summary>
        /// Нажатие кнопки "О программе"
        /// </summary>
        private void AboutButton_Click(object sender, RoutedEventArgs e)
        {
            var aboutWindow = new AboutWindow();

            aboutWindow.Show();
        }

        /// <summary>
        /// Событие отображения меню трея
        /// </summary>
        private void TrayIcon_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is true)
            {
                var guid = Guid.NewGuid();

                _refreshOperationGuid = guid;

                Task.Run(() => TrayItemsStateObserver(guid));
            }
        }

        #endregion

        #region Логика 

        /// <summary>
        /// Логика запуска процесса бэкапа из интерфейса
        /// </summary>
        private async Task ExecuteBackupProcess()
        {
            if (SettingsService.AppSettings.OAuthKey.IsNullOrEmpty())
            {
                ShowAuthenticationWindow(withBackupInitialization: true);
            }
            else
            {
                try
                {
                    var result = await _backupServiceStatesManager.ExecuteBackupProcess();

                    if (result.IsFail)
                        ShowMessageBoxSafe(result, "Внимание", MessageBoxButton.OK);
                }
                catch (Exception exception)
                {
                    HandleException(exception);
                }
            }
        }

        /// <summary>
        /// Функция-делегат, вызываемая при найденных для удаления файлах
        /// </summary>
        private async void OnFoundedFilesToRemove(List<string> filesToRemove, PathRecord? backupFolderContent, bool showWatchPeriod)
        {
            await _dispatcher.Invoke(async () => await OnFoundedFilesToRemoveInternal());

            async Task OnFoundedFilesToRemoveInternal()
            {
                _filesToRemoveWindow?.Close();

                await _backupServiceStatesManager.AbortOperationsAndFrozeService();

                var filesToRemoveWindow = new FilesToRemoveWindow(filesToRemove, showWatchPeriod);

                _filesToRemoveWindow = filesToRemoveWindow;

                filesToRemoveWindow.OnCancelAction += async () => { _filesToRemoveWindow = null; await _backupServiceStatesManager.UnfrozeService(); };
                filesToRemoveWindow.OnRemoveAction += RemoveFilesFunc;
                filesToRemoveWindow.Show();
                filesToRemoveWindow.Activate();

                async Task RemoveFilesFunc()
                {
                    try
                    {
                        var result = await _backupServiceStatesManager.RemoveFiles(filesToRemove, backupFolderContent);

                        if (result.IsFail)
                        {
                            ShowMessageBoxSafe(result, "Внимание", MessageBoxButton.OK);
                        }
                    }
                    catch (Exception exception)
                    {
                        HandleException(exception);
                    }
                    finally
                    {
                        await _backupServiceStatesManager.UnfrozeService();
                    }
                }
            }
        }

        /// <summary>
        /// Функция добавления дирректории-исключения или файла-исключения в список
        /// </summary>
        private void AddBackupExclusionFilesOrDirectoryInternal(bool isForFolder)
        {
            var dialog = new CommonOpenFileDialog
            {
                Multiselect = !isForFolder,
                IsFolderPicker = isForFolder,
                Title = "Выберите каталог или файл для исключения из каталогов бэкапа"
            };

            if (dialog.ShowDialog() == CommonFileDialogResult.Ok)
            {
                var existingFiles = new List<string> { };

                foreach (var fileName in dialog.FileNames)
                {
                    if (SettingsService.AppSettings.FoldersAndFilesToExclude?.Any(x => x == fileName) is true)
                    {
                        existingFiles.Add(fileName);

                        continue;
                    }

                    SettingsService.AppSettings.FoldersAndFilesToExclude!.Add(fileName);
                }

                if (existingFiles.Any())
                {
                    if (existingFiles.Count > 1)
                    {
                        MessageBox.Show($"Следующие файлы уже находятся в списке:\n{string.Join("\n", existingFiles)}", "Папка или файл уже находится в исключениях", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    else
                    {
                        MessageBox.Show("Запись для данного пути уже заведена", "Папка или файл уже находится в исключениях", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }

                SaveSettingsWithButtonsStateUpdate();

                DirectoriesOrFilesToExclude.Items.Refresh();
            }
        }

        /// <summary>
        /// Отображение окна аутентикации
        /// </summary>
        private void ShowAuthenticationWindow(bool withBackupInitialization)
        {
            if (SettingsService.AppSettings.ClientId is null)
            {
                ShowWindow();

                MessageBox.Show("ClientId не заполнен. CLientId можно получить создав\nсоответствующий сервис перейдя по ссылке: https://oauth.yandex.ru/", "Заполните ClientId", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else
            {
                var authWindow = new AuthWindow(SettingsService.AppSettings.ClientId);

                authWindow.OnAuth += withBackupInitialization ? SetTokenAndExecuteBackupProcess : SetOauthToken;
                authWindow.ClosedWithoutToken += AuthWindow_ClosedWithoutToken;
            }
        }

        /// <summary>
        /// Установка токена Oauth в настройки
        /// </summary>
        private void SetOauthToken(string oAuthToken)
        {
            SettingsService.SetOauthKey(oAuthToken);

            _dispatcher.Invoke(() => SaveSettingsWithButtonsStateUpdate());
            ShowWindow();
        }

        /// <summary>
        /// Установка токена Oauth и запуск процесса клонирования
        /// </summary>
        /// <param name="oAuthToken"></param>
        private async void SetTokenAndExecuteBackupProcess(string oAuthToken)
        {
            SettingsService.SetOauthKey(oAuthToken);
            SettingsService.SaveSettings();

            if (SettingsService.IsCompleted)
            {
                await ExecuteBackupProcess();
            }
            else
            {
                MessageBox.Show("Не заполнен авторизационный токен, или не выбраны папки для Бэкапа", "Внимание", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        #endregion

        #region Служебные функции

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern ExecutionStateEnum SetThreadExecutionState(ExecutionStateEnum esFlags);
        private static void UnlockFallToSleep() => SetThreadExecutionState(ExecutionStateEnum.ES_CONTINUOUS);
        private static void PreventFallToSleep() => SetThreadExecutionState(ExecutionStateEnum.ES_CONTINUOUS | ExecutionStateEnum.ES_SYSTEM_REQUIRED);


        /// <summary>
        /// Заморозка процесса клонирования (на время открытия окна настроек) c отображение сплеш-скрина до приостановки процесса
        /// </summary>
        private async Task FrozeServiceWithSplashscreen(string splashText)
        {
            var splashWindow = new SplashWindow(splashText);

            splashWindow.Show();

            try
            {
                await _backupServiceStatesManager.AbortOperationsAndFrozeService();
            }
            catch
            {
                throw;
            }
            finally
            {
                splashWindow.Close();
            }
        }

        /// <summary>
        /// Остановка процесса клонирования (на время открытия окна настроек) c отображение сплеш-скрина до приостановки процесса
        /// </summary>
        private async Task AbortExecutedProcessWithSplashscreen(string splashText)
        {
            var splashWindow = new SplashWindow(splashText);

            splashWindow.Show();

            try
            {
                await _backupServiceStatesManager.AbortExecutedProcess(isManualAction: true);
            }
            catch
            {
                throw;
            }
            finally
            {
                splashWindow.Close();
            }
        }

        /// <summary>
        /// Установка значения элемента-селектора темы оформления
        /// </summary>
        public void SetThemeSelectorValues()
        {
            var currentValueJson = SettingsService.AppSettings.FrontSpecificJson;
            var currentValue = currentValueJson.IsNotEmpty()
                ? JsonConvert.DeserializeObject<ThemeRecord>(currentValueJson!)
                : ThemesHelper.ThemesRecords.First(x => x.ThemeValue == ApplicationTheme.Light);

            if (currentValueJson.IsNullOrEmpty())
            {
                SettingsService.AppSettings.FrontSpecificJson = JsonConvert.SerializeObject(currentValue);
                SettingsService.SaveSettings();
            }

            ThemeSelector_Combobox.ItemsSource = ThemesHelper.ThemesRecords;
            ThemeSelector_Combobox.SelectedIndex = currentValue!.Id;

            ThemeManager.Current.ApplicationTheme = currentValue.ThemeValue;
        }

        /// <summary>
        /// Установка значения интервала резервного копирования в настройки
        /// </summary>
        private void SetBackupPeriodInternal(bool isBackupWeekly)
        {
            BackupEveryDay_Checkbox.IsChecked = !isBackupWeekly;
            BackupEveryWeek_Checkbox.IsChecked = isBackupWeekly;

            SettingsService.AppSettings.IsBackupWeekly = isBackupWeekly;
            SettingsService.SaveSettings();
        }

        /// <summary>
        /// Поведение при обнаружении отсутствия авторизации
        /// </summary>
        public void NotAuthorizedBehaviour(bool withBackupInitialization)
        {
            SettingsService.AppSettings.OAuthKey = null;

            SaveSettingsWithButtonsStateUpdate();
            ShowAuthenticationWindow(withBackupInitialization);
        }

        /// <summary>
        /// Проверка наличия WebView2 фреймворка
        /// </summary>
        private bool CheckWebView2FrameworkInstalled()
        {
            try
            {
                var webView2RuntimeVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();

                if (webView2RuntimeVersion.IsNullOrEmpty())
                {
                    return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Отображение главного окна
        /// </summary>
        private void ShowWindow()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        /// <summary>
        /// Сохранение настроек с обновлением состояния элементов управления
        /// </summary>
        private void SaveSettingsWithButtonsStateUpdate()
        {
            SettingsService.SaveSettings();

            SetExecuteAndStopBackupProcessButtonsState();
        }

        /// <summary>
        /// Делегат, закрытие окна авторизации без полученного токена Oauth
        /// </summary>
        private void AuthWindow_ClosedWithoutToken()
        {
            ShowMessageBoxSafe("Не удалось получить токен OAuth. Убедитесь в корректности ClientId, а\nтак же в том, что срок действия разрешений приложения не истёк.", "Ошибка получения токена OAuth", MessageBoxButton.OK, MessageBoxImage.Error);

            _dispatcher.Invoke(() => ShowWindow());
        }

        /// <summary>
        /// Проверка наличия настройки автозапуска в реестре
        /// </summary>
        private static bool GetAutoStartValue()
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);

            return key?.GetValue(_appNameForRegistry) is not null;
        }

        #endregion

        #region Обработка ошибок

        /// <summary>
        /// Перехват ошибок
        /// </summary>
        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs exceptionEvent)
        {
            exceptionEvent.Handled = true;

            HandleException(exceptionEvent.Exception);
        }

        /// <summary>
        /// Перехват ошибок
        /// </summary>
        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject as Exception;

            HandleException(exception!);
        }

        /// <summary>
        /// Перехват ошибок
        /// </summary>
        private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs exceptionEvent)
        {
            exceptionEvent.SetObserved();

            HandleException(exceptionEvent.Exception);
        }

        /// <summary>
        /// Обработка ошибок
        /// </summary>
        private void HandleException(Exception exception)
        {
            _dispatcher.Invoke(() => SetExecuteAndStopBackupProcessButtonsState());

            if (exception is WorkflowException workflowException)
            {
                if (workflowException.ExceptionType is ExceptionTypeEnum.MessageDelivery)
                {
                    ShowMessageBoxSafe(workflowException.Message, "Уведомление", MessageBoxButton.OK, MessageBoxImage.Information);

                    return;
                }
                else if (workflowException.ExceptionType is ExceptionTypeEnum.NetworkException)
                {
                    _backupServiceStatesManager.ResumeServiceAfterException();

                    return;
                }
                else if (workflowException.ExceptionType is ExceptionTypeEnum.NotAuthorized)
                {
                    _dispatcher.Invoke(() => NotAuthorizedBehaviour(withBackupInitialization: true));

                    return;
                }
                else if (workflowException.ExceptionType is ExceptionTypeEnum.MonthlyLimitReachedOrLocked)
                {
                    ShowMessageBoxSafe($"Действие недоступно. Возможные причины:\n-Каталог открыт в веб/мобильном приложении\n-Вы превысили месячный лимит на загрузку файлов\n-Ведутся технические работы", "Внимание", MessageBoxButton.OK, MessageBoxImage.Information);

                    return;
                }
                else if (workflowException.ExceptionType is ExceptionTypeEnum.InsufficientSpace)
                {
                    ShowMessageBoxSafe($"Закончилось место на диске. Для продолжения освободите место на диске", "Внимание", MessageBoxButton.OK, MessageBoxImage.Information);

                    return;
                }
            }

            SettingsService.LogLastException(exception, isFrontException: true);

            ShowMessageBoxSafe($"Произошла непредвиденная ошибка.\nВероятно, структура файлов или папок изменилась в процессе клонирования,\nили возникли проблемы с сетью. Полный лог сохранён в config-файле", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        /// <summary>
        /// Отображение Message-box
        /// </summary>
        private void ShowMessageBoxSafe(OperationResult operationResult, string title, MessageBoxButton button)
        {
            if (operationResult.EventType is EventTypeEnum.Message)
            {
                ShowMessageBoxSafe(operationResult.Message, title, MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else if (operationResult.EventType is EventTypeEnum.Critical)
            {
                ShowMessageBoxSafe(operationResult.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            else if (operationResult.EventType is EventTypeEnum.Warning)
            {
                ShowMessageBoxSafe(operationResult.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else if (operationResult.EventType is EventTypeEnum.WrongSettings)
            {
                ShowMessageBoxSafe(operationResult.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

                _dispatcher.Invoke(Show);
            }
        }

        /// <summary>
        /// Отображение Message-box
        /// </summary>
        private void ShowMessageBoxSafe(string message, string title, MessageBoxButton button, MessageBoxImage icon)
            => _dispatcher.Invoke(() => MessageBox.Show(message, title, button, icon));

        #endregion
    }
}