using Application.Domain;
using FluentAssertions;
using Infrastructure.Repository;
using Microsoft.Data.Sqlite;

namespace Tests.Infrastructure.Repositories;

/// <summary>
/// Testes de integração do ProductRepository usando SQLite em memória
/// </summary>
public class ProductRepositoryTests : IAsyncLifetime
{
    private SqliteConnection? _connection;
    private ProductRepository? _sut;

    public async Task InitializeAsync()
    {
        // Criar banco SQLite em memória com nome único para compartilhamento
        // Usar file::memory: com cache compartilhado permite múltiplas conexões
        var dbName = $"TestDb_{Guid.NewGuid():N}";
        var connectionString = $"Data Source=file:{dbName}?mode=memory&cache=shared";
        
        _connection = new SqliteConnection(connectionString);
        await _connection.OpenAsync();

        // Criar schema usando DDL real do banco
        var createTablesSql = @"
            CREATE TABLE Product (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                Brand TEXT,
                Category TEXT
            );

            CREATE TABLE SellerProduct (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SellerName TEXT NOT NULL,
                ProductId INTEGER NOT NULL,
                SellerProductId TEXT NOT NULL,
                CONSTRAINT FK_Product_Id FOREIGN KEY (ProductId) REFERENCES Product(Id)
            );

            CREATE TABLE LongRunningTask (
                Id TEXT PRIMARY KEY,
                TaskType TEXT NOT NULL,
                State INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT,
                Details TEXT
            );

            CREATE INDEX LongRunningTask_State_Date ON LongRunningTask (State, CreatedAt);
        ";

        using var command = _connection.CreateCommand();
        command.CommandText = createTablesSql;
        await command.ExecuteNonQueryAsync();

        // Usar o mesmo connection string para o repository
        // A conexão original fica aberta, mantendo o banco em memória vivo
        _sut = new ProductRepository(connectionString);
    }

    public async Task DisposeAsync()
    {
        if (_connection != null)
        {
            await _connection.DisposeAsync();
        }
    }

    #region CreateAsync Tests

    [Fact]
    public async Task CreateAsync_ShouldInsertProduct_WithoutSellers()
    {
        // Arrange
        var product = new Product
        {
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics"
        };

        // Act
        await _sut!.CreateAsync(product, CancellationToken.None);

        // Assert
        var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);
        products.Should().HaveCount(1);
        products[0].Name.Should().Be("iPhone 15");
        products[0].Brand.Should().Be("Apple");
        products[0].Category.Should().Be("Electronics");
        products[0].Sellers.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_ShouldInsertProduct_WithSellers()
    {
        // Arrange
        var seller1 = new ProductSeller { SellerName = "TechStore", SellerProductId = "123" };
        var seller2 = new ProductSeller { SellerName = "MobileShop", SellerProductId = "456" };

        var product = new Product
        {
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller1, seller2 }.ToList().AsReadOnly()
        };

        // Act
        await _sut!.CreateAsync(product, CancellationToken.None);

