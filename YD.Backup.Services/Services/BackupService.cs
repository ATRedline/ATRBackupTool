using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using YD.Backup.Services.Enums;
using YD.Backup.Services.Helpers;
using YD.Backup.Services.Models;
using YD.Client;
using YD.Client.Http;
using YD.Client.Models;
using YD.Client.Protocol;

namespace YD.Backup.Services.Services
{
    /// <summary>
    /// Корень приложения
    /// </summary>
    public class BackupService
    {
        public event Action? OnExecutedProcessCompleted;
        public event Action<List<string>, PathRecord?, bool>? OnFoundedFilesToRemove;

        private double? _speedBytesPerSecond = null;
        private bool _isRemoveProcessInProgress = false;
        private bool _isUploadProcessInProgress = false;
        private readonly string[] _imageFilesExtensions = [".jpg", ".jpeg", ".png", ".svg", ".heic", ".bmp"];

        public bool IsUploadProcessInProgress => _isUploadProcessInProgress;
        public bool IsProcessInProgress => _isRemoveProcessInProgress || _isUploadProcessInProgress;
        private string BackupDirectoryName => $"/Коллекция {SettingsService.AppSettings.DeviceName}";

        /// <summary>
        /// Возвращает текущую скорость загрузки файлов
        /// </summary>
        public string TryGetUploadSpeedString()
        {
            if (_speedBytesPerSecond is null)
                return "Получение информации о каталогах...";

            if (_speedBytesPerSecond == 0)
                return "Обработка данных...";

            var unitString = "Kbps";
            var speedPerSecond = _speedBytesPerSecond / 1024;

            if (speedPerSecond > 1000)
            {
                unitString = "Mbps";
                speedPerSecond = speedPerSecond / 1024;
            }

            return $"Скорость: {(speedPerSecond):F2} {unitString}";
        }

        /// <summary>
        /// Возвращает содержимое корневой папки бэкапа на ЯД
        /// </summary>
        public async Task<PathRecord?> GetBackupDirectoryOnServerContent(CancellationToken cancellationToken)
        {
            try
            {
                var diskApi = new DiskHttpApi(SettingsService.GetOauthKey());

                return await GetFolderOnServerContent(diskApi, BackupDirectoryName, cancellationToken, depth: 0);
            }
            catch (Exception exception)
            {
                if (exception is YApiException yanedxApiException && yanedxApiException.StatusCode is HttpStatusCode.NotFound)
                    return null;

                throw GetWorkflowException(exception);
            }
        }

        /// <summary>
        /// Запускает процесс синхронизации хранилища с диском
        /// </summary>
        public async Task ExecuteBackupProcess(CancellationToken cancellationToken)
        {
            if (_isUploadProcessInProgress)
                throw new WorkflowException(ExceptionTypeEnum.InvalidUsage, "Процесс клонирования уже запущен");

            if (_isRemoveProcessInProgress)
                throw new WorkflowException(ExceptionTypeEnum.InvalidUsage, "Процессы загрузки и удаления файлов не могут производиться параллельно");

            _isUploadProcessInProgress = true;

            try
            {
                if (SettingsService.AppSettings.FoldersToBackup is not null)
                {
                    var diskApi = new DiskHttpApi(SettingsService.GetOauthKey());
                    var diskInfo = await diskApi.MetaInfo.GetDiskInfoAsync(CancellationToken.None);

                    try
                    {
                        var rootFolderInfo = await diskApi.MetaInfo.GetInfoAsync(new ResourceRequest { Path = BackupDirectoryName });
                    }
                    catch (Exception exception)
                    {
                        if (exception is YApiException yApiException && yApiException.StatusCode is HttpStatusCode.NotFound)
                            await diskApi.Commands.CreateFolderAndWaitTillOperationDoneAsync(BackupDirectoryName);
                        else
                            throw GetWorkflowException(exception);
                    }

                    if (cancellationToken.IsCancellationRequested)
                        return;

                    foreach (var folder in SettingsService.AppSettings.FoldersToBackup)
                    {
                        await ExecuteBackupProcessForFolder(diskApi, folder, cancellationToken);

                        if (cancellationToken.IsCancellationRequested)
                            break;
                    }

                    if (cancellationToken.IsCancellationRequested)
                        return;

                    var filesToRemove = SettingsService.AppSettings.FilesToRemove!
                        .Where(x => (DateTime.Now - x.FoundedDate).TotalDays > 7)
                        .Select(x => x.PathRecord.Path)
                        .ToList();

                    if (filesToRemove.Any())
                    {
                        _isUploadProcessInProgress = false; // Для корректной работы флаг должен проставляться ДО потенциального отображения окна удаления файлов

                        OnFoundedFilesToRemove?.Invoke(filesToRemove, null, true);
                    }

                    SettingsService.AppSettings.LastBackupDate = DateTime.Now;
                    SettingsService.SaveSettings();
                }
            }
            catch (Exception exception)
            {
                throw GetWorkflowException(exception);
            }
            finally
            {
                _isUploadProcessInProgress = false;
            }
        }

