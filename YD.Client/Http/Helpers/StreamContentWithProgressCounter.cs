using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using YD.Client.Models;

/// <summary>
/// HttpContent с отслеживанием скорости загрузки
/// </summary>
public class StreamContentWithProgressCounter : HttpContent
{
    private long _contentLength = -1;
    private readonly StreamContent _inner;
    private readonly BytesCounterDto _bytesCounterObject;
    private readonly CancellationToken _cancellationToken;

    /// <summary>
    /// HttpContent с отслеживанием скорости загрузки
    /// </summary>
    public StreamContentWithProgressCounter(StreamContent inner, BytesCounterDto bytesCounterDto, CancellationToken cancellationToken)
    {
        _inner = inner;
        _bytesCounterObject = bytesCounterDto;
        _cancellationToken = cancellationToken;

        foreach (var header in inner.Headers)
            Headers.TryAddWithoutValidation(header.Key, header.Value);
    }

    /// <summary>
    /// Сериализация в стрим отслеживанием скорости загрузки
    /// </summary>
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext context)
    {
        _contentLength = _inner.Headers.ContentLength.Value;

        using (var innerStream = await _inner.ReadAsStreamAsync())
        {
            try
            {
                int bytesWritten;
                var buffer = new byte[8192];

                while ((bytesWritten = await innerStream.ReadAsync(buffer)) > 0)
                {
                    if (_cancellationToken.IsCancellationRequested)
                        break;

                    await stream.WriteAsync(buffer.AsMemory(0, bytesWritten), _cancellationToken);

                    if (_bytesCounterObject is not null)
                        Interlocked.Add(ref _bytesCounterObject.totalBytes, bytesWritten);
                }
            }
            catch
            {
                if (_cancellationToken.IsCancellationRequested)
                    return;

                throw;
            }
        }
    }

    /// <summary>
    /// Рассчитать длину
    /// </summary>
    protected override bool TryComputeLength(out long length)
    {
        length = _contentLength;

        return length > -1;
    }
}