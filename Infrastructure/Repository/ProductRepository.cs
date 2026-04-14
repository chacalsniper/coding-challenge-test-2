using Application.Domain;
using Application.Ports;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Infrastructure.Repository;

public class ProductRepository(string connectionString) : IProductRepository
{
    private const string InsertSellersSql = 
        """
        INSERT INTO SellerProduct (SellerName, ProductId, SellerProductId)
        VALUES (@SellerName, @ProductId, @SellerProductId)
        """;

    private const string GetProductsBySimilaritySql =
        """
        SELECT Id, Name, Brand, Category
        FROM Product
        WHERE (Name LIKE @Name OR @Name IS NULL)
          AND (Brand LIKE @Brand OR @Brand IS NULL)
        """;
    
    private const string GetSellersByProductIdSql =
        """
        SELECT SellerName, SellerProductId
        FROM SellerProduct
        WHERE ProductId = @ProductId
        """;
    
    private const string DeleteSellersSql = 
        """
        DELETE FROM SellerProduct WHERE ProductId = @ProductId
        """;

    private const string UpdateProductSql =
        """
        UPDATE Product
        SET Name = @Name,
            Brand = @Brand,
            Category = @Category
        WHERE Id = @Id
        """;

    private const string InsertProductSql =
        """
            INSERT INTO Product (Name, Brand, Category)
            VALUES (@Name, @Brand, @Category);
            SELECT last_insert_rowid();
        """;

    public async Task<List<Product>> GetBySimilarityAsync(string name, string brand, CancellationToken ct)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);

        var products = await connection.QueryAsync<ProductEntity>(
            new CommandDefinition(
                GetProductsBySimilaritySql,
                new { Name = $"%{name}%", Brand = $"%{brand}%" },
                cancellationToken: ct));

        var result = new List<Product>();

        foreach (var productDto in products)
        {
            var sellers = await connection.QueryAsync<SellerProductEntity>(
                new CommandDefinition(GetSellersByProductIdSql, new { ProductId = productDto.Id }, cancellationToken: ct));

            result.Add(new Product
            {
                Id = productDto.Id,
                Name = productDto.Name,
                Brand = productDto.Brand ?? string.Empty,
                Category = productDto.Category ?? string.Empty,
                Sellers = sellers.Select(s => new ProductSeller
                {
                    SellerName = s.SellerName,
                    SellerProductId = s.SellerProductId.ToString()
                }).ToList().AsReadOnly()
            });
        }

        return result;
    }

    public async Task CreateAsync(Product product, CancellationToken ct)
    {

        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);

        await using var transaction = await connection.BeginTransactionAsync(ct);

        try
        {
            var productId = await connection.ExecuteScalarAsync<int>(
                new CommandDefinition(
                    InsertProductSql,
                    new
                    {
                        product.Name,
                        Brand = string.IsNullOrEmpty(product.Brand) ? null : product.Brand,
                        Category = string.IsNullOrEmpty(product.Category) ? null : product.Category
                    },
                    transaction: transaction,
                    cancellationToken: ct));

            if (product.Sellers.Any())
            {
                foreach (var seller in product.Sellers)
                {
                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            InsertSellersSql,
                            new
                            {
                                SellerName = seller.SellerName,
                                ProductId = productId,
                                SellerProductId = seller.SellerProductId
                            },
                            transaction: transaction,
                            cancellationToken: ct));
                }
            }

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    public async Task UpdateAsync(Product product, CancellationToken ct)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);

        await using var transaction = await connection.BeginTransactionAsync(ct);

        try
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    UpdateProductSql,
                    new
                    {
                        product.Id,
                        product.Name,
                        Brand = string.IsNullOrEmpty(product.Brand) ? null : product.Brand,
                        Category = string.IsNullOrEmpty(product.Category) ? null : product.Category
                    },
                    transaction: transaction,
                    cancellationToken: ct));

            // Delete existing sellers
            await connection.ExecuteAsync(
                new CommandDefinition(
                    DeleteSellersSql,
                    new { ProductId = product.Id },
                    transaction: transaction,
                    cancellationToken: ct));

            // Insert new sellers
            if (product.Sellers.Any())
            {
                

                foreach (var seller in product.Sellers)
                {
                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            InsertSellersSql,
                            new
                            {
                                SellerName = seller.SellerName,
                                ProductId = product.Id,
                                SellerProductId = seller.SellerProductId
                            },
                            transaction: transaction,
                            cancellationToken: ct));
                }
            }

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    private record ProductEntity
    {
        public int Id { get; init; }
        public required string Name { get; init; }
        public string? Brand { get; init; }
        public string? Category { get; init; }
    }

    private record SellerProductEntity
    {
        public int Id { get; init; }
        public int ProductId { get; init; }
        public required string SellerName { get; init; }
        public required string SellerProductId { get; init; }
    }
}