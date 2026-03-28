namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Сегментированый путь файла подлежащего удалению снабжённый Id для процесса поиска переименованных дирректорий
    /// </summary>
    public class FileToRemoveSplittedWithIdData
    {
        public int Id { get; set; }
        public bool IsUsed { get; set; }
        public (string name, long size) FileData { get; set; }
    }
}
