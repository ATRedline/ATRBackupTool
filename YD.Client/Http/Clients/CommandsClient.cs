using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using YD.Client.Clients;
using YD.Client.Protocol;

namespace YD.Client.Http.Clients
{
    internal class CommandsClient : DiskClientBase, ICommandsClient
    {
        internal CommandsClient(ApiContext apiContext)
            : base(apiContext)
        { }

        public Task<Link> CreateFolderAsync(string path, CancellationToken cancellationToken = default)
        {
            return PutAsync<object, object, Link>("resources", new { path }, /*requestBody*/ null, cancellationToken);
        }

        public Task<Link> CopyAsync(CopyFileRequest request, CancellationToken cancellationToken = default)
        {
            return PostAsync<CopyFileRequest, object, Link>("resources/copy", request, /*requestBody*/ null, cancellationToken);
        }

        public Task<Link> MoveAsync(MoveFileRequest request, CancellationToken cancellationToken = default)
        {
            return PostAsync<CopyFileRequest, object, Link>("resources/move", request, /*requestBody*/ null, cancellationToken);
        }

        public Task<Link> DeleteAsync(DeleteFileRequest request, CancellationToken cancellationToken = default)
        {
            return DeleteAsync<CopyFileRequest, object, Link>("resources", request, /*requestBody*/ null, cancellationToken);
        }

        public Task<Link> EmptyTrashAsync(string path, CancellationToken cancellationToken = default)
        {
            return DeleteAsync<object, object, Link>("trash/resources", new { path }, /*requestBody*/ null, cancellationToken);
        }

        public Task<Link> RestoreFromTrashAsync(RestoreFromTrashRequest request, CancellationToken cancellationToken = default)
        {
            return PutAsync<RestoreFromTrashRequest, object, Link>("trash/resources", request, /*requestBody*/ null, cancellationToken);
        }

        public async Task<Operation> GetOperationStatus(Link link, CancellationToken cancellationToken = default)
        {
            var url = new Uri(link.Href);

            var method = new HttpMethod(link.Method);

            var requestMessage = new HttpRequestMessage(method, url);

            HttpResponseMessage responseMessage = await SendAsync(requestMessage, cancellationToken).ConfigureAwait(false);

            Operation operation = await ReadResponse<Operation>(responseMessage, cancellationToken).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
            {
                return new Operation() { HttpStatusCode = HttpStatusCode.UnavailableForLegalReasons, Status = OperationStatus.Failure };
            }
            else if (operation == null)
            {
                throw new Exception("Unexpected empty result.");
            }

            return operation;
        }

        public async Task CreateFolderAndWaitTillOperationDoneAsync(string path, CancellationToken cancellationToken = default)
        {
            try
            {
                var link = await PutAsync<object, object, Link>("resources", new { path }, /*requestBody*/ null, cancellationToken);

                if (link.Href is not null && link.Href.Length > 0)
                {
                    while (true)
                    {
                        var operationStatusResult = await GetOperationStatus(link, cancellationToken);

                        if (cancellationToken.IsCancellationRequested)
                            break;

                        if (operationStatusResult.Status is OperationStatus.Failed || operationStatusResult.Status is OperationStatus.Failure)
                        {
                            var errorMessage = $"Ошибка в процессе создания каталога ({path})";

                            throw new YApiException(operationStatusResult.HttpStatusCode, errorMessage,
                                new ErrorDescription { HttpStatusCode = operationStatusResult.HttpStatusCode, Description = errorMessage, Error = errorMessage });
                        }

                        if (operationStatusResult.Status is OperationStatus.Success)
                            break;

                        await Task.Delay(TimeSpan.FromSeconds(0.5), cancellationToken);
                    }
                }
            }
            catch
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                throw;
            }
        }

        public async Task MoveAndWaitTillOperationDoneAsync(MoveFileRequest request, CancellationToken cancellationToken = default)
        {
            try
            {
                var link = await PostAsync<CopyFileRequest, object, Link>("resources/move", request, /*requestBody*/ null, cancellationToken);

                if (link.Href is not null && link.Href.Length > 0)
                {
                    while (true)
                    {
                        var operationStatusResult = await GetOperationStatus(link, cancellationToken);

                        if (cancellationToken.IsCancellationRequested)
                            break;

                        if (operationStatusResult.Status is OperationStatus.Failed || operationStatusResult.Status is OperationStatus.Failure)
                        {
                            var errorMessage = $"Ошибка в процессе перемещения файла/каталога ({request.From})";

                            throw new YApiException(operationStatusResult.HttpStatusCode, errorMessage,
                                new ErrorDescription { HttpStatusCode = operationStatusResult.HttpStatusCode, Description = errorMessage, Error = errorMessage });
                        }

                        if (operationStatusResult.Status is OperationStatus.Success)
                            break;

                        await Task.Delay(TimeSpan.FromSeconds(0.5), cancellationToken);
                    }
                }
            }
            catch
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                throw;
            }
        }

        public async Task DeleteAndWaitTillOperationDoneAsync(DeleteFileRequest request, CancellationToken cancellationToken = default)
        {
            try
            {
                var link = await DeleteAsync<CopyFileRequest, object, Link>("resources", request, /*requestBody*/ null, cancellationToken);

                if (link.Href is not null && link.Href.Length > 0)
                {
                    while (true)
                    {
                        var operationStatusResult = await GetOperationStatus(link, cancellationToken);

                        if (cancellationToken.IsCancellationRequested)
                            break;

                        if (operationStatusResult.Status is OperationStatus.Failed || operationStatusResult.Status is OperationStatus.Failure)
                        {
                            var errorMessage = $"Ошибка в процессе удаления ({request.Path})";

                            throw new YApiException(operationStatusResult.HttpStatusCode, errorMessage,
                                new ErrorDescription { HttpStatusCode = operationStatusResult.HttpStatusCode, Description = errorMessage, Error = errorMessage });
                        }

                        if (operationStatusResult.Status is OperationStatus.Success)
                            break;

                        await Task.Delay(TimeSpan.FromSeconds(0.5), cancellationToken);
                    }
                }
            }
            catch
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                throw;
            }
        }
    }
}