        /// <summary>
        /// Удаление файлов в отрыве от процесса бэкапа
        /// </summary>
        public async Task<OperationResult> SearchFilesForRemoveStandalone(CancellationToken cancellationToken)
        {
            if (_isRemoveProcessInProgress)
                throw new WorkflowException(ExceptionTypeEnum.InvalidUsage, "Процесс удаления уже запущен");

            if (_isUploadProcessInProgress)
                throw new WorkflowException(ExceptionTypeEnum.InvalidUsage, "Процессы загрузки и удаления файлов не могут производиться параллельно");

            _isRemoveProcessInProgress = true;

            try
            {
                if (SettingsService.AppSettings.FoldersToBackup is not null)
                {
                    var diskApi = new DiskHttpApi(SettingsService.GetOauthKey());
                    var diskInfo = await diskApi.MetaInfo.GetDiskInfoAsync(CancellationToken.None);

                    try
                    {
                        var rootFolderInfo = await diskApi.MetaInfo.GetInfoAsync(new ResourceRequest { Path = BackupDirectoryName });
                    }
                    catch (Exception exception)
                    {
                        if (exception is YApiException yApiException && yApiException.StatusCode is HttpStatusCode.NotFound)
                            await diskApi.Commands.CreateFolderAndWaitTillOperationDoneAsync(BackupDirectoryName);
                        else
                            throw GetWorkflowException(exception);
                    }

                    if (cancellationToken.IsCancellationRequested)
                        return OperationResult.Success();

                    var foldersToRemove = new List<PathRecord> { };
                    var filesForRemove = new List<FileToRemoveRecord> { };
                    var rootDirectoryPathRecord = new PathRecord
                    {
                        InternalItems = [],
                        Path = BackupDirectoryName,
                        Type = ResourceTypeEnum.Folder
                    };

                    foreach (var folder in SettingsService.AppSettings.FoldersToBackup)
                    {
                        var folderOnLocalDiskData = await GetLocalFolderContent(folder.LocalPath, cancellationToken);

                        if (cancellationToken.IsCancellationRequested)
                            break;

                        var folderOnServerPath = $"{BackupDirectoryName}/{folder.NameOnServer}";
                        var folderOnYDiskData = await GetFolderOnServerContentOrCreateNew(diskApi, folderOnServerPath, cancellationToken);

                        if (cancellationToken.IsCancellationRequested)
                            break;

                        var filesAndFoldersToRemoveFromYDisk = GetFilesToRemove(folderOnLocalDiskData, folderOnYDiskData);

                        rootDirectoryPathRecord.InternalItems.Add(folderOnYDiskData);
                        foldersToRemove.AddRange(filesAndFoldersToRemoveFromYDisk.FoldersToRemove);
                        filesForRemove.AddRange(filesAndFoldersToRemoveFromYDisk.FilesToRemove.Select(x => new FileToRemoveRecord { Folder = folder, FoundedDate = DateTime.Now, PathRecord = x }));
                    }

                    if (cancellationToken.IsCancellationRequested)
                        return OperationResult.Success();

                    if (filesForRemove.Any() || foldersToRemove.Any())
                    {
                        SettingsService.AppSettings.FilesToRemove = filesForRemove;
                        SettingsService.SaveSettings();

                        var listToRemove = filesForRemove.Select(x => x.PathRecord.Path).ToList();

                        if (!listToRemove.Any())
                            listToRemove.AddRange(foldersToRemove.Select(x => x.Path));

                        OnFoundedFilesToRemove?.Invoke(listToRemove, rootDirectoryPathRecord, false);

                        return OperationResult.Success();
                    }
                    else
                    {
                        return OperationResult.Fail("Файлы подлежащие удалению с диска не найдены");
                    }
                }

                return OperationResult.Success();
            }
            catch (Exception exception)
            {
                throw GetWorkflowException(exception);
            }
            finally
            {
                _isRemoveProcessInProgress = false;
            }
        }

