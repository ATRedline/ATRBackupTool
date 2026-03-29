using YD.Backup.Services.Enums;
using YD.Backup.Services.Helpers;

namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Объект описывающий структуру файлов и папок на сервере
    /// </summary>
    public class PathRecord
    {
        private long? _size = null;

        public string Md5 { get; set; }
        public string Name { get; set; }
        public string Path { get; set;  }
        public bool IsForRemove { get; set; }
        public ResourceTypeEnum Type { get; set; }
        public List<PathRecord>? InternalItems { get; set; }

        public long Size
        {
            get => _size ?? InternalItems?.Sum(x => x.Size) ?? -1;
            set
            {
                _size = value;
            }
        }

        public bool IsEqual(PathRecord anotherPathRecord, bool checkFolderEqualityByName = false)
        {
            if (anotherPathRecord.Type is ResourceTypeEnum.File)
            {
                return anotherPathRecord.Type is ResourceTypeEnum.File && 
                    ((Md5.IsNotEmpty() && anotherPathRecord.Md5 == Md5) || (Name.ToLower() == anotherPathRecord.Name.ToLower() && Size == anotherPathRecord.Size));
            }
            else
            {
                return Type == anotherPathRecord.Type &&
                    ((checkFolderEqualityByName && Name.ToLower() == anotherPathRecord.Name.ToLower()) || (!checkFolderEqualityByName && Size == anotherPathRecord.Size && InternalItems!.Count == anotherPathRecord.InternalItems!.Count && InternalItems.All(x => anotherPathRecord.InternalItems.Any(y => y.IsEqual(x)))));
            }
        }
    }
}
