namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Объект описывающий папку подлежащую клонированию
    /// </summary>
    public class BackupDirectoryRecord
    {
        public string LocalPath { get; set; }
        public string NameOnServer { get; set; }

        public string Label => $"{LocalPath} 👉 Диск:\\Коллекция устройства\\{NameOnServer}";
    }
}