        /// <summary>
        /// Удаляет файлы на сервере
        /// </summary>
        public async Task RemoveFiles(List<string> filesToRemoveFromServer, CancellationToken cancellationToken, PathRecord? backupFolderContent = null)
        {
            if (_isUploadProcessInProgress)
                throw new InvalidOperationException("Процессы загрузки и удаления файлов не могут производиться параллельно");

            _isRemoveProcessInProgress = true;

            var diskApi = new DiskHttpApi(SettingsService.GetOauthKey());

            try
            {
                backupFolderContent ??= await GetFolderOnServerContent(diskApi, BackupDirectoryName, cancellationToken);

                if (cancellationToken.IsCancellationRequested)
                    return;

                var itemsToRemove = SettingsService.AppSettings.FilesToRemove!.Where(x => filesToRemoveFromServer.Contains(x.PathRecord.Path)).ToList();

                await RemoveFiles(backupFolderContent);

                async Task RemoveFiles(PathRecord directoryRecord)
                {
                    var internalFiles = directoryRecord.InternalItems!.Where(x => x.Type is ResourceTypeEnum.File).ToArray();
                    var internalDirectories = directoryRecord.InternalItems!.Where(x => x.Type is ResourceTypeEnum.Folder).ToArray();
                    var internalFilesForRemove = internalFiles.Where(x => itemsToRemove.Any(y => y.PathRecord.Path == x.Path)).ToArray();

                    foreach (var internalDirectory in internalDirectories)
                    {
                        await RemoveFiles(internalDirectory);

                        if (cancellationToken.IsCancellationRequested)
                            break;
                    }

                    SettingsService.AppSettings.FilesToRemove = [.. SettingsService.AppSettings.FilesToRemove!.Where(x => !internalFilesForRemove.Any(y => y.Path == x.PathRecord.Path))];

                    if (cancellationToken.IsCancellationRequested)
                        return;

                    if (internalFilesForRemove.Length == internalFiles.Length && (internalDirectories.Length is 0 || internalDirectories.All(x => x.IsForRemove)))
                    {
                        directoryRecord.IsForRemove = true;
                        directoryRecord.InternalItems = [];

                        var request = new DeleteFileRequest { Path = directoryRecord.Path, Permanently = true };

                        await diskApi.Commands.DeleteAndWaitTillOperationDoneAsync(request, cancellationToken);
                    }
                    else
                    {
                        foreach (var internalFile in internalFilesForRemove)
                        {
                            directoryRecord.InternalItems!.Remove(internalFile);

                            var request = new DeleteFileRequest { Path = internalFile.Path, Permanently = true };

                            await diskApi.Commands.DeleteAndWaitTillOperationDoneAsync(request, cancellationToken);

                            if (cancellationToken.IsCancellationRequested)
                                break;
                        }

                        if (cancellationToken.IsCancellationRequested)
                            return;
                    }

                    if (internalFilesForRemove.Any())
                        SettingsService.SaveSettings();
                }
            }
            catch (Exception exception)
            {
                throw GetWorkflowException(exception);
            }
            finally
            {
                _isRemoveProcessInProgress = false;
            }
        }

        /// <summary>
        /// Запускает прцоесс клонирования для конкретной директории
        /// </summary>
        private async Task ExecuteBackupProcessForFolder(DiskHttpApi diskApi, BackupDirectoryRecord folder, CancellationToken cancellationToken)
        {
            SettingsService.ClearNotExistsFoldersRecords();

            if (!SettingsService.AppSettings.FoldersToBackup!.Contains(folder))
                return;

            if (cancellationToken.IsCancellationRequested)
                return;

            var folderOnServerPath = $"{BackupDirectoryName}/{folder.NameOnServer}";
            var folderOnLocalDiskData = await GetLocalFolderContent(folder.LocalPath, cancellationToken);

            if (cancellationToken.IsCancellationRequested)
                return;

            var folderOnYDiskData = await GetFolderOnServerContentOrCreateNew(diskApi, folderOnServerPath, cancellationToken);

            if (cancellationToken.IsCancellationRequested)
                return;

            var filesAndFoldersToRemoveFromYDisk = GetFilesToRemove(folderOnLocalDiskData, folderOnYDiskData);

            await UploadFiles(diskApi, folderOnLocalDiskData, folderOnYDiskData, filesAndFoldersToRemoveFromYDisk, cancellationToken);

            if (cancellationToken.IsCancellationRequested)
                return;

            if (filesAndFoldersToRemoveFromYDisk.FilesToRemove.Any())
            {
                SettingsService.AppSettings.FilesToRemove = SettingsService.AppSettings.FilesToRemove!
                    .Where(x => x.Folder.LocalPath != folder.LocalPath || filesAndFoldersToRemoveFromYDisk.FilesToRemove.Any(y => y.Path == x.PathRecord.Path))
                    .ToList();

                SettingsService.AppSettings.FilesToRemove.AddRange(filesAndFoldersToRemoveFromYDisk.FilesToRemove
                    .Where(x => !SettingsService.AppSettings.FilesToRemove.Any(y => y.PathRecord.Path == x.Path))
                    .Select(x => new FileToRemoveRecord { PathRecord = x, FoundedDate = DateTime.Now, Folder = folder }));

                SettingsService.SaveSettings();
            }
        }

