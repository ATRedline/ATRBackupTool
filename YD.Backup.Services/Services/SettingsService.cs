using Microsoft.AspNetCore.DataProtection;
using Newtonsoft.Json;
using System.Reflection;
using System.Text;
using YD.Backup.Services.Helpers;
using YD.Backup.Services.Models;

namespace YD.Backup.Services.Services
{
    /// <summary>
    /// Хелпер хранения настроек приложения
    /// </summary>
    public static class SettingsService
    {
        private static readonly IDataProtector _dataProtector;
        private static readonly string _configPath = $"{Path.GetDirectoryName(Assembly.GetEntryAssembly()!.Location)}{Path.DirectorySeparatorChar}data{Path.DirectorySeparatorChar}config.json";

        public static bool IsCompleted => IsCompletedInternal();
        public static bool IsCredentialsCompleted => IsCredentialsCompletedInternal();

        public static AppSettingsModel AppSettings { get; private set; }

        static SettingsService()
        {
            var _safetyProvider = DataProtectionProvider.Create("YDiscBackup");

            _dataProtector = _safetyProvider.CreateProtector("ProtectOauth");

            if (Directory.Exists("data"))
            {
                if (File.Exists(_configPath))
                {
                    var configJson = File.ReadAllText(_configPath);

                    AppSettings = JsonConvert.DeserializeObject<AppSettingsModel>(configJson)!;
                    AppSettings.UploadThreadsCount = AppSettings.UploadThreadsCount == 0 ? 10 : AppSettings.UploadThreadsCount;
                    AppSettings.FoldersAndFilesToExclude ??= [];
                    AppSettings.FoldersToBackup ??= [];
                    AppSettings.FilesToRemove ??= [];

                    ClearNotExistsFoldersRecords();
                }
                else
                {
                    AppSettings = CreateEmptySettingsModel();
                }
            }
            else
            {
                Directory.CreateDirectory("data");

                AppSettings = CreateEmptySettingsModel();

                SaveSettings();
            }
        }

        /// <summary>
        /// Сохраняет настройки приложения в файл
        /// </summary>
        public static void SaveSettings()
        {
            var appSettingsJSON = JsonConvert.SerializeObject(AppSettings);

            File.WriteAllText(_configPath, appSettingsJSON);
        }

        /// <summary>
        /// Дешифрует и возвращает Oath-ключ
        /// </summary>
        public static string? GetOauthKey()
        {
            if (AppSettings.OAuthKey.IsNullOrEmpty())
                return null;

            var result = _dataProtector.Unprotect(AppSettings.OAuthKey!);

            return Encoding.UTF8.GetString(result);
        }

        /// <summary>
        /// Шифрует и устанавливает в настройки приложения Oauth-ключ
        /// </summary>
        public static void SetOauthKey(string? key)
        {
            AppSettings.OAuthKey = key is null ? null : _dataProtector.Protect(Encoding.UTF8.GetBytes(key));
        }

        /// <summary>
        /// Сохраняет json-строку эксепшна в настройках приложения
        /// </summary>
        public static void LogLastException(Exception ex, bool isFrontException)
        {
            AppSettings.LastExceptionJson = JsonConvert.SerializeObject(ex);

            SaveSettings();
        }

        /// <summary>
        /// Очищает несуществующие папки из настроек приложения
        /// </summary>
        public static void ClearNotExistsFoldersRecords()
        {
            var notExistFoldersAndFilesToExclude = new List<string>();
            var notExistFoldersToBackup = new List<BackupDirectoryRecord>();

            foreach (var folderData in AppSettings.FoldersToBackup!)
            {
                if (!Directory.Exists(folderData.LocalPath))
                    notExistFoldersToBackup.Add(folderData);
            }

            foreach (var folderOfFilePath in AppSettings.FoldersAndFilesToExclude!)
            {
                if (!Directory.Exists(folderOfFilePath) && !File.Exists(folderOfFilePath))
                    notExistFoldersAndFilesToExclude.Add(folderOfFilePath);
            }

            if (notExistFoldersToBackup.Any() || notExistFoldersAndFilesToExclude.Any())
            {
                notExistFoldersToBackup.ForEach(record => AppSettings.FoldersToBackup.Remove(record));
                notExistFoldersAndFilesToExclude.ForEach(record => AppSettings.FoldersAndFilesToExclude.Remove(record));

                SaveSettings();
            }
        }

        /// <summary>
        /// Проверяет, заполнены ли данные для подключения к серверу яд
        /// </summary>
        private static bool IsCredentialsCompletedInternal()
        {
            return AppSettings.ClientId.IsNotEmpty() && AppSettings.OAuthKey.IsNotEmpty() && AppSettings.DeviceName.IsNotEmpty();
        }

        /// <summary>
        /// Проверяет, всё ли заполнено для работы приложения
        /// </summary>
        private static bool IsCompletedInternal()
        {
            ClearNotExistsFoldersRecords();

            return IsCredentialsCompletedInternal() && AppSettings.FoldersToBackup.IsNotEmpty();
        }

        /// <summary>
        /// Создаёт пустой объект настроек приложения
        /// </summary>
        private static AppSettingsModel CreateEmptySettingsModel()
            => new()
            {
                
                FoldersToBackup = [],
                UploadThreadsCount = 10,
                TryTrackFileRelocation = true,
                FoldersAndFilesToExclude = [],
            };
    }
}
