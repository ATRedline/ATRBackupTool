using YD.Backup.Services.Enums;
using YD.Backup.Services.Models;

namespace YD.Backup.Services.Services
{
    /// <summary>
    /// Определяет логику, синхронизирует взаимодействие различных процессов 
    /// (открытие окна настроек, процесс бекапа, процесс поиска файлов для удаления, процесс удаления файлов) между собой
    /// Запускает основной фоновый цикл приложения
    /// </summary>
    public  class BackupToolStatesManager
    {
        private const string serviceTerminatedUponNetworkErrorText = $"Не удаётся установить соединение с диском, процесс будет возобновлён\nтолько после ручного запуска или перезапуска программы";

        private Action? afterOperationFunc;
        private Action? beforeOperationFunc;
        private readonly BackupService backupService;
        private readonly Action<Exception> handleExceptionFunc;

        private BackupToolStatesManager() { }

        public BackupToolStatesManager(BackupService backupService, Action<Exception> handleExceptionFunc, Action? beforeOperationFunc = null, Action? afterOperationFunc = null) 
        {
            this.backupService = backupService;
            this.handleExceptionFunc = handleExceptionFunc;
        }

        private int restoreAfterExceptionAttemptsCount = 0;

        private bool isServiceFrozen = false;
        private bool isBackupWasInProcessWhenFroze = false;
        private bool isProcessWasTerminatedPermanent = false;
        private bool isUploadProcessWasExecutedLastTime = false;
        private bool isBackupMustBeResumedAfterException = false;
        private bool isFilesRemoveProcessWasExecutedLastTime = false;
        private bool isFilesForRemoveSearchProcessWasExecutedLastTime = false;
        private bool IsProcessInProgress => backupService.IsProcessInProgress;

        private CancellationTokenSource? _backupProcessCancellationTokenSource { get; set; }