        /// <summary>
        /// Процесс загрузки файлов
        /// </summary>
        private async Task UploadFiles(DiskHttpApi diskApi, PathRecord parentFolderOnLocalDisk, PathRecord parentFolderOnYDisk, RecordsToRemove recordsToRemove, CancellationToken cancellationToken)
        {
            var delay = 0;
            var tooLargeFiles = new ConcurrentStack<string>();
            var semaphore = new SemaphoreSlim(SettingsService.AppSettings.UploadThreadsCount);
            var tasks = new LimitedConcurrentTaskQueue(SettingsService.AppSettings.UploadThreadsCount);

            var bytesCounterDto = new BytesCounterDto();
            var lastTimeCounterChecked = DateTime.UtcNow;
            long lastBytesCount = 0; 
            
            var timer = new Timer(state =>
            {
                var elapsed = (DateTime.UtcNow - lastTimeCounterChecked).TotalSeconds;

                if (elapsed > 0)
                {
                    var totalBytes = Interlocked.Read(ref bytesCounterDto.totalBytes);
                    var bytesWritten = totalBytes - lastBytesCount;

                    lastBytesCount = totalBytes;

                    _speedBytesPerSecond = bytesWritten / elapsed;
                }

                lastTimeCounterChecked = DateTime.UtcNow;

            }, null, TimeSpan.Zero, TimeSpan.FromSeconds(1));

            try
            {
                await UploadProcessInternal(parentFolderOnLocalDisk, parentFolderOnYDisk);
                await Task.WhenAll(tasks.Values);
            }
            catch
            {
                throw;
            }
            finally
            {
                await timer.DisposeAsync();
            }

            _speedBytesPerSecond = null;

            if (tooLargeFiles.Any())
            {
                var message = $"Следующие файлы слишком велики для загрузки:\n{string.Join("\n", tooLargeFiles)}nПереместите данные файлы или добавтье в список исключений";

                throw new WorkflowException(ExceptionTypeEnum.TooLargeFiles, message);
            }

            async Task UploadProcessInternal(PathRecord folderOnLocalDisk, PathRecord folderOnYDisk)
            {
                var localDiskInternalItemsOrdered = folderOnLocalDisk.InternalItems!.OrderByDescending(x => x.Type).ToArray();

                if (cancellationToken.IsCancellationRequested)
                    return;

                foreach (var localItem in localDiskInternalItemsOrdered)
                {
                    var yDiskItem = folderOnYDisk.InternalItems!.FirstOrDefault(yItem => yItem.IsEqual(localItem, checkFolderEqualityByName: true));

                    if (cancellationToken.IsCancellationRequested)
                        break;

                    if (yDiskItem is null)
                    {
                        var targetPath = $"{folderOnYDisk.Path}/{localItem.Name}";

                        if (localItem.Type is ResourceTypeEnum.File)
                        {
                            var fileToReplace = recordsToRemove.FilesToRemove.FirstOrDefault(x => x.IsEqual(localItem));

                            if (fileToReplace is not null && SettingsService.AppSettings.TryTrackFileRelocation)
                            {
                                var fileToReplaceFolderPath = fileToReplace.Path.Replace($"{Path.DirectorySeparatorChar}{fileToReplace.Name}", string.Empty);
                                var fileToReplaceParent = GetParent(parentFolderOnYDisk, fileToReplace, '/');

                                RemoveItemFromToRemoveLists(fileToReplace);

                                fileToReplace.Name = localItem.Name;
                                folderOnYDisk.InternalItems!.Add(fileToReplace);
                                fileToReplaceParent.InternalItems!.Remove(fileToReplace);

                                recordsToRemove.FoldersToRemove = [.. recordsToRemove.FoldersToRemove.Where(x => !x.Path.StartsWith(fileToReplaceFolderPath))];

                                var request = new MoveFileRequest
                                {
                                    Overwrite = true,
                                    Path = targetPath,
                                    From = fileToReplace.Path,
                                };

                                ReplacePaths(fileToReplace, fileToReplace.Path, targetPath);

                                await diskApi.Commands.MoveAndWaitTillOperationDoneAsync(request, cancellationToken);
                            }
                            else
                            {
                                if (cancellationToken.IsCancellationRequested)
                                    break;

                                await semaphore.WaitAsync(cancellationToken);

                                var newFile = new PathRecord
                                {
                                    Path = targetPath,
                                    Name = localItem.Name,
                                    Size = localItem.Size,
                                };

                                folderOnYDisk.InternalItems!.Add(newFile);

                                tasks.Add(Task.Run(async () =>
                                {
                                    try
                                    {
                                        await UploadFileInternal(localItem, folderOnYDisk, cancellationToken);
                                    }
                                    catch
                                    {
                                        throw;
                                    }
                                    finally
                                    {
                                        semaphore.Release();
                                    }

                                }, cancellationToken));
                            }
                        }
                        else
                        {
                            var folderToRename = folderOnYDisk.InternalItems!.FirstOrDefault(x => x.IsEqual(localItem) && !folderOnLocalDisk.InternalItems!.Any(y => y.IsEqual(x, checkFolderEqualityByName: true)));

                            if (folderToRename is not null && SettingsService.AppSettings.TryTrackFileRelocation)
                            {
                                RemoveItemFromToRemoveLists(folderToRename);

                                var request = new MoveFileRequest
                                {
                                    Overwrite = true,
                                    Path = targetPath,
                                    From = folderToRename.Path,
                                };

                                folderToRename.Name = localItem.Name;

                                ReplacePaths(folderToRename, folderToRename.Path, targetPath);

                                await diskApi.Commands.MoveAndWaitTillOperationDoneAsync(request, cancellationToken);
                                await UploadProcessInternal(localItem, folderToRename);
                            }
                            else
                            {
                                var folderToReplace = recordsToRemove.FoldersToRemove.FirstOrDefault(x => x.IsEqual(localItem));

                                if (folderToReplace is not null && SettingsService.AppSettings.TryTrackFileRelocation)
                                {
                                    RemoveItemFromToRemoveLists(folderToReplace);

                                    var folderToReplaceParent = GetParent(parentFolderOnYDisk, folderToReplace, '/');

                                    folderToReplace.Name = localItem.Name;
                                    folderOnYDisk.InternalItems!.Add(folderToReplace);
                                    folderToReplaceParent.InternalItems!.Remove(folderToReplace);

                                    var request = new MoveFileRequest
                                    {
                                        Overwrite = true,
                                        Path = targetPath,
                                        From = folderToReplace.Path,
                                    };

                                    ReplacePaths(folderToReplace, folderToReplace.Path, targetPath);

                                    await diskApi.Commands.MoveAndWaitTillOperationDoneAsync(request, cancellationToken);
                                    await UploadProcessInternal(localItem, folderToReplace);
                                }
                                else
                                {
                                    var folderFullPath = $"{folderOnYDisk.Path}/{localItem.Name}";
                                    var newFolder = new PathRecord
                                    {
                                        Path = targetPath,
                                        InternalItems = [],
                                        Name = localItem.Name,
                                    };

                                    folderOnYDisk.InternalItems!.Add(newFolder);

                                    await diskApi.Commands.CreateFolderAndWaitTillOperationDoneAsync(folderFullPath, cancellationToken);
                                    await UploadProcessInternal(localItem, newFolder);
                                }
                            }
                        }
                    }
                    else if (localItem.Type is ResourceTypeEnum.Folder)
                    {
                        await UploadProcessInternal(localItem, yDiskItem);
                    }
                }
            }

            #region Локальные функции 

            async Task UploadFileInternal(PathRecord localFileRecord, PathRecord yDiskFolderRecord, CancellationToken cancellationToken, int attempts = 0)
            {
                var isImageFile = _imageFilesExtensions.Any(x => localFileRecord.Name.ToLower().EndsWith(x));

                var pathOnServer = $"{yDiskFolderRecord.Path}/{localFileRecord.Name}";
                var tempPathOnServer = $"{yDiskFolderRecord.Path}/{Guid.NewGuid()}";

                try
                {
                    var uploadLink = await diskApi.Files.GetUploadLinkAsync(isImageFile ? pathOnServer : tempPathOnServer, overwrite: true, cancellationToken: cancellationToken);

                    await diskApi.Files.UploadAsync(uploadLink, File.OpenRead(localFileRecord.Path), bytesCounterDto, cancellationToken);

                    if (delay > 0)
                        Interlocked.Add(ref delay, -500);
                }
                catch (Exception exception)
                {
                    if (exception is YApiException yException)
                    {
                        if (yException.StatusCode is HttpStatusCode.RequestEntityTooLarge)
                        {
                            tooLargeFiles.Push(localFileRecord.Path);

                            return;
                        }
                        else if (attempts <= 20)
                        {
                            if (delay < 10000)
                                Interlocked.Add(ref delay, 500);

                            await Task.Delay(delay, cancellationToken);
                            await UploadFileInternal(localFileRecord, yDiskFolderRecord, cancellationToken, attempts += 1);
                        }
                    }

                    await timer.DisposeAsync();

                    _speedBytesPerSecond = null;

                    throw;
                }

                if (!isImageFile)
                {
                    try
                    {
                        // https://yadisk.readthedocs.io/en/stable/known_issues.html

                        var moveFileRequest = new MoveFileRequest() { From = tempPathOnServer, Path = pathOnServer, Overwrite = true };

                        await diskApi.Commands.MoveAsync(moveFileRequest, cancellationToken);
                    }
                    catch
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return;

                        throw;
                    }
                }
            }

