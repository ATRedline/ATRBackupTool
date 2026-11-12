using System;
using System.Collections.Generic;
using System.Text;
using YD.Backup.Services.Enums;

namespace YD.Backup.Services.Services
{
    public class OperationResult
    {
        public bool IsFail => !IsSuccess;
        public bool IsSuccess { get; set; }
        public string Message { get; set; }
        public EventTypeEnum EventType { get; set; }

        public static OperationResult Success() => new() { IsSuccess = true };
        public static OperationResult Fail(string message) => new() { Message = message };
        public static OperationResult Fail(string message, EventTypeEnum eventType) => new() { Message = message, EventType = eventType };
    }
}
