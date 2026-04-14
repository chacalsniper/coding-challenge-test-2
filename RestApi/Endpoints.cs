using System.Net;
using Application.Ports;
using Application.Service;
using Microsoft.AspNetCore.Mvc;

namespace RestApi;

public static class Endpoints
{
    public static void MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/products")
            .WithTags("Products")
            .WithOpenApi();

        // POST /api/products/bulk-import
        // Inicia uma importação em massa de produtos (assíncrona)
        group.MapPost("/bulk-import", async (
                [FromServices] IProductService productService,
                HttpRequest request,
                CancellationToken ct) =>
            {
                var task = await productService.CreateProductBulkImportTask(request.Body, ct);

                var response = new BulkImportTaskResponse
                {
                    TaskId = task.Id,
                    Status = task.State.ToString(),
                    CreatedAt = task.CreatedAt,
                    Details = "Bulk import task created successfully",
                    StatusUrl = $"/api/products/bulk-import/{task.Id}"
                };

                return Results.Accepted($"/api/products/bulk-import/{task.Id}", response);
            })
            .WithName("CreateProductBulkImport")
            .WithSummary("Create a bulk import task for products")
            .WithDescription(
                "Uploads a JSON array containing products to be imported asynchronously. Returns a task ID to track the import status.")
            .Accepts<object[]>("application/json")
            .Produces<BulkImportTaskResponse>(StatusCodes.Status202Accepted);

        // GET /api/products/bulk-import/{taskId}
        // Consulta o status de uma importação em massa
        group.MapGet("/bulk-import/{taskId}", async (
                [FromRoute] string taskId,
                [FromServices] ILongRunningTaskService taskService,
                CancellationToken ct) =>
            {
                try
                {
                    var task = await taskService.GetByIdAsync(taskId, ct);

                    var response = new BulkImportTaskResponse
                    {
                        TaskId = task.Id,
                        Status = task.State.ToString(),
                        CreatedAt = task.CreatedAt,
                        UpdatedAt = task.UpdatedAt,
                        Details = task.Details,
                        StatusUrl = $"/api/products/bulk-import/{task.Id}"
                    };

                    // Retorna 200 se a task está em estado final (completed, partially completed, ou failed)
                    // Retorna 202 se ainda está em processamento (pending ou in progress)
                    return task.State switch
                    {
                        LongRunningTaskState.Pending or LongRunningTaskState.InProgress
                            => Results.Accepted($"/api/products/bulk-import/{taskId}", response),
                        _ => Results.Ok(response)
                    };
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
                {
                    return Results.NotFound(new ProblemDetails
                    {
                        Title = "Task not found",
                        Detail = $"No bulk import task found with ID '{taskId}'",
                        Status = (int)HttpStatusCode.NotFound
                    });
                }
            })
            .WithName("GetBulkImportStatus")
            .WithSummary("Get the status of a bulk import task")
            .WithDescription(
                "Returns the current status of a bulk import task including details about success/failure.")
            .Produces<BulkImportTaskResponse>(StatusCodes.Status200OK)
            .Produces<BulkImportTaskResponse>(StatusCodes.Status202Accepted)
            .Produces<ProblemDetails>(StatusCodes.Status404NotFound);
    }
}

public record BulkImportTaskResponse
{
    public required string TaskId { get; init; }
    public required string Status { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required string StatusUrl { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public string? Details { get; init; }
}