            void ReplacePaths(PathRecord record, string oldPath, string newPath)
            {
                record.Path = record.Path.Replace(oldPath, newPath);

                if (record.Type is ResourceTypeEnum.Folder)
                    record.InternalItems!.ForEach(internalRecord => ReplacePaths(internalRecord, oldPath, newPath));
            }

            PathRecord GetParent(PathRecord parentalRecord, PathRecord currentRecord, char separator)
            {
                var result = parentalRecord;
                var pathParts = SplitFilePath(currentRecord.Path.Replace(parentalRecord.Path, string.Empty), separator);

                pathParts = [.. pathParts.Skip(0).Take(pathParts.Length - 2)];

                foreach (var partOfPath in pathParts)
                    result = result.InternalItems!.First(x => x.Name == partOfPath);

                return result;
            }

            void RemoveItemFromToRemoveLists(PathRecord record)
            {
                if (record.Type is ResourceTypeEnum.File)
                {
                    record.IsForRemove = false;
                    recordsToRemove.FilesToRemove.Remove(record);
                    recordsToRemove.FoldersToRemove = [.. recordsToRemove.FoldersToRemove.Where(x => !x.InternalItems!.Contains(record))];
                }
                else
                {
                    record.IsForRemove = false;
                    recordsToRemove.FoldersToRemove.Remove(record);
                    record.InternalItems!.ForEach(x => x.IsForRemove = false);
                    recordsToRemove.FilesToRemove = [.. recordsToRemove.FilesToRemove.Where(x => !record.InternalItems!.Contains(x))];
                }
            }

