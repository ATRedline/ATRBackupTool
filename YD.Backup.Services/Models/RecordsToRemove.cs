namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Список файлов и папок на яд подлежащих удалению
    /// </summary>
    public class RecordsToRemove
    {
        public List<PathRecord> FilesToRemove { get; set; }
        public List<PathRecord> FoldersToRemove { get; set;  }
    }
}
