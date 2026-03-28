using YD.Backup.Services.Enums;

namespace YD.Backup.Services.Models
{
    /// <summary>
    /// Унифицированый exception приложения
    /// </summary>
    public class WorkflowException : Exception
    {
        public ExceptionTypeEnum ExceptionType { get; set; }

        public WorkflowException(ExceptionTypeEnum exceptionType) : base()
        {
            ExceptionType = exceptionType;
        }

        public WorkflowException(ExceptionTypeEnum exceptionType, Exception exception) : base(null, exception)
        {
            ExceptionType = exceptionType;
        }

        public WorkflowException(ExceptionTypeEnum exceptionType, string? message, Exception? exception = null) : base(message, exception)
        {
            ExceptionType = exceptionType;
        }
    }
}