            #endregion
        }

        /// <summary>
        /// Проходит по структурам файлов на локальном и яд, готовит список файлов и дирректорий на удаление, помечает файлы в структурах
        /// </summary>
        private static RecordsToRemove GetFilesToRemove(PathRecord folderOnLocalDisk, PathRecord folderOnYDisk, RecordsToRemove? recordsToRemove = null)
        {
            recordsToRemove ??= new RecordsToRemove { FilesToRemove = [], FoldersToRemove = [] };

            foreach (var item in folderOnYDisk.InternalItems!)
            {
                if (!folderOnLocalDisk.InternalItems!.Any(x => x.IsEqual(item, checkFolderEqualityByName: true)))
                {
                    item.IsForRemove = true;

                    if (item.Type is ResourceTypeEnum.File)
                    {
                        recordsToRemove.FilesToRemove.Add(item);
                    }
                    else
                    {
                        recordsToRemove.FoldersToRemove.Add(item);

                        MarkAllInternalItemsToRemove(item);
                    }
                }
                else if (item.Type is ResourceTypeEnum.Folder)
                {
                    var localFolder = folderOnLocalDisk.InternalItems!.First(x => x.IsEqual(item, checkFolderEqualityByName: true));

                    GetFilesToRemove(localFolder, item, recordsToRemove);
                }
            };

            if (folderOnYDisk.InternalItems.IsNotEmpty() && folderOnYDisk.InternalItems.All(x => x.IsForRemove))
            {
                folderOnYDisk.IsForRemove = true;
                recordsToRemove.FoldersToRemove.Add(folderOnYDisk);
            }

            return recordsToRemove;

            void MarkAllInternalItemsToRemove(PathRecord folderRecord)
            {
                foreach (var internalItem in folderRecord.InternalItems!)
                {
                    internalItem.IsForRemove = true;

                    if (internalItem.Type is ResourceTypeEnum.File)
                    {
                        recordsToRemove.FilesToRemove.Add(internalItem);
                    }
                    else
                    {
                        recordsToRemove.FoldersToRemove.Add(internalItem);

                        MarkAllInternalItemsToRemove(internalItem);
                    }
                }
            }
        }

