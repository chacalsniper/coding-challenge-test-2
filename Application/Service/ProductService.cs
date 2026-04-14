using System.Diagnostics;
using System.Text.Json;
using Application.Domain;
using Application.Dto;
using Application.Observability;
using Application.Ports;
using Microsoft.Extensions.Logging;

namespace Application.Service;

internal class ProductService(
    IProductRepository repository, 
    IBlobStorage blobStorage,
    ILongRunningTaskService longRunningTaskService,
    ILogger<ProductService> logger) : IProductService
{
    public async Task<LongRunningTask> CreateProductBulkImportTask(Stream bulkImportJsonStream, CancellationToken ct)
    {
        var taskId = Guid.NewGuid().ToString();
        
        await blobStorage.WriteAsync(taskId, bulkImportJsonStream, ct);
        
        var taskInfo = await longRunningTaskService.CreateAsync(taskId, nameof(CreateProductBulkImportTask), ct);

        return taskInfo;
    }

    public async Task ProcessProductBulkImportAsync(string taskId, CancellationToken ct)
    {
        using var activity = ActivitySources.ProductImport.StartActivity("ProcessBulkImport");
        
        activity?.SetTag("task.id", taskId);
        
        var sw = Stopwatch.StartNew();
        
        logger.LogInformation("Starting bulk import for task {TaskId}", taskId);
        
        await longRunningTaskService.SetToInProgressAsync(taskId, null, ct);

        Stream? stream = null;
        IAsyncEnumerable<ProductBulkImportItemDto?>? productsStream = null;

        try
        {
            // Fail early if file cannot be read
            stream = await blobStorage.GetStreamAsync(taskId, ct);
            
            productsStream = JsonSerializer.DeserializeAsyncEnumerable<ProductBulkImportItemDto>(
                stream, 
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true },
                cancellationToken: ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to read bulk import file for task {TaskId}", taskId);
            
            activity?.SetStatus(ActivityStatusCode.Error, "Failed to read file");
            activity?.SetTag("error.type", ex.GetType().Name);
            activity?.SetTag("duration_ms", sw.Elapsed.TotalMilliseconds);
            
            await longRunningTaskService.SetToFailedAsync(taskId, $"Failed to read file: {ex.Message}", ct);
            if (stream != null) await stream.DisposeAsync();

            return;
        }

        var successCount = 0;
        var errorCount = 0;
        var errors = new List<string>();

        try
        {
            await foreach (var productDto in productsStream)
            {
                try
                {
                    if (productDto == null)
                    {
                        logger.LogWarning("Null product found in bulk import for task {TaskId}", taskId);
                        errorCount++;
                        errors.Add("Null product found in file");
                        continue;
                    }

                    var similarProducts = await repository.GetBySimilarityAsync(productDto.Name, productDto.Brand, ct);

                    if (similarProducts.Any())
                    {
                        var existingProduct = similarProducts.First();
                        
                        var newSeller = new ProductSeller
                        {
                            SellerName = productDto.SellerName,
                            SellerProductId = productDto.Id
                        };

                        // Operação imutável - retorna nova instância se seller foi adicionado
                        var updatedProduct = existingProduct.WithSeller(newSeller);

                        if (updatedProduct != existingProduct)
                        {
                            // Houve mudança - seller foi adicionado
                            await repository.UpdateAsync(updatedProduct, ct);
                            
                            logger.LogInformation(
                                "Added seller {SellerName} to existing product {ProductName} (ID: {ProductId})", 
                                productDto.SellerName, updatedProduct.Name, updatedProduct.Id);
                        }
                        else
                        {
                            // Mesma instância - seller já existia
                            logger.LogDebug(
                                "Seller {SellerName} already exists for product {ProductName} (ID: {ProductId})", 
                                productDto.SellerName, existingProduct.Name, existingProduct.Id);
                        }
                    }
                    else
                    {
                        // Nenhum produto similar encontrado - cria novo produto
                        
                        var newProduct = new Product
                        {
                            Name = productDto.Name,
                            Brand = productDto.Brand,
                            Category = productDto.Category,
                            Sellers =
                            [
                                new ProductSeller
                                {
                                    SellerName = productDto.SellerName,
                                    SellerProductId = productDto.Id
                                }
                            ]
                        };
                        
                        // Validar campos obrigatórios
                        ValidateProduct(newProduct);

                        await repository.CreateAsync(newProduct, ct);
                        
                        logger.LogInformation(
                            "Created new product {ProductName} with seller {SellerName}", 
                            productDto.Name, productDto.SellerName);
                    }

                    successCount++;
                }
                catch (Exception ex)
                {
                    errorCount++;
                    var errorMsg = $"Error processing product {productDto?.Name ?? "unknown"}: {ex.Message}";
                    errors.Add(errorMsg);
                    logger.LogError(ex, "Error processing product in bulk import for task {TaskId}", taskId);
                }
            }

            // Determine final state based on results
            if (successCount == 0 && errorCount > 0)
            {
                // All failed
                logger.LogError("Bulk import for task {TaskId} failed completely. Errors: {ErrorCount}", taskId, errorCount);
                var failedDetails = $"All {errorCount} records failed. Errors: {string.Join("; ", errors.Take(5))}";
                if (errors.Count > 5)
                {
                    failedDetails += $" ... and {errors.Count - 5} more errors.";
                }
                
                activity?.SetTag("products.success_count", successCount);
                activity?.SetTag("products.error_count", errorCount);
                activity?.SetTag("outcome", "all_failed");
                activity?.SetTag("duration_ms", sw.Elapsed.TotalMilliseconds);
                activity?.SetStatus(ActivityStatusCode.Error, "All products failed");
                
                await longRunningTaskService.SetToFailedAsync(taskId, failedDetails, ct);
            }
            else if (successCount > 0 && errorCount > 0)
            {
                // Partial success
                logger.LogWarning(
                    "Bulk import for task {TaskId} partially completed. Success: {SuccessCount}, Errors: {ErrorCount}", 
                    taskId, successCount, errorCount);
                var partialDetails = $"Successfully processed: {successCount}, Failed: {errorCount}. Errors: {string.Join("; ", errors.Take(5))}";
                if (errors.Count > 5)
                {
                    partialDetails += $" ... and {errors.Count - 5} more errors.";
                }
                
                activity?.SetTag("products.success_count", successCount);
                activity?.SetTag("products.error_count", errorCount);
                activity?.SetTag("outcome", "partial");
                activity?.SetTag("duration_ms", sw.Elapsed.TotalMilliseconds);
                activity?.SetStatus(ActivityStatusCode.Ok, "Partially completed");
                
                await longRunningTaskService.SetToPartiallyCompletedAsync(taskId, partialDetails, ct);
            }
            else if (successCount > 0 && errorCount == 0)
            {
                // Complete success
                logger.LogInformation("Successfully imported {Count} products for task {TaskId}", successCount, taskId);
                
                activity?.SetTag("products.success_count", successCount);
                activity?.SetTag("products.error_count", errorCount);
                activity?.SetTag("outcome", "success");
                activity?.SetTag("duration_ms", sw.Elapsed.TotalMilliseconds);
                activity?.SetStatus(ActivityStatusCode.Ok, "Completed successfully");
                
                await longRunningTaskService.SetToCompletedAsync(taskId, $"Successfully processed {successCount} products", ct);
            }
            else
            {
                // No products processed
                logger.LogWarning("No products found in bulk import for task {TaskId}", taskId);
                
                activity?.SetTag("products.success_count", 0);
                activity?.SetTag("products.error_count", 0);
                activity?.SetTag("outcome", "no_products");
                activity?.SetTag("duration_ms", sw.Elapsed.TotalMilliseconds);
                activity?.SetStatus(ActivityStatusCode.Error, "No products found");
                
                await longRunningTaskService.SetToFailedAsync(taskId, "No products found in file", ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error during bulk import for task {TaskId}", taskId);
            
            activity?.SetTag("error.type", ex.GetType().Name);
            activity?.SetTag("duration_ms", sw.Elapsed.TotalMilliseconds);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            
            await longRunningTaskService.SetToFailedAsync(taskId, $"Unexpected error: {ex.Message}", ct);
        }
        finally
        {
            await stream.DisposeAsync();
        }
    }

    /// <summary>
    /// Valida os campos obrigatórios do Product.
    /// Lança ArgumentException se algum campo estiver vazio.
    /// </summary>
    private static void ValidateProduct(Product product)
    {
        if (string.IsNullOrWhiteSpace(product.Name))
            throw new ArgumentException("Product Name cannot be empty", nameof(product.Name));
        
        if (string.IsNullOrWhiteSpace(product.Brand))
            throw new ArgumentException("Product Brand cannot be empty", nameof(product.Brand));
        
        if (string.IsNullOrWhiteSpace(product.Category))
            throw new ArgumentException("Product Category cannot be empty", nameof(product.Category));
    }
}