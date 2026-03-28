namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Объект настроек приложения
    /// </summary>
    public class AppSettingsModel
    {
        public string? ClientId { get; set; }
        public byte[]? OAuthKey { get; set; }
        public string? DeviceName { get; set; }
        public bool IsBackupWeekly { get; set; }
        public bool UseMd5ToCompare { get; set; }
        public int UploadThreadsCount { get; set; }
        public string LastExceptionJson { get; set; }
        public DateTime? LastBackupDate { get; set; }
        public string? FrontSpecificJson { get; set; }
        public bool TryTrackFileRelocation { get; set; }
        public string LastFrontExceptionJson { get; set; }
        public List<string>? FoldersAndFilesToExclude { get; set; }
        public List<FileToRemoveRecord>? FilesToRemove { get; set; }
        public List<BackupDirectoryRecord>? FoldersToBackup { get; set; }
    }
}
