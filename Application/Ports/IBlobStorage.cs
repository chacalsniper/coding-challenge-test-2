namespace Application.Ports;

public interface IBlobStorage
{
    Task WriteAsync(string fileName, Stream stream, CancellationToken ct = default);
    Task<Stream> GetStreamAsync(string fileName, CancellationToken ct = default);
}