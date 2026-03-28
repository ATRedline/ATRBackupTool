namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Сервисная модель для сравнения путей папок
    /// </summary>
    public class FolderPathParts
    {
        public string PathStart { get; set; }
        public string[] PathParts { get; set; }
    }
}
