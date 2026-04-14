using System.Diagnostics.Metrics;

namespace Application.Observability;

/// <summary>
/// Métricas para monitoramento de importação de produtos (OpenTelemetry/Prometheus)
/// </summary>
public class ProductImportMetrics
{
    private readonly Counter<long> _tasksProcessedCounter;
    private readonly Counter<long> _productsImportedCounter;
    private readonly Counter<long> _importErrorsCounter;
    private readonly Histogram<double> _taskProcessingDuration;
    private readonly Histogram<double> _batchProcessingDuration;
    
    public ProductImportMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create("VtexCoding.ProductImport");
        
        _tasksProcessedCounter = meter.CreateCounter<long>(
            "product_import.tasks_processed",
            unit: "tasks",
            description: "Total number of import tasks processed");
            
        _productsImportedCounter = meter.CreateCounter<long>(
            "product_import.products_imported",
            unit: "products",
            description: "Total number of products successfully imported");
            
        _importErrorsCounter = meter.CreateCounter<long>(
            "product_import.errors",
            unit: "errors",
            description: "Total number of import errors");
            
        _taskProcessingDuration = meter.CreateHistogram<double>(
            "product_import.task_duration_ms",
            unit: "ms",
            description: "Duration of individual task processing in milliseconds");
            
        _batchProcessingDuration = meter.CreateHistogram<double>(
            "product_import.batch_duration_ms",
            unit: "ms",
            description: "Duration of batch processing in milliseconds");
    }
    
    /// <summary>
    /// Registra que uma task foi processada
    /// </summary>
    public void RecordTaskProcessed(string status)
    {
        _tasksProcessedCounter.Add(1, 
            new KeyValuePair<string, object?>("status", status));
    }
    
    /// <summary>
    /// Registra número de produtos importados com sucesso
    /// </summary>
    public void RecordProductsImported(int count)
    {
        _productsImportedCounter.Add(count);
    }
    
    /// <summary>
    /// Registra um erro de importação
    /// </summary>
    public void RecordError(string errorType)
    {
        _importErrorsCounter.Add(1,
            new KeyValuePair<string, object?>("error_type", errorType));
    }
    
    /// <summary>
    /// Registra a duração de processamento de uma task
    /// </summary>
    public void RecordTaskDuration(double durationMs, string status)
    {
        _taskProcessingDuration.Record(durationMs,
            new KeyValuePair<string, object?>("status", status));
    }
    
    /// <summary>
    /// Registra a duração de processamento de um batch
    /// </summary>
    public void RecordBatchDuration(double durationMs, int taskCount, int successCount, int errorCount)
    {
        _batchProcessingDuration.Record(durationMs,
            new KeyValuePair<string, object?>("task_count", taskCount),
            new KeyValuePair<string, object?>("success_count", successCount),
            new KeyValuePair<string, object?>("error_count", errorCount));
    }
}