        /// <summary>
        /// Фоновый процесс осуществляющий запуск процесса клонирования по расписанию или после непредвиденных остановок/остановок по требованию
        /// </summary>
        public async Task ExecuteBackgroundWorker()
        {
            while (true)
            {
                var appSettings = SettingsService.AppSettings;

                if (SettingsService.IsCompleted && !isProcessWasTerminatedPermanent && !IsProcessInProgress && !isServiceFrozen)
                {
                    var period = isBackupWasInProcessWhenFroze
                        ? TimeSpan.FromSeconds(1)
                        : isBackupMustBeResumedAfterException 
                            ? TimeSpan.FromHours(1)
                            : appSettings.IsBackupWeekly 
                                ? TimeSpan.FromDays(7) 
                                : TimeSpan.FromDays(1);

                    if (!appSettings.LastBackupDate.HasValue || DateTime.Now - appSettings.LastBackupDate.Value > period)
                    {
                        try
                        {
                            if (restoreAfterExceptionAttemptsCount > 2)
                            {
                                isProcessWasTerminatedPermanent = true;
                                restoreAfterExceptionAttemptsCount = 0;
                                isBackupMustBeResumedAfterException = false;

                                handleExceptionFunc(new WorkflowException(ExceptionTypeEnum.MessageDelivery, serviceTerminatedUponNetworkErrorText));

                                continue;
                            }
                            else if (isBackupMustBeResumedAfterException)
                            {
                                restoreAfterExceptionAttemptsCount++;
                            }

                            isBackupWasInProcessWhenFroze = false;
                            isBackupMustBeResumedAfterException = false;

                            if ((isBackupWasInProcessWhenFroze || isBackupMustBeResumedAfterException) && isFilesForRemoveSearchProcessWasExecutedLastTime)
                            {
                                var result = await ExecuteFilesToRemoveSearchProcess();

                                if (result.IsFail)
                                {
                                    handleExceptionFunc(new WorkflowException(ExceptionTypeEnum.MessageDelivery, result.Message));

                                    continue;
                                }
                            }
                            else
                            {
                                await ExecuteBackupProcess();
                            }

                            restoreAfterExceptionAttemptsCount = 0;
                        }
                        catch(Exception exception)
                        {
                            handleExceptionFunc(exception);
                        }
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(10));
            }
        }

        /// <summary>
        /// Устанавливает флаг о невозможности запуска процесса клонирования
        /// </summary>
        public void FrozeService()
        {
            isServiceFrozen = true;
        }

        /// <summary>
        /// Устанавливает флаг о невозможности запуска процесса клонирования и завершает все текущие операции
        /// </summary>
        public async Task AbortOperationsAndFrozeService()
        {
            FrozeService();

            isBackupWasInProcessWhenFroze = IsProcessInProgress;

            await AbortExecutedProcess();
        }

        /// <summary>
        /// Рамораживает сервис, делает операции снова доступными
        /// </summary>
        public async Task UnfrozeService()
        {
            await TillProcessInProgress();

            isServiceFrozen = false;
        }

        /// <summary>
        /// Логика возобновления процесса клонирования после обработанной ошибки
        /// </summary>
        public void ResumeServiceAfterException()
        {
            if (isFilesRemoveProcessWasExecutedLastTime)
            {
                isProcessWasTerminatedPermanent = true;
                handleExceptionFunc(new WorkflowException(ExceptionTypeEnum.MessageDelivery, serviceTerminatedUponNetworkErrorText));
            }
            {
                isBackupMustBeResumedAfterException = true;
            }
        }

        /// <summary>
        /// Запуск процесса клонирования
        /// </summary>
        public async Task<OperationResult> ExecuteBackupProcess()
        {
            try
            {
                beforeOperationFunc?.Invoke();

                if (SettingsService.IsCompleted)
                {
                    if (IsProcessInProgress)
                    {
                        return OperationResult.Fail("Невозможно запустить процесс клонирования при запущенном процессе.", EventTypeEnum.Critical);
                    }
                    else
                    {
                        using (var backupProcessCancellationTokenSource = new CancellationTokenSource())
                        {
                            _backupProcessCancellationTokenSource = backupProcessCancellationTokenSource;

                            try
                            {
                                isProcessWasTerminatedPermanent = false;
                                isUploadProcessWasExecutedLastTime = true;
                                isFilesRemoveProcessWasExecutedLastTime = false;
                                isFilesForRemoveSearchProcessWasExecutedLastTime = false;

                                await backupService.ExecuteBackupProcess(_backupProcessCancellationTokenSource.Token);

                                return OperationResult.Success();
                            }
                            catch (TaskCanceledException)
                            {
                                return OperationResult.Success();
                            }
                            catch
                            {
                                throw;
                            }
                        }
                    }
                }
                else
                {
                    return OperationResult.Fail("Не заполнен авторизационный токен, или не выбраны папки для Бэкапа", EventTypeEnum.WrongSettings);
                }
            }
            finally
            {
                afterOperationFunc?.Invoke();
            }
        }

        /// <summary>
        /// Запускает процесс поиска файлов для удаления
        /// </summary>
        public async Task<OperationResult> ExecuteFilesToRemoveSearchProcess()
        {
            try
            {
                beforeOperationFunc?.Invoke();

                if (SettingsService.IsCompleted)
                {
                    if (IsProcessInProgress)
                    {
                        return OperationResult.Fail("Невозможно запустить процесс клонирования при запущенном процессе.", EventTypeEnum.Critical);
                    }
                    else
                    {
                        using (var backupProcessCancellationTokenSource = new CancellationTokenSource())
                        {
                            _backupProcessCancellationTokenSource = backupProcessCancellationTokenSource;

                            try
                            {
                                isProcessWasTerminatedPermanent = false;
                                isUploadProcessWasExecutedLastTime = false;
                                isFilesRemoveProcessWasExecutedLastTime = false;
                                isFilesForRemoveSearchProcessWasExecutedLastTime = true;

                                var result = await backupService.SearchFilesForRemoveStandalone(_backupProcessCancellationTokenSource.Token);

                                return result;
                            }
                            catch (TaskCanceledException)
                            {
                                return OperationResult.Success();
                            }
                            catch
                            {
                                throw;
                            }
                        }
                    }
                }
                else
                {
                    return OperationResult.Fail("Не заполнен авторизационный токен, или не выбраны папки для Бэкапа", EventTypeEnum.WrongSettings);
                }
            }
            finally
            {
                afterOperationFunc?.Invoke();
            }
        }

        /// <summary>
        /// Запускает процесс удаления файлов
        /// </summary>
        public async Task<OperationResult> RemoveFiles(List<string> filesToRemove, PathRecord? backupFolderContent)
        {
            try
            {
                beforeOperationFunc?.Invoke();

                if (SettingsService.IsCompleted)
                {
                    if (IsProcessInProgress)
                    {
                        return OperationResult.Fail("Невозможно запустить процесс удаления файлов при запущенном процессе.", EventTypeEnum.Critical);
                    }
                    else
                    {
                        using (var backupProcessCancellationTokenSource = new CancellationTokenSource())
                        {
                            _backupProcessCancellationTokenSource = backupProcessCancellationTokenSource;

                            try
                            {
                                isProcessWasTerminatedPermanent = false;
                                isUploadProcessWasExecutedLastTime = false;
                                isFilesRemoveProcessWasExecutedLastTime = true;
                                isFilesForRemoveSearchProcessWasExecutedLastTime = false;

                                await backupService.RemoveFiles(filesToRemove, _backupProcessCancellationTokenSource!.Token, backupFolderContent);

                                return OperationResult.Success();
                            }
                            catch (TaskCanceledException)
                            {
                                return OperationResult.Success();
                            }
                            catch
                            {
                                throw;
                            }
                        }
                    }
                }
                else
                {
                    return OperationResult.Fail("Не заполнен авторизационный токен, или не выбраны папки для Бэкапа", EventTypeEnum.WrongSettings);
                }
            }
            finally
            {
                afterOperationFunc?.Invoke();
            }
        }

        /// <summary>
        /// Останавливает запущенные процессы
        /// </summary>
        public async Task AbortExecutedProcess(bool isManualAction = false)
        {
            if (IsProcessInProgress)
            {
                isProcessWasTerminatedPermanent = isManualAction;

                _backupProcessCancellationTokenSource?.Cancel();

                await TillProcessInProgress();
            }
        }

        /// <summary>
        /// Функция ожидания завершения запущенных процессов
        /// </summary>
        private async Task TillProcessInProgress()
        {
            while (IsProcessInProgress)
                await Task.Delay(TimeSpan.FromSeconds(0.1));
        }
    }
}