        /// <summary>
        /// Получает содержимое дирректории на локальном диске
        /// </summary>
        private async static Task<PathRecord> GetLocalFolderContent(string path, CancellationToken cancellationToken)
        {
            var folderName = path.Split(Path.DirectorySeparatorChar).Last();
            var result = new PathRecord
            {
                Path = $"{path}",
                Name = folderName,
                InternalItems = [],
                Type = ResourceTypeEnum.Folder,
            };

            var recordsToExcludeInLower = SettingsService.AppSettings.FoldersAndFilesToExclude!.Select(x => x.ToLower().Replace(path.ToLower(), string.Empty)).ToArray();
            var directoryContent = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories).Select(x => x.Replace(path, string.Empty)).ToArray();

            directoryContent = [.. directoryContent.Where(x =>
            {
                var recordInLower = x.ToLower();

                return !recordsToExcludeInLower.Any(y => recordInLower.StartsWith(y)) && !recordInLower.EndsWith("desktop.ini");

            })];

            var directoryContentRecordsSplitted = directoryContent.Select(x => SplitFilePath(x, Path.DirectorySeparatorChar)).ToArray().GroupBy(x => x.First());

            foreach (var pathsGroup in directoryContentRecordsSplitted)
            {
                await ProcessPathsGroup(pathsGroup, result);
            }

            return result;

