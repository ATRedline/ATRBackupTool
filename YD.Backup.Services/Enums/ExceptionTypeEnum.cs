namespace YD.Backup.Services.Enums
{
    /// <summary>
    /// Тип унифицированого exception
    /// </summary>
    public enum ExceptionTypeEnum
    {
        UnknownException,
        NotAuthorized,
        NetworkException,
        MonthlyLimitReachedOrLocked,
        InsufficientSpace,
        TooLargeFiles,
        InvalidUsage,
    }
}
