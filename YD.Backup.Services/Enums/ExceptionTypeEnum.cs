namespace YD.Backup.Services.Enums
{
    /// <summary>
    /// Тип унифицированого exception
    /// </summary>
    public enum ExceptionTypeEnum
    {
        UnknownException,
        MessageDelivery,
        NotAuthorized,
        NetworkException,
        MonthlyLimitReachedOrLocked,
        InsufficientSpace,
        TooLargeFiles,
        InvalidUsage,
    }
}
