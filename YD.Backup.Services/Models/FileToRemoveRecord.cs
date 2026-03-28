namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Объект описывающий файл подлежащий удалению (несуществующий локально)
    /// </summary>
    public class FileToRemoveRecord
    {
        public DateTime FoundedDate { get; set; }
        public PathRecord PathRecord { get; set; }
        public BackupDirectoryRecord Folder { get; set; }
    }
}
