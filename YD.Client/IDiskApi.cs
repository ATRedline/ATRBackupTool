using System;
using YD.Client.Clients;

namespace YD.Client
{
    /// <summary>
    /// Definition of all methods od YD API
    /// </summary>
    public interface IDiskApi : IDisposable
    {
        /// <summary>
        /// Uploading and downloading file operation
        /// </summary>
        IFilesClient Files { get; }

        /// <summary>
        /// Getting files and folders metadata  
        /// </summary>
        IMetaInfoClient MetaInfo { get; }

        /// <summary>
        /// Manipulating with existing files and folders 
        /// </summary>
        ICommandsClient Commands { get; }
    }
}
