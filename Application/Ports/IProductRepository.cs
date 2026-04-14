using Application.Domain;

namespace Application.Ports;

public interface IProductRepository
{
    Task<List<Product>> GetBySimilarityAsync(string name, string brand, CancellationToken ct);
    Task CreateAsync(Product product, CancellationToken ct);
    Task UpdateAsync(Product product, CancellationToken ct);
}