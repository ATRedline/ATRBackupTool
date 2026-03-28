namespace YD.Backup.Services.Helpers
{
    /// <summary>
    /// Методы расширения
    /// </summary>
    public static class ExtensionMethods
    {
        public static bool IsNotEmpty<AnyType>(this IEnumerable<AnyType>? collection) => collection is not null && collection.Any();
        public static bool IsNullOrEmpty<AnyType>(this IEnumerable<AnyType>? collection) => collection is null || !collection.Any();
    }
}
