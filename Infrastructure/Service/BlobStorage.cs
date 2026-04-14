using Application.Ports;
using Application.Service;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Service;

public class BlobStorage(ILogger<BlobStorage> logger) : IBlobStorage
{
    public async Task WriteAsync(string fileName, Stream stream, CancellationToken ct = default)
    {
        if (File.Exists(fileName))
        {
            throw new InvalidOperationException($"File '{fileName}' already exists.");
        }
        
        await using var fileStream = new FileStream(fileName, FileMode.Create, FileAccess.Write);
        await stream.CopyToAsync(fileStream, ct);
        
        logger.LogInformation($"File '{fileName}' saved.");
    }

    public Task<Stream> GetStreamAsync(string fileName, CancellationToken ct = default)
    {
        var fileStream = new FileStream(fileName, FileMode.Open, FileAccess.Read);
        return Task.FromResult<Stream>(fileStream);
    }
}