            async Task ProcessPathsGroup(IGrouping<string, string[]> group, PathRecord currentRecord)
            {
                var recordPath = group.Key;
                var internalItems = group.Select(x => x.Skip(1).ToArray()).ToArray();

                currentRecord.InternalItems ??= [];

                if (cancellationToken.IsCancellationRequested)
                    return;

                if (internalItems.Length is 1 && internalItems.First().Length is 0)
                {
                    var fileInfo = new FileInfo($@"{currentRecord.Path}\{recordPath}");

                    currentRecord.InternalItems.Add(new PathRecord
                    {
                        Name = recordPath,
                        Size = fileInfo.Length,
                        Path = fileInfo.FullName,
                        Type = ResourceTypeEnum.File,
                        Md5 = SettingsService.AppSettings.UseMd5ToCompare ? await CalculateMD5(fileInfo.FullName) : string.Empty,
                    });
                }
                else
                {
                    var folderRecord = new PathRecord
                    {
                        Name = recordPath,
                        InternalItems = [],
                        Type = ResourceTypeEnum.Folder,
                        Path = $"{currentRecord.Path}{Path.DirectorySeparatorChar}{recordPath}"
                    };

                    currentRecord.InternalItems.Add(folderRecord);

                    var files = internalItems.Where(x => x.Length == 1).ToArray();

                    foreach (var item in files)
                    {
                        var fileName = item.First();
                        var fileInfo = new FileInfo($"{folderRecord.Path}{Path.DirectorySeparatorChar}{fileName}");

                        folderRecord.InternalItems.Add(new PathRecord
                        {
                            Name = fileName,
                            Size = fileInfo.Length,
                            Path = fileInfo.FullName,
                            Type = ResourceTypeEnum.File,
                            Md5 = SettingsService.AppSettings.UseMd5ToCompare ? await CalculateMD5(fileInfo.FullName) : string.Empty,
                        });

                        if (cancellationToken.IsCancellationRequested)
                            break;
                    }

                    if (cancellationToken.IsCancellationRequested)
                        return;

                    internalItems = [.. internalItems.Where(x => !files.Contains(x))];

                    var internalItemsGroupped = internalItems.GroupBy(x => x.First());

                    foreach (var groupInternal in internalItemsGroupped)
                    {
                        await ProcessPathsGroup(groupInternal, folderRecord);
                    }
                }
            }
        }

        /// <summary>
        /// Возвращает контент дирректории яд или создаёт дирректорию в случае, если она отсутствует
        /// </summary>
        private async Task<PathRecord> GetFolderOnServerContentOrCreateNew(DiskHttpApi diskApi, string folderOnServerPath, CancellationToken cancellationToken)
        {
            try
            {
                return await GetFolderOnServerContent(diskApi, folderOnServerPath, cancellationToken);
            }
            catch (Exception exception)
            {
                if (exception is YApiException yApiException && yApiException.StatusCode is HttpStatusCode.NotFound)
                {
                    await diskApi.Commands.CreateFolderAndWaitTillOperationDoneAsync(folderOnServerPath, cancellationToken);

                    return await GetFolderOnServerContent(diskApi, folderOnServerPath, cancellationToken);
                }
                else
                {
                    throw GetWorkflowException(exception);
                }
            }
        }

        /// <summary>
        /// Получает содержимое дирректории на сервере
        /// </summary>
        private static async Task<PathRecord> GetFolderOnServerContent(DiskHttpApi diskApi, string path, CancellationToken cancellationToken, uint? depth = null, uint? currentDepth = null)
        {
            if (depth.HasValue && !currentDepth.HasValue)
                currentDepth = 0;

            var folderName = path.Split('/').LastOrDefault() ?? path;
            var result = new PathRecord
            {
                Path = $"{path}",
                Name = folderName,
                InternalItems = [],
                Type = ResourceTypeEnum.Folder,
            };

            var limit = 1000;
            var isFinished = false;
            var resourceRequest = new ResourceRequest
            {
                Offset = 0,
                Limit = limit,
                Path = result.Path,
            };

            while (!isFinished && !cancellationToken.IsCancellationRequested)
            {
                var directoryInfo = await diskApi.MetaInfo.GetInfoAsync(resourceRequest, cancellationToken);

                if (cancellationToken.IsCancellationRequested || directoryInfo.Embedded.Total == 0 || directoryInfo.Embedded.Items.IsNullOrEmpty())
                {
                    isFinished = true;

                    break;
                }

                foreach (var item in directoryInfo.Embedded.Items)
                {
                    var itemPath = $"{result.Path}/{item.Name}";

                    if (item.Type is ResourceType.File)
                    {
                        result.InternalItems.Add(new PathRecord
                        {
                            Path = itemPath,
                            Name = item.Name,
                            Size = item.Size,
                            Type = ResourceTypeEnum.File,
                            Md5 = SettingsService.AppSettings.UseMd5ToCompare ? item.Md5 : string.Empty,
                        });
                    }
                    else if (currentDepth.HasValue && depth.HasValue && currentDepth.Value >= depth.Value)
                    {
                        result.InternalItems.Add(new PathRecord
                        {
                            Path = itemPath,
                            Name = item.Name,
                            Type = ResourceTypeEnum.Folder,
                        });
                    }
                    else
                    {
                        var internalFolderResult = await GetFolderOnServerContent(diskApi, itemPath, cancellationToken, depth, currentDepth.HasValue ? currentDepth += 1 : currentDepth);

                        result.InternalItems.Add(internalFolderResult);
                    }
                }

                resourceRequest.Offset += limit;
            }

            return result;
        }

        /// <summary>
        /// Приводит ошибки к унифицированой ошибке приложения
        /// </summary>
        private static WorkflowException GetWorkflowException(Exception exception)
        {
            if (exception is WorkflowException workflowException)
            {
                throw workflowException;
            }
            else if (exception is NotAuthorizedException)
            {
                throw new WorkflowException(ExceptionTypeEnum.NotAuthorized);
            }
            else if (exception is HttpRequestException httpRequestException)
            {
                throw new WorkflowException(ExceptionTypeEnum.NetworkException);
            }
            else if (exception is YApiException yApiException)
            {
                var code = yApiException.StatusCode;

                SettingsService.LogLastException(yApiException, isFrontException: false);

                switch (code)
                {
                    case HttpStatusCode.Locked:
                        {
                            SettingsService.AppSettings.LastBackupDate = DateTime.Now;
                            SettingsService.SaveSettings();

                            throw new WorkflowException(ExceptionTypeEnum.MonthlyLimitReachedOrLocked);
                        }
                    case HttpStatusCode.Forbidden:
                    case HttpStatusCode.InsufficientStorage:
                        {
                            SettingsService.AppSettings.LastBackupDate = DateTime.Now;
                            SettingsService.SaveSettings();

                            throw new WorkflowException(ExceptionTypeEnum.InsufficientSpace);
                        }
                    default:
                        {
                            throw new WorkflowException(ExceptionTypeEnum.UnknownException, exception.Message, exception);
                        }
                }
            }
            else
            {
                SettingsService.LogLastException(exception, isFrontException: false);

                throw new WorkflowException(ExceptionTypeEnum.UnknownException, exception.Message, exception);
            }
        }

        /// <summary>
        /// Получение MD5-хеша файла на локальном диске
        /// </summary>
        private static async Task<string> CalculateMD5(string filename)
        {
            if (!SettingsService.AppSettings.TryTrackFileRelocation)
                return string.Empty;

            using var md5 = MD5.Create();
            using var stream = File.OpenRead(filename);

            var hash = await md5.ComputeHashAsync(stream);

            return Convert.ToHexStringLower(hash);
        }

        /// <summary>
        /// Разделяет путь до файла на сегменты пути
        /// </summary>
        private static string[] SplitFilePath(string filePath, char? separator = null) => [.. filePath.Split(separator ?? '/').Where(x => x.IsNotEmpty())];
    }
}
