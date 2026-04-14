namespace RestApi.Configuration;

/// <summary>
/// Configurações base para workers de background
/// </summary>
public abstract record WorkerSettingsBase
{
    /// <summary>
    /// Habilita ou desabilita o worker
    /// </summary>
    public bool Enabled { get; init; } = true;
    
    /// <summary>
    /// Número máximo de tarefas processadas em paralelo
    /// </summary>
    public int MaxDegreeOfParallelism { get; init; } = 3;
    
    /// <summary>
    /// Intervalo em segundos entre cada verificação de novas tarefas
    /// </summary>
    public int PollingIntervalSeconds { get; init; } = 10;
    
    /// <summary>
    /// Número máximo de tarefas a buscar por vez
    /// </summary>
    public int BatchSize { get; init; } = 10;
}

/// <summary>
/// Configurações específicas do ProductBulkImportWorker
/// </summary>
public record ProductBulkImportWorkerSettings : WorkerSettingsBase
{
    public const string SectionName = "Workers:ProductBulkImportWorker";
}

