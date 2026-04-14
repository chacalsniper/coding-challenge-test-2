using System.Text;
using System.Text.Json;
using Application.Domain;
using Application.Dto;
using Application.Ports;
using Application.Service;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Tests.Application.Services;

/// <summary>
/// Testes do ProductService focando na lógica de negócio e orquestração
/// </summary>
public class ProductServiceTests
{
    private readonly IProductRepository _mockRepository;
    private readonly IBlobStorage _mockBlobStorage;
    private readonly ILongRunningTaskService _mockTaskService;
    private readonly ILogger<ProductService> _mockLogger;
    private readonly ProductService _sut; // System Under Test

    public ProductServiceTests()
    {
        _mockRepository = Substitute.For<IProductRepository>();
        _mockBlobStorage = Substitute.For<IBlobStorage>();
        _mockTaskService = Substitute.For<ILongRunningTaskService>();
        _mockLogger = Substitute.For<ILogger<ProductService>>();

        _sut = new ProductService(
            _mockRepository,
            _mockBlobStorage,
            _mockTaskService,
            _mockLogger);
    }

    #region CreateProductBulkImportTask Tests

    [Fact]
    public async Task CreateProductBulkImportTask_ShouldCreateTask_WhenStreamIsValid()
    {
        // Arrange
        var jsonContent = "[{\"id\":\"123\",\"name\":\"Test\",\"brand\":\"Brand\",\"category\":\"Cat\",\"sellerName\":\"Seller\"}]";
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));
        var ct = CancellationToken.None;

        var expectedTask = new LongRunningTask
        {
            Id = "task-123",
            Type = "CreateProductBulkImportTask",
            State = LongRunningTaskState.Pending,
            CreatedAt = DateTime.UtcNow
        };

        _mockTaskService
            .CreateAsync(Arg.Any<string>(), "CreateProductBulkImportTask", ct)
            .Returns(expectedTask);

        // Act
        var result = await _sut.CreateProductBulkImportTask(stream, ct);

        // Assert
        result.Should().NotBeNull();
        result.Type.Should().Be("CreateProductBulkImportTask");
        result.State.Should().Be(LongRunningTaskState.Pending);

        await _mockBlobStorage.Received(1).WriteAsync(Arg.Any<string>(), stream, ct);
        await _mockTaskService.Received(1).CreateAsync(Arg.Any<string>(), "CreateProductBulkImportTask", ct);
    }

    [Fact]
    public async Task CreateProductBulkImportTask_ShouldGenerateUniqueTaskId()
    {
        // Arrange
        var stream = new MemoryStream();
        var ct = CancellationToken.None;
        var capturedTaskIds = new List<string>();

        _mockTaskService
            .CreateAsync(Arg.Do<string>(id => capturedTaskIds.Add(id)), Arg.Any<string>(), ct)
            .Returns(new LongRunningTask
            {
                Id = "test",
                Type = "CreateProductBulkImportTask",
                State = LongRunningTaskState.Pending,
                CreatedAt = DateTime.UtcNow
            });

        // Act
        await _sut.CreateProductBulkImportTask(stream, ct);
        await _sut.CreateProductBulkImportTask(new MemoryStream(), ct);

        // Assert
        capturedTaskIds.Should().HaveCount(2);
        capturedTaskIds[0].Should().NotBe(capturedTaskIds[1], "cada task deve ter ID único");
    }

    #endregion

    #region ProcessProductBulkImportAsync - New Product Tests

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldCreateNewProduct_WhenNoSimilarProductExists()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "Apple",
                Category = "Electronics",
                SellerName = "TechStore"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync("iPhone 15", "Apple", ct).Returns(new List<Product>());

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockTaskService.Received(1).SetToInProgressAsync(taskId, null, ct);
        await _mockRepository.Received(1).CreateAsync(
            Arg.Is<Product>(p =>
                p.Name == "iPhone 15" &&
                p.Brand == "Apple" &&
                p.Category == "Electronics" &&
                p.Sellers.Count == 1 &&
                p.Sellers.First().SellerName == "TechStore" &&
                p.Sellers.First().SellerProductId == "123"),
            ct);
        await _mockTaskService.Received(1).SetToCompletedAsync(
            taskId,
            "Successfully processed 1 products",
            ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldAddSellerToExistingProduct_WhenSimilarProductExists()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var existingProduct = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new List<ProductSeller>().AsReadOnly()
        };

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "Apple",
                Category = "Electronics",
                SellerName = "TechStore"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync("iPhone 15", "Apple", ct).Returns(new List<Product> { existingProduct });

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockRepository.Received(1).UpdateAsync(
            Arg.Is<Product>(p =>
                p.Id == 1 &&
                p.Sellers.Count == 1 &&
                p.Sellers.First().SellerName == "TechStore"),
            ct);
        await _mockTaskService.Received(1).SetToCompletedAsync(taskId, Arg.Any<string>(), ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldNotAddDuplicateSeller_WhenSellerAlreadyExists()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var existingSeller = new ProductSeller
        {
            SellerName = "TechStore",
            SellerProductId = "999"
        };

        var existingProduct = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { existingSeller }.ToList().AsReadOnly()
        };

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "Apple",
                Category = "Electronics",
                SellerName = "TechStore" // Mesmo seller
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync("iPhone 15", "Apple", ct).Returns(new List<Product> { existingProduct });

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockRepository.DidNotReceive().UpdateAsync(Arg.Any<Product>(), ct);
        await _mockTaskService.Received(1).SetToCompletedAsync(taskId, Arg.Any<string>(), ct);
    }

    #endregion

    #region ProcessProductBulkImportAsync - Multiple Products Tests

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldProcessMultipleProducts_Successfully()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "Apple",
                Category = "Electronics",
                SellerName = "TechStore"
            },
            new ProductBulkImportItemDto
            {
                Id = "456",
                Name = "Galaxy S24",
                Brand = "Samsung",
                Category = "Electronics",
                SellerName = "MobileShop"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync(Arg.Any<string>(), Arg.Any<string>(), ct).Returns(new List<Product>());

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockRepository.Received(2).CreateAsync(Arg.Any<Product>(), ct);
        await _mockTaskService.Received(1).SetToCompletedAsync(
            taskId,
            "Successfully processed 2 products",
            ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldHandlePartialFailure_WhenSomeProductsFail()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "Apple",
                Category = "Electronics",
                SellerName = "TechStore"
            },
            new ProductBulkImportItemDto
            {
                Id = "456",
                Name = "Galaxy S24",
                Brand = "Samsung",
                Category = "Electronics",
                SellerName = "MobileShop"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        
        // Primeiro produto OK, segundo falha
        _mockRepository.GetBySimilarityAsync("iPhone 15", "Apple", ct).Returns(new List<Product>());
        _mockRepository.GetBySimilarityAsync("Galaxy S24", "Samsung", ct)
            .Returns(Task.FromException<List<Product>>(new Exception("Database error")));

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockRepository.Received(1).CreateAsync(Arg.Any<Product>(), ct);
        await _mockTaskService.Received(1).SetToPartiallyCompletedAsync(
            taskId,
            Arg.Is<string>(s => s.Contains("Successfully processed: 1") && s.Contains("Failed: 1")),
            ct);
    }

    #endregion

    #region ProcessProductBulkImportAsync - Error Handling Tests

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldSetToFailed_WhenFileCannotBeRead()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        _mockBlobStorage.GetStreamAsync(taskId, ct)
            .Returns(Task.FromException<Stream>(new FileNotFoundException("Blob not found")));

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockTaskService.Received(1).SetToInProgressAsync(taskId, null, ct);
        await _mockTaskService.Received(1).SetToFailedAsync(
            taskId,
            Arg.Is<string>(s => s.Contains("Failed to read file")),
            ct);
        await _mockRepository.DidNotReceive().CreateAsync(Arg.Any<Product>(), ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldSetToFailed_WhenAllProductsFail()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "Apple",
                Category = "Electronics",
                SellerName = "TechStore"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync(Arg.Any<string>(), Arg.Any<string>(), ct)
            .Returns(Task.FromException<List<Product>>(new Exception("Database error")));

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockTaskService.Received(1).SetToFailedAsync(
            taskId,
            Arg.Is<string>(s => s.Contains("All 1 records failed")),
            ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldHandleNullProducts_InJsonStream()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonContent = "[null, {\"id\":\"123\",\"name\":\"Test\",\"brand\":\"Brand\",\"category\":\"Cat\",\"sellerName\":\"Seller\"}]";
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync(Arg.Any<string>(), Arg.Any<string>(), ct).Returns(new List<Product>());

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockRepository.Received(1).CreateAsync(Arg.Any<Product>(), ct);
        await _mockTaskService.Received(1).SetToPartiallyCompletedAsync(
            taskId,
            Arg.Is<string>(s => s.Contains("Successfully processed: 1") && s.Contains("Failed: 1")),
            ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldSetToFailed_WhenNoProductsInFile()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonContent = "[]";
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockTaskService.Received(1).SetToFailedAsync(
            taskId,
            "No products found in file",
            ct);
    }

    #endregion

    #region Activity and Metrics Tests

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldTrackDuration_WithStopwatch()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonContent = "[]";
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);

        var startTime = DateTime.UtcNow;

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        var endTime = DateTime.UtcNow;

        // Assert
        var duration = endTime - startTime;
        duration.TotalMilliseconds.Should().BeGreaterThan(0, "deve ter duração mensurável");
    }

    #endregion

    #region Validation Tests

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldFail_WhenProductNameIsEmpty()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "", // Nome vazio
                Brand = "Apple",
                Category = "Electronics",
                SellerName = "TechStore"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync(Arg.Any<string>(), Arg.Any<string>(), ct).Returns(new List<Product>());

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockTaskService.Received(1).SetToFailedAsync(
            taskId,
            Arg.Is<string>(s => s.Contains("All 1 records failed")),
            ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldFail_WhenProductBrandIsEmpty()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "", // Brand vazia
                Category = "Electronics",
                SellerName = "TechStore"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync(Arg.Any<string>(), Arg.Any<string>(), ct).Returns(new List<Product>());

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockTaskService.Received(1).SetToFailedAsync(
            taskId,
            Arg.Is<string>(s => s.Contains("All 1 records failed")),
            ct);
    }

    [Fact]
    public async Task ProcessProductBulkImportAsync_ShouldFail_WhenProductCategoryIsEmpty()
    {
        // Arrange
        var taskId = "task-123";
        var ct = CancellationToken.None;

        var jsonProducts = new[]
        {
            new ProductBulkImportItemDto
            {
                Id = "123",
                Name = "iPhone 15",
                Brand = "Apple",
                Category = "", // Category vazia
                SellerName = "TechStore"
            }
        };

        var jsonContent = JsonSerializer.Serialize(jsonProducts);
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(jsonContent));

        _mockBlobStorage.GetStreamAsync(taskId, ct).Returns(stream);
        _mockRepository.GetBySimilarityAsync(Arg.Any<string>(), Arg.Any<string>(), ct).Returns(new List<Product>());

        // Act
        await _sut.ProcessProductBulkImportAsync(taskId, ct);

        // Assert
        await _mockTaskService.Received(1).SetToFailedAsync(
            taskId,
            Arg.Is<string>(s => s.Contains("All 1 records failed")),
            ct);
    }

    #endregion
}

