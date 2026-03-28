using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using YD.Client.Protocol;

namespace YD.Client.Clients
{
    /// <summary>
    /// Disk file operations
    /// </summary>
    public interface ICommandsClient
    {
        /// <summary>
        /// Create folder on Disk
        /// </summary>
        Task<Link> CreateFolderAsync(string path, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Create folder on Disk and wait till operation done
        /// </summary>
        Task CreateFolderAndWaitTillOperationDoneAsync(string path, CancellationToken cancellationToken = default);

        /// <summary>
        /// Copy fileor folder on Disk from one path to another
        /// </summary>
        Task<Link> CopyAsync(CopyFileRequest request, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Move file or folder on Disk from one path to another
        /// </summary>
        Task<Link> MoveAsync(MoveFileRequest request, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Move file or folder on Disk from one path to another and wait till operation done
        /// </summary>
        Task MoveAndWaitTillOperationDoneAsync(MoveFileRequest request, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Delete file or folder on Disk
        /// </summary>
        Task<Link> DeleteAsync(DeleteFileRequest request, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Delete file or folder on Disk
        /// </summary>
        Task DeleteAndWaitTillOperationDoneAsync(DeleteFileRequest request, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Delete files in trash
        /// </summary>
        Task<Link> EmptyTrashAsync(string path, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Delete files in trash
        /// </summary>
        Task<Link> RestoreFromTrashAsync(RestoreFromTrashRequest request, CancellationToken cancellationToken = default(CancellationToken));

        /// <summary>
        /// Return status of operation
        /// </summary>
        Task<Operation> GetOperationStatus(Link link, CancellationToken cancellationToken = default(CancellationToken));
    }
}
