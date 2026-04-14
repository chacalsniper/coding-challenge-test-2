using Application.Ports;

namespace Application.Service;

public interface IProductService
{
    Task<LongRunningTask> CreateProductBulkImportTask(Stream bulkImportJsonStream, CancellationToken ct);
    Task ProcessProductBulkImportAsync(string taskId, CancellationToken ct);
}