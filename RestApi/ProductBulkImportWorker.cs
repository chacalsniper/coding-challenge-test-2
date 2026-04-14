using System.Diagnostics;
using Application.Observability;
using Application.Ports;
using Application.Service;
using Microsoft.Extensions.Options;
using RestApi.Configuration;

namespace RestApi;

public class ProductBulkImportWorker(
    IServiceProvider serviceProvider,
    ILogger<ProductBulkImportWorker> logger,
    IOptionsMonitor<ProductBulkImportWorkerSettings> settingsMonitor,
    ProductImportMetrics metrics)
    : BackgroundService
{
    // IOptionsMonitor permite hot reload das configurações
    private ProductBulkImportWorkerSettings Settings => settingsMonitor.CurrentValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "ProductBulkImportWorker starting. Enabled={Enabled}, MaxDegreeOfParallelism={MaxDegreeOfParallelism}, " +
            "PollingInterval={PollingInterval}s, BatchSize={BatchSize}",
            Settings.Enabled,
            Settings.MaxDegreeOfParallelism,
            Settings.PollingIntervalSeconds,
            Settings.BatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            // Verifica se está habilitado a cada iteração (suporta hot reload)
            if (!Settings.Enabled)
            {
                logger.LogDebug("ProductBulkImportWorker is disabled by configuration, waiting...");
                await Task.Delay(TimeSpan.FromSeconds(Settings.PollingIntervalSeconds), stoppingToken);
                continue;
            }

            try
            {
                await ProcessPendingTasksAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in ProductBulkImportWorker main loop");
            }

            // Aguarda o intervalo configurado antes da próxima verificação
            // O intervalo é lido a cada iteração, permitindo hot reload
            await Task.Delay(TimeSpan.FromSeconds(Settings.PollingIntervalSeconds), stoppingToken);
        }

        logger.LogInformation("ProductBulkImportWorker stopped");
    }

    private async Task ProcessPendingTasksAsync(CancellationToken stoppingToken)
    {
        // Cria um scope para resolver serviços scoped
        using var scope = serviceProvider.CreateScope();
        var taskService = scope.ServiceProvider.GetRequiredService<ILongRunningTaskService>();

        // Busca tarefas pendentes - usa Settings para hot reload
        var pendingTasks = await taskService.GetPendingTasksAsync(
            "CreateProductBulkImportTask",
            Settings.BatchSize,
            stoppingToken);

        if (pendingTasks.Count == 0)
        {
            logger.LogDebug("No pending tasks found");
            return;
        }

        logger.LogInformation(
            "Found {PendingCount} pending task(s). MaxParallelism: {MaxParallelism}", 
            pendingTasks.Count, 
            Settings.MaxDegreeOfParallelism);
        
        var batchSw = Stopwatch.StartNew();
        var successCount = 0;
        var errorCount = 0;

        // Processa as tarefas em paralelo com limite configurado - usa Settings para hot reload
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Settings.MaxDegreeOfParallelism,
            CancellationToken = stoppingToken
        };

        await Parallel.ForEachAsync(pendingTasks, parallelOptions, async (task, ct) =>
        {
            // Cria um scope separado para cada tarefa (isolamento)
            using var taskScope = serviceProvider.CreateScope();
            var scopedProductService = taskScope.ServiceProvider.GetRequiredService<IProductService>();

            var taskSw = Stopwatch.StartNew();
            try
            {
                logger.LogInformation("Starting to process task {TaskId}", task.Id);

                // Chama o método público da interface
                await scopedProductService.ProcessProductBulkImportAsync(task.Id, ct);

                taskSw.Stop();
                Interlocked.Increment(ref successCount);
                
                metrics.RecordTaskProcessed("success");
                metrics.RecordTaskDuration(taskSw.Elapsed.TotalMilliseconds, "success");
                
                logger.LogInformation(
                    "Finished processing task {TaskId} in {DurationMs}ms", 
                    task.Id, 
                    taskSw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                taskSw.Stop();
                Interlocked.Increment(ref errorCount);
                
                metrics.RecordTaskProcessed("error");
                metrics.RecordTaskDuration(taskSw.Elapsed.TotalMilliseconds, "error");
                metrics.RecordError(ex.GetType().Name);
                
                logger.LogError(ex, 
                    "Error processing task {TaskId} after {DurationMs}ms", 
                    task.Id, 
                    taskSw.ElapsedMilliseconds);
            }
        });
        
        batchSw.Stop();
        
        // Registra métricas do batch
        metrics.RecordBatchDuration(
            batchSw.Elapsed.TotalMilliseconds, 
            pendingTasks.Count, 
            successCount, 
            errorCount);
        
        logger.LogInformation(
            "Batch processed in {DurationMs}ms. Total: {TotalCount}, Success: {SuccessCount}, Errors: {ErrorCount}",
            batchSw.ElapsedMilliseconds,
            pendingTasks.Count,
            successCount,
            errorCount);
    }
}