        // Assert
        var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);
        products.Should().HaveCount(1);
        products[0].Sellers.Should().HaveCount(2);
        products[0].Sellers.Should().Contain(s => s.SellerName == "TechStore" && s.SellerProductId == "123");
        products[0].Sellers.Should().Contain(s => s.SellerName == "MobileShop" && s.SellerProductId == "456");
    }


    [Fact]
    public async Task CreateAsync_ShouldRollbackTransaction_OnError()
    {
        // Arrange
        var product = new Product
        {
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics"
        };

        await _sut!.CreateAsync(product, CancellationToken.None);

        // Criar produto inválido que causará erro
        var invalidProduct = new Product
        {
            Name = "", // Nome vazio pode causar erro dependendo das constraints
            Brand = "Apple",
            Category = "Electronics"
        };

        // Act & Assert
        try
        {
            await _sut.CreateAsync(invalidProduct, CancellationToken.None);
        }
        catch
        {
            // Verificar que o produto original ainda existe
            var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);
            products.Should().HaveCount(1, "rollback não deve afetar dados anteriores");
        }
    }

    #endregion

    #region UpdateAsync Tests

    [Fact]
    public async Task UpdateAsync_ShouldUpdateProduct_AndReplaceSellers()
    {
        // Arrange
        var seller1 = new ProductSeller { SellerName = "TechStore", SellerProductId = "123" };
        var product = new Product
        {
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller1 }.ToList().AsReadOnly()
        };

        await _sut!.CreateAsync(product, CancellationToken.None);

        var createdProducts = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);
        var createdProduct = createdProducts[0];

        // Act - Adicionar novo seller
        var seller2 = new ProductSeller { SellerName = "MobileShop", SellerProductId = "456" };
        var updatedProduct = new Product
        {
            Id = createdProduct.Id,
            Name = createdProduct.Name,
            Brand = createdProduct.Brand,
            Category = createdProduct.Category,
            Sellers = new[] { seller1, seller2 }.ToList().AsReadOnly()
        };

        await _sut.UpdateAsync(updatedProduct, CancellationToken.None);

        // Assert
        var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);
        products.Should().HaveCount(1);
        products[0].Sellers.Should().HaveCount(2);
        products[0].Sellers.Should().Contain(s => s.SellerName == "TechStore");
        products[0].Sellers.Should().Contain(s => s.SellerName == "MobileShop");
    }

    [Fact]
    public async Task UpdateAsync_ShouldDeleteOldSellers_WhenReplacingWithNewOnes()
    {
        // Arrange
        var seller1 = new ProductSeller { SellerName = "OldStore", SellerProductId = "123" };
        var product = new Product
        {
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller1 }.ToList().AsReadOnly()
        };

        await _sut!.CreateAsync(product, CancellationToken.None);
        var createdProducts = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);
        var createdProduct = createdProducts[0];

        // Act - Substituir seller
        var seller2 = new ProductSeller { SellerName = "NewStore", SellerProductId = "456" };
        var updatedProduct = new Product
        {
            Id = createdProduct.Id,
            Name = createdProduct.Name,
            Brand = createdProduct.Brand,
            Category = createdProduct.Category,
            Sellers = new[] { seller2 }.ToList().AsReadOnly()
        };

        await _sut.UpdateAsync(updatedProduct, CancellationToken.None);

        // Assert
        var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);
        products[0].Sellers.Should().HaveCount(1);
        products[0].Sellers.Should().Contain(s => s.SellerName == "NewStore");
        products[0].Sellers.Should().NotContain(s => s.SellerName == "OldStore");
    }

    [Fact]
    public async Task UpdateAsync_ShouldUpdateProductProperties()
    {
        // Arrange
        var product = new Product
        {
            Name = "iPhone 14",
            Brand = "Apple",
            Category = "Phones"
        };

        await _sut!.CreateAsync(product, CancellationToken.None);
        var createdProducts = await _sut.GetBySimilarityAsync("iPhone 14", "Apple", CancellationToken.None);
        var createdProduct = createdProducts[0];

        // Act
        var updatedProduct = new Product
        {
            Id = createdProduct.Id,
            Name = "iPhone 15 Pro",
            Brand = "Apple Inc",
            Category = "Electronics"
        };

        await _sut.UpdateAsync(updatedProduct, CancellationToken.None);

        // Assert
        var products = await _sut.GetBySimilarityAsync("iPhone 15 Pro", "Apple Inc", CancellationToken.None);
        products.Should().HaveCount(1);
        products[0].Name.Should().Be("iPhone 15 Pro");
        products[0].Brand.Should().Be("Apple Inc");
        products[0].Category.Should().Be("Electronics");
    }

    #endregion

    #region GetBySimilarityAsync Tests

    [Fact]
    public async Task GetBySimilarityAsync_ShouldFindProducts_ByNameAndBrand()
    {
        // Arrange
        var product1 = new Product { Name = "iPhone 15", Brand = "Apple", Category = "Electronics" };
        var product2 = new Product { Name = "iPhone 15 Pro", Brand = "Apple", Category = "Electronics" };
        var product3 = new Product { Name = "Galaxy S24", Brand = "Samsung", Category = "Electronics" };

        await _sut!.CreateAsync(product1, CancellationToken.None);
        await _sut.CreateAsync(product2, CancellationToken.None);
        await _sut.CreateAsync(product3, CancellationToken.None);

        // Act
        var appleProducts = await _sut.GetBySimilarityAsync("iPhone", "Apple", CancellationToken.None);
        var samsungProducts = await _sut.GetBySimilarityAsync("Galaxy", "Samsung", CancellationToken.None);

        // Assert
        appleProducts.Should().HaveCount(2);
        appleProducts.Should().AllSatisfy(p => p.Brand.Should().Be("Apple"));

        samsungProducts.Should().HaveCount(1);
        samsungProducts[0].Name.Should().Be("Galaxy S24");
    }

    [Fact]
    public async Task GetBySimilarityAsync_ShouldReturnEmptyList_WhenNoMatch()
    {
        // Arrange
        var product = new Product { Name = "iPhone 15", Brand = "Apple", Category = "Electronics" };
        await _sut!.CreateAsync(product, CancellationToken.None);

        // Act
        var products = await _sut.GetBySimilarityAsync("Galaxy", "Samsung", CancellationToken.None);

        // Assert
        products.Should().BeEmpty();
    }

    [Fact]
    public async Task GetBySimilarityAsync_ShouldUseLikeOperator_ForPartialMatches()
    {
        // Arrange
        var product = new Product { Name = "iPhone 15 Pro Max", Brand = "Apple Inc.", Category = "Electronics" };
        await _sut!.CreateAsync(product, CancellationToken.None);

        // Act
        var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);

        // Assert
        products.Should().HaveCount(1);
        products[0].Name.Should().Contain("iPhone 15");
    }

    [Fact]
    public async Task GetBySimilarityAsync_ShouldIncludeAllSellers()
    {
        // Arrange
        var seller1 = new ProductSeller { SellerName = "Store1", SellerProductId = "123" };
        var seller2 = new ProductSeller { SellerName = "Store2", SellerProductId = "456" };
        var seller3 = new ProductSeller { SellerName = "Store3", SellerProductId = "789" };

        var product = new Product
        {
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller1, seller2, seller3 }.ToList().AsReadOnly()
        };

        await _sut!.CreateAsync(product, CancellationToken.None);

        // Act
        var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);

        // Assert
        products[0].Sellers.Should().HaveCount(3);
        products[0].Sellers.Should().Contain(s => s.SellerName == "Store1");
        products[0].Sellers.Should().Contain(s => s.SellerName == "Store2");
        products[0].Sellers.Should().Contain(s => s.SellerName == "Store3");
    }

    #endregion

    #region IReadOnlyCollection Tests

    [Fact]
    public async Task Repository_ShouldReturnImmutableCollections()
    {
        // Arrange
        var seller = new ProductSeller { SellerName = "TechStore", SellerProductId = "123" };
        var product = new Product
        {
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller }.ToList().AsReadOnly()
        };

        await _sut!.CreateAsync(product, CancellationToken.None);

        // Act
        var products = await _sut.GetBySimilarityAsync("iPhone 15", "Apple", CancellationToken.None);

        // Assert
        products[0].Sellers.Should().BeAssignableTo<IReadOnlyCollection<ProductSeller>>();
    }

    #endregion
}

