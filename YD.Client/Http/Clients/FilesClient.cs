using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using YD.Client.Clients;
using YD.Client.Models;
using YD.Client.Protocol;

namespace YD.Client.Http.Clients
{
    internal class FilesClient : DiskClientBase, IFilesClient
    {
        internal FilesClient(ApiContext apiContext)
            : base(apiContext)
        { }

        public Task<Link> GetUploadLinkAsync(string path, bool overwrite, CancellationToken cancellationToken = default(CancellationToken))
        {
            try
            {
                return GetAsync<object, Link>("resources/upload", new { path, overwrite }, cancellationToken);
            }
            catch
            {
                if (cancellationToken.IsCancellationRequested)
                    return default;

                throw;
            }
        }

        public async Task UploadAsync(Link link, Stream file, BytesCounterDto bytesCounterDto, CancellationToken cancellationToken = default(CancellationToken))
        {
            try
            {
                var url = new Uri(link.Href);
                var stream = new StreamContent(file);
                var method = new HttpMethod(link.Method);
                var streamWithCounter = new StreamContentWithProgressCounter(stream, bytesCounterDto, cancellationToken);
                var requestMessage = new HttpRequestMessage(method, url) { Content = streamWithCounter };

                await SendAsync(requestMessage, cancellationToken);

                return;
            }
            catch
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                throw;
            }
        }

        public Task<Link> GetDownloadLinkAsync(string path, CancellationToken cancellationToken)
        {
            return GetAsync<object, Link>("resources/download", new { path }, cancellationToken);
        }

        public async Task<Stream> DownloadAsync(Link link, CancellationToken cancellationToken = default(CancellationToken))
        {
            var url = new Uri(link.Href);

            var method = new HttpMethod(link.Method);

            var requestMessage = new HttpRequestMessage(method, url);

            HttpResponseMessage responseMessage = await SendAsync(requestMessage, cancellationToken).ConfigureAwait(false);

            return await responseMessage.Content.ReadAsStreamAsync().ConfigureAwait(false);
        }
    }
}
